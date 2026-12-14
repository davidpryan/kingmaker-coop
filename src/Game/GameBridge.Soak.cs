using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
#if !COOP_STUBS
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UnitLogic.Class.LevelUp;
#endif
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Kingmaker.View.MapObjects;
using KingmakerCoop.Net;
using UnityEngine;
using UnityModManagerNet;
#if !COOP_STUBS
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.Controllers.Rest;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;
#endif


namespace KingmakerCoop
{
    // Part of GameBridge: the "soak" part (thread "soak"). Bot actions for the test bot's long unattended runs
    // (src/Soak.cs, docs/soak.md), the extra counters a soak samples, and the record of which save the game in
    // progress came from. Every action here is a thin wrapper around what an existing bot action already does
    // (move, stash-put, lootwin-take, part-go, load-latest); nothing here changes the story.
    public partial class GameBridge
    {
#if !COOP_STUBS
        #region soak
        /// <summary>The save the game in progress was loaded from (Game.LoadGame, hooked), or null before any load this run of the mod.</summary>
        static string _soakLoadedName, _soakLoadedFile;
        readonly Dictionary<string, Vector3> _soakAnchors = new Dictionary<string, Vector3>();
        readonly List<string> _soakPuts = new List<string>();   // blueprints this copy's soak put into the shared stash, newest last
        static int _soakUnityExceptions, _soakUnityExceptionsCoop;
        static bool _soakUnityTap;

        /// <summary>Hook: Game.LoadGame(SaveInfo saveInfo), prefix (every load: the menu, the load window, the mod's own; not a load PlayersLoadPrefix blocks).</summary>
        public static void SoakSawLoad(SaveInfo saveInfo)
        {
            if (saveInfo == null) return;
            if (LoadBlockedHere(saveInfo)) { BlockedLoadNotRecorded("soak's save"); return; }   // #19: the load does not happen
            _soakLoadedName = saveInfo.Name ?? "";
            string file = null;
            try { file = saveInfo.FolderName; } catch (Exception) { }
            _soakLoadedFile = file ?? "";
        }

        static void SoakUnityLog(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Exception) return;
            _soakUnityExceptions++;
            bool ours = (stackTrace ?? "").IndexOf("KingmakerCoop", StringComparison.Ordinal) >= 0 || (condition ?? "").IndexOf("KingmakerCoop", StringComparison.Ordinal) >= 0;
            if (ours) { _soakUnityExceptionsCoop++; SoakLog.Keep("unity exception from the mod: " + condition + " | " + FirstLine(stackTrace)); }
            else SoakLog.Keep("unity exception (game): " + condition + " | " + FirstLine(stackTrace));
        }

        static string FirstLine(string s) { s = s ?? ""; int n = s.IndexOf('\n'); return (n >= 0 ? s.Substring(0, n) : s).Trim(); }

        /// <summary>Extra counters while a soak runs (called from Metrics).</summary>
        void SoakMetrics(Dictionary<string, double> m)
        {
            if (!SoakLog.Active) return;
            m["mem.mono_mb"] = Math.Round(UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() / 1048576.0, 1);
            m["mem.unity_mb"] = Math.Round(UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1048576.0, 1);   // GUESS: may read 0 outside development builds
            m["mem.unity_reserved_mb"] = Math.Round(UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() / 1048576.0, 1);
            m["mod.table_entries.bridge"] = TableEntries();   // #156
            foreach (KeyValuePair<string, int> t in ModTables.Top(this, ModTables.TopShown)) m["mod.table.bridge." + t.Key] = t.Value;   // soak 2026-12-14: which tables grew
            m["glides.started"] = _glidesStarted;
            m["glides.teleported"] = _glidesTeleported;
            m["unity.exceptions"] = _soakUnityExceptions;
            m["unity.exceptions.coop"] = _soakUnityExceptionsCoop;
            bool inGame = InGame && !LoadingProcess.Instance.IsLoadingInProcess;
            m["soak.dialog"] = inGame && Dialogs.Dialog != null ? 1 : 0;
            m["soak.combat"] = inGame && Game.Instance.Player.IsInCombat ? 1 : 0;
        }

        static FileInfo SoakNewest(string folder, Func<string, bool> pick)
        {
            var dir = new DirectoryInfo(folder);
            return dir.Exists ? dir.GetFiles("*.zks").Where(f => pick(f.Name)).OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault() : null;
        }

        /// <summary>
        /// Bot actions of the soak (null when not one of them):
        ///   soak-load                 host, before hosting: load the newest "Coop soak..." save (a test copy or the main menu
        ///                             only), else stay on an allowed game in progress, else load the newest co-op save
        ///   soak-safe                 ok when the game in progress came from an allowed save (SoakSaves.Allowed)
        ///   soak-begin / soak-end     start points for walks, the Unity exception count on / off
        ///   soak-walk &lt;unit&gt; dx dz    walk to the start point + (dx, dz), on the navmesh (as "move")
        ///   soak-stash-put            one plain loose item (not notable, removable, not coins) into the shared stash (as "stash-put")
        ///   soak-stash-take           the newest item this copy's soak put there, back (as "lootwin-take stash")
        ///   soak-part &lt;n&gt;             host: the party to enter point n (mod their count) of this area (as "part-go")
        ///   soak-load fixture &lt;tag&gt;    host, before hosting: load the newest "Coop fixture &lt;tag&gt;" save (soak option "fixtures")
        ///   soak-exit &lt;n&gt;             host: through usable exit n (mod their count; never the world map) to another area,
        ///                             as a "goto-area" trip, so "goto-area home" and "trip-spot" bring the party back
        /// </summary>
        string BotSoak(string[] w, Session session)
        {
            if (w.Length == 0 || !w[0].StartsWith("soak-", StringComparison.Ordinal)) return null;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (w[0] == "soak-load")
            {
                if (LoadingProcess.Instance.IsLoadingInProcess) return "wait: a loading screen is up";
                bool menu = AtMainMenu, testFolder = SaveFolderOverride != null;
                if (w.Length > 2 && w[1] == "fixture")
                {
                    // "fixtures a,b" (random play on later chapters): the newest "Coop fixture <tag>" save of this copy
                    if (!Fixture.TagOk(w[2])) return "fail: soak-load fixture <tag>";
                    var dir = new DirectoryInfo(SaveFolder);
                    var files = dir.Exists ? dir.GetFiles("*.zks").Select(f => new KeyValuePair<string, DateTime>(f.Name, f.LastWriteTimeUtc)).ToList() : new List<KeyValuePair<string, DateTime>>();
                    string fx = Fixture.Newest(files, w[2]);
                    if (fx == null) return "fail: no save named '" + Fixture.SaveName(w[2]) + "' in " + SaveFolder + " (build it with its build-*.txt recipe, or copy it into the test save folder)";
                    if (InGame && SoakSaves.IsFixture(_soakLoadedName, _soakLoadedFile) && Path.GetFileName(_soakLoadedFile ?? "").IndexOf(Fixture.SaveName(w[2]).Replace(' ', '_'), StringComparison.Ordinal) >= 0 && !menu && !testFolder)
                        return "ok: staying on '" + _soakLoadedName + "' (already the fixture " + w[2] + ")";
                    if (!menu && !testFolder) return "fail: this copy is in a game and has no test save folder (savefolder.txt); the soak will not replace it with the fixture " + w[2];
                    return LoadSave(Path.Combine(SaveFolder, fx)) ? "ok: loading the fixture " + fx : "fail: could not load " + fx;
                }
                FileInfo soak = SoakNewest(SaveFolder, n => SoakSaves.IsSoakSave(null, n));
                if (soak != null && (menu || testFolder))
                    return LoadSave(soak.FullName) ? "ok: loading the soak save " + soak.Name : "fail: could not load " + soak.Name;
                if (InGame && SoakSaves.Allowed(_soakLoadedName, _soakLoadedFile))
                    return "ok: staying on '" + _soakLoadedName + "' (no save named '" + SoakSaves.SoakName + "...' to start from" + (soak != null ? " that this copy may load in a game in progress" : "") + ")";
                if (!menu && !testFolder)
                    return "fail: this copy is in a game that did not come from a '" + SoakSaves.SoakName + "' or co-op save (" + (_soakLoadedName ?? "no load seen since the mod loaded") + ") and has no test save folder (savefolder.txt); the soak will not replace it";
                FileInfo sync = SoakNewest(SaveFolder, n => SoakSaves.Allowed(null, n));
                if (sync == null) return "fail: no save named '" + SoakSaves.SoakName + "...' and no co-op save in " + SaveFolder;
                return LoadSave(sync.FullName) ? "ok: loading the co-op save " + sync.Name : "fail: could not load " + sync.Name;
            }
            if (w[0] == "soak-safe")
            {
                if (!InGame) return "fail: not in a game";
                if (!SoakSaves.Allowed(_soakLoadedName, _soakLoadedFile))
                    return "fail: the game in progress came from '" + (_soakLoadedName ?? "(no load seen since the mod loaded)") + "', not from a save named '" + SoakSaves.SoakName + "...' or a co-op save";
                return "ok: on '" + _soakLoadedName + "' (" + Path.GetFileName(_soakLoadedFile ?? "") + "), area " + AreaId + (SaveFolderOverride != null ? ", test save folder" : "");
            }
            if (w[0] == "soak-end")
            {
                if (_soakUnityTap) { Application.logMessageReceived -= SoakUnityLog; _soakUnityTap = false; }
                _soakAnchors.Clear(); _soakPuts.Clear();
                return "ok: soak tap off";
            }
            if (!InGame) return "fail: not in a game";
            Game game = Game.Instance;
            if (w[0] == "soak-begin")
            {
                if (!_soakUnityTap) { Application.logMessageReceived += SoakUnityLog; _soakUnityTap = true; }
                _soakAnchors.Clear(); _soakPuts.Clear();
                foreach (UnitEntityData u in RealControllable(game.Player)) _soakAnchors[u.UniqueId] = u.Position;
                return "ok: " + _soakAnchors.Count + " start point(s) noted in " + AreaId + "; counting Unity exceptions";
            }
            if (w[0] == "soak-walk")
            {
                if (w.Length < 4) return "fail: soak-walk <unit> <dx> <dz>";
                UnitEntityData unit = BotUnit(w[1]);
                if (unit == null) return "fail: no party member '" + w[1] + "'";
                if (session.Mode != SessionMode.Offline && session.OwnerOf(HostId(unit)) != session.LocalId) return "fail: " + unit.CharacterName + " does not belong to this player";
                float dx, dz;
                if (!float.TryParse(w[2], System.Globalization.NumberStyles.Float, inv, out dx) || !float.TryParse(w[3], System.Globalization.NumberStyles.Float, inv, out dz)) return "fail: dx and dz must be numbers";
                Vector3 anchor;
                // A unit far from its start point was moved by a load, a teleport or an area-part change: start again from here.
                if (!_soakAnchors.TryGetValue(unit.UniqueId, out anchor) || (anchor - unit.Position).magnitude > 25f) { anchor = unit.Position; _soakAnchors[unit.UniqueId] = anchor; }
                Vector3 target = Kingmaker.View.ObstacleAnalyzer.GetDeepNavmeshPoint(anchor + new Vector3(dx, 0, dz), 1.5f);
                unit.Commands.Run(new UnitMoveTo(target, 0.3f));
                return "ok: " + unit.CharacterName + " ordered to " + target.x.ToString("0.0", inv) + "," + target.z.ToString("0.0", inv) + " (" + (target - unit.Position).magnitude.ToString("0.0", inv) + " m)";
            }
            if (w[0] == "soak-stash-put")
            {
                ItemEntity pick = game.Player.Inventory.Items
                    .Where(i => i != null && i.Blueprint != null && i.HoldingSlot == null && !LooksLikeCoins(i) && !i.Blueprint.IsNotable && !i.IsNonRemovable)
                    .OrderBy(i => i.Blueprint.Cost).ThenBy(i => i.Blueprint.AssetGuid, StringComparer.Ordinal).FirstOrDefault();
                if (pick == null) return "fail: no loose item that is not notable in the party inventory";
                string name = pick.Blueprint.name, guid = pick.Blueprint.AssetGuid;
                ItemEntity moved = game.Player.Inventory.Transfer(pick, 1, game.Player.SharedStash);
                if (moved == null) return "fail: the game did not move " + name;
                _soakPuts.Add(guid);
                return "ok: put 1 x " + name + " into the shared stash" + (session.Mode == SessionMode.Client ? " (sent to the host)" : "");
            }
            if (w[0] == "soak-stash-take")
            {
                ItemsCollection stash = game.Player.SharedStash;
                for (int k = _soakPuts.Count - 1; k >= 0; k--)
                {
                    string guid = _soakPuts[k];
                    ItemEntity item = stash.Items.FirstOrDefault(i => i != null && i.Blueprint != null && i.Blueprint.AssetGuid == guid);
                    if (item == null) continue;
                    _soakPuts.RemoveAt(k);
                    string name = item.Blueprint.name;
                    ItemEntity back = stash.Transfer(item, 1, game.Player.Inventory);
                    return back == null ? "fail: the game did not move " + name + " back" : "ok: took 1 x " + name + " back from the shared stash" + (session.Mode == SessionMode.Client ? " (sent to the host)" : "");
                }
                return "fail: nothing the soak put is in the shared stash (" + _soakPuts.Count + " put, none found)";
            }
            if (w[0] == "soak-part")
            {
                if (session.Mode == SessionMode.Client) return "fail: only the host changes area part";
                if (game.Player.IsInCombat) return "fail: the party is in combat";
                var area = game.CurrentlyLoadedArea;
                var points = Kingmaker.View.AreaEnterPoint.Instances.Where(p => p != null && p.Blueprint != null && p.Blueprint.Area == area)
                    .OrderBy(new Func<Kingmaker.View.AreaEnterPoint, string>(CtEnterPointGuid), StringComparer.Ordinal).ToList();
                if (points.Count < 2) return "fail: no other enter point in " + area.name;
                int n;
                int.TryParse(w.Length > 1 ? w[1] : "0", out n);
                var pick = points[Math.Abs(n) % points.Count];
                game.LoadArea(pick.Blueprint, AutoSaveMode.None);   // same area => Game.Teleport, followed by the parts part
                return "ok: moving the party to " + pick.Blueprint.name + " (" + points.Count + " enter points here)";
            }
            if (w[0] == "soak-exit")
            {
                // random play ("fuzz-travel"): through one of this area's exits to another area (not the world map), as a
                // trip that "goto-area home" and "trip-spot" undo. Which exit: n mod the usable ones, ordered by name.
                if (session.Mode == SessionMode.Client) return "fail: only the host takes the party to another area";
                if (game.Player.IsInCombat) return "fail: the party is in combat";
                var here = game.CurrentlyLoadedArea;
                var map = BlueprintRoot.Instance.GlobalMap.GlobalMapEnterPoint;
                // a plain loop: lambdas without captures on enter points would be cached in GameBridge fields (coretypes)
                var names = new SortedSet<string>(StringComparer.Ordinal);
                foreach (var x in UnityEngine.Object.FindObjectsOfType<Kingmaker.View.MapObjects.AreaTransition>())
                {
                    if (x == null || !x.isActiveAndEnabled || x.MapObject == null || !x.MapObject.IsInGame || x.AreaEnterPoint == null || x.AreaEnterPoint.Area == null) continue;
                    if (x.AreaEnterPoint.Area == here || (map != null && x.AreaEnterPoint.Area == map.Area)) continue;
                    names.Add(x.AreaEnterPoint.name);
                }
                var exits = names.ToList();
                if (exits.Count == 0) return "skip: no other area to go to from " + (here != null ? here.name : "(no area)") + " (no usable exit that is not the world map)";
                int n;
                int.TryParse(w.Length > 1 ? w[1] : "0", out n);
                string target = exits[Math.Abs(n) % exits.Count];
                return BotAction(new[] { "goto-area", target, "first" }, session) + " (exit " + (Math.Abs(n) % exits.Count + 1) + " of " + exits.Count + ")";
            }
            return "fail: unknown soak action '" + w[0] + "' (soak-load, soak-safe, soak-begin, soak-end, soak-walk, soak-stash-put, soak-stash-take, soak-part, soak-exit)";
        }
        #endregion
#else
        string BotSoak(string[] w, Session session) { return null; }
        void SoakMetrics(Dictionary<string, double> m) { }
#endif
    }
}

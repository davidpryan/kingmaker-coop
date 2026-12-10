using System;
using System.Collections.Generic;
#if !COOP_STUBS
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Area;
using Kingmaker.Controllers.GlobalMap;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.GameModes;
using Kingmaker.Globalmap;
using Kingmaker.Globalmap.Blueprints;
using KingmakerCoop.Net;
using UnityEngine;
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "encounter" part (issue #210). The wire format is game-free in src/Encounterwire.cs.
    //
    // A random combat encounter on the world map: the game rolls it on the host into world-map data
    // (RandomEncounterData: the encounter blueprint, CR, the avoidance check's result and, per spawner of the
    // blueprint's CombatSettings.SpawnersGroup[g].Spawners[s], a unit blueprint) and keeps it as
    // GlobalMapState.CurrentEncounterData. GlobalMapRules.EnterEncounter() then loads the encounter's area and
    // subscribes a CombatEncounterInitializer, whose OnAreaDidLoad sets each spawner's blueprint and spawns it.
    // The game refuses every save while CurrentEncounterData is set, so the others got no save for the whole stay;
    // following by a plain area change (#187) brought them into an arena without enemies.
    //
    // Host: the existing prefix on GlobalMapRules.EnterEncounter (the world-map click hook) sends "map.encounter"
    // for a randomized combat encounter just before the game enters it: encounter, CR, avoidance result, the enter
    // point the game takes (GoodAvoidanceCheckEnterPoint when there is one and the check succeeded, otherwise
    // DefaultEnterPoint - EnterEncounter's own rule), and the unit per spawner by index.
    // Client (switch "encounterfollow"), on the world map and not loading: rebuilds the data with the game's public
    // constructors, then does what EnterEncounter does: GlobalMapState.StartEncounter(data), drops a saved state of
    // the encounter area, Game.LoadArea(enterPoint, AutoSaveMode.None) and
    // CombatEncounterInitializer.InitializeOnAreaLoaded(data). Anything that does not fit (unknown guid, index out of
    // range, not on the world map): nothing is done, one line on screen, and the plain follow of #187 still happens.
    // The spawned units get own ids on each copy; they are paired with the host's by kind and distance (PairSummons),
    // the spawner positions being the same on both copies. The host's save, once it is back on the map, replaces
    // the client's world-map state.
    // Not here: custom encounters (their area has its own units; the plain follow is enough) and book events
    // (a conversation, driven by dialog.*).
    //
    // Bot: "map-encounter [<encounter name part|guid>] [cr <n>]" (host, on the world map: builds an encounter with the
    // game's own RandomEncounterUnitSelector.Select and enters it), "encounter-check" (client: with the host, the
    // encounter rebuilt here, living enemies here), "encounter-stats".
    //
    // Game members used (2.1.7b, read from the member lists and IL; nothing here has run in the game):
    //   GlobalMapRules.Instance, .State (static), .EnterEncounter(); GlobalMapState.CurrentEncounterData,
    //   .StartEncounter(RandomEncounterData); RandomEncounterData(BlueprintRandomEncounter, Vector3?) with CR,
    //   AvoidanceCheckResult (Success=0, Fail=1, CriticalFail=2), SpawnersGroups, UserEnter, Blueprint;
    //   SpawnersGroupData(SpawnersGroup) with Group and Spawners; RandomSpawnerData(RandomSpawner) with Spawner and
    //   Unit; BlueprintRandomEncounter.IsRandomizedCombat/IsBookEvent/IsCustom/CombatSettings;
    //   CombatEncounterSettings.DefaultEnterPoint/GoodAvoidanceCheckEnterPoint/SpawnersGroup/MinCR/MaxCR;
    //   SpawnersGroup.Spawners; CombatEncounterInitializer.InitializeOnAreaLoaded(RandomEncounterData) (public static);
    //   RandomEncounterUnitSelector.Select(BlueprintRandomEncounter, int) (public static);
    //   Game.State.SavedAreaStates (List<AreaPersistentState>, .Blueprint); Game.LoadArea(BlueprintAreaEnterPoint, AutoSaveMode).
    public partial class GameBridge
    {
#if !COOP_STUBS
        readonly EncounterPending _encPending = new EncounterPending();
        int _encSent, _encRebuilt, _encRefused;
        string _encLast = "";

        // In a nested class: lambdas and members over the world-map types must not sit on GameBridge itself (tools/coretypes).
        static class EncounterLib
        {
            /// <summary>The enter point EnterEncounter takes for this data (its own rule).</summary>
            internal static BlueprintAreaEnterPoint EnterPoint(RandomEncounterData data)
            {
                CombatEncounterSettings settings = data.Blueprint.CombatSettings;
                if (settings == null) return null;
                bool good = data.AvoidanceCheckResult == RandomEncounterAvoidanceCheckResult.Success;
                return settings.GoodAvoidanceCheckEnterPoint && good ? settings.GoodAvoidanceCheckEnterPoint : settings.DefaultEnterPoint;
            }

            /// <summary>Host: the note for the encounter the game is about to enter; null with why when it is not one to send.</summary>
            internal static EncounterNote Describe(RandomEncounterData data, out string why)
            {
                why = "";
                BlueprintRandomEncounter bp = data.Blueprint;
                if (bp != null && bp.IsCustom && !bp.IsBookEvent && bp.AreaEntrance)
                {
                    // A custom encounter (RE_Trader*, ...): its area runs its own scripts. The game wipes the area's saved state before it
                    // loads it, so the script runs as a first visit; a joined copy that only follows by an area change would run just the
                    // AlsoOnAreaLoad ones (PC run 2026-12-08: 1 area script there against 12 on the host). Sent with no spawns.
                    return new EncounterNote { Blueprint = bp.AssetGuid, EnterPoint = bp.AreaEntrance.AssetGuid, CR = 0, Avoidance = (int)data.AvoidanceCheckResult };
                }
                if (bp == null || bp.IsBookEvent || bp.IsCustom || !bp.IsRandomizedCombat) return null;   // not a rolled fight: nothing to rebuild
                BlueprintAreaEnterPoint enter = EnterPoint(data);
                if (enter == null) { why = "the encounter " + bp.name + " names no enter point"; return null; }
                var note = new EncounterNote { Blueprint = bp.AssetGuid, EnterPoint = enter.AssetGuid, CR = Math.Max(0, Math.Min(Encounterwire.MaxCR, data.CR)), Avoidance = (int)data.AvoidanceCheckResult };
                SpawnersGroup[] groups = bp.CombatSettings.SpawnersGroup ?? new SpawnersGroup[0];
                foreach (SpawnersGroupData g in data.SpawnersGroups ?? new List<SpawnersGroupData>())
                {
                    if (g == null || g.Spawners == null) continue;
                    int gi = Array.IndexOf(groups, g.Group);
                    foreach (RandomSpawnerData s in g.Spawners)
                    {
                        if (s == null || !s.Unit) continue;   // the game spawns nothing for a spawner without a unit
                        int si = gi < 0 || g.Group.Spawners == null ? -1 : Array.IndexOf(g.Group.Spawners, s.Spawner);
                        if (gi < 0 || si < 0 || gi > Encounterwire.MaxIndex || si > Encounterwire.MaxIndex || note.Spawns.Count >= Encounterwire.MaxSpawns)
                        { why = "a spawner of the encounter " + bp.name + " is not in its blueprint's own lists"; return null; }
                        note.Spawns.Add(new EncounterSpawn(gi, si, s.Unit.AssetGuid));
                    }
                }
                return note;
            }

            /// <summary>Client: the game's data for a note, from this copy's blueprints; null with why when it does not fit.</summary>
            internal static RandomEncounterData Rebuild(EncounterNote note, out BlueprintAreaEnterPoint enter, out string why)
            {
                enter = null; why = "";
                var bp = ResourcesLibrary.TryGetBlueprint<BlueprintRandomEncounter>(note.Blueprint);
                if (bp != null && bp.IsCustom && !bp.IsBookEvent && bp.AreaEntrance)
                {
                    enter = ResourcesLibrary.TryGetBlueprint<BlueprintAreaEnterPoint>(note.EnterPoint);
                    if (enter == null || enter != bp.AreaEntrance || note.Spawns.Count != 0) { enter = null; why = "the place the host entered by is not " + bp.name + "'s entrance on this copy"; return null; }
                    var custom = new RandomEncounterData(bp, null);
                    custom.AvoidanceCheckResult = (RandomEncounterAvoidanceCheckResult)note.Avoidance;
                    custom.UserEnter = true;
                    return custom;
                }
                if (bp == null || !bp.IsRandomizedCombat || bp.CombatSettings == null) { why = "this copy does not know that encounter"; return null; }
                CombatEncounterSettings settings = bp.CombatSettings;
                enter = ResourcesLibrary.TryGetBlueprint<BlueprintAreaEnterPoint>(note.EnterPoint);
                if (enter == null || enter.Area == null || (enter != settings.DefaultEnterPoint && enter != settings.GoodAvoidanceCheckEnterPoint))
                { enter = null; why = "the place the host entered by is not one of " + bp.name + "'s enter points on this copy"; return null; }
                SpawnersGroup[] groups = settings.SpawnersGroup ?? new SpawnersGroup[0];
                var sizes = new List<int>();
                foreach (SpawnersGroup g in groups) sizes.Add(g == null || g.Spawners == null ? 0 : g.Spawners.Length);
                if (!Encounterwire.Fits(note, sizes, out why)) return null;
                var made = new Dictionary<int, SpawnersGroupData>();
                var list = new List<SpawnersGroupData>();
                foreach (EncounterSpawn s in note.Spawns)
                {
                    var unit = ResourcesLibrary.TryGetBlueprint<BlueprintUnit>(s.Unit);
                    if (unit == null) { why = "this copy does not have one of the encounter's units (" + s.Unit + ")"; return null; }
                    SpawnersGroupData group;
                    if (!made.TryGetValue(s.Group, out group)) { group = new SpawnersGroupData(groups[s.Group]); made[s.Group] = group; list.Add(group); }
                    group.Spawners.Add(new RandomSpawnerData(groups[s.Group].Spawners[s.Spawner]) { Unit = unit });
                }
                var data = new RandomEncounterData(bp, null);
                data.CR = note.CR;
                data.AvoidanceCheckResult = (RandomEncounterAvoidanceCheckResult)note.Avoidance;
                data.SpawnersGroups = list;
                data.UserEnter = true;   // EnterEncounter sets it for everything but a book event
                return data;
            }

            /// <summary>Client: what EnterEncounter does for a randomized combat, with the rebuilt data and no autosave.</summary>
            internal static void Enter(RandomEncounterData data, BlueprintAreaEnterPoint enter)
            {
                Game game = Game.Instance;
                GlobalMapRules.State.StartEncounter(data);
                BlueprintArea area = enter.Area;
                game.State.SavedAreaStates.RemoveAll(s => s.Blueprint == area);   // a fresh arena, as on the host
                game.LoadArea(enter, AutoSaveMode.None);
                if (!data.Blueprint.IsCustom) CombatEncounterInitializer.InitializeOnAreaLoaded(data);   // a custom encounter has no spawner data: its area scripts do the rest
            }

            internal static string AreaOf(string enterPointGuid)
            {
                var enter = ResourcesLibrary.TryGetBlueprint<BlueprintAreaEnterPoint>(enterPointGuid);
                return enter != null && enter.Area != null ? enter.Area.name : "";
            }

            /// <summary>Bot: an encounter by guid, exact name or the only name containing the word; "" = the first randomized combat by name.</summary>
            internal static BlueprintRandomEncounter Find(string word, bool custom, out string why)
            {
                why = null;
                if (word.Length == 32 && word.All(Uri.IsHexDigit))
                {
                    var byGuid = ResourcesLibrary.TryGetBlueprint<BlueprintRandomEncounter>(word.ToLowerInvariant());
                    if (byGuid == null) why = "fail: no encounter blueprint with guid " + word;
                    return byGuid;
                }
                var fits = new List<BlueprintRandomEncounter>();
                foreach (BlueprintRandomEncounter bp in ResourcesLibrary.GetBlueprints<BlueprintRandomEncounter>())
                {
                    if (bp == null || bp.name == null) continue;
                    if (custom) { if (!bp.IsCustom || word == "") continue; }   // a custom encounter's area is its own arena (RE_Trader...): no spawner data
                    else if (!bp.IsRandomizedCombat || bp.CombatSettings == null || !bp.CombatSettings.DefaultEnterPoint) continue;
                    if (string.Equals(bp.name, word, StringComparison.OrdinalIgnoreCase)) return bp;
                    if (word == "" ? !bp.CampingEncounter : bp.name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) fits.Add(bp);
                }
                fits.Sort((a, b) => { int c = string.CompareOrdinal(a.name, b.name); return c != 0 ? c : string.CompareOrdinal(a.AssetGuid, b.AssetGuid); });
                if (fits.Count == 0) { why = (word == "" ? "skip: the game's data has no randomized combat encounter" : "fail: no randomized combat encounter named like '" + word + "'"); return null; }
                if (word == "" || fits.Count == 1) return fits[0];
                why = "fail: " + fits.Count + " randomized combat encounters have names containing '" + word + "': " + string.Join(", ", fits.Take(10).Select(b => b.name).ToArray()) + (fits.Count > 10 ? ", ..." : "");
                return null;
            }

            /// <summary>Bot, host: make an encounter as the game's roll does (Select picks the units) and enter it.</summary>
            internal static string Force(BlueprintRandomEncounter bp, int cr, out int units)
            {
                units = 0;
                CombatEncounterSettings settings = bp.CombatSettings;
                if (cr < 0) cr = settings.MinCR;
                var data = new RandomEncounterData(bp, null);
                data.CR = cr;
                data.AvoidanceCheckResult = RandomEncounterAvoidanceCheckResult.Fail;
                data.SpawnersGroups = RandomEncounterUnitSelector.Select(bp, cr);
                foreach (SpawnersGroupData g in data.SpawnersGroups) foreach (RandomSpawnerData s in g.Spawners) if (s.Unit) units++;
                if (units == 0) return "skip: the game picked no unit for " + bp.name + " at challenge rating " + cr + " (its range is " + settings.MinCR + " to " + settings.MaxCR + "); try cr <n>";
                GlobalMapRules.State.StartEncounter(data);
                GlobalMapRules.Instance.EnterEncounter();
                return null;
            }

            /// <summary>Bot, host: enter a custom encounter (its area runs its own scripts, e.g. RE_Trader*) as EnterEncounter does.</summary>
            internal static string ForceCustom(BlueprintRandomEncounter bp)
            {
                var data = new RandomEncounterData(bp, null);
                data.AvoidanceCheckResult = RandomEncounterAvoidanceCheckResult.Fail;
                GlobalMapRules.State.StartEncounter(data);
                GlobalMapRules.Instance.EnterEncounter();
                return null;
            }

            internal static bool OnWorldMap()
            {
                Game game = Game.Instance;
                return game != null && game.CurrentMode == GameModeType.GlobalMap && GlobalMapRules.Instance != null && game.Player != null && game.Player.GlobalMap != null;
            }

            internal static RandomEncounterData Current()
            {
                Game game = Game.Instance;
                return game != null && game.Player != null && game.Player.GlobalMap != null ? game.Player.GlobalMap.CurrentEncounterData : null;
            }
        }

        /// <summary>
        /// From the EnterEncounter prefix, when the game goes on to enter (host with players joined): send what was
        /// rolled. Never blocks and never throws into the game.
        /// </summary>
        public void EncounterOnEnter()
        {
            if (!Mirroring || Session.Mode != SessionMode.Host || Session.PlayerCount < 2) return;
            RandomEncounterData data = EncounterLib.Current();
            if (data == null || data.Blueprint == null) return;
            if (!ConfirmFirst("map.encounter|" + data.Blueprint.AssetGuid, 5f)) return;   // the window's Accept and its delay can both call it
            string why;
            EncounterNote note = EncounterLib.Describe(data, out why);
            if (note == null)
            {
                if (why != "") Log("Co-op: the world-map encounter is not sent to the others (" + why + "); they follow by a plain area change and its enemies may be missing there");
                return;
            }
            _encSent++; _encLast = data.Blueprint.name + " cr " + note.CR + ", " + note.Spawns.Count + " unit(s)";
            var msg = Encounterwire.Encode(note);
            FightclockStamp(msg);   // the host's time: the journey before the encounter moved it (src/Fightclock.cs)
            Session.SendGame("map.encounter", msg);
            Log("Co-op: entering the world-map encounter " + _encLast + "; the others were sent what was rolled and enter it by themselves (the game cannot save during an encounter)");
        }

        /// <summary>Client: the host enters a rolled world-map encounter. Kept, then entered as soon as this copy can.</summary>
        void EncounterOnMessage(Dictionary<string, string> v)
        {
            if (Session == null || Session.Mode != SessionMode.Client) return;
            if (!FeatureSwitches.On(FeatureSwitches.EncounterFollow))   // switches: off = as before (#187's plain follow, or the save afterwards)
            {
                Log("Co-op: the host entered a world-map encounter; 'Follow into world-map encounters' is switched off, so its enemies are not rebuilt here");
                return;
            }
            EncounterNote note; string why;
            if (!Encounterwire.TryDecode(v, out note, out why))
            {
                _encRefused++;
                Log("Co-op: the host's world-map encounter could not be read (" + why + "); not entered here");
                FeedbackShow("Co-op: the host entered an encounter this copy could not read; you follow without its enemies until the host's save comes");
                return;
            }
            _encPending.Hold(note, Time.realtimeSinceStartup);
            FightclockHold(v, EncounterLib.AreaOf(note.EnterPoint));   // set when this copy is in the encounter's area (src/Fightclock.cs)
            EncounterTick();
        }

        /// <summary>Every frame: enter the kept encounter once this copy is in the game.</summary>
        void EncounterTick()
        {
            if (!_encPending.Waiting) return;
            if (Session == null || Session.Mode != SessionMode.Client) { _encPending.Clear(); return; }
            string dropped;
            EncounterNote note = _encPending.Take(InGame, Time.realtimeSinceStartup, out dropped);
            if (dropped != null) { _encRefused++; Log("Co-op: " + dropped); }
            if (note == null) return;
            string why = "";
            BlueprintAreaEnterPoint enter = null;
            RandomEncounterData data = null;
            if (AreaId == EncounterLib.AreaOf(note.EnterPoint)) why = "this copy is in the encounter's area already";
            else if (!EncounterLib.OnWorldMap()) why = "this copy is not on the world map";
            else if (Game.Instance.DialogController.Dialog != null || Game.Instance.CutsceneLock) why = "a conversation or cutscene is running here";
            else data = EncounterLib.Rebuild(note, out enter, out why);
            if (data == null)
            {
                _encRefused++;
                Log("Co-op: the host's world-map encounter is not rebuilt here: " + why + "; this copy follows by a plain area change if the host cannot save, and its enemies may be missing until the host's save");
                FeedbackShow("Co-op: could not join the host's encounter with its enemies (" + why + ")");
                return;
            }
            try { EncounterLib.Enter(data, enter); }
            catch (Exception ex)
            {
                _encRefused++;
                Log("Co-op: entering the host's world-map encounter failed here: " + ex.Message);
                FeedbackShow("Co-op: could not join the host's encounter (" + ex.Message + ")");
                return;
            }
            _encRebuilt++; _encLast = data.Blueprint.name + " cr " + note.CR + ", " + note.Spawns.Count + " unit(s)";
            Log("Co-op: following the host into the world-map encounter " + _encLast + " at " + enter.name + ": the same units are spawned here by the game and corrected live; the host's save comes when it is back on the map");
            FeedbackShow("Co-op: following the host into an encounter");
        }

        /// <summary>Bot actions of this part; null when the words are not one of them.</summary>
        string EncounterBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "map-encounter" && w[0] != "encounter-check" && w[0] != "encounter-stats")) return null;
            if (session == null || session.Mode == SessionMode.Offline) return "fail: no session";
            string stats = "encounters sent " + _encSent + ", rebuilt here " + _encRebuilt + ", not rebuilt " + _encRefused + (_encPending.Waiting ? ", one waiting" : "") + (_encLast != "" ? ", last: " + _encLast : "") + "; " + FightclockStats();
            if (w[0] == "encounter-stats") return "ok: " + stats;
            if (!InGame) return "fail: not in a game";
            if (w[0] == "encounter-check")
            {
                if (session.Mode != SessionMode.Client)
                {
                    // q886: a check the host's retry can wait on (Encounterwire.HostCheck)
                    bool onMap = EncounterLib.OnWorldMap();
                    int living = 0;
                    if (!onMap) foreach (UnitEntityData u in Game.Instance.State.Units) if (u != null && u.IsInGame && u.IsPlayersEnemy && !u.Descriptor.State.IsDead) living++;
                    return Encounterwire.HostCheck(LoadingProcess.Instance.IsLoadingInProcess, onMap, onMap && GlobalMapRules.Instance.PartyInTravel, AreaId, EncounterLib.Current() != null && !onMap, living, stats);
                }
                if (!FeatureSwitches.On(FeatureSwitches.EncounterFollow)) return "skip: 'Follow into world-map encounters' is switched off";
                int enemies = 0;
                foreach (UnitEntityData u in Game.Instance.State.Units) if (u != null && u.IsPlayersEnemy && !u.Descriptor.State.IsDead) enemies++;
                bool with = !session.AreaMismatch && session.HostArea != "";
                string seen = "in " + AreaId + (with ? " with the host" : ", the host in " + session.HostArea) + ", " + enemies + " living enem" + (enemies == 1 ? "y" : "ies") + " here; " + stats;
                if (_encRebuilt == 0) return "fail: no encounter was rebuilt here: " + seen;
                return with && enemies > 0 ? "ok: " + seen : "fail: " + seen;
            }
            // map-encounter [<name part|guid>] [cr <n>] [custom]
            if (session.Mode != SessionMode.Host) return "fail: only the host starts an encounter";
            if (!EncounterLib.OnWorldMap()) return "skip: the host is not on the world map (" + Game.Instance.CurrentMode + ")";
            if (EncounterLib.Current() != null) return "fail: an encounter is in progress already";
            string word = ""; int cr = -1; bool custom = false;
            for (int i = 1; i < w.Length; i++)
            {
                if (w[i] == "cr" && i + 1 < w.Length) { if (!int.TryParse(w[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out cr) || cr < 0 || cr > Encounterwire.MaxCR) return "fail: cr must be 0 to " + Encounterwire.MaxCR; }
                else if (w[i] == "custom") custom = true;
                else if (word == "") word = w[i];
                else return "fail: map-encounter [<encounter name part|guid>] [cr <n>]";
            }
            string why;
            BlueprintRandomEncounter bp = EncounterLib.Find(word, custom, out why);
            if (bp == null) return why;
            if (custom)
            {
                try { EncounterLib.ForceCustom(bp); }
                catch (Exception ex) { return "fail: the game could not start the custom encounter " + bp.name + ": " + ex.Message; }
                return "ok: entering the custom encounter " + bp.name + " (its area's own scripts roll); " + stats;
            }
            int units;
            try { why = EncounterLib.Force(bp, cr, out units); }
            catch (Exception ex) { return "fail: the game could not start the encounter " + bp.name + ": " + ex.Message; }
            if (why != null) return why;
            return "ok: entering the encounter " + bp.name + " with " + units + " unit(s)" + (session.PlayerCount > 1 ? "; " + (_encSent > 0 ? "the others were sent what was rolled" : "nothing was sent to the others") : "; nobody is joined") + " (" + stats + ")";
        }
#else
        public void EncounterOnEnter() { }
        void EncounterOnMessage(Dictionary<string, string> v) { }
        void EncounterTick() { }
        string EncounterBotAction(string[] w, Session session) { return null; }
#endif
    }
}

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
    // Part of GameBridge: the "recover" part (see the region comments). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge : IRecoverParts   // thread "resyncparts"
    {
        #region recover
        // ---------------------------------------------------------------- recover: catch-up package, difference reports, the save kept ready
        //
        // Thread "recover" (the rules are in Session, see IRecoverGame). The package is the host's state of the moment in
        // named values: "units" (a full correction - every unit's position, damage, life state, sides and, unlike the
        // four-a-second corrections, the buffs and sides of every unit, in or out of a fight), "inv" (party inventory,
        // gold, experience), "eq:<unit>" (equipment), "f:<flag>" (story flags), "s:<detail>" (the story repair's detail
        // for the story keys that differed). Map objects are not in it: building it asks the host's map-object watcher
        // for a full list, which goes to every client as "local.objects" (the same as "local.ask").

        /// <summary>Show the small sync light in a corner of the screen while in a session (mod window toggle).</summary>
        public static bool ShowSyncLight = true;

        int _resyncStatsBase;   // bot "resync-stats": TargetedResyncsFixed at the last plain call
        bool _recoverFull;   // Snapshot(): every unit's buffs and side, not only those in a fight
        bool _recoverWasInGame;
        readonly Queue<string> _recentLog = new Queue<string>();
        const int RecentLogLines = 120;

        /// <summary>From Log(): remember the newest lines for difference reports.</summary>
        void RecoverRemember(string text)
        {
            lock (_recentLog)
            {
                _recentLog.Enqueue(DateTime.Now.ToString("HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture) + " " + text);
                while (_recentLog.Count > RecentLogLines) _recentLog.Dequeue();
            }
        }

        public List<string> RecentLog(int max)
        {
            lock (_recentLog) return _recentLog.Skip(Math.Max(0, _recentLog.Count - max)).ToList();
        }

        /// <summary>From Tick: on a client back in the game after a load, ask the host for every map object's state again
        /// (the loaded save may be older than what was last applied here, for example the save kept ready).</summary>
        void RecoverTick(Session session)
        {
            bool inGame = InGame;
            bool arrived = inGame && !_recoverWasInGame;
            _recoverWasInGame = inGame;
            if (!arrived || session.Mode != SessionMode.Client || !session.Welcomed) return;
#if !COOP_STUBS
            _hostObjArea = "";   // ClientObjectsTick resets and asks
#endif
        }

        List<UnitSnapshot> RecoverFullSnapshot()
        {
            _recoverFull = true;
            try { return Snapshot(); }
            finally { _recoverFull = false; }
        }

        public Dictionary<string, string> GetCatchUp(ICollection<string> storyKeys) { return CatchUpPackage(storyKeys, null); }

        /// <summary>Thread "resyncparts": the package with only the named parts (src/Resyncparts.cs).</summary>
        public Dictionary<string, string> GetCatchUpParts(ICollection<string> storyKeys, ICollection<string> parts) { return CatchUpPackage(storyKeys, parts ?? new List<string>()); }

        /// <summary>The catch-up package; parts null: everything (and a full map-object list to every client, as before).</summary>
        Dictionary<string, string> CatchUpPackage(ICollection<string> storyKeys, ICollection<string> parts)
        {
            if (!InGame || StoryBusy || Session == null) return null;
            Func<string, bool> want = part => parts == null || parts.Contains(part);
            var p = new Dictionary<string, string>();
            string area = AreaId;
            p["area"] = area;
            if (want(Resyncparts.Units))
                p["units"] = Convert.ToBase64String(Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = area, Units = RecoverFullSnapshot() }));
            if (want(Resyncparts.Inv))
            {
                InventoryState inv = GetInventory();
                if (inv != null) p["inv"] = Convert.ToBase64String(Protocol.Encode(new Message { Type = MsgType.Inventory, Inventory = inv }));
            }
            if (want(Resyncparts.Equip))
                foreach (PartySlot slot in GetParty())
                {
                    List<string> worn = GetEquipment(slot.UnitId);
                    if (worn != null) p["eq:" + slot.UnitId] = string.Join("|", worn.ToArray());
                }
#if !COOP_STUBS
            if (want(Resyncparts.Xp)) PartyxpCatchUp(p);   // #432: "xp:<unit>"
#endif
            if (want(Resyncparts.Flags))
            {
                foreach (var kv in GetFlags()) p["f:" + kv.Key] = kv.Value;
                p["flags"] = "1";
            }
            var keys = (storyKeys ?? new List<string>()).Where(k => PatchableStoryKeys.Contains(k) && (want(Resyncparts.Story) || (k == "story.flags" && want(Resyncparts.Flags)))).ToList();
            if (keys.Count > 0)
            {
                p["storykeys"] = string.Join(",", keys.ToArray());
                foreach (var kv in GetStoryDetail(keys)) p["s:" + kv.Key] = kv.Value;
            }
#if !COOP_STUBS
            if (parts == null) { _objFullAsked = true; _identAsked = true; }   // map objects and identified items: a full list to everyone, as for local.ask
#endif
            return p;
        }

        public bool ApplyCatchUp(Dictionary<string, string> p, out string summary)
        {
            summary = "";
            if (!InGame || StoryBusy) { summary = "this copy is loading or in a conversation"; return false; }
            if (Value(p, "area") != AreaId) { summary = "the host is in '" + Value(p, "area") + "', this copy in '" + AreaId + "'"; return false; }
            var done = new List<string>();
            string text;
            if (p.TryGetValue("units", out text))
            {
                try
                {
                    Message m = Protocol.Decode(Convert.FromBase64String(text));
                    if (m.Area == AreaId && m.Units != null)
                    {
                        int pos = _snapPos, hp = _snapHp, dead = _snapDeaths, up = _snapRevives, add = _buffAdds, rem = _buffRemoves, sides = _sideChanges;
                        // Twice: a change the usual corrections only make when two in a row agree (deaths, buffs,
                        // sides, leaving a fight) is made now, from this one fresh picture.
                        ApplySnapshot(m.Units);
                        ApplySnapshot(m.Units);
                        done.Add(m.Units.Count + " units (moved " + (_snapPos - pos) + ", hit points " + (_snapHp - hp) + ", killed " + (_snapDeaths - dead) + ", revived " + (_snapRevives - up)
                            + ", buffs +" + (_buffAdds - add) + "/-" + (_buffRemoves - rem) + ", sides " + (_sideChanges - sides) + ")");
                    }
                }
                catch (Exception ex) { Log("Co-op: catch-up: the units could not be applied: " + ex.Message); }
            }
#if !COOP_STUBS
            string partyxp = PartyxpFromCatchUp(p);   // #432: before the inventory, so the main character matches there
            if (partyxp != null) done.Add(partyxp);
#endif
            InventoryState hostInv = null;   // src/Geargone.cs: this player's own character keeps no item the host has none of
            string[] hostKeep = null;
            if (p.TryGetValue("inv", out text))
            {
                try
                {
                    Message m = Protocol.Decode(Convert.FromBase64String(text));
                    if (m.Inventory != null)
                    {
                        var keep = Value(p, "keep").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                        hostInv = m.Inventory; hostKeep = keep;
                        ApplyInventory(m.Inventory, keep, Value(p, "keepgold") == "1");
                        done.Add("inventory and gold");
                    }
                }
                catch (Exception ex) { Log("Co-op: catch-up: the inventory could not be applied: " + ex.Message); }
            }
            int equipped = 0;
            foreach (var kv in p.Where(x => x.Key.StartsWith("eq:", StringComparison.Ordinal)).ToList())
            {
                string unit = kv.Key.Substring(3);
                if (Session != null && Session.OwnerOf(unit) == Session.LocalId)
                {
                    // This player's own: they are the truth, except for an item the host's game no longer has at all
                    // (sold or used there): "DESYNC not mended by resending inv, eq" (2026-12-13 nightly, vendor-buyback).
                    if (hostInv == null) continue;
                    try
                    {
                        List<string> worn = GetEquipment(unit);
                        List<Wearer.Pick> gone = Session.GearGoneAfterCatchUp(unit, worn, hostInv.Items, hostKeep);
                        if (gone.Count > 0) { ApplyEquipment(unit, Wearer.Without(worn, gone)); Session.NoteGearGoneTakenOff(unit); done.Add("took off " + gone.Count + " item(s) the host has none of"); }
                    }
                    catch (Exception ex) { Log("Co-op: catch-up: could not check own equipment of " + unit + ": " + ex.Message); }
                    continue;
                }
                try { ApplyEquipment(unit, kv.Value.Split('|').ToList()); equipped++; }
                catch (Exception ex) { Log("Co-op: catch-up: equipment of " + unit + " could not be applied: " + ex.Message); }
            }
            if (equipped > 0) done.Add("equipment of " + equipped);
            if (p.ContainsKey("flags"))
            {
                try
                {
                    var flags = p.Where(x => x.Key.StartsWith("f:", StringComparison.Ordinal)).ToDictionary(x => x.Key.Substring(2), x => x.Value);
                    done.Add("story flags (" + ApplyFlags(flags) + " changed)");
                }
                catch (Exception ex) { Log("Co-op: catch-up: story flags could not be applied: " + ex.Message); }
            }
            string story;
            if (p.TryGetValue("storykeys", out story) && story != "")
            {
                try
                {
                    var keys = story.Split(',').ToList();
                    var detail = p.Where(x => x.Key.StartsWith("s:", StringComparison.Ordinal)).ToDictionary(x => x.Key.Substring(2), x => x.Value);
                    ICollection<string> refused = ApplyStoryDetail(keys, detail) ?? new List<string>();
                    done.Add("story " + string.Join(", ", keys.Where(k => !refused.Contains(k)).ToArray()) + (refused.Count > 0 ? " (refused: " + string.Join(", ", refused.ToArray()) + ")" : ""));
                }
                catch (Exception ex) { Log("Co-op: catch-up: the story could not be corrected: " + ex.Message); }
            }
            summary = done.Count == 0 ? "nothing could be applied" : string.Join("; ", done.ToArray());
            return done.Count > 0;
        }

        public bool BusyForAutoCatchUp { get { return !InGame || Game.Instance.Player.IsInCombat; } }

        public bool QuietForReadySave
        {
            get { return QuietMoment && !StoryBusy && !_saving && !Game.Instance.SaveManager.CommitInProgress && !Game.Instance.Player.IsInCombat; }
        }

        /// <summary>#22: the save this game was loaded from (see OnLoadGame), for the "cannot save now" fallback.</summary>
        string IRecoverGame.LoadedSavePath { get { return LoadedSavePath; } }

        /// <summary>#21: the game's id for the campaign in play (Player.GameId), or null while not in a game.</summary>
        public static string CampaignIdOrNull()
        {
#if !COOP_STUBS
            try { return Game.Instance != null && Game.Instance.Player != null ? Game.Instance.Player.GameId : null; }
            catch (Exception) { return null; }
#else
            return null;
#endif
        }

        public string LastCoopSavePath
        {
            get
            {
                try { return _syncSave == null || string.IsNullOrEmpty(_syncSave.FolderName) ? null : Path.GetFullPath(_syncSave.FolderName); }
                catch (Exception) { return null; }
            }
        }

        static string RecoverLogsFolder { get { return LeaveModFolder != null ? Path.Combine(LeaveModFolder, "logs") : LogFolder; } }

        public string WriteDiffReport(string fileName, string text)
        {
            string folder = RecoverLogsFolder;
            if (folder == null || string.IsNullOrEmpty(fileName)) return null;
            string safe = new string(fileName.Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.').ToArray());
            if (!safe.StartsWith("diff-") || !safe.EndsWith(".txt")) return null;
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, safe);
            for (int n = 2; File.Exists(path); n++) path = Path.Combine(folder, safe.Substring(0, safe.Length - 4) + "-" + n + ".txt");
            File.WriteAllText(path, LogScrub.Clean(text));   // #79: the labels and log lines name players
            return path;
        }

        /// <summary>From SaveLogs: the difference reports of the last three days go into the bundle too.</summary>
        static void RecoverAddDiffReports(string logs, Action<string, string> add)
        {
            try
            {
                foreach (FileInfo f in new DirectoryInfo(logs).GetFiles("diff-*.txt").Where(f => f.LastWriteTime > DateTime.Now.AddDays(-3)).OrderByDescending(f => f.LastWriteTimeUtc).Take(30))
                    add("diffs", f.FullName);
            }
            catch (Exception) { }
        }

        /// <summary>Bot actions: recover-catchup, drift-gold, resync-stats, recover-ask-save, recover-light, recover-report, recover-ready-save, recover-stats. Null: not one of these.</summary>
        string BotRecover(string[] w, Session session)
        {
            switch (w[0])
            {
                case "recover-catchup":
                    if (session.Mode != SessionMode.Client) return "fail: only a client catches up";
                    return session.CatchUpNow() ? "ok: asked the host for its full state" : "fail: a catch-up cannot start now (" + session.CatchUpState + ")";
                case "recover-button":   // what the window's "Out of step?" button does
                    if (session.Mode != SessionMode.Client) return "fail: only a client has the button";
                    session.RequestResync(false, true);
                    return "ok: pressed 'Out of step?' (" + session.CatchUpState + ")";
                case "sync-button":   // the "Sync to Host" button: press once to arm, again to ask; an optional word (armed, started, cooling) is the expected answer
                {
                    if (session.Mode != SessionMode.Client) return "fail: only a client has the button";
                    Syncbutton.Result r = session.PressSyncToHost();
                    if (w.Length > 1 && !string.Equals(w[1], r.ToString(), StringComparison.OrdinalIgnoreCase)) return "fail: the button answered " + r + ", expected " + w[1];
                    return "ok: " + r + " (starts " + session.SyncButtonStarts + "; " + session.SyncButtonLabel + ")";
                }
                case "recover-ask-save":
                    if (session.Mode != SessionMode.Client) return "fail: only a client asks for a save";
                    session.SendResync(false, true);
                    return "ok: asked the host for its save directly";
                case "recover-light":
                {
                    Session.SyncLightInfo light = session.SyncLight;
                    return "ok: " + (light.Level == 1 ? "green" : light.Level == 2 ? "yellow" : light.Level == 3 ? "red" : "off") + " - " + light.Text;
                }
                case "sync-panel":   // the player list under the sync light: its rows in words; an optional word (a row's text) must be part of it
                {
                    if (!FeatureSwitches.On(FeatureSwitches.SyncPanel)) return "fail: the syncpanel switch is off";
                    string text = session.SyncPanelText();
                    if (text == "") return "fail: the panel is empty (not in a session)";
                    string want = w.Length > 1 ? string.Join(" ", w.Skip(1).ToArray()) : "";
                    if (want != "" && text.IndexOf(want, StringComparison.OrdinalIgnoreCase) < 0) return "fail: the panel says '" + text + "', expected it to contain '" + want + "'";
                    return "ok: " + session.SyncRows().Count + " rows: " + text;
                }
                case "recover-report":
                {
                    string path = session.WriteDiffReportNow("asked by the test bot");
                    return path == "" ? "fail: no report written (not in a session, or the limit was reached)" : "ok: " + path;
                }
                case "recover-ready-save":
                    return session.MakeReadySaveNow() ? "ok: the host makes a save to keep ready at the next quiet moment" : "fail: only a host keeps a save ready (and only while the readysave switch is on)";
                case "drift-gold":   // thread "resyncparts": "drift-gold <amount>" adds gold on this joined copy only, so the state check sees a drift
                {
                    if (session.Mode != SessionMode.Client) return "fail: drift-gold is for a joined copy only";
                    long amount;
                    if (w.Length < 2 || !long.TryParse(w[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out amount) || amount <= 0) return "fail: drift-gold <amount above 0>";
                    long before = Game.Instance.Player.Money;
                    session.DriftGoldForTest(120);   // nightly 2026-12-13: otherwise a pick-up for the live sync, taken back at once
                    Game.Instance.Player.GainMoney(amount);
                    Log("Co-op: test bot added " + amount + " gold on this copy only (" + before + " -> " + Game.Instance.Player.Money + ")");
                    return Game.Instance.Player.Money == before + amount ? "ok: gold " + before + " -> " + Game.Instance.Player.Money + " on this copy only" : "fail: gold stayed at " + Game.Instance.Player.Money;
                }
                case "resync-stats":   // thread "resyncparts": "resync-stats [targeted <n>]" - automatic resends; with a number, fails until n targeted resends put this copy in step
                {
                    string line = "automatic resends=" + session.AutoResyncs + " targeted=" + session.TargetedResyncs + " targeted in step after=" + session.TargetedResyncsFixed + "; last: " + (session.LastAutoResync == "" ? "none" : session.LastAutoResync) + "; state=" + session.CatchUpState;
                    int want;
                    if (w.Length >= 3 && w[1] == "targeted" && int.TryParse(w[2], out want))
                        return session.TargetedResyncsFixed - _resyncStatsBase >= want ? "ok: " + line : "fail: " + line + " (waiting for " + want + " since the last plain resync-stats)";
                    _resyncStatsBase = session.TargetedResyncsFixed;   // the plain form also sets where "targeted <n>" counts from
                    return "ok: " + line;
                }
                case "recover-stats":
                    return "ok: catch-ups asked=" + session.CatchUpsAsked + " applied=" + session.CatchUpsApplied + " fixed=" + session.CatchUpsFixed + " fell back to a save=" + session.CatchUpFallbacks
                        + "; ready saves made=" + session.ReadySavesMade + " sent=" + session.ReadySavesSent + " skipped=" + session.ReadySavesSkipped + " last took=" + session.LastReadySaveSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s; reports=" + session.DiffReportsWritten + "; state=" + session.CatchUpState + "; last: " + session.LastCatchUp;
            }
            return null;
        }
        #endregion

    }
}

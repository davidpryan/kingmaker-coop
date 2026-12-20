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
    /// <summary>
    /// The only file that talks to Pathfinder: Kingmaker's own code. If the mod fails to compile
    /// against your game version, the fixes belong here (see "API notes" in the README).
    /// </summary>
    public partial class GameBridge : IGame, IBotGame, IStoryRepair, IRecoverGame
    {
        /// <summary>Clients are snapped to the host's position only when they drift further than this (metres).</summary>
        const float PositionTolerance = 4f;

        readonly Action<string> _log;

        /// <summary>True while an order received from the network is being started, so the hook lets it through.</summary>
        public static bool ApplyingRemote;

        /// <summary>Clients copy the host's buffs and conditions onto units in combat. Can be switched off in the mod window.</summary>
        public static bool SyncBuffs = true;

        readonly Dictionary<UnitCommands, UnitEntityData> _commandOwners = new Dictionary<UnitCommands, UnitEntityData>();
        string _commandOwnersArea = "";
        HashSet<string> _pendingBuffChanges = new HashSet<string>();

        /// <summary>How close an object must be to the sent point to count as "the same door or chest" (metres).</summary>
        const float InteractMatchRadius = 2f;
        /// <summary>How far apart a host summon and a local summon may be and still be paired (metres).</summary>
        const float SummonMatchRadius = 20f;

        // Units created after the save was loaded (summons) get different ids on each machine.
        // A client pairs its copy with the host's and translates ids in both directions.
        readonly Dictionary<string, UnitEntityData> _aliasToLocal = new Dictionary<string, UnitEntityData>(); // host id -> local unit
        readonly Dictionary<string, string> _aliasToHost = new Dictionary<string, string>();                 // local id -> host id
        string _aliasArea = "";
        readonly Dictionary<string, float> _aliasMadeAt = new Dictionary<string, float>();   // host id -> when OnHostSummon made its unit here
        const float SummonPairGraceSeconds = 30f;

        public GameBridge(Action<string> log) { _log = log; }

        public void Log(string text)
        {
            text = LogScrub.Clean(text);   // #79: names, home folder and Steam IDs out of every text log, at write time
            _log(text);
            SoakLog.Note(text);   // thread "soak": counts problem lines while a soak runs
            WriteOwnLog(text);
            RecoverRemember(text);
            Action<string> tap = LogTap;
            if (tap != null) { try { tap(text); } catch (Exception) { } }
        }

        /// <summary>Receives every cleaned log line (Main: the test bot's log-seen and marker-seen actions). Null: none.</summary>
        public Action<string> LogTap;

        readonly HashSet<string> _saidOnce = new HashSet<string>();

        /// <summary>Logs a message the first time its key comes up, so a check that repeats every second does not flood the log.</summary>
        void Once(string key, string text) { if (_saidOnce.Add(key)) Log(text); }

        /// <summary>
        /// Folder for this mod's own log. Each running copy of the game writes its own file there
        /// (two copies on one machine share Unity Mod Manager's log, which makes one of them unreadable).
        /// </summary>
        public static string LogFolder;

        // WriteOwnLog: src/Game/GameBridge.Logfile.cs (thread "logfile", #153: one writer kept open).

        public bool InGame
        {
            get
            {
                var game = Game.Instance;
                // A game object exists long before a save has finished loading, so ask the loader itself.
                return game != null && game.Player != null && game.CurrentlyLoadedArea != null
                    && !LoadingProcess.Instance.IsLoadingInProcess;
            }
        }

        // Audit P7: the area's name is a native call that makes a new string each time, and AreaId is read many times a
        // frame (more with more players). Kept per area object; typed object so no game type sits in a field.
        object _areaObj; string _areaName;
        public string AreaId
        {
            get
            {
                var a = Game.Instance.CurrentlyLoadedArea;
                if (a == null) return a.name;   // throws as before: callers expect that outside an area
                if (!ReferenceEquals(a, _areaObj)) { _areaName = a.name; _areaObj = a; }
                return _areaName;
            }
        }

        public string SaveFolder
        {
            get
            {
                // Ask the game where it keeps saves; fall back to the usual place if it cannot say yet.
                try
                {
                    string path = Game.Instance != null && Game.Instance.SaveManager != null ? Game.Instance.SaveManager.SavePath : null;
                    if (!string.IsNullOrEmpty(path)) return path;
                }
                catch (Exception) { }
                return Path.Combine(Application.persistentDataPath, "Saved Games");
            }
        }

        public bool Paused
        {
            get { return Game.Instance.IsPaused; }
            set { Game.Instance.IsPaused = value; }
        }

        public List<PartySlot> GetParty()
        {
            var result = new List<PartySlot>();
            foreach (UnitEntityData unit in RealControllable(Game.Instance.Player))
                result.Add(new PartySlot { UnitId = unit.UniqueId, Name = unit.CharacterName });
            return result;
        }

        // ---------------------------------------------------------------- outgoing orders

        /// <summary>
        /// Called from the Harmony hook on UnitCommands.Run. Returns false to cancel the order on this machine.
        /// </summary>
        public bool OnLocalRun(Session session, UnitCommands commands, UnitCommand cmd)
        {
            if (ApplyingRemote) { if (cmd != null) RemoteRunMark(cmd); return true; }
            if (session.Mode == SessionMode.Offline || cmd == null || !InGame) return true;
            if (RemoteRunQueued(cmd)) return true;   // an order from another copy that the game queued and starts now
#if !COOP_STUBS
            if (session.HostDecidesOutcomes && RelayExit(cmd)) return false;
            if (session.Mode == SessionMode.Host && HostExitHeld(cmd)) return false;   // n-edge E7, fourth review pass O1: the host's own exit too
#endif

            // Leave cutscenes, dialogue, the global map and so on alone.
            GameModeType mode = Game.Instance.CurrentMode;
            if (mode != GameModeType.Default && mode != GameModeType.Pause) return true;

            UnitEntityData unit = OwnerOfCommands(commands);
            if (unit == null) return true; // not a unit we can name on the other machines

            bool isParty = false;
            foreach (UnitEntityData member in Game.Instance.Player.ControllableCharacters)
                if (ReferenceEquals(member, unit)) { isParty = true; break; }
            if (!isParty && OrderoriginPartySummon(unit, session)) isParty = true;   // design #436 step 7 (#445): the summoner's player decides

            // thread "confuse" (#218): the confusion controller's own forced order is the host's call, like any
            // order the rules force on a unit; the session sees it as a non-party order. Logs and records still name it a party order.
            bool forcedByConfusion = ConfuseHostDecides(unit, cmd, isParty);
            if (!forcedByConfusion && CampnoteHoldOrder(session, HostId(unit), isParty)) return false;   // thread "campnote" (#212): the host is camping
            CommandMsg described = Describe(unit, cmd);
            // Design #436: where the order came from (step 1, "orderorigin", log only) and, with "orderhost", the
            // host's call for the game's orders of a character the rules took over (step 3; folds in #428's rule).
            string originTag; OrderRoute route;
            OrderoriginDecide(unit, cmd, described != null && described.HostDecided, isParty, cmd.GetType().Name, out originTag, out route);
            if (route == OrderRoute.LocalOnly)   // step 5 (#443): a follow-up of an order this copy ran: run here, not sent
            {
                const string localVerdict = "run here: a follow-up of an order run here, not sent";
                TraceOrder(unit, Orderorigin.Typed(cmd.GetType().Name, originTag), localVerdict, isParty, true, described != null);
                BlackboxOrder(HostId(unit), cmd.GetType().Name, localVerdict, isParty, true, originTag);
                return true;
            }
            bool hostDecides = forcedByConfusion || route == OrderRoute.HostDecides;
            bool allowed = session.OnLocalCommand(HostId(unit), described, isParty && !hostDecides);
            TraceOrder(unit, Orderorigin.Typed(cmd.GetType().Name, originTag), session.LastVerdict, isParty, allowed, described != null);
            BlackboxOrder(HostId(unit), cmd.GetType().Name, session.LastVerdict, isParty, allowed, originTag);   // thread "blackbox"
            ClickfeelBegin(session, unit, cmd, described, isParty && !hostDecides, allowed);   // #472: click-to-start delay of this player's own orders
            if (!allowed) LocalRefuseOrder(HostId(unit), unit.CharacterName, unit, isParty && !hostDecides, session.LastVerdict);   // thread "localrefuse" (#38): silent for a forced order
            return allowed;
        }

        // ---------------------------------------------------------------- diagnostics

        int _sideChanges, _combatJoins, _combatLeaves;
        int _npcRun, _npcCancelled, _remoteOrders, _remoteFailed, _snapPos, _snapHp, _snapDeaths, _snapRevives, _buffAdds, _buffRemoves, _paired;
        /// <summary>Damage and healing results skipped on this machine because the host decides them. Counted by the hook.</summary>
        public static int OutcomesSkipped;
        /// <summary>#217: the game's auto-pause on damage skipped with them (it would read the skipped damage as 0). Counted by the hook.</summary>
        public static int AutopauseSkipped;
        float _statsTimer;
        // TraceFlags: src/Game/GameBridge.Flagsig.cs (issue #20).

        bool? _wasInGame;
        float _outSince = -1f, _outLineAt = -1f;

        /// <summary>src/Outofgame.cs. Game.Instance, .Player, .CurrentlyLoadedArea, .CurrentMode and LoadingProcess.Instance.IsLoadingInProcess,
        /// the members InGame already reads; each read in its own try (the game may be half made at the main menu).</summary>
        void OutofgameTick(bool inGame)
        {
            float now = Time.realtimeSinceStartup;
            if (inGame) { _outSince = -1f; _outLineAt = -1f; return; }
            if (_outSince < 0) _outSince = now;
            if (!Outofgame.Due(now - _outSince, _outLineAt < 0 ? -1f : now - _outLineAt)) return;
            _outLineAt = now;
            bool game = false, player = false, area = false, loading = false; string mode = null;
            try { game = Game.Instance != null; } catch (Exception) { }
            try { player = game && Game.Instance.Player != null; } catch (Exception) { }
            try { area = game && Game.Instance.CurrentlyLoadedArea != null; } catch (Exception) { }
            try { loading = LoadingProcess.Instance.IsLoadingInProcess; } catch (Exception) { }
            try { if (game) mode = Game.Instance.CurrentMode.ToString(); } catch (Exception) { }
            Log(Outofgame.Line(now - _outSince, game, player, area, loading, mode));
        }
        float _lastGameOverAsk = -100f;
        readonly Dictionary<string, string> _lastTrace = new Dictionary<string, string>();
        readonly Dictionary<string, float> _lastTraceAt = new Dictionary<string, float>();

        /// <summary>One line per order for party members (repeats within two seconds are folded); counts only for everyone else.</summary>
        void TraceOrder(UnitEntityData unit, string type, string verdict, bool isParty, bool allowed, bool sendable)
        {
            if (verdict == "no session") return;
            if (!isParty)
            {
                if (allowed) _npcRun++; else _npcCancelled++;
                Once("npc-" + type + "-" + verdict, "Non-party order " + type + " (first seen, on " + unit.CharacterName + "): " + verdict);
                return;
            }
            string line = type + ": " + verdict;
            string last;
            float at;
            float now = Time.realtimeSinceStartup;
            if (_lastTrace.TryGetValue(unit.UniqueId, out last) && last == line && _lastTraceAt.TryGetValue(unit.UniqueId, out at) && now - at < 2f) return;
            _lastTrace[unit.UniqueId] = line;
            _lastTraceAt[unit.UniqueId] = now;
            Log("Order for " + unit.CharacterName + " - " + line);
            _orderLog.Add(unit.UniqueId, line, now);   // #218 step 3: the bot's "last-order"
        }

        /// <summary>Called every frame: writes the environment once, area changes, and a summary line every five seconds when anything happened.</summary>
        readonly FailLog _gapFails = new FailLog(10);   // audit R3: the gap watchers can fail every frame
        public void Tick(float dt, Session session)
        {
            _fc = Framecost.Begin();   // thread "framecost": each part's time is one lap (src/Game/GameBridge.Framecost.cs)
            OrderScopes.FrameStart();   // design #436 step 2: no order scope outlives its frame
            LogfileTick();   // thread "logfile" (#153): buffered log lines reach the disk within a second
            LoadmemTick();   // #424
            try { LoadunloadTick(); } catch (Exception ex) { Once("loadunload-tick", "Co-op: the unused-asset unload after a load failed: " + ex.Message); }   // #1115, switch "loadunload"
            try { CensusTick(session); } catch (Exception ex) { Once("census-tick", "Co-op: census after a load failed: " + ex.Message); }   // #1115, switch "loadprobe"
            LeaveTick(); Framecost.Lap(FcLeave, ref _fc);
            try { SavecompatTick(session); } catch (Exception ex) { Once("savecompat-tick", "Co-op: the check of a loaded save's mod version failed: " + ex.Message); }   // thread "savecompat", before PlayersTick sends a loaded save on
            if (_mercBook.Count > 0 && session != null && session.Mode == SessionMode.Host) { int freed = _mercBook.ReleaseAbsent(id => session.Players.Any(pl => pl.Id == id)); if (freed > 0) Log("Mercenary: " + freed + " booked hire(s) released, the player left before the character was made"); }   // mercenary rule: a hire only booked is not kept for a player who left
            PrecheckTick(); Framecost.Lap(FcPrecheck, ref _fc);
            try { PlayreportTick(); } catch (Exception ex) { Once("playreport-tick", "Co-op: playtest report watcher failed: " + ex.Message); } Framecost.Lap(FcPlayreport, ref _fc);   // thread "playreport"
            try { TelemetryTick(session); } catch (Exception ex) { Once("telemetry-tick", "Co-op: telemetry lines failed: " + ex.Message); }   // thread "telemetry" (log only)
            try { RecoverTick(session); } catch (Exception ex) { Once("recover-tick", "Co-op: catch-up watcher failed: " + ex.Message); } Framecost.Lap(FcRecover, ref _fc);
            Framecost.Lap(FcOther, ref _fc);
            bool tsOn = TickSample.FrameStart(Framecost.Enabled);   // design stage 4: one frame in 16 times each notice tick below
            _ts = tsOn ? TickSample.Begin() : 0; try { ActivityTick(session); } catch (Exception ex) { Once("activity-tick", "Co-op: window and menu watcher failed: " + ex.Message); }   // thread "activity" (#55)
            if (tsOn) TickSample.End(TsActivity, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { WhopausedTick(session); } catch (Exception ex) { Once("whopaused-tick", "Co-op: who-paused line failed: " + ex.Message); }   // thread "whopaused" (#35)
            if (tsOn) TickSample.End(TsWhopaused, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { HoldslowTick(session); } catch (Exception ex) { Once("holdslow-tick", "Co-op: the hold-to-play key is not told to the others: " + ex.Message); }   // part "holdslow" (#380)
            if (tsOn) TickSample.End(TsHoldslow, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { TravelsaveTick(session); } catch (Exception ex) { Once("travelsave-tick", "Co-op: travel-save line failed: " + ex.Message); }   // thread "travelsave" (#187)
            if (tsOn) TickSample.End(TsTravelsave, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { AskjoinTick(session); } catch (Exception ex) { Once("askjoin-tick", "Co-op: the line about a player asking to join failed: " + ex.Message); }   // thread "askjoin" (#49)
            if (tsOn) TickSample.End(TsAskjoin, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { BothswitchTick(session); } catch (Exception ex) { Once("bothswitch-tick", "Co-op: the line about switches that differ between copies failed: " + ex.Message); }   // #394
            if (tsOn) TickSample.End(TsBothswitch, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { DoorTick(session); } catch (Exception ex) { Once("door-tick", "Co-op: the death's door mark is not sent or set: " + ex.Message); }   // thread "door" (#220)
            if (tsOn) TickSample.End(TsDoor, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { AbilTick(session); } catch (Exception ex) { Once("abil-tick", "Co-op: ability damage is not sent or set: " + ex.Message); }   // thread "abil" (#219)
            if (tsOn) TickSample.End(TsAbil, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { MaptravelTick(session); } catch (Exception ex) { Once("maptravel-tick", "Co-op: world-map travel notices failed: " + ex.Message); }   // thread "maptravel" (#149)
            if (tsOn) TickSample.End(TsMaptravel, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { CampnoteTick(session); } catch (Exception ex) { Once("campnote-tick", "Co-op: camp notices failed: " + ex.Message); }   // thread "campnote" (#212)
            if (tsOn) TickSample.End(TsCampnote, _ts);
            try { SummonlinkTick(session); } catch (Exception ex) { Once("summonlink-tick", "Co-op: summons and pets are not linked to their summoner or master: " + ex.Message); }   // src/Summonlink.cs
            _ts = tsOn ? TickSample.Begin() : 0; try { PartywatchTick(session); } catch (Exception ex) { Once("partywatch-tick", "Co-op: party change notices failed: " + ex.Message); }   // #311
            if (tsOn) TickSample.End(TsPartywatch, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { OwnlayoutTick(session); } catch (Exception ex) { Once("ownlayout-tick", "Co-op: own action bar layout is not put back: " + ex.Message); }   // #383
            if (tsOn) TickSample.End(TsOwnlayout, _ts);
            try { FightclockTick(); } catch (Exception ex) { Once("fightclock-tick", "Co-op: setting the game clock to the host's for a fight failed: " + ex.Message); }   // src/Fightclock.cs
            _ts = tsOn ? TickSample.Begin() : 0; try { CampunitsTick(); } catch (Exception ex) { Once("campunits-tick", "Co-op: making the host's camp attackers failed: " + ex.Message); }   // thread "campunits" (#211)
            if (tsOn) TickSample.End(TsCampunits, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { ScriptunitsTick(); } catch (Exception ex) { Once("scriptunits-tick", "Co-op: pairing or making the host's units from scripts failed: " + ex.Message); }   // thread "scriptunits" (#389)
            if (tsOn) TickSample.End(TsScriptunits, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { EncounterTick(); } catch (Exception ex) { Once("encounter-tick", "Co-op: following the host into a world-map encounter failed: " + ex.Message); }   // thread "encounter" (#210)
            if (tsOn) TickSample.End(TsEncounter, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { InspectTick(session); } catch (Exception ex) { Once("inspect-tick", "Co-op: monster knowledge is not sent or taken from the host: " + ex.Message); }   // issue #384
            if (tsOn) TickSample.End(TsInspect, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; SavebuffTick();   // issue #366: the save-branch depth is 0 between frames
            if (tsOn) TickSample.End(TsSavebuff, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { HealthtrigDrain(); } catch (Exception ex) { Once("healthtrig-drain", "Co-op: health triggers from the host are not run: " + ex.Message); }   // #433 step 6: the host's health and damage triggers, from the decision channel
            if (tsOn) TickSample.End(TsHealthtrigDrain, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { ZoneTick(); } catch (Exception ex) { Once("zone-tick", "Co-op: script zones do not follow the host: " + ex.Message); }   // switch "zonehost"
            if (tsOn) TickSample.End(TsZone, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { ArealistTick(session); } catch (Exception ex) { Once("arealist-tick", "Co-op: who is inside area effects does not follow the host: " + ex.Message); }   // part "areafollow" (#368)
            try { D20chanceTick(); } catch (Exception ex) { Once("d20chance-tick", "Co-op: d20 chance: a switched-off chance was not put back: " + ex.Message); }   // review L 654 (src/Game/GameBridge.D20chance.cs)
            try { ArearoundTick(session); } catch (Exception ex) { Once("arearound-tick", "Co-op: scripted rolls in area rounds: ended areas are not forgotten: " + ex.Message); }   // scripted rolls in area rounds (src/Arearound.cs)
            if (tsOn) TickSample.End(TsArealist, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { ProneTick(session); } catch (Exception ex) { Once("prone-tick", "Co-op: who is prone is not copied from the host: " + ex.Message); }   // part "prone" (#266)
            if (tsOn) TickSample.End(TsProne, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { MirrorTick(session); } catch (Exception ex) { Once("mirror-tick", "Co-op: mirror images are not copied from the host: " + ex.Message); }   // part "mirror" (#267)
            if (tsOn) TickSample.End(TsMirror, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { AttackrollTick(session); } catch (Exception ex) { Once("attackroll-tick", "Co-op: visible hold: " + ex.Message); }   // #369 / "visiblehold"
            if (tsOn) TickSample.End(TsAttackroll, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { WeatherTick(session); } catch (Exception ex) { Once("weather-tick", "Co-op: weather is not copied from the host: " + ex.Message); }   // thread "weather" (#213)
            if (tsOn) TickSample.End(TsWeather, _ts);
            try { AlignsyncTick(session); } catch (Exception ex) { Once("alignsync-tick", "Co-op: the alignment is not sent or taken from the host: " + ex.Message); }   // thread "alignsync" (src/Alignsync.cs)
            try { FactdataTick(session); } catch (Exception ex) { Once("factdata-tick", "Co-op: temporary hit points, pools and burn are not sent or taken from the host: " + ex.Message); }   // thread "factdata" (src/Factdata.cs)
            try { NeglsyncTick(session); } catch (Exception ex) { Once("neglsync-tick", "Co-op: negative levels are not sent or taken from the host: " + ex.Message); }   // thread "neglsync" (src/Neglsync.cs)
            _ts = tsOn ? TickSample.Begin() : 0; try { ScenesetsTick(session); } catch (Exception ex) { Once("scenesets-tick", "Co-op: area scenes do not follow the host: " + ex.Message); }   // thread "scenesets" (scan S1, S2, S11)
            if (tsOn) TickSample.End(TsScenesets, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { PartyxpTick(session); } catch (Exception ex) { Once("partyxp-tick", "Co-op: each character's experience is not sent or set: " + ex.Message); }   // #432
            if (tsOn) TickSample.End(TsPartyxp, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { StoryboxTick(session); } catch (Exception ex) { Once("storybox-tick", "Co-op: story boxes waiting for the host are not dropped: " + ex.Message); }   // issue #375
            if (tsOn) TickSample.End(TsStorybox, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { StealthTick(session); } catch (Exception ex) { Once("stealth-tick", "Co-op: stealth is not sent or set from the host: " + ex.Message); }   // thread "stealth" (#216)
            if (tsOn) TickSample.End(TsStealth, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; OnesidedTick();   // thread "onesided" (#194)
            if (tsOn) TickSample.End(TsOnesided, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { GearownerTick(session); } catch (Exception ex) { Once("gearowner-tick", "Co-op: whose-gear line failed: " + ex.Message); }   // thread "gearowner" (#147)
            if (tsOn) TickSample.End(TsGearowner, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { LocalRefuseTick(session); } catch (Exception ex) { Once("localrefuse-tick", "Co-op: refusals made here are not shown on screen: " + ex.Message); }   // thread "localrefuse" (#38)
            if (tsOn) TickSample.End(TsLocalRefuse, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { KingdomViewTick(session); } catch (Exception ex) { Once("kingdomview-tick", "Co-op: the kingdom screen's view-only line failed: " + ex.Message); }   // #269
            if (tsOn) TickSample.End(TsKingdomView, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { FeedbackLinesTick(); } catch (Exception ex) { Once("feedback-lines-tick", "Co-op: a line waiting for the screen was not shown: " + ex.Message); }   // #160
            if (tsOn) TickSample.End(TsFeedbackLines, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { TogglesTick(session, dt); } catch (Exception ex) { Once("toggles-tick", "Co-op: the host's toggle states are not sent: " + ex.Message); }   // run C
            if (tsOn) TickSample.End(TsToggles, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { SpellprepTick(session); } catch (Exception ex) { Once("spellprep-tick", "Co-op: spellprep: your prepared spells are not sent to the host: " + ex.Message); }   // thread "spellprep" (#198)
            if (tsOn) TickSample.End(TsSpellprep, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { CastfixTick(session); } catch (Exception ex) { Once("castfix-tick", "Co-op: casting: the watcher for the host's ability uses and spell slots failed: " + ex.Message); }   // thread "castfix" (#208)
            if (tsOn) TickSample.End(TsCastfix, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { FizzleTick(session); } catch (Exception ex) { Once("fizzle-tick", "Co-op: lost spells from the host: " + ex.Message); }   // thread "fizzle" (#324 item 3)
            if (tsOn) TickSample.End(TsFizzle, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { ClogTick(session); } catch (Exception ex) { Once("clog-tick", "Co-op: clog: the host's results are not sent to the others' combat log: " + ex.Message); }   // thread "clog" (#91)
            if (tsOn) TickSample.End(TsClog, _ts);
            _ts = tsOn ? TickSample.Begin() : 0; try { BotsavesTick(session, dt); } catch (Exception ex) { Once("botsaves-tick", "Co-op: test bot: the game-save and burst steps failed: " + ex.Message); }   // #354 F: nothing unless the bot asked
            if (tsOn) TickSample.End(TsBotsaves, _ts);
            try { NewgameTick(); } catch (Exception ex) { Once("newgame-tick", "Co-op: test bot: the new game's co-op save failed: " + ex.Message); }   // nothing unless "new-game" ran
            try { PresetstartTick(); } catch (Exception ex) { Once("presetstart-tick", "Co-op: test bot: fixture-preset's start from the main menu failed: " + ex.Message); }   // nothing unless fixture-preset waits (src/Presetstart.cs)
            Framecost.Lap(FcNotices, ref _fc);   // #156: the notice lines have their own slot
            bool inGame = InGame;
            try { TablesTick(); } catch (Exception ex) { Once("tables-tick", "Co-op: trimming the mod's own tables failed: " + ex.Message); }   // #156
            Framecost.Lap(FcOther, ref _fc);
            if (inGame) TraceFlags(); Framecost.Lap(FcTraceFlags, ref _fc);
            try { DlgmenuTick(session, inGame); } catch (Exception ex) { Once("dlgmenu-tick", "Co-op: conversation end watcher failed: " + ex.Message); } Framecost.Lap(FcDlgmenu, ref _fc);
            // A client that reached the game-over screen before the hook existed (or by a path it does not cover) cannot
            // play on from there: ask for the host's save, at most once a minute.
            // Not while the host's game is over too (run C, Showgameover.AskHostSave): that screen is the host's, shown here on purpose.
            if (inGame && Showgameover.AskHostSave(session.Mode == SessionMode.Client && session.Welcomed, Game.Instance.CurrentMode == GameModeType.GameOver, session.HostActivity, Time.realtimeSinceStartup - _lastGameOverAsk))
            {
                _lastGameOverAsk = Time.realtimeSinceStartup;
                Log("This copy is on the game-over screen while the host plays on; asking for the host's save");
                session.RequestResync(true, false, "gameover");
            }
            Framecost.Lap(FcOther, ref _fc);
#if !COOP_STUBS
            try { GapsTick(); } catch (Exception ex) { string l = _gapFails.Line("Gap watchers failed", ex, Time.realtimeSinceStartup); if (l != null) Log(l); } Framecost.Lap(FcGaps, ref _fc);
            try { SrWaitTick(); } catch (Exception ex) { Once("srwait-tick", "Co-op: spell effects waiting for the host failed: " + ex.Message); }   // switch "srwait"
            try { CastwaitTick(); } catch (Exception ex) { Once("castwait-tick", "Co-op: spell effects waiting for the host's verdict failed: " + ex.Message); }   // switch "castwait"
            try { PlayersTick(session); } catch (Exception ex) { PlayersSay("tick-failed", "player-action watchers failed: " + ex.Message); } Framecost.Lap(FcPlayers, ref _fc);
            try { LocalTick(dt); } catch (Exception ex) { LocalNote("local-tick", "Co-op: map-object and item watchers failed: " + ex.Message, 10f); } Framecost.Lap(FcLocal, ref _fc);
            try { VendorTick(); } catch (Exception ex) { VendorSay("tick-failed", "vendor stock watcher failed: " + ex.Message); } Framecost.Lap(FcVendor, ref _fc);
            try { PortraitsTick(session); } catch (Exception ex) { PortraitsSay("tick-failed", "portrait watchers failed: " + ex.Message); } Framecost.Lap(FcPortraits, ref _fc);
            try { StashTick(dt); } catch (Exception ex) { StashSay("tick", "stash and container watcher failed: " + ex.Message, false); } Framecost.Lap(FcStash, ref _fc);
            try { TurnsTick(); } catch (Exception ex) { TurnsNote("tick-failed", "Co-op: turn-based watchers failed: " + ex.Message); } Framecost.Lap(FcTurns, ref _fc);
            try { TrapsTick(dt); } catch (Exception ex) { LocalNote("traps-tick", "Co-op: trap effect watchers failed: " + ex.Message, 10f); } Framecost.Lap(FcTraps, ref _fc);
            try { SeenAfterSnapshot(); } catch (Exception) { }
            Framecost.Lap(FcOther, ref _fc);
            try { PartsTick(session); } catch (Exception ex) { PartsSay("tick-failed", "Co-op: area part watcher failed: " + ex.Message); } Framecost.Lap(FcParts, ref _fc);
            try { IronmanTick(session); } catch (Exception ex) { Once("ironman-tick", "Co-op: iron man check failed: " + ex.Message); }
            try { DlcsaveTick(session); } catch (Exception ex) { Once("dlcsave-tick", "Co-op: DLC comparison failed: " + ex.Message); } Framecost.Lap(FcDlcsave, ref _fc);
            try { AutonomyTick(); } catch (Exception ex) { Once("autonomy-tick", "Co-op: client-autonomy log failed: " + ex.Message); } Framecost.Lap(FcAutonomy, ref _fc);
            Framecost.Lap(FcOther, ref _fc);
            try { SpawnpaceTick(); } catch (Exception ex) { Once("spawnpace-tick", "Co-op: making the host's new units a few per frame failed: " + ex.Message); }   // #435
            Framecost.Lap(FcSpawnpace, ref _fc);
            try { EnterTick(); } catch (Exception) { }   // #235: a unit made for the host enters the area while paused too
            try { BotspawnTick(); } catch (Exception) { }   // test bot only (#179): nothing unless the bot spawned a unit
            try { LootTick(dt); } catch (Exception ex) { LootSay("tick", "loot list watcher failed: " + ex.Message); } Framecost.Lap(FcLoot, ref _fc);
            try { OrderwaitTick(); } catch (Exception ex) { Once("orderwait-tick", "Co-op: orders waiting for their target failed: " + ex.Message); }
            try { LootwinTick(dt); } catch (Exception ex) { LootwinSay("tick", "loot bag and loot window watcher failed: " + ex.Message); } Framecost.Lap(FcLootwin, ref _fc);
            try { JournalRefreshTick(); } catch (Exception ex) { Once("journal-tick", "Co-op: journal refresh failed: " + ex.Message); }   // #547
            try { ItemstateTick(dt); } catch (Exception ex) { Once("itemstate-tick", "Co-op: item state watcher failed: " + ex.Message); } Framecost.Lap(FcItemstate, ref _fc);
            try { StatehashTick(dt, session); } catch (Exception ex) { Once("statehash-tick", "Co-op: state hash failed (report only, nothing changed): " + ex.Message); } Framecost.Lap(FcStatehash, ref _fc);
#endif
            try { ClickfeelTick(session); } catch (Exception ex) { Once("clickfeel-tick", "Co-op: click-to-start measurement failed: " + ex.Message); }   // #472
            try { FeedbackTick(dt, session); } catch (Exception ex) { FeedbackSay("tick", "Co-op: position smoothing failed: " + ex.Message); } Framecost.Lap(FcFeedback, ref _fc);
            // Steps the host sent are only for a joined client: after Stop (or as host) they must not touch the game.
            if (session.Mode != SessionMode.Client) { DialogSpeakerFreeReset(); _dialogSteps.Clear(); _hostChecks.Clear(); ScriptForget(); if (_sceneTalk.WaitingCount > 0) _sceneTalk.Reset(); try { DlgspeakerTick(); } catch (Exception ex) { Once("dlgspeaker-tick", "Co-op: conversation speaker step failed: " + ex.Message); } }   // thread "dlgspeaker"
            else try { DialogTick(dt); } catch (Exception ex) { Log("Conversation step failed: " + ex); _dialogSteps.Clear(); }
            try { DialogfixTick(session); } catch (Exception ex) { Once("dialogfix-tick", "Co-op: dialog history correction failed: " + ex.Message); }   // switch "dialogfix"
            Framecost.Lap(FcDialog, ref _fc);
            try { TimeTick(session); } catch (Exception ex) { _clockSeenValid = false; TimeSay("clock-failed", "Co-op: game clock follow failed: " + ex.Message); } Framecost.Lap(FcTime, ref _fc);
            try { RngTick(session); } catch (Exception ex) { Once("rng-tick", "Co-op: RNG diagnostics failed (report only, nothing changed): " + ex.Message); } Framecost.Lap(FcRng, ref _fc);
            if (_wasInGame != inGame)
            {
                _wasInGame = inGame;
                Log(inGame ? "In game: area '" + AreaId + "', paused=" + Paused + ", mode=" + Game.Instance.CurrentMode : "Not in a game (menu or loading)");
            }
            OutofgameTick(inGame);   // src/Outofgame.cs: why, every 30 s while out of the game (PC fixtures job 2026-12-16-fixtures-r15)
            _statsTimer += dt;
            if (_statsTimer < 5f) return;
            _statsTimer = 0;
            int skipped = OutcomesSkipped; OutcomesSkipped = 0;
            int autoSkipped = AutopauseSkipped; AutopauseSkipped = 0;
            if (session.Mode != SessionMode.Offline && _npcRun + _npcCancelled + _remoteOrders + _remoteFailed + skipped + autoSkipped + _snapPos + _snapHp + _snapDeaths + _snapRevives + _buffAdds + _buffRemoves + _paired + _sideChanges + _combatJoins + _combatLeaves > 0)
                Log("Last 5s: non-party orders run=" + _npcRun + " cancelled=" + _npcCancelled + "; orders from others run=" + _remoteOrders + " failed=" + _remoteFailed +
                    "; damage/heal results left to host=" + skipped + " (auto-pause checks on them=" + autoSkipped + "); corrections from host: moved=" + _snapPos + " hp=" + _snapHp + " killed=" + _snapDeaths +
                    " revived=" + _snapRevives + " buffs +" + _buffAdds + "/-" + _buffRemoves + " sides=" + _sideChanges + " into combat=" + _combatJoins + " out of combat=" + _combatLeaves + "; summons paired=" + _paired);
            ScenariosAccumulate();   // totals for the test bot's metrics (scenarios part)
            _sideChanges = _combatJoins = _combatLeaves = 0;
            _npcRun = _npcCancelled = _remoteOrders = _remoteFailed = _snapPos = _snapHp = _snapDeaths = _snapRevives = _buffAdds = _buffRemoves = _paired = 0;
        }

        public void LogEnvironment(string modVersion)
        {
            Log("==== Kingmaker Co-op " + modVersion + ", protocol " + Protocol.Version + " ====");
            Log("Game " + GameVersion + ", Unity " + Application.unityVersion + ", " + SystemInfo.operatingSystem + ", process " + System.Diagnostics.Process.GetCurrentProcess().Id);
            Log("Unity Mod Manager " + UnityModManager.version + "; other mods: " + (OtherMods.Count == 0 ? "none" : string.Join(", ", OtherMods.ToArray())));
        }

        static string Fingerprint(IEnumerable<string> parts)
        {
            unchecked
            {
                uint h = 2166136261;
                foreach (string part in parts) { foreach (char c in part) { h ^= c; h *= 16777619; } h ^= 31; h *= 16777619; }
                return h.ToString("x8");
            }
        }

        public Dictionary<string, string> GetFlags()
        {
            var flags = new Dictionary<string, string>();
            foreach (var kv in Game.Instance.Player.UnlockableFlags.UnlockedFlags)
                if (kv.Key != null) flags[kv.Key.AssetGuid] = kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            DlcsaveFlagsHere(flags);   // client: host flags this game has no blueprint for count as matching
            return flags;
        }

        public int ApplyFlags(Dictionary<string, string> wanted)
        {
            var manager = Game.Instance.Player.UnlockableFlags;
            int changed = 0;
            List<string> copied = null, cleared = null;
            _flagsigApplies++;   // #155: what GetFlags adds for missing blueprints may change here
            DlcsaveBeginFlags();
            // Set what the host has...
            foreach (var kv in wanted)
            {
                var flag = DlcsaveFlag(kv.Key, kv.Value);   // null (said once) when this game has no such flag
                int value;
                if (flag == null || !int.TryParse(kv.Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out value)) continue;
                int have;
                bool unlocked = manager.UnlockedFlags.TryGetValue(flag, out have);
                if (unlocked && have == value) continue;
                FlagechoNoteCopy(kv.Key, unlocked ? have : 0, value);   // switch "flagecho": a raise this copy's own trigger may echo
                if (!unlocked) manager.Unlock(flag);
                if (manager.GetFlagValue(flag) != value) manager.SetFlagValue(flag, value);
                (copied ?? (copied = new List<string>())).Add(flag.name + "=" + value + (unlocked ? " (was " + have + ")" : " (was not set)"));
                changed++;
            }
            // ...and clear what only this copy has.
            foreach (var flag in manager.UnlockedFlags.Keys.ToList())
            {
                if (flag == null || wanted.ContainsKey(flag.AssetGuid)) continue;
                manager.Lock(flag);
                (cleared ?? (cleared = new List<string>())).Add(flag.name);
                changed++;
            }
            // One line per batch (#153): a join or a load with many differences logged one line per flag in one frame.
            string line = LogBatch.Line("Story flags copied from host", copied);
            if (line != null) Log(line);
            line = LogBatch.Line("Story flags cleared to match host", cleared);
            if (line != null) Log(line);
            return changed;
        }

        public Dictionary<string, string> GetDigest()
        {
            var d = new Dictionary<string, string>();
            Game game = Game.Instance;
            d["area"] = AreaId;
            d["paused"] = game.IsPaused.ToString();

            InventoryState inv = GetInventory();
            DlcsaveDigestItems(inv.Items);   // client: host items this game has no blueprint for count as matching
            d["gold"] = inv.Gold.ToString();
            d["xp"] = inv.Xp.ToString();
            d["items.kinds"] = inv.Items.Count.ToString();
            d["items.total"] = inv.Items.Values.Sum().ToString();
            d["items.print"] = QuietItemsPrint(inv.Items);   // #155: sorted and joined again only when the items changed

            AuditItemKeys(d);
            WeatherDigest(d);   // info.weather (#213)
            ScenesetsDigest(d);   // info.scenes (thread "scenesets")
            AuditUnitKeys(d);   // units.dead, units.inCombat, units.combatDamage, info.units.*

            // Story state: what cannot be patched piece by piece. A client that differs here asks for the host's save.
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            Player player = game.Player;
            d["story.chapter"] = player.Chapter.ToString();
            d["story.hours"] = game.TimeController.GameTime.TotalHours.ToString("0.00", invariant);
            d["story.levels"] = (PartyLevelSum - LevelUpsAwaitingHost()).ToString();
            d["story.party"] = Fingerprint(RealControllable(player).Select(u => u.UniqueId).OrderBy(x => x, StringComparer.Ordinal));
            d["story.roster"] = Fingerprint(RealAll(player).Select(u => Storyfix.RosterToken(u.UniqueId, OnLostList(player, u))).OrderBy(x => x, StringComparer.Ordinal));   // lost ones marked (#483)
            d["story.quests"] = QuietQuestsPrint(player.QuestBook);   // #155: listed and sorted again only when a quest or objective changed
            d["story.flags"] = FlagsigDigest(player.UnlockableFlags.UnlockedFlags);   // rebuilt only when the flags changed (issue #20)
#if !COOP_STUBS
            d["story.kingdom"] = KingdomPrint();
            MapkeyDigest(d);   // story.map (#214)
            RestdriftDigest(d);   // story.encounters, story.camp, story.compstories, info.vendors (thread "restdrift")
            PackdeathDigest(d);   // story.dungeon (fourth review pass O2): stage, delve, boon, vendor slots after pack deaths
            var kingdom = Kingmaker.Kingdom.KingdomState.Instance;
            d["info.kingdom.day"] = kingdom == null ? "" : kingdom.CurrentDay.ToString();   // shown in the report, never forces a load
            StashDigestKeys(d);
            PartsDigestKeys(d);   // areapart: the part this copy's lights are for (not a story key)
            InfluenceDigestKeys(d);   // info.companions.influence: report only (#548)
            RomanceDigestKeys(d);   // info.story.romance: report only (risk #26)
            ItemstateDigestKeys(d);   // items.state: charges, identified, non-removable per item (not a story key)
            CastcheckDigestKeys(d);   // info.party.<who>.res/slots/known: report only (thread "castcheck", #89)
            CombatcheckDigestKeys(d);   // info.areas, info.party.<who>.bufft/buffc/stealth: report only (thread "combatcheck", #368, #324, #216)
            NpccheckDigestKeys(d);   // info.npcs.out/side: other units hidden or switched sides, report only (game data scan row 5)
            ZonecheckDigestKeys(d);   // info.zones.off: script zones switched off, report only (blueprint scan S4)
            ObjcheckDigestKeys(d);   // info.objects.out/state, info.loot: broken objects, object states, containers, report only (weak-spot item 8)
            RuleswatchDigestKeys(d);   // info.rules: the difficulty options, report only (weak-spot item 9)
            DialoghistDigestKeys(d);   // info.dialog.*: cues seen, answers chosen, report only (blueprint scan S5)
            BuildcheckDigestKeys(d);   // info.party.<who>.build.*/temphp/nonlethal/cond/carry/weary, info.camp: report only (weak spots 6, 7, 14)
#endif

            AuditPartyKeys(d);   // party.<blueprint>.dead/level/pos/damage/buffs/equip, info.party.*
            return d;
        }

        /// <summary>Finds which unit a command queue belongs to, without touching private game fields.</summary>
        UnitEntityData OwnerOfCommands(UnitCommands commands)
        {
            string area = AreaId;
            if (area != _commandOwnersArea) { _commandOwners.Clear(); _commandOwnersArea = area; }

            UnitEntityData unit;
            if (_commandOwners.TryGetValue(commands, out unit)) return unit;

            foreach (UnitEntityData candidate in Game.Instance.State.Units)
                if (candidate.Commands != null) _commandOwners[candidate.Commands] = candidate;
            return _commandOwners.TryGetValue(commands, out unit) ? unit : null;
        }

        CommandMsg Describe(UnitEntityData unit, UnitCommand cmd)
        {
            var msg = new CommandMsg { UnitId = HostId(unit) };

            if (cmd is UnitMoveTo)
            {
                msg.Kind = CommandKind.Move;
                SetPoint(msg, cmd.Target.Point);
                msg.ApproachRadius = cmd.ApproachRadius;
                return msg;
            }

            if (cmd is UnitAttack)
            {
                if (cmd.TargetUnit == null) return null;
                msg.Kind = CommandKind.Attack;
                msg.TargetUnitId = HostId(cmd.TargetUnit);
                return msg;
            }

            var use = cmd as UnitUseAbility;
            if (use != null && use.Spell != null)
            {
                msg.Kind = CommandKind.Ability;
                msg.AbilityGuid = use.Spell.Blueprint.AssetGuid;
                msg.SpellbookGuid = use.Spell.Spellbook != null ? use.Spell.Spellbook.Blueprint.AssetGuid : "";
#if !COOP_STUBS
                msg.SpellbookGuid = SpellcastField(use.Spell, msg.SpellbookGuid);   // thread "spellcast" (#163): metamagic travels in a "spell:" tag; a plain cast is unchanged
                if (msg.SpellbookGuid == "") msg.SpellbookGuid = ItemTag(unit, use.Spell);
#endif
                if (cmd.Target != null && cmd.Target.Unit != null) msg.TargetUnitId = HostId(cmd.Target.Unit);
                else if (cmd.Target != null) SetPoint(msg, cmd.Target.Point);
                return msg;
            }

            var interact = cmd as UnitInteractWithObject;
            if (interact != null && interact.Interaction != null)
            {
                // Doors, levers, chests: named by where they stand, which is the same on every machine.
                msg.Kind = CommandKind.Interact;
                SetPoint(msg, interact.Interaction.transform.position);
#if !COOP_STUBS
                msg.AbilityGuid = InteractionTag(interact.Interaction);   // unused for this kind; lets the host pick the same component
#endif
                return msg;
            }

            var talk = cmd as UnitInteractWithUnit;
            if (talk != null && talk.Target != null)
            {
                // Talking to someone: the host's copy of the character walks up and starts the conversation for everyone.
                msg.Kind = CommandKind.InteractUnit;
                msg.TargetUnitId = HostId(talk.Target);
                return msg;
            }

            var loot = cmd as UnitLootUnit;
            if (loot != null && loot.Target != null)
            {
                msg.Kind = CommandKind.LootUnit;
                msg.TargetUnitId = HostId(loot.Target);
                return msg;
            }

            var activate = cmd as UnitActivateAbility;
            if (activate != null && activate.Ability != null)
            {
                msg.Kind = CommandKind.ActivateAbility;
                msg.AbilityGuid = activate.Ability.Blueprint.AssetGuid;
                return msg;
            }

            var switchSet = cmd as UnitSwitchHandEquipmentSet;
            if (switchSet != null)
            {
                msg.Kind = CommandKind.SwitchWeaponSet;
                msg.Index = switchSet.HandEquipmentSetIndex;
                return msg;
            }

            // Forced by the rules: only the host starts these (see CommandKind).
            var aoo = cmd as UnitAttackOfOpportunity;
            if (aoo != null && aoo.Target != null)
            {
                msg.Kind = CommandKind.AttackOfOpportunity;
                msg.TargetUnitId = HostId(aoo.Target);
                return msg;
            }
            var flee = cmd as UnitRunAway;
            if (flee != null)
            {
                msg.Kind = CommandKind.RunAway;
                SetPoint(msg, flee.Target);
                return msg;
            }
            if (cmd is UnitSelfHarm) { msg.Kind = CommandKind.SelfHarm; return msg; }
            if (cmd is UnitDoNothing) { msg.Kind = CommandKind.DoNothing; return msg; }

            // Not synced: talking to someone, following, area exits, camping, scripted paths. Host only.
            return null;
        }

        static void SetPoint(CommandMsg msg, Vector3 p)
        {
            msg.HasPoint = true;
            msg.X = p.x; msg.Y = p.y; msg.Z = p.z;
        }

        // ---------------------------------------------------------------- incoming orders

        public void Execute(CommandMsg msg)
        {
            UnitEntityData unit = FindUnit(msg.UnitId);
            if (unit == null) { _remoteFailed++; Once("unknown-unit-" + msg.UnitId, "Order " + msg.Kind + " for unknown unit " + msg.UnitId + " (are both players on the same save?)"); FeedbackRefuse(msg, "that character is not in the host's game (are you both on the same save?)", false); return; }
#if !COOP_STUBS
            // #308: a cutscene playing on the host holds this character, or has locked the controls: do not interrupt
            // it with another player's order (UnitCommands.Run does not check). GetControllingPlayer is null-safe on the
            // unit's CutceneControlledUnit field (2.1.7b IL). Rule and wording: LocalRefusals.SceneHoldWhy.
            if (Session != null && Session.Mode == SessionMode.Host)
            {
                bool held = CutsceneControlledUnit.GetControllingPlayer(unit) != null;
                string sceneWhy = LocalRefusals.SceneHoldWhy(unit.CharacterName, held, Game.Instance.CutsceneLock, msg.Kind);
                if (sceneWhy != null)
                {
                    _remoteFailed++;
                    string line = "refused " + msg.Kind + ": " + (held ? "a cutscene holds it" : "a cutscene has locked the controls");
                    string last; float at; float now = Time.realtimeSinceStartup;
                    if (!(_lastTrace.TryGetValue(unit.UniqueId, out last) && last == line && _lastTraceAt.TryGetValue(unit.UniqueId, out at) && now - at < 2f))
                    {
                        _lastTrace[unit.UniqueId] = line; _lastTraceAt[unit.UniqueId] = now;
                        Log("Order for " + unit.CharacterName + " from " + Session.PlayerName(Session.OwnerOf(msg.UnitId)) + " - " + line);
                    }
                    FeedbackRefuse(msg, sceneWhy, true);
                    return;
                }
                // Full suite 2026-12-09 (companion-away): a character the host's rules hold out of anyone's control
                // (PreventDirectControl retained by a scene; confusion's forced rounds keep their own rule, #428) took a
                // joined player's order, because UnitCommands.Run does not check the hold. Switch "orderhost" (design #436
                // step 3: control the rules took away is the host's). Rule and wording: LocalRefusals.ControlHoldWhy.
                bool controlHeld = FeatureSwitches.On(FeatureSwitches.OrderHost) && unit.PreventDirectControl != null && unit.PreventDirectControl.Count > 0 && !ConfuseHas(unit);
                string holdWhy = LocalRefusals.ControlHoldWhy(unit.CharacterName, controlHeld, msg.Kind);
                if (holdWhy != null)
                {
                    _remoteFailed++;
                    Once("controlhold-" + unit.UniqueId, "Order for " + unit.CharacterName + " from " + Session.PlayerName(Session.OwnerOf(msg.UnitId)) + " - refused " + msg.Kind + ": the host's rules hold this character (PreventDirectControl " + unit.PreventDirectControl.Count + ")");
                    FeedbackRefuse(msg, holdWhy, true);
                    return;
                }
            }
            if (Stophold.IsStopOrHold(msg.Kind)) { StopholdExecute(unit, msg); return; }   // #377: no UnitCommand to run
#endif

            var point = new Vector3(msg.X, msg.Y, msg.Z);
            UnitEntityData target = string.IsNullOrEmpty(msg.TargetUnitId) ? null : FindUnit(msg.TargetUnitId);
            if (OrderwaitHolds(msg, unit, target)) return;   // thread "orderwait": its target is not in this copy's area yet
            UnitCommand cmd = null;

            switch (msg.Kind)
            {
                case CommandKind.Move:
                    cmd = new UnitMoveTo(point, msg.ApproachRadius);
                    break;

                case CommandKind.Attack:
                    if (target != null) cmd = new UnitAttack(target);
                    break;

                case CommandKind.Ability:
                    AbilityData ability = FindAbility(unit, msg.AbilityGuid, msg.SpellbookGuid);
                    if (ability == null) { Log(unit.CharacterName + ": could not find ability " + msg.AbilityGuid); FeedbackRefuse(msg, SpellcastRefusal(unit, msg.AbilityGuid) ?? unit.CharacterName + " cannot do that on the host (that spell or ability is not there, or used up)", true); return; }
                    if (target != null) cmd = new UnitUseAbility(ability, new TargetWrapper(target));
                    else if (msg.HasPoint) cmd = new UnitUseAbility(ability, new TargetWrapper(point, unit.Orientation));
                    break;
            }
            switch (msg.Kind)
            {
                case CommandKind.LootUnit:
                    if (target != null) cmd = new UnitLootUnit(target);
                    break;
                case CommandKind.InteractUnit:
                    if (target != null) cmd = new UnitInteractWithUnit(target);
                    break;
                case CommandKind.ActivateAbility:
                    if (TogglesSkipOrder(unit)) return;   // #14: the player's "toggles.set" switches it here
                    foreach (var toggle in unit.Descriptor.ActivatableAbilities.Enumerable)
                        if (toggle.Blueprint.AssetGuid == msg.AbilityGuid) { cmd = new UnitActivateAbility(toggle); break; }
                    if (cmd == null) Log(unit.CharacterName + ": could not find toggle " + msg.AbilityGuid);
                    break;
                case CommandKind.SwitchWeaponSet:
                    cmd = new UnitSwitchHandEquipmentSet(msg.Index);
                    break;
                case CommandKind.AttackOfOpportunity:
                    if (target != null) cmd = new UnitAttackOfOpportunity(target);
                    break;
                case CommandKind.RunAway:
                    if (msg.HasPoint) cmd = new UnitRunAway(point);
                    break;
                case CommandKind.SelfHarm:
                    cmd = new UnitSelfHarm();
                    break;
                case CommandKind.DoNothing:
                    cmd = new UnitDoNothing();
                    break;
            }

            if (msg.Kind == CommandKind.Interact && msg.HasPoint)
            {
                InteractionComponent best = null;
                float bestDistance = InteractMatchRadius;
#if !COOP_STUBS
                best = IdsFindInteraction(msg.AbilityGuid);   // the very component, or the same map object, by id
                if (best != null) bestDistance = Vector3.Distance(best.transform.position, point);
#endif
                if (best == null)
                {
                    foreach (InteractionComponent candidate in UnityEngine.Object.FindObjectsOfType<InteractionComponent>())
                    {
                        if (candidate == null || !candidate.isActiveAndEnabled) continue;
                        float distance = Vector3.Distance(candidate.transform.position, point);
                        if (distance <= bestDistance) { best = candidate; bestDistance = distance; }
                    }
                    if (best != null) IdsUsedPosition("interact", msg.AbilityGuid, best.name, bestDistance);
                }
                if (best == null) { _remoteFailed++; FeedbackRefuse(msg, "nothing to use there on the host (it is gone, already used, or not in the same place)", true); Log(unit.CharacterName + ": nothing to interact with within " + InteractMatchRadius + " m of the sent position (" + msg.X.ToString("0.0") + ", " + msg.Y.ToString("0.0") + ", " + msg.Z.ToString("0.0") + ")"); return; }
                Log(unit.CharacterName + ": interacting with '" + best.name + "' (" + bestDistance.ToString("0.0") + " m from the sent position)");
                cmd = new UnitInteractWithObject(best);
            }
            if (cmd == null)
            {
                _remoteFailed++;
                Log("Could not rebuild order " + msg.Kind + " for " + unit.CharacterName + (string.IsNullOrEmpty(msg.TargetUnitId) ? "" : " (target " + msg.TargetUnitId + (target == null ? " not found here" : " found") + ")"));
                FeedbackRefuse(msg, FeedbackWhyNotRebuilt(msg, target), true);
                return;
            }

            _remoteOrders++;
            if (Game.Instance.Player.ControllableCharacters.Contains(unit))
            {
                string line = "from another player: " + msg.Kind;
                string last; float at; float now = Time.realtimeSinceStartup;
                if (!(_lastTrace.TryGetValue(unit.UniqueId, out last) && last == line && _lastTraceAt.TryGetValue(unit.UniqueId, out at) && now - at < 2f))
                {
                    _lastTrace[unit.UniqueId] = line; _lastTraceAt[unit.UniqueId] = now;
                    Log("Order for " + unit.CharacterName + " - " + line);
                }
            }

            FeedbackCheckOrder(msg, unit, target, cmd);   // tells the player when it will come to nothing; runs it all the same
            ApplyingRemote = true;
            try { RemoteRun(unit, cmd); }   // keeps an earlier remote order the game queued (src/Game/GameBridge.Remotequeue.cs)
            finally { ApplyingRemote = false; }
        }

        static AbilityData FindAbility(UnitEntityData unit, string abilityGuid, string spellbookGuid)
        {
#if !COOP_STUBS
            if (IsItemTag(spellbookGuid)) return FindItemAbility(unit, abilityGuid, spellbookGuid);
            { AbilityData tagged; if (SpellcastFind(unit, abilityGuid, ref spellbookGuid, out tagged)) return tagged; }   // thread "spellcast" (#163)
#endif
            if (string.IsNullOrEmpty(spellbookGuid))
            {
                foreach (Ability fact in unit.Descriptor.Abilities.Enumerable)
                    if (fact.Blueprint.AssetGuid == abilityGuid) return fact.Data;
                return null;
            }

            foreach (Spellbook book in unit.Descriptor.Spellbooks)
            {
                if (book.Blueprint.AssetGuid != spellbookGuid) continue;
                for (int level = 0; level <= 9; level++)
                    foreach (AbilityData known in book.GetKnownSpells(level))
                        if (known.Blueprint.AssetGuid == abilityGuid)
                            return new AbilityData(known.Blueprint, book);
            }
            return null;
        }

        string HostId(UnitEntityData unit)
        {
            string hostId;
            return _aliasToHost.TryGetValue(unit.UniqueId, out hostId) ? hostId : unit.UniqueId;
        }

        UnitEntityData FindUnit(string uniqueId)
        {
            UnitEntityData paired;
            if (_aliasToLocal.TryGetValue(uniqueId, out paired)) return paired;
            foreach (UnitEntityData unit in Game.Instance.State.Units)
                if (unit.UniqueId == uniqueId) return unit;
            return null;
        }

        // ---------------------------------------------------------------- host corrections

        public List<UnitSnapshot> Snapshot()
        {
            var party = new HashSet<UnitEntityData>(Game.Instance.Player.ControllableCharacters);
            TimeSpan now = Game.Instance.TimeController.GameTime;
            var result = new List<UnitSnapshot>();

            foreach (UnitEntityData unit in Game.Instance.State.Units)
            {
              // audit 2026-12-08 R4: one unit that throws (a missing blueprint) is left out of this snapshot, not every unit after it
              try
              {
                if (!unit.IsInGame) continue;
                Vector3 p = unit.Position;
                var snap = new UnitSnapshot
                {
                    UnitId = unit.UniqueId, X = p.x, Y = p.y, Z = p.z,
                    Damage = unit.Damage,
                    Dead = unit.Descriptor.State.IsDead,
                    FinallyDead = unit.Descriptor.State.IsDead && unit.Descriptor.State.IsFinallyDead
                };
                if (unit.IsInCombat || unit.IsPlayerFaction || _recoverFull) snap.BlueprintGuid = unit.Blueprint.AssetGuid;
                // Who is fighting, and on which side, is often decided by a conversation or script that only ran on
                // the host. Send it, so the others see the same fight.
                snap.InCombat = unit.IsInCombat;
                // faction-swap (PC rerun q886x009, 2026-12-09): a side changed back OUT of combat was never sent, so the joined
                // copy kept the unit in Mobs ("info.npcs.side: host=0 here=1") and cancelled its owner's orders as "control lost".
                // Also sent for player-faction units and for any unit not on its blueprint's side, so a switch back is seen.
                // ch5-bard-defection (q886): a side changed out of combat back to the blueprint's was still not sent; once a
                // unit's side has been sent it is sent from then on (src/Sidesend.cs).
                if (unit.Descriptor.Faction != null && Sidesend.Send(snap.InCombat, _recoverFull, unit.IsPlayerFaction,
                        unit.Descriptor.Faction != unit.Blueprint.Faction, _sideSent.Contains(unit.UniqueId)))
                {
                    snap.FactionGuid = unit.Descriptor.Faction.AssetGuid;
                    _sideSent.Add(unit.UniqueId);
                }
                CaptureAttackFactions(unit, snap);

                // Buffs only for units that matter right now, to keep the message small.
                if (SyncBuffs && !snap.Dead && (unit.IsInCombat || party.Contains(unit) || _recoverFull))
                {
                    snap.HasBuffs = true;
                    foreach (Buff buff in unit.Descriptor.Buffs.Enumerable)
                    {
                        if (SkipBuff(buff.Blueprint)) continue;   // AI-only: each copy's own enemy brain keeps its own
                        float left = buff.EndTime == TimeSpan.MaxValue ? -1f : (float)(buff.EndTime - now).TotalSeconds;
                        if (snap.Buffs.Count < 200) { snap.Buffs.Add(new BuffSnapshot { Guid = buff.Blueprint.AssetGuid, SecondsLeft = left }); BuffparamsNote(snap.UnitId, buff); }   // #366
                    }
                }
                result.Add(snap);
              }
              catch (Exception ex) { string uid = null; try { uid = unit.UniqueId; } catch (Exception) { } Once("snap-unit-" + (uid ?? "?"), "Co-op: unit " + (uid ?? "?") + " left out of the snapshot (it could not be read): " + ex.Message); }
            }
            FeedbackAddVelocities(result);
            MotionAddIntents(result, party);   // thread "motion" (#452): host-run units' move intent, switch on
            FacingAdd(result);   // thread "facing" (#324 item 5): standing units' orientation, switch on
            BuffparamsFlush();   // #366: the caster level, DC and spell level of the buffs listed above
            return result;
        }

        readonly Dictionary<string, float> _lastLifeChange = new Dictionary<string, float>();
        readonly HashSet<string> _sideSent = new HashSet<string>();   // units whose side the host has sent once (src/Sidesend.cs)
        bool _aiNoteLogged;

        /// <summary>At most one kill and one revival per unit every five seconds: the game may take a while (or a pause) to
        /// settle it. Kills and revivals are throttled apart (Partywipe.LifeChangeKey): the host raising a unit just killed is not a repeat.</summary>
        bool LifeChangeDue(string unitId, bool revive)
        {
            string key = Partywipe.LifeChangeKey(unitId, revive);
            float last, now = Time.realtimeSinceStartup;
            if (_lastLifeChange.TryGetValue(key, out last) && now - last < 5f) return false;
            _lastLifeChange[key] = now;
            return true;
        }

        public void ApplySnapshot(List<UnitSnapshot> units)
        {
            var local = new Dictionary<string, UnitEntityData>();
            foreach (UnitEntityData unit in Game.Instance.State.Units) local[unit.UniqueId] = unit;

            PairSummons(units, local);
            AuditNoteHostUnits(units);
            try { HostgoneLook(units, local); } catch (Exception ex) { Once("hostgone-look", "Co-op: following units the host's game took out failed: " + ex.Message); }   // boss-leaves

            var stillPending = new HashSet<string>();

            foreach (UnitSnapshot s in units)
            {
              // audit 2026-12-08 R4: one unit that throws is skipped (its pending checks kept), not every unit after it and the rest of the frame
              try
              {
                UnitEntityData unit;
                if (!_aliasToLocal.TryGetValue(s.UnitId, out unit) && !local.TryGetValue(s.UnitId, out unit)) continue;
                if (!unit.IsInGame) continue;

                bool localDead = unit.Descriptor.State.IsDead;
                if (localDead)
                {
                    if (s.Dead)
                    {
                        // Dead on both; a party member dead for good on the host must be so here too, or the game
                        // stands it up after the fight and the next correction knocks it down again, over and over.
                        if (s.FinallyDead && !unit.Descriptor.State.IsFinallyDead && LifeChangeDue(s.UnitId, false))
                        {
                            unit.GiveExperienceOnDeath = false;
                            Kingmaker.Designers.GameHelper.KillUnit(unit, null, false);   // awake: a party member, never asleep in the fog of war
                            Log("Made " + unit.CharacterName + " dead for good to match the host");
                        }
                        continue;
                    }
                    // Dead here, alive for the host: bring it back once the difference has lasted two corrections.
                    string key = s.UnitId + "|revive";
                    bool lasted = _pendingBuffChanges.Contains(key);
                    // gap 2: the rule is in src/Partywipe.cs. A throttled revival stays pending, so it goes at the first
                    // correction the throttle allows instead of starting its two corrections again.
                    if (Partywipe.ReviveGate(lasted, lasted && LifeChangeDue(s.UnitId, true)) != Partywipe.Gate.Go) { stillPending.Add(key); continue; }
                    bool doorBefore = DoorBeforeRevive(unit);   // thread "door" (#220): Resurrect wipes the death's door mark
                    try
                    {
                        unit.Descriptor.Resurrect(0f, false);
                        unit.Damage = HpgapDamage(unit, s);   // switch "hpgap": not straight back to dead when this copy's maximum is lower
                        // The game settles life states on its next tick, which does not run while paused (a fight
                        // pauses the game when it starts). Set it now, or the next correction finds it still dead.
                        if (unit.HPLeft > 0) unit.Descriptor.State.LifeState = UnitLifeState.Conscious;
                        _snapRevives++;
                        Log("Revived " + unit.CharacterName + " to match the host" + (unit.Descriptor.State.IsDead ? " (still dead here: will retry)" : ""));
                    }
                    catch (Exception ex)
                    {
                        // Seen when the whole party was down on a client: Resurrect touches the unit's view and can throw.
                        // Do its essential part directly.
                        try
                        {
                            var state = unit.Descriptor.State;
                            state.MarkedForDeath = false; state.ForceKill = false; state.IsFinallyDead = false;
                            unit.Damage = HpgapDamage(unit, s);
                            if (unit.HPLeft > 0) state.LifeState = UnitLifeState.Conscious;
                            _snapRevives++;
                            Once("revive-fallback", "Revived " + unit.CharacterName + " by setting its state directly (the game's own revive failed: " + ex.Message + ")");
                        }
                        catch (Exception ex2) { Log("Could not revive " + unit.CharacterName + ": " + ex.Message + " / " + ex2.Message); }
                    }
                    DoorAfterRevive(unit, s.UnitId, doorBefore);   // thread "door" (#220): after either path (Resurrect can throw after the wipe)
                    continue;
                }

                MotionApply(unit, s, local);   // thread "motion" (#452): walk a host-run unit by the host's intent (switch motion)
                VholdKillAnswer(unit, s.Dead, SyncBuffs && s.HasBuffs);   // "visiblehold": a death rolled here waits for this answer

                var hostPos = new Vector3(s.X, s.Y, s.Z);
                float tolerance = ClickfeelTolerance(unit, s, PositionToleranceFor(unit, s.UnitId));   // #472: own units: host position noted; wider while the host still walks it (switch clickfeel)
                if (!FeedbackSmooth(unit, s, hostPos, tolerance) && (unit.Position - hostPos).magnitude > tolerance && Guard.Allow("pos.teleport", s.UnitId))
                {
                    // Same two lines the game's own teleport effects use.
                    unit.CombatState.PreventAttacksOfOpporunityNextFrame = true;
                    SeenNoteOwnMoved(unit, unit.Position, hostPos);
                    unit.Position = hostPos;
                    _snapPos++;
                    ClickfeelJumped(s.UnitId);   // #472
                }
                FacingApply(unit, s);   // thread "facing" (#324 item 5): turn a standing unit to the host's facing (switch facing)

                // The host's hit points are the truth: this machine no longer applies damage or healing itself.
                // Switch "hpgap": never past this copy's death for a creature the host has alive (src/Hpgap.cs).
                int damageHere = HpgapDamage(unit, s);
                if (unit.Damage != damageHere)
                {
                    // Damage from the host can kill a unit here on the game's next tick, and the game would then give
                    // experience for it a second time. Experience comes from the host's totals instead.
                    if (!unit.IsPlayerFaction) unit.GiveExperienceOnDeath = false;
                    TelemetryHpFix(unit, s.UnitId, s.Damage, damageHere);   // thread "telemetry": first per unit per fight, with this copy's max HP
                    unit.Damage = damageHere; _snapHp++;
                }

                if (s.Dead)
                {
                    // The host's damage total normally kills the unit on the next tick. If it is still
                    // standing one correction later (death effect, different stats), push it over.
                    string key = s.UnitId + "|dead";
                    if (_pendingBuffChanges.Contains(key) && LifeChangeDue(s.UnitId, false))
                    {
                        // The game's own ways, decided on its next tick: dead for good, or dead by the normal rules.
                        // Raising the damage instead cannot kill a regenerating unit, and leaves odd numbers behind.
                        // Experience was given on the host; do not give it twice.
                        unit.GiveExperienceOnDeath = false;
                        if (s.FinallyDead || !unit.IsPlayerFaction) Kingmaker.Designers.GameHelper.KillUnit(unit, null, false);   // awake: sleepdeath wakes it below (Pausedeath.WakeToDie)
                        else unit.Descriptor.State.MarkedForDeath = true;
                        // #450: both of those are settled on the game's next unpaused tick. While paused (a kill the host
                        // made paused, or the host's auto-pause came first) the unit would stand and fight on here until
                        // someone unpauses: dead now, as the host has it; the tick still runs the game's death.
                        // Sleepdeath: the game's life controller ticks only awake units, and a unit in the fog of war,
                        // out of combat and without orders is asleep, so the kill above would wait until the party comes
                        // near (seen 2026-12-08: four vandals stayed alive here after the host's save). Wake it briefly
                        // so the game's own tick runs the death, and set it dead now like a paused one.
                        bool sleepOn = FeatureSwitches.On(FeatureSwitches.SleepDeath);
                        bool asleep = unit.IsSleeping;
                        if (Pausedeath.WakeToDie(sleepOn, asleep)) unit.AwakeTimer = Math.Max(unit.AwakeTimer, 2f);
                        bool now = Pausedeath.DeadNow(FeatureSwitches.On(FeatureSwitches.PauseDeath), Game.Instance.IsPaused, sleepOn, asleep, unit.IsPlayerFaction);
                        if (now)
                        {
                            unit.Descriptor.State.LifeState = UnitLifeState.Dead;
                            if (unit.IsInCombat) unit.LeaveCombat();
                        }
                        _snapDeaths++;
                        Log("Killed " + unit.CharacterName + " to match the host (dead there" + (s.FinallyDead ? " for good" : "") + ", alive here" + (now ? (asleep && !Game.Instance.IsPaused ? "; woken and set dead at once: it is asleep here" : "; set dead at once: the game is paused") : asleep ? "; woken: it was asleep here" : "") + ")");
                    }
                    else stillPending.Add(key);
                    continue;
                }

                RoundsaveNote(unit.UniqueId, SyncBuffs && s.HasBuffs);   // part "roundsave" (#365): what the corrections carry for this unit
                MatchCombat(unit, s, stillPending);
                MatchAttackFactions(unit, s, stillPending);

                if (SyncBuffs && s.HasBuffs) MatchBuffs(unit, s, stillPending);
              }
              catch (Exception ex)
              {
                  string prefix = s.UnitId + "|";
                  foreach (string k in _pendingBuffChanges) if (k.StartsWith(prefix, StringComparison.Ordinal)) stillPending.Add(k);
                  Once("apply-unit-" + s.UnitId, "Co-op: the host's correction for unit " + s.UnitId + " could not be applied: " + ex.Message);
              }
            }

            _pendingBuffChanges = stillPending;
        }

        /// <summary>
        /// Puts the unit on the same side and in or out of combat as on the host. Joining is immediate;
        /// leaving waits for two corrections in a row, so a unit is not pulled out of a fight by one late message.
        /// </summary>
        readonly CombatEntry _combatEntry = new CombatEntry();

        void MatchCombat(UnitEntityData unit, UnitSnapshot s, HashSet<string> stillPending)
        {
            try
            {
                if (s.FactionGuid != "" && (unit.Descriptor.Faction == null || unit.Descriptor.Faction.AssetGuid != s.FactionGuid))
                {
                    var faction = ResourcesLibrary.TryGetBlueprint<Kingmaker.Blueprints.BlueprintFaction>(s.FactionGuid);
                    if (faction != null)
                    {
                        Log(unit.CharacterName + ": side changed to " + faction.name + " to match the host (was " + (unit.Descriptor.Faction != null ? unit.Descriptor.Faction.name : "none") + ")");
                        unit.Descriptor.SwitchFactions(faction, false);
                        _sideChanges++;
                    }
                }

                CombatcheckLeave(unit, s.UnitId, s.InCombat);   // #324 item 2, report only: this copy left a fight the host is still in
                // Thread "combatentry" (src/Combatentry.cs): join at once; leave after two corrections, or, for a fight this
                // copy started on its own before the host's "in combat" could arrive, after a network grace.
                bool on = FeatureSwitches.On(FeatureSwitches.CombatEntry);
                double grace = on && Session != null ? Session.HostWait("combat", CombatEntry.BaseGrace, CombatEntry.MaxGrace) : CombatEntry.BaseGrace;
                int held = _combatEntry.Held;
                CombatEntry.Act act = _combatEntry.Decide(s.UnitId, s.InCombat, unit.IsInCombat, UnityEngine.Time.realtimeSinceStartup, grace, on);
                if (_combatEntry.Held > held && (_combatEntry.Held <= 10 || _combatEntry.Held % 100 == 0))
                    Log("Co-op: " + unit.CharacterName + " is in a fight on this copy that the host has not reported yet; kept for up to " + grace.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s (" + _combatEntry.Held + " this session)");
                if (act == CombatEntry.Act.Join)
                {
                    unit.JoinCombat();
                    _combatJoins++;
                    Once("join-" + unit.UniqueId, unit.CharacterName + ": put into combat to match the host (first time for this unit)");
                }
                else if (act == CombatEntry.Act.Leave)
                {
                    unit.LeaveCombat();
                    _combatLeaves++;
                }
            }
            catch (Exception ex) { Once("combat-" + unit.UniqueId, "Could not match combat state of " + unit.CharacterName + ": " + ex); }
        }

        // ---------------------------------------------------------------- A. who attacks whom (attack factions)
        //
        // UnitEntityData.IsEnemy(other) = Group.IsEnemy(other.Group), true when either group's cached attack-faction
        // list holds a faction present in the other group's faction set (or an AlwaysEnemy faction). The cache is the
        // union of the members' Descriptor.AttackFactions; it is rebuilt on UnitGroupsController.Tick for groups
        // whose member raised IUnitChangeAttackFactionsHandler (UnitAttackFactions.Add/UnionWith/Match do that).
        // SwitchToEnemy only calls `member.AttackFactions.Add(FactionToAttack)` for every member of the target's
        // group: the unit's own Faction does not change, so copying FactionGuid alone cannot reproduce it.

        int _attackChanges;

        static List<string> SortedGuids(IEnumerable<Kingmaker.Blueprints.BlueprintFaction> factions, Kingmaker.Blueprints.BlueprintFaction except)
        {
            var list = new List<string>();
            if (factions != null)
                foreach (Kingmaker.Blueprints.BlueprintFaction f in factions)
                    if (f != null && f != except && !list.Contains(f.AssetGuid)) list.Add(f.AssetGuid);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        static bool SameList(List<string> a, List<string> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>What the unit starts with (UnitDescriptor.Initialize: BlueprintUnit.AttackFactions = faction's list plus/minus FactionOverrides).</summary>
        static List<string> DefaultAttackFactions(UnitEntityData unit)
        {
            try { return SortedGuids(unit.Blueprint.AttackFactions, unit.Descriptor.Faction); }
            catch (Exception) { return new List<string>(); }   // a blueprint without a faction or overrides
        }

        /// <summary>Host: list the unit's attack factions when it fights, or when they are not the blueprint's defaults.</summary>
        void CaptureAttackFactions(UnitEntityData unit, UnitSnapshot snap)
        {
            List<string> now = SortedGuids(unit.Descriptor.AttackFactions, unit.Descriptor.Faction);
            if (!snap.InCombat && SameList(now, DefaultAttackFactions(unit))) return;
            snap.HasAttackFactions = true;
            snap.AttackFactions = now;
        }

        /// <summary>
        /// Client: give the unit the host's attack factions (or its blueprint's defaults when the host sent none).
        /// A difference must be seen in two corrections in a row, like buffs, because the same change often happens
        /// here a moment later by itself (the conversation or the attack ran on this copy too).
        /// Call after MatchCombat: SwitchFactions there resets part of the set.
        /// </summary>
        void MatchAttackFactions(UnitEntityData unit, UnitSnapshot s, HashSet<string> stillPending)
        {
            try
            {
                Kingmaker.Blueprints.BlueprintFaction own = unit.Descriptor.Faction;
                // The game never lists a unit's own faction (SwitchToEnemy refuses it, PostLoad removes it).
                List<string> wanted = s.HasAttackFactions ? s.AttackFactions.Where(g => own == null || g != own.AssetGuid).ToList() : DefaultAttackFactions(unit);
                wanted.Sort(StringComparer.Ordinal);
                List<string> mine = SortedGuids(unit.Descriptor.AttackFactions, own);
                if (SameList(mine, wanted)) return;

                string key = s.UnitId + "|attack";
                if (!_pendingBuffChanges.Contains(key)) { stillPending.Add(key); return; }

                var factions = new List<Kingmaker.Blueprints.BlueprintFaction>();
                foreach (string guid in wanted)
                {
                    var f = ResourcesLibrary.TryGetBlueprint<Kingmaker.Blueprints.BlueprintFaction>(guid);
                    if (f == null) { Once("attack-guid-" + guid, "Host lists an attack faction this copy does not know: " + guid); return; }
                    factions.Add(f);
                }
                bool wasEnemyOfParty = unit.Descriptor.AttackFactions.IsPlayerEnemy;
                // Match = Clear + UnionWith: updates IsPlayerEnemy and raises IUnitChangeAttackFactionsHandler, so
                // UnitGroupsController rebuilds the group's cache (and IsEnemy) on its next tick.
                unit.Descriptor.AttackFactions.Match(factions);
                ConfirmRefreshGroup(unit);   // now, not on the groups tick (none while paused)
                _attackChanges++;
                Once("attack-" + unit.UniqueId + "-" + string.Join(",", wanted.ToArray()),
                    unit.CharacterName + ": attack factions set to the host's (" + wanted.Count + "), hostile to the party " + wasEnemyOfParty + " -> " + unit.Descriptor.AttackFactions.IsPlayerEnemy);
            }
            catch (Exception ex) { Once("attack-fail-" + unit.UniqueId, "Could not match attack factions of " + unit.CharacterName + ": " + ex); }
        }

#if !COOP_STUBS
        // ---------------------------------------------------------------- B. summons made by the host only
        //
        // Every summon spell ends in ContextActionSpawnMonster.RunAction -> (CountValue dice, rolled on each copy) times
        // `new RuleSummonUnit(caster, blueprint, position, duration, level)` -> RuleSummonUnit.OnTrigger ->
        // EntityCreationController.SpawnUnit, whose unit id is Guid.NewGuid(). Party orders run on every copy, so
        // each copy made its own summons, maybe a different number, under other ids; enemy orders run on the host
        // only, so an enemy's summons never existed on a client at all. Now clients skip RunAction, and the host
        // tells them about each unit its RuleSummonUnit made; the client makes the same unit through the same rule
        // and records the pair at once (PairSummons stays as the fallback for other spawns).

        /// <summary>True while this client makes a unit the host announced (lets RuleSummonUnit through, no echo).</summary>
        public static bool SpawningForHost;
        int _summonsSent, _summonsMade, _summonsSuppressed;

        /// <summary>Prefix on ContextActionSpawnMonster.RunAction: false on a joined client.</summary>
        public bool AllowSpawnMonster()
        {
            if (SpawningForHost || Session == null || !Session.HostDecidesOutcomes) return true;   // keep in step with SpawnLeftToHost (#33)
            _summonsSuppressed++;
            Once("summon-skip", "A summon effect ran here; skipped, the host's summons are copied instead (first time)");
            return false;
        }

        /// <summary>Postfix on RuleSummonUnit.OnTrigger: the host announces the unit it just made.</summary>
        public void AfterSummonRule(Kingmaker.RuleSystem.Rules.RuleSummonUnit rule)
        {
            if (SpawningForHost || Session == null || Session.Mode != SessionMode.Host || rule == null) return;
            UnitEntityData made = rule.SummonedUnit;
            if (made == null || rule.Initiator == null || rule.Blueprint == null) return;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var v = new Dictionary<string, string>
            {
                { "id", made.UniqueId },
                { "bp", rule.Blueprint.AssetGuid },
                { "caster", HostId(rule.Initiator) },
                { "x", rule.Position.x.ToString("R", inv) }, { "y", rule.Position.y.ToString("R", inv) }, { "z", rule.Position.z.ToString("R", inv) },
                { "rounds", (rule.Duration + rule.BonusDuration).Value.ToString(inv) },
                { "level", rule.Level.ToString(inv) },
                { "unlinked", rule.DoNotLinkToCaster ? "1" : "0" },
                { "control", rule.IsDirectlyControllable ? "1" : "0" },
                { "area", AreaId }
            };
            // design #436 step 7 (#445): before its first order arrives. Every summon of the player's characters, not only a
            // controllable one: the game's own summon spells make summons its AI runs (src/Summonlink.cs, PC soak 2026-12-08).
            if (rule.IsDirectlyControllable) Session.NoteSummoner(HostId(made), HostId(rule.Initiator));
            else { UnitEntityData up = SummonlinkOfUnit(made); if (up != null) Session.NoteSummoner(HostId(made), HostId(up)); }
            if (!ConfirmFirstSummonAnnounce(made.UniqueId)) return;
            Session.SendGame("summon", v);
            RejoinunitsNote(made, "summon", v);   // switch "rejoinunits": sent again to a player who comes back in this area
            _summonsSent++;
        }

        /// <summary>Client: make the unit the host's rule made, and pair the two ids at once.</summary>
        void OnHostSummon(Dictionary<string, string> v)
        {
            if (Session.Mode != SessionMode.Client || !InGame) return;
            if (Value(v, "area") != AreaId) return;   // the host is elsewhere; its save will bring the unit
            string hostId = Value(v, "id");
            if (hostId == "" || _aliasToLocal.ContainsKey(hostId) || Game.Instance.State.Units.Any(u => u.UniqueId == hostId) || !ConfirmFirstSummonSeen(hostId)) return;

            UnitEntityData caster = FindUnit(Value(v, "caster"));
            var blueprint = ResourcesLibrary.TryGetBlueprint<BlueprintUnit>(Value(v, "bp"));
            if (caster == null || blueprint == null)
            {
                Log("Host summoned " + Value(v, "bp") + " (" + hostId + ") but this copy lacks " + (caster == null ? "the caster " + Value(v, "caster") : "that blueprint"));
                return;
            }
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            float x, y, z; int rounds, level;
            float.TryParse(Value(v, "x"), System.Globalization.NumberStyles.Float, inv, out x);
            float.TryParse(Value(v, "y"), System.Globalization.NumberStyles.Float, inv, out y);
            float.TryParse(Value(v, "z"), System.Globalization.NumberStyles.Float, inv, out z);
            int.TryParse(Value(v, "rounds"), System.Globalization.NumberStyles.Integer, inv, out rounds);
            int.TryParse(Value(v, "level"), System.Globalization.NumberStyles.Integer, inv, out level);

            // The rule does what the host's did: spawn, copy the caster's attack factions and group, link the summon
            // to the caster (UnitPartSummonedMonster), give it the summoned-unit buff that ends it after `rounds`.
            // Not repeated here: the spell's AfterSpawn actions and summon-pool registration (ContextActionSpawnMonster
            // does those after the rule); buffs from AfterSpawn arrive through the corrections (MatchBuffs).
            var rule = new Kingmaker.RuleSystem.Rules.RuleSummonUnit(caster, blueprint, new Vector3(x, y, z), new Rounds(rounds), level);
            rule.DoNotLinkToCaster = Value(v, "unlinked") == "1";
            rule.IsDirectlyControllable = Value(v, "control") == "1";
            SpawningForHost = true;
            IdsSpawnAs(hostId, blueprint.AssetGuid);   // the unit gets the host's id here too (part "ids")
            try { Kingmaker.RuleSystem.Rulebook.Trigger(rule); }
            catch (Exception ex) { Log("Could not make the host's summon " + blueprint.name + ": " + ex.Message); return; }
            finally { SpawningForHost = false; IdsSpawnDone(); }

            UnitEntityData made = rule.SummonedUnit;
            if (made == null) { Log("The game made no unit for the host's summon " + blueprint.name); return; }
            if (AreaId != _aliasArea) { _aliasToLocal.Clear(); _aliasToHost.Clear(); _aliasMadeAt.Clear(); _aliasArea = AreaId; }
            IdsMadeWithHostId(made, hostId, blueprint.name);   // with the same id this is an identity pair, kept while the unit waits to enter
            _aliasToLocal[hostId] = made;
            _aliasToHost[made.UniqueId] = hostId;
            _aliasMadeAt[hostId] = Time.realtimeSinceStartup;
            _summonsMade++;
            // PC q879 (tables of 3 and 4): link it to its summoner here now, under the host's id (the key the host's table
            // uses), not only at the next sweep under whatever HostId says then (the copy's own id once a pair is lost).
            try { UnitEntityData up = SummonlinkOfUnit(made); if (up != null) Session.NoteSummoner(hostId, HostId(up)); }
            catch (Exception ex) { Once("summon-link-made", "Co-op: could not link the host's summon to its summoner here: " + ex.Message); }
            ConfirmSummonMade(made, blueprint.name);
            Log("Made the host's summon " + blueprint.name + " for " + caster.CharacterName + " (host id " + hostId + ", here " + made.UniqueId + ")");
        }

        // ---------------------------------------------------------------- C. test bot: find a regenerating enemy
        //
        // usage: regen [name part]   (default "troll")
        // Lists units in this area that regenerate now (State.IsRegenerate), then unit blueprints named like the
        // filter whose facts carry AddEffectRegeneration, and enter points named like the filter (for goto-area).
        string BotRegen(string[] w)
        {
            string filter = w.Length > 1 ? w[1] : "troll";
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            var lines = new List<string>();
            UnitEntityData me = Game.Instance.Player.MainCharacter.Value;
            foreach (UnitEntityData u in Game.Instance.State.Units)
                if (u.IsInGame && u.Descriptor.State.IsRegenerate)
                    lines.Add("here: " + u.CharacterName + "/" + u.Blueprint.name + " " + (u.Position - me.Position).magnitude.ToString("0", invariant) + "m" + (me.IsEnemy(u) ? " ENEMY" : "") + (u.Descriptor.State.IsDead ? " dead" : ""));

            int units = 0;
            foreach (BlueprintUnit bp in ResourcesLibrary.GetBlueprints<BlueprintUnit>())
            {
                if (bp == null || bp.name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (!Regenerates(bp.AddFacts, 0)) continue;
                if (++units <= 15) lines.Add("blueprint: " + bp.name + " " + bp.AssetGuid);
            }
            int points = 0;
            foreach (Kingmaker.Blueprints.Area.BlueprintAreaEnterPoint p in ResourcesLibrary.GetBlueprints<Kingmaker.Blueprints.Area.BlueprintAreaEnterPoint>())
                if (p != null && p.Area != null && (p.name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0 || p.Area.name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0))
                    if (++points <= 10) lines.Add("enter point: " + p.name + " (area " + p.Area.name + ")");
            return "ok: " + units + " regenerating blueprint(s), " + points + " enter point(s) like '" + filter + "': " + string.Join("; ", lines.ToArray());
        }

        /// <summary>Whether these facts (or facts they add, three levels deep) carry the regeneration buff component.</summary>
        static bool Regenerates(IEnumerable<Kingmaker.Blueprints.Facts.BlueprintUnitFact> facts, int depth)
        {
            if (facts == null || depth > 3) return false;
            foreach (Kingmaker.Blueprints.Facts.BlueprintUnitFact fact in facts)
            {
                if (fact == null || fact.ComponentsArray == null) continue;
                foreach (BlueprintComponent c in fact.ComponentsArray)
                {
                    if (c is Kingmaker.UnitLogic.Buffs.Components.AddEffectRegeneration) return true;
                    var adds = c as Kingmaker.UnitLogic.FactLogic.AddFacts;
                    if (adds != null && Regenerates(adds.Facts, depth + 1)) return true;
                }
            }
            return false;
        }
#endif
        /// <summary>
        /// Pairs units the host has but this machine does not know by id (summons) with unpaired local
        /// units of the same kind standing nearby.
        /// </summary>
        void PairSummons(List<UnitSnapshot> units, Dictionary<string, UnitEntityData> local)
        {
            string area = AreaId;
            if (area != _aliasArea) { _aliasToLocal.Clear(); _aliasToHost.Clear(); _aliasMadeAt.Clear(); _aliasArea = area; }

            // Forget pairs whose local unit has gone. A summon made for the host in the last SummonPairGraceSeconds is kept
            // even when it is in neither the area's units nor the creation queue yet (PC 2026-12-09, tables of 3 and 4: the
            // casting player's copy made the host's dog under its own id and lost the pair, so every later order for it was
            // "for unknown unit" there and the dog was never linked to its summoner).
            float nowPair = Time.realtimeSinceStartup;
            foreach (string hostId in _aliasToLocal.Where(kv => !local.ContainsKey(kv.Value.UniqueId) && !ConfirmWaitingToEnter(kv.Value)).Select(kv => kv.Key).ToList())
            {
                float madeAt;
                if (_aliasMadeAt.TryGetValue(hostId, out madeAt) && nowPair - madeAt < SummonPairGraceSeconds)
                {
                    Once("summon-pair-grace", "Co-op: kept the pair of the host's summon " + hostId + " (here " + _aliasToLocal[hostId].UniqueId + "), not in this area's units yet (first time)");
                    continue;
                }
                _aliasMadeAt.Remove(hostId);
                _aliasToHost.Remove(_aliasToLocal[hostId].UniqueId);
                _aliasToLocal.Remove(hostId);
            }

            List<UnitSnapshot> strangers = null;
            var hostIds = new HashSet<string>();
            foreach (UnitSnapshot s in units)
            {
                hostIds.Add(s.UnitId);
                if (s.BlueprintGuid != "" && !local.ContainsKey(s.UnitId) && !_aliasToLocal.ContainsKey(s.UnitId))
                    (strangers ?? (strangers = new List<UnitSnapshot>())).Add(s);
            }
            if (strangers == null) return;

            var candidates = new List<UnitEntityData>();
            foreach (UnitEntityData unit in local.Values)
                if (unit.IsInGame && !hostIds.Contains(unit.UniqueId) && !_aliasToHost.ContainsKey(unit.UniqueId)) candidates.Add(unit);

            // Game data scan row 4 (src/Pairing.cs, switch "pairclosest"): the closest pairs of one kind first, so
            // look-alikes near each other (a wave, the Lantern King's clones) are not crossed; off: one by one, as before.
            var hs = new List<Pairing.Spot>(strangers.Count);
            foreach (UnitSnapshot s in strangers) hs.Add(new Pairing.Spot(s.UnitId, s.BlueprintGuid, s.X, s.Y, s.Z));
            var ls = new List<Pairing.Spot>(candidates.Count);
            foreach (UnitEntityData c in candidates) ls.Add(new Pairing.Spot(c.UniqueId, c.Blueprint.AssetGuid, c.Position.x, c.Position.y, c.Position.z));
            foreach (Pairing.Match m in Pairing.Pair(hs, ls, SummonMatchRadius, FeatureSwitches.On(FeatureSwitches.PairClosest)))
            {
                UnitSnapshot s = strangers[m.Host];
                UnitEntityData best = candidates[m.Local];
                _aliasToLocal[s.UnitId] = best;
                _aliasToHost[best.UniqueId] = s.UnitId;
                _paired++;
                IdsNoteGuessPaired(s.UnitId, best);
                Log("Paired host unit " + s.UnitId + " with local " + best.CharacterName + " (" + best.UniqueId + ")");
            }
        }

        /// <summary>
        /// Makes the unit's buffs match the host's. A difference must be seen in two corrections in a row
        /// before it is acted on, so buffs that are merely a moment late here are not added twice.
        /// </summary>

        void MatchBuffs(UnitEntityData unit, UnitSnapshot s, HashSet<string> stillPending)
        {
            var hostBuffs = new Dictionary<string, float>();
            double frameHours = Session != null ? Session.AppliedGameHours : double.NaN;
            foreach (BuffSnapshot b in s.Buffs) hostBuffs[b.Guid] = Snapdelta.LeftAt(s, b, frameHours);   // stage 3: times as of the applied frame

            var localBuffs = new Dictionary<string, Buff>();
            foreach (Buff buff in unit.Descriptor.Buffs.Enumerable) if (!SkipBuff(buff.Blueprint)) localBuffs[buff.Blueprint.AssetGuid] = buff;
            if (AiOnlyBuffNote != null && !_aiNoteLogged) { _aiNoteLogged = true; Log(AiOnlyBuffNote); }
            BuffendsMatch(unit, s.UnitId, hostBuffs, localBuffs);   // #324 item 1: a buff both have ends when the host's does (opt-in "buffends")

            foreach (var kv in hostBuffs)
            {
                if (localBuffs.ContainsKey(kv.Key)) continue;
                string key = s.UnitId + "|+" + kv.Key;
                bool heldHere = VholdBuffAnswer(unit, kv.Key, true);   // "visiblehold": held here and the host has it: add it now
                if (!heldHere && !_pendingBuffChanges.Contains(key)) { stillPending.Add(key); continue; }

                BlueprintBuff blueprint = ResourcesLibrary.TryGetBlueprint<BlueprintBuff>(kv.Key);
                if (blueprint == null) { Once("buff?" + kv.Key, "Host has a buff this copy does not know (" + kv.Key + ") on " + unit.CharacterName); continue; }
                if (SkipBuff(blueprint)) continue;
                if (!AuditMayTry(key, "buff " + blueprint.name + " on " + unit.CharacterName + " does not stay when added here; the game removes or refuses it")) continue;
                if (!Guard.Allow("buff.fix", s.UnitId)) continue;
                TimeSpan? duration = kv.Value < 0 ? (TimeSpan?)null : TimeSpan.FromSeconds(Math.Max(1f, kv.Value));
                try { VholdBuffBypass = true; BuffparamsAdd(unit, blueprint, duration, s.UnitId); _buffAdds++; Once("buff+" + blueprint.name, "Copied buff from host (first time for this buff): " + blueprint.name + " on " + unit.CharacterName); }
                catch (Exception ex) { Log("Could not add buff " + blueprint.name + " to " + unit.CharacterName + ": " + ex.Message); }
                finally { VholdBuffBypass = false; }
            }
            VholdBuffsMissing(unit, hostBuffs.Keys);   // "visiblehold": held buffs the host does not have are never shown

            foreach (var kv in localBuffs)
            {
                if (hostBuffs.ContainsKey(kv.Key)) continue;
                string key = s.UnitId + "|-" + kv.Key;
                if (!_pendingBuffChanges.Contains(key)) { stillPending.Add(key); continue; }
                if (!AuditMayTry(key, "buff " + kv.Value.Blueprint.name + " on " + unit.CharacterName + " comes back when removed here; the game puts it back")) continue;
                if (!Guard.Allow("buff.fix", s.UnitId)) continue;
                try { kv.Value.Remove(); _buffRemoves++; Once("buff-" + kv.Value.Blueprint.name, "Removed buff the host does not have (first time for this buff): " + kv.Value.Blueprint.name + " on " + unit.CharacterName); }
                catch (Exception ex) { Log("Could not remove buff from " + unit.CharacterName + ": " + ex.Message); }
            }
            BuffstacksMatch(unit, s, stillPending);   // #324 item 1: stacking buffs counted (opt-in "buffstacks")
        }

        // ---------------------------------------------------------------- shared belongings

        public InventoryState GetInventory()
        {
            Player player = Game.Instance.Player;
            var state = new InventoryState { Gold = player.Money };
            UnitEntityData main = player.MainCharacter.Value;
            if (main != null) state.Xp = main.Descriptor.Progression.Experience;
            foreach (ItemEntity item in player.Inventory.Items)
            {
                if (item == null || item.Blueprint == null) continue;
                string guid = item.Blueprint.AssetGuid;
                int n;
                state.Items.TryGetValue(guid, out n);
                state.Items[guid] = n + item.Count;
            }
            SelltableCountInto(state.Items);   // #39: the sell table is still the party's until the deal
            return state;
        }

        public void ApplyInventory(InventoryState host, ICollection<string> keepSurplus, bool keepGoldSurplus)
        {
            Player player = Game.Instance.Player;
            InventoryState local = GetInventory();
            DlcsaveBeginInventory();

            foreach (var kv in host.Items)
            {
                int have;
                local.Items.TryGetValue(kv.Key, out have);
                if (have >= kv.Value) continue;
                BlueprintItem blueprint = DlcsaveItem(kv.Key, "item");
                if (blueprint != null && !Guard.Allow("inv.add", kv.Key)) continue;
                if (blueprint != null) { DlcsaveAdd(player.Inventory, blueprint, kv.Value - have); Log("Inventory: added " + (kv.Value - have) + " x " + blueprint.name + " to match the host"); }
                else DlcsaveMissingItem(kv.Key, kv.Value);   // said once; skipped, and counted as matching in the state check
            }

            foreach (var kv in local.Items)
            {
                int want;
                host.Items.TryGetValue(kv.Key, out want);
                if (kv.Value <= want || keepSurplus.Contains(kv.Key)) continue;
                // Only take away copies nobody is wearing; a worn extra is sorted out by the equipment sync first.
                int loose = 0;
                BlueprintItem blueprint = null;
                foreach (ItemEntity item in player.Inventory.Items)
                    if (item != null && item.Blueprint != null && item.Blueprint.AssetGuid == kv.Key && item.HoldingSlot == null) { loose += item.Count; blueprint = item.Blueprint; }
                // #111: a copy on this player's sell table is neither loose nor worn. It is left where it is (the deal or
                // the cancel settles it) and must not count as a worn extra, or a worn copy would be taken off a character.
                int remove, onTable, worn;
                InventoryState.SplitSurplus(kv.Value, want, loose, SelltableCount(kv.Key), out remove, out onTable, out worn);
                if (remove > 0 && blueprint != null && !Guard.Allow("inv.remove", kv.Key)) continue;
                if (remove > 0 && blueprint != null) { player.Inventory.Remove(blueprint, remove); Log("Inventory: removed " + remove + " x " + blueprint.name + " (host has " + want + ", here " + kv.Value + ")"); }
                if (onTable > 0) Once("table-surplus-" + kv.Key, "Co-op: " + onTable + " more of " + kv.Key + " here than on the host, but on the sell table, so left alone until the deal or the cancel");
                if (worn > 0) Once("worn-surplus-" + kv.Key, "Inventory: " + worn + " more of " + kv.Key + " here than on the host, but worn, so left alone");
                AuditWornSurplus(kv.Key, worn);
            }
            AuditWornSurplusDone();

            long goldDiff = host.Gold - player.Money;
            if (goldDiff > 0 || (goldDiff < 0 && !keepGoldSurplus)) { player.GainMoney(goldDiff); Log("Gold: changed by " + goldDiff + " to match the host's " + host.Gold); }

            // #432: while the host sends each character's own figure (GameBridge.Partyxp.cs), that is used instead.
            if (host.Xp != local.Xp && local.Xp >= 0 && PartyxpSpreadMain)
            {
                // Move every party member by the same amount, written directly. GainPartyExperience would scale it by
                // the experience-rate setting and share it out differently, and so overshoot (seen: 2477 against 2288);
                // and it can never bring a copy that got ahead back down.
                int diff = host.Xp - local.Xp;
                foreach (UnitEntityData member in RealControllable(player))
                {
                    var progression = member.Descriptor.Progression;
                    if (member.Descriptor.IsPet) continue;
                    if (ExperienceSetter != null) ExperienceSetter.Invoke(progression, new object[] { Math.Max(0, progression.Experience + diff) });
                }
                Log("Experience: " + (diff > 0 ? "+" : "") + diff + " for each party member to match the host's " + host.Xp);
            }
            ItemstateAfterMatch();   // itemstate part: fresh copies get the host's charges and identification
        }

        static readonly System.Reflection.MethodInfo ExperienceSetter = HookcheckSetter(() => typeof(UnitProgressionData).GetProperty("Experience"));   // null-safe (hookcheck)

        /// <summary>Every pile of loot in the area: containers, dropped loot and the bodies of dead non-party units.</summary>
        static List<ItemsCollection> LootSources()
        {
            var sources = new List<ItemsCollection>();
            foreach (LootComponent container in UnityEngine.Object.FindObjectsOfType<LootComponent>())
                if (container != null && container.Loot != null) sources.Add(container.Loot);

            var party = new HashSet<UnitEntityData>(Game.Instance.Player.ControllableCharacters);
            foreach (UnitEntityData unit in Game.Instance.State.Units)
                if (unit.IsInGame && unit.Descriptor.State.IsDead && !party.Contains(unit) && unit.Descriptor.Inventory != null)
                    sources.Add(unit.Descriptor.Inventory);

            sources.Remove(Game.Instance.Player.Inventory);
            return sources;
        }

        public int TakeLoot(int player, string itemGuid, int count)
        {
            int taken = 0;
            int limit = count - LootwinTakeNamed(player, itemGuid, count, ref taken);   // lootwin: items this player took from a named container come from it only (n-edge E9)
            limit += taken;
            foreach (ItemsCollection source in StashOrderSources(player, itemGuid, LootWithMore(LootSources())))
            {
                if (taken >= limit) break;
                // Move the real items (not fresh copies), so charges and enchantments come along.
                foreach (ItemEntity item in source.Items.ToList())
                {
                    if (taken >= limit) break;
                    if (item == null || item.Blueprint == null || item.Blueprint.AssetGuid != itemGuid) continue;
                    int move = Math.Min(item.Count, limit - taken);
                    source.Transfer(item, move, Game.Instance.Player.Inventory);
                    taken += move;
                }
            }
            LootNoteTake(itemGuid, count, taken);
            return taken;
        }

        /// <summary>
        /// The game names its coin item in two places (BlueprintRoot.CoinItem and SystemMechanics.GoldCoin); both exist
        /// in the game's code. Not yet seen in a running game: that coins lying in loot are stacks of one of these.
        /// If they are not, nothing is taken, the client's gold snaps back, and the coins stay for the host to pick up.
        /// </summary>
        static bool LooksLikeCoins(ItemEntity item)
        {
            BlueprintRoot root = BlueprintRoot.Instance;
            return item.Blueprint == root.CoinItem || item.Blueprint == root.SystemMechanics.GoldCoin;
        }

        /// <summary>The blueprint ids LooksLikeCoins accepts (n-edge E8: the ids a client's "stash.from" names for coins).</summary>
        static ICollection<string> CoinGuids()
        {
            BlueprintRoot root = BlueprintRoot.Instance;
            var ids = new HashSet<string>();
            if (root.CoinItem != null) ids.Add(root.CoinItem.AssetGuid);
            if (root.SystemMechanics.GoldCoin != null) ids.Add(root.SystemMechanics.GoldCoin.AssetGuid);
            return ids;
        }

        public long TakeGold(int player, long amount)
        {
            long taken = 0;
            long limit = amount - LootwinTakeNamedGold(player, CoinGuids(), amount, ref taken);   // n-edge E8: coins this player took from a named container come from it only
            limit += taken;
            foreach (ItemsCollection source in LootWithMore(LootSources()))
            {
                if (taken >= limit) break;
                foreach (ItemEntity item in source.Items.ToList())
                {
                    if (taken >= limit) break;
                    if (item == null || item.Blueprint == null || !LooksLikeCoins(item)) continue;
                    int move = (int)Math.Min(item.Count, limit - taken);
                    source.Remove(item.Blueprint, move);
                    taken += move;
                    _stashDirty.Add(source);   // n-edge E8: Remove does not pass the Transfer hook; the container's contents go out again
                }
            }
            if (taken > 0) Game.Instance.Player.GainMoney(taken);
            return taken;
        }

        public List<string> GetEquipment(string unitId)
        {
            UnitEntityData unit = FindUnit(unitId);
            if (unit == null) return null;
            var worn = new List<string>();
            foreach (ItemSlot slot in unit.Body.AllSlots)
            {
                ItemEntity item = slot.MaybeItem;
                worn.Add(item != null && item.Blueprint != null ? item.Blueprint.AssetGuid : "");
            }
            return worn;
        }

        public void ApplyEquipment(string unitId, List<string> slots)
        {
            UnitEntityData unit = FindUnit(unitId);
            if (unit == null) return;
            List<ItemSlot> mine = unit.Body.AllSlots.ToList();
            if (mine.Count != slots.Count)
            {
                // Different slot layout: leave it to the next save handoff.
                Once("equip-layout-" + unitId, unit.CharacterName + ": equipment not copied, slot count differs (" + mine.Count + " here, " + slots.Count + " reported)");
                return;
            }

            // Two passes, so an item moving from one slot to another is free before it is needed.
            for (int i = 0; i < mine.Count; i++)
            {
                ItemEntity item = mine[i].MaybeItem;
                string have = item != null && item.Blueprint != null ? item.Blueprint.AssetGuid : "";
                if (have != "" && have != slots[i])
                {
                    Log(unit.CharacterName + ": unequipping " + item.Blueprint.name + " from slot " + i);
                    try { mine[i].RemoveItem(); } catch (Exception ex) { Log("Could not unequip from " + unit.CharacterName + ": " + ex.Message); }
                }
            }
            for (int i = 0; i < mine.Count; i++)
            {
                if (slots[i] == "" || mine[i].MaybeItem != null) continue;
                ItemEntity spare = null;
                foreach (ItemEntity item in Game.Instance.Player.Inventory.Items)
                    if (item != null && item.Blueprint != null && item.Blueprint.AssetGuid == slots[i] && item.HoldingSlot == null) { spare = item; break; }
                if (spare == null)
                {
                    // Not in the shared inventory yet; tried again next second.
                    Once("equip-missing-" + unitId + "-" + i + "-" + slots[i], unit.CharacterName + ": cannot equip " + slots[i] + " in slot " + i + ", no unworn copy in the party inventory here");
                    continue;
                }
                Log(unit.CharacterName + ": equipping " + spare.Blueprint.name + " in slot " + i);
                try
                {
                    mine[i].InsertItem(spare);
                    if (mine[i].MaybeItem != spare) Once("equip-refused-" + unitId + "-" + i + "-" + slots[i], unit.CharacterName + ": the game did not accept " + spare.Blueprint.name + " in slot " + i);
                }
                catch (Exception ex) { Log("Could not equip " + spare.Blueprint.name + " on " + unit.CharacterName + ": " + ex); }
            }
        }

        // ---------------------------------------------------------------- save handoff

        SaveInfo _syncSave;
        bool _saving;
        float _savingSince;
        const float SaveGiveUpSeconds = 45f;

        public int PartyLevelSum
        {
            get
            {
                int sum = 0;
                foreach (UnitEntityData unit in RealControllable(Game.Instance.Player)) sum += unit.Descriptor.Progression.CharacterLevel;
                return sum;
            }
        }

        public double GameHours { get { return Game.Instance.TimeController.GameTime.TotalHours; } }

        /// <summary>A save taken mid-fight or mid-conversation does not load to the same place on every machine.</summary>
        bool QuietMoment
        {
            get
            {
                // The game's own rule for when saving is allowed (not in combat, not game over, not in certain modes),
                // plus ours: only from normal play.
                if (!InGame || !Game.Instance.SaveManager.IsSaveAllowed()) return false;
                GameModeType mode = Game.Instance.CurrentMode;
                if (mode == GameModeType.Default || mode == GameModeType.Pause) return true;
#if !COOP_STUBS
                // The world map, while the party stands still: the game saves there itself.
                if (mode == GameModeType.GlobalMap)
                {
                    var rules = Kingmaker.Globalmap.GlobalMapRules.Instance;
                    return rules == null || !rules.PartyInTravel;
                }
#endif
                return false;
            }
        }

        public bool BeginSave()
        {
            if (_saving || !QuietMoment || Game.Instance.SaveManager.CommitInProgress) return false;
            // A fresh save each time (the game writes a new file per manual save anyway). Once it is written, the
            // previous one this session made is removed through the game's own delete, so they do not pile up.
            SaveInfo previous = _syncSave;
            _syncSave = Game.Instance.SaveManager.CreateNewSave("Coop sync");
            SaveInfo made = _syncSave;
            _saving = true;
            _savingSince = Time.realtimeSinceStartup;
            Stalls.Mark("co-op save begin");   // thread "telemetry"
            try
            {
                Game.Instance.SaveGame(_syncSave, () => CoopSaveDone(previous, made));
            }
            catch { _saving = false; _syncSave = null; throw; }
            return true;
        }

        /// <summary>The game has finished the save routine of a co-op save (BeginSave's, or the one made in the loading screen of an area change, #187).</summary>
        void CoopSaveDone(SaveInfo previous, SaveInfo made)
        {
            _saving = false;
            Stalls.Mark("co-op save called back");   // thread "telemetry"
            // In real play the newest few are kept instead (AfterCoopSaveDone); this keeps one in a test folder.
            if (previous != null && SaveFolderOverride != null)
            {
                try { Game.Instance.SaveManager.DeleteSave(previous); }
                catch (Exception ex) { Log("Could not remove the previous co-op save: " + ex.Message); }
            }
            TidyCoopSaves(1);   // ones left behind by earlier sessions
            LeaveCoopSaveFinished(made);
        }

        public bool SaveInProgress
        {
            get
            {
                // The game can decline a save without calling back; do not let that block every later save.
                if (_saving && Time.realtimeSinceStartup - _savingSince > SaveGiveUpSeconds)
                {
                    _saving = false;
                    _syncSave = null;
                    Log("The game did not finish the save for the other players; it will be tried again on the next occasion.");
                }
                return HostSave.Writing(_saving, Game.Instance.SaveManager.CommitInProgress, GameSaveRunning);
            }
        }

        /// <summary>#361: the game's loading process is running one of its saves (its own quicksave or autosave, or
        /// the mod's): Game.SaveGame starts SaveManager.SaveRoutine with LoadingProcessTag.Save (2.1.7b IL).</summary>
        static bool GameSaveRunning
        {
            get
            {
                LoadingProcess lp = LoadingProcess.Instance;
                return lp != null && HostSave.LoadingIsSave(lp.IsLoadingInProcess, (int)lp.CurrentProcessTag);
            }
        }

        string _loadSaveWhy;   // telemetry: why the last LoadSave returned false (null after a load that started)

        public bool LoadSave(string path)
        {
            _loadSaveWhy = null;
            try
            {
                SaveInfo save = Game.Instance.SaveManager.LoadZipSave(path);
                if (save == null) { _loadSaveWhy = "the game read no save from " + Path.GetFileName(path ?? ""); Log("Co-op: telemetry: load refused: " + _loadSaveWhy); return false; }
                if (!DlcsaveMayLoad(save)) { _loadSaveWhy = "a DLC campaign this copy does not have"; Log("Co-op: telemetry: load refused: " + _loadSaveWhy + " (" + Path.GetFileName(path ?? "") + ")"); return false; }   // a DLC campaign this copy does not have: the game's own rule
                _commandOwners.Clear(); _aliasToLocal.Clear(); _aliasToHost.Clear(); _aliasMadeAt.Clear(); _pendingBuffChanges.Clear();
                DlgspeakerEndsBeforeClear(); _dialogSteps.Clear(); _hostChecks.Clear();   // steps of a conversation from before the load
                DialogSpeakerFreeReset();   // switch "scenetalk": a held "speakers not required" goes with the conversation
                SrWaitForget();   // switch "srwait": effects held in the area before the load go
                CastwaitForget();   // switch "castwait"
                ScriptRealign();   // #429: run counts start again after a load; each scripted element is paired with the host's runs anew
#if !COOP_STUBS
                _localCutscenes.Clear(); _hostEndedAt.Clear();
#endif
                // From the main menu the game must be entered through the menu's own load path; calling the in-game
                // load there fails with "destination scene is not valid" (seen in the first two-copy test).
                MainMenu menu = UnityEngine.Object.FindObjectOfType<MainMenu>();
#if !COOP_STUBS
                PlayersOwnLoad();   // this load is the mod's own: let it through the client's load block
#endif
                try { _loadUnload.LoadStarts(menu == null && InGame ? AreaId : null, Session != null && Session.Mode == SessionMode.Client); } catch (Exception) { _loadUnload.Cancel(); }   // #1115
                if (menu != null) menu.LoadGame(save);
                else Game.Instance.LoadGame(save);
                return true;
            }
            catch (Exception ex)
            {
                _loadSaveWhy = ex.GetType().Name + ": " + ex.Message;
                Log("Could not load the host's save automatically: " + ex.Message);
                return false;
            }
        }

        // ---------------------------------------------------------------- keeping players in step

        public string GameVersion
        {
            get
            {
                // Unity's own version string is "UNKNOWN" for this game; the game has its own.
                try { return Kingmaker.GameVersion.GetVersion() ?? ""; }
                catch (Exception) { return Application.version ?? ""; }
            }
        }

        public bool StoryBusy
        {
            get
            {
                GameModeType mode = Game.Instance.CurrentMode;
                return mode == GameModeType.Dialog || mode == GameModeType.Cutscene;
            }
        }

        public List<string> OtherMods
        {
            get
            {
                var mods = new List<string>();
                foreach (UnityModManager.ModEntry mod in UnityModManager.modEntries)
                    if (mod.Active && mod.Info.Id != ModId) mods.Add(mod.Info.Id + " " + mod.Info.Version);
                mods.Sort(StringComparer.Ordinal);
                return mods;
            }
        }

        public static string ModId = "KingmakerCoop";
        bool? _runInBackgroundBefore;

        public void KeepRunningInBackground(bool on)
        {
            if (on)
            {
                if (_runInBackgroundBefore == null) _runInBackgroundBefore = Application.runInBackground;
                Application.runInBackground = true;
            }
            else if (_runInBackgroundBefore != null)
            {
                Application.runInBackground = _runInBackgroundBefore.Value;
                _runInBackgroundBefore = null;
            }
        }

        // ---------------------------------------------------------------- conversations
        //
        // A conversation runs on every copy, driven by the host: the host announces the dialogue it starts and every
        // answer chosen; each client starts the same dialogue and picks the same answers, so the conversation's own
        // effects (flags, quests, items, fights, a vendor's window) happen on every copy and no save is needed
        // afterwards. A client's click on an answer is sent to the host as a request. Skill checks rolled inside a
        // conversation take the host's result. If a client's conversation still ends up somewhere else, the state
        // check after it asks for the host's save, as before.

        public Session Session;

        class DialogStep { public string Kind; public Dictionary<string, string> Values; public float Due, Since = -1; }
        readonly List<DialogStep> _dialogSteps = new List<DialogStep>();
        readonly Queue<bool> _hostChecks = new Queue<bool>();
        float _dialogClock;
        const float DialogStepDelay = 0.4f, DialogStepPatience = 25f;
        public int DialogsMirrored, DialogsOutOfStep, ChecksSent, ChecksForced;

        bool Mirroring { get { return Session != null && Session.Mode != SessionMode.Offline; } }
        static Kingmaker.Controllers.Dialog.DialogController Dialogs { get { return Game.Instance.DialogController; } }
        static string GuidOf(BlueprintScriptableObject blueprint) { return blueprint == null ? "" : blueprint.AssetGuid; }

        static bool IsSystemAnswer(Kingmaker.DialogSystem.Blueprints.BlueprintAnswer answer)
        {
            var root = BlueprintRoot.Instance.Dialog;
            return answer == root.ContinueAnswer || answer == root.ExitAnswer || answer == root.InterchapterContinueAnswer || answer == root.InterchapterExitAnswer;
        }

        /// <summary>Hook: a dialogue is about to start here. False cancels it.</summary>
        public bool OnDialogStart(Kingmaker.DialogSystem.Blueprints.BlueprintDialog dialog, UnitEntityData initiator, UnitEntityData unit, MapObjectView mapObject)
        {
            if (ApplyingRemote || !Mirroring || dialog == null) return true;
            if (Session.HostDecidesOutcomes)   // a joined client; one still joining has no host to wait for
            {
                Log("Conversation '" + dialog.name + "' wanted to start here; waiting for the host to start it");
                SceneTalkAsked(dialog.AssetGuid, dialog.name);   // switch "scenetalk": a cutscene's command may wait on it
                return false;
            }
            // The host tells the others once the conversation has really begun (AfterDialogBegan): StartDialog only
            // schedules it, and the game may start it later, or not at all while another one is running.
            return true;
        }

        Kingmaker.DialogSystem.Blueprints.BlueprintDialog _announcedDialog;

        /// <summary>Hook, after DialogController.StartScheduledDialogImmediately: a conversation has begun here.</summary>
        public void AfterDialogBegan()
        {
            if (ApplyingRemote || !Mirroring || Session.Mode != SessionMode.Host) return;
            var d = Dialogs;
            if (d.Dialog == null || d.Dialog == _announcedDialog) return;
            _announcedDialog = d.Dialog;
            _mercLastChooser = -1;   // #312: a new conversation, no answer chosen yet
            var v = new Dictionary<string, string> { { "dialog", d.Dialog.AssetGuid }, { "name", d.Dialog.name } };
            if (d.Initiator != null) v["initiator"] = HostId(d.Initiator);
            if (d.FirstSpeaker != null) v["unit"] = HostId(d.FirstSpeaker);
            if (d.MapObject != null)
            {
                var invariant = System.Globalization.CultureInfo.InvariantCulture;
                Vector3 p = d.MapObject.transform.position;
                v["x"] = p.x.ToString("R", invariant); v["y"] = p.y.ToString("R", invariant); v["z"] = p.z.ToString("R", invariant);
                IdsAddDialogObject(v, d.MapObject);   // by id; the position stays for older copies and as fallback
            }
            DialogSpeakerFreeMark(v);   // switch "scenetalk": begun with speakers not required (src/Dlgfree.cs)
            Log("Conversation '" + d.Dialog.name + "' began; telling the others");
            Session.SendGame("dialog.start", v);
            DlgspeakerBegin(d);   // thread "dlgspeaker": who picks the answers (after the start, so every copy has the conversation open)
        }

        /// <summary>Hook: an answer is about to be chosen here. False cancels it.</summary>
        public bool OnDialogAnswer(Kingmaker.DialogSystem.Blueprints.BlueprintAnswer answer, UnitEntityData unit)
        {
            if (!ApplyingRemote && answer != null && Session != null && Session.HoldRefusesAnswer()) { Log("Co-op: rejoin hold: a conversation answer was held back while reconnecting; choose it again once back"); return false; }   // switch "rejoinhold"
            if (ApplyingRemote || !Mirroring || answer == null) return true;
            var v = new Dictionary<string, string> { { "answer", answer.AssetGuid }, { "name", answer.name }, { "cue", GuidOf(Dialogs.CurrentCue) } };
            if (unit != null) v["unit"] = HostId(unit);
            if (Session.Mode == SessionMode.Client)
            {
                if (!Session.Welcomed) return true;   // SendGame would drop the request and the answer would be lost
                if (!DlgcrossAskDue(v["cue"], answer.name)) return false;   // thread "dlgcross" (#148): one request per line in 2 s
                SendRequest("dialog.ask", "dialog", "your conversation answer", 15, v);   // the host decides; its answer comes back to everyone (#430 step 4: tracked)
                return false;
            }
            if (!DlgspeakerHostMayRun(answer, v)) return false;   // thread "dlgspeaker": the host's click while another player answers is a suggestion
            MercNoteAnswer();   // #312: who chose this answer (a joined player through dialog.ask, else the host)
            v["answered"] = "1";   // a "dialog.answered" follows once the game has run it (see AfterDialogAnswer)
            DlgactorAnswerBegins();   // switch "dlgactor": a Random speaker drawn in this answer goes with its marker
            Session.SendGame("dialog.answer", v);
            return true;
        }

        /// <summary>Hook: the dialogue is ending here.</summary>
        public void OnDialogStop()
        {
            _announcedDialog = null;
            DlgspeakerEnd(Dialogs.Dialog != null ? Dialogs.Dialog.AssetGuid : "");   // thread "dlgspeaker"
            _dlgcrossGate.Forget();   // thread "dlgcross" (#148): the next conversation's first click is always sent
            if (ApplyingRemote || !Mirroring || Session.Mode != SessionMode.Host) return;
            Session.SendGame("dialog.end", new Dictionary<string, string>());
        }

        /// <summary>Hook, before a skill check: inside a mirrored conversation a client takes the host's result.</summary>
        public void BeforeSkillCheck(Kingmaker.RuleSystem.Rules.RuleSkillCheck check)
        {
            if (!Mirroring || Session.Mode != SessionMode.Client || check == null) return;
            if (Game.Instance.CurrentMode != GameModeType.Dialog) { ScriptBeforeSkillCheck(check); return; }   // thread "scriptroll" (#376)
            if (DlgDecideBefore(check)) return;   // #433 step 4, switch "dlgdecide"
            if (_hostChecks.Count == 0) return;
            check.EnsureSuccess = _hostChecks.Dequeue();
            ChecksForced++;
            Log("Skill check " + check.StatType + " in the conversation: taking the host's result (" + (check.EnsureSuccess == true ? "passed" : "failed") + ")");
        }

        /// <summary>Hook, after a skill check: the host tells the others how a check inside a conversation went.</summary>
        public void AfterSkillCheck(Kingmaker.RuleSystem.Rules.RuleSkillCheck check)
        {
            if (!Mirroring || check == null) return;
            if (Game.Instance.CurrentMode != GameModeType.Dialog) { ScriptAfterSkillCheck(check); return; }   // thread "scriptroll" (#376): host and joined copy
            if (Session.Mode == SessionMode.Client) { DlgDecideAfterClient(check); return; }   // #433 step 4
            if (Session.Mode != SessionMode.Host) return;
            if (DlgDecideAfterHost(check)) return;   // #433 step 4, switch "dlgdecide"
            ChecksSent++;
            Log("Skill check " + check.StatType + " in the conversation " + (check.IsPassed ? "passed" : "failed") + "; telling the others");
            Session.SendGame("dialog.check", new Dictionary<string, string> { { "passed", check.IsPassed ? "1" : "0" }, { "stat", check.StatType.ToString() } });
        }

        /// <summary>Hook, after the game applies a rest to one character: the host tells the others, who apply the same.</summary>
        public void AfterRest(UnitDescriptor unit)
        {
            if (ApplyingRemote || !Mirroring || Session.Mode != SessionMode.Host || unit == null || unit.Unit == null) return;
            if (!ConfirmFirstRest(unit.Unit)) return;
            Session.SendGame("rested", new Dictionary<string, string> { { "unit", HostId(unit.Unit) } });
        }

        int _restsCopied;

        public void OnGameMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic == "req.ack") { if (Session.Mode == SessionMode.Client) RequestAck(v); return; }   // Hostask.AckTopic (#430 step 4)
            if (topic == "req.held") { if (Session.Mode == SessionMode.Client && Partyask.ForMe(v, Session.LocalId)) _requests.OnHeld(v, Time.realtimeSinceStartup, Hostask.HeldSeconds); return; }   // Hostask.HeldTopic (run D)
            if (topic == "rested")
            {
                // Spell slots, ability uses, fatigue and item charges are not part of the host's corrections; a rest resets them.
                if (Session.Mode != SessionMode.Client || !InGame) return;
                UnitEntityData rested = FindUnit(Value(v, "unit"));
                if (rested == null) return;
                ApplyingRemote = true;
                try { Kingmaker.Controllers.Rest.RestController.ApplyRest(rested.Descriptor); }
                finally { ApplyingRemote = false; }
                if (_restsCopied++ == 0) Log("Rest copied from host (first time): " + rested.CharacterName);
                return;
            }
            if (MercMessage(topic, v, fromPlayer)) return;   // #312 (GameBridge.Mercask.cs)
            if (PrecheckMessage(topic, v, fromPlayer)) return;
            if (PlayreportMessage(topic, v, fromPlayer)) return;   // thread "playreport"
            if (RngMessage(topic, v, fromPlayer)) return;
            if (FeedbackMessage(topic, v, fromPlayer)) return;
            if (TogglesMessage(topic, v, fromPlayer)) return;
            if (CastfixMessage(topic, v, fromPlayer)) return;   // thread "castfix" (#208)
            if (AbilMessage(topic, v, fromPlayer)) return;   // thread "abil" (#219)
            if (DoorMessage(topic, v, fromPlayer)) return;   // thread "door" (#220)
            if (FizzleMessage(topic, v, fromPlayer)) return;   // thread "fizzle" (#324 item 3)
            if (ConfuseMessage(topic, v, fromPlayer)) return;   // thread "confuse" (#218 step 2)
            if (PitMessage(topic, v, fromPlayer)) return;   // thread "pit" (#262)
            if (BuffparamsMessage(topic, v, fromPlayer)) return;   // #366
            if (HealthtrigMessage(topic, v, fromPlayer)) return;   // #386
            if (HostlistMessage(topic, v, fromPlayer)) return;   // thread "hostlist" (#388)
            if (LoottrigMessage(topic, v, fromPlayer)) return;   // scene scan High risk: loot container scripts
            if (ScriptMessage(topic, v, fromPlayer)) return;   // thread "scriptroll" (#376, #387, #370)
            if (CopyitemMessage(topic, v, fromPlayer)) return;   // thread "copyitem" (#90)
            if (InspectMessage(topic, v, fromPlayer)) return;   // issue #384
            if (ArealistMessage(topic, v, fromPlayer)) return;   // part "areafollow" (#368)
            if (ProneMessage(topic, v, fromPlayer)) return;   // part "prone" (#266)
            if (MirrorMessage(topic, v, fromPlayer)) return;   // part "mirror" (#267)
            if (WeatherMessage(topic, v, fromPlayer)) return;   // thread "weather" (#213)
            if (AlignsyncMessage(topic, v, fromPlayer)) return;   // thread "alignsync"
            if (NeglsyncMessage(topic, v, fromPlayer)) return;   // thread "neglsync"
            if (FactdataMessage(topic, v, fromPlayer)) return;   // thread "factdata"
            if (ScenesetsMessage(topic, v, fromPlayer)) return;   // thread "scenesets" (scan S1, S2, S11)
            if (PartyxpMessage(topic, v, fromPlayer)) return;   // #432
            if (StoryboxMessage(topic, v, fromPlayer)) return;   // issue #375
            if (StealthMessage(topic, v, fromPlayer)) return;   // thread "stealth" (#216)
            if (SpellprepMessage(topic, v, fromPlayer)) return;   // thread "spellprep" (#198)
            if (topic == "trade") { if (Session.Mode == SessionMode.Host) ApplyTrade(v, fromPlayer); return; }
            if (topic.StartsWith("vendor.", StringComparison.Ordinal)) { OnVendorMessage(topic, v, fromPlayer); return; }
            if (topic.StartsWith("vendorprice.", StringComparison.Ordinal)) { VendorpriceMessage(topic, v, fromPlayer); return; }
#if !COOP_STUBS
            if (topic == "exit") { if (Session.Mode == SessionMode.Host) ApplyExitRequest(v, fromPlayer); return; }
            if (topic == "map.travel") { if (Session.Mode == SessionMode.Host) ApplyMapRequest(v, fromPlayer); return; }
            if (topic == "map.state") { if (Session.Mode == SessionMode.Client) MaptravelHeard(v); return; }   // thread "maptravel" (#149)
            if (topic == "map.answer") { if (Session.Mode == SessionMode.Client) MaptravelAnswer(v); if (Session.Mode == SessionMode.Client) Log("World map " + Value(v, "kind") + ", the host answered: " + Value(v, "result")); return; }

            if (topic == "exit.answer")
            {
                if (Session.Mode == SessionMode.Client) ConfirmExitAnswer(v);
                return;
            }
#endif
#if !COOP_STUBS
            if (topic == "levelup") { if (Session.Mode == SessionMode.Host) OnLevelUpAsked(v, fromPlayer); return; }
            if (topic == "levelup.done") { if (Session.Mode == SessionMode.Client) OnLevelUpDone(v); return; }
#endif
#if !COOP_STUBS
            if (topic == "summon") { OnHostSummon(v); return; }
            if (topic == "botspawn") { OnBotspawn(v); return; }   // test bot only (#141)
            if (topic == "botspawn.state") { OnBotspawnState(v, fromPlayer); return; }   // test bot only (#179)
#endif
#if !COOP_STUBS
            if (OnGapMessage(topic, v, fromPlayer)) return;
            if (OnPlayersMessage(topic, v, fromPlayer)) return;
            if (OnLocalMessage(topic, v, fromPlayer)) return;
            if (OnPortraitsMessage(topic, v, fromPlayer)) return;
            if (OnStashMessage(topic, v, fromPlayer)) return;
            if (OnTurnsMessage(topic, v, fromPlayer)) return;
            if (OnTbmoreMessage(topic, v, fromPlayer)) return;
            if (OnTrapsMessage(topic, v, fromPlayer)) return;
            if (OnClogMessage(topic, v, fromPlayer)) return;   // thread "clog" (#91)
            if (OnPartsMessage(topic, v, fromPlayer)) return;
            if (OnDlcsaveMessage(topic, v, fromPlayer)) return;
            if (OnLootMessage(topic, v, fromPlayer)) return;
            if (OnLootwinMessage(topic, v, fromPlayer)) return;
            if (OnItemstateMessage(topic, v, fromPlayer)) return;
            if (OnStatehashMessage(topic, v, fromPlayer)) return;
#endif
            if (DialogfixMessage(topic, v, fromPlayer)) return;   // switch "dialogfix" (src/Dialogfix.cs)
            if (!topic.StartsWith("dialog.")) { if (Session != null) Session.NoteUnknownTopic(topic, fromPlayer); return; }   // issue #50: one log line per topic
            if (DlgspeakerMessage(topic, v, fromPlayer)) return;   // thread "dlgspeaker": not conversation steps

            if (topic == "dialog.ask")
            {
                if (Session.Mode != SessionMode.Host) return;
                if (!InGame)
                {
                    Log("Answer '" + Value(v, "name") + "' asked for by " + Session.PlayerName(fromPlayer) + " while this copy is not in a game; refused");
                    Session.Refuse(fromPlayer, DlgmenuNotInGameReason());
                    return;
                }
                if (!Session.PlayerInHostArea(fromPlayer))
                {
                    // Sync review 2026-12-10: a player still in another area (loading, following, on the world map) does not
                    // take part in this conversation; their copy holds its steps until it arrives (DialogTick).
                    Log("Answer '" + Value(v, "name") + "' asked for by " + Session.PlayerName(fromPlayer) + " from another area; refused");
                    Session.Refuse(fromPlayer, DialogScope.OtherAreaRefusal);
                    return;
                }
                var answer = ResourcesLibrary.TryGetBlueprint<Kingmaker.DialogSystem.Blueprints.BlueprintAnswer>(Value(v, "answer"));
                var dialogs = Dialogs;
                if (answer == null || dialogs.Dialog == null || GuidOf(dialogs.CurrentCue) != Value(v, "cue") || !(IsSystemAnswer(answer) || dialogs.Answers.Contains(answer)))
                {
                    // thread "dlgcross" (#148): a crossed "continue" is dropped without a refusal (null); the rest is refused in plain words
                    string why = DlgcrossHostReason(answer != null, answer != null && IsSystemAnswer(answer), dialogs.Dialog != null, GuidOf(dialogs.CurrentCue) == Value(v, "cue"), Value(v, "name"), fromPlayer);
                    if (why == null) return;
                    Log("Answer '" + Value(v, "name") + "' asked for by " + Session.PlayerName(fromPlayer) + " is not available here now; ignored");
                    Session.Refuse(fromPlayer, why);
                    return;
                }
                if (DlgspeakerAskIsSuggestion(fromPlayer, answer, v)) return;   // thread "dlgspeaker": shown to everyone, not run
                Log("Answer '" + answer.name + "' chosen by " + Session.PlayerName(fromPlayer));
                _mercAskFrom = fromPlayer;   // #312: a hire this answer leads to is that player's
                try { DlgspeakerRun(() => dialogs.SelectAnswer(answer, v.ContainsKey("unit") ? FindUnit(v["unit"]) : null)); }   // goes through the hook, so everyone hears it
                finally { _mercAskFrom = -1; }
                return;
            }

            if (Session.Mode != SessionMode.Client) return;
            SceneTalkHeard(topic, v);   // switch "scenetalk": which host conversations are over, as they arrive
            DialogBeginHeard(topic, v);   // switch "scenetalk": the host's end or next start stops the look for a start played here
            // Everything in arrival order. A new conversation's start must not drop the last answers of the previous one
            // (they arrive together and are played 0.4 s later), and that one's end must not drop the new one's checks.
            _dialogSteps.Add(new DialogStep { Kind = topic, Values = v, Due = topic == "dialog.check" ? 0f : _dialogClock + DialogStepDelay });
        }

        /// <summary>Client: move the host's check results at the head of the steps to where BeforeSkillCheck takes them.</summary>
        void TakeHostChecks()
        {
            while (_dialogSteps.Count > 0 && _dialogSteps[0].Kind == "dialog.check")
            {
                _hostChecks.Enqueue(Value(_dialogSteps[0].Values, "passed") == "1");
                _dialogSteps.RemoveAt(0);
            }
        }

        static string Value(Dictionary<string, string> v, string key) { string s; return v.TryGetValue(key, out s) ? s : ""; }

        /// <summary>Client: play the host's conversation steps, each when this copy has reached the same point.</summary>
        void DialogTick(float dt)
        {
            _dialogClock += dt;
            TakeHostChecks();
            if (InGame) SceneTalkTick();   // switch "scenetalk": a cutscene waiting for a conversation the host has ended goes on
            if (InGame) DialogBeginTick();   // switch "scenetalk": a start played here that the game did not begin is played again
            DialogSpeakerFreeTick();   // switch "scenetalk": the host's "speakers not required" given back once the conversation is over here
            if (_dialogSteps.Count == 0 || !InGame) return;
            // Sync review 2026-12-10: the host's conversation is in the host's area. A copy still elsewhere (on the world map
            // while the host entered a location, left behind by a travel the host could not save for) holds the steps, with
            // no clock running, and plays them once it has arrived; a save it loads instead clears them (LoadSave).
            if (DialogScope.HoldForArea(Session.AreaMismatch)) return;
            DialogStep step = _dialogSteps[0];
            if (Guard.IsPaused("dialog.outofstep")) { DlgspeakerEndsBeforeClear(); _dialogSteps.Clear(); _hostChecks.Clear(); return; }   // guard: not mirrored while paused
            if (_dialogClock < step.Due) return;
            if (DlgspeakerEndStep(step)) return;   // sync review O1
            if (step.Since < 0) step.Since = _dialogClock;
            var dialogs = Dialogs;
            bool waitedTooLong = _dialogClock - step.Since > DialogStepPatience;

            if (step.Kind == "dialog.replaced")   // DialogReplace.Topic; switch "dlgreplace": the host's refused start ran its replacement (src/Dlgreplace.cs)
            {
                _dialogSteps.RemoveAt(0);
                DlgReplacePlay(step.Values);
                return;
            }

            if (step.Kind == "dialog.start")
            {
                var dialog = ResourcesLibrary.TryGetBlueprint<Kingmaker.DialogSystem.Blueprints.BlueprintDialog>(Value(step.Values, "dialog"));
                if (dialog == null) { Log("Conversation '" + Value(step.Values, "name") + "' is unknown here; skipped"); OutOfStep("unknown dialogue"); return; }
                if (dialogs.Dialog == dialog) { _dialogSteps.RemoveAt(0); return; }
                if (dialogs.Dialog != null && dialogs.Dialog != dialog)
                {
                    // The host has moved on to another conversation, so its previous one is over there.
                    Log("The host started '" + dialog.name + "' while '" + dialogs.Dialog.name + "' is still open here; ending that one");
                    StopLocalDialog();
                    return;   // start on a later tick, once this one has closed
                }
                if (dialogs.Dialog != null || (Game.Instance.CurrentMode == GameModeType.Cutscene && !SceneTalkMayStart(dialog.AssetGuid)))
                {
                    if (!waitedTooLong) return;   // something else is on screen; give it time to finish
                    // q886 rerun: a cutscene here that is behind the host's reaches the command that asks for this
                    // conversation later; wait for it while the host's conversation is still open (switch "scenetalk").
                    if (dialogs.Dialog == null && SceneTalkKeepWaiting(dialog.AssetGuid, dialog.name, _dialogClock - step.Since)) return;
                    OutOfStep("still busy with something else when '" + dialog.name + "' should start"); return;
                }
                UnitEntityData initiator = step.Values.ContainsKey("initiator") ? FindUnit(step.Values["initiator"]) : null;
                UnitEntityData unit = step.Values.ContainsKey("unit") ? FindUnit(step.Values["unit"]) : null;
                MapObjectView mapObject = IdsFindDialogObject(step.Values);
                if (mapObject == null && step.Values.ContainsKey("x"))
                {
                    var invariant = System.Globalization.CultureInfo.InvariantCulture;
                    var at = new Vector3(float.Parse(step.Values["x"], invariant), float.Parse(step.Values["y"], invariant), float.Parse(step.Values["z"], invariant));
                    float best = 2f;
                    foreach (MapObjectView candidate in UnityEngine.Object.FindObjectsOfType<MapObjectView>())
                    {
                        float d = Vector3.Distance(candidate.transform.position, at);
                        if (d <= best) { best = d; mapObject = candidate; }
                    }
                    if (mapObject != null) IdsUsedPosition("dialog", Value(step.Values, "mo"), mapObject.name, best);
                }
                _dialogSteps.RemoveAt(0);
                SceneTalkStartedHere(dialog.AssetGuid);   // switch "scenetalk": its own end finishes a cutscene command waiting on it
                TakeHostChecks();   // checks in its first lines
                Log("Conversation '" + dialog.name + "' started by the host; starting it here");
                DialogsMirrored++;
                DialogBeginPlayed(dialog.AssetGuid, dialog.name, step.Values);   // switch "scenetalk": look again shortly whether it began
                DialogSpeakerFreePlaying(step.Values);   // switch "scenetalk": the host began it with speakers not required: the same here (src/Dlgfree.cs)
                ApplyingRemote = true;
                try
                {
                    if (mapObject != null) dialogs.StartDialogWithMapObject(dialog, mapObject, null, initiator);
                    else if (unit != null) StartDialogExact.Invoke(dialogs, new object[] { dialog, initiator, unit, null, null });
                    else dialogs.StartDialogWithoutTarget(dialog, null, initiator);
                }
                catch (Exception ex) { Log("Could not start the conversation here: " + (ex.InnerException ?? ex).Message); }
                finally { ApplyingRemote = false; }
                return;
            }

            if (step.Kind == "dialog.answer")
            {
                var answer = ResourcesLibrary.TryGetBlueprint<Kingmaker.DialogSystem.Blueprints.BlueprintAnswer>(Value(step.Values, "answer"));
                bool ready = answer != null && dialogs.Dialog != null && GuidOf(dialogs.CurrentCue) == Value(step.Values, "cue")
                             && (IsSystemAnswer(answer) || dialogs.Answers.Contains(answer));
                if (!ready)
                {
                    if (waitedTooLong) OutOfStep("the host chose '" + Value(step.Values, "name") + "' but this copy never reached that point");
                    return;
                }
                if (WaitForAnswered(step)) return;
                _dialogSteps.RemoveAt(0);
                TakeHostChecks();   // checks this answer leads to
                _dialogAnswerPlayedAt = _dialogClock;   // #235: an end that follows waits for this answer to close the conversation itself
                ApplyingRemote = true;
                DlgactorPlayBegins(DlgactorFromMarkers(_dialogSteps.Where(x => x.Kind == "dialog.answered").Select(x => x.Values), Value(step.Values, "answer")));   // switch "dlgactor"
                try { dialogs.SelectAnswer(answer, step.Values.ContainsKey("unit") ? FindUnit(step.Values["unit"]) : null); }
                catch (Exception ex) { Log("Could not choose '" + answer.name + "' here: " + ex.Message); }
                finally { ApplyingRemote = false; DlgactorPlayEnds(); }
                return;
            }

            if (step.Kind == "dialog.end")
            {
                // The exit answer normally ends it here too; only step in if this copy is still talking.
                // #235: when no answer was played here just before (the host ended it without one: its bot's end-dialog,
                // a script, a trade window closing), nothing here is about to close it: do not sit in it for 4 s.
                if (dialogs.Dialog != null && _dialogClock < DialogCross.EndCloseAt(step.Since, _dialogAnswerPlayedAt)) return;
                _dialogSteps.RemoveAt(0);
                if (dialogs.Dialog != null) { Log("The host's conversation is over; ending it here (" + (_dialogClock - step.Since).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s after its end arrived)"); StopLocalDialog(); }
                _hostChecks.Clear();
                return;
            }
            _dialogSteps.RemoveAt(0);
        }

        static readonly System.Reflection.MethodInfo StartDialogExact = HookcheckTry(() => typeof(Kingmaker.Controllers.Dialog.DialogController).GetMethod("StartDialog",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public));   // by name: throws if a game update adds an overload

        float _dialogAnswerPlayedAt = -1000f;   // client: the dialog clock when the host's last answer was played here

        /// <summary>Bot (dialog-state): the host's conversation steps this copy has not played yet, oldest first.</summary>
        string DialogStepsWaiting()
        {
            if (_dialogSteps.Count == 0) return "";
            DialogStep first = _dialogSteps[0];
            return ", " + _dialogSteps.Count + " host step(s) not played here yet (first " + first.Kind + (first.Since >= 0 ? ", waiting " + (_dialogClock - first.Since).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s" : "") + ")";
        }

        void StopLocalDialog()
        {
            ApplyingRemote = true;
            try { Dialogs.StopDialog(); }
            catch (Exception ex) { Log("Could not end the conversation here: " + ex.Message); }
            finally { ApplyingRemote = false; }
        }

        void OutOfStep(string why)
        {
            DialogsOutOfStep++;
            Guard.Allow("dialog.outofstep");   // counted; a trip stops the mirroring for a while (DialogTick)
            Log("Conversation out of step with the host: " + why + ". Ending it here; the state check will fetch the host's save if needed.");
            // Give up this conversation only: keep a later one the host has started since (no longer cleared on arrival).
            int next = -1;
            for (int i = 1; i < _dialogSteps.Count; i++) if (_dialogSteps[i].Kind == "dialog.start") { next = i; break; }
            for (int i = 0; i < (next > 0 ? next : _dialogSteps.Count); i++) if (DlgspeakerEndStepKind(_dialogSteps[i])) _dlgspeakerView.OnSpeaker(_dialogSteps[i].Values);   // sync review O1: an end dropped here still ends the view
            if (next > 0) _dialogSteps.RemoveRange(0, next); else _dialogSteps.Clear();
            _hostChecks.Clear();
            if (Dialogs.Dialog != null) StopLocalDialog();
        }

        // ---------------------------------------------------------------- vendors
        //
        // The vendor's window opens on every copy (the conversation that opens it is mirrored). When a client
        // closes a deal, it tells the host what was bought and sold and for how much; the host does the same deal
        // with its own copy of the vendor, and the usual belongings sync then agrees with what the client sees.
        // The host's copy of every vendor's goods is the truth: see region "vendor" (stock sync, refusals).

        /// <summary>Hook: a deal is about to be closed here.</summary>
        public void OnVendorDeal(VendorLogic vendor)
        {
            if (!Mirroring || Session.Mode != SessionMode.Client || vendor == null || !vendor.IsDealPossible) return;
            var v = new Dictionary<string, string>();
            long money = 0;
            var touched = new List<string>();
            foreach (ItemEntity item in vendor.ItemsForBuy)
            {
                if (item == null || item.Blueprint == null) continue;
                Add(v, "buy." + item.Blueprint.AssetGuid, item.Count); touched.Add(item.Blueprint.AssetGuid);
                money -= vendor.GetItemBuyPrice(item) * item.Count;
            }
            foreach (ItemEntity item in vendor.ItemsForSell)
            {
                if (item == null || item.Blueprint == null) continue;
                Add(v, "sell." + item.Blueprint.AssetGuid, item.Count); touched.Add(item.Blueprint.AssetGuid);
                money += vendor.GetItemSellPrice(item) * item.Count;
            }
            if (v.Count == 0) return;
            v["money"] = money.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (vendor.VendorUnit != null) v["vendor"] = HostId(vendor.VendorUnit);
            Log("Deal closed here (" + (v.Count - 1 - (v.ContainsKey("vendor") ? 1 : 0)) + " kind(s) of item, gold " + (money >= 0 ? "+" : "") + money + "); telling the host");
            if (ConfirmHoldDeal(v, touched, money)) return;   // sent from the postfix once the game has made the deal
            Session.SendGame("trade", v);
            Session.NoteLocalTrade(touched);
        }

        static void Add(Dictionary<string, string> v, string key, int count)
        {
            string had; int n = 0;
            if (v.TryGetValue(key, out had)) int.TryParse(had, out n);
            v[key] = (n + count).ToString();
        }

        /// <summary>Host: a client's deal. Checked (stock, belongings, gold) and made in region "vendor".</summary>
        void ApplyTrade(Dictionary<string, string> v, int fromPlayer) { VendorApplyTrade(v, fromPlayer); }

        // ---------------------------------------------------------------- level-ups
        //
        // The level-up window works on a preview copy and, on "done", LevelUpController.Commit() replays the list of
        // choices (LevelUpActions) on the real character. That list is the game's own LevelPlanData, which the game
        // already writes into saves with its JSON settings. A client sends it to the host; the host replays it the
        // way Commit does and tells everyone; the other machines replay it too. Party level sums then agree and no
        // save has to change hands. If the host cannot take it, the client fetches the host's save as before.

        const float LevelUpAnswerSeconds = 30f;

        class PendingLevelUp { public float Deadline; public bool InParty; public string Name; }
        readonly Dictionary<string, PendingLevelUp> _levelUpsAwaitingHost = new Dictionary<string, PendingLevelUp>();

        /// <summary>Client: level-ups made here that the host has not answered yet and that count in the party level sum.</summary>
        int LevelUpsAwaitingHost()
        {
            if (_levelUpsAwaitingHost.Count == 0) return 0;
            float now = Time.realtimeSinceStartup;
            foreach (var kv in _levelUpsAwaitingHost.Where(kv => kv.Value.Deadline <= now).ToList())
            {
                _levelUpsAwaitingHost.Remove(kv.Key);
                Log("The host did not answer the level-up of " + kv.Value.Name + " within " + LevelUpAnswerSeconds + " s; the state check will fetch its save");
                LocalRefuseShow("levelup-" + kv.Key, LocalRefusals.LevelUpLine(kv.Value.Name, "", 0, true), LocalRefusals.DefaultSeconds, true);   // #38
            }
            return _levelUpsAwaitingHost.Values.Count(p => p.InParty);
        }

#if !COOP_STUBS
        object _commitPlanBox;  // typed object: a feature-only game type stays out of GameBridge's own fields (issue #5, tools/coretypes)
        Kingmaker.UnitLogic.LevelPlanData _commitPlan { get { return _commitPlanBox as Kingmaker.UnitLogic.LevelPlanData; } set { _commitPlanBox = value; } }
        int _commitLevelBefore;
        bool _commitDropsPlans;

        static readonly System.Reflection.FieldInfo PlanChangedField = typeof(LevelUpController).GetField("m_PlanChanged",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        /// <summary>Hook, before LevelUpController.Commit(): take the plan while LevelUpActions still holds it.</summary>
        public void BeforeLevelUpCommit(LevelUpController levelUp)
        {
            _commitPlan = null;
            if (ApplyingRemote || !Mirroring || levelUp == null || levelUp.AutoCommit) return;   // AutoCommit: Commit() only logs a warning
            if (levelUp.Unit == null || levelUp.Unit.Unit == null || levelUp.State == null) return;
            if (levelUp.State.Mode != LevelUpState.CharBuildMode.LevelUp)
            {
                Log("Character creation or respec committed for " + levelUp.Unit.CharacterName + " (" + levelUp.State.Mode + "); not sent, the state check settles it");
                PlayersAfterRebuild(levelUp.Unit.CharacterName);
                return;
            }
            _commitPlan = levelUp.GetPlan();   // new LevelPlanData(State.NextLevel, LevelUpActions.ToArray())
            _commitLevelBefore = levelUp.Unit.Progression.CharacterLevel;
            // Commit drops all stored level plans (companion auto level-up) when the player changed the suggested plan.
            _commitDropsPlans = PlanChangedField != null && (bool)PlanChangedField.GetValue(levelUp);
        }

        /// <summary>Hook, after LevelUpController.Commit(): tell the host (from a client) or the clients (from the host).</summary>
        public void AfterLevelUpCommit(LevelUpController levelUp)
        {
            Kingmaker.UnitLogic.LevelPlanData plan = _commitPlan;
            _commitPlan = null;
            if (plan == null || levelUp == null || levelUp.Unit == null || levelUp.Unit.Unit == null) return;
            UnitDescriptor unit = levelUp.Unit;
            int after = unit.Progression.CharacterLevel;
            if (after != _commitLevelBefore + 1 || plan.Level != after)
            {
                Log("Level-up of " + unit.CharacterName + " committed but level went " + _commitLevelBefore + " -> " + after + " (plan for " + plan.Level + "); not sent");
                return;
            }
            string json = SerializePlan(plan);
            if (json == null) return;
            var v = new Dictionary<string, string>
            {
                { "unit", HostId(unit.Unit) }, { "name", unit.CharacterName }, { "level", plan.Level.ToString() },
                { "plan", json }, { "dropPlans", _commitDropsPlans ? "1" : "0" }
            };
            if (Session.Mode == SessionMode.Client)
            {
                string token = Guid.NewGuid().ToString("N");
                v["token"] = token;
                bool inParty = Game.Instance.Player.ControllableCharacters.Contains(unit.Unit);
                _levelUpsAwaitingHost[token] = new PendingLevelUp { Deadline = Time.realtimeSinceStartup + LevelUpAnswerSeconds, InParty = inParty, Name = unit.CharacterName };
                Log("Level-up of " + unit.CharacterName + " to " + plan.Level + " (" + plan.Actions.Length + " choice(s), " + json.Length + " bytes); asking the host to apply it");
                Session.SendGame("levelup", v);
            }
            else if (Session.Mode == SessionMode.Host)
            {
                v["ok"] = "1";
                _planBook.Record(unit.Unit.UniqueId, plan.Level, _commitDropsPlans, json);   // story.levels repair (src/Storyfix.cs)
                if (_storyfixHoldLevelUp) { _storyfixHoldLevelUp = false; Log("Bot: level-up of " + unit.CharacterName + " to " + plan.Level + " here; not sent (story-break levels)"); return; }
                Log("Level-up of " + unit.CharacterName + " to " + plan.Level + " here; telling the others");
                Session.SendGame("levelup.done", v);
            }
        }

        /// <summary>Host: a client levelled one of the characters through its own window.</summary>
        void OnLevelUpAsked(Dictionary<string, string> v, int fromPlayer)
        {
            string name = Value(v, "name");
            string why = null, ownerWhy;
            UnitEntityData unit = InGame ? FindCharacter(Value(v, "unit")) : null;
            int level;
            Kingmaker.UnitLogic.LevelPlanData plan = null;
            if (!int.TryParse(Value(v, "level"), out level)) why = "no level in the message";
            else if (!InGame) why = "the host is not in a game";
            else if (unit == null) why = "character not found on the host";
            else if ((ownerWhy = LocalRefusals.LevelUpOwnerWhy(Session.OwnerOf(HostId(unit)), fromPlayer, Session.PlayerName(Session.OwnerOf(HostId(unit))))) != null) why = ownerWhy;   // #309: only the owner levels a character up
            else if (unit.Descriptor.Progression.CharacterLevel + 1 != level) why = "it is level " + unit.Descriptor.Progression.CharacterLevel + " on the host";
            else if (LevelUpWindowOpenFor(unit)) why = "the host has the level-up window open for this character";
            else if (!LevelUpController.CanLevelUp(unit.Descriptor)) why = "the game does not allow a level-up on the host now (combat, death, or not enough experience)";
            else if ((plan = DeserializePlan(Value(v, "plan"))) == null || plan.Level != level) why = "the choices could not be read on the host";

            int skipped = 0;
            if (why == null)
            {
                skipped = ApplyLevelPlan(unit.Descriptor, plan, Value(v, "dropPlans") == "1");
                if (unit.Descriptor.Progression.CharacterLevel != level) why = "the game did not take the level on the host (" + skipped + " choice(s) refused)";
                else _planBook.Record(unit.UniqueId, level, Value(v, "dropPlans") == "1", Value(v, "plan"));   // story.levels repair (src/Storyfix.cs)
            }

            var answer = new Dictionary<string, string>(v);   // same unit, level and plan, so the other clients can replay it
            answer["ok"] = why == null ? "1" : "0";
            answer["skipped"] = skipped.ToString();
            if (why != null) answer["why"] = why;
            Log("Level-up of " + name + " to " + level + " from " + Session.PlayerName(fromPlayer) + ": " + (why == null ? "applied" + (skipped > 0 ? ", " + skipped + " choice(s) refused by the game" : "") : "refused, " + why));
            Session.SendGame("levelup.done", answer);
        }

        /// <summary>Client: the host's answer to a level-up (ours or someone else's), or a level-up the host made itself.</summary>
        void OnLevelUpDone(Dictionary<string, string> v)
        {
            string token = Value(v, "token");
            bool ok = Value(v, "ok") == "1";
            PendingLevelUp mine;
            if (token != "" && _levelUpsAwaitingHost.TryGetValue(token, out mine))
            {
                _levelUpsAwaitingHost.Remove(token);
                if (ok)
                {
                    Log("The host applied the level-up of " + mine.Name + (Value(v, "skipped") != "0" ? " (" + Value(v, "skipped") + " choice(s) refused there; asking for its save)" : ""));
                    int refusedPicks; int.TryParse(Value(v, "skipped"), out refusedPicks);
                    if (refusedPicks > 0) LocalRefuseShow("levelup-" + token, LocalRefusals.LevelUpLine(mine.Name, "", refusedPicks, false), LocalRefusals.DefaultSeconds, true);   // #38: before the loading screen
                    if (Value(v, "skipped") != "0") Session.RequestResync(false, false, "levelup-picks-refused");   // the level matches but some pick differs: take the host's version
                }
                else
                {
                    Log("The host refused the level-up of " + mine.Name + ": " + Value(v, "why") + ". Loading the host's save; the choices made here are lost.");
                    LocalRefuseShow("levelup-" + token, LocalRefusals.LevelUpLine(mine.Name, Value(v, "why"), 0, false), LocalRefusals.DefaultSeconds, true);   // #38: before the loading screen
                    Session.RequestResync(false, false, "levelup-refused");
                }
                return;
            }
            if (!ok || !InGame) return;

            // Someone else's level-up (the host's own, or another client's that the host accepted): replay it here.
            UnitEntityData unit = FindCharacter(Value(v, "unit"));
            int level;
            if (unit == null || !int.TryParse(Value(v, "level"), out level)) return;
            int here = unit.Descriptor.Progression.CharacterLevel;
            if (here + 1 != level) { if (here < level) Log("Level-up of " + unit.CharacterName + " to " + level + " from the host: it is level " + here + " here; left to the state check"); return; }
            if (LevelUpWindowOpenFor(unit)) { Log("Level-up of " + unit.CharacterName + " from the host while the level-up window is open for it here; left to the state check"); return; }
            Kingmaker.UnitLogic.LevelPlanData plan = DeserializePlan(Value(v, "plan"));
            if (plan == null || plan.Level != level) return;
            int skipped = ApplyLevelPlan(unit.Descriptor, plan, Value(v, "dropPlans") == "1");
            Log("Level-up of " + unit.CharacterName + " to " + level + " copied from the host" + (skipped > 0 ? "; " + skipped + " choice(s) refused here" : "")
                + (unit.Descriptor.Progression.CharacterLevel != level ? "; the level did not take, the state check will fetch the host's save" : ""));
            // #309: the host may level up this player's character itself (the host decides; not refused). Say so on the
            // owner's screen. A message with a token is another player's level-up that the host accepted for them.
            if (token == "" && Session.OwnerOf(HostId(unit)) == Session.LocalId && unit.Descriptor.Progression.CharacterLevel == level)
                LocalRefuseShow("levelup-host-" + HostId(unit), LocalRefusals.HostLevelledLine(unit.CharacterName, level));
        }

        /// <summary>
        /// Replays a level plan on the real character, the way LevelUpController.Commit() does after the window:
        /// importable-companion record, ApplyLevelup (fresh LevelUpState; Check, Apply, OnApplyAction per action;
        /// ReapplyFeaturesOnLevelUp; UpdateAllSlotsSize(true) per spellbook), TurnOff(false)/TurnOn(),
        /// UpdateClassEquipment(), and DropLevelPlans() when the player had changed a suggested plan.
        /// Returns how many actions the game refused (Check false); Commit skips those the same way.
        /// </summary>
        int ApplyLevelPlan(UnitDescriptor unit, Kingmaker.UnitLogic.LevelPlanData plan, bool dropPlans)
        {
            int skipped = 0;
            ApplyingRemote = true;
            try
            {
                // Commit adds the plan to UnitPartImportableCompanion.Levels (DLC dungeon companions). That part is internal.
                object imported = ImportableCompanionGet == null ? null : ImportableCompanionGet.Invoke(unit, null);
                var levels = imported == null || ImportableCompanionLevels == null ? null : ImportableCompanionLevels.GetValue(imported) as List<Kingmaker.UnitLogic.LevelPlanData>;
                if (levels != null) levels.Add(plan);
                var state = new LevelUpState(unit, LevelUpState.CharBuildMode.LevelUp);
                foreach (Kingmaker.UnitLogic.Class.LevelUp.Actions.ILevelUpAction action in plan.Actions)
                {
                    if (action == null || !action.Check(state, unit))
                    {
                        skipped++;
                        Log("Level-up of " + unit.CharacterName + ": the game refused " + (action == null ? "an unreadable choice" : action.GetType().Name));
                        continue;
                    }
                    action.Apply(state, unit);
                    state.OnApplyAction();
                }
                unit.Progression.ReapplyFeaturesOnLevelUp();
                foreach (Kingmaker.UnitLogic.Spellbook book in unit.Spellbooks) book.UpdateAllSlotsSize(true);
                unit.TurnOff(false);
                unit.TurnOn();
                if (unit.Unit.View != null) unit.Unit.View.UpdateClassEquipment();
                if (dropPlans) unit.Progression.DropLevelPlans();
            }
            finally { ApplyingRemote = false; }
            return skipped;
        }

        static readonly Type ImportableCompanionType = typeof(UnitDescriptor).Assembly.GetType("Kingmaker.Dungeon.Units.UnitPartImportableCompanion");
        static readonly System.Reflection.MethodInfo ImportableCompanionGet = ImportableCompanionType == null ? null
            : HookcheckTry(() => typeof(UnitDescriptor).GetMethod("Get", Type.EmptyTypes).MakeGenericMethod(ImportableCompanionType));   // null-safe (hookcheck)
        static readonly System.Reflection.FieldInfo ImportableCompanionLevels = ImportableCompanionType == null ? null : ImportableCompanionType.GetField("Levels");

        /// <summary>The level-up window is showing for this character on this machine.</summary>
        static bool LevelUpWindowOpenFor(UnitEntityData unit)
        {
            var window = Game.Instance.UI.CharacterBuildController;
            return window != null && window.IsShow && window.Unit == unit.Descriptor;
        }

        /// <summary>Any character the player has (the party, the camp, the capital), then any unit in the area.</summary>
        UnitEntityData FindCharacter(string uniqueId)
        {
            foreach (UnitEntityData unit in Game.Instance.Player.AllCharacters)
                if (unit != null && unit.UniqueId == uniqueId) return unit;
            return FindUnit(uniqueId);
        }

        /// <summary>The game's own save settings: blueprints as guids, actions with "$type", FeatureParam included.</summary>
        string SerializePlan(Kingmaker.UnitLogic.LevelPlanData plan)
        {
            try
            {
                var serializer = Newtonsoft.Json.JsonSerializer.Create(Kingmaker.EntitySystem.Persistence.JsonUtility.DefaultJsonSettings.DefaultSettings);
                using (var writer = new StringWriter(System.Globalization.CultureInfo.InvariantCulture))
                {
                    serializer.Serialize(writer, plan, typeof(Kingmaker.UnitLogic.LevelPlanData));
                    return writer.ToString();
                }
            }
            catch (Exception ex) { Log("Could not write the level-up choices: " + ex.Message); return null; }
        }

        Kingmaker.UnitLogic.LevelPlanData DeserializePlan(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                var serializer = Newtonsoft.Json.JsonSerializer.Create(Kingmaker.EntitySystem.Persistence.JsonUtility.DefaultJsonSettings.DefaultSettings);
                var plan = serializer.Deserialize(new Newtonsoft.Json.JsonTextReader(new StringReader(json)), typeof(Kingmaker.UnitLogic.LevelPlanData)) as Kingmaker.UnitLogic.LevelPlanData;
                if (plan == null || plan.Actions == null) return null;
                plan.PostLoad();   // SelectFeature.PostLoad finds its Item again from Selection.Items (feature + param)
                return plan;
            }
            catch (Exception ex) { Log("Could not read the level-up choices: " + ex.Message); return null; }
        }
#endif

        // ---------------------------------------------------------------- saves: own folder, tidy up

        /// <summary>
        /// Point the game at another folder for saves (a test copy should not write into the real saves).
        /// If the new folder has no saves yet, the newest co-op save is copied over so there is something to load.
        /// </summary>
        public string UseSaveFolder(string folder, string usual, bool seedFromUsual = true)
        {
            Directory.CreateDirectory(folder);
            int copied = 0;
            if (seedFromUsual && Directory.GetFiles(folder, "*.zks").Length == 0 && Directory.Exists(usual) && Path.GetFullPath(usual) != Path.GetFullPath(folder))
            {
                FileInfo newest = new DirectoryInfo(usual).GetFiles("*Coop_sync*.zks").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
                if (newest != null) { File.Copy(newest.FullName, Path.Combine(folder, newest.Name), false); copied = 1; }
            }
            // The game keeps the path in SaveManager.m_SavePath and sets it back to the usual folder at the start of
            // every list refresh (UpdateSaveListAsync); the refresh itself (UpdateSaveListTask) then reads the field.
            // Hooks on those two put this folder back each time; see ForceSavePath. A new save's own place is set in
            // PrepareSave from the usual folder again; MoveNewSave corrects that.
            SaveFolderOverride = Path.GetFullPath(folder);
            ForceSavePath(Game.Instance.SaveManager);
            _syncSave = null;
            Game.Instance.SaveManager.UpdateSaveListIfNeeded(true);
            return "saves go to " + folder + (copied > 0 ? " (copied the newest co-op save there)" : "");
        }

        public static string SaveFolderOverride;
        static readonly System.Reflection.FieldInfo SavePathField = typeof(SaveManager).GetField("m_SavePath", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        /// <summary>Hooked after UpdateSaveListAsync and before UpdateSaveListTask, and called once when the folder is chosen.</summary>
        public static void ForceSavePath(SaveManager manager)
        {
            if (SaveFolderOverride != null && manager != null && SavePathField != null) SavePathField.SetValue(manager, SaveFolderOverride);
        }

#if !COOP_STUBS
        // ---------------------------------------------------------------- area exits clicked by a client
        //
        // Leaving an area is the host's to do: its area change is followed by a save for everyone. A client's click on
        // an exit used to do nothing (the order was not relayed). Now it is sent to the host as a request naming the
        // exit, and the host starts the same walk to that exit for the whole party, as its own click would.

        /// <summary>The same steps as a click on an exit (AreaTransitionController.StartAreaTransition), minus the UI.</summary>
        string StartExit(AreaTransition exit)
        {
            if (Game.Instance.Player.IsInCombat) return "fail: the party is in combat";
            if (Kingmaker.UI.MapObjectOvertip.AreaTransitionController.CanNotMove(exit, false)) return "fail: the party is too heavily loaded to leave for the world map";
            Vector3 at = exit.transform.position;
            List<UnitEntityData> walkers = Game.Instance.Player.GetPartyCharactersForGroupCommand(at, true);
            if (walkers.Count == 0) return "fail: no party member can walk to the exit";
            var group = new AreaTransitionGroupCommand(walkers, exit);
            Vector3 spot = Kingmaker.View.ObstacleAnalyzer.GetDeepNavmeshPoint(at, 1.5f);
            foreach (UnitEntityData walker in walkers)
                Kingmaker.UI.MapObjectOvertip.AreaTransitionController.RunUnitTransitionCommand(group, walker, spot, null);
            return walkers.Count + " party member(s) ordered to walk";
        }

        float _lastExitAsk = -100f;
        AreaTransition _pendingExit;
        readonly Firstclaim _exitClaim = new Firstclaim(8);   // n-edge A6/E6: host, the exit a joined player chose a moment ago
        readonly Exitbusy _exitBusy = new Exitbusy();          // n-edge E7: host, an exit held once while someone levels up or trades

        float _hostExitHeldAt = -100f, _hostExitPassedAt = -100f;

        /// <summary>
        /// n-edge E7 for the host's own exit (fourth review pass O1): E7 held only a joined player's exit request, so the
        /// host clicking an exit still closed another player's level-up or vendor window. Held once with the same rule
        /// (click again within 20 s to leave anyway). One click makes one order per party member: the others of a held
        /// click are cancelled too, and those of a passed click (or of an exit the host carries out for a joined player)
        /// go through.
        /// </summary>
        bool HostExitHeld(UnitCommand cmd)
        {
            if (!(cmd is UnitAreaTransition) || Session.PlayerCount < 2) return false;
            float now = Time.realtimeSinceStartup;
            if (now - _hostExitHeldAt < 1f) return true;
            if (now - _hostExitPassedAt < 1f) return false;
            string held = _exitBusy.Refuse(Session.HostId, ExitOthers(), now);
            if (held == null) { _hostExitPassedAt = now; return false; }
            _hostExitHeldAt = now;
            Log("Co-op: the host's exit held once: " + held);
            LocalRefuseShow("exit-held", "Co-op: exit not taken yet: " + held, LocalRefusals.DefaultSeconds, false);
            return true;
        }

        /// <summary>n-edge E7: every player in the session with their activity code (the host's own from LocalActivity).</summary>
        List<KeyValuePair<int, KeyValuePair<string, string>>> ExitOthers()
        {
            var l = new List<KeyValuePair<int, KeyValuePair<string, string>>>();
            foreach (PlayerInfo p in Session.Players)
                l.Add(new KeyValuePair<int, KeyValuePair<string, string>>(p.Id, new KeyValuePair<string, string>(p.Name,
                    p.Id == Session.HostId ? Session.LocalActivity : Session.PlayerActivity(p.Id))));
            return l;
        }

        /// <summary>Client: an order to use an exit. Sends one request to the host (per click) and cancels it here.</summary>
        bool RelayExit(UnitCommand cmd)
        {
            var transition = cmd as UnitAreaTransition;
            if (transition == null) return false;
            AreaTransition exit = transition.AreaTransition;
            // A click makes one order per party member; ask once.
            if (exit != null && Time.realtimeSinceStartup - _lastExitAsk > 2f) AskExit(exit);
            return true;
        }

        /// <summary>Client: ask the host to lead the party through this exit (a click on it, or the bot's "click-exit").</summary>
        void AskExit(AreaTransition exit)
        {
            {
                _lastExitAsk = Time.realtimeSinceStartup;
                var invariant = System.Globalization.CultureInfo.InvariantCulture;
                Vector3 p = exit.transform.position;
                var v = new Dictionary<string, string>
                {
                    { "id", exit.MapObject != null ? exit.MapObject.UniqueId : "" },
                    { "x", p.x.ToString("R", invariant) }, { "y", p.y.ToString("R", invariant) }, { "z", p.z.ToString("R", invariant) },
                    { "to", exit.AreaEnterPoint != null ? exit.AreaEnterPoint.AssetGuid : "" },
                    { "name", exit.AreaEnterPoint != null ? exit.AreaEnterPoint.name : exit.name }
                };
                Log("Exit to '" + v["name"] + "' clicked here; asking the host to lead the party there");
                SendRequest("exit", "exit", "the exit to '" + v["name"] + "'", 20, v);   // #430 step 4: tracked
            }
        }

        void ApplyExitRequest(Dictionary<string, string> v, int fromPlayer)
        {
            if (!InGame)   // #106: never dropped without a word
            {
                const string busy = "the host was saving or loading; click the exit again";
                Log("Co-op: exit asked for by " + Session.PlayerName(fromPlayer) + " refused: " + busy);
                Session.Refuse(fromPlayer, "exit not taken: " + busy, new Dictionary<string, string> { { "kind", "exit" } });
                return;
            }
            if (PlayersRefuseExit(fromPlayer)) return;
            float ax, ay, az;
            if (!CampNotes.TryReadPosition(v, out ax, out ay, out az))   // #325: answered, not the generic "Game message failed"
            {
                Log("Co-op: exit asked for by " + Session.PlayerName(fromPlayer) + " refused: its position is not a number");
                Session.Refuse(fromPlayer, "exit not taken: the exit's position sent was not a number", new Dictionary<string, string> { { "kind", "exit" } });
                return;
            }
            Vector3 at = new Vector3(ax, ay, az);
            // The same object on both machines: same scene id, or failing that the same place and destination.
            AreaTransition best = IdsFindExit(Value(v, "id"));
            float bestDistance = 3f;
            if (best == null)
            {
                foreach (AreaTransition exit in UnityEngine.Object.FindObjectsOfType<AreaTransition>())
                {
                    if (exit == null || !exit.isActiveAndEnabled || exit.MapObject == null || !exit.MapObject.IsInGame) continue;
                    float d = Vector3.Distance(exit.transform.position, at);
                    if (d <= bestDistance && (exit.AreaEnterPoint == null || exit.AreaEnterPoint.AssetGuid == Value(v, "to"))) { best = exit; bestDistance = d; }
                }
                if (best != null) IdsUsedPosition("exit", Value(v, "id"), best.name, bestDistance);
            }
            if (best == null) { Log("Exit asked for by " + Session.PlayerName(fromPlayer) + " ('" + Value(v, "name") + "') is not usable here; ignored"); Session.Refuse(fromPlayer, "that exit cannot be used on the host right now"); return; }
            string claimKey = best.GetInstanceID().ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (_exitClaim.Refuses(claimKey, fromPlayer, Time.realtimeSinceStartup))   // n-edge A6/E6: two players, two exits
            {
                string claimed = "the party is already heading to " + (_exitClaim.Name == "" ? "another exit" : "'" + _exitClaim.Name + "'") + " (chosen by " + _exitClaim.Who + " a moment ago)";
                Log("Co-op: exit '" + Value(v, "name") + "' asked for by " + Session.PlayerName(fromPlayer) + " refused: " + claimed);
                Session.Refuse(fromPlayer, "exit not taken: " + claimed, new Dictionary<string, string> { { "kind", "exit" } });
                return;
            }
            string heldFor = _exitBusy.Refuse(fromPlayer, ExitOthers(), Time.realtimeSinceStartup);   // n-edge E7: someone's level-up or deal would be lost
            if (heldFor != null)
            {
                Log("Co-op: exit '" + Value(v, "name") + "' asked for by " + Session.PlayerName(fromPlayer) + " held once: " + heldFor);
                Session.Refuse(fromPlayer, "exit not taken yet: " + heldFor, new Dictionary<string, string> { { "kind", "exit" } });
                return;
            }
            _hostExitPassedAt = Time.realtimeSinceStartup;   // the party's orders for this exit are not held again as the host's own
            string result = ConfirmExitNote(StartExit(best));
            if (result == null || !result.StartsWith("fail")) _exitClaim.Took(claimKey, Value(v, "name"), fromPlayer, Session.PlayerName(fromPlayer), Time.realtimeSinceStartup);
            FeedbackAnswerFailed(fromPlayer, "exit", result);
            Log("Exit to '" + Value(v, "name") + "' asked for by " + Session.PlayerName(fromPlayer) + ": " + result);
            _pendingExit = best;
            // When the party reaches the exit, the host's game may first show the "trophies left" window (loot still
            // lying in the area). That choice is the host's; tell the others why nothing happens yet.
            bool lootLeft = false;
            try { lootLeft = !best.SuppressLoot && Kingmaker.Utility.MassLootHelper.CanLootZone(); } catch (Exception) { }
            Session.SendGameTo(fromPlayer, "exit.answer", new Dictionary<string, string> { { "result", result }, { "loot", lootLeft ? "1" : "0" } });
        }
#endif

#if !COOP_STUBS
        // ---------------------------------------------------------------- the world map, clicked on a client
        //
        // Travel on the world map moves the game clock and rolls encounters (MapMovementController.Tick and
        // RandomEncountersController.RollTravelEncounter only do anything while GlobalMapRules.PartyInTravel). So only
        // the host travels. A client's click is cancelled here and sent to the host as "map.travel", naming the target
        // by blueprint guid; the host makes the same call its own click would. The client's pawn stays where it is;
        // when the host stops, the state check (story.hours) makes the client load the host's world-map save.

        float _lastMapAsk = -100f;
        string _lastMapAskKey = "";

        static string MapPositionText(Kingmaker.Globalmap.State.MapPosition pos, Dictionary<string, string> v)
        {
            if (pos == null) return "";
            v["loc"] = GuidOf(pos.Location);
            v["edge"] = GuidOf(pos.Edge);
            v["edgePos"] = pos.EdgePosition.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            return pos.Location != null ? pos.Location.name : pos.Edge != null ? pos.Edge.name + "@" + v["edgePos"] : "?";
        }

        static Kingmaker.Globalmap.State.MapPosition MapPositionFrom(Dictionary<string, string> v)
        {
            var location = ResourcesLibrary.TryGetBlueprint<Kingmaker.Globalmap.Blueprints.BlueprintLocation>(Value(v, "loc"));
            if (location != null) return new Kingmaker.Globalmap.State.MapPosition(location);
            var edge = ResourcesLibrary.TryGetBlueprint<Kingmaker.Globalmap.Blueprints.BlueprintMapEdge>(Value(v, "edge"));
            float at;
            if (edge != null && float.TryParse(Value(v, "edgePos"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out at))
                return new Kingmaker.Globalmap.State.MapPosition(edge, at);
            return null;
        }

        /// <summary>Hook: a world-map click. On a client: sends it to the host and returns false (cancelled here).</summary>
        public bool OnMapClick(string kind, Kingmaker.Globalmap.GlobalMapLocation location, Kingmaker.Globalmap.State.MapPosition pos, Kingmaker.Globalmap.State.LocationData data = null)
        {
            if (ApplyingRemote || Session == null || !Session.HostDecidesOutcomes) return true;
            var v = new Dictionary<string, string> { { "kind", kind } };
            string what = kind;
            if (location != null) { v["loc"] = GuidOf(location.Blueprint); what += " " + (location.Blueprint != null ? location.Blueprint.name : "?"); }
            if (pos != null) what += " " + MapPositionText(pos, v);
            if (data != null) { v["loc"] = GuidOf(data.Blueprint); what += " " + (data.Blueprint != null ? data.Blueprint.name : "?"); }
            if (kind == "break") { string want = MapTravelNotes.BreakWant(MaptravelOn && _mapTravel.Heard > 0, _mapTravel.Travelling); if (want != null) { v["want"] = want; what += " (" + want + ")"; } }   // n-edge A3
            AskHostOnMap(v, what);
            return false;
        }

        /// <summary>Hook: a click on a direction marker (a point on a road). Sent as its map position.</summary>
        public bool OnMapMarker(Kingmaker.Globalmap.GlobalMapUiDirectionMarker marker)
        {
            if (ApplyingRemote || Session == null || !Session.HostDecidesOutcomes) return true;
            if (marker == null) return false;
            var v = new Dictionary<string, string> { { "kind", "marker" } };
            string what = "marker " + MapPositionText(marker.Position, v);
            if (marker.DirectionLocation != null) v["dir"] = GuidOf(marker.DirectionLocation.Blueprint);
            AskHostOnMap(v, what);
            return false;
        }

        static readonly System.Reflection.FieldInfo TeleportDestination = typeof(Kingmaker.UI.GlobalMap.Teleport.TeleportModel).GetField("m_Destination", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        /// <summary>Hook: the teleport-circle window's Go. The destination is a private field of the model.</summary>
        public bool OnMapTeleport(Kingmaker.UI.GlobalMap.Teleport.TeleportModel model)
        {
            if (ApplyingRemote || Session == null || !Session.HostDecidesOutcomes) return true;
            var destination = TeleportDestination == null ? null : TeleportDestination.GetValue(model) as Kingmaker.Globalmap.GlobalMapLocation;
            if (destination == null) return false;
            AskHostOnMap(new Dictionary<string, string> { { "kind", "teleport" }, { "loc", GuidOf(destination.Blueprint) } }, "teleport to " + destination.Blueprint.name);
            return false;
        }

        void AskHostOnMap(Dictionary<string, string> v, string what)
        {
            // One click can reach two hooks (OnBreak from a key and the button); ask once per second for the same thing.
            string key = string.Join("|", v.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value).ToArray());
            if (key == _lastMapAskKey && Time.realtimeSinceStartup - _lastMapAsk < 1f) return;
            _lastMapAsk = Time.realtimeSinceStartup; _lastMapAskKey = key;
            if (MaptravelRefuseClick(v, what)) return;   // thread "maptravel" (#149): the host's party is already travelling
            Log("World map: " + what + " clicked here; the host leads travel, asking the host");
            SendRequest("map.travel", "map", "your world-map click", 15, v);   // #430 step 4: tracked
        }

        /// <summary>Host: why the party cannot be moved on the world map right now, or null.</summary>
        static string MapBusy(Kingmaker.Globalmap.GlobalMapRules rules, bool encounterAllowed)
        {
            Game game = Game.Instance;
            string paused = ConfirmMapPaused();
            if (paused != null) return paused;
            if (game.CurrentMode != GameModeType.GlobalMap) return "the host is not on the world map (" + game.CurrentMode + ")";
            if (rules == null) return "the world map is not ready";
            if (game.CutsceneLock) return "a cutscene is running";
            if (game.DialogController.Dialog != null) return "a conversation is running";
            if (!encounterAllowed && Kingmaker.Globalmap.GlobalMapRules.State.CurrentEncounterData != null) return "an encounter is waiting for the host";
            if (rules.PathsVisual != null && rules.PathsVisual.LockControls) return "the map controls are locked";
            return null;
        }

        void ApplyMapRequest(Dictionary<string, string> v, int fromPlayer)
        {
            var rules = Kingmaker.Globalmap.GlobalMapRules.Instance;
            string kind = Value(v, "kind");
            string result = MapBusy(rules, kind == "encounter");
            if (result == null) result = MaptravelHostRefusal(rules, kind);   // thread "maptravel" (#149): no turning round a travelling party
            if (result == null) result = DoMapRequest(rules, kind, v);
            Log("World map " + kind + " asked for by " + Session.PlayerName(fromPlayer) + ": " + result);
            FeedbackAnswerFailed(fromPlayer, "world map", result);
            Session.SendGame("map.answer", new Dictionary<string, string> { { "kind", kind }, { "result", result }, { "by", fromPlayer.ToString(System.Globalization.CultureInfo.InvariantCulture) } });
        }

        /// <summary>Host: the same calls the host's own clicks end in (GlobalMapMessageBox.Accept, the marker, the compass, the buttons).</summary>
        static string DoMapRequest(Kingmaker.Globalmap.GlobalMapRules rules, string kind, Dictionary<string, string> v)
        {
            var state = Kingmaker.Globalmap.GlobalMapRules.State;
            var blueprint = ResourcesLibrary.TryGetBlueprint<Kingmaker.Globalmap.Blueprints.BlueprintLocation>(Value(v, "loc"));
            var location = blueprint == null ? null : rules.GetLocationObject(blueprint);
            switch (kind)
            {
                case "location":
                    if (location == null) return "fail: no such location here";
                    if (!location.Data.EdgesOpened) return "fail: no known road to " + blueprint.name;   // the message box's own rule
                    if (blueprint == state.PartyLocation) return "fail: the party is already there";
                    rules.GoToLocationRevealed(location);
                    return rules.PartyInTravel ? "travelling to " + blueprint.name : "fail: no path to " + blueprint.name;
                case "direction":
                    if (location == null) return "fail: no such location here";
                    rules.TravelByDirection(location);
                    return rules.PartyInTravel ? "travelling towards " + blueprint.name : "fail: cannot head that way";
                case "marker":
                case "position":
                {
                    var pos = MapPositionFrom(v);
                    if (pos == null) return "fail: unknown map position";
                    if (kind == "marker")
                        foreach (var marker in UnityEngine.Object.FindObjectsOfType<Kingmaker.Globalmap.GlobalMapUiDirectionMarker>())
                            if (marker != null && marker.Position != null && marker.Position.IsSame(pos)) { rules.GoToMarker(marker); return rules.PartyInTravel ? "travelling to the marker" : "fail: no path to the marker"; }
                    rules.TravelToMapPosition(pos);
                    return rules.PartyInTravel ? "travelling to the position" : "fail: no path to the position";
                }
                case "break":
                {
                    string already = MapTravelNotes.BreakAlready(Value(v, "want"), state.TravelData != null && state.TravelData.Walking);   // n-edge A3: no "want" from an older build: the toggle as before
                    if (already != null) return already;
                }
                    rules.OnBreak();   // the game's own toggle: stops a walking party, resumes a stopped journey
                    return rules.PartyInTravel ? "travel resumed" : "travel paused";
                case "stop":
                    if (state.TravelData != null && state.TravelData.Walking) state.TravelData.Stop();
                    return "travel paused";
                case "enter":
                    if (rules.PartyInTravel) return "fail: the party is travelling";
                    if (state.PartyLocation == null) return "fail: the party is not at a location";
                    if (blueprint != null && blueprint != state.PartyLocation) return "fail: the host's party is at " + state.PartyLocation.name;
                    rules.EnterLocation();
                    return "entering " + state.PartyLocation.name;
                case "encounter":
                    if (state.CurrentEncounterData == null) return "fail: no encounter is waiting";
                    rules.EnterEncounter();
                    return "entering the encounter";
                case "teleport":
                    if (location == null) return "fail: no such location here";
                    if (!rules.Teleport.CanTeleportSomewhere(location)) return "fail: cannot teleport to " + blueprint.name;
                    rules.Teleport.SetDestination(location);
                    rules.Teleport.Go();
                    return "teleported to " + blueprint.name;
                case "claim":
                    if (location == null || blueprint != state.PartyLocation) return "fail: the host's party is not at that resource";
                    if (location.Data.Resource != Kingmaker.Globalmap.State.LocationData.ResourceStateType.CanClaim) return "fail: the resource cannot be claimed (" + location.Data.Resource + ")";
                    location.Data.ClaimResource();
                    return "claimed " + blueprint.name;
            }
            return "fail: unknown request " + kind;
        }

        // ---------------------------------------------------------------- the kingdom, on a client
        //
        // Kingdom management is the host's. On a client the methods a kingdom-screen click commits through are
        // cancelled with a log line. Some of them are also run by the story (KingdomActionFillSettlement,
        // KingdomActionImproveSettlement, KingdomActionRemoveEvent) or by the kingdom's own day
        // (AutoAssignLeaders); those are cancelled only while the kingdom screens are open ("screen" hooks).
        // The host's changes reach clients through story.kingdom in the state check and the host's save.

        float _lastKingdomRefusal = -100f;
        public int KingdomActionsCancelled;

        static bool KingdomScreenOpen
        {
            get { GameModeType mode = Game.Instance.CurrentMode; return mode == GameModeType.Kingdom || mode == GameModeType.KingdomSettlement; }
        }

        /// <summary>Hook: a kingdom action is about to be committed here. False cancels it.</summary>
        public bool OnKingdomAction(System.Reflection.MethodBase method, bool onlyOnScreen)
        {
            if (ApplyingRemote || Session == null || Session.Mode == SessionMode.Offline) return true;
            if (Session.Mode == SessionMode.Host)
            {
                // Tell the others at once that the kingdom changed (they compare story.kingdom and load the host's save).
                Session.MarkStoryChanged();
                return true;
            }
            if (!Session.HostDecidesOutcomes) return true;
            if (onlyOnScreen && !KingdomScreenOpen) return true;
            KingdomActionsCancelled++;
            string name = method == null ? "?" : method.DeclaringType.Name + "." + method.Name;
            if (Time.realtimeSinceStartup - _lastKingdomRefusal > 2f)
            {
                _lastKingdomRefusal = Time.realtimeSinceStartup;
                Log("Kingdom: " + name + " cancelled here; only the host manages the kingdom (its changes arrive with its save)");
                LocalRefuseShow("kingdom", "only the host manages the kingdom; its changes reach you with its save");   // #38
            }
            return false;
        }

        /// <summary>
        /// A fingerprint of what kingdom actions change. Not the day: each copy runs its own clock (up to an hour apart),
        /// so a day boundary would differ for a moment; the day is sent apart, outside story.*.
        /// </summary>
        string KingdomPrint()
        {
            var k = Kingmaker.Kingdom.KingdomState.Instance;
            if (k == null) return "none";
            var parts = new List<string>
            {
                "founded=" + Kingmaker.Kingdom.KingdomState.Founded, "turn=" + k.CurrentTurn, "bp=" + k.BuildPoints,
                "unrest=" + k.Unrest, "name=" + k.KingdomName, "resources=" + k.Resources.Count, "finished=" + k.FinishedEvents.Count
            };
            foreach (var leader in k.Leaders)
                parts.Add("leader." + leader.Type + "=" + (leader.LeaderSelection == null || leader.LeaderSelection.Empty ? "" : GuidOf(leader.LeaderSelection.Blueprint)));
            var events = new List<string>();
            foreach (var e in k.ActiveEvents)
            {
                var t = e.AssociatedTask;
                events.Add(GuidOf(e.EventBlueprint) + "@" + (e.Region != null ? GuidOf(e.Region.Blueprint) : "") + ":" + e.StartedOn
                    + (t == null ? "" : ":" + t.IsStarted + ":" + (t.AssignedLeader != null ? t.AssignedLeader.Type.ToString() : "")));
            }
            foreach (var t in k.ActiveTasks)
                if (!(t is Kingmaker.Kingdom.Tasks.KingdomTaskEvent))
                    events.Add(t.GetType().Name + "@" + (t.Region != null ? GuidOf(t.Region.Blueprint) : "") + ":" + t.StartedOn + ":" + t.IsStarted + ":" + (t.AssignedLeader != null ? t.AssignedLeader.Type.ToString() : ""));
            events.Sort(StringComparer.Ordinal);
            parts.Add("events=" + events.Count + ":" + Fingerprint(events));
            var regions = new List<string>();
            foreach (var r in k.Regions)
            {
                string s = GuidOf(r.Blueprint) + ":" + (r.IsClaimed ? "c" : "") + (r.IsUpgraded ? "u" : "");
                if (r.Settlement != null)
                    s += ":" + r.Settlement.Level + ":" + Fingerprint(r.Settlement.Buildings.Select(new Func<Kingmaker.Kingdom.Settlements.SettlementBuilding, string>(CtBuildingPrint)).OrderBy(x => x, StringComparer.Ordinal));
                regions.Add(s);
            }
            regions.Sort(StringComparer.Ordinal);
            parts.Add("regions=" + regions.Count + ":" + Fingerprint(regions));
            List<string> deep = KingdomDeepPrint(k);   // switch kingdomdeep (GameBridge.Kingdomdeep.cs): kbuffs, kdecks, ktimeline (copied in place), deep (the host's save)
            if (deep != null) parts.AddRange(deep);
            return AuditKingdomText(parts);   // readable, so a difference says which part
        }
#endif

        /// <summary>Hooked after SaveManager.PrepareSave, which gives a new save its place under the usual folder directly.</summary>
        public static void MoveNewSave(SaveInfo save)
        {
            if (SaveFolderOverride == null || save == null || string.IsNullOrEmpty(save.FolderName)) return;
            string usual = Path.Combine(Kingmaker.Utility.ApplicationPaths.persistentDataPath, SaveManager.SaveFolderName);
            if (!save.FolderName.StartsWith(usual, StringComparison.Ordinal)) return;
            save.FolderName = SaveFolderOverride + save.FolderName.Substring(usual.Length);
#if !COOP_STUBS
            // PrepareSave already made the writer from the usual path, and the save thread writes through it: it first
            // deletes any file of that name in the usual folder (ZipSaver.Clear) and, for a new save, leaves the file
            // there. Give the writer the new place too.
            // ZipSaver (the only kind PrepareSave makes in 2.1.7b) is internal; its constructor takes the path.
            if (save.Saver != null) save.Saver = (ISaver)Activator.CreateInstance(save.Saver.GetType(), save.FolderName);
#endif
        }

        /// <summary>Remove this mod's older saves, keeping the newest few. Only saves named "Coop sync" are touched.</summary>
        void TidyCoopSaves(int keep)
        {
            try
            {
                var manager = Game.Instance.SaveManager;
                manager.UpdateSaveListIfNeeded(false);
                var mine = new List<SaveInfo>();
                // Never in the game's usual saves folder: only in a folder this copy was explicitly given.
                if (SaveFolderOverride == null) return;
                string folder = Path.GetFullPath(SaveFolderOverride);
                foreach (SaveInfo save in manager)
                {
                    if (save == null || save == _syncSave || save.Name == null || !save.Name.StartsWith("Coop sync")) continue;
                    // Only in the folder in use now: the list can still hold entries from a folder used before.
                    if (string.IsNullOrEmpty(save.FolderName) || !Path.GetFullPath(save.FolderName).StartsWith(folder, StringComparison.Ordinal)) continue;
                    mine.Add(save);
                }
                foreach (SaveInfo old in mine.OrderByDescending(s => s.SystemSaveTime).Skip(keep))
                {
                    Log("Removing old co-op save '" + old.Name + "' from " + old.SystemSaveTime.ToString("yyyy-MM-dd HH:mm"));
                    manager.DeleteSave(old);
                }
            }
            catch (Exception ex) { Log("Could not tidy old co-op saves: " + ex.Message); }
        }

        // ---------------------------------------------------------------- test bot

        public bool Stuck { get { return InGame && Game.Instance.CurrentMode == GameModeType.GameOver; } }

        public bool AtMainMenu
        {
            get { return !LoadingProcess.Instance.IsLoadingInProcess && UnityEngine.Object.FindObjectOfType<MainMenu>() != null; }
        }

        /// <summary>Loads the newest save this mod made for the other players (file name contains "Coop_sync").</summary>
        public string LoadLatestCoopSave()
        {
            var dir = new DirectoryInfo(SaveFolder);
            FileInfo newest = dir.Exists ? dir.GetFiles("*Coop_sync*.zks").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault() : null;
            if (newest == null && AtMainMenu) return "no co-op save found in " + SaveFolder + "; starting a new game instead: " + NewgameStart();   // src/Newgame.cs
            if (newest == null) return "no co-op save found in " + SaveFolder;
            return LoadSave(newest.FullName) ? "loading " + newest.Name : "could not load " + newest.Name;
        }

        ItemsCollection _botLoot;
        readonly Untilquiet _untilQuiet = new Untilquiet();   // "answer ... until-quiet" (src/Untilquiet.cs)
        readonly Answerended _answerEnded = new Answerended();   // "answer ... if-open" after an answer ended the conversation (src/Answerended.cs)
        ItemSlot _botSlot;
        ItemEntity _botItem;

        /// <summary>
        /// After BotUnit found nothing: whether the party list or the reserve holds a member of that name (or index of
        /// PartyCharacters) and in what state (src/Memberwhy.cs). Game members: Player.PartyCharacters, RemoteCompanions,
        /// EntityDataBase.IsInGame, UnitEntityData.IsDetached, CharacterName (all used elsewhere in the mod).
        /// </summary>
        string BotMemberWhy(string which)
        {
            try
            {
                Player player = Game.Instance.Player;
                Func<UnitEntityData, bool> named = u => u != null && string.Equals(u.CharacterName, which, StringComparison.OrdinalIgnoreCase);
                UnitEntityData inParty = player.PartyCharacters.Select(r => r.Value).FirstOrDefault(named);
                bool reserve = inParty == null && player.RemoteCompanions.Select(r => r.Value).Any(named);
                return Memberwhy.Why(which, inParty != null, reserve, inParty != null && inParty.IsInGame, inParty != null && inParty.IsDetached);
            }
            catch (Exception ex) { return " (could not look further: " + ex.GetType().Name + ")"; }
        }

        UnitEntityData BotUnit(string which)
        {
            List<UnitEntityData> party = RealControllable(Game.Instance.Player);
            int index;
            if (int.TryParse(which, out index)) return index >= 0 && index < party.Count ? party[index] : null;
            return party.FirstOrDefault(u => string.Equals(u.CharacterName, which, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// One scripted action for the test bot, done the way a player's click would do it: by giving the unit a
        /// real order, so it passes through the same hook as everything else. Returns "ok: ..." or "fail: ...".
        /// </summary>
        public string BotAction(string[] w, Session session)
        {
            Stalls.Step(string.Join(" ", w));   // thread "stallwatch": named in a stall line
            if (w.Length > 0) _answerEnded.Saw(w[0]);   // src/Answerended.cs: a conversation start forgets the last answer
            { string time = BotTime(w, session); if (time != null) return time; }
            { string botrest = BotrestAction(w, session); if (botrest != null) return botrest; }   // part "botrest": rest-state, camp-role, fatigue-set
            { string botspeed = BotMoveSpeed(w); if (botspeed != null) return botspeed; }   // part "botspeed": move-speed
            { string rng = RngBotAction(w, session); if (rng != null) return rng; }
            { string soak = BotSoak(w, session); if (soak != null) return soak; }   // thread "soak" (some work outside a game)
            { string autonomy = AutonomyBotAction(w); if (autonomy != null) return autonomy; }
            { string precheck = BotPrecheck(w, session); if (precheck != null) return precheck; }
            { string playreport = BotPlayreport(w); if (playreport != null) return playreport; }   // thread "playreport"
            { string guard = GuardBotAction(w, session); if (guard != null) return guard; }
            { string hookcheck = HookcheckBotAction(w); if (hookcheck != null) return hookcheck; }
            { string foreign = BotForeign(w); if (foreign != null) return foreign; }   // issue #44
            { string blackbox = BlackboxBotAction(w, session); if (blackbox != null) return blackbox; }
            { string perf = FramecostBotAction(w, session); if (perf != null) return perf; }   // thread "framecost"
            { string mem = LoadmemBotAction(w, session); if (mem != null) return mem; }   // #424
            { string activity = ActivityBotAction(w, session); if (activity != null) return activity; }   // thread "activity" (#55)
            { string itemuse = ItemuseBotAction(w, session); if (itemuse != null) return itemuse; }   // thread "itemuse" (#146)
            { string door = DoorBotAction(w, session); if (door != null) return door; }   // thread "door" (#220)
            { string d20 = D20ChanceBotAction(w, session); if (d20 != null) return d20; }   // blueprint scan 2026-12-08
            { string pit = PitBotAction(w, session); if (pit != null) return pit; }   // thread "pit" (#262)
            { string dlcimport = DlcimportBotAction(w, session); if (dlcimport != null) return dlcimport; }   // issue #374
            { string buffparams = BuffparamsBotAction(w, session); if (buffparams != null) return buffparams; }   // #366
            { string botalign = BotalignAction(w, session); if (botalign != null) return botalign; }   // risk walkthrough-early item 17: alignment-set
            { string botswitches = BotswitchesAction(w, session); if (botswitches != null) return botswitches; }   // run C gaps list: stop/hold, wear-same, dlc-item-add, healthtrig-hit
            { string botmid = BotmidAction(w, session); if (botmid != null) return botmid; }   // middle-chapter risk scenarios (docs/risks/COVERAGE.md)
            { string healthtrig = HealthtrigBotAction(w, session); if (healthtrig != null) return healthtrig; }   // #386
            { string itemtrig = ItemtrigBotAction(w, session); if (itemtrig != null) return itemtrig; }   // game data scan row 11
            { string loottrig = LoottrigBotAction(w, session); if (loottrig != null) return loottrig; }   // scene scan High risk
            { string npccheck = NpccheckBotAction(w, session); if (npccheck != null) return npccheck; }   // game data scan row 5
            { string objcheck = ObjcheckBotAction(w, session); if (objcheck != null) return objcheck; }   // weak-spot item 8
            { string ruleswatch = RuleswatchBotAction(w, session); if (ruleswatch != null) return ruleswatch; }   // weak-spot item 9
            { string zonecheck = ZonecheckBotAction(w, session); if (zonecheck != null) return zonecheck; }   // blueprint scan S4
            { string dialoghist = DialoghistBotAction(w, session); if (dialoghist != null) return dialoghist; }   // blueprint scan S5
            { string dlgfixword = DialogfixBotAction(w, session); if (dlgfixword != null) return dlgfixword; }   // switches dialogfix, dlgreplace (counters, drift)
            { string buildcheck = BuildcheckBotAction(w, session); if (buildcheck != null) return buildcheck; }   // weak spots 6, 7, 14: build-print
            { string poolsync = PoolsyncBotAction(w, session); if (poolsync != null) return poolsync; }   // game data scan row 4
            { string bottiming = BotTimingAction(w, session); if (bottiming != null) return bottiming; }   // risk rows "timing": kill-pool
            { string zone = ZoneBotAction(w, session); if (zone != null) return zone; }   // switch "zonehost"
            { string hostlist = HostlistBotAction(w, session); if (hostlist != null) return hostlist; }   // thread "hostlist" (#388)
            { string guardhost = GuardhostBotAction(w, session); if (guardhost != null) return guardhost; }   // scene scan row 4
            { string spawnpick = SpawnpickBotAction(w, session); if (spawnpick != null) return spawnpick; }   // scene scan row 3
            { string climb = ClimbBotAction(w, session); if (climb != null) return climb; }   // scene scan row 2 ("listteleport")
            { string scriptroll = ScriptBotAction(w, session); if (scriptroll != null) return scriptroll; }   // thread "scriptroll" (#376)
            { string botchecks = BotChecksAction(w, session); if (botchecks != null) return botchecks; }   // autocheck-kill, spot-hidden, spot-count, sees (src/Game/GameBridge.BotChecks.cs)
            { string abil = AbilBotAction(w, session); if (abil != null) return abil; }   // thread "abil" (#219)
            { string confuse = ConfuseBotAction(w, session); if (confuse != null) return confuse; }   // thread "confuse" (#218 step 3)
            { string origins = OrderoriginBotAction(w); if (origins != null) return origins; }   // design #436 "orderorigin"
            { string gearowner = GearownerBotAction(w, session); if (gearowner != null) return gearowner; }   // thread "gearowner" (#147)
            { string enter = EnterBotAction(w); if (enter != null) return enter; }   // thread "enternow" (#235)
            { string onesided = OnesidedBotAction(w, session); if (onesided != null) return onesided; }   // thread "onesided" (#194)
            { string inspect = InspectBotAction(w, session); if (inspect != null) return inspect; }   // issue #384
            { string arealist = ArealistBotAction(w, session); if (arealist != null) return arealist; }   // part "areafollow" (#368)
            { string arearound = ArearoundBotAction(w, session); if (arearound != null) return arearound; }   // scripted rolls in area rounds (src/Arearound.cs)
            { string prone = ProneBotAction(w, session); if (prone != null) return prone; }   // part "prone" (#266)
            { string mirror = MirrorBotAction(w, session); if (mirror != null) return mirror; }   // part "mirror" (#267)
            { string killhost = KillhostBotAction(w, session); if (killhost != null) return killhost; }   // issue #367
            { string savebuff = SavebuffBotAction(w, session); if (savebuff != null) return savebuff; }   // issue #366
            { string atk = AttackrollBotAction(w, session); if (atk != null) return atk; }   // #369 "attackhost", "visiblehold"
            { string rolls = RollsBotAction(w, session); if (rolls != null) return rolls; }   // srhost, dispelhost, dialogcue counters
            { string roundsave = RoundsaveBotAction(w, session); if (roundsave != null) return roundsave; }   // part "roundsave" (#365)
            { string weather = WeatherBotAction(w, session); if (weather != null) return weather; }   // thread "weather" (#213)
            { string alignsync = AlignsyncBotAction(w, session); if (alignsync != null) return alignsync; }   // thread "alignsync"
            { string neglsync = NeglsyncBotAction(w, session); if (neglsync != null) return neglsync; }   // thread "neglsync"
            { string factdata = FactdataBotAction(w, session); if (factdata != null) return factdata; }   // thread "factdata"
            { string scenes = ScenesetsBotAction(w, session); if (scenes != null) return scenes; }   // thread "scenesets": scenes-print
#if !COOP_STUBS
            { string levelcheck = LevelcheckBotAction(w, session); if (levelcheck != null) return levelcheck; }   // #430 step 3
            { string showgo = ShowgameoverBotAction(w, session); if (showgo != null) return showgo; }   // issue #532
            { string questclock = QuestclockBotAction(w, session); if (questclock != null) return questclock; }   // issue #372
            { string storybox = StoryboxBotAction(w, session); if (storybox != null) return storybox; }   // issue #375
#endif
            { string mapkey = MapkeyBotAction(w, session); if (mapkey != null) return mapkey; }   // thread "mapkey" (#214)
            { string dlgcross = DlgcrossBotAction(w, session); if (dlgcross != null) return dlgcross; }   // thread "dlgcross" (#148)
            if (w[0] == "dlgspeaker" && session != null && session.Mode != SessionMode.Offline) return BotDlgspeaker(w);   // thread "dlgspeaker"
            { string whopaused = WhopausedBotAction(w, session); if (whopaused != null) return whopaused; }   // thread "whopaused" (#35)
            { string autopause = AutopauseBotAction(w, session); if (autopause != null) return autopause; }   // part "autopause" (#217)
            { string travelsave = TravelsaveBotAction(w, session); if (travelsave != null) return travelsave; }   // thread "travelsave" (#187)
            { string maptravel = MaptravelBotAction(w, session); if (maptravel != null) return maptravel; }   // thread "maptravel" (#149)
            { string campnote = CampnoteBotAction(w, session); if (campnote != null) return campnote; }   // thread "campnote" (#212)
            { string partynote = PartywatchBotAction(w, session); if (partynote != null) return partynote; }   // #311
            { string ownlayout = OwnlayoutBotAction(w, session); if (ownlayout != null) return ownlayout; }   // #383
            { string encounter = EncounterBotAction(w, session); if (encounter != null) return encounter; }   // thread "encounter" (#210)
            { string botmap = BotmapBotAction(w, session); if (botmap != null) return botmap; }   // #354 B: world-map and camp shortcuts
            { string localrefuse = LocalRefuseBotAction(w, session); if (localrefuse != null) return localrefuse; }   // thread "localrefuse" (#38)
            { string copyitem = CopyitemBotAction(w, session); if (copyitem != null) return copyitem; }   // thread "copyitem" (#90)
            { string castfix = CastfixBotAction(w, session); if (castfix != null) return castfix; }   // thread "castfix" (#208)
            { string castcheck = CastcheckBotAction(w, session); if (castcheck != null) return castcheck; }   // thread "castcheck" (#89)
            { string fizzle = FizzleBotAction(w, session); if (fizzle != null) return fizzle; }   // thread "fizzle" (#324 item 3)
            { string castwait = CastwaitBotAction(w, session); if (castwait != null) return castwait; }   // switch "castwait"
            { string combatcheck = CombatcheckBotAction(w, session); if (combatcheck != null) return combatcheck; }   // thread "combatcheck" (#368, #324, #216)
            { string clog = ClogBotAction(w, session); if (clog != null) return clog; }   // thread "clog" (#91)
            { string logfile = LogfileBotAction(w); if (logfile != null) return logfile; }   // thread "logfile" (#153)
            { string spellcast = SpellcastBotAction(w, session); if (spellcast != null) return spellcast; }   // thread "spellcast" (#163)
            { string spellprep = SpellprepBotAction(w, session); if (spellprep != null) return spellprep; }   // thread "spellprep" (#198)
            { string botcombat = BotcombatAction(w, session); if (botcombat != null) return botcombat; }   // part "botcombat" (#354 E)
            { string botdice = BotdiceAction(w, session); if (botdice != null) return botdice; }   // part "botdice": poison and disease risks (wiki-systems M)
            { string botsaves = BotsavesAction(w, session); if (botsaves != null) return botsaves; }   // #354 F: the game's own saves, the rescue save (#331)
            { string botsummon = BotsummonAction(w, session); if (botsummon != null) return botsummon; }   // part "botsummon" (#445): a real summon, ordered by its summoner's player
            { string botchange = BotchangeAction(w, session); if (botchange != null) return botchange; }
            { string botpet = BotpetAction(w, session); if (botpet != null) return botpet; }   // part "botpet": pet-stats, pet-buff (scenario pet-growth)   // part "botchange": faction, control hold, negative levels, pets, polymorph prints
            { string botcrowd = BotcrowdAction(w, session); if (botcrowd != null) return botcrowd; }   // part "botcrowd": crowd stress test (src/Crowd.cs)
#if !COOP_STUBS
            { string bpdump = BpdumpAction(w); if (bpdump != null) return bpdump; }   // part "bpdump": blueprint contents to text (docs/bpdump.md)
            { string scenedump = ScenedumpAction(w); if (scenedump != null) return scenedump; }   // part "scenedump": level scene contents to text (docs/scenedump.md)
#endif
#if !COOP_STUBS
            // Run 934 epilogue-end: the story's end (Won) puts the host at the main menu, and "always H backup-load" failed
            // there with "not in a game". LoadSave takes the menu's own load path, so the backup loads from the menu too.
            if (w[0] == "backup-load" && !InGame) return BotgiveBackupLoad(w, session);
#endif
            if (!InGame) return "fail: not in a game";
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            Game game = Game.Instance;

            if (w[0] == "pause") { bool was = game.IsPaused; game.IsPaused = true; return "ok: paused" + (was ? " (it was paused already: no pause change goes to the others)" : ""); }
            if (w[0] == "unpause") { bool was = game.IsPaused; game.IsPaused = false; return "ok: unpaused" + (!was ? " (it was not paused: no pause change goes to the others)" : ""); }
            { string recover = BotRecover(w, session); if (recover != null) return recover; }
            string lanes = LanesBotAction(w, session); if (lanes != null) return lanes;
            { string ids = IdsBotAction(w); if (ids != null) return ids; }
#if !COOP_STUBS
            { string botpick = BotpickAction(w, session); if (botpick != null) return botpick; }   // thread "botpick" (spawn-first)
#endif
#if !COOP_STUBS
            { string botspawn = BotspawnAction(w, session); if (botspawn != null) return botspawn; }   // thread "botspawn" (#141)
            { string botrisk2 = Botrisk2BotAction(w, session); if (botrisk2 != null) return botrisk2; }   // part "botrisk2": buff-on, unit-look, strand
            { string cleanup = BotcleanupAction(w, session); if (cleanup != null) return cleanup; }   // #427: the bot's "cleanup" step
            { string campunits = CampunitsBotAction(w, session); if (campunits != null) return campunits; }   // thread "campunits" (#211)
            { string spawnpace = SpawnpaceBotAction(w); if (spawnpace != null) return spawnpace; }   // #435
            { string scriptunits = ScriptunitsBotAction(w, session); if (scriptunits != null) return scriptunits; }   // thread "scriptunits" (#389)
            { string scripttravel = ScripttravelBotAction(w, session); if (scripttravel != null) return scripttravel; }   // thread "scripttravel" (#371)
#endif
            { string kingdom = KingdomBotAction(w); if (kingdom != null) return kingdom; }
            { string kingdomscreen = KingdomscreenBotAction(w, session); if (kingdomscreen != null) return kingdomscreen; }   // #268
            { string toggles = TogglesBotAction(w); if (toggles != null) return toggles; }
            { string selltable = SelltableBotAction(w); if (selltable != null) return selltable; }
            { string shop = BotshopAction(w); if (shop != null) return shop; }   // sell-mark, buyback, take-area
            { string kingdomview = KingdomviewBotAction(w, session); if (kingdomview != null) return kingdomview; }   // #269

            if (w[0] == "take-all")
            {
                if (_botLoot == null) return "fail: nothing was opened to take from";
                int taken = 0; long coins = 0;
                foreach (ItemEntity item in _botLoot.Items.ToList())
                {
                    if (item == null || item.Blueprint == null) continue;
                    if (LooksLikeCoins(item)) { coins += item.Count; _botLoot.Remove(item); }
                    else { taken += item.Count; _botLoot.Transfer(item, game.Player.Inventory); }
                }
                if (coins > 0) game.Player.GainMoney(coins);
                return "ok: took " + taken + " item(s) and " + coins + " gold";
            }

            if (w[0] == "reequip")
            {
                if (_botSlot == null || _botItem == null) return "fail: nothing was unequipped";
                _botSlot.InsertItem(_botItem);
                bool back = _botSlot.MaybeItem == _botItem;
                string name = _botItem.Blueprint.name;
                _botSlot = null; _botItem = null;
                return back ? "ok: put " + name + " back on" : "fail: the game did not accept " + name;
            }

#if !COOP_STUBS   // test-bot actions that use parts of the game the stand-in API in tests/ does not model
            if (w[0] == "rest")
            {
                if (session.Mode == SessionMode.Client) return "fail: only the host can rest the party";
                if (game.Player.IsInCombat) return "fail: the party is in combat";
                if (game.CurrentMode != GameModeType.Default && game.CurrentMode != GameModeType.Pause)
                    return "fail: cannot rest in mode " + game.CurrentMode;

                double hours = 0;
                if (w.Length > 1) double.TryParse(w[1], System.Globalization.NumberStyles.Float, invariant, out hours);
                if (hours < 0 || hours > 24 * 7) return "fail: hours must be between 0 and 168";

                int damageBefore = 0, hpBefore = 0;
                foreach (UnitEntityData u in game.Player.Party) { damageBefore += u.Damage; hpBefore += u.HPLeft; }
                double clockBefore = game.TimeController.GameTime.TotalHours;

                // The game's own scripted rest (what the FakePartyRest game action runs with Immediate set).
                // immediate == true: applies the rest to every living character of the player at once and
                // returns; no camp screen, no Rest game mode, no rations, no encounter roll, no clock change.
                game.RestController.StartScripted(true);

                // The immediate rest leaves the clock alone, so move it here when asked to.
                if (hours > 0) game.AdvanceGameTime(TimeSpan.FromHours(hours));

                int damageAfter = 0, hpAfter = 0;
                foreach (UnitEntityData u in game.Player.Party) { damageAfter += u.Damage; hpAfter += u.HPLeft; }
                double clockAfter = game.TimeController.GameTime.TotalHours;
                Log("Bot rest: party damage " + damageBefore + " -> " + damageAfter + ", game hours " + clockBefore.ToString("0.00", invariant) + " -> " + clockAfter.ToString("0.00", invariant));

                if (damageAfter > 0) return "fail: rested but the party still has " + damageAfter + " damage (was " + damageBefore + ")";
                return "ok: rested, party hit points " + hpBefore + " -> " + hpAfter + ", damage " + damageBefore + " -> 0, game hours "
                    + clockBefore.ToString("0.00", invariant) + " -> " + clockAfter.ToString("0.00", invariant);
            }

            if (w[0] == "where")
            {
                string text = "area " + game.CurrentlyLoadedArea.name + ", mode " + game.CurrentMode + (game.Player.IsInCombat ? ", in combat" : "");
                int exits = 0;
                foreach (AreaTransition exit in UnityEngine.Object.FindObjectsOfType<AreaTransition>())
                    if (exit != null && exit.isActiveAndEnabled && exit.MapObject != null && exit.MapObject.IsInGame && exit.AreaEnterPoint != null) exits++;
                text += ", " + exits + " usable exit(s)";
                Kingmaker.Globalmap.State.GlobalMapState map = game.Player.GlobalMap;
                if (map != null)
                {
                    text += ", world map: at " + (map.PartyLocation != null ? map.PartyLocation.name : "(between places)")
                        + ", last place " + (map.LastLocation != null ? map.LastLocation.name : "(none)")
                        + ", travelling " + (map.TravelData != null && map.TravelData.Walking)
                        + ", miles " + map.MilesTravelled.ToString("0.0", invariant);
                }
                text += ", game time " + game.TimeController.GameTime;   // TimeController.GameTime: see notes, used by the game in GlobalMapRules.EnterLocation
                return "ok: " + text;
            }

            { string trip = BotFieldtrip(w, session); if (trip != null) return trip; }   // goto-area, protect, need, ... (#140)

#endif
#if !COOP_STUBS
            if (w[0] == "people")
            {
                // Who is here: conversations on offer and vendors, nearest first.
                UnitEntityData me = game.Player.MainCharacter.Value;
                var partyHere = new HashSet<UnitEntityData>(game.Player.ControllableCharacters);
                var lines = new List<string>();
                foreach (UnitEntityData u in Game.Instance.State.Units.Where(x => x.IsInGame && !x.Descriptor.State.IsDead && !partyHere.Contains(x)).OrderBy(x => (x.Position - me.Position).magnitude))
                {
                    var part = u.Get<Kingmaker.UnitLogic.Parts.UnitPartInteractions>();
                    var click = part == null ? null : part.SelectClickInteraction(me);
                    int stock = u.VendorInventory != null ? u.VendorInventory.Count() : 0;
                    if (click == null && stock == 0) continue;
                    lines.Add(u.CharacterName + " " + (u.Position - me.Position).magnitude.ToString("0", invariant) + "m" + (click != null ? " " + click.GetType().Name : "") + (stock > 0 ? " stock=" + stock : "") + (me.IsEnemy(u) ? " ENEMY" : ""));
                    if (lines.Count >= 14) break;
                }
                return "ok: " + (lines.Count == 0 ? "nobody here offers a conversation or goods" : string.Join("; ", lines.ToArray())) + BotspawnNote();   // #179: a spawned unit that is made but not in the game says so
            }
            if (w[0] == "regen") return BotRegen(w);
            { string local = BotLocal(w, session); if (local != null) return local; }
            { string vendorStock = BotVendor(w, session); if (vendorStock != null) return vendorStock; }
            { string vendorPrice = BotVendorprice(w); if (vendorPrice != null) return vendorPrice; }
            { string portraits = BotPortraits(w); if (portraits != null) return portraits; }
            { string stash = BotStash(w); if (stash != null) return stash; }
            { string feedback = BotFeedback(w, session); if (feedback != null) return feedback; }
            { string clickfeel = BotClickfeel(w, session); if (clickfeel != null) return clickfeel; }   // #472
            { string motion = BotMotion(w, session); if (motion != null) return motion; }   // #452
            { string facing = BotFacing(w); if (facing != null) return facing; }   // #324 item 5
            { string turns = BotTurns(w, session); if (turns != null) return turns; }
            { string tbset = BotTbset(w, session); if (tbset != null) return tbset; }   // tb-set, tb-end-mine (#143)
            { string guard = BotSettingsGuard(w, session); if (guard != null) return guard; }   // settings-guard
            { string tbhost = TbhostBotAction(w, session); if (tbhost != null) return tbhost; }   // tb-toggle (#379)
            { string tbmore = BotTbmore(w, session); if (tbmore != null) return tbmore; }
            { string traps = BotTraps(w, session); if (traps != null) return traps; }
            { string needs = BotNeeds(w); if (needs != null) return needs; }   // #54
            { string seen = BotSeen(w); if (seen != null) return seen; }
            { string parts = BotParts(w, session); if (parts != null) return parts; }
            { string lootBot = BotLoot(w); if (lootBot != null) return lootBot; }
            { string botfill = BotfillAction(w, session); if (botfill != null) return botfill; }   // thread "botfill" (#142)
            { string reward = RewardBotAction(w, session); if (reward != null) return reward; }   // thread "reward" (switch "rewardhost")
            { string botnewgame = BotNewgameAction(w); if (botnewgame != null) return botnewgame; }   // new game from the main menu (src/Newgame.cs)
            { string botfixture = BotFixtureAction(w, session); if (botfixture != null) return botfixture; }   // chapter fixtures (src/Fixture.cs)
            { string autobackup = BotAutobackupAction(w, session); if (autobackup != null) return autobackup; }   // switch "autobackup": backup-now, backup-restore, backup-list
            { string botfixedit = BotFixtureEditAction(w, session); if (botfixedit != null) return botfixedit; }   // fixture-set / fixture-find / fixture-state (src/Fixtureedit.cs)
            { string dungeon = DungeonkeepBotAction(w, session); if (dungeon != null) return dungeon; }   // COVERAGE row R9: dungeon-fingerprint, dungeon-deeper (src/Dungeonkeep.cs)
            { string dualowner = DualownerBotAction(w, session); if (dualowner != null) return dualowner; }   // part "dualowner": twins-state, twins-link, twins-follow
            { string packdeath = PackdeathBotAction(w, session); if (packdeath != null) return packdeath; }   // switch "packdeath": packdeath-stats, dungeon-state, dungeon-kill-pack (src/Packdeath.cs)
            { string botui = BotuiAction(w, session); if (botui != null) return botui; }   // ui-inv, ui-drag, ui-level, ui-spell, ui-vendor (issue #1114)
            { string botesc = BotescAction(w); if (botesc != null) return botesc; }   // esc-close: the game's Esc menu closed (fixture builds)
            { string bottut = BottutorialAction(w); if (bottut != null) return bottut; }   // tutorial-close: the game's tutorial windows closed (q886)
            { string dlgactor = BotDlgactor(w, session); if (dlgactor != null) return dlgactor; }   // part "dlgactor": random conversation speakers (src/Dlgactor.cs)
            { string botgive = BotgiveAction(w, session); if (botgive != null) return botgive; }   // thread "botgive" (#144, #145, find-traps)
            { string botcamo = BotcamoAction(w, session); if (botcamo != null) return botcamo; }   // camp-camo (read-only)
            { string botartisan = BotartisanAction(w, session); if (botartisan != null) return botartisan; }   // artisan-tier (read-only)
            { string botkingdom = BotKingdomAction(w, session); if (botkingdom != null) return botkingdom; }   // #354 C: kingdom shortcuts
            { string botcurse = BotcurseAction(w, session); if (botcurse != null) return botcurse; }   // botcurse: buff-apply, buff-drop, buff-list
            { string botrisk = BotriskAction(w, session); if (botrisk != null) return botrisk; }   // botrisk: kingdom-finish, resources, pet-state, achievements-state
            { string botthrone = BotThroneAction(w); if (botthrone != null) return botthrone; }   // botthrone: throne-state
            { string botambush = BotAmbushAction(w); if (botambush != null) return botambush; }   // botambush: ambush-state
            { string botsiding = BotSidingAction(w); if (botsiding != null) return botsiding; }   // botsiding: siding-state
            { string botloadsave = BotLoadsaveAction(w, session); if (botloadsave != null) return botloadsave; }   // botloadsave: save-kinds, load-save, loaded-save
            { string botcal = BotCalendarAction(w, session); if (botcal != null) return botcal; }   // risk items G, H: calendar-print, calendar-jump, quest-print, chapter-set   // #354 C: kingdom shortcuts
            { string botparty = BotPartyAction(w, session); if (botparty != null) return botparty; }
            { string partysel = BotPartyselAction(w); if (partysel != null) return partysel; }   // risk S9: partysel-mark / partysel-report
            { string botmerc = BotMercAction(w, session); if (botmerc != null) return botmerc; }   // #312: merc-turn, merc-fill, merc-state   // part "botparty" (#354 A: companions, party, xp, mercenary trace)
            { string storyfix = BotStoryfix(w, session); if (storyfix != null) return storyfix; }   // part "storyfix": story-break, storyfix-print, storyfix-done
            { string lootwin = BotLootwin(w); if (lootwin != null) return lootwin; }
            { string journal = BotJournal(w); if (journal != null) return journal; }   // #547
            { string entities = BotEntities(w, session); if (entities != null) return entities; }   // entity table, step S1
            { string influence = BotInfluence(w); if (influence != null) return influence; }   // #548
            { string rest = BotRestdrift(w, session); if (rest != null) return rest; }   // thread "restdrift"
            { string romance = BotRomance(w); if (romance != null) return romance; }   // risk #26
            { string alignshift = BotAlignShift(w, session); if (alignshift != null) return alignshift; }   // part "alignshift": align-shift
            { string botstory = BotStory(w); if (botstory != null) return botstory; }   // part "botstory": align-print, flags-print
            { string itemstate = BotItemstate(w); if (itemstate != null) return itemstate; }
            { string statehash = BotStatehash(w, session); if (statehash != null) return statehash; }
            { string statedump = BotStatedump(w, session); if (statedump != null) return statedump; }
            { string botscene = BotsceneAction(w, session); if (botscene != null) return botscene; }   // thread "botscene" (#307, #314)
            { string botmemory = BotMemory(w); if (botmemory != null) return botmemory; }   // part "botmemory": check-memory, project-list, soul-jar
            { string botchoice = BotChoice(w); if (botchoice != null) return botchoice; }   // part "botchoice": choice-print
            if (w[0] == "units")
            {
                UnitEntityData me = game.Player.MainCharacter.Value;
                var partyHere = new HashSet<UnitEntityData>(game.Player.ControllableCharacters);
                var names = Game.Instance.State.Units.Where(x => x.IsInGame && !partyHere.Contains(x)).OrderBy(x => (x.Position - me.Position).magnitude)
                    .Select(x => x.CharacterName + "/" + x.Blueprint.name + " " + (x.Position - me.Position).magnitude.ToString("0", invariant) + "m" + (x.Descriptor.State.IsDead ? " dead" : "") + (me.IsEnemy(x) ? " ENEMY" : "") + (x.IsSleeping ? " asleep" : "") + (!x.IsViewActive ? " no-view" : "") + (x.IsInCombat ? " fighting" : "")).Take(25).ToArray();
                return "ok: " + names.Length + " shown: " + string.Join("; ", names);
            }
            if (w[0] == "go-near-container")
            {
                // Run C on 0.9.4 (dialog-reward skipped: "no container ... within 40 m"): host, put the party a few metres
                // from the nearest container of the area (a chest or a bag, empty or not; not the shared stash), so that
                // fill-container finds one. "skip:" when the area has none.
                if (session.Mode == SessionMode.Client) return "fail: only the host moves the party this way";
                UnitEntityData me = game.Player.MainCharacter.Value;
                LootComponent chest = UnityEngine.Object.FindObjectsOfType<LootComponent>()
                    .Where(c => c != null && c.isActiveAndEnabled && c.Loot != null && c.Loot != game.Player.SharedStash)
                    .OrderBy(c => (c.transform.position - me.Position).magnitude).FirstOrDefault();
                if (chest == null) return "skip: no container in this area";
                float gap = 3f;
                if (w.Length > 1) float.TryParse(w[1], System.Globalization.NumberStyles.Float, invariant, out gap);
                Vector3 at = chest.transform.position;
                float before = (at - me.Position).magnitude;
                Vector3 away = me.Position - at; away.y = 0;
                away = away.sqrMagnitude < 0.01f ? new Vector3(1, 0, 0) : away.normalized;
                int n = 0;
                foreach (UnitEntityData member in RealControllable(game.Player))
                {
                    Vector3 side = new Vector3(-away.z, 0, away.x) * (n - 1) * 1.5f;
                    member.CombatState.PreventAttacksOfOpporunityNextFrame = true;
                    member.Position = Kingmaker.View.ObstacleAnalyzer.GetDeepNavmeshPoint(at + away * gap + side, 1.5f);
                    n++;
                }
                return "ok: party moved " + gap.ToString("0", invariant) + " m from the container " + chest.name + " (" + chest.Loot.Items.Count + " item kind(s); it was " + before.ToString("0", invariant) + " m away)";
            }
            if (w[0] == "go-near" && w.Length > 1)
            {
                // Host: put the whole party a few metres from someone (by name), the way a teleport effect does.
                // The host's corrections then move the party on every other copy.
                if (session.Mode == SessionMode.Client) return "fail: only the host moves the party this way";
                UnitEntityData me = game.Player.MainCharacter.Value;
                UnitEntityData target = Game.Instance.State.Units.Where(x => x.IsInGame && !x.Descriptor.State.IsDead
                        && (x.CharacterName.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0 || x.Blueprint.name.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0))
                    .OrderBy(x => (x.Position - me.Position).magnitude).FirstOrDefault();
                if (target == null) return "fail: nobody here is named like '" + w[1] + "'";
                float gap = 6f;
                if (w.Length > 2) float.TryParse(w[2], System.Globalization.NumberStyles.Float, invariant, out gap);
                Vector3 away = me.Position - target.Position; away.y = 0;
                away = away.sqrMagnitude < 0.01f ? new Vector3(1, 0, 0) : away.normalized;
                int n = 0;
                foreach (UnitEntityData member in RealControllable(game.Player))
                {
                    Vector3 side = new Vector3(-away.z, 0, away.x) * (n - 1) * 1.5f;
                    Vector3 spot = Kingmaker.View.ObstacleAnalyzer.GetDeepNavmeshPoint(target.Position + away * gap + side, 1.5f);
                    member.CombatState.PreventAttacksOfOpporunityNextFrame = true;
                    member.Position = spot;
                    n++;
                }
                return "ok: party moved " + gap.ToString("0", invariant) + " m from " + target.CharacterName + " (" + target.Blueprint.name + ")";
            }
            if (w[0] == "set-flag" && w.Length > 1)
            {
                // Set a story flag on this copy only (to test that the host's flags reach the others).
                var flag = ResourcesLibrary.GetBlueprints<BlueprintUnlockableFlag>().FirstOrDefault(f => f != null && string.Equals(f.name, w[1], StringComparison.OrdinalIgnoreCase));
                if (flag == null) return "fail: no story flag named '" + w[1] + "'";
                int value = 1;
                if (w.Length > 2) int.TryParse(w[2], out value);
                var manager = game.Player.UnlockableFlags;
                if (!manager.IsUnlocked(flag)) manager.Unlock(flag);
                manager.SetFlagValue(flag, value);
                return "ok: story flag " + flag.name + " = " + manager.GetFlagValue(flag) + " here";
            }
            if (w[0] == "get-flag" && w.Length > 1)
            {
                var flag = ResourcesLibrary.GetBlueprints<BlueprintUnlockableFlag>().FirstOrDefault(f => f != null && string.Equals(f.name, w[1], StringComparison.OrdinalIgnoreCase));
                if (flag == null) return "fail: no story flag named '" + w[1] + "'";
                var manager = game.Player.UnlockableFlags;
                bool unlocked = manager.IsUnlocked(flag);
                return Flagunset.Answer(flag.name, unlocked, unlocked ? manager.GetFlagValue(flag) : 0);   // read by expect-same = (src/Flagunset.cs)
            }
            if (w[0] == "map-go")
            {
                // The world map, the way a click on a revealed location does it: on a client the hook sends it to the host.
                // #254: only a location with a known road (LocationData.EdgesOpened, the message box's own rule), the
                // nearest to the party's marker unless named (MapGo, game-free); on the host the journey must have begun.
                var rules = Kingmaker.Globalmap.GlobalMapRules.Instance;
                if (rules == null) return "fail: not on the world map";
                var state = Kingmaker.Globalmap.GlobalMapRules.State;
                var targets = new List<Kingmaker.Globalmap.GlobalMapLocation>();
                var places = new List<MapGo.Place>();
                Vector3 from = rules.Pawn != null ? rules.Pawn.Position : Vector3.zero;
                foreach (Kingmaker.Globalmap.State.LocationData l in state.Locations.Values)
                {
                    if (l == null || !l.IsRevealed || l.Blueprint == null || l.Blueprint == state.PartyLocation) continue;
                    Kingmaker.Globalmap.GlobalMapLocation target = null;
                    try { target = rules.GetLocationObject(l.Blueprint); } catch (Exception) { }
                    if (target == null) continue;
                    targets.Add(target);
                    places.Add(new MapGo.Place(l.Blueprint.name, l.EdgesOpened, rules.Pawn != null ? Vector3.Distance(target.transform.position, from) : 0f));
                }
                string why;
                int pick = MapGo.Pick(places, w.Length > 1 ? w[1] : null, out why);
                if (pick < 0) return "skip: " + why;
                rules.GoToLocationRevealed(targets[pick]);
                if (session.Mode == SessionMode.Client) return "ok: asked to travel to " + places[pick].Name + " (sent to the host)";
                return rules.PartyInTravel ? "ok: travelling to " + places[pick].Name + " (" + places[pick].Distance.ToString("0") + " map units away)" : "fail: the party did not set out for " + places[pick].Name;
            }
            if (w[0] == "map-reveal" && w.Length > 1)
            {
                // Reveal a world-map location on this copy (run it on every copy: the story does it on each).
                var rules = Kingmaker.Globalmap.GlobalMapRules.Instance;
                if (rules == null) return "fail: not on the world map";
                var state = Kingmaker.Globalmap.GlobalMapRules.State;
                Kingmaker.Globalmap.State.LocationData data = null;
                if (w[1] == "any")
                {
                    // thread "catch up after time skips": the first location not revealed yet that has a map object (scenario map-catchup)
                    foreach (Kingmaker.Globalmap.GlobalMapLocation l in rules.AllLocations)
                        if (l != null && l.Blueprint != null && l.Data != null && !l.Data.IsRevealed && (int)l.Blueprint.Type != 4) { data = l.Data; break; }   // type 4: RevealLocation does nothing for it (IL)
                    if (data == null) return "skip: every location with a map object is revealed already";
                }
                else data = state.Locations.Values.FirstOrDefault(l => l != null && l.Blueprint != null && l.Blueprint.name.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0);
                if (data == null) return "fail: no location named like '" + w[1] + "' (" + string.Join(", ", state.Locations.Keys.Where(new Func<Kingmaker.Globalmap.Blueprints.BlueprintLocation, bool>(CtLocationNotNull)).Select(new Func<Kingmaker.Globalmap.Blueprints.BlueprintLocation, string>(CtLocationBpName)).Take(15).ToArray()) + ")";
                var target = rules.GetLocationObject(data.Blueprint);
                if (target == null) return "fail: no map object for " + data.Blueprint.name;
                rules.RevealLocation(target, false);
                return "ok: revealed " + data.Blueprint.name + " (revealed now: " + data.IsRevealed + ")";
            }
            if (w[0] == "map-state")
            {
                var rules = Kingmaker.Globalmap.GlobalMapRules.Instance;
                // PC rerun round 3 (n-drop-map): say where the party is instead (src/Mapoff.cs).
                if (rules == null)
                    return Mapoff.Answer(game.CurrentlyLoadedArea != null ? game.CurrentlyLoadedArea.name : null, game.CurrentMode.ToString(),
                        LoadingProcess.Instance != null && LoadingProcess.Instance.IsLoadingInProcess, game.Player.IsInCombat, game.Player.GlobalMap.CurrentEncounterData != null);
                var state = Kingmaker.Globalmap.GlobalMapRules.State;
                string where = "at " + (state.PartyLocation != null ? state.PartyLocation.name : "(road)") + ", travelling " + rules.PartyInTravel + ", game time " + game.TimeController.GameTime;
                // #254: "map-state arrived" answers ok only once the journey is over: "retry 180 H map-state arrived".
                if (w.Length > 1 && w[1] == "arrived") return (rules.PartyInTravel ? "fail: still travelling; " : "ok: arrived; ") + where;
                return "ok: " + where;
            }
            if (w[0] == "drink" && w.Length > 1)
            {
                // Use a potion (or any usable item) from the inventory on a party member, as the inventory's "use" does.
                UnitEntityData who = BotUnit(w[1]);
                if (who == null) return "fail: no party member '" + w[1] + "'";
                ItemEntity item = game.Player.Inventory.Items.FirstOrDefault(i => i is ItemEntityUsable && i.Wielder == null && i.Blueprint != null && i.Blueprint.name.IndexOf(w.Length > 2 ? w[2] : "Potion", StringComparison.OrdinalIgnoreCase) >= 0);
                if (item == null) return "fail: no usable item named like '" + (w.Length > 2 ? w[2] : "Potion") + "' in the inventory";
                int before = item.Count;
                bool used = item.TryUseFromInventory(who, new Kingmaker.Utility.TargetWrapper(who));
                return "ok: " + who.CharacterName + " used " + item.Blueprint.name + " (" + before + " before, returned " + used + ")" + (session.Mode == SessionMode.Client ? "; sent to the host" : "");
            }
            if (w[0] == "click-exit")
            {
                // Joined copy: what a click on an area exit does here (the request to the host, RelayExit), on the
                // nearest usable exit, or the nearest whose name or destination contains the word. The host's answer
                // (taken, or refused with a line) shows as on a real click: "refusals-new" counts the refusals.
                if (session.Mode != SessionMode.Client) return "skip: the host's own click is the game's; click-exit is for a joined copy";
                string part = w.Length > 1 ? string.Join(" ", w, 1, w.Length - 1) : "";
                UnitEntityData main = game.Player.MainCharacter.Value;
                if (main == null) return "fail: no main character";
                AreaTransition best = null; float bestDistance = float.MaxValue;
                foreach (AreaTransition exit in UnityEngine.Object.FindObjectsOfType<AreaTransition>())
                {
                    if (exit == null || !exit.isActiveAndEnabled || exit.MapObject == null || !exit.MapObject.IsInGame) continue;
                    string name = exit.name + " " + (exit.AreaEnterPoint != null ? exit.AreaEnterPoint.name : "");
                    if (part != "" && name.IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    float d = Vector3.Distance(exit.transform.position, main.Position);
                    if (d < bestDistance) { best = exit; bestDistance = d; }
                }
                if (best == null) return "fail: no usable exit" + (part != "" ? " named like '" + part + "'" : "") + " in this area";
                AskExit(best);
                return "ok: asked the host for the exit '" + best.name + "' to " + (best.AreaEnterPoint != null ? best.AreaEnterPoint.name : "?") + " (" + (int)bestDistance + " m away)";
            }
            if (w[0] == "leave-zone")
            {
                // Host: what the "Leave" button of the trophies window does: use the exit now, leaving the loot.
                if (session.Mode == SessionMode.Client) return "fail: only the host leaves the area";
                AreaTransition exit = _pendingExit;
                if (exit == null) return "fail: no exit was asked for";
                AreaTransitionGroupCommand.ExecuteTransition(exit);
                _pendingExit = null; _exitClaim.Clear();
                return "ok: leaving through '" + exit.name + "' to " + (exit.AreaEnterPoint != null ? exit.AreaEnterPoint.name : "?");
            }
            if (w[0] == "to-menu")
            {
                if (session.Mode == SessionMode.Host && !(w.Length > 1 && w[1] == "force")) return "fail: this is the host; 'to-menu force' to send the host to the menu";
                if (LoadingProcess.Instance.IsLoadingInProcess) return "fail: still loading";
                Game.Instance.ResetToMainMenu(null, null);
                return "ok: returning to the main menu";
            }
            if (w[0] == "find-dialog" && w.Length > 1)
            {
                string filter = w.Length > 2 && w[2] != "any" ? w[2] : "";
                bool anywhere = w.Contains("any");
                var hits = new List<string>();
                int seen = 0, startable = 0, owned = 0;
                foreach (var dialog in ResourcesLibrary.GetBlueprints<Kingmaker.DialogSystem.Blueprints.BlueprintDialog>())
                {
                    if (dialog == null || dialog.FirstCue == null || dialog.name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    seen++;
                    bool canStart = false;
                    try { canStart = (dialog.Conditions == null || dialog.Conditions.Check(null)) && dialog.FirstCue.Cues.Any(c => c != null && c.CanShow()); } catch (Exception) { }
                    if (!canStart) continue;
                    startable++;
                    UnitEntityData owner = SpeakerInArea(dialog);   // cheaper than the graph search, so ask first
                    if (owner != null) owned++;
                    else if (!anywhere) continue;
                    int best = int.MaxValue; string what = null;
                    foreach (var first in dialog.FirstCue.Cues)
                    {
                        string found;
                        int d = DialogDistance(first, w[1], true, out found);
                        if (d < best) { best = d; what = found; }
                    }
                    if (what != null) hits.Add(dialog.name + " [" + what + " after " + best + " step(s)" + (owner != null ? ", with " + owner.CharacterName + "/" + owner.Blueprint.name : ", nobody here") + "]");
                    if (hits.Count >= 10) break;
                }
                return "ok: looked at " + seen + " conversation(s), " + startable + " could start now, " + owned + " with their speaker here: " + (hits.Count == 0 ? "none found" : string.Join("; ", hits.ToArray()));
            }
            if (w[0] == "start-dialog" && w.Length > 1)
            {
                if (session.Mode == SessionMode.Client) return "fail: only the host starts conversations";
                var dialog = ResourcesLibrary.GetBlueprints<Kingmaker.DialogSystem.Blueprints.BlueprintDialog>().FirstOrDefault(x => x != null && string.Equals(x.name, w[1], StringComparison.OrdinalIgnoreCase));
                if (dialog == null) return "fail: no conversation named '" + w[1] + "'";
                if (w.Length > 2)
                {
                    // With the character it belongs to, so the conversation's own actions find their speaker.
                    UnitEntityData speaker = Game.Instance.State.Units.FirstOrDefault(x => x.IsInGame && !x.Descriptor.State.IsDead
                        && (x.CharacterName.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) >= 0 || x.Blueprint.name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) >= 0));
                    if (speaker == null) return "skip: nobody here is named like '" + w[2] + "' (this save has no such character in the area; full suite 2026-12-09)";
                    BotSpeakersNotRequired();   // the conversation's other speakers (hollow-pass round 2026-12-16, see below)
                    StartDialogExact.Invoke(Dialogs, new object[] { dialog, game.Player.MainCharacter.Value, speaker, null, null });
                    return "ok: started '" + dialog.name + "' with " + speaker.CharacterName;
                }
                UnitEntityData owner = SpeakerInArea(dialog);
                // Hollow-pass round 2026-12-16 (dialog-cue: Dialogue_ScaredTrader ended after its first line, no ScaredTrader in the
                // area): a line whose speaker is a unit blueprint not in the area cannot show (BlueprintCue.CanShow), so a conversation
                // started without its speakers ends at that line. Speakers are not required while it plays, as for dialog-open.
                BotSpeakersNotRequired();
                if (owner != null) { StartDialogExact.Invoke(Dialogs, new object[] { dialog, game.Player.MainCharacter.Value, owner, null, null }); return "ok: started '" + dialog.name + "' with " + owner.CharacterName + " (speakers not required)"; }
                Dialogs.StartDialogWithoutTarget(dialog, null, game.Player.MainCharacter.Value);
                return "ok: started '" + dialog.name + "' without a target (speakers not required)";
            }
            if (w[0] == "buy" || w[0] == "sell")
            {
                // A whole deal the way the vendor window does it: begin, put one item on the table, close the deal, end.
                UnitEntityData me = game.Player.MainCharacter.Value;
                // A real vendor if one is here; otherwise a party member stocked by the "stock" action.
                string noVendor;
                UnitEntityData vendor = BotFindVendor(me, w[0] == "buy", out noVendor);
                if (vendor == null) return noVendor;
                long goldBefore = game.Player.Money;
                VendorLogic trade = game.Vendor;
                trade.BeginTrading(vendor);
                string what;
                try
                {
                    if (w[0] == "buy")
                    {
                        ItemEntity item = vendor.VendorInventory.Where(i => i != null && i.Blueprint != null).OrderBy(i => trade.GetItemBuyPrice(i)).FirstOrDefault(i => trade.GetItemBuyPrice(i) > 0 && trade.GetItemBuyPrice(i) <= goldBefore);
                        if (item == null) return "fail: nothing affordable in " + vendor.CharacterName + "'s stock (gold " + goldBefore + ")";
                        what = item.Blueprint.name + " for " + trade.GetItemBuyPrice(item);
                        trade.AddForBuy(item, 1);
                    }
                    else
                    {
                        ItemEntity item = game.Player.Inventory.Items.FirstOrDefault(i => i != null && i.Blueprint != null && i.Wielder == null && i.HoldingSlot == null && !LooksLikeCoins(i) && trade.GetItemSellPrice(i) > 0);
                        if (item == null) return "fail: nothing to sell";
                        what = item.Blueprint.name + " for " + trade.GetItemSellPrice(item);
                        trade.AddForSell(item, 1);
                    }
                    if (!trade.IsDealPossible) return "fail: the game says the deal is not possible (" + what + ")";
                    trade.Deal();
                }
                finally { trade.EndTraiding(); }
                return "ok: " + (w[0] == "buy" ? "bought " : "sold ") + what + " with " + vendor.CharacterName + "; gold " + goldBefore + " -> " + game.Player.Money;
            }
#endif
            if (w[0] == "load-latest") return "ok: " + LoadLatestCoopSave();   // e.g. the host's own game over during a test
            if (w[0] == "dialog-state")
            {
                var d = Dialogs;
                BotDialogOpenTick();
                // q886 rerun 2026-12-09 (dialog-check-twice): a spawned talker's conversation can end for good the first time
                // (its story flags are set), so a second "talk" opens nothing; "open-or-skip" skips the rest of the scenario then.
                // Run 934 (epilogue-end): "open-or-note" goes on when nothing opened (a book opened out of its story place closes
                // at once, a known limit), for a scenario whose verdict comes after the conversation.
                if (d.Dialog == null && w.Length > 1 && w[1] == "open-or-note") return "ok: noted: no conversation is open here (it ended at once or never began); the scenario goes on (mode " + game.CurrentMode + ")";
                if (d.Dialog == null && w.Length > 1 && w[1] == "open-or-skip") return "skip: no conversation opened here (this talker's conversation may not start a second time in this save; mode " + game.CurrentMode + ")";
                if (d.Dialog == null) return TestBot.NoConversationHead(w.Length > 1 && w[1] == "open") + game.CurrentMode + ", mirrored " + DialogsMirrored + ", out of step " + DialogsOutOfStep + ", checks sent " + ChecksSent + " forced " + ChecksForced + ", in combat " + game.Player.IsInCombat + ", trading " + game.Vendor.IsTrading + ", " + _dlgBegin.Summary() + DialogStepsWaiting() + ")";
                return "ok: in '" + d.Dialog.name + "' at cue " + (d.CurrentCue != null ? d.CurrentCue.name : "(none)") + " with " + d.Answers.Count() + " answer(s), checks sent " + ChecksSent + " forced " + ChecksForced + ", in combat " + game.Player.IsInCombat + ", trading " + game.Vendor.IsTrading + DialogStepsWaiting();
            }
            if (w[0] == "answer")
            {
                var d = Dialogs;
                // #235: "answer <n> if-open" for scripts whose conversation is not known beforehand: an earlier answer may have ended it
                if (d.Dialog == null && w.Length > 2 && w[w.Length - 1] == "if-open") return _answerEnded.WhenNoneOpen(UnityEngine.Time.realtimeSinceStartup) ?? "skip: no conversation is open here (an earlier answer ended it or opened the trade window)";
                // Chapter 7 thread: "retry <s> H answer <n> until-closed" clicks through a long conversation (the Epilogues
                // book): "fail" while it stays open, so the retry answers again; "ok" once it has closed.
                bool untilClosed = w.Length > 2 && w[w.Length - 1] == "until-closed";
                if (d.Dialog == null && untilClosed) return "ok: no conversation is open here (it has closed)";
                // r19 (PC fixtures-r18 build-prologue-start): "retry <s> H answer fresh until-quiet" walks a cutscene's
                // conversations one after another (a new game's opening) until the game can be saved (src/Untilquiet.cs).
                bool untilQuiet = Untilquiet.Asked(w);
                if (untilQuiet)
                {
                    double uqNow = UnityEngine.Time.realtimeSinceStartup;
                    bool quiet = QuietMoment;
                    var act = _untilQuiet.Next(d.Dialog != null, quiet, uqNow);
                    if (act != Untilquiet.Act.Answer) return _untilQuiet.NoneOpen(act, quiet ? null : NotQuietWhy(), uqNow);
                }
                if (d.Dialog == null) return "fail: no conversation is open here";
                List<Kingmaker.DialogSystem.Blueprints.BlueprintAnswer> answers = d.Answers.ToList();
                int pick = 0;
                if (w.Length > 1) int.TryParse(w[1], out pick);
                if (w.Length > 1 && w[1] == "last") pick = answers.Count - 1;
#if !COOP_STUBS
                if (w.Length > 1 && Answerpick.IsMode(w[1]))
                {
                    // "check": a skill-check answer not chosen yet; "fresh": the first not chosen yet; then one that ends the
                    // conversation, then the last (src/Answerpick.cs: "answer 0" went round a hub list for ever, rerun 2026-12-14).
                    var opts = answers.Select(a => new Answerpick.Option
                    {
                        Check = a != null && a.NextCue != null && a.NextCue.Cues != null && a.NextCue.Cues.Any(c => c is Kingmaker.DialogSystem.Blueprints.BlueprintCheck),
                        Chosen = a != null && d.LocalSelectedAnswers != null && d.LocalSelectedAnswers.Contains(a),
                        Ends = a != null && (a.NextCue == null || a.NextCue.Cues == null || !a.NextCue.Cues.Any()),
                    }).ToList();
                    pick = Math.Max(0, Answerpick.Pick(w[1], opts));
                }
#endif
#if !COOP_STUBS
                if (w.Length > 2 && w[1] == "seek")
                {
                    // The answer from which a skill check ("check"), a vendor ("trade") or a fight ("fight") is nearest.
                    var dists = new List<int>();
                    for (int n = 0; n < answers.Count; n++)
                    {
                        string found;
                        dists.Add(DialogDistance(answers[n], w[2], true, out found));
                    }
                    pick = TestBot.SeekPick(dists);   // run A: none leads there -> skip, not answer 0
                    // Hollow-pass round 2026-12-16 (dialog-check): a line that offers only the game's Continue (whose answer has no
                    // next cue of its own) measured as "none leads there". The line's own next cues are measured then, and the step
                    // continues and says "fail: not yet" so "retry" walks to the answers (src/Answerpick.cs SeekOrContinue).
                    var seekCont = BlueprintRoot.Instance.Dialog.ContinueAnswer;
                    bool seekOnlyContinue = answers.Count == 1 && answers[0] != null && (answers[0] == seekCont || answers[0].name.IndexOf("Continue", StringComparison.Ordinal) >= 0);
                    string viaFound = null;
                    int via = seekOnlyContinue && d.CurrentCue != null ? DialogDistance(d.CurrentCue, w[2], true, out viaFound) : int.MaxValue;
                    pick = Answerpick.SeekOrContinue(pick, seekOnlyContinue, via);
                    if (pick == Answerpick.SeekContinue)
                    {
                        string cueName = d.CurrentCue != null ? d.CurrentCue.name : "(none)";
                        d.SelectAnswer(answers[0], null);
                        return "fail: not yet: continued in '" + d.Dialog.name + "' at cue " + cueName + " towards a " + w[2] + " (" + viaFound + ", " + via + " step(s) on)";
                    }
                    if (pick < 0) return "skip: no answer here leads to a " + w[2] + " (" + answers.Count + " offered in '" + d.Dialog.name + "')";
                }
                if (w.Length > 1 && w[1].StartsWith("Answer", StringComparison.Ordinal))
                {
                    // "answer <blueprint name>": the answer named in the blueprint dump (e.g. the one that pays); skip when not offered here.
                    pick = answers.FindIndex(a => a != null && a.name == w[1]);
                    // "answer <name> walk" (thread "early chapters, 4 players", 2026-12-10): for "retry"; while only the game's
                    // Continue is on offer (lines before the answers) it continues and answers "fail: not yet", so a scenario
                    // reaches a named answer without knowing how many lines come first (Oleg's OlegDialog_OTPnormal).
                    if (pick < 0 && w.Length > 2 && w[2] == "walk")
                    {
                        // PC batch 2 (2026-12-10): a line with a Continue offers the game's continue answer as the one
                        // answer (Oleg's Cue_0045: "1 offered"), not an empty list; that one is taken as a Continue too.
                        var cont = BlueprintRoot.Instance.Dialog.ContinueAnswer;
                        bool onlyContinue = answers.Count == 0 || (answers.Count == 1 && answers[0] != null && (answers[0] == cont || answers[0].name.IndexOf("Continue", StringComparison.Ordinal) >= 0));
                        if (!onlyContinue) return "fail: not yet: no answer '" + w[1] + "' offered here (" + answers.Count + " offered in '" + d.Dialog.name + "' at cue " + (d.CurrentCue != null ? d.CurrentCue.name : "(none)") + ": " + string.Join(", ", answers.Where(a => a != null).Select(a => a.name).ToArray()) + ")";
                        d.SelectAnswer(answers.Count == 1 ? answers[0] : cont, null);
                        return "fail: not yet: continued in '" + d.Dialog.name + "', waiting for answer '" + w[1] + "'";
                    }
                    if (pick < 0) return "skip: no answer '" + w[1] + "' offered here (" + answers.Count + " offered in '" + d.Dialog.name + "')";
                }
#endif
                var chosen = answers.Count == 0 ? BlueprintRoot.Instance.Dialog.ContinueAnswer : answers[Math.Min(pick, answers.Count - 1)];
                string inDialog = d.Dialog.name;   // the answer may end the conversation
#if !COOP_STUBS
                // Rerun 2026-12-14: while another player picks the answers (dlgspeaker) the host's click only suggests and the
                // step used to say "ok: chose"; say so, and fail at once where the step needs the answer to run.
                if (!IsSystemAnswer(chosen) && DlgspeakerIsSuggester(Session.LocalId))
                {
                    bool mustRun = untilClosed || untilQuiet || (w.Length > 2 && w[2] == "walk");
                    string speakerName = Session.PlayerName(DlgspeakerNow);
                    if (!mustRun) d.SelectAnswer(chosen, null);   // made as before: the hook shows it as the host's suggestion
                    return Answerpick.SuggestionResult(chosen.name, speakerName, mustRun);
                }
#endif
                d.SelectAnswer(chosen, null);   // through the hook: a client's choice goes to the host as a request
                _answerEnded.Answered(inDialog, UnityEngine.Time.realtimeSinceStartup);   // src/Answerended.cs
                if (untilQuiet) return _untilQuiet.Answered(inDialog, chosen.name, answers.Count, Dialogs.Dialog != null);
                if (untilClosed && Dialogs.Dialog != null) return "fail: chose '" + chosen.name + "' (" + answers.Count + " offered) in '" + inDialog + "'; still open at cue " + (Dialogs.CurrentCue != null ? Dialogs.CurrentCue.name : "(none)");
                return "ok: chose '" + chosen.name + "' (" + answers.Count + " offered) in '" + inDialog + "'" + (untilClosed ? "; the conversation has closed" : "");
            }
            if (w[0] == "end-dialog")
            {
                BotDialogOpenTick();
                if (Dialogs.Dialog == null) return "ok: no conversation was open";
                Dialogs.StopDialog();
                return "ok: conversation ended";
            }

            if (w.Length < 2) return "fail: '" + w[0] + "' needs a party member";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'" + BotMemberWhy(w[1]);   // PC rerun 2026-12-15 ch5-dream-party (src/Memberwhy.cs)
            // The bot's owner guard (src/Botowner.cs): level-up xp/window, the host's kill-enemy and hurt (cheats with no order)
            // and stock take any member; every other member action needs one this player controls.
            if (session.Mode != SessionMode.Offline && Botowner.NeedsOwner(w, session.Mode == SessionMode.Host) && session.OwnerOf(HostId(unit)) != session.LocalId) return "fail: " + unit.CharacterName + " does not belong to this player";

            switch (w[0])
            {
                case "move":
                {
                    float dx = 0, dz = 0;
                    if (w.Length > 2) float.TryParse(w[2], System.Globalization.NumberStyles.Float, invariant, out dx);
                    if (w.Length > 3) float.TryParse(w[3], System.Globalization.NumberStyles.Float, invariant, out dz);
                    Vector3 target = unit.Position + new Vector3(dx, 0, dz);
                    unit.Commands.Run(new UnitMoveTo(target, 0.3f));
                    return "ok: " + unit.CharacterName + " ordered to " + target.x.ToString("0.0", invariant) + "," + target.z.ToString("0.0", invariant);
                }
                case "talk":
                {
                    var party = new HashSet<UnitEntityData>(game.Player.ControllableCharacters);
                    // Someone who has something to say: a click interaction that is a conversation, and is available now.
                    Func<UnitEntityData, string> says = u =>
                    {
                        var part = u.Get<Kingmaker.UnitLogic.Parts.UnitPartInteractions>();
                        var click = part == null ? null : part.SelectClickInteraction(unit);
                        return click == null ? null : click.GetType().Name;
                    };
                    UnitEntityData someone = Nearest(unit, u => !u.Descriptor.State.IsDead && !party.Contains(u) && !unit.IsEnemy(u) && (says(u) ?? "").Contains("Dialog"), 200f);
                    if (someone == null)
                    {
                        var others = Game.Instance.State.Units.Where(u => u.IsInGame && !u.Descriptor.State.IsDead && !party.Contains(u) && !unit.IsEnemy(u))
                            .Select(u => u.CharacterName + "=" + (says(u) ?? "nothing")).Take(12).ToArray();
                        return "fail: nobody in this area has a conversation to offer " + unit.CharacterName + " (" + string.Join(", ", others) + ")";
                    }
                    if (w.Length > 2 && w[2] == "now")
                    {
                        // For tests: start that conversation at once, without walking there (it may be out of reach).
                        someone.Get<Kingmaker.UnitLogic.Parts.UnitPartInteractions>().SelectClickInteraction(unit).Interact(unit, someone);
                        return "ok: started " + someone.CharacterName + "'s conversation directly (" + says(someone) + ")";
                    }
                    unit.Commands.Run(new UnitInteractWithUnit(someone));
                    return "ok: " + unit.CharacterName + " ordered to talk to " + someone.CharacterName + " (" + says(someone) + ", " + (someone.Position - unit.Position).magnitude.ToString("0.0", invariant) + " m away)";
                }
                case "cast":
                {
                    UnitEntityData enemy = Nearest(unit, u => !u.Descriptor.State.IsDead && unit.IsEnemy(u), 120f);
                    foreach (var known in unit.Descriptor.Abilities.Enumerable)
                    {
                        AbilityData data = known.Data;
                        if (data == null || !data.IsAvailableForCast) continue;
                        UnitEntityData on = data.Blueprint.CanTargetEnemies && enemy != null ? enemy : data.Blueprint.CanTargetSelf ? unit : null;
                        if (on == null) continue;
                        unit.Commands.Run(new UnitUseAbility(data, new TargetWrapper(on)));
                        return "ok: " + unit.CharacterName + " ordered to use " + data.Blueprint.name + " on " + on.CharacterName;
                    }
                    return "fail: " + unit.CharacterName + " has no ability ready that targets an enemy or itself";
                }
#if !COOP_STUBS   // test-bot actions that use parts of the game the stand-in API in tests/ does not model
                case "stock":
                {
                    // For tests where no vendor stands in the area: give this party member some goods to sell, so a
                    // deal can be made with them. Run it on every copy; the same item is chosen on each.
                    ItemEntity sample = game.Player.Inventory.Items.Where(i => i != null && i.Blueprint != null && !LooksLikeCoins(i) && i.Blueprint.Cost > 0)
                        .OrderBy(i => i.Blueprint.Cost).ThenBy(i => i.Blueprint.AssetGuid, StringComparer.Ordinal).FirstOrDefault();
                    if (sample == null) return "fail: nothing in the inventory to model the goods on";
                    unit.VendorInventory.Add(sample.Blueprint, 3);
                    return "ok: " + unit.CharacterName + " now offers 3 x " + sample.Blueprint.name + " (" + unit.VendorInventory.Count() + " stack(s) in stock)";
                }
                case "travel":
                {
                    // On a client this goes through the same relay as a player's click: the host leads the party.
                    if (game.Player.IsInCombat) return "fail: the party is in combat (the game refuses exits in combat)";
                    if (game.CurrentMode != GameModeType.Default && game.CurrentMode != GameModeType.Pause) return "fail: game mode is " + game.CurrentMode + ", exits are only clickable while exploring";

                    bool now = false;
                    string like = null;
                    for (int i = 2; i < w.Length; i++)
                    {
                        if (w[i] == "now") now = true; else like = w[i];
                    }

                    AreaTransition best = null;
                    float bestDistance = float.MaxValue;
                    int seen = 0;
                    foreach (AreaTransition exit in UnityEngine.Object.FindObjectsOfType<AreaTransition>())
                    {
                        // MapObject.IsInGame is what the game itself checks every tick (UnitAreaTransition.OnTick);
                        // exits hidden behind an unlockable flag are switched off through it (AreaTransition.UpdateVisibility).
                        if (exit == null || !exit.isActiveAndEnabled || exit.MapObject == null || !exit.MapObject.IsInGame) continue;
                        if (exit.AreaEnterPoint == null || exit.AreaEnterPoint.Area == null) continue;
                        seen++;
                        if (like != null
                            && exit.AreaEnterPoint.name.IndexOf(like, StringComparison.OrdinalIgnoreCase) < 0
                            && exit.AreaEnterPoint.Area.name.IndexOf(like, StringComparison.OrdinalIgnoreCase) < 0
                            && exit.name.IndexOf(like, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        float distance = Vector3.Distance(exit.transform.position, unit.Position);
                        if (distance < bestDistance) { best = exit; bestDistance = distance; }
                    }
                    if (best == null) return "fail: no usable area exit" + (like != null ? " leading to '" + like + "'" : "") + " in " + game.CurrentlyLoadedArea.name + " (" + seen + " exit(s) in total)";

                    Kingmaker.Blueprints.Area.BlueprintAreaEnterPoint target = best.AreaEnterPoint;
                    bool sameArea = target.Area == game.CurrentlyLoadedArea;
                    bool toWorldMap = BlueprintRoot.Instance.GlobalMap.GlobalMapEnterPoint != null && target.Area == BlueprintRoot.Instance.GlobalMap.GlobalMapEnterPoint.Area;
                    Vector3 at = best.transform.position;
                    string what = "exit '" + best.name + "' (id " + best.MapObject.UniqueId + ") to " + target.Area.name + "/" + target.name
                        + (toWorldMap ? " [world map]" : sameArea ? " [same area: teleport]" : "") + ", " + bestDistance.ToString("0.0", invariant) + " m away";
                    Log("Bot: " + what + " at " + at.x.ToString("0.0", invariant) + "," + at.y.ToString("0.0", invariant) + "," + at.z.ToString("0.0", invariant));

                    if (now && session.Mode == SessionMode.Client) return "fail: 'now' skips the walk and the relay; only the host may use it";
                    if (now)
                    {
                        // The game's own last step (public static): checks encumbrance (CanNotMove) and the exit's
                        // restrictions, runs the exit's scripted actions if it has any, otherwise raises
                        // IPartyLeaveAreaHandler and calls Game.LoadArea(exit.AreaEnterPoint, exit.AutoSaveMode).
                        // It returns nothing; if a check refused, the area simply does not change - look at "where".
                        AreaTransitionGroupCommand.ExecuteTransition(best);
                        return "ok: used " + what + " directly; the area should change unless the game refused";
                    }

                    // What a click does (AreaTransitionController.StartAreaTransition), minus the UI parts:
                    // refuse when too heavy for the world map, pick the members able to walk, make one group
                    // order (its constructor registers it with Game.GroupCommands), give each member its order.
                    string started = StartExit(best);
                    return started.StartsWith("fail") ? started : "ok: " + started + " to " + what + "; the area changes once all are within 6 m of it";
                }
                case "kill-enemy":
                {
                    // usage: kill-enemy <party member> [hard] [if-any]     (kills the living enemy nearest to that member)
                    //   if-any (#427): no living enemy left is fine ("ok: ..."): the party may have killed it already
                    //   asleep (switch sleepdeath): the nearest living enemy that is asleep here (in the fog of war, out of
                    //         combat, no orders; the game's life controller skips such units), within 500 m; with hard it
                    //         is dead at once on this copy, and the joined copies must match it although it sleeps there too
                    bool ifAny = w.Skip(2).Contains("if-any");
                    bool asleepOnly = w.Skip(2).Contains("asleep");
                    UnitEntityData enemy = asleepOnly
                        ? Nearest(unit, u => !u.Descriptor.State.IsDead && unit.IsEnemy(u) && u.IsSleeping, 500f)
                        : Nearest(unit, u => !u.Descriptor.State.IsDead && unit.IsEnemy(u), 120f);
                    if (enemy == null && asleepOnly) return "skip: no living enemy asleep within 500 m of " + unit.CharacterName;
                    if (enemy == null && ifAny) return "ok: no living enemy within 120 m of " + unit.CharacterName + " (if-any: already dead)";
                    if (enemy == null) return "fail: no living enemy within 120 m of " + unit.CharacterName;
                    bool wasAsleep = enemy.IsSleeping;
                    // The game's own "Kill" action and kill cheat: sets State.ForceKill (and LastHandledDamage, with
                    // the killer). The life controller then raises Damage to at least HP+Con, sets LifeState Dead,
                    // gives experience, sets IsFinallyDead and raises the death events on its next tick.
                    GameHelper.KillUnit(enemy, unit, false);
                    // A sleeping unit is not ticked by the life controller, so ForceKill would wait for it to wake (sleepdeath);
                    // a unit awake now can fall asleep before the next tick (full suite 2026-12-09): wake it either way.
                    BotWakeForDeath(enemy);
                    if (w.Skip(2).Contains("hard"))
                    {
                        // For units the life controller leaves standing (seen: a kobold leader with a conversation):
                        // set the outcome directly. Test use only.
                        enemy.Damage = enemy.Damage + Math.Max(0, enemy.HPLeft) + 50;
                        enemy.Descriptor.State.LifeState = UnitLifeState.Dead;
                    }
                    return "ok: " + enemy.CharacterName + " (" + enemy.UniqueId + ") marked to die on the next tick, killer " + unit.CharacterName +
                           (wasAsleep ? " (it was asleep, " + (enemy.Position - unit.Position).magnitude.ToString("0", invariant) + " m away)" : "") +
                           (game.IsPaused ? " (game is paused: nothing happens until it is unpaused)" : "");
                }
                case "down":
                {
                    // usage: down <party member> [out|dead|final] [last-ok]
                    //   last-ok (#215, host only) also downs the last one standing: the game then shows its game-over
                    //         screen on this copy; a save must be loaded by hand afterwards (the scenario ends the run)
                    //   out   (default) damage up to exactly the hit point total: unconscious if the unit has the
                    //         AllowDyingCondition flag, otherwise dead by the normal rules
                    //   dead  State.MarkedForDeath: dead by the normal rules (what death effects do); for a party
                    //         member that is final only on "true death" difficulty settings
                    //   final GameHelper.KillUnit: ForceKill, always IsFinallyDead
                    BotcleanupDowned(unit);   // #427: "cleanup" clears this member's death's door mark and stands them up
                    bool lastOk = w.Length > 2 && w[w.Length - 1] == "last-ok";
                    string how = w.Length > 2 && w[2] != "last-ok" ? w[2] : "out";
                    if (lastOk && session.Mode == SessionMode.Client) return "fail: last-ok is for the host (a joined copy's own game-over check is switched off)";
                    UnitState state = unit.Descriptor.State;
                    if (state.IsDead) return "fail: " + unit.CharacterName + " is already dead (finally dead: " + state.IsFinallyDead + ")";
                    // GameOverController: game over when no controllable character is conscious.
                    bool someoneElseStands = false;
                    foreach (UnitEntityData other in game.Player.ControllableCharacters)
                        if (other != unit && other.Descriptor.State.IsConscious) someoneElseStands = true;
                    if (!someoneElseStands && !lastOk) return "fail: " + unit.CharacterName + " is the last one standing; downing them ends the game";
                    bool lasts = game.Player.IsInCombat || how == "final";
                    string note = (lasts ? "" : "; not in combat, so the game will stand them up again at once") + (game.IsPaused ? "; game is paused, nothing happens until it is unpaused" : "");
                    if (how == "final")
                    {
                        // GameOverController: game over when a unit that IsEssentialForGame is finally dead.
                        if (unit.Descriptor.IsEssentialForGame) return "fail: " + unit.CharacterName + " is essential for the game; killing them for good ends the game";
                        GameHelper.KillUnit(unit, null, false);   // awake: a party member, never asleep in the fog of war
                        return "ok: " + unit.CharacterName + " marked to die for good on the next tick" + note;
                    }
                    if (how == "dead")
                    {
                        state.MarkedForDeath = true;
                        return "ok: " + unit.CharacterName + " marked for death on the next tick" + note;
                    }
                    if (how != "out") return "fail: 'down' takes out, dead or final, not '" + how + "'";
                    if (state.IsUnconscious) return "fail: " + unit.CharacterName + " is already unconscious";
                    int hitPoints = unit.Stats.HitPoints.ModifiedValue;
                    if (unit.Damage < hitPoints) unit.Damage = hitPoints;   // 0 hit points left: below HP+Con, so not dead by damage
                    return "ok: " + unit.CharacterName + " damage now " + unit.Damage + " of " + hitPoints + " hit points; unconscious on the next tick" + note;
                }
                case "revive":
                {
                    // usage: revive <party member>
                    UnitState state = unit.Descriptor.State;
                    if (state.IsConscious) return "fail: " + unit.CharacterName + " is not down";
                    if (state.IsDead)
                    {
                        bool wasFinal = state.IsFinallyDead;
                        // What a full-restore resurrection effect calls: clears IsFinallyDead, ForceKill, MarkedForDeath
                        // and the DeathDoor condition, sets Damage to 0, stands the model up and raises
                        // IUnitResurrectedHandler. It does not set LifeState: the life controller turns Dead into
                        // Conscious on its next tick, because Damage is now below the hit point total.
                        unit.Descriptor.ResurrectAndFullRestore();
                        return "ok: " + unit.CharacterName + " resurrected (was finally dead: " + wasFinal + "), damage " + unit.Damage + "; conscious on the next tick" +
                               (game.IsPaused ? " (game is paused: nothing happens until it is unpaused)" : "");
                    }
                    // Unconscious: the game's own after-combat call. Lowers Damage so that at least max(1, level) hit
                    // points are left, and sets LifeState Conscious at once.
                    UnitReturnToConsciousController.MakeUnitConscious(unit);
                    return "ok: " + unit.CharacterName + " brought round, damage " + unit.Damage + " (" + unit.HPLeft + " hit points left)";
                }
                case "level-up":
                {
                    // usage: level-up <party member>
                    // Gives the party enough experience for that member's next level, then adds one level of the class
                    // they have most of, without the level-up window. Same calls, in the same order, as the game's own
                    // windowless path (AddClassLevels.AddLevel).
                    UnitDescriptor who = unit.Descriptor;
                    UnitProgressionData progression = who.Progression;
                    int before = progression.CharacterLevel;
                    if (who.IsPet) return "fail: " + unit.CharacterName + " is a pet; pets do not gain experience";
                    if (who.State.IsDead) return "fail: " + unit.CharacterName + " is dead";
                    if (game.Player.IsInCombat) return "fail: no level-up during a fight";
                    if (before >= 20) return "fail: " + unit.CharacterName + " is already level " + before;

                    int needed = BlueprintRoot.Instance.Progression.XPTable.GetBonus(before + 1);
                    int xpBefore = progression.Experience;
                    // Party-wide first, as a quest reward would be. How much each member gets depends on the
                    // "only active companions receive experience" setting and on Player.ExperienceRatePercent, so
                    // top this member up afterwards if it fell short.
                    bool windowLike = w.Length > 2 && w[2] == "window";   // through Commit(), as the level-up window does
                    bool xpOnly = w.Length > 2 && w[2] == "xp";
                    if (progression.Experience < needed && session.Mode == SessionMode.Client) return "fail: not enough experience here (" + progression.Experience + " of " + needed + "); give it on the host with 'level-up <unit> xp'";
                    if (progression.Experience < needed) game.Player.GainPartyExperience(needed - progression.Experience);
                    if (progression.Experience < needed) progression.AdvanceExperienceTo(needed, false);
                    if (xpOnly) return "ok: " + unit.CharacterName + " has " + progression.Experience + " experience, enough for level " + (before + 1);
                    if (!LevelUpController.CanLevelUp(who))
                        return "fail: " + unit.CharacterName + " cannot level up (level " + before + ", experience " + progression.Experience + " of " + needed + ")";

                    BlueprintCharacterClass characterClass = null;
                    int most = 0;
                    foreach (ClassData c in progression.Classes)
                        if (c.Level > most) { most = c.Level; characterClass = c.CharacterClass; }
                    if (characterClass == null) return "fail: " + unit.CharacterName + " has no class yet";

                    // instantCommit = true: every choice is applied to the real unit as it is made; there is no
                    // preview copy and no Commit() (Commit only logs a warning in this mode). Not assigned to
                    // Game.Instance.UI.LevelUpController, so the level-up window never hears of it.
                    LevelUpController levelUp = LevelUpController.StartWithoutAssigningStaticInstance(who, !windowLike, null, null, LevelUpState.CharBuildMode.LevelUp);
                    bool fromPlan = levelUp.State.SelectedClass != null;   // the constructor applied a stored level plan (auto level-up setting)
                    if (!fromPlan)
                    {
                        if (!levelUp.SelectClass(characterClass, false)) return "fail: the game refused another level of " + characterClass.name + " for " + unit.CharacterName;
                        levelUp.ApplyClassMechanics();
                        levelUp.ApplySpellbook();
                        while (levelUp.State.AttributePoints > 0)
                            if (!levelUp.SpendAttributePoint(StatType.Constitution)) break;
                        levelUp.ApplySkillPoints();
                        while (levelUp.State.SkillPointsRemaining > 0)
                        {
                            int left = levelUp.State.SkillPointsRemaining;
                            foreach (StatType skill in StatTypeHelper.Skills)
                                if (levelUp.State.SkillPointsRemaining > 0) levelUp.SpendSkillPoint(skill);
                            if (levelUp.State.SkillPointsRemaining == left) break;
                        }
                        // Feats and other picks: take the first thing the game allows for each open choice. A pick can
                        // open further choices, hence the outer loop. GUESS: Items lists the plain choices; choices
                        // with a parameter (weapon focus and the like) may stay open. New spells are not picked.
                        for (int round = 0; round < 8; round++)
                        {
                            bool picked = false;
                            foreach (FeatureSelectionState choice in levelUp.State.Selections.ToList())
                            {
                                if (choice.Selected) continue;
                                foreach (IFeatureSelectionItem item in choice.Selection.Items)
                                {
                                    if (!choice.Selection.CanSelect(who, levelUp.State, choice, item)) continue;
                                    if (levelUp.SelectFeature(choice, item)) { picked = true; break; }
                                }
                            }
                            if (!picked) break;
                        }
                    }
                    if (windowLike)
                    {
                        // The choices went to a preview; Commit() applies them to the real character, as the window's
                        // confirm button does (and so goes through the mod's hook on Commit).
                        levelUp.Commit();
                    }
                    // What AddClassLevels.LevelUp does after its levels (minus the free rest it also gives).
                    progression.ReapplyFeaturesOnLevelUp();
                    if (unit.View != null) unit.View.UpdateClassEquipment();

                    int after = progression.CharacterLevel;
                    if (after == before) return "fail: " + unit.CharacterName + " is still level " + before + " after the level-up calls";
                    int open = levelUp.State.Selections.Count(new Func<Kingmaker.UnitLogic.Class.LevelUp.FeatureSelectionState, bool>(CtSelectionOpen));
                    Log("Bot: " + unit.CharacterName + " level " + before + " -> " + after + " (" + characterClass.name + (fromPlan ? ", from a stored plan" : "") + "), experience " + xpBefore + " -> " + progression.Experience + ", choices left open " + open);
                    return "ok: " + unit.CharacterName + " is now level " + after + " (" + characterClass.name + " " + progression.GetClassLevel(characterClass) + "), experience " + progression.Experience +
                           ", party level sum " + PartyLevelSum + (open > 0 ? ", " + open + " choice(s) left open" : "");
                }
#endif
                case "hurt":
                {
                    int amount = 3;
                    if (w.Length > 2) int.TryParse(w[2], out amount);
                    unit.Damage = Math.Max(0, unit.Damage + amount);
                    return "ok: " + unit.CharacterName + " damage now " + unit.Damage + " (" + unit.HPLeft + " hit points left)";
                }
                case "attack":
                {
                    // usage: attack <party member> [if-any]   if-any (2026-12-20): no living enemy left is fine ("ok: ..."): the party may
                    //   have killed the fresh enemy before this order (nightly 12-20 ch5-bard-defection-4: "no living enemy within 120 m")
                    UnitEntityData enemy = Nearest(unit, u => !u.Descriptor.State.IsDead && unit.IsEnemy(u), 120f);
                    if (enemy == null && w.Skip(2).Contains("if-any")) return "ok: no living enemy within 120 m of " + unit.CharacterName + " (if-any: already dead)";
                    if (enemy == null) return "fail: no living enemy within 120 m of " + unit.CharacterName;
                    unit.Commands.Run(new UnitAttack(enemy));
                    return "ok: " + unit.CharacterName + " ordered to attack " + enemy.CharacterName;
                }
                case "loot-body":
                {
                    var party = new HashSet<UnitEntityData>(game.Player.ControllableCharacters);
                    UnitEntityData body = Nearest(unit, u => u.Descriptor.State.IsDead && !party.Contains(u) && u.Descriptor.Inventory != null && u.Descriptor.Inventory.Items.Count > 0, 40f);
                    if (Lootnone.Wanted(w)) return Lootnone.Answer(unit.CharacterName, body != null ? body.CharacterName : null, body != null ? body.Descriptor.Inventory.Items.Count : 0, 40);   // "none": src/Lootnone.cs
                    if (body == null) return "skip: no body with anything on it within 40 m of " + unit.CharacterName;
                    _botLoot = body.Descriptor.Inventory;
                    unit.Commands.Run(new UnitLootUnit(body));
                    return "ok: " + unit.CharacterName + " ordered to loot " + body.CharacterName + " (" + _botLoot.Items.Count + " stack(s))";
                }
                case "loot-chest":
                {
                    LootComponent best = null;
                    float bestDistance = 40f;
                    foreach (LootComponent chest in UnityEngine.Object.FindObjectsOfType<LootComponent>())
                    {
                        if (chest == null || !chest.isActiveAndEnabled || chest.Loot == null || chest.Loot == game.Player.SharedStash || chest.Loot.Items.Count == 0) continue;
                        float distance = Vector3.Distance(chest.transform.position, unit.Position);
                        if (distance <= bestDistance) { best = chest; bestDistance = distance; }
                    }
                    if (best == null) return "skip: no container with anything in it within 40 m of " + unit.CharacterName;
                    _botLoot = best.Loot;
                    unit.Commands.Run(new UnitInteractWithObject(best));
                    Log("Bot: container '" + best.name + "' at " + best.transform.position.x.ToString("0.0", invariant) + "," + best.transform.position.z.ToString("0.0", invariant));
                    return "ok: " + unit.CharacterName + " ordered to open a container " + bestDistance.ToString("0.0", invariant) + " m away (" + _botLoot.Items.Count + " stack(s))";
                }
                case "unequip":
                {
                    foreach (ItemSlot slot in unit.Body.AllSlots)
                    {
                        ItemEntity item = slot.MaybeItem;
                        if (item == null || item.Blueprint == null) continue;
                        slot.RemoveItem();
                        if (slot.MaybeItem != null) continue;   // the game would not let go of this one; try the next
                        _botSlot = slot; _botItem = item;
                        return "ok: took " + item.Blueprint.name + " off " + unit.CharacterName;
                    }
                    return "fail: " + unit.CharacterName + " wears nothing that can be taken off";
                }
            }
            return "fail: unknown action '" + w[0] + "'";
        }

#if !COOP_STUBS
        /// <summary>
        /// How many lines and answers lie between a point in a conversation and the nearest skill check ("check"),
        /// vendor ("trade") or fight ("fight"); int.MaxValue if none. With showable set, only through what the game
        /// would show now.
        /// </summary>
        static int DialogDistance(BlueprintScriptableObject start, string kind, bool showable, out string found)
        {
            string[] marks = kind == "check" ? new string[0] : kind == "trade" ? new[] { "StartTrade" } : new[] { "StartCombat", "SwitchFaction", "Attack", "Hostile", "SwitchToEnemy", "JoinCombat" };
            found = null;
            var visited = new HashSet<BlueprintScriptableObject>();
            var open = new Queue<KeyValuePair<BlueprintScriptableObject, int>>();
            open.Enqueue(new KeyValuePair<BlueprintScriptableObject, int>(start, 0));
            while (open.Count > 0 && visited.Count < 400)
            {
                var at = open.Dequeue();
                BlueprintScriptableObject node = at.Key;
                if (node == null || !visited.Add(node)) continue;
                var next = new List<BlueprintScriptableObject>();
                Kingmaker.ElementsSystem.ActionList[] lists = null;
                var check = node as Kingmaker.DialogSystem.Blueprints.BlueprintCheck;
                var cue = node as Kingmaker.DialogSystem.Blueprints.BlueprintCue;
                var answer = node as Kingmaker.DialogSystem.Blueprints.BlueprintAnswer;
                var list = node as Kingmaker.DialogSystem.Blueprints.BlueprintAnswersList;
                var sequence = node as Kingmaker.DialogSystem.Blueprints.BlueprintCueSequence;
                try
                {
                    var anyCue = node as Kingmaker.DialogSystem.Blueprints.BlueprintCueBase;
                    if (showable && anyCue != null && !anyCue.CanShow()) continue;
                    if (showable && answer != null && !(answer.CanShow() && answer.CanSelect())) continue;
                }
                catch (Exception) { continue; }
                if (check != null) { if (marks.Length == 0) { found = "check " + check.Type + " DC " + check.DC; return at.Value; } next.Add(check.Success); next.Add(check.Fail); }
                if (cue != null) { lists = new[] { cue.OnShow, cue.OnStop }; if (cue.Answers != null) next.AddRange(cue.Answers.Cast<BlueprintScriptableObject>()); if (cue.Continue != null && cue.Continue.Cues != null) next.AddRange(cue.Continue.Cues.Cast<BlueprintScriptableObject>()); }
                if (answer != null) { lists = new[] { answer.OnSelect }; if (answer.NextCue != null && answer.NextCue.Cues != null) next.AddRange(answer.NextCue.Cues.Cast<BlueprintScriptableObject>()); }
                if (list != null && list.Answers != null) next.AddRange(list.Answers.Cast<BlueprintScriptableObject>());
                if (sequence != null && sequence.Cues != null) next.AddRange(sequence.Cues.Cast<BlueprintScriptableObject>());
                if (lists != null && marks.Length > 0)
                    foreach (var actions in lists)
                        if (actions != null && actions.Actions != null)
                            foreach (var action in actions.Actions)
                                if (action != null && marks.Any(m => action.GetType().Name.IndexOf(m, StringComparison.Ordinal) >= 0)) { found = action.GetType().Name + "(" + ActionTargets(action) + ")"; return at.Value; }
                foreach (var n in next) open.Enqueue(new KeyValuePair<BlueprintScriptableObject, int>(n, at.Value + 1));
            }
            return int.MaxValue;
        }
#endif

#if !COOP_STUBS
        static readonly System.Reflection.FieldInfo InteractionsField = typeof(Kingmaker.UnitLogic.Parts.UnitPartInteractions)
            .GetField("m_Interactions", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

        /// <summary>
        /// True if clicking this unit starts the conversation: a DialogOnClick component on its blueprint, or a
        /// DialogOnClick / SpawnerInteractionDialog that the game put into its UnitPartInteractions (spawner ones only exist there).
        /// </summary>
        static bool OffersDialog(UnitEntityData unit, Kingmaker.DialogSystem.Blueprints.BlueprintDialog dialog)
        {
            foreach (var c in BlueprintExtenstions.GetComponents<Kingmaker.UnitLogic.Interaction.DialogOnClick>(unit.Blueprint))
                if (c != null && c.Dialog == dialog) return true;
            var part = unit.Get<Kingmaker.UnitLogic.Parts.UnitPartInteractions>();
            var list = part == null || InteractionsField == null ? null : InteractionsField.GetValue(part) as System.Collections.IEnumerable;
            if (list != null)
                foreach (object i in list)
                {
                    var onClick = i as Kingmaker.UnitLogic.Interaction.DialogOnClick;
                    if (onClick != null && onClick.Dialog == dialog) return true;
                    var spawner = i as Kingmaker.UnitLogic.Interaction.SpawnerInteractionDialog;   // a MonoBehaviour: Unity's != null also catches destroyed ones
                    if (spawner != null && spawner.Dialog == dialog) return true;
                }
            return false;
        }

        /// <summary>The unit blueprints named as speakers on the conversation's lines (DialogSpeaker.Blueprint), first lines first.</summary>
        static List<BlueprintUnit> DialogSpeakers(Kingmaker.DialogSystem.Blueprints.BlueprintDialog dialog)
        {
            var result = new List<BlueprintUnit>();
            var visited = new HashSet<BlueprintScriptableObject>();
            var open = new Queue<BlueprintScriptableObject>();
            if (dialog.FirstCue != null && dialog.FirstCue.Cues != null) foreach (var c in dialog.FirstCue.Cues) open.Enqueue(c);
            while (open.Count > 0 && visited.Count < 400)
            {
                BlueprintScriptableObject node = open.Dequeue();
                if (node == null || !visited.Add(node)) continue;
                var cue = node as Kingmaker.DialogSystem.Blueprints.BlueprintCue;
                var answer = node as Kingmaker.DialogSystem.Blueprints.BlueprintAnswer;
                var list = node as Kingmaker.DialogSystem.Blueprints.BlueprintAnswersList;
                var sequence = node as Kingmaker.DialogSystem.Blueprints.BlueprintCueSequence;
                var check = node as Kingmaker.DialogSystem.Blueprints.BlueprintCheck;
                var page = node as Kingmaker.DialogSystem.Blueprints.BlueprintBookPage;
                if (cue != null)
                {
                    if (cue.Speaker != null && !cue.Speaker.NoSpeaker && cue.Speaker.Blueprint != null && !result.Contains(cue.Speaker.Blueprint)) result.Add(cue.Speaker.Blueprint);
                    if (cue.Answers != null) foreach (var a in cue.Answers) open.Enqueue(a);
                    if (cue.Continue != null && cue.Continue.Cues != null) foreach (var c in cue.Continue.Cues) open.Enqueue(c);
                }
                if (answer != null && answer.NextCue != null && answer.NextCue.Cues != null) foreach (var c in answer.NextCue.Cues) open.Enqueue(c);
                if (list != null && list.Answers != null) foreach (var a in list.Answers) open.Enqueue(a);
                if (sequence != null && sequence.Cues != null) foreach (var c in sequence.Cues) open.Enqueue(c);
                if (check != null) { open.Enqueue(check.Success); open.Enqueue(check.Fail); }
                if (page != null) { if (page.Cues != null) foreach (var c in page.Cues) open.Enqueue(c); if (page.Answers != null) foreach (var a in page.Answers) open.Enqueue(a); }
            }
            return result;
        }

        /// <summary>
        /// A living unit in the current area that the conversation belongs to, or null: first one whose click starts it,
        /// else one whose blueprint speaks one of its lines (non-party before party, nearest to the main character first).
        /// </summary>
        static UnitEntityData SpeakerInArea(Kingmaker.DialogSystem.Blueprints.BlueprintDialog dialog)
        {
            if (dialog == null) return null;
            Game game = Game.Instance;
            UnitEntityData me = game.Player.MainCharacter.Value;
            var party = new HashSet<UnitEntityData>(game.Player.Party);
            // Not the party: companions speak lines in many conversations that belong to someone else.
            var here = game.State.Units.Where(u => u != null && u.IsInGame && !u.Descriptor.State.IsDead && u != me && !party.Contains(u) && !u.IsPlayerFaction)
                .OrderBy(u => me == null ? 0f : (u.Position - me.Position).magnitude).ToList();
            foreach (UnitEntityData u in here)
            {
                try { if (OffersDialog(u, dialog)) return u; } catch (Exception) { }
            }
            List<BlueprintUnit> speakers;
            try { speakers = DialogSpeakers(dialog); } catch (Exception) { return null; }
            foreach (BlueprintUnit speaker in speakers)
            {
                UnitEntityData u = here.FirstOrDefault(x => x.Blueprint == speaker);
                if (u != null) return u;
            }
            return null;
        }

        /// <summary>
        /// What a fight or trade action points at, e.g. "Vendor=DialogFirstSpeaker" or "Unit1=PlayerCharacter,Unit2=UnitFromSpawner".
        /// DialogFirstSpeaker / DialogCurrentSpeaker mean the unit the conversation was started with must be the right one.
        /// </summary>
        static string ActionTargets(Kingmaker.ElementsSystem.GameAction action)
        {
            var trade = action as Kingmaker.Designers.EventConditionActionSystem.Actions.StartTrade;
            if (trade != null) return "Vendor=" + EvaluatorName(trade.Vendor);
            var combat = action as Kingmaker.Designers.EventConditionActionSystem.Actions.StartCombat;
            if (combat != null) return "Unit1=" + EvaluatorName(combat.Unit1) + ",Unit2=" + EvaluatorName(combat.Unit2);
            var enemy = action as Kingmaker.Designers.EventConditionActionSystem.Actions.SwitchToEnemy;
            if (enemy != null) return "Target=" + EvaluatorName(enemy.Target);
            return "";
        }

        static string EvaluatorName(Kingmaker.ElementsSystem.UnitEvaluator e) { return e == null ? "none" : e.GetType().Name; }
#endif

#if !COOP_STUBS
        static HashSet<BlueprintBuff> _aiOnlyBuffs;
        /// <summary>What the first SkipBuff call found, for the instance code to Log once (Log is not static).</summary>
        static string AiOnlyBuffNote;

        /// <summary>
        /// Buffs that only steer enemy target choice: the Patience / Impatience / TargetedImpatience buffs named by the
        /// game's ImpatienceWatcherTickingResolve and ImpatienceCalmingPart components, and the buff carrying the ticking one.
        /// They change CombatAiData.DislikedTarget on the side that runs the AI and nothing a player sees.
        /// </summary>
        static bool SkipBuff(BlueprintBuff b)
        {
            if (b == null) return false;
            if (NeglsyncSkipsBuff(b)) return true;   // thread "neglsync": the negative-levels part brings this buff on every copy
            if (_aiOnlyBuffs == null)
            {
                var found = new HashSet<BlueprintBuff>();
                try
                {
                    foreach (var fact in ResourcesLibrary.GetBlueprints<Kingmaker.Blueprints.Facts.BlueprintUnitFact>())
                        if (fact != null) NoteAiOnlyBuffs(fact, found);
                }
                catch (Exception ex) { AiOnlyBuffNote = "could not list the AI-only buffs: " + ex.Message; }
                _aiOnlyBuffs = found;
                if (AiOnlyBuffNote == null) AiOnlyBuffNote = "buffs not copied between players (AI only): " + string.Join(", ", found.Select(x => x.name).ToArray());
            }
            if (_aiOnlyBuffs.Contains(b)) return true;
            // A buff met later that carries the ticking component (in case the list above missed it).
            if (NoteAiOnlyBuffs(b, _aiOnlyBuffs)) return true;
            return false;
        }

        /// <summary>Adds the buffs named by an Impatience component on this blueprint; true if the blueprint itself is the ticking buff.</summary>
        static bool NoteAiOnlyBuffs(BlueprintScriptableObject fact, HashSet<BlueprintBuff> into)
        {
            bool any = false;
            var components = fact.ComponentsArray;
            if (components == null) return false;
            foreach (var c in components)
            {
                var ticking = c as Kingmaker.Designers.Mechanics.Facts.Behavior.ImpatienceWatcherTickingResolve;
                if (ticking != null)
                {
                    any = true;
                    var self = fact as BlueprintBuff;
                    if (self != null) into.Add(self);
                    if (ticking.Impatience != null) into.Add(ticking.Impatience);
                    if (ticking.TargetedImpatience != null) into.Add(ticking.TargetedImpatience);
                    if (ticking.Patience != null) into.Add(ticking.Patience);
                }
                var calming = c as Kingmaker.Designers.Mechanics.Facts.Behavior.ImpatienceCalmingPart;
                if (calming != null)
                {
                    if (calming.Impatience != null) into.Add(calming.Impatience);
                    if (calming.TargetedImpatience != null) into.Add(calming.TargetedImpatience);
                    if (calming.Patience != null) into.Add(calming.Patience);
                }
            }
            return any;
        }
#else
        // The stand-ins do not model blueprint components; MatchBuffs (outside the #if) still needs the name.
        static bool SkipBuff(BlueprintBuff b) { return false; }
        static string AiOnlyBuffNote = null;
#endif

        static UnitEntityData Nearest(UnitEntityData from, Func<UnitEntityData, bool> wanted, float within)
        {
            UnitEntityData best = null;
            float bestDistance = within;
            foreach (UnitEntityData other in Game.Instance.State.Units)
            {
                if (other == from || !other.IsInGame || !wanted(other)) continue;
                float distance = (other.Position - from.Position).magnitude;
                if (distance <= bestDistance) { best = other; bestDistance = distance; }
            }
            return best;
        }
#if !COOP_STUBS
        // ================================================================ A. potions, scrolls, wands
        //
        // Quick slots: a usable item in a belt slot gives its wearer an Ability fact whose SourceItem is the item
        // (ItemEntity.OnDidEquipped -> UnitHelper.AddFact(Wielder, BlueprintItemEquipment.Ability) -> fact.SourceItem
        // = item; BlueprintAbility.GetTargetCollection is UnitDescriptor.Abilities). Clicking it is an ordinary
        // UnitUseAbility whose Spell.Fact is that fact; AbilityData.Spend calls SourceItem.SpendCharges(Caster).
        // The order is "run and sent", so each copy spends once on its own copy of the item.
        //
        // The old relay sent only the ability's blueprint with an empty spellbook. The host then took the FIRST fact
        // in Abilities with that blueprint, which can be another item giving the same spell (a potion and a wand of
        // the same spell), or nothing at all for a variant. This tags the order with the item and its slot, in the
        // SpellbookGuid string, which is empty for item abilities anyway: no change to the wire format.
        // A host without this code reads the tag as an unknown spellbook and logs "could not find ability", which
        // is what happens today for anything it cannot match. Bump Protocol.Version anyway so the mismatch is named.

        const string ItemTagPrefix = "item:";

        static bool IsItemTag(string spellbookGuid)
        {
            return spellbookGuid != null && spellbookGuid.StartsWith(ItemTagPrefix, StringComparison.Ordinal);
        }

        /// <summary>"item:&lt;item blueprint&gt;:&lt;index in Body.AllSlots or -1&gt;" for an ability that comes from an item, else "".</summary>
        static string ItemTag(UnitEntityData unit, AbilityData spell)
        {
            ItemEntity item = spell != null ? spell.SourceItem : null;
            if (item == null || item.Blueprint == null) return "";
            int index = -1, i = 0;
            foreach (ItemSlot slot in unit.Body.AllSlots)
            {
                if (ReferenceEquals(slot.MaybeItem, item)) { index = i; break; }
                i++;
            }
            return ItemTagPrefix + item.Blueprint.AssetGuid + ":" + index.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Host (and other clients): the same item's ability on this copy of the unit, preferring the same slot.</summary>
        static AbilityData FindItemAbility(UnitEntityData unit, string abilityGuid, string tag)
        {
            string[] parts = tag.Substring(ItemTagPrefix.Length).Split(':');
            string itemGuid = parts[0];
            int wantedIndex = -1;
            if (parts.Length > 1) int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out wantedIndex);

            Ability fact = null;
            int i = 0;
            foreach (ItemSlot slot in unit.Body.AllSlots)
            {
                ItemEntity item = slot.MaybeItem;
                if (item != null && item.Blueprint != null && item.Blueprint.AssetGuid == itemGuid && item.Ability != null)
                {
                    if (fact == null || i == wantedIndex) fact = item.Ability;
                    if (i == wantedIndex) break;
                }
                i++;
            }
            if (fact == null)
            {
                // Not in a slot here (equipment sync behind?): any fact on the unit that the same item gave.
                foreach (Ability candidate in unit.Descriptor.Abilities.Enumerable)
                    if (candidate.SourceItem != null && candidate.SourceItem.Blueprint != null && candidate.SourceItem.Blueprint.AssetGuid == itemGuid) { fact = candidate; break; }
            }
            if (fact == null) return null;
            if (fact.Blueprint.AssetGuid == abilityGuid) return fact.Data;

            // A variant of the item's ability (AbilityVariants): the game builds it as new AbilityData(parent, variant),
            // which keeps the parent's Fact and so its SourceItem.
            BlueprintAbility variant = ResourcesLibrary.TryGetBlueprint<BlueprintAbility>(abilityGuid);
            return variant != null ? new AbilityData(fact.Data, variant) : null;
        }

        /// <summary>
        /// Hook, after ItemEntity.SpendCharges(UnitDescriptor user) on a client. The client spent its own copy before
        /// the host did; without a hold the next belongings tick puts the potion back (ApplyInventory fills every
        /// shortfall) and takes it away again a second later. NoteLocalTrade keeps this copy's count of that item until
        /// the host's count agrees, or 10 s pass (then the host's figure wins: the host could not use it).
        /// </summary>
        public void AfterSpendCharges(ItemEntity item, bool spent)
        {
            if (!spent || ApplyingRemote || item == null || item.Blueprint == null || !Mirroring || Session.Mode != SessionMode.Client) return;
            if (!ReferenceEquals(item.Collection, Game.Instance.Player.Inventory)) return;   // not the party's shared stash
            Session.NoteLocalTrade(new[] { item.Blueprint.AssetGuid });
            ItemstateNoteSpent(item);   // itemstate part: keep this copy's charges until the host replays the use
        }

        /// <summary>
        /// Hook, prefix on ItemEntity.TryUseFromInventory(user, target): the inventory window's "use" (right click or
        /// drag on a portrait, only out of combat). It is not a unit order: it casts at once through RuleCastSpell and
        /// spends the item, so OnLocalRun never sees it. On a client it is sent to the host instead and skipped here;
        /// the host's buffs (MatchBuffs), hit points (snapshot) and item count (ApplyInventory) then reach this copy.
        /// Returns false to skip the original; result is what the UI is told (true: no error sound).
        /// </summary>
        public bool OnUseFromInventory(ItemEntity item, UnitEntityData user, TargetWrapper target, out bool result)
        {
            result = true;
            if (ApplyingRemote || !IsWelcomedClient || item == null || item.Blueprint == null || user == null) return true;
            var v = new Dictionary<string, string> { { "item", item.Blueprint.AssetGuid }, { "user", HostId(user) } };
            UnitEntityData on = target != null ? target.Unit : null;
            if (on != null) v["target"] = HostId(on);
            if (ItemuseNotYours(v["user"], user.CharacterName)) return false;   // itemuse part (#146): said on screen, not sent
            v["name"] = ItemUseAnswers.Clean(item.Name);   // itemuse part (#146): for the host's answer when it has none
            if (!ConfirmItemUseDue(v)) return false;
            SendRequest("item.use", "item.use:" + v["item"] + "|" + v["user"], "using " + v["name"], 20, v);   // #430 step 4: tracked
            Log("Asked the host to use " + item.Blueprint.name + " (" + user.CharacterName + (on != null ? " on " + on.CharacterName : "") + ")");
            return false;
        }

        void ApplyItemUse(Dictionary<string, string> v, int fromPlayer)
        {
            // itemuse part (#146): every way out without a use is answered to the asking player (ItemuseAnswer).
            string named = Value(v, "name");
            bool inCombat = Game.Instance.Player.IsInCombat;
            UnitEntityData user = FindUnit(Value(v, "user"));
            if (user == null)
            {
                Log("Item use from player " + fromPlayer + ": unknown user " + Value(v, "user"));
                ItemuseAnswer(fromPlayer, ItemUseAnswers.HostRefusal(false, false, "", "", false, inCombat, false, named));
                return;
            }
            int owner = Session.OwnerOf(user.UniqueId);
            if (owner != fromPlayer)
            {
                Log("Item use from player " + fromPlayer + " ignored: " + user.CharacterName + " is not theirs");
                ItemuseAnswer(fromPlayer, ItemUseAnswers.HostRefusal(true, false, user.CharacterName, Session.PlayerName(owner), false, inCombat, false, named));
                return;
            }
            UnitEntityData target = string.IsNullOrEmpty(Value(v, "target")) ? user : FindUnit(Value(v, "target"));
            if (target == null) target = user;
            string guid = Value(v, "item");
            ItemEntity found = null;
            foreach (ItemEntity item in Game.Instance.Player.Inventory.Items)
                if (item != null && item.Blueprint != null && item.Blueprint.AssetGuid == guid && item.IsUsableFromInventory)
                {
                    found = item;
                    if (item.HoldingSlot == null) break;   // prefer a loose one over one in a belt slot
                }
            if (found == null)
            {
                Log("Item use from player " + fromPlayer + ": no usable " + guid + " in the host's inventory (or in combat)");
                ItemuseAnswer(fromPlayer, ItemUseAnswers.HostRefusal(true, true, user.CharacterName, "", false, inCombat, false, named));
                return;
            }
            bool ok;
            ApplyingRemote = true;
            try { ok = found.TryUseFromInventory(user, new TargetWrapper(target)); }
            finally { ApplyingRemote = false; }
            Log("Used " + found.Blueprint.name + " for player " + fromPlayer + " (" + user.CharacterName + " on " + target.CharacterName + "): " + (ok ? "done" : "the game refused"));
            ItemuseAnswer(fromPlayer, ItemUseAnswers.HostRefusal(true, true, user.CharacterName, "", true, inCombat, ok, named != "" ? named : found.Name));
        }

        // ================================================================ B. camping
        //
        // Camping is host-only. A client never starts the camp here: its marker click, its click on a camp fire
        // and its camp button are turned into a request; the host camps (camp screen, roles, cooking, encounter
        // roll, clock, rations) and, when the camp is over, sends a save so every copy has the same clock, rations,
        // weariness, CampingState and whatever the night spawned.

        /// <summary>Client: the host is in its camp screen or asleep (between camp.start and camp.end).</summary>
        public bool HostCamping { get; private set; }
        /// <summary>Host: start the camp at once when a client asks (false: only tell the host's player).</summary>
        public static bool AutoCampOnRequest = true;

        bool IsWelcomedClient { get { return Mirroring && Session.Mode == SessionMode.Client && Session.HostDecidesOutcomes; } }

        /// <summary>Hook, prefix on RestController.SpawnCampPlace(Vector3 worldPosition): the "place camp" click. False skips it.</summary>
        public bool OnSpawnCampPlace(Vector3 worldPosition)
        {
            if (ApplyingRemote || !IsWelcomedClient) return true;
            var inv = CultureInfo.InvariantCulture;
            SendRequest("camp.ask", "camp", "camping", 20, new Dictionary<string, string> { { "x", worldPosition.x.ToString("R", inv) }, { "y", worldPosition.y.ToString("R", inv) }, { "z", worldPosition.z.ToString("R", inv) } });   // #430 step 4: tracked
            Log("Asked the host to camp here");
            return false;
        }

        /// <summary>Hook, prefix on RestInteraction.OnInteract(UnitEntityData user) (a camp fire clicked). The click's
        /// UnitInteractWithObject is already relayed by position, so on a client only the local camp is skipped.</summary>
        public bool OnRestInteract(UnitEntityData user)
        {
            if (ApplyingRemote || !IsWelcomedClient) return true;
            Once("camp-interact", "Camp fire used here: the host camps for everyone (the order went to the host)");
            return false;
        }

        /// <summary>Hook, prefix on RestController.Start(CampPlaceView campPlace): every way into the camp (camp fire,
        /// world-map camp button via RestCampController.ShowRestUI, scripted camp). Skipped on a client.</summary>
        public bool OnRestStart(CampPlaceView campPlace)
        {
            if (ApplyingRemote || !IsWelcomedClient) return true;
            if (campPlace == null) SendRequest("camp.ask", "camp", "camping", 20, new Dictionary<string, string>());   // world map: no position (#430 step 4: tracked)
            Log("Camp start skipped here: the host camps for everyone");
            return false;
        }

        /// <summary>Hook, prefix on RestController.StartScripted(bool immediate): the story's FakePartyRest runs on every
        /// copy and enters Rest mode without Start, so a joined copy would roll its own camp checks (hunting, cooking,
        /// building, ambush). A non-immediate scripted rest is skipped on a joined copy; the host's camp.start/camp.end
        /// and save carry the result. An immediate rest has no camp and is left alone. [IL] research/camp-rolls.md</summary>
        public bool OnRestScripted(bool immediate)
        {
            if (immediate || ApplyingRemote || !IsWelcomedClient) return true;
            Log("Scripted camp skipped here: the host camps for everyone");
            return false;
        }

        /// <summary>Hook, postfix on RestController.Start(CampPlaceView campPlace) (host).</summary>
        public void AfterRestStart(CampPlaceView campPlace)
        {
            if (!Mirroring || Session.Mode != SessionMode.Host || _campOpen) return;
            _campOpen = true;
            Session.SendGame("camp.start", new Dictionary<string, string>());
            Log("Camp started on the host");
        }

        bool _campOpen;          // host: between camp.start and camp.end
        bool _wasRestMode;

        /// <summary>Hook, postfix on RestController.Stop() (host). Stop moves the party to its camp positions, runs the
        /// camp's end actions, and calls Game.MatchTimeOfDay; the clock, rations, weariness and camp state are the host's.</summary>
        public void AfterRestStop()
        {
            if (!Mirroring || Session.Mode != SessionMode.Host || !_campOpen) return;
            _campOpen = false;
            Session.SendGame("camp.end", new Dictionary<string, string>());
            Session.RequestHandoff("the party camped");
            Log("Camp over on the host; a save for the others is due");
        }

        /// <summary>Hook, postfix on RestController.StartRandomEncounter(bool enemiesSpotted) and TryRollRandomEncounter() (host): note it.
        /// TryRollRandomEncounter is also true for a story camping encounter that interrupts the rest (no units: the line says so).</summary>
        public void AfterCampEncounter(bool started)
        {
            if (!Mirroring || Session.Mode != SessionMode.Host || !started) return;
            Log("A camp encounter started on the host; its enemies exist only here until the save after the fight");
            Session.SendGame("camp.encounter", new Dictionary<string, string>());
            CampunitsAfterEncounter();   // thread "campunits" (#211): the attackers, for the joined players to make
        }

        /// <summary>Audit 2026-12-08 F7: host-wide, the camp fire being placed for one player (game-free rule in src/Campnote.cs).</summary>
        readonly CampNotes _campPlacing = new CampNotes();

        void ApplyCampAsk(Dictionary<string, string> v, int fromPlayer)
        {
            Game game = Game.Instance;
            // thread "campnote" (#212): every outcome is answered to the asker ("camp.answer"); the rules are in src/Campnote.cs
            var ask = new CampNotes.Ask { Camping = game.CurrentMode == GameModeType.Rest, HasSpot = v.ContainsKey("x") };
            if (ask.Camping) { _campPlacing.ClearPlacing(); CampnoteAnswer(fromPlayer, CampNotes.Refusal(ask)); return; }
            if (!ConfirmCampAskDue(fromPlayer)) return;
            int first = _campPlacing.PlacingFor(fromPlayer, Time.realtimeSinceStartup);   // audit 2026-12-08 F7: another player's camp fire is on its way
            if (first >= 0) { string who = Session != null ? Session.PlayerName(first) : null; Log("Co-op: player " + fromPlayer + " asks to camp while the fire asked by " + (who ?? "player " + first) + " is being placed; not a second one"); CampnoteAnswer(fromPlayer, CampNotes.AlreadyPlacingRefusal(who)); return; }
            if (!ask.HasSpot)
            {
                Log("Player " + fromPlayer + " asks to camp (on the world map): use the camp button here");
                CampnoteAnswer(fromPlayer, CampNotes.Refusal(ask));
                return;
            }
            float px, py, pz;
            if (!CampNotes.TryReadPosition(v, out px, out py, out pz)) { Log("Co-op: player " + fromPlayer + " asks to camp, but the spot sent is not a position; refused"); CampnoteAnswer(fromPlayer, CampNotes.BadSpotRefusal); return; }   // #325
            if (Session != null && !Session.PlayerInHostArea(fromPlayer)) { Log("Co-op: player " + fromPlayer + " asks to camp from another area than the host's; refused (the spot is not one here)"); CampnoteAnswer(fromPlayer, CampNotes.OtherAreaRefusal); return; }   // sync review 2026-12-10
            var p = new Vector3(px, py, pz);
            ask.InCombat = game.Player.IsInCombat;
            if (ask.InCombat) { Log("Player " + fromPlayer + " asks to camp, but the party is in combat"); CampnoteAnswer(fromPlayer, CampNotes.Refusal(ask)); return; }
            ask.BlockingMode = CampnoteBlockingMode(game);
            if (ask.BlockingMode != "") { Log("Co-op: player " + fromPlayer + " asks to camp, but the host's game is in " + ask.BlockingMode + "; no camp fire placed"); CampnoteAnswer(fromPlayer, CampNotes.Refusal(ask)); return; }
            Log("Player " + fromPlayer + " asks to camp at (" + p.x.ToString("0.0") + ", " + p.y.ToString("0.0") + ", " + p.z.ToString("0.0") + ")");
            ApplyingRemote = true;
            try { RestController.SpawnCampPlace(p); }
            finally { ApplyingRemote = false; }
            _campPlacing.NotePlaced(fromPlayer, Time.realtimeSinceStartup);   // audit F7
            ConfirmCampPlacedNote();
            bool forbids = CampnoteAreaForbids(game);
            if (!AutoCampOnRequest) { CampnoteAnswer(fromPlayer, CampNotes.Placed(false, true, forbids)); return; }

            // The camp fire just placed (the nearest RestInteraction); the party leader walks to it like after a click.
            RestInteraction best = null;
            float bestDistance = 5f;
            foreach (RestInteraction fire in UnityEngine.Object.FindObjectsOfType<RestInteraction>())
            {
                if (fire == null || !fire.isActiveAndEnabled) continue;
                float d = Vector3.Distance(fire.transform.position, p);
                if (d < bestDistance) { best = fire; bestDistance = d; }
            }
            UnitEntityData leader = game.Player.MainCharacter.Value;
            if (best == null || leader == null) { Log("No camp fire appeared at the asked spot (camping not allowed here?)"); CampnoteAnswer(fromPlayer, CampNotes.Placed(true, false, forbids)); return; }
            // Seen in the game 2026-12-02 and on the PC 2026-12-08: UnitInteractWithObject.Init threw (TargetObject null).
            // Cause (IL): RestInteraction is a Direct interaction, and UnitInteractWithObject's constructor leaves
            // Interaction null for anything but Approach. The game's click calls Interact(user), whose
            // RestInteraction.OnInteract orders the party's UnitApproachCamp; that is used now. If it still throws
            // (no map object data yet), the fire stays placed, the walk is left to the players, and the asker is told so.
            bool walking = false;
            ApplyingRemote = true;
            try
            {
                MapObjectView view = best.MapObject;
                if (view == null || view.Data == null) throw new InvalidOperationException("the fire has no map object data yet");
                best.Interact(leader); walking = true;
            }
            catch (Exception e) { Log("Co-op: camp fire placed for player " + fromPlayer + ", but the leader cannot walk to it yet (" + e.GetType().Name + "; the game adds the fire when unpaused)"); }
            finally { ApplyingRemote = false; }
            CampnoteAnswer(fromPlayer, CampNotes.Placed(walking, true, forbids));
        }

        // ================================================================ C. cutscenes
        //
        // Cutscenes start from area scripts and dialogue (PlayCutscene game action), NPC roaming
        // (UnitRoamingController) and the camp (RestController.PlayCutscene). The first two run on every copy, the
        // camp only on the host. The game has no "skip cutscene" (no such command, key or string in 2.1.7b), so
        // there is nothing to relay for a skip. This only watches: the host names each foreground cutscene it starts
        // and finishes; a client logs any that it does not play, or still plays well after the host finished.

        readonly Dictionary<string, string> _localCutscenes = new Dictionary<string, string>();   // guid -> name, playing here
        readonly Dictionary<string, float> _hostEndedAt = new Dictionary<string, float>();         // client: guid -> when the host finished
        const float CutsceneLagSeconds = 20f;
        /// <summary>Client: stop a cutscene the host finished long ago and ask for the host's save (off until seen in a run).</summary>
        public static bool CutsceneCatchUp = false;

        static bool Foreground(CutscenePlayerData data)
        {
            return data != null && data.Cutscene != null && !data.Cutscene.IsBackground;
        }

        /// <summary>Hook, postfix on CutscenePlayerData.Start(bool queued).</summary>
        public void AfterCutsceneStart(CutscenePlayerData data)
        {
            if (!Mirroring || !Foreground(data)) return;
            string guid = data.Cutscene.AssetGuid;
            _localCutscenes[guid] = data.Cutscene.name;
            _botsceneMemory.StartedHere(guid, data.Cutscene.name, Time.realtimeSinceStartup);   // bot: cutscene-last
            _scenestep.LocalStarted(data.UniqueId, guid, SceneNow);   // part "scenestep"
            if (Session.Mode == SessionMode.Host)
            {
                var v = new Dictionary<string, string> { { "guid", guid }, { "name", data.Cutscene.name } };
                SceneStartValues(v, data.UniqueId);   // part "scenestep": the host's id, and "steps" when it sends them
                Session.SendGame("cutscene.start", v);
            }
            Log("Cutscene started here: " + data.Cutscene.name);
        }

        /// <summary>Hooks, postfix on CutscenePlayerData.set_IsFinished(bool value) with value true, and on CutscenePlayerData.Stop().</summary>
        public void AfterCutsceneEnd(CutscenePlayerData data, bool stopped)
        {
            if (!Mirroring || !Foreground(data)) return;
            string guid = data.Cutscene.AssetGuid;
            _scenestep.LocalEnded(data.UniqueId);   // part "scenestep"
            if (!_localCutscenes.Remove(guid)) return;   // Stop after finishing, or never seen starting
            _hostEndedAt.Remove(guid);
            if (Session.Mode == SessionMode.Host) Session.SendGame("cutscene.end", new Dictionary<string, string> { { "guid", guid }, { "name", data.Cutscene.name }, { "stopped", stopped ? "1" : "0" }, { "id", data.UniqueId ?? "" } });
            Log("Cutscene " + (stopped ? "stopped" : "finished") + " here: " + data.Cutscene.name);
        }

        void GapsTick()
        {
            try { ScenestepTick(); } catch (Exception ex) { Once("scenestep-tick", "Co-op: cutscene steps housekeeping failed: " + ex.Message); }   // part "scenestep"
            // Host: RestController.Stop() has no caller in Assembly-CSharp that the call search finds, so the end of
            // the camp is also taken from the game mode: Rest (8) on, then off. StartScripted(false) (FakePartyRest
            // from a conversation, which runs on every copy) enters Rest mode without Start; it is announced too.
            if (Session != null && Session.Mode == SessionMode.Host && InGame)
            {
                bool rest = Game.Instance.IsModeActive(GameModeType.Rest);
                if (rest && !_wasRestMode) AfterRestStart(null);
                if (!rest && _wasRestMode) AfterRestStop();
                _wasRestMode = rest;
            }
            else if (Session == null || Session.Mode != SessionMode.Host) { _campOpen = false; _wasRestMode = false; }   // not left over for the next hosting
            try { TriggerholdTick(); } catch (Exception ex) { Once("triggerhold-tick", "Co-op: holding area scripts failed: " + ex.Message); }   // random-encounter thread
            try { ClickhostWatchTick(); } catch (Exception ex) { Once("clickhost-watch", "Co-op: watching walk-up uses left to the host failed: " + ex.Message); }   // review M9
            if (Session == null || Session.Mode != SessionMode.Client) HostCamping = false;
            if (_hostEndedAt.Count == 0 || Session == null || Session.Mode != SessionMode.Client) return;
            float now = Time.realtimeSinceStartup;
            foreach (var kv in new List<KeyValuePair<string, float>>(_hostEndedAt))
            {
                if (now - kv.Value < CutsceneLagSeconds) continue;
                _hostEndedAt.Remove(kv.Key);
                string name;
                if (!_localCutscenes.TryGetValue(kv.Key, out name)) continue;
                Log("Cutscene '" + name + "' is still playing here " + CutsceneLagSeconds + " s after the host finished it" + (CutsceneCatchUp ? "; catching up" : ""));
                if (!CutsceneCatchUp) continue;
                CutsceneCatchUpNow(kv.Key, name);
            }
        }

        // #364: what the catch-up did since the bot's "cutscene-catchup on" (cutscene-catchup done).
        int _scenecatchTries, _scenecatchFound;
        string _scenecatchLast = "";

        /// <summary>
        /// Client: stop the host's finished cutscene still playing here and ask for the host's state (#364). Walks
        /// Game.State.Cutscenes (EntityPool&lt;CutscenePlayerData&gt;) as the stop_cutscenes cheat does, matching by
        /// blueprint; CutscenePlayerData.Queue holds only queued cutscenes. Rule: Scenecatch in src/Scenepick.cs.
        /// </summary>
        void CutsceneCatchUpNow(string guid, string name)
        {
            List<CutscenePlayerData> all = Game.Instance.State.Cutscenes.ToList();   // Stop may take it out of the pool
            var seen = new List<Scenecatch.Entry>();
            foreach (CutscenePlayerData d in all)
                seen.Add(new Scenecatch.Entry { Guid = d != null && d.Cutscene != null ? d.Cutscene.AssetGuid : "", Finished = d == null || d.IsFinished,
                    Destroyed = d == null || d.Destroyed, Background = d != null && d.Cutscene != null && d.Cutscene.IsBackground });
            List<int> toStop = Scenecatch.ToStop(seen, guid);
            int stopped = 0;
            foreach (int i in toStop)
            {
                try { all[i].Stop(); stopped++; }
                catch (Exception ex) { Log("Co-op: stopping cutscene '" + name + "' for the catch-up threw " + ex.GetType().Name + ": " + ex.Message); }
            }
            if (toStop.Count == 0) _localCutscenes.Remove(guid);   // not playing by the game's own list: its end was missed
            _scenecatchTries++; _scenecatchFound += toStop.Count;
            _scenecatchLast = Scenecatch.Outcome(name, toStop.Count, stopped);
            Log("Co-op: catch-up: " + _scenecatchLast);
            if (Scenecatch.AskHost(toStop.Count)) Session.RequestResync(false, false, "cutscene-catchup");
        }

        /// <summary>The new game messages. True when the topic was one of them.</summary>
        bool OnGapMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            switch (topic)
            {
                case "item.use":
                    if (Session.Mode == SessionMode.Host && InGame) ApplyItemUse(v, fromPlayer);
                    else if (Session.Mode == SessionMode.Host) ItemuseAnswer(fromPlayer, Session.NotInGameAnswer(topic));   // #224: never dropped without a word
                    return true;
                case "camp.ask":
                    if (Session.Mode == SessionMode.Host && InGame) ApplyCampAsk(v, fromPlayer);
                    else if (Session.Mode == SessionMode.Host) Session.Refuse(fromPlayer, Session.NotInGameAnswer(topic), new Dictionary<string, string> { { "kind", topic } });   // #224
                    return true;
                case "camp.start":
                    if (Session.Mode == SessionMode.Client) { HostCamping = true; CampnoteHeard(topic, v); Log("The host is camping; a save follows when the camp is over"); }
                    return true;
                case "camp.end":
                    if (Session.Mode == SessionMode.Client) { HostCamping = false; CampnoteHeard(topic, v); Log("The host's camp is over"); }
                    return true;
                case "camp.encounter":
                    if (Session.Mode == SessionMode.Client) { CampnoteHeard(topic, v); Log("The host's camp was attacked; those enemies are not on this copy until the save after the fight"); }
                    return true;
                case "camp.answer":
                case "camp.phase":   // thread "campnote" (#212)
                case "camp.roles":   // #313
                    if (Session.Mode == SessionMode.Client) CampnoteHeard(topic, v);
                    return true;
                case "party.note":   // #311
                    if (Session.Mode == SessionMode.Client) PartywatchHeard(v);
                    return true;
                case "camp.units":
                    CampunitsOnMessage(v);   // thread "campunits" (#211)
                    return true;
                case "script.units":
                    ScriptunitsOnMessage(v);   // thread "scriptunits" (#389)
                    return true;
                case "map.encounter":
                    EncounterOnMessage(v);   // thread "encounter" (#210)
                    return true;
                case "scene.step":   // part "scenestep" (Scenestep.Topic): a track of the host's cutscene moved on
                    SceneHeard(topic, v);
                    return true;
                case "cutscene.start":
                    BotsceneHeard(topic, v);   // bot: cutscene-last, cutscene-state
                    SceneHeard(topic, v);   // part "scenestep"
                    if (Session.Mode == SessionMode.Client)
                        Log("Host started cutscene " + Value(v, "name") + (_localCutscenes.ContainsKey(Value(v, "guid")) ? " (playing here too)" : " (not playing here yet)"));
                    return true;
                case "cutscene.end":
                    BotsceneHeard(topic, v);
                    SceneHeard(topic, v);   // part "scenestep"
                    if (Session.Mode == SessionMode.Client && _localCutscenes.ContainsKey(Value(v, "guid")))
                        _hostEndedAt[Value(v, "guid")] = Time.realtimeSinceStartup;
                    return true;
            }
            return false;
        }
#endif
}
}

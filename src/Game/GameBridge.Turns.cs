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
    // Part of GameBridge: the "turns" part (see the region comments). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
        #region turns
#if !COOP_STUBS
        // Turn-based combat (Kingmaker 2.1 "Enhanced Edition", namespace TurnBased.Controllers).
        // In this mode each copy of the game rolls its own initiative (RuleInitiativeRoll rolls Dice.D20 in
        // UnitCombatPrepareController.Tick), chooses its own next unit (CombatController.ChooseNextUnit), and ends an AI
        // unit's turn on its own once the AI has been idle for a moment (TurnController.ContinueActing). On a client the
        // AI's orders are cancelled, so its enemy turns end at once and it runs ahead of the host.
        // What this region does:
        //  - both: compare the turn-based setting at join and warn both players when it differs;
        //  - host: tells clients every turn start (a sequence number, the unit, the round) and its initiative order;
        //  - client: copies the host's initiative, starts only the turn the host has started, does not end a turn that
        //    is not its own while the host is still in it, and ends its current turn when the host has moved on;
        //  - client: tells the host when its own character's turn has ended; the host ends that turn too;
        //  - both: the end-turn key and the delay button only act for the player who owns the character in turn.
        // A client follows the host only while it hears from it (at least once a second); otherwise it runs its own turns as before.

        /// <summary>Client: follow the host's turns in turn-based combat. Off: the old behaviour (each copy runs its own).</summary>
        public static bool FollowHostTurns = true;
        const string TurnsSettingTopic = "turns.setting", TurnsTurnTopic = "turns.turn", TurnsInitTopic = "turns.init", TurnsEndTopic = "turns.end";
        const float TurnsBeatSeconds = 1f, TurnsHostSilentSeconds = 5f, TurnsInitSeconds = 0.5f;
        /// <summary>#40: the host's order goes out again at least this often in a fight, unchanged or not, for a player who
        /// joined or came back mid-fight and missed the last change.</summary>
        const float TurnsInitResendSeconds = 5f;
        const System.Reflection.BindingFlags TurnsFlags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;

        // reflection on the game's turn controller (names checked against Assembly-CSharp 2.1.7b)
        static readonly System.Reflection.FieldInfo TbNextUnit = typeof(TurnBased.Controllers.CombatController).GetField("m_NextUnit", TurnsFlags);
        static readonly System.Reflection.FieldInfo TbNextChosen = typeof(TurnBased.Controllers.CombatController).GetField("m_NextUnitChosenThisTick", TurnsFlags);
        static readonly System.Reflection.FieldInfo TbUnits = typeof(TurnBased.Controllers.CombatController).GetField("m_Units", TurnsFlags);
        static readonly System.Reflection.FieldInfo TbKnownInitiative = typeof(TurnBased.Controllers.CombatController).GetField("m_KnownInitiative", TurnsFlags);
        static readonly System.Reflection.MethodInfo TbSortUnits = typeof(TurnBased.Controllers.CombatController).GetMethod("SortUnits", TurnsFlags, null, new[] { typeof(string) }, null);
        static readonly System.Reflection.MethodInfo TbStartRound = typeof(TurnBased.Controllers.CombatController).GetMethod("StartRound", TurnsFlags, null, Type.EmptyTypes, null);
        /// <summary>private void Reset(bool tryToInitialize, bool isPartyCombatStateChanged): Enable's body; Reset(true, false) runs
        /// HandleCombatStart when the setting is on and the party is in combat (src/Tbstart.cs).</summary>
        static readonly System.Reflection.MethodInfo TbReset = typeof(TurnBased.Controllers.CombatController).GetMethod("Reset", TurnsFlags, null, new[] { typeof(bool), typeof(bool) }, null);
        static readonly System.Reflection.PropertyInfo TbRoundNumber = typeof(TurnBased.Controllers.CombatController).GetProperty("RoundNumber", TurnsFlags);
        static readonly Type TbInfoType = typeof(TurnBased.Controllers.CombatController).GetNestedType("TBUnitInfo", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        static readonly System.Reflection.FieldInfo TbInfoUnit = TbInfoType != null ? TbInfoType.GetField("Unit", TurnsFlags) : null;
        static readonly System.Reflection.FieldInfo TbInfoOverride = TbInfoType != null ? TbInfoType.GetField("InitiativeOverride", TurnsFlags) : null;
        static readonly System.Reflection.FieldInfo TbInfoSequence = TbInfoType != null ? TbInfoType.GetField("InitiativeSequence", TurnsFlags) : null;

        readonly Dictionary<string, float> _turnsNoteAt = new Dictionary<string, float>();
        /// <summary>A "Co-op: ..." log line at most once per <paramref name="seconds"/> for each key.</summary>
        /// <summary>True when TurnsNote(key, ..., seconds) would write its line now: callers on a per-tick path test it first, so the text is not built for a note that is rate limited.</summary>
        bool TurnsNoteDue(string key, float seconds)
        {
            float at;
            return !_turnsNoteAt.TryGetValue(key, out at) || Time.realtimeSinceStartup - at >= seconds;
        }

        void TurnsNote(string key, string text, float seconds = 10f)
        {
            float now = Time.realtimeSinceStartup, at;
            if (_turnsNoteAt.TryGetValue(key, out at) && now - at < seconds) return;
            _turnsNoteAt[key] = now;
            Log(text);
        }

        static string TurnsYesNo(bool on) { return on ? "on" : "off"; }

        /// <summary>The game's own "turn-based mode" option (Options, Game), or null when it cannot be read.</summary>
        static bool? TurnBasedSetting()
        {
            try { return Kingmaker.UI.SettingsUI.SettingsRoot.Instance.EnableTurnBasedMode.CurrentValue; }
            catch (Exception) { return null; }
        }

        static bool InTurnBasedCombat()
        {
            try { return TurnBased.Controllers.CombatController.IsInTurnBasedCombat(); } catch (Exception) { return false; }
        }

        static TurnBased.Controllers.CombatController TbController { get { return Game.Instance != null ? Game.Instance.TurnBasedCombatController : null; } }

        // ---- setting guard
        bool? _tbMySettingSent;
        bool _tbWasWelcomed;
        bool? _tbHostSetting;                                                        // client: the host's, as last heard
        readonly Dictionary<int, bool> _tbClientSettings = new Dictionary<int, bool>();   // host: each client's

        void TurnsSendSetting(bool on)
        {
            _tbMySettingSent = on;
            Session.SendGame(TurnsSettingTopic, new Dictionary<string, string> { { "on", on ? "1" : "0" } });
        }

        /// <summary>Puts the mismatch warning in the session's warnings (shown in the mod window) and the log, or takes it out.</summary>
        void TurnsWarn(string who, bool? hostOn, bool? theirOn)
        {
            const string prefix = "Turn-based combat: ";
            string tag = prefix + "the host has it ";
            string text = tag + TurnsYesNo(hostOn == true) + ", " + who + " has it " + TurnsYesNo(theirOn == true) +
                ". Both players must use the same setting (Options > Game > Turn-based mode), or the fight will not stay in step.";
            List<string> warnings = Session.Warnings;
            if (warnings == null) return;
            warnings.RemoveAll(x => x != null && x.StartsWith(tag) && x.Contains(", " + who + " has it "));
            if (hostOn == null || theirOn == null || hostOn == theirOn)
            {
                if (hostOn != null && theirOn != null) TurnsNote("setting-same-" + who, "Co-op: turn-based combat setting is the same for the host and " + who + " (" + TurnsYesNo(hostOn == true) + ")", 30f);
                return;
            }
            if (warnings.Count < 20) warnings.Add(text);
            TurnsNote("setting-differs-" + who, "Co-op: WARNING " + text, 30f);
        }

        void TurnsSettingTick()
        {
            bool? mine = TurnBasedSetting();
            if (mine == null) { TurnsNote("setting-unreadable", "Co-op: could not read this game's turn-based setting; it will not be compared", 300f); return; }
            if (Session.Mode == SessionMode.Client)
            {
                bool welcomed = Session.Welcomed;
                if (welcomed && (!_tbWasWelcomed || _tbMySettingSent != mine)) { TurnsSendSetting(mine.Value); if (_tbHostSetting != null) TurnsWarn("this player", _tbHostSetting, mine); }
                _tbWasWelcomed = welcomed;
                if (!welcomed) { _tbMySettingSent = null; _tbHostSetting = null; }
            }
            else if (Session.Mode == SessionMode.Host)
            {
                _tbWasWelcomed = false;
                if (_tbMySettingSent != mine)
                {
                    bool first = _tbMySettingSent == null;
                    TurnsSendSetting(mine.Value);
                    if (!first) foreach (var kv in _tbClientSettings) TurnsWarn(Session.PlayerName(kv.Key), mine, kv.Value);
                }
            }
            else { _tbMySettingSent = null; _tbWasWelcomed = false; _tbHostSetting = null; _tbClientSettings.Clear(); }
        }

        // ---- host: what clients follow
        int _tbSeq;
        object _tbHostTurnBox;  // typed object: a feature-only game type stays out of GameBridge's own fields (issue #5, tools/coretypes)
        TurnBased.Controllers.TurnController _tbHostTurn { get { return _tbHostTurnBox as TurnBased.Controllers.TurnController; } set { _tbHostTurnBox = value; } }
        float _tbBeatAt, _tbInitAt, _tbInitSentAt;
        string _tbInitSent;
        int _tbInitResends;
        bool _tbHostWasOn;

        void TurnsHostTick()
        {
            float now = Time.realtimeSinceStartup;
            bool on = InGame && InTurnBasedCombat() && TbController != null;
            TurnBased.Controllers.TurnController turn = on ? TbController.CurrentTurn : null;
            bool fresh = turn != null && !ReferenceEquals(turn, _tbHostTurn);
            if (fresh) { _tbHostTurn = turn; _tbSeq++; }
            if (!on && !_tbHostWasOn) return;   // nothing to say outside turn-based combat (one "off" is sent when it ends)
            if (fresh || on != _tbHostWasOn || now - _tbBeatAt >= TurnsBeatSeconds)
            {
                _tbBeatAt = now;
                _tbHostWasOn = on;
                var v = new Dictionary<string, string> { { "on", on ? "1" : "0" }, { "seq", _tbSeq.ToString(CultureInfo.InvariantCulture) } };
                if (on)
                {
                    v["round"] = TbController.RoundNumber.ToString(CultureInfo.InvariantCulture);
                    if (_tbHostTurn != null && _tbHostTurn.Unit != null) { v["unit"] = HostId(_tbHostTurn.Unit); v["status"] = ((int)_tbHostTurn.Status).ToString(CultureInfo.InvariantCulture); }
                }
                Session.SendGame(TurnsTurnTopic, v);
                if (fresh && _tbHostTurn.Unit != null) Log("Co-op: turn " + _tbSeq + " (round " + TbController.RoundNumber + "): " + _tbHostTurn.Unit.CharacterName + " (sent to players)");
                if (!on) { _tbInitSent = null; Log("Co-op: turn-based combat ended on the host (sent to players)"); }
            }
            if (on && now - _tbInitAt >= TurnsInitSeconds)
            {
                _tbInitAt = now;
                string list = TurnsInitiativeList();
                if (list != null && (list != _tbInitSent || now - _tbInitSentAt >= TurnsInitResendSeconds))
                {
                    if (_tbInitSent == null && _tbInitResends++ < 20) Log("Co-op: turn-based: the host's initiative order sent in full (a fight began or a player joined; also every " + TurnsInitResendSeconds + " s in a fight)");
                    _tbInitSent = list; _tbInitSentAt = now;
                    Session.SendGame(TurnsInitTopic, new Dictionary<string, string> { { "list", list } });
                }
            }
        }

        /// <summary>The host's turn order: "id|initiative|random|override|sequence;..." in the controller's order.</summary>
        string TurnsInitiativeList()
        {
            var units = TbUnits != null ? TbUnits.GetValue(TbController) as System.Collections.IList : null;
            if (units == null || TbInfoUnit == null) return null;
            var parts = new List<string>();
            foreach (object info in units)
            {
                var unit = TbInfoUnit.GetValue(info) as UnitEntityData;
                if (unit == null) continue;
                int? over = TbInfoOverride != null ? (int?)TbInfoOverride.GetValue(info) : null;
                int sequence = TbInfoSequence != null ? (int)TbInfoSequence.GetValue(info) : 0;
                parts.Add(HostId(unit) + "|" + unit.CombatState.Initiative.ToString(CultureInfo.InvariantCulture) + "|" + unit.CombatState.InitiativeRandom.ToString(CultureInfo.InvariantCulture) + "|" +
                    (over.HasValue ? over.Value.ToString(CultureInfo.InvariantCulture) : "") + "|" + sequence.ToString(CultureInfo.InvariantCulture) + TbmoreSurpriseField(info));
            }
            return string.Join(";", parts.ToArray());
        }

        /// <summary>Host: a client says its own character's turn has ended there.</summary>
        void TurnsOnClientEnd(Dictionary<string, string> v, int fromPlayer)
        {
            string unitId = Value(v, "unit");
            int seq;
            int.TryParse(Value(v, "seq"), NumberStyles.Integer, CultureInfo.InvariantCulture, out seq);
            var turn = InTurnBasedCombat() && TbController != null ? TbController.CurrentTurn : null;
            string who = Session.PlayerName(fromPlayer);
            if (turn == null || turn.Unit == null) { TurnsNote("end-none", "Co-op: " + who + " ended a turn, but no turn is running here"); return; }
            if (seq != _tbSeq || HostId(turn.Unit) != unitId) { TurnsNote("end-stale", "Co-op: " + who + " ended turn " + seq + ", but turn " + _tbSeq + " (" + turn.Unit.CharacterName + ") is running here; ignored"); return; }
            if (Session.OwnerOf(unitId) != fromPlayer) { TurnsNote("end-owner", "Co-op: refused " + who + "'s end of " + turn.Unit.CharacterName + "'s turn: that character belongs to " + Session.PlayerName(Session.OwnerOf(unitId))); return; }
            if ((int)turn.Status >= (int)TurnBased.Controllers.TurnController.TurnStatus.Ending) return;
            ApplyingRemote = true;
            try { turn.ForceToEnd(true); }
            finally { ApplyingRemote = false; }
            Log("Co-op: " + who + " ended " + turn.Unit.CharacterName + "'s turn " + seq + "; ended here too");
        }

        // ---- client: following the host
        int _tbHostSeq = -1, _tbHostRound;
        string _tbHostUnit;
        bool _tbHostOn;
        float _tbHostHeardAt = -1000f, _tbApplyInitAt;
        int _tbStartedSeq = -1;
        object _tbStartedTurnBox;  // typed object: a feature-only game type stays out of GameBridge's own fields (issue #5, tools/coretypes)
        TurnBased.Controllers.TurnController _tbStartedTurn { get { return _tbStartedTurnBox as TurnBased.Controllers.TurnController; } set { _tbStartedTurnBox = value; } }
        bool _tbEndSent, _tbForcing, _tbWasFollowing;
        string _tbHostInit, _tbHostInitApplied;
        public int TurnsCorrections;

        /// <summary>Client, in turn-based combat, hearing from a host that is in turn-based combat too.</summary>
        bool TurnsFollowing
        {
            get
            {
                return FollowHostTurns && Session != null && Session.Mode == SessionMode.Client && Session.Welcomed && _tbHostOn &&
                    Time.realtimeSinceStartup - _tbHostHeardAt < TurnsHostSilentSeconds && InGame && InTurnBasedCombat() && TbController != null;
            }
        }

        bool TurnsOwnedHere(UnitEntityData unit)
        {
            return unit != null && Session != null && Session.OwnerOf(HostId(unit)) == Session.LocalId;
        }

        void TurnsClientTick()
        {
            bool following = TurnsFollowing;
            if (following != _tbWasFollowing)
            {
                _tbWasFollowing = following;
                if (following) Log("Co-op: following the host's turns (turn-based combat)");
                else if (InTurnBasedCombat()) Log("Co-op: no longer following the host's turns (" + (!_tbHostOn ? "the host is not in turn-based combat" : "nothing heard from the host for " + TurnsHostSilentSeconds + " s") + "); this copy runs its own turns");
                if (!following) { _tbStartedTurn = null; _tbStartedSeq = -1; _tbHostInitApplied = null; }
            }
            if (!following) return;

            float now = Time.realtimeSinceStartup;
            if (_tbHostInit != null && (_tbHostInit != _tbHostInitApplied || now - _tbApplyInitAt >= 2f)) { _tbApplyInitAt = now; TurnsApplyInitiative(); }

            var turn = TbController.CurrentTurn;
            if (turn == null || turn.Unit == null) return;
            int status = (int)turn.Status;
            if (!ReferenceEquals(turn, _tbStartedTurn) && _tbHostSeq > _tbStartedSeq && _tbHostUnit != null && HostId(turn.Unit) == _tbHostUnit)
            {
                // Started here before the host's word came, and it is the host's turn too: take it as that turn.
                _tbStartedTurn = turn; _tbStartedSeq = _tbHostSeq; _tbEndSent = false;
                Log("Co-op: " + turn.Unit.CharacterName + "'s turn here is the host's turn " + _tbHostSeq);
            }
            bool mine = ReferenceEquals(turn, _tbStartedTurn);
            bool hostMovedOn = !mine || _tbHostSeq > _tbStartedSeq;
            if (hostMovedOn && status < (int)TurnBased.Controllers.TurnController.TurnStatus.Ending)
            {
                // The host has started another turn (or this one was started here before the host's word came).
                _tbForcing = true;
                try { turn.ForceToEnd(false); }
                finally { _tbForcing = false; }
                TurnsCorrections++;
                TurnsNote("forced-end", "Co-op: ended " + turn.Unit.CharacterName + "'s turn here: the host is on turn " + _tbHostSeq + " (" + TurnsHostUnitName() + ")", 3f);
                return;
            }
            // This player's own character has finished its turn here: tell the host, which ends it too.
            if (mine && !_tbEndSent && _tbStartedSeq == _tbHostSeq && status >= (int)TurnBased.Controllers.TurnController.TurnStatus.Ending && TurnsOwnedHere(turn.Unit))
            {
                _tbEndSent = true;
                Session.SendGame(TurnsEndTopic, new Dictionary<string, string> { { "unit", HostId(turn.Unit) }, { "seq", _tbStartedSeq.ToString(CultureInfo.InvariantCulture) } });
                Log("Co-op: " + turn.Unit.CharacterName + "'s turn " + _tbStartedSeq + " ended here; told the host");
            }
        }

        string TurnsHostUnitName()
        {
            UnitEntityData u = _tbHostUnit != null ? FindUnit(_tbHostUnit) : null;
            return u != null ? u.CharacterName : (_tbHostUnit ?? "nobody");
        }

        /// <summary>Client: give units the host's initiative, roll for roll, and sort the turn order again.</summary>
        void TurnsApplyInitiative()
        {
            _tbHostInitApplied = _tbHostInit;
            var units = TbUnits != null ? TbUnits.GetValue(TbController) as System.Collections.IList : null;
            if (units == null || TbInfoUnit == null) return;
            var infos = new Dictionary<UnitEntityData, object>();
            foreach (object info in units) { var u = TbInfoUnit.GetValue(info) as UnitEntityData; if (u != null) infos[u] = info; }
            var known = TbKnownInitiative != null ? TbKnownInitiative.GetValue(TbController) as Dictionary<string, int> : null;
            int changed = 0, missing = 0;
            foreach (string entry in _tbHostInit.Split(';'))
            {
                string[] p = entry.Split('|');
                if (p.Length < 5) continue;
                UnitEntityData unit = FindUnit(p[0]);
                object info;
                if (unit == null || !infos.TryGetValue(unit, out info)) { missing++; continue; }
                int init, random, sequence, over;
                if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out init) || !int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out random)) continue;
                int.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out sequence);
                int? hostOver = int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out over) ? (int?)over : null;
                bool diff = false;
                if (unit.CombatState.Initiative != init) { unit.CombatState.Initiative = init; diff = true; }
                if (unit.CombatState.InitiativeRandom != random) { unit.CombatState.InitiativeRandom = random; diff = true; }
                if (TbInfoOverride != null && !Nullable.Equals((int?)TbInfoOverride.GetValue(info), hostOver)) { TbInfoOverride.SetValue(info, hostOver); diff = true; }
                if (TbInfoSequence != null && (int)TbInfoSequence.GetValue(info) != sequence) { TbInfoSequence.SetValue(info, sequence); diff = true; }
                if (TbmoreApplySurprise(info, p)) diff = true;   // surprise-round flags (GameBridge.Tbmore.cs)
                if (known != null) known[unit.UniqueId] = init;
                if (diff) changed++;
            }
            if (missing > 0) _tbHostInitApplied = null;   // try again when those units are in this copy's fight
            if (changed == 0) return;
            if (TbSortUnits != null) TbSortUnits.Invoke(TbController, new object[] { "co-op: the host's initiative" });
            TurnsCorrections++;
            TurnsNote("initiative", "Co-op: took the host's initiative for " + changed + " unit(s)" + (missing > 0 ? " (" + missing + " not in this copy's fight yet)" : ""), 5f);
        }

        /// <summary>Client: the round number of the host's turn, using the game's own StartRound when one round behind.</summary>
        void TurnsMatchRound(TurnBased.Controllers.CombatController cc)
        {
            if ((_tbHostRound <= 0 && !TbmoreHostInSurpriseRound) || cc.RoundNumber == _tbHostRound) return;   // round 0: the host's surprise round
            int before = cc.RoundNumber;
            if (cc.RoundNumber == _tbHostRound - 1 && TbStartRound != null) TbStartRound.Invoke(cc, null);
            if (cc.RoundNumber != _tbHostRound && TbRoundNumber != null) TbRoundNumber.SetValue(cc, _tbHostRound, null);
            TurnsNote("round", "Co-op: round " + before + " -> " + cc.RoundNumber + " to match the host", 3f);
        }

        // ---- hooks (called from Main.Hooks)

        /// <summary>Prefix, CombatController.ChooseNextUnit. Client: the next unit is the one the host has started, or nobody yet.</summary>
        public bool TurnsAllowChooseNext(TurnBased.Controllers.CombatController cc)
        {
            if (!TurnsFollowing || !ReferenceEquals(cc, TbController)) return true;
            UnitEntityData target = _tbHostSeq > _tbStartedSeq && _tbHostUnit != null ? FindUnit(_tbHostUnit) : null;
            if (target == null)
            {
                TurnsNote("wait", "Co-op: waiting for the host's next turn (host turn " + _tbHostSeq + ", " + TurnsHostUnitName() + ")", 5f);
                return false;
            }
            TurnsMatchRound(cc);
            if (TbNextUnit != null) TbNextUnit.SetValue(cc, target);
            if (TbNextChosen != null) TbNextChosen.SetValue(cc, true);
            return false;
        }

        /// <summary>Prefix, CombatController.StartTurn. Client: only the turn the host has started.</summary>
        public bool TurnsAllowStartTurn(TurnBased.Controllers.CombatController cc, UnitEntityData unit)
        {
            if (!TurnsFollowing || !ReferenceEquals(cc, TbController) || unit == null) return true;
            if (_tbHostSeq > _tbStartedSeq && _tbHostUnit != null && HostId(unit) == _tbHostUnit) return true;
            TurnsCorrections++;
            TurnsNote("start-refused", "Co-op: did not start " + unit.CharacterName + "'s turn here: the host is on turn " + _tbHostSeq + " (" + TurnsHostUnitName() + ")", 3f);
            return false;
        }

        /// <summary>Postfix, CombatController.StartTurn. Client: remember which host turn is now running here.</summary>
        public void TurnsAfterStartTurn(TurnBased.Controllers.CombatController cc, UnitEntityData unit)
        {
            if (!TurnsFollowing || !ReferenceEquals(cc, TbController) || cc.CurrentTurn == null || unit == null) return;
            if (!ReferenceEquals(cc.CurrentTurn.Unit, unit) || ReferenceEquals(cc.CurrentTurn, _tbStartedTurn) || _tbHostUnit == null || HostId(unit) != _tbHostUnit) return;
            if ((int)cc.CurrentTurn.Status >= (int)TurnBased.Controllers.TurnController.TurnStatus.Ending) return;   // the game did not start it (an older, ended turn)
            _tbStartedTurn = cc.CurrentTurn;
            _tbStartedSeq = _tbHostSeq;
            _tbEndSent = false;
            TurnsMatchRound(cc);
        }

        /// <summary>Prefix, TurnController.ToEnd. Client: a turn that is not this player's ends when the host says so.</summary>
        public bool TurnsAllowToEnd(TurnBased.Controllers.TurnController turn)
        {
            if (_tbForcing || ApplyingRemote || !TurnsFollowing) return true;
            if (!ReferenceEquals(turn, _tbStartedTurn) || _tbStartedSeq != _tbHostSeq || TurnsOwnedHere(turn.Unit)) return true;
            TurnsNote("hold-" + _tbStartedSeq, "Co-op: " + (turn.Unit != null ? turn.Unit.CharacterName : "?") + "'s turn is held open here until the host ends it", 30f);
            return false;
        }

        /// <summary>Prefix, Game.PauseBind (the end-turn key and the clock button in turn-based combat).
        /// Only the player who owns the character in turn may end its turn.</summary>
        public bool TurnsAllowEndTurnKey()
        {
            if (Session == null || Session.Mode == SessionMode.Offline || !InGame || !InTurnBasedCombat() || TbController == null) return true;
            var turn = TbController.CurrentTurn;
            if (turn == null || turn.Unit == null) return true;
            if (Session.Mode == SessionMode.Client && !Session.Welcomed) return true;
            int owner = Session.OwnerOf(HostId(turn.Unit));
            if (owner == Session.LocalId) return true;
            if (Session.Mode == SessionMode.Host && !Session.Players.Any(p => p.Id == owner)) return true;   // its player is not here
            bool canEnd = false;
            try { canEnd = turn.CanEndTurnAndNoActing() && !TbController.WaitingForUI.Value; } catch (Exception) { }
            if (!canEnd) return true;   // the key only speeds the game up here; leave that alone
            if (Session.Mode == SessionMode.Client && !TurnsFollowing) return true;
            TurnsNote("key", "Co-op: only " + Session.PlayerName(owner) + " can end " + turn.Unit.CharacterName + "'s turn", 3f);
            return false;
        }

        /// <summary>Prefix, TurnController.DelayInitiaive. Only the owner delays: the host for its own characters (sent on by
        /// TbmoreAfterDelay), a client by asking the host (TbmoreClientDelay); the host's answer delays it here.</summary>
        public bool TurnsAllowDelay(TurnBased.Controllers.TurnController turn, UnitEntityData delayTarget)
        {
            if (Session == null || Session.Mode == SessionMode.Offline || ApplyingRemote) return true;
            if (Session.Mode == SessionMode.Client && !Session.Welcomed) return true;
            if (Session.Mode == SessionMode.Client && !FollowHostTurns) return true;   // switches: not following the host's turns: the old behaviour
            if (Session.Mode == SessionMode.Client) return TbmoreClientDelay(turn, delayTarget);   // asks the host (GameBridge.Tbmore.cs)
            if (turn != null && turn.Unit != null && Session.OwnerOf(HostId(turn.Unit)) != Session.HostId) { TurnsNote("delay", "Co-op: only " + Session.PlayerName(Session.OwnerOf(HostId(turn.Unit))) + " can delay " + turn.Unit.CharacterName + "'s turn", 3f); return false; }
            return true;
        }

        /// <summary>Client: this player's own character is in its turn here (position corrections then wait).</summary>
        bool TurnsOwnTurnNow(UnitEntityData unit)
        {
            if (!TurnsFollowing) return false;
            var turn = TbController.CurrentTurn;
            return turn != null && ReferenceEquals(turn, _tbStartedTurn) && ReferenceEquals(turn.Unit, unit) && _tbStartedSeq == _tbHostSeq && TurnsOwnedHere(unit);
        }

        // ---- messages and tick

        // ---- every copy: a turn-based fight the game did not set up here (verify round 2, q931x001; src/Tbstart.cs)
        readonly TbstartRule _tbStart = new TbstartRule();

        /// <summary>Every frame, after the host's setting is written: in turn-based combat whose controller holds no units (or is
        /// not Initialized) for a second, run the game's own set-up, Reset(true, false), as Enable does. Host and every joined copy.</summary>
        void TurnsStartTick()
        {
            if (!InGame) return;
            var cc = TbController;
            bool inTb = cc != null && InTurnBasedCombat();
            var units = inTb && TbUnits != null ? TbUnits.GetValue(cc) as System.Collections.IList : null;
            int count = units != null ? units.Count : 0;
            bool initialized = inTb && cc.Initialized;
            TurnsClockTick(cc, inTb);   // nightly 2026-12-13 turns-4: a fight start never set here takes the clock back (src/Tbclock.cs)
            if (!_tbStart.Tick(FollowHostTurns, inTb, TbstartRule.SetUp(initialized, count), Time.realtimeSinceStartup)) return;
            int roundBefore = cc.RoundNumber;
            string error = null;
            if (TbReset == null) error = "CombatController.Reset(bool, bool) not found in this game version";
            else
            {
                try { TbReset.Invoke(cc, new object[] { true, false }); }
                catch (System.Reflection.TargetInvocationException ex)
                {
                    Exception inner = ex.InnerException ?? ex;
                    string stack = inner.StackTrace ?? "";
                    int cut = stack.IndexOf('\n'); if (cut > 0) { int cut2 = stack.IndexOf('\n', cut + 1); stack = cut2 > 0 ? stack.Substring(0, cut2) : stack; }
                    error = inner.GetType().Name + ": " + inner.Message + " | " + stack.Replace("\n", " <- ").Trim();
                }
            }
            var after = TbUnits != null ? TbUnits.GetValue(cc) as System.Collections.IList : null;
            Log("Co-op: " + TbstartRule.Line(initialized, count, roundBefore, after != null ? after.Count : 0, cc.RoundNumber, error, _tbStart.TriesThisFight));
            if (error == null && _tbHostInit != null) _tbHostInitApplied = null;   // a joined copy takes the host's initiative again at once
        }

        readonly TbclockRule _tbClock = new TbclockRule();
        object _tbClockPlayer;   // the Player the remembered clock belongs to (a load makes a new one)
        /// <summary>private TimeSpan m_StartTime: written only by CombatController.Clear(); TickTime adds TimeSinceStart to it [IL 2.1.7b].</summary>
        static readonly System.Reflection.FieldInfo TbStartTime = typeof(TurnBased.Controllers.CombatController).GetField("m_StartTime", TurnsFlags);

        void TurnsClockTick(TurnBased.Controllers.CombatController cc, bool inTb)
        {
            Player player = Game.Instance.Player;
            if (!ReferenceEquals(player, _tbClockPlayer)) { _tbClock.Forget(); _tbClockPlayer = player; }
            if (player == null || TbStartTime == null) return;
            long start = inTb && cc != null ? ((TimeSpan)TbStartTime.GetValue(cc)).Ticks : 0;
            long clock = player.GameTime.Ticks;
            long? fix = _tbClock.Tick(FollowHostTurns, true, inTb, clock, start);
            if (fix == null) return;
            TbStartTime.SetValue(cc, new TimeSpan(fix.Value));
            player.GameTime = new TimeSpan(fix.Value) + TimeSpan.FromSeconds(cc.TimeSinceStart);   // what TickTime writes next
            TurnsNote("tbclock", "Co-op: " + TbclockRule.Line(start, clock, fix.Value), 10f);
        }

        /// <summary>Called from Tick every frame.</summary>
        void TurnsTick()
        {
            if (Session == null) return;
            TurnsSettingTick();
            try { TbhostTick(); } catch (Exception ex) { TurnsNote("tbhost-failed", "Co-op: the host's turn-based setting was not set here: " + ex.Message, 30f); }   // #379
            try { TurnsStartTick(); } catch (Exception ex) { TurnsNote("tbstart-failed", "Co-op: the turn-based fight check failed here: " + ex.Message, 30f); }   // q931x001
            TbmoreTick();
            if (Session.Mode == SessionMode.Host) TurnsHostTick();
            else { _tbHostTurn = null; _tbHostWasOn = false; }
            if (Session.Mode == SessionMode.Client) TurnsClientTick();
            else { _tbWasFollowing = false; _tbHostOn = false; _tbStartedTurn = null; _tbStartedSeq = -1; _tbHostSeq = -1; _tbHostInit = null; }
        }

        /// <summary>Game messages of this region; true when the topic was one of them.</summary>
        bool OnTurnsMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (!topic.StartsWith("turns.")) return false;
            if (topic == TurnsSettingTopic)
            {
                bool theirs = Value(v, "on") == "1";
                bool? mine = TurnBasedSetting();
                if (Session.Mode == SessionMode.Host)
                {
                    _tbClientSettings[fromPlayer] = theirs;
                    TurnsWarn(Session.PlayerName(fromPlayer), mine, theirs);
                    if (mine != null) TurnsSendSetting(mine.Value);   // the newcomer hears the host's
                    _tbInitSent = null;   // #40: and the fight's initiative order on the next tick (sent only on a change before)
                }
                else if (Session.Mode == SessionMode.Client)
                {
                    _tbHostSetting = theirs;
                    TurnsWarn("this player", theirs, mine);
                }
                return true;
            }
            if (topic == TurnsTurnTopic)
            {
                if (Session.Mode != SessionMode.Client) return true;
                int seq, round;
                int.TryParse(Value(v, "seq"), NumberStyles.Integer, CultureInfo.InvariantCulture, out seq);
                int.TryParse(Value(v, "round"), NumberStyles.Integer, CultureInfo.InvariantCulture, out round);
                _tbHostHeardAt = Time.realtimeSinceStartup;
                _tbHostOn = Value(v, "on") == "1";
                if (seq < _tbHostSeq) { _tbStartedSeq = -1; _tbStartedTurn = null; }   // the host's count started again (it reloaded)
                if (seq != _tbHostSeq && _tbHostOn) Log("Co-op: host turn " + seq + " (round " + round + "): " + (FindUnit(Value(v, "unit")) != null ? FindUnit(Value(v, "unit")).CharacterName : Value(v, "unit")));
                _tbHostSeq = seq;
                _tbHostRound = round;
                string unit = Value(v, "unit");
                _tbHostUnit = string.IsNullOrEmpty(unit) ? null : unit;
                if (!_tbHostOn) _tbHostInit = null;
                return true;
            }
            if (topic == TurnsInitTopic)
            {
                if (Session.Mode == SessionMode.Client) { _tbHostInit = Value(v, "list"); _tbApplyInitAt = 0; }
                return true;
            }
            if (topic == TurnsEndTopic)
            {
                if (Session.Mode == SessionMode.Host) TurnsOnClientEnd(v, fromPlayer);
                return true;
            }
            return true;
        }

        /// <summary>Test-bot actions of this region, or null. tb-state: the mode and the current turn; tb-end: end the
        /// current turn as the end-turn key would (refused for a character this player does not own).</summary>
        string BotTurns(string[] w, Session session)
        {
            if (w[0] == "tb-state")
            {
                var cc = TbController;
                bool? setting = TurnBasedSetting();
                bool inTb = InTurnBasedCombat();
                var sb = new System.Text.StringBuilder("ok: setting " + (setting == null ? "unknown" : TurnsYesNo(setting.Value)) + ", turn-based combat " + (inTb ? "yes" : "no"));
                if (inTb && cc != null)
                {
                    var turn = cc.CurrentTurn;
                    sb.Append(", round " + cc.RoundNumber + ", current " + (turn != null && turn.Unit != null ? turn.Unit.CharacterName + " (" + turn.Status + (TurnsOwnedHere(turn.Unit) ? ", mine" : ", owner " + session.PlayerName(session.OwnerOf(HostId(turn.Unit)))) + ")" : "none"));
                }
                if (session.Mode == SessionMode.Host) sb.Append(", host turn " + _tbSeq);
                if (session.Mode == SessionMode.Client) sb.Append(", host " + (_tbHostOn ? "in" : "not in") + " turn-based combat, host turn " + _tbHostSeq + " (" + TurnsHostUnitName() + ", round " + _tbHostRound + "), started here " + _tbStartedSeq + ", following " + (TurnsFollowing ? "yes" : "no") + ", corrections " + TurnsCorrections + ", host setting " + (_tbHostSetting == null ? "unknown" : TurnsYesNo(_tbHostSetting.Value))
                    + ", host decides " + (TbhostDecides ? "yes" : "no") + ", own setting kept " + (_tbhost.Own == null ? "none" : TurnsYesNo(_tbhost.Own.Value)));
                // The order comes last: "expect-same order N" reads the N words after "order", and words that differ per copy
                // ("host turn" on the host, "host in ..." on a joined copy) must not follow it (game run 2026-12-02, #379).
                if (inTb && cc != null) sb.Append(", order " + string.Join(",", cc.SortedUnits.Where(u => u != null).Select(u => u.CharacterName + ":" + u.CombatState.Initiative).ToArray()));
                return sb.ToString();
            }
            if (w[0] == "tb-init")
            {
                // The initiative of every unit in the fight as this copy has it: "Name=initiative/random/flags", flags from the surprise
                // round field (g = the fight has a surprise round, s = surprising, d = surprised, a = acts in it, - = none). Read for
                // "expect-same init" on both copies (names with a space split the list: raise the count).
                if (!InTurnBasedCombat() || TbController == null) return "fail: no turn-based fight";
                var units = TbUnits != null ? TbUnits.GetValue(TbController) as System.Collections.IList : null;
                if (units == null || TbInfoUnit == null) return "fail: the unit list is not readable";
                var named = new List<string>();
                foreach (object info in units)
                {
                    var unit = TbInfoUnit.GetValue(info) as UnitEntityData;
                    if (unit == null) continue;
                    named.Add(unit.CharacterName.Replace(' ', '_') + "=" + unit.CombatState.Initiative.ToString(CultureInfo.InvariantCulture) + "/" +
                        unit.CombatState.InitiativeRandom.ToString(CultureInfo.InvariantCulture) + "/" + TbmoreSurpriseField(info).TrimStart('|'));
                }
                return "ok: round " + TbController.RoundNumber + ", init " + string.Join(",", named.ToArray());
            }
            if (w[0] == "tb-end")
            {
                var cc = TbController;
                if (!InTurnBasedCombat() || cc == null || cc.CurrentTurn == null || cc.CurrentTurn.Unit == null) return "fail: no turn is running";
                var turn = cc.CurrentTurn;
                if (session.Mode != SessionMode.Offline && !TurnsOwnedHere(turn.Unit)) return "fail: " + turn.Unit.CharacterName + " belongs to " + session.PlayerName(session.OwnerOf(HostId(turn.Unit)));
                if (!turn.CanEndTurnAndNoActing()) return "fail: " + turn.Unit.CharacterName + "'s turn cannot be ended now (" + turn.Status + ")";
                turn.ForceToEnd(true);
                return "ok: ended " + turn.Unit.CharacterName + "'s turn";
            }
            return null;
        }
#endif
        #endregion
    }
}

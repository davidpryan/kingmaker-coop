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
    // Part of GameBridge: the "tbmore" part, more of turn-based combat on top of the "turns" part (GameBridge.Turns.cs).
    public partial class GameBridge
    {
        #region tbmore
#if !COOP_STUBS
        // What this part adds (all names checked against Assembly-CSharp 2.1.7b):
        //  - delay: a client's delay (TurnController.DelayInitiaive(delayTarget), from the initiative tracker) is sent to
        //    the host as "tbmore.delay"; the host checks owner and turn and runs the game's own DelayInitiaive. Every
        //    delay the host's game carries out (CombatController.HandleDelayTurn(unit, targetUnit), the handler of
        //    TurnController.OnDelay) is sent to clients as "tbmore.delayed", and a client that is in that same turn delays
        //    it the same way; the new order then also arrives with turns.init as before.
        //  - surprise round: CombatController.HandleCombatStart decides m_HasSurpriseRound (round 0) and, per unit
        //    (TBUnitInfo), Surprising and ActingInSurpriseRound; HandleUnitRollsInitiative sets Surprised; StartRound
        //    clears all three; UnitsOrderComaprer.Compare puts ActingInSurpriseRound first. Each copy decides this from
        //    its own commands and timing, so the host's flags travel as a 6th field of each turns.init entry.
        //  - the "Auto end turn" option (SettingsRoot.AutoEndTurn, read by TurnController.HasExtraAction) is compared at
        //    join like the turn-based option: the host's copy ends a client character's turn by the host's option.
        //  - while a client holds an AI unit's turn open for the host (TurnsAllowToEnd), TurnController.Tick calls
        //    AiBrainController.ForceTick every frame (status Acting, no commands, unit not directly controllable), and
        //    every order the brain picks is cancelled here. TickBrain is skipped on the client for that unit.

        const string TbmoreDelayTopic = "tbmore.delay", TbmoreDelayedTopic = "tbmore.delayed", TbmoreDelayNoTopic = "tbmore.delayno", TbmoreSettingTopic = "tbmore.setting";

        static readonly System.Reflection.FieldInfo TbHasSurprise = typeof(TurnBased.Controllers.CombatController).GetField("m_HasSurpriseRound", TurnsFlags);
        static readonly System.Reflection.FieldInfo TbInfoSurprising = TbInfoType != null ? TbInfoType.GetField("Surprising", TurnsFlags) : null;
        static readonly System.Reflection.FieldInfo TbInfoSurprised = TbInfoType != null ? TbInfoType.GetField("Surprised", TurnsFlags) : null;
        static readonly System.Reflection.FieldInfo TbInfoActingSurprise = TbInfoType != null ? TbInfoType.GetField("ActingInSurpriseRound", TurnsFlags) : null;

        int _tbmoreDelaysAsked, _tbmoreDelaysDone, _tbmoreDelaysCopied, _tbmoreDelaysRefused;
        int _tbmoreAskedSeq = -1;
        float _tbmoreAskedAt = -100f;
        bool _tbmoreHostSurprise;          // client: the host's game has a surprise round (from the last turns.init)
        public int TbmoreBrainSkipped;

        // ---- delay

        /// <summary>Client, from TurnsAllowDelay: ask the host to delay this player's own character. Always false (the
        /// delay happens here when the host's "tbmore.delayed" comes back).</summary>
        bool TbmoreClientDelay(TurnBased.Controllers.TurnController turn, UnitEntityData target)
        {
            if (turn == null || turn.Unit == null || target == null) return false;
            if (!TurnsFollowing) { TurnsNote("tbm-delay-nofollow", "Co-op: delay refused: this copy is not following the host's turns right now", 3f); return false; }
            if (!ReferenceEquals(turn, _tbStartedTurn) || _tbStartedSeq != _tbHostSeq) { TurnsNote("tbm-delay-stale", "Co-op: delay refused: " + turn.Unit.CharacterName + "'s turn here is not the host's current turn " + _tbHostSeq, 3f); return false; }
            string unitId = HostId(turn.Unit);
            if (!TurnsOwnedHere(turn.Unit)) { TurnsNote("tbm-delay-owner", "Co-op: only " + Session.PlayerName(Session.OwnerOf(unitId)) + " can delay " + turn.Unit.CharacterName + "'s turn", 3f); return false; }
            float now = Time.realtimeSinceStartup;
            if (_tbmoreAskedSeq == _tbStartedSeq && now - _tbmoreAskedAt < 5f) { TurnsNote("tbm-delay-again", "Co-op: already asked the host to delay " + turn.Unit.CharacterName + "'s turn; waiting for its answer", 3f); return false; }
            _tbmoreAskedSeq = _tbStartedSeq; _tbmoreAskedAt = now; _tbmoreDelaysAsked++;
            Session.SendGame(TbmoreDelayTopic, new Dictionary<string, string> { { "seq", _tbStartedSeq.ToString(CultureInfo.InvariantCulture) }, { "unit", unitId }, { "target", HostId(target) } });
            Log("Co-op: asked the host to delay " + turn.Unit.CharacterName + "'s turn " + _tbStartedSeq + " until after " + target.CharacterName);
            return false;
        }

        void TbmoreRefuseDelay(int fromPlayer, string reason)
        {
            _tbmoreDelaysRefused++;
            TurnsNote("tbm-delay-refused-" + fromPlayer, "Co-op: refused " + Session.PlayerName(fromPlayer) + "'s delay: " + reason, 3f);
            Session.SendGameTo(fromPlayer, TbmoreDelayNoTopic, new Dictionary<string, string> { { "reason", reason } });
        }

        /// <summary>Host: a client asks to delay its own character's turn.</summary>
        void TbmoreOnDelayAsk(Dictionary<string, string> v, int fromPlayer)
        {
            int seq;
            int.TryParse(Value(v, "seq"), NumberStyles.Integer, CultureInfo.InvariantCulture, out seq);
            string unitId = Value(v, "unit");
            var cc = InTurnBasedCombat() ? TbController : null;
            var turn = cc != null ? cc.CurrentTurn : null;
            if (turn == null || turn.Unit == null) { TbmoreRefuseDelay(fromPlayer, "no turn is running on the host"); return; }
            if (!ReferenceEquals(turn, _tbHostTurn) || seq != _tbSeq || HostId(turn.Unit) != unitId) { TbmoreRefuseDelay(fromPlayer, "the host is on turn " + _tbSeq + " (" + turn.Unit.CharacterName + "), not turn " + seq); return; }
            if (Session.OwnerOf(unitId) != fromPlayer) { TbmoreRefuseDelay(fromPlayer, turn.Unit.CharacterName + " belongs to " + Session.PlayerName(Session.OwnerOf(unitId))); return; }
            UnitEntityData target = FindUnit(Value(v, "target"));
            if (target == null || ReferenceEquals(target, turn.Unit) || !TbmoreInFight(cc, target)) { TbmoreRefuseDelay(fromPlayer, "the unit to wait for is not in the host's fight"); return; }
            if (turn.Status != TurnBased.Controllers.TurnController.TurnStatus.Acting || !turn.CanDelay()) { TbmoreRefuseDelay(fromPlayer, turn.Unit.CharacterName + " cannot delay now on the host (" + turn.Status + (turn.IsActed() ? ", has acted" : "") + ")"); return; }
            ApplyingRemote = true;
            try { turn.DelayInitiaive(target); }
            finally { ApplyingRemote = false; }
            Log("Co-op: " + Session.PlayerName(fromPlayer) + " delayed " + turn.Unit.CharacterName + "'s turn " + seq + " until after " + target.CharacterName + "; delayed here too");
        }

        static bool TbmoreInFight(TurnBased.Controllers.CombatController cc, UnitEntityData unit)
        {
            var units = TbUnits != null ? TbUnits.GetValue(cc) as System.Collections.IList : null;
            if (units == null || TbInfoUnit == null) return false;
            foreach (object info in units) if (ReferenceEquals(TbInfoUnit.GetValue(info), unit)) return true;
            return false;
        }

        /// <summary>Postfix, CombatController.HandleDelayTurn (the game has carried out a delay). Host: tell clients.</summary>
        public void TbmoreAfterDelay(TurnBased.Controllers.CombatController cc, UnitEntityData unit, UnitEntityData targetUnit)
        {
            if (Session == null || Session.Mode != SessionMode.Host || unit == null || targetUnit == null || !ReferenceEquals(cc, TbController)) return;
            int seq = _tbHostTurn != null && ReferenceEquals(_tbHostTurn.Unit, unit) ? _tbSeq : -1;
            _tbmoreDelaysDone++;
            Session.SendGame(TbmoreDelayedTopic, new Dictionary<string, string> { { "seq", seq.ToString(CultureInfo.InvariantCulture) }, { "unit", HostId(unit) }, { "target", HostId(targetUnit) } });
            _tbInitAt = 0f;   // the new order goes out on the next tick
            Log("Co-op: " + unit.CharacterName + " delayed turn " + seq + " until after " + targetUnit.CharacterName + " (sent to players)");
        }

        /// <summary>Client: the host's game delayed a turn; delay it here too when this copy is in that same turn.</summary>
        void TbmoreOnDelayed(Dictionary<string, string> v)
        {
            int seq;
            int.TryParse(Value(v, "seq"), NumberStyles.Integer, CultureInfo.InvariantCulture, out seq);
            string unitId = Value(v, "unit");
            UnitEntityData target = FindUnit(Value(v, "target"));
            if (!TurnsFollowing) return;
            var turn = TbController.CurrentTurn;
            string name = turn != null && turn.Unit != null ? turn.Unit.CharacterName : "nobody";
            if (turn == null || turn.Unit == null || !ReferenceEquals(turn, _tbStartedTurn) || _tbStartedSeq != seq || HostId(turn.Unit) != unitId ||
                (int)turn.Status >= (int)TurnBased.Controllers.TurnController.TurnStatus.Delayed || target == null)
            {
                TurnsNote("tbm-delayed-skip", "Co-op: the host delayed turn " + seq + "; here " + name + "'s turn " + _tbStartedSeq + " is running" + (target == null ? " and the unit to wait for is unknown" : "") + ", so only the host's order is copied", 3f);
                return;
            }
            ApplyingRemote = true;
            try { turn.DelayInitiaive(target); }
            finally { ApplyingRemote = false; }
            _tbmoreDelaysCopied++;
            TurnsCorrections++;
            Log("Co-op: " + name + "'s turn " + seq + " delayed here until after " + target.CharacterName + ", as on the host");
        }

        // ---- surprise round (rides on turns.init: entry "id|init|random|override|sequence|flags")

        /// <summary>Host: "|flags" for one TBUnitInfo: g = the fight has a surprise round, s = Surprising, d = Surprised,
        /// a = ActingInSurpriseRound; "-" for none.</summary>
        string TbmoreSurpriseField(object info)
        {
            var sb = new System.Text.StringBuilder("|");
            try
            {
                if (TbHasSurprise != null && (bool)TbHasSurprise.GetValue(TbController)) sb.Append('g');
                if (TbInfoSurprising != null && (bool)TbInfoSurprising.GetValue(info)) sb.Append('s');
                if (TbInfoSurprised != null && (bool)TbInfoSurprised.GetValue(info)) sb.Append('d');
                if (TbInfoActingSurprise != null && (bool)TbInfoActingSurprise.GetValue(info)) sb.Append('a');
            }
            catch (Exception) { }
            if (sb.Length == 1) sb.Append('-');
            return sb.ToString();
        }

        /// <summary>Client: give one TBUnitInfo the host's surprise flags (and the fight its surprise round). True when anything changed.</summary>
        bool TbmoreApplySurprise(object info, string[] p)
        {
            if (p.Length < 6 || info == null) return false;   // a host without the flags: leave this copy's own
            string f = p[5];
            bool diff = false;
            bool round = f.IndexOf('g') >= 0;
            _tbmoreHostSurprise = round;
            if (TbHasSurprise != null && (bool)TbHasSurprise.GetValue(TbController) != round) { TbHasSurprise.SetValue(TbController, round); diff = true; TurnsNote("tbm-surprise", "Co-op: the host's fight " + (round ? "has" : "has no") + " surprise round; copied", 5f); }
            diff |= TbmoreSetFlag(TbInfoSurprising, info, f.IndexOf('s') >= 0);
            diff |= TbmoreSetFlag(TbInfoSurprised, info, f.IndexOf('d') >= 0);
            diff |= TbmoreSetFlag(TbInfoActingSurprise, info, f.IndexOf('a') >= 0);
            return diff;
        }

        static bool TbmoreSetFlag(System.Reflection.FieldInfo field, object info, bool want)
        {
            if (field == null || (bool)field.GetValue(info) == want) return false;
            field.SetValue(info, want);
            return true;
        }

        /// <summary>Client, from TurnsMatchRound: the host is in its surprise round (round 0), which this copy may match.</summary>
        bool TbmoreHostInSurpriseRound { get { return _tbHostRound == 0 && _tbmoreHostSurprise; } }

        // ---- "Auto end turn" setting

        bool? _tbmoreMineSent, _tbmoreHostAuto;
        bool _tbmoreWasWelcomed;
        readonly Dictionary<int, bool> _tbmoreClientAuto = new Dictionary<int, bool>();

        static bool? AutoEndTurnSetting()
        {
            try { return Kingmaker.UI.SettingsUI.SettingsRoot.Instance.AutoEndTurn.CurrentValue; }
            catch (Exception) { return null; }
        }

        void TbmoreSendSetting(bool on)
        {
            _tbmoreMineSent = on;
            Session.SendGame(TbmoreSettingTopic, new Dictionary<string, string> { { "autoend", on ? "1" : "0" } });
        }

        void TbmoreWarn(string who, bool? hostOn, bool? theirOn)
        {
            string tag = "Auto end turn: the host has it ";
            List<string> warnings = Session.Warnings;
            if (warnings == null) return;
            warnings.RemoveAll(x => x != null && x.StartsWith(tag) && x.Contains(", " + who + " has it "));
            if (hostOn == null || theirOn == null || hostOn == theirOn) return;
            string text = tag + TurnsYesNo(hostOn == true) + ", " + who + " has it " + TurnsYesNo(theirOn == true) +
                ". In turn-based combat the host's game ends every character's turn by the host's option, so a turn may end earlier or later than its player expects. Use the same \"Auto end turn\" option (Options, turn-based mode).";
            if (warnings.Count < 20) warnings.Add(text);
            TurnsNote("tbm-autoend-" + who, "Co-op: WARNING " + text, 30f);
        }

        void TbmoreSettingTick()
        {
            bool? mine = AutoEndTurnSetting();
            if (mine == null) { TurnsNote("tbm-autoend-unreadable", "Co-op: could not read this game's auto-end-turn option; it will not be compared", 300f); return; }
            if (Session.Mode == SessionMode.Client)
            {
                bool welcomed = Session.Welcomed;
                if (welcomed && (!_tbmoreWasWelcomed || _tbmoreMineSent != mine)) { TbmoreSendSetting(mine.Value); if (_tbmoreHostAuto != null) TbmoreWarn("this player", _tbmoreHostAuto, mine); }
                _tbmoreWasWelcomed = welcomed;
                if (!welcomed) { _tbmoreMineSent = null; _tbmoreHostAuto = null; }
            }
            else if (Session.Mode == SessionMode.Host)
            {
                _tbmoreWasWelcomed = false;
                if (_tbmoreMineSent != mine)
                {
                    bool first = _tbmoreMineSent == null;
                    TbmoreSendSetting(mine.Value);
                    if (!first) foreach (var kv in _tbmoreClientAuto) TbmoreWarn(Session.PlayerName(kv.Key), mine, kv.Value);
                }
            }
            else { _tbmoreMineSent = null; _tbmoreWasWelcomed = false; _tbmoreHostAuto = null; _tbmoreClientAuto.Clear(); }
        }

        // ---- AI brain on a held turn

        /// <summary>Prefix, AiBrainController.TickBrain(unit). Client following the host: no AI planning for the unit whose
        /// turn this copy holds open for the host when that unit is not this player's (its orders are cancelled here anyway).</summary>
        public bool TbmoreAllowBrain(UnitEntityData unit)
        {
            if (!_tbWasFollowing || unit == null) return true;   // _tbWasFollowing: TurnsFollowing as of this frame's tick (cheap)
            var turn = _tbStartedTurn;
            if (turn == null || !ReferenceEquals(turn.Unit, unit) || Session == null || Session.Mode != SessionMode.Client) return true;
            var cc = TbController;
            if (cc == null || !ReferenceEquals(cc.CurrentTurn, turn) || TurnsOwnedHere(unit)) return true;
            TbmoreBrainSkipped++;
            if (TurnsNoteDue("tbm-brain", 30f))   // per held brain tick: the text is built only when the note is written
                TurnsNote("tbm-brain", "Co-op: " + unit.CharacterName + "'s turn is held open here for the host; its AI is not run here (" + TbmoreBrainSkipped + " brain ticks skipped so far)", 30f);
            return false;
        }

        // ---- tick, messages, bot

        /// <summary>Called from TurnsTick every frame.</summary>
        void TbmoreTick()
        {
            TbmoreSettingTick();
            if (!_tbWasFollowing) _tbmoreHostSurprise = false;
        }

        /// <summary>Game messages of this part; true when the topic was one of them.</summary>
        bool OnTbmoreMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (!topic.StartsWith("tbmore.")) return false;
            if (topic == TbmoreDelayTopic) { if (Session.Mode == SessionMode.Host) TbmoreOnDelayAsk(v, fromPlayer); return true; }
            if (topic == TbmoreDelayedTopic) { if (Session.Mode == SessionMode.Client) TbmoreOnDelayed(v); return true; }
            if (topic == TbmoreDelayNoTopic)
            {
                if (Session.Mode == SessionMode.Client) { _tbmoreAskedSeq = -1; _tbmoreDelaysRefused++; Log("Co-op: the host refused the delay: " + Value(v, "reason")); }
                return true;
            }
            if (topic == TbmoreSettingTopic)
            {
                bool theirs = Value(v, "autoend") == "1";
                bool? mine = AutoEndTurnSetting();
                if (Session.Mode == SessionMode.Host)
                {
                    _tbmoreClientAuto[fromPlayer] = theirs;
                    TbmoreWarn(Session.PlayerName(fromPlayer), mine, theirs);
                    if (mine != null) TbmoreSendSetting(mine.Value);   // the newcomer hears the host's
                }
                else if (Session.Mode == SessionMode.Client)
                {
                    _tbmoreHostAuto = theirs;
                    TbmoreWarn("this player", theirs, mine);
                }
                return true;
            }
            return true;
        }

        /// <summary>Bot actions: tbm-state (surprise flags, delays, auto-end option, skipped AI ticks);
        /// tbm-delay &lt;name&gt; (the current turn waits until after the unit whose name contains &lt;name&gt;, as the tracker's delay would).</summary>
        string BotTbmore(string[] w, Session session)
        {
            if (w[0] == "tbm-state")
            {
                var cc = TbController;
                bool? auto = AutoEndTurnSetting();
                var sb = new System.Text.StringBuilder("ok: auto end turn " + (auto == null ? "unknown" : TurnsYesNo(auto.Value)));
                if (session.Mode == SessionMode.Client) sb.Append(" (host " + (_tbmoreHostAuto == null ? "unknown" : TurnsYesNo(_tbmoreHostAuto.Value)) + ")");
                sb.Append(", delays asked " + _tbmoreDelaysAsked + ", done " + _tbmoreDelaysDone + ", copied " + _tbmoreDelaysCopied + ", refused " + _tbmoreDelaysRefused + ", brain ticks skipped " + TbmoreBrainSkipped);
                if (InTurnBasedCombat() && cc != null)
                {
                    bool round = TbHasSurprise != null && (bool)TbHasSurprise.GetValue(cc);
                    sb.Append(", round " + cc.RoundNumber + ", surprise round " + (round ? "yes" : "no"));
                    var units = TbUnits != null ? TbUnits.GetValue(cc) as System.Collections.IList : null;
                    var flagged = new List<string>();
                    if (units != null && TbInfoUnit != null)
                        foreach (object info in units)
                        {
                            var u = TbInfoUnit.GetValue(info) as UnitEntityData;
                            string f = TbmoreSurpriseField(info).Substring(1).Replace("g", "");
                            if (u != null && f != "-" && f != "") flagged.Add(u.CharacterName + ":" + f);
                        }
                    sb.Append(", surprise flags " + (flagged.Count == 0 ? "none" : string.Join(",", flagged.ToArray())));
                }
                return sb.ToString();
            }
            if (w[0] == "tbm-delay")
            {
                if (w.Length < 2) return "fail: tbm-delay <part of a unit's name>";
                var cc = TbController;
                if (!InTurnBasedCombat() || cc == null || cc.CurrentTurn == null || cc.CurrentTurn.Unit == null) return "fail: no turn is running";
                var turn = cc.CurrentTurn;
                string want = string.Join(" ", w.Skip(1).ToArray());
                UnitEntityData target = cc.SortedUnits.FirstOrDefault(u => u != null && !ReferenceEquals(u, turn.Unit) && u.CharacterName != null && u.CharacterName.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0);
                if (target == null) return "fail: nobody in the turn order is called '" + want + "'";
                if (!turn.CanDelay()) return "fail: " + turn.Unit.CharacterName + " cannot delay now (" + turn.Status + ")";
                int asked = _tbmoreDelaysAsked;
                turn.DelayInitiaive(target);   // through the hooks, as the initiative tracker's delay
                if (session.Mode == SessionMode.Client) return _tbmoreDelaysAsked > asked ? "ok: asked the host to delay " + turn.Unit.CharacterName + " until after " + target.CharacterName : "fail: the delay was refused here (see the log)";
                return turn.Status == TurnBased.Controllers.TurnController.TurnStatus.Delayed || !ReferenceEquals(cc.CurrentTurn, turn) ? "ok: " + turn.Unit.CharacterName + " delayed until after " + target.CharacterName : "fail: the delay was refused (see the log)";
            }
            return null;
        }
#endif
        #endregion
    }
}

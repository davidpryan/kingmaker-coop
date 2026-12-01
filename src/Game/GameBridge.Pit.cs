using System.Collections.Generic;
using System.Text;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
#if !COOP_STUBS
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Utility;
#endif
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "pit" part (issue #262, switch "pithost", opt-in, both copies). The game's
    // UnitInPitController (2.1.7b) runs a pit's creatures on every copy and rolls two things there: the Reflex save in
    // ReadyToEvade (static ReflexCheck(UnitPartInPit unitInPit)) and, once a round in OnFloor, the climb
    // (static TryClimbOut(UnitPartInPit unitInPit) -> UnitHelper.TryBreakFree). Here the host's rolls decide:
    // - Host: a prefix on TickOnUnit notes the creature's state, the postfix compares it with the state after the tick
    //   and sends "pit.roll" when the controller made one of the two rolls (Pitwire.HostResult).
    // - Joined copy: the prefix holds a creature in ReadyToEvade until the host's answer is there (at most
    //   Pitwire.WaitSeconds, then this copy rolls its own, logged); ReflexCheck answers with the host's result; TryClimbOut
    //   answers "no" unless the host's creature climbed out, and then the prefix makes this tick the round's end so the
    //   climb is taken at once. The rest of the state machine (falls, landing points, hiding, prone) stays the game's own.
    public partial class GameBridge
    {
        readonly PitResults _pitResults = new PitResults();
        int _pitSent, _pitOwnRolls;
        static readonly object[] PitBoxed = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 };

        static bool PitOn { get { return FeatureSwitches.On(FeatureSwitches.PitHost); } }

        bool PitJoined { get { return PitOn && Main.HostDecidesOutcomes; } }

#if !COOP_STUBS
        /// <summary>Prefix on UnitInPitController.TickOnUnit (via Hooks): false holds the creature this frame (joined copy only).</summary>
        public bool PitBeforeTick(UnitEntityData unit, out object before)
        {
            before = null;
            if (unit == null || !PitOn) return true;
            UnitPartInPit part = unit.Get<UnitPartInPit>();
            if (part == null) return true;
            int state = (int)part.State;
            Session session = Session;
            if (session != null && session.Mode == SessionMode.Host)
            {
                if (state >= 0 && state < PitBoxed.Length) before = PitBoxed[state];
                return true;
            }
            if (!Main.HostDecidesOutcomes) return true;
            string id = HostId(unit);
            double now = Time.realtimeSinceStartup;
            if (state == Pitwire.ReadyToEvade)
            {
                int timedOut = _pitResults.TimedOut;
                if (_pitResults.HoldEvade(id, now)) return false;
                if (_pitResults.TimedOut != timedOut) Log("Co-op: pit: no Reflex result from the host for " + unit.CharacterName + " within " + Pitwire.WaitSeconds + " s; this copy rolls its own");
                return true;
            }
            if (state == Pitwire.OnFloor && _pitResults.Has(id, Pitwire.Climb, now))
                part.CurrentRoundSeconds = (float)1.Rounds().Seconds.TotalSeconds;   // the round ends in this tick: TryClimbOut is asked now
            return true;
        }

        /// <summary>Postfix on UnitInPitController.TickOnUnit (via Hooks): the host sends the roll its controller just made.</summary>
        public void PitAfterTick(UnitEntityData unit, object before)
        {
            if (before == null || unit == null) return;
            Session session = Session;
            if (session == null || session.Mode != SessionMode.Host) return;
            try
            {
                UnitPartInPit part = unit.Get<UnitPartInPit>();
                int after = part != null ? (int)part.State : -1;
                string kind; bool ok;
                if (!Pitwire.HostResult((int)before, after, out kind, out ok)) return;
                session.SendGame("pit.roll", Pitwire.Encode(unit.UniqueId, kind, ok));
                if (_pitSent++ == 0) Log("Co-op: pit: the host's rolls are sent to the other players (first: " + unit.CharacterName + ", " + kind + " " + (ok ? "made" : "failed") + ")");
            }
            catch (System.Exception ex) { Once("pit-send", "Co-op: pit: a roll was not sent: " + ex.Message); }
        }

        /// <summary>
        /// Prefixes on ReflexCheck / TryClimbOut (via Hooks): the host's answer on a joined copy, or null to let this copy
        /// roll (switch off, the host's copy, or no Reflex result from the host in time).
        /// </summary>
        public bool? PitAnswer(UnitPartInPit part, string kind)
        {
            if (part == null || !PitJoined) return null;
            UnitEntityData unit = part.Owner != null ? part.Owner.Unit : null;
            if (unit == null) return null;
            bool? host = _pitResults.Take(HostId(unit), kind, Time.realtimeSinceStartup);
            if (kind == Pitwire.Climb) return host ?? false;   // never climbs out on its own dice
            if (host == null) _pitOwnRolls++;
            return host;
        }

        bool PitMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "pit.roll") return false;   // Pitwire.Topic
            if (Session == null || Session.Mode != SessionMode.Client) return true;
            string id, kind; bool ok;
            if (!Pitwire.Decode(v, out id, out kind, out ok)) { Once("pit-bad", "Co-op: pit: a roll from the host could not be read; ignored"); return true; }
            if (!PitOn) { Once("pit-off", "Co-op: pit: the host sends its pit rolls, but 'pithost' is off on this copy; each copy rolls its own"); return true; }
            _pitResults.Put(id, kind, ok, Time.realtimeSinceStartup);
            return true;
        }

        /// <summary>Test bot: "pit-state" (every creature in a pit on this copy, and the part's counters).</summary>
        string PitBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "pit-state") return null;
            if (!InGame) return "fail: not in a game";
            var sb = new StringBuilder();
            int n = 0;
            foreach (UnitEntityData unit in Game.Instance.State.Units)
            {
                UnitPartInPit part = unit != null ? unit.Get<UnitPartInPit>() : null;
                if (part == null) continue;
                if (n++ > 0) sb.Append("; ");
                sb.Append(unit.CharacterName).Append(" [").Append(HostId(unit)).Append("] ").Append(part.State).Append(part.IsInPit ? ", in pit" : "").Append(part.IsCaptured ? ", captured" : "");
            }
            return "ok: " + n + " in a pit" + (n > 0 ? ": " + sb : "") + "; switch " + (PitOn ? "on" : "off") + ", sent " + _pitSent + ", received " + _pitResults.Received
                + ", used " + _pitResults.Used + ", held past the wait " + _pitResults.TimedOut + ", own Reflex rolls " + _pitOwnRolls;
        }
#else
        public bool PitBeforeTick(UnitEntityData unit, out object before) { before = null; return true; }
        public void PitAfterTick(UnitEntityData unit, object before) { }
        bool PitMessage(string topic, Dictionary<string, string> v, int fromPlayer) { return topic == "pit.roll"; }
        string PitBotAction(string[] w, Session session) { return null; }
#endif
    }
}

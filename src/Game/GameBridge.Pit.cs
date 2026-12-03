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
    //   and sends the roll on the host decision channel (#433 step 5, domain "pit") when the controller made one of the
    //   two rolls (Pitwire.HostResult).
    // - Joined copy: the prefix holds a creature in ReadyToEvade until the host's result for that save is there (at most
    //   Pitwire.WaitSeconds, 30 s since #450, then this copy rolls its own, logged as a warning, and a result that comes
    //   later is compared and dropped); ReflexCheck answers with the host's result; TryClimbOut
    //   answers "no" unless the host's creature climbed out, and then the prefix makes this tick the round's end so the
    //   climb is taken at once. The rest of the state machine (falls, landing points, hiding, prone) stays the game's own.
    public partial class GameBridge
    {
        int _pitSent, _pitOwnRolls;
        /// <summary>Joined copy: the host's Reflex result taken for a creature this tick, for its ReflexCheck (host unit id -> "1"/"0").</summary>
        readonly Dictionary<string, string> _pitEvade = new Dictionary<string, string>();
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
            if (!Main.HostDecidesOutcomes || session == null || session.Mode != SessionMode.Client) return true;
            string id = HostId(unit);
            double now = Time.realtimeSinceStartup;
            if (state == Pitwire.ReadyToEvade)
            {
                if (_pitEvade.ContainsKey(id)) return true;   // taken already; its ReflexCheck has not run yet
                DecisionAnswer a = session.DecideStore.Ask(Decisions.Pit, Pitwire.Subject(id, Pitwire.Evade), true, Pitwire.WaitSeconds, now);
                if (a.Verdict == DecisionVerdict.Hold) return false;   // #450: held at the edge until the host's result comes
                if (a.Verdict == DecisionVerdict.Use) { if (_pitEvade.Count > 512) _pitEvade.Clear(); _pitEvade[id] = a.Value; return true; }
                _pitEvadeOcc[id] = a.Occ;
                before = PitBoxed[Pitwire.ReadyToEvade];   // so the postfix keeps this copy's own result for the comparison
                Log("Co-op: WARNING pit: no Reflex result from the host for " + unit.CharacterName + (a.Why == "host skipped" ? " (the host could not send it)" : " within " + Pitwire.WaitSeconds + " s") + "; this copy rolls its own (save " + a.Occ + " of this creature)");
                return true;
            }
            if (state == Pitwire.OnFloor && session.DecideStore.ReadyFor(Decisions.Pit, Pitwire.Subject(id, Pitwire.Climb)) > 0)
                part.CurrentRoundSeconds = (float)1.Rounds().Seconds.TotalSeconds;   // the round ends in this tick: TryClimbOut is asked now
            return true;
        }

        readonly Dictionary<string, long> _pitEvadeOcc = new Dictionary<string, long>();

        /// <summary>Postfix on UnitInPitController.TickOnUnit (via Hooks): the host sends the roll its controller just made.</summary>
        public void PitAfterTick(UnitEntityData unit, object before)
        {
            if (unit == null) return;
            Session session = Session;
            if (session != null && session.Mode == SessionMode.Client && _pitEvadeOcc.Count > 0)
            {
                try { UnitPartInPit p = unit.Get<UnitPartInPit>(); PitOwnResult(unit, p != null ? (int)p.State : -1); } catch (System.Exception) { }
                return;
            }
            if (before == null || session == null || session.Mode != SessionMode.Host) return;
            try
            {
                UnitPartInPit part = unit.Get<UnitPartInPit>();
                int after = part != null ? (int)part.State : -1;
                string kind; bool ok;
                if (!Pitwire.HostResult((int)before, after, out kind, out ok)) return;
                session.DecideHost.Decide(Decisions.Pit, Pitwire.Subject(unit.UniqueId, kind), ok ? "1" : "0", Time.realtimeSinceStartup);   // #433 step 5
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
            Session session = Session;
            if (session == null || session.Mode != SessionMode.Client) return null;
            string id = HostId(unit);
            if (kind == Pitwire.Climb)
            {
                // Climbs are sent only when the host's creature climbed out: one is used when it is there, else no climb.
                if (session.DecideStore.ReadyFor(Decisions.Pit, Pitwire.Subject(id, Pitwire.Climb)) == 0) return false;   // never climbs out on its own dice
                DecisionAnswer c = session.DecideStore.Ask(Decisions.Pit, Pitwire.Subject(id, Pitwire.Climb), false, 0, Time.realtimeSinceStartup);
                return c.Verdict == DecisionVerdict.Use && c.Value == "1";
            }
            string v;
            if (_pitEvade.TryGetValue(id, out v)) { _pitEvade.Remove(id); return v == "1"; }
            _pitOwnRolls++;
            return null;   // this copy rolls (the tick prefix said why); its value is kept by PitOwnResult for the comparison
        }

        /// <summary>Postfix on the joined copy's tick: a Reflex save it rolled itself is kept, so the host's late result is compared with it.</summary>
        void PitOwnResult(UnitEntityData unit, int after)
        {
            long occ;
            string id = HostId(unit);
            if (!_pitEvadeOcc.TryGetValue(id, out occ) || after == Pitwire.ReadyToEvade) return;
            _pitEvadeOcc.Remove(id);
            string kind; bool ok;
            if (Pitwire.HostResult(Pitwire.ReadyToEvade, after, out kind, out ok)) Session.DecideStore.Own(Decisions.Pit, Pitwire.Subject(id, Pitwire.Evade), occ, ok ? "1" : "0");
        }

        /// <summary>"pit.roll" was the topic before #433 step 5: a host of another build sends it; ignored.</summary>
        bool PitMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != Pitwire.Topic) return false;
            Once("pit-old", "Co-op: pit: the host sends its pit rolls the old way (\"pit.roll\", another build); ignored, each copy rolls its own");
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
            DecisionCounters c = session != null ? (session.Mode == SessionMode.Host ? session.DecideHost.Counters(Decisions.Pit) : session.DecideStore.Counters(Decisions.Pit)) : new DecisionCounters();
            return "ok: " + n + " in a pit" + (n > 0 ? ": " + sb : "") + "; switch " + (PitOn ? "on" : "off") + ", sent " + c.Sent + ", received " + c.Received
                + ", used " + c.Used + ", held past the wait " + c.TimedOut + ", own Reflex rolls " + _pitOwnRolls + ", came late (differs) " + c.LateDiffers + ", held frames " + c.Held;
        }
#else
        public bool PitBeforeTick(UnitEntityData unit, out object before) { before = null; return true; }
        public void PitAfterTick(UnitEntityData unit, object before) { }
        bool PitMessage(string topic, Dictionary<string, string> v, int fromPlayer) { return topic == Pitwire.Topic; }
        string PitBotAction(string[] w, Session session) { return null; }
#endif
    }
}

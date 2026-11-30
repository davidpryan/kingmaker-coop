using System.Collections.Generic;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Commands.Base;
#if !COOP_STUBS
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Parts;
#endif
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "confuse" part (issue #218 step 1). The game's UnitConfusionController (2.1.7b,
    // TickOnUnit) rolls a d100 each round for a unit with UnitCondition.Confusion (25) or AttackNearest (30), stores
    // its forced order in UnitPartConfusion.Cmd and then calls unit.Commands.Run(part.Cmd), which reaches OnLocalRun.
    // Only that very order is treated as host-decided (Confuse.HostDecides): the host runs and sends it, a joined copy
    // cancels its own. No hook, no new message.
    // Step 2 (switch "confusionhost", opt-in, both copies): the host's postfix on TickOnUnit sends each new round
    // (Confusewire, "confusion.round"); a joined copy's prefix skips the controller for a confused unit and sets the
    // round's state, control and start time from the host's message, so the copy rolls no d100 of its own and player 2
    // may give orders exactly in the host's "act normally" rounds.
    public partial class GameBridge
    {
        readonly ConfuseNotes _confuseNotes = new ConfuseNotes();
        readonly ConfuseRounds _confuseRounds = new ConfuseRounds();
        int _confuseApplied, _confuseRefused;
        /// <summary>Joined copy: controller ticks skipped (counted by the prefix).</summary>
        public static int ConfuseSkipped;

        static bool ConfuseHostOn { get { return FeatureSwitches.On(FeatureSwitches.ConfusionHost); } }

#if !COOP_STUBS
        /// <summary>The unit has either confusion condition; the order is the one in its UnitPartConfusion.Cmd.</summary>
        static void ConfuseRead(UnitEntityData unit, UnitCommand cmd, out bool confused, out bool isControllerOrder)
        {
            confused = false; isControllerOrder = false;
            if (unit == null || cmd == null || unit.Descriptor == null) return;
            UnitState state = unit.Descriptor.State;
            confused = state.HasCondition(UnitCondition.Confusion) || state.HasCondition(UnitCondition.AttackNearest);
            if (!confused) return;
            UnitPartConfusion part = unit.Get<UnitPartConfusion>();
            isControllerOrder = part != null && ReferenceEquals(part.Cmd, cmd);
        }
        static bool ConfuseHas(UnitEntityData unit)
        {
            if (unit == null || unit.Descriptor == null) return false;
            UnitState state = unit.Descriptor.State;
            return state.HasCondition(UnitCondition.Confusion) || state.HasCondition(UnitCondition.AttackNearest);
        }

        /// <summary>Prefix on UnitConfusionController.TickOnUnit (via Hooks): true when a joined copy skips the controller for this unit.</summary>
        public static bool ConfuseSkipTick(UnitEntityData unit)
        {
            try
            {
                if (!Confusewire.SkipTick(ConfuseHostOn, Main.HostDecidesOutcomes, ConfuseHas(unit))) return false;
                ConfuseSkipped++;
                return true;
            }
            catch (System.Exception) { return false; }
        }

        /// <summary>Postfix on UnitConfusionController.TickOnUnit (via Hooks): the host sends a new round.</summary>
        public void ConfuseAfterTick(UnitEntityData unit)
        {
            Session session = Session;
            if (session == null || session.Mode != SessionMode.Host || !ConfuseHostOn || unit == null) return;
            try
            {
                UnitPartConfusion part = unit.Get<UnitPartConfusion>();
                if (part == null) return;
                int state = (int)part.State;
                double at = part.RoundStartTime.TotalSeconds;
                if (!_confuseRounds.Due(unit.UniqueId, state, at, Time.realtimeSinceStartup)) return;
                session.SendGame("confusion.round", Confusewire.Encode(unit.UniqueId, state, at));
                if (_confuseRounds.Rounds == 1 && _confuseRounds.Resends == 0) Log("Co-op: confusion rounds are sent to the other players (first: " + unit.CharacterName + ", " + Confusewire.StateName(state) + ")");
            }
            catch (System.Exception ex) { Once("confuse-send", "Co-op: a confused unit's round was not sent: " + ex.Message); }
        }

        bool ConfuseMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "confusion.round") return false;   // Confusewire.Topic
            if (Session == null || Session.Mode != SessionMode.Client) return true;
            string hostId; int state; double at;
            if (!Confusewire.Decode(v, out hostId, out state, out at)) { Once("confuse-bad", "Co-op: a confusion round from the host could not be read; ignored"); return true; }
            UnitEntityData unit = InGame ? FindUnit(hostId) : null;
            string refuse = Confusewire.Refuse(ConfuseHostOn, Session.HostDecidesOutcomes, unit != null, ConfuseHas(unit));
            if (refuse != null) { _confuseRefused++; Once("confuse-refuse-" + refuse, "Co-op: a confusion round from the host was not applied (first time): " + refuse); return true; }
            UnitPartConfusion part = unit.Ensure<UnitPartConfusion>();
            double lastAt;
            bool newRound = !_confuseLastAt.TryGetValue(hostId, out lastAt) || lastAt != at;
            part.State = (ConfusionState)state;
            if (state == 0) part.ReleaseControl(); else part.RetainControl();   // both guarded by the part itself: repeats are safe
            // Only a new round restarts this copy's round clock (read again only if the switch goes off); a resend leaves it.
            if (newRound) part.RoundStartTime = Game.Instance.TimeController.GameTime;
            if (_confuseLastAt.Count > 256) _confuseLastAt.Clear();
            _confuseLastAt[hostId] = at;
            if (_confuseApplied++ == 0) Log("Co-op: confusion rounds come from the host (first: " + unit.CharacterName + ", " + Confusewire.StateName(state) + ")");
            return true;
        }
        readonly Dictionary<string, double> _confuseLastAt = new Dictionary<string, double>();
#else
        public static bool ConfuseSkipTick(UnitEntityData unit) { return false; }
        public void ConfuseAfterTick(UnitEntityData unit) { }
        bool ConfuseMessage(string topic, Dictionary<string, string> v, int fromPlayer) { return topic == "confusion.round"; }
        static void ConfuseRead(UnitEntityData unit, UnitCommand cmd, out bool confused, out bool isControllerOrder) { confused = false; isControllerOrder = false; }
#endif

        /// <summary>From OnLocalRun: true when this party member's order is passed to the session as host-decided.</summary>
        bool ConfuseHostDecides(UnitEntityData unit, UnitCommand cmd, bool isParty)
        {
            if (!isParty) return false;
            bool confused, isControllerOrder;
            try { ConfuseRead(unit, cmd, out confused, out isControllerOrder); }
            catch (System.Exception ex) { Once("confuse-read", "Co-op: could not read a confused character's state; their orders follow ownership: " + ex.Message); return false; }
            if (!Confuse.HostDecides(isParty, confused, isControllerOrder)) return false;
            string line = _confuseNotes.Offer(unit.UniqueId, unit.CharacterName, Time.realtimeSinceStartup);
            if (line != null) Log(line);
            return true;
        }
    }
}

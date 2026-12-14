using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Commands.Base;
#if !COOP_STUBS
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Parts;
using Kingmaker.Blueprints;
using Kingmaker.UnitLogic.Buffs.Blueprints;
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
        /// <summary>#428: controlHeld: the unit's PreventDirectControl is retained (a forced round), so no player can order it.</summary>
        static void ConfuseRead(UnitEntityData unit, UnitCommand cmd, out bool confused, out bool isControllerOrder, out bool controlHeld)
        {
            confused = false; isControllerOrder = false; controlHeld = false;
            if (unit == null || cmd == null || unit.Descriptor == null) return;
            UnitState state = unit.Descriptor.State;
            confused = state.HasCondition(UnitCondition.Confusion) || state.HasCondition(UnitCondition.AttackNearest);
            if (!confused) return;
            UnitPartConfusion part = unit.Get<UnitPartConfusion>();
            isControllerOrder = part != null && ReferenceEquals(part.Cmd, cmd);
            controlHeld = unit.PreventDirectControl != null && unit.PreventDirectControl.Count > 0;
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
            if (_confuseHostState.Count > 256) _confuseHostState.Clear();
            _confuseHostState[hostId] = state;   // #218 step 3: "confusion-state ... follows" compares with it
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
        readonly Dictionary<string, int> _confuseHostState = new Dictionary<string, int>();

        /// <summary>#218 step 3, test bot (host): buff &lt;member&gt; &lt;name part|guid&gt; [rounds], buff list &lt;name part&gt;.</summary>
        string ConfuseBotBuff(string[] w, Session session)
        {
            // BuffCollection.AddBuff(BlueprintBuff, UnitEntityData caster, TimeSpan? duration, AbilityParams = null)
            // (2.1.7b, public); the joined copies get the buff with the buff corrections.
            const string usage = "fail: buff <member> <name part|guid> [rounds]   or   buff list <name part>";
            if (w.Length < 3) return usage;
            if (w[1] == "list") return Confusebot.List(ResourcesLibrary.GetBlueprints<BlueprintBuff>().Where(b => b != null).Select(b => b.name), w[2], 12);
            if (session.Mode == SessionMode.Client) return "fail: only the host adds buffs (the joined copies get them with the buff corrections)";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            int rounds = Confusebot.Rounds(w.Length > 3 ? w[3] : null);
            if (rounds < 0 || w.Length > 4) return usage + " (rounds 1 to 100)";
            BlueprintBuff bp = w[2].Length == 32 ? ResourcesLibrary.TryGetBlueprint<BlueprintBuff>(w[2].ToLowerInvariant()) : null;
            if (bp == null)
            {
                List<BlueprintBuff> all = ResourcesLibrary.GetBlueprints<BlueprintBuff>().Where(b => b != null).ToList();
                string why;
                int i = Confusebot.Pick(all.Select(b => b.name).ToList(), w[2], out why);
                if (i < 0) return why;
                bp = all[i];
            }
            var buff = unit.Descriptor.Buffs.AddBuff(bp, (UnitEntityData)null, (TimeSpan?)TimeSpan.FromSeconds(rounds * Confusebot.RoundSeconds));
            if (buff == null) return "fail: the game did not add " + bp.name + " to " + unit.CharacterName + " (immune, or it does not stack)";
            Log("Co-op: test bot: buff " + bp.name + " on " + unit.CharacterName + " for " + rounds + " round(s)");
            return "ok: " + bp.name + " " + bp.AssetGuid + " on " + unit.CharacterName + " for " + rounds + " round(s); confused now " + (ConfuseHas(unit) ? "yes" : "no (a condition from the buff comes on the next tick)");
        }

        /// <summary>#218 step 3, test bot: confusion-state &lt;member&gt; [follows] (follows: a joined copy is in the host's newest round).</summary>
        string ConfuseBotState(string[] w, Session session)
        {
            if (w.Length < 2 || (w.Length > 2 && w[2] != "follows") || (w.Length > 3 && w[3] != "if-host") || w.Length > 4) return "fail: confusion-state <member> [follows [if-host]]";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            UnitPartConfusion part = unit.Get<UnitPartConfusion>();
            bool confused = ConfuseHas(unit);
            int state = part != null ? (int)part.State : -1;
            int prevent = unit.PreventDirectControl != null ? unit.PreventDirectControl.Count : 0;
            string cmd = part != null && part.Cmd != null ? part.Cmd.GetType().Name : null;
            bool joined = session.Mode == SessionMode.Client;
            int hostState;
            if (!_confuseHostState.TryGetValue(HostId(unit) ?? "", out hostState)) hostState = -1;
            string line = Confusebot.StateLine(unit.CharacterName, confused, state, prevent, cmd, joined ? (int?)hostState : null);
            if (w.Length < 3) return "ok: " + line;
            if (!joined) return "fail: 'follows' is for a joined copy; " + line;
            if (w.Length > 3) { string skip = Confusebot.FollowsIfHost(confused, hostState); if (skip != null) return skip + "; " + line; }
            string why = Confusebot.Follows(confused, state, prevent, hostState);
            return (why == null ? "ok: follows the host's round; " : "fail: " + why + "; ") + line;
        }
#else
        public static bool ConfuseSkipTick(UnitEntityData unit) { return false; }
        public void ConfuseAfterTick(UnitEntityData unit) { }
        bool ConfuseMessage(string topic, Dictionary<string, string> v, int fromPlayer) { return topic == "confusion.round"; }
        static void ConfuseRead(UnitEntityData unit, UnitCommand cmd, out bool confused, out bool isControllerOrder, out bool controlHeld) { confused = false; isControllerOrder = false; controlHeld = false; }
        string ConfuseBotBuff(string[] w, Session session) { return "fail: not in the stand-in build"; }
        string ConfuseBotState(string[] w, Session session) { return "fail: not in the stand-in build"; }
#endif

        readonly OrderLog _orderLog = new OrderLog();

        /// <summary>
        /// #218 step 3, test bot: "buff", "confusion-state" and "last-order &lt;member&gt; [expect &lt;text&gt;]" (the newest
        /// traced orders of a party member with their verdicts on this copy).
        /// </summary>
        string ConfuseBotAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            if (w[0] == "buff") return ConfuseBotBuff(w, session);
            if (w[0] == "confusion-state") return ConfuseBotState(w, session);
            if (w[0] != "last-order") return null;
            if (w.Length < 2 || (w.Length > 2 && (w[2] != "expect" || w.Length < 4))) return "fail: last-order <member> [expect <text>]";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            string answer = _orderLog.Answer(unit.UniqueId, unit.CharacterName, w.Length > 3 ? string.Join(" ", w.Skip(3).ToArray()) : null, Time.realtimeSinceStartup);
            // Full suite 2026-12-09 (party-ai-p2): whether this copy took the member's owner for away ("owneraway" needs it)
            // tells "the host never learned the player was in a window" from "the brain gave no order while they were".
            if (session != null && session.Mode != SessionMode.Offline)
            {
                int owner = session.OwnerOf(HostId(unit));
                answer += " [owner " + session.PlayerName(owner) + ": " + Orderorigin.AwayWord(owner == session.LocalId ? session.LocalActivity : session.PlayerActivity(owner)) + " as this copy knows]";
            }
            return answer;
        }


        /// <summary>From OnLocalRun: true when this party member's order is passed to the session as host-decided.</summary>
        bool ConfuseHostDecides(UnitEntityData unit, UnitCommand cmd, bool isParty)
        {
            if (!isParty) return false;
            bool confused, isControllerOrder, controlHeld;
            try { ConfuseRead(unit, cmd, out confused, out isControllerOrder, out controlHeld); }
            catch (System.Exception ex) { Once("confuse-read", "Co-op: could not read a confused character's state; their orders follow ownership: " + ex.Message); return false; }
            // #428: with "confusionhost" on, also the game's other orders (its AI's attacks) in a forced round.
            if (!Confuse.HostDecides(isParty, confused, isControllerOrder, controlHeld, ConfuseHostOn)) return false;
            string line = _confuseNotes.Offer(unit.UniqueId, unit.CharacterName, Time.realtimeSinceStartup);
            if (line != null) Log(line);
            return true;
        }
    }
}

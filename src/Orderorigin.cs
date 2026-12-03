using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Where an order for a unit came from (design docs/design/order-origin.md, issue #436). Decided once per order in
    /// GameBridge.OnLocalRun from facts read off the order and the unit; free of game types.
    /// </summary>
    public enum OrderOrigin
    {
        /// <summary>None of the facts matched: treated as today (by unit and order type).</summary>
        Unknown,
        /// <summary>An order being replayed from the network (ApplyingRemote).</summary>
        Remote,
        /// <summary>A host-decided order type (attack of opportunity, run away, self harm, do nothing), or an order a
        /// running order of the same unit queued (a charge's attack, a touch spell's touch).</summary>
        Reaction,
        /// <summary>A story script (ActionList) or a cutscene command made it.</summary>
        Script,
        /// <summary>The game's AI or a controller that took the unit over (brain, confusion, fear, charm).</summary>
        GameAi,
        /// <summary>A player's click at this copy.</summary>
        PlayerUi,
    }

    /// <summary>The facts OnLocalRun reads (cheap field reads). Which ones exist in which migration step is said on each.</summary>
    public struct OrderFacts
    {
        /// <summary>GameBridge.ApplyingRemote: the mod replays an order that came over the network.</summary>
        public bool Remote;
        /// <summary>The order's kind is host-decided (Protocol.IsHostDecided: AoO, RunAway, SelfHarm, DoNothing).</summary>
        public bool HostDecidedType;
        /// <summary>Step 2+: queued while the same unit's running order acts (AddToQueueFirst scope).</summary>
        public bool FollowUp;
        /// <summary>Step 2+: inside ActionList.Run (a story script).</summary>
        public bool InScript;
        /// <summary>UnitCommand.Cutscene: the order was made by a cutscene command.</summary>
        public bool Cutscene;
        /// <summary>UnitCommand.AiAction is set: AiBrainController.SelectAction made it.</summary>
        public bool AiAction;
        /// <summary>The order is the unit's UnitPartConfusion.Cmd (the confusion controller's forced order).</summary>
        public bool ConfusionOrder;
        /// <summary>Step 2+: inside UnitConfusionController / UnitFearController.TickOnUnit.</summary>
        public bool InAiScope;
        /// <summary>UnitEntityData.IsDirectlyControllable is false (faction, panicked, PreventDirectControl, summon).</summary>
        public bool NotDirectlyControllable;
        /// <summary>The unit has a confusion condition (Confusion or AttackNearest).</summary>
        public bool Confused;
        /// <summary>UnitState.IsPanicked (frightened, fleeing).</summary>
        public bool Panicked;
        /// <summary>UnitCommand.CreatedByPlayer: a click handler made it (not set by ability clicks).</summary>
        public bool CreatedByPlayer;
        /// <summary>Step 2+: inside a UI click handler that does not set CreatedByPlayer (action bar, ability click).</summary>
        public bool InClickScope;
        /// <summary>Last resort: the unit is selected and a key or mouse button went down or up this frame.</summary>
        public bool SelectedWithInput;
    }

    public static class Orderorigin
    {
        /// <summary>The first rule that matches wins (design section 3): remote, reaction, script, game AI, player, unknown.</summary>
        public static OrderOrigin Classify(OrderFacts f)
        {
#if COOP_MUT
            if (Mut.On("origin_player_first") && (f.CreatedByPlayer || f.InClickScope)) return OrderOrigin.PlayerUi;
#endif
            if (f.Remote) return OrderOrigin.Remote;
            if (f.HostDecidedType || f.FollowUp) return OrderOrigin.Reaction;
            if (f.InScript || f.Cutscene) return OrderOrigin.Script;
            if (f.AiAction || f.ConfusionOrder || f.InAiScope || f.NotDirectlyControllable) return OrderOrigin.GameAi;
            if (f.CreatedByPlayer || f.InClickScope || f.SelectedWithInput) return OrderOrigin.PlayerUi;
            return OrderOrigin.Unknown;
        }

        /// <summary>
        /// The rules took the character away (confusion, charm, domination, fear): the unit is not directly
        /// controllable, or confused, or panicked. Separates "party AI helping its owner" from "control lost".
        /// </summary>
        public static bool ControlLost(OrderFacts f)
        {
            return f.NotDirectlyControllable || f.Confused || f.Panicked;
        }

        /// <summary>
        /// The tag in the order log line, "Order for X - UnitAttack [ai, control lost]: ...": player, player guessed,
        /// ai, ai control lost, script, reaction, follow-up, remote, unknown.
        /// </summary>
        public static string Tag(OrderOrigin origin, OrderFacts f)
        {
            switch (origin)
            {
                case OrderOrigin.Remote: return "remote";
                case OrderOrigin.Reaction: return f.HostDecidedType ? "reaction" : "reaction, follow-up";
                case OrderOrigin.Script: return f.InScript ? "script" : "script, cutscene";
                case OrderOrigin.GameAi: return ControlLost(f) ? "ai, control lost" : "ai";
                case OrderOrigin.PlayerUi: return f.CreatedByPlayer || f.InClickScope ? "player" : "player, guessed";
                default: return "unknown";
            }
        }

        /// <summary>The order log line's type part: "UnitAttack [ai, control lost]" (or "UnitAttack" without a tag).</summary>
        public static string Typed(string type, string tag)
        {
            return string.IsNullOrEmpty(tag) ? type : type + " [" + tag + "]";
        }
    }

    /// <summary>
    /// Counts of classified orders on this copy, per tag and order type (party members only), for the bot's
    /// "order-origins [no-unknown]" and the five-minute stats. Bounded: at most <see cref="MaxKeys"/> keys.
    /// </summary>
    public sealed class OrderOriginCounts
    {
        public const int MaxKeys = 64;
        readonly Dictionary<string, int> _byTag = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, int> _unknownByType = new Dictionary<string, int>(StringComparer.Ordinal);

        public int Total { get; private set; }
        public int Unknown { get; private set; }

        public void Add(string tag, string type)
        {
            if (string.IsNullOrEmpty(tag)) return;
            Total++;
            Bump(_byTag, tag);
            if (tag == "unknown") { Unknown++; Bump(_unknownByType, type ?? "?"); }
        }

        static void Bump(Dictionary<string, int> d, string key)
        {
            int n;
            if (d.TryGetValue(key, out n)) d[key] = n + 1;
            else if (d.Count < MaxKeys) d[key] = 1;
        }

        public void Clear() { _byTag.Clear(); _unknownByType.Clear(); Total = 0; Unknown = 0; }

        /// <summary>"12 orders: ai 5, player 4, unknown 3 (UnitUseAbility 3)" (tags by count, then by name).</summary>
        public string Line()
        {
            if (Total == 0) return "0 orders classified";
            string tags = string.Join(", ", _byTag.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + " " + kv.Value).ToArray());
            string unknown = _unknownByType.Count == 0 ? "" : " (unknown: " + string.Join(", ", _unknownByType.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + " " + kv.Value).ToArray()) + ")";
            return Total + " orders: " + tags + unknown;
        }

        /// <summary>The bot's "order-origins [no-unknown]": with no-unknown, fail when any order was unknown.</summary>
        public string Answer(bool noUnknown)
        {
            if (!noUnknown) return "ok: " + Line();
            return (Unknown == 0 ? "ok: " : "fail: " + Unknown + " unknown, ") + Line();
        }
    }
}

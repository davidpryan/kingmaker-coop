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

    /// <summary>What OnLocalRun does with an order after its origin is known (design section 3).</summary>
    public enum OrderRoute
    {
        /// <summary>Today's rule: by unit (party or not) and order type, the owner for a party member.</summary>
        AsToday,
        /// <summary>The host runs and sends it, joined copies cancel their own, whoever owns the unit.</summary>
        HostDecides,
    }

    /// <summary>Which rows of the design's table are switched on (each migration step adds one).</summary>
    public struct RouteSwitches
    {
        /// <summary>Step 3 ("orderhost"): the game's orders for a party member whose control the rules took away.</summary>
        public bool HostControlLost;
        /// <summary>Step 4 ("orderhost"): orders a story script (ActionList) or a cutscene command gives a party member.</summary>
        public bool HostScripts;
    }

    public static class Orderorigin
    {
        /// <summary>
        /// Design section 3, the rows built so far. Only party members are routed: everything else is the host's
        /// already. Rows: step 3, GameAi with control lost -> host; step 4, Script -> host.
        /// </summary>
        public static OrderRoute Route(OrderOrigin origin, OrderFacts f, bool isParty, RouteSwitches s)
        {
            if (!isParty || origin == OrderOrigin.Remote) return OrderRoute.AsToday;
#if COOP_MUT
            if (Mut.On("route_ai_any")) { if (s.HostControlLost && origin == OrderOrigin.GameAi) return OrderRoute.HostDecides; }
#endif
            if (s.HostControlLost && origin == OrderOrigin.GameAi && ControlLost(f)) return OrderRoute.HostDecides;
            // Step 4: a story script's or a background cutscene's order is the host's, like an area change (#371) (#444).
            if (s.HostScripts && origin == OrderOrigin.Script) return OrderRoute.HostDecides;
            return OrderRoute.AsToday;
        }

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
    /// <summary>
    /// Step 2 (design #436): scope depth counters the hooks set around game code that makes orders, read by
    /// OnLocalRun. Prefixes only count up and postfixes count down (the mod loader's Harmony runs every prefix and
    /// postfix even when another prefix skipped the original); a frame start sets all to 0, so an exception that
    /// skipped a postfix cannot leave a scope open for longer than one frame. Unity's main thread only.
    /// </summary>
    public static class OrderScopes
    {
        public enum Kind { Script, Ai, Click }
        static int _script, _ai, _click;
        /// <summary>Scopes still open at a frame start (a postfix that did not run), counted for the stats.</summary>
        public static int Leaked { get; private set; }

        public static bool InScript { get { return _script > 0; } }
        public static bool InAi { get { return _ai > 0; } }
        public static bool InClick { get { return _click > 0; } }

        public static void Enter(Kind k)
        {
            switch (k) { case Kind.Script: _script++; break; case Kind.Ai: _ai++; break; default: _click++; break; }
        }

        public static void Exit(Kind k)
        {
#if COOP_MUT
            if (Mut.On("scope_exit_noop")) return;
#endif
            switch (k)
            {
                case Kind.Script: if (_script > 0) _script--; break;
                case Kind.Ai: if (_ai > 0) _ai--; break;
                default: if (_click > 0) _click--; break;
            }
        }

        /// <summary>At a frame start: nothing of the last frame is still running.</summary>
        public static void FrameStart()
        {
            if (_script + _ai + _click > 0) Leaked++;
            _script = 0; _ai = 0; _click = 0;
        }

        /// <summary>Tests only.</summary>
        public static void ResetForTests() { _script = 0; _ai = 0; _click = 0; Leaked = 0; }

        /// <summary>Adds the open scopes to the facts read off the order.</summary>
        public static OrderFacts With(OrderFacts f)
        {
            f.InScript = InScript;
            f.InAiScope = InAi;
            f.InClickScope = InClick;
            return f;
        }
    }
}

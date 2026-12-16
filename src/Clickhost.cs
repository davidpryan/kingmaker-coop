using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The click hooks (src/Game/GameBridge.Clickhost.cs) belong to the switch "clickhost" (see OwnerPart).</summary>
        static readonly OwnerPart ClickhostOwners = new OwnerPart(FeatureSwitches.ClickHost, "src/Clickhost.cs")
            .Patches("ClickhostClickPrefix", "ClickhostClickPostfix", "ClickhostTriggerPrefix", "ClickhostRestrictedPrefix", "ClickhostArrivalPrefix", "ClickhostArrivalPostfix")
            .Files("GameBridge.Clickhost.cs");
    }

    /// <summary>
    /// Thread "clickhost" (game-data scan row 3, docs/risks/game-data-scan.md; switch "clickhost"), free of game types.
    ///
    /// How the game uses a map object (2.1.7b, read from Assembly-CSharp's IL on 2026-12-07): every use passes through
    /// InteractionComponent.Interact(user), which runs the component's own OnInteract (a door opens, a lever turns, a
    /// dialog or bark starts, a buff is given, a loot window opens) and then raises IInteractionHandler.OnInteract on the
    /// EventBus, where the object's story triggers listen (GenericInteractionTrigger, DeviceInteractionTrigger,
    /// DoorInteractionViewTrigger: their action lists set flags, spawn, start fights and cutscenes). A player's click
    /// reaches it from ClickMapObjectHandler.TryInteract (private static) or from an overtip
    /// (InteractiveObjectOvertipController.OnClick, EntityOvertipVM.Interact). There an Approach object
    /// (InteractionType 1) becomes a UnitInteractWithObject order, which the mod relays, so the host runs it too; a
    /// Direct object (InteractionType 0) is used at once with Interact(user): no order, nothing relayed. Before this
    /// thread a joined copy sent such a use to the host only when it rolled (lock, trap, skill check, hidden cache); a
    /// Direct use that does not roll ran on player 2's copy alone, and its triggers never ran on the host's.
    ///
    /// The rule, for a joined copy, a player's click and a Direct component (rolling uses keep the older path in
    /// GameBridge.Local.cs, which already sends them):
    /// - this player's own character: not used here; the host is asked ("local.interact", mode "all") and its game runs
    ///   the whole Interact; door, lever and button states come back with "local.objects", flags, quests, items and
    ///   units with the usual corrections, a conversation the host starts reaches everyone the usual way;
    /// - a loot container (LootComponent, StandardChest): opened here, because the loot window is this player's; only
    ///   its story triggers are held back here and run on the host (mode "triggers", the host raises the same
    ///   IInteractionHandler call without opening a window there);
    /// - the camp fire (RestInteraction): unchanged, the camp part (RestInteractPrefix) already asks the host;
    /// - another player's character: not used here at all (one line); its player's click or the host's state counts.
    /// Walk-up objects (Approach, 2026-12-08; a game run found all 34 chests of Old Sycamore are Approach and the
    /// click rule above never engaged): the click becomes a UnitInteractWithObject order, relayed so the host's copy
    /// of the character walks there and its game runs the whole Interact on arrival (lock, key, loot, triggers). On a
    /// joined copy the same order arrives too (UnitInteractWithObject.OnAction calls Interact); there, see
    /// <see cref="DecideArrival"/>: a loot container of this player's character opens here with its story triggers held
    /// back and not sent (the host's arrival runs them, so they run once); any other use is left to the host's arrival.
    /// Not a click and not an order's arrival (proximity, a script's OpenLootContainer, the bot's direct Interact) is
    /// unchanged: those run on every copy that reaches them, as before.
    /// Unit interactions (ActionsOnClick, DialogOnClick, SpawnerInteraction* on units) are not map objects: they are
    /// reached only through UnitInteractWithUnit (a relayed order) or UnitsProximityController, so not here.
    /// </summary>
    public static class Clickhost
    {
        public const string Topic = "local.interact";
        /// <summary>The request field that says what the host runs: <see cref="ModeAll"/> (missing means this) or <see cref="ModeTriggers"/>.</summary>
        public const string ModeField = "mode";
        public const string ModeAll = "all", ModeTriggers = "triggers";
        /// <summary>With <see cref="ModeTriggers"/>: "1" when the joined copy's use was refused by a restriction (the game raised OnInteractionRestricted).</summary>
        public const string RestrictedField = "restricted";

        public enum Route
        {
            /// <summary>Used here as the game does (not a click, not Direct, the switch off, the host, ...).</summary>
            Local,
            /// <summary>Not used here; the host runs the whole use.</summary>
            Host,
            /// <summary>Used here (a loot window), but its story triggers are held back here and run on the host.</summary>
            HostTriggers,
            /// <summary>Not used here at all: another player's character.</summary>
            Refuse,
            /// <summary>Walk-up arrival: not used here; the host's copy of the relayed order runs the whole use.</summary>
            HostOrder,
            /// <summary>Walk-up arrival of a loot container: used here (the loot window), its story triggers held back and
            /// not sent, because the host's copy of the order runs them on its own arrival.</summary>
            HoldTriggers,
        }

        /// <summary>
        /// Where the use at the end of a walk-up order (UnitInteractWithObject arriving) goes on this copy. inOrder: inside
        /// UnitInteractWithObject.OnAction for this user this frame; approach: InteractionType.Approach (a Direct use is
        /// <see cref="Decide"/>'s); the rest as in <see cref="Decide"/>. Another player's character is left to the host
        /// silently (it is not this player's action, and its player's own copy holds the window).
        /// </summary>
        public static Route DecideArrival(bool featureOn, bool joined, bool applyingRemote, bool inOrder, bool approach, bool rolls, bool party, bool mine, string componentType)
        {
            if (!featureOn || !joined || applyingRemote || !inOrder || !approach || rolls || !party) return Route.Local;
            if (HasOwnPath(componentType)) return Route.Local;
            if (IsLoot(componentType) && mine) return Route.HoldTriggers;
            return Route.HostOrder;
        }

        /// <summary>Component types whose use shows a window to the player who clicked (the loot window).</summary>
        static readonly HashSet<string> LootKinds = new HashSet<string>(StringComparer.Ordinal) { "LootComponent", "StandardChest" };
        /// <summary>Component types another part already sends to the host (the camp fire: RestInteractPrefix).</summary>
        static readonly HashSet<string> OwnPathKinds = new HashSet<string>(StringComparer.Ordinal) { "RestInteraction" };

        public static bool IsLoot(string componentType) { return componentType != null && LootKinds.Contains(componentType); }

        /// <summary>
        /// Bot "keychest pick" (hollow rerun 2026-12-16, key-chest): true when an object's restrictions, in the order the game
        /// checks them, start with its key. [IL 2.1.7b] InteractionComponent.Start fills m_Restrictions from
        /// GetComponents&lt;InteractionRestriction&gt;() and CheckRestrictions unlocks at the first whose CheckRestriction(user) is
        /// true; KeyRestriction.CheckRestriction is Inventory.Contains(Key), no roll. So with the key in the party's bag such an
        /// object unlocks without rolling, even when a Disable Device lock follows the key (every key-locked chest of the scene
        /// tour also has one: TrollLair_Exterior's has the key first; BigOutdoorArea's and LizardfolksVillage's roll first).
        /// </summary>
        public static bool KeyChecksFirst(IList<string> restrictionTypes)
        {
            return restrictionTypes != null && restrictionTypes.Count > 0 && restrictionTypes[0] == "KeyRestriction";
        }
        public static bool HasOwnPath(string componentType) { return componentType != null && OwnPathKinds.Contains(componentType); }

        /// <summary>
        /// Where a use of a map object goes on this copy. featureOn: switch "clickhost"; joined: a welcomed joined copy
        /// that leaves rolls to the host; applyingRemote: the mod itself is running the host's change; fromClick: inside
        /// one of the click entries this frame; direct: InteractionType.Direct; rolls: the older path sends it already;
        /// party: the user is a controllable party member; mine: owned by this player; componentType: the
        /// component's class name (e.g. "StandardDevice").
        /// </summary>
        public static Route Decide(bool featureOn, bool joined, bool applyingRemote, bool fromClick, bool direct, bool rolls, bool party, bool mine, string componentType)
        {
            if (!featureOn || !joined || applyingRemote || !fromClick || !direct || rolls || !party) return Route.Local;
            if (HasOwnPath(componentType)) return Route.Local;
#if COOP_MUT
            if (Mut.On("clickhost_other_used_here")) { if (!mine) return Route.Local; }
#endif
            if (!mine) return Route.Refuse;
            return IsLoot(componentType) ? Route.HostTriggers : Route.Host;
        }

        /// <summary>The request's mode from its values: <see cref="ModeTriggers"/> only when it says so exactly; anything else is a whole use (older senders send none).</summary>
        public static string ModeOf(IDictionary<string, string> v)
        {
            string m;
            return v != null && v.TryGetValue(ModeField, out m) && m == ModeTriggers ? ModeTriggers : ModeAll;
        }

        /// <summary>The request's values: the component tag, the user's host id, the mode, and (mode triggers) whether the use was restricted here.</summary>
        public static Dictionary<string, string> Request(string tag, string hostUserId, Route route, bool restricted)
        {
            var v = new Dictionary<string, string> { { "tag", tag ?? "" }, { "user", hostUserId ?? "" } };
            if (route == Route.HostTriggers)
            {
                v[ModeField] = ModeTriggers;
                v[RestrictedField] = restricted ? "1" : "0";
            }
            else v[ModeField] = ModeAll;
            return v;
        }

        /// <summary>The request-wait key (one pending per component and mode).</summary>
        public static string Key(string tag, Route route) { return "local:" + (tag ?? "") + (route == Route.HostTriggers ? "#triggers" : ""); }

        /// <summary>
        /// Host, mode triggers: whether the host may raise the object's triggers for this request. A tag that names no
        /// loot component (a forged or confused request) is refused: a whole use is asked with mode "all".
        /// </summary>
        public static bool HostMayRunTriggers(string componentType) { return IsLoot(componentType); }

        /// <summary>
        /// Host, any "local.interact" request (a whole use or a loot container's triggers): why the user may not use
        /// the object on the host's game now, or null. A character that is dead or unconscious on the host cannot use
        /// anything there (the game never offers a click to such a unit); the joined copy only learns of the fall a
        /// moment later (two agreeing snapshots, or the visible hold), and a click in that window must not pull a
        /// lever, open a door or fire a chest's story triggers for a fallen character on the copy whose game counts.
        /// </summary>
        public static string HostRefusesUser(bool dead, bool conscious, string who)
        {
            if (dead) return (string.IsNullOrEmpty(who) ? "that character" : who) + " is dead in the host's game";
            if (!conscious) return (string.IsNullOrEmpty(who) ? "that character" : who) + " is unconscious in the host's game";
            return null;
        }

        // ---------------------------------------------------------------- walk-up fallback (review M9, 2026-12-08)

        /// <summary>Host to every joined copy: its copy of a relayed walk-up order arrived and used the object (tag, user).</summary>
        public const string ArrivedTopic = "clickhost.arrived";
        /// <summary>In a "local.interact" request: "1" when it is the walk-up fallback (the host skips it if its own arrival ran meanwhile).</summary>
        public const string FallbackField = "fallback";
        /// <summary>How long a joined copy waits for the host's arrival (grown with the round trip: LagAllowance(FallbackSeconds, 2, FallbackMaxSeconds)).</summary>
        public const double FallbackSeconds = 6, FallbackMaxSeconds = 15;
        /// <summary>The fallback request: a whole use (<see cref="Route.HostOrder"/>) or the loot container's triggers (<see cref="Route.HoldTriggers"/>).</summary>
        public static Dictionary<string, string> FallbackRequest(string tag, string hostUserId, Route route, bool restricted)
        {
            var v = Request(tag, hostUserId, route == Route.HoldTriggers ? Route.HostTriggers : Route.Host, restricted);
            v[FallbackField] = "1";
            return v;
        }

        /// <summary>
        /// Joined copy (review M9): a walk-up use left to the host's copy of the relayed order (<see cref="Route.HostOrder"/>,
        /// or a loot container's held triggers, <see cref="Route.HoldTriggers"/>). If that order is cut short on the host
        /// (a fight starts, the path is blocked, the unit falls), the use ran nowhere and nothing said so. Each watch ends
        /// when the host says its arrival used the object (<see cref="ArrivedTopic"/>), when the object's state here changes
        /// from what it was (a whole use: the host's "local.objects" came) or, after the wait, by sending the request the
        /// click path uses ("local.interact"), once.
        /// </summary>
        public sealed class ArrivalWatch
        {
            public sealed class Item
            {
                public string Tag, User, What; public Route Route; public double Since; public string State; public bool Restricted;
                /// <summary>The host's arrivals for this tag and user heard here when the fallback was due (Due sets it).</summary>
                public int Heard;
            }

            readonly Dictionary<string, Item> _items = new Dictionary<string, Item>(StringComparer.Ordinal);
            // Third review pass: uses are matched by count, not by a 30 s real-time window (a pause or a second use broke it).
            // _heard: the host's arrivals heard per tag|user (sent with a fallback, so the host can tell an arrival still on
            // the wire); _early: arrivals heard before this copy's own unit got there (the next watch for it is already done);
            // _asked: fallbacks sent whose host arrival may still come (that arrival then matches the fallback, not a new use).
            readonly Dictionary<string, int> _heard = new Dictionary<string, int>(StringComparer.Ordinal);
            readonly Dictionary<string, int> _early = new Dictionary<string, int>(StringComparer.Ordinal);
            readonly Dictionary<string, int> _asked = new Dictionary<string, int>(StringComparer.Ordinal);
            public int Count { get { return _items.Count; } }
            /// <summary>Watches ended by the host's arrival or state / by the fallback request.</summary>
            public int Arrivals, FellBack;
            public const int Max = 16;

            static string KeyOf(string tag, string user) { return (tag ?? "") + "|" + (user ?? ""); }

            /// <summary>A walk-up use was left to the host here. stateBefore: the object's state now (null: unknown). False: not watched.</summary>
            public bool Start(string tag, string user, string what, Route route, double now, string stateBefore, bool restricted = false)
            {
                if (string.IsNullOrEmpty(tag) || (route != Route.HostOrder && route != Route.HoldTriggers)) return false;
                if (Take(_early, KeyOf(tag, user))) { Arrivals++; return false; }   // the host's unit got there first: done
                if (_items.Count >= Max && !_items.ContainsKey(KeyOf(tag, user))) return false;
                _items[KeyOf(tag, user)] = new Item { Tag = tag, User = user, What = what, Route = route, Since = now, State = stateBefore, Restricted = restricted };
                return true;
            }

            /// <summary>The host's arrival message. True when it ended a watch.</summary>
            public bool Arrived(string tag, string user)
            {
                string key = KeyOf(tag, user);
                int n; _heard.TryGetValue(key, out n); _heard[key] = n + 1;
                if (!_items.Remove(key))
                {
                    if (!Take(_asked, key)) { _early.TryGetValue(key, out n); if (_early.Count < 64) _early[key] = n + 1; }
                    return false;
                }
                Arrivals++;
                return true;
            }

            /// <summary>The host's arrivals for this tag and user heard here so far.</summary>
            public int HeardOf(string tag, string user) { int n; return _heard.TryGetValue(KeyOf(tag, user), out n) ? n : 0; }

            /// <summary>Time the game did not run (paused): every wait stands still for it.</summary>
            public void Stand(double seconds) { if (seconds > 0) foreach (Item it in _items.Values) it.Since += seconds; }

            static bool Take(Dictionary<string, int> map, string key)
            {
                int n;
                if (!map.TryGetValue(key, out n) || n <= 0) return false;
                if (n == 1) map.Remove(key); else map[key] = n - 1;
                return true;
            }

            /// <summary>
            /// The watches whose wait is up (removed; send each one's <see cref="FallbackRequest"/>). stateOf: the object's
            /// state here now (null: not found); a whole use whose state changed ends as arrived.
            /// </summary>
            public List<Item> Due(double now, double wait, Func<string, string> stateOf)
            {
                var due = new List<Item>();
                foreach (var kv in new List<KeyValuePair<string, Item>>(_items))
                {
                    Item it = kv.Value;
                    if (it.Route == Route.HostOrder && it.State != null && stateOf != null)
                    {
                        string st = stateOf(it.Tag);
                        if (st != null && st != it.State) { _items.Remove(kv.Key); Arrivals++; continue; }
                    }
#if COOP_MUT
                    if (Mut.On("clickhost_no_fallback")) continue;
#endif
                    if (now - it.Since < wait) continue;
                    _items.Remove(kv.Key);
                    FellBack++;
                    it.Heard = HeardOf(it.Tag, it.User);
                    int a; _asked.TryGetValue(kv.Key, out a); _asked[kv.Key] = a + 1;
                    due.Add(it);
                }
                return due;
            }

            public void Clear() { _items.Clear(); _heard.Clear(); _early.Clear(); _asked.Clear(); }
        }

        /// <summary>In a fallback "local.interact": the host's arrivals for that tag and user the joined copy had heard.</summary>
        public const string HeardField = "heard";

        /// <summary>
        /// Host (third review pass): one use per walk-up, counted, not timed. A fallback is a second use when the host's own
        /// arrivals for that tag and user outnumber those the joined copy had heard when it asked (one is still on the
        /// wire); the host's own arrival is a second use when a fallback ran for it first and no arrival came since.
        /// </summary>
        /// <summary>
        /// Host (sync review O2): a joined player's relayed walk-up that the one-use rule (n-edge A4, Recentuse) did not
        /// run still counts as that order's arrival. Before, it was neither announced nor counted: the joined copy's
        /// watch saw no state change (a statue, an inspect point), fell back after a few seconds, and the host, past the
        /// two-second window, used the object a second time.
        /// </summary>
        public static bool RefusedArrivalCounts(bool switchOn, bool inRelayedOrder, int userOwner, int hostId)
        {
#if COOP_MUT
            if (Mut.On("clickhost_refused_arrival_silent")) return false;   // twin: a refused walk-up is not counted, its fallback uses the object again
#endif
            return switchOn && inRelayedOrder && userOwner >= 0 && userOwner != hostId;
        }

        public sealed class HostLedger
        {
            readonly Dictionary<string, int> _arrivals = new Dictionary<string, int>(StringComparer.Ordinal);
            readonly Dictionary<string, int> _covered = new Dictionary<string, int>(StringComparer.Ordinal);   // the last arrival (by number) a skipped fallback stood for
            readonly Dictionary<string, int> _fallbacks = new Dictionary<string, int>(StringComparer.Ordinal); // fallbacks run whose arrival has not come

            static string KeyOf(string tag, string user) { return (tag ?? "") + "|" + (user ?? ""); }
            static int Get(Dictionary<string, int> m, string k) { int n; return m.TryGetValue(k, out n) ? n : 0; }

            /// <summary>The host's copy of the walk-up order used the object (counted, and announced either way, so the
            /// joined copies' counts stay the host's). True: a fallback already used it (skip; it is that use's arrival).</summary>
            public bool Arrival(string tag, string user)
            {
                string k = KeyOf(tag, user);
                if (_arrivals.Count >= 256) { _arrivals.Clear(); _covered.Clear(); }
                int a = Get(_arrivals, k) + 1;
                _arrivals[k] = a;
                int f = Get(_fallbacks, k);
                if (f <= 0) return false;
                if (f == 1) _fallbacks.Remove(k); else _fallbacks[k] = f - 1;
                _covered[k] = a;   // this arrival is the fallback's use: no later fallback stands for it
                return true;
            }

            /// <summary>A fallback request; heard: the joined copy's count (<see cref="HeardField"/>). True: an arrival it had not heard already used it (skip).</summary>
            public bool Fallback(string tag, string user, int heard)
            {
                string k = KeyOf(tag, user);
                int upTo = Math.Max(heard, Get(_covered, k));   // arrivals the joined copy heard, or a skipped fallback already stood for
                if (Get(_arrivals, k) > upTo) { _covered[k] = upTo + 1; return true; }
                if (_fallbacks.Count >= 256) _fallbacks.Clear();
                _fallbacks[k] = Get(_fallbacks, k) + 1;
                return false;
            }

            public void Clear() { _arrivals.Clear(); _covered.Clear(); _fallbacks.Clear(); }
        }

        /// <summary>The joined player's log line for a use the host runs.</summary>
        public static string SayClient(Route route, string what, string who)
        {
            switch (route)
            {
                case Route.Host: return "Co-op: " + who + " uses '" + what + "': sent to the host, whose game runs it; its result follows here";
                case Route.HostTriggers: return "Co-op: " + who + " opens '" + what + "' here; its story triggers run on the host";
                case Route.HostOrder: return "Co-op: " + who + " reached '" + what + "': the host's game uses it (the order runs there too); its result follows here";
                case Route.HoldTriggers: return "Co-op: " + who + " opens '" + what + "' here; its story triggers run on the host's arrival";
                case Route.Refuse: return "Co-op: '" + what + "' was not used: " + who + " is another player's character (their click or the host's state counts)";
                default: return "";
            }
        }
    }
}

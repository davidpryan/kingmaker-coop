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

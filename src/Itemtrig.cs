namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The ItemTrigger hooks (src/Game/GameBridge.Itemtrig.cs) belong to the switch "itemtrig" (see OwnerPart).</summary>
        static readonly OwnerPart ItemtrigOwners = new OwnerPart(FeatureSwitches.ItemTrig, "src/Itemtrig.cs")
            .Patches("ItemtrigAddedPrefix", "ItemtrigRemovedPrefix");
    }

    /// <summary>
    /// Game data scan row 11 (switch "itemtrig"), free of game types. A level's ItemTrigger (69 in the game's blueprints)
    /// runs OnAddActions when the item it waits for enters the party's inventory and OnRemoveActions when it leaves
    /// (2.1.7b IL: IItemsCollectionHandler.HandleItemsAdded/Removed(collection, item, count); the actions run once per
    /// event when the item's blueprint is the trigger's and the collection is a controllable character's inventory).
    /// On a joined copy the mod's own inventory corrections (ApplyInventory) add and take items too, so the trigger
    /// fired there at another moment than on the host, and again on every correction that took an item away and gave
    /// it back. The host decides, as for health triggers (src/Healthtrig.cs, the "trigger" domain of the host decision
    /// channel, kinds itemadd / itemrem): the host names each firing; a joined copy with the switch on never fires its
    /// own ItemTriggers and runs the host's firing's list once, in the component's own context. Off: each copy fires
    /// its own (as before) and the host's firings are only logged once each.
    /// </summary>
    public static class Itemtrig
    {
        /// <summary>The game's own test: the trigger's item and an inventory of the party.</summary>
        public static bool Fires(bool sameBlueprint, bool partyInventory) { return sameBlueprint && partyInventory; }

        /// <summary>True when this copy must not run its own ItemTrigger (a joined copy whose host decides, switch on).</summary>
        public static bool SkipHere(bool joinedAndHostDecides, bool switchOn) { return joinedAndHostDecides && switchOn; }

        /// <summary>True when the host names a firing to the others (hosting with someone joined).</summary>
        public static bool SendFromHere(bool host, int players, bool fires) { return host && players >= 2 && fires; }

        /// <summary>The kind on the channel for an add or a remove.</summary>
        public static string Kind(bool added) { return added ? Healthtrig.ItemAdd : Healthtrig.ItemRemove; }

        /// <summary>The line logged once per trigger when a joined copy skips its own firing.</summary>
        public static string SkippedLine(string item, bool added, string fact)
        {
            return "Co-op: item trigger: " + (string.IsNullOrEmpty(item) ? "an item" : item) + (added ? " entered" : " left") + " the party's inventory here"
                + (string.IsNullOrEmpty(fact) ? "" : " (" + fact + ")") + "; its actions run when the host's do, not from this copy's own inventory changes";
        }
    }
}

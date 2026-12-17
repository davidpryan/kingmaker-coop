using System;

namespace KingmakerCoop
{
    /// <summary>
    /// Game-free answers of the test bot's "ui-*" words (src/Game/GameBridge.Botui.cs, issue #1114): the bot drives the
    /// game's own windows (inventory, level-up, spellbook, vendor) through the calls their buttons and drag handlers
    /// make, so what the mod's once-a-second corrections do to a window held open is tested. The game part reads the
    /// facts; the words of the answers, and what counts as ok, skip or fail, are here so the tests can pin them.
    /// </summary>
    public static class Uiwin
    {
        /// <summary>
        /// The answer of "ui-drag drop": a drag that began on a slot of the inventory window, held while the mod's
        /// corrections ran, and was dropped through the window's own controller (InventorySlotsController.HandleSlotDragEnd).
        /// kind: "equip" (a loose item to a worn slot) or "unequip" (a worn item to the stash). held: the item's name.
        /// slotAtDrop: what the slot the drag began on showed at the drop ("" for none). inParty: the item is still one
        /// of the party inventory's items. worn: the item sits in an equipment slot after the drop. refused: the game said
        /// no itself (it cannot be put on or taken off), which is no sync fault.
        /// </summary>
        public static string DropVerdict(string kind, string held, string slotAtDrop, bool inParty, bool worn, bool refused)
        {
            if (!inParty && !worn) return "fail: " + held + " is gone from the party inventory and from every slot after the drop: a correction or the drop ate it";
            bool slotMoved = !string.Equals(slotAtDrop ?? "", held ?? "", StringComparison.Ordinal);
            string note = slotMoved ? "; the slot the drag began on showed " + (string.IsNullOrEmpty(slotAtDrop) ? "nothing" : slotAtDrop) + " at the drop (the window redrew while held)" : "";
            bool wanted = kind == "equip" ? worn : !worn;
            if (wanted) return "ok: dropped " + held + " (" + kind + ")" + note;
            if (refused) return "skip: the game itself refused to " + kind + " " + held + " (" + (kind == "equip" ? "no slot takes it now" : "it cannot be taken off") + ")" + note;
            return "fail: dropped " + held + " but it is " + (worn ? "still worn" : "not worn") + " (wanted: " + (kind == "equip" ? "worn" : "in the stash") + ")" + note;
        }

        /// <summary>
        /// What "ui-drag drop" knew just before the release, so a drop the game did nothing with says why (PC run
        /// 2026-12-17: ui-inv-drag's unequip left the item worn with no reason). action: UIUtility.GetEndDragAction(from, to)
        /// [IL 2.1.7b]: 0 onto an empty slot, 1 onto a slot with an item (swap), 2 split (shift held), 3 split half (ctrl),
        /// 4 the same slot, 5 merge into a stack; -1 not read. InventorySlotsController.HandleSlotDragEnd handles 2-5 in
        /// its switch and 0-1 on its general path, which refuses with a bark when the worn slot cannot give the item up.
        /// </summary>
        public static string DropContext(int action, string fromKind, string toKind, bool fromStillShowsHeld, bool targetHasItem, bool canTakeOff, string mode)
        {
            string a;
            switch (action)
            {
                case 0: a = "onto an empty slot"; break;
                case 1: a = "onto a slot with an item (swap)"; break;
                case 2: a = "split"; break;
                case 3: a = "split half"; break;
                case 4: a = "onto the same slot (nothing to do)"; break;
                case 5: a = "merge"; break;
                default: a = "action not read"; break;
            }
            return "drop " + a + "; from " + (fromKind ?? "?") + " to " + (toKind ?? "?") + (targetHasItem ? " (target holds an item)" : "")
                + (fromStillShowsHeld ? "" : "; the start slot no longer shows the held item") + (canTakeOff ? "" : "; the worn slot will not give it up") + "; mode " + (mode ?? "?");
        }

        /// <summary>
        /// The slot a held drag began on must still show the item that was picked up, or the drop moves another one.
        /// "fail:" when it does not; used by "ui-drag state" before the drop.
        /// </summary>
        public static string HoldVerdict(string held, string slotNow, bool inParty, bool worn, string where)
        {
            if (!inParty && !worn) return "fail: " + held + " is no longer in the party inventory while held";
            if (!string.Equals(slotNow ?? "", held ?? "", StringComparison.Ordinal))
                return "fail: the slot the drag began on shows " + (string.IsNullOrEmpty(slotNow) ? "nothing" : slotNow) + ", not " + held + " (a redraw while the drag was held)";
            return "ok: holding " + held + ", still " + where;
        }

        /// <summary>The answer of "ui-level open": did the level-up window the game's portrait button asks for open?</summary>
        public static string LevelOpenVerdict(bool shown, bool forThisUnit, int refusedByCheckSince, string name)
        {
            if (shown && forThisUnit) return "ok: the level-up window is open for " + name;
            if (refusedByCheckSince > 0) return "skip: the co-op level-up check kept the window shut for " + name + " (a refusal line was shown)";
            if (shown) return "fail: a level-up window is open, but for another character than " + name;
            return "fail: the level-up window did not open for " + name;
        }

        /// <summary>"ui-level done": the window's confirm was pressed; ok when the level rose by one and the window closed.</summary>
        public static string LevelDoneVerdict(int before, int after, bool stillShown, string name)
        {
            if (after != before + 1) return "fail: " + name + " is level " + after + " after the window's confirm (was " + before + ")";
            if (stillShown) return "fail: " + name + " is level " + after + " but the level-up window is still open";
            return "ok: " + name + " is level " + after + " and the window closed";
        }
    }
}

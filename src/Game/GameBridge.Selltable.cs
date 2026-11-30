using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
#if !COOP_STUBS
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UnitLogic.Class.LevelUp;
#endif
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Kingmaker.View.MapObjects;
using KingmakerCoop.Net;
using UnityEngine;
using UnityModManagerNet;
#if !COOP_STUBS
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.Controllers.Rest;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;
#endif


namespace KingmakerCoop
{
    // Part of GameBridge: the "selltable" part (issue #39). VendorLogic.AddForSell moves an item from Player.Inventory
    // to the vendor window's sell table (ItemsForSell); it is still the party's until VendorLogic.Deal, and
    // EndTraiding puts it back. The party's belongings (GetInventory: the host's figures, a player's own count, the
    // state check) now count the table too, so a player's copy no longer adds a second copy while the original sits
    // on its table, and the host's table no longer takes the item away from everyone else's inventory.
    // ApplyInventory still adds to and removes from Player.Inventory only (loose items), never from the table.
    public partial class GameBridge
    {
        /// <summary>GetInventory: add the items on this copy's sell table, while the vendor window trades.</summary>
        void SelltableCountInto(Dictionary<string, int> items)
        {
            VendorLogic trade = Game.Instance.Vendor;
            if (trade == null || !trade.IsTrading || trade.ItemsForSell == null) return;
            int counted = 0;
            foreach (ItemEntity item in trade.ItemsForSell.Items)
            {
                if (item == null || item.Blueprint == null) continue;
                string guid = item.Blueprint.AssetGuid;
                int n;
                items.TryGetValue(guid, out n);
                items[guid] = n + item.Count;
                counted += item.Count;
            }
            if (counted > 0) Once("selltable-counted", "Co-op: items on the vendor window's sell table are counted as the party's until the deal (first time: " + counted + ")");
        }

        /// <summary>ApplyInventory (#111): how many copies of this item lie on this copy's sell table while the vendor window trades.</summary>
        int SelltableCount(string guid)
        {
            try
            {
                VendorLogic trade = Game.Instance.Vendor;
                if (trade == null || !trade.IsTrading || trade.ItemsForSell == null) return 0;
                int n = 0;
                foreach (ItemEntity item in trade.ItemsForSell.Items)
                    if (item != null && item.Blueprint != null && item.Blueprint.AssetGuid == guid) n += item.Count;
                return n;
            }
            catch (Exception ex) { Once("selltable-count", "Co-op: could not read the sell table: " + ex.Message); return 0; }
        }

#if !COOP_STUBS
        /// <summary>
        /// Bot: "sell-put" begins trading with the nearest vendor and puts one sellable item on the sell table, leaving the
        /// window's trade open (as a player does for a while); "sell-end deal|cancel" closes it with or without the deal.
        /// </summary>
        string SelltableBotAction(string[] w)
        {
            if (w[0] != "sell-put" && w[0] != "sell-end" && w[0] != "sell-expect-worn") return null;
            Game game = Game.Instance;
            VendorLogic trade = game.Vendor;
            if (w[0] == "sell-expect-worn")
            {
                // #111: some character still wears an item named like this, and how many copies lie where.
                if (w.Length < 2) return "fail: sell-expect-worn <part of an item's name>";
                int worn = 0, loose = 0, table = 0; string wearers = "";
                foreach (ItemEntity i in game.Player.Inventory.Items)
                {
                    if (i == null || i.Blueprint == null || i.Blueprint.name.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (i.HoldingSlot == null) { loose += i.Count; continue; }
                    worn += i.Count;
                    if (i.Wielder != null && i.Wielder.Unit != null) wearers += (wearers == "" ? "" : ", ") + i.Wielder.Unit.CharacterName;
                }
                if (trade != null && trade.IsTrading && trade.ItemsForSell != null)
                    foreach (ItemEntity i in trade.ItemsForSell.Items)
                        if (i != null && i.Blueprint != null && i.Blueprint.name.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0) table += i.Count;
                return (worn > 0 ? "ok: " : "fail: nobody wears an item named like '" + w[1] + "'; ") + "worn " + worn + (wearers == "" ? "" : " (" + wearers + ")") + ", loose " + loose + ", on the sell table " + table;
            }
            if (w[0] == "sell-end")
            {
                if (trade == null || !trade.IsTrading) return "fail: not trading";
                bool deal = w.Length > 1 && w[1] == "deal";
                string what = string.Join(", ", trade.ItemsForSell.Items.Where(i => i != null && i.Blueprint != null).Select(i => i.Count + " x " + i.Blueprint.name).ToArray());
                long before = game.Player.Money;
                try
                {
                    if (deal && !trade.IsDealPossible) return "fail: the game says the deal is not possible (" + what + ")";
                    if (deal) trade.Deal();
                }
                finally { trade.EndTraiding(); }
                return "ok: " + (deal ? "sold " : "took back ") + what + "; gold " + before + " -> " + game.Player.Money;
            }
            UnitEntityData me = game.Player.MainCharacter.Value;
            var partyNow = new HashSet<UnitEntityData>(game.Player.ControllableCharacters);
            UnitEntityData vendor = Nearest(me, u => !u.Descriptor.State.IsDead && !partyNow.Contains(u) && u.VendorInventory != null && u.VendorInventory.Any(), 300f)
                ?? Nearest(me, u => !u.Descriptor.State.IsDead && u.VendorInventory != null && u.VendorInventory.Any(), 300f);
            if (vendor == null) return "fail: no vendor with goods in this area";
            if (!trade.IsTrading) trade.BeginTrading(vendor);
            // "sell-put <part of a name>" (#111): that item, e.g. one a character also wears a copy of; without it the first sellable one.
            string wanted = w.Length > 1 ? w[1] : "";
            ItemEntity item = game.Player.Inventory.Items.FirstOrDefault(i => i != null && i.Blueprint != null && i.Wielder == null && !LooksLikeCoins(i) && trade.GetItemSellPrice(i) > 0
                && (wanted == "" || i.Blueprint.name.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0));
            if (item == null) { trade.EndTraiding(); return "fail: nothing to sell" + (wanted == "" ? "" : " named like '" + wanted + "'"); }
            string name = item.Blueprint.name;
            trade.AddForSell(item, 1);
            int left = game.Player.Inventory.Items.Where(i => i != null && i.Blueprint == item.Blueprint).Sum(i => i.Count);
            int counted; GetInventory().Items.TryGetValue(item.Blueprint.AssetGuid, out counted);
            return "ok: 1 x " + name + " on the sell table with " + vendor.CharacterName + " (in the inventory " + left + ", counted as the party's " + counted + ")";
        }
#else
        string SelltableBotAction(string[] w) { return null; }
#endif
    }
}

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

#if !COOP_STUBS
        /// <summary>
        /// Bot: "sell-put" begins trading with the nearest vendor and puts one sellable item on the sell table, leaving the
        /// window's trade open (as a player does for a while); "sell-end deal|cancel" closes it with or without the deal.
        /// </summary>
        string SelltableBotAction(string[] w)
        {
            if (w[0] != "sell-put" && w[0] != "sell-end") return null;
            Game game = Game.Instance;
            VendorLogic trade = game.Vendor;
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
            string noVendor;
            UnitEntityData vendor = BotFindVendor(me, false, out noVendor);
            if (vendor == null) return noVendor;
            if (!trade.IsTrading) trade.BeginTrading(vendor);
            ItemEntity item = game.Player.Inventory.Items.FirstOrDefault(i => i != null && i.Blueprint != null && i.Wielder == null && !LooksLikeCoins(i) && trade.GetItemSellPrice(i) > 0);
            if (item == null) { trade.EndTraiding(); return "skip: nothing to sell (no loose item with a sell price in the party inventory)"; }
            string name = item.Blueprint.name;
            trade.AddForSell(item, 1);
            int left = game.Player.Inventory.Items.Where(i => i != null && i.Blueprint == item.Blueprint).Sum(i => i.Count);
            int counted; GetInventory().Items.TryGetValue(item.Blueprint.AssetGuid, out counted);
            return "ok: 1 x " + name + " on the sell table with " + vendor.CharacterName + " (in the inventory " + left + ", counted as the party's " + counted + ")";
        }

        /// <summary>
        /// Bot: the vendor a deal can be made with, nearest first, within 300 m of <paramref name="me"/>; null with
        /// "skip: ..." in <paramref name="why"/> when the area has none.
        ///
        /// What the game does (2.1.7b, read from its code): a vendor's goods are put into its UnitPartVendor when the
        /// unit is created (blueprint components AddVendorItems and AddSharedVendor, OnEntityCreated) or by story
        /// actions (AddItemsToVendor, ItemAddVendorTable); VendorLogic.BeginTrading loads nothing, it only refuses a
        /// unit without the part. So a merchant can stand in the area with the part or the component and no goods yet
        /// (or none left): selling to it works all the same, which the old search ("a unit with goods") ruled out.
        /// Reading UnitEntityData.VendorInventory adds the part to any unit, so the search asks for the part first
        /// (the old one made every unit in the area a vendor with an empty table).
        /// A vendor here is: a living unit in the game that has goods, or (when goods are not needed) the vendor part
        /// from its blueprint's AddVendorItems / AddSharedVendor. People who are not in the party come first; a party
        /// member only counts with goods (the "stock" action).
        /// </summary>
        UnitEntityData BotFindVendor(UnitEntityData me, bool needGoods, out string why)
        {
            why = null;
            var party = new HashSet<UnitEntityData>(Game.Instance.Player.ControllableCharacters);
            Func<UnitEntityData, bool> goods = u => { var part = VendorPart(u); return part != null && part.Inventory != null && part.Inventory.Any(); };
            Func<UnitEntityData, bool> byBlueprint = u =>
            {
                try
                {
                    return u.Blueprint != null && (BlueprintExtenstions.GetComponent<Kingmaker.UnitLogic.FactLogic.AddVendorItems>(u.Blueprint) != null
                        || BlueprintExtenstions.GetComponent<Kingmaker.UnitLogic.FactLogic.AddSharedVendor>(u.Blueprint) != null);
                }
                catch (Exception) { return false; }
            };
            UnitEntityData vendor = Nearest(me, u => !u.Descriptor.State.IsDead && !party.Contains(u) && goods(u), 300f)
                ?? (needGoods ? null : Nearest(me, u => !u.Descriptor.State.IsDead && !party.Contains(u) && VendorPart(u) != null && byBlueprint(u), 300f))
                ?? Nearest(me, u => !u.Descriptor.State.IsDead && goods(u), 300f);
            if (vendor != null) return vendor;
            // Say what was looked at, so the next run in the game shows why a merchant standing here was not taken.
            int inGame = 0, withPart = 0, byBp = 0, far = 0, hidden = 0;
            var names = new List<string>();
            foreach (UnitEntityData u in Game.Instance.State.Units)
            {
                if (u == null || u == me || party.Contains(u) || u.Descriptor.State.IsDead) continue;
                bool part = VendorPart(u) != null, bp = byBlueprint(u);
                if (!u.IsInGame) { if (part || bp) { hidden++; names.Add(u.CharacterName + " (not in the game)"); } continue; }
                inGame++;
                if (!part && !bp) continue;
                if (part) withPart++;
                if (bp) byBp++;
                bool tooFar = (u.Position - me.Position).magnitude > 300f;
                if (tooFar) far++;
                names.Add(u.CharacterName + " (" + (goods(u) ? "goods" : "no goods") + (part ? "" : ", no vendor part") + (tooFar ? ", over 300 m away" : "") + ")");
            }
            why = "skip: no vendor " + (needGoods ? "with goods " : "") + "in this area (" + inGame + " other living unit(s) in the game here; with a vendor part " + withPart
                + ", vendor by blueprint " + byBp + ", too far " + far + ", not in the game " + hidden + (names.Count > 0 ? ": " + string.Join(", ", names.Take(6).ToArray()) : "") + ")";
            return null;
        }
#else
        string SelltableBotAction(string[] w) { return null; }
#endif
    }
}

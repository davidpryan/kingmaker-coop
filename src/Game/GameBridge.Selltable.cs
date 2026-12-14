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
    public partial class GameBridge : ISellTableGame   // src/Tablehold.cs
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

        /// <summary>ISellTableGame (src/Tablehold.cs): every item on this copy's sell table while the vendor window trades.</summary>
        public int SellTableItems
        {
            get
            {
                try
                {
                    VendorLogic trade = Game.Instance.Vendor;
                    if (trade == null || !trade.IsTrading || trade.ItemsForSell == null) return 0;
                    int n = 0;
                    foreach (ItemEntity item in trade.ItemsForSell.Items) if (item != null) n += item.Count;
                    return n;
                }
                catch (Exception) { return 0; }
            }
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
        /// <summary>The worn item with a price that has the lowest blueprint id (sell-put worn, sell-dup-worn): the same on every copy.</summary>
        static string SelltableWornName(Game game)
        {
            string name = null, guid = null;
            foreach (ItemEntity i in game.Player.Inventory.Items)
            {
                if (i == null || i.Blueprint == null || i.HoldingSlot == null || i.Wielder == null || LooksLikeCoins(i) || i.Blueprint.Cost <= 0) continue;
                if (guid == null || string.CompareOrdinal(i.Blueprint.AssetGuid, guid) < 0) { name = i.Blueprint.name; guid = i.Blueprint.AssetGuid; }
            }
            return name;
        }

        /// <summary>
        /// Bot: "sell-put" begins trading with the nearest vendor and puts one sellable item on the sell table, leaving the
        /// window's trade open (as a player does for a while); "sell-end deal|cancel" closes it with or without the deal.
        /// </summary>
        string SelltableBotAction(string[] w)
        {
            if (w[0] != "sell-put" && w[0] != "sell-end" && w[0] != "sell-expect-worn" && w[0] != "sell-dup-worn" && w[0] != "close-trade") return null;
            Game game = Game.Instance;
            VendorLogic trade = game.Vendor;
            if (w[0] == "close-trade") return BotCloseTrade(trade, w.Length > 1 && w[1] == "force");
            // Full suite 2026-12-09: "worn" stands for the item a character wears that has the lowest blueprint id (the same on
            // every copy), so a scenario needs no save that happens to hold a worn Dagger.
            if (w.Length > 1 && w[1] == "worn" && (w[0] == "sell-put" || w[0] == "sell-expect-worn"))
            {
                string wornName = SelltableWornName(game);
                if (wornName == null) return "skip: nobody wears an item that has a price";
                w = new[] { w[0], wornName }.Concat(w.Skip(2)).ToArray();
            }
            if (w[0] == "sell-dup-worn")
            {
                // host: one loose copy of the worn item (if no loose copy lies with the party yet); the joined copy gets it with the belongings copy
                if (Session == null || Session.Mode != SessionMode.Host) return "fail: sell-dup-worn is the host's";
                string wornName = SelltableWornName(game);
                if (wornName == null) return "skip: nobody wears an item that has a price";
                int looseNow = 0;
                Kingmaker.Blueprints.Items.BlueprintItem wornBp = null;
                foreach (ItemEntity i in game.Player.Inventory.Items)
                {
                    if (i == null || i.Blueprint == null || i.Blueprint.name != wornName) continue;
                    if (wornBp == null) wornBp = i.Blueprint;
                    if (i.HoldingSlot == null) looseNow += i.Count;
                }
                if (looseNow > 0) return "ok: " + looseNow + " loose " + wornName + " already lie with the party; nothing added";
                game.Player.Inventory.Add(wornBp, 1);
                int looseAfter = 0;
                foreach (ItemEntity i in game.Player.Inventory.Items) if (i != null && i.Blueprint == wornBp && i.HoldingSlot == null) looseAfter += i.Count;
                return looseAfter > 0 ? "ok: one loose " + wornName + " added next to the worn one" : "fail: the game's Add put the " + wornName + " somewhere else than loose in the inventory";
            }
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
            string noVendor;
            UnitEntityData vendor = BotFindVendor(me, false, out noVendor);
            if (vendor == null) return noVendor;
            if (!trade.IsTrading) trade.BeginTrading(vendor);
            // "sell-put <part of a name>" (#111): that item, e.g. one a character also wears a copy of; without it the first sellable one.
            string wanted = w.Length > 1 ? w[1] : "";
            // four-player run q923x002 (2026-12-10): an item in a weapon set that is not in use has a slot but no wielder; the
            // bot put such a StandardHandaxe on C3's sell table, which a player cannot do without taking it out of the slot
            // first, and C3's equipment differed from the host's until the deal. Only loose items (no slot) are taken now.
            ItemEntity item = game.Player.Inventory.Items.FirstOrDefault(i => i != null && i.Blueprint != null && i.Wielder == null && i.HoldingSlot == null && !LooksLikeCoins(i) && trade.GetItemSellPrice(i) > 0
                && (wanted == "" || i.Blueprint.name.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0));
            if (item == null)
            {
                trade.EndTraiding();
                // Nothing sellable at all is the save (skip); a named item that is missing stays a failure of that step.
                return wanted == "" ? "skip: nothing to sell (no loose item with a sell price in the party inventory)" : "fail: nothing to sell named like '" + wanted + "'";
            }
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
                + ", vendor by blueprint " + byBp + ", too far " + far + ", not in the game " + hidden + (names.Count > 0 ? ": " + string.Join(", ", names.Take(6).ToArray()) : "") + ")" + BotspawnNote();
            return null;
        }
        /// <summary>
        /// #279, bot: "close-trade [force]" closes the vendor window the way its close button and Esc do
        /// (VendorUI.HandleTradeExit -> CloseVendor: Show(false), whose hide ends the trade with
        /// VendorLogic.EndTraiding and whose show/hide raises the full-screen event that ends the FullScreenUi mode).
        /// With items on the deal tables the game asks first (VendorLogic.IsChanged): the step then fails, unless
        /// "force", which does what that box's Yes does (Show(false)). A trade begun without the window (sell-put)
        /// is ended with EndTraiding. Nothing open: "ok: nothing to close", so a script can close what may be open.
        /// </summary>
        string BotCloseTrade(VendorLogic trade, bool force)
        {
            Game game = Game.Instance;
            var ui = UnityEngine.Object.FindObjectOfType<Kingmaker.UI.Vendor.VendorUI>();
            string vendor = trade != null && trade.IsTrading && trade.VendorUnit != null ? trade.VendorUnit.CharacterName : "";
            string how;
            if (ui != null && ui.IsShow)
            {
                if (trade != null && trade.IsChanged && !force)
                    return "fail: the trade with " + vendor + " has items on the deal tables, so the game asks before closing; 'close-trade force' closes it as that box's Yes does";
                if (trade != null && trade.IsChanged) { ui.Show(false); how = "window closed as the confirm box's Yes does (items on the deal tables went back)"; }
                else { ui.HandleTradeExit(); how = "window closed as its close button does"; }
            }
            else if (trade != null && trade.IsTrading) { trade.EndTraiding(); how = "trade without a window ended"; }
            else return "ok: nothing to close (no vendor window, not trading); mode " + game.CurrentMode;
            bool stillTrading = trade != null && trade.IsTrading, stillShown = ui != null && ui.IsShow, fullScreen = game.IsModeActive(GameModeType.FullScreenUi);
            return (stillTrading || stillShown ? "fail: " : "ok: ") + how + (vendor != "" ? " (" + vendor + ")" : "") + "; trading " + (stillTrading ? "still on" : "off")
                + ", window " + (stillShown ? "still shown" : "hidden") + ", FullScreenUi mode " + (fullScreen ? "still on" : "off") + ", mode " + game.CurrentMode;
        }
#else
        string SelltableBotAction(string[] w) { return null; }
#endif
    }
}

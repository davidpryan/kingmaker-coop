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
    // Part of GameBridge: the "vendorprice" part. Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
        #region vendorprice
        // ---------------------------------------------------------------- the host's price for a client's deal
        //
        // A client's "trade" message carries the price its own copy worked out ("money": what the party's gold
        // changes by). The host now works out the same deal's price itself, for the items it will really move, and
        // uses its own figure. The game's price functions (Kingmaker.Items.VendorLogic, 2.1.7b, from the IL):
        //
        //   GetItemBuyPrice(item):  not trading -> item.Cost;
        //                           trading     -> (long)((float)baseCost * vendor.Ensure<UnitPartVendor>().PriceModifier),
        //                           baseCost = m_VendorPrices ? m_VendorPrices.GetCost(item.Blueprint) : (long)item.Cost
        //   GetItemSellPrice(item): p = (double)item.Cost * BlueprintRoot.Vendors.SellModifier (a double);
        //                           trading -> p *= (double)UnitPartVendor.SellPriceModifier; (long)p
        //   m_VendorPrices = vendor.Blueprint.GetComponent<ChangeVendorPrices>() (set in BeginTrading);
        //   ChangeVendorPrices.GetCost(bp) = its override for bp if any, else (long)bp.Cost (charges ignored).
        //   ItemEntity.Cost = (int)(bp.Cost * Charges / bp.Charges) for usable items that spend charges, else bp.Cost.
        //   UpdateDeal and Deal sum price(item) * item.Count per item on the tables.
        // Nothing reads the trading character's stats; PriceModifier and SellPriceModifier are set only by the
        // SetVendorPriceModifier(Conditional) actions. So the price needs no trading state: the formula is repeated
        // here with the vendor's part and blueprint, and never calls BeginTrading on the host (that would identify
        // goods, clean up the store and end the host's own trading). When the host itself is trading with the same
        // vendor, the game's own functions are used and compared with the formula (logged if they differ).

        const string VendorpriceTopic = "vendorprice.note";

#if !COOP_STUBS
        int _vendorpriceSelfMismatch;

        /// <summary>The game's buy price of one item from this vendor while trading with it (see above).</summary>
        static long VendorpriceBuy(UnitEntityData vendor, Kingmaker.UnitLogic.Parts.UnitPartVendor part, ItemEntity item)
        {
            var prices = BlueprintExtenstions.GetComponent<Kingmaker.UnitLogic.FactLogic.ChangeVendorPrices>(vendor.Blueprint);
            long baseCost = prices != null ? prices.GetCost(item.Blueprint) : (long)item.Cost;
            return (long)((float)baseCost * part.PriceModifier);
        }

        /// <summary>The game's sell price of one item to this vendor while trading with it (see above).</summary>
        static long VendorpriceSell(Kingmaker.UnitLogic.Parts.UnitPartVendor part, ItemEntity item)
        {
            double p = (double)item.Cost * Game.Instance.BlueprintRoot.Vendors.SellModifier;
            p = p * (double)part.SellPriceModifier;
            return (long)p;
        }

        /// <summary>One item's price on the host: the game's own function when the host trades with this vendor
        /// itself (compared with the formula), else the formula.</summary>
        long VendorpricePrice(UnitEntityData vendor, Kingmaker.UnitLogic.Parts.UnitPartVendor part, ItemEntity item, bool buy, VendorLogic own)
        {
            long mine = buy ? VendorpriceBuy(vendor, part, item) : VendorpriceSell(part, item);
            if (own == null) return mine;
            long game = buy ? own.GetItemBuyPrice(item) : own.GetItemSellPrice(item);
            if (game != mine && _vendorpriceSelfMismatch++ < 5)
                Log("Co-op: the mod's " + (buy ? "buy" : "sell") + " price of " + item.Blueprint.name + " at " + vendor.CharacterName + " is " + mine + ", the game's is " + game + "; using the game's (please report)");
            return game;
        }

        static string VendorpriceText(long money)
        {
            return money < 0 ? "costs " + (-money) + " gold" : money > 0 ? "brings " + money + " gold" : "costs nothing";
        }

        /// <summary>Host, from VendorApplyTrade after the stock and the party's goods are checked: work out the
        /// deal's price here for the items that will move (same order as the moves), log both figures, and put the
        /// host's into money. False when the deal was refused (the party cannot pay the host's price). If the
        /// price cannot be worked out, money stays the client's figure (as before).</summary>
        bool VendorpriceCheck(UnitEntityData vendorUnit, ItemsCollection stock, Dictionary<string, int> buys, Dictionary<string, int> sells, int fromPlayer, ref long money)
        {
            if (!FeatureSwitches.On(FeatureSwitches.VendorPrice)) return true;   // switches: off = the client's figure, as before
            string who = Session.PlayerName(fromPlayer);
            long clientMoney = money, hostMoney = 0;
            int lines = 0;
            try
            {
                var part = VendorPart(vendorUnit);
                if (part == null) return true;
                VendorLogic trade = Game.Instance.Vendor;
                VendorLogic own = trade != null && trade.IsTrading && trade.VendorUnit == vendorUnit ? trade : null;
                Player player = Game.Instance.Player;
                foreach (var kv in sells)
                {
                    int left = kv.Value;
                    foreach (ItemEntity item in player.Inventory.Items.Where(i => i != null && i.Blueprint != null && i.Blueprint.AssetGuid == kv.Key && i.Wielder == null && i.HoldingSlot == null))
                    {
                        if (left <= 0) break;
                        int give = Math.Min(left, item.Count);
                        hostMoney += VendorpricePrice(vendorUnit, part, item, false, own) * give;
                        left -= give; lines++;
                    }
                }
                foreach (var kv in buys)
                {
                    int left = kv.Value;
                    foreach (ItemEntity item in stock.Items.Where(i => i != null && i.Blueprint != null && i.Blueprint.AssetGuid == kv.Key))
                    {
                        if (left <= 0) break;
                        int take = Math.Min(left, item.Count);
                        hostMoney -= VendorpricePrice(vendorUnit, part, item, true, own) * take;
                        left -= take; lines++;
                    }
                }
            }
            catch (Exception ex)
            {
                VendorSay("price-failed", "could not work out the price of " + who + "'s deal with " + vendorUnit.CharacterName + " here (" + ex.GetType().Name + ": " + ex.Message + "); using " + who + "'s figure " + clientMoney);
                return true;
            }

            long diff = Math.Abs(hostMoney - clientMoney);
            Log("Price of " + who + "'s deal with " + vendorUnit.CharacterName + ": " + who + "'s copy " + clientMoney + ", the host's " + hostMoney + (diff == 0 ? " (same)" : " (differs by " + diff + ")"));
            money = hostMoney;
            if (diff == 0) return true;
            bool rounding = diff <= lines;   // at most 1 gold per item moved: float rounding, not a different price

            string here = "the price on your copy " + VendorpriceText(clientMoney) + ", the host's " + VendorpriceText(hostMoney);
            Player party = Game.Instance.Player;
            if (party.Money + hostMoney < 0)
            {
                VendorRefuse(fromPlayer, vendorUnit, here + ", and the party has " + party.Money + " gold");
                return false;
            }
            if (rounding) return true;
            VendorSay("price-differs|" + fromPlayer, who + "'s deal with " + vendorUnit.CharacterName + ": " + who + "'s price " + clientMoney + ", the host's " + hostMoney + "; the deal is made at the host's price");
            Session.SendGame(VendorpriceTopic, new Dictionary<string, string> {
                { "player", fromPlayer.ToString(CultureInfo.InvariantCulture) }, { "vendor", HostId(vendorUnit) }, { "name", vendorUnit.CharacterName },
                { "client", clientMoney.ToString(CultureInfo.InvariantCulture) }, { "host", hostMoney.ToString(CultureInfo.InvariantCulture) } });
            return true;
        }

        /// <summary>Client: the host made the deal at its own price. Gold follows the host's figures once the
        /// local deal's hold ends (Session.NoteLocalTrade); this only tells the player why.</summary>
        void VendorpriceMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != VendorpriceTopic || Session.Mode != SessionMode.Client) return;
            if (Value(v, "player") != Session.LocalId.ToString(CultureInfo.InvariantCulture)) return;
            long client, host;
            if (!long.TryParse(Value(v, "client"), NumberStyles.Integer, CultureInfo.InvariantCulture, out client)
                || !long.TryParse(Value(v, "host"), NumberStyles.Integer, CultureInfo.InvariantCulture, out host)) return;
            string who = Value(v, "name") == "" ? "the vendor" : Value(v, "name");
            VendorSay("price-note", "the host made the deal with " + who + " at its own price: here it " + VendorpriceText(client) + ", on the host it " + VendorpriceText(host) + "; the party's gold follows the host's");
            VendorNote("Your deal with " + who + " was made at the host's price: here it " + VendorpriceText(client) + ", the host's " + VendorpriceText(host) + ". Your gold follows the host's.");
        }

        /// <summary>Bot: "vendor-price [name]" compares the mod's price formula with the game's own for every item of
        /// the vendor (buy) and the party (sell) on this copy. If this copy is not trading, it begins and ends trading
        /// with the vendor the way the bot's "buy" does (that identifies goods and tidies the store, like opening the
        /// window). "vendor-price set <factor> [name]" sets the vendor's buy PriceModifier on this copy only (to make
        /// a client's price differ from the host's in a test).</summary>
        string BotVendorprice(string[] w)
        {
            if (w[0] != "vendor-price") return null;
            Game game = Game.Instance;
            bool set = w.Length > 1 && w[1] == "set";
            float factor = 1f;
            if (set && (w.Length < 3 || !float.TryParse(w[2], NumberStyles.Float, CultureInfo.InvariantCulture, out factor) || factor <= 0f)) return "fail: vendor-price set <factor> [name]";
            string name = string.Join(" ", w.Skip(set ? 3 : 1).ToArray());
            bool nearest = name == "nearest";   // #140: any merchant with goods; "skip:" when the area has none
            if (nearest) name = "";
            UnitEntityData me = game.Player.MainCharacter.Value;
            var partyNow = new HashSet<UnitEntityData>(game.Player.ControllableCharacters);
            UnitEntityData vendor = null;
            if (name == "" && game.Vendor.IsTrading) vendor = game.Vendor.VendorUnit;
            if (vendor == null)
                vendor = game.State.Units.Where(u => u != null && !partyNow.Contains(u) && !u.Descriptor.State.IsDead && VendorPart(u) != null && u.VendorInventory != null && u.VendorInventory.Any()
                        && (name == "" || (u.CharacterName != null && u.CharacterName.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0)))
                    .OrderBy(u => me != null ? (u.Position - me.Position).sqrMagnitude : 0f).FirstOrDefault();
            if (vendor == null) return (nearest ? "skip: " : "fail: ") + "no vendor" + (name != "" ? " named '" + name + "'" : " with goods") + " here";
            var part = VendorPart(vendor);
            if (set)
            {
                float was = part.PriceModifier;
                part.PriceModifier = factor;
                return "ok: " + vendor.CharacterName + "'s buy price modifier on this copy " + was.ToString("0.###", CultureInfo.InvariantCulture) + " -> " + factor.ToString("0.###", CultureInfo.InvariantCulture);
            }
            VendorLogic trade = game.Vendor;
            if (trade.IsTrading && trade.VendorUnit != vendor) return "fail: this copy is trading with " + trade.VendorUnit.CharacterName + ", not " + vendor.CharacterName;
            bool began = !trade.IsTrading;
            if (began) trade.BeginTrading(vendor);
            int checkedItems = 0, wrong = 0;
            var bad = new List<string>();
            try
            {
                foreach (ItemEntity item in vendor.VendorInventory.Where(i => i != null && i.Blueprint != null).ToList())
                {
                    checkedItems++;
                    long mine = VendorpriceBuy(vendor, part, item), theirs = trade.GetItemBuyPrice(item);
                    if (mine != theirs) { wrong++; if (bad.Count < 5) bad.Add("buy " + item.Blueprint.name + " " + mine + "/" + theirs); }
                }
                foreach (ItemEntity item in game.Player.Inventory.Items.Where(i => i != null && i.Blueprint != null).ToList())
                {
                    checkedItems++;
                    long mine = VendorpriceSell(part, item), theirs = trade.GetItemSellPrice(item);
                    if (mine != theirs) { wrong++; if (bad.Count < 5) bad.Add("sell " + item.Blueprint.name + " " + mine + "/" + theirs); }
                }
            }
            finally { if (began) trade.EndTraiding(); }
            string mods = "buy x" + part.PriceModifier.ToString("0.###", CultureInfo.InvariantCulture) + ", sell x" + part.SellPriceModifier.ToString("0.###", CultureInfo.InvariantCulture)
                + ", root sell x" + game.BlueprintRoot.Vendors.SellModifier.ToString("0.###", CultureInfo.InvariantCulture);
            if (wrong > 0) return "fail: " + vendor.CharacterName + " (" + mods + "): " + wrong + " of " + checkedItems + " price(s) differ from the game's (mod/game): " + string.Join(", ", bad.ToArray());
            return "ok: " + vendor.CharacterName + " (" + mods + "): the mod's prices match the game's for all " + checkedItems + " item(s)";
        }
#else
        bool VendorpriceCheck(UnitEntityData vendorUnit, ItemsCollection stock, Dictionary<string, int> buys, Dictionary<string, int> sells, int fromPlayer, ref long money) { return true; }
        void VendorpriceMessage(string topic, Dictionary<string, string> v, int fromPlayer) { }
        string BotVendorprice(string[] w) { return null; }
#endif
        #endregion
    }
}

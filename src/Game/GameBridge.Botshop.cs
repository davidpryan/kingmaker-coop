using System;
#if !COOP_STUBS
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints.Items;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.UnitLogic;
using Kingmaker.View.MapObjects;
using UnityEngine;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botshop" part (weak-spots list 2026-12-08, items 16: vendor buy-back, loot everything from a joined
    // copy). Test bot only; nothing here runs for players, sends a message of its own or installs a hook. Compiled against the
    // 2.1.7b libraries, NOT RUN in the game.
    //
    // Bot actions (run on the copy named in the scenario line, host or joined):
    //   sell-mark          sells one sellable item in no equipment slot (nightly 2026-12-13: an item in a weapon set not in
    //                      use has no Wielder but is worn; it was sold) to the nearest vendor the way "sell" does and remembers its blueprint, so
    //                      "buyback" can buy exactly that item back. "ok: sold <name> for <price> ...; gold a -> b".
    //   buyback [any]      buys the item "sell-mark" sold back from the vendor's stock (the game lists sold goods in the store with
    //                      a SellTime; the mod does not copy SellTime, NOTES 2026-12-07). "ok: bought back <name> for <price> (sold for
    //                      <price>); gold a -> b"; "fail: ... not in <vendor>'s stock" if this copy's store no longer lists it. With "any": the first
    //                      item in the stock that has a SellTime (sold here), else the first the host's last goods list added here
    //                      (a joined copy: the host's sale arrives without a SellTime; src/Buybackpick.cs).
    //   take-area [m]      moves everything out of every container and body within <m> metres (default 30) of the main
    //                      character into the party inventory, coins into the purse, as "take-all" does for the one container
    //                      that was opened, without opening any of them: the effect of a "loot everything" button. Answers
    //                      "ok: took <n> item(s) and <g> gold from <k> container(s)" or "skip: nothing to take within <m> m".
    //
    // Game members used (all already used by GameBridge.cs "buy"/"sell"/"take-all"): VendorLogic.BeginTrading/AddForBuy/AddForSell/
    // Deal/EndTraiding/IsDealPossible/GetItemBuyPrice/GetItemSellPrice, UnitEntityData.VendorInventory, ItemsCollection.Transfer/Remove,
    // LootComponent.Loot, Player.GainMoney.
    // GUESSED: that take-area's plain Transfer reaches the host the way the window's take does on a joined copy (the stash part
    // hooks the transfer, GameBridge.Stash.cs); the scenario loot-area checks it.
    public partial class GameBridge
    {
        #region botshop
#if !COOP_STUBS
        string _botshopSoldGuid, _botshopSoldName; long _botshopSoldPrice;
        /// <summary>Joined copy, bot only: per vendor (host id), the blueprints the host's last goods list added here (ApplyVendorStock).</summary>
        readonly Dictionary<string, HashSet<string>> _botshopHostAdded = new Dictionary<string, HashSet<string>>();
        void BotshopNoteHostAdded(UnitEntityData unit, HashSet<string> added) { if (unit != null && added.Count > 0) _botshopHostAdded[HostId(unit)] = added; }

        string BotshopAction(string[] w)
        {
            if (w.Length == 0 || (w[0] != "sell-mark" && w[0] != "buyback" && w[0] != "take-area")) return null;
            if (!InGame) return "fail: not in a game";
            Game game = Game.Instance;
            try
            {
                if (w[0] == "take-area") return BotshopTakeArea(game, w);
                UnitEntityData me = game.Player.MainCharacter.Value;
                string why;
                UnitEntityData vendor = BotFindVendor(me, w[0] == "buyback", out why);
                if (vendor == null) return why;
                VendorLogic trade = game.Vendor;
                long goldBefore = game.Player.Money;
                string what;
                trade.BeginTrading(vendor);
                try
                {
                    if (w[0] == "sell-mark")
                    {
                        ItemEntity item = game.Player.Inventory.Items.FirstOrDefault(i => i != null && i.Blueprint != null && i.Wielder == null && i.HoldingSlot == null && !LooksLikeCoins(i) && trade.GetItemSellPrice(i) > 0);
                        if (item == null) return "fail: nothing to sell";
                        _botshopSoldGuid = item.Blueprint.AssetGuid; _botshopSoldName = item.Blueprint.name; _botshopSoldPrice = trade.GetItemSellPrice(item);
                        what = item.Blueprint.name + " for " + _botshopSoldPrice;
                        trade.AddForSell(item, 1);
                    }
                    else
                    {
                        bool any = w.Length > 1 && w[1] == "any";
                        if (_botshopSoldGuid == null && !any) return "fail: nothing was sold with sell-mark";
                        ItemEntity item; string how = "";
                        if (any)
                        {
                            // PC rerun 2026-12-14: on a joined copy the host's sale arrives by the goods list, without a SellTime (src/Buybackpick.cs)
                            List<ItemEntity> goods = vendor.VendorInventory.Where(i => i != null && i.Blueprint != null).ToList();
                            HashSet<string> added; _botshopHostAdded.TryGetValue(HostId(vendor), out added);
                            int at = Buybackpick.Pick(goods.Select(i => i.Blueprint.AssetGuid).ToList(), goods.Select(i => i.SellTime.HasValue).ToList(), added);
                            item = at < 0 ? null : goods[at];
                            if (item != null) how = " [" + Buybackpick.How(item.SellTime.HasValue) + "]";
                        }
                        else item = vendor.VendorInventory.Where(i => i != null && i.Blueprint != null && i.Blueprint.AssetGuid == _botshopSoldGuid).FirstOrDefault();
                        if (item == null) return "fail: " + (any ? "no sold goods (with a SellTime) and none added by the host's goods list" : _botshopSoldName) + " in " + vendor.CharacterName + "'s stock on this copy";
                        long price = trade.GetItemBuyPrice(item);
                        if (price > goldBefore) return "fail: buying " + _botshopSoldName + " back costs " + price + ", the party has " + goldBefore;
                        what = item.Blueprint.name + " for " + price + (any ? how : " (sold for " + _botshopSoldPrice + ")");
                        trade.AddForBuy(item, 1);
                    }
                    if (!trade.IsDealPossible) return "fail: the game says the deal is not possible (" + what + ")";
                    trade.Deal();
                }
                finally { trade.EndTraiding(); }
                return "ok: " + (w[0] == "sell-mark" ? "sold " : "bought back ") + what + " with " + vendor.CharacterName + "; gold " + goldBefore + " -> " + game.Player.Money;
            }
            catch (Exception ex) { return "fail: " + w[0] + ": " + ex.GetType().Name + ": " + ex.Message; }
        }

        string BotshopTakeArea(Game game, string[] w)
        {
            float radius = 30f;
            if (w.Length > 1 && !float.TryParse(w[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out radius)) return "fail: take-area [metres]";
            UnitEntityData me = game.Player.MainCharacter.Value;
            if (me == null) return "fail: no main character";
            var from = new List<ItemsCollection>();
            foreach (LootComponent chest in UnityEngine.Object.FindObjectsOfType<LootComponent>())
            {
                if (chest == null || !chest.isActiveAndEnabled || chest.Loot == null || chest.Loot == game.Player.SharedStash || chest.Loot == game.Player.Inventory || chest.Loot.Items.Count == 0) continue;
                if (Vector3.Distance(chest.transform.position, me.Position) <= radius && !from.Contains(chest.Loot)) from.Add(chest.Loot);
            }
            var party = new HashSet<UnitEntityData>(game.Player.ControllableCharacters);
            foreach (UnitEntityData u in game.State.Units)
            {
                if (u == null || !u.IsInGame || !u.Descriptor.State.IsDead || party.Contains(u) || u.Descriptor.Inventory == null || u.Descriptor.Inventory.Items.Count == 0) continue;
                if (Vector3.Distance(u.Position, me.Position) <= radius && !from.Contains(u.Descriptor.Inventory)) from.Add(u.Descriptor.Inventory);
            }
            if (from.Count == 0) return "skip: nothing to take within " + radius + " m";
            int taken = 0; long coins = 0;
            foreach (ItemsCollection c in from)
                foreach (ItemEntity item in c.Items.ToList())
                {
                    if (item == null || item.Blueprint == null) continue;
                    if (LooksLikeCoins(item)) { coins += item.Count; c.Remove(item); }
                    else { taken += item.Count; c.Transfer(item, game.Player.Inventory); }
                }
            if (coins > 0) game.Player.GainMoney(coins);
            return "ok: took " + taken + " item(s) and " + coins + " gold from " + from.Count + " container(s)";
        }
#else
        string BotshopAction(string[] w) { return null; }
#endif
        #endregion
    }
}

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
    // Part of GameBridge: the "vendor" part (see the region comments). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
        #region vendor
        // ---------------------------------------------------------------- vendor stock (thread "vendor")
        //
        // The host's copy of every vendor's goods is the truth. A vendor's goods live in its unit's
        // UnitPartVendor.Inventory (UnitEntityData.VendorInventory): its own ItemsCollection, or a table shared by
        // several vendors (Player.SharedVendorTables.GetTable). There is no timed restock: goods come and go
        // through deals, story actions (AddItemsToVendor, ItemAddVendorTable, RemoveItemsFromVendor, ...) and
        // CleanupStoreItems in BeginTrading, which drops plain items the party sold long ago.
        //
        // The host sends a vendor's whole list (blueprint -> count) as "vendor.stock" when trading with it opens on
        // the host, when a client opens it ("vendor.ask"), after the host's own deal and after it made or refused a
        // client's deal. A client sets its copy's goods to that list and refreshes the vendor window if it shows that
        // vendor. While the client has goods on its own buy table the list waits (those goods are out of the store
        // collection until the deal or the window closes).
        //
        // A client's deal ("trade", sent after its own deal went through) is checked on the host first: the vendor
        // still has the goods, the party still has what it sells, the gold suffices. Only then does anything move,
        // gold first. Otherwise "vendor.refused" goes back with the reason; the client stops holding its local deal
        // (Session.DropLocalTrade) and the belongings sync puts the host's gold and items back.

        static string _vendorNotice = "";
        static DateTime _vendorNoticeUntil;

        /// <summary>For the mod's window: the last refusal or vendor problem, for 30 s.</summary>
        public static string VendorNotice { get { return DateTime.UtcNow < _vendorNoticeUntil ? _vendorNotice : ""; } }

        static void VendorNote(string text) { _vendorNotice = text; _vendorNoticeUntil = DateTime.UtcNow.AddSeconds(30); }

#if !COOP_STUBS
        const int VendorStockPerMessage = 700;   // about 45 bytes a line: about 32 KB a message at most

        class VendorStockParts { public int Seq, Parts; public readonly Dictionary<int, Dictionary<string, int>> Got = new Dictionary<int, Dictionary<string, int>>(); }

        int _vendorStockSeq;
        readonly Dictionary<string, VendorStockParts> _vendorIncoming = new Dictionary<string, VendorStockParts>();
        readonly Dictionary<string, KeyValuePair<Dictionary<string, int>, string>> _vendorPending = new Dictionary<string, KeyValuePair<Dictionary<string, int>, string>>();
        readonly Dictionary<string, KeyValuePair<string, float>> _vendorLastSent = new Dictionary<string, KeyValuePair<string, float>>();
        readonly Dictionary<string, float> _vendorSaid = new Dictionary<string, float>();
        float _vendorTickAt;

        /// <summary>One "Co-op:" line per kind every 10 s at most.</summary>
        void VendorSay(string kind, string text)
        {
            float now = Time.realtimeSinceStartup, last;
            if (_vendorSaid.TryGetValue(kind, out last) && now - last < 10f) return;
            if (_vendorSaid.Count > 200) _vendorSaid.Clear();
            _vendorSaid[kind] = now;
            Log("Co-op: " + text);
        }

        /// <summary>The vendor part without creating one (UnitEntityData.VendorInventory adds it to any unit).</summary>
        static Kingmaker.UnitLogic.Parts.UnitPartVendor VendorPart(UnitEntityData unit)
        {
            return unit == null ? null : unit.Get<Kingmaker.UnitLogic.Parts.UnitPartVendor>();
        }

        static void VendorCountInto(Dictionary<string, int> counts, IEnumerable<ItemEntity> items)
        {
            foreach (ItemEntity item in items)
            {
                if (item == null || item.Blueprint == null || item.Count <= 0) continue;
                int n; counts.TryGetValue(item.Blueprint.AssetGuid, out n);
                counts[item.Blueprint.AssetGuid] = n + item.Count;
            }
        }

        /// <summary>True when this copy is trading with the vendor (or another vendor on the same shared table).</summary>
        static bool VendorTradingWith(UnitEntityData unit)
        {
            VendorLogic trade = Game.Instance.Vendor;
            return trade != null && trade.IsTrading && VendorPart(unit) != null && trade.StoreItems == unit.VendorInventory;
        }

        /// <summary>A vendor's goods by blueprint. withBuyTable: goods on this copy's buy table count too (they stay
        /// the vendor's until the deal is closed; AddForBuy moves them out of the store collection meanwhile).</summary>
        static Dictionary<string, int> VendorCounts(UnitEntityData unit, bool withBuyTable)
        {
            var counts = new Dictionary<string, int>();
            if (VendorPart(unit) == null) return counts;
            ItemsCollection stock = unit.VendorInventory;
            if (stock == null) return counts;
            VendorCountInto(counts, stock.Items);
            if (withBuyTable && VendorTradingWith(unit)) VendorCountInto(counts, Game.Instance.Vendor.ItemsForBuy.Items);
            return counts;
        }

        static string VendorFingerprint(Dictionary<string, int> counts)
        {
            return Fingerprint(counts.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + ":" + kv.Value.ToString(CultureInfo.InvariantCulture)));
        }

        /// <summary>Big game messages go through here, so the merger can move them to the bulk lane.</summary>
        /// <summary>Big payloads (vendor stock, portraits, stash contents...): the low-priority lane once it exists.</summary>
        void SendBulk(string topic, Dictionary<string, string> values)
        {
            if (!Session.SendGameBulk(topic, values)) Session.SendGame(topic, values);   // too big for one bulk message: try the normal way
        }

        /// <summary>Host: SendBulk to one player only (an answer to that player's ask; the others would drop it).</summary>
        void SendBulkTo(int toPlayer, string topic, Dictionary<string, string> values)
        {
            if (!Session.SendGameBulk(topic, values, toPlayer)) Session.SendGameTo(toPlayer, topic, values);
        }

        /// <summary>Host: send a vendor's whole stock to every player. Without force, the same list is not sent twice within 2 s.</summary>
        void SendVendorStock(UnitEntityData unit, string why, bool force)
        {
            if (!Mirroring || Session.Mode != SessionMode.Host || !InGame || VendorPart(unit) == null) return;
            Dictionary<string, int> counts = VendorCounts(unit, true);
            string id = HostId(unit), fp = VendorFingerprint(counts);
            float now = Time.realtimeSinceStartup;
            KeyValuePair<string, float> last;
            if (!force && _vendorLastSent.TryGetValue(id, out last) && last.Key == fp && now - last.Value < 2f) return;
            if (!Guard.Allow("vendor.stock", id)) return;
            _vendorLastSent[id] = new KeyValuePair<string, float>(fp, now);
            var lines = counts.OrderBy(kv => kv.Key, StringComparer.Ordinal).ToList();
            int parts = Math.Max(1, (lines.Count + VendorStockPerMessage - 1) / VendorStockPerMessage);
            int seq = ++_vendorStockSeq;
            var inv = CultureInfo.InvariantCulture;
            for (int p = 0; p < parts; p++)
            {
                var v = new Dictionary<string, string> { { "vendor", id }, { "seq", seq.ToString(inv) }, { "part", p.ToString(inv) }, { "parts", parts.ToString(inv) }, { "fp", fp } };
                foreach (var kv in lines.Skip(p * VendorStockPerMessage).Take(VendorStockPerMessage)) v["i." + kv.Key] = kv.Value.ToString(inv);
                SendBulk("vendor.stock", v);
            }
            Log("Vendor stock of " + unit.CharacterName + " sent to the players (" + why + "): " + counts.Count + " kind(s), " + counts.Values.Sum() + " item(s), fingerprint " + fp);
        }

        /// <summary>Hook, postfix on VendorLogic.BeginTrading(vendor): the host sends the list, a client asks for it.</summary>
        public void VendorAfterBeginTrading(VendorLogic trade, UnitEntityData vendor)
        {
            if (!Mirroring || !InGame || trade == null || !trade.IsTrading || vendor == null) return;
            if (Session.Mode == SessionMode.Host) { SendVendorStock(vendor, "trading opened on the host", false); return; }
            if (Session.Mode != SessionMode.Client || !Session.Welcomed || !FeatureSwitches.On(FeatureSwitches.VendorStock)) return;
            Session.SendGame("vendor.ask", new Dictionary<string, string> { { "vendor", HostId(vendor) } });
            Log("Trading with " + vendor.CharacterName + " opened here; asking the host for its goods");
        }

        /// <summary>
        /// Host, a player opened trading with this vendor (vendor.ask). VendorLogic.BeginTrading identifies the vendor's
        /// goods and, when the vendor's UnitPartVendor.AutoIdentifyPlayersInventory is set, every item of the party's
        /// inventory (read from the IL of 2.1.7b; not seen in a run yet). That happened on the player's copy only, and
        /// an identified item cannot be made unidentified again (run 906b, spawn-vendor: "AmiriSword is identified here
        /// but not on the host"). The host's game does the same identification now, without opening a trade window of
        /// its own (that would end the host's trading and clean up the store); the item states then reach every player.
        /// </summary>
        void VendorIdentifyAsPlayer(UnitEntityData vendor, int fromPlayer)
        {
            Kingmaker.UnitLogic.Parts.UnitPartVendor part = VendorPart(vendor);
            if (part == null || !part.AutoIdentifyPlayersInventory) return;
            int identified = 0;
            foreach (ItemEntity item in Game.Instance.Player.Inventory.Items.ToList())
            {
                if (item == null || item.IsIdentified) continue;
                try { item.Identify(); identified++; }
                catch (Exception ex) { VendorSay("identify-failed", "could not identify " + (item.Blueprint != null ? item.Blueprint.name : "?") + " as " + vendor.CharacterName + " does: " + ex.Message); }
            }
            if (identified > 0) VendorSay("identify", Session.PlayerName(fromPlayer) + " traded with " + vendor.CharacterName + ", who identifies the party's items: " + identified + " item(s) identified here too, as on their copy");
        }

        /// <summary>Hook, postfix on VendorLogic.Deal(): after the host's own deal, every client gets the vendor's new list.</summary>
        public void VendorAfterDeal(VendorLogic trade)
        {
            if (!Mirroring || Session.Mode != SessionMode.Host || trade == null || !trade.IsTrading) return;
            SendVendorStock(trade.VendorUnit, "after the host's deal", true);
        }

        void OnVendorMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (!InGame) return;
            if (topic == "vendor.ask")
            {
                if (Session.Mode != SessionMode.Host) return;
                UnitEntityData unit = FindUnit(Value(v, "vendor"));
                if (unit == null || VendorPart(unit) == null) { VendorSay("ask-missing", Session.PlayerName(fromPlayer) + " asked for the goods of a vendor not here (" + Value(v, "vendor") + ")"); return; }
                SendVendorStock(unit, "asked by " + Session.PlayerName(fromPlayer), true);
                VendorIdentifyAsPlayer(unit, fromPlayer);
                return;
            }
            if (topic == "vendor.stock") { if (Session.Mode == SessionMode.Client && FeatureSwitches.On(FeatureSwitches.VendorStock)) OnVendorStock(v); return; }
            if (topic == "vendor.done")
            {
                if (Session.Mode == SessionMode.Client && Value(v, "player") == Session.LocalId.ToString(CultureInfo.InvariantCulture)) Session.ConfirmLocalTrade();
                return;
            }
            if (topic == "vendor.refused")
            {
                if (Session.Mode != SessionMode.Client || Value(v, "player") != Session.LocalId.ToString(CultureInfo.InvariantCulture)) return;
                string who = Value(v, "name") == "" ? "the vendor" : Value(v, "name");
                VendorSay("refused", "the host refused the deal with " + who + ": " + Value(v, "reason") + "; gold and items go back to the host's figures");
                VendorNote("The host refused your deal with " + who + ": " + Value(v, "reason") + ". Your gold and items are put back.");
                Session.DropLocalTrade();
            }
        }

        /// <summary>Client: one part of the host's list; applied once every part has come.</summary>
        void OnVendorStock(Dictionary<string, string> v)
        {
            var inv = CultureInfo.InvariantCulture;
            string id = Value(v, "vendor");
            int seq, part, parts;
            if (id == "" || !int.TryParse(Value(v, "seq"), NumberStyles.Integer, inv, out seq) || !int.TryParse(Value(v, "part"), NumberStyles.Integer, inv, out part)
                || !int.TryParse(Value(v, "parts"), NumberStyles.Integer, inv, out parts) || parts < 1 || parts > 1000 || part < 0 || part >= parts) return;
            VendorStockParts got;
            if (!_vendorIncoming.TryGetValue(id, out got) || got.Seq != seq || got.Parts != parts) _vendorIncoming[id] = got = new VendorStockParts { Seq = seq, Parts = parts };
            var lines = new Dictionary<string, int>();
            foreach (var kv in v)
            {
                int n;
                if (kv.Key.StartsWith("i.", StringComparison.Ordinal) && int.TryParse(kv.Value, NumberStyles.Integer, inv, out n) && n > 0) lines[kv.Key.Substring(2)] = n;
            }
            got.Got[part] = lines;
            if (got.Got.Count < got.Parts) return;
            _vendorIncoming.Remove(id);
            var all = new Dictionary<string, int>();
            foreach (var p in got.Got.Values) foreach (var kv in p) all[kv.Key] = kv.Value;

            UnitEntityData unit = FindUnit(id);
            if (unit == null || VendorPart(unit) == null) { VendorSay("stock-missing", "the host sent the goods of a vendor that is not here (" + id + "); ignored"); return; }
            if (VendorBuyTableBusy(unit))
            {
                _vendorPending[id] = new KeyValuePair<Dictionary<string, int>, string>(all, Value(v, "fp"));
                VendorSay("stock-wait|" + id, "the host's list of " + unit.CharacterName + "'s goods waits until the buy table here is empty");
                return;
            }
            _vendorPending.Remove(id);
            ApplyVendorStock(unit, all, Value(v, "fp"));
        }

        static bool VendorBuyTableBusy(UnitEntityData unit)
        {
            return VendorTradingWith(unit) && Game.Instance.Vendor.ItemsForBuy.Items.Count > 0;
        }

        /// <summary>Client: make this copy's goods of the vendor match the host's list.</summary>
        void ApplyVendorStock(UnitEntityData unit, Dictionary<string, int> want, string hostFp)
        {
            ItemsCollection stock = unit.VendorInventory;
            if (stock == null) return;
            Dictionary<string, int> have = VendorCounts(unit, false);
            int added = 0, removed = 0, unknown = 0;
            var addedKinds = new HashSet<string>();   // test bot "buyback any" (GameBridge.Botshop.cs)
            ApplyingRemote = true;
            try
            {
                foreach (string guid in have.Keys.Union(want.Keys).ToList())
                {
                    int h, w;
                    have.TryGetValue(guid, out h); want.TryGetValue(guid, out w);
                    if (h > w)
                    {
                        int left = h - w;
                        foreach (ItemEntity item in stock.Items.Where(i => i != null && i.Blueprint != null && i.Blueprint.AssetGuid == guid).ToList())
                        {
                            if (left <= 0) break;
                            int take = Math.Min(left, item.Count);
                            stock.Remove(item, take);
                            left -= take; removed += take;
                        }
                    }
                    else if (w > h)
                    {
                        BlueprintItem blueprint = DlcsaveItem(guid, "vendor item");
                        if (blueprint == null) { unknown++; continue; }
                        DlcsaveAdd(stock, blueprint, w - h);
                        added += w - h; addedKinds.Add(guid);
                        // BeginTrading identifies a vendor's goods; goods added after it would show unidentified.
                        foreach (ItemEntity item in stock.Items) if (item != null && item.Blueprint == blueprint && !item.IsIdentified) item.Identify();
                    }
                }
            }
            finally { ApplyingRemote = false; }
            BotshopNoteHostAdded(unit, addedKinds);
            if (added + removed + unknown == 0) return;
            string mine = VendorFingerprint(VendorCounts(unit, false));
            VendorSay("stock-copied|" + HostId(unit), unit.CharacterName + "'s goods copied from the host: " + added + " added, " + removed + " removed"
                + (unknown > 0 ? ", " + unknown + " kind(s) unknown here" : "") + "; fingerprint here " + mine + ", host " + hostFp);
            if (added + removed > 0) RefreshVendorWindow(unit);
        }

        /// <summary>The vendor window, if it shows this vendor, redrawn the way VendorUI.Fill and VendorUI.Deal do it.</summary>
        void RefreshVendorWindow(UnitEntityData unit)
        {
            if (!VendorTradingWith(unit)) return;
            var ui = UnityEngine.Object.FindObjectOfType<Kingmaker.UI.Vendor.VendorUI>();
            if (ui == null) return;   // trading without the window (the test bot), or the window is not shown
            try
            {
                VendorLogic trade = Game.Instance.Vendor;
                if (ui.Store != null)
                {
                    ui.Store.Setup(trade.StoreItems);   // Cleanup + new slots for the collection as it is now
                    if (ui.Store.Filter != null) ui.Store.Filter.ApplySortAndFilters();
                    ui.Store.Refresh();
                }
                if (ui.Buy != null) ui.Buy.Refresh();
                if (ui.PlayerStash != null) ui.PlayerStash.Refresh();
                ui.UpdateDeal(false);
                var money = typeof(Kingmaker.UI.Vendor.VendorUI).GetMethod("UpdatePlayerMoneyAndInventoryWeight", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (money != null) money.Invoke(ui, null);
                VendorSay("window-refreshed", "the open vendor window now shows " + unit.CharacterName + "'s goods as the host has them");
            }
            catch (Exception ex)
            {
                VendorSay("window-failed", "could not redraw the open vendor window (" + ex.Message + "); close and reopen it to see the host's goods");
                VendorNote("The vendor's goods changed on the host: close and reopen the vendor window to see them.");
            }
        }

        /// <summary>Every frame: a client's waiting lists are applied once its buy table is empty or trading ended.</summary>
        void VendorTick()
        {
            if (Session == null || Session.Mode != SessionMode.Client || !FeatureSwitches.On(FeatureSwitches.VendorStock)) { _vendorPending.Clear(); _vendorIncoming.Clear(); return; }
            if (_vendorPending.Count == 0 || !InGame) return;
            float now = Time.realtimeSinceStartup;
            if (now < _vendorTickAt) return;
            _vendorTickAt = now + 0.5f;
            foreach (string id in _vendorPending.Keys.ToList())
            {
                UnitEntityData unit = FindUnit(id);
                if (unit == null || VendorPart(unit) == null) { _vendorPending.Remove(id); continue; }
                if (VendorBuyTableBusy(unit)) continue;
                var wanted = _vendorPending[id];
                _vendorPending.Remove(id);
                ApplyVendorStock(unit, wanted.Key, wanted.Value);
            }
        }

        /// <summary>Host: a client's deal. Everything is checked before anything moves; gold moves first.</summary>
        void VendorApplyTrade(Dictionary<string, string> v, int fromPlayer)
        {
            if (!InGame) { VendorRefuse(fromPlayer, null, "the host was saving or loading; make the deal again"); return; }   // #106: never dropped without a word
            var inv = CultureInfo.InvariantCulture;
            Player player = Game.Instance.Player;
            string who = Session.PlayerName(fromPlayer);
            UnitEntityData vendorUnit = v.ContainsKey("vendor") ? FindUnit(v["vendor"]) : null;
            if (vendorUnit == null || VendorPart(vendorUnit) == null) { VendorRefuse(fromPlayer, null, "the vendor is not here on the host"); return; }
            ItemsCollection stock = vendorUnit.VendorInventory;
            if (stock == null) { VendorRefuse(fromPlayer, vendorUnit, "the vendor has no goods on the host"); return; }

            var buys = new Dictionary<string, int>();
            var sells = new Dictionary<string, int>();
            foreach (var kv in v)
            {
                int count;
                if (!int.TryParse(kv.Value, NumberStyles.Integer, inv, out count) || count <= 0) continue;
                if (kv.Key.StartsWith("buy.", StringComparison.Ordinal)) buys[kv.Key.Substring(4)] = count;
                else if (kv.Key.StartsWith("sell.", StringComparison.Ordinal)) sells[kv.Key.Substring(5)] = count;
            }
            long money;
            if (!long.TryParse(Value(v, "money"), NumberStyles.Integer, inv, out money)) { VendorRefuse(fromPlayer, vendorUnit, "the deal carried no price"); return; }

            // 1. The vendor still has what is bought (the store only: goods on the host's own buy table are taken).
            var inStock = new Dictionary<string, int>();
            VendorCountInto(inStock, stock.Items);
            foreach (var kv in buys)
            {
                int have; inStock.TryGetValue(kv.Key, out have);
                if (have < kv.Value) { VendorRefuse(fromPlayer, vendorUnit, VendorItemName(kv.Key) + " is no longer for sale (" + have + " of " + kv.Value + " left)"); return; }
            }
            // 2. The party still has what is sold (not worn).
            var carried = new Dictionary<string, int>();
            VendorCountInto(carried, player.Inventory.Items.Where(i => i != null && i.Wielder == null && i.HoldingSlot == null));   // nightly 2026-12-13: an item in a weapon set not in use has no Wielder but is worn
            foreach (var kv in sells)
            {
                int have; carried.TryGetValue(kv.Key, out have);
                if (have < kv.Value) { VendorRefuse(fromPlayer, vendorUnit, "the party no longer has " + kv.Value + " x " + VendorItemName(kv.Key) + " to sell (" + have + ")"); return; }
            }
            if (!VendorpriceCheck(vendorUnit, stock, buys, sells, fromPlayer, ref money)) return;   // the host's price (GameBridge.Vendorprice.cs)
            // 3. Gold, the way VendorLogic.IsDealPossible counts it: what is owned plus the deal's price must not be below zero.
            if (player.Money + money < 0) { VendorRefuse(fromPlayer, vendorUnit, "not enough gold (the deal costs " + (-money) + ", the party has " + player.Money + ")"); return; }
            if (money < 0 && !player.SpendMoney(-money)) { VendorRefuse(fromPlayer, vendorUnit, "not enough gold (the deal costs " + (-money) + ")"); return; }

            // Now move, the way VendorLogic.Deal does: sold goods get a sell time, bought ones lose it and remember the vendor.
            int bought = 0, sold = 0;
            TimeSpan now = Game.Instance.TimeController.GameTime;
            foreach (var kv in sells)
            {
                int left = kv.Value;
                foreach (ItemEntity item in player.Inventory.Items.Where(i => i != null && i.Blueprint != null && i.Blueprint.AssetGuid == kv.Key && i.Wielder == null && i.HoldingSlot == null).ToList())
                {
                    if (left <= 0) break;
                    int give = Math.Min(left, item.Count);
                    ItemEntity moved = player.Inventory.Transfer(item, give, stock);
                    if (moved != null) moved.SellTime = now;
                    left -= give; sold += give;
                }
            }
            foreach (var kv in buys)
            {
                int left = kv.Value;
                foreach (ItemEntity item in stock.Items.Where(i => i != null && i.Blueprint != null && i.Blueprint.AssetGuid == kv.Key).ToList())
                {
                    if (left <= 0) break;
                    int take = Math.Min(left, item.Count);
                    ItemEntity moved = stock.Transfer(item, take, player.Inventory);
                    if (moved != null) { moved.SellTime = null; moved.SetVendorIfNull(vendorUnit); }
                    left -= take; bought += take;
                }
            }
            if (money > 0) player.GainMoney(money);
            Log("Trade from " + who + " with " + vendorUnit.CharacterName + ": checked and made; bought " + bought + ", sold " + sold + ", gold " + (money >= 0 ? "+" : "") + money);
            RefreshVendorWindow(vendorUnit);   // the host's own window, if it shows this vendor
            // n-edge E2: tell the trader the deal is made, so its copy stops holding its own figures at the next copy of
            // the host's belongings (sent after this, on the same ordered lane), even when another player's deal moved
            // the gold too. A client of an older build ignores the topic.
            Session.SendGameTo(fromPlayer, "vendor.done", new Dictionary<string, string> { { "player", fromPlayer.ToString(CultureInfo.InvariantCulture) }, { "vendor", HostId(vendorUnit) } });
            SendVendorStock(vendorUnit, "after " + who + "'s deal", true);
        }

        static string VendorItemName(string guid)
        {
            BlueprintItem blueprint = ResourcesLibrary.TryGetBlueprint<BlueprintItem>(guid);
            if (blueprint == null) return guid;
            try { string name = blueprint.Name; if (!string.IsNullOrEmpty(name)) return name; } catch (Exception) { }
            return blueprint.name;
        }

        /// <summary>Host: tell the client why its deal was not made, and send the vendor's list so its copy is put right.</summary>
        void VendorRefuse(int fromPlayer, UnitEntityData vendorUnit, string reason)
        {
            string who = Session.PlayerName(fromPlayer);
            VendorSay("refused|" + fromPlayer, "refused " + who + "'s deal" + (vendorUnit != null ? " with " + vendorUnit.CharacterName : "") + ": " + reason);
            var answer = new Dictionary<string, string> { { "player", fromPlayer.ToString(CultureInfo.InvariantCulture) }, { "reason", reason } };
            if (vendorUnit != null) { answer["vendor"] = HostId(vendorUnit); answer["name"] = vendorUnit.CharacterName; }
            Session.SendGameTo(fromPlayer, "vendor.refused", answer);
            if (vendorUnit != null) SendVendorStock(vendorUnit, "after refusing " + who + "'s deal", true);
        }

        /// <summary>Bot: "vendor-stock [name|nearest]" lists a vendor's goods on this copy (the one traded with if no name;
        /// "nearest": the vendor the bot's buy and sell use, "skip:" when the area has none).</summary>
        string BotVendor(string[] w, Session session)
        {
            if (w[0] != "vendor-stock") return null;
            Game game = Game.Instance;
            string name = w.Length > 1 ? string.Join(" ", w.Skip(1).ToArray()) : "";
            UnitEntityData unit = null;
            if (name == "") { if (game.Vendor.IsTrading) unit = game.Vendor.VendorUnit; }
            else if (name == "nearest")
            {
                // #140: whoever "buy", "sell" and "sell-put" would trade with here, so a script needs no merchant's name.
                string noVendor;
                unit = BotFindVendor(game.Player.MainCharacter.Value, false, out noVendor);
                if (unit == null) return noVendor;
            }
            else
            {
                UnitEntityData me = game.Player.MainCharacter.Value;
                unit = game.State.Units.Where(u => u != null && VendorPart(u) != null && u.CharacterName != null && u.CharacterName.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0)
                    .OrderBy(u => me != null ? (u.Position - me.Position).sqrMagnitude : 0f).FirstOrDefault();
            }
            if (unit == null) return "fail: " + (name == "" ? "not trading and no vendor named" : "no vendor named '" + name + "' here");
            Dictionary<string, int> counts = VendorCounts(unit, true);
            var shown = counts.OrderBy(kv => kv.Key, StringComparer.Ordinal).Take(12).Select(kv => kv.Value + " x " + VendorBlueprintName(kv.Key)).ToArray();
            return "ok: " + unit.CharacterName + " on the " + session.Mode.ToString().ToLowerInvariant() + ": " + counts.Count + " kind(s), " + counts.Values.Sum() + " item(s), fingerprint " + VendorFingerprint(counts)
                + (_vendorPending.ContainsKey(HostId(unit)) ? " (the host's list waits for the buy table)" : "") + (shown.Length > 0 ? "; " + string.Join(", ", shown) + (counts.Count > shown.Length ? ", ..." : "") : "");
        }

        static string VendorBlueprintName(string guid)
        {
            BlueprintItem blueprint = ResourcesLibrary.TryGetBlueprint<BlueprintItem>(guid);
            return blueprint != null ? blueprint.name : guid;
        }
#else
        void OnVendorMessage(string topic, Dictionary<string, string> v, int fromPlayer) { }
        void VendorApplyTrade(Dictionary<string, string> v, int fromPlayer) { }
#endif
        #endregion
    }
}

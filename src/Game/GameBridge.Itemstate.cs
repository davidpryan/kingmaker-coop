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

#if !COOP_STUBS
using Kingmaker.Blueprints.Items.Ecnchantments;
using Kingmaker.Blueprints.Items.Equipment;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "itemstate" part. Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
#if !COOP_STUBS
        #region itemstate
        // ================================================================ itemstate: per-item state of copied items
        //
        // ApplyInventory (party inventory) and StashMatch (shared stash) match items by blueprint and count, and add
        // missing ones as fresh copies (ItemsCollection.Add(blueprint, n) -> new ItemEntity(blueprint)), so state that
        // lives on the item itself was lost or differed between copies. What an ItemEntity carries (checked in the
        // game's code, 2.1.7b):
        // - Charges (public get/set). The constructor sets Charges = BlueprintItemEquipment.Charges when GainAbility and
        //   SpendCharges; SpendCharges(user) lowers it (a stack of potions: count-1 and Charges back to 1); RestoreCharges
        //   resets it on rest only when RestoreChargesOnRest; ItemSetCharges (story action) and Split copy/set it.
        // - IsIdentified (public get, private set): the constructor sets it to IdentifyDC == 0; Identify() sets it.
        // - IsNonRemovable (public get/set): from BlueprintItemEquipment.IsNonRemovable, set later only by the story
        //   action MakeItemNonRemovable.
        // - Enchantments added at run time: every AddEnchantment caller found (ContextActionEnchantWornItem,
        //   ContextActionWeaponEnchantPool, MagicFang.EnchantSlot: with a duration in rounds; BuffEnchantWornItem: for
        //   the life of its buff) is an effect with a MechanicsContext. They are not copied (that would need a context
        //   and would double up with the copied buff or the spell that runs on each copy); they are reported only
        //   (info.items.enchants).
        // - Not copied: SellTime (set by VendorLogic.Deal for the vendor's buy-back list, and Split), Wielder/HoldingSlot
        //   (the equipment sync), stack splits (CanBeMerged ignores charges and identification, so a stack is one
        //   state). ItemEntity has no custom name (Name comes from the blueprint).
        //
        // Host: once a second it lists, per place and item blueprint, the states of the items that differ from a fresh
        // copy (charges != the blueprint's, identified, non-removable != the blueprint's), sorted; the place is "inv"
        // (loose in the party inventory), "<host unit id>#<index in Body.AllSlots>" (worn) or "stash" (Player.SharedStash).
        // It sends "itemstate.list" when that list changed (at most once a second) and every 30 s, and on "itemstate.ask".
        // Client: makes its own items of each place and blueprint carry the same states: exact matches stay, the rest of
        // the host's states go to the remaining items (wrong state first, then default ones), and items left over with a
        // state are set back to a fresh copy's. Identification is only ever added (the game has no public way back).
        // A charge this copy spent itself (AfterSpendCharges, the client's own wand or quick-slot use) is kept for up to
        // 10 s until the host's list for that item changes (the host replayed the use); then, or after the 10 s, the
        // host's figure wins. The client only ever sets the host's figure: it never spends a charge for the host.
        // State check: "items.state" (not a story key) is a fingerprint of the same list.

        const float ItemstateInterval = 1f;
        const float ItemstateResend = 30f;
        const float ItemstateHoldSeconds = 10f;
        const float ItemstateAskInterval = 10f;

        public int ItemstateListsSent, ItemstateListsApplied, ItemstateChanges, ItemstateNotPlaced;
        float _itemstateTimer, _itemstateSentAt = -100f, _itemstateAskedAt = -100f, _itemstateAppliedAt = -100f;
        string _itemstateSentHash = "";
        long _itemstateSentSig;   // host: the change signature of the list last sent (see ItemstateSignature)
        bool _itemstateDue;   // client: apply at the next tick (new list from the host, or the belongings were just matched)
        Dictionary<string, List<string>> _itemstateHost;   // client: the host's latest list (group -> sorted states)
        string _itemstateHostHash = "";
        readonly Dictionary<string, KeyValuePair<float, string>> _itemstateHold = new Dictionary<string, KeyValuePair<float, string>>(); // client: item blueprint -> (until, host's text for it then)
        readonly Dictionary<string, float> _itemstateSaidAt = new Dictionary<string, float>();

        void ItemstateSay(string key, string text)
        {
            float now = Time.realtimeSinceStartup, at;
            if (_itemstateSaidAt.TryGetValue(key, out at) && now - at < 10f) return;
            _itemstateSaidAt[key] = now;
            Log("Co-op: " + text);
        }

        /// <summary>The state of an item that a fresh copy of its blueprint would not have, as "c=..;id=1;nr=.." ("" when none).</summary>
        static string ItemstateOf(ItemEntity item)
        {
            var invariant = CultureInfo.InvariantCulture;
            var parts = new List<string>(3);
            var eq = item.Blueprint as BlueprintItemEquipment;
            if (eq != null && eq.GainAbility && eq.SpendCharges && item.Charges != eq.Charges) parts.Add("c=" + item.Charges.ToString(invariant));
            if (item.Blueprint.IdentifyDC > 0 && item.IsIdentified) parts.Add("id=1");
            bool nonRemovable = eq != null && eq.IsNonRemovable;
            if (item.IsNonRemovable != nonRemovable) parts.Add("nr=" + (item.IsNonRemovable ? "1" : "0"));
            if (FeatureSwitches.On(FeatureSwitches.ItemEnchant)) { string en = Itemenchant.Part(ItemstateExtraEnchants(item)); if (en != "") parts.Add(en); }   // #546
            return string.Join(";", parts.ToArray());
        }

        // ---- #546: enchantments that are not the blueprint's own ride in the item's state text ("en=guid+guid").
        // GUESSED (no game run yet): that ItemEnchantment has a bool IsTemporary (looked up by name; when it is missing every
        // extra enchantment counts as permanent), and that ItemEntity.AddEnchantment(blueprint, context[, duration]) adds one
        // (looked up by name and called through reflection, so a wrong guess logs a line instead of breaking the build).
        // The three lookups are soft on purpose (found by scanning members by name, not by a literal lookup): a wrong guess logs a line and
        // the copy goes on as before. Once a game run shows them right, they can become direct calls and enter the hook list.
        static readonly System.Reflection.PropertyInfo EnchantTempProp = FindProperty(typeof(Kingmaker.Blueprints.Items.Ecnchantments.ItemEnchantment), "IsTemporary");
        static readonly System.Reflection.PropertyInfo EnchantBlueprintProp = FindProperty(typeof(Kingmaker.Blueprints.Items.Ecnchantments.ItemEnchantment), "Blueprint");
        static readonly System.Reflection.MethodInfo ItemAddEnchantMethod = FindMethod(typeof(ItemEntity), "AddEnchantment", 2, 3, false);
        static readonly System.Reflection.MethodInfo TryGetBlueprintMethod = FindMethod(typeof(ResourcesLibrary), "TryGetBlueprint", 1, 1, true);
        static System.Reflection.PropertyInfo FindProperty(Type type, string name)
        {
            foreach (var p in type.GetProperties()) if (p.Name == name) return p;
            return null;
        }
        static System.Reflection.MethodInfo FindMethod(Type type, string name, int minParams, int maxParams, bool generic)
        {
            foreach (var m in type.GetMethods())
            {
                if (m.Name != name || m.IsGenericMethodDefinition != generic) continue;
                int n = m.GetParameters().Length;
                if (n >= minParams && n <= maxParams) return m;
            }
            return null;
        }

        /// <summary>The guids of this item's permanent enchantments that its blueprint does not have (what a vendor, a script or a spell-less crafting added).</summary>
        static List<string> ItemstateExtraEnchants(ItemEntity item)
        {
            List<string> list = null;
            foreach (var e in item.Enchantments)
            {
                if (e == null || e.Blueprint == null || item.Blueprint.Enchantments.Contains(e.Blueprint)) continue;
                if (EnchantTempProp != null && EnchantTempProp.PropertyType == typeof(bool) && (bool)EnchantTempProp.GetValue(e, null)) continue;
                (list ?? (list = new List<string>())).Add(CtEnchantGuid(e));
            }
            return list ?? new List<string>();
        }

        /// <summary>Client: add the host's enchantments this item lacks (the plan is Itemenchant.Plan); the ones only here are listed, never removed.</summary>
        bool ItemstateSetEnchants(ItemEntity item, List<string> want, string key)
        {
            List<string> add, extra;
            Itemenchant.Plan(ItemstateExtraEnchants(item), want, out add, out extra);
            if (add.Count == 0 && extra.Count == 0) return false;
            var added = new List<string>(); var failed = new List<string>();
            foreach (string guid in add)
            {
                try
                {
                    if (ItemAddEnchantMethod == null) { failed.Add(guid); continue; }
                    object bp = null;
                    if (TryGetBlueprintMethod != null && EnchantBlueprintProp != null)
                        bp = TryGetBlueprintMethod.MakeGenericMethod(EnchantBlueprintProp.PropertyType).Invoke(null, new object[] { guid });
                    if (bp == null) { failed.Add(guid); continue; }   // this game has no such blueprint (DLC)
                    var args = new object[ItemAddEnchantMethod.GetParameters().Length];
                    args[0] = bp;
                    if (!Guard.Allow("itemenchant.add", guid)) { failed.Add(guid); continue; }
                    ItemAddEnchantMethod.Invoke(item, args);
                    added.Add(guid);
                }
                catch (Exception ex) { failed.Add(guid); ItemstateSay("enchant-failed-" + key, "could not add an enchantment to " + item.Blueprint.name + ": " + ex.Message); }
            }
            ItemstateEnchantsAdded += added.Count;
            if (failed.Count > 0 && ItemAddEnchantMethod == null) ItemstateSay("enchant-nomethod", "ItemEntity.AddEnchantment was not found (game version?): item enchantments are not copied (#546)");
            if (added.Count > 0 || failed.Count > 0 || extra.Count > 0) ItemstateSay("enchant-" + key, Itemenchant.Say(item.Blueprint.name, added, extra, failed));
            return added.Count > 0;
        }
        int ItemstateEnchantsAdded;

        /// <summary>True when the item has no state a fresh copy would lack (what ItemstateOf == "" says), without making a string.</summary>
        static bool ItemstateIsDefault(ItemEntity item)
        {
            var eq = item.Blueprint as BlueprintItemEquipment;
            if (eq != null && eq.GainAbility && eq.SpendCharges && item.Charges != eq.Charges) return false;
            if (item.Blueprint.IdentifyDC > 0 && item.IsIdentified) return false;
            bool nonRemovable = eq != null && eq.IsNonRemovable;
            if (item.IsNonRemovable != nonRemovable) return false;
            return !FeatureSwitches.On(FeatureSwitches.ItemEnchant) || ItemstateExtraEnchants(item).Count == 0;   // #546
        }

        /// <summary>
        /// Host, once a second: a change signature of what ItemstateLists would list (place, blueprint, state of every item
        /// with a state), made without building the groups, the lists or any text for the items that are in their default
        /// state, which is nearly all of them. Only when it differs from the last one sent does the full list get built.
        /// </summary>
        long ItemstateSignature()
        {
            var sum = new Sigsum();
            Dictionary<ItemSlot, string> slotNames = null;
            Player player = Game.Instance.Player;
            ItemstateSignatureOf(ref sum, player.Inventory, ref slotNames, false);
            ItemsCollection table = ItemstateSellTable();
            if (table != null) ItemstateSignatureOf(ref sum, table, ref slotNames, false);   // sell-table: the same items as ItemstateGroups
            if (player.SharedStash != null) ItemstateSignatureOf(ref sum, player.SharedStash, ref slotNames, true);
            return sum.Value;
        }

        void ItemstateSignatureOf(ref Sigsum sum, ItemsCollection c, ref Dictionary<ItemSlot, string> slotNames, bool stash)
        {
            foreach (ItemEntity item in c.Items)
            {
                if (item == null || item.Blueprint == null || ItemstateIsDefault(item)) continue;
                string place = "stash";
                if (!stash)
                {
                    if (slotNames == null) slotNames = new Dictionary<ItemSlot, string>();
                    place = ItemstatePlace(item, slotNames);
                    if (place == null) continue;
                }
                Flagsig.AddItemState(ref sum, place, item.Blueprint.AssetGuid, ItemstateOf(item));
            }
        }

        /// <summary>Where an item is: "inv" (loose), "&lt;host unit id&gt;#&lt;slot index&gt;" (worn), "stash"; null when worn by a unit not found.</summary>
        string ItemstatePlace(ItemEntity item, Dictionary<ItemSlot, string> slotNames)
        {
            ItemSlot slot = item.HoldingSlot;
            if (slot == null) return "inv";
            string name;
            if (slotNames.TryGetValue(slot, out name)) return name;
            name = null;
            UnitEntityData unit = slot.Owner != null ? slot.Owner.Unit : null;
            if (unit != null)
            {
                int i = 0;
                foreach (ItemSlot s in unit.Body.AllSlots)
                {
                    if (ReferenceEquals(s, slot)) { name = HostId(unit) + "#" + i.ToString(CultureInfo.InvariantCulture); break; }
                    i++;
                }
            }
            slotNames[slot] = name;
            return name;
        }

        /// <summary>Full suite 2026-12-09 (sell-table): the items on this copy's sell table while the vendor window trades
        /// (VendorLogic.ItemsForSell), else null. They stay the party's until the deal (SelltableCountInto counts them for
        /// the inventory), so their states count as loose items ("inv"): before, an identified or charged item put on one
        /// copy's table left that copy's items.state only.</summary>
        static ItemsCollection ItemstateSellTable()
        {
            try
            {
                VendorLogic trade = Game.Instance.Vendor;
                return trade != null && trade.IsTrading ? trade.ItemsForSell : null;
            }
            catch (Exception) { return null; }
        }

        /// <summary>Every item of the party inventory, the sell table and the shared stash, by group "place|blueprint".</summary>
        Dictionary<string, List<ItemEntity>> ItemstateGroups()
        {
            var groups = new Dictionary<string, List<ItemEntity>>(StringComparer.Ordinal);
            var slotNames = new Dictionary<ItemSlot, string>();
            Player player = Game.Instance.Player;
            ItemstateCollect(groups, player.Inventory, slotNames, false);
            ItemsCollection table = ItemstateSellTable();
            if (table != null) ItemstateCollect(groups, table, slotNames, false);   // HoldingSlot null: "inv"
            if (player.SharedStash != null) ItemstateCollect(groups, player.SharedStash, slotNames, true);
            return groups;
        }

        void ItemstateCollect(Dictionary<string, List<ItemEntity>> groups, ItemsCollection c, Dictionary<ItemSlot, string> slotNames, bool stash)
        {
            foreach (ItemEntity item in c.Items)
            {
                if (item == null || item.Blueprint == null) continue;
                string place = stash ? "stash" : ItemstatePlace(item, slotNames);
                if (place == null) continue;
                string key = place + "|" + item.Blueprint.AssetGuid;
                List<ItemEntity> list;
                if (!groups.TryGetValue(key, out list)) groups[key] = list = new List<ItemEntity>();
                list.Add(item);
            }
        }

        /// <summary>Per group, the sorted states that differ from a fresh copy (groups without any are left out).</summary>
        static Dictionary<string, List<string>> ItemstateLists(Dictionary<string, List<ItemEntity>> groups)
        {
            var lists = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var kv in groups)
            {
                List<string> states = null;
                foreach (ItemEntity item in kv.Value)
                {
                    string s = ItemstateOf(item);
                    if (s != "") (states ?? (states = new List<string>())).Add(s);
                }
                if (states == null) continue;
                states.Sort(StringComparer.Ordinal);
                lists[kv.Key] = states;
            }
            return lists;
        }

        static string ItemstateHash(Dictionary<string, List<string>> lists)
        {
            int n = lists.Values.Sum(l => l.Count);
            return n.ToString(CultureInfo.InvariantCulture) + ":" + Fingerprint(lists.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + string.Join("/", kv.Value.ToArray())));
        }

        static string ItemstateGuid(string group) { int bar = group.LastIndexOf('|'); return bar < 0 ? group : group.Substring(bar + 1); }

        /// <summary>Per item blueprint, every state over all places, sorted, as one string.</summary>
        static Dictionary<string, string> ItemstateAllStates(Dictionary<string, List<string>> lists)
        {
            var per = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var kv in lists)
            {
                string guid = ItemstateGuid(kv.Key);
                List<string> all;
                if (!per.TryGetValue(guid, out all)) per[guid] = all = new List<string>();
                all.AddRange(kv.Value);
            }
            var text = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var kv in per) { kv.Value.Sort(StringComparer.Ordinal); text[kv.Key] = string.Join("/", kv.Value.ToArray()); }
            return text;
        }

        /// <summary>The host's text for one item blueprint, over every place (for the spend hold).</summary>
        string ItemstateHostText(string guid)
        {
            if (_itemstateHost == null) return "";
            return string.Join(" ", _itemstateHost.Where(kv => ItemstateGuid(kv.Key) == guid).OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => kv.Key + "=" + string.Join("/", kv.Value.ToArray())).ToArray());
        }

        /// <summary>
        /// Digest: items.state (checked, not a story key) and info.items.enchants (report only: enchantments that are
        /// not the blueprint's, which come from spells and buffs on each copy and are not copied).
        /// </summary>
        void ItemstateDigestKeys(Dictionary<string, string> d)
        {
            // The digest is read every few seconds on each copy and nearly always finds the same items: the two values
            // are made again only when the signature of what they read (states, extra enchantments, the host's list the
            // client merges in) changed. The signature itself makes no strings for items with nothing to report.
            long states, enchants;
            ItemstateDigestSignature(out states, out enchants);
            object host = Session != null && Session.Mode == SessionMode.Client ? _itemstateHost : null;
            if (_itemstateDigestStates != states || _itemstateDigestEnchants != enchants || !ReferenceEquals(_itemstateDigestHost, host) || _itemstateDigestState == null)
            {
                ItemstateDigestBuild(out _itemstateDigestState, out _itemstateDigestEnchantText);
                _itemstateDigestStates = states; _itemstateDigestEnchants = enchants; _itemstateDigestHost = host;
            }
            d["items.state"] = _itemstateDigestState;
            d["info.items.enchants"] = _itemstateDigestEnchantText;
        }

        long _itemstateDigestStates, _itemstateDigestEnchants;
        object _itemstateDigestHost;
        string _itemstateDigestState, _itemstateDigestEnchantText;

        /// <summary>One pass over the party inventory and the stash: the item-state signature and the signature of the enchantments that are not the blueprint's.</summary>
        void ItemstateDigestSignature(out long states, out long enchants)
        {
            var stateSum = new Sigsum(); var enchantSum = new Sigsum();
            Dictionary<ItemSlot, string> slotNames = null;
            Player player = Game.Instance.Player;
            ItemstateDigestSignatureOf(ref stateSum, ref enchantSum, player.Inventory, ref slotNames, false);
            if (player.SharedStash != null) ItemstateDigestSignatureOf(ref stateSum, ref enchantSum, player.SharedStash, ref slotNames, true);
            states = stateSum.Value; enchants = enchantSum.Value;
        }

        void ItemstateDigestSignatureOf(ref Sigsum stateSum, ref Sigsum enchantSum, ItemsCollection c, ref Dictionary<ItemSlot, string> slotNames, bool stash)
        {
            foreach (ItemEntity item in c.Items)
            {
                if (item == null || item.Blueprint == null) continue;
                bool isDefault = ItemstateIsDefault(item);
                bool anyEnchant = false;
                foreach (var e in item.Enchantments)
                    if (e != null && e.Blueprint != null && !item.Blueprint.Enchantments.Contains(e.Blueprint)) { anyEnchant = true; break; }
                if (isDefault && !anyEnchant) continue;
                string place = "stash";
                if (!stash)
                {
                    if (slotNames == null) slotNames = new Dictionary<ItemSlot, string>();
                    place = ItemstatePlace(item, slotNames);
                    if (place == null) continue;
                }
                string guid = item.Blueprint.AssetGuid;
                if (!isDefault) Flagsig.AddItemState(ref stateSum, place, guid, ItemstateOf(item));
                if (anyEnchant)
                    foreach (var e in item.Enchantments)
                        if (e != null && e.Blueprint != null && !item.Blueprint.Enchantments.Contains(e.Blueprint))
                            Flagsig.AddItemState(ref enchantSum, place, guid, CtEnchantGuid(e));
            }
        }

        /// <summary>The full texts of items.state and info.items.enchants (what the digest held before the signature).</summary>
        void ItemstateDigestBuild(out string stateText, out string enchantText)
        {
            Dictionary<string, List<ItemEntity>> groups = ItemstateGroups();
            Dictionary<string, List<string>> lists = ItemstateLists(groups);
            if (Session != null && Session.Mode == SessionMode.Client && _itemstateHost != null)
                foreach (var kv in _itemstateHost)   // items this game has no blueprint for (DLC): count as matching, as items.* do
                    if (!lists.ContainsKey(kv.Key) && ResourcesLibrary.TryGetBlueprint<BlueprintItem>(ItemstateGuid(kv.Key)) == null) lists[kv.Key] = kv.Value;
            stateText = ItemstateHash(lists);

            var enchants = new List<string>();
            foreach (var kv in groups)
                foreach (ItemEntity item in kv.Value)
                {
                    var extra = item.Enchantments.Where(e => e != null && e.Blueprint != null && !item.Blueprint.Enchantments.Contains(e.Blueprint))
                        .Select(new Func<Kingmaker.Blueprints.Items.Ecnchantments.ItemEnchantment, string>(CtEnchantGuid)).OrderBy(x => x, StringComparer.Ordinal).ToArray();
                    if (extra.Length > 0) enchants.Add(kv.Key + "=" + string.Join("+", extra));
                }
            enchants.Sort(StringComparer.Ordinal);
            enchantText = enchants.Count.ToString(CultureInfo.InvariantCulture) + ":" + Fingerprint(enchants);
        }

        /// <summary>Host: the list as a game message.</summary>
        Dictionary<string, string> ItemstateMessage(Dictionary<string, List<string>> lists, string hash)
        {
            var v = new Dictionary<string, string> { { "h", hash }, { "n", lists.Count.ToString(CultureInfo.InvariantCulture) } };
            foreach (var kv in lists) v["g:" + kv.Key] = string.Join("/", kv.Value.ToArray());
            return v;
        }

        void ItemstateSend(string why)
        {
            Dictionary<string, List<string>> lists = ItemstateLists(ItemstateGroups());
            string hash = ItemstateHash(lists);
            Dictionary<string, string> v = ItemstateMessage(lists, hash);
            if (lists.Count > 300) SendBulk("itemstate.list", v); else Session.SendGame("itemstate.list", v);
            _itemstateSentHash = hash;
            _itemstateSentSig = ItemstateSignature();
            _itemstateSentAt = Time.realtimeSinceStartup;
            ItemstateListsSent++;
            if (ItemstateListsSent == 1 || why != "changed") Log("Co-op: item states sent (" + why + "): " + lists.Values.Sum(l => l.Count) + " item(s) in " + lists.Count + " group(s)");
        }

        int _itemstateArrivals = -1;   // host: Session.Arrivals at the last send

        void ItemstateTick(float dt)
        {
            if (Session == null || Session.Mode == SessionMode.Offline) { _itemstateHost = null; _itemstateHold.Clear(); return; }
            _itemstateTimer += dt;
            if (Session.Mode == SessionMode.Host)
            {
                _itemstateHost = null; _itemstateHold.Clear();
                if (!InGame || Session.PlayerCount < 2 || _itemstateTimer < ItemstateInterval) return;
                _itemstateTimer = 0;
                float now = Time.realtimeSinceStartup;
                if (Session.ResendPoint != _itemstateArrivals) { _itemstateArrivals = Session.ResendPoint; ItemstateSend("arrival"); }   // lesson 8: a third or fourth player at once
                else if (ItemstateSignature() != _itemstateSentSig) ItemstateSend("changed");
                else if (now - _itemstateSentAt >= ItemstateResend) ItemstateSend("repeat");
                return;
            }
            if (Session.Mode != SessionMode.Client || !Session.Welcomed || !InGame || !FeatureSwitches.On(FeatureSwitches.ItemState))
            {
                // Loading (or not joined), or switched off (switches: nothing applied; asked again when it is on): the host's list may be for items this copy no longer has; ask again after.
                _itemstateHost = null; _itemstateHold.Clear(); _itemstateAskedAt = -100f;
                return;
            }
            float t = Time.realtimeSinceStartup;
            if (_itemstateHost == null)
            {
                if (t - _itemstateAskedAt >= ItemstateAskInterval) { _itemstateAskedAt = t; Session.SendGame("itemstate.ask", new Dictionary<string, string>()); }
                return;
            }
            if (_itemstateTimer < ItemstateInterval && !(_itemstateDue && t - _itemstateAppliedAt >= ItemstateInterval)) return;
            _itemstateTimer = 0;
            _itemstateDue = false;
            ItemstateApply();
        }

        /// <summary>Client, end of ApplyInventory and of a stash match: the items may have changed, apply at the next tick.</summary>
        void ItemstateAfterMatch() { if (_itemstateHost != null) _itemstateDue = true; }

        /// <summary>Client, after its own ItemEntity.SpendCharges in the party inventory: keep this copy's figure until the host replays it.</summary>
        void ItemstateNoteSpent(ItemEntity item)
        {
            string guid = item.Blueprint.AssetGuid;
            _itemstateHold[guid] = new KeyValuePair<float, string>(Time.realtimeSinceStartup + ItemstateHoldSeconds, ItemstateHostText(guid));
        }

        /// <summary>True while this copy's own spend of this item waits for the host (the host's list for it has not changed since).</summary>
        bool ItemstateHeld(string guid)
        {
            KeyValuePair<float, string> hold;
            if (!_itemstateHold.TryGetValue(guid, out hold)) return false;
            if (Time.realtimeSinceStartup > hold.Key)
            {
                _itemstateHold.Remove(guid);
                ItemstateSay("hold-over-" + guid, "the host's charges for an item this player used did not change within " + ItemstateHoldSeconds + " s; the host's figure wins (" + guid + ")");
                return false;
            }
            if (ItemstateHostText(guid) != hold.Value) { _itemstateHold.Remove(guid); return false; }
            return true;
        }

        void ItemstateApply()
        {
            if (_itemstateHost == null) return;
            _itemstateAppliedAt = Time.realtimeSinceStartup;
            Dictionary<string, List<ItemEntity>> groups = ItemstateGroups();
            int changed = 0, notPlaced = 0;
            var keys = new HashSet<string>(groups.Keys, StringComparer.Ordinal);
            keys.UnionWith(_itemstateHost.Keys);
            // An item blueprint whose states are the same here and on the host, only in other places (an item the
            // equipment sync has not moved into its slot yet), is left alone: the move brings the state along.
            Dictionary<string, string> mineAll = ItemstateAllStates(ItemstateLists(groups)), hostAll = ItemstateAllStates(_itemstateHost);
            var samePerItem = new HashSet<string>(StringComparer.Ordinal);
            foreach (string guid in keys.Select(ItemstateGuid).Distinct())
            {
                string m, h;
                mineAll.TryGetValue(guid, out m); hostAll.TryGetValue(guid, out h);
                if ((m ?? "") == (h ?? "")) { samePerItem.Add(guid); _itemstateHold.Remove(guid); }   // the host agrees: nothing held any more
            }
            foreach (string key in keys)
            {
                List<string> want;
                if (!_itemstateHost.TryGetValue(key, out want)) want = new List<string>();
                List<ItemEntity> items;
                if (!groups.TryGetValue(key, out items)) items = new List<ItemEntity>();
                string guid = ItemstateGuid(key);
                if (samePerItem.Contains(guid)) continue;
                if (items.Count == 0) continue;   // not here (yet): the belongings or equipment sync brings it, then this runs again
                if (ItemstateHeld(guid)) continue;
                int missing;
                changed += ItemstateMatchGroup(key, items, want, out missing);
                notPlaced += missing;
            }
            ItemstateChanges += changed;
            ItemstateNotPlaced = notPlaced;
            if (changed > 0) ItemstateListsApplied++;
        }

        /// <summary>Make these items (one place, one blueprint) carry the host's states. Returns how many items were changed.</summary>
        int ItemstateMatchGroup(string key, List<ItemEntity> items, List<string> want, out int notPlaced)
        {
            notPlaced = 0;
            var have = items.Select(i => new KeyValuePair<ItemEntity, string>(i, ItemstateOf(i))).ToList();
            var left = new List<string>(want);
            var free = new List<KeyValuePair<ItemEntity, string>>();
            foreach (var h in have)
            {
                if (h.Value != "" && left.Remove(h.Value)) continue;   // already as on the host
                free.Add(h);
            }
            if (left.Count == 0 && free.All(f => f.Value == "")) return 0;
            if (!Guard.Allow("itemstate.fix", ItemstateGuid(key))) return 0;
            // Items with a wrong state first, then fresh ones; each in a stable order.
            free = free.OrderBy(f => f.Value == "" ? 1 : 0).ThenBy(f => f.Value, StringComparer.Ordinal).ThenBy(f => f.Key.InventorySlotIndex).ToList();
            int changed = 0;
            for (int i = 0; i < free.Count; i++)
            {
                string target = i < left.Count ? left[i] : "";
                if (free[i].Value == target) continue;
                if (ItemstateSet(free[i].Key, target, key)) changed++;
            }
            if (left.Count > free.Count)
            {
                notPlaced = left.Count - free.Count;
                ItemstateSay("short-" + key, notPlaced + " item state(s) of " + items[0].Blueprint.name + " (" + key + ") not placed: fewer separate items or stacks here than on the host");
            }
            return changed;
        }

        /// <summary>Give one item the state "c=..;id=1;nr=.." ("" = a fresh copy's). True when anything changed.</summary>
        bool ItemstateSet(ItemEntity item, string state, string key)
        {
            int charges = int.MinValue;
            bool identified = false;
            bool? nonRemovable = null;
            foreach (string part in state.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (part.StartsWith("c=", StringComparison.Ordinal)) int.TryParse(part.Substring(2), NumberStyles.Integer, CultureInfo.InvariantCulture, out charges);
                else if (part == "id=1") identified = true;
                else if (part.StartsWith("nr=", StringComparison.Ordinal)) nonRemovable = part == "nr=1";
            }
            List<string> wantEnchants = FeatureSwitches.On(FeatureSwitches.ItemEnchant) ? Itemenchant.Parse(state) : null;
            var eq = item.Blueprint as BlueprintItemEquipment;
            var notes = new List<string>();
            try
            {
                if (eq != null && eq.GainAbility && eq.SpendCharges)
                {
                    int to = charges == int.MinValue ? eq.Charges : charges;
                    if (item.Charges != to) { notes.Add("charges " + item.Charges + " -> " + to); item.Charges = to; }
                }
                if (item.Blueprint.IdentifyDC > 0 && identified != item.IsIdentified)
                {
                    if (identified) { item.Identify(); notes.Add("identified"); }
                    else ItemstateSay("unidentify-" + key, item.Blueprint.name + " is identified here but not on the host; left identified (the game has no way back)");
                }
                bool nr = nonRemovable ?? (eq != null && eq.IsNonRemovable);
                if (item.IsNonRemovable != nr) { notes.Add("non-removable " + (nr ? "on" : "off")); item.IsNonRemovable = nr; }
                if (wantEnchants != null && ItemstateSetEnchants(item, wantEnchants, key)) notes.Add("enchantments");   // #546
            }
            catch (Exception ex) { ItemstateSay("set-failed-" + key, "could not set the state of " + item.Blueprint.name + ": " + ex.Message); return false; }
            if (notes.Count == 0) return false;
            ItemstateSay("set-" + key, item.Blueprint.name + " (" + key + ") matched to the host: " + string.Join(", ", notes.ToArray()));
            return true;
        }

        bool OnItemstateMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (!topic.StartsWith("itemstate.", StringComparison.Ordinal)) return false;
            if (topic == "itemstate.ask")
            {
                if (Session.Mode == SessionMode.Host && InGame) ItemstateSend("asked by player " + fromPlayer);
                return true;
            }
            if (topic == "itemstate.list" && Session.Mode == SessionMode.Client && FeatureSwitches.On(FeatureSwitches.ItemState))
            {
                var lists = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                foreach (var kv in v)
                {
                    if (!kv.Key.StartsWith("g:", StringComparison.Ordinal) || kv.Value == "") continue;
                    var states = kv.Value.Split('/').Where(s => s != "").ToList();
                    states.Sort(StringComparer.Ordinal);
                    lists[kv.Key.Substring(2)] = states;
                }
                _itemstateHost = lists;
                _itemstateHostHash = Value(v, "h");
                _itemstateDue = true;
            }
            return true;
        }

        /// <summary>
        /// Client: the groups whose states differ from the host's last list, as "place|item name: host=a/b here=c" (run C,
        /// 2026-12-07: a failed state check said only "items.state: host=3:.. here=4:.."). On the host: its own list.
        /// </summary>
        string ItemstateDiffText()
        {
            Dictionary<string, List<ItemEntity>> groups = ItemstateGroups();
            Dictionary<string, List<string>> mine = ItemstateLists(groups);
            Func<string, string> name = key =>
            {
                List<ItemEntity> items;
                if (groups.TryGetValue(key, out items) && items.Count > 0) return key.Substring(0, key.LastIndexOf('|') + 1) + items[0].Blueprint.name;
                BlueprintItem bp = ResourcesLibrary.TryGetBlueprint<BlueprintItem>(ItemstateGuid(key));
                return bp != null ? key.Substring(0, key.LastIndexOf('|') + 1) + bp.name : key;
            };
            if (Session == null || Session.Mode != SessionMode.Client || _itemstateHost == null)
                return mine.Count + " group(s) with a state here: " + string.Join(", ", mine.OrderBy(kv => kv.Key, StringComparer.Ordinal).Take(12).Select(kv => name(kv.Key) + "=" + string.Join("/", kv.Value.ToArray())).ToArray());
            var lines = new List<string>();
            foreach (string key in mine.Keys.Union(_itemstateHost.Keys).OrderBy(k => k, StringComparer.Ordinal))
            {
                List<string> h, m;
                _itemstateHost.TryGetValue(key, out h); mine.TryGetValue(key, out m);
                string hs = h == null ? "-" : string.Join("/", h.ToArray()), ms = m == null ? "-" : string.Join("/", m.ToArray());
                if (hs != ms) lines.Add(name(key) + ": host=" + hs + " here=" + ms);
            }
            return lines.Count == 0 ? "no group differs from the host's last list" : lines.Count + " group(s) differ: " + string.Join("; ", lines.Take(12).ToArray()) + (lines.Count > 12 ? "; ..." : "")
                + "; identification rolls stopped here while applying the host's changes: " + IdentifyRollsDuringRemote;
        }

        /// <summary>
        /// Bot actions of thread "itemstate" (null when the words are not one of them):
        ///   itemstate-diff                           client: the groups that differ from the host's last list, by name
        ///   itemstate-stats                          lists sent/applied, items changed, states not placed, both hashes
        ///   itemstate-expect-same                    client: fails unless this copy's items.state equals the host's last list
        ///   itemstate-charges &lt;name part&gt; [N]       charges of the party's items named like that; with N, sets the first one
        ///   itemstate-expect-charges &lt;name part&gt; N  fails unless the first such item has N charges
        /// </summary>
        string BotItemstate(string[] w)
        {
            if (w.Length == 0 || !w[0].StartsWith("itemstate-", StringComparison.Ordinal)) return null;
            var d = new Dictionary<string, string>();
            ItemstateDigestKeys(d);
            string here = d["items.state"];
            string stats = "lists sent " + ItemstateListsSent + ", applied " + ItemstateListsApplied + ", items changed " + ItemstateChanges + ", not placed " + ItemstateNotPlaced
                + ", held " + _itemstateHold.Count + ", enchantments added " + ItemstateEnchantsAdded + ", items.state here " + here + (Session != null && Session.Mode == SessionMode.Client ? ", host's list " + (_itemstateHost == null ? "(none yet)" : _itemstateHostHash) : "");
            if (w[0] == "itemstate-stats") return "ok: " + stats;
            if (w[0] == "itemstate-diff") return "ok: " + ItemstateDiffText();
            if (w[0] == "itemstate-expect-same")
            {
                if (Session == null || Session.Mode != SessionMode.Client) return "fail: itemstate-expect-same is for a client";
                if (_itemstateHost == null) return "fail: no list from the host yet; " + stats;
                return (here == _itemstateHostHash ? "ok: " : "fail: item states differ from the host's; ") + stats;
            }
            if ((w[0] == "itemstate-charges" || w[0] == "itemstate-expect-charges") && w.Length > 1)
            {
                var found = Game.Instance.Player.Inventory.Items.Where(i => i != null && i.Blueprint != null && i.IsSpendCharges
                    && i.Blueprint.name.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0).OrderBy(i => i.Blueprint.name, StringComparer.Ordinal).ThenBy(i => i.InventorySlotIndex).ToList();
                if (found.Count == 0) return "skip: no item that spends charges named like '" + w[1] + "' in the party inventory";
                string list = string.Join(", ", found.Take(8).Select(i => i.Blueprint.name + "=" + i.Charges + (i.HoldingSlot != null ? " (worn)" : "")).ToArray());
                int n;
                if (w.Length > 2 && int.TryParse(w[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                {
                    if (w[0] == "itemstate-expect-charges") return (found[0].Charges == n ? "ok: " : "fail: expected " + n + " charges; ") + list;
                    found[0].Charges = n;
                    return "ok: " + found[0].Blueprint.name + " set to " + n + " charges here; " + list;
                }
                if (w[0] == "itemstate-expect-charges") return "fail: itemstate-expect-charges <name part> <N>";
                return "ok: " + list;
            }
            if ((w[0] == "itemstate-enchants" || w[0] == "itemstate-expect-enchants" || w[0] == "itemstate-enchant-add") && w.Length > 1)
            {
                var items = Game.Instance.Player.Inventory.Items.Where(i => i != null && i.Blueprint != null && i.Blueprint.name.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0)
                    .OrderBy(i => i.Blueprint.name, StringComparer.Ordinal).ThenBy(i => i.InventorySlotIndex).ToList();
                if (items.Count == 0) return "skip: no item named like '" + w[1] + "' in the party inventory";
                if (!FeatureSwitches.On(FeatureSwitches.ItemEnchant)) return "skip: switch itemenchant is off here";
                string listed = string.Join(", ", items.Take(6).Select(i => i.Blueprint.name + "=[" + string.Join("+", ItemstateExtraEnchants(i).ToArray()) + "]").ToArray());
                int n;
                if (w[0] == "itemstate-expect-enchants" && w.Length > 2 && int.TryParse(w[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                    return (ItemstateExtraEnchants(items[0]).Count == n ? "ok: " : "fail: expected " + n + " extra enchantments on the first; ") + listed + "; added here " + ItemstateEnchantsAdded;
                if (w[0] == "itemstate-enchant-add" && w.Length > 2)
                {
                    // Host test helper: give the first item named w[1] the first enchantment (of its blueprint) of the first item named w[2].
                    var src = Game.Instance.Player.Inventory.Items.FirstOrDefault(i => i != null && i.Blueprint != null && i.Blueprint.name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) >= 0 && i.Blueprint.Enchantments.Any());
                    if (src == null) return "skip: no item named like '" + w[2] + "' with an enchantment to borrow";
                    string borrowed = src.Blueprint.Enchantments.First().AssetGuid;
                    var have = ItemstateExtraEnchants(items[0]);
                    if (have.Contains(borrowed)) return "ok: already there; " + listed;
                    if (!ItemstateSetEnchants(items[0], have.Concat(new[] { borrowed }).ToList(), "bot")) return "fail: could not add " + borrowed + " (see the log); " + listed;
                    return "ok: added " + borrowed + " to " + items[0].Blueprint.name + "; " + listed;
                }
                return "ok: " + listed;
            }
            return "fail: unknown action '" + w[0] + "'";
        }
        #endregion
#else
        void ItemstateDigestKeys(Dictionary<string, string> d) { }
        void ItemstateTick(float dt) { }
        void ItemstateAfterMatch() { }
        void ItemstateNoteSpent(ItemEntity item) { }
        bool OnItemstateMessage(string topic, Dictionary<string, string> v, int fromPlayer) { return false; }
        string BotItemstate(string[] w) { return null; }
#endif
    }
}

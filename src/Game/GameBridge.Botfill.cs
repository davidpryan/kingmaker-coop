#if !COOP_STUBS
using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using Kingmaker.View.MapObjects;
using KingmakerCoop.Net;
using UnityEngine;
using CultureInfo = System.Globalization.CultureInfo;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botfill" part (issue #142). Test bot only; nothing here runs for players.
    //
    // The early test save has no container with anything in it, so loot-chest, lootwin, stash-put and the
    // "host is the truth for what a container holds" path (loot.ask / loot.contents) were skipped in every game run.
    //
    // Bot action, done on the copy it is sent to (host or client; sending it to one copy only makes the copies
    // differ on purpose):
    //   fill-container [near <member>] [<item name|guid|cheapest|dearest> [n]]...
    //     Container: the nearest LootComponent within 40 m of the member (default member 0) whose Loot is not the
    //     shared stash, also an empty one. With no item named: 2 x the cheapest and 1 x the dearest loose item kind
    //     of the party inventory (by cost, then guid: the same choice on every copy that holds the same inventory;
    //     with no loose item, any item of the party inventory serves as the model). Nothing leaves the inventory:
    //     new items of those blueprints are made in the container (ItemsCollection.Add(BlueprintItem, int)).
    //     When no container stands within 40 m: on the host a loot bag (DroppedLoot) is made at the member's position the way
    //     ItemsCollection.DropItem makes one (EntityCreator.SpawnEntityView(Prefabs.DroppedLootBag, ...), Loot = new
    //     ItemsCollection, IsDroppedByPlayer = true; IL 2.1.7b, nothing leaves the inventory) and filled; the lootwin part
    //     announces it and the joined copies make it with the host's contents. On a joined copy the action adds nothing to
    //     such a bag and answers "skip: ..." when the bag has not arrived yet. Answers "skip: ..." otherwise.
    //
    // Emptied containers (IL of 2.1.7b read, nothing run): a container that is destroyed when empty is gone and
    // cannot be filled. One that is only switched off when empty has InteractionComponent.Enabled == false (the
    // component's own flag, not Unity's); LootComponent.HandleItemsAdded sets Enabled = true again when items are
    // added to its Loot. This action makes the same call itself after adding, in case that handler is not listening.
    //
    // Game members used (2.1.7b, from the member lists): LootComponent.Loot (ItemsCollection, get/set; the shared
    // stash when the container has no loot of its own), InteractionComponent.Enabled (get/set), .MapObject;
    // ItemsCollection.Add(BlueprintItem, int); ItemEntity.HoldingSlot; BlueprintItem.Cost;
    // ResourcesLibrary.GetBlueprints<BlueprintItem>() / TryGetBlueprint<BlueprintItem>(guid). No hook, no lookup.
    public partial class GameBridge
    {
#if !COOP_STUBS
        /// <summary>Bot action of this part; null when the words are not it.</summary>
        string BotfillAction(string[] w, Session session)
        {
            if (w[0] != "fill-container") return null;
            Game game = Game.Instance;
            var inv = CultureInfo.InvariantCulture;
            string near = "0";
            int at = 1;
            if (w.Length > 2 && w[1] == "near") { near = w[2]; at = 3; }
            else if (w.Length == 2 && w[1] == "near") return "fail: fill-container [near <member>] [<item name|guid|cheapest|dearest> [n]]...";
            UnitEntityData unit = BotUnit(near);
            if (unit == null) return "fail: no party member '" + near + "'";

            // what to put in
            var wanted = new List<KeyValuePair<BlueprintItem, int>>();
            for (int i = at; i < w.Length; i++)
            {
                string why;
                BlueprintItem bp = BotfillLib.Item(w[i], out why);
                if (bp == null) return why;
                int n = 1, parsed;
                if (i + 1 < w.Length && int.TryParse(w[i + 1], System.Globalization.NumberStyles.Integer, inv, out parsed))
                {
                    if (parsed < 1 || parsed > 999) return "fail: a count must be 1 to 999";
                    n = parsed; i++;
                }
                wanted.Add(new KeyValuePair<BlueprintItem, int>(bp, n));
            }
            if (wanted.Count == 0)
            {
                string why;
                BlueprintItem cheap = BotfillLib.Item("cheapest", out why);
                if (cheap == null) return why;
                BlueprintItem dear = BotfillLib.Item("dearest", out why);
                wanted.Add(new KeyValuePair<BlueprintItem, int>(cheap, 2));
                if (dear != null && dear != cheap) wanted.Add(new KeyValuePair<BlueprintItem, int>(dear, 1));
            }

            // where
            LootComponent best = null;
            float bestDistance = 40f;
            int switchedOff = 0;
            foreach (LootComponent chest in UnityEngine.Object.FindObjectsOfType<LootComponent>())
            {
                if (chest == null || !chest.isActiveAndEnabled || chest.MapObject == null) continue;
                ItemsCollection loot = chest.Loot;
                if (loot == null || loot == game.Player.SharedStash) continue;
                float distance = Vector3.Distance(chest.transform.position, unit.Position);
                if (distance > 40f) continue;
                if (!chest.Enabled) switchedOff++;
                if (distance <= bestDistance) { best = chest; bestDistance = distance; }
            }
            bool madeBag = false;
            if (best == null)
            {
                // No container at all (the soak fixture's area has none). Host only: make a bag the way ItemsCollection.DropItem
                // makes one, without taking anything from the inventory. The lootwin part announces it to the joined copies
                // ("lootwin.bag", with its contents) and they make it under the host's id. A joined copy must not make one
                // (its own id, its own contents: a test edit that looks like a legal action).
                string none = "no container (not even an empty one) within 40 m of " + unit.CharacterName + "; containers that are destroyed when emptied are gone";
                if (session.Mode == SessionMode.Client)
                    return "skip: " + none + "; a joined copy makes no bag, the host's bag comes through the loot sync (put a wait after the host's fill-container)";
                if (session.Mode != SessionMode.Host) return "skip: " + none;
                string made;
                best = BotfillMakeBag(unit, game, out made);
                if (best == null) return "skip: " + none + "; " + made;
                madeBag = true;
                bestDistance = Vector3.Distance(best.transform.position, unit.Position);
            }
            // A bag the host made reaches a joined copy with the host's contents; adding the same here would make the copies differ.
            if (session.Mode == SessionMode.Client && best.GetComponent<DroppedLoot>() != null)
                return "ok: " + best.name + " id " + InteractionTag(best) + " is the host's loot bag (" + best.Loot.Items.Count + " stack(s), print " + LootPrint(StashCounts(best.Loot)) + "); nothing added on this copy";

            bool wasOff = !best.Enabled;
            int before = best.Loot.Items.Count;
            foreach (KeyValuePair<BlueprintItem, int> kv in wanted) best.Loot.Add(kv.Key, kv.Value);
            if (!best.Enabled) best.Enabled = true;   // what LootComponent.HandleItemsAdded does
            string tag = InteractionTag(best);
            Log("Co-op: test bot: filled container '" + best.name + "' (" + tag + ") with " + BotfillLib.Describe(wanted));
            return "ok: " + best.name + " id " + (tag == "" ? "(none)" : tag) + " " + bestDistance.ToString("0.0", inv) + " m from " + unit.CharacterName + " on the "
                + session.Mode.ToString().ToLowerInvariant() + " now holds " + best.Loot.Items.Count + " stack(s) (" + before + " before), print " + LootPrint(StashCounts(best.Loot))
                + "; added " + BotfillLib.Describe(wanted)
                + (madeBag ? "; no container stood within 40 m, so a loot bag was made next to the member (the host announces it to the joined copies)" : "")
                + (wasOff ? "; it was switched off (emptied) and is " + (best.Enabled ? "usable again" : "STILL switched off") : "")
                + (switchedOff > (wasOff ? 1 : 0) ? "; other switched-off containers near: " + (switchedOff - (wasOff ? 1 : 0)) : "");
        }

        /// <summary>Host: a new loot bag at the member's feet, as ItemsCollection.DropItem makes it (IL 2.1.7b), empty; null and the reason when the game gives none.</summary>
        LootComponent BotfillMakeBag(UnitEntityData unit, Game game, out string why)
        {
            why = null;
            try
            {
                DroppedLoot prefab = BlueprintRoot.Instance.Prefabs.DroppedLootBag;
                if (prefab == null) { why = "the game has no bag prefab here"; return null; }
                Quaternion rot = unit.View != null ? unit.View.transform.rotation : Quaternion.identity;
                DroppedLoot bag = game.EntityCreator.SpawnEntityView(prefab, unit.Position, rot, game.State.LoadedAreaState.MainState);
                if (bag == null) { why = "the game made no bag"; return null; }
                bag.Loot = new ItemsCollection();
                bag.IsDroppedByPlayer = true;
                LootComponent lc = LootwinLootOf(bag);
                if (lc == null || lc.Loot == null) { why = "the bag has no loot component"; return null; }
                return lc;
            }
            catch (Exception ex) { why = "making a bag failed: " + ex.Message; return null; }
        }

        // In a nested class: its lambdas over item types must not become delegate caches of GameBridge itself (tools/coretypes).
        static class BotfillLib
        {
            internal static string Describe(List<KeyValuePair<BlueprintItem, int>> wanted)
            {
                return string.Join(", ", wanted.Select(kv => kv.Value + " x " + kv.Key.name).ToArray());
            }

            /// <summary>The item blueprint a word names: cheapest, dearest, a guid, an exact name, or the only name containing it.</summary>
            internal static BlueprintItem Item(string word, out string why)
            {
                why = null;
                if (word == "cheapest" || word == "dearest")
                {
                    // Models from the party inventory, as the "stock" action picks its sample: by cost, then guid.
                    List<ItemEntity> all = Game.Instance.Player.Inventory.Items.Where(i => i != null && i.Blueprint != null && !LooksLikeCoins(i) && i.Blueprint.Cost > 0).ToList();
                    List<ItemEntity> loose = all.Where(i => i.HoldingSlot == null).ToList();
                    List<ItemEntity> from = loose.Count > 0 ? loose : all;
                    if (from.Count == 0) { why = "skip: nothing in the party inventory to model the contents on; name an item (fill-container near 0 <item name|guid> [n])"; return null; }
                    IOrderedEnumerable<ItemEntity> ordered = word == "cheapest"
                        ? from.OrderBy(i => i.Blueprint.Cost).ThenBy(i => i.Blueprint.AssetGuid, StringComparer.Ordinal)
                        : from.OrderByDescending(i => i.Blueprint.Cost).ThenBy(i => i.Blueprint.AssetGuid, StringComparer.Ordinal);
                    return ordered.First().Blueprint;
                }
                if (word.Length == 32 && word.All(Uri.IsHexDigit))
                {
                    BlueprintItem byGuid = ResourcesLibrary.TryGetBlueprint<BlueprintItem>(word.ToLowerInvariant());
                    if (byGuid == null) why = "fail: no item blueprint with guid " + word;
                    return byGuid;
                }
                var exact = new List<BlueprintItem>(); var partial = new List<BlueprintItem>();
                foreach (BlueprintItem bp in ResourcesLibrary.GetBlueprints<BlueprintItem>())
                {
                    if (bp == null || bp.name == null) continue;
                    if (string.Equals(bp.name, word, StringComparison.OrdinalIgnoreCase)) exact.Add(bp);
                    else if (bp.name.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) partial.Add(bp);
                }
                if (exact.Count == 1) return exact[0];
                List<BlueprintItem> many = exact.Count > 1 ? exact : partial;
                if (many.Count == 1) return many[0];
                if (many.Count == 0) { why = "fail: no item blueprint named like '" + word + "'"; return null; }
                many.Sort((a, b) => { int c = string.CompareOrdinal(a.name, b.name); return c != 0 ? c : string.CompareOrdinal(a.AssetGuid, b.AssetGuid); });
                why = "fail: " + many.Count + " item blueprints " + (exact.Count > 1 ? "are named '" : "have names containing '") + word + "'; give the full name or the guid: "
                    + string.Join(", ", many.Take(10).Select(b => b.name + " " + b.AssetGuid).ToArray()) + (many.Count > 10 ? ", ..." : "");
                return null;
            }
        }
#endif
    }
}

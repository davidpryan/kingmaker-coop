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
    // Part of GameBridge: the "lootwin" part. An open loot window follows the host; dropped-loot bags share the host's id.
    public partial class GameBridge
    {
#if !COOP_STUBS
        #region lootwin
        // ================================================================ lootwin
        //
        // (1) An open loot window on player 2's copy follows the host.
        //     Before: the host's contents for a container ("stash.contents", a late "loot.contents") waited until player
        //     2's loot window was closed, so a window kept showing items the host had taken, and "collect all" took them
        //     again on that copy (the host found none; the belongings sync took them back later).
        //     The game's own refresh (IL read 2026-11-29): every click in the loot window ends in
        //     LootWindowController.HandleSlotClick -> m_Collector.UpdateView(null) -> for each LootCollector.ContextLoot
        //     entry SlotsGroup.Setup(entry.ItemCollections) (the slots are rebuilt from the collections), then
        //     TryUpdateStash (party inventory side). The private LootWindowController.RefreshAllSlots() is exactly those
        //     two calls (also used by HandleSlotDragEnd and HandleSlotsSorted). The window holds the containers'
        //     ItemsCollection objects, and the matching changes those same objects in place, so after
        //     RefreshAllSlots the window shows the host's contents and every slot names an item that is still there.
        //     So now: contents are applied while the window is open, then RefreshAllSlots is called. Not during a drag
        //     (DragNDropManager.IsDraggingSomething: the dragged slot would name an item the refresh removed; applied on
        //     the next tick after the drag). If the refresh cannot be called, the window is closed with
        //     "the host took items from this; reopen it".
        //     A take from a stale slot (an item the host no longer has in that container): the client names the
        //     container and count ("stash.from" now carries "n"); the host's TakeLoot takes those items from that
        //     container only and refuses the rest (before: it took the same kind from any other container nearby). The
        //     refused player is told; the container's contents are sent again; the belongings sync takes the item back.
        //
        // (2) Dropped-loot bags (DroppedLoot) share the host's id.
        //     Both ways a bag is made (IL read 2026-11-29): UnitEntityData.DropLootToGround(bool dismember, Vector3?
        //     overridePos) (death effects, ContextActionDropItems, DropLootAndDestroyOnDeactivate, the camp's body
        //     cleanup) and ItemsCollection.DropItem(ItemEntity) (the inventory's drop) call
        //     EntityCreationController.SpawnEntityView(prefab, position, rotation, state) -> SpawnEntity, which writes
        //     Guid.NewGuid() into prefab.UniqueId, instantiates it and calls SpawnEntityWithView(view, state); the entity
        //     copies view.UniqueId (EntityDataBase(EntityViewBase)). So every copy gave its bag its own id, and a take
        //     from player 2's bag named an id the host did not have.
        //     Now:
        //     - Host: every 0.5 s the bags (DroppedLoot views in State.MapObjects) of the area are listed; a new one is
        //       announced ("lootwin.bag": id, container tag, position, rotation, scale, dismember look, the unit it came
        //       from, map marker, contents), a vanished one too ("lootwin.gone"). A client arriving in the area asks for
        //       all of them ("lootwin.ask" -> "lootwin.bags", bulk lane).
        //     - Client: DropLootToGround does not run on a joined client (its bag would have its own id and this copy's
        //       items); ItemsCollection.DropItem was already refused for player 2 (players part). For each host bag not
        //       on this copy, the bag is made here the way DropItem/DropLootToGround make it, under the host's id (a
        //       prefix on SpawnEntityWithView puts the id into the view, as the ids part does for summons), and filled
        //       with the host's contents. A vanished bag is emptied here (the game's own "destroy when empty" rule then
        //       applies) and a bag this part made is destroyed.
        //     Takes from a bag then name the host's id (StashId -> InteractionTag uses the map object's id).

        const float LootwinScanInterval = 0.5f;   // host: bags listed this often
        const float LootwinAskAfter = 4f;         // client: ask for the area's bags this long after arriving
        const float LootwinAskAgain = 20f;        // client: and once more if no answer came
        const int LootwinPerMessage = 1000;       // host: item entries per "lootwin.bags" message

        static string _lootwinSpawnId;            // client: the next DroppedLoot view made gets this id
        static UnitEntityData _lootwinDropUnit;   // host: DropLootToGround is running for this unit
        static int _lootwinDropFrame = -1;        // audit R13: the frame it was set in (a drop that threw leaves no postfix)
        static readonly Dictionary<string, string> _lootwinBagUnit = new Dictionary<string, string>();   // host: bag id -> host id of the unit it came from

        readonly Takehints _lootwinHints = new Takehints();   // host: (player, item) -> containers that player took it from (n-edge E9; rule in src/Takehints.cs)
        readonly Dictionary<string, string> _lootwinHostBags = new Dictionary<string, string>();                      // host: bags of this area at the last scan: id -> container tag
        readonly Recentset _lootwinGoneTags = new Recentset();      // host: container tags of bags that vanished (takes from them are refused); the newest 256 (soak 2026-12-17: one per loot step otherwise, never trimmed in one area)
        string _lootwinHostArea = "";
        float _lootwinScanTimer;

        object _lootwinMadeBox;  // typed object: a feature-only game type stays out of GameBridge's own fields (issue #5, tools/coretypes)
        Dictionary<string, DroppedLoot> _lootwinMade   // client: bags made here for the host
        {
            get { var d = _lootwinMadeBox as Dictionary<string, DroppedLoot>; if (d == null) _lootwinMadeBox = d = new Dictionary<string, DroppedLoot>(); return d; }
        }
        readonly Recentset _lootwinGoneHere = new Recentset();     // client: host bag ids that vanished (a late list must not make them again); the newest 256
        readonly Dictionary<string, string> _lootwinBagPrint = new Dictionary<string, string>();   // client: bag id -> host's contents at its last announcement
        string _lootwinArea = "";
        float _lootwinAskTimer;
        int _lootwinAsks;
        bool _lootwinListed;
        readonly Lootsweep _lootsweep = new Lootsweep();   // gap "lootwin.gone" (src/Lootsweep.cs): a full list removes ghost bags
        public int LootwinGhostsRemoved;

        public int LootwinRefreshed, LootwinClosed, LootwinDragWaits, LootwinRefusedTakes, LootwinRefusedItems, LootwinStrictTakes;
        public int LootwinBagsAnnounced, LootwinBagsGone, LootwinBagsMade, LootwinBagsById, LootwinBagsEmptied, LootwinDropsBlocked, LootwinMakeFailed;
        readonly Dictionary<string, float> _lootwinSaidAt = new Dictionary<string, float>();

        static readonly System.Reflection.MethodInfo LootwinRefreshAllSlots = typeof(Kingmaker.UI.Loot.LootWindowController).GetMethod("RefreshAllSlots",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, Type.EmptyTypes, null);
        static readonly System.Reflection.FieldInfo LootwinCollectorField = typeof(Kingmaker.UI.Loot.LootWindowController).GetField("m_Collector",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        void LootwinSay(string key, string text, bool notice = false)
        {
            if (notice) { StashNotice = "Co-op: " + text; _stashNoticeAt = Time.realtimeSinceStartup; }
            float now = Time.realtimeSinceStartup, at;
            if (_lootwinSaidAt.TryGetValue(key, out at) && now - at < 5f) return;
            _lootwinSaidAt[key] = now;
            Log("Co-op: " + text);
        }

        static string LootwinNum(int n) { return n.ToString(System.Globalization.CultureInfo.InvariantCulture); }
        static string LootwinNum(float f) { return f.ToString("R", System.Globalization.CultureInfo.InvariantCulture); }
        static float LootwinFloat(string s, float fallback)
        {
            float f;
            return float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f) ? f : fallback;
        }
        static int LootwinInt(string s, int fallback)
        {
            int n;
            return int.TryParse(s, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n) ? n : fallback;
        }

        static string LootwinItemName(string guid)
        {
            BlueprintItem bp = ResourcesLibrary.TryGetBlueprint<BlueprintItem>(guid);
            return bp != null ? bp.name : guid;
        }

        // ---------------------------------------------------------------- (1) the open loot window

        /// <summary>From StashApplyLatest: may the host's contents be applied now although a loot window is open?</summary>
        bool LootwinMayApplyOpen()
        {
            if (Session == null || Session.Mode != SessionMode.Client) return false;
            bool dragging = false;
            try { dragging = Kingmaker.UI.DragNDrop.DragNDropManager.IsDraggingSomething; } catch (Exception) { }
            if (dragging)
            {
                LootwinDragWaits++;
                LootwinSay("drag", "the host changed a container while an item is being dragged here; the loot window is brought up to date when the drag ends");
                return false;
            }
            return true;
        }

        /// <summary>After the host's contents were applied with the loot window open: the game's own refresh of every slot, else close it.</summary>
        void LootwinRefreshOpen(int changed)
        {
            if (changed <= 0) return;
            var ui = Game.Instance.UI;
            Kingmaker.UI.Loot.LootWindowController lw = ui != null ? ui.LootWindowController : null;
            if (lw == null || !lw.IsShow) return;
            try
            {
                if (LootwinRefreshAllSlots == null) throw new MissingMethodException("LootWindowController.RefreshAllSlots not found");
                LootwinRefreshAllSlots.Invoke(lw, null);
                LootwinRefreshed++;
                LootwinSay("refreshed", "the host changed what the open loot window shows; it now shows the host's contents");
            }
            catch (Exception ex)
            {
                Exception inner = ex is System.Reflection.TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                try { lw.OnButtonClose(); } catch (Exception) { }
                LootwinClosed++;
                LootwinSay("closed", "the host took items from this; reopen it (the loot window could not be refreshed: " + inner.Message + ")", true);
            }
        }

        /// <summary>Stash part, host: a client's "stash.from" (it took n of this item, or n coins, from that container).</summary>
        void LootwinNoteFrom(Dictionary<string, string> v, int fromPlayer)
        {
            // no count (an older sender): not noted, the old way applies
            _lootwinHints.Note(fromPlayer, Value(v, "item"), Value(v, "from"), LootwinInt(Value(v, "n"), 0), Time.realtimeSinceStartup);
        }

        /// <summary>A container the named-container rule can take from or refuse for (known here, or a bag that vanished).</summary>
        bool LootwinKnownFrom(string id)
        {
            ItemsCollection c = StashFind(id);
            return c != null ? c != Game.Instance.Player.Inventory : _lootwinGoneTags.Contains(id);
        }

        /// <summary>
        /// Called first in TakeLoot (host): items this player said they took from a named container are taken from that
        /// container only; what that container no longer holds is refused (not taken from another pile). Returns how
        /// many of <paramref name="count"/> were covered by such notes; <paramref name="taken"/> grows by what was moved.
        /// Only the player's own notes are used (n-edge E9).
        /// </summary>
        int LootwinTakeNamed(int fromPlayer, string itemGuid, int count, ref int taken)
        {
            LootwinRefusedInTake = 0;
            if (Session == null || Session.Mode != SessionMode.Host) return 0;
            int covered = 0;
            Player player = Game.Instance.Player;
            foreach (Takehints.Claim claim in _lootwinHints.Take(fromPlayer, new[] { itemGuid }, count, Time.realtimeSinceStartup, LootwinKnownFrom))
            {
                ItemsCollection c = StashFind(claim.From);
                int want = claim.Want, got = 0;
                if (c != null)
                    foreach (ItemEntity item in c.Items.ToList())
                    {
                        if (got >= want) break;
                        if (item == null || item.Blueprint == null || item.Blueprint.AssetGuid != itemGuid) continue;
                        int move = Math.Min(item.Count, want - got);
                        if (c.Transfer(item, move, player.Inventory) != null) got += move;
                    }
                covered += want; taken += got;
                LootwinStrictTakes++;
                if (got >= want) continue;
                int refused = want - got;
                LootwinRefusedTakes++; LootwinRefusedItems += refused; LootwinRefusedInTake += refused;
                if (c != null) _stashDirty.Add(c);   // its contents go out again on the next stash tick
                string what = refused + " x " + LootwinItemName(itemGuid);
                LootwinSay("refused-" + fromPlayer + "-" + claim.From, "refused " + Session.PlayerName(fromPlayer) + "'s take of " + what + " from " + StashName(claim.From) + " (" + claim.From + "): "
                    + (c == null ? "that bag is gone on the host" : "the host's copy holds only " + got + " there now") + "; nothing is taken from other containers for it");
                Session.Refuse(fromPlayer, what + (c == null ? " came from a bag that is gone" : " were no longer in that container") + " on the host (someone took them first); the item goes back");
            }
            return covered;
        }

        /// <summary>
        /// Called first in TakeGold (host, n-edge E8): coins this player said they took from a named container are taken
        /// from that container only (any of the <paramref name="coins"/> blueprints; one coin is one gold, as TakeGold
        /// counts). What that container no longer holds is not taken from another pile: TakeGold finds less, and the
        /// session tells the player (n-edge A7's line). Returns how much of <paramref name="amount"/> the notes covered;
        /// <paramref name="taken"/> grows by what was removed.
        /// </summary>
        long LootwinTakeNamedGold(int fromPlayer, ICollection<string> coins, long amount, ref long taken)
        {
            if (Session == null || Session.Mode != SessionMode.Host || coins.Count == 0) return 0;
            long covered = 0;
            foreach (Takehints.Claim claim in _lootwinHints.Take(fromPlayer, coins, amount, Time.realtimeSinceStartup, LootwinKnownFrom))
            {
                ItemsCollection c = StashFind(claim.From);
                int got = 0;
                if (c != null)
                    foreach (ItemEntity item in c.Items.ToList())
                    {
                        if (got >= claim.Want) break;
                        if (item == null || item.Blueprint == null || !coins.Contains(item.Blueprint.AssetGuid)) continue;
                        int move = Math.Min(item.Count, claim.Want - got);
                        c.Remove(item.Blueprint, move);
                        got += move;
                    }
                covered += claim.Want; taken += got;
                LootwinStrictTakes++;
                if (c != null && got > 0) _stashDirty.Add(c);   // ItemsCollection.Remove does not pass the Transfer hook: send its contents
                if (got >= claim.Want) continue;
                LootwinRefusedTakes++;
                LootwinSay("refused-gold-" + fromPlayer + "-" + claim.From, "refused " + Session.PlayerName(fromPlayer) + "'s take of " + (claim.Want - got) + " gold from " + StashName(claim.From) + " (" + claim.From + "): "
                    + (c == null ? "that bag is gone on the host" : "the host's copy holds only " + got + " there now") + "; nothing is taken from other containers for it");
            }
            return covered;
        }

        // ---------------------------------------------------------------- (2) bags: hooks (Main)

        /// <summary>Prefix on UnitEntityData.DropLootToGround(bool dismember, Vector3? overridePos). False: not on this copy.</summary>
        public bool LootwinBeforeDropLoot(UnitEntityData unit)
        {
            if (Session == null || Session.Mode == SessionMode.Offline) return true;
            if (Session.Mode == SessionMode.Host) { _lootwinDropUnit = unit; _lootwinDropFrame = Time.frameCount; return true; }
            if (!IsWelcomedClient || !InGame || !FeatureSwitches.On(FeatureSwitches.LootLists)) return true;   // switches: off = this copy makes its own bag, as before
            LootwinDropsBlocked++;
            LootwinSay("drop-blocked", "a loot bag for " + (unit != null ? unit.CharacterName : "a unit") + " was not made on this copy; the host's bag is copied here under the host's id");
            return false;
        }

        public static void LootwinAfterDropLoot() { _lootwinDropUnit = null; }

        /// <summary>Prefix on EntityCreationController.SpawnEntityWithView(EntityViewBase view, SceneEntitiesState state).</summary>
        public void LootwinBeforeSpawnView(Kingmaker.View.EntityViewBase view)
        {
            var bag = view as DroppedLoot;
            if (bag == null) return;
            if (_lootwinSpawnId != null) { view.UniqueId = _lootwinSpawnId; _lootwinSpawnId = null; return; }
            if (_lootwinDropUnit != null && _lootwinDropFrame != Time.frameCount) _lootwinDropUnit = null;   // audit R13: left by a drop that threw
            if (_lootwinDropUnit != null && Session != null && Session.Mode == SessionMode.Host && !string.IsNullOrEmpty(view.UniqueId))
            {
                if (_lootwinBagUnit.Count > 2000) _lootwinBagUnit.Clear();
                _lootwinBagUnit[view.UniqueId] = HostId(_lootwinDropUnit);
            }
        }

        // ---------------------------------------------------------------- (2) bags: host

        /// <summary>The bags of this area (views of DroppedLoot whose entity is in the game), by map-object id.</summary>
        Dictionary<string, DroppedLoot> LootwinBagsHere()
        {
            var bags = new Dictionary<string, DroppedLoot>();
            foreach (MapObjectEntityData d in Game.Instance.State.MapObjects)
            {
                if (d == null || !d.IsInGame || string.IsNullOrEmpty(d.UniqueId)) continue;
                var bag = d.View as DroppedLoot;
                if (bag == null || LootwinItemsOf(bag) == null) continue;
                bags[d.UniqueId] = bag;
            }
            return bags;
        }

        /// <summary>Client: the bags here by the host's id (a bag made here for the host counts under the host's id, even if the game gave it another).</summary>
        List<string> LootwinIdsHere()
        {
            // Plain loops: a lambda naming DroppedLoot would put a feature-only type in a GameBridge cache field (coretypes).
            var made = new HashSet<DroppedLoot>();
            foreach (var kv in _lootwinMade) if (kv.Value != null) made.Add(kv.Value);
            var ids = new List<string>();
            foreach (var kv in LootwinBagsHere()) if (!made.Contains(kv.Value)) ids.Add(kv.Key);
            ids.AddRange(_lootwinMade.Keys);
            return ids;
        }

        LootComponent LootwinLootOf(DroppedLoot bag)
        {
            if (bag == null || bag.Interactions == null) return null;
            foreach (InteractionComponent ic in bag.Interactions) { var lc = ic as LootComponent; if (lc != null) return lc; }
            return bag.GetComponent<LootComponent>();
        }

        /// <summary>The bag's items (DroppedLoot.Loot reads its LootComponent, which a broken view may lack), or null.</summary>
        ItemsCollection LootwinItemsOf(DroppedLoot bag)
        {
            LootComponent lc = LootwinLootOf(bag);
            return lc != null ? lc.Loot : null;
        }

        string LootwinTagOf(DroppedLoot bag)
        {
            LootComponent lc = LootwinLootOf(bag);
            return lc != null ? InteractionTag(lc) : "";
        }

        static readonly System.Reflection.FieldInfo LootwinUnitField = typeof(LootComponent.LootPersistentData).GetField("Unit", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        /// <summary>One bag's values under the prefix p ("&lt;k&gt;."). Item entries counted into entries.</summary>
        void LootwinBagValues(Dictionary<string, string> v, string p, string id, DroppedLoot bag, ref int entries)
        {
            LootComponent lc = LootwinLootOf(bag);
            v[p + "id"] = id;
            v[p + "tag"] = lc != null ? InteractionTag(lc) : "";
            Vector3 pos = bag.transform.position;
            v[p + "x"] = LootwinNum(pos.x); v[p + "y"] = LootwinNum(pos.y); v[p + "z"] = LootwinNum(pos.z);
            v[p + "ry"] = LootwinNum(bag.transform.rotation.eulerAngles.y);
            v[p + "s"] = LootwinNum(bag.transform.localScale.x);
            var data = bag.Data as DroppedLoot.EntityData;
            if (data != null && data.IsDismember) { v[p + "dm"] = "1"; v[p + "bt"] = LootwinNum((int)data.BloodType); }
            if (bag.IsDroppedByPlayer) v[p + "pl"] = "1";
            string unit;
            if (_lootwinBagUnit.TryGetValue(id, out unit))
            {
                v[p + "u"] = unit;
                // Thread "deathloot": the unit is gone on the host (a dismembering death effect destroys it after the drop).
                UnitEntityData from = FindUnit(unit);
                if (from == null || from.Destroyed || from.ShouldBeDestroyed || !from.IsInGame) v[p + "ud"] = "1";
            }
            try
            {
                var unitBp = lc != null && LootwinUnitField != null ? LootwinUnitField.GetValue(lc.Data) as BlueprintUnit : null;
                if (unitBp != null) v[p + "ub"] = unitBp.AssetGuid;
            }
            catch (Exception) { }
            LocalMapMarker marker = bag.GetComponent<LocalMapMarker>();
            if (marker != null) { v[p + "mk"] = marker.NonLocalizedDescription ?? ""; v[p + "mt"] = LootwinNum((int)marker.Type); }
            Dictionary<string, int> counts = StashCounts(LootwinItemsOf(bag));
            foreach (var kv in counts) v[p + "i:" + kv.Key] = LootwinNum(kv.Value);
            entries += counts.Count;
        }

        void LootwinHostTick(float dt)
        {
            string area = AreaId;
            if (area != _lootwinHostArea)
            {
                // A new area: what is here now is the baseline (clients ask for the whole list when they arrive).
                _lootwinHostArea = area; _lootwinGoneTags.Clear(); _lootwinBagUnit.Clear();
                _lootwinHostBags.Clear();
                foreach (var kv in LootwinBagsHere()) _lootwinHostBags[kv.Key] = LootwinTagOf(kv.Value);
                return;
            }
            _lootwinScanTimer += dt;
            if (_lootwinScanTimer < LootwinScanInterval) return;
            _lootwinScanTimer = 0;
            Dictionary<string, DroppedLoot> now = LootwinBagsHere();
            foreach (var kv in now)
            {
                if (_lootwinHostBags.ContainsKey(kv.Key)) continue;
                var v = new Dictionary<string, string> { { "area", area }, { "n", "1" } };
                int entries = 0;
                LootwinBagValues(v, "0.", kv.Key, kv.Value, ref entries);
                if (entries > 400) SendBulk("lootwin.bag", v); else Session.SendGame("lootwin.bag", v);
                LootwinBagsAnnounced++;
                LootwinSay("announced", "a loot bag was made here (" + kv.Key + ", " + entries + " kind(s) of item); the other players' copies make the same bag under this id");
            }
            foreach (var kv in _lootwinHostBags)
            {
                if (now.ContainsKey(kv.Key)) continue;
                string tag = kv.Value;
                if (tag != "") _lootwinGoneTags.Add(tag);
                Session.SendGame("lootwin.gone", new Dictionary<string, string> { { "area", area }, { "id", kv.Key }, { "tag", tag } });
                LootwinBagsGone++;
                LootwinSay("gone", "a loot bag is gone here (" + kv.Key + "); the other players' copies remove theirs");
            }
            foreach (var kv in now) if (!_lootwinHostBags.ContainsKey(kv.Key)) _lootwinHostBags[kv.Key] = LootwinTagOf(kv.Value);
            foreach (string gone in _lootwinHostBags.Keys.Where(k => !now.ContainsKey(k)).ToList()) _lootwinHostBags.Remove(gone);
            _lootwinHints.Drop(Time.realtimeSinceStartup);
        }

        void LootwinSendAll(Dictionary<string, string> ask, int fromPlayer)
        {
            if (!InGame || Value(ask, "area") != AreaId) return;   // the client asks again in the right area
            string forWho = LootwinNum(fromPlayer);
            var parts = new List<Dictionary<string, string>>();
            Dictionary<string, string> cur = null;
            int k = 0, entries = 0;
            foreach (var kv in LootwinBagsHere())
            {
                if (cur == null || entries > LootwinPerMessage)
                {
                    if (cur != null) { cur["n"] = LootwinNum(k); parts.Add(cur); }
                    cur = new Dictionary<string, string> { { "for", forWho }, { "area", AreaId } };
                    k = 0; entries = 0;
                }
                LootwinBagValues(cur, LootwinNum(k) + ".", kv.Key, kv.Value, ref entries);
                k++;
            }
            if (cur == null) cur = new Dictionary<string, string> { { "for", forWho }, { "area", AreaId } };
            cur["n"] = LootwinNum(k);
            parts.Add(cur);
            for (int i = 0; i < parts.Count; i++)
            {
                parts[i]["part"] = LootwinNum(i + 1); parts[i]["parts"] = LootwinNum(parts.Count);
                if (ask.ContainsKey("ask")) parts[i]["ask"] = Value(ask, "ask");   // Lootsweep: the client takes only the answer to its newest ask
                SendBulkTo(fromPlayer, "lootwin.bags", parts[i]);
            }
            LootwinSay("sent-all-" + fromPlayer, "sent " + Session.PlayerName(fromPlayer) + " the loot bags of this area (" + parts.Count + " message(s))");
        }

        // ---------------------------------------------------------------- (2) bags: client

        static Dictionary<string, int> LootwinCounts(Dictionary<string, string> v, string p)
        {
            var counts = new Dictionary<string, int>();
            string prefix = p + "i:";
            foreach (var kv in v)
            {
                if (!kv.Key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                int n = LootwinInt(kv.Value, 0);
                if (n > 0) counts[kv.Key.Substring(prefix.Length)] = n;
            }
            return counts;
        }

        DroppedLoot LootwinFindBag(string id)
        {
            DroppedLoot made;
            if (_lootwinMade.TryGetValue(id, out made) && made != null && made.Data != null && made.Data.IsInGame) return made;
            MapObjectEntityData d = FindMapObject(id);
            return d != null && d.IsInGame ? d.View as DroppedLoot : null;
        }

        /// <summary>Client: one host bag (announced, or in the area's list).</summary>
        void LootwinOnBag(Dictionary<string, string> v, string p, string area, bool fromList)
        {
            string id = Value(v, p + "id"), tag = Value(v, p + "tag");
            if (id == "" || area != AreaId) return;
            if (_lootwinGoneHere.Contains(id)) return;   // a list made before the bag vanished on the host
            if (Value(v, p + "ud") == "1") DeathlootOnBagGone(Value(v, p + "u"), area);   // thread "deathloot": the body was taken apart on the host
            Dictionary<string, int> counts = LootwinCounts(v, p);
            bool knew = _lootwinBagPrint.ContainsKey(id);
            _lootwinBagPrint[id] = LootPrint(counts);
            DroppedLoot here = LootwinFindBag(id);
            if (here != null)
            {
                LootwinBagsById++;
                // A list from the bulk lane can be older than the contents already applied: only a first sight is applied from it.
                if (fromList && knew) return;
                LootComponent lc = LootwinLootOf(here);
                string t = lc != null ? InteractionTag(lc) : tag;
                if (t != "") StashOnContents(LootAsStashContents(t, area, counts));
                return;
            }
            if (!Guard.Allow("bag.make", id)) return;
            LootwinMakeBag(v, p, id, counts);
        }

        /// <summary>Client: make the host's bag here, as ItemsCollection.DropItem and UnitEntityData.DropLootToGround make one, under the host's id.</summary>
        void LootwinMakeBag(Dictionary<string, string> v, string p, string id, Dictionary<string, int> counts)
        {
            Game game = Game.Instance;
            BlueprintRoot root = BlueprintRoot.Instance;
            bool dismember = Value(v, p + "dm") == "1";
            int blood = LootwinInt(Value(v, p + "bt"), 0);
            DroppedLoot prefab = null;
            if (dismember) try { prefab = root.HitSystemRoot.GetDismemberLoot((Kingmaker.Visual.HitSystem.BloodType)blood); } catch (Exception) { }
            if (prefab == null) prefab = root.Prefabs.DroppedLootBag;
            if (prefab == null) { LootwinMakeFailed++; LootwinSay("no-prefab", "could not make the host's loot bag " + id + ": the game has no bag prefab here"); return; }
            var pos = new Vector3(LootwinFloat(Value(v, p + "x"), 0f), LootwinFloat(Value(v, p + "y"), 0f), LootwinFloat(Value(v, p + "z"), 0f));
            Quaternion rot = Quaternion.Euler(0f, LootwinFloat(Value(v, p + "ry"), 0f), 0f);
            string unitId = Value(v, p + "u");
            UnitEntityData unit = unitId != "" ? FindUnit(unitId) : null;
            Kingmaker.EntitySystem.SceneEntitiesState state = unit != null && unit.HoldingState != null ? unit.HoldingState : game.State.LoadedAreaState.MainState;
            DroppedLoot bag = null;
            _lootwinSpawnId = id;
            try { bag = game.EntityCreator.SpawnEntityView(prefab, pos, rot, state); }
            catch (Exception ex) { LootwinMakeFailed++; LootwinSay("make-fail", "could not make the host's loot bag " + id + ": " + ex.Message); return; }
            finally { _lootwinSpawnId = null; }
            if (bag == null) { LootwinMakeFailed++; return; }
            _lootwinMade[id] = bag;
            _objIndexAt = -100f;   // FindMapObject: look again at once
            try
            {
                float scale = LootwinFloat(Value(v, p + "s"), 1f);
                if (scale > 0.01f && scale < 100f) bag.transform.localScale = new Vector3(scale, scale, scale);
                var data = bag.Data as DroppedLoot.EntityData;
                if (dismember && data != null) { data.IsDismember = true; data.BloodType = (Kingmaker.Visual.HitSystem.BloodType)blood; }
                bag.Loot = new ItemsCollection();
                bag.IsDroppedByPlayer = Value(v, p + "pl") == "1";
                LootComponent lc = LootwinLootOf(bag);
                string unitBp = Value(v, p + "ub");
                if (lc != null && unitBp != "") { BlueprintUnit bp = ResourcesLibrary.TryGetBlueprint<BlueprintUnit>(unitBp); if (bp != null) lc.SetUnit(bp); }
                if (v.ContainsKey(p + "mk"))
                {
                    LocalMapMarker marker = ObjectExtensions.EnsureComponent<LocalMapMarker>(bag);
                    marker.Type = (Kingmaker.UI.ServiceWindow.LocalMap.LocalMap.MarkType)LootwinInt(Value(v, p + "mt"), 3);
                    marker.NonLocalizedDescription = Value(v, p + "mk");
                }
                if (lc != null && lc.Loot != null) StashMatch(InteractionTag(lc), lc.Loot, LootAsStashContents(InteractionTag(lc), AreaId, counts));
            }
            catch (Exception ex) { LootwinSay("fill-fail", "the host's loot bag " + id + " was made here but not fully set up: " + ex.Message); }
            LootwinBagsMade++;
            string madeId = bag.Data != null ? bag.Data.UniqueId : bag.UniqueId;
            if (madeId != id) LootwinSay("made-other-id", "the host's loot bag " + id + " was made here with another id (" + madeId + "); takes from it will not find it on the host");
            else LootwinSay("made", "made the host's loot bag " + id + " here (" + counts.Count + " kind(s) of item)");
        }

        void LootwinOnGone(Dictionary<string, string> v)
        {
            string id = Value(v, "id"), tag = Value(v, "tag"), area = Value(v, "area");
            if (id == "" || area != AreaId) return;
            _lootwinGoneHere.Add(id);
            _lootwinBagPrint.Remove(id);
            DroppedLoot here = LootwinFindBag(id);
            if (here == null) return;
            LootComponent lc = LootwinLootOf(here);
            string t = lc != null ? InteractionTag(lc) : tag;
            LootwinBagsEmptied++;
            // Emptied the usual way (the window is refreshed if open); the game's own rule then destroys a bag that goes when empty.
            if (t != "") StashOnContents(LootAsStashContents(t, area, new Dictionary<string, int>()));
            LootwinSay("gone-here", "the host's loot bag " + id + " is gone; this copy's is emptied");
        }

        void LootwinClientTick(float dt)
        {
            string area = AreaId;
            if (area != _lootwinArea)
            {
                _lootwinArea = area; _lootwinAskTimer = 0; _lootwinAsks = 0; _lootwinListed = false;
                _lootwinMade.Clear(); _lootwinGoneHere.Clear(); _lootwinBagPrint.Clear(); _lootsweep.Reset();
            }
            // Bags this part made whose host bag is gone: destroyed once empty (the game destroys most bags itself then).
            if (_lootwinMade.Count > 0)   // stage 3: no key list per frame while this copy made no bags
            foreach (string id in _lootwinMade.Keys.ToList())
            {
                DroppedLoot bag = _lootwinMade[id];
                if (bag == null || bag.Data == null || !bag.Data.IsInGame) { _lootwinMade.Remove(id); continue; }
                ItemsCollection items = LootwinItemsOf(bag);
                if (!_lootwinGoneHere.Contains(id) || (items != null && items.Items.Count > 0)) continue;
                if (!Guard.Allow("bag.remove", id)) continue;
                _lootwinMade.Remove(id);
                try { bag.Destroy(); } catch (Exception ex) { LootwinSay("destroy-fail", "could not remove the loot bag " + id + ": " + ex.Message); }
            }
            if (Session.AreaMismatch) return;
            _lootwinAskTimer += dt;
            if (_lootwinListed)
            {
                // Lesson 1 backstop: the whole list again now and then, so a bag whose "gone" this copy missed is removed.
                if (_lootwinAskTimer < (float)Lootsweep.AskAgainSeconds) return;
            }
            else
            {
                if (_lootwinAsks >= 2) return;
                if (_lootwinAskTimer < (_lootwinAsks == 0 ? LootwinAskAfter : LootwinAskAgain)) return;
                _lootwinAsks++;
            }
            _lootwinAskTimer = 0;
            int askNo = _lootsweep.Begin(area);
            Session.SendGame("lootwin.ask", new Dictionary<string, string> { { "area", area }, { "ask", LootwinNum(askNo) } });
        }

        void LootwinTick(float dt)
        {
            if (Session == null || !InGame) return;
            DeathlootTick(dt);   // thread "deathloot" (src/Deathloot.cs)
            if (Session.Mode == SessionMode.Host)
            {
                _lootwinArea = ""; _lootwinMade.Clear(); _lootwinGoneHere.Clear();
                if (Session.PlayerCount > 1) LootwinHostTick(dt);
                else { _lootwinHostArea = ""; _lootwinHints.Clear(); }
                return;
            }
            _lootwinHostArea = ""; _lootwinHints.Clear(); _lootwinHostBags.Clear();
            if (Session.Mode == SessionMode.Client && Session.Welcomed && FeatureSwitches.On(FeatureSwitches.LootLists)) LootwinClientTick(dt);
        }

        bool OnLootwinMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (!topic.StartsWith("lootwin.", StringComparison.Ordinal)) return false;
            bool client = Session.Mode == SessionMode.Client && Session.Welcomed && InGame && FeatureSwitches.On(FeatureSwitches.LootLists);
            switch (topic)
            {
                case "lootwin.ask":
                    if (Session.Mode == SessionMode.Host) LootwinSendAll(v, fromPlayer);
                    break;
                case "lootwin.bag":
                    if (client) { _lootsweep.NoteAnnounced(Value(v, "0.id")); LootwinOnBag(v, "0.", Value(v, "area"), false); }
                    break;
                case "lootwin.bags":
                    if (client && Value(v, "for") == LootwinNum(Session.LocalId) && Value(v, "area") == AreaId)
                    {
                        _lootwinListed = true;
                        int n = LootwinInt(Value(v, "n"), 0);
                        var listed = new List<string>();
                        for (int k = 0; k < n && k < 5000; k++) { listed.Add(Value(v, LootwinNum(k) + ".id")); LootwinOnBag(v, LootwinNum(k) + ".", Value(v, "area"), true); }
                        if (_lootsweep.Part(Value(v, "area"), LootwinInt(Value(v, "part"), 0), LootwinInt(Value(v, "parts"), 0), listed, Value(v, "ask")))
                            foreach (string ghost in _lootsweep.Extra(LootwinIdsHere()))
                            {
                                LootwinGhostsRemoved++;
                                LootwinSay("ghost-" + ghost, "loot bag " + ghost + " is not in the host's list of this area; removed here as gone on the host");
                                LootwinOnGone(new Dictionary<string, string> { { "id", ghost }, { "tag", "" }, { "area", AreaId } });
                            }
                        LootwinSay("listed-" + Value(v, "part"), "the host's loot bags of this area arrived (part " + Value(v, "part") + " of " + Value(v, "parts") + ", " + n + " bag(s)); " + _lootwinMade.Count + " made here so far");
                    }
                    break;
                case "lootwin.gone":
                    if (client) LootwinOnGone(v);
                    break;
            }
            return true;
        }

        // ---------------------------------------------------------------- test bot

        /// <summary>
        /// Bot actions (null when not one of them):
        ///   lootwin-stats [reset]                     counters of both parts
        ///   lootwin-bags                              the bags here; on a client: fails if a bag the host announced is missing or holds other items
        ///   lootwin-window                            the open loot window: fails if a slot shows an item its container no longer holds
        ///   lootwin-window open                       the same, and fails while no loot window is open (for retry after a long walk)
        ///   lootwin-drop &lt;item name|any&gt;              host: drop a loose item from the party inventory (the inventory's drop: a bag)
        ///   lootwin-take &lt;id|opened|bag|near:member&gt; &lt;item|any&gt; [n]  take items into the party inventory the way a click
        ///                                             does (bag: the nearest bag; near:0 the non-empty container nearest member 0)
        ///   lootwin-phantom-take &lt;id|opened|bag|near:member&gt; &lt;item|any&gt;  client: put a copy of a party item into this
        ///                                             copy's container only, then take it
        ///                                             (the host must refuse it: lootwin-expect-refused on the host)
        ///   lootwin-expect-refused N                  host: fails unless at least N items of client takes were refused
        ///   lootwin-expect-refreshed N                fails unless the open loot window was refreshed N times and never closed
        /// </summary>
        /// <summary>Host: items the named-container rule refused in the take being carried out (read by LootNoteTake, #190).</summary>
        int LootwinRefusedInTake;

        void LootwinResetCounters()
        {
            LootwinRefreshed = LootwinClosed = LootwinDragWaits = LootwinRefusedTakes = LootwinRefusedItems = LootwinStrictTakes = 0;
            LootwinBagsAnnounced = LootwinBagsGone = LootwinBagsMade = LootwinBagsById = LootwinBagsEmptied = LootwinDropsBlocked = LootwinMakeFailed = LootwinGhostsRemoved = 0;
        }

        string BotLootwin(string[] w)
        {
            if (w.Length == 0 || !w[0].StartsWith("lootwin-", StringComparison.Ordinal)) return null;
            Game game = Game.Instance;
            Player player = game.Player;
            if (w[0] == "lootwin-stats")
            {
                string line = "window: refreshed " + LootwinRefreshed + ", closed " + LootwinClosed + ", waited for a drag " + LootwinDragWaits
                    + "; host takes from a named container " + LootwinStrictTakes + ", refused " + LootwinRefusedTakes + " (" + LootwinRefusedItems + " item(s))"
                    + "; bags: announced " + LootwinBagsAnnounced + ", gone " + LootwinBagsGone + ", made here " + LootwinBagsMade + ", found by id " + LootwinBagsById
                    + ", emptied " + LootwinBagsEmptied + ", local drops blocked " + LootwinDropsBlocked + ", failed " + LootwinMakeFailed + ", ghosts removed " + LootwinGhostsRemoved;
                if (w.Length > 1 && w[1] == "reset")
                {
                    // #190: a reset never fails for what was counted before it
                    LootwinResetCounters();
                    return "ok: counters reset; before: " + line;
                }
                return (LootwinMakeFailed > 0 ? "fail: " : "ok: ") + line;
            }
            if (w[0] == "lootwin-expect-refreshed")
            {
                int want;
                if (w.Length < 2 || !int.TryParse(w[1], out want)) return "fail: lootwin-expect-refreshed <times>";
                return (LootwinRefreshed >= want && LootwinClosed == 0 ? "ok: " : "fail: ") + "the open loot window was refreshed " + LootwinRefreshed + " time(s) and closed " + LootwinClosed + " time(s) for the host's changes (wanted at least " + want + " refreshes, no closes)";
            }
            if (w[0] == "lootwin-expect-refused")
            {
                int want;
                if (w.Length < 2 || !int.TryParse(w[1], out want)) return "fail: lootwin-expect-refused <items>";
                if (Session == null || Session.Mode != SessionMode.Host) return "fail: only on the host";
                if (LootwinRefusedItems < want) return "fail: " + LootwinRefusedItems + " item(s) of client takes refused (wanted at least " + want + ")";
                // #190: the scenario asked for these refusals, so loot-stats does not count them as faults
                int accepted = LootBook.AcceptRefusals();
                return "ok: " + LootwinRefusedItems + " item(s) of client takes refused (wanted at least " + want + "); " + accepted + " short take(s) now count as asked for in loot-stats";
            }
            if (w[0] == "lootwin-bags")
            {
                var bags = LootwinBagsHere();
                var parts = new List<string>();
                var bad = new List<string>();
                foreach (var kv in bags.OrderBy(new Func<KeyValuePair<string, DroppedLoot>, string>(CtBagKey), StringComparer.Ordinal))
                {
                    string print = LootPrint(StashCounts(LootwinItemsOf(kv.Value)));
                    string host;
                    bool client = Session != null && Session.Mode == SessionMode.Client;
                    string note = "";
                    if (client && _lootwinBagPrint.TryGetValue(kv.Key, out host)) note = host == print ? " (= host)" : " (host " + host + ")";
                    if (parts.Count < 10) parts.Add(kv.Key + (_lootwinMade.ContainsKey(kv.Key) ? " [made here]" : "") + " " + print + note);
                }
                if (Session != null && Session.Mode == SessionMode.Client)
                    foreach (var kv in _lootwinBagPrint)
                    {
                        DroppedLoot here;
                        if (!bags.TryGetValue(kv.Key, out here)) { bad.Add(kv.Key + " missing here"); continue; }
                        string print = LootPrint(StashCounts(LootwinItemsOf(here)));
                        if (print != kv.Value) bad.Add(kv.Key + " holds " + print + ", host announced " + kv.Value + " (changed since by a take?)");
                    }
                string line = bags.Count + " bag(s) here" + (parts.Count > 0 ? ": " + string.Join("; ", parts.ToArray()) : "");
                return (bad.Count > 0 ? "fail: " + string.Join("; ", bad.Take(6).ToArray()) + "; " : "ok: ") + line;
            }
            if (w[0] == "lootwin-window")
            {
                var ui = game.UI;
                Kingmaker.UI.Loot.LootWindowController lw = ui != null ? ui.LootWindowController : null;
                if (lw == null || !lw.IsShow)
                {
                    bool wantOpen = w.Length > 1 && w[1] == "open";
                    // loot-chest answers "skip" when no container with anything in it is within 40 m; nothing was ordered then.
                    if (wantOpen && _botLoot == null) return "skip: no container was opened here (loot-chest found none within 40 m with something in it)";
                    return (wantOpen ? "fail: " : "ok: ") + "no loot window open" + (wantOpen ? " (UI " + (ui == null ? "missing" : lw == null ? "has no loot window controller" : "loot window hidden") + "; the container ordered open holds " + _botLoot.Items.Count + " stack(s); the container is the one loot-chest chose, so the unit has not reached it or the interaction was refused)" : "");
                }
                var collector = LootwinCollectorField != null ? LootwinCollectorField.GetValue(lw) as Kingmaker.UI.Loot.LootCollector : null;
                if (collector == null || collector.ContextLoot == null) return "fail: the loot window's containers could not be read";
                int stale = 0, missing = 0, shown = 0;
                var lines = new List<string>();
                foreach (var entry in collector.ContextLoot)
                {
                    if (entry == null || entry.ItemCollections == null) continue;
                    var inSlots = new HashSet<ItemEntity>();
                    if (entry.Group != null && entry.Group.VirtualSlots != null)
                        foreach (var slot in entry.Group.VirtualSlots)
                        {
                            if (slot == null || slot.Item == null) continue;
                            inSlots.Add(slot.Item);
                            if (slot.Item.Collection != entry.ItemCollections) stale++;
                        }
                    foreach (ItemEntity item in entry.ItemCollections.Items) if (item != null && !inSlots.Contains(item)) missing++;
                    shown++;
                    string id = StashId(entry.ItemCollections);
                    lines.Add((id ?? "(not followed)") + " " + LootPrint(StashCounts(entry.ItemCollections)));
                }
                string line = shown + " container(s) shown: " + string.Join("; ", lines.Take(6).ToArray()) + "; slots naming items no longer there " + stale + ", items without a slot " + missing;
                return (stale > 0 ? "fail: " : "ok: ") + line;
            }
            if (w[0] == "lootwin-drop")
            {
                if (Session != null && Session.Mode == SessionMode.Client) return "fail: dropping is left to the host in co-op";
                if (w.Length < 2) return "fail: lootwin-drop <item name part|any>";
                ItemEntity pick = player.Inventory.Items.FirstOrDefault(i => i != null && i.Blueprint != null && i.HoldingSlot == null && !LooksLikeCoins(i)
                    && (w[1] == "any" || i.Blueprint.name.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0));
                if (pick == null) return "fail: no loose item " + (w[1] == "any" ? "" : "named like '" + w[1] + "' ") + "in the party inventory";
                string name = pick.Count + " x " + pick.Blueprint.name;
                if (!player.Inventory.DropItem(pick)) return "fail: the game did not drop " + name;
                return "ok: dropped " + name + " (a bag next to the main character)";
            }
            if (w[0] == "lootwin-take" || w[0] == "lootwin-phantom-take")
            {
                if (w.Length < 3) return "fail: " + w[0] + " <container id|opened|bag> <item name part|any>" + (w[0] == "lootwin-take" ? " [count]" : "");
                ItemsCollection c;
                string id;
                if (w[1] == "bag")
                {
                    UnitEntityData me = player.MainCharacter.Value;
                    DroppedLoot nearest = LootwinBagsHere().Values.OrderBy(b => me != null ? Vector3.Distance(b.transform.position, me.Position) : 0f).FirstOrDefault();
                    LootComponent lc = nearest != null ? LootwinLootOf(nearest) : null;
                    c = lc != null ? lc.Loot : null;
                    id = lc != null ? InteractionTag(lc) : null;
                }
                else if (w[1].StartsWith("near:", StringComparison.Ordinal))
                {
                    // The container with something in it nearest to a party member: the same one on every copy.
                    UnitEntityData member = BotUnit(w[1].Substring(5));
                    if (member == null) return "fail: no party member '" + w[1].Substring(5) + "'";
                    LootComponent best = null;
                    float bestDistance = 40f;
                    foreach (LootComponent chest in UnityEngine.Object.FindObjectsOfType<LootComponent>())
                    {
                        if (chest == null || !chest.isActiveAndEnabled || chest.Loot == null || chest.Loot == player.SharedStash || chest.Loot.Items.Count == 0) continue;
                        float distance = Vector3.Distance(chest.transform.position, member.Position);
                        if (distance <= bestDistance) { best = chest; bestDistance = distance; }
                    }
                    c = best != null ? best.Loot : null;
                    id = best != null ? InteractionTag(best) : null;
                }
                else
                {
                    var found = LootBotFind(w[1], player.MainCharacter.Value);
                    c = found.Value; id = found.Key;
                }
                if (c == null) return "fail: no container '" + w[1] + "' here";
                if (w[0] == "lootwin-phantom-take")
                {
                    if (Session == null || Session.Mode != SessionMode.Client) return "fail: only on a client";
                    ItemEntity model = player.Inventory.Items.FirstOrDefault(i => i != null && i.Blueprint != null && !LooksLikeCoins(i) && (w[2] == "any" ? !c.Contains(i.Blueprint) : i.Blueprint.name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) >= 0));
                    if (model == null) return "fail: no item named like '" + w[2] + "' in the party inventory to copy";
                    BlueprintItem bp = model.Blueprint;
                    StashApplying = true;
                    try { c.Add(bp, 1); } finally { StashApplying = false; }
                    ItemEntity copy = c.Items.LastOrDefault(i => i != null && i.Blueprint == bp);
                    if (copy == null) return "fail: the copy did not appear in " + (id ?? "the container");
                    ItemEntity movedPhantom = c.Transfer(copy, 1, player.Inventory);
                    return movedPhantom == null ? "fail: the game did not move the copy" : "ok: put 1 x " + bp.name + " into " + (id ?? "the container") + " on this copy only and took it; the host must refuse it";
                }
                int count = int.MaxValue;
                if (w.Length > 3 && (!int.TryParse(w[3], out count) || count <= 0)) return "fail: count must be a positive number";
                int moved = 0;
                foreach (ItemEntity item in c.Items.ToList())
                {
                    if (moved >= count) break;
                    if (item == null || item.Blueprint == null || LooksLikeCoins(item)) continue;
                    if (w[2] != "any" && item.Blueprint.name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) < 0) continue;
                    int n = Math.Min(item.Count, count - moved);
                    if (c.Transfer(item, n, player.Inventory) != null) moved += n;
                }
                return moved == 0 ? "fail: nothing " + (w[2] == "any" ? "" : "named like '" + w[2] + "' ") + "to take in " + (id ?? "the container") : "ok: took " + moved + " item(s) from " + (id ?? "an unfollowed container");
            }
            return "fail: unknown lootwin action '" + w[0] + "' (lootwin-stats, lootwin-bags, lootwin-window, lootwin-drop, lootwin-take, lootwin-phantom-take, lootwin-expect-refused, lootwin-expect-refreshed)";
        }
        #endregion
#else
        int LootwinTakeNamed(int fromPlayer, string itemGuid, int count, ref int taken) { return 0; }
        long LootwinTakeNamedGold(int fromPlayer, ICollection<string> coins, long amount, ref long taken) { return 0; }
#endif
    }
}

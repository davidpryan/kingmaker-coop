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
    // Part of GameBridge: the "stash" part (see the region comments). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
        #region stash
        // ================================================================ stash: items put into the shared stash or a container
        //
        // The party inventory is copied from the host (ApplyInventory fills every shortfall), but containers were not.
        // An item a client moved from the party inventory into Player.SharedStash (the kingdom stash), a chest or a body
        // came back into its inventory at the next belongings tick while it also stayed in the container on that copy
        // only: a duplicate. Every UI path that moves items (LootWindowController.MoveItemBetweenCollections, the
        // console SlotsGroupVM, VendorLogic, DropItem) ends in the private
        // ItemsCollection.Transfer(ItemEntity item, int count, ItemsCollection to, bool noAutoMerge), which this part hooks.
        // - Client, party inventory -> container: "stash.put" (req, container id, item blueprint, count) to the host,
        //   and the item's count is held here (Session.NoteLocalTrade) until the host's inventory shows the move.
        // - Host: moves the same number of loose copies into the same container and answers "stash.answer"; a
        //   refusal (no such container here, no such item, another area) makes the client move its items back.
        // - Container -> party inventory on a client: the existing loot path (MsgType.LootTake, TakeLoot) takes the
        //   items on the host; "stash.from" only tells the host which container to take them from first.
        // - Host: any container whose items changed through Transfer (its own looting, a repeated put or take) is sent
        //   as "stash.contents" (blueprint counts); clients make their copy match it, except while a put or take of
        //   their own to that container waits for the host (an open loot window is refreshed: see the lootwin part).
        // Container ids: "stash" (Player.SharedStash), the LootComponent's InteractionTag ("mo:<map object>#<i>#<type>",
        // see #region local), "unit:<host unit id>" for the inventory of a dead unit that is not in the party.
        // The state check carries "info.stash" (kinds:total:fingerprint of the shared stash), report-only.

        const float StashPutHold = 10f;      // client: a put waits this long for the host's answer
        const float StashTakeHold = 4f;      // client: a take waits this long (Session's loot grace)
        const float StashSendInterval = 0.5f;
        const int StashMaxKinds = 1500;

        class StashState { public ItemsCollection From, To; public string Guid; public int Count; }
        class StashPut { public string Id, Guid, Name; public int Count; public float At; }

        public static bool StashApplying;   // this part is changing a collection itself: the hook leaves it alone
        public int StashPutsSent, StashPutsDone, StashPutsRefused, StashContentsApplied;
        public string StashNotice = "";
        float _stashNoticeAt = -100f;
        int _stashReq;
        readonly Dictionary<string, StashPut> _stashPuts = new Dictionary<string, StashPut>();          // client: req -> put waiting for the host
        readonly Dictionary<string, KeyValuePair<string, float>> _stashPending = new Dictionary<string, KeyValuePair<string, float>>(); // client: container -> (req or "", until)
        readonly Dictionary<string, Dictionary<string, string>> _stashLatest = new Dictionary<string, Dictionary<string, string>>(); // client: container -> host's contents not yet applied
        readonly HashSet<ItemsCollection> _stashDirty = new HashSet<ItemsCollection>();                  // host: changed through Transfer
        readonly Dictionary<string, KeyValuePair<string, float>> _stashTakeHint = new Dictionary<string, KeyValuePair<string, float>>(); // host: Takehints.Key(player, item) -> (container, until)
        float _stashSendTimer;
        readonly Dictionary<string, float> _stashSaidAt = new Dictionary<string, float>();

        void StashSay(string key, string text, bool notice)
        {
            float now = Time.realtimeSinceStartup, at;
            if (notice) { StashNotice = "Co-op: " + text; _stashNoticeAt = now; }
            if (_stashSaidAt.TryGetValue(key, out at) && now - at < 5f) return;
            _stashSaidAt[key] = now;
            Log("Co-op: " + text);
        }

        /// <summary>The line for the mod window: the latest refusal or correction, for 30 seconds.</summary>
        public string StashStatusLine { get { return Time.realtimeSinceStartup - _stashNoticeAt < 30f ? StashNotice : ""; } }

        /// <summary>Container id of a collection, or null when it is not a container this part follows.</summary>
        string StashId(ItemsCollection c)
        {
#if COOP_STUBS
            return null;
#else
            Player player = Game.Instance.Player;
            if (c == null || c == player.Inventory || c.IsVendorTable) return null;
            if (c == player.SharedStash) return "stash";
            foreach (LootComponent lc in UnityEngine.Object.FindObjectsOfType<LootComponent>())
            {
                if (lc == null || lc.Loot != c) continue;
                string tag = InteractionTag(lc);
                return tag == "" ? null : tag;
            }
            var party = new HashSet<UnitEntityData>(player.ControllableCharacters);
            foreach (UnitEntityData unit in Game.Instance.State.Units)
                if (unit.Descriptor.Inventory == c && unit.Descriptor.State.IsDead && !party.Contains(unit)) return "unit:" + HostId(unit);
            return null;
#endif
        }

        /// <summary>The collection a container id names on this copy, or null.</summary>
        ItemsCollection StashFind(string id)
        {
#if COOP_STUBS
            return null;
#else
            if (string.IsNullOrEmpty(id)) return null;
            if (id == "stash") return Game.Instance.Player.SharedStash;
            if (id.StartsWith(TagPrefix)) { var lc = FindTaggedInteraction(id) as LootComponent; return lc == null ? null : lc.Loot; }
            if (id.StartsWith("unit:"))
            {
                UnitEntityData unit = FindUnit(id.Substring(5));
                return unit != null && unit.Descriptor.State.IsDead && unit.Descriptor.Inventory != Game.Instance.Player.Inventory ? unit.Descriptor.Inventory : null;
            }
            return null;
#endif
        }

        static bool StashNeedsArea(string id) { return id != "stash"; }

        /// <summary>Called from TakeLoot (host): the container this player said they took this item from comes first (n-edge E9: that player's note only).</summary>
        List<ItemsCollection> StashOrderSources(int fromPlayer, string itemGuid, List<ItemsCollection> sources)
        {
            KeyValuePair<string, float> hint;
            if (!_stashTakeHint.TryGetValue(Takehints.Key(fromPlayer, itemGuid), out hint) || hint.Value < Time.realtimeSinceStartup) return sources;
            ItemsCollection first = StashFind(hint.Key);
            if (first == null || first == Game.Instance.Player.Inventory) return sources;
            var ordered = new List<ItemsCollection> { first };
            foreach (ItemsCollection s in sources) if (s != first) ordered.Add(s);
            return ordered;
        }

#if !COOP_STUBS
        // ---------------------------------------------------------------- the hook (Main.StashTransferPrefix/Postfix)

        /// <summary>Prefix on ItemsCollection.Transfer(item, count, to, noAutoMerge): what is about to move. Null: not followed.</summary>
        public object StashBeforeTransfer(ItemsCollection from, ItemEntity item, int count, ItemsCollection to)
        {
            if (StashApplying || Session == null || item == null || item.Blueprint == null || from == to) return null;
            if (Session.Mode == SessionMode.Host ? Session.PlayerCount <= 1 : Session.Mode != SessionMode.Client || !Session.Welcomed || ApplyingRemote || !FeatureSwitches.On(FeatureSwitches.Stash)) return null;
            if (!InGame) return null;
            return new StashState { From = from, To = to, Guid = item.Blueprint.AssetGuid, Count = Math.Min(count, item.Count) };
        }

        /// <summary>Postfix: the move happened when the game returned an item.</summary>
        public void StashAfterTransfer(object state, ItemEntity moved)
        {
            var s = state as StashState;
            if (s == null || moved == null || s.Count <= 0) return;
            Player player = Game.Instance.Player;
            if (Session.Mode == SessionMode.Host)
            {
                if (Session.PlayerCount <= 1) return;
                if (s.From != player.Inventory) _stashDirty.Add(s.From);
                if (s.To != player.Inventory) _stashDirty.Add(s.To);
                return;
            }
            if (Session.Mode != SessionMode.Client || Session.AreaMismatch) return;
            if (s.From == player.Inventory)
            {
                string id = StashId(s.To);
                if (id == null) return;
                string req = Session.LocalId + "-" + (++_stashReq);
                string name = moved.Blueprint.name;
                _stashPuts[req] = new StashPut { Id = id, Guid = s.Guid, Name = name, Count = s.Count, At = Time.realtimeSinceStartup };
                _stashPending[id] = new KeyValuePair<string, float>(req, Time.realtimeSinceStartup + StashPutHold);
                Session.NoteLocalTrade(new[] { s.Guid });
                Session.SendGame("stash.put", new Dictionary<string, string> {
                    { "req", req }, { "to", id }, { "area", AreaId }, { "item", s.Guid }, { "n", s.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) }, { "name", name } });
                StashPutsSent++;
                StashSay("put-" + id, "put " + s.Count + " x " + name + " into " + StashName(id) + "; the host repeats it", false);
            }
            else if (s.To == player.Inventory)
            {
                string id = StashId(s.From);
                if (id == null) return;
                // The item itself reaches the host through the loot path (LootTake); this only names the container.
                KeyValuePair<string, float> pending;
                if (!_stashPending.TryGetValue(id, out pending) || pending.Key == "")
                    _stashPending[id] = new KeyValuePair<string, float>("", Time.realtimeSinceStartup + StashTakeHold);
                Session.SendGame("stash.from", new Dictionary<string, string> { { "from", id }, { "area", AreaId }, { "item", s.Guid }, { "n", s.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) } });
            }
        }

        static string StashName(string id)
        {
            if (id == "stash") return "the shared stash";
            if (id.StartsWith("unit:")) return "a body";
            return "a container";
        }

        // ---------------------------------------------------------------- host

        void StashApplyPut(Dictionary<string, string> v, int fromPlayer)
        {
            string req = Value(v, "req"), id = Value(v, "to"), guid = Value(v, "item"), name = Value(v, "name");
            int n;
            int.TryParse(Value(v, "n"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n);
            string why = null;
            ItemsCollection target = null;
            if (n <= 0 || guid == "") why = "the request was empty";
            else if (!InGame) why = "the host is not in the game";
            else if (StashNeedsArea(id) && Value(v, "area") != AreaId) why = "the host is in another area";
            else if ((target = StashFind(id)) == null) why = "the host cannot find that container";
            int moved = 0;
            if (why == null)
            {
                Player player = Game.Instance.Player;
                // Loose copies only: an item somebody wears on the host stays worn.
                foreach (ItemEntity item in player.Inventory.Items.ToList())
                {
                    if (moved >= n) break;
                    if (item == null || item.Blueprint == null || item.Blueprint.AssetGuid != guid || item.HoldingSlot != null) continue;
                    int take = Math.Min(item.Count, n - moved);
                    if (player.Inventory.Transfer(item, take, target) != null) moved += take;
                }
                if (moved == 0) why = "the host's party inventory has no loose " + (name == "" ? guid : name);
            }
            var answer = new Dictionary<string, string> { { "for", fromPlayer.ToString(System.Globalization.CultureInfo.InvariantCulture) }, { "req", req }, { "moved", moved.ToString(System.Globalization.CultureInfo.InvariantCulture) }, { "n", n.ToString(System.Globalization.CultureInfo.InvariantCulture) } };
            if (why != null) answer["why"] = why;
            Session.SendGameTo(fromPlayer, "stash.answer", answer);
            if (target != null && moved > 0) { _stashDirty.Remove(target); StashSendContents(id, target, req); }
            if (why != null) StashSay("refuse-" + fromPlayer, "refused " + Session.PlayerName(fromPlayer) + "'s " + n + " x " + name + " into " + StashName(id) + ": " + why, true);
            else StashSay("did-" + id, "put " + moved + " x " + name + " into " + StashName(id) + " for " + Session.PlayerName(fromPlayer) + (moved < n ? " (asked for " + n + ")" : ""), false);
        }

        void StashSendContents(string id, ItemsCollection c, string req)
        {
            var counts = StashCounts(c);
            if (counts.Count > StashMaxKinds) { StashSay("big-" + id, StashName(id) + " holds " + counts.Count + " kinds of item, too many to send; clients' copies are not corrected", false); return; }
            var v = new Dictionary<string, string> { { "id", id }, { "area", AreaId }, { "req", req ?? "" } };
            foreach (var kv in counts) v["i:" + kv.Key] = kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            SendBulk("stash.contents", v);
        }


        static Dictionary<string, int> StashCounts(ItemsCollection c)
        {
            var counts = new Dictionary<string, int>();
            foreach (ItemEntity item in c.Items)
            {
                if (item == null || item.Blueprint == null) continue;
                int had;
                counts.TryGetValue(item.Blueprint.AssetGuid, out had);
                counts[item.Blueprint.AssetGuid] = had + item.Count;
            }
            return counts;
        }

        void StashHostTick(float dt)
        {
            _stashSendTimer += dt;
            if (_stashSendTimer < StashSendInterval) return;
            _stashSendTimer = 0;
            if (_stashDirty.Count > 0)
            {
                var dirty = _stashDirty.ToList();
                _stashDirty.Clear();
                foreach (ItemsCollection c in dirty)
                {
                    string id = StashId(c);
                    if (id != null) StashSendContents(id, c, "");
                }
            }
            float now = Time.realtimeSinceStartup;
            foreach (string old in _stashTakeHint.Where(kv => kv.Value.Value < now).Select(kv => kv.Key).ToList()) _stashTakeHint.Remove(old);
        }

        // ---------------------------------------------------------------- client

        void StashOnAnswer(Dictionary<string, string> v)
        {
            if (Value(v, "for") != Session.LocalId.ToString(System.Globalization.CultureInfo.InvariantCulture)) return;
            string req = Value(v, "req");
            StashPut put;
            if (!_stashPuts.TryGetValue(req, out put)) return;
            _stashPuts.Remove(req);
            int moved;
            int.TryParse(Value(v, "moved"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out moved);
            string why = Value(v, "why");
            if (moved >= put.Count) { StashPutsDone++; return; }   // the contents message that follows clears the wait
            KeyValuePair<string, float> pending;
            if (_stashPending.TryGetValue(put.Id, out pending) && pending.Key == req) _stashPending.Remove(put.Id);
            if (moved > 0)
            {
                // Partly done: the host's contents (sent with this req) and inventory figures set both sides right.
                StashPutsDone++;
                StashSay("partial-" + put.Id, "the host had only " + moved + " of " + put.Count + " x " + put.Name + " to put into " + StashName(put.Id) + "; this copy follows the host", true);
                return;
            }
            StashPutsRefused++;
            // Refused: take the items back out of the container here, so nothing is left on this copy only.
            int back = 0;
            ItemsCollection c = StashFind(put.Id);
            if (c != null)
            {
                Player player = Game.Instance.Player;
                StashApplying = true;
                try
                {
                    foreach (ItemEntity item in c.Items.ToList())
                    {
                        if (back >= put.Count) break;
                        if (item == null || item.Blueprint == null || item.Blueprint.AssetGuid != put.Guid) continue;
                        int take = Math.Min(item.Count, put.Count - back);
                        if (c.Transfer(item, take, player.Inventory) != null) back += take;
                    }
                }
                finally { StashApplying = false; }
                Session.NoteLocalTrade(new[] { put.Guid });   // not a pick-up: keep the loot path from reporting it
            }
            StashSay("refused-" + put.Id, "the host refused to put " + put.Count + " x " + put.Name + " into " + StashName(put.Id) + " (" + (why == "" ? "no reason given" : why) + "); " + (back > 0 ? back + " taken back into the party inventory" : "the inventory follows the host"), true);
        }

        void StashOnContents(Dictionary<string, string> v)
        {
            string id = Value(v, "id");
            if (id == "") return;
            if (StashNeedsArea(id) && Value(v, "area") != AreaId) return;
            KeyValuePair<string, float> pending;
            if (_stashPending.TryGetValue(id, out pending))
            {
                string req = Value(v, "req");
                if (pending.Key != "" && req == pending.Key) _stashPending.Remove(id);
                else if (pending.Value > Time.realtimeSinceStartup) { _stashLatest[id] = v; return; }
                else _stashPending.Remove(id);
            }
            _stashLatest[id] = v;
            StashApplyLatest();
        }

        bool StashLootWindowOpen()
        {
            var ui = Game.Instance.UI;
            return ui != null && ui.LootWindowController != null && ui.LootWindowController.IsShow;
        }

        void StashApplyLatest()
        {
            if (_stashLatest.Count == 0) return;
            bool open = StashLootWindowOpen();
            if (open && (!FeatureSwitches.On(FeatureSwitches.LootRefresh) || !LootwinMayApplyOpen())) return;   // switches: off = applied once the window is closed, as before   // lootwin: applied to an open window too, which is refreshed below
            int appliedBefore = StashContentsApplied;
            float now = Time.realtimeSinceStartup;
            foreach (string id in _stashLatest.Keys.ToList())
            {
                KeyValuePair<string, float> pending;
                if (_stashPending.TryGetValue(id, out pending))
                {
                    if (pending.Value > now) continue;
                    _stashPending.Remove(id);
                }
                Dictionary<string, string> v = _stashLatest[id];
                _stashLatest.Remove(id);
                if (StashNeedsArea(id) && Value(v, "area") != AreaId) continue;
                ItemsCollection c = StashFind(id);
                if (c == null) { StashSay("nofind-" + id, "the host changed " + StashName(id) + " (" + id + ") that this copy cannot find", false); continue; }
                StashMatch(id, c, v);
            }
            if (open) LootwinRefreshOpen(StashContentsApplied - appliedBefore);
        }

        void StashMatch(string id, ItemsCollection c, Dictionary<string, string> v)
        {
            var host = new Dictionary<string, int>();
            foreach (var kv in v)
            {
                if (!kv.Key.StartsWith("i:")) continue;
                int n;
                if (int.TryParse(kv.Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n) && n > 0) host[kv.Key.Substring(2)] = n;
            }
            Dictionary<string, int> here = StashCounts(c);
            if (GuardCountsDiffer(host, here) && !Guard.Allow("container.match", id)) return;
            int added = 0, removed = 0;
            StashApplying = true;
            try
            {
                foreach (var kv in host)
                {
                    int have;
                    here.TryGetValue(kv.Key, out have);
                    if (have >= kv.Value) continue;
                    BlueprintItem bp = DlcsaveItem(kv.Key, StashName(id) + " item");
                    if (bp == null) continue;   // said once
                    DlcsaveAdd(c, bp, kv.Value - have);
                    added += kv.Value - have;
                }
                foreach (var kv in here)
                {
                    int want;
                    host.TryGetValue(kv.Key, out want);
                    if (kv.Value <= want) continue;
                    BlueprintItem bp = DlcsaveItem(kv.Key, StashName(id) + " item");
                    if (bp == null) continue;
                    c.Remove(bp, kv.Value - want);
                    removed += kv.Value - want;
                }
            }
            finally { StashApplying = false; }
            if (added + removed == 0) return;
            if (id == "stash") ItemstateAfterMatch();   // itemstate part
            StashContentsApplied++;
            StashSay("match-" + id, StashName(id) + " matched to the host: " + added + " item(s) added, " + removed + " removed", false);
        }

        void StashTick(float dt)
        {
            if (Session == null) return;
            if (Session.Mode == SessionMode.Host && InGame && Session.PlayerCount > 1) { StashHostTick(dt); return; }
            _stashDirty.Clear(); _stashTakeHint.Clear();
            if (Session.Mode != SessionMode.Client || !Session.Welcomed || !InGame)
            {
                _stashPuts.Clear(); _stashPending.Clear(); _stashLatest.Clear();
                return;
            }
            float now = Time.realtimeSinceStartup;
            if (_stashPuts.Count > 0)   // #152: no query over an empty table every frame
            foreach (var kv in _stashPuts.Where(p => now - p.Value.At > StashPutHold).ToList())
            {
                _stashPuts.Remove(kv.Key);
                StashSay("noanswer-" + kv.Value.Id, "the host did not answer about " + kv.Value.Count + " x " + kv.Value.Name + " put into " + StashName(kv.Value.Id) + "; this copy follows the host's figures", true);
            }
            StashApplyLatest();
        }

        bool OnStashMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            switch (topic)
            {
                case "stash.put":
                    if (Session.Mode == SessionMode.Host) StashApplyPut(v, fromPlayer);
                    return true;
                case "stash.from":
                    if (Session.Mode == SessionMode.Host && InGame && (!StashNeedsArea(Value(v, "from")) || Value(v, "area") == AreaId) && Value(v, "item") != "")
                    {
                        _stashTakeHint[Takehints.Key(fromPlayer, Value(v, "item"))] = new KeyValuePair<string, float>(Value(v, "from"), Time.realtimeSinceStartup + 6f);
                        LootwinNoteFrom(v, fromPlayer);   // lootwin: and how many, so the host takes them from that container only
                    }
                    return true;
                case "stash.answer":
                    if (Session.Mode == SessionMode.Client && InGame) StashOnAnswer(v);
                    return true;
                case "stash.contents":
                    if (Session.Mode == SessionMode.Client && Session.Welcomed && InGame && FeatureSwitches.On(FeatureSwitches.Stash)) StashOnContents(v);
                    return true;
            }
            return false;
        }

        /// <summary>State check: the shared stash, report-only (an "info." key).</summary>
        void StashDigestKeys(Dictionary<string, string> d)
        {
            ItemsCollection stash = Game.Instance.Player.SharedStash;
            if (stash == null) return;
            Dictionary<string, int> counts = StashCounts(stash);
            d["info.stash"] = counts.Count + ":" + counts.Values.Sum() + ":" + Fingerprint(counts.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value));
        }

        // ---------------------------------------------------------------- test bot

        /// <summary>Bot actions: stash; stash-put &lt;item name part|any&gt; [count] [opened]. Null: not one of these.</summary>
        string BotStash(string[] w)
        {
            Game game = Game.Instance;
            if (w[0] == "stash")
            {
                var parts = new List<string>();
                Dictionary<string, int> s = StashCounts(game.Player.SharedStash);
                var d = new Dictionary<string, string>();
                StashDigestKeys(d);
                parts.Add("shared stash " + s.Count + " kind(s), " + s.Values.Sum() + " item(s) [" + d["info.stash"] + "]");
                if (_botLoot != null)
                {
                    string id = StashId(_botLoot);
                    Dictionary<string, int> o = StashCounts(_botLoot);
                    parts.Add("opened " + (id ?? "(not followed)") + " " + o.Count + " kind(s), " + o.Values.Sum() + " item(s) [" + Fingerprint(o.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value)) + "]");
                }
                parts.Add("puts sent " + StashPutsSent + ", done " + StashPutsDone + ", refused " + StashPutsRefused + ", waiting " + _stashPuts.Count + "; corrections " + StashContentsApplied);
                return "ok: " + string.Join("; ", parts.ToArray());
            }
            if (w[0] == "stash-put")
            {
                if (w.Length < 2) return "fail: stash-put <item name part|any> [count] [opened]";
                int count = 1;
                bool opened = false;
                for (int i = 2; i < w.Length; i++)
                {
                    if (w[i] == "opened") opened = true;
                    else if (!int.TryParse(w[i], out count) || count <= 0) return "fail: count must be a positive number";
                }
                ItemsCollection target = opened ? _botLoot : game.Player.SharedStash;
                if (target == null) return "fail: nothing was opened (loot-chest or loot-body first)";
                ItemEntity pick = null;
                foreach (ItemEntity item in game.Player.Inventory.Items)
                {
                    if (item == null || item.Blueprint == null || item.HoldingSlot != null || LooksLikeCoins(item)) continue;
                    if (w[1] != "any" && item.Blueprint.name.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) < 0) continue;
                    pick = item; break;
                }
                if (pick == null) return "skip: no loose item " + (w[1] == "any" ? "" : "named like '" + w[1] + "' ") + "in the party inventory";
                string name = pick.Blueprint.name;
                int n = Math.Min(count, pick.Count);
                string id = StashId(target);
                ItemEntity moved = game.Player.Inventory.Transfer(pick, n, target);
                if (moved == null) return "fail: the game did not move " + name;
                return "ok: put " + n + " x " + name + " into " + (id ?? "an unfollowed collection") + (Session.Mode == SessionMode.Client ? " (sent to the host)" : "");
            }
            return null;
        }
#endif
        #endregion
    }
}

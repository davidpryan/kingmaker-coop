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
    // Part of GameBridge: the "loot" part (see the region comments). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
#if !COOP_STUBS
        #region loot
        // ================================================================ loot: the host is the truth for what a container holds
        //
        // Seen in the owner's first two-computer session (2026-11-29): player 2 looted a chest their own character had
        // opened, and the host found most of those items nowhere ("found 0 in the host's loot"); the next belongings sync
        // took them away again. Player 2's copy showed contents that were not the host's.
        //
        // What the game's code says about where container contents come from (read in the IL, not seen running):
        // - A chest (LootComponent): LootPersistentData is made by LootComponent.CreateInteractionData() from
        //   MapObjectLoot (the BlueprintLoot tables' fixed LootEntry Item/Count lists) when the map object's data is
        //   first made, i.e. on the first visit to the area; OnDataSetted -> LootPersistentData.UpdateLoot only adds
        //   what later blueprint versions added. No dice: two copies make the same list from the same blueprints.
        //   (TrashLootSettings.Fill/RandomizeLoot is called only by the dungeon generator of Beneath the Stolen Lands.)
        // - A body: AddLoot.OnEntityCreated -> BlueprintUnitLoot.GenerateItems() (LootRandomItem and friends) puts
        //   random items into the unit's inventory when the unit is made, so units spawned on a copy (not loaded from
        //   the shared save) carry different rolls on each copy.
        // - The contents also part when the two copies took different things before (a stale window, a take the host
        //   could not repeat, a container one copy could not find).
        // So whichever way they parted, the fix is the same: the client shows the host's list.
        //
        // - Client, a loot window is about to open for this player's character (LootWindowController
        //   .HandleLootInterraction, both overloads; after the "seen" part has let it through): the window waits; the
        //   client sends "loot.ask" with the container ids (the stash part's ids: "stash", "mo:<map object>#<i>#<type>",
        //   "unit:<host unit id>"). The host answers "loot.contents" with each container's blueprint counts; the client
        //   makes its containers match (the stash part's matching, with its own hook switched off) and then opens the
        //   window the game asked for. Without an answer within LootWaitSeconds the window opens with this copy's
        //   contents (as before), and the late answer is applied once the window is closed.
        // - Client, on arriving in an area: "loot.ask" with all=1; the host sends every container and body in the area
        //   ("loot.all", bulk lane), and the client matches the ones it has, so markers and bodies agree before anyone
        //   opens them.
        // - Host: TakeLoot also looks at containers whose view is not active (FindObjectsOfType misses those), and
        //   counts takes that found fewer items than asked (bot action loot-stats).
        // The client's own rolls (AddLoot) are not blocked: a body without items would not be lootable here at all.
        // They never reach the party inventory on their own; the window that could hand them out now shows the host's.

        const float LootWaitSeconds = 1f;      // client: a loot window waits at most this long for the host's list (more on a slow link: LootWaitNow)
        /// <summary>The wait, grown with the round trip (up to 4 s): a body this copy rolled loot for itself (AddLoot on a spawned unit) is
        /// otherwise shown with this copy's own roll on a slow link and then replaced when the host's list comes (the flicker).</summary>
        float LootWaitNow { get { return Session == null ? LootWaitSeconds : (float)Session.LagAllowance(LootWaitSeconds, 2, 4); } }
        const float LootAllAskAfter = 3f;      // client: ask for the whole area this long after arriving
        const float LootAllAskAgain = 20f;     // client: ask once more if no answer came
        const int LootAllPerMessage = 1000;    // host: item entries per "loot.all" message

        class LootOpen
        {
            public string Req, Area;
            public List<string> Ids;
            public UnitEntityData Unit;
            public ItemsCollection Items;
            public string Name;
            public Kingmaker.View.EntityViewBase[] Objects;
            public LootContainerType Type;
            public Action Close;
            public float At;
        }

        LootOpen _lootOpen;
        bool _lootReleasing;
        int _lootReq;
        readonly Dictionary<string, float> _lootLate = new Dictionary<string, float>();                // client: req -> when asked (answer may come late)
        readonly Dictionary<string, string> _lootHostPrint = new Dictionary<string, string>();          // client: id -> host's fingerprint at the last answer
        readonly Dictionary<string, string> _lootMatchedPrint = new Dictionary<string, string>();       // client: id -> this copy's fingerprint right after matching
        string _lootAllArea = "";
        float _lootAllTimer;
        int _lootAllAsks;
        bool _lootAllDone;
        readonly HeldParts _lootAllHeld = new HeldParts();   // #34: every part that came while a loot window was open, not only the last
        string _botLootId;
        public int LootAsks, LootAnswered, LootTimeouts, LootLate, LootMatched, LootMissing, LootAllApplied;
        public int LootAnswersSent;
        /// <summary>Host: the client pick-ups since the last reset (#190: refusals a scenario asked for are no fault).</summary>
        public readonly LootTakeBook LootBook = new LootTakeBook();
        readonly Dictionary<string, float> _lootSaidAt = new Dictionary<string, float>();

        void LootSay(string key, string text)
        {
            float now = Time.realtimeSinceStartup, at;
            if (_lootSaidAt.TryGetValue(key, out at) && now - at < 5f) return;
            _lootSaidAt[key] = now;
            Log("Co-op: " + text);
        }

        static string LootPrint(Dictionary<string, int> counts)
        {
            return counts.Count + ":" + counts.Values.Sum() + ":" + Fingerprint(counts.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value));
        }

        // ---------------------------------------------------------------- client: the loot window waits for the host

        /// <summary>The container ids of the objects a loot window would show (map-object containers and bodies).</summary>
        List<string> LootIdsOf(Kingmaker.View.EntityViewBase[] objects)
        {
            var ids = new List<string>();
            if (objects == null) return ids;
            Player player = Game.Instance.Player;
            var party = new HashSet<UnitEntityData>(player.ControllableCharacters);
            foreach (Kingmaker.View.EntityViewBase o in objects)
            {
                if (o == null) continue;
                string id = null;
                var lc = o.InteractionComponent as LootComponent;
                if (lc != null)
                {
                    ItemsCollection c = null;
                    try { c = lc.Loot; } catch (Exception) { }
                    if (c == null) continue;
                    id = c == player.SharedStash ? "stash" : InteractionTag(lc);
                }
                else
                {
                    var unit = o.Data as UnitEntityData;
                    if (unit != null && unit.Descriptor.State.IsDead && !party.Contains(unit) && unit.Descriptor.Inventory != null) id = "unit:" + HostId(unit);
                }
                if (!string.IsNullOrEmpty(id) && !ids.Contains(id)) ids.Add(id);
            }
            return ids;
        }

        /// <summary>
        /// Hook (Main, after LootWindowAllowed): a loot window is about to open on this copy. On a joined client it
        /// is held back until the host's list of what the containers hold has arrived (at most LootWaitSeconds).
        /// False skips the original; the window is opened again from LootRelease.
        /// </summary>
        public bool LootWindowWait(UnitEntityData unit, ItemsCollection loot, string name, Kingmaker.View.EntityViewBase[] objects, LootContainerType type, Action close, bool withObjects)
        {
            if (_lootReleasing || !FeatureSwitches.On(FeatureSwitches.LootWait)) return true;   // switches: off = the window opens at once
            if (Session == null || Session.Mode != SessionMode.Client || !Session.Welcomed || !InGame || Session.AreaMismatch) return true;
            if (StashLootWindowOpen()) return true;   // the game hides the open window first and calls again
            List<string> ids;
            if (withObjects) ids = LootIdsOf(objects);
            else { ids = new List<string>(); string id = StashId(loot); if (id != null) ids.Add(id); }
            if (ids.Count == 0) return true;
            if (_lootOpen != null && _lootOpen.Ids.SequenceEqual(ids))
            {
                // The same containers again (a second click): one ask is enough; the newest call is the one opened.
                _lootOpen.Unit = unit; _lootOpen.Items = loot; _lootOpen.Name = name; _lootOpen.Objects = withObjects ? objects : null; _lootOpen.Type = type;
                if (close != null) _lootOpen.Close = close;
                return false;
            }
            if (_lootOpen != null)
            {
                // A second container was opened before the first one's list came: the first one is dropped.
                LootOpen old = _lootOpen;
                _lootOpen = null;
                LootSay("dropped", "a loot window that was waiting for the host's list was replaced by another one");
                try { if (old.Close != null) old.Close(); } catch (Exception) { }
            }
            string req = Session.LocalId.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-l" + (++_lootReq);
            _lootOpen = new LootOpen { Req = req, Area = AreaId, Ids = ids, Unit = unit, Items = loot, Name = name, Objects = withObjects ? objects : null, Type = type, Close = close, At = Time.realtimeSinceStartup };
            _lootLate[req] = Time.realtimeSinceStartup;
            var v = new Dictionary<string, string> { { "req", req }, { "area", AreaId }, { "n", ids.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) } };
            for (int k = 0; k < ids.Count; k++) v["id" + k] = ids[k];
            Session.SendGame("loot.ask", v);
            LootAsks++;
            LootSay("ask", "asked the host what " + (ids.Count == 1 ? StashName(ids[0]) : ids.Count + " containers") + " hold" + (ids.Count == 1 ? "s" : "") + " before opening the loot window (" + string.Join(", ", ids.ToArray()) + ")");
            return false;
        }

        /// <summary>Client: open the window that was held back (or give up on it when the area changed).</summary>
        void LootRelease(string why)
        {
            LootOpen p = _lootOpen;
            _lootOpen = null;
            if (p == null) return;
            var ui = Game.Instance.UI;
            Kingmaker.UI.Loot.LootWindowController lw = ui != null ? ui.LootWindowController : null;
            if (!InGame || AreaId != p.Area || lw == null || p.Unit == null || p.Unit.Descriptor.State.IsDead)
            {
                LootSay("release-drop", "a loot window that waited for the host was not opened: " + (!InGame || AreaId != p.Area ? "the area changed" : lw == null ? "no loot window here" : "the character is down"));
                try { if (p.Close != null) p.Close(); } catch (Exception) { }
                return;
            }
            _lootReleasing = true;
            try
            {
                if (p.Objects != null) lw.HandleLootInterraction(p.Unit, p.Objects, p.Type, p.Close);
                else lw.HandleLootInterraction(p.Unit, p.Items, p.Name);
            }
            catch (Exception ex) { LootSay("release-fail", "could not open the loot window: " + ex.Message); }
            finally { _lootReleasing = false; }
            if (why != null) LootSay("release-" + why, "loot window opened " + why);
        }

        /// <summary>The "i:&lt;guid&gt;" counts of container k in a loot message.</summary>
        static Dictionary<string, int> LootCountsIn(Dictionary<string, string> v, int k)
        {
            var counts = new Dictionary<string, int>();
            string prefix = k.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":";
            foreach (var kv in v)
            {
                if (!kv.Key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                int n;
                if (int.TryParse(kv.Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n) && n > 0) counts[kv.Key.Substring(prefix.Length)] = n;
            }
            return counts;
        }

        static Dictionary<string, string> LootAsStashContents(string id, string area, Dictionary<string, int> counts)
        {
            var d = new Dictionary<string, string> { { "id", id }, { "area", area }, { "req", "" } };
            foreach (var kv in counts) d["i:" + kv.Key] = kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return d;
        }

        bool LootStashBusy(string id)
        {
            KeyValuePair<string, float> pending;
            return _stashPending.TryGetValue(id, out pending) && pending.Value > Time.realtimeSinceStartup;
        }

        /// <summary>Client: make one container match the host's counts now. True if anything changed.</summary>
        bool LootMatchNow(string id, ItemsCollection c, Dictionary<string, int> host)
        {
            string before = LootPrint(StashCounts(c));
            StashMatch(id, c, LootAsStashContents(id, AreaId, host));
            string after = LootPrint(StashCounts(c));
            _lootMatchedPrint[id] = after;
            if (before == after) return false;
            LootMatched++;
            return true;
        }

        void LootOnContents(Dictionary<string, string> v)
        {
            if (Value(v, "for") != Session.LocalId.ToString(System.Globalization.CultureInfo.InvariantCulture)) return;
            string req = Value(v, "req"), area = Value(v, "area");
            bool forOpen = _lootOpen != null && _lootOpen.Req == req;
            bool known = _lootLate.ContainsKey(req);
            _lootLate.Remove(req);
            if (!forOpen && !known) return;
            int n;
            int.TryParse(Value(v, "n"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n);
            int changed = 0, missing = 0;
            var notes = new List<string>();
            for (int k = 0; k < n && k < 200; k++)
            {
                string id = Value(v, "id" + k), state = Value(v, "s" + k);
                if (id == "") continue;
                if (state != "ok") { missing++; LootMissing++; notes.Add(id + ": " + (state == "" ? "not found on the host" : state)); continue; }
                if (StashNeedsArea(id) && area != AreaId) continue;
                Dictionary<string, int> host = LootCountsIn(v, k);
                _lootHostPrint[id] = LootPrint(host);
                ItemsCollection c = StashFind(id);
                if (c == null) { notes.Add(id + ": not found here"); continue; }
                if (LootStashBusy(id)) { notes.Add(id + ": a put or take of this player's waits for the host"); continue; }
                if (forOpen) { if (LootMatchNow(id, c, host)) changed++; }
                else StashOnContents(LootAsStashContents(id, area, host));   // the window is open: applied when it closes
            }
            if (missing > 0 || notes.Count > 0) LootSay("notes", "the host's list of loot: " + string.Join("; ", notes.ToArray()) + (missing > 0 ? "; this copy's contents are kept for those" : ""));
            if (forOpen)
            {
                LootAnswered++;
                if (changed > 0) LootSay("matched", changed + " container(s) here held other items than on the host; they now hold the host's, before the loot window opens");
                LootRelease(null);
            }
            else
            {
                LootLate++;
                LootSay("late", "the host's list of loot came after the window had opened; it is applied to the open window");
            }
        }

        void LootOnAll(Dictionary<string, string> v)
        {
            if (Value(v, "for") != Session.LocalId.ToString(System.Globalization.CultureInfo.InvariantCulture)) return;
            if (Value(v, "area") != AreaId) return;
            if (StashLootWindowOpen() || _lootOpen != null)
            {
                // #34: each part is kept (one field used to hold only the last one; the others were never applied or asked for again).
                if (_lootAllHeld.Hold(v)) LootSay("all-held", "the host's list of this area's loot (part " + Value(v, "part") + " of " + Value(v, "parts") + ") is kept until the loot window is closed");
                else LootSay("all-held-full", "too many parts of the host's list of this area's loot are waiting for the loot window to close; one was dropped (each container is still matched when it is opened)");
                return;
            }
            _lootAllDone = true;
            int n, changed = 0, notHere = 0, busy = 0;
            int.TryParse(Value(v, "n"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n);
            for (int k = 0; k < n && k < 5000; k++)
            {
                string id = Value(v, "id" + k);
                if (id == "") continue;
                Dictionary<string, int> host = LootCountsIn(v, k);
                _lootHostPrint[id] = LootPrint(host);
                ItemsCollection c = StashFind(id);
                if (c == null) { notHere++; continue; }
                if (LootStashBusy(id)) { busy++; continue; }
                // Quietly: a summary line instead of one per container.
                string before = LootPrint(StashCounts(c));
                if (before == _lootHostPrint[id]) { _lootMatchedPrint[id] = before; continue; }
                _stashSaidAt["match-" + id] = Time.realtimeSinceStartup;
                if (LootMatchNow(id, c, host)) changed++;
            }
            LootAllApplied++;
            LootSay("all-" + Value(v, "part"), "the host's contents of " + n + " container(s) and bodies in this area arrived (part " + Value(v, "part") + " of " + Value(v, "parts") + "): " + changed + " made to match"
                + (notHere > 0 ? ", " + notHere + " not found here" : "") + (busy > 0 ? ", " + busy + " left alone while a move waits" : ""));
        }

        // ---------------------------------------------------------------- host

        void LootOnAsk(Dictionary<string, string> v, int fromPlayer)
        {
            if (Value(v, "all") == "1") { LootSendAll(v, fromPlayer); return; }
            string req = Value(v, "req"), area = Value(v, "area");
            int n;
            int.TryParse(Value(v, "n"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n);
            var answer = new Dictionary<string, string> { { "for", fromPlayer.ToString(System.Globalization.CultureInfo.InvariantCulture) }, { "req", req }, { "area", AreaId } };
            int entries = 0, sent = 0;
            for (int k = 0; k < n && k < 200; k++)
            {
                string id = Value(v, "id" + k);
                if (id == "") continue;
                string key = sent.ToString(System.Globalization.CultureInfo.InvariantCulture);
                answer["id" + key] = id;
                sent++;
                ItemsCollection c = null;
                if (!InGame) { answer["s" + key] = "the host is not in the game"; continue; }
                if (StashNeedsArea(id) && area != AreaId) { answer["s" + key] = "the host is in another area"; continue; }
                c = StashFind(id);
                if (c == null) { answer["s" + key] = "not found on the host"; continue; }
                // Nothing to generate here: a chest's list was made with its map object's data (see the region notes),
                // a body's with the unit. The host's list is what it holds now.
                Dictionary<string, int> counts = StashCounts(c);
                if (counts.Count > StashMaxKinds) { answer["s" + key] = "too many kinds of item to send"; continue; }
                answer["s" + key] = "ok";
                foreach (var kv in counts) answer[key + ":" + kv.Key] = kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                entries += counts.Count;
            }
            answer["n"] = sent.ToString(System.Globalization.CultureInfo.InvariantCulture);
            // A window waits for this: the normal lane unless it is very large (the shared stash can be).
            if (entries > 400) SendBulkTo(fromPlayer, "loot.contents", answer); else Session.SendGameTo(fromPlayer, "loot.contents", answer);
            LootAnswersSent++;
            LootSay("answered-" + fromPlayer, "sent " + Session.PlayerName(fromPlayer) + " the host's contents of " + sent + " container(s) before their loot window opens");
        }

        /// <summary>Every container (map objects, also those whose view is not active) and body of a dead non-party unit here.</summary>
        List<KeyValuePair<string, ItemsCollection>> LootAllHere()
        {
            var list = new List<KeyValuePair<string, ItemsCollection>>();
            var seen = new HashSet<ItemsCollection>();
            Player player = Game.Instance.Player;
            foreach (MapObjectEntityData d in Game.Instance.State.MapObjects)
            {
                MapObjectView view = d == null ? null : d.View;
                if (view == null || view.Interactions == null) continue;
                foreach (InteractionComponent ic in view.Interactions)
                {
                    var lc = ic as LootComponent;
                    if (lc == null) continue;
                    ItemsCollection c = null;
                    try { c = lc.Loot; } catch (Exception) { }
                    if (c == null || c == player.SharedStash || c == player.Inventory || !seen.Add(c)) continue;
                    string tag = InteractionTag(lc);
                    if (tag != "") list.Add(new KeyValuePair<string, ItemsCollection>(tag, c));
                }
            }
            var party = new HashSet<UnitEntityData>(player.ControllableCharacters);
            foreach (UnitEntityData unit in Game.Instance.State.Units)
            {
                if (unit == null || !unit.IsInGame || !unit.Descriptor.State.IsDead || party.Contains(unit)) continue;
                ItemsCollection c = unit.Descriptor.Inventory;
                if (c == null || c == player.Inventory || !seen.Add(c)) continue;
                list.Add(new KeyValuePair<string, ItemsCollection>("unit:" + HostId(unit), c));
            }
            return list;
        }

        void LootSendAll(Dictionary<string, string> v, int fromPlayer)
        {
            if (!InGame || Value(v, "area") != AreaId) return;   // the client asks again in the right area
            var parts = new List<Dictionary<string, string>>();
            Dictionary<string, string> cur = null;
            int k = 0, entries = 0;
            foreach (var kv in LootAllHere())
            {
                Dictionary<string, int> counts = StashCounts(kv.Value);
                if (counts.Count > StashMaxKinds) continue;
                if (cur == null || entries + counts.Count > LootAllPerMessage)
                {
                    if (cur != null) { cur["n"] = k.ToString(System.Globalization.CultureInfo.InvariantCulture); parts.Add(cur); }
                    cur = new Dictionary<string, string> { { "for", fromPlayer.ToString(System.Globalization.CultureInfo.InvariantCulture) }, { "area", AreaId } };
                    k = 0; entries = 0;
                }
                string key = k.ToString(System.Globalization.CultureInfo.InvariantCulture);
                cur["id" + key] = kv.Key;
                foreach (var c in counts) cur[key + ":" + c.Key] = c.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                entries += counts.Count; k++;
            }
            if (cur == null) cur = new Dictionary<string, string> { { "for", fromPlayer.ToString(System.Globalization.CultureInfo.InvariantCulture) }, { "area", AreaId } };
            cur["n"] = k.ToString(System.Globalization.CultureInfo.InvariantCulture);
            parts.Add(cur);
            for (int i = 0; i < parts.Count; i++)
            {
                parts[i]["part"] = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                parts[i]["parts"] = parts.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                SendBulkTo(fromPlayer, "loot.all", parts[i]);   // n-edge E5: the answer to one player's ask; the others drop it ("for")
            }
            LootSay("all-sent-" + fromPlayer, "sent " + Session.PlayerName(fromPlayer) + " the contents of every container and body in this area (" + parts.Count + " message(s))");
        }

        /// <summary>Called from TakeLoot and TakeGold (host): LootSources plus containers of map objects whose view FindObjectsOfType did not return.</summary>
        List<ItemsCollection> LootWithMore(List<ItemsCollection> sources)
        {
            if (Session == null || Session.Mode != SessionMode.Host) return sources;
            try
            {
                var have = new HashSet<ItemsCollection>(sources);
                foreach (var kv in LootAllHere())
                    if (kv.Key.StartsWith(TagPrefix, StringComparison.Ordinal) && have.Add(kv.Value)) sources.Add(kv.Value);
            }
            catch (Exception ex) { LootSay("more-sources", "could not list containers whose view is not active: " + ex.Message); }
            return sources;
        }

        /// <summary>Called from TakeLoot (host): what a client's pick-up asked for and what was found.</summary>
        void LootNoteTake(string itemGuid, int asked, int found)
        {
            if (Session == null || Session.Mode != SessionMode.Host) return;
            LootBook.Note(asked, found, LootwinRefusedInTake);
        }

        // ---------------------------------------------------------------- tick and messages

        void LootTick(float dt)
        {
            if (Session == null || Session.Mode != SessionMode.Client || !Session.Welcomed || !InGame)
            {
                if (_lootOpen != null) LootRelease(null);
                _lootLate.Clear(); _lootAllArea = ""; _lootAllHeld.Clear();
                return;
            }
            float now = Time.realtimeSinceStartup;
            float lootWait = LootWaitNow;
            if (_lootOpen != null && now - _lootOpen.At > lootWait)
            {
                LootTimeouts++;
                LootRelease("with this copy's contents: the host's list did not come within " + lootWait.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s");
            }
            if (_lootLate.Count > 0)   // #152: no query over an empty table every frame
                foreach (string old in _lootLate.Where(kv => now - kv.Value > 30f).Select(kv => kv.Key).ToList()) _lootLate.Remove(old);
            if (_lootAllHeld.Count > 0 && !StashLootWindowOpen() && _lootOpen == null)
                foreach (var held in _lootAllHeld.Release()) LootOnAll(held);   // in part order; a window opened meanwhile keeps the rest again

            string area = AreaId;
            if (area != _lootAllArea) { _lootAllArea = area; _lootAllTimer = 0; _lootAllAsks = 0; _lootAllDone = false; _lootAllHeld.Clear(); _lootHostPrint.Clear(); _lootMatchedPrint.Clear(); }
            if (_lootAllDone || _lootAllAsks >= 2 || Session.AreaMismatch || !FeatureSwitches.On(FeatureSwitches.LootLists)) return;
            _lootAllTimer += dt;
            if (_lootAllTimer < (_lootAllAsks == 0 ? LootAllAskAfter : LootAllAskAgain)) return;
            _lootAllTimer = 0; _lootAllAsks++;
            Session.SendGame("loot.ask", new Dictionary<string, string> { { "all", "1" }, { "area", area } });
        }

        bool OnLootMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            switch (topic)
            {
                case "loot.ask":
                    if (Session.Mode == SessionMode.Host) LootOnAsk(v, fromPlayer);
                    return true;
                case "loot.contents":
                    if (Session.Mode == SessionMode.Client && Session.Welcomed && InGame) LootOnContents(v);
                    return true;
                case "loot.body":   // Deathloot.Topic; thread "deathloot": a body's contents after the death
                    if (Session.Mode == SessionMode.Client && Session.Welcomed && InGame && FeatureSwitches.On(FeatureSwitches.LootLists)) DeathlootOnBody(v);
                    return true;
                case "loot.all":
                    if (Session.Mode == SessionMode.Client && Session.Welcomed && InGame && FeatureSwitches.On(FeatureSwitches.LootLists)) LootOnAll(v);
                    return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- test bot

        /// <summary>A container by id ("stash", "mo:...", "unit:..."), "opened" (the bot's last), or a part of its object's name.</summary>
        KeyValuePair<string, ItemsCollection> LootBotFind(string what, UnitEntityData near)
        {
            if (what == "opened")
                return _botLoot == null ? new KeyValuePair<string, ItemsCollection>(null, null) : new KeyValuePair<string, ItemsCollection>(_botLootId ?? StashId(_botLoot), _botLoot);
            if (what == "stash" || what.StartsWith(TagPrefix, StringComparison.Ordinal) || what.StartsWith("unit:", StringComparison.Ordinal))
                return new KeyValuePair<string, ItemsCollection>(what, StashFind(what));
            KeyValuePair<string, ItemsCollection> best = new KeyValuePair<string, ItemsCollection>(null, null);
            float bestDistance = float.MaxValue;
            Vector3 from = near != null ? near.Position : Vector3.zero;
            foreach (MapObjectEntityData d in Game.Instance.State.MapObjects)
            {
                MapObjectView view = d == null ? null : d.View;
                if (view == null || view.Interactions == null || view.name.IndexOf(what, StringComparison.OrdinalIgnoreCase) < 0) continue;
                foreach (InteractionComponent ic in view.Interactions)
                {
                    var lc = ic as LootComponent;
                    if (lc == null) continue;
                    ItemsCollection c = null;
                    try { c = lc.Loot; } catch (Exception) { }
                    if (c == null) continue;
                    float distance = Vector3.Distance(view.transform.position, from);
                    if (distance < bestDistance) { bestDistance = distance; best = new KeyValuePair<string, ItemsCollection>(c == Game.Instance.Player.SharedStash ? "stash" : InteractionTag(lc), c); }
                }
            }
            return best;
        }

        /// <summary>Bot actions: loot-contents &lt;name|id|opened&gt;, loot-open &lt;member&gt; &lt;name|id&gt;, loot-stats [reset]. Null: not one of these.</summary>
        string BotLoot(string[] w)
        {
            Game game = Game.Instance;
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            if (w[0] == "loot-contents")
            {
                if (w.Length < 2) return "fail: loot-contents <container name part|id|opened>";
                var found = LootBotFind(w[1], game.Player.MainCharacter.Value);
                if (found.Value == null) return "fail: no container '" + w[1] + "' here";
                string id = found.Key ?? "(not followed)";
                Dictionary<string, int> counts = StashCounts(found.Value);
                string here = LootPrint(counts);
                string items = string.Join(", ", counts.OrderBy(kv => kv.Key, StringComparer.Ordinal).Take(12).Select(kv =>
                {
                    BlueprintItem bp = ResourcesLibrary.TryGetBlueprint<BlueprintItem>(kv.Key);
                    return kv.Value + " x " + (bp != null ? bp.name : kv.Key);
                }).ToArray());
                string line = id + " holds " + here + (items != "" ? " (" + items + ")" : " (empty)");
                if (Session != null && Session.Mode == SessionMode.Client)
                {
                    string host, matched;
                    if (!_lootHostPrint.TryGetValue(id, out host)) return "ok: " + line + "; no list from the host for it yet";
                    _lootMatchedPrint.TryGetValue(id, out matched);
                    // Right after the host's list was applied this copy must hold exactly that list.
                    if (matched != null && matched != host) return "fail: " + line + "; after matching it held " + matched + " but the host's list was " + host;
                    if (matched == here && here != host) return "fail: " + line + "; the host's list was " + host;
                    return "ok: " + line + "; host's last list " + host + (here == host ? " (same)" : " (changed here since: items taken or put)");
                }
                return "ok: " + line;
            }
            if (w[0] == "loot-open")
            {
                if (w.Length < 3) return "fail: loot-open <member> <container name part|id>";
                UnitEntityData unit = BotUnit(w[1]);
                if (unit == null) return "fail: no party member '" + w[1] + "'";
                var found = LootBotFind(w[2], unit);
                if (found.Value == null || found.Key == null || !found.Key.StartsWith(TagPrefix, StringComparison.Ordinal)) return "fail: no container named like '" + w[2] + "' here";
                var lc = FindTaggedInteraction(found.Key) as LootComponent;
                if (lc == null || !lc.isActiveAndEnabled) return "fail: container " + found.Key + " cannot be used here now";
                _botLoot = found.Value; _botLootId = found.Key;
                unit.Commands.Run(new UnitInteractWithObject(lc));
                float distance = Vector3.Distance(lc.transform.position, unit.Position);
                return "ok: " + unit.CharacterName + " ordered to open " + lc.MapObject.name + " (" + found.Key + ", " + distance.ToString("0.0", invariant) + " m away, " + LootPrint(StashCounts(found.Value)) + " here)";
            }
            if (w[0] == "loot-stats")
            {
                string line = "asks " + LootAsks + ", answered " + LootAnswered + ", timed out " + LootTimeouts + ", late " + LootLate + ", containers matched " + LootMatched + ", missing on host " + LootMissing + ", area lists " + LootAllApplied
                    + "; host: answers sent " + LootAnswersSent + ", " + LootBook.Line();
                bool reset = w.Length > 1 && w[1] == "reset";
                // #190: a reset never fails for what was counted before it, and a refusal a scenario asked for is no fault.
                string answer = LootBook.Answer(line, Session != null && Session.Mode == SessionMode.Host, reset);
                if (reset) { LootAsks = LootAnswered = LootTimeouts = LootLate = LootMatched = LootMissing = LootAllApplied = 0; LootAnswersSent = 0; }
                return answer;
            }
            if (w[0] == "fresh-counters")
            {
                // #190: the bot calls this on every copy before a scenario's first step, so no scenario inherits
                // another's counters. Never a step, never a failure.
                string before = "loot " + LootBook.Line() + ", lootwin refused " + LootwinRefusedTakes + ", bag failures " + LootwinMakeFailed;
                bool carried = LootBook.Faults > 0 || LootwinMakeFailed > 0;   // only what no scenario asked for
                LootAsks = LootAnswered = LootTimeouts = LootLate = LootMatched = LootMissing = LootAllApplied = 0; LootAnswersSent = 0;
                LootBook.Reset();
                LootwinResetCounters();
                if (carried) Log("Co-op: test bot: scenario " + (w.Length > 1 ? w[1] : "?") + " starts with fresh loot counters; left behind by the steps before: " + before);
                return "ok: fresh counters for scenario " + (w.Length > 1 ? w[1] : "?") + (carried ? " (left behind: " + before + ")" : "");
            }
            return null;
        }
        #endregion
#else
        List<ItemsCollection> LootWithMore(List<ItemsCollection> sources) { return sources; }
        void LootNoteTake(string itemGuid, int asked, int found) { }
#endif
    }
}

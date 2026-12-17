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
    // Part of GameBridge: the "local" part (see the region comments). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
#if !COOP_STUBS
        #region local
        // ================================================================ local: rolls and object states a client made on its own
        //
        // On a joined client the host is the truth for anything that rolls dice outside a fight:
        // - lockpicking (DisableDeviceRestriction.CheckRestriction, a Thievery check), trap disarming and trap
        //   triggering (TrapObjectView.Interact / TriggerTrap), hidden caches (HiddenComponent.OnInteract) and
        //   skill-check objects (InteractionSkillCheck.OnInteract): all are reached through
        //   InteractionComponent.Interact(user), which a client skips when the component would roll;
        // - perception of hidden map objects (PartyPerceptionController.RollPerception, private static);
        // - item identification (ItemEntity.TryIdentify(character, bonus), reached from ItemsCollection.OnItemAdded,
        //   level-ups and recruiting);
        // - the kingdom's day (KingdomTimelineManager.UpdateTimeline: event rolls, project ends, unrest, even a
        //   kingdom game over). Its result reaches the client through story.kingdom and the host's save.
        // The host reports map-object states ("local.objects": revealed, trap on/off, unlocked, door open, lever
        // state, hidden cache, skill-check object used) as a diff twice a second, and everything when a client asks
        // ("local.ask", sent by a client on arriving in an area). Items: "local.ident" with, per item blueprint, how
        // many are identified on the host. Map objects are named by MapObjectEntityData.UniqueId (from the scene or
        // the save, so the same on every copy) and a component by its place in MapObjectView.Interactions.

        /// <summary>Client: leave the rolls named above to the host and copy its results (on by default).</summary>
        public static bool ClientWaitsForHostRolls = true;
        /// <summary>Client: identification rolls stopped while applying the host's change (they used to go through; run C).</summary>
        public int IdentifyRollsDuringRemote;

        const float ObjectsInterval = 0.5f;     // host: map-object states compared twice a second
        const float IdentInterval = 1f;         // host: identified items compared once a second
        const float LocalTouchHold = 3f;        // client: a door or lever used here is not corrected for this long
        const float LocalAskInterval = 10f;     // client: asks again for everything until it arrives
        const int ObjectsPerMessage = 1500;     // game messages carry at most 5000 values
        const string TagPrefix = "mo:";

        public int LocalRollsBlocked, ObjectsCorrected, ItemsIdentified, KingdomDaysBlocked, InteractRequests;
        /// <summary>#263: frames in which this joined copy's world-map reveal controller was skipped (not counted as a roll: it runs every frame).</summary>
        public int MapRevealTicksSkipped;

        readonly Dictionary<string, string> _objSent = new Dictionary<string, string>();   // host: id -> state last sent
        const int ObjSentSlack = 32;   // entries of objects gone from the area kept before _objSent is pruned
        string _objSentArea = "";
        bool _objFullAsked, _identAsked;
        float _objTimer, _identTimer, _objCheckTimer, _localAskTimer;
        string _identSent = "";
        readonly Dictionary<string, string> _hostObj = new Dictionary<string, string>();    // client: id -> host's state
        readonly HashSet<string> _objPending = new HashSet<string>();                        // client: not applied yet
        string _hostObjArea = "";
        bool _hostObjFull;
        /// <summary>Lesson 1 (src/Backstop.cs): the joined copy goes over the host's whole list again this often, so an
        /// object its own game changed after the host's last word (and the host's state did not change since) is put back.</summary>
        const float ObjectsReapplySeconds = 15f;
        readonly Backstop _objReapply = new Backstop(ObjectsReapplySeconds);
        public int ObjectsReapplied;
        readonly Dictionary<string, float> _localTouch = new Dictionary<string, float>();   // client: component tag -> last used here
        readonly Dictionary<string, float> _localNoteAt = new Dictionary<string, float>();
        Dictionary<string, MapObjectEntityData> _objIndex;
        string _objIndexArea = "";
        float _objIndexAt = -100f;
        string _kingdomBefore;

        static readonly System.Reflection.FieldInfo RestrictionsField = typeof(InteractionComponent).GetField("m_Restrictions", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        static readonly System.Reflection.MethodInfo SetHiddenMethod = typeof(HiddenComponent).GetMethod("SetHidden", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, new[] { typeof(bool) }, null);

        /// <summary>A log line at most once per <paramref name="seconds"/> for each key.</summary>
        void LocalNote(string key, string text, float seconds = 5f)
        {
            float now = Time.realtimeSinceStartup, at;
            if (_localNoteAt.TryGetValue(key, out at) && now - at < seconds) return;
            _localNoteAt[key] = now;
            Log(text);
        }

        // ---------------------------------------------------------------- naming map objects

        /// <summary>"mo:&lt;map object id&gt;#&lt;index in Interactions&gt;#&lt;component type&gt;", or "".</summary>
        static string InteractionTag(InteractionComponent c)
        {
            MapObjectView view = c == null ? null : c.MapObject;
            if (view == null || view.Data == null || view.Interactions == null) return "";
            return TagPrefix + view.Data.UniqueId + "#" + Array.IndexOf(view.Interactions, c) + "#" + c.GetType().Name;
        }

        MapObjectEntityData FindMapObject(string id)
        {
            string area = AreaId;
            MapObjectEntityData found;
            if (_objIndex != null && _objIndexArea == area && _objIndex.TryGetValue(id, out found) && found != null && found.View != null) return found;
            // Rebuilt at most once a second, so ids this copy does not have cannot make every message rebuild it.
            if (_objIndex == null || _objIndexArea != area || Time.realtimeSinceStartup - _objIndexAt > 1f)
            {
                _objIndex = new Dictionary<string, MapObjectEntityData>();
                _objIndexArea = area; _objIndexAt = Time.realtimeSinceStartup;
                foreach (MapObjectEntityData d in Game.Instance.State.MapObjects)
                    if (d != null && d.UniqueId != null) _objIndex[d.UniqueId] = d;
            }
            return _objIndex.TryGetValue(id, out found) ? found : null;
        }

        InteractionComponent FindTaggedInteraction(string tag)
        {
            if (string.IsNullOrEmpty(tag) || !tag.StartsWith(TagPrefix)) return null;
            string rest = tag.Substring(TagPrefix.Length);
            int typeAt = rest.LastIndexOf('#');
            int indexAt = typeAt <= 0 ? -1 : rest.LastIndexOf('#', typeAt - 1);
            if (indexAt <= 0) return null;
            int index;
            if (!int.TryParse(rest.Substring(indexAt + 1, typeAt - indexAt - 1), out index)) return null;
            MapObjectEntityData data = FindMapObject(rest.Substring(0, indexAt));
            InteractionComponent[] list = data == null || data.View == null ? null : data.View.Interactions;
            if (list == null || index < 0 || index >= list.Length || list[index] == null) return null;
            return list[index].GetType().Name == rest.Substring(typeAt + 1) ? list[index] : null;
        }

        // ---------------------------------------------------------------- what rolls

        static HiddenComponent.HiddenComponentPersistentData HiddenData(InteractionComponent c)
        {
            return c is HiddenComponent ? ((MapObjectComponent)c).Data as HiddenComponent.HiddenComponentPersistentData : null;
        }

        /// <summary>Locked behind a Thievery check that has not been passed (DisableDeviceRestriction, not unlocked).</summary>
        static bool LockedByDevice(InteractionComponent c)
        {
            var data = c.Data;
            if (data == null || data.AlreadyUnlocked || RestrictionsField == null) return false;
            var list = RestrictionsField.GetValue(c) as List<InteractionRestriction>;
            if (list == null) return false;
            foreach (InteractionRestriction r in list)
            {
                var device = r as Kingmaker.View.MapObjects.InteractionRestrictions.DisableDeviceRestriction;
                if (device == null) continue;
                var d = ((MapObjectComponent)device).Data as Kingmaker.View.MapObjects.InteractionRestrictions.DisableDeviceRestriction.DisableDeviceRestrictionData;
                if (d == null || !d.Unlocked) return true;
            }
            return false;
        }

        /// <summary>What using this component now would roll dice for ("lock", "trap", ...), or null.</summary>
        static string RollKind(InteractionComponent c)
        {
            if (c == null) return null;
            TrapObjectView trap = c.Trap;
            if (trap != null && trap.TrapActive) return "trap";
            var disarm = c as DisableTrapInteractionComponent;
            if (disarm != null && disarm.TrapObject != null && disarm.TrapObject.TrapActive) return "disarm";
            if (c is InteractionSkillCheck) return "skill check";
            var hidden = HiddenData(c);
            if (c is HiddenComponent && (hidden == null || !hidden.Checked)) return "search";
            if (LockedByDevice(c)) return "lock";
            return null;
        }

        // ---------------------------------------------------------------- client: hooks

        bool OwnedHere(UnitEntityData unit)
        {
            return unit != null && Session.OwnerOf(HostId(unit)) == Session.LocalId;
        }

        /// <summary>
        /// Hook, prefix on InteractionComponent.Interact(UnitEntityData user). Every use of a map object passes here
        /// (UnitInteractWithObject.OnAction, a click on a Direct object, proximity, OpenLootContainer). On a joined
        /// client a use that would roll is skipped: the host rolls (a click on an Approach object reaches it as the
        /// relayed order; a Direct one is sent as "local.interact"). A door or lever used by another player's
        /// character is skipped too: the host's state follows. With "clickhost", a player's click on a Direct object that
        /// does not roll is sent to the host as well (GameBridge.Clickhost.cs, src/Clickhost.cs). False skips the original.
        /// </summary>
        public bool OnInteract(InteractionComponent c, UnitEntityData user)
        {
            { bool? arrived = ClickhostHostArrival(c, user); if (arrived.HasValue) return arrived.Value; }   // review M9: host, a joined player's walk-up arrived
            if (ApplyingRemote || !ClientWaitsForHostRolls || c == null || !IsWelcomedClient) return true;
            bool party = user != null && Game.Instance.Player.ControllableCharacters.Contains(user);
            bool mine = party && OwnedHere(user);
            string roll = RollKind(c);
            if (roll != null)
            {
                LocalRollsBlocked++;
                string what = c.MapObject != null ? c.MapObject.name : c.name;
                if (mine && c.Type == InteractionType.Direct)
                {
                    SendRequest("local.interact", "local:" + InteractionTag(c), "'" + what + "'", 20, new Dictionary<string, string> { { "tag", InteractionTag(c) }, { "user", HostId(user) } });   // #430 step 4: tracked
                    Log("Co-op: " + roll + " on '" + what + "' by " + user.CharacterName + " sent to the host, which rolls");
                }
                else LocalNote("roll-" + roll, "Co-op: " + roll + " on '" + what + "' not rolled here; the host rolls and its result follows");
                if (mine) LocalRefuseRoll(roll);   // #38: this player's own click
                return false;
            }
            bool? clicked = ClickhostOnInteract(c, user, party, mine);   // thread "clickhost": a player's click on a Direct object that does not roll
            if (clicked.HasValue) return clicked.Value;
            if (c is StandardDoor || c is StandardDevice)
            {
                if (party && !mine)
                {
                    LocalNote("door-other", "Co-op: '" + c.name + "' used by another player's character; this copy takes the host's state instead");
                    return false;
                }
                _localTouch[InteractionTag(c)] = Time.realtimeSinceStartup;
            }
            return true;
        }

        /// <summary>Hook, prefix on TrapObjectView.TriggerTrap(UnitEntityData triggeringUnit) (private): a client's
        /// trap goes off only on the host; the host's "trap off" follows. False skips the original.</summary>
        public bool OnTriggerTrap(TrapObjectView trap)
        {
            if (ApplyingRemote || !ClientWaitsForHostRolls || !IsWelcomedClient) return true;
            LocalRollsBlocked++;
            LocalNote("trap-trigger", "Co-op: trap '" + (trap != null ? trap.name : "?") + "' would go off here; left to the host");
            return false;
        }

        /// <summary>Hook, prefix on PartyPerceptionController.RollPerception(character, data) (private static).</summary>
        public bool AllowPerceptionRoll()
        {
            if (!ClientWaitsForHostRolls || !IsWelcomedClient) return true;
            LocalRollsBlocked++;
            LocalNote("perception", "Co-op: perception rolls for hidden objects are the host's; what it finds is revealed here", 60f);
            return false;
        }

        /// <summary>Hook, prefix on LocationRevealController.Tick() (#263; every frame in the world-map mode). On a joined copy
        /// the game's own reveal of hidden locations is skipped: in 2.1.7b it reads GlobalMapRules.Instance.Pawn.Position
        /// (which "mappawn" moves), rolls the party's Perception (GameHelper.CheckPartySkillResult) against
        /// BlueprintLocation.GetPerceptionDC() whenever LocationData.LastPerceptionRolled is below the party's best, and
        /// calls GlobalMapRules.RevealLocation. The host's reveals arrive with its save. False skips the original.</summary>
        public bool AllowMapRevealTick()
        {
            if (!ClientWaitsForHostRolls || !IsWelcomedClient) return true;
            MapRevealTicksSkipped++;
            LocalNote("map-reveal", "Co-op: world-map location reveals (Perception rolls) are the host's; its save brings what it found", 300f);
            return false;
        }

        /// <summary>Hook, prefix on ItemEntity.TryIdentify(UnitReference character, int bonus).</summary>
        public bool AllowIdentifyRoll(ItemEntity item)
        {
            // Run C (2026-12-07): this used to let the roll through while ApplyingRemote, i.e. while a client ran the
            // host's order or copied the host's change. An item that came in then (a pick-up, a copied item) rolled
            // here with this copy's dice; a success here and a failure on the host left it identified here only, and
            // the game has no way back (items.state then differs for good). The host's "local.ident" brings every
            // identification it makes, so a joined copy never rolls its own.
            if (!ClientWaitsForHostRolls || !IsWelcomedClient || item == null || item.IsIdentified) return true;
            if (ApplyingRemote) IdentifyRollsDuringRemote++;
            LocalRollsBlocked++;
            LocalNote("identify", "Co-op: identification rolls are the host's (" + (item.Blueprint != null ? item.Blueprint.name : "?") + "); its results are copied", 10f);
            return false;
        }

        /// <summary>Hook, prefix on KingdomTimelineManager.UpdateTimeline(): false skips it on a client.</summary>
        public bool OnKingdomTimeline()
        {
            if (Session == null || Session.Mode == SessionMode.Offline) return true;
            if (Session.Mode == SessionMode.Host)
            {
                try { _kingdomBefore = KingdomPrint(); } catch (Exception) { _kingdomBefore = null; }
                return true;
            }
            if (!IsWelcomedClient) return true;
            KingdomDaysBlocked++;
            LocalNote("kingdom-day", "Co-op: the kingdom's new day (events, projects, build points) is run by the host only; its result arrives with its save", 60f);
            return false;
        }

        /// <summary>Hook, postfix on KingdomTimelineManager.UpdateTimeline() (host): a changed kingdom makes the next state check urgent.</summary>
        public void AfterKingdomTimeline()
        {
            string before = _kingdomBefore;
            _kingdomBefore = null;
            if (before == null || Session == null || Session.Mode != SessionMode.Host) return;
            if (KingdomPrint() == before) return;
            Session.MarkStoryChanged();
            LocalNote("kingdom-day-host", "Co-op: the kingdom changed with the new day here; the others will take this copy's save", 30f);
        }

        // ---------------------------------------------------------------- states

        static string ComponentState(InteractionComponent c)
        {
            if (c == null) return "";
            var s = new System.Text.StringBuilder();
            var data = c.Data;
            if (data != null && data.AlreadyUnlocked) s.Append('u');
            if (!c.Enabled) s.Append('x');
            var door = c as StandardDoor;
            if (door != null) s.Append(door.GetState() ? 'o' : 'c');
            var device = c as StandardDevice;
            if (device != null) s.Append('d').Append(device.GetState());
            var hidden = HiddenData(c);
            if (hidden != null) s.Append('h').Append(hidden.Checked ? '1' : '0').Append(hidden.Opened ? '1' : '0');
            var check = data as SkillCheckData;
            if (check != null) s.Append('s').Append(check.AlreadyUsed ? '1' : '0').Append(check.CheckPassed ? '1' : '0');
            // Full suite 2026-12-09 (loot-trigger-p2): a container's own take/close lists run once, on the host (switch
            // "loottrig"); their "once" flags travel with the object's state. Only when set, so other states stay as they were.
            var loot = data as LootComponent.LootPersistentData;
            if (loot != null && (loot.TriggeredTake || loot.TriggeredClose)) s.Append('l').Append(loot.TriggeredTake ? '1' : '0').Append(loot.TriggeredClose ? '1' : '0');
            return s.ToString();
        }

        /// <summary>"p" or "-" (perceived), "T"/"t" for a trap (on/off), then ";index=flags" per component with a state.</summary>
        static string ObjectState(MapObjectEntityData d)
        {
            MapObjectView view = d.View;
            if (view == null) return null;
            var s = new System.Text.StringBuilder();
            s.Append(d.IsPerceptionCheckPassed ? 'p' : '-');
            var trap = view as TrapObjectView;
            if (trap != null) s.Append(trap.TrapActive ? 'T' : 't');
            InteractionComponent[] list = view.Interactions;
            if (list != null)
                for (int i = 0; i < list.Length; i++)
                {
                    string c = ComponentState(list[i]);
                    if (c.Length > 0) s.Append(';').Append(i).Append('=').Append(c);
                }
            return s.ToString();
        }

        void LocalTick(float dt)
        {
            if (Session == null) return;
            LoottrigTick();   // loot container scripts (every copy: held take lists back; host: joined players' closes)
            if (Session.Mode == SessionMode.Host && InGame && Session.PlayerCount > 1)
            {
                HostObjectsTick(dt);
                _identTimer += dt;
                if (_identTimer >= IdentInterval || _identAsked) { _identTimer = 0; HostIdentTick(); }
            }
            else if (Session.Mode != SessionMode.Host) { _objSent.Clear(); _objSentArea = ""; _identSent = ""; }
            if (Session.Mode == SessionMode.Client && Session.HostDecidesOutcomes && InGame) { ClientObjectsTick(dt); HostlistTick(); }
            else { _hostObj.Clear(); _objPending.Clear(); _hostObjFull = false; _hostObjArea = ""; if (Session.Mode != SessionMode.Client) _hostlistAsk.Forget(); }
        }

        void HostObjectsTick(float dt)
        {
            _objTimer += dt;
            if (_objTimer < ObjectsInterval && !_objFullAsked) return;
            _objTimer = 0;
            string area = AreaId;
            bool full = _objFullAsked || area != _objSentArea;
            if (area != _objSentArea) { _objSent.Clear(); _objSentArea = area; }
            _objFullAsked = false;
            var send = new Dictionary<string, string>();
            int listed = 0;
            foreach (MapObjectEntityData d in Game.Instance.State.MapObjects)
            {
                if (d == null || string.IsNullOrEmpty(d.UniqueId) || d.UniqueId.StartsWith("_")) continue;
                listed++;
                if (!d.IsInGame && !HostlistOn) continue;
                string s = d.IsInGame ? ObjectState(d) : Hostlist.HiddenState;   // #388 ("hostlists"): hidden by a script (HideMapObject)
                if (s == null) continue;
                string last;
                if (!_objSent.TryGetValue(d.UniqueId, out last)) last = "-";
                if (full ? s != "-" : s != last) send[d.UniqueId] = s;
                _objSent[d.UniqueId] = s;
            }
            // Soak 2026-12-17: every loot bag the host made and lost kept its entry here (288 after six hours in one area).
            // An object no longer in the area's list has nothing more to send; if it comes back it is sent as new.
            if (_objSent.Count > listed + ObjSentSlack)
            {
                var present = new HashSet<string>();
                foreach (MapObjectEntityData d in Game.Instance.State.MapObjects) if (d != null && !string.IsNullOrEmpty(d.UniqueId)) present.Add(d.UniqueId);
                foreach (string id in _objSent.Keys.Where(k => !present.Contains(k)).ToList()) _objSent.Remove(id);
            }
            if (send.Count == 0 && !full) return;
            var chunk = new Dictionary<string, string>();
            int sent = 0;
            foreach (var kv in send)
            {
                chunk[kv.Key] = kv.Value;
                if (chunk.Count >= ObjectsPerMessage) { SendObjects(chunk, area, full); sent += chunk.Count; chunk = new Dictionary<string, string>(); }
            }
            if (chunk.Count > 0 || sent == 0) { SendObjects(chunk, area, full); sent += chunk.Count; }
            if (full) Log("Co-op: sent the state of " + sent + " map object(s) in " + area + " to the others");
        }

        void SendObjects(Dictionary<string, string> chunk, string area, bool full)
        {
            chunk["_area"] = area;
            if (full) chunk["_full"] = "1";
            Session.SendGame("local.objects", chunk);
        }

        /// <summary>Per item blueprint that needs identifying, how many of the host's are identified.</summary>
        static Dictionary<string, int> IdentifiedCounts()
        {
            var counts = new Dictionary<string, int>();
            foreach (ItemEntity item in Game.Instance.Player.Inventory.Items)
            {
                if (item == null || item.Blueprint == null || !item.IsIdentified || item.Blueprint.IdentifyDC <= 0) continue;
                int n;
                counts.TryGetValue(item.Blueprint.AssetGuid, out n);
                counts[item.Blueprint.AssetGuid] = n + item.Count;
            }
            return counts;
        }

        void HostIdentTick()
        {
            Dictionary<string, int> counts = IdentifiedCounts();
            string print = Fingerprint(counts.Select(kv => kv.Key + "=" + kv.Value).OrderBy(x => x, StringComparer.Ordinal));
            if (print == _identSent && !_identAsked) return;
            _identSent = print; _identAsked = false;
            var v = new Dictionary<string, string>();
            foreach (var kv in counts) v[kv.Key] = kv.Value.ToString();
            Session.SendGame("local.ident", v);
        }

        void ClientObjectsTick(float dt)
        {
            string area = AreaId;
            if (area != _hostObjArea)
            {
                _hostObj.Clear(); _objPending.Clear(); _localTouch.Clear();
                _hostObjFull = false; _hostObjArea = area;
                _localAskTimer = LocalAskInterval - 1f;   // ask one second after arriving
            }
            if (!_hostObjFull)
            {
                _localAskTimer += dt;
                if (_localAskTimer >= LocalAskInterval)
                {
                    _localAskTimer = 0;
                    Session.SendGame("local.ask", new Dictionary<string, string> { { "area", area } });
                }
            }
            if (_hostObjFull && _objReapply.Due(Time.realtimeSinceStartup, 0) && _objReapply.Fired > 1)
            {
                foreach (string id in _hostObj.Keys) _objPending.Add(id);   // ApplyObject changes only what differs
                ObjectsReapplied++;
            }
            _objCheckTimer += dt;
            if (_objCheckTimer < 1f || _objPending.Count == 0) return;
            _objCheckTimer = 0;
            foreach (string id in _objPending.ToList())
            {
                string state;
                if (!_hostObj.TryGetValue(id, out state) || ApplyObject(id, state)) _objPending.Remove(id);
            }
        }

        void OnHostObjects(Dictionary<string, string> v)
        {
            if (!InGame || Value(v, "_area") != AreaId)
            {
                LocalNote("objects-area", "Co-op: map-object states for area '" + Value(v, "_area") + "' ignored here (this copy is not there)");
                return;
            }
            if (_hostObjArea != AreaId) ClientObjectsTick(0f);   // resets for the new area first
            int applied = 0;
            foreach (var kv in v)
            {
                if (kv.Key.StartsWith("_")) continue;
                _hostObj[kv.Key] = kv.Value;
                if (ApplyObject(kv.Key, kv.Value)) _objPending.Remove(kv.Key); else _objPending.Add(kv.Key);
                applied++;
            }
            if (Value(v, "_full") == "1" && !_hostObjFull)
            {
                _hostObjFull = true;
                Log("Co-op: took the host's state of " + applied + " map object(s) (" + _objPending.Count + " wait for this copy's own use to settle)");
            }
        }

        /// <summary>Client: make one map object match the host's state. False when part of it must wait (used here just now).</summary>
        bool ApplyObject(string id, string state)
        {
            if (Guard.IsPaused("object.fix", id)) return true;   // guard: left as it is here while paused
            MapObjectEntityData d = FindMapObject(id);
            if (d == null || d.View == null)
            {
                LocalNote("objects-missing", "Co-op: the host has map object " + id + " that this copy does not have", 30f);
                return true;
            }
            string[] parts = state.Split(';');
            bool done = true;
            ApplyingRemote = true;
            try
            {
                if (HostlistApplyInGame(d, state)) return true;   // #388 ("hostlists"): shown or hidden as on the host
                string head = parts[0];
                if (head.IndexOf('p') >= 0 && !d.IsPerceptionCheckPassed)
                {
                    d.IsPerceptionCheckPassed = true;
                    UnitEntityData spotter = NearestPartyMember(d.View.transform.position);
                    Kingmaker.PubSubSystem.EventBus.RaiseEvent<Kingmaker.PubSubSystem.IPerceptionHandler>(h => h.OnEntityNoticed(d, spotter));
                    Corrected(d, "revealed (the host's perception)");
                }
                var trap = d.View as TrapObjectView;
                if (trap != null && head.IndexOf('t') >= 0 && trap.TrapActive) { trap.Deactivate(); Corrected(d, "trap off"); }
                else if (trap != null && head.IndexOf('T') >= 0 && !trap.TrapActive) LocalNote("trap-on-" + id, "Co-op: trap '" + d.View.name + "' is still armed on the host but not here; left alone", 60f);
                InteractionComponent[] list = d.View.Interactions;
                for (int i = 1; i < parts.Length; i++)
                {
                    int eq = parts[i].IndexOf('=');
                    int index;
                    if (eq <= 0 || !int.TryParse(parts[i].Substring(0, eq), out index) || list == null || index < 0 || index >= list.Length || list[index] == null) continue;
                    if (!ApplyComponent(d, list[index], parts[i].Substring(eq + 1))) done = false;
                }
            }
            finally { ApplyingRemote = false; }
            return done;
        }

        bool ApplyComponent(MapObjectEntityData d, InteractionComponent c, string flags)
        {
            bool unlocked = false, disabled = false, open = false, hasDoor = false, hasDevice = false, hasHidden = false, hasCheck = false;
            bool hiddenChecked = false, hiddenOpened = false, checkUsed = false, checkPassed = false, hasLoot = false, lootTake = false, lootClose = false;
            int deviceState = 0;
            for (int i = 0; i < flags.Length; i++)
            {
                char f = flags[i];
                if (f == 'u') unlocked = true;
                else if (f == 'x') disabled = true;
                else if (f == 'o' || f == 'c') { hasDoor = true; open = f == 'o'; }
                else if (f == 'd')
                {
                    int j = i + 1;
                    while (j < flags.Length && char.IsDigit(flags[j])) j++;
                    hasDevice = int.TryParse(flags.Substring(i + 1, j - i - 1), out deviceState);
                    i = j - 1;
                }
                else if ((f == 'h' || f == 's' || f == 'l') && i + 2 < flags.Length)
                {
                    bool a = flags[i + 1] == '1', b = flags[i + 2] == '1';
                    if (f == 'h') { hasHidden = true; hiddenChecked = a; hiddenOpened = b; } else if (f == 's') { hasCheck = true; checkUsed = a; checkPassed = b; } else { hasLoot = true; lootTake = a; lootClose = b; }
                    i += 2;
                }
            }
            float touched;
            bool held = _localTouch.TryGetValue(InteractionTag(c), out touched) && Time.realtimeSinceStartup - touched < LocalTouchHold;
            bool waiting = false;

            var data = c.Data;
            if (data != null && unlocked && !data.AlreadyUnlocked) { data.AlreadyUnlocked = true; Corrected(d, "unlocked"); }
            else if (data != null && !unlocked && data.AlreadyUnlocked)
            {
                if (held) waiting = true; else { data.AlreadyUnlocked = false; Corrected(d, "locked again"); }
            }
            var door = c as StandardDoor;
            if (door != null && hasDoor && door.GetState() != open)
            {
                if (held) waiting = true; else { door.Open(); Corrected(d, open ? "door opened" : "door closed"); }
            }
            var device = c as StandardDevice;
            if (device != null && hasDevice && device.GetState() != deviceState)
            {
                if (held) waiting = true; else { device.SetState(deviceState); Corrected(d, "lever/device state " + deviceState); }
            }
            var hidden = HiddenData(c);
            if (hidden != null && hasHidden && hiddenChecked && !hidden.Checked)
            {
                hidden.Checked = true;
                hidden.Opened = hiddenOpened;
                if (SetHiddenMethod != null) SetHiddenMethod.Invoke(c, new object[] { !hiddenOpened });
                Corrected(d, hiddenOpened ? "hidden cache found" : "hidden cache searched, not found");
            }
            var check = data as SkillCheckData;
            if (check != null && hasCheck && (check.AlreadyUsed != checkUsed || check.CheckPassed != checkPassed))
            {
                check.AlreadyUsed = checkUsed;
                check.CheckPassed = checkPassed;
                Corrected(d, "skill check " + (checkPassed ? "passed" : "failed") + " on the host");
            }
            var loot = data as LootComponent.LootPersistentData;
            if (loot != null && hasLoot && ((lootTake && !loot.TriggeredTake) || (lootClose && !loot.TriggeredClose)))
            {
                if (lootTake) loot.TriggeredTake = true;   // only ever set: the host ran the list, so it must not run here later
                if (lootClose) loot.TriggeredClose = true;
                Corrected(d, "loot scripts marked as run (take " + (lootTake ? "yes" : "no") + ", close " + (lootClose ? "yes" : "no") + ")");
            }
            if (c is InteractionSkillCheck && disabled && c.Enabled) { c.Enabled = false; Corrected(d, "used up"); }
            return !waiting;
        }

        int _correctedLines, _correctedQuiet;
        float _correctedWindow = -100f;

        /// <summary>One line per correction, at most ten every five seconds; the rest are counted in one line.</summary>
        void Corrected(MapObjectEntityData d, string what)
        {
            ObjectsCorrected++;
            Guard.Allow("object.fix", d.UniqueId);   // counted; a trip stops this object's corrections for a while (ApplyObject)
            float now = Time.realtimeSinceStartup;
            if (now - _correctedWindow > 5f)
            {
                if (_correctedQuiet > 0) Log("Co-op: " + _correctedQuiet + " more map-object correction(s) to match the host not listed");
                _correctedWindow = now; _correctedLines = 0; _correctedQuiet = 0;
            }
            if (_correctedLines >= 10) { _correctedQuiet++; return; }
            _correctedLines++;
            Log("Co-op: map object '" + (d.View != null ? d.View.name : d.UniqueId) + "' " + what + " to match the host");
        }

        static UnitEntityData NearestPartyMember(Vector3 p)
        {
            UnitEntityData best = Game.Instance.Player.MainCharacter.Value;
            float bestDistance = float.MaxValue;
            foreach (UnitEntityData u in RealControllable(Game.Instance.Player))
            {
                float distance = (u.Position - p).magnitude;
                if (distance < bestDistance) { best = u; bestDistance = distance; }
            }
            return best;
        }

        void OnHostIdent(Dictionary<string, string> v)
        {
            if (!InGame) return;
            int made = 0;
            ApplyingRemote = true;
            try
            {
                Dictionary<string, int> have = IdentifiedCounts();
                foreach (var kv in v)
                {
                    int want, got;
                    if (!int.TryParse(kv.Value, out want)) continue;
                    have.TryGetValue(kv.Key, out got);
                    if (got >= want) continue;
                    foreach (ItemEntity item in Game.Instance.Player.Inventory.Items.ToList())
                    {
                        if (got >= want) break;
                        if (item == null || item.Blueprint == null || item.IsIdentified || item.Blueprint.AssetGuid != kv.Key) continue;
                        item.Identify();
                        got += item.Count; made++;
                        Log("Co-op: " + item.Blueprint.name + " identified here, as on the host");
                    }
                }
            }
            finally { ApplyingRemote = false; }
            ItemsIdentified += made;
        }

        readonly Recentuse _recentUse = new Recentuse();   // n-edge A4: host, objects used for a joined player a moment ago

        void ApplyInteractRequest(Dictionary<string, string> v, int fromPlayer)
        {
            InteractRequests++;
            InteractionComponent c = FindTaggedInteraction(Value(v, "tag"));
            UnitEntityData user = FindUnit(Value(v, "user"));
            if (c == null || user == null) { Log("Co-op: use of '" + Value(v, "tag") + "' asked by player " + fromPlayer + ": " + (c == null ? "no such object here" : "unknown character")); return; }
            if (Session.OwnerOf(user.UniqueId) != fromPlayer) { Log("Co-op: use of '" + c.name + "' by player " + fromPlayer + " ignored: " + user.CharacterName + " is not theirs"); return; }
            string unfit = Clickhost.HostRefusesUser(user.Descriptor.State.IsDead, user.Descriptor.State.IsConscious, user.CharacterName);   // a fall the asker's copy has not seen yet
            if (unfit != null)
            {
                Log("Co-op: use of '" + c.name + "' by player " + fromPlayer + " not run: " + unfit);
                Session.Refuse(fromPlayer, "'" + (c.MapObject != null ? c.MapObject.name : c.name) + "' was not used: " + unfit, new Dictionary<string, string> { { "kind", "local.interact" } });
                return;
            }
            if (ClickhostFallbackIsDouble(v, c, user)) return;   // review M9: the host's own arrival used it already
            if (Clickhost.ModeOf(v) == Clickhost.ModeTriggers) { ClickhostRunTriggers(c, user, Value(v, Clickhost.RestrictedField) == "1", fromPlayer); return; }   // thread "clickhost": the loot window was the asker's
            if (!c.CanInteract()) { Log("Co-op: '" + c.name + "' cannot be used now (asked by player " + fromPlayer + ")"); return; }
            int usedBy = _recentUse.UsedBy(Value(v, "tag"), fromPlayer, Time.realtimeSinceStartup);   // n-edge A4: two players, one lever
            if (usedBy >= 0)
            {
                string what = c.MapObject != null ? c.MapObject.name : c.name;
                Log("Co-op: use of '" + c.name + "' by player " + fromPlayer + " not run: " + Session.PlayerName(usedBy) + " used it a moment ago");
                Session.Refuse(fromPlayer, "'" + what + "' was not used again: " + Session.PlayerName(usedBy) + " used it a moment ago", new Dictionary<string, string> { { "kind", "local.interact" } });
                return;
            }
            ApplyingRemote = true;
            try { c.Interact(user); }
            finally { ApplyingRemote = false; }
            _recentUse.Used(Value(v, "tag"), fromPlayer, Time.realtimeSinceStartup);
            if (v.ContainsKey(Clickhost.ModeField)) ClickhostRanFor(c);   // sent by "clickhost" (the rolling path sends no mode)
            Log("Co-op: " + user.CharacterName + " used '" + c.name + "' for player " + fromPlayer + "; the result goes out with the object states");
        }

        /// <summary>The game messages of this part. True when the topic was one of them.</summary>
        bool OnLocalMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            switch (topic)
            {
                case "local.ask":
                    if (Session.Mode == SessionMode.Host) { _objFullAsked = true; _identAsked = true; }
                    return true;
                case "local.objects":
                    if (Session.Mode == SessionMode.Client) OnHostObjects(v);
                    return true;
                case "local.ident":
                    if (Session.Mode == SessionMode.Client && Session.HostDecidesOutcomes) OnHostIdent(v);
                    return true;
                case "clickhost.arrived":   // review M9 (Clickhost.ArrivedTopic)
                    ClickhostArrivedMessage(v);
                    return true;
                case "local.interact":
                    if (Session.Mode == SessionMode.Host && InGame) ApplyInteractRequest(v, fromPlayer);
                    else if (Session.Mode == SessionMode.Host) Session.Refuse(fromPlayer, Session.NotInGameAnswer(topic), new Dictionary<string, string> { { "kind", topic } });   // #224
                    return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- test bot

        /// <summary>Bot actions: objects [metres], pick &lt;member&gt; &lt;name&gt;, ident, kingdom, local-stats. Null: not one of these.</summary>
        string BotLocal(string[] w, Session session)
        {
            var inv = CultureInfo.InvariantCulture;
            Game game = Game.Instance;
            UnitEntityData me = game != null && game.Player != null ? game.Player.MainCharacter.Value : null;   // never null in a game (InGame); null only under tools/preflight, so the steps below still read their words
            { string click = ClickhostBotAction(w, session); if (click != null) return click; }   // thread "clickhost"
            if (w[0] == "objects")
            {
                float within = 25f;
                if (w.Length > 1) float.TryParse(w[1], NumberStyles.Float, inv, out within);
                var lines = new List<KeyValuePair<float, string>>();
                foreach (MapObjectEntityData d in game.State.MapObjects)
                {
                    if (d == null || !d.IsInGame || d.View == null || me == null) continue;
                    float distance = (d.View.transform.position - me.Position).magnitude;
                    if (distance > within) continue;
                    string state = ObjectState(d);
                    if (state == null || (state == "-" && d.View.Interactions.Length == 0)) continue;
                    string roll = null;
                    foreach (InteractionComponent c in d.View.Interactions) if (roll == null) roll = RollKind(c);
                    string id = d.UniqueId ?? "";
                    lines.Add(new KeyValuePair<float, string>(distance, d.View.name + " " + distance.ToString("0", inv) + "m id=" + (id.Length > 8 ? id.Substring(id.Length - 8) : id)
                        + " [" + state + "]" + (roll != null ? " rolls:" + roll : "") + " " + string.Join(",", d.View.Interactions.Select(c => c == null ? "?" : c.GetType().Name).ToArray())));
                }
                var shown = lines.OrderBy(x => x.Key).Take(20).Select(x => x.Value).ToArray();
                return "ok: " + lines.Count + " map object(s) within " + within.ToString("0", inv) + " m" + (shown.Length > 0 ? ": " + string.Join("; ", shown) : "");
            }
            if (w[0] == "pick")
            {
                // pick <member> <name> [metres] [or-none]: the member is ordered to use the nearest object whose name contains <name>,
                // the way a click does (the order goes through the hook, so a client's is relayed). or-none: finding nothing
                // usable is a pass (an object an earlier step used up; src/Pickobject.cs, dungeon-hub-rest 2026-12-15).
                bool orNone;
                w = Pickobject.Strip(w, out orNone);
                int metres;
                w = Pickobject.StripMetres(w, out metres);   // [metres]: farther than 40 m (dungeon-shrine, PC fixture job 2026-12-15)
                if (w.Length != 3) return "fail: pick <member> <part of an object's name> [metres 1-" + Pickobject.MaxMetres + "] [or-none]";
                UnitEntityData unit = BotUnit(w[1]);
                if (unit == null) return "fail: no party member '" + w[1] + "'";
                if (session.Mode != SessionMode.Offline && session.OwnerOf(HostId(unit)) != session.LocalId) return "fail: " + unit.CharacterName + " does not belong to this player";
                InteractionComponent best = null;
                float bestDistance = metres;
                foreach (MapObjectEntityData d in game.State.MapObjects)
                {
                    if (d == null || !d.IsInGame || d.View == null || d.View.Interactions == null) continue;
                    foreach (InteractionComponent c in d.View.Interactions)
                    {
                        if (c == null || !c.Enabled || !c.isActiveAndEnabled) continue;
                        if (d.View.name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) < 0 && c.name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) < 0 && c.GetType().Name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) < 0) continue;
                        float distance = (c.transform.position - unit.Position).magnitude;
                        if (distance <= bestDistance) { best = c; bestDistance = distance; }
                    }
                }
                if (best == null) return Pickobject.NoneFound(w[2], unit.CharacterName, metres, orNone);
                string roll = RollKind(best);
                string before = best.MapObject != null && best.MapObject.Data != null ? ObjectState(best.MapObject.Data) : "?";
                if (best.Type == InteractionType.Direct) best.Interact(unit);
                else unit.Commands.Run(new UnitInteractWithObject(best));
                return "ok: " + unit.CharacterName + " uses " + best.GetType().Name + " on '" + (best.MapObject != null ? best.MapObject.name : best.name) + "' " + bestDistance.ToString("0.0", inv)
                    + " m away (" + best.Type + ", state [" + before + "]" + (roll != null ? ", rolls: " + roll : "") + ", tag " + InteractionTag(best) + ")";
            }
            if (w[0] == "ident")
            {
                int known = 0, unknown = 0;
                var names = new List<string>();
                foreach (ItemEntity item in game.Player.Inventory.Items)
                {
                    if (item == null || item.Blueprint == null || item.Blueprint.IdentifyDC <= 0) continue;
                    if (item.IsIdentified) known += item.Count;
                    else { unknown += item.Count; if (names.Count < 10) names.Add(item.Blueprint.name); }
                }
                return "ok: identifiable items identified=" + known + " not identified=" + unknown + (names.Count > 0 ? " (" + string.Join(", ", names.ToArray()) + ")" : "")
                    + "; identified from the host here=" + ItemsIdentified;
            }
            if (w[0] == "kingdom")
            {
                var k = Kingmaker.Kingdom.KingdomState.Instance;
                if (k == null) return "ok: no kingdom";
                return "ok: founded=" + Kingmaker.Kingdom.KingdomState.Founded + " day=" + k.CurrentDay + " turn=" + k.CurrentTurn + " bp=" + k.BuildPoints + " unrest=" + k.Unrest
                    + " events=" + k.ActiveEvents.Count + " days skipped here=" + KingdomDaysBlocked + " print=" + KingdomPrint();
            }
            if (w[0] == "local-stats")
                return "ok: rolls left to the host=" + LocalRollsBlocked + " objects corrected=" + ObjectsCorrected + " waiting=" + _objPending.Count + " host states known=" + _hostObj.Count
                    + (session.Mode == SessionMode.Client ? " full list " + (_hostObjFull ? "received" : "not yet") : " sent=" + _objSent.Count + " use requests=" + InteractRequests)
                    + " items identified from host=" + ItemsIdentified + " kingdom days skipped=" + KingdomDaysBlocked
                    + " map reveal frames skipped=" + MapRevealTicksSkipped;
            return null;
        }
        #endregion
#endif
    }
}

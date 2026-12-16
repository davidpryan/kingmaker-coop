using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.View.MapObjects;
using Kingmaker.View.MapObjects.InteractionRestrictions;
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "clickhost" part (game-data scan row 3; switch "clickhost", client side; the host's part
    // runs whatever its switch says). The rule and why are in the game-free src/Clickhost.cs.
    //
    // Joined copy: ClickhostClickPrefix/Postfix mark the frames inside a player's click (ClickMapObjectHandler.TryInteract,
    // InteractiveObjectOvertipController.OnClick, EntityOvertipVM.Interact). OnInteract (GameBridge.Local.cs, the
    // prefix on InteractionComponent.Interact) asks ClickhostOnInteract after its rolling check: a Direct use by this
    // player's own character is skipped and sent as "local.interact" mode "all"; a loot container is opened here and
    // its story triggers (GenericInteractionTrigger, DeviceInteractionTrigger, DoorInteractionViewTrigger: prefixes on
    // their OnInteract/OnInteractionRestricted) are held back for that one use, then sent as mode "triggers" when the
    // click ends; another player's character is refused.
    // Host: ApplyInteractRequest (GameBridge.Local.cs) runs a mode "all" request with Interact(user) as before and a
    // mode "triggers" request with ClickhostRunTriggers: the same EventBus call InteractionComponent.Interact makes
    // (IInteractionHandler.OnInteract, or OnInteractionRestricted), without the component's own OnInteract (no loot
    // window on the host's screen).
    //
    // Game members used (2.1.7b, read from Assembly-CSharp's IL 2026-12-07; compiled against it; nothing has run in
    // the game): ClickMapObjectHandler.TryInteract(InteractionComponent interaction, List<UnitEntityData> users,
    // bool muteEvents) private static (Direct: interaction.Interact(user); Approach: a UnitInteractWithObject order);
    // InteractiveObjectOvertipController.OnClick() and EntityOvertipVM.Interact(InteractionComponent) (the same split);
    // InteractionComponent.Type (InteractionType: Direct 0, Approach 1); EventBus.RaiseEvent<T>(Action<T>);
    // IInteractionHandler.OnInteract(UnitEntityData unit, InteractionComponent interaction) / OnInteractionRestricted
    // (same parameters), implemented only by the three trigger types above.
    public partial class GameBridge
    {
#if !COOP_STUBS
        int _clickDepth, _clickFrame = -1;
        InteractionComponent _clickLoot;        // joined copy: the loot container opened here by this click
        UnitEntityData _clickLootUser;
        int _clickLootFired;                     // 0 no trigger was held back, 1 OnInteract, 2 OnInteractionRestricted
        /// <summary>Joined copy: uses sent whole, loot triggers sent, clicks with another player's character refused, trigger calls held back here.</summary>
        public int ClickhostSent, ClickhostTriggersSent, ClickhostRefused, ClickhostHeld;
        /// <summary>Host: requests run whole and as triggers only (also counted in InteractRequests), refused trigger requests.</summary>
        public int ClickhostRan, ClickhostTriggersRan, ClickhostTriggersRefused;
        /// <summary>The component a click here sent (joined copy) or a request ran (host) last, for the bot's "clickhost-last".</summary>
        string _clickLastTag = "";

        bool ClickhostFromClick { get { return _clickDepth > 0 && _clickFrame == Time.frameCount; } }

        // Walk-up objects (2026-12-08): inside UnitInteractWithObject.OnAction on this copy (the order's arrival).
        int _arrivalDepth, _arrivalFrame = -1;
        UnitEntityData _arrivalUser;
        bool _clickHoldOnly;                     // the held-back triggers are not sent (the host's own arrival runs them)
        /// <summary>Joined copy: walk-up chests whose triggers were held for the host's arrival; walk-up uses left to the host's arrival.</summary>
        public int ClickhostArrivalHeld, ClickhostArrivalLeft;

        bool ClickhostInOrder(UnitEntityData user) { return _arrivalDepth > 0 && _arrivalFrame == Time.frameCount && user != null && ReferenceEquals(user, _arrivalUser); }

        /// <summary>Hook, prefix on UnitInteractWithObject.OnAction (the order's arrival; it calls Interact(Executor)).</summary>
        public void ClickhostArrivalEnter(UnitEntityData executor)
        {
            if (_arrivalFrame != Time.frameCount) _arrivalDepth = 0;   // an arrival that threw left no postfix
            _arrivalFrame = Time.frameCount;
            _arrivalDepth++;
            _arrivalUser = executor;
        }

        /// <summary>
        /// Host, hook prefix on UnitInteractWithObject.OnAction (n-edge A4, walk-up path): two players' characters walk
        /// up to the same lever or door; the second arrival within Recentuse.WindowSeconds of another player's use is not
        /// run (a toggling object would end where it started, its triggers would fire twice), and that player is told.
        /// The direct-request path (ApplyInteractRequest) records into the same list. False: skip the use.
        /// </summary>
        public bool RecentuseArrival(UnitEntityData executor, InteractionComponent c)
        {
            Session session = Session;
            if (session == null || session.Mode != SessionMode.Host || executor == null || c == null) return true;
            string tag = InteractionTag(c);
            if (string.IsNullOrEmpty(tag)) return true;
            int who = session.OwnerOf(executor.UniqueId);
            double now = Time.realtimeSinceStartup;
            int by = _recentUse.UsedBy(tag, who, now);
            if (by >= 0)
            {
                string what = c.MapObject != null ? c.MapObject.name : c.name;
                Log("Co-op: " + executor.CharacterName + " reached '" + what + "' but did not use it: " + session.PlayerName(by) + " used it a moment ago");
                if (who != KingmakerCoop.Session.HostId) session.Refuse(who, "'" + what + "' was not used again: " + session.PlayerName(by) + " used it a moment ago", new Dictionary<string, string> { { "kind", "local.interact" } });
                if (Clickhost.RefusedArrivalCounts(FeatureSwitches.On(FeatureSwitches.ClickHost), ClickhostInOrder(executor), who, KingmakerCoop.Session.HostId))
                {
                    // sync review O2: this order's arrival happened (refused, not run): counted, and the joined copies' watches end
                    _clickLedger.Arrival(tag, HostId(executor));
                    session.SendGame("clickhost.arrived", new Dictionary<string, string> { { "tag", tag }, { "user", HostId(executor) } });
                }
                return false;
            }
            _recentUse.Used(tag, who, now);
            return true;
        }

        /// <summary>Hook, postfix on UnitInteractWithObject.OnAction: a walk-up chest's held triggers are dropped here, not sent.</summary>
        public void ClickhostArrivalLeave()
        {
            if (_arrivalDepth > 0) _arrivalDepth--;
            if (_arrivalDepth > 0) return;
            _arrivalUser = null;
            if (!_clickHoldOnly) return;
            if (_clickLoot != null && _clickLootFired != 0)
            {
                string what = _clickLoot.MapObject != null ? _clickLoot.MapObject.name : _clickLoot.name;
                Log("Co-op: the story triggers of '" + what + "' were held here; the host's own arrival runs them");
                // Review M9: if the host's copy of the order is cut short, they are asked for after the wait.
                if (_clickLootUser != null) _clickWatch.Start(InteractionTag(_clickLoot), HostId(_clickLootUser), what, Clickhost.Route.HoldTriggers, Time.realtimeSinceStartup, null, _clickLootFired == 2);
            }
            _clickLoot = null; _clickLootUser = null; _clickLootFired = 0; _clickHoldOnly = false;
        }

        /// <summary>Hook, prefix on the click entries (see the top of this file).</summary>
        public void ClickhostEnter()
        {
            if (_clickFrame != Time.frameCount) { _clickDepth = 0; _clickLoot = null; _clickLootUser = null; _clickLootFired = 0; _clickHoldOnly = false; }   // a click that threw left no postfix
            _clickFrame = Time.frameCount;
            _clickDepth++;
        }

        /// <summary>Hook, postfix on the click entries: the outermost one sends the loot container's held-back triggers.</summary>
        public void ClickhostLeave()
        {
            if (_clickDepth > 0) _clickDepth--;
            if (_clickDepth > 0) return;
            InteractionComponent c = _clickLoot;
            UnitEntityData user = _clickLootUser;
            int fired = _clickLootFired;
            bool holdOnly = _clickHoldOnly;
            _clickLoot = null; _clickLootUser = null; _clickLootFired = 0; _clickHoldOnly = false;
            if (holdOnly || c == null || user == null || fired == 0 || Session == null || Session.Mode != SessionMode.Client) return;
            string tag = InteractionTag(c);
            string what = c.MapObject != null ? c.MapObject.name : c.name;
            SendRequest("local.interact", Clickhost.Key(tag, Clickhost.Route.HostTriggers), "'" + what + "'", 20, Clickhost.Request(tag, HostId(user), Clickhost.Route.HostTriggers, fired == 2));
            ClickhostTriggersSent++;
            Log("Co-op: the story triggers of '" + what + "' (opened here by " + user.CharacterName + ") sent to the host" + (fired == 2 ? " (refused by a restriction here)" : ""));
        }

        /// <summary>
        /// From OnInteract (joined copy, welcomed, after the rolling check): null when this part leaves the use alone,
        /// else the prefix's answer (false skips the game's use here).
        /// </summary>
        bool? ClickhostOnInteract(InteractionComponent c, UnitEntityData user, bool party, bool mine)
        {
            string kind = c.GetType().Name;
            bool on = FeatureSwitches.On(FeatureSwitches.ClickHost);
            Clickhost.Route route = Clickhost.Decide(on, true, ApplyingRemote, ClickhostFromClick, c.Type == InteractionType.Direct, false, party, mine, kind);
            if (route == Clickhost.Route.Local && !ClickhostFromClick)
                route = Clickhost.DecideArrival(on, true, ApplyingRemote, ClickhostInOrder(user), c.Type == InteractionType.Approach, false, party, mine, kind);
            if (route == Clickhost.Route.Local) return null;
            string what = c.MapObject != null ? c.MapObject.name : c.name;
            string who = user != null ? user.CharacterName : "?";
            string tag = InteractionTag(c);
            switch (route)
            {
                case Clickhost.Route.Host:
                    if (string.IsNullOrEmpty(tag)) return null;   // not a named map object: the host could not find it
                    SendRequest("local.interact", Clickhost.Key(tag, route), "'" + what + "'", 20, Clickhost.Request(tag, HostId(user), route, false));
                    ClickhostSent++;
                    _clickLastTag = tag;
                    Log(Clickhost.SayClient(route, what, who) + " (" + kind + ", tag " + tag + ")");
                    return false;
                case Clickhost.Route.HostTriggers:
                    if (string.IsNullOrEmpty(tag)) return null;
                    _clickLoot = c; _clickLootUser = user; _clickLootFired = 0;
                    LocalNote("clickhost-loot", Clickhost.SayClient(route, what, who), 10f);
                    return true;
                case Clickhost.Route.HoldTriggers:
                    _clickLoot = c; _clickLootUser = user; _clickLootFired = 0; _clickHoldOnly = true;
                    ClickhostArrivalHeld++;
                    _clickLastTag = tag ?? "";
                    Log(Clickhost.SayClient(route, what, who) + " (" + kind + ", tag " + tag + ")");
                    return true;
                case Clickhost.Route.HostOrder:
                    ClickhostArrivalLeft++;
                    _clickLastTag = tag ?? "";
                    if (mine && !string.IsNullOrEmpty(tag))   // review M9: watched; the host's use is asked for if its arrival does not come
                        _clickWatch.Start(tag, HostId(user), what, route, Time.realtimeSinceStartup, c.MapObject != null && c.MapObject.Data != null ? ObjectState(c.MapObject.Data) : null);
                    if (mine) LocalNote("clickhost-arrival", Clickhost.SayClient(route, what, who), 10f);
                    else Log(Clickhost.SayClient(route, what, who) + " (another player's character)");
                    return false;
                case Clickhost.Route.Refuse:
                    ClickhostRefused++;
                    LocalNote("clickhost-other", Clickhost.SayClient(route, what, who));
                    return false;
            }
            return null;
        }

        // ---------------------------------------------------------------- walk-up fallback (review M9)

        readonly Clickhost.ArrivalWatch _clickWatch = new Clickhost.ArrivalWatch();
        float _clickWatchAt;
        // Host: when its own arrival / a fallback request last used an object for a user (tag|user).
        // Host: one use per walk-up, counted (third review pass; it was a 30 s real-time window per tag|user).
        readonly Clickhost.HostLedger _clickLedger = new Clickhost.HostLedger();
        /// <summary>Joined copy: walk-up uses asked for after the host's arrival did not come; host: second uses skipped.</summary>
        public int ClickhostFellBack, ClickhostDoubleSkipped;

        /// <summary>
        /// From OnInteract on the host, before anything else: its copy of a joined player's relayed walk-up order arrived.
        /// Tells every copy (their watch ends) and notes it; false when a fallback request already used it (one use).
        /// Null: not such an arrival.
        /// </summary>
        bool? ClickhostHostArrival(InteractionComponent c, UnitEntityData user)
        {
            if (Session == null || Session.Mode != SessionMode.Host || c == null || user == null || ApplyingRemote || !ClickhostInOrder(user)) return null;
            if (!FeatureSwitches.On(FeatureSwitches.ClickHost) || Session.OwnerOf(user.UniqueId) == Session.LocalId) return null;
            string tag = InteractionTag(c);
            if (string.IsNullOrEmpty(tag)) return null;
            bool second = _clickLedger.Arrival(tag, HostId(user));
            Session.SendGame("clickhost.arrived", new Dictionary<string, string> { { "tag", tag }, { "user", HostId(user) } });   // always: the joined copies count them
            if (second)
            {
                ClickhostDoubleSkipped++;
                Log("Co-op: '" + c.name + "' was already used for " + user.CharacterName + " by the joined copy's fallback request; the late arrival here does not use it again");
                return false;
            }
            return null;
        }

        /// <summary>Host, ApplyInteractRequest: true when a fallback request comes after the host's own arrival used the object (skip it).</summary>
        bool ClickhostFallbackIsDouble(Dictionary<string, string> v, InteractionComponent c, UnitEntityData user)
        {
            if (Value(v, Clickhost.FallbackField) != "1") return false;
            int heard; int.TryParse(Value(v, Clickhost.HeardField) ?? "0", out heard);
            if (_clickLedger.Fallback(Value(v, "tag"), Value(v, "user"), heard))
            {
                ClickhostDoubleSkipped++;
                Log("Co-op: fallback use of '" + c.name + "' for " + user.CharacterName + " not run: the host's own arrival used it already");
                return true;
            }
            return false;
        }

        /// <summary>Joined copy, the host's arrival message: the watch for that object ends.</summary>
        void ClickhostArrivedMessage(Dictionary<string, string> v)
        {
            if (Session == null || Session.Mode != SessionMode.Client) return;
            _clickWatch.Arrived(Value(v, "tag"), Value(v, "user"));
        }

        /// <summary>Every frame (twice a second at most): walk-up uses whose host arrival did not come are asked for.</summary>
        void ClickhostWatchTick()
        {
            if (Session == null || Session.Mode != SessionMode.Client)
            {
                _clickWatch.Clear();
                if (Session == null || Session.Mode != SessionMode.Host) _clickLedger.Clear();
                return;
            }
            if (_clickWatch.Count == 0) return;
            float now = Time.realtimeSinceStartup;
            if (now - _clickWatchAt < 0.5f) return;
            if (Game.Instance != null && Game.Instance.IsPaused) _clickWatch.Stand(Math.Min(now - _clickWatchAt, 1.0));   // paused: the host's unit is not walking either
            _clickWatchAt = now;
            if (!InGame) return;
            double wait = Session.LagAllowance(Clickhost.FallbackSeconds, 2, Clickhost.FallbackMaxSeconds);
            foreach (Clickhost.ArrivalWatch.Item it in _clickWatch.Due(now, wait, tag =>
            {
                InteractionComponent found = FindTaggedInteraction(tag);
                return found != null && found.MapObject != null && found.MapObject.Data != null ? ObjectState(found.MapObject.Data) : null;
            }))
            {
                Clickhost.Route asked = it.Route == Clickhost.Route.HoldTriggers ? Clickhost.Route.HostTriggers : Clickhost.Route.Host;
                SendRequest("local.interact", Clickhost.Key(it.Tag, asked), "'" + it.What + "'", 20, ClickhostFallbackWithHeard(it));
                ClickhostFellBack++;
                Log("Co-op: the host's copy of the walk-up to '" + it.What + "' did not use it within " + wait.ToString("0") + " s (cut short there?); "
                    + (it.Route == Clickhost.Route.HoldTriggers ? "its story triggers are" : "its use is") + " asked of the host now (tag " + it.Tag + ")");
            }
        }

        static Dictionary<string, string> ClickhostFallbackWithHeard(Clickhost.ArrivalWatch.Item it)
        {
            var v = Clickhost.FallbackRequest(it.Tag, it.User, it.Route, it.Restricted);
            v[Clickhost.HeardField] = it.Heard.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return v;
        }

        /// <summary>Host: a whole use asked by "clickhost" has run (ApplyInteractRequest).</summary>
        void ClickhostRanFor(InteractionComponent c) { ClickhostRan++; _clickLastTag = InteractionTag(c); }

        /// <summary>Hook, prefix on the three interaction triggers' OnInteract / OnInteractionRestricted. False holds the
        /// trigger back on a joined copy for the loot container this click opened here.</summary>
        public bool ClickhostAllowTrigger(InteractionComponent interaction, bool restricted)
        {
            if (_clickLoot == null || interaction == null || !ReferenceEquals(interaction, _clickLoot) || !(ClickhostFromClick || ClickhostInOrder(_clickLootUser))) return true;
            if (_clickLootFired == 0) _clickLootFired = restricted ? 2 : 1;
            ClickhostHeld++;
            return false;
        }

        /// <summary>Host, a mode "triggers" request already checked by ApplyInteractRequest (object, owner): raises the
        /// object's interaction event the way InteractionComponent.Interact does, without the component's own use.</summary>
        void ClickhostRunTriggers(InteractionComponent c, UnitEntityData user, bool restricted, int fromPlayer)
        {
            if (!Clickhost.HostMayRunTriggers(c.GetType().Name))
            {
                ClickhostTriggersRefused++;
                Log("Co-op: story triggers of '" + c.name + "' asked by player " + fromPlayer + " not run: a " + c.GetType().Name + " is not a loot container (a whole use is asked as such)");
                return;
            }
            ApplyingRemote = true;
            try
            {
                // Review 2026-12-08 (finding 3): the host's own lock and key decide, as InteractionComponent.Interact does.
                if (!restricted && !ClickhostUnlockHere(c, user)) { restricted = true; ClickhostTriggersLockedHere++; Log("Co-op: '" + c.name + "' is still locked on the host for " + user.CharacterName + "; its restricted triggers run instead"); }
                if (restricted) EventBus.RaiseEvent<IInteractionHandler>(new Action<IInteractionHandler>(h => h.OnInteractionRestricted(user, c)));
                else EventBus.RaiseEvent<IInteractionHandler>(new Action<IInteractionHandler>(h => h.OnInteract(user, c)));
            }
            finally { ApplyingRemote = false; }
            ClickhostTriggersRan++;
            _clickLastTag = InteractionTag(c);
            Log("Co-op: story triggers of '" + (c.MapObject != null ? c.MapObject.name : c.name) + "' run for " + user.CharacterName + " of player " + fromPlayer + (restricted ? " (restricted)" : "") + "; the loot window was theirs");
        }

        /// <summary>Host: trigger requests the host's own lock refused (they ran as restricted).</summary>
        public int ClickhostTriggersLockedHere;

        /// <summary>
        /// Host, a loot container a joined player opened (review 2026-12-08, finding 3). What InteractionComponent.Interact
        /// does around the component's own use, read in the 2.1.7b IL: unless Data.AlreadyUnlocked, the private
        /// CheckRestrictions passes when m_Restrictions is empty or any restriction's CheckRestriction(user) holds, and
        /// then sets AlreadyUnlocked; after the use every restriction's OnDidInteract(user) runs (KeyRestriction's takes
        /// its key from the party's inventory unless DontRemoveKey; the base one does nothing). Done here without the
        /// success bark, the restriction dialog and the loot window, which are the asker's. False: still locked here.
        /// </summary>
        bool ClickhostUnlockHere(InteractionComponent c, UnitEntityData user)
        {
            var list = RestrictionsField != null ? RestrictionsField.GetValue(c) as List<InteractionRestriction> : null;
            var data = c.Data;
            if (data != null && !data.AlreadyUnlocked)
            {
                bool pass = list == null || list.Count == 0;
                if (!pass) foreach (InteractionRestriction r in list) if (r != null && r.CheckRestriction(user)) { pass = true; break; }
                if (!pass) return false;
                data.AlreadyUnlocked = true;
            }
            if (list != null)
                foreach (InteractionRestriction r in list)
                {
                    if (r == null) continue;
                    try { r.OnDidInteract(user); }
                    catch (Exception ex) { Once("clickhost-didinteract", "Co-op: a restriction of '" + c.name + "' failed after the use: " + ex.Message); }
                }
            return true;
        }

        /// <summary>ClickMapObjectHandler.TryInteract, looked up when the bot first asks (never in a static initializer:
        /// a game build without the type would stop GameBridge from loading).</summary>
        static System.Reflection.MethodInfo ClickTryInteract()
        {
            return typeof(Kingmaker.Controllers.Clicks.Handlers.ClickMapObjectHandler).GetMethod("TryInteract",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public, null,
                new[] { typeof(InteractionComponent), typeof(List<UnitEntityData>), typeof(bool) }, null);
        }

        InteractionComponent _walkup;   // bot "walkup pick": the walk-up object picked on this copy
        UnitEntityData _walkupBy;       // bot "walkup go": the member sent to it (for the failure text of clickhost-arrival)

        /// <summary>
        /// Bot (2026-12-08, walk-up objects): "walkup pick loot|device [metres]" the nearest Approach loot container, or
        /// Approach object that is neither loot nor the camp fire, that does not roll and can be used, by distance to the
        /// main character, ties by tag (both copies pick the same one); "walkup go &lt;member&gt;" gives the member the
        /// game's own UnitInteractWithObject order, as a click on it does (the mod relays it to the host); "walkup state"
        /// prints its tag, its object state and, for loot, the item count left in it (for expect-same).
        /// </summary>
        string ClickhostWalkup(string[] w, Session session)
        {
            if (!InGame) return "fail: not in a game";
            var inv = CultureInfo.InvariantCulture;
            Game game = Game.Instance;
            string sub = w.Length > 1 ? w[1] : "";
            if (sub == "pick")
            {
                bool loot = w.Length > 2 && w[2] == "loot";
                if (w.Length < 3 || (!loot && w[2] != "device")) return "fail: walkup pick loot|device [metres]";
                float within = 30f;
                if (w.Length > 3) float.TryParse(w[3], NumberStyles.Float, inv, out within);
                UnitEntityData me = game.Player.MainCharacter.Value;
                if (me == null) return "fail: no main character";
                InteractionComponent best = null; float bestD = within; string bestTag = null;
                foreach (MapObjectEntityData d in game.State.MapObjects)
                {
                    if (d == null || !d.IsInGame || d.View == null || d.View.Interactions == null) continue;
                    foreach (InteractionComponent c in d.View.Interactions)
                    {
                        if (c == null || !c.Enabled || c.Type != InteractionType.Approach || !c.CanInteract()) continue;
                        string kind = c.GetType().Name;
                        if (Clickhost.IsLoot(kind) != loot || Clickhost.HasOwnPath(kind) || RollKind(c) != null) continue;
                        string tag = InteractionTag(c);
                        if (string.IsNullOrEmpty(tag)) continue;
                        float dist = (c.transform.position - me.Position).magnitude;
                        if (dist < bestD - 0.01f || (Math.Abs(dist - bestD) <= 0.01f && best != null && string.CompareOrdinal(tag, bestTag) < 0)) { best = c; bestD = dist; bestTag = tag; }
                    }
                }
                if (best == null) return "skip: no usable Approach " + (loot ? "loot container" : "object (not loot)") + " that does not roll within " + within.ToString("0", inv) + " m";
                _walkup = best;
                return "ok: picked " + bestTag + " '" + (best.MapObject != null ? best.MapObject.name : best.name) + "' " + best.GetType().Name;
            }
            InteractionComponent k = _walkup;
            if (k == null) return "fail: nothing picked (walkup pick first)";
            if (sub == "state")
            {
                string state = k.MapObject != null && k.MapObject.Data != null ? ObjectState(k.MapObject.Data) : "gone";
                var lootPart = k as LootComponent;
                string items = lootPart != null && lootPart.Loot != null ? " items " + lootPart.Loot.Items.Count : "";
                return "ok: " + InteractionTag(k) + " state=[" + state + "]" + items;
            }
            if (sub == "go")
            {
                if (w.Length < 3) return "fail: walkup go needs a party member";
                UnitEntityData unit = BotUnit(w[2]);
                if (unit == null) return "fail: no party member '" + w[2] + "'";
                if (session.Mode != SessionMode.Offline && session.OwnerOf(HostId(unit)) != session.LocalId) return "fail: " + unit.CharacterName + " does not belong to this player";
                unit.Commands.Run(new Kingmaker.UnitLogic.Commands.UnitInteractWithObject(k));
                _walkupBy = unit;
                return "ok: " + unit.CharacterName + " walks to " + InteractionTag(k) + ", " + (k.transform.position - unit.Position).magnitude.ToString("0.0", inv) + " m";
            }
            return "fail: walkup pick loot|device [metres] | go <member> | state";
        }

        /// <summary>
        /// PC rerun 2026-12-14 (walkup-chest: "walk-up held 0", every clickhost counter 0 on both copies, the chest untouched,
        /// and the joined copy's metrics showed own attack swings): where the walker is, so the next failure says whether
        /// it never got there (a fight on the way, a blocked path) or got there and the use did not reach the hook.
        /// </summary>
        string ClickhostWalkupWhere()
        {
            UnitEntityData u = _walkupBy;
            InteractionComponent k = _walkup;
            if (u == null || k == null) return " (no walkup go on this copy)";
            var inv = CultureInfo.InvariantCulture;
            string state = k.MapObject != null && k.MapObject.Data != null ? ObjectState(k.MapObject.Data) : "gone";
            return " (" + u.CharacterName + " is " + (k.transform.position - u.Position).magnitude.ToString("0.0", inv) + " m from " + InteractionTag(k)
                + ", state=[" + state + "]; " + u.CharacterName + " in combat " + u.IsInCombat + ", the party in combat " + Game.Instance.Player.IsInCombat + ")";
        }

        InteractionComponent _keychest;   // bot "keychest pick": the key-locked loot container picked on this copy

        /// <summary>The type names of an object's restrictions in the order the game checks them (m_Restrictions).</summary>
        static List<string> ClickhostRestrictionKinds(InteractionComponent c)
        {
            var kinds = new List<string>();
            var list = RestrictionsField != null ? RestrictionsField.GetValue(c) as List<InteractionRestriction> : null;
            if (list != null) foreach (InteractionRestriction r in list) kinds.Add(r == null ? "null" : r.GetType().Name);
            return kinds;
        }

        static KeyRestriction ClickhostKeyOf(InteractionComponent c)
        {
            var list = RestrictionsField != null ? RestrictionsField.GetValue(c) as List<InteractionRestriction> : null;
            if (list != null) foreach (InteractionRestriction r in list) { var k = r as KeyRestriction; if (k != null && k.Key != null) return k; }
            return null;
        }

        /// <summary>
        /// Bot (review 2026-12-08, finding 3): "keychest pick [metres]" the nearest Direct loot container behind a key, not
        /// unlocked, by tag (both copies pick the same one: nearest to the main character, ties by tag); "keychest give"
        /// (host) puts its key in the party's inventory; "keychest state [locked|unlocked]" prints tag, lock and key
        /// count (for expect-same; the word makes it fail otherwise); "keychest open &lt;member&gt;" uses it through the
        /// game's click path, as "click" does.
        /// </summary>
        string ClickhostKeychest(string[] w, Session session)
        {
            if (!InGame) return "fail: not in a game";
            var inv = CultureInfo.InvariantCulture;
            Game game = Game.Instance;
            string sub = w.Length > 1 ? w[1] : "";
            if (sub == "pick")
            {
                float within = 30f;
                if (w.Length > 2) float.TryParse(w[2], NumberStyles.Float, inv, out within);
                UnitEntityData me = game.Player.MainCharacter.Value;
                if (me == null) return "fail: no main character";
                InteractionComponent best = null; float bestD = within; string bestTag = null;
                foreach (MapObjectEntityData d in game.State.MapObjects)
                {
                    if (d == null || !d.IsInGame || d.View == null || d.View.Interactions == null) continue;
                    foreach (InteractionComponent c in d.View.Interactions)
                    {
                        // Hollow rerun 2026-12-16: every key-locked chest of the scene tour is an Approach one with a Disable Device lock
                        // too, so the Direct-only pick never found one. An Approach container counts, and a device lock does when the
                        // key is checked first (Clickhost.KeyChecksFirst: the game then unlocks with the key, no roll).
                        if (c == null || !c.Enabled || (c.Type != InteractionType.Direct && c.Type != InteractionType.Approach) || !Clickhost.IsLoot(c.GetType().Name)) continue;
                        if (c.Data == null || c.Data.AlreadyUnlocked || ClickhostKeyOf(c) == null) continue;
                        string roll = RollKind(c);
                        if (roll != null && !(roll == "lock" && Clickhost.KeyChecksFirst(ClickhostRestrictionKinds(c)))) continue;
                        string tag = InteractionTag(c);
                        if (string.IsNullOrEmpty(tag)) continue;
                        float dist = (c.transform.position - me.Position).magnitude;
                        if (dist < bestD - 0.01f || (Math.Abs(dist - bestD) <= 0.01f && best != null && string.CompareOrdinal(tag, bestTag) < 0)) { best = c; bestD = dist; bestTag = tag; }
                    }
                }
                if (best == null) return "skip: no loot container behind a key (Direct, or Approach with the key checked first), still locked, within " + within.ToString("0", inv) + " m";
                _keychest = best;
                return "ok: picked " + bestTag + " '" + (best.MapObject != null ? best.MapObject.name : best.name) + "' key " + ClickhostKeyOf(best).Key.name
                    + " (" + best.Type + ", " + bestD.ToString("0.0", inv) + " m, restrictions " + string.Join("+", ClickhostRestrictionKinds(best).ToArray()) + ")";
            }
            InteractionComponent k = _keychest;
            if (k == null) return "fail: no key chest picked (keychest pick first)";
            KeyRestriction key = ClickhostKeyOf(k);
            if (key == null) return "fail: the picked container has no key restriction";
            if (sub == "give")
            {
                if (session.Mode == SessionMode.Client) return "fail: the host gives the key (the party's inventory is the host's)";
                if (!game.Player.Inventory.Contains(key.Key)) game.Player.Inventory.Add(key.Key);
                return "ok: " + key.Key.name + " in the party's inventory (" + game.Player.Inventory.Count(key.Key) + ")";
            }
            if (sub == "state")
            {
                bool unlocked = k.Data != null && k.Data.AlreadyUnlocked;
                string line = "tag " + InteractionTag(k) + " " + (unlocked ? "unlocked" : "locked") + " key " + key.Key.name + " x" + game.Player.Inventory.Count(key.Key);
                // PC job 2026-12-16-r16-rerun: the party was wiped during the walk (mode GameOver) and this said only "locked" for 30 s;
                // the mode lets TestBot.RetryNever give up at once and triage label it game-over; a fight here keeps a NotInCombat chest shut
                if (w.Length > 2 && w[2] != (unlocked ? "unlocked" : "locked")) return "fail: wanted " + w[2] + "; " + line + "; mode " + game.CurrentMode + (game.Player.IsInCombat ? ", the party is in combat" : "");
                return "ok: " + line;
            }
            if (sub == "open")
            {
                if (w.Length < 3) return "fail: keychest open needs a party member";
                UnitEntityData unit = BotUnit(w[2]);
                if (unit == null) return "fail: no party member '" + w[2] + "'";
                if (k.Type == InteractionType.Approach)
                {
                    // the walk-up path (as "walkup go"): the member walks there and the use comes at its arrival
                    if (session.Mode != SessionMode.Offline && session.OwnerOf(HostId(unit)) != session.LocalId) return "fail: " + unit.CharacterName + " does not belong to this player";
                    unit.Commands.Run(new Kingmaker.UnitLogic.Commands.UnitInteractWithObject(k));
                    _walkup = k; _walkupBy = unit;
                    return "ok: " + unit.CharacterName + " walks to " + InteractionTag(k) + ", " + (k.transform.position - unit.Position).magnitude.ToString("0.0", inv) + " m (an Approach container: the use comes at the arrival)";
                }
                System.Reflection.MethodInfo tryInteract = ClickTryInteract();
                if (tryInteract == null) return "fail: ClickMapObjectHandler.TryInteract not found in this game build";
                int triggers = ClickhostTriggersSent;
                try { tryInteract.Invoke(null, new object[] { k, new List<UnitEntityData> { unit }, false }); }
                catch (System.Reflection.TargetInvocationException ex) { return "fail: the game's click threw " + (ex.InnerException ?? ex).GetType().Name + ": " + (ex.InnerException ?? ex).Message; }
                return "ok: " + unit.CharacterName + " opened " + InteractionTag(k) + (ClickhostTriggersSent > triggers ? ", triggers sent to the host" : ", used here")
                    + "; " + (k.Data != null && k.Data.AlreadyUnlocked ? "unlocked" : "locked") + " here";
            }
            return "fail: keychest pick [metres] | give | state [locked|unlocked] | open <member>";
        }

        /// <summary>Bot actions: click &lt;member&gt; &lt;name|direct&gt; [metres], clickhost-stats [reset], clickhost-last, clickhost-ran &lt;n&gt;. Null: not one of these.</summary>
        string ClickhostBotAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            var inv = CultureInfo.InvariantCulture;
            if (w[0] == "clickhost-stats")
            {
                string line = "ok: clickhost " + (FeatureSwitches.On(FeatureSwitches.ClickHost) ? "on" : "off")
                    + (session.Mode == SessionMode.Client
                        ? "; sent whole=" + ClickhostSent + " loot triggers sent=" + ClickhostTriggersSent + " held here=" + ClickhostHeld + " refused (another player's character)=" + ClickhostRefused + " walk-up held=" + ClickhostArrivalHeld + " walk-up left to host=" + ClickhostArrivalLeft + " fell back=" + ClickhostFellBack
                        : "; host ran whole=" + ClickhostRan + " triggers=" + ClickhostTriggersRan + " refused triggers=" + ClickhostTriggersRefused + " still locked here=" + ClickhostTriggersLockedHere + " use requests=" + InteractRequests + " second uses skipped=" + ClickhostDoubleSkipped);
                if (w.Length > 1 && w[1] == "reset") { ClickhostSent = ClickhostTriggersSent = ClickhostHeld = ClickhostRefused = ClickhostArrivalHeld = ClickhostArrivalLeft = 0; ClickhostRan = ClickhostTriggersRan = ClickhostTriggersRefused = ClickhostTriggersLockedHere = 0; }
                return line;
            }
            if (w[0] == "clickhost-last")
            {
                // The state of the object the last click sent (joined copy) or the last request ran (host): "expect-same last 2"
                // compares the tag and the state on both copies.
                if (string.IsNullOrEmpty(_clickLastTag)) return session.Mode == SessionMode.Client ? "skip: no click was sent to the host here yet" : "ok: last none state=[-]";
                InteractionComponent c = FindTaggedInteraction(_clickLastTag);
                string state = c != null && c.MapObject != null && c.MapObject.Data != null ? ObjectState(c.MapObject.Data) : "gone";
                return "ok: last " + _clickLastTag + " state=[" + state + "]";
            }
            if (w[0] == "clickhost-ran")
            {
                int want = 1;
                if (w.Length > 1) int.TryParse(w[1], NumberStyles.Integer, inv, out want);
                if (session.Mode != SessionMode.Host) return "ok: clickhost-ran is the host's check; not checked here";
                int ran = ClickhostRan + ClickhostTriggersRan;
                return ran >= want ? "ok: the host ran " + ran + " use(s) asked by a joined player's click (wanted " + want + ")"
                    : "fail: the host ran " + ran + " use(s) asked by a joined player's click, wanted " + want + " (look for 'sent to the host' in the joined copy's log)";
            }
            if (w[0] == "keychest") return ClickhostKeychest(w, session);
            if (w[0] == "walkup") return ClickhostWalkup(w, session);
            if (w[0] == "clickhost-arrival")
            {
                // clickhost-arrival held|left [n]: the joined copy's walk-up counters (fails below n, default 1)
                int want = 1;
                if (w.Length < 2 || (w[1] != "held" && w[1] != "left") || (w.Length > 2 && !int.TryParse(w[2], NumberStyles.Integer, inv, out want))) return "fail: clickhost-arrival held|left [n]";
                if (session.Mode != SessionMode.Client) return "ok: clickhost-arrival is the joined copy's check; not checked here";
                int have = w[1] == "held" ? ClickhostArrivalHeld : ClickhostArrivalLeft;
                return (have >= want ? "ok: " : "fail: wanted " + want + "; ") + "walk-up " + w[1] + " " + have + (have >= want ? "" : ClickhostWalkupWhere());
            }
            if (w[0] != "click") return null;
            // click <member> <name|direct> [metres]: the member uses the nearest Direct map object (named like <name>, or any
            // Direct one that does not roll and is not a loot container or camp fire for "direct") through the game's own
            // click path (ClickMapObjectHandler.TryInteract), so the click hooks see it as a player's click.
            if (w.Length < 3) return "fail: click needs a party member and part of an object's name (or 'direct')";
            System.Reflection.MethodInfo tryInteract = ClickTryInteract();
            if (tryInteract == null) return "fail: ClickMapObjectHandler.TryInteract not found in this game build";
            Game game = Game.Instance;
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            if (session.Mode != SessionMode.Offline && session.OwnerOf(HostId(unit)) != session.LocalId) return "fail: " + unit.CharacterName + " does not belong to this player";
            float within = 30f;
            if (w.Length > 3) float.TryParse(w[3], NumberStyles.Float, inv, out within);
            bool any = string.Equals(w[2], "direct", StringComparison.OrdinalIgnoreCase);
            InteractionComponent best = null;
            float bestDistance = within;
            foreach (MapObjectEntityData d in game.State.MapObjects)
            {
                if (d == null || !d.IsInGame || d.View == null || d.View.Interactions == null) continue;
                foreach (InteractionComponent c in d.View.Interactions)
                {
                    if (c == null || !c.Enabled || !c.isActiveAndEnabled || c.Type != InteractionType.Direct) continue;
                    string kind = c.GetType().Name;
                    if (any) { if (RollKind(c) != null || Clickhost.IsLoot(kind) || Clickhost.HasOwnPath(kind) || !c.CanInteract()) continue; }
                    else if (d.View.name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) < 0 && c.name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) < 0 && kind.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) < 0) continue;
                    float distance = (c.transform.position - unit.Position).magnitude;
                    if (distance <= bestDistance) { best = c; bestDistance = distance; }
                }
            }
            if (best == null && !any)
            {
                // PC job 2026-12-16 hollow68 (timeskip-object): WhiteRoseAbbey's nerissa_house_water_clock is an Approach skill
                // check (scene tour: InteractionSkillCheck, Type Approach, Strength DC 20), so a Direct-only search never found it.
                // A named Approach object is used the way a player's click on it ends: the member walks there and uses it
                // (UnitInteractWithObject, as "walkup go" does), so the walk-up rule decides who runs it.
                InteractionComponent near = null;
                float nearDistance = within;
                foreach (MapObjectEntityData d in game.State.MapObjects)
                {
                    if (d == null || !d.IsInGame || d.View == null || d.View.Interactions == null) continue;
                    foreach (InteractionComponent c in d.View.Interactions)
                    {
                        if (c == null || !c.Enabled || !c.isActiveAndEnabled || c.Type != InteractionType.Approach) continue;
                        if (d.View.name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) < 0 && c.name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) < 0 && c.GetType().Name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) < 0) continue;
                        float distance = (c.transform.position - unit.Position).magnitude;
                        if (distance <= nearDistance) { near = c; nearDistance = distance; }
                    }
                }
                if (near != null)
                {
                    string was = near.MapObject != null && near.MapObject.Data != null ? ObjectState(near.MapObject.Data) : "?";
                    unit.Commands.Run(new Kingmaker.UnitLogic.Commands.UnitInteractWithObject(near));
                    _walkup = near; _walkupBy = unit;
                    return "ok: " + unit.CharacterName + " walks to " + near.GetType().Name + " (Approach) on '" + (near.MapObject != null ? near.MapObject.name : near.name) + "' "
                        + nearDistance.ToString("0.0", inv) + " m away and uses it there (state [" + was + "], tag " + InteractionTag(near) + "); 'walkup state' reads it after";
                }
            }
            if (best == null) return "skip: no " + (any ? "Direct map object that does not roll" : "Direct or Approach map object named like '" + w[2] + "'") + " within " + within.ToString("0", inv) + " m of " + unit.CharacterName;
            string before = best.MapObject != null && best.MapObject.Data != null ? ObjectState(best.MapObject.Data) : "?";
            int sent = ClickhostSent, triggers = ClickhostTriggersSent;
            object ok;
            try { ok = tryInteract.Invoke(null, new object[] { best, new List<UnitEntityData> { unit }, false }); }
            catch (System.Reflection.TargetInvocationException ex) { return "fail: the game's click threw " + (ex.InnerException ?? ex).GetType().Name + ": " + (ex.InnerException ?? ex).Message; }
            string after = best.MapObject != null && best.MapObject.Data != null ? ObjectState(best.MapObject.Data) : "?";
            string where = session.Mode == SessionMode.Client
                ? (ClickhostSent > sent ? "sent to the host" : ClickhostTriggersSent > triggers ? "opened here, triggers sent to the host" : "used here")
                : "used here";
            return "ok: " + unit.CharacterName + " clicked " + best.GetType().Name + " on '" + (best.MapObject != null ? best.MapObject.name : best.name) + "' "
                + bestDistance.ToString("0.0", inv) + " m away (game said " + ok + ", " + where + ", state [" + before + "] -> [" + after + "], tag " + InteractionTag(best) + ")";
        }
#else
        void ClickhostWatchTick() { }
#endif
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.View.MapObjects;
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

        /// <summary>Hook, prefix on the click entries (see the top of this file).</summary>
        public void ClickhostEnter()
        {
            if (_clickFrame != Time.frameCount) { _clickDepth = 0; _clickLoot = null; _clickLootUser = null; _clickLootFired = 0; }   // a click that threw left no postfix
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
            _clickLoot = null; _clickLootUser = null; _clickLootFired = 0;
            if (c == null || user == null || fired == 0 || Session == null || Session.Mode != SessionMode.Client) return;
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
            Clickhost.Route route = Clickhost.Decide(FeatureSwitches.On(FeatureSwitches.ClickHost), true, ApplyingRemote, ClickhostFromClick, c.Type == InteractionType.Direct, false, party, mine, kind);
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
                case Clickhost.Route.Refuse:
                    ClickhostRefused++;
                    LocalNote("clickhost-other", Clickhost.SayClient(route, what, who));
                    return false;
            }
            return null;
        }

        /// <summary>Host: a whole use asked by "clickhost" has run (ApplyInteractRequest).</summary>
        void ClickhostRanFor(InteractionComponent c) { ClickhostRan++; _clickLastTag = InteractionTag(c); }

        /// <summary>Hook, prefix on the three interaction triggers' OnInteract / OnInteractionRestricted. False holds the
        /// trigger back on a joined copy for the loot container this click opened here.</summary>
        public bool ClickhostAllowTrigger(InteractionComponent interaction, bool restricted)
        {
            if (_clickLoot == null || interaction == null || !ReferenceEquals(interaction, _clickLoot) || !ClickhostFromClick) return true;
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
                if (restricted) EventBus.RaiseEvent<IInteractionHandler>(new Action<IInteractionHandler>(h => h.OnInteractionRestricted(user, c)));
                else EventBus.RaiseEvent<IInteractionHandler>(new Action<IInteractionHandler>(h => h.OnInteract(user, c)));
            }
            finally { ApplyingRemote = false; }
            ClickhostTriggersRan++;
            _clickLastTag = InteractionTag(c);
            Log("Co-op: story triggers of '" + (c.MapObject != null ? c.MapObject.name : c.name) + "' run for " + user.CharacterName + " of player " + fromPlayer + (restricted ? " (restricted)" : "") + "; the loot window was theirs");
        }

        /// <summary>ClickMapObjectHandler.TryInteract, looked up when the bot first asks (never in a static initializer:
        /// a game build without the type would stop GameBridge from loading).</summary>
        static System.Reflection.MethodInfo ClickTryInteract()
        {
            return typeof(Kingmaker.Controllers.Clicks.Handlers.ClickMapObjectHandler).GetMethod("TryInteract",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public, null,
                new[] { typeof(InteractionComponent), typeof(List<UnitEntityData>), typeof(bool) }, null);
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
                        ? "; sent whole=" + ClickhostSent + " loot triggers sent=" + ClickhostTriggersSent + " held here=" + ClickhostHeld + " refused (another player's character)=" + ClickhostRefused
                        : "; host ran whole=" + ClickhostRan + " triggers=" + ClickhostTriggersRan + " refused triggers=" + ClickhostTriggersRefused + " use requests=" + InteractRequests);
                if (w.Length > 1 && w[1] == "reset") { ClickhostSent = ClickhostTriggersSent = ClickhostHeld = ClickhostRefused = 0; ClickhostRan = ClickhostTriggersRan = ClickhostTriggersRefused = 0; }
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
            if (best == null) return "skip: no " + (any ? "Direct map object that does not roll" : "Direct map object named like '" + w[2] + "'") + " within " + within.ToString("0", inv) + " m of " + unit.CharacterName;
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
#endif
    }
}

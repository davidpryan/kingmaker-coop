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
    // Part of GameBridge: the "toggles" part (issue #14, switch "toggles"). A toggle ability (Power Attack, Rage, a
    // performance...) is switched by ActivatableAbility.set_IsOn from the action bar; that is no unit order, so it never
    // reached the host, and the host rolls every attack. The order a few toggles make (UnitActivateAbility, built by
    // OnTurnOn) did nothing on the host either: its work runs only while the host's own IsOn is true.
    // - Player (client): prefix + postfix on the three UI entry points (action bar slot, item slot, quick-bar button)
    //   mark "a player's click"; the prefix on set_IsOn notes the first toggle switched inside it. After the click, if
    //   the unit is this player's and IsOn changed, "toggles.set" {unit, guid, on} goes to the host. The game's own
    //   switch-offs (combat end, group exclusivity, Power Attack watcher) are not clicks: they run on every copy anyway.
    // - Host: from the unit's owner only, the toggle (by blueprint guid) is set to IsOn = on under ApplyingRemote, so
    //   OnTurnOn makes the host's own UnitActivateAbility where one is needed. The relayed ActivateAbility order is
    //   then not replayed (it did nothing; it could now start a toggle twice). The host answers "toggles.state"
    //   {unit, guid, on, why}; the owner switches its own copy off when the host has it off (refused: not available).
    // Off: nothing is sent and the ActivateAbility order is replayed as before.
    public partial class GameBridge
    {
#if !COOP_STUBS
        static bool _togglesInClick;   // a flag, not a depth: an original that throws skips the postfix, the next click starts afresh
        static object _togglesClickedBox;   // typed object: a feature-only game type stays out of GameBridge's own fields (#5, #93, tools/coretypes)
        static Kingmaker.UnitLogic.ActivatableAbilities.ActivatableAbility _togglesClicked
        {
            get { return _togglesClickedBox as Kingmaker.UnitLogic.ActivatableAbilities.ActivatableAbility; }
            set { _togglesClickedBox = value; }
        }
        static bool _togglesWasOn;
        int _togglesSent, _togglesApplied, _togglesRefused, _togglesHostSent, _togglesHostTaken;
        readonly Togglesync _togglesync = new Togglesync();   // run C: the host's own toggle changes go to the others
        float _togglesListTimer;

        static bool TogglesOn { get { return FeatureSwitches.On(FeatureSwitches.Toggles); } }

        /// <summary>Hook, prefix on the UI entry points: a player's click starts.</summary>
        public static void TogglesClickStart()
        {
            _togglesInClick = true; _togglesClicked = null;
        }

        /// <summary>Hook, prefix on ActivatableAbility.set_IsOn(bool value): the first toggle switched inside a click.</summary>
        public static void TogglesBeforeSet(Kingmaker.UnitLogic.ActivatableAbilities.ActivatableAbility ability)
        {
            if (!_togglesInClick || _togglesClicked != null || ability == null || ApplyingRemote) return;
            _togglesClicked = ability; _togglesWasOn = ability.IsOn;
        }

        /// <summary>Hook, postfix on the UI entry points: the click is done; send the change of this player's own toggle.</summary>
        public void TogglesClickEnd()
        {
            if (!_togglesInClick) return;
            _togglesInClick = false;
            var ability = _togglesClicked;
            _togglesClicked = null;
            if (ability == null || !TogglesOn || !Mirroring || Session.Mode != SessionMode.Client || !Session.HostDecidesOutcomes) return;
            bool on = ability.IsOn;
            if (on == _togglesWasOn || ability.Owner == null || ability.Blueprint == null) return;
            UnitEntityData unit = ability.Owner.Unit;
            if (unit == null) return;
            string id = HostId(unit);
            if (Session.OwnerOf(id) != Session.LocalId) return;   // another player's character: not this player's to switch
            _togglesync.NoteOwnClick(Togglesync.Key(id, ability.Blueprint.AssetGuid), Time.realtimeSinceStartup);
            Session.SendGame("toggles.set", new Dictionary<string, string> { { "unit", id }, { "guid", ability.Blueprint.AssetGuid }, { "on", on ? "1" : "0" } });
            if (_togglesSent++ == 0) Log("Co-op: toggle abilities go to the host (first: " + unit.CharacterName + " " + ability.Blueprint.name + (on ? " on" : " off") + ")");
        }

        /// <summary>Execute, ActivateAbility order: true when it is not replayed (the "toggles.set" message settles it).</summary>
        bool TogglesSkipOrder(UnitEntityData unit)
        {
            if (!TogglesOn) return false;
            Once("toggles-order", "Co-op: a relayed toggle order is not replayed; the player's toggle message switches it on this copy (said once)");
            return true;
        }

        static Kingmaker.UnitLogic.ActivatableAbilities.ActivatableAbility TogglesFind(UnitEntityData unit, string guid)
        {
            if (unit == null || unit.Descriptor == null || string.IsNullOrEmpty(guid)) return null;
            foreach (var t in unit.Descriptor.ActivatableAbilities.Enumerable)
                if (t != null && t.Blueprint != null && t.Blueprint.AssetGuid == guid) return t;
            return null;
        }

        bool TogglesMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic == "toggles.set") { if (Session.Mode == SessionMode.Host) TogglesApply(v, fromPlayer); return true; }
            if (topic == "toggles.state") { if (Session.Mode == SessionMode.Client) TogglesState(v); return true; }
            return false;
        }

        /// <summary>Host: a player switched a toggle of their own character.</summary>
        void TogglesApply(Dictionary<string, string> v, int fromPlayer)
        {
            string id = Value(v, "unit"), guid = Value(v, "guid");
            bool on = Value(v, "on") == "1";
            if (!TogglesOn) { TogglesAnswer(id, guid, null, "the host has toggle abilities switched off"); return; }
            if (!InGame) { TogglesNotInGame(id, guid, on, fromPlayer); return; }
            if (Session.OwnerOf(id) != fromPlayer) { _togglesRefused++; Once("toggles-owner-" + id, "Co-op: a toggle for " + id + " from player " + fromPlayer + " refused: not that player's character"); return; }
            UnitEntityData unit = FindUnit(id);
            var toggle = TogglesFind(unit, guid);
            if (toggle == null) { _togglesRefused++; TogglesAnswer(id, guid, null, "that toggle is not on the host's character"); return; }
            if (toggle.IsOn == on) { TogglesAnswer(id, guid, toggle, null); return; }
            if (on && !toggle.IsAvailable) { _togglesRefused++; TogglesAnswer(id, guid, toggle, "not available on the host (no uses left, or not allowed now)"); return; }
            ApplyingRemote = true;
            try { toggle.IsOn = on; }
            catch (Exception ex) { Once("toggles-fail", "Co-op: could not switch a toggle on the host: " + ex.Message); }
            finally { ApplyingRemote = false; }
            _togglesApplied++;
            if (_togglesApplied == 1 || _togglesApplied % 50 == 0) Log("Co-op: toggle from player " + fromPlayer + ": " + unit.CharacterName + " " + toggle.Blueprint.name + (toggle.IsOn ? " on" : " off") + " (" + _togglesApplied + " so far)");
            TogglesAnswer(id, guid, toggle, null);
        }

        void TogglesAnswer(string id, string guid, Kingmaker.UnitLogic.ActivatableAbilities.ActivatableAbility toggle, string why)
        {
            if (why != null) Once("toggles-refused-" + id + guid, "Co-op: toggle " + guid + " for " + id + " not switched on the host: " + why);
            Session.SendGame("toggles.state", new Dictionary<string, string> { { "unit", id }, { "guid", guid }, { "on", toggle != null && toggle.IsOn ? "1" : "0" }, { "why", why ?? "" } });
        }

        /// <summary>
        /// Host, not in a game (saving past the hold time, loading, or the save hold switched off): the request is not
        /// dropped without a word (#106, #110). The answer carries the state the host's toggle is in (as far as it can
        /// be read now; otherwise the opposite of what was asked, which is what the host had before the click), so the
        /// asking copy goes back to it, an "off" that did not arrive included.
        /// </summary>
        void TogglesNotInGame(string id, string guid, bool asked, int fromPlayer)
        {
            _togglesRefused++;
            if (Session.OwnerOf(id) != fromPlayer) return;
            bool hostOn = !asked;
            try { var toggle = TogglesFind(FindUnit(id), guid); if (toggle != null) hostOn = toggle.IsOn; }
            catch (Exception) { }
            const string why = "the host was saving or loading; switch it again";
            Once("toggles-refused-" + id + guid, "Co-op: toggle " + guid + " for " + id + " not switched on the host: " + why);
            Session.SendGame("toggles.state", new Dictionary<string, string> { { "unit", id }, { "guid", guid }, { "on", hostOn ? "1" : "0" }, { "why", why }, { "follow", "1" } });
        }

        /// <summary>
        /// Owner: the host has the toggle off while this copy has it on (refused there): switch it off here too. With
        /// "follow" (the host could not take the click at all, #110) this copy takes the host's state in both
        /// directions, so a lost "off" does not leave the toggle on at the host only. A watcher (3+ players) takes an
        /// answer with no refusal like the host list (A8, <see cref="Togglesync.Route"/>).
        /// </summary>
        void TogglesState(Dictionary<string, string> v)
        {
            string id = Value(v, "unit");
            bool hostOn = Value(v, "on") == "1";
            var route = Togglesync.Route(Value(v, "host") == "1", Session.OwnerOf(id) == Session.LocalId, Value(v, "why"), Value(v, "follow") == "1");
            if (route == Togglesync.StateRoute.AsHostList) { TogglesFromHostList(id, Value(v, "guid"), hostOn); return; }
            if (route != Togglesync.StateRoute.OwnerAnswer || !InGame || (hostOn && Value(v, "follow") != "1")) return;
            var toggle = TogglesFind(FindUnit(id), Value(v, "guid"));
            if (toggle == null || toggle.IsOn == hostOn) return;
            ApplyingRemote = true;
            try { toggle.IsOn = hostOn; }
            catch (Exception) { }
            finally { ApplyingRemote = false; }
            string why = Value(v, "why");
            FeedbackSay("toggle-" + id, "Co-op: " + toggle.Owner.Unit.CharacterName + ": " + toggle.Blueprint.name + " is " + (hostOn ? "on" : "off") + " on the host" + (why != "" ? " (" + why + ")" : "") + "; switched " + (hostOn ? "on" : "off") + " here too");
            if (Value(v, "follow") == "1") FeedbackShow("Co-op: not done on the host - " + toggle.Blueprint.name + ": " + why, ScreenLines.HostRefusal);
        }

        /// <summary>
        /// Host, once a second (run C): the party's toggles whose state changed since last sent go to the others, so a
        /// toggle the host's AI switched for a confused or away player's character, or the host's own player switched,
        /// is the same on every copy (Togglesync). Not while switched off, alone, or out of a game (then all is resent).
        /// </summary>
        void TogglesTick(Session session, float dt)
        {
            if (session == null || session.Mode != SessionMode.Host || !TogglesOn || !InGame || session.PlayerCount < 2) { _togglesync.Clear(); return; }
            _togglesListTimer += dt;
            if (_togglesListTimer < 1f) return;
            _togglesListTimer = 0f;
            var now = new List<KeyValuePair<string, bool>>();
            var names = new Dictionary<string, string>();
            foreach (UnitEntityData unit in Game.Instance.Player.Party)
            {
                if (unit == null || unit.Descriptor == null) continue;
                string id = HostId(unit);
                foreach (var t in unit.Descriptor.ActivatableAbilities.Enumerable)
                    if (t != null && t.Blueprint != null) { string key = Togglesync.Key(id, t.Blueprint.AssetGuid); now.Add(new KeyValuePair<string, bool>(key, t.IsOn)); names[key] = unit.CharacterName + " " + t.Blueprint.name; }
            }
            bool all = _togglesync.ResendAll(Time.realtimeSinceStartup, session.ResendPoint);   // lesson 1: a level-triggered backstop
            foreach (var kv in _togglesync.Changes(now, all))
            {
                int bar = kv.Key.LastIndexOf('|');
                session.SendGame("toggles.state", new Dictionary<string, string> { { "unit", kv.Key.Substring(0, bar) }, { "guid", kv.Key.Substring(bar + 1) }, { "on", kv.Value ? "1" : "0" }, { "why", "" }, { "host", "1" } });
                if (_togglesHostSent++ == 0) Log("Co-op: toggle abilities as the host has them go to the others (first: " + names[kv.Key] + (kv.Value ? " on" : " off") + ")");
            }
        }

        /// <summary>Joined copy (run C): the host's listed state of a party toggle, taken in both directions unless this player just clicked it.</summary>
        void TogglesFromHostList(string id, string guid, bool hostOn)
        {
            if (!InGame || !TogglesOn) return;
            if (!_togglesync.Takes(Togglesync.Key(id, guid), Time.realtimeSinceStartup)) return;
            var toggle = TogglesFind(FindUnit(id), guid);
            if (toggle == null || toggle.IsOn == hostOn) return;
            ApplyingRemote = true;
            try { toggle.IsOn = hostOn; }
            catch (Exception ex) { Once("toggles-host-fail", "Co-op: could not take the host's toggle state: " + ex.Message); return; }
            finally { ApplyingRemote = false; }
            if (_togglesHostTaken++ == 0 || _togglesHostTaken % 50 == 0) Log("Co-op: toggle as on the host: " + toggle.Owner.Unit.CharacterName + " " + toggle.Blueprint.name + (hostOn ? " on" : " off") + " (" + _togglesHostTaken + " so far)");
        }

        /// <summary>Bot: "toggle &lt;member&gt; &lt;name part&gt; on|off" (as a click would) and "toggle-is &lt;member&gt; &lt;name part&gt; on|off".</summary>
        string TogglesBotAction(string[] w)
        {
            if (w.Length < 4 || (w[0] != "toggle" && w[0] != "toggle-is")) return null;
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member " + w[1];
            var toggle = unit.Descriptor.ActivatableAbilities.Enumerable.FirstOrDefault(t => t.Blueprint != null && t.Blueprint.name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) >= 0);
            if (toggle == null) return "fail: " + unit.CharacterName + " has no toggle like '" + w[2] + "'";
            bool on = w[3] == "on";
            if (w[0] == "toggle-is") return toggle.IsOn == on ? "ok: " + toggle.Blueprint.name + (on ? " on" : " off") : "fail: " + toggle.Blueprint.name + " is " + (toggle.IsOn ? "on" : "off");
            TogglesClickStart();
            try { if (toggle.IsOn != on) toggle.IsOn = on; }
            finally { TogglesClickEnd(); }
            return "ok: " + unit.CharacterName + " " + toggle.Blueprint.name + (toggle.IsOn ? " on" : " off") + " (sent " + _togglesSent + "; host's states sent " + _togglesHostSent + ", taken " + _togglesHostTaken + ")";
        }
#else
        bool TogglesMessage(string topic, Dictionary<string, string> v, int fromPlayer) { return false; }
        bool TogglesSkipOrder(UnitEntityData unit) { return false; }
        string TogglesBotAction(string[] w) { return null; }
        void TogglesTick(Session session, float dt) { }
#endif
    }
}

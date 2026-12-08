using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
#if !COOP_STUBS
using Kingmaker.Designers.EventConditionActionSystem.Events;
using Kingmaker.ElementsSystem;
using Kingmaker.View.MapObjects;
#endif
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "hostlist" part (issue #388, switch "hostlists", opt-in, both copies). See src/Hostlist.cs
    // for the rule and why the list is not run on the joined copy. Checked in 2.1.7b (IL):
    // - InteractionSkillCheck.OnInteract(UnitEntityData user) (protected override): GameHelper.CheckSkillResult into
    //   SkillCheckData.CheckPassed, then the blueprint's SkillCheckInteractionTrigger.OnInteract (OnSuccess / OnFailure)
    //   and CheckPassedActions or CheckFailedActions (ActionsHolder.Actions) under MapObjectData + InteractingUnitData.
    // - TrapObjectView.TriggerTrap(UnitEntityData triggeringUnit) (private): BlueprintTrap.TrapActions.Run().
    // - TrapObjectView.Interact(UnitEntityData user) (public): a disarm RuleSkillCheck; passed -> BlueprintTrap.DisableActions.Run().
    // - HideMapObject.RunAction(): MapObject.GetValue().View.SetInGame(!Unhide) -> EntityDataBase.IsInGame.
    // The host's postfixes read the action types of the list that ran (walking nested lists by their fields: both
    // branches of a Conditional are named, so a list can be named for a type its run did not reach) and send them.
    public partial class GameBridge
    {
        readonly QuietAsk _hostlistAsk = new QuietAsk();
        int _hostlistSent, _hostlistReceived, _hostlistShown, _hostlistHidden, _hostlistFollowed;
        static readonly Dictionary<Type, System.Reflection.FieldInfo[]> HostlistFields = new Dictionary<Type, System.Reflection.FieldInfo[]>();

        static bool HostlistOn { get { return FeatureSwitches.On(FeatureSwitches.HostLists); } }

        bool HostlistHosting { get { return HostlistOn && Session != null && Session.Mode == SessionMode.Host && Session.PlayerCount > 1; } }

        bool HostlistMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "local.hostlist") return false;   // Hostlist.Topic
            if (Session == null || Session.Mode != SessionMode.Client) return true;
            string obj, what; List<string> types; bool save;
            bool follow = FeatureSwitches.On(FeatureSwitches.ListTeleport);
            if (!Hostlist.Decode(v, follow, out obj, out what, out types, out save)) { Once("hostlist-bad", "Co-op: host lists: a message from the host could not be read; ignored"); return true; }
            _hostlistReceived++;
            string line = "Co-op: the host's " + what + " on map object " + obj + " ran actions this copy does not run (" + string.Join(", ", types.ToArray()) + ")";
            if (!save)
            {
                if (Hostlist.Followed(types, follow)) { _hostlistFollowed++; if (_hostlistFollowed <= 20) Log(line + "; its teleport is followed here as the host's (area part or story travel), no save asked ('listteleport')"); }
                else if (_hostlistReceived <= 20) Log(line + "; their results reach this copy through the usual corrections");
                return true;
            }
            if (!HostlistOn) { Log(line + "; 'hostlists' is off here, so nothing is asked for"); return true; }
            Log(line + "; the host's save will be asked for at the next quiet moment");
            _hostlistAsk.Want(what + " on " + obj, Time.realtimeSinceStartup);
            return true;
        }

#if !COOP_STUBS
        /// <summary>Client, from LocalTick: the pending ask goes out at the first quiet moment.</summary>
        void HostlistTick()
        {
            if (!_hostlistAsk.Pending) return;
            int dropped = _hostlistAsk.Dropped;
            bool quiet = QuietMoment && !Game.Instance.Player.IsInCombat;
            if (_hostlistAsk.Due(quiet, Time.realtimeSinceStartup))
            {
                Log("Co-op: host lists: asking for the host's save (" + _hostlistAsk.Why + ")");
                Session.SendResync(false, false, "hostlists");
            }
            else if (_hostlistAsk.Dropped != dropped) Log("Co-op: host lists: no quiet moment within " + Hostlist.AskWithinSeconds + " s; the host's save is not asked for (" + _hostlistAsk.Why + ")");
        }

        /// <summary>Client, from ApplyObject: show or hide the object as on the host. True when the state was the hidden one (nothing else to apply).</summary>
        bool HostlistApplyInGame(MapObjectEntityData d, string state)
        {
            if (!HostlistOn || d == null || d.View == null) return state == Hostlist.HiddenState;
            int change = Hostlist.InGameChange(state, d.IsInGame);
            if (change < 0) { d.View.SetInGame(false); _hostlistHidden++; Corrected(d, "hidden"); }
            else if (change > 0) { d.View.SetInGame(true); _hostlistShown++; Corrected(d, "shown"); }
            return state == Hostlist.HiddenState;
        }

        /// <summary>Host: the action types of a list, nested lists included (by their fields; at most 6 deep).</summary>
        static void HostlistTypes(ActionList list, HashSet<string> into, int depth)
        {
            if (list == null || list.Actions == null || depth > 6 || into.Count > 200) return;
            foreach (GameAction a in list.Actions)
            {
                if (a == null) continue;
                into.Add(a.GetType().Name);
                foreach (System.Reflection.FieldInfo f in HostlistFieldsOf(a.GetType()))
                {
                    object value = f.GetValue(a);
                    HostlistNested(value, into, depth + 1, true);
                }
            }
        }

        static void HostlistNested(object value, HashSet<string> into, int depth, bool arrays)
        {
            if (value == null) return;
            var list = value as ActionList;
            if (list != null) { HostlistTypes(list, into, depth); return; }
            var holder = value as ActionsHolder;
            if (holder != null) { HostlistTypes(holder.Actions, into, depth); return; }
            var array = value as Array;
            if (array == null || !arrays) return;
            foreach (object item in array)
            {
                if (item == null) continue;
                if (item is ActionList || item is ActionsHolder) { HostlistNested(item, into, depth, false); continue; }
                // An array of wrappers (RandomAction's ActionAndWeight, ContextActionRandomize's ActionWrapper): their lists.
                foreach (System.Reflection.FieldInfo f in HostlistFieldsOf(item.GetType())) HostlistNested(f.GetValue(item), into, depth, false);
            }
        }

        static System.Reflection.FieldInfo[] HostlistFieldsOf(Type t)
        {
            System.Reflection.FieldInfo[] fields;
            if (HostlistFields.TryGetValue(t, out fields)) return fields;
            var keep = new List<System.Reflection.FieldInfo>();
            for (Type x = t; x != null && x != typeof(object); x = x.BaseType)
                foreach (System.Reflection.FieldInfo f in x.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                {
                    Type ft = f.FieldType;
                    if (typeof(ActionList).IsAssignableFrom(ft) || typeof(ActionsHolder).IsAssignableFrom(ft) || (ft.IsArray && !ft.GetElementType().IsPrimitive && ft.GetElementType() != typeof(string)))
                        keep.Add(f);
                }
            fields = keep.ToArray();
            if (HostlistFields.Count < 2000) HostlistFields[t] = fields;
            return fields;
        }

        void HostlistSend(MapObjectView view, string what, HashSet<string> types)
        {
            if (types.Count == 0 || view == null || view.Data == null) return;
            Session.SendGame("local.hostlist", Hostlist.Encode(view.Data.UniqueId, what, types));
            if (_hostlistSent++ < 20) Log("Co-op: host lists: " + what + " on '" + view.name + "' ran " + string.Join(", ", Hostlist.Clean(types).ToArray()) + "; told the others");
        }

        /// <summary>Postfix on InteractionSkillCheck.OnInteract (via Hooks), host: the lists of the result just rolled.</summary>
        public void HostlistAfterSkillCheck(InteractionSkillCheck c)
        {
            if (c == null || !HostlistHosting) return;
            var data = c.Data as SkillCheckData;
            if (data == null) return;
            bool passed = data.CheckPassed;
            var types = new HashSet<string>();
            ActionsHolder holder = passed ? c.CheckPassedActions : c.CheckFailedActions;
            if (holder != null) HostlistTypes(holder.Actions, types, 0);
            MapObjectView view = c.MapObject;
            if (view != null && view.FactHolder != null && view.FactHolder.Blueprint != null)
            {
                var trigger = Kingmaker.Blueprints.BlueprintExtenstions.GetComponent<SkillCheckInteractionTrigger>(view.FactHolder.Blueprint);
                if (trigger != null) HostlistTypes(passed ? trigger.OnSuccess : trigger.OnFailure, types, 0);
            }
            HostlistSend(view, "skill check (" + (passed ? "passed" : "failed") + ")", types);
        }

        /// <summary>Postfix on TrapObjectView.TriggerTrap (via Hooks), host: the trap's TrapActions.</summary>
        public void HostlistAfterTrap(TrapObjectView trap)
        {
            if (trap == null || !HostlistHosting || trap.Blueprint == null) return;
            var types = new HashSet<string>();
            HostlistTypes(trap.Blueprint.TrapActions, types, 0);
            HostlistSend(trap, "trap", types);
        }

        /// <summary>Postfix on TrapObjectView.Interact (via Hooks), host: a trap disarmed in this use ran its DisableActions.</summary>
        public void HostlistAfterDisarm(TrapObjectView trap, bool wasActive)
        {
            if (trap == null || !wasActive || trap.TrapActive || !HostlistHosting || trap.Blueprint == null) return;
            var types = new HashSet<string>();
            HostlistTypes(trap.Blueprint.DisableActions, types, 0);
            HostlistSend(trap, "trap disarmed", types);
        }

        /// <summary>Test bot: "hostlists" (the part's counters).</summary>
        string HostlistBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "hostlists") return null;
            return "ok: switch " + (HostlistOn ? "on" : "off") + ", sent " + _hostlistSent + ", received " + _hostlistReceived + ", objects hidden " + _hostlistHidden
                + ", shown " + _hostlistShown + ", teleports-followed " + _hostlistFollowed + ", saves asked " + _hostlistAsk.Asked + ", asks dropped " + _hostlistAsk.Dropped + (_hostlistAsk.Pending ? ", one waiting" : "");
        }
#else
        string HostlistBotAction(string[] w, Session session) { return null; }
#endif
    }
}

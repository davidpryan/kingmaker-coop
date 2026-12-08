using System.Collections.Generic;
using Kingmaker;
#if !COOP_STUBS
using Kingmaker.Designers.EventConditionActionSystem.Actions;
using Kingmaker.Designers.EventConditionActionSystem.Events;
using Kingmaker.ElementsSystem;
#endif
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "triggerhold" part (random-encounter thread; switch "scriptrolls", joined copy). An area's
    // own ActivateTrigger (the RE_* random-encounter arenas: forest and trader branches, the SE_TraderDelay buff) runs its
    // RandomActions in Game.OnAreaLoaded on each copy, independently. A joined copy that loads first has no host pick yet
    // (ScriptTake cannot wait: a RandomAction sits inside its parent list's element context), rolls its own, and only
    // compares later, so the branch (spawned units, positions, buff length) can differ. The trigger itself is a whole
    // unit with no context (Conditions.Check(null), Actions.Run()), so it CAN wait: on a joined copy its OnFactActivate
    // is held, when its action tree holds a RandomAction, until the host's pick for one of those elements is here or
    // HoldSeconds have passed, then the original runs once. Never held on the host or with the switch off.
    // [IL] ActivateTrigger.OnFactActivate (public virtual) checks m_Once/m_AlreadyTriggered, Conditions.Check(null) and runs
    // Actions; Conditional has IfTrue/IfFalse; RandomAction has Actions[].Action (research/re-script-rolls.md). Not run in the game.
    public partial class GameBridge
    {
        /// <summary>How long a joined copy waits for the host's picks before it runs the trigger with its own.</summary>
        public const float TriggerHoldSeconds = 3f;
        const int TriggerHoldMax = 8;

#if !COOP_STUBS
        sealed class HeldTrigger { public ActivateTrigger Trigger; public HashSet<string> Names; public float Since; public string Area; }
        readonly List<HeldTrigger> _held = new List<HeldTrigger>();
        readonly List<string> _holdReady = new List<string>();
        bool _holdReleasing;
        int _holdCount, _holdTimedOut;
        public int TrigSeen, TrigWithPicks, TrigNotHeld, TrigReleased;
        string _trigWhy = "";

        /// <summary>Names of the RandomActions in an action tree (Conditional branches and RandomAction branches walked).</summary>
        static void CollectPickNames(ActionList list, HashSet<string> into, int depth)
        {
            if (list == null || list.Actions == null || depth > 6) return;
            foreach (GameAction a in list.Actions)
            {
                var random = a as RandomAction;
                if (random != null)
                {
                    into.Add(Scriptroll.Key(ElementName(random), Scriptroll.Pick));
                    if (random.Actions != null) foreach (ActionAndWeight w in random.Actions) CollectPickNames(w.Action, into, depth + 1);
                    continue;
                }
                var cond = a as Conditional;
                if (cond != null) { CollectPickNames(cond.IfTrue, into, depth + 1); CollectPickNames(cond.IfFalse, into, depth + 1); }
            }
        }

        /// <summary>Hook, prefix on ActivateTrigger.OnFactActivate: false = held here (run again from the tick).</summary>
        public bool OnActivateTrigger(ActivateTrigger trigger)
        {
            if (_holdReleasing || trigger == null) return true;
            TrigSeen++;
            var names = new HashSet<string>();
            CollectPickNames(trigger.Actions, names, 0);
            if (names.Count == 0) return true;
            TrigWithPicks++;
            string why = !ScriptRollOn ? "scriptrolls is off" : ScriptRole != "client" ? "this copy is not a joined copy (role " + (ScriptRole ?? "none") + ")" : _held.Count >= TriggerHoldMax ? "too many held" : "";
            if (why != "") { TrigNotHeld++; _trigWhy = why; Once("trighold-" + why, "Co-op: an area script with " + names.Count + " random pick(s) ran here without waiting: " + why); return true; }
            foreach (HeldTrigger h in _held) if (h.Trigger == trigger) return false;
            _held.Add(new HeldTrigger { Trigger = trigger, Names = names, Since = Time.realtimeSinceStartup, Area = InGame ? AreaId : "" });
            _holdCount++;
            Log("Co-op: an area script with " + names.Count + " random pick(s) waits here for the host's picks (up to " + TriggerHoldSeconds + " s)");
            return false;
        }

        /// <summary>Every frame: run a held trigger when the host's pick is here, the time is up, or the area changed (dropped).</summary>
        void TriggerholdTick()
        {
            if (_held.Count == 0) return;
            bool client = Session != null && Session.Mode == SessionMode.Client && ScriptRollOn;
            if (client) Session.DecideStore.ReadySubjects(Decisions.Script, _holdReady);
            float now = Time.realtimeSinceStartup;
            for (int i = _held.Count - 1; i >= 0; i--)
            {
                HeldTrigger h = _held[i];
                if (!client) { _held.RemoveAt(i); continue; }   // another session: the trigger of the old one is gone
                bool loaded = InGame;
                if (loaded && h.Area == "") h.Area = AreaId;   // held while the area loaded (an area script runs before InGame): the area is known now
                if (loaded && AreaId != h.Area) { _held.RemoveAt(i); continue; }   // another area: the trigger of the old one is gone
                bool picked = false;
                foreach (string s in _holdReady) if (h.Names.Contains(s)) { picked = true; break; }
                bool late = now - h.Since >= TriggerHoldSeconds;
                if (!picked && !late) continue;
                _held.RemoveAt(i); TrigReleased++;
                if (late && !picked) { _holdTimedOut++; Log("Co-op: the host's picks for an area script did not come in " + TriggerHoldSeconds + " s; this copy runs it with its own"); }
                _holdReleasing = true;
                try { h.Trigger.OnFactActivate(); }
                catch (System.Exception ex) { Log("Co-op: the held area script failed here: " + ex.Message); }
                finally { _holdReleasing = false; }
            }
        }

        /// <summary>Session over or a load: nothing stays held.</summary>
        void TriggerholdForget() { _held.Clear(); }
        public string TriggerholdStats() { return "area scripts seen " + TrigSeen + ", with picks " + TrigWithPicks + ", ran unheld " + TrigNotHeld + (_trigWhy != "" ? " (" + _trigWhy + ")" : "") + ", held " + _holdCount + ", released " + TrigReleased + ", timed out " + _holdTimedOut; }
#else
        void TriggerholdTick() { }
        void TriggerholdForget() { }
        public string TriggerholdStats() { return ""; }
#endif
    }
}

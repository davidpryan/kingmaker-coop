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
    // is held, when its action tree holds a RandomAction, until the rule in src/Triggerhold.cs releases it (every pick
    // here, the host seen in this area, the host gone, or the cap), then the original runs once. Never held on the host or with the switch off.
    // [IL] ActivateTrigger.OnFactActivate (public virtual) checks m_Once/m_AlreadyTriggered, Conditions.Check(null) and runs
    // Actions; Conditional has IfTrue/IfFalse; RandomAction has Actions[].Action (research/re-script-rolls.md). Not run in the game.
    public partial class GameBridge
    {
        const int TriggerHoldMax = 8;

#if !COOP_STUBS
        sealed class HeldTrigger { public ActivateTrigger Trigger; public Triggerhold.Held State; }
        readonly List<HeldTrigger> _held = new List<HeldTrigger>();
        readonly List<string> _holdReady = new List<string>();
        bool _holdReleasing;
        int _holdCount, _holdTimedOut;

        /// <summary>Names of the RandomActions in an action tree (Conditional branches and RandomAction branches walked).</summary>
        void CollectPickNames(ActionList list, HashSet<string> into, int depth)
        {
            if (list == null || list.Actions == null || depth > 6) return;
            foreach (GameAction a in list.Actions)
            {
                var random = a as RandomAction;
                if (random != null)
                {
                    into.Add(Scriptroll.KeyIn(ElementName(random), Scriptroll.Pick, AreaId));   // the subject ScriptSiteFor uses outside area rounds
                    if (random.Actions != null) foreach (ActionAndWeight w in random.Actions) CollectPickNames(w.Action, into, depth + 1);
                    continue;
                }
                var cond = a as Conditional;
                if (cond != null) { CollectPickNames(cond.IfTrue, into, depth + 1); CollectPickNames(cond.IfFalse, into, depth + 1); }
            }
        }

        /// <summary>The loaded area's name, also while a load is in progress (InGame is false then); null when none.</summary>
        static string TriggerholdArea()
        {
            Game g = Game.Instance;
            if (g == null || g.Player == null || g.CurrentlyLoadedArea == null) return null;
            return g.CurrentlyLoadedArea.name;
        }

        /// <summary>
        /// Hook, prefix on ActivateTrigger.OnFactActivate: false = held here (run again from the tick). Second review pass:
        /// not InGame, which is false inside LoadingProcess (Game.OnAreaLoaded may run this there; the call path is a guess,
        /// no IL bodies read), but a loaded area and player.
        /// </summary>
        public bool OnActivateTrigger(ActivateTrigger trigger)
        {
            if (_holdReleasing || trigger == null || !ScriptRollOn || ScriptRole != "client") return true;
            string area = TriggerholdArea();
            if (area == null) return true;
            if (_held.Count >= TriggerHoldMax) return true;
            foreach (HeldTrigger h in _held) if (h.Trigger == trigger) return false;
            var names = new HashSet<string>();
            CollectPickNames(trigger.Actions, names, 0);
            if (names.Count == 0) return true;
            TrigSeen++;
            var state = new Triggerhold.Held { Since = Time.realtimeSinceStartup, Area = area };
            state.Names.UnionWith(names);
            _held.Add(new HeldTrigger { Trigger = trigger, State = state });
            _holdCount++;
            Log("Co-op: an area script with " + names.Count + " random pick(s) waits here for the host's picks (until all came or the host is in this area; at most " + (int)TriggerholdCap + " s)");
            return false;
        }

        double TriggerholdCap { get { return Session != null ? Session.LagAllowance(Triggerhold.CapSeconds, 2, Triggerhold.CapMaxSeconds) : Triggerhold.CapSeconds; } }
        double TriggerholdGrace { get { return Session != null ? Session.LagAllowance(Triggerhold.HostGraceSeconds, 2, Triggerhold.HostGraceMaxSeconds) : Triggerhold.HostGraceSeconds; } }

        /// <summary>Every frame: run a held trigger when the rule says so (src/Triggerhold.cs), drop it when the area changed.</summary>
        void TriggerholdTick()
        {
            if (_held.Count == 0) return;
            bool client = Session != null && Session.Mode == SessionMode.Client && ScriptRollOn;
            _holdReady.Clear();
            if (client) Session.DecideStore.ReadySubjects(Decisions.Script, _holdReady);
            float now = Time.realtimeSinceStartup;
            string here = TriggerholdArea();
            string hostArea = client ? Session.HostArea : null;
            double cap = TriggerholdCap, grace = TriggerholdGrace;
            for (int i = _held.Count - 1; i >= 0; i--)
            {
                HeldTrigger h = _held[i];
                Triggerhold.Release r = Triggerhold.Check(h.State, now, _holdReady, here, client, hostArea, cap, grace);
                if (r == Triggerhold.Release.Wait) continue;
                _held.RemoveAt(i);
                if (r == Triggerhold.Release.Drop) continue;   // another area: the trigger of the old one is gone
                TriggerholdRun(h, r);
            }
        }

        public int TrigSeen;
        public string TriggerholdStats() { return "area scripts seen " + TrigSeen + ", held " + _holdCount + ", timed out " + _holdTimedOut; }

        void TriggerholdRun(HeldTrigger h, Triggerhold.Release r)
        {
            if (r == Triggerhold.Release.Late) { _holdTimedOut++; Log("Co-op: the host's picks for an area script did not all come in " + (int)TriggerholdCap + " s; this copy runs it with its own where missing"); }
            else if (r == Triggerhold.Release.HostGone) Log("Co-op: the host left while an area script waited for its picks; this copy runs it with its own");
            _holdReleasing = true;
            try { h.Trigger.OnFactActivate(); }
            catch (System.Exception ex) { Log("Co-op: the held area script failed here: " + ex.Message); }
            finally { _holdReleasing = false; }
        }

        /// <summary>
        /// A load (runHere false): nothing stays held, the old area's triggers are gone. Session over (runHere true, review
        /// L1): a script held in the area this copy is still in runs here with its own picks instead of never.
        /// </summary>
        void TriggerholdForget(bool runHere = false)
        {
            if (_held.Count == 0) return;
            if (!runHere) { _held.Clear(); return; }
            string here = TriggerholdArea();
            var list = new List<HeldTrigger>(_held);
            _held.Clear();
            foreach (HeldTrigger h in list)
                if (Triggerhold.Check(h.State, Time.realtimeSinceStartup, null, here, false, null) == Triggerhold.Release.HostGone) TriggerholdRun(h, Triggerhold.Release.HostGone);
        }
#else
        void TriggerholdTick() { }
        void TriggerholdForget(bool runHere = false) { }
#endif
    }
}

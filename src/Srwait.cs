using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The spell effect hold (src/Game/GameBridge.Srwait.cs) belongs to the switch "srwait" (see OwnerPart).</summary>
        static readonly OwnerPart SrwaitOwners = new OwnerPart(FeatureSwitches.SrWait, "src/Srwait.cs")
            .Patches("SrWaitPrefix")
            .Files("GameBridge.Srwait.cs");
    }

    /// <summary>
    /// Switch "srwait" (joined copy; needs "srhost" on every copy), game-free part. The problem: "srhost" (src/Spellres.cs)
    /// makes a single-target spell's spell resistance roll the host's, but the rule runs in one go, so a joined copy that
    /// reaches it before the host's result is there keeps its own roll. A joined player's own character casts on that
    /// player's copy one round trip before the host runs the same order (the same as its swings: src/Attackwait.cs), so for
    /// every spell a joined player cast at a creature with spell resistance the host's result came late and was dropped:
    /// the joined copy showed "resisted" where the host's spell went through (or the reverse), and whatever the spell does
    /// besides a buff (a summon, a teleport, a dispel, a condition) happened on one copy only.
    ///
    /// The fix: the spell's effect on that target waits. The game applies an ability's effect to each target in
    /// AbilityExecutionProcess.DoApplyEffect (private static; 2.1.7b IL), which makes the RuleSpellResistanceCheck and,
    /// when the spell is resisted, returns before the effect. On a joined copy, when the target has spell resistance and the
    /// host's result for that caster, target and spell is not in the decision store yet (DecisionStore.Ready, which only
    /// peeks), the call is put in this queue and skipped; each frame the queue gives back the calls whose result came, or
    /// whose wait (<see cref="MaxSeconds"/>, more on a slow link) ran out, and the game part runs them then. The rule then
    /// finds the host's result and "srhost" forces it. Calls of one subject run in the order they came, one per frame, so
    /// the store's count of checks per subject stays with the host's. Nothing but the timing changes: the projectile, the
    /// animation and the cast itself are not held.
    /// No game, Unity or Steam types here.
    /// </summary>
    public sealed class SrWait
    {
        /// <summary>The longest an effect waits (the same as a swing: the host's skip after 1.0 s has room to arrive).</summary>
        public const double MaxSeconds = 1.5;
        /// <summary>The wait grows with the round trip up to this (Session.LagAllowance(MaxSeconds, 2, MaxLimitSeconds)).</summary>
        public const double MaxLimitSeconds = 4;
        /// <summary>A gap between two frames longer than this is time the game did not run (a pause, a load hitch): not counted towards the wait.</summary>
        public const double PauseGap = 0.25;
        /// <summary>At most this many effects wait at once; one more runs at once (its own roll), counted as <see cref="Full"/>.</summary>
        public const int MaxQueued = 32;

        /// <summary>The wait now: <see cref="MaxSeconds"/>, or more on a slow link (set by the game part).</summary>
        public double Limit = MaxSeconds;

        /// <summary>One effect that waits: its subject (src/Spellres.cs Subject) and what the game part needs to run it.</summary>
        public sealed class Entry
        {
            public string Subject;
            public object Payload;
            public double Since;
            public bool TimedOut;
        }

        readonly List<Entry> _q = new List<Entry>();
        double _last = -1;

        /// <summary>Effects that asked and had the result already, effects that waited, released by the result, released by the wait, not held because the queue was full, dropped (a load).</summary>
        public int Immediate, Held, Released, TimedOut, Full, Dropped;
        /// <summary>Real seconds every held effect waited in total, and the longest wait that ended with the result.</summary>
        public double HeldSeconds, LongestSeconds;

        /// <summary>
        /// Whether an effect is one to hold at all (fourth review pass O3). Before, only a target with spell resistance on
        /// this copy was held; a target the host had given spell resistance (a buff) that this copy did not have yet got
        /// the effect at once, and the host's "resisted" came a round trip later, only counted as late. Now an effect of a
        /// spell that allows spell resistance waits too: the host sends every check, one with no roll as NoRoll, so the
        /// wait ends after one round trip whatever the host found. A dispel is always held (its own domain).
        /// </summary>
        public static bool Holds(bool dispel, bool targetHasSrHere, bool spellAllowsSr)
        {
#if COOP_MUT
            if (Mut.On("srwait_only_sr_here")) return dispel || targetHasSrHere;   // twin: the old rule, a target without spell resistance here is never held
#endif
            return dispel || targetHasSrHere || spellAllowsSr;
        }

        /// <summary>The effects waiting now.</summary>
        public int Waiting { get { return _q.Count; } }

        /// <summary>
        /// An effect is about to be applied to a target with spell resistance. <paramref name="ready"/>: the host's result
        /// for its subject is in the store. True: it waits (the caller skips it now and runs it when <see cref="Due"/> gives
        /// it back). False: apply now. An effect whose subject already has one waiting always waits behind it, even when a
        /// result is there (that result is the earlier one's).
        /// </summary>
        public bool Defer(string subject, bool ready, object payload, double now)
        {
            if (subject == null || payload == null) return false;
            bool behind = false;
            foreach (Entry e in _q) if (e.Subject == subject) { behind = true; break; }
            if (!behind && ready) { Immediate++; return false; }
            if (_q.Count >= MaxQueued) { Full++; return false; }
            if (_q.Count == 0) _last = now;
            _q.Add(new Entry { Subject = subject, Payload = payload, Since = now });
            Held++;
            return true;
        }

        /// <summary>
        /// Every frame the game runs: the effects to apply now, oldest first, at most one per subject (the next one of a
        /// subject is asked on the next frame, after the first has taken its result). <paramref name="ready"/> tells
        /// whether the host's result for a subject is in the store. Time between two calls longer than
        /// <see cref="PauseGap"/> is left out of the wait.
        /// </summary>
        public List<Entry> Due(Func<string, bool> ready, double now)
        {
            var due = new List<Entry>();
            if (_q.Count == 0) { _last = now; return due; }
            if (_last >= 0 && now < _last) foreach (Entry e in _q) e.Since = now;   // a clock that went back: start the wait afresh
            else if (_last >= 0 && now - _last > PauseGap) foreach (Entry e in _q) e.Since += now - _last;   // paused: the wait stands still
            _last = now;
            var seen = new HashSet<string>();
            for (int i = 0; i < _q.Count; i++)
            {
                Entry e = _q[i];
                if (!seen.Add(e.Subject)) continue;   // one per subject and frame, in order
                bool r = ready != null && ready(e.Subject);
                double waited = now - e.Since;
                if (!r && waited < Limit) continue;
                if (r) { Released++; if (waited > LongestSeconds) LongestSeconds = waited; }
                else { TimedOut++; e.TimedOut = true; }
                HeldSeconds += Math.Max(0, waited);
                due.Add(e);
                _q.RemoveAt(i); i--;
            }
            return due;
        }

        /// <summary>Everything waiting, oldest first, and the queue emptied: the session ended (run them here) or a load (drop them; <paramref name="dropped"/> counts them).</summary>
        public List<Entry> TakeAll(bool dropped)
        {
            var all = new List<Entry>(_q);
            _q.Clear();
            if (dropped) Dropped += all.Count;
            return all;
        }

        /// <summary>The line the bot's rolls-stats and the mod window show.</summary>
        public string Report()
        {
            return "srwait at once " + Immediate + ", held " + Held + " (result came " + Released + ", timed out " + TimedOut + ", dropped " + Dropped + ", full " + Full + "), waiting " + Waiting
                + ", longest " + (LongestSeconds * 1000).ToString("0", CultureInfo.InvariantCulture) + " ms";
        }

        /// <summary>The bot's METRICS keys: counters srwait.held, .timedout, .wait_s; level srwait.longest_ms.</summary>
        public void Metrics(IDictionary<string, double> m)
        {
            if (m == null) return;
            m["srwait.held"] = Held;
            m["srwait.timedout"] = TimedOut;
            m["srwait.wait_s"] = HeldSeconds;
            m["srwait.longest_ms"] = Math.Round(LongestSeconds * 1000);
        }
    }
}

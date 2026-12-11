using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    // Design docs/design/efficiency.md, stage 1: one planner for the mod's periodic jobs (game-free).
    //
    // Before this, every periodic job kept its own float timer ("_x += dt; if (_x >= I) { _x = 0; ... }"). Nothing
    // stopped two heavy jobs from landing in the same frame: in game run C the host's 1 s belongings-and-digest step
    // (about 5 ms a run) and its 0.25 s snapshot step (about 3.5 ms a run) shared a frame whenever their timers met, and
    // at the game's ~8 frames a second in a two-copy run that is often.
    //
    // A Cadence holds lanes. Each frame the owner calls Frame(dt) once; it advances every active lane's timer exactly as
    // the old timers did (add dt; when it reaches the interval the lane is due and the timer goes back to 0) and then
    // spreads the due lanes: a lane marked Deferrable that would share the frame with a Heavy lane (or with another
    // deferrable lane already kept in this frame) waits one frame, but only when the frame was short (dt at most
    // MaxDeferDt) and the lane has not waited already. So a slow frame, a test stepping a whole second, or a lane that
    // already waited runs exactly as before; only overlapping work in normal play moves by one frame. Due(lane) then
    // just reads a flag. A lane whose Gate returns false is not due and costs no other work (stage 2 gives the bridge's
    // feature ticks their switch as the gate).
    //
    // Main thread only; allocates nothing after the lanes are added.
    public sealed class Cadence
    {
        public sealed class Lane
        {
            public readonly string Name;
            public readonly float Interval;
            /// <summary>Its run should not share a frame with a deferrable lane (the snapshot step).</summary>
            public bool Heavy;
            /// <summary>May wait one short frame when it would share one with a heavy lane or another deferrable lane.</summary>
            public bool Deferrable;
            /// <summary>Off: the timer does not move (the old code did not reach the timer's line either).</summary>
            public bool Active = true;
            /// <summary>Asked only when the lane's timer is due; false: not due (the timer still restarts).</summary>
            public Func<bool> Gate;
            public float Timer;
            internal bool Due, Waited;
            internal float WaitedFor;
            /// <summary>Since the lane was added: runs, and frames it waited.</summary>
            public long Runs, Deferred;
            internal Lane(string name, float interval) { Name = name; Interval = interval; }
        }

        /// <summary>A due deferrable lane waits only when this frame's dt is at most this (a frame of 0.2 s or more
        /// means the next one is far off, so it runs now).</summary>
        public float MaxDeferDt = 0.2f;
        /// <summary>Frames in which a heavy lane and a deferrable lane, or two deferrable lanes, both ran.</summary>
        public long Shared;
        public long Frames;
        /// <summary>A heavy lane runs in this frame (as decided by the last Frame). Work outside the planner that can wait
        /// a frame (the state hash's deep steps, stage 4) skips such a frame.</summary>
        public bool HeavyDue { get; private set; }

        readonly List<Lane> _lanes = new List<Lane>();

        public Lane Add(string name, float interval, bool heavy = false, bool deferrable = false, Func<bool> gate = null)
        {
            if (interval <= 0f) throw new ArgumentOutOfRangeException("interval");
            foreach (Lane l in _lanes) if (l.Name == name) throw new ArgumentException("lane '" + name + "' twice");
            var lane = new Lane(name, interval) { Heavy = heavy, Deferrable = deferrable, Gate = gate };
            _lanes.Add(lane);
            return lane;
        }

        public IList<Lane> Lanes { get { return _lanes.AsReadOnly(); } }

        /// <summary>Once per frame, before any Due: advances the active lanes and decides which run in this frame.</summary>
        public void Frame(float dt)
        {
            Frames++;
            LastDt = dt;
            bool heavy = false;
            for (int i = 0; i < _lanes.Count; i++)
            {
                Lane l = _lanes[i];
                l.Due = false;
                if (!l.Active) continue;
                l.Timer += dt;
                if (l.Timer < l.Interval) continue;
                if (l.Gate != null && !l.Gate()) { l.Timer = 0f; l.Waited = false; continue; }
                l.Due = true;
                if (l.Heavy) heavy = true;
            }
            bool taken = heavy;   // the frame already holds heavy work, or a deferrable lane kept in it
            bool shared = false;
            for (int i = 0; i < _lanes.Count; i++)
            {
                Lane l = _lanes[i];
                if (!l.Due || l.Heavy || !l.Deferrable) continue;
                if (taken && !l.Waited && dt <= MaxDeferDt)
                {
                    l.Due = false; l.Waited = true; l.WaitedFor = dt; l.Deferred++;   // the timer stays at or past the interval: due next frame
                    continue;
                }
                if (taken) shared = true;
                taken = true;
            }
            for (int i = 0; i < _lanes.Count; i++)
            {
                Lane l = _lanes[i];
                if (!l.Due) continue;
                // A lane that waited keeps the frame it waited (so waiting does not make it rarer); otherwise back to 0
                // as the old timers did.
                l.Timer = l.Waited ? Math.Min(l.WaitedFor, l.Interval * 0.5f) : 0f;
                l.Waited = false; l.Runs++;
            }
            if (shared) Shared++;
            HeavyDue = heavy;
        }

        /// <summary>The dt of the last Frame.</summary>
        public float LastDt { get; private set; }

        /// <summary>
        /// Work outside the planner that would rather not share a frame with a heavy lane (the state hash's deep steps):
        /// true means skip this frame. Like a deferrable lane it waits at most one frame in a row, and never in a long frame
        /// (dt over <see cref="MaxDeferDt"/>). Before (PC run 2026-12-10-fix-threads-pairs-1, "reports" at 0-3 fps): the
        /// deep step skipped every frame with HeavyDue, and below 4 frames a second the 0.25 s snapshot lane is due in
        /// every frame, so the host's deep state hash never finished and no joined copy ever had a result.
        /// <paramref name="waited"/> is the caller's own flag, kept between frames.
        /// </summary>
        public bool HoldsWork(ref bool waited)
        {
            bool hold = HeavyDue && !waited && LastDt <= MaxDeferDt;
#if COOP_MUT
            if (Mut.On("cadence_work_starves")) hold = HeavyDue;   // twin: the old rule, a heavy lane in every frame holds the work for good
#endif
            waited = hold;
            return hold;
        }

        /// <summary>Whether the lane runs in this frame (as decided by the last Frame).</summary>
        public bool Due(Lane lane) { return lane != null && lane.Due; }

        /// <summary>The lane's timer back to 0 and nothing waiting (the old code's "timer = 0").</summary>
        public static void Restart(Lane lane) { if (lane != null) { lane.Timer = 0f; lane.Waited = false; lane.Due = false; } }
    }
}

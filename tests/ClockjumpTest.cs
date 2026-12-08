using System;
using KingmakerCoop;

/// <summary>Issue #426 (switch "clockjump"): when a joined copy's game clock is set to the host's in one step. No network.</summary>
static class ClockjumpTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[clockjump] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rule(); Hold(); Simulated(); Back(); SimulatedBack(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "CLOCKJUMP PASSED" : "CLOCKJUMP: " + failed + " FAILED");
        return failed;
    }

    /// <summary>Calls Decide every 0.25 s for this long; the first non-zero answer and when it came.</summary>
    static double Feed(ClockJump j, ref double t, double seconds, bool known, double offset, bool canStep, out double at)
    {
        at = -1;
        for (double end = t + seconds; t < end; t += 0.25)
        {
            double s = j.Decide(t, known, offset, canStep);
            if (s != 0) { at = t; return s; }
        }
        return 0;
    }

    static void Rule()
    {
        Check(ClockJump.OffsetWithin(16.7, 5, 60) && ClockJump.OffsetWithin(-4, 5, 60) && !ClockJump.OffsetWithin(-6, 5, 60) && !ClockJump.OffsetWithin(61, 5, 60)
            && !ClockJump.OffsetWithin(16.7, 5, 5) && ClockJump.OffsetWithin(-5, 5, 5), "#450: clock-offset within 5 ahead 60 lets the joined copy start up to a minute ahead, not more than 5 s behind");
        double t = 0, at;
        Check(Feed(new ClockJump(), ref t, 20, true, -30, true, out at) == 0, "30 s behind: left to the easing");
        Check(Feed(new ClockJump(), ref t, 20, true, -ClockJump.MinSeconds, true, out at) == 0, "exactly a minute behind: still the easing's");
        Check(Feed(new ClockJump(), ref t, 20, true, 900, true, out at) == 0, "900 s ahead: never stepped back");
        var far = new ClockJump();
        Check(Feed(far, ref t, 20, true, -4000, true, out at) == 0 && far.Why.Contains("story.hours"), "more than an hour behind: left to the state check's story.hours repair (" + far.Why + ")");
        Check(Feed(new ClockJump(), ref t, 20, false, -976, true, out at) == 0, "offset not known: no jump");
        Check(Feed(new ClockJump(), ref t, 20, true, double.NaN, true, out at) == 0, "a NaN offset: no jump");
        var fight = new ClockJump();
        Check(Feed(fight, ref t, 20, true, -976, false, out at) == 0 && fight.Why.StartsWith("not now"), "not in ordinary play or in a fight: no jump (" + fight.Why + ")");
        var j = new ClockJump();
        double s = Feed(j, ref t, 20, true, -976, true, out at);
        Check(s == 976 && j.Jumps == 1 && j.Moved == 976, "976 s behind (the game run of #426): set forward by the whole gap, 976 s (" + s + ")");
        s = Feed(new ClockJump(), ref t, 20, true, -ClockJump.MaxSeconds, true, out at);
        Check(s == ClockJump.MaxSeconds, "exactly an hour behind: still jumped (the state check counts it as the same time)");
        Check(ClockJump.Covers(-61) && ClockJump.Covers(-3600) && !ClockJump.Covers(-60) && !ClockJump.Covers(-3601) && !ClockJump.Covers(120), "Covers: more than a minute and at most an hour behind");
        Check(ClockJump.MaxSeconds <= 3600, "never further than the hour the weather's next change is kept ahead of the host's (#213) and the state check allows");
    }

    static void Hold()
    {
        double t = 100, at;
        var j = new ClockJump();
        double s = Feed(j, ref t, 20, true, -500, true, out at);
        Check(s == 500 && at - 100 >= ClockJump.HoldSeconds - 1e-9 && at - 100 < ClockJump.HoldSeconds + 0.5, "the gap must hold " + ClockJump.HoldSeconds + " s before the jump (came after " + (at - 100) + " s)");
        double t0 = t;
        s = Feed(j, ref t, 40, true, -500, true, out at);
        Check(s == 500 && at - t0 >= ClockJump.GapSeconds - 1e-9, "a second jump waits until " + ClockJump.GapSeconds + " s after the first (" + (at - t0) + " s)");
        // a gap seen only for a moment (a reading just after a load) is never acted on
        var k = new ClockJump(); t = 200;
        for (int i = 0; i < 10; i++) { k.Decide(t, true, -500, true); t += 0.25; k.Decide(t, true, -0.2, true); t += 0.25; }
        Check(k.Jumps == 0, "a gap that keeps coming and going resets the hold: no jump");
        // a fight in the middle: the hold is kept, the jump comes once out of it
        var m = new ClockJump(); t = 300;
        Feed(m, ref t, 3, true, -800, true, out at);
        Check(Feed(m, ref t, 10, true, -800, false, out at) == 0, "no jump during the fight");
        s = Feed(m, ref t, 1, true, -800, true, out at);
        Check(s == 800 && at - t < 0.3 + 1e-9, "right after the fight, the jump (the gap was seen long enough)");
        m.Reset(); t += 40;
        s = Feed(m, ref t, 2, true, -800, true, out at);
        Check(s == 0, "after Reset (a load, the session stops) the gap must hold again");
    }

    /// <summary>
    /// The game run of #426 on a fake clock: the host's snapshots carry its game clock, this copy's estimator reads
    /// them, and the game layer's order (jump if covered, else ease) runs every frame, as GameBridge.TimeTick does.
    /// </summary>
    static void Simulated()
    {
        var est = new GameClockEstimator();
        var jump = new ClockJump();
        bool following = false;
        double host = 10000, here = 10000 - 976, t = 0, dt = 0.05, nextSnap = 0, minHere = here, lastHere = here;
        bool back = false; int jumps = 0;
        for (; t < 40; t += dt)
        {
            host += dt; here += dt;
            if (t >= nextSnap) { est.Add(t, host, t, here, 0); nextSnap += 0.25; }
            if (!est.Known) continue;
            double off = est.Offset;
            if (Math.Abs(off) > ClockFollow.MaxSeconds)
            {
                double s = jump.Decide(t, true, off, true);
                if (s > 0) { here += s; est.Shift(s); jumps++; }
                continue;
            }
            jump.Reset();
            double step = ClockFollow.Step(off, dt, ref following);
            if (step != 0) { here += step; est.Shift(step); }
            if (here < lastHere) back = true;
            lastHere = here;
        }
        Check(jumps == 1 && Math.Abs(here - host) < 0.2 && !back, "976 s behind: one jump, then in step within 0.2 s and never backwards (" + (here - host).ToString("0.00") + " s)");
        Check(est.Known && Math.Abs(est.Offset) < 0.2, "the estimate follows the jump at once (no reset, no new measuring)");

        // 30 minutes behind with the host still playing on: one jump catches up
        est = new GameClockEstimator(); jump = new ClockJump(); jumps = 0;
        host = 50000; here = 50000 - 1800; nextSnap = 0;
        for (t = 0; t < 30; t += dt)
        {
            host += dt; here += dt;
            if (t >= nextSnap) { est.Add(t, host, t, here, 0); nextSnap += 0.25; }
            if (est.Known && Math.Abs(est.Offset) > ClockFollow.MaxSeconds) { double s = jump.Decide(t, true, est.Offset, true); if (s > 0) { here += s; est.Shift(s); jumps++; } }
        }
        Check(jumps == 1 && Math.Abs(here - host) < 0.5, "30 minutes behind: one jump (" + (here - host).ToString("0.00") + " s left)");

        // 2 hours behind: not this rule's (story.hours differs; RepairHours moves it)
        est = new GameClockEstimator(); jump = new ClockJump(); jumps = 0;
        host = 50000; here = 50000 - 7200; nextSnap = 0;
        for (t = 0; t < 30; t += dt)
        {
            host += dt; here += dt;
            if (t >= nextSnap) { est.Add(t, host, t, here, 0); nextSnap += 0.25; }
            if (est.Known) { double s = jump.Decide(t, true, est.Offset, true); if (s > 0) { here += s; jumps++; } }
        }
        Check(jumps == 0, "2 hours behind: no jump (the state check's story.hours repair is for that)");
    }

    /// <summary>Blueprint scan S3 (switch "clockback"): the back rule steps a clock that is a minute to an hour ahead back.</summary>
    static void Back()
    {
        double t = 1000, at;
        Check(Feed(new ClockJump(true), ref t, 30, true, 30, true, out at) == 0, "back: 30 s ahead is the easing's");
        Check(Feed(new ClockJump(true), ref t, 30, true, ClockJump.MinSeconds, true, out at) == 0, "back: exactly a minute ahead is still the easing's");
        Check(Feed(new ClockJump(true), ref t, 30, true, -900, true, out at) == 0, "back: 900 s behind is the forward rule's, never this one's");
        Check(Feed(new ClockJump(), ref t, 30, true, 900, true, out at) == 0, "forward rule: 900 s ahead still never stepped back");
        var far = new ClockJump(true);
        Check(Feed(far, ref t, 30, true, 8 * 3600, true, out at) == 0 && far.Why.Contains("story.hours"), "back: 8 h ahead (KamelandsSafari's 480 minutes) is left to the state check (" + far.Why + ")");
        var fight = new ClockJump(true);
        Check(Feed(fight, ref t, 30, true, 900, false, out at) == 0 && fight.Why.StartsWith("not now"), "back: not in a fight or out of ordinary play (" + fight.Why + ")");
        Check(Feed(new ClockJump(true), ref t, 30, false, 900, true, out at) == 0, "back: offset not known, no step");
        var j = new ClockJump(true); double t0 = t;
        double s = Feed(j, ref t, 30, true, 3000, true, out at);
        Check(s == -3000 && j.Jumps == 1 && j.Moved == -3000, "back: 3000 s ahead (the bot's clock-ahead 3000) is set back by the whole gap (" + s + ")");
        Check(at - t0 >= ClockJump.BackHoldSeconds - 1e-9 && at - t0 < ClockJump.BackHoldSeconds + 0.5, "back: the gap must hold " + ClockJump.BackHoldSeconds + " s first (came after " + (at - t0) + " s)");
        Check(ClockJump.BackHoldSeconds > ClockJump.HoldSeconds, "back waits longer than forward (the host's own run of the skip may come a moment later)");
        Check(Feed(new ClockJump(true), ref t, 30, true, ClockJump.MaxSeconds, true, out at) == -ClockJump.MaxSeconds, "back: exactly an hour ahead is still stepped back");
        Check(ClockJump.CoversAhead(61) && ClockJump.CoversAhead(3600) && !ClockJump.CoversAhead(60) && !ClockJump.CoversAhead(3601) && !ClockJump.CoversAhead(-120), "CoversAhead: more than a minute and at most an hour ahead");
        // a gap that appears for under the hold and goes (the host ran the same skip a moment later): no step
        var k = new ClockJump(true); t += 100;
        for (int i = 0; i < 20; i++) { k.Decide(t, true, 900, true); t += 0.25; }
        for (int i = 0; i < 40; i++) { k.Decide(t, true, 0.1, true); t += 0.25; }
        Check(k.Jumps == 0, "back: a gap gone within the hold (the host skipped too) is never acted on");
    }

    /// <summary>The joined copy skips 3000 s on its own; host and estimator as in Simulated: one step back, then in step.</summary>
    static void SimulatedBack()
    {
        var est = new GameClockEstimator();
        var jump = new ClockJump(); var back = new ClockJump(true);
        bool following = false;
        double host = 20000, here = 20000, t = 0, dt = 0.05, nextSnap = 0;
        int jumps = 0, backs = 0; bool skipped = false;
        for (; t < 60; t += dt)
        {
            host += dt; here += dt;
            if (!skipped && t >= 10) { here += 3000; skipped = true; }   // the TimeSkip on this copy only; the estimator is not told
            if (t >= nextSnap) { est.Add(t, host, t, here, 0); nextSnap += 0.25; }
            if (!est.Known) continue;
            double off = est.Offset;
            if (Math.Abs(off) > ClockFollow.MaxSeconds)
            {
                double s = off < 0 ? jump.Decide(t, true, off, true) : back.Decide(t, true, off, true);
                if (s > 0) jumps++;
                if (s < 0) backs++;
                if (s != 0) { here += s; est.Shift(s); }
                continue;
            }
            jump.Reset(); back.Reset();
            double step = ClockFollow.Step(off, dt, ref following);
            if (step != 0) { here += step; est.Shift(step); }
        }
        Check(backs == 1 && jumps == 0 && Math.Abs(here - host) < 0.5, "3000 s skip on the joined copy only: one step back, no forward jump after it, in step within 0.5 s (" + (here - host).ToString("0.00") + " s, backs " + backs + ", jumps " + jumps + ")");
    }
}

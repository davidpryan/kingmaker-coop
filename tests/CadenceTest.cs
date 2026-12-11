// Design docs/design/efficiency.md stage 1: the planner of periodic steps (src/Cadence.cs), its wiring in Session.Update
// (the host's snapshot step and the belongings step), and a fake-game benchmark of how often two heavy steps share a
// frame, before and after. TCP ports 13040-13041.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using KingmakerCoop;

static class CadenceTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[cadence] " + what); if (!ok) failed++; }
    static string N(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }

    public static int Run()
    {
        try { Rules(); SlowFrames(); Benchmark(); Wired(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "CADENCE PASSED" : "CADENCE: " + failed + " FAILED");
        return failed;
    }

    // ---------------------------------------------------------------- work held for a frame without the snapshot step
    // PC run 2026-12-10-fix-threads-pairs-1, scenario "reports" (copies at 0-3 fps): "statehash-expect-same -> player: no
    // result yet; party: no result yet; area: no result yet" for 90 tries, while the joined copy had hashed its half
    // ("serialize 95 ms + normalize 459 ms over 7 frames (2.3 s)"). The host's deep step waited for a frame without the
    // 0.25 s snapshot lane; below 4 fps that lane is due in every frame, so the step never ran.
    static void SlowFrames()
    {
        foreach (float fps in new[] { 1f, 3f, 3.9f, 10f, 60f })
        {
            var c = new Cadence();
            c.Add("snapshot", 0.25f, heavy: true);
            bool waited = false;
            int steps = 0, heavyFrames = 0, runInARowHeld = 0, worst = 0;
            const int frames = 120;
            for (int i = 0; i < frames; i++)
            {
                c.Frame(1f / fps);
                if (c.HeavyDue) heavyFrames++;
                if (c.HoldsWork(ref waited)) { runInARowHeld++; if (runInARowHeld > worst) worst = runInARowHeld; }
                else { steps++; runInARowHeld = 0; }
            }
            int oldSteps = frames - heavyFrames;   // the old rule: a step only in a frame without the snapshot lane
            Check(worst <= 1 && steps >= frames / 2, N(fps) + " fps: the deep step runs at least every other frame (" + steps + " of " + frames + "; old rule " + oldSteps + ")");
            if (fps < 4f) Check(oldSteps == 0, N(fps) + " fps: the old rule never ran it (the run's 'no result yet')");
        }
        // Short frames: a heavy frame is still skipped once, as stage 4 wants.
        var d = new Cadence();
        d.Add("snapshot", 0.05f, heavy: true);
        bool w = false;
        d.Frame(0.05f);
        Check(d.HeavyDue && d.HoldsWork(ref w) && !d.HoldsWork(ref w), "a short heavy frame is skipped once, the next one is not");
    }

    // ---------------------------------------------------------------- the rules
    static void Rules()
    {
        // Alone, a lane runs exactly like the old timer: add dt, due at the interval, back to 0.
        var c = new Cadence();
        var one = c.Add("one", 1f, deferrable: true);
        int runs = 0;
        for (int i = 0; i < 100; i++) { c.Frame(0.1f); if (c.Due(one)) runs++; }
        float t = 0f; int old = 0;
        for (int i = 0; i < 100; i++) { t += 0.1f; if (t >= 1f) { t = 0f; old++; } }
        Check(runs == old && one.Deferred == 0, "alone: a lane runs as often as the old timer did (" + runs + " = " + old + ")");

        // A deferrable lane due with a heavy one waits one short frame, then runs even if the heavy one is due again.
        c = new Cadence();
        var heavy = c.Add("heavy", 0.1f, heavy: true);
        var light = c.Add("light", 0.5f, deferrable: true);
        var seen = new List<string>();
        for (int i = 0; i < 12; i++) { c.Frame(0.1f); seen.Add((c.Due(heavy) ? "H" : "-") + (c.Due(light) ? "L" : "-")); }
        Check(light.Deferred > 0 && light.Runs > 0 && c.Shared == light.Runs,
            "a heavy lane every frame: the deferrable lane waits once, then shares the frame (" + string.Join(" ", seen.ToArray()) + ")");

        // A long frame (a test stepping 1 s, a stall) never defers.
        c = new Cadence();
        heavy = c.Add("heavy", 0.25f, heavy: true);
        light = c.Add("light", 1f, deferrable: true);
        for (int i = 0; i < 10; i++) c.Frame(1f);
        Check(light.Runs == 10 && heavy.Runs == 10 && light.Deferred == 0, "frames of 1 s: both lanes run every frame, nothing waits");
        c = new Cadence();
        heavy = c.Add("heavy", 0.25f, heavy: true);
        int heavyFrames = 0, dueFrames = 0;
        for (int i = 0; i < 40; i++) { c.Frame(0.1f); if (c.HeavyDue) heavyFrames++; if (c.Due(heavy)) dueFrames++; }
        Check(heavyFrames == dueFrames && heavyFrames > 0, "HeavyDue is true exactly in the frames a heavy lane runs (" + heavyFrames + " of 40)");

        // Two deferrable lanes due together: the second waits a frame.
        c = new Cadence();
        var a = c.Add("a", 1f, deferrable: true);
        var b = c.Add("b", 1f, deferrable: true);
        bool together = false;
        for (int i = 0; i < 50; i++) { c.Frame(0.05f); if (c.Due(a) && c.Due(b)) together = true; }
        Check(!together && b.Deferred > 0 && c.Shared == 0, "two deferrable lanes due at once: they run in different frames");

        // A gate that says no: not due, timer restarts, nothing else asked.
        c = new Cadence();
        bool open = false; int asked = 0;
        var gated = c.Add("gated", 0.5f, gate: () => { asked++; return open; });
        for (int i = 0; i < 20; i++) c.Frame(0.1f);
        Check(gated.Runs == 0 && asked == 4, "a closed gate: never due, asked only when the timer is due (" + asked + " times in 2 s)");
        open = true;
        for (int i = 0; i < 20; i++) c.Frame(0.1f);
        Check(gated.Runs == 4, "an open gate: due every 0.5 s (" + gated.Runs + " in 2 s)");

        // Inactive: the timer does not move.
        c = new Cadence();
        var off = c.Add("off", 0.25f); off.Active = false;
        for (int i = 0; i < 10; i++) c.Frame(0.1f);
        Check(off.Runs == 0 && off.Timer == 0f, "an inactive lane does not count time");

        bool threw = false;
        try { c.Add("off", 1f); } catch (ArgumentException) { threw = true; }
        Check(threw, "a lane name given twice is refused with its name");
    }

    // ---------------------------------------------------------------- the benchmark
    // 15 minutes of play at a jittered frame rate, the host's two periodic steps with the costs game run C measured
    // (snapshot about 3.5 ms a run, belongings with digest about 5.4 ms a run; from the five-minute lines), planned by the
    // old two timers and by the Cadence. Printed as "info" lines; checked: fewer shared frames, same run counts within 2%.
    static void Benchmark()
    {
        foreach (float fps in new[] { 8f, 30f, 60f })
        {
            var oldR = Simulate(fps, false);
            var newR = Simulate(fps, true);
            Console.WriteLine("info [cadence] " + fps + " fps, 15 min: old timers " + oldR.Shared + " shared frames, worst " + N(oldR.Worst) + " ms, p99 " + N(oldR.P99) +
                " ms; cadence " + newR.Shared + " shared, worst " + N(newR.Worst) + " ms, p99 " + N(newR.P99) + " ms; runs snapshot " + oldR.Snaps + "/" + newR.Snaps + ", belongings " + oldR.Belong + "/" + newR.Belong);
            Check(newR.Shared * 10 <= oldR.Shared || (oldR.Shared == 0 && newR.Shared == 0),
                fps + " fps: frames holding both steps fall by 90% or more (" + oldR.Shared + " -> " + newR.Shared + ")");
            Check(Math.Abs(newR.Snaps - oldR.Snaps) <= oldR.Snaps / 50 && Math.Abs(newR.Belong - oldR.Belong) <= oldR.Belong / 50,
                fps + " fps: each step runs as often as before, within 2%");
            Check(newR.Worst <= oldR.Worst, fps + " fps: the worst frame of the two steps is no worse (" + N(oldR.Worst) + " -> " + N(newR.Worst) + " ms)");
        }
    }

    struct Result { public int Shared, Snaps, Belong; public double Worst, P99; }

    static Result Simulate(float fps, bool cadence)
    {
        const double SnapMs = 3.5, BelongMs = 5.4;
        var rnd = new Random(7);
        var r = new Result();
        var cost = new List<double>();
        float tSnap = 0f, tBel = 0f;
        var c = new Cadence();
        var snap = c.Add("snapshot", 0.25f, heavy: true);
        var bel = c.Add("belongings", 1f, deferrable: true);
        double elapsed = 0;
        while (elapsed < 900)
        {
            float dt = (float)(1.0 / fps * (0.7 + 0.6 * rnd.NextDouble()));
            elapsed += dt;
            bool s, b;
            if (cadence) { c.Frame(dt); s = c.Due(snap); b = c.Due(bel); }
            else
            {
                tBel += dt; b = tBel >= 1f; if (b) tBel = 0f;   // Session.Update's order: belongings first
                tSnap += dt; s = tSnap >= 0.25f; if (s) tSnap = 0f;
            }
            if (s) r.Snaps++;
            if (b) r.Belong++;
            if (s && b) r.Shared++;
            double ms = (s ? SnapMs : 0) + (b ? BelongMs : 0);
            if (ms > 0) cost.Add(ms);
        }
        cost.Sort();
        r.Worst = cost.Count == 0 ? 0 : cost[cost.Count - 1];
        r.P99 = cost.Count == 0 ? 0 : cost[(int)(cost.Count * 0.99)];
        return r;
    }

    static int Sent(Session host, Session c) { int n; host.SnapshotsSentTo.TryGetValue(c.LocalId, out n); return n; }

    // ---------------------------------------------------------------- the wiring in Session.Update
    static void Wired()
    {
        int port = 13040;
        var hg = new FakeGame("cad-h"); var cg = new FakeGame("cad-c");
        var host = new Session(hg); host.AutoSendSaves = false; host.StartHost(port, "Hosty");
        var c = new Session(cg);
        c.Join("127.0.0.1", port, "Cleo");
        for (int i = 0; i < 80 && !c.Welcomed; i++) { host.Update(0.25f); c.Update(0.25f); TW.Nap(6); }
        Check(c.Welcomed, "wiring: joined");
        var lanes = host.Cadence.Lanes;
        var snap = lanes.FirstOrDefault(l => l.Name == "snapshot");
        var bel = lanes.FirstOrDefault(l => l.Name == "belongings");
        Check(snap != null && bel != null && snap.Heavy && bel.Deferrable, "wiring: the host's session plans its snapshot (heavy) and belongings (deferrable) steps");
        if (snap == null || bel == null) { host.Stop(); c.Stop(); return; }
        long s0 = snap.Runs, b0 = bel.Runs, shared0 = host.Cadence.Shared, sent0 = Sent(host, c);
        // 30 s at 10 frames a second. Every frame waits for what is on its way (TW.Nap(0) only settles: nothing in flight, it
        // returns at once): a snapshot still in the TCP send queue counts as a backlog, and the host rightly holds the next
        // one back ("behind"), so on a busy machine the count depended on when the sender thread ran.
        for (int i = 0; i < 300; i++) { host.Update(0.1f); c.Update(0.1f); TW.Nap(i % 10 == 0 ? 2 : 0); }
        long snaps = snap.Runs - s0, bels = bel.Runs - b0;
        Check(snaps >= 95 && snaps <= 101, "wiring: 30 s at 0.1 s frames, a snapshot step every third frame as before (" + snaps + ")");
        Check(bels >= 26 && bels <= 31, "wiring: the belongings step about once a second (" + bels + ")");
        Check(host.Cadence.Shared == shared0 && bel.Deferred > 0, "wiring: no frame held both steps; belongings waited a frame " + bel.Deferred + " time(s)");
        Check(Sent(host, c) - sent0 >= 90, "wiring: the snapshots were sent (" + (Sent(host, c) - sent0) + ")");
        var cl = c.Cadence.Lanes.FirstOrDefault(l => l.Name == "snapshot");
        Check(cl != null && cl.Runs == 0, "wiring: a joined copy's snapshot lane never runs");
        host.Stop(); c.Stop();
    }
}

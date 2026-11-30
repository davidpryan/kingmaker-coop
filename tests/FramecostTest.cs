using System;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>Thread "framecost" (issue #28): the frame-cost meter with a fake clock, its text, and its own cost. No ports.
/// Runs after the session suites, so it first checks that their sessions were counted (the wiring in Session.cs).</summary>
static class FramecostTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[framecost] " + what); if (!ok) failed++; }

    static long _t;
    const long Tps = 1000000;   // fake clock: one tick = 1 us
    static void Spend(int slot, long us) { long b = Framecost.Begin(); _t += us; Framecost.End(slot, b); }

    public static int Run() {
        try { Wiring(); Fake(); Text(); Cost(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { Framecost.Clock = null; Framecost.TicksPerSecond = System.Diagnostics.Stopwatch.Frequency; Framecost.Enabled = true; Framecost.Reset(); }
        Console.WriteLine(failed == 0 ? "FRAMECOST PASSED" : "FRAMECOST: " + failed + " FAILED");
        return failed;
    }

    static void Wiring()
    {
        Check(Framecost.SentBytes(MsgType.Hello) > 0 && Framecost.ReceivedBytes(MsgType.Welcome) > 0 && Framecost.Calls(Framecost.Handle) > 0,
            "the earlier session suites' messages were counted by type, and their message handling was timed (Session.cs wiring)");
    }

    static void Fake()
    {
        Framecost.Reset(); Framecost.Enabled = true;
        Framecost.Clock = () => _t; Framecost.TicksPerSecond = Tps; _t = 1000;
        int a = Framecost.Register("test.a"), b = Framecost.Register("test.b");
        Check(Framecost.Register("test.a") == a && a != b && Framecost.Register("session", true) == Framecost.Session, "a name always gets the same slot");

        // Frame 1: session 300 us containing apply 200 us; bridge 500 us containing a 100 and b 350.
        long s0 = Framecost.Begin(); Spend(Framecost.Apply, 200); _t += 100; Framecost.End(Framecost.Session, s0);
        long b0 = Framecost.Begin(); Spend(a, 100); Spend(b, 350); _t += 50; Framecost.End(Framecost.Bridge, b0);
        Framecost.FrameEnd();
        // Frame 2: bridge 6 ms, all in a.
        b0 = Framecost.Begin(); Spend(a, 6000); Framecost.End(Framecost.Bridge, b0);
        Framecost.FrameEnd();
        // Frame 3: nothing timed.
        Framecost.FrameEnd();
        Check(Framecost.Frames == 3, "three frames counted (" + Framecost.Frames + ")");
        Check(Framecost.TotalTicks(Framecost.Session) == 300 && Framecost.TotalTicks(Framecost.Bridge) == 6500 && Framecost.TotalTicks(a) == 6100 && Framecost.Calls(a) == 2 && Framecost.MaxTicks(a) == 6000,
            "per slot: calls, total and worst call add up");
        Check(Math.Abs(Framecost.AverageFrameMs - (0.8 + 6.0) / 3) < 1e-9, "a frame's cost is its top slots only (parts inside are not counted twice): avg " + Framecost.AverageFrameMs + " ms");
        Check(Framecost.WorstFrameTicks == 6000 && Framecost.WorstFramePart == "test.a", "the worst frame and its largest part (" + Framecost.WorstFrameTicks + " us, " + Framecost.WorstFramePart + ")");
        Check(Framecost.Over(a, 1) == 1 && Framecost.Over(a, 4) == 1 && Framecost.Over(a, 16) == 0 && Framecost.Over(b, 1) == 0, "calls over 1 / 4 / 16 ms");

        Framecost.Enabled = false;
        long off = Framecost.Begin(); _t += 5000; Framecost.End(a, off); Framecost.FrameEnd(); Framecost.Sent(new byte[] { 7, 1, 2 });
        Check(off == Framecost.Off && Framecost.Calls(a) == 2 && Framecost.Frames == 3 && Framecost.SentBytes(MsgType.Snapshot) == 0, "switched off: nothing is counted");
        Framecost.Enabled = true;
        long late = Framecost.Begin(); Framecost.Enabled = false; Framecost.End(a, late); Framecost.Enabled = true;
        Check(Framecost.Calls(a) == 2, "switched off between Begin and End: not counted");

        Framecost.Sent(new byte[100]); // type 0: unknown
        var snap = new byte[1000]; snap[0] = (byte)MsgType.Snapshot;
        for (int i = 0; i < 3; i++) Framecost.Sent(snap);
        var game = new byte[50]; game[0] = (byte)MsgType.Game; Framecost.Received(game); Framecost.Received(null); Framecost.Received(new byte[0]);
        Check(Framecost.SentBytes(MsgType.Snapshot) == 3000 && Framecost.ReceivedBytes(MsgType.Game) == 50, "bytes per message type, sent and received; empty messages ignored");
        long mark = Framecost.Begin(); _t += 30; Framecost.Lap(b, ref mark); _t += 70; Framecost.Lap(b, ref mark);
        Check(Framecost.Calls(b) == 3 && Framecost.TotalTicks(b) == 450 && mark == _t, "laps: each adds the time since the last mark and moves it");
        long offMark = Framecost.Off; Framecost.Lap(b, ref offMark);
        Check(Framecost.Calls(b) == 3 && offMark == Framecost.Off, "a lap from a Begin made while switched off does nothing");
    }

    static void Text()
    {
        string report = Framecost.Report();
        Check(report.Contains("test.a") && report.Contains("session.apply") && report.Contains("Snapshot") && report.Contains("type0") && report.Contains("3 frames"),
            "the table lists the parts, the message types and the frames:\n" + report);
        string line = Framecost.WindowLine(300);
        Check(line.StartsWith("mod frame cost last 5 min: avg 2.267 ms, worst 6.000 ms (largest part test.a), 3 frames; top: test.a 2.033") && line.Contains("KB/min sent") && line.Contains("most Snapshot 95%"),
            "the five-minute line: " + line);
        Check(Framecost.WindowFrames == 0 && Framecost.Frames == 3, "the line starts a new window; the table's counts stay");
        Check(Framecost.WindowLine(30).StartsWith("mod frame cost last 30 s: no frames counted"), "an empty window says so: " + Framecost.WindowLine(30));
        Check(Framecost.Brief().StartsWith("frames=3 avg=2.267ms worst=6.000ms (test.a)"), "the bot's line: " + Framecost.Brief());
        Framecost.Reset();
        Check(Framecost.Frames == 0 && Framecost.Calls(Framecost.Register("test.a")) == 0 && Framecost.SentBytes(MsgType.Snapshot) == 0 && Framecost.Brief() == "no frames counted", "perf-reset clears everything");
        int overflow = -1;
        for (int i = 0; i < Framecost.MaxSlots + 5; i++) overflow = Framecost.Register("many." + i);
        Check(overflow == Framecost.MaxSlots - 1, "more names than slots: the last slot takes the rest");
    }

    static void Cost()
    {
        Framecost.Clock = null; Framecost.TicksPerSecond = System.Diagnostics.Stopwatch.Frequency; Framecost.Reset(); Framecost.Enabled = true;
        int part = Framecost.Register("test.a");
        double pair = Framecost.Calibrate(20000);
        double pairNs = pair * 1e9 / Framecost.TicksPerSecond;
        var getBytes = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
        var data = new byte[64]; data[0] = (byte)MsgType.Snapshot;
        // 1000 frames of what the game does: 2 top slots (Begin/End pairs) and 27 laps for the parts, a few messages.
        for (int i = 0; i < 2; i++) { long b = Framecost.Begin(); Framecost.End(part, b); Framecost.FrameEnd(); }   // JIT
        long b0 = getBytes != null ? (long)getBytes.Invoke(null, null) : 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int f = 0; f < 1000; f++)
        {
            long top = Framecost.Begin();
            long s = Framecost.Begin(); Framecost.End(Framecost.Session, s);
            long mark = Framecost.Begin();
            for (int k = 0; k < 27; k++) Framecost.Lap(part, ref mark);
            Framecost.End(Framecost.Bridge, top);
            Framecost.Sent(data); Framecost.Received(data);
            Framecost.FrameEnd();
        }
        watch.Stop();
        long b1 = getBytes != null ? (long)getBytes.Invoke(null, null) : 0;
        double usPerFrame = watch.Elapsed.TotalMilliseconds * 1000.0 / 1000;
        Console.WriteLine("info [framecost] one Begin/End pair ~" + pairNs.ToString("0") + " ns; 3 pairs + 27 laps + FrameEnd + 2 byte counts (as Main.OnUpdate and Tick do): " + usPerFrame.ToString("0.00") + " us per frame"
            + (getBytes != null ? ", " + (b1 - b0) + " bytes allocated over 1000 frames" : ""));
        if (getBytes != null) Check(b1 - b0 < 1024, "nothing allocated per frame (" + (b1 - b0) + " bytes over 1000 frames, the counter's own boxing included)");
        Check(usPerFrame < 20, "the meter costs a few microseconds a frame at most (" + usPerFrame.ToString("0.00") + " us; issue #28 asks ~1-2 us)");
        string report = Framecost.Report();
        Check(report.Contains("meter itself"), "the table says what the meter itself costs:\n" + report.Split('\n')[1]);
    }
}

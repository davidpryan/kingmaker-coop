// Design docs/design/efficiency.md stage 4, first step: the sampler that times each of the bridge's notice ticks one
// frame in 16 (src/Ticksample.cs), with a fake clock, and its cost in the frames it does not sample. No ports.
using System;
using System.Diagnostics;
using System.Globalization;
using KingmakerCoop;

static class TicksampleTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[ticksample] " + what); if (!ok) failed++; }

    public static int Run()
    {
        try { Fake(); Cost(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "TICKSAMPLE PASSED" : "TICKSAMPLE: " + failed + " FAILED");
        return failed;
    }

    static void Fake()
    {
        long t = 0;
        var s = new TickSampler { Clock = () => t, TicksPerSecond = 1000000 };   // one tick = 1 us
        int a = s.Register("activity"), b = s.Register("clog"), c = s.Register("idle");
        Check(s.Register("clog") == b, "a name registered twice gets the same number");
        int sampled = 0;
        for (int f = 0; f < 160; f++)
        {
            if (s.FrameStart(true)) sampled++;
            long x = s.Begin(); t += 40; s.End(a, x);
            x = s.Begin(); t += f % 2 == 0 ? 10 : 30; s.End(b, x);
            x = s.Begin(); s.End(c, x);
        }
        Check(sampled == 10 && s.SampledFrames == 10, "one frame in 16 is sampled (" + sampled + " of 160)");
        string line = s.Line(2);
        Check(line.StartsWith("ticks sampled in 10 frames") && line.Contains("activity 40 us") && line.IndexOf("activity") < line.IndexOf("clog") && !line.Contains("idle"),
            "the line names the costliest ticks first, at most n of them (" + line + ")");
        Check(line.Contains("clog 30 us (worst 30)"), "average and worst per tick are in microseconds (sampled frames are the odd-numbered ones here)");
        s.Reset();
        Check(s.Line(3) == "" && s.SampledFrames == 0, "Reset starts a new window");
        s.FrameStart(false);
        for (int f = 0; f < 32; f++) { s.FrameStart(false); long x = s.Begin(); t += 5; s.End(a, x); }
        Check(s.Line(3) == "", "switched off (the frame-cost meter off): nothing is sampled");
    }

    static void Cost()
    {
        var s = new TickSampler();
        int a = s.Register("x");
        const int Frames = 200000;
        var sw = Stopwatch.StartNew();
        for (int f = 0; f < Frames; f++)
        {
            bool on = s.FrameStart(true);
            for (int k = 0; k < 37; k++) { long x = on ? s.Begin() : 0; if (on) s.End(a, x); }
        }
        double usPerFrame = sw.Elapsed.TotalMilliseconds * 1000 / Frames;
        Console.WriteLine("info [ticksample] 37 ticks a frame, one frame in 16 sampled: " + usPerFrame.ToString("0.000", CultureInfo.InvariantCulture) + " us per frame for the sampler");
        Check(usPerFrame < 5, "the sampler costs under 5 us a frame for 37 ticks (" + usPerFrame.ToString("0.000", CultureInfo.InvariantCulture) + ")");
    }
}

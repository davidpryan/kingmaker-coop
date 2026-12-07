// Thread "rng": the game-free part of the RNG diagnostics (src/Rng.cs) and its opt-in switch. Ports 12640-12659.
// Not part of the mod. Build together with LoopbackTest.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using KingmakerCoop;

static class RngTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "rng: " + what); if (!ok) failed++; }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }

    public static int Run()
    {
        string saved = FeatureSwitches.FilePath;
        try { Model(); Meter(); Windows(); Compare(); Generators(); Switch(); Messages(12640); }
        finally { FeatureSwitches.FilePath = null; FeatureSwitches.SetAll(true); FeatureSwitches.ResetToDefaults(); FeatureSwitches.FilePath = saved; }
        Console.WriteLine(failed == 0 ? "RNG PASSED" : "RNG: " + failed + " FAILED");
        return failed;
    }

    static RngState Advance(RngState s, long n) { for (long i = 0; i < n; i++) s = RngModel.Step(s); return s; }

    static void Model()
    {
        // Marsaglia (2003), "Xorshift RNGs": xor128 from x=123456789, y=362436069, z=521288629, w=88675123 first returns 3701687786.
        RngState m = RngModel.Step(new RngState(123456789u, 362436069u, 521288629u, 88675123u));
        Check(m.S3 == 3701687786u && m.S0 == 362436069u && m.S2 == 88675123u, "one step is Marsaglia's xorshift128 (first output " + m.S3 + ")");
        RngState a = RngModel.FromSeed(12345);
        Check(a.S0 == 12345u && a.S1 == unchecked(1812433253u * 12345u + 1u), "a seed fills the four words the Mersenne-Twister way");
        RngState b = Advance(a, 777);
        Check(RngModel.StepsBetween(a, b, 1000) == 777, "the steps between two states are counted (777)");
        Check(RngModel.StepsBetween(a, a, 1000) == 0, "the same state is 0 steps");
        Check(RngModel.StepsBetween(a, b, 500) == -1, "beyond the limit is -1 (not known), not a wrong count");
        Check(RngModel.StepsBetween(b, a, 5000) == -1, "a state behind is not found going forward");
        Check(RngModel.StepsBetween(RngModel.FromSeed(1), RngModel.FromSeed(2), 20000) == -1, "two seeds are not mistaken for steps of each other");
    }

    static void Meter()
    {
        var meter = new RngMeter { WindowSeconds = 10 };
        meter.Reset();
        RngState s = RngModel.FromSeed(99);
        long dice = 0, calls = 0, frames = 0;
        RngWindow done = null;
        Check(meter.Sample(0, s, 0, 0, 0, "Default") == null && meter.Last == null, "the first sample only sets the start");
        for (int t = 1; t <= 10; t++)
        {
            s = Advance(s, 500); dice += 20; calls += 10; frames += 60;
            RngWindow w = meter.Sample(t, s, dice, calls, frames, "Default");
            if (w != null) done = w;
        }
        Check(done != null && done.Steps == 5000 && done.DiceDraws == 200 && done.DiceCalls == 100 && done.Frames == 600 && Math.Abs(done.Seconds - 10) < 1e-9,
            "a ten-second window: 5000 stream steps, 200 dice draws in 100 calls, 600 frames (" + (done == null ? "none" : done.Line()) + ")");
        Check(done != null && done.OtherDraws == 4800 && Math.Abs(done.PerSecond(done.OtherDraws) - 480) < 1e-9 && Math.Abs(done.Fps - 60) < 1e-9 && done.Context == "Default", "draws other than dice: 480 a second, at 60 fps");
        Check(meter.ModelConfirmed && !meter.ModelRejected && done.Model == "confirmed" && meter.WindowsDone == 1, "a matched non-zero count confirms the model");

        // Context changes inside a window; a quiet second (no draws) is 0 steps, not a miss.
        RngWindow second = null;
        for (int t = 11; t <= 20; t++)
        {
            if (t != 15) s = Advance(s, 100);
            RngWindow w = meter.Sample(t, s, dice, calls, frames, t < 15 ? "Default" : "Default/combat");
            if (w != null) second = w;
        }
        Check(second != null && second.Steps == 900 && second.MissedSamples == 0 && second.Context == "mixed", "a quiet second counts 0; a window across a change of situation says 'mixed' (" + (second == null ? "none" : second.Line()) + ")");

        // A jump the stepper cannot follow: the sample is missed and the window's steps are unknown, the model stays confirmed.
        meter.MaxStepsPerSample = 1000;
        RngWindow third = null;
        for (int t = 21; t <= 30; t++)
        {
            s = Advance(s, t == 25 ? 5000 : 10);
            RngWindow w = meter.Sample(t, s, dice, calls, frames, "Default");
            if (w != null) third = w;
        }
        Check(third != null && !third.StepsKnown && third.MissedSamples == 1 && third.OtherDraws == -1 && meter.ModelConfirmed, "more steps than the limit in one second: that window's steps are unknown, the model stays confirmed");

        // Counters that go back (the mod reloaded): start over, no negative counts.
        Check(meter.Sample(31, s, 0, 0, 0, "Default") == null, "counters going back start a new window instead of counting backwards");

        // A stream that does not follow the model: rejected after three changed samples, then no more stepping.
        var wrong = new RngMeter { WindowSeconds = 5, MaxStepsPerSample = 2000 };
        wrong.Reset();
        var rnd = new Random(7);
        RngWindow last = null;
        for (int t = 0; t <= 10; t++)
        {
            var st = new RngState((uint)rnd.Next(), (uint)rnd.Next(), (uint)rnd.Next(), (uint)rnd.Next());
            RngWindow w = wrong.Sample(t, st, t * 3, t, t * 30, "Default");
            if (w != null) last = w;
        }
        Check(wrong.ModelRejected && !wrong.ModelConfirmed && wrong.StepsTried <= 3 * 2000, "a stream the model cannot follow is rejected after three samples and not stepped any more (" + wrong.StepsTried + " steps tried)");
        Check(last != null && !last.StepsKnown && last.Model == "rejected" && last.DiceDraws == 15 && last.Line().Contains("steps unknown (model rejected"), "a window with the model rejected still reports the dice (" + (last == null ? "none" : last.Line()) + ")");
    }

    static void Windows()
    {
        var w = new RngWindow { Seconds = 10.004, Steps = 4321, Samples = 10, MissedSamples = 0, DiceDraws = 33, DiceCalls = 20, Frames = 612, Context = "Default/combat", Model = "confirmed" };
        RngWindow back = RngWindow.FromValues(w.ToValues());
        Check(back != null && back.Seconds == w.Seconds && back.Steps == 4321 && back.DiceDraws == 33 && back.DiceCalls == 20 && back.Frames == 612 && back.Samples == 10 && back.Context == "Default/combat" && back.Model == "confirmed",
            "a window survives the game message (values) unchanged");
        Check(w.ToValues().Count <= 20 && w.ToValues().Values.All(x => x.Length < 64), "a window is a small message (" + w.ToValues().Count + " values)");
        var bad = w.ToValues(); bad["sec"] = "0";
        var bad2 = w.ToValues(); bad2.Remove("steps");
        var bad3 = w.ToValues(); bad3["dice"] = "lots";
        Check(RngWindow.FromValues(bad) == null && RngWindow.FromValues(bad2) == null && RngWindow.FromValues(bad3) == null && RngWindow.FromValues(null) == null, "values that are not a window are refused, not guessed");
        var unknown = w.ToValues(); unknown["steps"] = "-1";
        Check(!RngWindow.FromValues(unknown).StepsKnown, "unknown steps stay unknown");
    }

    static RngWindow Win(double sec, long steps, long dice, long frames) { return new RngWindow { Seconds = sec, Steps = steps, DiceDraws = dice, DiceCalls = dice, Frames = frames, Samples = 10, Context = "Default", Model = steps < 0 ? "rejected" : "confirmed" }; }

    static void Compare()
    {
        RngWindow host = Win(10, 6000, 40, 600), client = Win(10, 2500, 0, 300);
        string line = RngCompare.Compare(client, host, "here", "host");
        Check(RngCompare.Verdict(client, host) == "parts" && line.StartsWith("Co-op: RNG diagnostics (report only)") && line.Contains("250/s vs 596/s") && line.Contains("within about 0"),
            "different frame rates: the non-dice draws differ and the line says a common seed would part (" + line + ")");
        RngWindow same1 = Win(10, 3000, 0, 600), same2 = Win(10, 3000, 0, 600);
        string sameLine = RngCompare.Compare(same1, same2, "here", "host");
        Check(RngCompare.Verdict(same1, same2) == "parts" && sameLine.Contains("timed by frames"), "equal counts of non-dice draws still part (their order against the dice is frame-timed)");
        RngWindow quiet1 = Win(10, 12, 12, 600), quiet2 = Win(10, 30, 30, 600);
        Check(RngCompare.Verdict(quiet1, quiet2) == "could-hold" && RngCompare.Compare(quiet1, quiet2, "here", "host").Contains("could hold"), "only dice on both copies: a common seed could hold there");
        Check(RngCompare.Verdict(Win(10, -1, 5, 600), host) == "unknown" && RngCompare.Compare(Win(10, -1, 5, 600), host, "here", "host").Contains("not known on here"), "unknown steps on one copy: no verdict, dice still shown");
        Check(RngCompare.Compare(null, host, "here", "host").Contains("nothing to compare"), "nothing to compare is said so");
    }

    // Issue #6: what a keyed state swap around one-shot generators would cover (report only).
    static void Generators()
    {
        var host = new RngGenLog();
        var here = new RngGenLog();
        host.Add("loot", "unit-a|bp1", 3, 7); here.Add("loot", "unit-a|bp1", 3, 7);
        host.Add("loot", "unit-b|bp2", 2, 5); here.Add("loot", "unit-b|bp2", 2, 9);    // same dice, other stream steps
        host.Add("loot", "unit-c|bp2", 1, -1); here.Add("loot", "unit-c|bp2", 1, 4);   // steps unknown on one side: dice decide
        host.Add("kingdom", "day 40", 12, 30);                                           // the client blocks the kingdom day
        here.Add("loot", "unit-d|bp3", 0, 0);
        Check(host.Line() == "loot 3 calls (6 dice, 2 with 12 steps known), kingdom 1 call (12 dice, 30 steps)", "the log line counts calls, dice and known steps (" + host.Line() + ")");
        RngGenLog back = RngGenLog.FromValues(host.ToValues());
        Check(back != null && back.Line() == host.Line() && back.ByKind["loot"].Recent.Count == 3 && back.ByKind["loot"].Recent[2].Steps == -1 && back.ByKind["loot"].Recent[0].Key == "unit-a|bp1",
            "the log goes through game-message values and back");
        Check(RngGenLog.FromValues(new Dictionary<string, string> { { "kinds", "loot" } }) == null && RngGenLog.FromValues(new Dictionary<string, string> { { "kinds", "loot" }, { "loot.n", "1,x,0,0" } }) == null
            && RngGenLog.FromValues(null) == null, "broken values are refused");

        List<RngGenResult> r = RngGenCompare.Compare(here, back);
        RngGenResult loot = r.First(x => x.Kind == "loot"), kingdom = r.First(x => x.Kind == "kingdom");
        Check(loot.Matched == 3 && loot.Same == 2 && loot.Differ.Count == 1 && loot.Differ[0].StartsWith("unit-b|bp2 (here 2 dice/9 steps, there 2 dice/5 steps)") && loot.OnlyHere == 1 && loot.OnlyThere == 0 && loot.Verdict == "differs",
            "calls are matched by key; a call that moved the stream differently is named (" + string.Join("; ", loot.Differ.ToArray()) + ")");
        Check(kingdom.Verdict == "one-side" && kingdom.HereCalls == 0 && kingdom.ThereCalls == 1 && kingdom.OnlyThere == 1, "a generator that ran on one copy only is 'one-side'");
        string line = RngGenCompare.Line(r, "here", "host");
        Check(line.StartsWith("Co-op: RNG generators (report only, nothing swapped): loot differs: here 4 calls, host 3; 3 with the same key, 2 drew the same") && line.Contains("kingdom one-side"), "the comparison line (" + line + ")");

        var a = new RngGenLog(); var b = new RngGenLog();
        a.Add("camp", "rest 100", 1, 1); a.Add("camp", "rest 100", 2, 2); b.Add("camp", "rest 100", 1, 1); b.Add("camp", "rest 100", 2, 2);
        Check(RngGenCompare.Compare(a, b).Single().Verdict == "would-hold" && RngGenCompare.Compare(a, b).Single().Matched == 2, "a key used twice is matched in order; all the same: 'would-hold'");
        Check(RngGenCompare.Compare(new RngGenLog(), new RngGenLog()).Count == 0 && RngGenCompare.Line(new List<RngGenResult>(), "here", "host").Contains("no one-shot generator ran"), "nothing ran: said so");

        var keep = new RngGenLog { KeepPerKind = 5 };
        for (int i = 0; i < 12; i++) keep.Add("loot", "u" + i + "\tx\ny", 1, 1);
        int v = keep.Version;
        Check(keep.ByKind["loot"].Calls == 12 && keep.ByKind["loot"].Recent.Count == 5 && keep.ByKind["loot"].Recent[0].Key == "u7 x y" && v == 12, "only the most recent calls are kept (totals stay); tabs and line breaks in keys are cleaned");
        RngGenLog mapped = keep.Mapped(k => k.Replace("u11", "host-11"));
        Check(mapped.ByKind["loot"].Calls == 12 && mapped.ByKind["loot"].Recent[4].Key == "host-11 x y" && keep.ByKind["loot"].Recent[4].Key == "u11 x y", "a mapped copy renames keys (a client's ids to the host's) and leaves the log alone");
        keep.Clear();
        Check(keep.ByKind.Count == 0 && keep.Version != v && keep.Line() == "no calls", "clearing empties the log and counts as a change");
    }

    static void Switch()
    {
        FeatureSwitches.FilePath = null;
        string line = FeatureSwitches.Load(null);
        FeatureInfo f = FeatureSwitches.Find(FeatureSwitches.Rng);
        int n = FeatureSwitches.All.Count;
        // 2026-12-07: opt-ins are on by default (#523) and Load gives a switch missing from the file its default.
        Check(f != null && f.On && f.OptIn && f.Default && f.Label == "RNG diagnostics (report only)" && FeatureSwitches.On(FeatureSwitches.Rng), "the rng switch exists and is on by default, as every opt-in since 2026-12-06 (" + line + ")");
        Check(!FeatureSwitches.All.Contains(f) && FeatureSwitches.OptIn.Contains(f) && FeatureSwitches.OffCount == 0 && FeatureSwitches.Summary().StartsWith("all " + n + " on; diagnostics on: ") && FeatureSwitches.Summary().Contains("rng"),
            "it is an opt-in: not among the newer features; the summary names it among the opt-ins on (" + FeatureSwitches.Summary() + ")");
        Check(FeatureSwitches.Set(FeatureSwitches.Rng, false) && !FeatureSwitches.On(FeatureSwitches.Rng) && !FeatureSwitches.Summary().Contains("rng") && FeatureSwitches.List().Contains("rng=off"), "switched off: the summary drops it and the list says off");
        string text = FeatureSwitches.Format();
        Check(text.Contains("\nrng=off"), "switches.txt lists it while off (a missing line would mean the default, on)");
        FeatureSwitches.SetAll(true);
        Check(!FeatureSwitches.On(FeatureSwitches.Rng), "'All on' leaves an opt-in as it is");
        FeatureSwitches.Set(FeatureSwitches.Rng, true);
        List<string> changed = FeatureSwitches.SetAll(false);
        Check(!FeatureSwitches.On(FeatureSwitches.Rng) && changed.Contains("rng") && FeatureSwitches.OffCount == n, "safe mode turns it off too");
        Check(FeatureSwitches.Parse("rng=on\n").Count == 0 && FeatureSwitches.On(FeatureSwitches.Rng), "a file with rng=on reads back on");
        Check(FeatureSwitches.Parse(text).Count == 0 && !FeatureSwitches.On(FeatureSwitches.Rng), "a file with rng=off reads back off");
        FeatureSwitches.Load(null);
        Check(FeatureSwitches.On(FeatureSwitches.Rng) && FeatureSwitches.OffCount == 0, "a fresh start without the file: every switch at its default, on");
    }

    static void Messages(int port)
    {
        var gh = new FakeGame("rng-h"); var gc = new FakeGame("rng-c");
        var sh = new Session(gh); var sc = new Session(gc);
        sh.AutoSendSaves = false; sc.AutoSendSaves = false;
        try
        {
            sh.StartHost(port, "H"); sc.Join("127.0.0.1", port, "C");
            Fast(10, sh, sc);
            var w = new RngWindow { Seconds = 10.01, Steps = 5123, Samples = 10, DiceDraws = 40, DiceCalls = 22, Frames = 598, Context = "Default/combat", Model = "confirmed" };
            sh.SendGame("rng.window", w.ToValues());
            sc.SendGame("rng.window", w.ToValues());
            Fast(4, sh, sc);
            string atClient = gc.GameMessages.FirstOrDefault(m => m.Contains(":rng.window:"));
            string atHost = gh.GameMessages.FirstOrDefault(m => m.Contains(":rng.window:"));
            Func<string, RngWindow> parse = m =>
            {
                if (m == null) return null;
                string body = m.Substring(m.IndexOf(":rng.window:", StringComparison.Ordinal) + ":rng.window:".Length);
                var v = body.Split(',').Select(p => p.Split(new[] { '=' }, 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
                return RngWindow.FromValues(v);
            };
            RngWindow c = parse(atClient), h = parse(atHost);
            Check(sc.Status == "Joined" && c != null && c.Steps == 5123 && c.Context == "Default/combat" && atClient.StartsWith("0:"), "a window from the host reaches the player intact (" + (atClient ?? "nothing; " + sc.Status) + ")");
            Check(h != null && h.DiceDraws == 40 && !atHost.StartsWith("0:"), "a window from the player reaches the host intact, with the sender (" + (atHost ?? "nothing") + ")");
        }
        finally { sh.Stop(); sc.Stop(); }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Issue #2: the autonomy log's lighter sampling (src/Autosample.cs). No session, no ports.</summary>
static class AutosampleTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[autosample] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "AUTOSAMPLE PASSED" : "AUTOSAMPLE: " + failed + " FAILED");
        return failed;
    }

    /// <summary>One frame of a made-up game: a fixed order of calls, as the real hooks see them. Returns the true count per kind.</summary>
    static void Frame(AutonomySampler s, string area, Dictionary<string, long> truth, Dictionary<string, long> counted)
    {
        s.Frame(area, 1.0 / 60);
        // per frame, always in this order: 2 controller loops, 5 perception rules, 1 script list (8 calls: the worst case for "every 8th")
        string[] kinds = { "tick", "tick", "rule", "rule", "rule", "rule", "rule", "list" };
        foreach (string k in kinds)
        {
            long n; truth.TryGetValue(k, out n); truth[k] = n + 1;
            int w = s.Weight();
            if (w == 0) continue;
            counted.TryGetValue(k, out n); counted[k] = n + w;
        }
    }

    static void Rules()
    {
        var s = new AutonomySampler();
        Check(s.FullSeconds == 600 && s.Every == 8, "defaults: everything for the first 10 min in an area, then one call in 8");
        var truth = new Dictionary<string, long>(); var counted = new Dictionary<string, long>();
        for (int f = 0; f < 60 * 599; f++) Frame(s, "Oleg", truth, counted);
        Check(!s.Light && s.Seen == s.Counted && truth.All(kv => counted[kv.Key] == kv.Value), "the first 10 minutes in an area: every call is counted, as before (" + s.Counted + " of " + s.Seen + ")");

        // one more hour in the same area
        var truth2 = new Dictionary<string, long>(); var counted2 = new Dictionary<string, long>();
        for (int f = 0; f < 60 * 2; f++) Frame(s, "Oleg", truth, counted);   // crosses the 10 min
        long seen0 = s.Seen, counted0 = s.Counted;
        for (int f = 0; f < 60 * 3600; f++) Frame(s, "Oleg", truth2, counted2);
        double share = (s.Counted - counted0) / (double)(s.Seen - seen0);
        Check(s.Light && share > 0.115 && share < 0.135, "after that: about one call in 8 is looked at (" + (share * 100).ToString("0.0") + "%)");
        double worst = truth2.Max(kv => { long c; counted2.TryGetValue(kv.Key, out c); return Math.Abs(c - kv.Value) / (double)kv.Value; });
        Check(truth2.Count == 3 && worst < 0.03, "compared with the full count: every kind's estimate is within 3% over an hour, with calls in a fixed order each frame (worst " + (worst * 100).ToString("0.00") + "%: "
            + string.Join(", ", truth2.Select(kv => kv.Key + " " + counted2[kv.Key] + "/" + kv.Value).ToArray()) + ")");

        // a new area starts full again; going back to the first stays light
        var t3 = new Dictionary<string, long>(); var c3 = new Dictionary<string, long>();
        long seen1 = s.Seen, counted1 = s.Counted;
        for (int f = 0; f < 600; f++) Frame(s, "Thorn Ford", t3, c3);
        bool fullAgain = !s.Light && s.Seen - seen1 == s.Counted - counted1;
        s.Frame("Oleg", 0.016);
        bool backLight = s.Light && s.Spent("Oleg") > 600 && Math.Abs(s.Spent("Thorn Ford") - 10) < 0.1;
        s.Frame("Thorn Ford", 0.016);
        Check(fullAgain && backLight && !s.Light, "an area not seen yet is counted in full again; back in the first it stays light; time in an area adds up over visits (" + fullAgain + ", " + backLight + ")");
        string line = s.Describe();
        Check(line.Contains("first 10 min in an area") && line.Contains("one call in 8") && line.Contains("estimates") && line.Contains("Calls seen " + s.Seen), "the log's header names the rule and how much was looked at (" + line + ")");

        s.Reset();
        s.Frame("Oleg", 0.016);
        Check(!s.Light && s.Seen == 0 && s.Spent("Oleg") < 1, "a new session starts every area's full period again");

        var all = new AutonomySampler { FullSeconds = 0 };
        all.Frame("a", 5000);
        var every1 = new AutonomySampler { Every = 1 };
        every1.Frame("a", 5000);
        Check(!all.Light && all.Weight() == 1 && !every1.Light && every1.Weight() == 1 && all.Describe() == "Sampling: every call is counted.", "full period 0 or one-in-1: everything is always counted, and the header says so");
        var odd = new AutonomySampler { FullSeconds = 1, Every = 5 };
        odd.Frame("a", 2);
        long sum = 0; for (int i = 0; i < 100000; i++) sum += odd.Weight();
        Check(odd.Light && Math.Abs(sum - 100000) < 3000, "a rate that is not a power of two estimates as well (" + sum + " for 100000 calls)");
    }
}

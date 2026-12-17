using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Run D follow-up: the per-load settled heap probe (src/Heapprobe.cs), the switch and the soak report line.</summary>
static class HeapprobeTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[heapprobe] " + what); if (!ok) failed++; }
    const long MB = 1048576;

    public static int Run() {
        failed = 0;
        long heap = 600 * MB;
        var p = new HeapProbe { Settle = () => heap };
        Check(!p.Busy && p.Tick(100) == null && p.Loads == 0 && p.Describe() == "no load probed yet", "nothing happens before a load");
        Check(p.Begin() == null && p.Busy, "a load starts: before read, no line yet");
        p.Ended(50);
        Check(p.Tick(55) == null, "no second reading before the delay");
        heap = 606 * MB;
        string line = p.Tick(58.5);
        Check(line != null && line.StartsWith("heap after a collection, load 1: before 600 MB, after 606 MB (+6.0 MB)") && p.Loads == 1 && Math.Abs(p.TotalMb - 6) < 1e-9 && !p.Busy, "the second reading gives the load's step: " + line);
        Check(p.Tick(70) == null, "one line per load");
        // second load is followed by a third that starts before the second one's delay: its after-reading is taken then
        p.Begin(); heap = 612 * MB; p.Ended(100);
        heap = 610 * MB;
        string cut = p.Begin();
        Check(cut != null && cut.Contains("load 2: before 606 MB, after 610 MB (+4.0 MB)") && p.Loads == 2, "a load starting before the delay closes the last one with that reading: " + cut);
        p.Ended(200); heap = 610 * MB; line = p.Tick(209);
        Check(line != null && line.Contains("load 3: before 610 MB, after 610 MB (+0.0 MB)") && line.Contains("all 3 load(s): +10.0 MB, median +4.0 MB"), "totals and median: " + line);
        p.Begin(); p.Cancel();
        Check(!p.Busy && p.Loads == 3, "a cancelled probe counts nothing");
        var bad = new HeapProbe { Settle = () => { throw new InvalidOperationException(); } };
        bad.Begin(); bad.Ended(0);
        Check(bad.Tick(99) != null && bad.Loads == 0, "a failing reading is not a load");
        Check(new HeapProbe().Begin() == null, "the default reading (a real collection) works");
        Check(!FeatureSwitches.Find(FeatureSwitches.LoadProbe).On, "the switch is off by default");

        var lines = new List<string> { "SOAK-START id=soak-m pid=5 started=x plan=minutes=3" };
        for (int m = 0; m <= 3; m++) lines.Add("SOAK-MIN side=client m=" + m + " t=" + (m * 60) + ".0 statecheck.done=" + m + " heap.loads_probed=" + (m == 0 ? 0 : m * 2) + " heap.load_delta_mb=" + (m * 8));
        lines.Add("SOAK-END reason=time_is_up_(3_minutes)");
        List<string> rep = SoakReport.Build(lines);
        Check(rep.Any(l => l == "SOAK client load probe: 6 load(s) probed, the settled heap changed +24.0 MB over them (+4.00 MB per load)"), "the soak report names the probe: " + string.Join(" | ", rep.Where(l => l.Contains("probe")).ToArray()));
        return failed;
    }
}

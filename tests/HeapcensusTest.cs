using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>#1115: the per-load census names the counts that grow (src/Heapcensus.cs).</summary>
public static class HeapcensusTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[heapcensus] " + what); if (!ok) failed++; }

    public static int Run() {
        failed = 0;
        var c = new HeapCensus();
        string first = c.Step(new Dictionary<string, long> { { "eventbus.units", 300 }, { "unity.Texture2D", 900 }, { "static.X._a", 5 } }, 2);
        Check(first.StartsWith("first reading, 3 counts") && first.Contains("unity.Texture2D=900") && first.Contains("eventbus.units=300") && !first.Contains("static.X"), "the first reading lists the largest counts (" + first + ")");
        string l1 = c.Step(new Dictionary<string, long> { { "eventbus.units", 340 }, { "unity.Texture2D", 900 }, { "static.X._a", 4 }, { "bridge.y._new", 7 } }, 5);
        Check(l1.StartsWith("grew since the last load: eventbus.units +40 (340), bridge.y._new +7 (7) |") && !l1.Contains("Texture2D") && !l1.Contains("static.X"),
            "a load's line names what grew, largest first, a new table counted from 0, and leaves out what stayed or shrank (" + l1 + ")");
        string l2 = c.Step(new Dictionary<string, long> { { "eventbus.units", 380 }, { "unity.Texture2D", 901 } }, 5);
        Check(l2.Contains("since the first (2 load(s) ago): eventbus.units +80 (380), unity.Texture2D +1 (901)"), "and what grew since the first reading, so a steady step per load stands out (" + l2 + ")");
        Check(new HeapCensus().Step(null).StartsWith("first reading, 0 counts; largest: nothing") && HeapCensus.Grew(new Dictionary<string, long> { { "a", 2 } }, new Dictionary<string, long> { { "a", 2 } }, 3) == "nothing", "no counts, or none grown, say so");
        return failed;
    }
}

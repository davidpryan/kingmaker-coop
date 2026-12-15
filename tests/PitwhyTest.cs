using System;
using KingmakerCoop;

/// <summary>"pit-count"'s reason when no unit is in a pit (src/Pitwhy.cs; nightly 2026-12-15 pit). No network.</summary>
static class PitwhyTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[pitwhy] " + what); if (!ok) failed++; }

    public static int Run() {
        failed = 0;
        string none = Pitwhy.Line(false, "Default", true, 0, 0, "Kobold alive");
        Check(none.StartsWith("here: game running, mode Default, in combat; pit areas here 0 (0 unit(s) inside); spawned: Kobold alive; ") && none.Contains("the cast never ran"), "no pit, running: the cast never ran or the pit ended");
        Check(Pitwhy.Line(true, "Pause", true, 0, 0, null).Contains("game is paused") && Pitwhy.Line(true, "Pause", true, 0, 0, null).Contains("spawned: none"), "no pit, paused: the cast may be waiting");
        Check(Pitwhy.Line(false, "Default", false, 1, 0, "Kobold dead").Contains("nobody stands in it"), "a pit with nobody inside");
        Check(Pitwhy.Line(false, "Default", false, 1, 2, "Kobold alive").Contains("none is in a pit state"), "units inside, none in a pit state");
        Check(Pitwhy.Line(false, null, false, 0, 0, null).Contains("mode ?"), "no mode: '?'");
        Console.WriteLine(failed == 0 ? "PITWHY PASSED" : "PITWHY " + failed + " FAILED");
        return failed;
    }
}

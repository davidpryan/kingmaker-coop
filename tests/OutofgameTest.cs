using System;
using KingmakerCoop;

/// <summary>src/Outofgame.cs: the line a copy writes while it is out of the game (PC fixtures job 2026-12-16-fixtures-r15).</summary>
static class OutofgameTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[outofgame] " + what); if (!ok) failed++; }

    public static int Run() {
        try {
            Check(!Outofgame.Due(10f, -1f) && Outofgame.Due(30f, -1f), "the first line after 30 s out of the game");
            Check(!Outofgame.Due(45f, 15f) && Outofgame.Due(61f, 31f), "then one every 30 s");
            string l = Outofgame.Line(301.7f, true, true, true, true, "Default");
            Check(l.Contains("301 s") && l.Contains("loader is still busy") && l.Contains("mode Default"), "the loader busy is named (" + l + ")");
            Check(Outofgame.Line(40f, true, true, false, false, null).Contains("no area loaded") && Outofgame.Line(40f, true, true, false, false, null).Contains("mode ?"), "no area; no mode known");
            Check(Outofgame.Line(40f, true, false, false, false, "x").Contains("no Player yet") && Outofgame.Line(40f, false, false, false, false, "x").Contains("no Game instance"), "the first missing part is named");
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "OUTOFGAME PASSED" : "OUTOFGAME: " + failed + " FAILED");
        return failed;
    }
}

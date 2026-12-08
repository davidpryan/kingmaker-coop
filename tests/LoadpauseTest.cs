using System;
using KingmakerCoop;

/// <summary>C6 (docs/risks/n-player-edge-cases.md): who the host pauses for while a player loads, and for how long. Rule only;
/// the three- and four-player sessions are in NedgeTest ("C6 ..."). No ports.</summary>
static class LoadpauseTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[loadpause] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        Check(!Loadpause.CountsAsLoading(false, true, true), "in the game: not loading, whatever was sent");
        Check(Loadpause.CountsAsLoading(true, true, false), "out of the game with a save sent (a newcomer loading it): loading");
        Check(Loadpause.CountsAsLoading(true, false, true), "out of the game after being in it (an area change): loading");
        Check(!Loadpause.CountsAsLoading(true, false, false), "at the main menu, never in the game, no save sent: not loading");
        Check(Loadpause.MaxSeconds(240, 1200, 0) == 1200, "nobody else in the game: the scaled limit");
        Check(Loadpause.MaxSeconds(240, 1200, 1) == 1200, "one other joined player in the game (today's two-player case): the scaled limit");
        Check(Loadpause.MaxSeconds(240, 1200, 2) == 240, "two others in the game: the floor");
        Check(Loadpause.MaxSeconds(240, 1200, 3) == 240, "three others in the game: the floor");
        Console.WriteLine(failed == 0 ? "LOADPAUSE PASSED" : "LOADPAUSE: " + failed + " FAILED");
        return failed;
    }
}

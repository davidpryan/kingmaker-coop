using System;
using KingmakerCoop;

/// <summary>The test bot's "map-state" answer off the world map (src/Mapoff.cs; PC rerun round 3 2026-12-14 n-drop-map).</summary>
static class MapoffTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[mapoff] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        string a = Mapoff.Answer("ThornRiverCamp", "Default", false, true, false);
        Check(a.StartsWith("fail: not on the world map (") && a.Contains("in ThornRiverCamp") && a.Contains("mode Default") && a.Contains("in combat yes") && a.Contains("encounter no"),
            "off the map: still a fail (a retry waits on), now naming the area, the mode and the fight (the old answer said only 'not on the world map')");
        Check(Mapoff.Answer("RE_Forest", "Default", false, false, true).Contains("world-map encounter yes"), "a world-map encounter held by the game is named");
        Check(Mapoff.Answer(null, null, true, false, false).Contains("in (no area), mode ?, loading"), "no area, no mode, a load: said so");
        Check(Mapoff.Answer("SE_TutorialEncounter", "Default", false, false, false).Contains("the area of a world-map encounter") && !a.Contains("world-map encounter:"),
            "an encounter's area by name is said, with the cure (PC rerun round 4 n-drop-map: in SE_TutorialEncounter, encounter data already gone)");
        Console.WriteLine(failed == 0 ? "MAPOFF PASSED" : "MAPOFF " + failed + " FAILED");
        return failed;
    }
}

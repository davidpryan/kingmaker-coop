using System;
using KingmakerCoop;

/// <summary>The bot word "map-encounters off|restore" (src/Mapencounters.cs; PC rerun round 4 2026-12-14 n-drop-map).</summary>
static class MapencountersTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[mapencounters] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        bool? saved = null; string a;
        bool? v = Mapencounters.Apply(new[] { "map-encounters", "off" }, true, ref saved, out a);
        Check(v == false && saved == true && a.StartsWith("ok:"), "off: encounters off, the game's value (on) kept for restore");
        v = Mapencounters.Apply(new[] { "map-encounters", "off" }, false, ref saved, out a);
        Check(v == false && saved == true, "off twice: the first value found stays saved (a second off does not save 'off')");
        v = Mapencounters.Apply(new[] { "map-encounters", "restore" }, false, ref saved, out a);
        Check(v == true && saved == null && a.Contains("back on"), "restore: the saved value comes back and is forgotten");
        v = Mapencounters.Apply(new[] { "map-encounters", "restore" }, true, ref saved, out a);
        Check(v == null && a.StartsWith("ok: nothing to restore"), "restore with nothing saved: ok, nothing changes (safe as an always line after a skip)");
        v = Mapencounters.Apply(new[] { "map-encounters" }, true, ref saved, out a);
        Check(v == null && a == Mapencounters.Usage, "no word: the usage, nothing changes");
        v = Mapencounters.Apply(new[] { "map-encounters", "on" }, true, ref saved, out a);
        Check(v == null && a == Mapencounters.Usage, "'on' is not a word (restore puts back what the game had)");
        Check(Mapencounters.IsEncounterArea("SE_TutorialEncounter") && Mapencounters.IsEncounterArea("RE_Forest_01") && !Mapencounters.IsEncounterArea("ThornRiverCamp") && !Mapencounters.IsEncounterArea(null),
            "encounter areas by name: SE_ and RE_ (run q31f34fd21004: SE_TutorialEncounter)");
        Console.WriteLine(failed == 0 ? "MAPENCOUNTERS PASSED" : "MAPENCOUNTERS " + failed + " FAILED");
        return failed;
    }
}

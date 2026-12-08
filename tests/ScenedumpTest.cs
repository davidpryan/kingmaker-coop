using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>The filter words, default set and tour bookkeeping of the bot's scene reader (src/Scenedump.cs). No game, no network.</summary>
static class ScenedumpTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[scenedump] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Filters(); Defaults(); Tour(); Text(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "SCENEDUMP PASSED" : "SCENEDUMP: " + failed + " FAILED");
        return failed;
    }

    static List<string> C(params string[] s) { return new List<string>(s); }

    static void Filters()
    {
        string err;
        SceneFilter f = SceneFilter.Parse(new[] { "scene-dump", "out.jsonl", "type", "ScriptZone|UnitSpawner", "name", "Trigger", "max", "9" }, 2, false, out err);
        Check(f != null && err == null && f.Types.Count == 2 && f.Max == 9 && f.Depth == 12, "type, name and max are read; depth keeps its default");
        Check(f.Matches("Kingmaker.View.MapObjects.SriptZones", C("ScriptZone", "MapObjectView", "EntityViewBase"), "Root/Triggers/Zone_1"), "a class named in type and a path holding the name match");
        Check(!f.Matches("Kingmaker.View", C("ScriptZone", "MapObjectView"), "Root/Units/Zone_1"), "a path without the name part does not match");
        Check(!f.Matches("Kingmaker.View", C("StandardDoor", "InteractionComponent"), "Root/Triggers/Door"), "a class outside the types does not match");
        SceneFilter g = SceneFilter.Parse(new[] { "type", "MapObjectView" }, 0, false, out err);
        Check(g.Matches("Kingmaker.View", C("ScriptZone", "MapObjectView", "EntityViewBase"), "x"), "a base class equal to the type matches");
        Check(g.Matches("UnityEngine", C("Renderer"), "x") == false, "the type word replaces the default set, not adds to it");
        Check(SceneFilter.Parse(new[] { "area", "Capital" }, 0, false, out err) == null && err.Contains("unknown"), "area is a scene-tour word only");
        SceneFilter t = SceneFilter.Parse(new[] { "area", "Capital|Oleg", "skip", "Throne", "dungeons", "restart" }, 0, true, out err);
        Check(t != null && t.Dungeons && t.Restart && t.Areas.Count == 2 && t.Skips.Count == 1, "the tour words are read");
        Check(t.AreaWanted("CapitalSquare", false) && t.AreaWanted("OlegsTradingPost", true) && !t.AreaWanted("CapitalThroneRoom", false) && !t.AreaWanted("Tuskdale", false),
              "area keeps the named areas, skip drops one of them");
        SceneFilter d = SceneFilter.Parse(new string[0], 0, true, out err);
        Check(d.AreaWanted("Tuskdale", false) && !d.AreaWanted("Dungeon_Level12", true), "every area by default, the dungeon levels only with 'dungeons'");
        Check(SceneFilter.Parse(new[] { "max", "0" }, 0, false, out err) == null && SceneFilter.Parse(new[] { "depth", "41" }, 0, false, out err) == null, "max and depth are bounded");
        Check(SceneFilter.Parse(new[] { "name" }, 0, false, out err) == null && err.Contains("needs a value"), "a word without a value is refused");
        SceneFilter h = SceneFilter.Parse(new[] { "has", "Flag" }, 0, false, out err);
        Check(h.TextMatches("..unlockableflag..") && !h.TextMatches("nothing") && SceneFilter.Parse(new string[0], 0, false, out err).TextMatches("x"), "has looks in the line, case ignored");
    }

    static void Defaults()
    {
        Check(Scenedump.DefaultKeep("Kingmaker.View.MapObjects.SriptZones", C("ScriptZone", "MapObjectView", "EntityViewBase", "MonoBehaviour")), "a script zone is kept");
        Check(Scenedump.DefaultKeep("Kingmaker.View", C("PerceptionCheckComponent", "MonoBehaviour")), "a perception check is kept");
        Check(Scenedump.DefaultKeep("Kingmaker.Designers.TempMapCode.RiverFord", C("WaveSpawnLogic", "MonoBehaviour")), "a hand-written map script is kept");
        Check(Scenedump.DefaultKeep(null, C("BanditAmbush", "MonoBehaviour")) && !Scenedump.DefaultKeep(null, C("AkAmbient", "AkEvent", "MonoBehaviour")),
              "of the classes with no namespace, the map scripts are kept and the sound parts are not");
        Check(Scenedump.DefaultKeep(null, C("NobleFromRiverKingdomEvents", "MapObjectComponent", "MonoBehaviour")), "a map-object part with no namespace is kept by its base");
        Check(!Scenedump.DefaultKeep("Kingmaker.Visual.Particles", C("SnapToLocator", "MonoBehaviour")) && !Scenedump.DefaultKeep("Kingmaker.UI.Overtip", C("X", "MonoBehaviour")),
              "drawing and menu parts are left out");
        Check(!Scenedump.DefaultKeep("Kingmaker.View", C("UnitMovementAgent", "UnitMovementAgentBase", "MonoBehaviour")), "a unit's movement agent is left out");
        Check(!Scenedump.DefaultKeep("UnityEngine", C("Light", "Behaviour")) && !Scenedump.DefaultKeep("Pathfinding", C("Seeker", "MonoBehaviour")), "engine and library parts are left out");
        Check(Scenedump.DefaultKeep("Kingmaker.UIExtras", C("X", "MonoBehaviour")), "a namespace merely starting with a skipped one's letters is not skipped");
        string err;
        SceneFilter all = SceneFilter.Parse(new[] { "all" }, 0, false, out err);
        Check(all.All && all.Matches("UnityEngine", C("Light", "Behaviour"), "x"), "'all' keeps every component");
    }

    static void Tour()
    {
        int ok, failedN;
        string err;
        var done = Scenedump.TourDone(new[] { "# header", "aa\tCapitalSquare\tok\t12\tCapitalSquare_Mechanics", "bb\tTuskdale\tfail: no enter point\t0\t", "aa\tCapitalSquare\tok\t12\t", "", "broken" }, out ok, out failedN);
        Check(done.Count == 2 && ok == 1 && failedN == 1 && done.Contains("AA"), "the resume file counts each area once, ok and failed apart, guid case ignored");
        done = Scenedump.TourDone(new[] { "aa\tCapitalSquare\tok\t12\t", "bb\tTuskdale\tfail: no enter point\t0\t" }, out ok, out failedN);
        var hungLines = new[] { "aa\tCapitalSquare\tok\t12\t", "bb\tArea 52\tloading\t0\t", "cc\tOleg\tloading\t0\t", "cc\tOleg\tok\t5\t" };
        var hung = Scenedump.TourHung(hungLines);
        Check(hung.Count == 1 && hung[0].Key == "bb" && hung[0].Value == "Area 52", "a load left at 'loading' with no later line is hung; one that finished later is not");
        Scenedump.TourDone(hungLines, out ok, out failedN);
        Check(ok == 2 && failedN == 1, "the last line of an area wins: a finished load counts ok, a hung one failed");
        Check(Scenedump.IsTestArea("Area 52") && Scenedump.IsTestArea("CaveTestScene") && Scenedump.IsTestArea("CrapTempCityBuilderArea_ToRemove") && !Scenedump.IsTestArea("TempleOfTheElk") && !Scenedump.IsTestArea("BigOutdoorArea"),
              "developer test areas are known by name");
        SceneFilter tf = SceneFilter.Parse(new string[0], 0, true, out err);
        SceneFilter named = SceneFilter.Parse(new[] { "area", "Area 52" }, 0, true, out err);
        Check(!tf.AreaWanted("AreaAnimationTest", false) && named.AreaWanted("Area 52", false), "test areas are off the tour unless named");
        var guids = C("cc", "aa", "bb", "dd");
        var names = C("Oleg", "CapitalSquare", "Tuskdale", "Brineheart");
        Check(Scenedump.NextArea(guids, names, done) == 3, "the next area is the first by name that is not done");
        done.Add("dd"); done.Add("cc");
        Check(Scenedump.NextArea(guids, names, done) == -1, "none left: -1");
        Check(Scenedump.NextArea(C("b2", "b1"), C("Same", "Same"), new HashSet<string>()) == 1, "equal names: the lower guid first");
        string line = Scenedump.TourLine("aa", "Cap\tSq", "fail: x\ny", 3, C("S1", "S2"));
        Check(line == "aa\tCap Sq\tfail: x y\t3\tS1,S2", "a resume line keeps its five columns");
        Check(Scenedump.ResumeName("areas.jsonl") == "areas.tour.tsv" && Scenedump.ResumeName("noext") == "noext.tour.tsv", "the resume file sits beside the output");
    }

    static void Text()
    {
        Check(Scenedump.PathOf(C("Zone_1", "Triggers", "Root")) == "Root/Triggers/Zone_1", "a path runs from the root to the object");
        Check(Scenedump.Position(1.234f, -0.5f, 10f) == "[1.23,-0.5,10]" && Scenedump.Position(float.NaN, 0, 0) == "[null,0,0]", "positions use two decimals and the invariant culture");
    }
}

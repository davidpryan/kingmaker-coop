using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>#354 section B: the game-free rules of the bot's world-map and camping shortcuts (src/Botmap.cs). No ports.</summary>
static class BotmapTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[botmap] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Road(); RoadStops(); CampArea(); Stage(); Jobs(); RestTime(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "BOTMAP PASSED" : "BOTMAP: " + failed + " FAILED");
        return failed;
    }

    static KeyValuePair<int, int> E(int a, int b) { return new KeyValuePair<int, int>(a, b); }

    static void Road()
    {
        // 0 Oleg - 1 Thicket - 2 Hut;  0 - 3 Camp (may not be revealed);  2 - 4 Tree;  5 Lone (no edge)
        string[] names = { "Oleg", "Thicket", "Hut", "Camp", "Tree", "Lone" };
        var edges = new List<KeyValuePair<int, int>> { E(1, 0), E(1, 2), E(0, 3), E(4, 2) };
        var all = new List<bool> { true, true, true, true, true, true };
        List<int> used; string why;
        List<int> path = BotMap.RoadTo(6, edges, all, names, 0, null, out used, out why);
        Check(path != null && path.SequenceEqual(new[] { 1 }) && used.SequenceEqual(new[] { 0 }) && why == null, "no name: the first location one road away, with the road used (" + Show(path) + ")");
        path = BotMap.RoadTo(6, edges, all, names, 0, "tree", out used, out why);
        Check(path != null && path.SequenceEqual(new[] { 1, 2, 4 }) && used.SequenceEqual(new[] { 0, 1, 3 }), "a name: every location and road on the way, the target last, edges either way round (" + Show(path) + " / " + Show(used) + ")");
        path = BotMap.RoadTo(6, edges, all, names, 0, "Nope|Hut", out used, out why);
        Check(path != null && path.Last() == 2, "alternatives joined with | (" + Show(path) + ")");
        var noCamp = new List<bool> { true, true, true, false, true, true };
        path = BotMap.RoadTo(6, edges, noCamp, names, 0, "camp", out used, out why);
        Check(path == null && used == null && why.Contains("'camp'") && why.Contains("Oleg"), "a location that may not be revealed is not reached (" + why + ")");
        var noThicket = new List<bool> { true, false, true, true, true, true };
        path = BotMap.RoadTo(6, edges, noThicket, names, 0, "tree", out used, out why);
        Check(path == null, "nor is anything behind it: the road does not pass through it");
        path = BotMap.RoadTo(6, edges, all, names, 0, "lone", out used, out why);
        Check(path == null && why.StartsWith("no location named like 'lone'"), "a location with no road is not reached");
        path = BotMap.RoadTo(6, edges, all, names, 0, "any", out used, out why);
        Check(path != null && path.Count == 1, "'any' means the first location reached");
        path = BotMap.RoadTo(6, edges, all, names, 0, "far", out used, out why);
        Check(path != null && path.SequenceEqual(new[] { 1, 2, 4 }) && used.SequenceEqual(new[] { 0, 1, 3 }), "q886 ch2-map-travel: 'far' opens the road to the location the most roads away, so the journey lasts (" + Show(path) + ")");
        // a line of 6 roads: "far" stops at FarHops
        var line = new List<KeyValuePair<int, int>>(); var lineNames = new List<string>(); var lineAll = new List<bool>();
        for (int i = 0; i < 7; i++) { lineNames.Add("W" + i); lineAll.Add(true); if (i > 0) line.Add(E(i - 1, i)); }
        path = BotMap.RoadTo(7, line, lineAll, lineNames, 0, "far", out used, out why);
        Check(path != null && path.Count == BotMap.FarHops && path.Last() == BotMap.FarHops, "'far' goes at most " + BotMap.FarHops + " roads (" + Show(path) + ")");
        path = BotMap.RoadTo(6, edges, all, names, 5, "far", out used, out why);
        Check(path == null && why.StartsWith("no location can be reached from Lone"), "'far' from a place with no road: none, said in words");
        path = BotMap.RoadTo(6, edges, all, names, -1, null, out used, out why);
        Check(path == null && why == "the party is not at a location", "a party between places: no road");
        path = BotMap.RoadTo(6, edges, all, names, 0, "oleg", out used, out why);
        Check(path == null, "the party's own location is not a target");
        path = BotMap.RoadTo(1, new List<KeyValuePair<int, int>>(), new List<bool> { true }, new List<string> { null }, 0, null, out used, out why);
        Check(path == null && why.Contains("the party's location"), "a nameless start is said in words, not thrown on");
    }


    // Run 906b ch2-map-travel: the host's "far" journey (Capital - SouthernCrossroads - ToKamelandsSafariLodge2 -
    // Crossing19) ended at the first waypoint after a second, before the joined copy's click. A walk of the journey
    // through the game's stop rule (BotMap.StopsAt): where does the party stop, with the roads explored as given?
    static int Walk(int start, List<int> path, List<KeyValuePair<int, int>> edges, float[] e1, float[] e2, float[] need)
    {
        var stops = new List<int> { start }; stops.AddRange(path);
        for (int i = 1; i < stops.Count; i++)
        {
            int at = stops[i], next = i + 1 < stops.Count ? stops[i + 1] : -1;
            if (BotMap.StopsAt(at, next, edges, e1, e2, need)) return at;
            // what the game does on arrival when it does not stop: explores the stretch near this end (OpenOutgoingEdges)
        }
        return -1;
    }

    static void RoadStops()
    {
        // 0 Capital - 1 SouthernCrossroads (edge 0, stored 0->1); 1 - 2 Lodge (edge 1, stored 2->1: from 1 it is direction -1);
        // 2 - 3 Crossing19 (edge 2); 1 - 4 Side (edge 3, a side road at the first waypoint); 0 - 5 Other (edge 4)
        string[] names = { "Location_Capital", "Location_SouthernCrossroads_Waypoint", "Location_ToKamelandsSafariLodge2_Waypoint", "Location_Crossing19_Waypoint", "Side", "Other" };
        var edges = new List<KeyValuePair<int, int>> { E(0, 1), E(2, 1), E(2, 3), E(1, 4), E(0, 5) };
        var all = new List<bool> { true, true, true, true, true, true };
        List<int> used; string why;
        List<int> path = BotMap.RoadTo(6, edges, all, names, 0, "far", out used, out why);
        Check(path != null && path.SequenceEqual(new[] { 1, 2, 3 }), "906b: the far road goes through both waypoints (" + Show(path) + ")");
        var need = new[] { 0.3f, 0.3f, 0.3f, 0.3f, 0.3f };
        // as the bot did before: each used road explored whole, from its Location1 end only (UpdateExplored(1, 1))
        var e1 = new float[5]; var e2 = new float[5];
        foreach (int e in used) e1[e] = 1f;
        Check(Walk(0, path, edges, e1, e2, need) == 1, "906b, the bug as it was: the journey stops at the first waypoint (the road on and the side road are new there)");
        // with RoadExplore applied
        e1 = new float[5]; e2 = new float[5];
        List<BotMap.Explore> ex = BotMap.RoadExplore(0, path, used, edges);
        foreach (BotMap.Explore x in ex)
        {
            float v = x.Full ? 1f : need[x.Edge];
            if (x.Dir > 0) e1[x.Edge] = Math.Max(e1[x.Edge], v); else e2[x.Edge] = Math.Max(e2[x.Edge], v);
        }
        Check(Walk(0, path, edges, e1, e2, need) == 3, "906b: with RoadExplore the journey runs to the far end without a stop on the way");
        Check(ex.Count(x => x.Edge == 3 && x.Dir == 1 && !x.Full) == 1 && !ex.Any(x => x.Edge == 3 && x.Dir == -1), "the side road is explored only its first stretch, from the waypoint's end (" + ex.Count + " ends)");
        Check(ex.Count(x => x.Edge == 1 && x.Full) == 2 && ex.Count(x => x.Edge == 1) == 2, "a used road: both ends, whole, once each");
        Check(ex.Any(x => x.Edge == 4 && x.Dir == 1 && !x.Full), "the start's other road too (the game's check runs where a journey begins)");
        Check(!ex.Any(x => x.Edge == 2 && !x.Full), "nothing at the far end but the road used to get there");
        // the rule itself
        Check(BotMap.StopsAt(3, -1, edges, e1, e2, need), "the game stops at the end of a journey");
        // at the first waypoint (1): edge 0 and edge 1 are seen from their Location2 end (explored2), edge 3 from its Location1 end
        Check(BotMap.StopsAt(1, 2, edges, new float[] { 0, 0, 0, 0.3f, 0 }, new float[5], need), "two roads new at a waypoint (the way back and the way on): a stop");
        Check(!BotMap.StopsAt(1, 2, edges, new float[] { 0, 0, 0, 0.3f, 0 }, new float[] { 0.3f, 0, 0, 0, 0 }, need), "one new road only (the one on): no stop");
    }

    static void CampArea()
    {
        var areas = new List<BotMap.CampArea> {
            new BotMap.CampArea("Town", false, false, false, true),
            new BotMap.CampArea("Dungeon", true, true, true, true),
            new BotMap.CampArea("Zeta", true, false, false, true),
            new BotMap.CampArea("Alpha", true, false, false, false),
            new BotMap.CampArea("Wild", true, false, true, false),
        };
        string why;
        int i = BotMap.PickCampArea(areas, false, null, out why);
        Check(i == 2 && why == null, "a revealed location's area before a hidden one, even when its name sorts later (" + (i >= 0 ? areas[i].Name : why) + ")");
        i = BotMap.PickCampArea(areas, true, null, out why);
        Check(i == 4, "ambush: only an area whose data names camp encounters, and never a dungeon (" + (i >= 0 ? areas[i].Name : why) + ")");
        i = BotMap.PickCampArea(areas, false, "Zeta", out why);
        Check(i == 3, "not the area the party is in already");
        areas.Add(new BotMap.CampArea("Beta", true, false, false, true));
        i = BotMap.PickCampArea(areas, false, null, out why);
        Check(i == 5, "among revealed ones, by name, so every run takes the same (" + (i >= 0 ? areas[i].Name : why) + ")");
        i = BotMap.PickCampArea(new List<BotMap.CampArea> { areas[0], areas[1] }, true, null, out why);
        Check(i < 0 && why.Contains("camp encounters") && why.Contains("2 locations"), "none fits: said, with how many were looked at (" + why + ")");
        Check(BotMap.Fits(new BotMap.CampArea("x", true, false, false, false), false) && !BotMap.Fits(new BotMap.CampArea("x", true, false, false, false), true)
            && !BotMap.Fits(new BotMap.CampArea("x", false, false, true, true), false), "Fits: allowed and not a dungeon; ambush also needs encounters");
    }

    static void Stage()
    {
        Check(BotMap.Stage(true, false, false, false, false) == "here", "the area fits: done");
        Check(BotMap.Stage(true, false, false, true, true) == "wait", "a load under way: wait first, whatever else");
        Check(BotMap.Stage(false, false, false, false, false) == "to-map" && BotMap.Stage(false, false, false, true, false) == "combat", "in another area: to the world map, unless in combat");
        Check(BotMap.Stage(false, true, false, false, false) == "enter" && BotMap.Stage(false, true, true, false, false) == "stopped", "on the world map: enter a location, unless travelling");
        Check(BotMap.Stage(true, true, false, false, false) == "enter", "the world map itself never counts as the area");
    }

    static void Jobs()
    {
        string a = BotMap.JobLine("Linzi", "Bob", true, false, false, false, 2, 5);
        Check(a == "Linzi (Bob): hunts, guard watch 2, 5 spell slots", "a line names the jobs, the watch, the slots (" + a + ")");
        Check(BotMap.JobLine("Valerie", "", false, false, false, false, 0, -1) == "Valerie: no job", "no owner, no spellbook, no job");
        Check(BotMap.JobLine(null, null, true, true, true, true, 0, 0) == "?: hunts, cooks, builds, special, 0 spell slots", "every job, a null name");
        var one = new[] { BotMap.JobLine("A", null, true, false, false, false, 1, -1), BotMap.JobLine("B", null, false, true, false, false, 0, -1) };
        var other = new[] { one[1], one[0] };
        var changed = new[] { one[0], BotMap.JobLine("B", null, false, false, false, false, 2, -1) };
        Check(BotMap.JobPrint(one) == BotMap.JobPrint(other) && BotMap.JobPrint(one) != BotMap.JobPrint(changed) && BotMap.JobPrint(one).Length == 8,
            "the print ignores the order of the lines and changes with a job (" + BotMap.JobPrint(one) + ")");
        Check(BotMap.JobPrint(new string[0]) == BotMap.JobPrint(new string[] { null }), "an empty party and a null line give the same print");
    }

    static void RestTime()
    {
        string note;
        // q886 (2026-12-10): "camp-continue 8" with a minimum of 9 h made the game skip the night's roll.
        double h = BotMap.RestHours(8, 9.5, false, out note);
        Check(h == 9.5 && note.Contains("below the game's minimum 9.5 h") && note.Contains("asked for 9.5 h instead"), "8 h below a 9.5 h minimum is raised to it (" + note + ")");
        h = BotMap.RestHours(8, 9.5, true, out note);
        Check(h == 8 && note.Contains("skips the night's roll"), "'short' keeps 8 h and says the night is skipped (" + note + ")");
        h = BotMap.RestHours(12, 9, false, out note);
        Check(h == 12 && note.Contains("the night's roll and the rest follow"), "more than the minimum is kept (" + note + ")");
        h = BotMap.RestHours(9, 9, false, out note);
        Check(h == 9 && note.Contains("follow"), "exactly the minimum rolls (StartSleepPhase skips only below it)");
        h = BotMap.RestHours(0, 10, false, out note);
        Check(h == 10 && note.StartsWith("the game's minimum 10 h"), "no hours given: the minimum (" + note + ")");
        h = BotMap.RestHours(0, -1, true, out note);
        Check(h == 0, "a negative minimum counts as none");
    }

    static string Show(List<int> l) { return l == null ? "null" : string.Join(",", l.Select(x => x.ToString()).ToArray()); }
}

using System;
using KingmakerCoop;

/// <summary>src/Zonewalk.cs: the zone walk's set-up refusals (PC job 2026-12-16-hollow-rerun zone-edge, zone-fight).</summary>
static class ZonewalkTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[zonewalk] " + what); if (!ok) failed++; }

    public static int Run() {
        try {
            Check(Zonewalk.PickWhy(0) == null, "a zone nobody of the party stands in is fit");
            Check(Zonewalk.PickWhy(1) != null && Zonewalk.PickWhy(6).StartsWith("6 party member(s)"), "a zone a party member stands in is passed over, with the count");
            Check(Zonewalk.WalkWhy("Linzi", false, "z1") == null, "a member outside walks in");
            string w = Zonewalk.WalkWhy("Linzi", true, "z1");
            Check(w != null && w.StartsWith("fail: ") && w.Contains("Linzi") && w.Contains("z1"), "a member inside already: fail, naming member and zone (" + w + ")");
            Check(Zonewalk.BackWhy("Linzi", false, "z1") == null, "a start point outside: the walk back can leave");
            string b = Zonewalk.BackWhy("Linzi", true, "z1");
            Check(b != null && b.StartsWith("fail: ") && b.Contains("cannot leave"), "a start point inside the zone: fail at once, not after 30 s of zone-inside (" + b + ")");
            Check(Zonewalk.FromLine(12.345, false) == "; 12.3 m from where the walk began (that point is outside the zone)", "zone-inside's note after a walk: distance to the start, start outside");
            Check(Zonewalk.StateNote(true, "UnitMoveTo").Contains("paused") && Zonewalk.StateNote(true, "UnitMoveTo").EndsWith("doing UnitMoveTo"), "zone-inside's note: a paused game is named, with the member's command (PC job r15-rerun zone-edge)");
            Check(Zonewalk.StateNote(false, null) == "; doing nothing", "zone-inside's note: running, no command");
            Check(Zonewalk.FromLine(0, true).EndsWith("inside the zone)"), "zone-inside's note: start inside");
            // PC job 2026-12-16-r16-rerun: the armed once-only Gunderson_StartCutscene zone lay on the way to 'FOW (1)'
            Check(Zonewalk.IsStory(true, true, true) && Zonewalk.IsStory(true, true, false) && Zonewalk.IsStory(true, false, true), "an active zone that is once only or has a blueprint is a story zone");
            Check(!Zonewalk.IsStory(true, false, false), "an active blueprint-less, repeatable zone (as 'FOW (1)') is quiet");
            Check(!Zonewalk.IsStory(false, true, true), "a switched-off zone (zone-active ... off) is not counted");
            var pts = Zonewalk.PathPoints(-18.4, 1.06, -11.2, -9.96, 1.06, 1.6, 0.5);
            double[] last = pts[pts.Count - 1];
            Check(pts.Count >= 31 && pts[0][0] == -18.4 && Math.Abs(last[0] + 9.96) < 1e-9 && Math.Abs(last[2] - 1.6) < 1e-9, "the way is sampled every half metre, both ends included (" + pts.Count + " points)");
            bool gap = false;
            for (int i = 1; i < pts.Count; i++) { double dx = pts[i][0] - pts[i - 1][0], dz = pts[i][2] - pts[i - 1][2]; if (Math.Sqrt(dx * dx + dz * dz) > 0.5 + 1e-9) gap = true; }
            Check(!gap, "no two samples more than half a metre apart, so a box a metre wide cannot be stepped over");
            Check(Zonewalk.PathPoints(1, 0, 1, 1, 0, 1, 0.5).Count == 2, "a walk of no length still checks its end point");
            Check(Zonewalk.CrossWhy("Linzi", "z1", null, null) == null, "no story zone on the way: the walk starts");
            string c = Zonewalk.CrossWhy("Linzi", "fd2ff601", "Gunderson_StartCutscene (Dlc2_GundersonStartCutscene)", "12b796aa-f81e-40ac-8fa2-3423deb877e9");
            Check(c != null && c.StartsWith("fail: ") && c.Contains("Gunderson_StartCutscene") && c.Contains("H zone-active 12b796aa off") && c.Contains("C zone-active 12b796aa off"), "a story zone on the way: fail at once, naming it and the zone-active lines that switch it off on every copy (" + c + ")");
            Check(Zonewalk.CrossedNote(0) == "" && Zonewalk.CrossedNote(2).Contains("2 passed over"), "zone-pick's skip says how many zones were passed over for a story zone on the way");
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "ZONEWALK PASSED" : "ZONEWALK: " + failed + " FAILED");
        return failed;
    }
}

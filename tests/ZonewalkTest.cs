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
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "ZONEWALK PASSED" : "ZONEWALK: " + failed + " FAILED");
        return failed;
    }
}

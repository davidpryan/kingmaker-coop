using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>"{name}" of a pick follows the member when the party is reordered (src/Pickfollow.cs; PC rerun round 4 ch5-dream-party).</summary>
static class PickfollowTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[pickfollow] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        var before = new List<string> { "u-main", "u-valerie", "u-linzi", "u-harrim" };
        var after = new List<string> { "u-main", "u-valerie", "u-harrim", "u-linzi" };   // Linzi out and back in: last
        Check(Pickfollow.Index("2", "u-linzi", before) == "2", "unchanged party: the index the pick chose");
        Check(Pickfollow.Index("2", "u-linzi", after) == "3", "the member came back last: {cut} follows it to index 3 (run q31f34fd21004 asked about index 2, Harrim)");
        Check(Pickfollow.Index("2", "u-linzi", new List<string> { "u-main", "u-valerie", "u-harrim" }) == "2", "a member out of the party keeps the picked index (as before; {name.name} finds it in the reserve)");
        var cut = new List<string> { "u-main", "u-valerie", "u-harrim" };
        Check(Pickfollow.Index("2", "u-linzi", cut, "Linzi") == "Linzi", "a member out of the party stands for its name, never the old index (PC rerun 2026-12-15 qda69da901002: toggle 2 took the next member out instead of bringing the cut one back)");
        Check(Pickfollow.Index("2", "u-linzi", after, "Linzi") == "3", "back in the party: its index again");
        Check(Pickfollow.Index("2", "u-linzi", cut, "Old Beldame") == "2" && Pickfollow.Index("2", "u-linzi", cut, "") == "2", "a name with a space (it would split the words) or none: the picked index");
        Check(Pickfollow.Index("1", null, after) == "1" && Pickfollow.Index("1", "u-x", null) == "1", "no unit id or no party: the picked index");
        Check(Pickfollow.ToggleWay("Amiri", false, "in") == null && Pickfollow.ToggleWay("Amiri", true, "out") == null && Pickfollow.ToggleWay("Amiri", true, null) == null, "toggle in/out the way it goes, or no way given: ok");
        Check(Pickfollow.ToggleWay("Linzi", true, "in").StartsWith("fail: Linzi is already in the party") && Pickfollow.ToggleWay("Amiri", false, "out").StartsWith("fail: ")
            && Pickfollow.ToggleWay("Amiri", false, "sideways").StartsWith("fail: party-screen toggle"), "toggle the wrong way (the run's Linzi) or a wrong word: fail");
        Console.WriteLine(failed == 0 ? "PICKFOLLOW PASSED" : "PICKFOLLOW " + failed + " FAILED");
        return failed;
    }
}

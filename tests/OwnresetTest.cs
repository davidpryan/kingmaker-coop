using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>"assign all H" (src/Ownreset.cs; PC rerun round 4 2026-12-14 ch1-end-chapter-switch-4, ch1-oleg-defence-4).</summary>
static class OwnresetTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[ownreset] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        var owners = new List<KeyValuePair<string, int>> {
            new KeyValuePair<string, int>("u-main", 0), new KeyValuePair<string, int>("u-valerie", 2), new KeyValuePair<string, int>("u-amiri", 3),
            new KeyValuePair<string, int>("", 2), new KeyValuePair<string, int>("u-valerie", 2) };
        List<string> back = Ownreset.Back(owners, 0);
        Check(back.Count == 2 && back[0] == "u-valerie" && back[1] == "u-amiri", "every member a joined player controls, once each, in party order; the host's and empty ids are left");
        Check(Ownreset.Back(null, 0).Count == 0, "no party: nothing");
        Check(Ownreset.Answer(new List<string>(), 6).Contains("they were already") && Ownreset.Answer(new List<string> { "Valerie", "Amiri" }, 6).Contains("handed back: Valerie, Amiri"), "the answer says what was handed back");
        Console.WriteLine(failed == 0 ? "OWNRESET PASSED" : "OWNRESET " + failed + " FAILED");
        return failed;
    }
}

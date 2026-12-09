using System;
using KingmakerCoop;

/// <summary>Full suite 2026-12-09: a state-check difference of story.kingdom names the parts that differ first (src/Diffparts.cs). Game-free.</summary>
static class DiffpartsTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[diffparts] " + what); if (!ok) failed++; }

    public static int Run() {
        try {
            string a = "founded=True;turn=30;bp=1220;unrest=Worried;name#1f;resources=0;finished=44;events=2:aa;regions=3:rr;kecon=8#11;deep=ab;leaders=5:ll";
            string b = a.Replace("kecon=8#11", "kecon=8#22").Replace("deep=ab", "deep=cd");
            Check(Diffparts.Lead("story.kingdom", a, b) == "differs in kecon, deep; ", "the differing parts come first, in the host's order (" + Diffparts.Lead("story.kingdom", a, b) + ")");
            Check(Diffparts.Lead("story.kingdom", a, a) == "" && Diffparts.Lead("story.kingdom", a, null) == "" && Diffparts.Lead("story.kingdom", null, a) == "", "nothing when equal or missing");
            Check(Diffparts.Lead("story.quests", "a=1;b=2", "a=1;b=3") == "", "only compound keys get the lead");
            Check(Diffparts.Lead("story.kingdom", a, a + ";kextra=1") == "differs in kextra; ", "a part only this copy has is named");
            string line = "story.kingdom: " + Diffparts.Lead("story.kingdom", a, b) + "host=" + a + " here=" + b;
            Check(line.StartsWith("story.kingdom: ") && line.Substring(0, 60).Contains("kecon"), "the part names survive a summary cut at 60 characters");
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "DIFFPARTS PASSED" : "DIFFPARTS: " + failed + " FAILED");
        return failed;
    }
}

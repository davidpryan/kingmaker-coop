using System;
using KingmakerCoop;

/// <summary>src/Lootnone.cs: "loot-body &lt;m&gt; none" passes with no body to loot and fails with one (PC run 2026-12-16
/// hollow68 ch5-irovetti-revive: the expected "skip" skipped 29 steps).</summary>
static class LootnoneTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[lootnone] " + what); if (!ok) failed++; }

    public static int Run() {
        try {
            Check(Lootnone.Wanted(new[] { "loot-body", "1", "none" }) && !Lootnone.Wanted(new[] { "loot-body", "1" }) && !Lootnone.Wanted(new[] { "loot-chest", "1", "none" }) && !Lootnone.Wanted(null),
                "'none' is the last word of a loot-body step only");
            string ok = Lootnone.Answer("Vyleen", null, 0, 40), bad = Lootnone.Answer("Vyleen", "Irovetti", 3, 40);
            Check(ok.StartsWith("ok: no body", StringComparison.Ordinal) && !TestBot.IsSkip(ok), "no body with loot: ok, never a skip (" + ok + ")");
            Check(bad.StartsWith("fail: Irovetti lies dead with 3 stack(s)", StringComparison.Ordinal), "a body with loot where none is wanted fails, naming it (" + bad + ")");
            string[] lines = System.IO.File.ReadAllLines(System.IO.Path.Combine("tests", "scenarios", "ch5-irovetti-revive.txt"));
            Check(Array.Exists(lines, l => l == "C loot-body {mine} none") && !Array.Exists(lines, l => l == "C loot-body {mine}"), "ch5-irovetti-revive asks for none, not for a skip");
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "LOOTNONE PASSED" : "LOOTNONE: " + failed + " FAILED");
        return failed;
    }
}

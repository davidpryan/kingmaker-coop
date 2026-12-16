using System;
using KingmakerCoop;

/// <summary>The bot's summon-pool counting (src/Poolcount.cs; PC job 2026-12-16-rerun-round9 hour-of-rage-late). No game.</summary>
static class PoolcountTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[poolcount] " + what); if (!ok) failed++; }

    static Poolcount.Counts Of(params string[] states)
    {
        var c = new Poolcount.Counts();
        foreach (string s in states) Poolcount.Add(ref c, s == "in", s == "dead");
        return c;
    }

    public static int Run() {
        try {
            var c = Of("in", "hidden", "hidden", "dead");
            Check(c.Members == 4 && c.InGame == 1 && c.Hidden == 2 && c.Dead == 1, "members counted by state");
            Check(Poolcount.Detail(c) == " (living in game 1, hidden 2, dead 1)", "detail text: " + Poolcount.Detail(c));

            Check(Poolcount.Expect(new[] { "pool-state", "P" }, c) == null, "no expect: a print");
            Check(Poolcount.Expect(new[] { "pool-state", "P", "expect", "4" }, c) == "", "expect the count it holds: passes");
            string e = Poolcount.Expect(new[] { "pool-state", "P", "expect", "0" }, c);
            Check(e != null && e.StartsWith("wanted 0 member(s), the pool holds 4") && e.Contains("with-hidden") && e.Contains("DoNotRemoveDeadUnits"),
                "expect 0 with hidden and dead members: fails and says why (" + e + ")");
            Check(!Poolcount.Expect(new[] { "pool-state", "P", "expect", "0" }, Of("in")).Contains("with-hidden"), "no hidden member: no with-hidden hint");
            Check(Poolcount.Expect(new[] { "pool-state", "P", "expect", "0" }, Of()) == "", "an empty pool passes expect 0");
            Check(Poolcount.Expect(new[] { "pool-state", "P", "expect" }, c) == "pool-state <pool> expect <members>", "expect with no number: usage");
            Check(Poolcount.Expect(new[] { "pool-state", "P", "expect", "-1" }, c) == "pool-state <pool> expect <members>", "a negative number: usage");

            string[] w = { "kill-pool", "A|B", "with-hidden" };
            Check(Poolcount.StripWithHidden(ref w) && w.Length == 2 && w[1] == "A|B", "with-hidden is taken off the words");
            string[] w2 = { "kill-pool", "A|B" };
            Check(!Poolcount.StripWithHidden(ref w2) && w2.Length == 2, "no with-hidden: words unchanged");
            string[] w3 = { "kill-pool", "with-hidden" };
            Check(!Poolcount.StripWithHidden(ref w3) && w3.Length == 2, "with-hidden alone is a pool name part, not the option");

            Check(Poolcount.Kills(true, false, false) && !Poolcount.Kills(false, false, false), "without with-hidden: only living members in the game die (the old kill-pool)");
            Check(Poolcount.Kills(false, false, true), "with-hidden: a hidden living member dies too");
            Check(!Poolcount.Kills(true, true, true) && !Poolcount.Kills(false, true, true), "a dead member is never killed again");
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "POOLCOUNT PASSED" : "POOLCOUNT: " + failed + " FAILED");
        return failed;
    }
}

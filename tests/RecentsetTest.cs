using System;
using System.Linq;
using KingmakerCoop;

/// <summary>Recentset: the gone-bag tables keep only the newest ids (soak 2026-12-17: 280 kept for six hours).</summary>
static class RecentsetTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[recentset] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Basics(); Bound(); RemoveThenAdd(); Tables(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "RECENTSET PASSED" : "RECENTSET: " + failed + " FAILED");
        return failed;
    }

    static void Basics()
    {
        var s = new Recentset(3);
        s.Add("a"); s.Add("a"); s.Add(null);
        Check(s.Count == 1 && s.Contains("a") && !s.Contains(null) && !s.Contains("b"), "a repeat and null add nothing");
        Check(s.Remove("a") && !s.Contains("a") && s.Count == 0 && !s.Remove("a"), "remove takes it out once");
        s.Add("x"); s.Clear();
        Check(s.Count == 0 && !s.Contains("x"), "clear empties it");
    }

    static void Bound()
    {
        var s = new Recentset(3);
        foreach (string id in new[] { "1", "2", "3", "4", "5" }) s.Add(id);
        Check(s.Count == 3 && !s.Contains("1") && !s.Contains("2") && s.Contains("3") && s.Contains("5"), "past the capacity the oldest go first: " + string.Join(",", s.OrderBy(x => x).ToArray()));
        var big = new Recentset();
        for (int i = 0; i < 700; i++) big.Add("bag" + i);   // the soak's six hours of loot steps, twice over
        Check(big.Count == Recentset.DefaultCapacity && big.Contains("bag699") && !big.Contains("bag0"), "700 gone bags keep " + big.Count + " (the newest)");
    }

    static void RemoveThenAdd()
    {
        var s = new Recentset(4);
        for (int round = 0; round < 1000; round++) { s.Add("r" + round); s.Remove("r" + round); }
        Check(s.Count == 0, "added and removed a thousand times: empty");
        s.Add("k1"); s.Add("k2");
        Check(s.Count == 2 && s.Contains("k1") && s.Contains("k2"), "and still works after (the queue of removed ids was compacted)");
        for (int i = 0; i < 10; i++) s.Add("n" + i);
        Check(s.Count == 4 && s.Contains("n9") && !s.Contains("k1"), "the bound holds after removals");
    }

    static void Tables()
    {
        var owner = new Owner();
        for (int i = 0; i < 600; i++) owner.Gone.Add("t" + i);
        Check(ModTables.Entries(owner) == Recentset.DefaultCapacity, "the soak's table count sees it (Count): " + ModTables.Entries(owner));
    }

    sealed class Owner { public readonly Recentset Gone = new Recentset(); }
}

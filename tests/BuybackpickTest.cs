using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>The test bot's "buyback any" pick (src/Buybackpick.cs; PC rerun 2026-12-14 vendor-buyback).</summary>
static class BuybackpickTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[buybackpick] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        var guids = new List<string> { "torch", "axe", "shield" };
        Check(Buybackpick.Pick(guids, new List<bool> { false, true, false }, new HashSet<string> { "shield" }) == 1, "a good sold on this copy (SellTime) comes first");
        Check(Buybackpick.Pick(guids, new List<bool> { false, false, false }, new HashSet<string> { "shield" }) == 2, "joined copy: no SellTime here, the good the host's list added is the host's sale");
        Check(Buybackpick.Pick(guids, new List<bool> { false, false, false }, null) == -1 && Buybackpick.Pick(guids, new List<bool> { false, false, false }, new HashSet<string>()) == -1, "nothing sold and nothing added: none");
        Check(Buybackpick.Pick(guids, new List<bool> { false, false, false }, new HashSet<string> { "ring" }) == -1, "the added good is no longer in the stock: none");
        Check(Buybackpick.Pick(null, null, null) == -1, "an empty stock: none");
        Console.WriteLine(failed == 0 ? "BUYBACKPICK PASSED" : "BUYBACKPICK " + failed + " FAILED");
        return failed;
    }
}

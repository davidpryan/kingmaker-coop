using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>Dead (or any) summons in the game's character lists are not party members (src/Realparty.cs).</summary>
public static class RealpartyTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[realparty] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        try { Rules(); Lists(); }
        catch (Exception ex) { Check(false, "threw: " + ex); }
        Console.WriteLine(failed == 0 ? "REALPARTY PASSED" : "REALPARTY: " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        Check(KingmakerCoop.Realparty.IsSummonOnly(true, false), "a summon outside the party lists is only a summon");
        Check(!KingmakerCoop.Realparty.IsSummonOnly(false, false), "a unit without the summon part is kept (a companion at camp, a dead companion)");
        Check(!KingmakerCoop.Realparty.IsSummonOnly(true, true), "a unit with the part that is in the party list is kept (a pet, a scripted companion)");
        Check(!KingmakerCoop.Realparty.IsSummonOnly(false, true), "a plain party member is kept");
    }

    static void Lists()
    {
        var all = new List<string> { "main", "ally", "dead-ally", null, "wolf-summon", "dead-summon" };
        Func<string, bool> summon = s => s.EndsWith("summon");
        List<string> real = KingmakerCoop.Realparty.Without(all, summon);
        Check(real.SequenceEqual(new string[] { "main", "ally", "dead-ally", null }), "summons are dropped, order and null entries kept: " + string.Join(",", real.Select(s => s ?? "null").ToArray()));
        Check(KingmakerCoop.Realparty.Without<string>(null, summon).Count == 0, "no list is an empty list");
        // two copies that differ only by the host's dead summon agree after the filter (run F: level 11 against 10)
        var host = new List<string> { "main", "ally", "dead-summon" }; var joined = new List<string> { "main", "ally" };
        Check(KingmakerCoop.Realparty.Without(host, summon).SequenceEqual(KingmakerCoop.Realparty.Without(joined, summon)), "host with a dead summon and joined copy without it count the same members");
    }
}

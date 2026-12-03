using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>Thread "fizzle" (#324 item 3, switch "fizzlehost"): the game-free rule (src/Fizzle.cs).</summary>
public static class FizzleTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[fizzle] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        try { Wire(); Rules(); Waiting(); Switch(); }
        catch (Exception ex) { Check(false, "threw: " + ex); }
        Console.WriteLine(failed == 0 ? "FIZZLE PASSED" : "FIZZLE: " + failed + " FAILED");
        return failed;
    }

    static void Wire()
    {
        string u, s;
        Check(KingmakerCoop.Fizzle.Topic == "cast.fizzle", "the topic (written as a literal in the game part for the wiring check)");
        Check(KingmakerCoop.Fizzle.Decode(KingmakerCoop.Fizzle.Encode("u1", "g1"), out u, out s) && u == "u1" && s == "g1", "a message survives encode and decode");
        Check(!KingmakerCoop.Fizzle.Decode(new Dictionary<string, string> { { "u", "u1" } }, out u, out s) && !KingmakerCoop.Fizzle.Decode(null, out u, out s)
            && !KingmakerCoop.Fizzle.Decode(KingmakerCoop.Fizzle.Encode("", "g"), out u, out s), "a message without caster or spell is not read");
    }

    static void Rules()
    {
        Check(KingmakerCoop.Fizzle.SkipOwnCheck(true, true) && !KingmakerCoop.Fizzle.SkipOwnCheck(false, true) && !KingmakerCoop.Fizzle.SkipOwnCheck(true, false),
            "a joined copy skips its own checks only with the switch on (the host and a copy alone always roll)");
        Check(KingmakerCoop.Fizzle.HostSends(true, true, 2, false), "the host sends a failed check while somebody is joined");
        Check(!KingmakerCoop.Fizzle.HostSends(true, true, 2, true) && !KingmakerCoop.Fizzle.HostSends(true, true, 1, false)
            && !KingmakerCoop.Fizzle.HostSends(false, true, 2, false) && !KingmakerCoop.Fizzle.HostSends(true, false, 2, false), "not a passed check, not alone, not switched off, not a joined copy");
    }

    static void Waiting()
    {
        var f = new KingmakerCoop.Fizzle();
        f.Received++; f.NoteApplied();
        Check(f.Applied == 1 && f.Waiting == 0, "a message that finds the running cast is used at once");
        f.Keep("u1", "g1", 10);
        Check(f.Waiting == 1 && f.WaitingUnits(10.5).Contains("u1"), "one that finds no cast waits");
        Check(!f.Take("u1", "other", 10.6) && !f.Take("u2", "g1", 10.6) && f.Waiting == 1, "another spell or another caster does not take it");
        Check(f.Take("u1", "g1", 11) && f.Applied == 2 && f.Waiting == 0, "the caster's cast of that spell, starting within the time, takes it");
        Check(!f.Take("u1", "g1", 11.1), "used once");
        f.Keep("u1", "g1", 20);
        Check(!f.Take("u1", "g1", 20 + KingmakerCoop.Fizzle.KeepSeconds + 0.1) && f.Late == 1 && f.Waiting == 0, "after " + KingmakerCoop.Fizzle.KeepSeconds + " s it is late: the spell went off here");
        for (int i = 0; i < KingmakerCoop.Fizzle.Cap + 4; i++) f.Keep("c" + i, "g", 30);
        Check(f.Waiting == KingmakerCoop.Fizzle.Cap && f.Late == 5 && f.Take("c" + (KingmakerCoop.Fizzle.Cap + 3), "g", 30), "the list stays bounded: the oldest go late, the newest stay");
        f.Keep("z", "g", 50);
        Check(!f.Take("z", "g", 49) && f.Waiting == 0, "a clock that went back drops it (a load)");
        Check(f.Summary(3, 4).StartsWith("sent 3, received 1, applied "), "the summary (" + f.Summary(3, 4) + ")");
    }

    static void Switch()
    {
        var info = KingmakerCoop.FeatureSwitches.Find(KingmakerCoop.FeatureSwitches.FizzleHost);
        Check(info != null && info.OptIn && !KingmakerCoop.FeatureSwitches.On(KingmakerCoop.FeatureSwitches.FizzleHost) && info.Side == "both"
            && KingmakerCoop.FeatureSwitches.BothCopies.Contains(KingmakerCoop.FeatureSwitches.FizzleHost), "switch 'fizzlehost': opt-in, off by default, both copies, must match");
        Check(KingmakerCoop.HookOwners.Patches.ContainsKey("FizzleCheckPrefix") && KingmakerCoop.HookOwners.Patches["FizzleCheckPrefix"] == KingmakerCoop.FeatureSwitches.FizzleHost
            && KingmakerCoop.HookOwners.Patches["FizzleDifficultPrefix"] == KingmakerCoop.FeatureSwitches.FizzleHost, "its two prefixes belong to it");
    }
}

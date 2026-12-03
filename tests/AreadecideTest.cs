using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Issue #368 step 2 (switch "areahost"): area spell resistance on the host-decisions channel. No ports, no game.</summary>
static class AreadecideTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[areadecide] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Subjects(); Table(); Channel(); Switch(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "AREADECIDE PASSED" : "AREADECIDE: " + failed + " FAILED");
        return failed;
    }

    static void Subjects()
    {
        string a = Areadecide.AreaKey("134cb6d492269aa4f8662700ef57449f", "h-12", 10.4, -3.6);
        Check(a == "134cb6d492269aa4f8662700ef57449f@h-12@10,-4", "area key: blueprint, caster host id, position in whole metres (" + a + ")");
        Check(Areadecide.AreaKey("g", "h", 10.45, 2.2) == Areadecide.AreaKey("g", "h", 9.6, 1.8), "positions a few decimetres apart give the same key");
        Check(Areadecide.AreaKey("g", null, 0, 0) == "g@none@0,0" && Areadecide.AreaKey(null, "", 0, 0) == "?@none@0,0", "missing parts do not throw");
        Check(Areadecide.Subject(a, "u-7") == a + "|u-7", "subject: area key and unit host id");
        Check(Areadecide.Subject(new string('x', 190), "unit-id-long") == null, "a subject too long for the channel is null (the copy rolls its own)");
        Check(Areadecide.Parse(Areadecide.Value(true)) == true && Areadecide.Parse(Areadecide.Value(false)) == false && Areadecide.Parse("x") == null && Areadecide.Parse(null) == null, "values 1/0 and back");
    }

    static void Table()
    {
        var t = new AreaSrTable();
        bool v;
        Check(!t.TryGet("a", "u", out v), "nothing settled at first");
        t.Set("a", "u", false);
        Check(t.TryGet("a", "u", out v) && !v && !t.TryGet("a", "w", out v) && !t.TryGet("b", "u", out v), "settled per area and unit");
        t.ExpectOwn("a", "w", "s", 3);
        string s; long occ;
        Check(t.TakeOwn("a", "w", out s, out occ) && s == "s" && occ == 3 && !t.TakeOwn("a", "w", out s, out occ), "an own roll is told once");
        for (int i = 0; i < AreaSrTable.Cap + 5; i++) t.Set("a", "u" + i, true);
        Check(t.Count <= AreaSrTable.Cap, "the table stays under its cap");
    }

    static void Channel()
    {
        // the host decides once per pair; the joined copy asks once per pair and gets the host's value
        var host = new DecisionHost();
        var store = new DecisionStore();
        string subj = Areadecide.Subject(Areadecide.AreaKey("g", "h1", 5, 5), "u1");
        host.Decide(Areadecide.Domain, subj, Areadecide.Value(false), 0);
        foreach (Dictionary<string, string> m in host.Flush(0, Decisions.DefaultFrameBytes)) { long e; List<DecisionItem> items; if (Decisions.Decode(m, out e, out items)) store.Arrive(e, items); }
        DecisionAnswer a = store.Ask(Areadecide.Domain, subj, true, Areadecide.WaitSeconds, 0.1);
        Check(a.Verdict == DecisionVerdict.Use && Areadecide.Parse(a.Value) == false, "the joined copy uses the host's 'resisted'");
        string other = Areadecide.Subject(Areadecide.AreaKey("g", "h1", 5, 5), "u2");
        DecisionAnswer b = store.Ask(Areadecide.Domain, other, true, Areadecide.WaitSeconds, 1.0);
        Check(b.Verdict == DecisionVerdict.Hold, "no result yet for another unit: held (it stays outside this tick)");
        // The site asks every tick while it holds (since #486 a hold whose site stopped asking for longer than the wait starts afresh).
        DecisionAnswer c = b;
        for (double at = 1.0 + 0.25; c.Verdict == DecisionVerdict.Hold && at <= 1.0 + Areadecide.WaitSeconds + 0.5; at += 0.25)
            c = store.Ask(Areadecide.Domain, other, true, Areadecide.WaitSeconds, at);
        Check(c.Verdict == DecisionVerdict.RollOwn, "after the wait it rolls its own");
        store.Own(Areadecide.Domain, other, c.Occ, Areadecide.Value(true));
        host.Decide(Areadecide.Domain, other, Areadecide.Value(false), 3);
        foreach (Dictionary<string, string> m in host.Flush(3, Decisions.DefaultFrameBytes)) { long e; List<DecisionItem> items; if (Decisions.Decode(m, out e, out items)) store.Arrive(e, items); }
        Check(store.Counters(Areadecide.Domain).LateDiffers == 1, "the late host result is compared and counted, never used");
    }

    static void Switch()
    {
        FeatureInfo info = FeatureSwitches.Find(FeatureSwitches.AreaHost);
        Check(info != null && info.OptIn && !FeatureSwitches.On(FeatureSwitches.AreaHost), "areahost is opt-in and off by default");
        Check(Array.IndexOf(FeatureSwitches.BothCopies, FeatureSwitches.AreaHost) >= 0, "areahost must be the same on both copies (#394)");
        Check(Areadecide.Domain.Length <= Decisions.MaxDomain, "the domain name fits the channel");
    }
}

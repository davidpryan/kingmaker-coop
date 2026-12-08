using System;
using KingmakerCoop;

/// <summary>Thread "srhost": single-target spell resistance on the host-decisions channel. No game.</summary>
static class SpellresTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[spellres] " + what); if (!ok) failed++; }

    // Second review pass (2026-12-08): the joined copy asks at every check before it knows whether there is a roll, so
    // the host decides every check (NoRoll when there is none) and the joined copy counts nothing more. Two checks with no
    // roll, then one with: the joined copy must pair the third with the host's third.
    static void Counts() {
        var h = new DecisionHost(); var s = new DecisionStore();
        string subj = Spellres.Subject("h1", "u2", "abc");
        h.Decide(Spellres.Domain, subj, Spellres.NoRoll, 0);
        h.Decide(Spellres.Domain, subj, Spellres.NoRoll, 0);
        h.Decide(Spellres.Domain, subj, Areadecide.Value(true), 0);
        long e; System.Collections.Generic.List<DecisionItem> got;
        foreach (var m in h.Flush(0, int.MaxValue)) { Decisions.Decode(m, out e, out got); s.Arrive(e, got); }
        var a = s.Ask(Spellres.Domain, subj, false, 0, 1);
        var b = s.Ask(Spellres.Domain, subj, false, 0, 1);
        var c = s.Ask(Spellres.Domain, subj, false, 0, 1);
        Check(a.Verdict == DecisionVerdict.Use && Spellres.IsNoRoll(a.Value) && Spellres.IsNoRoll(b.Value), "checks with no roll pair with the host's NoRoll");
        Check(c.Verdict == DecisionVerdict.Use && c.Occ == 2 && Areadecide.Parse(c.Value) == true, "the first real roll pairs with the host's (counts stay together)");
        Check(Areadecide.Parse(Spellres.NoRoll) == null, "NoRoll is never read as a result");
    }

    public static int Run() {
        try {
            Check(Spellres.Subject("h1", "u2", "abc") == "h1>u2>abc", "subject: caster, target, ability");
            Check(Spellres.Subject(null, null, null) == "none>?>none", "missing parts do not throw");
            Check(Spellres.Subject(new string('x', 200), "u", "a") == null, "an over-long subject is null (the copy keeps its own roll)");
            Check(Spellres.Reconcile(true, true) == Spellres.Fix.ForceOvercome, "host overcame, this copy resisted: force overcome");
            Check(Spellres.Reconcile(false, false) == Spellres.Fix.ForceResisted, "host resisted, this copy did not: force resisted");
            Check(Spellres.Reconcile(true, false) == Spellres.Fix.None && Spellres.Reconcile(false, true) == Spellres.Fix.None, "equal results need no fix");
            Counts();
            var info = FeatureSwitches.Find(FeatureSwitches.SrHost);
            Check(info != null && FeatureSwitches.On(FeatureSwitches.SrHost), "srhost exists and is on by default");
            Check(Array.IndexOf(FeatureSwitches.BothCopies, FeatureSwitches.SrHost) >= 0, "srhost must be the same on both copies");
        } catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "SPELLRES PASSED" : "SPELLRES: " + failed + " FAILED");
        return failed;
    }
}

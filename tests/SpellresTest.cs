using System;
using KingmakerCoop;

/// <summary>Thread "srhost": single-target spell resistance on the host-decisions channel. No game.</summary>
static class SpellresTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[spellres] " + what); if (!ok) failed++; }

    public static int Run() {
        try {
            Check(Spellres.Subject("h1", "u2", "abc") == "h1>u2>abc", "subject: caster, target, ability");
            Check(Spellres.Subject(null, null, null) == "none>?>none", "missing parts do not throw");
            Check(Spellres.Subject(new string('x', 200), "u", "a") == null, "an over-long subject is null (the copy keeps its own roll)");
            Check(Spellres.Reconcile(true, true) == Spellres.Fix.ForceOvercome, "host overcame, this copy resisted: force overcome");
            Check(Spellres.Reconcile(false, false) == Spellres.Fix.ForceResisted, "host resisted, this copy did not: force resisted");
            Check(Spellres.Reconcile(true, false) == Spellres.Fix.None && Spellres.Reconcile(false, true) == Spellres.Fix.None, "equal results need no fix");
            var info = FeatureSwitches.Find(FeatureSwitches.SrHost);
            Check(info != null && FeatureSwitches.On(FeatureSwitches.SrHost), "srhost exists and is on by default");
            Check(Array.IndexOf(FeatureSwitches.BothCopies, FeatureSwitches.SrHost) >= 0, "srhost must be the same on both copies");
        } catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "SPELLRES PASSED" : "SPELLRES: " + failed + " FAILED");
        return failed;
    }
}

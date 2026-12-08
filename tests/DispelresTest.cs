using System;
using KingmakerCoop;

/// <summary>Thread "dispelhost": dispel magic checks on the host-decisions channel. No game.</summary>
static class DispelresTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[dispelres] " + what); if (!ok) failed++; }

    public static int Run() {
        try {
            Check(Dispelres.Subject("h1", "u2", "bp") == "h1>u2>bp", "subject: caster, target, what");
            Check(Dispelres.Subject(null, "", null) == "none>none>?", "missing parts do not throw");
            Check(Dispelres.Subject(new string('x', 200), "u", "b") == null, "an over-long subject is null");
            Check(Dispelres.Parse(Dispelres.Value(true)) == true && Dispelres.Parse(Dispelres.Value(false)) == false && Dispelres.Parse("x") == null && Dispelres.Parse(null) == null, "values 1/0 and back");
            Check(Dispelres.AllowRemoval(true) && !Dispelres.AllowRemoval(false) && !Dispelres.AllowRemoval(null), "a joined copy removes only on the host's success");
            Check(FeatureSwitches.Find(FeatureSwitches.DispelHost) != null && FeatureSwitches.On(FeatureSwitches.DispelHost), "dispelhost exists and is on by default");
            Check(Array.IndexOf(FeatureSwitches.BothCopies, FeatureSwitches.DispelHost) >= 0, "dispelhost must be the same on both copies");
        } catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "DISPELRES PASSED" : "DISPELRES: " + failed + " FAILED");
        return failed;
    }
}

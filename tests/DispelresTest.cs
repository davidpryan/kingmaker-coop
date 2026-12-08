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
            // The joined copy reports the host's result whenever it came, in both directions; its own only without an answer.
            Check(Dispelres.Reported(true, false), "host success, own fail: the rule reports success (the game removes it and runs OnSuccess)");
            Check(!Dispelres.Reported(false, true), "host fail, own success: the rule reports failure (nothing removed, OnFail runs as on the host)");
            Check(Dispelres.Reported(true, true) && !Dispelres.Reported(false, false), "same result: unchanged");
            Check(Dispelres.Reported(null, true) && !Dispelres.Reported(null, false), "no answer: its own result, as before");
            // A copy that tries buffs in the host's order stops where the host stopped (m_StopAfterFirstRemoved).
            bool?[] host = { false, true, false }; bool[] own = { true, false, true };
            int stopHost = -1, stopHere = -1;
            for (int i = 0; i < host.Length; i++) if (host[i] == true) { stopHost = i; break; }
            for (int i = 0; i < host.Length; i++) if (Dispelres.Reported(host[i], own[i])) { stopHere = i; break; }
            Check(stopHost == 1 && stopHere == 1, "stop after the first removed: the copy stops at the host's buff, not at its own first success");
            Check(Dispelres.RemoveHere(true, true), "host success and the buff still there after the rule: the bridge removes it");
            Check(!Dispelres.RemoveHere(true, false), "host success, already removed by the game: nothing more");
            Check(!Dispelres.RemoveHere(false, true) && !Dispelres.RemoveHere(null, true), "host failure or no answer: never removed here");
            Check(Dispelres.Compare(true, false) == Dispelres.Follow.HostRemoved && Dispelres.Compare(false, true) == Dispelres.Follow.HostKept
                && Dispelres.Compare(true, true) == Dispelres.Follow.Same && Dispelres.Compare(null, true) == Dispelres.Follow.NoAnswer, "compare");
            Check(HookOwners.HookOwner(Dispelres.SuccessPrefix, null) == FeatureSwitches.DispelHost, "the success prefix belongs to dispelhost");
            Check(FeatureSwitches.Find(FeatureSwitches.DispelHost) != null && FeatureSwitches.On(FeatureSwitches.DispelHost), "dispelhost exists and is on by default");
            Check(Array.IndexOf(FeatureSwitches.BothCopies, FeatureSwitches.DispelHost) >= 0, "dispelhost must be the same on both copies");
        } catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "DISPELRES PASSED" : "DISPELRES: " + failed + " FAILED");
        return failed;
    }
}

using System;
using KingmakerCoop;

/// <summary>Thread "dialogcue": random conversation cues on the host-decisions channel. No game.</summary>
static class DialogcueTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[dialogcue] " + what); if (!ok) failed++; }

    public static int Run() {
        try {
            Check(Dialogcue.Subject("abc", 3) == "abcx3" && Dialogcue.Subject(null, 0) == "nonex0", "subject: first cue guid and count; missing parts do not throw");
            Check(Dialogcue.Subject(new string('x', 200), 2) == null, "an over-long subject is null");
            Check(Dialogcue.IndexOf(new[] { "a", "b", "c" }, "b") == 1 && Dialogcue.IndexOf(new[] { "a" }, "z") == -1 && Dialogcue.IndexOf(null, "a") == -1 && Dialogcue.IndexOf(new[] { "a" }, null) == -1, "the host's cue is found among the cues that can show, else -1 (own pick)");
            Check(FeatureSwitches.Find(FeatureSwitches.DialogCue) != null && FeatureSwitches.On(FeatureSwitches.DialogCue), "dialogcue exists and is on by default");
            Check(Array.IndexOf(FeatureSwitches.BothCopies, FeatureSwitches.DialogCue) >= 0, "dialogcue must be the same on both copies");
        } catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "DIALOGCUE PASSED" : "DIALOGCUE: " + failed + " FAILED");
        return failed;
    }
}

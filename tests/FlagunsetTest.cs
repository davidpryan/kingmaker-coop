using System;
using KingmakerCoop;

/// <summary>get-flag's answer and "expect-same =" on a flag that is not set (src/Flagunset.cs; PC fixture job 2026-12-15
/// twins-taldor-leave: both copies "not set" after the area's LockFlag, and expect-same failed on '(no '=')').</summary>
static class FlagunsetTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[flagunset] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        string set = Flagunset.Answer("KaessyQ1_CompanionsLeave", true, 1);
        string unset = Flagunset.Answer("KaessyQ1_CompanionsLeave", false, 0);
        Check(set == "ok: story flag KaessyQ1_CompanionsLeave = 1 here", "a set flag: the old answer, word for word");
        Check(unset == "ok: story flag KaessyQ1_CompanionsLeave not set here", "a flag not set: the old answer, word for word");
        Check(TestBot.WordsAfter(set, "=", 1) == "1", "expect-same = reads the value of a set flag as before");
        Check(TestBot.WordsAfter(unset, "=", 1) == null && Flagunset.ReadUnset(unset, "=") == Flagunset.UnsetValue, "a flag not set reads as '(not set)' for expect-same =");
        Check(Flagunset.ReadUnset(set, "=") == null, "a set flag is never read as not set");
        Check(Flagunset.ReadUnset(unset, "flags") == null, "only the word '=' (expect-same flags is another print's word)");
        Check(Flagunset.ReadUnset("ok: no conversation; cue none (mode Default", "=") == null, "another word's answer is not taken for get-flag's");
        Check(Flagunset.ReadUnset(null, "=") == null, "no answer: nothing");
        string got;
        Check(!TestBot.AtLeast(unset, "=", 0, out got), "expect-min = 0 still fails on a flag that is not set (hour-of-rage-late asserts LebedaSceneShown with it)");
        Check(TestBot.AtLeast(set, "=", 0, out got), "and passes on a set one");
        // the bot itself: H and C both "not set" pass expect-same =; set against not set fails
        Check(SameRead(unset, unset), "two copies with the flag not set agree");
        Check(!SameRead(set, unset), "set on the host, not set on a joined copy: they differ");
        Check(SameRead(set, Flagunset.Answer("KaessyQ1_CompanionsLeave", true, 1)), "the same value on both: agree");
        Console.WriteLine(failed == 0 ? "FLAGUNSET PASSED" : "FLAGUNSET " + failed + " FAILED");
        return failed;
    }

    /// <summary>What TestBot's expect-same does for one joined copy and the word '='.</summary>
    static bool SameRead(string host, string joined)
    {
        string a = TestBot.WordsAfter(host, "=", 1) ?? Flagunset.ReadUnset(host, "=");
        string b = TestBot.WordsAfter(joined, "=", 1) ?? Flagunset.ReadUnset(joined, "=");
        return a != null && a == b;
    }
}

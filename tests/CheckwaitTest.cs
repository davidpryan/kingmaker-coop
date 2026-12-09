using System;
using KingmakerCoop;

/// <summary>Full suite 2026-12-09: an expect-instep that times out with no state check says what held the checks (src/Checkwait.cs). Game-free.</summary>
static class CheckwaitTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[checkwait] " + what); if (!ok) failed++; }

    public static int Run() {
        try {
            Check(Checkwait.Why(false, true, true, true, true) == "", "the host has nothing to wait for");
            Check(Checkwait.Why(true, false, false, false, false) == "", "a joined copy with nothing held says nothing");
            Check(Checkwait.Why(true, true, true, false, false).Contains("conversation"), "a held check in a conversation names it");
            Check(Checkwait.Why(true, true, false, true, false).Contains("save"), "a held check during a save names the save");
            Check(Checkwait.Why(true, false, false, false, true).Contains("another area"), "another area names it, held or not");
            Check(Checkwait.Note(Checkwait.NoCheck, "x") == " (x)" && Checkwait.Note("State check: 1 of 9 values differ", "x") == "" && Checkwait.Note(Checkwait.NoCheck, "") == "", "the note goes only on a missing check with a reason");
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "CHECKWAIT PASSED" : "CHECKWAIT: " + failed + " FAILED");
        return failed;
    }
}

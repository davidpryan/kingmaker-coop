using System;
using KingmakerCoop;

/// <summary>Why the bot finds no party member by name (src/Memberwhy.cs; PC rerun 2026-12-15 ch5-dream-party, Amiri on C2).</summary>
static class MemberwhyTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[memberwhy] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        Check(Memberwhy.Why("Linzi", false, false, false, false) == "", "in no list here: nothing added (the fixture lacks the member; triage's fixture-missing-member stays right)");
        string a = Memberwhy.Why("Amiri", true, false, false, false);
        Check(a.Contains(Memberwhy.OutOfPlay) && a.Contains("IsInGame false") && a.Contains("not a fixture fault"), "in the party list, out of the game: says so (run q94663c491007 C2): " + a);
        Check(Memberwhy.Why("Amiri", true, false, true, true).Contains("detached") && !Memberwhy.Why("Amiri", true, false, true, true).Contains("IsInGame"), "detached only");
        Check(Memberwhy.Why("Amiri", true, false, false, true).Contains("IsInGame false) and detached"), "both");
        Check(Memberwhy.Why("Amiri", false, true, false, false).Contains("reserve"), "in the reserve: says so");
        Check(TestBot.DeadEnd("fail: no party member 'Amiri'" + a) != null && !TestBot.DeadEnd("fail: no party member 'Amiri'" + a).Contains("not in the save"),
            "the bot still skips the rest, but does not call it a member missing from the save");
        Check(TestBot.DeadEnd("fail: no party member 'Linzi'").Contains("not in the save"), "a member in no list: the old reason");
        Console.WriteLine(failed == 0 ? "MEMBERWHY PASSED" : "MEMBERWHY " + failed + " FAILED");
        return failed;
    }
}

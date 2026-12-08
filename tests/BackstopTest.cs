using System;
using KingmakerCoop;

/// <summary>Lesson 1 (docs/sync-lessons.md, src/Backstop.cs): state sent on change gets a level-triggered resend.</summary>
static class BackstopTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[backstop] " + what); if (!ok) failed++; }

    public static int Run() {
        try {
            var b = new Backstop(30);
            Check(!b.Started && b.Due(5, 0) && b.Started, "the first look is due (a new session sends everything once)");
            Check(!b.Due(6, 0) && !b.Due(34.9, 0), "then not again before the period");
            Check(b.Due(35, 0), "due again after the period");
            Check(b.Due(36, 1), "due at once when a player came in (arrivals moved on)");
            Check(!b.Due(37, 1), "the same arrivals count is not a reason twice");
            Check(b.Due(10, 1), "a clock that went back (a load) is due, not stuck until the old time comes again");
            b.Reset();
            Check(!b.Started && b.Due(11, 1), "after a reset the next look is due");
            Check(b.Fired == 5, "Fired counts the sends (" + b.Fired + ")");
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "BACKSTOP PASSED" : "BACKSTOP: " + failed + " FAILED");
        return failed;
    }
}

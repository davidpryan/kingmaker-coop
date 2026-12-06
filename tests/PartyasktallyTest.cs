using System;
using KingmakerCoop;

/// <summary>The party-ask counters the test bot reads (src/Partyasktally.cs). No game.</summary>
static class PartyasktallyTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[partyasktally] " + what); if (!ok) failed++; }
    static bool Ok(string s) { return s.StartsWith("ok:", StringComparison.Ordinal); }

    public static int Run() {
        try {
            var t = new Partyasktally();
            Check(!Ok(t.Report(new string[0], 0)), "a report before the mark fails");
            t.Note("host-took", null);   // before the mark: not counted
            t.Mark(0);
            Check(Ok(t.Report(new string[0], 0)), "no expectation: ok");
            Check(!Ok(t.Report(new[] { "host-took" }, 0)), "a count from before the mark is not counted");
            t.Note("host-took", null); t.Note("done-sent", null);
            Check(Ok(t.Report(new[] { "host-took", "done-sent=1", "host-refused=0", "answer-taken>=0" }, 0)), "counts since the mark");
            Check(!Ok(t.Report(new[] { "done-sent=2" }, 0)), "exactly N fails on another count");
            Check(!Ok(t.Report(new[] { "host-took>=2" }, 0)), "at least N fails below it");
            Check(!Ok(t.Report(new[] { "nonsense" }, 0)), "an unknown name fails");
            Check(!Ok(t.Report(new[] { "host-took=x" }, 0)), "a bad number fails");
            t.Note("host-refused", "the host is not in a game (loading or in the menu); try again");
            Check(Ok(t.Report(new[] { "host-refused", "why:not_in_a_game" }, 0)), "the reason matches (underscores are spaces, case ignored)");
            Check(!Ok(t.Report(new[] { "why:screen_open" }, 0)), "another reason fails");
            Check(t.Report(new[] { "answer-refused" }, 0).Contains("answer-refused 0, wanted at least 1"), "the failure names the count");
            t.Mark(0);
            Check(!Ok(t.Report(new[] { "host-refused" }, 0)) && Ok(t.Report(new[] { "host-refused=0" }, 0)), "a new mark starts again");
            t.Mark(2);
            Check(Ok(t.Report(new[] { "save-asks=0" }, 2)), "no whole save asked for since the mark");
            Check(!Ok(t.Report(new[] { "save-asks=0" }, 3)) && Ok(t.Report(new[] { "save-asks" }, 3)), "a whole save asked for after the mark is counted");
            bool threw = false; try { t.Note("bogus", null); } catch (ArgumentException) { threw = true; }
            bool threw2 = false; try { t.Note("save-asks", null); } catch (ArgumentException) { threw2 = true; }
            Check(threw && threw2, "an unknown event, or save-asks, is refused");
        } catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "PARTYASKTALLY PASSED" : "PARTYASKTALLY: " + failed + " FAILED");
        return failed;
    }
}

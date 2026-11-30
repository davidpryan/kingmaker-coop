using System;
using KingmakerCoop;

/// <summary>Issue #190: the host's book of client pick-ups. A refusal a scenario asked for is no fault; a reset never fails. No ports.</summary>
static class LootbookTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[lootbook] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "LOOTBOOK PASSED" : "LOOTBOOK: " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        var b = new LootTakeBook();
        b.Note(2, 2, 0);
        Check(b.Faults == 0 && b.Answer("x " + b.Line(), true, false).StartsWith("ok: x takes 1 (2 of 2 item(s) found, 0 short)"), "a full take is no fault (" + b.Line() + ")");

        // what the game run showed: the scenario's own phantom take, refused by the host
        b.Note(1, 0, 1);
        Check(b.Short == 1 && b.Refused == 1 && b.Faults == 1 && b.Answer(b.Line(), true, false).StartsWith("fail: "), "a refused take nobody asked for fails loot-stats on the host (" + b.Line() + ")");
        Check(b.Answer(b.Line(), false, false).StartsWith("ok: "), "a client never fails for it");
        Check(b.AcceptRefusals() == 1 && b.Faults == 0 && b.Answer(b.Line(), true, false).StartsWith("ok: ") && b.Line().Contains("1 short: 1 refused by the host's container rule, 1 of them asked for by a scenario, 0 not asked for"),
            "once the scenario's expect-refused step has passed, the refusal is asked for and loot-stats passes (" + b.Line() + ")");
        Check(b.AcceptRefusals() == 0, "accepting twice adds nothing");

        // a short take that was not a refusal (the host found fewer in any container) is never accepted
        b.Note(3, 2, 0);
        Check(b.Short == 2 && b.Refused == 1 && b.Faults == 1 && b.AcceptRefusals() == 0 && b.Answer(b.Line(), true, false).StartsWith("fail: a client's pick-up found fewer items"), "a take that found fewer items without a refusal stays a fault (" + b.Line() + ")");
        // partly refused, partly just missing: not explained by the refusal alone
        b.Note(3, 1, 1);
        Check(b.Refused == 1 && b.Faults == 2, "a take only partly explained by a refusal is a fault");
        // a later refusal is not covered by the earlier acceptance
        b.Note(1, 0, 1);
        Check(b.Refused == 2 && b.AskedFor == 1 && b.Faults == 3, "a refusal after the scenario's check is not asked for yet");

        string reset = b.Answer("y " + b.Line(), true, true);
        Check(reset.StartsWith("ok: counters reset; before the reset 3 pick-up(s)") && reset.Contains("4 short") && b.Takes == 0 && b.Short == 0 && b.Refused == 0 && b.AskedFor == 0 && b.ItemsAsked == 0 && b.ItemsFound == 0,
            "reset never fails for what was counted before it, says what it was, and starts a new book (" + reset + ")");
        Check(b.Answer(b.Line(), true, false) == "ok: takes 0 (0 of 0 item(s) found, 0 short)" && b.Answer(b.Line(), true, true).StartsWith("ok: counters reset; before: takes 0"), "after the reset the book is clean");

        // the run of #190 in order: lootwin's phantom take, then the next scenario's first step
        var run = new LootTakeBook();
        run.Note(1, 1, 0); run.Note(1, 0, 1);
        Check(run.Answer(run.Line(), true, true).StartsWith("ok: ") && run.Answer(run.Line(), true, false).StartsWith("ok: "), "#190: the next scenario's 'loot-stats reset' passes and its own loot-stats starts from zero");
    }
}

using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>
/// A joined copy's queue of state hash rounds that begin while it still hashes an earlier one (src/Shbegins.cs). Run 906b
/// (q906b009 "reports", 2026-12-09): the host's "statehash-now" began rounds 1, 2 and 3 within 0.4 s; the joined copy was
/// still on round 1 when round 2 began and dropped it, so "statehash-expect-same" waited 90 s for "player" that never came.
/// No ports.
/// </summary>
static class ShbeginsTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[shbegins] " + what); if (!ok) failed++; }

    static Dictionary<string, string> B(int round, string section) {
        return new Dictionary<string, string> { { "round", round.ToString() }, { "section", section } };
    }

    public static int Run() {
        var q = new Shbegins();
        // run 906b: round 1 (player) is running here when round 2 (party) and round 3 (area) begin
        Check(q.Offer(B(1, "player"), false), "nothing running: the first round starts at once");
        Check(!q.Offer(B(2, "party"), true), "a round that begins while one runs here is not started over it");
        Check(!q.Offer(B(3, "area"), true), "a third one waits too");
        Check(q.Count == 2 && q.Dropped == 0, "both wait; none dropped (before: round 1 was dropped, so 'player' never had a result)");
        var next = q.Next();
        Check(next != null && next["section"] == "party", "round 1 done: round 2 starts next, in order");
        next = q.Next();
        Check(next != null && next["section"] == "area", "then round 3");
        Check(q.Next() == null && q.Count == 0, "then nothing is waiting");

        // a copy that is always slower must not pile rounds up for ever: at most Max wait, the oldest goes first
        var slow = new Shbegins();
        slow.Offer(B(1, "player"), false);
        for (int r = 2; r < 2 + Shbegins.Max + 3; r++) slow.Offer(B(r, "party"), true);
        Check(slow.Count == Shbegins.Max, "never more than " + Shbegins.Max + " waiting");
        Check(slow.Dropped == 3, "the 3 oldest that did not fit were dropped (and counted)");
        var first = slow.Next();
        Check(first != null && first["round"] == "5", "the oldest kept is the first after the dropped ones");

        // the host stops a round (something started moving): a waiting one of that round is taken out
        var c = new Shbegins();
        c.Offer(B(1, "player"), false);
        c.Offer(B(2, "party"), true);
        c.Offer(B(3, "area"), true);
        Check(c.Cancel(2) && c.Count == 1, "a cancelled round that waits is taken out");
        Check(!c.Cancel(9), "a round that is not waiting: nothing taken");
        c.Clear();
        Check(c.Count == 0, "Clear empties it (session reset, switch off)");
        return failed;
    }
}

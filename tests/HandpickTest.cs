using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Finding D10 (switch "dlgspeaker"): one "Hand it to" button per player, not just the next one. No ports.</summary>
static class HandpickTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[handpick] " + what); if (!ok) failed++; }
    static string S(List<int> l) { return string.Join(",", l.Select(i => i.ToString()).ToArray()); }

    public static int Run() {
        try { Run4(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "HANDPICK PASSED" : "HANDPICK: " + failed + " FAILED");
        return failed;
    }

    static void Run4()
    {
        const int H = 1;
        var four = new List<int> { H, 2, 3, 4 };
        // The old window offered only NextPlayer(2) = 3; P2 must be offered P4 directly.
        Check(S(Handpick.Targets(four, 2, 2, H)) == "1,3,4", "P2 speaks (joined): offered the host, P3 and P4, in session order; not P2 itself");
        Check(Handpick.Targets(four, 2, 2, H).Contains(4), "P2 can hand straight to P4 (D10: not only to the next player P3)");
        Check(S(Handpick.Targets(four, 2, H, H)) == "1,3,4", "the host, P2 speaking: take it back, P3 or P4");
        Check(S(Handpick.Targets(four, H, H, H)) == "2,3,4", "the host speaking: every other player, not itself");
        Check(Handpick.Targets(four, 2, 3, H).Count == 0, "P3, neither speaker nor host: no buttons");
        Check(Handpick.Targets(four, -1, H, H).Count == 0, "no conversation open: no buttons");
        Check(S(Handpick.Targets(four, H, H, H, p => p != 3)) == "2,4", "the host leaves out a player who could not take it now (P3 away)");
        Check(S(Handpick.Targets(four, 2, H, H, p => false)) == "1", "nobody else present: only the host's own take-back stays (the host is always present)");
        Check(S(Handpick.Targets(new List<int> { H, 2, 2, 3 }, H, H, H)) == "2,3", "a player listed twice is offered once");
        Check(Handpick.Targets(new List<int> { H }, H, H, H).Count == 0, "alone: no buttons");
        Check(Handpick.Targets(null, H, H, H).Count == 0, "no list: no buttons, no crash");
        Check(Handpick.Label(H, H, "Host") == "Take it back" && Handpick.Label(4, H, "Dana") == "Hand it to Dana", "labels: the host's own button takes it back, others name the player");
    }
}

using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>
/// Part "triggerhold" (src/Triggerhold.cs): when a joined copy runs an area script held for the host's RandomAction picks.
/// Second review pass (2026-12-08): M8 (a slow host, several names), the InGame item (a load is not a reason to drop) and L1
/// (the host gone during a hold).
/// </summary>
static class TriggerholdTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[triggerhold] " + what); if (!ok) failed++; }

    static Triggerhold.Held Make(double since, params string[] names) {
        var h = new Triggerhold.Held { Since = since, Area = "RE_Trader" };
        foreach (string n in names) h.Names.Add(n);
        return h;
    }

    public static int Run() {
        try { SlowHost(); AllNames(); HostHere(); Gone(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "TRIGGERHOLD PASSED" : "TRIGGERHOLD: " + failed + " FAILED");
        return failed;
    }

    // The host loads 6 s slower than this copy: the old 3 s hold ran the script with this copy's own picks.
    static void SlowHost() {
        var h = Make(0, "A#pick");
        var none = new List<string>();
        Check(Triggerhold.Check(h, 3, none, "RE_Trader", true, "") == Triggerhold.Release.Wait, "3 s after this copy's load, the host still loading: keep waiting");
        Check(Triggerhold.Check(h, 5.9, none, "RE_Trader", true, "") == Triggerhold.Release.Wait, "still waiting just before the host's picks");
        Check(Triggerhold.Check(h, 6, new List<string> { "A#pick" }, "RE_Trader", true, "") == Triggerhold.Release.AllPicked, "the host's pick at 6 s releases it");
        var late = Make(0, "A#pick");
        Check(Triggerhold.Check(late, Triggerhold.CapSeconds - 0.1, none, "RE_Trader", true, "") == Triggerhold.Release.Wait
            && Triggerhold.Check(late, Triggerhold.CapSeconds, none, "RE_Trader", true, "") == Triggerhold.Release.Late, "the wait is capped (" + Triggerhold.CapSeconds + " s)");
        Check(Triggerhold.CapSeconds >= 10 && Triggerhold.CapSeconds <= 20, "the cap is about 15 s");
    }

    // A trader area has several RandomActions: one name ready is not enough.
    static void AllNames() {
        var h = Make(0, "A#pick", "B#pick", "C#pick", "D#pick");
        Check(Triggerhold.Check(h, 1, new List<string> { "A#pick" }, "RE_Trader", true, "") == Triggerhold.Release.Wait, "one of four names ready: keep waiting");
        Check(Triggerhold.Check(h, 2, new List<string> { "A#pick", "B#pick", "C#pick", "D#pick", "X#pick" }, "RE_Trader", true, "") == Triggerhold.Release.AllPicked, "all four ready: run");
    }

    // A name in a branch the host did not take never comes: once the host is in this area, its picks are all sent.
    static void HostHere() {
        var h = Make(0, "A#pick", "B#pick");
        var a = new List<string> { "A#pick" };
        Check(Triggerhold.Check(h, 4, a, "RE_Trader", true, "RE_Trader") == Triggerhold.Release.Wait, "the host just seen in this area: a moment for its picks to arrive");
        Check(Triggerhold.Check(h, 4 + Triggerhold.HostGraceSeconds, a, "RE_Trader", true, "RE_Trader") == Triggerhold.Release.HostHere, "the host in this area for the grace: run with what came");
        var other = Make(0, "A#pick");
        Check(Triggerhold.Check(other, 5, null, "RE_Trader", true, "Capital") == Triggerhold.Release.Wait, "the host still in its old area: no release");
    }

    // The area changed (dropped) versus the host gone (run here, review L1).
    static void Gone() {
        var h = Make(0, "A#pick");
        Check(Triggerhold.Check(h, 1, null, "RE_Trader", false, null) == Triggerhold.Release.HostGone, "the host gone while held, same area: run here with own picks");
        Check(Triggerhold.Check(Make(0, "A#pick"), 1, null, "Capital", false, null) == Triggerhold.Release.Drop, "another area: dropped");
        Check(Triggerhold.Check(Make(0, "A#pick"), 1, null, null, true, "") == Triggerhold.Release.Drop, "no area loaded: dropped");
    }
}

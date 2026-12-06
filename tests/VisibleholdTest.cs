using System;
using KingmakerCoop;

/// <summary>Switch "visiblehold": the book that holds a joined copy's own death or buff until the host's correction decides (src/Visiblehold.cs). Game-free; no ports.</summary>
static class VisibleholdTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[visiblehold] " + what); if (!ok) failed++; }

    public static int Run() {
        Confirm(); Revert(); Grace(); Timeout(); Refuse(); Keys(); ClearIt();
        Console.WriteLine(failed == 0 ? "VISIBLEHOLD PASSED" : "VISIBLEHOLD: " + failed + " FAILED");
        return failed;
    }

    static void Confirm() {
        var h = new VisibleHold();
        string k = VisibleHold.KillKey("u1");
        Check(h.Hold(k, "u1", 10.0) && h.IsHeld(k) && h.Count == 1, "a kill is held and counted");
        Check(!h.Hold(k, "u1", 10.1) && h.Held == 1, "the same key is not held twice");
        Check(h.Host(k, true, 10.1) == VisibleHold.Verdict.Confirmed && !h.IsHeld(k) && h.Confirmed == 1 && h.Released == 1, "the host has it too: confirmed at once, even inside the grace time");
        Check(h.Host(k, true, 10.2) == VisibleHold.Verdict.None, "a correction for something not held says nothing");
        Check(h.Host(null, true, 10.2) == VisibleHold.Verdict.None, "a null key says nothing");
    }

    static void Revert() {
        var h = new VisibleHold();
        string k = VisibleHold.BuffKey("u2", "abc");
        h.Hold(k, "u2", 5.0);
        Check(h.Host(k, false, 5.0 + VisibleHold.GraceSeconds + 0.01) == VisibleHold.Verdict.Reverted && h.Reverted == 1 && h.Count == 0, "the host does not have it, in a correction taken in after the grace time: reverted");
    }

    static void Grace() {
        var h = new VisibleHold();
        string k = VisibleHold.KillKey("u3");
        h.Hold(k, "u3", 5.0);
        Check(h.Host(k, false, 5.0 + VisibleHold.GraceSeconds - 0.01) == VisibleHold.Verdict.None && h.IsHeld(k) && h.Reverted == 0, "a 'no' inside the grace time may predate the host's decision: still held, not reverted");
        Check(h.Host(k, false, 5.0 + VisibleHold.GraceSeconds + 0.01) == VisibleHold.Verdict.Reverted, "a 'no' just past the grace time reverts");
    }

    static void Timeout() {
        var h = new VisibleHold();
        h.Hold("a|kill", "a", 0.0); h.Hold("b|kill", "b", 1.0);
        Check(h.Expire(VisibleHold.MaxSeconds - 0.01).Count == 0 && h.Count == 2, "nothing expires before the longest hold");
        var gone = h.Expire(VisibleHold.MaxSeconds);
        Check(gone.Count == 1 && gone[0] == "a|kill" && h.TimedOut == 1 && h.Released == 1 && h.IsHeld("b|kill"), "the older hold is let through at the longest hold; the younger stays");
        Check(h.Expire(VisibleHold.MaxSeconds + 1.0).Count == 1 && h.Count == 0 && h.TimedOut == 2, "the younger one expires later");
    }

    static void Refuse() {
        var h = new VisibleHold();
        for (int i = 0; i < VisibleHold.Cap; i++) h.Hold("k" + i, "u", 0.0);
        Check(h.Count == VisibleHold.Cap && h.Refused == 0, "the book holds up to its cap");
        Check(!h.Hold("one more", "u", 0.0) && h.Refused == 1 && h.Count == VisibleHold.Cap, "past the cap the effect is shown at once and counted as refused");
    }

    static void Keys() {
        var h = new VisibleHold();
        h.Hold(VisibleHold.KillKey("x"), "x", 0.0); h.Hold(VisibleHold.BuffKey("x", "g"), "x", 0.0); h.Hold(VisibleHold.KillKey("y"), "y", 0.0);
        Check(h.KeysOf("x").Count == 2 && h.KeysOf("y").Count == 1 && h.KeysOf("z").Count == 0, "KeysOf lists the held keys of one unit");
        Check(VisibleHold.KillKey("x") == "x|kill" && VisibleHold.BuffKey("x", "g") == "x|+g", "key shapes are as documented");
        Check(h.Report().IndexOf("holding 3", StringComparison.Ordinal) > 0, "the report names how many are held");
    }

    static void ClearIt() {
        var h = new VisibleHold();
        h.Hold("a|kill", "a", 0.0);
        h.Clear();
        Check(h.Count == 0 && h.Released == 0 && h.TimedOut == 0, "a load clears the book without letting anything through or counting it");
    }
}

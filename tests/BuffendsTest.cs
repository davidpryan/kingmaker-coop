using System;
using KingmakerCoop;

/// <summary>Issue #324 item 1 (switch "buffends"): a buff both copies have ends when the host's does. No ports, no game.</summary>
static class BuffendsTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[buffends] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Differs(); Row(); Quiet(); Switch(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "BUFFENDS PASSED" : "BUFFENDS: " + failed + " FAILED");
        return failed;
    }

    static void Differs()
    {
        Check(!Buffends.Differs(30, 33, false) && !Buffends.Differs(30, 36, false), "up to one round apart is left alone (snapshot lag, clocks)");
        Check(Buffends.Differs(30, 36.5, false) && Buffends.Differs(42, 12, false), "more than a round apart either way differs");
        Check(!Buffends.Differs(-1, 30, false), "host permanent: left to MatchBuffs");
        Check(!Buffends.Differs(30, -1, true) && !Buffends.Differs(30, 5, true), "permanent here: left alone");
        Check(!Buffends.Differs(double.NaN, 5, false) && !Buffends.Differs(30, double.PositiveInfinity, false), "not a number: left alone");
        Check(Buffends.SecondsToSet(0.2) == 1.0 && Buffends.SecondsToSet(24) == 24, "at least one second is handed to the game");
    }

    static void Row()
    {
        var b = new Buffends();
        Check(!b.ShouldSet("u|g", 30, 12, false, 100), "the first sighting only notes it");
        Check(b.ShouldSet("u|g", 29.75, 11.75, false, 100.25), "the second, in a row, sets it");
        Check(b.Sets == 1, "counted");
        var c = new Buffends();
        c.ShouldSet("u|g", 30, 12, false, 100);
        Check(!c.ShouldSet("u|g", 27, 9, false, 103), "a second sighting too late starts over");
        Check(c.ShouldSet("u|g", 26.75, 8.75, false, 103.25), "and then sets");
        var d = new Buffends();
        d.ShouldSet("u|g", 30, 12, false, 100);
        Check(!d.ShouldSet("u|g", 30, 29, false, 100.25), "in step in between: forgotten");
        Check(!d.ShouldSet("u|g", 30, 12, false, 100.5), "so the next difference is a first sighting again");
        Check(!d.ShouldSet(null, 30, 12, false, 101), "no key: nothing");
        Check(!new Buffends().ShouldSet("a", 30, 12, false, 100) && !b.ShouldSet("other", 30, 12, false, 100.5), "keys are apart");
    }

    static void Quiet()
    {
        var b = new Buffends();
        b.ShouldSet("u|g", 30, 12, false, 100); b.ShouldSet("u|g", 30, 12, false, 100.25);
        Check(!b.ShouldSet("u|g", 30, 12, false, 100.5) && !b.ShouldSet("u|g", 30, 12, false, 100.75), "just set: left alone for a while (the game did not take it)");
        b.ShouldSet("u|g", 30, 12, false, 107);
        Check(b.ShouldSet("u|g", 30, 12, false, 107.25), "after the quiet time it is tried again");
        Check(b.Sets == 2, "two sets counted");
        b.Reset();
        Check(!b.ShouldSet("u|g", 30, 12, false, 108), "Reset forgets sightings");
        for (int i = 0; i < 300; i++) b.ShouldSet("k" + i, 30, 12, false, 100);
        b.Trim(200);
        Check(!b.ShouldSet("k1", 30, 12, false, 200.1), "Trim drops old sightings");
    }

    static void Switch()
    {
        FeatureInfo info = FeatureSwitches.Find(FeatureSwitches.BuffEnds);
        Check(info != null && info.OptIn && !FeatureSwitches.On(FeatureSwitches.BuffEnds), "buffends is opt-in and off by default (never run in the game)");
    }
}

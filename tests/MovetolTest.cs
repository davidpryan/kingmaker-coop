using System;
using KingmakerCoop;

/// <summary>Position allowance on a joined copy (src/Movetol.cs). No ports.</summary>
static class MovetolTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[movetol] " + what); if (!ok) failed++; }

    // GameBridge's constants (PositionTolerance, OwnMovingCap, OwnMovingLeadSeconds, SnapshotSeconds).
    const float Standing = 4f, Cap = 10f, OwnLead = 1f, Snap = 0.25f;
    static float M(Movetol.Kind k, float speed, double rtt) { return Movetol.Metres(k, speed, rtt, Standing, Cap, OwnLead, Snap); }

    static bool Corrected(bool paused, bool moving, bool own, float speed, double rtt, double dx, double dz) {
        float tol = M(Movetol.Pick(true, own, false, moving, paused), speed, rtt);
        return Math.Sqrt(dx * dx + dz * dz) > tol;
    }

    public static int Run() {
        Check(Movetol.Pick(false, false, false, true, false) == Movetol.Kind.Standing, "the host: standing allowance (it corrects no one)");
        Check(Movetol.Pick(true, false, false, false, false) == Movetol.Kind.Standing, "a joined copy, unit standing: standing allowance");
        Check(Movetol.Pick(true, false, false, true, false) == Movetol.Kind.Moving, "a joined copy, another player's unit running, game running: moving allowance (the host's position is late)");
        Check(Movetol.Pick(true, true, false, true, false) == Movetol.Kind.OwnMoving, "own unit running, game running: own moving allowance");
        Check(Movetol.Pick(true, true, true, false, false) == Movetol.Kind.OwnTurn, "own turn in a turn-based fight: own-turn cap (unchanged)");

        // PC round h, q940x002 camp-watch (and q940x003 rng-gens): the auto-pause froze the joined copy's wolf mid-run,
        // 4.9 m from the host's (host 24.0,33.5 / here 20.7,37.1), round trip 5 ms. Wolf speed: a guess of 5 m/s.
        Check(Movetol.Pick(true, false, false, true, true) == Movetol.Kind.Standing, "paused here with the unit frozen mid-run: standing allowance (nothing moves; the host's paused position is exact)");
        Check(Movetol.Pick(true, true, false, true, true) == Movetol.Kind.Standing, "paused, own unit frozen mid-run: standing allowance too");
        Check(Corrected(true, true, false, 5f, 0.005, 24.0 - 20.7, 33.5 - 37.1), "q940 wolf, paused, frozen mid-run 4.9 m off: corrected");
        Check(!Corrected(false, true, false, 5f, 0.005, 24.0 - 20.7, 33.5 - 37.1), "the same distance while the game runs and the wolf runs: left to the moving allowance (the host's position is late)");
        Check(Corrected(true, true, false, 5f, 0.005, 3.2, 3.2) == (Math.Sqrt(3.2 * 3.2 * 2) > Standing), "paused: anything beyond the standing 4 m is corrected, so the state check's 4.5 m is never reached");

        Check(Math.Abs(M(Movetol.Kind.Moving, 5f, 0.005) - (4f + 5f * 0.2525f)) < 1e-4, "moving allowance: 4 m + speed x (half round trip + one snapshot)");
        Check(Math.Abs(M(Movetol.Kind.OwnMoving, 2f, 0.1) - 6f) < 1e-4, "own moving allowance: 4 m + speed x max(1 s, round trip + snapshot)");
        Check(M(Movetol.Kind.OwnMoving, 50f, 2.0) == Cap, "never above the 10 m cap");
        Check(M(Movetol.Kind.Moving, -1f, double.NaN) == Standing, "no speed, unknown round trip: standing");
        return failed;
    }
}

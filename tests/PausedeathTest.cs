using System;
using KingmakerCoop;

/// <summary>Switch "pausedeath" (#450): when the joined copy sets a host-killed unit dead at once (src/Pausedeath.cs). Game-free; no ports.</summary>
static class PausedeathTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[pausedeath] " + what); if (!ok) failed++; }

    public static int Run() {
        // switch, paused, playerFaction -> expected: only an enemy-side unit, while paused, with the switch on.
        for (int bits = 0; bits < 8; bits++) {
            bool on = (bits & 1) != 0, paused = (bits & 2) != 0, party = (bits & 4) != 0;
            bool expect = on && paused && !party;
            Check(Pausedeath.DeadNow(on, paused, party) == expect,
                "switch " + (on ? "on" : "off") + ", " + (paused ? "paused" : "running") + ", " + (party ? "party member" : "outside the party") + " -> " + (expect ? "dead now" : "left to the game's tick"));
        }
        Console.WriteLine(failed == 0 ? "PAUSEDEATH PASSED" : "PAUSEDEATH: " + failed + " FAILED");
        return failed;
    }
}

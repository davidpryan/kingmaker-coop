using System;
using System.Linq;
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
        // Switch "sleepdeath" (2026-12-08 PC run): wake a sleeping unit the host killed (any unit), and set it dead now
        // when not a party member; the paused rule above still holds in the five-argument form.
        for (int bits = 0; bits < 32; bits++) {
            bool pauseOn = (bits & 1) != 0, paused = (bits & 2) != 0, sleepOn = (bits & 4) != 0, asleep = (bits & 8) != 0, party = (bits & 16) != 0;
            bool expect = !party && ((pauseOn && paused) || (sleepOn && asleep));
            Check(Pausedeath.DeadNow(pauseOn, paused, sleepOn, asleep, party) == expect,
                "pausedeath " + (pauseOn ? "on" : "off") + ", sleepdeath " + (sleepOn ? "on" : "off") + ", " + (paused ? "paused" : "running") + ", " + (asleep ? "asleep" : "awake") + ", " + (party ? "party member" : "outside the party") + " -> " + (expect ? "dead now" : "left to the game's tick"));
        }
        for (int bits = 0; bits < 4; bits++) {
            bool on = (bits & 1) != 0, asleep = (bits & 2) != 0;
            Check(Pausedeath.WakeToDie(on, asleep) == (on && asleep), "sleepdeath " + (on ? "on" : "off") + ", " + (asleep ? "asleep" : "awake") + " -> " + (on && asleep ? "woken so its game runs the death" : "left alone"));
        }
        Check(FeatureSwitches.All.Any(f => f.Name == FeatureSwitches.SleepDeath && f.On), "switch sleepdeath is there and on by default");
        Console.WriteLine(failed == 0 ? "PAUSEDEATH PASSED" : "PAUSEDEATH: " + failed + " FAILED");
        return failed;
    }
}

using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Verify round 1, switch "fightclock": a joined copy's clock set to the host's when a fight after a rest or a
/// journey is announced. No network.</summary>
static class FightclockTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[fightclock] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Ticks(); Rule(); Area(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "FIGHTCLOCK PASSED" : "FIGHTCLOCK: " + failed + " FAILED");
        return failed;
    }

    static long H(double hours) { return TimeSpan.FromHours(hours).Ticks; }

    static void Ticks()
    {
        var v = new Dictionary<string, string> { { FightClock.TicksKey, FightClock.WriteTicks(H(18.14)) } };
        Check(FightClock.ReadTicks(v) == H(18.14), "the host's time is read back as written");
        Check(FightClock.ReadTicks(new Dictionary<string, string>()) == -1, "an older host's message has no time: -1");
        Check(FightClock.ReadTicks(new Dictionary<string, string> { { "ticks", "x" } }) == -1, "an unreadable time: -1");
        Check(FightClock.ReadTicks(null) == -1, "no values: -1");
    }

    static void Rule()
    {
        string why;
        // camp-watch, 2026-12-10: host 18.14 h, here 12.14 h when the camp attack was announced.
        var c = new FightClock();
        c.Hold(H(18.14), "AbandonedKeepOutdoor");
        long step = c.Take("AbandonedKeepOutdoor", H(12.14), false, false, out why);
        Check(Math.Abs(TimeSpan.FromTicks(step).TotalHours - 6.0) < 0.001, "six hours behind at a camp attack: set forward six hours (" + why + ")");
        Check(!c.Waiting && c.Steps == 1, "taken once");
        Check(c.Take("AbandonedKeepOutdoor", H(12.14), false, false, out why) == 0, "a second take does nothing");

        c.Hold(H(12.15), "A");
        Check(c.Take("A", H(12.14), false, false, out why) == 0 && !c.Waiting, "under a minute apart is the easing's: no step, but taken");

        c.Hold(H(12.0), "A");
        Check(c.Take("A", H(14.0), false, false, out why) == 0 && why.Contains("ahead"), "never back: a copy ahead is left alone (" + why + ")");

        c.Hold(H(12.0 + FightClock.MaxHours + 1), "A");
        int refused = c.Refused;
        Check(c.Take("A", H(12.0), false, false, out why) == 0 && c.Refused == refused + 1, "more than MaxHours ahead: left to the host's save (" + why + ")");

        c.Hold(H(20), "A");
        Check(c.Take("A", H(12), true, false, out why) == 0 && why.Contains("turn-based"), "not in turn-based combat");

        c.Hold(H(20), "A");
        Check(c.Take("A", H(12), false, true, out why) == 0 && why.Contains("kingdom"), "not across a kingdom day this copy has not had");

        c.Hold(0, "A");
        Check(!c.Waiting, "no time from the host (older host): nothing held");
    }

    static void Area()
    {
        string why;
        var c = new FightClock();
        c.Hold(H(18.31), "SE_TutorialEncounter");
        Check(c.Take("GlobalMapArea", H(12.08), false, false, out why) == 0 && c.Waiting, "still on the map: kept until this copy is in the fight's area");
        long step = c.Take("SE_TutorialEncounter", H(12.08), false, false, out why);
        Check(Math.Abs(TimeSpan.FromTicks(step).TotalHours - 6.23) < 0.001, "in the encounter's area: set forward to the host's time (ch1-thylacine-fork, 18.31 / 12.08)");
        c.Hold(H(20), "B");
        c.Hold(H(21), "C");
        Check(c.Take("B", H(12), false, false, out why) == 0 && c.Waiting, "a newer announcement replaces the older one");
        Check(c.Take("C", H(12), false, false, out why) == H(9), "and its time is the one used");
        c.Hold(H(20), "");
        Check(c.Take("anywhere", H(12), false, false, out why) == H(8), "no area named: taken wherever this copy is");
        Check(c.Stats().Contains("steps 3"), "stats count the steps: " + c.Stats());
    }
}

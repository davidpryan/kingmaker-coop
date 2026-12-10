using System;
using System.Linq;
using KingmakerCoop;

/// <summary>Thread "drainwake" (switch "drainwake"): a unit killed by permanent negative levels does not hang the game when it wakes.</summary>
static class DrainwakeTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[drainwake] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Needed(); Plans(); Cap(); Stuck(); GameLoop(); Guard(); Switch(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "DRAINWAKE PASSED" : "DRAINWAKE: " + failed + " FAILED");
        return failed;
    }

    static void Needed()
    {
        Check(Drainwake.Needed(true, 1, 1) && Drainwake.Needed(true, 3, 2), "count at or above the level: the game's loop runs, the guard acts");
        Check(!Drainwake.Needed(true, 1, 2) && !Drainwake.Needed(false, 5, 1), "below the level, or no part: the game's loop does not run, nothing done");
    }

    static void Plans()
    {
        var r = Drainwake.Plan(0, 1, 1);
        Check(r.Steps == "P" && r.After == 0 && r.Permanent == 1 && !r.Stuck && !r.Capped, "the PC's freeze: one permanent level on a level-1 member: one permanent taken, none left: " + r.Steps);
        r = Drainwake.Plan(0, 5, 3);
        Check(r.Steps == "PPP" && r.After == 2, "five permanent on level 3: taken down to 2 (below the level), the rest stay: " + r.Steps);
        r = Drainwake.Plan(2, 3, 3);
        Check(r.Steps == "TTP" && r.After == 2 && r.Temporary == 2 && r.Permanent == 1, "temporary levels first, one at a time, then permanent: " + r.Steps);
        r = Drainwake.Plan(4, 0, 2);
        Check(r.Steps == "TTT" && r.After == 1 && r.Permanent == 0, "only temporary levels (the game's loop would end too): the same outcome: " + r.Steps);
        r = Drainwake.Plan(0, 1, 2);
        Check(!r.Acted && r.Steps == "" && r.After == 1, "below the level: nothing taken");
        r = Drainwake.Plan(0, 3, 0);
        Check(r.Steps == "PPP" && r.After == 0, "a unit of character level 0: every level taken, then it stops (nothing left)");
        r = Drainwake.Plan(0, 0, 0);
        Check(!r.Acted, "level 0 and no levels: nothing to do, no endless loop");
    }

    static void Cap()
    {
        var r = Drainwake.Plan(0, 200, 100);
        Check(r.Capped && r.Permanent == Drainwake.Cap && r.After == 200 - Drainwake.Cap && r.Steps.Length == Drainwake.Cap, "200 permanent on level 100 (101 to take): stops at the cap of " + Drainwake.Cap + " steps, said as capped");
        r = Drainwake.Plan(0, 5, 1, 2);
        Check(r.Capped && r.After == 3, "a smaller cap given: stops there");
        r = Drainwake.Plan(0, 64, 1);
        Check(!r.Capped && r.After == 0 && r.Permanent == 64, "exactly the cap needed: done, not capped");
    }

    static void Stuck()
    {
        int n = 2;
        var r = Drainwake.Run(1, () => n, () => 0, () => 0);
        Check(r.Stuck && r.Steps == "" && r.After == 2, "neither call takes a level: stops at once (never loops)");
        r = Drainwake.Run(1, () => n, () => 1, () => 1);
        Check(r.Stuck && r.Steps == "T" && r.Temporary == 1, "a call says it took a level but the count does not fall: stops after one step");
        Check(Drainwake.Line("Vyleen", r).Contains("may still hang"), "a stuck call is said in the log");
    }

    // The game's loop (MakeUnitConscious IL_0107..IL_015d) against the same model, step-limited: it hangs on permanent levels,
    // and after the guard it does nothing.
    static bool GameLoopEnds(ref int t, ref int p, int level)
    {
        for (int i = 0; i < 1000; i++)
        {
            int c = t + p;
            if (c < level) return true;
            int took = 0;
            if (t > 0) { t--; took = 1; }
            if (took != c) continue;
            took = 0;
            if (p > 0) { p--; took = 1; } else if (t > 0) { t--; took = 1; }
            if (took != c) continue;
            return true;   // LogError, break
        }
        return false;
    }

    static void GameLoop()
    {
        int t = 0, p = 1;
        Check(!GameLoopEnds(ref t, ref p, 1), "the model of the game's loop hangs on one permanent level at level 1 (the PC's freeze)");
        t = 2; p = 3;
        Check(!GameLoopEnds(ref t, ref p, 3), "and on temporary plus permanent levels once the temporary ones are gone");
        t = 3; p = 0;
        Check(GameLoopEnds(ref t, ref p, 2) && t == 1, "with only temporary levels it ends, at one below the level (the guard does the same)");
        foreach (int[] c in new[] { new[] { 0, 1, 1 }, new[] { 2, 3, 4 }, new[] { 1, 6, 3 }, new[] { 5, 5, 1 } })
        {
            var r = Drainwake.Plan(c[0], c[1], c[2]);
            int tt = Math.Max(0, c[0] - r.Temporary), pp = c[1] - r.Permanent;
            Check(GameLoopEnds(ref tt, ref pp, c[2]) && tt + pp == r.After, "after the guard the game's loop ends at once (" + c[0] + " temporary, " + c[1] + " permanent, level " + c[2] + ")");
        }
    }

    static void Guard()
    {
        var g = new Drainwake.Guard();
        string line = g.Note("u1", "Vyleen", Drainwake.Plan(0, 1, 1));
        Check(line != null && line.Contains("Vyleen") && line.Contains("1 permanent") && line.Contains("0 left"), "the first wake-up of a unit is logged: " + line);
        Check(g.Note("u1", "Vyleen", Drainwake.Plan(0, 2, 1)) == null && g.Acted == 2 && g.Permanent == 3, "the same unit again: counted, not logged again");
        Check(g.Note("u2", "Amiri", Drainwake.Plan(0, 1, 3)) == null && g.Calls == 3 && g.Acted == 2, "a call with nothing to do: counted as a call only, no line");
        Check(g.Note("u2", "Amiri", Drainwake.Plan(1, 0, 1)) != null, "another unit: its own first line");
    }

    static void Switch()
    {
        FeatureInfo f = FeatureSwitches.Find(FeatureSwitches.DrainWake);
        Check(f != null && f.On && f.Default && !f.OptIn, "switch \"drainwake\" exists, plain, on by default");
        Check(f != null && !FeatureSwitches.BothCopies.Contains(f.Name), "it need not match on every copy (it only replaces a hang with the game's intended outcome)");
        Check(HookOwners.Patches.ContainsKey("DrainwakePrefix") && HookOwners.Patches["DrainwakePrefix"] == FeatureSwitches.DrainWake, "its prefix belongs to it (OwnerPart in src/Drainwake.cs)");
    }
}

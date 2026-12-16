using System;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>PC fixture job 2026-12-15: a skip in a build recipe is a FAIL. No network.</summary>
static class BuildstrictTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[buildstrict] " + what); if (!ok) failed++; }

    public static int Run() {
        // The log scrubber may know a name "a" from an earlier suite (tests/SoakTest.cs) and turn "a build recipe" into an alias
        // (seen 2026-12-16 when a new suite moved this one to another shard); nothing here checks the scrubber, so it is off.
        bool savedScrub = LogScrub.Enabled;
        LogScrub.Reset(); LogScrub.Enabled = false;
        try { Rules(); EndToEnd(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { LogScrub.Reset(); LogScrub.Enabled = savedScrub; }
        Console.WriteLine(failed == 0 ? "BUILDSTRICT PASSED" : "BUILDSTRICT: " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        string seen = "retry 300 H dungeon-fingerprint -> skip: not in a Beneath the Stolen Lands stage (DungeonStartHub_Roguelike); needs the DLC and a dungeon save";
        string f = Buildstrict.SkipAsFail("build-dungeon-stage", seen, true);
        Check(f != null && f.StartsWith(seen) && f.Contains("FAIL"), "PC 2026-12-15: build-dungeon-stage's skipped fingerprint is a FAIL that keeps the step's answer");
        Check(Buildstrict.SkipAsFail("dungeon-deeper", seen, true) == null, "a test scenario's skip stays a skip (its fixture may lack what it needs)");
        Check(Buildstrict.SkipAsFail("build-dungeon-stage", seen, false) == null, "the 'not run' lines after the first fail are not counted again");
        Check(Buildstrict.SkipAsFail(null, seen, true) == null && !Buildstrict.IsBuild("main") && !Buildstrict.IsBuild("check-dungeon-stage") && Buildstrict.IsBuild("build-prologue-hall"), "only build-* scenarios are recipes");
        Check(Buildstrict.RestWhy("x").Contains("x"), "the rest's reason names the skip");
    }

    /// <summary>The bot end to end: a build recipe's skipped step is a FAIL, its fixture-save is not run, its "always" line
    /// is; the same skip in a test scenario stays a SKIP.</summary>
    static void EndToEnd()
    {
        string folder = TestTemp.New("buildstrict");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(Path.Combine(auto, "scenarios"));
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");
        File.WriteAllText(Path.Combine(auto, "scenarios", "build-bs.txt"), "H fine\nretry 20 H dungeon-fingerprint\nH fixture-save bs\nalways H tidy\n");
        File.WriteAllText(Path.Combine(auto, "scenarios", "bs-test.txt"), "H dungeon-fingerprint\nH after\n");
        var g1 = new FakeGame("buildstrict-1"); var g2 = new FakeGame("buildstrict-2");
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        var b1 = new TestBot(folder, null, s1, g1, 101);
        var b2 = new TestBot(folder, null, s2, g2, 202);
        g1.BotAnswer = w => w[0] == "dungeon-fingerprint" ? "skip: not in a Beneath the Stolen Lands stage (DungeonStartHub_Roguelike); needs the DLC and a dungeon save" : null;
        Func<bool> done = () => Directory.GetFiles(auto, "result-scenarios-*.txt").Length > 0;
        float keep = TestBot.ScenarioSettleSeconds; TestBot.ScenarioSettleSeconds = 1;
        try
        {
            File.WriteAllText(Path.Combine(auto, "run.txt"), "scenarios: build-bs, bs-test\n");
            for (double t = 0; t < 200 && !done(); t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(2); }
        }
        finally { TestBot.ScenarioSettleSeconds = keep; s1.Stop(); s2.Stop(); }
        string[] r = done() ? File.ReadAllLines(Directory.GetFiles(auto, "result-scenarios-*.txt")[0]).Where(l => !l.StartsWith("METRICS")).ToArray() : new string[0];
        string all = string.Join(" | ", r);
        Check(r.Any(l => l.StartsWith("FAIL") && l.Contains("[build-bs:") && l.Contains("dungeon-fingerprint") && l.Contains("a build recipe must reach its point")), "PC 2026-12-15: the recipe's skipped fingerprint is a FAIL line (" + all + ")");
        Check(!g1.BotDid.Contains("fixture-save") && g1.BotDid.Contains("tidy"), "the recipe's fixture-save is not run, its always line is (" + string.Join(",", g1.BotDid.ToArray()) + ")");
        Check(r.Any(l => l.StartsWith("SKIP") && l.Contains("[bs-test:")) && !r.Any(l => l.StartsWith("FAIL") && l.Contains("[bs-test:")), "a test scenario's skip stays a SKIP (" + all + ")");
    }
}

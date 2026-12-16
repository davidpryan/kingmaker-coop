using System;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>src/Cleanupskip.cs: an always line that finds nothing to put back passes instead of making the scenario a
/// hollow pass (PC run 2026-12-16 hollow68: castwait, castwait-4, fizzle, ch5-dominate-owned, confusion-cast).</summary>
static class CleanupskipTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[cleanupskip] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); EndToEnd(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "CLEANUPSKIP PASSED" : "CLEANUPSKIP: " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        string got = Cleanupskip.Settle("buff-drop", "skip: Valerie has no buff named like 'EntangleBuff'");
        Check(got == "ok: nothing to put back: Valerie has no buff named like 'EntangleBuff' (an always line)", "a put-back's skip becomes ok with the game's reason (" + got + ")");
        Check(Cleanupskip.Settle("buff-drop", "ok: removed X") == null && Cleanupskip.Settle("buff-drop", "fail: no party member '1'") == null && Cleanupskip.Settle("x", null) == null,
            "an ok or a fail is kept as it is");
        Check(Cleanupskip.Settle("fixture-load", "skip: no save named 'Coop fixture x'") == null && Cleanupskip.Settle("backup-load", "skip: none") == null,
            "a load that found no save stays a skip (the next scenario would start wrong)");
        Check(Cleanupskip.AlwaysVerb("always H buff-drop {caster} EntangleBuff") == "buff-drop" && Cleanupskip.AlwaysVerb("always C3 layout-swap 1 0 1") == "layout-swap"
            && Cleanupskip.AlwaysVerb("always retry 20 C ability-add 1 x off") == "ability-add" && Cleanupskip.AlwaysVerb("C buff-drop 1 x") == null && Cleanupskip.AlwaysVerb(null) == null,
            "the action word of an always line, with or without retry; null for any other line");
    }

    /// <summary>Fails without the fix: the scenario's always lines answer skip and the result counts 2 skips.</summary>
    static void EndToEnd()
    {
        string folder = TestTemp.New("cleanupskip");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(Path.Combine(auto, "scenarios"));
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");
        File.WriteAllText(Path.Combine(auto, "scenarios", "k1.txt"), "H fine\nC fine\nalways H buff-drop 1 EntangleBuff\nalways C layout-swap 1 0 1\n");
        File.WriteAllText(Path.Combine(auto, "scenarios", "k2.txt"), "H buff-drop 1 EntangleBuff\nH after\n");
        var g1 = new FakeGame("cleanupskip-1"); var g2 = new FakeGame("cleanupskip-2");
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        var b1 = new TestBot(folder, null, s1, g1, 101);
        var b2 = new TestBot(folder, null, s2, g2, 202);
        g1.BotAnswer = w => w[0] == "buff-drop" ? "skip: Valerie has no buff named like 'EntangleBuff'" : null;
        g2.BotAnswer = w => w[0] == "layout-swap" ? "skip: slots 0 and 1 are both empty" : null;
        Func<bool> done = () => Directory.GetFiles(auto, "result-scenarios-*.txt").Length > 0;
        float keep = TestBot.ScenarioSettleSeconds; TestBot.ScenarioSettleSeconds = 1;
        try
        {
            File.WriteAllText(Path.Combine(auto, "run.txt"), "scenarios: k1, k2\n");
            for (double t = 0; t < 200 && !done(); t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(2); }
        }
        finally { TestBot.ScenarioSettleSeconds = keep; s1.Stop(); s2.Stop(); }
        string[] r = done() ? File.ReadAllLines(Directory.GetFiles(auto, "result-scenarios-*.txt")[0]) : new string[0];
        string all = string.Join(" | ", r);
        Check(r.Any(l => l.StartsWith("PASS") && l.Contains("[k1:") && l.Contains("buff-drop") && l.Contains("nothing to put back")), "the host's always buff-drop with no buff passes (" + all + ")");
        Check(r.Any(l => l.StartsWith("PASS") && l.Contains("[k1:") && l.Contains("layout-swap") && l.Contains("nothing to put back")), "a joined copy's always line with nothing to do passes");
        Check(!r.Any(l => l.StartsWith("SKIP") && l.Contains("[k1:")), "scenario k1 has no skipped step, so it is not a hollow pass");
        Check(r.Any(l => l.StartsWith("SKIP") && l.Contains("[k2:") && l.Contains("buff-drop")), "the same skip on an ordinary line is still a skip (k2)");
    }
}

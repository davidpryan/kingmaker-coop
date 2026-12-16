using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>The rules of the bot's kingdom shortcuts (src/Kingdomsteps.cs, #354 C) and the shape of the kingdom
/// scenario files that use them. No network.</summary>
static class KingdomstepsTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[kingdomsteps] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Claim(); Resolve(); DaysAndVerdict(); Files(); OrOk(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Check(Kingdomsteps.NoAdvisor("KTC41-Coronation").StartsWith("ok: KTC41-Coronation needs no advisor") && Kingdomsteps.NoAdvisor(null).StartsWith("ok: the event"),
            "PC job 2026-12-16 coronation-stats: an event with no advisor task answers ok on kingdom-assign, not skip");
        Check(Kingdomsteps.ScreenWho(new[] { "kingdom-enter" }, true) == null && Kingdomsteps.ScreenWho(new[] { "kingdom-leave", "if-open" }, true) == null
            && Kingdomsteps.ScreenWho(new[] { "kingdom-enter", "view" }, false) == null && Kingdomsteps.ScreenWho(new[] { "kingdom-leave", "if-open", "view" }, false) == null
            && Kingdomsteps.ScreenWho(new[] { "kingdom-enter" }, false).StartsWith("fail: kingdom-enter is for the host") && Kingdomsteps.ScreenWho(new[] { "kingdom-leave", "if-open" }, false).Contains("'kingdom-leave view'"),
            "hollow rerun 2026-12-16 kingdom-view: a joined copy enters and leaves its view-only kingdom screen only with 'view'; the host always");
        Console.WriteLine(failed == 0 ? "KINGDOMSTEPS PASSED" : "KINGDOMSTEPS: " + failed + " FAILED");
        return failed;
    }

    static void Claim()
    {
        var K = new[] { Kingdomsteps.RegionKind.Claimed, Kingdomsteps.RegionKind.Other, Kingdomsteps.RegionKind.Neighbour, Kingdomsteps.RegionKind.CanClaim, Kingdomsteps.RegionKind.Neighbour };
        bool forced;
        var all = new[] { true, true, true, true, true };
        var none = new[] { false, false, false, false, false };
        Check(Kingdomsteps.ClaimChoice(K, all, none, out forced) == 3 && !forced, "a region the kingdom screen offers to claim is taken first, not forced");
        Check(Kingdomsteps.ClaimChoice(K, all, new[] { false, false, false, true, false }, out forced) == 2 && forced, "its claim already running: the first neighbour, forced");
        Check(Kingdomsteps.ClaimChoice(K, new[] { true, true, false, false, true }, none, out forced) == 4 && forced, "regions without a claim project never count");
        Check(Kingdomsteps.ClaimChoice(K, new[] { true, true, false, false, false }, none, out forced) == 1 && forced, "no neighbour left: the first other region, forced");
        Check(Kingdomsteps.ClaimChoice(K, new[] { true, false, false, false, false }, none, out forced) == -1 && !forced, "a claimed region is never claimed again; nothing left: -1");
        Check(Kingdomsteps.ClaimChoice(new Kingdomsteps.RegionKind[0], new bool[0], new bool[0], out forced) == -1, "no region at all: -1");
    }

    static void Resolve()
    {
        var names = new List<string> { "Upgrade_Road", "ClaimSouthNarlmarches", null, "BanditRaid", "ClaimKamelands" };
        var isClaim = new List<bool> { false, true, false, false, true };
        var finished = new List<bool> { false, false, false, false, false };
        string why;
        Check(Kingdomsteps.ResolveChoice(names, isClaim, finished, null, null, out why) == 1, "no part, nothing started by the bot: the first claim project");
        Check(Kingdomsteps.ResolveChoice(names, isClaim, finished, "BanditRaid", null, out why) == 3, "no part: the event the bot started last comes first");
        Check(Kingdomsteps.ResolveChoice(names, isClaim, new List<bool> { false, true, false, false, false }, null, "claim", out why) == 4, "'claim': the first claim project that is not finished");
        Check(Kingdomsteps.ResolveChoice(names, isClaim, finished, null, "road", out why) == 0, "a name part as Botpick: case ignored");
        Check(Kingdomsteps.ResolveChoice(names, new List<bool> { false, false, false, false, false }, finished, "Gone", null, out why) == 0, "no claim and the bot's event gone: the first active event");
        Check(Kingdomsteps.ResolveChoice(names, isClaim, new List<bool> { true, true, true, true, true }, null, null, out why) == -1 && why == "no active kingdom event or project", "all finished: -1 with a reason (" + why + ")");
        Check(Kingdomsteps.ResolveChoice(new List<string> { "BanditRaid" }, new List<bool> { false }, new List<bool> { false }, null, "claim", out why) == -1 && why.StartsWith("no claim project is active"), "'claim' without a claim project: -1 with a reason (" + why + ")");
        Check(Kingdomsteps.ResolveChoice(names, isClaim, finished, null, "nosuch", out why) == -1 && why != null, "a part that matches nothing: -1 with Botpick's reason");
    }

    static void DaysAndVerdict()
    {
        int d;
        Check(Kingdomsteps.Days(new[] { "kingdom-day" }, 1, out d) == null && d == 1, "kingdom-day: one day when no number is given");
        Check(Kingdomsteps.Days(new[] { "kingdom-day", "7" }, 1, out d) == null && d == 7, "kingdom-day 7 is allowed");
        Check(Kingdomsteps.Days(new[] { "kingdom-day", "8" }, 1, out d) != null && Kingdomsteps.Days(new[] { "kingdom-day", "0" }, 1, out d) != null && Kingdomsteps.Days(new[] { "kingdom-day", "x" }, 1, out d).StartsWith("fail:"), "0, 8 and words are refused with a fail: answer");
        Func<string[], string> v = a => Kingdomsteps.Verdict(a.Select((x, i) => new KeyValuePair<string, string>("s" + i + ":", x)).ToList());
        Check(v(new[] { "ok: a", "skip: b" }) == "ok: s0: ok: a; s1: skip: b", "one step done and one skipped: ok, every step named");
        Check(v(new[] { "ok: a", "fail: b", "skip: c" }).StartsWith("fail: "), "any failed step: fail");
        Check(v(new[] { "skip: a", "skip: b" }).StartsWith("skip: "), "nothing could be done: skip");
        Check(v(new[] { "ok: a", "weird" }).StartsWith("fail: ") && v(new[] { "ok: a", null }).StartsWith("fail: "), "an answer that is not ok/skip/fail counts as failed");
        Check(Kingdomsteps.Verdict(new List<KeyValuePair<string, string>>()) == "skip: no step", "no step: skip");
        var seats = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("Regent", "Linzi"), new KeyValuePair<string, string>("General", ""), new KeyValuePair<string, string>("Treasurer", "Tartuccio") };
        Check(Kingdomsteps.Seats(seats) == "2 of 3 seats filled (Regent Linzi, Treasurer Tartuccio)", "the advisors line names the filled seats");
        Check(Kingdomsteps.Seats(new List<KeyValuePair<string, string>>()) == "0 of 0 seats filled", "no seats");
    }

    /// <summary>The kingdom scenarios set the kingdom up themselves, after a backup, and leave the screens again.</summary>
    static void Files()
    {
        string repo = null, dir = Directory.GetCurrentDirectory();
        for (int i = 0; i < 4 && dir != null; i++) { if (Directory.Exists(Path.Combine(dir, "tests/scenarios")) && File.Exists(Path.Combine(dir, "src/Kingdomsteps.cs"))) { repo = dir; break; } dir = Path.GetDirectoryName(dir); }
        if (repo == null) { Check(false, "tests/scenarios was not found from " + Directory.GetCurrentDirectory() + " (run the tests from the repository)"); return; }
        foreach (string name in new[] { "kingdom", "kingdom-screen", "kingdom-view", "kingdom-day" })
        {
            string f = Path.Combine(repo, "tests/scenarios", name + ".txt");
            if (!File.Exists(f)) { Check(false, name + ".txt exists"); continue; }
            string[] lines = File.ReadAllLines(f).Where(l => !l.StartsWith("#") && l.Trim().Length > 0).Select(l => l.Trim()).ToArray();
            int backup = Array.IndexOf(lines, "H backup-save beforekingdom"), found = Array.IndexOf(lines, "H kingdom-found"), setup = Array.IndexOf(lines, "H kingdom-setup");
            Check(backup == 0 && found > backup && setup > found, name + ": backup first, then kingdom-found, then kingdom-setup");
            Check(setup >= 0 && setup + 2 < lines.Length && lines.Skip(setup + 1).Take(3).Any(l => l.StartsWith("expect-instep")), name + ": the client is waited for after kingdom-setup (it loads the host's save)");
            Check(File.ReadAllLines(f).Any(l => l.StartsWith("# shortcuts:")), name + ": the header says which shortcuts it uses");
        }
    }

    static void OrOk()
    {
        Check(Kingdomsteps.Soften("skip: Bandits needs no advisor") == "ok: not done here (Bandits needs no advisor)", "or-ok: a skip passes and keeps its reason");
        Check(Kingdomsteps.Soften("fail: still loading") == "fail: still loading" && Kingdomsteps.Soften("ok: done") == "ok: done" && Kingdomsteps.Soften(null) == null, "or-ok: a fail stays a fail, an ok stays");
        Check(TestBot.IsSkip("skip: x") && !TestBot.IsSkip(Kingdomsteps.Soften("skip: x")), "or-ok: the bot does not count it as a skip (the rest of the scenario runs)");
        Check(Kingdomsteps.Soften("skip:") == "ok: not done here (nothing to act on)", "or-ok: a skip without a reason");
    }
}

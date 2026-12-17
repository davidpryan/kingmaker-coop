// Runs the test bot itself against two fake games, to check its own orchestration before it meets the real game.
// Not part of the mod. Build together with LoopbackTest.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using KingmakerCoop;
using KingmakerCoop.Net;

static class BotTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) failed++; }

    public static int Run()
    {
        // #325: result files are cleaned of player names; forget those learned by earlier suites (players named "H" and
        // "C" there would turn the scripts' role letters into aliases in these files)
        LogScrub.Reset();
        // audit 2026-12-08 T8: autotest/slow.txt stretches waits and limits for a slow table
        Check(TestBot.ParseSlow("1.5") == 1.5f && TestBot.ParseSlow("slow: 2\n") == 2f && TestBot.ParseSlow("") == 1f && TestBot.ParseSlow(null) == 1f
            && TestBot.ParseSlow("0.5") == 1f && TestBot.ParseSlow("99") == TestBot.SlowMax && TestBot.ParseSlow("fast") == 1f,
            "T8: slow.txt's first number is the time factor, kept between 1 and " + TestBot.SlowMax + "; none or nonsense is 1");
        // #495: log-seen must not find its own failure line, which contains the text it looked for
        Check(TestBot.OwnBotLine("18:58:41.175 BOT step 92: log-seen the host's party -> fail: no log line with 'the host's party'")
            && TestBot.OwnBotLine("BOT step 3: x") && !TestBot.OwnBotLine("18:58:41.175 Co-op: the host's party is on this copy now")
            && !TestBot.OwnBotLine("18:58:41.175 Co-op: a long line that mentions the BOT word much later on"),
            "[#495] log-seen and log-unseen skip the bot's own lines");
        // audit 2026-12-08: an "ok ... ordered to" answer for an order the session cancelled on this copy is a failure
        Check(TestBot.OrderCheck("ok: Amiri ordered to cast Bless on Linzi", 1, "cancelled here: belongs to Bob", false).StartsWith("fail: Amiri ordered to cast Bless on Linzi; but the order was cancelled on this copy (cancelled here: belongs to Bob)")
            && TestBot.OrderCheck("ok: Amiri given a script move to 1,2", 2, "cancelled here: the host decides this", false).Contains("2 orders were cancelled")
            && TestBot.OrderCheck("ok: Amiri ordered to cast Bless", 1, "x", true) == "ok: Amiri ordered to cast Bless"
            && TestBot.OrderCheck("ok: Amiri ordered to cast Bless", 0, null, false) == "ok: Amiri ordered to cast Bless"
            && TestBot.OrderCheck("ok: cleanup killed 2", 1, "x", false) == "ok: cleanup killed 2"
            && TestBot.OrderCheck("fail: no such member", 1, "x", false) == "fail: no such member" && TestBot.OrderCheck(null, 1, "x", false) == null,
            "audit: an order acknowledged as given but cancelled here fails, unless the step says may-cancel; other answers stay as they are");
        // rerun q886x005: a fixture-save after a failed fixture-check of the same scenario writes nothing and fails
        Check(TestBot.FixtureSaveBlocked("build-varnhold-lot", "build-varnhold-lot", "fail: fixture does not hold: dlc varnhold (has dlc None)").StartsWith("fail: not written")
            && TestBot.FixtureSaveBlocked("build-varnhold-lot", "build-varnhold-lot", "fail: x").Contains("fail: x")
            && TestBot.FixtureSaveBlocked(null, "build-varnhold-lot", null) == null
            && TestBot.FixtureSaveBlocked("check-varnhold-lot", "build-varnhold-lot", "fail: x") == null,
            "q886x005: fixture-save is refused only when the newest fixture-check of the same scenario failed");
        // q886 objects-same: a joined copy's answer with '|' in it reaches expect-same whole
        string[] reply = TestBot.SplitReply("done|127|ok: out 0 | state 3 abc | loot 0 | 5 object(s)");
        Check(reply.Length == 3 && reply[2] == "ok: out 0 | state 3 abc | loot 0 | 5 object(s)"
            && TestBot.WordsAfter(reply[2], "out", 2) == TestBot.WordsAfter("ok: out 0 | state 3 abc | loot 0 | 5 object(s)", "out", 2)
            && TestBot.SplitReply("state|5|ok|State check: in step | x").Length == 4 && TestBot.SplitReply("done|5|ok: x").Length == 3,
            "[q886] a joined copy's 'done' answer keeps the '|'s inside it; 'state' answers split as before");
        string got;
        Check(TestBot.AtLeast("ok: zones 3 new 2", "new", 2, out got) && got == "2" && !TestBot.AtLeast("ok: zones 0 new 0", "zones", 1, out got) && !TestBot.AtLeast("ok: new none", "new", 1, out got)
            && !TestBot.AtLeast("ok: zones 3", "new", 1, out got) && got == "(no 'new')" && !TestBot.AtLeast(null, "new", 0, out got) && TestBot.AtLeast("ok: used 40;", "used", 40, out got),
            "audit: AtLeast reads the number after a word; a missing word or answer, or a word without a number, is below the minimum");
        Check(TestBot.ExpectMinUsage(new[] { "expect-min", "new", "2" }) == null && TestBot.ExpectMinUsage(new[] { "expect-min", "new", "2", "H" }) == null && TestBot.ExpectMinUsage(new[] { "expect-min", "new", "2", "or-skip" }) == null
            && TestBot.ExpectMinUsage(new[] { "expect-min", "new", "2", "C", "or-skip" }) == null && TestBot.ExpectMinUsage(new[] { "expect-min", "new" }) != null && TestBot.ExpectMinUsage(new[] { "expect-min", "new", "x" }) != null
            && TestBot.ExpectMinUsage(new[] { "expect-min", "new", "2", "Q" }) != null && TestBot.ExpectMinUsage(new[] { "expect-min", "new", "2", "H", "later" }) != null, "audit: expect-min's line is checked");
        var offline = new Session(new FakeGame("bot-decisions"));
        Check(TestBot.PhaseAction(new[] { "decisions", "script", "min", "1" }, offline).StartsWith("fail: only 0 script item(s) used, wanted at least 1")
            && TestBot.PhaseAction(new[] { "decisions", "script", "noskip", "noown", "min", "0" }, offline).StartsWith("ok: ")
            && TestBot.PhaseAction(new[] { "decisions", "script", "lots" }, offline).StartsWith("fail: decisions <domain>")
            && TestBot.PhaseAction(new[] { "decisions", "script", "min", "x" }, offline).StartsWith("fail: decisions <domain>"),
            "audit: 'decisions <domain> min <n>' fails when fewer items went through the channel, so 0 = 0 no longer passes");
        // run C (2026-12-07): a failed state check on items.state carries the client's per-item difference
        var asked = new List<string>();
        Func<string[], string> act = w => { asked.Add(string.Join(" ", w)); return "ok: 1 group(s) differ: inv|ScrollOfX: host=- here=id=1"; };
        Check(TestBot.DiffDetail("State check: 1 of 49 values differ - items.state: host=3:08642dbd here=4:623f91e4", act) == " [itemstate-diff: ok: 1 group(s) differ: inv|ScrollOfX: host=- here=id=1]"
            && asked.SequenceEqual(new[] { "itemstate-diff" }), "[run C] an items.state difference is answered with itemstate-diff's detail");
        asked.Clear();
        Check(TestBot.DiffDetail("State check: 1 of 49 values differ - party.hp: host=1 here=2", act) == "" && TestBot.DiffDetail(null, act) == "" && asked.Count == 0,
            "[run C] other differences get no detail, and nothing is asked");
        Check(TestBot.DiffDetail("items.state: host=1 here=2", w => { throw new InvalidOperationException("boom"); }) == " [itemstate-diff: fail: boom]", "[run C] a detail action that throws is reported, not fatal");
        string folder = TestTemp.New("bot");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(auto);
        File.WriteAllText(Path.Combine(folder, "KingmakerCoop.dll"), "v1");

        var g1 = new FakeGame("bot-1"); var g2 = new FakeGame("bot-2");
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        int reloads = 0;
        var b1 = new TestBot(folder, () => reloads++, s1, g1);
        var b2 = new TestBot(folder, () => reloads++, s2, g2);
        Action<double> run = seconds => { for (double t = 0; t < seconds; t += 0.25) { s1.Update(0.25f); s2.Update(0.25f); b1.Tick(0.25f); b2.Tick(0.25f); TW.Nap(8); } };

        File.WriteAllText(Path.Combine(auto, "run.txt"), "t1\nH assign 0 C\nwait 1\nexpect-instep 15\nC move 0 1 0\nC bogus\nH pause\nexpect-instep 15\n");
        run(8);
        Check(!b1.Enabled && s1.Mode == SessionMode.Offline && s2.Mode == SessionMode.Offline, "without enable.txt the bot does nothing");
        Check(!b1.Running && !b2.Running, "and neither bot says it is running (#141: a client makes the host bot's test units only while its own bot runs)");

        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        run(90);
        string resultFile = Path.Combine(auto, "result-t1.txt");
        string[] result = File.Exists(resultFile) ? File.ReadAllLines(resultFile) : new string[0];
        Check(result.Length > 0 && result[0].Contains("finished"), "one copy hosts, the other joins, and the script runs to the end (" + (result.Length > 0 ? result[0] : "no result file; host: " + b1.Status + " / " + b2.Status) + ")");
        Check(result.Count(l => l.StartsWith("PASS")) == 5 && result.Count(l => l.StartsWith("FAIL")) == 1 && result.Any(l => l.StartsWith("FAIL") && l.Contains("bogus")), "each step is recorded as passed or failed (" + string.Join(" | ", result.Skip(1).Select(l => l.Substring(0, Math.Min(34, l.Length))).ToArray()) + ")");
        var hostGame = s1.Mode == SessionMode.Host ? g1 : g2; var clientGame = s1.Mode == SessionMode.Host ? g2 : g1; var hostSession = s1.Mode == SessionMode.Host ? s1 : s2;
        Check(clientGame.BotDid.Where(d => !d.StartsWith("state-dump ")).SequenceEqual(new[] { "move 0 1 0", "bogus" }) && hostGame.BotDid.Where(d => !d.StartsWith("state-dump ")).SequenceEqual(new[] { "pause" }), "client steps run on the client and host steps on the host");
        Check(hostGame.BotDid.Count(d => d.StartsWith("state-dump ")) == 1, "savemodel: the run failed, so the host dumped its state once at its end (" + string.Join(", ", hostGame.BotDid.ToArray()) + ")");
        Check(hostSession.OwnerOf("u-main") != Session.HostId, "the assign step handed the first party member to the client");
        Check(Directory.GetFiles(auto, "done-t1-*.txt").Length == 1 && File.Exists(Path.Combine(auto, "t1.hostlock")), "the run is marked done and was claimed by exactly one host");

        // a state difference makes expect-instep fail, with the difference in the report
        clientGame.Digest["gold"] = "999";
        File.WriteAllText(Path.Combine(auto, "run.txt"), "t2\nexpect-instep 6\n");
        run(40);
        string[] r2 = File.Exists(Path.Combine(auto, "result-t2.txt")) ? File.ReadAllLines(Path.Combine(auto, "result-t2.txt")).Where(l => !l.StartsWith("METRICS")).ToArray() : new string[0];
        Check(r2.Length == 2 && r2[0].Contains("0 passed, 1 failed") && r2[1].Contains("gold: host=100 here=999"), "a state difference fails the step and is named (" + string.Join(" | ", r2) + ")");
        clientGame.Digest["gold"] = "100";

        // the same run id is not started twice
        int did = clientGame.BotDid.Count; run(10);
        Check(clientGame.BotDid.Count == did && File.ReadAllLines(Path.Combine(auto, "result-t2.txt")).Count(l => !l.StartsWith("METRICS")) == 2, "a finished run is not repeated");
        Check(result.Any(l => l.StartsWith("METRICS run host minutes=")) && result.Any(l => l.StartsWith("METRICS run client minutes=")), "every run ends with metrics lines for host and client (" + string.Join(" | ", result.Where(l => l.StartsWith("METRICS")).ToArray()) + ")");

        // #325: the result and done files are cleaned of player names like the text logs (an answer naming a player)
        LogScrub.Learn("Zebulonia");
        File.WriteAllText(Path.Combine(auto, "run.txt"), "t3\nC greet Zebulonia\n");
        run(30);
        string r3File = Path.Combine(auto, "result-t3.txt");
        string r3 = File.Exists(r3File) ? File.ReadAllText(r3File) : "";
        string alias = RecordingNames.AliasOf("Zebulonia");
        string done3 = string.Join("\n", Directory.GetFiles(auto, "done-t3-*.txt").Select(f => File.ReadAllText(f)).ToArray());
        Check(r3.Contains("greet " + alias) && r3.IndexOf("zebulonia", StringComparison.OrdinalIgnoreCase) < 0 && done3.Length > 0 && done3.IndexOf("zebulonia", StringComparison.OrdinalIgnoreCase) < 0,
            "#325: a player name in a step's answer is written as its alias in result-*.txt, and done-* hold none (" + r3.Split('\n').FirstOrDefault(l => l.Contains("greet")) + ")");

        // a new DLL on disk triggers a reload request
        File.WriteAllText(Path.Combine(folder, "KingmakerCoop.dll"), "v2 with more bytes");
        File.SetLastWriteTimeUtc(Path.Combine(folder, "KingmakerCoop.dll"), DateTime.UtcNow.AddSeconds(-10));
        run(6);
        Check(reloads >= 2, "a changed DLL makes each copy ask for a reload (" + reloads + ")");

        s1.Stop(); s2.Stop();
        RolesAndNewerRuns();
        RetrySteps();
        FailFast();
        PipeInClientAnswer();
        StepsDuringARefusedSave();
        StepsWhileTheHostLoads();
        StepsAfterTheStoryEnds();
        WaitAfterLoadEndsWhenSettled();
        PickByNameAndOwner();
        StateDumpOnFail();
        CleanupAndVersions();
        CleanupWhilePaused();
        ScenariosAndMetrics();
        ScenarioHeaders();
        SteamMode();
        Tables();
        TableLettersAfterSwappedRejoin();
        Console.WriteLine(failed == 0 ? "BOT ALL PASSED" : "BOT " + failed + " FAILED");
        return failed;
    }

    /// <summary>
    /// Two bots that count as two copies of the game (copy ids 101 and 202). Copy 202 is ticked first, so without
    /// the head start it would always claim the host lock; host.txt names 101 as last run's host.
    /// </summary>
    static void RolesAndNewerRuns()
    {
        string folder = TestTemp.New("bot2");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(auto);
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");

        var g1 = new FakeGame("bot2-1"); var g2 = new FakeGame("bot2-2");
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        var b1 = new TestBot(folder, null, s1, g1, 101);
        var b2 = new TestBot(folder, null, s2, g2, 202);
        Func<string, bool> done = id => File.Exists(Path.Combine(auto, "result-" + id + ".txt"));
        Action<double, Func<bool>> runUntil = (seconds, stop) =>
        {
            for (double t = 0; t < seconds && !stop(); t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(8); }
        };

        // (a) the copy that hosted last time hosts again, run after run
        File.WriteAllText(Path.Combine(auto, "run.txt"), "r1\nH pause\n");
        runUntil(90, () => done("r1"));
        Check(done("r1") && s1.Mode == SessionMode.Host && s2.Mode == SessionMode.Client, "the copy named in host.txt hosts, though the other copy looked first (" + s1.Mode + "/" + s2.Mode + ")");
        s1.Stop(); s2.Stop();
        File.WriteAllText(Path.Combine(auto, "run.txt"), "r2\nH pause\n");
        runUntil(90, () => done("r2"));
        Check(done("r2") && s1.Mode == SessionMode.Host && File.ReadAllText(Path.Combine(auto, "host.txt")).Trim() == "101", "and hosts the next run too, after both left the session (" + s1.Mode + "/" + s2.Mode + ")");

        // (b) a newer id in run.txt replaces a run that is still going
        File.WriteAllText(Path.Combine(auto, "run.txt"), "r3\nwait 600\nH pause\n");
        runUntil(40, () => false);
        Check(!done("r3") && b1.Status.Contains("starting the script"), "a long run is under way (" + b1.Status + ")");
        Check(b1.Running && b2.Running && s2.Mode == SessionMode.Client, "during a run both bots say Running, the host's and the client's (#141) (" + b1.Running + "/" + b2.Running + ", " + s2.Mode + ")");
        File.WriteAllText(Path.Combine(auto, "run.txt"), "r4\nH pause\n");
        runUntil(120, () => done("r4"));
        string[] r3 = done("r3") ? File.ReadAllLines(Path.Combine(auto, "result-r3.txt")) : new string[0];
        string[] r4 = done("r4") ? File.ReadAllLines(Path.Combine(auto, "result-r4.txt")) : new string[0];
        Check(r3.Length > 0 && r3[0].Contains("stopped early"), "the stale run is abandoned when a newer one is waiting (" + (r3.Length > 0 ? r3[0] : "no result") + ")");
        Check(r4.Length > 0 && r4[0].Contains("finished: 1 passed, 0 failed") && s1.Mode == SessionMode.Host, "and the newer run starts and finishes, with the same host (" + (r4.Length > 0 ? r4[0] : "no result; " + b1.Status + " / " + b2.Status) + ")");
        runUntil(20, () => !b1.Running && !b2.Running);
        Check(!b1.Running && !b2.Running, "after the run ended neither bot says Running (" + b1.Running + "/" + b2.Running + ")");

        s1.Stop(); s2.Stop();
    }

    /// <summary>
    /// Fail fast (thread "triage", 2026-12-10; each rule is a q886 failure): a retry whose answer can never turn ok ends at once;
    /// a failure that leaves nothing to run on (the wrong fixture, a missing party member, the game over) skips the rest of its scenario.
    /// </summary>
    static void FailFast()
    {
        string last = null; int rep = 0;
        Check(TestBot.RetryNever("retry 300 C camp-note expect attacked", "fail: 'attacked' is not in: host camping no, line 'Camp is over; loading the host's save'", 1, ref last, ref rep) != null,
            "fail fast: a camp-note wait for an attack gives up when the camp is over (q886 camp-watch, rest-encounter, rng-gens)");
        last = null; rep = 0;
        Check(TestBot.RetryNever("retry 300 C camp-note expect rations", "fail: 'rations' is not in: line 'Camp is over'", 1, ref last, ref rep) != null
            && TestBot.RetryNever("retry 20 C spawn-check", "fail: state none: nothing was spawned on this copy in this area", 1, ref last, ref rep) == null,
            "fail fast: other answers keep retrying");
        last = null; rep = 0;
        Check(TestBot.RetryNever("retry 40 H goto-area X", "fail: not now (combat, a conversation; mode GameOver)", 1, ref last, ref rep) != null, "fail fast: mode GameOver ends a retry at once");
        last = null; rep = 0;
        string got = null;
        for (int i = 1; i <= TestBot.StuckTries + 1 && got == null; i++) got = TestBot.RetryNever("retry 120 H spawn x", "fail: cannot spawn in mode EscMode (" + (i * 2) + " s)", i, ref last, ref rep);
        Check(got != null && got.Contains("EscMode") && rep == TestBot.StuckTries, "fail fast: the same answer in a stuck mode " + TestBot.StuckTries + " tries in a row gives up (" + got + ")");
        last = null; rep = 0;
        bool early = false;
        for (int i = 1; i <= 20; i++) early |= TestBot.RetryNever("retry 120 H spawn x", i % 2 == 0 ? "fail: cannot spawn in mode EscMode" : "fail: cannot spawn in mode Default", i, ref last, ref rep) != null;
        Check(!early, "fail fast: a mode that changes between tries is not stuck");
        Check(TestBot.DeadEnd("retry 120 H fixture-check dlc Varnhold -> fail: fixture does not hold: dlc varnhold (has dlc None)") != null
            && TestBot.DeadEnd("H ability-add Kalikke X off -> fail: no party member 'Kalikke'") != null
            && TestBot.DeadEnd("H kingdom-resolve -> fail: not now (mode GameOver)") != null
            && TestBot.DeadEnd("C attack-log expect-agree 5 -> fail: only 3 attacks paired") == null
            && TestBot.DeadEnd("H dismiss 7 -> fail: no party member 7") == null && TestBot.DeadEnd(null) == null,
            "fail fast: the wrong fixture, a named missing party member and a game over are dead ends; an ordinary failure is not");

        // end to end: a scenario whose second step fails with a dead end skips its other steps, runs its "always" step, and the next scenario is untouched
        string folder = TestTemp.New("botfast");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(Path.Combine(auto, "scenarios"));
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");
        File.WriteAllText(Path.Combine(auto, "scenarios", "f1.txt"), "H fine\nretry 300 H camp-note expect attacked\nH after\nC after\nalways H tidy\n");
        File.WriteAllText(Path.Combine(auto, "scenarios", "f2.txt"), "H fixture-check x\nH after\nC after\nalways H tidy\n");
        File.WriteAllText(Path.Combine(auto, "scenarios", "f3.txt"), "H fine\nH after\n");
        var g1 = new FakeGame("botfast-1"); var g2 = new FakeGame("botfast-2");
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        var b1 = new TestBot(folder, null, s1, g1, 101);
        var b2 = new TestBot(folder, null, s2, g2, 202);
        g1.BotAnswer = w => w[0] == "camp-note" ? "fail: 'attacked' is not in: host camping no, line 'Camp is over; loading the host's save'"
            : w[0] == "fixture-check" ? "fail: fixture does not hold: area X (has area Y)" : null;
        Func<bool> done = () => Directory.GetFiles(auto, "result-scenarios-*.txt").Length > 0;
        float keep = TestBot.ScenarioSettleSeconds; TestBot.ScenarioSettleSeconds = 1;
        double took = 0;
        try
        {
            File.WriteAllText(Path.Combine(auto, "run.txt"), "scenarios: f1, f2, f3\n");
            for (double t = 0; t < 200 && !done(); t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(2); took = t; }
        }
        finally { TestBot.ScenarioSettleSeconds = keep; }
        string[] r = done() ? File.ReadAllLines(Directory.GetFiles(auto, "result-scenarios-*.txt")[0]).Where(l => !l.StartsWith("METRICS")).ToArray() : new string[0];
        string all = string.Join(" | ", r);
        Check(r.Length > 0 && took < 150, "fail fast: the run with a camp wait of 300 s finished in seconds (" + took + " s of bot time; " + (r.Length > 0 ? r[0] : "no result; " + b1.Status) + ")");
        Check(r.Any(l => l.StartsWith("FAIL") && l.Contains("retry 300 H camp-note expect attacked") && l.Contains("gave up early: the camp is over")), "fail fast: the FAIL line says the retry gave up and why (" + all + ")");
        Check(g1.BotDid.Count(d => d == "after") == 2 && g2.BotDid.Count(d => d == "after") == 1, "fail fast: f2's steps after the dead end are not run (host 'after' in f1 and f3 only; client in f1 only) (" + string.Join(",", g1.BotDid.ToArray()) + " / " + string.Join(",", g2.BotDid.ToArray()) + ")");
        Check(r.Any(l => l.StartsWith("SKIP") && l.Contains("[f2:") && l.Contains("not run: the save is not the fixture this scenario needs")), "fail fast: after a wrong fixture the scenario's other steps are skipped with the reason (" + all + ")");
        Check(g1.BotDid.Count(d => d == "tidy") == 2 && g1.BotDid.Contains("fine"), "fail fast: 'always' steps still run, and a later scenario runs as before (" + string.Join(",", g1.BotDid.ToArray()) + ")");
        s1.Stop(); s2.Stop();
    }

    /// <summary>#235: "retry <seconds> H|C <action>" repeats an action until it answers ok or the time is over.</summary>
    static void RetrySteps()
    {
        string folder = TestTemp.New("bot235");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(auto);
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");
        var g1 = new FakeGame("bot235-1"); var g2 = new FakeGame("bot235-2");
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        var b1 = new TestBot(folder, null, s1, g1, 101);
        var b2 = new TestBot(folder, null, s2, g2, 202);
        Func<string, bool> done = id => File.Exists(Path.Combine(auto, "result-" + id + ".txt"));
        Action<double, Func<bool>> runUntil = (seconds, stop) =>
        {
            for (double t = 0; t < seconds && !stop(); t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(8); }
        };
        // spawn-check stands for an action whose answer needs a moment: "waiting" twice on each copy, then "here"
        int hostAsked = 0, clientAsked = 0;
        g1.BotAnswer = w => w[0] == "spawn-check" ? (++hostAsked < 3 ? "fail: state here: still waits on another" : "ok: state here: all") : w[0] == "never" ? "skip: state waiting: not yet" : null;
        g2.BotAnswer = w => w[0] == "spawn-check" ? (++clientAsked < 3 ? "skip: state waiting: paused" : "ok: state here: all") : w[0] == "never" ? "fail: state waiting: not yet" : null;
        File.WriteAllText(Path.Combine(auto, "run.txt"), "y1\nretry 20 C spawn-check\nretry 20 H spawn-check\nexpect-same state\nretry 5 H never\nretry 5 C never\nretry 20 H pause\nH spawn-check\n");
        runUntil(150, () => done("y1"));
        string[] r = done("y1") ? File.ReadAllLines(Path.Combine(auto, "result-y1.txt")).Where(l => !l.StartsWith("METRICS")).ToArray() : new string[0];
        Check(r.Length > 0 && r[0].Contains("finished: 5 passed, 1 failed, 1 skipped"), "#235: a retry step is one step in the result, whatever the number of tries (" + (r.Length > 0 ? r[0] : "no result; " + b1.Status) + ")");
        Check(clientAsked == 3 && hostAsked == 4, "#235: an action is repeated until it answers ok, on the client and on the host (" + clientAsked + ", " + hostAsked + ")");
        Check(r.Any(l => l.StartsWith("PASS") && l.Contains("retry 20 C spawn-check -> ok: state here: all (try 3)")) && r.Any(l => l.StartsWith("PASS") && l.Contains("retry 20 H spawn-check -> ok: state here: all (try 3)")), "#235: only the last answer is recorded, with the number of tries (" + string.Join(" | ", r.Skip(1).Take(2).ToArray()) + ")");
        Check(r.Any(l => l.StartsWith("PASS") && l.Contains("expect-same state") && l.Contains("host 'here', client 'here'")), "#235: expect-same after two retry steps compares their last answers");
        Check(r.Any(l => l.StartsWith("SKIP") && l.Contains("retry 5 H never")) && r.Any(l => l.StartsWith("FAIL") && l.Contains("retry 5 C never -> fail: state waiting: not yet (try ")), "#235: when the time is over the last answer stands, a skip as a skip and a failure as a failure (" + string.Join(" | ", r.Where(l => l.Contains("never")).ToArray()) + ")");
        int hn = g1.BotDid.Count(d => d == "never"), cn = g2.BotDid.Count(d => d == "never");
        Check(hn >= 2 && hn <= 3 && cn >= 2 && cn <= 3, "#235: 5 s of retries every " + TestBot.RetryEverySeconds + " s are two or three tries (" + hn + ", " + cn + ")");
        Check(g1.BotDid.Count(d => d == "pause") == 1 && r.Any(l => l.Contains("retry 20 H pause -> ok: did pause") && !l.Contains("(try")), "#235: an action that answers ok at once runs once");
        s1.Stop(); s2.Stop();
    }

    /// <summary>
    /// q886 rerun (map-catchup, map-hop, skip-catchup): a joined copy's answer with '|' in it (story.map's value) reaches
    /// the host's result whole, and expect-same compares the whole value (TestBot.SplitReply, from PR 901), end to end on two fake copies.
    /// </summary>
    static void PipeInClientAnswer()
    {
        string folder = TestTemp.New("botpipe");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(auto);
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");
        var g1 = new FakeGame("botpipe-1"); var g2 = new FakeGame("botpipe-2");
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        var b1 = new TestBot(folder, null, s1, g1, 101);
        var b2 = new TestBot(folder, null, s2, g2, 202);
        Func<string, bool> done = id => File.Exists(Path.Combine(auto, "result-" + id + ".txt"));
        const string same = "at:Loc#1|revealed:2:aa|opened:2:aa|closed:0:bb";
        g1.BotAnswer = w => w[0] == "map-key" ? "ok: key " + same + " ; switch on" : w[0] == "map-key2" ? "ok: key " + same + " ; switch on" : null;
        g2.BotAnswer = w => w[0] == "map-key" ? "ok: key " + same + " ; switch on" : w[0] == "map-key2" ? "ok: key at:Loc#1|revealed:3:cc|opened:2:aa|closed:0:bb ; switch on" : null;
        File.WriteAllText(Path.Combine(auto, "run.txt"), "p1\nH map-key\nC map-key\nexpect-same key\nH map-key2\nC map-key2\nexpect-same key\n");
        for (double t = 0; t < 120 && !done("p1"); t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(8); }
        string[] r = done("p1") ? File.ReadAllLines(Path.Combine(auto, "result-p1.txt")).Where(l => !l.StartsWith("METRICS")).ToArray() : new string[0];
        Check(r.Any(l => l.StartsWith("PASS") && l.Contains("expect-same key") && l.Contains("client '" + same + "'")),
            "q886: expect-same compares the joined copy's whole value when it holds '|' (" + string.Join(" | ", r.Where(l => l.Contains("expect-same")).ToArray()) + (r.Length == 0 ? "no result; " + b1.Status : "") + ")");
        Check(r.Any(l => l.StartsWith("FAIL") && l.Contains("expect-same key") && l.Contains("client 'at:Loc#1|revealed:3:cc|opened:2:aa|closed:0:bb'")),
            "q886: and a difference after the first '|' still fails");
        s1.Stop(); s2.Stop();
    }

    /// <summary>
    /// Issue #233: in a turn-based fight (the game clock stands still and the game refuses to save) a save for the
    /// others was due the whole time, and the bot held every step 240 s for it. The bot's clock is the real time it
    /// is ticked with; the fake game's clock never moves here.
    /// </summary>
    static void StepsDuringARefusedSave()
    {
        string folder = TestTemp.New("bot233");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(auto);
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");
        var g1 = new FakeGame("bot233-1"); var g2 = new FakeGame("bot233-2");
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        var b1 = new TestBot(folder, null, s1, g1, 101);
        var b2 = new TestBot(folder, null, s2, g2, 202);
        double clock = 0, hours = g1.GameHours;
        Func<string, bool> done = id => File.Exists(Path.Combine(auto, "result-" + id + ".txt"));
        Action<double, Func<bool>> runUntil = (seconds, stop) =>
        {
            for (double t = 0; t < seconds && !stop(); t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); clock += 0.25; TW.Nap(8); }
        };
        File.WriteAllText(Path.Combine(auto, "run.txt"), "f1\nH pause\nwait 2\nH unpause\nC move 0 1 0\nwait 1\nH pause\nexpect-instep 15\nH unpause\n");
        runUntil(90, () => g1.BotDid.Count >= 1);
        Check(s1.Mode == SessionMode.Host && g1.BotDid.Count == 1 && s1.HandoffRefusedSeconds == 0, "#233: a run is under way and no save is due (" + s1.Mode + ", " + g1.BotDid.Count + ")");

        // the fight: the game will not save, its clock stands still, and a save for the others becomes due
        g1.CanSave = false; s1.AutoSendSaves = true; s1.RequestHandoff("test: a fight began");
        double began = clock;
        runUntil(10, () => false);
        Check(s1.HandoffPending && s1.HandoffRefusedSeconds > 0 && s1.HandoffRefusedSeconds < TestBot.SaveRefusedGraceSeconds && g1.BotDid.Count == 1, "#233: a refused save holds the steps for a short grace first (refused " + s1.HandoffRefusedSeconds.ToString("0.0") + " s, host steps " + g1.BotDid.Count + ")");
        runUntil(120, () => done("f1"));
        double took = clock - began;
        string[] r = done("f1") ? File.ReadAllLines(Path.Combine(auto, "result-f1.txt")) : new string[0];
        Check(r.Length > 0 && r[0].Contains("finished: 6 passed, 0 failed"), "#233: with a save due and refused for the whole run, every step still runs (" + (r.Length > 0 ? r[0] : "no result after " + took + " s; " + b1.Status) + ")");
        Check(took < 60, "#233: and the steps keep their usual pace instead of 240 s each (" + took.ToString("0.0") + " s for 5 steps and 3 s of waits)");
        Check(g1.SavesStarted == 0 && g1.GameHours == hours, "#233: all of it with the game clock stopped and no save made (" + g1.SavesStarted + ")");
        Check(g1.Logs.Count(l => l.StartsWith("BOT a save for the others is due but the host's game will not save now")) == 1, "#233: the bot says once that it goes on without the save (" + g1.Logs.Count(l => l.Contains("will not save now (fight")) + ")");

        // the fight ends: the save is made and sent, and that is the wait the bot still honours
        g1.CanSave = true;
        runUntil(30, () => g1.SavesStarted > 0);
        Check(g1.SavesStarted == 1 && s1.HandoffRefusedSeconds == 0, "#233: once the game saves again the due save is made, and nothing counts as refused (" + g1.SavesStarted + ", " + s1.HandoffRefusedSeconds + ")");
        s1.Stop(); s2.Stop();
    }

    /// <summary>
    /// Run 906b q906b019 (epilogue-end, never passed): the story's end (GameOver Won) sends the host's game to the main menu,
    /// where no load brings it back by itself. The bot held its next step 300 s "for the host's loading" and failed the run;
    /// the steps after the end (the checks, then "always H backup-load") never ran. At the menu after the story's end the
    /// steps now go on.
    /// </summary>
    static void StepsAfterTheStoryEnds()
    {
        string folder = TestTemp.New("botwon");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(auto);
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");
        var g1 = new FakeGame("botwon-1"); var g2 = new FakeGame("botwon-2");
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        var b1 = new TestBot(folder, null, s1, g1, 101);
        var b2 = new TestBot(folder, null, s2, g2, 202);
        Func<string, bool> done = id => File.Exists(Path.Combine(auto, "result-" + id + ".txt"));
        Action<double, Func<bool>> runUntil = (seconds, stop) =>
        {
            for (double t = 0; t < seconds && !stop(); t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(2); }
        };
        float keep = TestBot.HostLoadingHoldSeconds;
        TestBot.HostLoadingHoldSeconds = 30;
        try
        {
            File.WriteAllText(Path.Combine(auto, "run.txt"), "w1\nH gameover-run Won\nH story-end\nC story-end\nH backup-load x\n");
            g1.BotAnswer = w => { if (w[0] == "gameover-run") { g1.InGame = false; g1.StoryEnded = true; } return null; };
            runUntil(120, () => done("w1"));
            string[] r = done("w1") ? File.ReadAllLines(Path.Combine(auto, "result-w1.txt")) : new string[0];
            Check(r.Length > 0 && r[0].Contains("finished: 4 passed, 0 failed") && !r.Any(l => l.Contains("out of the game")),
                "q906b019: at the main menu after the story's end the steps go on (no 'out of the game for' failure) (" + (r.Length > 0 ? string.Join(" | ", r.Where(l => !l.StartsWith("METRICS")).ToArray()) : "no result; " + b1.Status) + ")");
            Check(g1.BotDid.Contains("backup-load x") && g2.BotDid.Contains("story-end"), "q906b019: the host's and the joined copy's steps after the end ran");
        }
        finally { TestBot.HostLoadingHoldSeconds = keep; g1.InGame = true; g1.StoryEnded = false; g1.BotAnswer = null; }
        s1.Stop(); s2.Stop();
    }

    /// <summary>
    /// #252: the host's own loading screen (after goto-area, or a save loaded on the host) holds the steps instead of
    /// running them into it; a "wait" does not count down meanwhile; past HostLoadingHoldSeconds the run fails as before.
    /// </summary>
    static void StepsWhileTheHostLoads()
    {
        string folder = TestTemp.New("bot252");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(auto);
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");
        var g1 = new FakeGame("bot252-1"); var g2 = new FakeGame("bot252-2");
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        var b1 = new TestBot(folder, null, s1, g1, 101);
        var b2 = new TestBot(folder, null, s2, g2, 202);
        double clock = 0;
        Func<string, bool> done = id => File.Exists(Path.Combine(auto, "result-" + id + ".txt"));
        Action<double, Func<bool>> runUntil = (seconds, stop) =>
        {
            for (double t = 0; t < seconds && !stop(); t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); clock += 0.25; TW.Nap(2); }
        };
        File.WriteAllText(Path.Combine(auto, "run.txt"), "h1\nH pause\nwait 20\nH unpause\nC move 0 1 0\n");
        runUntil(90, () => g1.BotDid.Count >= 1);
        Check(s1.Mode == SessionMode.Host && g1.BotDid.Count == 1, "#252: a run is under way on the host (" + s1.Mode + ", " + g1.BotDid.Count + ")");

        // the host goes into a 90 s loading screen right after its step
        g1.InGame = false;
        runUntil(90, () => false);
        Check(g1.BotDid.Count == 1 && g2.BotDid.Count == 0 && !done("h1"), "#252: no step runs while the host is out of the game for 90 s, and the run is not ended (host " + g1.BotDid.Count + ", client " + g2.BotDid.Count + ")");
        Check(g1.Logs.Count(l => l.StartsWith("BOT holding step") && l.Contains("the host is loading")) == 1, "#252: the bot says once that it holds the steps for the host's loading");
        g1.InGame = true;
        double back = clock;
        runUntil(60, () => g1.BotDid.Count >= 2);
        double after = clock - back;
        Check(g1.BotDid.Count == 2 && after >= 15, "#252: the wait counts only after the host is back in the game (next step " + after.ToString("0.0") + " s after)");
        runUntil(60, () => done("h1"));
        string[] r = done("h1") ? File.ReadAllLines(Path.Combine(auto, "result-h1.txt")) : new string[0];
        Check(r.Length > 0 && r[0].Contains("finished: 3 passed, 0 failed") && !r.Any(l => l.Contains("out of the game")), "#252: every step passes, no out-of-the-game failure (" + (r.Length > 0 ? r[0] : "no result; " + b1.Status) + ")");

        // past the limit the run still fails and ends
        float keep = TestBot.HostLoadingHoldSeconds;
        TestBot.HostLoadingHoldSeconds = 30;
        try
        {
            File.WriteAllText(Path.Combine(auto, "run.txt"), "h2\nH pause\nwait 1\nH unpause\n");
            int before = g1.BotDid.Count;
            runUntil(90, () => g1.BotDid.Count > before);
            g1.InGame = false;
            runUntil(60, () => done("h2"));
            string[] r2 = done("h2") ? File.ReadAllLines(Path.Combine(auto, "result-h2.txt")) : new string[0];
            Check(r2.Any(l => l.StartsWith("FAIL") && l.Contains("out of the game for 30 s")), "#252: a host out of the game past the limit fails the run (" + string.Join(" | ", r2.Where(l => !l.StartsWith("METRICS")).ToArray()) + ")");
        }
        finally { TestBot.HostLoadingHoldSeconds = keep; g1.InGame = true; }
        s1.Stop(); s2.Stop();
    }

    /// <summary>
    /// Speed (2026-12-09): a "wait N" right after a host step that loads a save ends once every copy is back in step
    /// (QuickSettle); any other wait, and every wait with autotest/fullwaits.txt, still runs its full length.
    /// </summary>
    static void WaitAfterLoadEndsWhenSettled()
    {
        string folder = TestTemp.New("botsettle");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(auto);
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");
        var g1 = new FakeGame("botsettle-1"); var g2 = new FakeGame("botsettle-2");
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        var b1 = new TestBot(folder, null, s1, g1, 101);
        var b2 = new TestBot(folder, null, s2, g2, 202);
        double clock = 0;
        Func<string, bool> done = id => File.Exists(Path.Combine(auto, "result-" + id + ".txt"));
        Action<double, Func<bool>> runUntil = (seconds, stop) =>
        {
            for (double t = 0; t < seconds && !stop(); t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); clock += 0.25; TW.Nap(2); }
        };
        try
        {
            // a load step, then a wait of 60: the host is loading for 6 s, then every copy is in step
            g1.BotAnswer = w => { if (w[0] == "backup-load") g1.InGame = false; return null; };
            File.WriteAllText(Path.Combine(auto, "run.txt"), "q1\nH backup-load x\nwait 60\nH unpause\nwait 30\nH pause\n");
            runUntil(90, () => g1.BotDid.Contains("backup-load x"));
            double loadAt = clock;
            runUntil(6, () => false);
            g1.InGame = true;
            runUntil(90, () => g1.BotDid.Contains("unpause"));
            double settled = clock - loadAt;
            Check(g1.BotDid.Contains("unpause") && settled >= TestBot.SettleMinSeconds && settled < 30, "settle: a wait 60 after backup-load ends once every copy is in step (next step " + settled.ToString("0.0") + " s after the load)");
            Check(g1.Logs.Any(l => l.Contains("wait 60 after backup-load ended after")), "settle: the bot says that the wait ended early");
            double unpauseAt = clock;
            runUntil(90, () => g1.BotDid.Contains("pause"));
            Check(clock - unpauseAt >= 29, "settle: a wait after any other step runs its full length (" + (clock - unpauseAt).ToString("0.0") + " s)");
            runUntil(30, () => done("q1"));
            string[] r = done("q1") ? File.ReadAllLines(Path.Combine(auto, "result-q1.txt")) : new string[0];
            Check(r.Length > 0 && r[0].Contains("finished: 3 passed, 0 failed"), "settle: the run passes (" + (r.Length > 0 ? r[0] : "no result; " + b1.Status) + ")");

            // with fullwaits.txt the wait after the load is the full 20 s
            File.WriteAllText(Path.Combine(auto, TestBot.FullWaitsFile), "");
            File.WriteAllText(Path.Combine(auto, "run.txt"), "q2\nalways H backup-load y\nwait 20\nH unpause\n");
            int before = g1.BotDid.Count;
            runUntil(90, () => g1.BotDid.Contains("backup-load y"));
            double at2 = clock;
            g1.InGame = true;
            runUntil(90, () => g1.BotDid.Count > before + 1);
            Check(clock - at2 >= 19, "settle: with " + TestBot.FullWaitsFile + " the wait after a load runs its full length (" + (clock - at2).ToString("0.0") + " s)");
        }
        finally { g1.BotAnswer = null; g1.InGame = true; }
        s1.Stop(); s2.Stop();
    }

    /// <summary>
    /// Thread "savemodel": at the end of a scenario that failed, every copy runs "state-dump" with the same tag (run and
    /// scenario), so tools/savemodel can compare the copies' states with the mod's statehash code; a passing scenario
    /// leaves none.
    /// </summary>
    static void StateDumpOnFail()
    {
        string folder = TestTemp.New("botdump");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(Path.Combine(auto, "scenarios"));
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");
        File.WriteAllText(Path.Combine(auto, "scenarios", "dumpbad.txt"), "H bogus\nC fine\n");
        File.WriteAllText(Path.Combine(auto, "scenarios", "dumpgood.txt"), "H fine\nC fine\n");
        var g1 = new FakeGame("botdump-1"); var g2 = new FakeGame("botdump-2");
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        var b1 = new TestBot(folder, null, s1, g1, 101);
        var b2 = new TestBot(folder, null, s2, g2, 202);
        Func<bool> done = () => Directory.GetFiles(auto, "result-scenarios-*.txt").Length > 0;
        float keep = TestBot.ScenarioSettleSeconds; TestBot.ScenarioSettleSeconds = 1;
        try
        {
            File.WriteAllText(Path.Combine(auto, "run.txt"), "scenarios: dumpbad, dumpgood\n");
            for (double t = 0; t < 200 && !done(); t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(2); }
            for (int i = 0; i < 20; i++) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(2); }
        }
        finally { TestBot.ScenarioSettleSeconds = keep; }
        Func<FakeGame, List<string>> dumps = g => g.BotDid.Where(d => d.StartsWith("state-dump ")).ToList();
        Check(done(), "savemodel: the run with a failing scenario finished");
        Check(dumps(g1).Count == 1 && dumps(g1)[0].EndsWith("-dumpbad"), "savemodel: the host dumps its state once, after the failing scenario (" + string.Join(", ", dumps(g1).ToArray()) + ")");
        Check(dumps(g2).Count == 1 && dumps(g2).SequenceEqual(dumps(g1)), "savemodel: the joined copy dumps under the same tag (" + string.Join(", ", dumps(g2).ToArray()) + ")");
        Check(TestBot.StateDumpTag("scenarios-3", "a b/c") == "scenarios-3-a-b-c", "savemodel: a dump tag keeps letters, digits and '-' only");
        s1.Stop(); s2.Stop();
    }

    /// <summary>
    /// #253/#245: "pick" chooses a party member by name or by who controls it, {name} and {name.owner} fill later lines of
    /// the same scenario only, and an "always" line (the give-back) runs even when a step skipped the rest.
    /// </summary>
    static void PickByNameAndOwner()
    {
        string folder = TestTemp.New("bot253");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(Path.Combine(auto, "scenarios"));
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");
        File.WriteAllText(Path.Combine(auto, "scenarios", "p1.txt"), "H pick caster Linzi|1\nH assign {caster} C\nwait 1\nC spellmark {caster}\nC named {caster.name}\nC nothing\nH pause\nalways H assign {caster} {caster.owner}\n");
        File.WriteAllText(Path.Combine(auto, "scenarios", "p2.txt"), "H pick hosts Nobody owned H\nC drink {hosts}\nalways H assign {hosts} {hosts.owner}\n");
        File.WriteAllText(Path.Combine(auto, "scenarios", "p3.txt"), "C spellmark {caster}\n");
        File.WriteAllText(Path.Combine(auto, "scenarios", "p4.txt"), "H assign 0 C\nwait 1\nH pick mine any owned C\nH pick hosts any owned H\nC drink {hosts}\nC drink {mine}\n");
        // PC rerun round 4 (buffparams, roundsave, timed-buff-clock): "caster" passes over a member the game says may not cast
        File.WriteAllText(Path.Combine(auto, "scenarios", "p5.txt"), "H pick c 1|any owned H caster\nC drink {c}\nH pick d 1 owned H caster\nC drink {d}\n");
        // PC rerun round 4 (ch1-oleg-defence-4): a scenario takes every member back first ("assign all H"), whatever the one before left
        File.WriteAllText(Path.Combine(auto, "scenarios", "p6.txt"), "H assign all H\nH pick first 0 owned H\nC eat {first}\n");
        // Hollow-pass round 2026-12-16 (candle-puzzle): "H pick {hosts} candle" with {hosts} = 2 is the object pick, the game part's
        File.WriteAllText(Path.Combine(auto, "scenarios", "p7.txt"), "H pick hosts 1 owned H\nH pick {hosts} candle 120\nC nothing7\n");
        var g1 = new FakeGame("bot253-1"); var g2 = new FakeGame("bot253-2");
        g1.BotAnswer = w => w[0] == "cast-blocked" && w.Length > 1 && w[1] == "1" ? "yes: Amiri: has a toggle that forbids spells (StandartRageActivateableAbility)" : null;
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        var b1 = new TestBot(folder, null, s1, g1, 101);
        var b2 = new TestBot(folder, null, s2, g2, 202);
        Func<bool> done = () => Directory.GetFiles(auto, "result-scenarios-*.txt").Length > 0;
        float keep = TestBot.ScenarioSettleSeconds; TestBot.ScenarioSettleSeconds = 1;
        try
        {
            File.WriteAllText(Path.Combine(auto, "run.txt"), "scenarios: p1, p2, p3, p4, p5, p6, p7\n");
            for (double t = 0; t < 200 && !done(); t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(2); }
        }
        finally { TestBot.ScenarioSettleSeconds = keep; }
        string[] r = done() ? File.ReadAllLines(Directory.GetFiles(auto, "result-scenarios-*.txt")[0]).Where(l => !l.StartsWith("METRICS")).ToArray() : new string[0];
        string all = string.Join(" | ", r);
        Check(s1.Mode == SessionMode.Host && r.Length > 0, "#253: the run with picks finished (" + (r.Length > 0 ? r[0] : "no result; " + b1.Status) + ")");
        Check(r.Any(l => l.StartsWith("PASS") && l.Contains("pick caster Linzi|1 -> ok: {caster} = 2 (Linzi")) && r.Any(l => l.StartsWith("PASS") && l.Contains("assign 2 C")),
            "#253: pick finds a member by name and the next line gets its index (" + all + ")");
        Check(g2.BotDid.Contains("named Linzi"), "run B: {name.name} is the picked member's name, which still finds it after it left the party (" + string.Join(", ", g2.BotDid.ToArray()) + ")");
        Check(g2.BotDid.Contains("spellmark 2") && g2.BotDid.Contains("nothing") && !g1.BotDid.Contains("pause"), "#253: client lines are filled before they are sent; a skip skips the rest (" + string.Join(", ", g2.BotDid.ToArray()) + ")");
        Check(r.Any(l => l.StartsWith("PASS") && l.Contains("assign 2 H")) && s1.OwnerOf("u-linzi") == Session.HostId, "#253: the always line gives the member back to its owner after the skip");
        Check(r.Any(l => l.Contains("pick hosts Nobody owned H -> skip: no party member like 'Nobody' controlled by the host")) && !g2.BotDid.Any(d => d.StartsWith("drink {")) && !r.Any(l => l.StartsWith("FAIL")),
            "#253: a pick that finds nobody skips its scenario, and an always line with nothing picked is left out, not failed");
        Check(g2.BotDid.Contains("spellmark {caster}"), "#253: a picked name holds only in its own scenario");
        Check(g2.BotDid.Contains("drink 1") && g2.BotDid.Contains("drink 0"), "#245: pick ... owned H|C chooses by who controls the member, not by index (" + string.Join(", ", g2.BotDid.ToArray()) + ")");
        Check(g2.BotDid.Contains("drink 2") && r.Any(l => l.StartsWith("PASS") && l.Contains("pick c 1|any owned H caster -> ok: {c} = 2 (Linzi")),
            "PC rerun round 4: 'caster' passes over the member the game says may not cast (Amiri) while another fits (" + all + ")");
        Check(r.Any(l => l.StartsWith("PASS") && l.Contains("pick d 1 owned H caster -> ok: {d} = 1 (Amiri") && l.Contains("may not cast: yes: Amiri")),
            "PC rerun round 4: with no other member the old choice stands and the pick says why it may not cast");
        Check(r.Any(l => l.StartsWith("PASS") && l.Contains("H assign all H -> ok: all 6 party member(s) are the host's; handed back: Baron")) && g2.BotDid.Contains("eat 0") && s1.OwnerOf("u-main") == Session.HostId,
            "PC rerun round 4: 'assign all H' gives back what the scenario before left with a joined player, so 'owned H' finds the main character (" + all + ")");
        Check(g1.BotDid.Contains("pick 1 candle 120") && g2.BotDid.Contains("nothing7") && !r.Any(l => l.Contains("no party member like 'candle'")),
            "hollow-pass round 2026-12-16: 'H pick <index> <object>' goes to the game's object pick, not the variable pick (candle-puzzle) (" + all + ")");
        Check(TestBot.IsObjectPick(new[] { "pick", "2", "candle" }) && !TestBot.IsObjectPick(new[] { "pick", "mine", "0" }) && !TestBot.IsObjectPick(new[] { "pick", "x2", "Linzi|1" }) && !TestBot.IsObjectPick(new[] { "pick", "2" }),
            "only a number in the name's place makes a pick the object pick");
        s1.Stop(); s2.Stop();
    }

    /// <summary>
    /// #450: a cleanup that killed something while the game is paused unpauses it until the deaths are applied and sent
    /// (at least Botcleanup.SettleMinSeconds, until "bot-cleanup-waiting" says 0, at most SettleMaxSeconds), then
    /// pauses again; and the joined copy's rule for setting a host kill dead at once while paused (src/Pausedeath.cs).
    /// </summary>
    static void CleanupWhilePaused()
    {
        // ---- rules
        Check(Botcleanup.Killed("ok: killed 2 (A, B); fight ended (game is paused)") == 2 && Botcleanup.Killed("ok: killed 0; no fight") == 0
            && Botcleanup.Killed("fail: still loading") == 0 && Botcleanup.Killed(null) == 0, "#450: the number of kills is read from the game's answer");
        Check(Botcleanup.Killed("ok: killed 0, 17 killed earlier still waiting for the game to apply the death; no fight") == 17
            && Botcleanup.Killed("ok: killed 2 (A, B), 1 already gone, 3 killed earlier still waiting for the game to apply the death; fight ended") == 5,
            "run A: a cleanup also waits for earlier kills whose death the game has not applied");
        Check(Botcleanup.Waiting("ok: 3 of 4 deaths not applied yet") == 3 && Botcleanup.Waiting("ok: did bot-cleanup-waiting") == 0 && Botcleanup.Waiting("fail: x") == 0,
            "#450: deaths not applied yet; an older game build that does not know the question counts as none");
        bool failed;
        Check(Botcleanup.Settle(0.5, 0, true, out failed) == null && Botcleanup.Settle(Botcleanup.SettleMinSeconds - 0.1, 0, true, out failed) == null,
            "#450: the cleanup waits at least the minimum even when the host's game applied the deaths at once (the joined copy needs two corrections)");
        Check(Botcleanup.Settle(Botcleanup.SettleMinSeconds + 1, 2, true, out failed) == null, "#450: deaths not applied yet keep it waiting past the minimum");
        string done = Botcleanup.Settle(Botcleanup.SettleMinSeconds, 0, true, out failed);
        Check(done != null && !failed && done.Contains("unpaused 2.0 s") && done.Contains("paused again"), "#450: done after the minimum with nothing waiting (" + done + ")");
        string late = Botcleanup.Settle(Botcleanup.SettleMaxSeconds, 1, true, out failed);
        Check(late != null && failed && late.Contains("1 deaths still not applied"), "#450: past the maximum the cleanup fails and says how many are left (" + late + ")");
        string run = Botcleanup.Settle(Botcleanup.SettleMinSeconds, 0, false, out failed);
        Check(run != null && run.StartsWith("; waited") && !run.Contains("paused again"), "#450: a game that was running is only waited for, not paused (" + run + ")");
        Check(Botcleanup.WithSettle("ok: killed 1", "; x", true) == "fail: killed 1; x" && Botcleanup.WithSettle("ok: killed 1", "; x", false) == "ok: killed 1; x", "#450: a failed settle fails the step");
        Check(FeatureSwitches.All.Any(f => f.Name == FeatureSwitches.PauseDeath && f.On && !f.OptIn), "#450: switch pausedeath is there and on by default");

        // ---- in a run: paused cleanup lets the game run, then pauses again
        string folder = TestTemp.New("bot450");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(Path.Combine(auto, "scenarios"));
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");
        var g1 = new FakeGame("bot450-1"); var g2 = new FakeGame("bot450-2");
        int asked = 0, cleanups = 0; var pausedWhenAsked = new List<bool>();
        g1.BotAnswer = w =>
        {
            if (w[0] == "pause") { g1.Paused = true; return "ok: paused"; }
            if (w[0] == "bot-cleanup") return ++cleanups == 1 && g1.Paused ? "ok: killed 1 (Enemy); fight ended (game is paused)" : "ok: killed 0; no fight";
            if (w[0] != "bot-cleanup-waiting") return null;
            pausedWhenAsked.Add(g1.Paused);
            return "ok: " + (++asked < 4 ? 1 : 0) + " of 1 deaths not applied yet";
        };
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        var b1 = new TestBot(folder, null, s1, g1, 101);
        var b2 = new TestBot(folder, null, s2, g2, 202);
        Func<string, string[]> result = id => { var f = Directory.GetFiles(auto, "result-" + id + "*.txt"); return f.Length > 0 ? File.ReadAllLines(f[0]).Where(l => !l.StartsWith("METRICS")).ToArray() : new string[0]; };
        float keep = TestBot.ScenarioSettleSeconds; TestBot.ScenarioSettleSeconds = 1;
        try
        {
            File.WriteAllText(Path.Combine(auto, "run.txt"), "p450\nH pause\nH cleanup fight\nH cleanup fight\n");
            for (double t = 0; t < 200 && result("p450").Length == 0; t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(2); }
            string[] r = result("p450");
            string all = string.Join(" | ", r);
            Check(r.Any(l => l.StartsWith("PASS") && l.Contains("H cleanup fight -> ok: killed 1 (Enemy); fight ended (game is paused); unpaused") && l.Contains("paused again")),
                "#450: a cleanup that killed while paused answers after letting the game run, and says so (" + all + ")");
            Check(asked >= 4 && pausedWhenAsked.Count > 0 && pausedWhenAsked.All(p => !p), "#450: the game ran while the cleanup waited for the deaths (" + asked + " looks)");
            Check(g1.Paused, "#450: the game is paused again after the cleanup, as it was");
            Check(r.Any(l => l.StartsWith("PASS") && l.Contains("H cleanup fight -> ok: killed 0; no fight") && !l.Contains("unpaused")), "#450: a cleanup that killed nothing answers at once");
        }
        finally { TestBot.ScenarioSettleSeconds = keep; s1.Stop(); s2.Stop(); }

        // ---- run A on 0.9.4 (crowd-delta): a game that was running when the cleanup killed, and pauses itself during
        // the settle, is unpaused again; a settle that runs out names its last look.
        folder = TestTemp.New("bot450b");
        auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(Path.Combine(auto, "scenarios"));
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");
        g1 = new FakeGame("bot450b-1"); g2 = new FakeGame("bot450b-2");
        int looks = 0; var pausedAtLook = new List<bool>();
        g1.BotAnswer = w =>
        {
            if (w[0] == "bot-cleanup") return "ok: killed 2 (A, B); fight ended";
            if (w[0] != "bot-cleanup-waiting") return null;
            pausedAtLook.Add(g1.Paused);
            looks++;
            if (looks == 2) g1.Paused = true;   // an auto-pause during the settle
            return "ok: 2 of 2 deaths not applied yet" + (g1.Paused ? " (paused)" : "");
        };
        s1 = new Session(g1); s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        b1 = new TestBot(folder, null, s1, g1, 101);
        b2 = new TestBot(folder, null, s2, g2, 202);
        keep = TestBot.ScenarioSettleSeconds; TestBot.ScenarioSettleSeconds = 1;
        double keepMax = Botcleanup.SettleMaxSeconds; Botcleanup.SettleMaxSeconds = 4;
        try
        {
            File.WriteAllText(Path.Combine(auto, "run.txt"), "p450b\nH cleanup fight\n");
            for (double t = 0; t < 200 && result("p450b").Length == 0; t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(2); }
            string[] r = result("p450b");
            string all = string.Join(" | ", r);
            Check(pausedAtLook.Count >= 3 && pausedAtLook[1] == false && pausedAtLook.Skip(2).Any(p => !p) && !g1.Paused,
                "run A: a game that pauses itself while a cleanup waits for its deaths is unpaused again, and left running as it was (" + string.Join(",", pausedAtLook.Select(p => p ? "P" : "r").ToArray()) + ")");
            Check(r.Any(l => l.StartsWith("FAIL") && l.Contains("deaths still not applied") && l.Contains("last look: ok: 2 of 2") && l.Contains("unpaused 1 time(s) meanwhile")),
                "run A: a settle that runs out names its last look and how often it unpaused (" + all + ")");
        }
        finally { TestBot.ScenarioSettleSeconds = keep; Botcleanup.SettleMaxSeconds = keepMax; s1.Stop(); s2.Stop(); }
    }

    /// <summary>
    /// #427: the "cleanup" step (game part asked, members given back to their owners at the steps' start), "pick ...
    /// not-main", "expect-paused-by none" against an unpause line, both copies' builds on the result's first line, and
    /// a run refused for an old DLL or two different builds.
    /// </summary>
    static void CleanupAndVersions()
    {
        // ---- rules (src/Botcleanup.cs)
        var now = new List<KeyValuePair<string, int>> { new KeyValuePair<string, int>("a", 2), new KeyValuePair<string, int>("b", 2), new KeyValuePair<string, int>("c", 1), new KeyValuePair<string, int>("d", 3) };
        var start = new Dictionary<string, int> { { "a", 1 }, { "b", 2 }, { "c", 1 }, { "d", 3 } };
        var back = Botcleanup.GiveBack(now, start, new HashSet<int> { 1, 2 }, 1);
        Check(back.Count == 2 && back["a"] == 1 && back["d"] == 1 && !back.ContainsKey("b") && !back.ContainsKey("c"),
            "#427: cleanup gives a member back to its owner at the start, keeps one that is there, and gives one whose owner left to the host (" + string.Join(", ", back.Select(kv => kv.Key + "=" + kv.Value).ToArray()) + ")");
        var none = Botcleanup.GiveBack(now, null, new HashSet<int> { 1, 2, 3 }, 1);
        Check(none.Count == 3 && none.Values.All(v => v == 1), "#427: without a start list every member goes to the host");
        Check(Botcleanup.EndCombat(true, 0) && !Botcleanup.EndCombat(true, 1) && !Botcleanup.EndCombat(false, 0), "#427: the fight is ended only when the party is in it and no enemy is left");
        bool fight;
        Check(Botcleanup.ParseWords(new[] { "cleanup" }, out fight) == null && !fight && Botcleanup.ParseWords(new[] { "cleanup", "fight" }, out fight) == null && fight
            && Botcleanup.ParseWords(new[] { "cleanup", "bogus" }, out fight).StartsWith("fail"), "#427: cleanup takes 'fight' and nothing else");
        Check(Botcleanup.Answer("fail: unknown action 'bot-cleanup'", 0, null, false).StartsWith("ok: the game part is not in this build")
            && Botcleanup.Answer("fail: still loading", 1, new[] { "x to H" }, false).StartsWith("fail: still loading; gave back 1 (x to H)")
            && Botcleanup.Answer("ok: killed 2", 0, null, true) == "ok: killed 2", "#427: the cleanup's answer: an older game build is no failure, the game's failure is");
        Botcleanup.Copy h = Botcleanup.Parse(Botcleanup.Describe("0.8.8", 17, false)), c = Botcleanup.Parse(Botcleanup.Describe("0.8.8", 17, false));
        Check(h.Known && h.Mod == "0.8.8" && h.Protocol == 17 && !h.DllChanged && Botcleanup.VersionRefusal(h, c) == null, "#427: two copies of one build may run");
        Check(Botcleanup.VersionRefusal(h, Botcleanup.Parse(Botcleanup.Describe("0.8.7", 17, false))) != null && Botcleanup.VersionRefusal(h, Botcleanup.Parse(Botcleanup.Describe("0.8.8", 16, false))) != null,
            "#427: another mod version or protocol on the joined copy refuses the run");
        Check(Botcleanup.VersionRefusal(h, Botcleanup.Parse("")) != null && Botcleanup.VersionRefusal(Botcleanup.Parse(Botcleanup.Describe("0.8.8", 17, true)), c).Contains("host")
            && Botcleanup.VersionRefusal(h, Botcleanup.Parse(Botcleanup.Describe("0.8.8", 17, true))).Contains("joined copy runs an older DLL"),
            "#427: a joined copy that does not say its build, or a copy on an older DLL than the one on disk, refuses the run");
        Check(Botcleanup.VersionLine(h, c) == " | host 0.8.8 (protocol 17); client 0.8.8 (protocol 17)" && Botcleanup.VersionLine(h, null).EndsWith("client (not joined)"), "#427: the version words of the result's first line (" + Botcleanup.VersionLine(h, c) + ")");
        // ---- expect-paused-by (AutoPauseNotes.Expect)
        Check(AutoPauseNotes.Expect("", "none", false).StartsWith("ok") && AutoPauseNotes.Expect("Unpaused by P2", "none", false).StartsWith("ok")
            && AutoPauseNotes.Expect("Paused by P2", "none", false).StartsWith("fail") && AutoPauseNotes.Expect("Paused by P2's auto-pause (Valerie)", "none", false).StartsWith("fail"),
            "#427: expect-paused-by none passes on no line and on an unpause line, fails on a pause line");
        Check(AutoPauseNotes.Expect("Paused by P2", "P2", false).StartsWith("ok") && AutoPauseNotes.Expect("Paused by P2's auto-pause", "P2", true).StartsWith("ok")
            && AutoPauseNotes.Expect("Paused by P2", "P2", true).StartsWith("fail") && AutoPauseNotes.Expect("Paused by P3", "P2", false).StartsWith("fail"),
            "#427: expect-paused-by <name> [auto] as before");

        // ---- in a run: cleanup gives back, pick not-main, the version line
        string folder = TestTemp.New("bot427");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(Path.Combine(auto, "scenarios"));
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");
        File.WriteAllText(Path.Combine(auto, "scenarios", "c1.txt"), "H pick fallen any owned H not-main\nH assign {fallen} C\nH assign 0 C\nH cleanup fight\nalways H cleanup\n");
        var g1 = new FakeGame("bot427-1"); var g2 = new FakeGame("bot427-2");
        g1.BotAnswer = w => w[0] == "main-character" ? "ok: u-main Baron" : w[0] == "bot-cleanup" ? "ok: killed 1 (Enemy); fight ended" : null;
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        var b1 = new TestBot(folder, null, s1, g1, 101);
        var b2 = new TestBot(folder, null, s2, g2, 202);
        Func<string, string[]> result = id => { var f = Directory.GetFiles(auto, "result-" + id + "*.txt"); return f.Length > 0 ? File.ReadAllLines(f[0]).Where(l => !l.StartsWith("METRICS")).ToArray() : new string[0]; };
        Action<string, double> runUntil = (id, seconds) => { for (double t = 0; t < seconds && result(id).Length == 0; t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(2); } };
        float keep = TestBot.ScenarioSettleSeconds; TestBot.ScenarioSettleSeconds = 1;
        try
        {
            File.WriteAllText(Path.Combine(auto, "run.txt"), "scenarios: c1\n");
            runUntil("scenarios-", 200);
            string[] r = result("scenarios-");
            string all = string.Join(" | ", r);
            Check(r.Length > 0 && r[0].Contains("finished") && r[0].Contains(" | host 0.9.0 (protocol " + Protocol.Version + "); client 0.9.0 (protocol " + Protocol.Version + ")"),
                "#427: the result's first line names both copies' mod version and protocol (" + (r.Length > 0 ? r[0] : "no result; " + b1.Status) + ")");
            Check(r.Any(l => l.StartsWith("PASS") && l.Contains("pick fallen any owned H not-main -> ok: {fallen} = 1 (Amiri")),
                "#427: pick ... not-main passes over the main character while another host member fits (" + all + ")");
            Check(g1.BotDid.Contains("bot-cleanup fight") && g1.BotDid.Contains("bot-cleanup") && r.Any(l => l.StartsWith("PASS") && l.Contains("H cleanup -> ok: killed 1 (Enemy); fight ended; gave back 2")),
                "#427: cleanup asks the host's game, then gives both members back (" + all + ")");
            Check(s1.OwnerOf("u-main") == Session.HostId && s1.OwnerOf("u-amiri") == Session.HostId, "#427: after the cleanup every member is the host's again, as at the start");
            Check(r.Any(l => l.StartsWith("PASS") && l.Contains("H cleanup fight -> ok: killed 1 (Enemy); fight ended")) && !r.Any(l => l.Contains("cleanup fight -> ok") && l.Contains("gave back")),
                "#427: cleanup fight gives nobody back");

            // the main character alone fits: taken all the same
            File.WriteAllText(Path.Combine(auto, "scenarios", "c2.txt"), "H pick fallen Baron owned H not-main\n");
            File.WriteAllText(Path.Combine(auto, "run.txt"), "c2run\nscenarios: c2\n");
            File.SetLastWriteTimeUtc(Path.Combine(auto, "run.txt"), DateTime.UtcNow);
            runUntil("c2run", 120);
            string[] r2 = result("c2run");
            Check(r2.Any(l => l.StartsWith("PASS") && l.Contains("{fallen} = 0 (Baron")), "#427: not-main still takes the main character when nobody else fits (" + string.Join(" | ", r2) + ")");

            // two different builds: the run is refused with one line (a joined copy changed under the session: the session
            // itself refuses a new join of another version unless the host allows it)
            for (double t = 0; t < 30 && (b1.Running || b2.Running); t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(2); }
            s1.AllowOtherModVersions = true;
            g2.ModVersion = "0.8.7";
            File.WriteAllText(Path.Combine(auto, "run.txt"), "c3run\nH pause\n");
            runUntil("c3run", 120);
            string[] r3 = result("c3run");
            Check(r3.Length > 0 && r3[0].Contains("stopped early: 0 passed, 1 failed") && r3.Any(l => l.StartsWith("FAIL") && l.Contains("run refused: the two copies run different builds")) && !g1.BotDid.Contains("pause"),
                "#427: two different builds refuse the run before any step (" + string.Join(" | ", r3) + ")");
            g2.ModVersion = g1.ModVersion;
        }
        finally { TestBot.ScenarioSettleSeconds = keep; s1.Stop(); s2.Stop(); }

        // a copy whose DLL on disk changed after it loaded (no reload possible): the run is refused
        string folder2 = TestTemp.New("bot427dll");
        string auto2 = Path.Combine(folder2, "autotest");
        Directory.CreateDirectory(auto2);
        File.WriteAllText(Path.Combine(auto2, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto2, "host.txt"), "101");
        File.WriteAllText(Path.Combine(folder2, "KingmakerCoop.dll"), "old");
        var h1 = new FakeGame("bot427d-1"); var h2 = new FakeGame("bot427d-2");
        var t1 = new Session(h1); var t2 = new Session(h2);
        t1.AutoSendSaves = false; t2.AutoSendSaves = false;
        var c1 = new TestBot(folder2, null, t1, h1, 101);
        var c2 = new TestBot(folder2, null, t2, h2, 202);
        File.WriteAllText(Path.Combine(folder2, "KingmakerCoop.dll"), "new build");
        File.SetLastWriteTimeUtc(Path.Combine(folder2, "KingmakerCoop.dll"), DateTime.UtcNow.AddMinutes(-1));
        Check(c1.DllChanged && c2.DllChanged, "#427: each bot sees that the DLL on disk is not the one it runs");
        File.WriteAllText(Path.Combine(auto2, "run.txt"), "d1\nH pause\n");
        string rf = Path.Combine(auto2, "result-d1.txt");
        for (double t = 0; t < 120 && !File.Exists(rf); t += 0.25) { t2.Update(0.25f); t1.Update(0.25f); c2.Tick(0.25f); c1.Tick(0.25f); TW.Nap(2); }
        string[] rd = File.Exists(rf) ? File.ReadAllLines(rf) : new string[0];
        Check(rd.Any(l => l.StartsWith("FAIL") && l.Contains("run refused: the host's copy runs an older DLL than the one on disk")) && rd[0].Contains("with a newer DLL on disk") && !h1.BotDid.Contains("pause"),
            "#427: a copy on an older DLL than the one on disk refuses the run and the first line says so (" + string.Join(" | ", rd.Where(l => !l.StartsWith("METRICS")).ToArray()) + ")");
        t1.Stop(); t2.Stop();
    }

    static double MetricValue(string line, string key)
    {
        foreach (string part in line.Split(' '))
            if (part.StartsWith(key + "=")) { double v; if (double.TryParse(part.Substring(key.Length + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) return v; }
        return double.NaN;
    }

    /// <summary>
    /// Issue #54: feature switches that no scenario in tests/scenarios exercises yet, each with why. A switch must be
    /// named in some scenario's "# features:" line or stand here; a name here that a scenario now covers must go.
    /// (A name that is not a switch in this build is ignored: a switch from a branch not merged yet.)
    /// </summary>
    static readonly Dictionary<string, string> NoScenarioYet = new Dictionary<string, string>
    {
        { "charlistguard", "acts only inside the game's own teardown and set-up on a load (the party lists read while a player or unit is half there); no bot step can aim at it, so the soak shows it by guard.charlists and the absence of UpdateCharacterLists/AddCharacterToLists errors" },
        { "obstacleguard", "acts only inside the game's own teardown on a load (a contact group of 3 or more standing units whose data is disposed before their agents are disabled); no bot step can aim at it, so the soak shows it by guard.obstacles and the absence of TryConnectUnits errors" },
        { "savekeep", "acts only when the game's own save thread fails (the PC's kingdom-weeks crash); a bot cannot make a save fail, so kingdom-weeks reruns show it by its log lines" },
        { "cloudskip", "acts only on the game's Steam Cloud replicator (SteamSavesReplicator) of a real Steam install, and the test copies have the cloud off altogether (GameBridge.Cloudoff.cs), so neither a TCP bot run nor a steam-* run on test copies reaches it; its case (a nearly full cloud, #351) needs a real install's cloud and the Steam bot work of #352 (and #327 for the two-account set-up)" },
        { "combatentry", "acts when a joined player's own character walks into enemies' sight before the host's copy does; every fight a run starts that way shows it by its log line ('kept for up to'), and the kept logs' 'combat ended/started on this copy' telemetry counts the restarts it removes (CombatentryTest has the host and three joined players)" },
    };

    /// <summary>Issue #54: the "# needs:" and "# features:" lines of the real scenario files, and which switches no scenario covers.</summary>
    static string RepoRoot()
    {
        string dir = Directory.GetCurrentDirectory();
        for (int i = 0; i < 4 && dir != null; i++) { if (Directory.Exists(Path.Combine(dir, "tests/scenarios")) && File.Exists(Path.Combine(dir, "src/TestBot.cs"))) return dir; dir = Path.GetDirectoryName(dir); }
        return Directory.GetCurrentDirectory();
    }

    /// <summary>
    /// PC run q886 (2026-12-09), deadline-ladder, -late, -ch3: once a kingdom day passes a ladder's game-over rung
    /// ("calendar-jump troll over ..." then "kingdom-day"), the host's game is over [run: troll, bloom]. No save comes
    /// while it is (the joined copy shows the end screen and keeps its last kingdom day until the host loads), so
    /// "expect-same calendar" compares the host's new day with the joined copy's old one, "gameover-try" skips the rest of
    /// the scenario, and calendar-jump/kingdom-enter/kingdom-day fail on the host. Those steps are faults until a
    /// fixture-load or backup-load. The rivers ladder is left out: its end is the war event (ch5-war-clock).
    /// From the files in <paramref name="folder"/>, or from <paramref name="text"/> when the folder is null.
    /// </summary>
    static List<string> ScenarioStepsAfterGameOver(string folder, string text = null)
    {
        var faults = new List<string>();
        var files = folder == null ? new[] { new KeyValuePair<string, string[]>("text", text.Split('\n')) }
            : Directory.GetFiles(folder, "*.txt").OrderBy(x => x, StringComparer.Ordinal).Select(f => new KeyValuePair<string, string[]>(Path.GetFileNameWithoutExtension(f), File.ReadAllLines(f))).ToArray();
        var needsGame = new HashSet<string> { "calendar-jump", "kingdom-enter", "kingdom-day", "kingdom-days", "kingdom-event", "gameover-try" };
        foreach (var file in files)
        {
            bool jumped = false, over = false;
            for (int i = 0; i < file.Value.Length; i++)
            {
                string l = file.Value[i].Trim();
                if (l.Length == 0 || l.StartsWith("#")) continue;
                string step = l.StartsWith("always ") ? l.Substring(7) : l;
                if (step.StartsWith("retry ")) step = string.Join(" ", step.Split(' ').Skip(2).ToArray());
                string[] w = step.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (w.Length >= 2 && (w[1] == "fixture-load" || w[1] == "backup-load")) { jumped = over = false; continue; }
                bool fault = over && ((w.Length >= 2 && w[0] != "expect-same" && needsGame.Contains(w[1])) || (w.Length >= 2 && w[0] == "expect-same" && w[1] == "calendar"));
                if (fault) { faults.Add(file.Key + ":" + (i + 1) + " " + step); continue; }
                if (w.Length >= 4 && w[0] == "H" && w[1] == "calendar-jump" && w[2] != "rivers" && w[3] == "over") jumped = true;
                else if (jumped && w.Length >= 2 && w[0] == "H" && (w[1] == "kingdom-day" || w[1] == "kingdom-days")) over = true;
            }
        }
        return faults;
    }

    static void ScenarioHeaders()
    {
        string dir = Directory.GetCurrentDirectory(), repo = null;
        for (int i = 0; i < 4 && dir != null; i++) { if (Directory.Exists(Path.Combine(dir, "tests/scenarios")) && File.Exists(Path.Combine(dir, "src/TestBot.cs"))) { repo = dir; break; } dir = Path.GetDirectoryName(dir); }
        if (repo == null) { Check(false, "#54: tests/scenarios was not found from " + Directory.GetCurrentDirectory() + " (run the tests from the repository)"); return; }
        var badNeeds = new List<string>(); var badFeatures = new List<string>();
        var coveredBy = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        int needLines = 0, files = 0;
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "tests/scenarios"), "*.txt").OrderBy(x => x, StringComparer.Ordinal))
        {
            files++;
            string name = Path.GetFileNameWithoutExtension(f);
            foreach (string line in File.ReadAllLines(f))
            {
                foreach (string need in TestBot.HeaderList(line, "needs") ?? new List<string>())
                {
                    needLines++;
                    if (TestBot.IsBotNeed(need)) continue;   // "steam [friends|public]": the bot answers it itself, no radius
                    string[] w = need.Split(' '); float r;
                    if (w.Length != 2 || !TestBot.NeedKinds.Contains(w[0]) || !float.TryParse(w[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out r) || r <= 0) badNeeds.Add(name + ": '" + need + "'");
                }
                foreach (string feature in TestBot.HeaderList(line, "features") ?? new List<string>())
                {
                    FeatureInfo info = FeatureSwitches.Find(feature);
                    if (info == null || info.Name != feature) { badFeatures.Add(name + ": '" + feature + "'"); continue; }
                    List<string> l; if (!coveredBy.TryGetValue(feature, out l)) coveredBy[feature] = l = new List<string>();
                    l.Add(name);
                }
            }
        }
        Check(files >= 20 && needLines >= 5 && badNeeds.Count == 0, "#54: every '# needs:' item in tests/scenarios is '<kind> <radius>' with a kind the bot knows (" + string.Join(", ", TestBot.NeedKinds) + ") or 'steam [friends|public]'; " + needLines + " in " + files + " files" + (badNeeds.Count > 0 ? "; wrong: " + string.Join(", ", badNeeds.ToArray()) : ""));
        Check(coveredBy.Count >= 15 && badFeatures.Count == 0, "#54: every '# features:' name in tests/scenarios is a feature switch, spelled as the switch is (" + coveredBy.Count + " switches named)" + (badFeatures.Count > 0 ? "; wrong: " + string.Join(", ", badFeatures.ToArray()) : ""));
        var gaps = FeatureSwitches.All.Where(s => !s.OptIn && !coveredBy.ContainsKey(s.Name) && !NoScenarioYet.ContainsKey(s.Name)).Select(s => s.Name).ToList();
        Check(gaps.Count == 0, "#54: every feature switch (the opt-in diagnostics aside) is named by a scenario's '# features:' line or listed in BotTest.NoScenarioYet with the reason" + (gaps.Count > 0 ? "; neither: " + string.Join(", ", gaps.ToArray()) : ""));
        var stale = NoScenarioYet.Keys.Where(k => coveredBy.ContainsKey(k)).ToList();
        Check(stale.Count == 0, "#54: nothing in NoScenarioYet is covered by a scenario by now" + (stale.Count > 0 ? "; take out: " + string.Join(", ", stale.ToArray()) : ""));
        // Run A on 0.9.4 (attack-agree): the host adds a spawned unit only on an unpaused tick, so a spawn-check before
        // an "H unpause" can wait forever when a fight's auto-pause stopped the host. Between an "H spawn enemy" and the next
        // spawn-check there is an "H unpause", unless the file says "# spawn-check-paused: <why>".
        var pausedChecks = new List<string>();
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "tests/scenarios"), "*.txt").OrderBy(x => x, StringComparer.Ordinal))
        {
            string[] lines = File.ReadAllLines(f).Select(l => l.Trim()).ToArray();
            if (lines.Any(l => l.StartsWith("# spawn-check-paused:"))) continue;
            bool spawned = false, unpaused = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i];
                if (l.StartsWith("#")) continue;
                string step = l.StartsWith("retry ") ? string.Join(" ", l.Split(' ').Skip(2).ToArray()) : l.StartsWith("always ") ? l.Substring(7) : l;
                if (step.StartsWith("H spawn enemy")) { spawned = true; unpaused = false; }   // an enemy starts a fight and its auto-pause
                else if (step == "H unpause") unpaused = true;
                else if (step.Contains("spawn-check") && spawned)
                {
                    if (!unpaused) pausedChecks.Add(Path.GetFileNameWithoutExtension(f) + ":" + (i + 1));
                    spawned = false;
                }
            }
        }
        Check(pausedChecks.Count == 0, "run A: every spawn-check after an 'H spawn enemy' comes after an 'H unpause' (or the file says '# spawn-check-paused: <why>')" + (pausedChecks.Count > 0 ? "; not: " + string.Join(", ", pausedChecks.ToArray()) : ""));
        // Run A on 0.9.4 (dialog-check-decide left a trade window open, so quest-deadline could not start): a scenario
        // that talks or answers closes the trade window at its end, whatever happened ("always H close-trade").
        var openTrade = new List<string>();
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "tests/scenarios"), "*.txt").OrderBy(x => x, StringComparer.Ordinal))
        {
            string[] steps = File.ReadAllLines(f).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#"))
                .Select(l => l.StartsWith("retry ") ? string.Join(" ", l.Split(' ').Skip(2).ToArray()) : l).ToArray();
            bool talks = steps.Any(l => { string[] w = l.Split(' '); return w.Length > 1 && (w[0] == "H" || w[0] == "C") && (w[1] == "talk" || w[1] == "answer"); });
            if (talks && !steps.Any(l => l == "always H close-trade")) openTrade.Add(Path.GetFileNameWithoutExtension(f));
        }
        Check(openTrade.Count == 0, "run A: every scenario that talks or answers ends with 'always H close-trade'" + (openTrade.Count > 0 ? "; not: " + string.Join(", ", openTrade.ToArray()) : ""));
        // PC run q886 (2026-12-09), two scenario faults a game-free lint can see: loot-trigger-p2 ran "spawn-check" with no
        // spawn of its own (it checks the unit the bot's last spawn made, so it always said "state none"), and attack-wait
        // counted late results from the scenarios before it (its counters now start at "C attack-log reset").
        // A file with an include is left out (the included scenario may spawn or reset).
        var orderFaults = new List<string>();
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "tests/scenarios"), "*.txt").OrderBy(x => x, StringComparer.Ordinal))
        {
            string[] lines = File.ReadAllLines(f).Select(l => l.Trim()).ToArray();
            if (lines.Any(l => l.StartsWith("include "))) continue;
            bool spawned = false, reset = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i];
                if (l.Length == 0 || l.StartsWith("#")) continue;
                string step = l.StartsWith("retry ") ? string.Join(" ", l.Split(' ').Skip(2).ToArray()) : l.StartsWith("always ") ? l.Substring(7) : l;
                string[] w = step.Split(' ');
                if (w.Length < 2 || (w[0] != "H" && w[0] != "C")) continue;
                string cmd = w[1];
                if (cmd == "spawn-check") { if (!spawned) orderFaults.Add(Path.GetFileNameWithoutExtension(f) + ":" + (i + 1) + " spawn-check before any spawn"); }
                else if (cmd != "spawn-stock" && (cmd == "spawn" || cmd.StartsWith("spawn-") || cmd.EndsWith("-spawn"))) spawned = true;
                else if (cmd == "attack-log" && w.Length > 2 && w[2] == "reset") reset = true;
                else if (cmd == "attack-wait" && w.Length > 2 && w[2] == "expect" && !reset) orderFaults.Add(Path.GetFileNameWithoutExtension(f) + ":" + (i + 1) + " attack-wait expect before 'attack-log reset'");
            }
        }
        Check(orderFaults.Count == 0, "q886: a spawn-check comes after a spawn in the same scenario, and 'attack-wait expect' after 'attack-log reset'" + (orderFaults.Count > 0 ? "; not: " + string.Join(", ", orderFaults.ToArray()) : ""));
        var overFaults = ScenarioStepsAfterGameOver(Path.Combine(repo, "tests/scenarios"));
        Check(overFaults.Count == 0, "q886 deadline-ladder: after a kingdom day passes a game-over rung (calendar-jump <ladder> over), no step needs the host's game or its calendar until a fixture-load or backup-load"
            + (overFaults.Count > 0 ? "; not: " + string.Join(", ", overFaults.ToArray()) : ""));
        Check(ScenarioStepsAfterGameOver(null, "H calendar-jump troll over before 3\nH kingdom-day 4\nH calendar-print\nC calendar-print\nexpect-same calendar\nC gameover-try\n").Count == 2
            && ScenarioStepsAfterGameOver(null, "H calendar-jump troll over before 3\nH kingdom-day 4\nretry 30 C expect-host-activity gameover\nalways H backup-load x\nH calendar-print\nC calendar-print\nexpect-same calendar\nH calendar-jump bloom over before 3\n").Count == 0
            && ScenarioStepsAfterGameOver(null, "H calendar-jump troll before 1\nH kingdom-day 3\nexpect-same calendar\nC gameover-try\n").Count == 0
            && ScenarioStepsAfterGameOver(null, "H calendar-jump rivers over before 2\nH kingdom-day 4\nexpect-same calendar\n").Count == 0,
            "q886 deadline-ladder lint: a step after a passed game-over rung is found; a reload, a rung that is not 'over' and the rivers ladder (its end is the war event) are not");
        // PC run q886 chapter group (2026-12-09), three more faults a game-free lint sees: ch1-oleg-defence counted the client's
        // crowd with no host crowd action to bring the waves (they come only when one runs), ch2-kingdom-day asked for a kingdom
        // day with no backup save in the run (the bot refuses), and vendor-price had "# needs: vendor 300" in its header though
        // it walks to the vendor itself (a header need is checked before the first step, so it skipped the whole scenario).
        var chapterFaults = new List<string>();
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "tests/scenarios"), "*.txt").OrderBy(x => x, StringComparer.Ordinal))
        {
            string[] lines = File.ReadAllLines(f).Select(l => l.Trim()).ToArray();
            if (lines.Any(l => l.StartsWith("include ") || l.StartsWith("scenarios:"))) continue;
            string file = Path.GetFileNameWithoutExtension(f);
            bool needsHeader = lines.Any(l => TestBot.HeaderList(l, "needs") != null);
            bool waves = false, ticked = false, backup = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i];
                if (l.Length == 0 || l.StartsWith("#") || l.StartsWith("always ")) continue;
                string step = l.StartsWith("retry ") ? string.Join(" ", l.Split(' ').Skip(2).ToArray()) : l;
                string[] w = step.Split(' ');
                if (w.Length < 2 || (w[0] != "H" && w[0] != "C")) continue;
                string cmd = w[1];
                if (cmd == "crowd-waves") { waves = true; ticked = false; }
                else if (w[0] == "H" && cmd.StartsWith("crowd-")) ticked = true;   // any host crowd action brings a due wave
                else if (w[0] == "C" && cmd == "crowd-count" && waves && !ticked) chapterFaults.Add(file + ":" + (i + 1) + " client crowd-count before a host crowd action brought a wave");
                if (cmd == "backup-save") backup = true;
                else if ((cmd == "kingdom-day" || cmd == "kingdom-enter") && w[0] == "H" && !backup) chapterFaults.Add(file + ":" + (i + 1) + " " + cmd + " before 'H backup-save'");
                if (needsHeader && (cmd == "goto-area" || cmd == "map-enter" || cmd == "camp-area")) { chapterFaults.Add(file + ":" + (i + 1) + " a '# needs:' header is checked before this " + cmd + " (write 'H needs ...' after it)"); needsHeader = false; }
            }
        }
        // q886x021 ch5-irovetti-revive: its header asked for chapter 6 while the builder of its fixture writes chapter 5. A
        // "# fixture: <tag> chapter N" header must match the "fixture-set chapter" of the build-*.txt that saves that tag.
        var builtChapter = new Dictionary<string, int>();
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "tests/scenarios"), "build-*.txt"))
        {
            int chapter = -1; var tags = new List<string>();
            foreach (string raw in File.ReadAllLines(f))
            {
                string l = raw.Trim();
                string step = l.StartsWith("retry ") ? string.Join(" ", l.Split(' ').Skip(2).ToArray()) : l;
                string[] w = step.Split(' ');
                int n;
                if (w.Length == 4 && w[0] == "H" && w[1] == "fixture-set" && w[2] == "chapter" && int.TryParse(w[3], out n)) chapter = Math.Max(chapter, n >= 10 ? n / 10 : n);
                if (w.Length == 3 && w[0] == "H" && w[1] == "fixture-save") tags.Add(w[2]);
            }
            if (chapter > 0) foreach (string t in tags) builtChapter[t] = chapter;
        }
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "tests/scenarios"), "*.txt").OrderBy(x => x, StringComparer.Ordinal))
            foreach (string l in File.ReadAllLines(f))
            {
                List<string> items = TestBot.HeaderList(l.Trim(), "fixture");
                if (items == null) continue;
                foreach (string item in items)
                {
                    var p = Fixture.ParseHeader(item);
                    int built;
                    if (p != null && p.Item2 > 0 && builtChapter.TryGetValue(p.Item1, out built) && built != p.Item2)
                        chapterFaults.Add(Path.GetFileNameWithoutExtension(f) + " asks " + p.Item1 + " at chapter " + p.Item2 + ", its builder writes chapter " + built);
                }
            }
        Check(chapterFaults.Count == 0, "q886 chapter group: waves brought before the client counts them, a backup before the kingdom shortcuts, no header need before the scenario moves" + (chapterFaults.Count > 0 ? "; not: " + string.Join(", ", chapterFaults.ToArray()) : ""));
        Check(TestBot.SeekPick(new[] { int.MaxValue, 3, 1, 1 }) == 2 && TestBot.SeekPick(new[] { int.MaxValue, int.MaxValue }) == -1 && TestBot.SeekPick(new int[0]) == -1 && TestBot.SeekPick(new[] { 0 }) == 0,
            "run A: 'answer seek' takes the nearest answer, and none (skip) when no answer leads there, not answer 0");
        // #305: party members are chosen by owner ("pick"), not by index: no scenario gives a member away by index, a
        // member a script gives away is given back ("always H assign {x} {x.owner}"), and no host order that refuses
        // another player's character ("down", "kill-enemy", "talk", ...) names a member by index.
        var byIndex = new List<string>();
        var ownerOnly = new HashSet<string> { "move", "talk", "cast", "kill-enemy", "down", "revive", "level-up", "hurt", "attack", "loot-body", "loot-chest", "unequip" };
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "tests/scenarios"), "*.txt").OrderBy(x => x, StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(f);
            var given = new List<string>(); var back = new List<string>();
            foreach (string raw in File.ReadAllLines(f))
            {
                if (raw.StartsWith("#")) continue;
                string[] w = raw.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).SkipWhile(x => x == "always").ToArray();
                if (w.Length > 1 && w[0] == "retry") w = w.Skip(2).ToArray();
                if (w.Length < 3 || (w[0] != "H" && w[0] != "C")) continue;
                int n;
                if (w[1] == "assign" && int.TryParse(w[2], out n)) byIndex.Add(name + ": '" + raw + "'");
                if (w[1] == "assign" && w.Length > 3 && w[3] == "C") given.Add(w[2]);
                if (w[1] == "assign" && w.Length > 3 && w[3].EndsWith(".owner}")) back.Add(w[2]);
                if (w[0] == "H" && ownerOnly.Contains(w[1]) && int.TryParse(w[2], out n)) byIndex.Add(name + ": '" + raw + "'");
            }
            foreach (string g in given) if (!back.Contains(g)) byIndex.Add(name + ": " + g + " is not given back");
        }
        Check(byIndex.Count == 0, "#305: scenarios pick party members by owner and give them back (no 'assign <index>', no host order by index)" + (byIndex.Count > 0 ? "; found: " + string.Join(", ", byIndex.ToArray()) : ""));
        // #323 sweep: what a scenario opens or changes is put back by an "always" line (it runs after a skip too), and a
        // travel is followed by a condition ("retry ... C expect-with-host"), not only by a fixed wait.
        var leftOpen = new List<string>();
        var closers = new[] {
            new[] { "tb-set", "tb-set restore" }, new[] { "tb-toggle", "tb-set restore" }, new[] { "autopause-set", "autopause-set restore" }, new[] { "fullscreen", "fullscreen off if-open" },
            new[] { "kingdom-enter", "kingdom-leave if-open" }, new[] { "sell-put", "close-trade" }, new[] { "mirror-give", "mirror-give" },
            new[] { "ability-add", "ability-add" }, new[] { "stealth-set", "stealth-set" },   // #354 E
            new[] { "crowd-waves", "crowd-stop" },   // crowd stress test
            new[] { "protect", "protect all off" },   // full suite 2026-12-09: a protect left on made the next scenarios' members immune
            new[] { "map-encounters", "map-encounters restore" },   // PC rerun round 4: loaded game data, outlives the scenario
            // PC run 2026-12-17: ui-spellbook left the spellbook open and the next two scenarios could not start (mode FullScreenUi)
            new[] { "ui-inv open", "ui-inv close" }, new[] { "ui-spell open", "ui-spell close" }, new[] { "ui-vendor open", "ui-vendor close" },
            new[] { "ui-level open", "ui-level abandon" }, new[] { "ui-drag begin", "ui-drag cancel" } };
        // (field-* scenarios are a trip of their own that keeps the party protected until field-home; FieldtripTest pins their steps)
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "tests/scenarios"), "*.txt").OrderBy(x => x, StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(f);
            string[] lines = File.ReadAllLines(f).Where(l => !l.StartsWith("#") && l.Trim().Length > 0).Select(l => l.Trim()).ToArray();
            foreach (string[] pair in closers)
                foreach (string side in new[] { "H", "C" })
                    if (lines.Any(l => l.StartsWith(side + " " + pair[0] + " ") && !(pair[0] == "protect" && (l.EndsWith(" off") || name.StartsWith("field-")))) && !lines.Any(l => l.StartsWith("always " + side + " " + pair[1])))
                        leftOpen.Add(name + ": '" + side + " " + pair[0] + "' without 'always " + side + " " + pair[1] + "'");
            // #427: a scenario that spawns, downs or brings on a fight ends with "always H cleanup" (kills what is left,
            // ends the fight, clears the death's door marks, gives members back)
            var makers = new[] { "spawn", "spawn-first", "spawn-fact", "spawnpick-run", "crowd-spawn", "crowd-waves", "camp-ambush", "map-encounter", "down" };   // spawnpick-run: lostlarn-illusion leaked its fight (full suite 2026-12-09)
            // Full suite 2026-12-09 (confusion -> confusion-cast): a buff the bot put on outlived the scenario and the next
            // one's first order for that member was the host's. "H buff <member> <buff>" needs an "always" line taking it off.
            if (lines.Any(l => l.StartsWith("H buff ") && !l.StartsWith("H buff list ")) && !lines.Any(l => l.StartsWith("always H buff-drop ") || l.StartsWith("always H buff-end ")))
                leftOpen.Add(name + ": 'H buff' without 'always H buff-drop' (or 'always H buff-end')");
            // Full suite 2026-12-09 (crowd-allies, npc-brawl, boss-phase): "fp" hashes positions and buff counts, which move
            // between two copies' looks at a running fight; with fighting units spawned, compare "fpi" (pause first).
            bool fighters = lines.Select(l => l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                .Any(w => w.Length > 1 && w[0] == "H" && (w[1] == "spawn" || w[1] == "crowd-spawn" || w[1] == "crowd-waves") && !w.Contains("neutral") && (w.Contains("enemy") || w.Contains("friend")));
            if (fighters && lines.Contains("expect-same fp")) leftOpen.Add(name + ": 'expect-same fp' with fighting units spawned (positions and buffs move between the looks): pause and compare 'fpi'");
            // Nightly 2026-12-13 arena-teleport: "fp" (positions to 0.5 m) differed with nothing spawned; the area's own units
            // walk between the two copies' looks. Any "expect-same fp" needs an "H pause" before it in the scenario.
            int fpAt = Array.IndexOf(lines, "expect-same fp");
            if (!fighters && fpAt >= 0 && !lines.Take(fpAt).Contains("H pause")) leftOpen.Add(name + ": 'expect-same fp' with no 'H pause' before it (the area's own units move between the looks): pause first, and compare 'fpi' too");
            string maker = lines.Select(l => l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)).Where(w => w.Length > 1 && w[0] == "H" && makers.Contains(w[1])).Select(w => w[1]).FirstOrDefault();
            // full suite 2026-12-09: lostlarn-illusion's spawnpick fight went on into map-catchup ("cannot be saved now"); a scenario that
            // clears enemies had a fight too (rest-encounter, ch2-camp-rest). Field trips and soak files are cleaned up by their own runs.
            if (maker == null && !name.StartsWith("field-") && !name.StartsWith("soak-"))
                maker = lines.Select(l => l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)).Where(w => w.Length > 1 && w[0] == "H" && (w[1] == "clear-enemies" || w[1] == "spawnpick-run")).Select(w => w[1]).FirstOrDefault();
            if (maker != null && !lines.Contains("always H cleanup")) leftOpen.Add(name + ": 'H " + maker + "' without 'always H cleanup'");
            for (int i = 0; i < lines.Length; i++)
            {
                string[] w = lines[i].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                bool travel = w.Length > 2 && w[0] == "H" && w[1] == "goto-area" && w[2] != "list" || w.Length == 2 && w[0] == "H" && w[1] == "map-encounter";
                if (travel && !lines.Skip(i + 1).Take(3).Any(l => l.StartsWith("retry ") && System.Text.RegularExpressions.Regex.IsMatch(l, @" C[1-3]? expect-with-host$")))
                    leftOpen.Add(name + ": '" + lines[i] + "' is not followed by 'retry <s> C expect-with-host'");
            }
        }
        // soak 2026-12-08 (PC): "H need talker 200" read 200 as a party member ("no party member '200'"); the radius is
        // fixed in the game part, the word after the kind names the member to look around
        var needBad = new List<string>();
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "tests/scenarios"), "*.txt").OrderBy(x => x, StringComparer.Ordinal))
            foreach (string l in File.ReadAllLines(f).Select(x => x.Trim()))
            {
                string[] w = l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                int n;
                if (w.Length > 3 && w[0] == "H" && w[1] == "need" && w[2] != "trip" && int.TryParse(w[3], out n) && n > 9) needBad.Add(Path.GetFileNameWithoutExtension(f) + ": '" + l + "'");
            }
        // full suite 2026-12-09 (PC, main 1ff2dec): set-up faults the game refused, caught here before a run.
        //   clock-ahead takes 1-3000 s and objective-deadline 1-3600 s (src/Game/GameBridge.Time.cs, src/Questclock.cs);
        //   goto-area takes one-word names joined with | and then only first/try/force; a kingdom day or event needs a
        //   kingdom: "H kingdom-found" in the scenario (after a backup-save), a "# fixture:" header or a fixture-load line
        //   (the suite runs most scenarios on the early save, which has none). Soak-only files (fuzz-*) get one from the soak.
        var setupBad = new List<string>();
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "tests/scenarios"), "*.txt").OrderBy(x => x, StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(f);
            string[] all = File.ReadAllLines(f).Select(x => x.Trim()).ToArray();
            string[] lines = all.Where(l => !l.StartsWith("#") && l.Length > 0).ToArray();
            bool kingdomMade = all.Any(l => l.StartsWith("# fixture:")) || lines.Any(l => l.StartsWith("include ")) || name.StartsWith("fuzz-")
                || lines.Any(l => Regex.IsMatch(l, @"^(always |retry \d+ )?H (kingdom-found|fixture-load)\b"));
            foreach (string l in lines)
            {
                string[] w = Regex.Replace(l, @"^(always |retry \d+ )", "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (w.Length < 2) continue;
                int n;
                if (w[1] == "clock-ahead" && w.Length > 2 && int.TryParse(w[2], out n) && (n < 1 || n > 3000)) setupBad.Add(name + ": '" + l + "' (1-3000 s)");
                if (w[1] == "objective-deadline" && w.Length > 2 && int.TryParse(w[2], out n) && (n < 1 || n > 3600)) setupBad.Add(name + ": '" + l + "' (1-3600 s)");
                if (w[1] == "goto-area" && w.Length > 2 && w[2] != "list" && w[2] != "home" && w.Skip(3).Any(x => x != "first" && x != "try" && x != "force"))
                    setupBad.Add(name + ": '" + l + "' (one-word names joined with |, then first/try/force)");
                if (w[0] == "H" && (w[1] == "kingdom-day" || w[1] == "kingdom-days" || w[1] == "kingdom-enter" || w[1] == "calendar-jump" || w[1] == "kingdom-event" && w.Length > 2 && w[2] == "start") && !kingdomMade)
                    setupBad.Add(name + ": '" + l + "' with no kingdom made (kingdom-found, '# fixture:' or fixture-load)");
                // savepack packs only saves of Session.SaveWorkerMinBytes (2 MB) or more; the early save is smaller (save-pack, 2026-12-09)
                if (w[1] == "save-delta" && w.Length > 2 && w[2] == "packed" && !all.Any(x => x.StartsWith("# fixture:")))
                    setupBad.Add(name + ": '" + l + "' needs a '# fixture:' with a save of " + (Session.SaveWorkerMinBytes >> 20) + " MB or more (the early save is never packed)");
            }
            // camp-watch, rest-encounter, rng-gens, ch2-camp-rest (2026-12-09): after camp-go the game waits in phase Camp for the results
            // window's rest button; the night and its encounter roll (RestController.StartSleepPhase) come only after camp-continue
            // (camp-jobs over and camp-leave press it too). A night step before that waits for ever.
            int campGo = Array.FindIndex(lines, x => Regex.IsMatch(x, @"^(retry \d+ )?H camp-go\b"));
            if (campGo >= 0)
            {
                int press = Array.FindIndex(lines, campGo + 1, x => Regex.IsMatch(x, @"^(always )?(retry \d+ )?H (camp-continue|camp-leave|camp-jobs over)\b"));
                int night = Array.FindIndex(lines, campGo + 1, x => x.Contains("expect attacked") || Regex.IsMatch(x, @" (camp-check|rng-gens-expect camp)\b"));
                if (press < 0) setupBad.Add(name + ": 'camp-go' with no camp-continue / camp-jobs over / camp-leave after it (the camp stays in phase Camp)");
                else if (night >= 0 && press > night) setupBad.Add(name + ": '" + lines[night] + "' comes before the camp-continue that starts the night");
                // q886 rerun (2026-12-10): below CampingState.GetMinimumRestTime(true) the game skips the night's roll. camp-jobs
                // over and camp-leave press "rest" with camp-go's hours as "short", so a night that must roll needs its own
                // camp-continue without "short" (camp-continue raises its hours to the minimum, BotMap.RestHours).
                else if (night >= 0 && !Regex.IsMatch(lines[press], @"H camp-continue\b"))
                    setupBad.Add(name + ": '" + lines[night] + "' waits for the night's roll, but '" + lines[press] + "' starts a short night (use camp-continue)");
                else if (night >= 0 && Regex.IsMatch(lines[press], @"\bshort\b"))
                    setupBad.Add(name + ": '" + lines[press] + "' is a short night: the game skips the roll '" + lines[night] + "' waits for");
            }
            // rest-fatigue (2026-12-09): fatigue-set changes the host only; weariness reaches the others with the host's save
            for (int i = 0; i < lines.Length; i++)
            {
                if (!Regex.IsMatch(lines[i], @"^(retry \d+ )?H fatigue-set\b")) continue;
                int next = Array.FindIndex(lines, i + 1, x => x.StartsWith("expect-same"));
                if (next < 0) next = lines.Length;
                if (!lines.Skip(i + 1).Take(next - i - 1).Any(x => Regex.IsMatch(x, @"^(retry \d+ )?H handoff\b")))
                    setupBad.Add(name + ": '" + lines[i] + "' is compared before an 'H handoff' (the joined copy keeps its own weariness)");
            }
            // save-rescue, solo-backup (2026-12-09): with rejoinhold the copy is back 0.5 s after its own drop; a rescue save needs the host
            // unreachable past the hold, a solo backup past the hold plus the minimum time alone
            bool rescue = lines.Any(x => x.Contains(" rescue-report")), solo = lines.Any(x => x.Contains(" solo-report"));
            if ((rescue || solo) && lines.Any(x => Regex.IsMatch(x, @"^C\d* soak-drop\b")))
            {
                double need = Rejoinhold.HoldSeconds + (solo ? Solobackup.MinSoloSeconds : 0) + 5, gap = 0;
                foreach (string sl in lines) { Match m = Regex.Match(sl, @"^C\d* solo-gap (\d+)"); if (m.Success) gap = double.Parse(m.Groups[1].Value); }
                if (gap < need) setupBad.Add(name + ": a rescue or solo backup after 'C soak-drop' needs 'C solo-gap " + need + "' or more before it (found " + gap + ")");
            }
        }
        Check(setupBad.Count == 0, "full suite 2026-12-09: scenario set-up the game would refuse (argument ranges, goto-area words, a kingdom for kingdom days, a big save for packing, camp-continue before the night and not short, a handoff after fatigue-set, solo-gap past the rejoin hold)" + (setupBad.Count > 0 ? "; found: " + string.Join(", ", setupBad.ToArray()) : ""));
        // full suite 2026-12-09, group map-world: more set-up faults of the same kind.
        //   - "refusals-new" / "refused-new" count from a mark: the same copy (or C* for a joined one) marks first (duel-lock).
        //   - "H map-go" needs the world map: an earlier "map-ready" / "to-map", or a "# mode:" header with GlobalMap (choice-exit-event).
        //   - a scenario naming who paused ("expect-paused-by <name>") unpauses on the host before its first pause step: the
        //     bot's pause changes nothing on a game already paused, so no line is made (who-paused).
        //   - "expect-paused-by {client} auto" needs "C feature autopausehost off": with the switch on (the default) a joined
        //     copy leaves its fight auto-pauses to the host (autopause-name).
        var setupBad2 = new List<string>();
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "tests/scenarios"), "*.txt").OrderBy(x => x, StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(f);
            string[] all = File.ReadAllLines(f).Select(x => x.Trim()).ToArray();
            string[] lines = all.Where(l => !l.StartsWith("#") && l.Length > 0).Select(l => Regex.Replace(l, @"^(always |retry \d+ )", "")).ToArray();
            bool onMap = all.Any(l => Regex.IsMatch(l, @"^# mode:.*GlobalMap"));
            bool namesPauser = lines.Any(l => l.Contains(" expect-paused-by ") && !l.EndsWith(" expect-paused-by none"));
            bool unpaused = false, paused = false;
            var marked = new HashSet<string>();
            foreach (string l in lines)
            {
                string[] w = l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (w.Length < 2) continue;
                string side = w[0], act = w[1];
                if (act == "refusals-mark" || act == "refused-mark") marked.Add(side + " " + act.Substring(0, act.IndexOf('-')));
                if (act == "refusals-new" || act == "refused-new")
                {
                    string kind = act.Substring(0, act.IndexOf('-'));
                    if (!marked.Contains(side + " " + kind) && !(side.StartsWith("C") && marked.Contains("C* " + kind)))
                        setupBad2.Add(name + ": '" + l + "' with no '" + side + " " + kind + "-mark' before it");
                }
                if (side == "H" && (act == "map-ready" || act == "to-map")) onMap = true;
                if (side == "H" && act == "map-go" && !onMap) setupBad2.Add(name + ": '" + l + "' before the party is on the world map (map-ready, to-map or '# mode: GlobalMap')");
                if (side == "H" && act == "unpause" && !paused) unpaused = true;
                if (act == "pause" && namesPauser && !paused)
                {
                    paused = true;
                    if (!unpaused) setupBad2.Add(name + ": '" + l + "' with no 'H unpause' before it (a pause that changes nothing names nobody)");
                }
            }
            if (lines.Any(l => Regex.IsMatch(l, @" expect-paused-by \{client\}.* auto$")) && !lines.Any(l => Regex.IsMatch(l, @"^C\*? feature autopausehost off$")))
                setupBad2.Add(name + ": a joined copy's auto-pause is expected without 'C feature autopausehost off'");
        }
        Check(setupBad2.Count == 0, "full suite 2026-12-09: refusal counts start at a mark, map-go starts on the world map, a named pause starts unpaused, a joined copy's auto-pause needs autopausehost off" + (setupBad2.Count > 0 ? "; found: " + string.Join(", ", setupBad2.ToArray()) : ""));
        // full suite 2026-12-09 (PC): "switches" stopped before its plain closing lines and left safe mode in two copies'
        // switches.txt for ~85 scenarios. A scenario that turns a switch off (or safe mode on) turns it back with an
        // "always" line for the same copy ("feature <name> on", "feature all on" or "feature safe off").
        var switchLeft = new List<string>();
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "tests/scenarios"), "*.txt").OrderBy(x => x, StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(f);
            string[] sl = File.ReadAllLines(f).Select(t => t.Trim()).Where(t => t.Length > 0 && !t.StartsWith("#")).ToArray();
            foreach (string l in sl)
            {
                Match m = Regex.Match(l, @"^(retry \d+ )?(H|C\d?\*?) feature (\S+) (on|off)$");
                if (!m.Success) continue;
                string who = m.Groups[2].Value, sw = m.Groups[3].Value, val = m.Groups[4].Value;
                if (sw == "safe" ? val != "on" : val != "off") continue;
                FeatureInfo fi = FeatureSwitches.Find(sw);
                if (sw != "safe" && sw != "all" && (fi == null || !fi.Default)) continue;   // an opt-in off is its default
                string[] swClosers = { "always " + who + " feature " + (sw == "safe" ? "safe off" : sw + " on"), "always " + who + " feature all on", "always " + who + " feature safe off" };
                if (!sl.Any(x => swClosers.Contains(x))) switchLeft.Add(name + ": '" + l + "'");
            }
        }
        Check(switchLeft.Count == 0, "full suite 2026-12-09: a switch a scenario turns off (or safe mode) is turned back by an 'always' line for the same copy" + (switchLeft.Count > 0 ? "; found: " + string.Join(", ", switchLeft.ToArray()) : ""));
        // full suite 2026-12-09 (group kingdom-calendar): kingdom comparisons the mod's own design makes lag.
        //  (a) While the host is in the kingdom screens a joined copy holds every kingdom difference (switch "kingdomhold",
        //      Session.KingdomHold: no save, no correction in place). An expect-same or expect-instep after a host kingdom
        //      change and before "H kingdom-leave" compares a copy that is behind by design (ch6-downtime-kingdom "events").
        //  (b) After such a change outside the screens, or a screen visit that changed something, a joined copy is behind
        //      until a state check has corrected it in place or brought the host's save: an expect-instep comes before the
        //      next expect-same (advisor-row "seats"). Conversation cues are mirrored live and are not held. A visit after
        //      a "calendar-jump ... over" is left alone (the host may be on the game-over screen, which sends no checks).
        //  (c) "C expect-host-activity kingdom" needs an "H kingdom-enter" since the last leave or load (kingdom-finish).
        var kingdomLag = new List<string>();
        var kingdomChange = new Regex(@"^H (kingdom-(advisors|found|setup|stat|unrest|event start|assign|day|days|roll|resolve|build|quit|auto|buff|capital|artisan-gift|claim|finish)|calendar-jump|fixture-set kingdom)\b");
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "tests/scenarios"), "*.txt").OrderBy(x => x, StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(f);
            bool screen = false, entered = false, changedInside = false, overJump = false;
            string pending = null;
            foreach (string raw in File.ReadAllLines(f))
            {
                string l = raw.Trim();
                if (l.Length == 0 || l.StartsWith("#")) continue;
                string s = Regex.Replace(l, @"^(always |retry \d+ )", "");
                if (s.StartsWith("H kingdom-enter")) { screen = true; entered = true; changedInside = false; continue; }
                if (s.StartsWith("H kingdom-leave")) { if (screen && changedInside && !overJump) pending = "a kingdom screen visit that changed the kingdom"; screen = false; entered = false; continue; }
                if (s.StartsWith("H backup-load") || s.StartsWith("H fixture-load")) { screen = false; entered = false; pending = null; overJump = false; continue; }
                if (Regex.IsMatch(s, @"^H calendar-jump .*\bover\b")) overJump = true;
                if (s.StartsWith("C") && s.Contains(" expect-host-activity kingdom") && !entered) kingdomLag.Add(name + ": '" + l + "' with no 'H kingdom-enter' before it");
                if (kingdomChange.IsMatch(s)) { if (screen) changedInside = true; else pending = "'" + s + "'"; continue; }
                if (l.StartsWith("expect-instep"))
                {
                    if (screen && changedInside) kingdomLag.Add(name + ": '" + l + "' while the host is in the kingdom screens after a change");
                    else if (!screen) pending = null;
                    continue;
                }
                if (!l.StartsWith("expect-same") || l.StartsWith("expect-same cue")) continue;
                if (screen && changedInside) kingdomLag.Add(name + ": '" + l + "' while the host is in the kingdom screens after a change (kingdomhold holds it)");
                else if (!screen && pending != null) { kingdomLag.Add(name + ": '" + l + "' after " + pending + " with no expect-instep between"); pending = null; }
            }
        }
        Check(kingdomLag.Count == 0, "full suite 2026-12-09: kingdom comparisons wait for the joined copy (none in the kingdom screens after a change, an expect-instep after one, a kingdom-enter before expect-host-activity kingdom)" + (kingdomLag.Count > 0 ? "; found: " + string.Join(", ", kingdomLag.ToArray()) : ""));
        // full suite 2026-12-09: an expect-same word must be one the step's answer carries ("calendar-print" answered
        // "day=..;troll=.." with no word "calendar", so ch5-war-clock and the deadline ladders failed on both copies). The
        // words of the answers below are fixed by game-free code (Calendar.Answer, Strand.Word) or by the bot part's own text.
        var answerWords = new Dictionary<string, string[]>
        {
            { "calendar-print", new[] { "calendar" } }, { "quest-print", new[] { "quests", "count" } }, { "map-key", new[] { "key", "switch" } },
            { "kingdom-print", new[] { "print" } },
            { "kingdom-stats", new[] { "stats", "unrest", "bp", "day", "seats", "events", "finished", "eventnames" } },
        };
        var wordBad = new List<string>();
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "tests/scenarios"), "*.txt").OrderBy(x => x, StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(f);
            string lastH = null, lastC = null;
            foreach (string raw in File.ReadAllLines(f))
            {
                string l = raw.Trim();
                if (l.Length == 0 || l.StartsWith("#")) continue;
                string[] w = Regex.Replace(l, @"^(always |retry \d+ )", "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (w.Length > 1 && w[0] == "H") lastH = w[1];
                else if (w.Length > 1 && w[0].StartsWith("C")) lastC = w[1];
                else if (w.Length > 1 && w[0] == "expect-same")
                    foreach (string action in new[] { lastH, lastC })
                    {
                        string[] words;
                        if (action != null && answerWords.TryGetValue(action, out words) && !words.Contains(w[1])) wordBad.Add(name + ": '" + l + "' after '" + action + "' (its answer has " + string.Join(", ", words) + ")");
                    }
            }
        }
        Check(wordBad.Count == 0, "full suite 2026-12-09: expect-same compares a word the steps' answers carry" + (wordBad.Count > 0 ? "; found: " + string.Join(", ", wordBad.Distinct().ToArray()) : ""));
        Check(Calendar.Answer(278).StartsWith("calendar ") && TestBot.WordsAfter("ok: " + Calendar.Answer(278), "calendar", 1) == Calendar.Word(278), "calendar-print's answer carries the word 'calendar' before the calendar word");
        // q886 rerun 2026-12-09: two copies whose conversation ended at the same answer must agree on "expect-same cue".
        foreach (bool wantOpen in new[] { false, true })
        {
            string closed = TestBot.NoConversationHead(wantOpen) + "Default, mirrored 1, out of step 0, checks sent 2 forced 0, in combat False, trading False)";
            Check(TestBot.WordsAfter(closed, "cue", 1) == "none", "dialog-state with no conversation" + (wantOpen ? " (open wanted)" : "") + " reads as cue 'none' for expect-same (got '" + (TestBot.WordsAfter(closed, "cue", 1) ?? "(no 'cue')") + "')");
        }
        Check(TestBot.WordsAfter("ok: in 'Dialogue_Akiros' at cue Cue_0039 with 1 answer(s)", "cue", 1) == "Cue_0039", "dialog-state in a conversation reads as its cue for expect-same");
        // full suite 2026-12-09 (PC, main 9b326b9), set-up faults of the scenarios themselves:
        //   "H talk any now": talk takes a party member ({name} of a pick, or its index); "any" is a word of pick only;
        //   a joined copy's order for a member nobody gave it ("does not belong to this player": the bot's own guard);
        //   "expect-same last" after something other than clickhost-last (the walk-up and key-chest answers have no 'last');
        //   "H dialog-open" answers ok once the game is asked to start the conversation; the next line must show that one
        //   stands ("retry N H dialog-state open"), or two copies with no conversation compare 'cue none' and pass or fail on nothing.
        var setup2Bad = new List<string>();
        foreach (string sf in Directory.GetFiles(Path.Combine(repo, "tests/scenarios"), "*.txt").OrderBy(t => t, StringComparer.Ordinal))
        {
            string sname = Path.GetFileNameWithoutExtension(sf);
            string[] sl = File.ReadAllLines(sf).Select(t => t.Trim()).Where(t => t.Length > 0 && !t.StartsWith("#")).Select(t => Regex.Replace(t, @"^(always |retry \d+ )", "")).ToArray();
            var cOwned = new HashSet<string>();
            foreach (string sline in sl)
            {
                string[] sv = sline.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (sv.Length > 3 && sv[0] == "H" && sv[1] == "assign" && Regex.IsMatch(sv[3], @"^C\d?\*?$")) cOwned.Add(sv[2]);
                if (sv.Length >= 6 && sv[0] == "H" && sv[1] == "pick" && sv[4] == "owned" && sv[5].StartsWith("C", StringComparison.Ordinal)) cOwned.Add("{" + sv[2] + "}");
            }
            for (int si = 0; si < sl.Length; si++)
            {
                string[] sw = sl[si].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (sl[si].StartsWith("H dialog-open ", StringComparison.Ordinal) && !(si + 1 < sl.Length && (sl[si + 1] == "H dialog-state open" || sl[si + 1] == "H dialog-state open-or-skip" || sl[si + 1] == "H dialog-state open-or-note")))
                    setup2Bad.Add(sname + ": '" + sl[si] + "' is not followed by 'retry N H dialog-state open'");
                if (sw.Length > 2 && Regex.IsMatch(sw[0], @"^(H|C\d?\*?)$") && sw[1] == "talk" && !Regex.IsMatch(sw[2], @"^(\{[a-z0-9_.]+\}|\d+)$"))
                    setup2Bad.Add(sname + ": '" + sl[si] + "' (talk takes a party member: {name} of a pick, or an index)");
                if (sw.Length > 2 && Regex.IsMatch(sw[0], @"^C\d?\*?$") && (sw[1] == "move" || sw[1] == "attack" || sw[1] == "loot-body" || sw[1] == "talk" || sw[1] == "cast")
                    && Regex.IsMatch(sw[2], @"^\{[a-z0-9_]+\}$") && !cOwned.Contains(sw[2]))
                    setup2Bad.Add(sname + ": '" + sl[si] + "' (" + sw[2] + " was never given to a joined copy: 'H assign " + sw[2] + " C' or 'H pick ... owned C')");
                if (sw.Length > 1 && sw[0] == "expect-same" && sw[1] == "last")
                {
                    int sj = si - 1;
                    while (sj >= 0 && (sl[sj].StartsWith("wait ", StringComparison.Ordinal) || sl[sj].StartsWith("expect-", StringComparison.Ordinal))) sj--;
                    if (sj < 0 || !Regex.IsMatch(sl[sj], @"^(H|C\d?\*?) clickhost-last\b"))
                        setup2Bad.Add(sname + ": 'expect-same last' after '" + (sj < 0 ? "(nothing)" : sl[sj]) + "' (only clickhost-last answers 'last'; walkup and keychest say 'picked', 'ok:' or 'tag')");
                }
            }
        }
        Check(setup2Bad.Count == 0, "full suite 2026-12-09: scenario set-up the bot refuses or that compares nothing (talk member, order for a member not given away, expect-same last, dialog-open shown)" + (setup2Bad.Count > 0 ? "; found: " + string.Join(", ", setup2Bad.ToArray()) : ""));
        Check(TestBot.NotTestedSuffix(0, 0, true).Contains("wrapper") && !TestBot.NotTestedSuffix(0, 0, true).Contains("NOT TESTED") && TestBot.NotTestedSuffix(0, 0, false) == " -- NOT TESTED" && TestBot.NotTestedSuffix(1, 0, false) == "" && TestBot.NotTestedSuffix(0, 2, true) == "",
            "a scenario that only includes others (lag-heavy) is not called NOT TESTED; an empty ordinary one still is");
        Check(needBad.Count == 0, "'H need <kind> <member>' names a party member, not a radius" + (needBad.Count > 0 ? "; found: " + string.Join(", ", needBad.ToArray()) : ""));
        Check(leftOpen.Count == 0, "#323: scenarios put back what they open or change with 'always' lines, and wait for a travel with a condition" + (leftOpen.Count > 0 ? "; found: " + string.Join(", ", leftOpen.ToArray()) : ""));
        var open = NoScenarioYet.Where(kv => FeatureSwitches.Find(kv.Key) != null).ToList();
        Console.WriteLine("      #54: " + open.Count + " of " + FeatureSwitches.All.Count(s => !s.OptIn) + " feature switches have no scenario yet: " + string.Join("; ", open.Select(kv => kv.Key + " (" + kv.Value + ")").ToArray()));
    }

    /// <summary>
    /// The bot's Steam mode (autotest/steam.txt) against the fake game and the fake Steam: the real scenario files
    /// tests/scenarios/steam-*.txt run through a friends-only and a public lobby, with the lobby dropped by the host
    /// (#293), a joiner whose reconnect cannot read the host's presence (#327), and the public lobby's questions
    /// (#278, #306). Not a run on Steam.
    /// </summary>
    static void SteamMode()
    {
        // the files
        Check(TestBot.SteamKindOf(null) == null && TestBot.SteamKindOf("friends\n") == "friends" && TestBot.SteamKindOf(" PUBLIC ") == "public" && TestBot.SteamKindOf("") == "friends"
            && TestBot.SteamKindOf("# which lobby\npublic") == "public" && TestBot.SteamKindOf("lan") == "bad:lan", "steam: steam.txt says friends or public; no file is a TCP run; anything else is named");
        string run, kind; ulong lobby, host;
        Check(TestBot.ParseSteamLobby(TestBot.SteamLobbyText("r9", 109775241063874561UL, 7001, "public"), out run, out lobby, out host, out kind) && run == "r9" && lobby == 109775241063874561UL && host == 7001 && kind == "public"
            && !TestBot.ParseSteamLobby("run r9\nhost 7001\n", out run, out lobby, out host, out kind) && !TestBot.ParseSteamLobby(null, out run, out lobby, out host, out kind),
            "steam: steam-lobby.txt reads back; one without a lobby is not taken");
        Check(TestBot.IsBotNeed("steam") && TestBot.IsBotNeed("steam public") && TestBot.IsBotNeed("steam friends") && !TestBot.IsBotNeed("steam 40") && !TestBot.IsBotNeed("vendor 300") && !TestBot.IsBotNeed(""),
            "steam: '# needs: steam [friends|public]' is a need the bot answers itself");
        string shared = TestTemp.New("botsteam-shared");
        Directory.CreateDirectory(shared);
        string sf = Path.Combine(shared, "host.txt");
        File.WriteAllText(sf, "101"); TestBot.SharedWrite(sf, "202"); TestBot.SharedWrite(Path.Combine(shared, "new.txt"), "x");
        Check(File.ReadAllText(sf) == "202" && File.ReadAllText(Path.Combine(shared, "new.txt")) == "x" && Directory.GetFiles(shared).Length == 2, "steam: a shared file is replaced whole, and no temporary file is left");

        // the sessions
        string repo = Directory.GetCurrentDirectory();
        for (int i = 0; i < 4 && repo != null && !Directory.Exists(Path.Combine(repo, "tests/scenarios")); i++) repo = Path.GetDirectoryName(repo);
        if (repo == null) { Check(false, "steam: tests/scenarios not found (run the tests from the repository)"); return; }
        string folder = TestTemp.New("botsteam");
        string auto = Path.Combine(folder, "autotest"), scen = Path.Combine(folder, "scenarios");
        Directory.CreateDirectory(auto); Directory.CreateDirectory(scen);
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "tests/scenarios"), "steam-*.txt")) File.Copy(f, Path.Combine(scen, Path.GetFileName(f)));
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");
        File.WriteAllText(Path.Combine(auto, "steam.txt"), "friends\n");
        var hub = new FakeSteamHub();
        var f1 = new FakeBotSteam(hub, 7001); var f2 = new FakeBotSteam(hub, 7002);
        var g1 = new FakeGame("botsteam-1"); var g2 = new FakeGame("botsteam-2");
        var s1 = new Session(g1); var s2 = new Session(g2);
        var b1 = new TestBot(folder, null, s1, g1, 101) { Steam = f1 };
        var b2 = new TestBot(folder, null, s2, g2, 202) { Steam = f2 };
        g1.LogTap = b1.Heard; g2.LogTap = b2.Heard;
        Func<string, string> resultOf = prefix => Directory.GetFiles(auto, "result-" + prefix + "*.txt").OrderBy(x => File.GetLastWriteTimeUtc(x)).LastOrDefault();
        Action<double, Func<bool>> runUntil = (seconds, stop) =>
        {
            // (the fake Steam's transport counts real time, 2 s per housekeeping round: about 10 bot seconds per real second here)
            for (double t = 0; t < seconds && !stop(); t += 0.25) { s1.Update(0.25f); s2.Update(0.25f); b1.Tick(0.25f); b2.Tick(0.25f); TW.Nap(20); }
        };
        Func<string, string[]> lines = file => file != null ? File.ReadAllLines(file).Where(l => !l.StartsWith("METRICS")).ToArray() : new string[0];
        float keep = TestBot.ScenarioSettleSeconds; TestBot.ScenarioSettleSeconds = 1;
        try
        {
            // (a) a friends-only lobby: join, handoff timing lines, markers and the clock line, the host's lobby dropped
            // (the run's own lines at the end: a client is not back while the host still has its old lobby)
            File.WriteAllText(Path.Combine(auto, "run.txt"), "steam-a\ninclude steam-join\ninclude steam-markers\ninclude steam-lobby-recreate\n"
                + "C steam-expect-drop 60\nH steam-drop-lobby 60\nH steam-back\nretry 120 H steam-relobbied\nretry 300 H steam-back\n");
            runUntil(3000, () => resultOf("steam-a") != null);
            string[] r = lines(resultOf("steam-a"));
            string all = string.Join("\n      ", r);
            P2PTransport ht = s1.Net as P2PTransport;
            Check(r.Length > 0 && r[0].Contains("finished") && r[0].Contains(" 1 failed") && !r.Any(l => l.StartsWith("SKIP")) && r.Count(l => l.StartsWith("PASS") && l.Contains("steam-search-host -> ok: not searched")) == 2 && r.Count(l => l.StartsWith("FAIL")) == 1, "steam: a friends-only Steam run of steam-join, steam-markers and steam-lobby-recreate passes on the fake Steam (" + (r.Length > 0 ? all : "no result; " + b1.Status + " / " + b2.Status) + ")");
            Check(ht != null && s2.Net is P2PTransport && f1.Hosts == 1 && !s1.AskBeforeLettingIn, "steam: the host bot hosted once through the Steam side, a friends-only lobby, and the client joined through it (" + f1.Hosts + " hosts, " + f2.Joins + " joins)");
            string lobbyText = File.Exists(Path.Combine(auto, "steam-lobby.txt")) ? File.ReadAllText(Path.Combine(auto, "steam-lobby.txt")) : "";
            Check(TestBot.ParseSteamLobby(lobbyText, out run, out lobby, out host, out kind) && run == "steam-a" && ht != null && lobby == ht.LobbyId && host == 7001 && kind == "friends" && ht.Relobbies == 2,
                "steam: steam-lobby.txt names this run, the lobby the host hosts now (the new one after the drop), the host's Steam id and the kind (" + lobbyText.Replace("\n", " ") + ")");
            Check(r.Any(l => l.StartsWith("PASS") && l.Contains("log-seen save sent to player")) && r.Any(l => l.StartsWith("PASS") && l.Contains("log-seen the host's save loaded in")),
                "steam: the #288 timing lines are found in the two copies' logs after the handoff");
            Check(r.Count(l => l.StartsWith("PASS") && l.Contains("expect-same marker")) == 2 && r.Any(l => l.StartsWith("PASS") && l.Contains("log-seen Co-op: clocks: the host's UTC clock is")),
                "steam: a marker pressed on either copy is in the other's log under the same name, and the clock line follows the rejoin (#292)");
            Check(r.Any(l => l.StartsWith("PASS") && l.Contains("steam-relobbied -> ok: new lobby") && l.Contains("names the new lobby")) && r.Any(l => l.StartsWith("PASS") && l.Contains("steam-came-back -> ok: came back by itself")),
                "steam: after the host drops its lobby the transport opens a new one with its presence, and the client's own reconnect finds it (#293)");
            Check(r.Any(l => l.StartsWith("FAIL") && l.Contains("[main:") && l.Contains("H steam-back -> fail: no new lobby yet")) && r.Count(l => l.StartsWith("PASS") && l.Contains("[main:") && l.Contains("steam-back -> ok")) == 1,
                "steam: right after the drop the client does not count as back while the host still has its old lobby; it does once the new lobby is there");

            // (b) a public lobby, and a joiner who cannot read the host's presence (#327)
            File.WriteAllText(Path.Combine(auto, "steam.txt"), "public\n");
            f2.CannotSeePresence = true;
            File.WriteAllText(Path.Combine(auto, "run.txt"), "steam-b\ninclude steam-public-approval\ninclude steam-lobby-recreate\n");
            runUntil(3000, () => resultOf("steam-b") != null);
            r = lines(resultOf("steam-b"));
            all = string.Join("\n      ", r);
            if (r.Length == 0 || !r[0].Contains("finished")) Console.WriteLine("      host bot: " + string.Join("\n      host bot: ", g1.Logs.Where(l => l.StartsWith("BOT")).Reverse().Take(25).Reverse().ToArray()) + "\n      client bot: " + string.Join("\n      client bot: ", g2.Logs.Where(l => l.StartsWith("BOT")).Reverse().Take(25).Reverse().ToArray()));
            var approval = r.Where(l => l.Contains("[steam-public-approval:")).ToList();
            Check(s1.AskBeforeLettingIn && f1.Hosts == 2 && approval.Count > 0 && approval.All(l => l.StartsWith("PASS")), "steam: the host re-hosts as a public lobby and steam-public-approval passes: refused, refused again from memory under the old and a new name, then let in (" + (r.Length > 0 ? all : "no result; " + b1.Status + " / " + b2.Status) + ")");
            Check(s1.JoinsRefused == 1 && s1.JoinsRefusedRemembered >= 2 && s1.JoinsLetIn >= 2 && r.Any(l => l.Contains("joinask remembered 2 -> ok:") && l.Contains("none asked again")),
                "steam: one refusal by the host, at least two attempts refused from memory without asking it, and its own client let in at the start (" + s1.JoinsRefused + ", " + s1.JoinsRefusedRemembered + ", " + s1.JoinsLetIn + ")");
            Check(r.Any(l => l.StartsWith("PASS") && l.Contains("steam-came-back -> ok: came back by itself")) && r.Count(l => l.StartsWith("FAIL") && l.Contains("steam-find-host -> fail: a reconnect would look up no lobby")) == 2
                && r.Count(l => l.StartsWith("PASS") && l.Contains("steam-search-host -> ok: a lobby search finds the host's lobby")) == 2
                && r.Count(l => l.StartsWith("FAIL")) == 2 && r.Any(l => l.StartsWith("PASS") && l.Contains("[steam-lobby-recreate:") && l.Contains("steam-back -> ok")),
                "steam: a joiner that cannot read the host's presence finds the host's new public lobby by the lobby search and comes back by itself (#327; " + all + ")");
            Check(s2.Mode == SessionMode.Client && s2.Welcomed, "steam: the client is in the session at the end (" + s2.Mode + ")");

            // (c) a TCP run skips the Steam scenarios
            File.Delete(Path.Combine(auto, "steam.txt"));
            File.WriteAllText(Path.Combine(auto, "run.txt"), "steam-c\ninclude steam-markers\n");
            runUntil(300, () => resultOf("steam-c") != null);
            r = lines(resultOf("steam-c"));
            Check(r.Length > 0 && r[0].Contains(" 0 passed, 0 failed") && r.Any(l => l.StartsWith("SKIP") && l.Contains("not a Steam run")), "steam: without steam.txt a '# needs: steam' scenario is skipped (" + (r.Length > 0 ? r[0] : "no result") + ")");

            // (d) steam.txt with something else in it
            File.WriteAllText(Path.Combine(auto, "steam.txt"), "lan\n");
            File.WriteAllText(Path.Combine(auto, "run.txt"), "steam-d\nH pause\n");
            runUntil(300, () => resultOf("steam-d") != null);
            r = lines(resultOf("steam-d"));
            Check(r.Length > 0 && r[0].Contains("stopped early") && g1.Logs.Any(l => l.Contains("steam.txt says 'lan': write friends or public")), "steam: a steam.txt that says neither friends nor public stops the run and says so (" + string.Join(" | ", r) + ")");
        }
        finally { TestBot.ScenarioSettleSeconds = keep; s1.Stop(); s2.Stop(); }
    }

    /// <summary>run.txt "scenarios: a,b,c" and "include x": scenario files one after another, a combined result, metrics per scenario.</summary>
    static void ScenariosAndMetrics()
    {
        string folder = TestTemp.New("bot3");
        string auto = Path.Combine(folder, "autotest");
        string scen = Path.Combine(folder, "scenarios");   // the mod's own scenarios folder
        Directory.CreateDirectory(Path.Combine(auto, "scenarios")); Directory.CreateDirectory(scen);
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "301");
        File.WriteAllText(Path.Combine(scen, "alpha.txt"), "# needs: anything\n# passing: all steps pass\nH assign 0 C\nC move 0 1 0\nexpect-instep 10\n");
        File.WriteAllText(Path.Combine(auto, "scenarios", "beta.txt"), "# corrections on the client\nC bump\nH stock 0\nC stock 0\nexpect-same did 2\nH move 0 1 0\nC move 0 2 0\nexpect-same move 3\n");
        File.WriteAllText(Path.Combine(scen, "outer.txt"), "H pause\ninclude alpha\nH unpause\n");

        int savedPort = TestBot.Port; float savedSettle = TestBot.ScenarioSettleSeconds;
        TestBot.Port = 12351; TestBot.ScenarioSettleSeconds = 2;
        var g1 = new FakeGame("bot3-1"); var g2 = new FakeGame("bot3-2");
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        var b1 = new TestBot(folder, null, s1, g1, 301);
        var b2 = new TestBot(folder, null, s2, g2, 302);
        Func<string, string> resultOf = id => Directory.GetFiles(auto, "result-" + id + "*.txt").FirstOrDefault();
        Action<double, Func<bool>> runUntil = (seconds, stop) =>
        {
            for (double t = 0; t < seconds && !stop(); t += 0.25) { s1.Update(0.25f); s2.Update(0.25f); b1.Tick(0.25f); b2.Tick(0.25f); TW.Nap(8); }
        };
        try
        {
            // (a) a run.txt that is just a list of scenarios
            File.WriteAllText(Path.Combine(auto, "run.txt"), "scenarios: alpha, beta, nosuch\n");
            runUntil(150, () => resultOf("scenarios-") != null);
            string file = resultOf("scenarios-");
            string[] r = file != null ? File.ReadAllLines(file) : new string[0];
            Check(r.Length > 0 && r[0].StartsWith("run scenarios-") && r[0].Contains("finished: 9 passed, 2 failed"), "'scenarios: a,b,c' runs the scenario files one after another, with an id from the file's time (" + (r.Length > 0 ? r[0] : "no result; " + b1.Status + " / " + b2.Status) + ")");
            Check(r.Contains("SCENARIO alpha: 3 passed, 0 failed") && r.Contains("SCENARIO beta: 6 passed, 1 failed") && r.Contains("SCENARIO nosuch: 0 passed, 1 failed"), "the combined result names each scenario's count (" + string.Join(" | ", r.Where(l => l.StartsWith("SCENARIO")).ToArray()) + ")");
            Check(r.Any(l => l.StartsWith("PASS") && l.Contains("[beta:") && l.Contains("expect-same did 2") && l.Contains("host 'stock 0', client 'stock 0'"))
                && r.Any(l => l.StartsWith("FAIL") && l.Contains("expect-same move 3") && l.Contains("host '0 1 0', client '0 2 0'")), "expect-same compares the host's and the client's newest results");
            Check(r.Any(l => l.StartsWith("FAIL") && l.Contains("[nosuch:") && l.Contains("no scenario named 'nosuch' built into the mod, and no file 'nosuch.txt'")), "a missing scenario file is a failed step");
            bool differs;
            Check(TestBot.PickScenario(new[] { "a", "b" }, new[] { "old" }, out differs).SequenceEqual(new[] { "a", "b" }) && differs
                && TestBot.PickScenario(null, new[] { "local" }, out differs).SequenceEqual(new[] { "local" }) && !differs
                && TestBot.PickScenario(new[] { "a", "b" }, new[] { "a ", "b", "" }, out differs) != null && !differs
                && TestBot.PickScenario(null, null, out differs) == null && TestBot.BuiltInScenario("alpha") == null,
                "run A deploy gap: a scenario built into the DLL wins over a folder copy, which is used only for a name not built in; a differing copy is noted (test.exe carries no scenarios)");
            string build = File.ReadAllText(Path.Combine(RepoRoot(), "tools/build-mcs.sh"));
            string proj = File.ReadAllText(Path.Combine(RepoRoot(), "KingmakerCoop.csproj"));
            Check(build.Contains("tests/scenarios/") && build.Contains(TestBot.ScenarioResourcePrefix) && proj.Contains("tests/scenarios/*.txt") && proj.Contains(TestBot.ScenarioResourcePrefix), "tools/build-mcs.sh and KingmakerCoop.csproj build every tests/scenarios/*.txt into the DLL under " + TestBot.ScenarioResourcePrefix);
            Check(g2.BotDid.Concat(g1.BotDid).Count(x => x == "bump") == 1 && !g1.BotDid.Contains("scenario alpha") && !g2.BotDid.Any(x => x.StartsWith("wait") || x.StartsWith("scenario")), "scenario markers and settle waits are not sent to the game as actions");
            Check(g1.BotFresh.SequenceEqual(new[] { "alpha", "beta", "nosuch" }) && g2.BotFresh.SequenceEqual(new[] { "alpha", "beta", "nosuch" }) && !r.Any(l => l.Contains("fresh-counters")),
                "#190: before each scenario named in run.txt both copies are told to start their counters anew, and that is not a step (host " + string.Join(",", g1.BotFresh.ToArray()) + "; client " + string.Join(",", g2.BotFresh.ToArray()) + ")");
            string ca = r.FirstOrDefault(l => l.StartsWith("METRICS scenario:alpha client")) ?? "";
            string cb = r.FirstOrDefault(l => l.StartsWith("METRICS scenario:beta client")) ?? "";
            string run = r.FirstOrDefault(l => l.StartsWith("METRICS run client")) ?? "";
            Check(MetricValue(ca, "corr.moved") == 0 && MetricValue(cb, "corr.moved") > 0 && MetricValue(run, "corr.moved") > 0 && MetricValue(cb, "minutes") > 0 && !double.IsNaN(MetricValue(run, "statecheck.done")) && !double.IsNaN(MetricValue(run, "rtt_ms")),
                "metrics per minute, per scenario and side: the client's corrections land in the scenario that caused them (" + ca + " || " + cb + ")");
            Check(r.Any(l => l.StartsWith("METRICS run host minutes=")), "the host's metrics line is there too");

            // (a1) run A on 0.9.4 (runA8): a soak line after a run id says why it was not read
            File.WriteAllText(Path.Combine(auto, "run.txt"), "sk1\nsoak: 15\n");
            runUntil(60, () => resultOf("sk1") != null);
            string[] sk = resultOf("sk1") != null ? File.ReadAllLines(resultOf("sk1")) : new string[0];
            Check(sk.Any(l => l.StartsWith("FAIL") && l.Contains("cannot read script line: soak: 15") && l.Contains(TestBot.SoakNotFirst)),
                "run A: a soak line that is not run.txt's first line fails with the reason (" + string.Join(" | ", sk.Where(l => l.StartsWith("FAIL")).ToArray()) + ")");

            // (a1a) 2026-12-14: the PC queue's soak job writes "soak-<id>" first; that id is kept and the soak line read
            string[] sq = TestBot.SoakIdLines(new[] { "soak-q20261211soaklast", "soak: 240 seed 1 guard go-on" });
            Check(sq.Length == 1 && sq[0].StartsWith("soak: 240") && TestBot.SoakIdLines(new[] { "sk1", "soak: 15" }).Length == 2 && TestBot.SoakIdLines(new[] { "soak-x", "alpha" }).Length == 2,
                "a soak line after a 'soak-<id>' run id is read with that id (the PC queue's soak); after any other id it is still refused");

            // (a1b) review 2026-12-08: a switch a scenario changed is put back before the next scenario named in run.txt (and at
            // the run's end), so an "always ... feature x off" no longer leaves a switch that is on by default off for every
            // later scenario. Host lines only: both test copies share the one static FeatureSwitches.
            bool glideWas = FeatureSwitches.Find("glide").On;
            FeatureSwitches.Find("glide").On = true;
            File.WriteAllText(Path.Combine(scen, "swoff.txt"), "H feature glide off\nH feature-expect glide off\nalways H feature glide off\n");
            File.WriteAllText(Path.Combine(scen, "swafter.txt"), "H feature-expect glide on\n");
            File.WriteAllText(Path.Combine(auto, "run.txt"), "sw1\nscenarios: swoff, swafter\n");
            runUntil(90, () => resultOf("sw1") != null);
            string[] rs = resultOf("sw1") != null ? File.ReadAllLines(resultOf("sw1")) : new string[0];
            Check(rs.Contains("SCENARIO swoff: 3 passed, 0 failed") && rs.Contains("SCENARIO swafter: 1 passed, 0 failed") && FeatureSwitches.Find("glide").On,
                "a switch a scenario turned off is on again for the next scenario and after the run (" + string.Join(" | ", rs.Where(l => l.StartsWith("SCENARIO") || l.StartsWith("FAIL")).ToArray()) + ")");
            FeatureSwitches.Find("glide").On = glideWas;

            // (a1c) audit 2026-12-08: expect-min, and a scenario that tested nothing is named in the result file
            File.WriteAllText(Path.Combine(scen, "blank.txt"), "# Scenario: blank - only comments\n# Passing: nothing to run\n");
            Func<string[], string> tally = w => w[0] == "tally" ? "ok: zones 0 new " + w[1] + " names none" : null;
            g1.BotAnswer = tally; g2.BotAnswer = tally;
            File.WriteAllText(Path.Combine(auto, "run.txt"), "em1\nH tally 2\nC tally 2\nexpect-min new 2\nC tally 0\nexpect-min new 1 C\nexpect-min new 1 H\nexpect-min names 1\nexpect-min new 5 H or-skip\nexpect-min new\ninclude blank\n");
            runUntil(90, () => resultOf("em1") != null);
            g1.BotAnswer = null; g2.BotAnswer = null;
            string[] em = resultOf("em1") != null ? File.ReadAllLines(resultOf("em1")) : new string[0];
            Check(em.Length > 0 && em[0].Contains("finished: 5 passed, 3 failed, 1 skipped"), "audit: expect-min counts (" + (em.Length > 0 ? em[0] : "no result; " + b1.Status) + ")");
            Check(em.Any(l => l.StartsWith("PASS") && l.Contains("expect-min new 2 ->") && l.Contains("host '2', client '2'"))
                && em.Any(l => l.StartsWith("FAIL") && l.Contains("expect-min new 1 C ->") && l.Contains("client '0'"))
                && em.Any(l => l.StartsWith("PASS") && l.Contains("expect-min new 1 H ->"))
                && em.Any(l => l.StartsWith("FAIL") && l.Contains("expect-min names 1 ->") && l.Contains("'none'"))
                && em.Any(l => l.StartsWith("SKIP") && l.Contains("expect-min new 5 H or-skip"))
                && em.Any(l => l.StartsWith("FAIL") && l.Contains("expect-min new -> expect-min <word> <n>")),
                "audit: expect-min fails on a number below the minimum (0 = 0 no longer passes), reads 'none' as 0, picks a side, skips with or-skip and refuses a bad line (" + string.Join(" | ", em.Where(l => l.Contains("expect-min")).ToArray()) + ")");
            Check(em.Contains("SCENARIO blank: no steps ran -- NOT TESTED") && em.Any(l => l.StartsWith("NOT TESTED: blank")), "audit: a scenario file with no steps is named as NOT TESTED instead of leaving no line (" + string.Join(" | ", em.Where(l => l.Contains("NOT TESTED")).ToArray()) + ")");

            // (a2) names, and steps with nothing to act on in this save
            Check(TestBot.FillNames("C expect-paused-by {host}", "Host bot", "Client bot") == "C expect-paused-by Host bot" && TestBot.FillNames("H say {client} {host} {other}", "A", "B") == "H say B A {other}"
                && TestBot.FillNames("H x {client}", "A", null) == "H x {client}" && TestBot.FillNames("wait 3", "A", "B") == "wait 3", "{host} and {client} become the players' names; an unknown name or token stays");
            Check(TestBot.IsSkip("skip: no vendor") && !TestBot.IsSkip("ok: skip") && !TestBot.IsSkip("fail: skip: x") && !TestBot.IsSkip(null), "only an answer that starts with skip is a skip");
            File.WriteAllText(Path.Combine(scen, "names.txt"), "C says {host}\nH says {client}\n");
            File.WriteAllText(Path.Combine(scen, "empty.txt"), "H pause\nC nothing 0\nwait 500\nC take-all\nexpect-instep 10\nH unpause\n");
            File.WriteAllText(Path.Combine(scen, "hostempty.txt"), "H nothing\nwait 500\nC take-all\n");
            File.WriteAllText(Path.Combine(auto, "run.txt"), "skip1\nH nothing\nH pause\ninclude names\ninclude empty\ninclude hostempty\ninclude alpha\n");
            int didBefore = g1.BotDid.Count + g2.BotDid.Count;
            runUntil(200, () => resultOf("skip1") != null);
            string[] rk = resultOf("skip1") != null ? File.ReadAllLines(resultOf("skip1")) : new string[0];
            var didNow = g1.BotDid.Concat(g2.BotDid).ToList();
            Check(didNow.Contains("says Host bot") && didNow.Contains("says Client bot"), "a scenario's {host} and {client} reach the game as the names the two copies joined with (" + string.Join(" | ", rk.Where(l => l.Contains("[names:")).ToArray()) + ")");
            Check(rk.Length > 0 && rk[0].Contains("finished: 7 passed, 0 failed, 7 skipped"), "skipped steps are counted apart from passed and failed (" + (rk.Length > 0 ? rk[0] : "no result; " + b1.Status + " / " + b2.Status) + ")");
            Check(rk.Contains("SCENARIO empty: 1 passed, 0 failed, 4 skipped (nothing here to act on)") && rk.Contains("SCENARIO hostempty: 0 passed, 0 failed, 2 skipped (nothing here to act on) -- NOT TESTED") && rk.Contains("SCENARIO main: 1 passed, 0 failed, 1 skipped") && rk.Contains("SCENARIO alpha: 3 passed, 0 failed")
                && rk.Any(l => l.StartsWith("NOT TESTED: hostempty (1 scenario(s)")),
                "a scenario whose step found nothing to act on is skipped from there with the reason, on a client step and on a host step; the next scenario runs (" + string.Join(" | ", rk.Where(l => l.StartsWith("SCENARIO")).ToArray()) + ")");
            Check(rk.Any(l => l.StartsWith("SKIP") && l.Contains("[empty:1]") && l.Contains("C nothing 0 -> skip: nothing here to act on")) && rk.Any(l => l.StartsWith("SKIP") && l.Contains("[empty:3]") && l.Contains("C take-all -> not run: nothing here to act on"))
                && rk.Any(l => l.StartsWith("SKIP") && l.Contains("expect-instep 10 -> not run")) && rk.Any(l => l.StartsWith("SKIP") && l.Contains("H unpause -> not run")) && !rk.Any(l => l.StartsWith("FAIL")),
                "the skipped step and each step not run after it are listed as SKIP with the reason (" + string.Join(" | ", rk.Where(l => l.StartsWith("SKIP")).Select(l => l.Substring(0, Math.Min(60, l.Length))).ToArray()) + ")");
            // (+1 since #54: alpha's "# needs: anything" line is asked of the host's game)
            Check(g1.BotDid.Count + g2.BotDid.Count - didBefore == 2 + 2 + 2 + 1 + 1 + 1 && didNow.Count(x => x == "needs anything") >= 1 && !didNow.Contains("take-all") && !didNow.Contains("unpause"), "steps after a skip in a scenario are not sent to the game; in the run's own lines only that step is skipped (" + (g1.BotDid.Count + g2.BotDid.Count - didBefore) + " actions)");

            // (a3) issue #54: "# needs:" header lines; a scenario whose need the save does not meet is skipped whole
            Check(string.Join("|", TestBot.HeaderList("# needs: vendor 40; talker  40 ;enemy 120", "needs").ToArray()) == "vendor 40|talker 40|enemy 120" && string.Join("|", TestBot.HeaderList("#features: vendorstock, vendorprice", "features").ToArray()) == "vendorstock|vendorprice"
                && TestBot.HeaderList("# Needs: the Oleg's save, a vendor", "needs") == null && TestBot.HeaderList("H needs vendor 40", "needs") == null && TestBot.HeaderList("# needs:", "needs").Count == 0 && TestBot.HeaderList("# needsmore: x", "needs") == null,
                "#54: '# needs: a 1; b 2' and '# features: x, y' are read as lists; the prose '# Needs: ...' lines and steps are not");
            Check(TestBot.NeedMet("ok: 2 found") && TestBot.NeedMet("fail: unknown action 'needs'") && !TestBot.NeedMet("fail: no vendor within 40 m") && !TestBot.NeedMet("skip: no trap within 40 m"),
                "#54: a need is met when the game says ok, or does not know the question (an older build); not when it names what is missing");
            File.WriteAllText(Path.Combine(scen, "shop.txt"), "# Scenario: shop\n# needs: vendor 40; talker 40\n# features: vendorstock\nH sell 0\nwait 500\nC sell 0\nexpect-instep 10\n");
            File.WriteAllText(Path.Combine(scen, "brawl.txt"), "# needs: enemy 120\nH hit 0\nC hit 0\n");
            File.WriteAllText(Path.Combine(scen, "walk.txt"), "# needs: stairs 60; container 40\nH climb 0\n");
            g1.BotAnswer = w => w[0] != "needs" ? null : w[1] == "vendor" ? "fail: no vendor within 40 m" : w[1] == "enemy" ? "fail: unknown action 'needs'" : "ok: 2 found";
            File.WriteAllText(Path.Combine(auto, "run.txt"), "needs1\n# needs: trap 40\nH pause\ninclude shop\ninclude brawl\ninclude walk\nH unpause\n");
            int before1 = g1.BotDid.Count, before2 = g2.BotDid.Count;
            runUntil(200, () => resultOf("needs1") != null);
            g1.BotAnswer = null;
            string[] rn = resultOf("needs1") != null ? File.ReadAllLines(resultOf("needs1")) : new string[0];
            var did54 = g1.BotDid.Skip(before1).Concat(g2.BotDid.Skip(before2)).ToList();   // what this run sent to either game
            Check(rn.Length > 0 && rn[0].Contains("finished: 5 passed, 0 failed, 4 skipped"), "#54: the result counts the skipped scenario apart: 5 passed, 0 failed, 4 skipped (" + (rn.Length > 0 ? rn[0] : "no result; " + b1.Status + " / " + b2.Status) + ")");
            Check(rn.Any(l => l.StartsWith("SKIP") && l.Contains("[shop:-1]: scenario shop: fail: no vendor within 40 m (needs vendor 40)")), "#54: the unmet need is one SKIP line naming the scenario and the game's reason (" + string.Join(" | ", rn.Where(l => l.StartsWith("SKIP")).Select(l => l.Substring(0, Math.Min(90, l.Length))).ToArray()) + ")");
            Check(rn.Contains("SCENARIO shop: 0 passed, 0 failed, 4 skipped (no vendor within 40 m) -- NOT TESTED") && !did54.Contains("sell 0") && !did54.Contains("needs talker 40") && !rn.Any(l => l.Contains("needs talker")),
                "#54: none of that scenario's steps reach the game, and its other needs are not asked (" + string.Join(" | ", rn.Where(l => l.StartsWith("SCENARIO")).ToArray()) + ")");
            Check(rn.Contains("SCENARIO brawl: 2 passed, 0 failed") && did54.Count(x => x == "hit 0") == 2 && did54.Contains("needs enemy 120"), "#54: a game that does not know 'needs' (unknown action): the scenario runs as before");
            Check(rn.Contains("SCENARIO walk: 1 passed, 0 failed") && did54.Contains("needs stairs 60") && did54.Contains("needs container 40") && did54.Contains("climb 0") && !rn.Any(l => l.Contains("needs stairs") || l.Contains("needs container")),
                "#54: needs that are met are asked of the host's game and counted as nothing: the scenario's own steps are its whole count");
            Check(rn.Contains("SCENARIO main: 2 passed, 0 failed") && !did54.Contains("needs trap 40") && !g2.BotDid.Skip(before2).Any(x => x.StartsWith("needs")), "#54: a needs line in run.txt itself asks nothing, and the client's game is never asked");

            // (a4) #279: before each scenario named in run.txt both copies are asked for their game mode
            Check(TestBot.StartModesOf(new[] { "# Scenario: x", "# fixture: ch1-road chapter 1", "H units" }) == "Default,GlobalMap"
                && TestBot.ModeVerdict("GlobalMap", new[] { "Default", "GlobalMap" }, TestBot.ModeList(TestBot.StartModesOf(new[] { "# fixture: ch2-kingdom chapter 2" }))) == null
                && TestBot.StartModesOf(new[] { "# fixture: a", "# mode: Default" }) == "Default" && TestBot.StartModesOf(new[] { "H units" }) == "Default",
                "q886: a scenario with a fixture may start on the world map (its load replaces it); a '# mode:' line still wins; others start in Default");
            Check(TestBot.ModeVerdict("Default", new[] { "Default" }, TestBot.ModeList("")) == null && TestBot.ModeVerdict("Pause", new[] { "Default", "Pause" }, TestBot.ModeList("")) == null
                && TestBot.ModeVerdict("FullScreenUi", new[] { "Default", "FullScreenUi" }, TestBot.ModeList("")) == "the game is in mode FullScreenUi, not Default"
                && TestBot.ModeVerdict("Pause", new[] { "Default", "FullScreenUi", "Pause" }, TestBot.ModeList("")) == "mode FullScreenUi is open under the Pause"
                && TestBot.ModeVerdict("GlobalMap", new[] { "GlobalMap" }, TestBot.ModeList("GlobalMap, Default")) == null && TestBot.ModeVerdict("GlobalMap", new[] { "GlobalMap" }, TestBot.ModeList("")) != null
                && TestBot.ModeRefused("fail: the game is in mode Dialog, not Default") && !TestBot.ModeRefused("fail: unknown action 'mode-check'") && !TestBot.ModeRefused("ok: mode Default"),
                "#279: a scenario starts in Default (or as its '# mode:' line says), a pause is fine, a window open under the pause is not; an older build's unknown action is no refusal");
            File.WriteAllText(Path.Combine(scen, "stuck.txt"), "# Scenario: stuck\nH hit 0\nC hit 0\n");
            File.WriteAllText(Path.Combine(scen, "onmap.txt"), "# mode: GlobalMap, Default\nH hit 1\n");
            g2.ModeAnswer = modes => g2.BotModes.Count == 1 ? "fail: the game is in mode FullScreenUi, not Default; mode FullScreenUi (active: Default, FullScreenUi), trading with a vendor" : null;
            float savedModeSettle = TestBot.ModeSettleSeconds; TestBot.ModeSettleSeconds = 0;   // 2026-12-11: no repeat of a refused check in this one (the next block tests it)
            int before279h = g1.BotDid.Count, before279c = g2.BotDid.Count, modesH = g1.BotModes.Count;
            g2.BotModes.Clear();
            File.WriteAllText(Path.Combine(auto, "run.txt"), "modes1\ninclude stuck\ninclude onmap\n");
            runUntil(200, () => resultOf("modes1") != null);
            g2.ModeAnswer = null;
            string[] r279 = resultOf("modes1") != null ? File.ReadAllLines(resultOf("modes1")) : new string[0];
            var did279 = g1.BotDid.Skip(before279h).Concat(g2.BotDid.Skip(before279c)).ToList();
            Check(r279.Length > 0 && r279[0].Contains("finished: 1 passed, 1 failed, 2 skipped") && r279.Contains("SCENARIO stuck: 0 passed, 1 failed, 2 skipped (the client's copy was not in the mode this scenario starts in)")
                && r279.Any(l => l.StartsWith("FAIL") && l.Contains("[stuck:-1]: scenario stuck cannot start: the client's copy: the game is in mode FullScreenUi, not Default"))
                && !did279.Contains("hit 0") && did279.Contains("hit 1") && r279.Contains("SCENARIO onmap: 1 passed, 0 failed"),
                "#279: a copy left in a window fails one line naming the mode, the rest of that scenario is skipped, the next scenario runs (" + string.Join(" | ", r279.Where(l => !l.StartsWith("METRICS")).Take(6).ToArray()) + (r279.Length == 0 ? "no result; " + b1.Status + " / " + b2.Status : "") + ")");
            Check(g1.BotModes.Skip(modesH).SequenceEqual(new[] { "Default", "GlobalMap,Default" }) && g2.BotModes.SequenceEqual(new[] { "Default", "GlobalMap,Default" }),
                "#279: both copies are asked, with the modes the scenario's '# mode:' line names (host " + string.Join(" | ", g1.BotModes.Skip(modesH).ToArray()) + "; client " + string.Join(" | ", g2.BotModes.ToArray()) + ")");

            // 2026-12-11 (rng-gens NOT-RUN after a backup-load): a refusal that clears within the settle time does not stop the scenario
            TestBot.ModeSettleSeconds = 60;
            File.WriteAllText(Path.Combine(scen, "settling.txt"), "# Scenario: settling\nH hit 7\n");
            int askedC = 0;
            g2.ModeAnswer = modes => ++askedC <= 2 ? "fail: the game is in mode Dialog, not Default; mode Dialog (active: Default, Dialog)" : null;
            File.WriteAllText(Path.Combine(auto, "run.txt"), "modes2\ninclude settling\n");
            runUntil(300, () => resultOf("modes2") != null);
            g2.ModeAnswer = null;
            string[] r279b = resultOf("modes2") != null ? File.ReadAllLines(resultOf("modes2")) : new string[0];
            Check(r279b.Length > 0 && r279b[0].Contains("finished: 1 passed, 0 failed") && r279b.Contains("SCENARIO settling: 1 passed, 0 failed") && askedC >= 3,
                "mode check: a copy still settling after the last scenario's load (Dialog twice, then Default) is asked again and the scenario runs (asked " + askedC + "x; " + string.Join(" | ", r279b.Where(l => !l.StartsWith("METRICS")).Take(4).ToArray()) + ")");
            TestBot.ModeSettleSeconds = savedModeSettle;

            // (b) include lines inside run.txt and inside a scenario file
            File.WriteAllText(Path.Combine(auto, "run.txt"), "inc1\nH pause\ninclude outer\nC move 0 1 0\n");
            runUntil(150, () => resultOf("inc1") != null);
            string[] ri = resultOf("inc1") != null ? File.ReadAllLines(resultOf("inc1")) : new string[0];
            Check(ri.Length > 0 && ri[0].Contains("finished: 7 passed, 0 failed") && ri.Contains("SCENARIO main: 2 passed, 0 failed") && ri.Contains("SCENARIO outer: 2 passed, 0 failed") && ri.Contains("SCENARIO alpha: 3 passed, 0 failed"),
                "include works in run.txt and in scenario files, and the lines after it count for the outer scenario again (" + string.Join(" | ", ri.Where(l => !l.StartsWith("METRICS")).Take(5).ToArray()) + (ri.Length == 0 ? "no result; " + b1.Status + " / " + b2.Status : "") + ")");
            Check(ri.Count(l => l.StartsWith("METRICS scenario:")) == 6, "per-scenario metrics for main, outer and alpha");
        }
        finally
        {
            s1.Stop(); s2.Stop();
            TestBot.Port = savedPort; TestBot.ScenarioSettleSeconds = savedSettle;
        }
    }
    /// <summary>
    /// Tables (docs/design/N-PLAYER.md section 9): a host and two joined copies in one run (autotest/table.txt "size 3").
    /// "C" is C1, "C2" the second joined copy, "C*" both; every joined copy answers expect-instep; C3 is skipped.
    /// </summary>
    static void Tables()
    {
        Check(TestBot.ParseTableSize(new[] { "size 3" }) == 3 && TestBot.ParseTableSize(new[] { "# a table", "4" }) == 4 && TestBot.ParseTableSize(new[] { "size 9" }) == 2 && TestBot.ParseTableSize(new string[0]) == 2, "tables: table.txt says the size, 2 to 4, else 2");
        int l;
        Check(TestBot.ClientRole("C", out l) && l == 1 && TestBot.ClientRole("C2", out l) && l == 2 && TestBot.ClientRole("C*", out l) && l == -1 && !TestBot.ClientRole("C4", out l) && !TestBot.ClientRole("H", out l), "tables: C is C1, C2 and C3 are letters, C* is every joined copy");
        string st;
        Check(TestBot.SplitStep("12@2", out st, out l) && st == "12" && l == 2 && TestBot.SplitStep("7", out st, out l) && st == "7" && l == 1 && !TestBot.SplitStep("7@x", out st, out l), "tables: an answer's step names its copy (\"12@2\"); none is C1");

        Check(TestBot.TableKey("7656", 3, "/a/c1") == "7656#" + TestBot.CopyTag("/a/c1") && TestBot.TableKey("7656", 3, "/a/c1") != TestBot.TableKey("7656", 3, "/a/c2"),
            "tables: over TCP each copy joins with a key of its own (sweep B6: copies on one Steam account swapped characters and seats)");
        Check(TestBot.TableKey(TestBot.TableKey("7656", 4, "/a/c1"), 4, "/a/c1") == TestBot.TableKey("7656", 4, "/a/c1") && TestBot.TableKey("7656#beef", 2, "/a/c1") == "7656" && TestBot.TableKey("7656", 2, "/a") == "7656" && TestBot.TableKey("", 4, "/a") == "",
            "tables: the tag is never stacked, a table of two keeps the plain key, no key stays none");
        Check(TestBot.CopyTag(@"D:\kc\copy-1") != TestBot.CopyTag(@"D:\kc\copy-2") && TestBot.CopyTag("/a/b/") == TestBot.CopyTag("/a/b") && TestBot.CopyTag("/a/b").Length == 4, "tables: each copy's bot joins under a name of its own, the same run after run (PC run: shared names lost a rejoin's characters)");
        string folder = TestTemp.New("bottable");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(auto);
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");
        File.WriteAllText(Path.Combine(auto, "table.txt"), "size 3\n");
        var g1 = new FakeGame("bottable-1"); var g2 = new FakeGame("bottable-2"); var g3 = new FakeGame("bottable-3");
        var s1 = new Session(g1); var s2 = new Session(g2); var s3 = new Session(g3);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false; s3.AutoSendSaves = false;
        var b1 = new TestBot(folder, null, s1, g1, 101);
        var b2 = new TestBot(folder, null, s2, g2, 202);
        var b3 = new TestBot(folder, null, s3, g3, 303);
        g1.BotAnswer = w => w[0] == "who" ? "ok: copy two" : null;
        g2.BotAnswer = w => w[0] == "who" ? "ok: copy two" : null;
        g3.BotAnswer = w => w[0] == "who" ? "ok: copy three" : null;
        Func<string, bool> done = id => File.Exists(Path.Combine(auto, "result-" + id + ".txt"));
        Action<double, Func<bool>> runUntil = (seconds, stop) =>
        {
            for (double t = 0; t < seconds && !stop(); t += 0.25) { s3.Update(0.25f); s2.Update(0.25f); s1.Update(0.25f); b3.Tick(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(8); }
        };
        File.WriteAllText(Path.Combine(auto, "run.txt"), "t1\nC ident\nC2 ident2\nC* ping\nexpect-instep 30\nH who\nC* who\nexpect-same copy\nH assign 1 C2\nH owner-is 1 C2\nH pick x any owned C2\nH owner-is {x} C\nalways H assign {x} H\nC3 nothing-there\n");
        runUntil(200, () => done("t1"));
        string[] r = done("t1") ? File.ReadAllLines(Path.Combine(auto, "result-t1.txt")).Where(x => !x.StartsWith("METRICS")).ToArray() : new string[0];
        Check(s1.Mode == SessionMode.Host && s2.Mode == SessionMode.Client && s3.Mode == SessionMode.Client && s1.PlayerCount == 3, "tables: the host and two joined copies play one run (" + s1.Mode + "/" + s2.Mode + "/" + s3.Mode + ", " + s1.PlayerCount + " players)");
        FakeGame c1 = g2.BotDid.Contains("ident") ? g2 : g3, c2 = c1 == g2 ? g3 : g2;
        Check(g2.BotDid.Count(d => d == "ident") + g3.BotDid.Count(d => d == "ident") == 1, "tables: a C line runs on C1 only (" + g2.BotDid.Count(d => d == "ident") + "/" + g3.BotDid.Count(d => d == "ident") + ")");
        Check(c2.BotDid.Contains("ident2") && !c1.BotDid.Contains("ident2"), "tables: a C2 line runs on the other joined copy only");
        Check(g2.BotDid.Contains("ping") && g3.BotDid.Contains("ping") && r.Count(x => x.StartsWith("PASS") && x.Contains("C* ping -> C")) == 2, "tables: C* runs on every joined copy and records each answer (" + string.Join(" | ", r.Where(x => x.Contains("ping")).ToArray()) + ")");
        Check(r.Count(x => x.Contains("expect-instep 30 -> C")) == 2, "tables: every joined copy answers expect-instep (" + string.Join(" | ", r.Where(x => x.Contains("expect-instep")).ToArray()) + ")");
        Check(r.Count(x => x.StartsWith("PASS") && x.Contains("expect-same copy")) == 1 && r.Count(x => x.StartsWith("FAIL") && x.Contains("expect-same copy") && x.Contains("'three'")) == 1, "tables: expect-same compares the host with every joined copy that answered the newest client step (" + string.Join(" | ", r.Where(x => x.Contains("expect-same")).ToArray()) + ")");
        Check(r.Any(x => x.StartsWith("PASS") && x.Contains("H owner-is 1 C2")) && r.Any(x => x.StartsWith("PASS") && x.Contains("H pick x any owned C2")) && r.Any(x => x.StartsWith("PASS") && x.Contains("owner-is") && x.Contains(" C ->")), "tables: assign, owner-is and pick name a joined copy by letter; C still means any joined player in owner-is (" + string.Join(" | ", r.Where(x => x.Contains("owner") || x.Contains("pick")).ToArray()) + ")");
        Check(r.Any(x => x.StartsWith("SKIP") && x.Contains("C3 nothing-there") && x.Contains("needs C3")), "tables: a line for a joined copy the table does not have is skipped");
        Check(r.Length > 1 && r[1].StartsWith("TABLE 3 copies: C1 ") && r[1].Contains("; C2 "), "tables: the result names every joined copy's build (" + (r.Length > 1 ? r[1] : "no result; " + b1.Status) + ")");
        s1.Stop(); s2.Stop(); s3.Stop();
    }

    /// <summary>
    /// Sweep B10 (docs/risks/n-player-edge-cases.md): seats off, a table of four. C1 and C3 are cut while the host waits
    /// and come back in the other order (C3 first) under new player ids, before either answers a step. "H assign 1 C1"
    /// must still give the member to C1's copy and "H assign 2 C3" to C3's, not by id order.
    /// </summary>
    static void TableLettersAfterSwappedRejoin()
    {
        bool seats = FeatureSwitches.On(FeatureSwitches.Seats);
        int savedPort = TestBot.Port;
        FeatureSwitches.Set(FeatureSwitches.Seats, false);
        TestBot.Port = 12357;
        string folder = TestTemp.New("botswap");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(auto);
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");
        File.WriteAllText(Path.Combine(auto, "table.txt"), "size 4\n");
        var g = new[] { new FakeGame("botswap-1"), new FakeGame("botswap-2"), new FakeGame("botswap-3"), new FakeGame("botswap-4") };
        var s = g.Select(x => new Session(x) { AutoSendSaves = false }).ToArray();
        var b = new[] { new TestBot(folder, null, s[0], g[0], 101), new TestBot(folder, null, s[1], g[1], 202), new TestBot(folder, null, s[2], g[2], 303), new TestBot(folder, null, s[3], g[3], 404) };
        try
        {
            Func<string, bool> done = id => File.Exists(Path.Combine(auto, "result-" + id + ".txt"));
            Action<double, Func<bool>, int[]> runUntil = (seconds, stop, only) =>
            {
                for (double t = 0; t < seconds && !stop(); t += 0.25)
                {
                    foreach (int i in only) s[i].Update(0.25f);
                    foreach (int i in only) b[i].Tick(0.25f);
                    TW.Nap(8);
                }
            };
            int[] all = { 3, 2, 1, 0 };
            File.WriteAllText(Path.Combine(auto, "run.txt"), "swap\nC* ping\nwait 60\nH assign 1 C1\nH owner-is 1 C1\nH assign 2 C3\nH owner-is 2 C3\n");
            runUntil(120, () => g.Skip(1).All(x => x.BotDid.Contains("ping")), all);
            runUntil(3, () => false, all);
            Func<int, int> sessionOf = letter => Enumerable.Range(1, 3).First(i => b[i].Letter == letter);
            int c1 = sessionOf(1), c3 = sessionOf(3);
            int old1 = s[c1].LocalId, old3 = s[c3].LocalId;
            s[c1].Net.Disconnect(1); s[c3].Net.Disconnect(1);   // a TCP client's one connection is id 1
            int[] withoutC1 = all.Where(i => i != c1).ToArray();
            runUntil(30, () => s[c3].Welcomed && s[c3].LocalId != old3 && s[c3].Mode == SessionMode.Client, withoutC1);
            runUntil(2, () => false, withoutC1);
            runUntil(30, () => s[c1].Welcomed && s[c1].LocalId != old1 && s[c1].Mode == SessionMode.Client, all);
            Check(s[c3].LocalId != old3 && s[c1].LocalId != old1 && s[c3].LocalId < s[c1].LocalId, "B10: C1 and C3 came back in the other order under new ids (C1 " + old1 + "->" + s[c1].LocalId + ", C3 " + old3 + "->" + s[c3].LocalId + ")");
            runUntil(150, () => done("swap"), all);
            string[] r = done("swap") ? File.ReadAllLines(Path.Combine(auto, "result-swap.txt")).Where(x => !x.StartsWith("METRICS")).ToArray() : new string[0];
            var party = s[0].Party;
            int own1 = s[0].OwnerOf(party[1].UnitId), own2 = s[0].OwnerOf(party[2].UnitId);
            Check(own1 == s[c1].LocalId && own2 == s[c3].LocalId && r.Any(x => x.StartsWith("PASS") && x.Contains("H owner-is 1 C1")) && r.Any(x => x.StartsWith("PASS") && x.Contains("H owner-is 2 C3")),
                "B10: after a swapped rejoin a letter still names its own copy (member 1 -> " + own1 + ", C1 is " + s[c1].LocalId + "; member 2 -> " + own2 + ", C3 is " + s[c3].LocalId + "; " + string.Join(" | ", r.Where(x => x.Contains("owner-is")).ToArray()) + (r.Length == 0 ? "no result; " + b[0].Status : "") + ")");
        }
        finally
        {
            foreach (Session x in s) x.Stop();
            TestBot.Port = savedPort;
            FeatureSwitches.Set(FeatureSwitches.Seats, seats);
        }
    }
}

/// <summary>The bot's Steam side over the fake Steam, as Main's BotSteam is over SteamGlue and SteamBackend.</summary>
class FakeBotSteam : IBotSteam
{
    readonly FakeSteamHub _hub;
    public readonly FakeSteam Me;
    public string Problem { get; set; }
    /// <summary>#327: this account cannot read another account's presence (not a friend, no lobby shared).</summary>
    public bool CannotSeePresence;
    public int Hosts, Joins;
    P2PRejoin _rejoin;
    public FakeBotSteam(FakeSteamHub hub, ulong id) { _hub = hub; Me = new FakeSteam(hub, id); }
    public ulong MyId { get { return Me.Id; } }
    public void Host(Session session, string name, bool publicLobby)
    {
        Hosts++;
        session.AskBeforeLettingIn = publicLobby;
        _hub.PublicLobbies = publicLobby;   // #327: only a public lobby is found by a search
        session.StartHost(P2PTransport.Host(Me, "TestMod"), name, "Opening a Steam lobby...");
    }
    public void Join(Session session, string name, ulong lobby)
    {
        Joins++;
        _rejoin = new P2PRejoin(() => Me, FriendLobby, "TestMod", "", lobby) { SearchLobby = (h, tag) => NoSearch ? 0UL : SearchLobby(h) };
        session.PlayerKey = Me.Id.ToString();
        session.Join(_rejoin.First(), name, "Joining through Steam...", () => _rejoin.Next(), "the Steam lobby " + lobby);
    }
    public ulong LobbyOwner(ulong lobby) { return Me.LobbyOwner(lobby); }
    public List<ulong> LobbyMembers(ulong lobby) { return Me.LobbyMembers(lobby); }
    public string Presence(ulong user)
    {
        FakeSteam f;
        if (user != Me.Id && CannotSeePresence) return "";
        return _hub.Users.TryGetValue(user, out f) ? f.Presence : "";
    }
    public ulong FriendLobby(ulong user)
    {
        string[] parts = Presence(user).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        ulong lobby;
        for (int i = 0; i + 1 < parts.Length; i++) if (parts[i] == "+connect_lobby" && ulong.TryParse(parts[i + 1], out lobby)) return lobby;
        return 0;
    }
    public void LeaveLobby(ulong lobby) { Me.LeaveLobby(lobby); }
    /// <summary>#327: the reconnect does not search (the behaviour before the search was added).</summary>
    public bool NoSearch;
    bool _searching; ulong _searchFor;
    /// <summary>#327: as SteamBackend.LobbyOfHost: the first call starts a search and answers 0, the next reads the answer.</summary>
    public ulong SearchLobby(ulong host)
    {
        if (!_searching || _searchFor != host) { _searching = true; _searchFor = host; return 0; }
        _searching = false;
        return _hub.FindByHost(host, "TestMod");
    }

}

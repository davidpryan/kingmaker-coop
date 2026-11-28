// Runs the test bot itself against two fake games, to check its own orchestration before it meets the real game.
// Not part of the mod. Build together with LoopbackTest.cs.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using KingmakerCoop;
using KingmakerCoop.Net;

static class BotTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) failed++; }

    public static int Run()
    {
        string folder = Path.Combine(Path.GetTempPath(), "cooptest-bot-" + Guid.NewGuid().ToString("N"));
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(auto);
        File.WriteAllText(Path.Combine(folder, "KingmakerCoop.dll"), "v1");

        var g1 = new FakeGame("bot-1"); var g2 = new FakeGame("bot-2");
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        int reloads = 0;
        var b1 = new TestBot(folder, () => reloads++, s1, g1);
        var b2 = new TestBot(folder, () => reloads++, s2, g2);
        Action<double> run = seconds => { for (double t = 0; t < seconds; t += 0.25) { s1.Update(0.25f); s2.Update(0.25f); b1.Tick(0.25f); b2.Tick(0.25f); Thread.Sleep(8); } };

        File.WriteAllText(Path.Combine(auto, "run.txt"), "t1\nH assign 0 C\nwait 1\nexpect-instep 15\nC move 0 1 0\nC bogus\nH pause\nexpect-instep 15\n");
        run(8);
        Check(!b1.Enabled && s1.Mode == SessionMode.Offline && s2.Mode == SessionMode.Offline, "without enable.txt the bot does nothing");

        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        run(90);
        string resultFile = Path.Combine(auto, "result-t1.txt");
        string[] result = File.Exists(resultFile) ? File.ReadAllLines(resultFile) : new string[0];
        Check(result.Length > 0 && result[0].Contains("finished"), "one copy hosts, the other joins, and the script runs to the end (" + (result.Length > 0 ? result[0] : "no result file; host: " + b1.Status + " / " + b2.Status) + ")");
        Check(result.Count(l => l.StartsWith("PASS")) == 5 && result.Count(l => l.StartsWith("FAIL")) == 1 && result.Any(l => l.StartsWith("FAIL") && l.Contains("bogus")), "each step is recorded as passed or failed (" + string.Join(" | ", result.Skip(1).Select(l => l.Substring(0, Math.Min(34, l.Length))).ToArray()) + ")");
        var hostGame = s1.Mode == SessionMode.Host ? g1 : g2; var clientGame = s1.Mode == SessionMode.Host ? g2 : g1; var hostSession = s1.Mode == SessionMode.Host ? s1 : s2;
        Check(clientGame.BotDid.SequenceEqual(new[] { "move 0 1 0", "bogus" }) && hostGame.BotDid.SequenceEqual(new[] { "pause" }), "client steps run on the client and host steps on the host");
        Check(hostSession.OwnerOf("u-main") != Session.HostId, "the assign step handed the first party member to the client");
        Check(Directory.GetFiles(auto, "done-t1-*.txt").Length == 1 && File.Exists(Path.Combine(auto, "t1.hostlock")), "the run is marked done and was claimed by exactly one host");

        // a state difference makes expect-instep fail, with the difference in the report
        clientGame.Digest["gold"] = "999";
        File.WriteAllText(Path.Combine(auto, "run.txt"), "t2\nexpect-instep 6\n");
        run(40);
        string[] r2 = File.Exists(Path.Combine(auto, "result-t2.txt")) ? File.ReadAllLines(Path.Combine(auto, "result-t2.txt")) : new string[0];
        Check(r2.Length == 2 && r2[0].Contains("0 passed, 1 failed") && r2[1].Contains("gold: host=100 here=999"), "a state difference fails the step and is named (" + string.Join(" | ", r2) + ")");
        clientGame.Digest["gold"] = "100";

        // the same run id is not started twice
        int did = clientGame.BotDid.Count; run(10);
        Check(clientGame.BotDid.Count == did && File.ReadAllLines(Path.Combine(auto, "result-t2.txt")).Length == 2, "a finished run is not repeated");

        // a new DLL on disk triggers a reload request
        File.WriteAllText(Path.Combine(folder, "KingmakerCoop.dll"), "v2 with more bytes");
        File.SetLastWriteTimeUtc(Path.Combine(folder, "KingmakerCoop.dll"), DateTime.UtcNow.AddSeconds(-10));
        run(6);
        Check(reloads >= 2, "a changed DLL makes each copy ask for a reload (" + reloads + ")");

        s1.Stop(); s2.Stop();
        RolesAndNewerRuns();
        Console.WriteLine(failed == 0 ? "BOT ALL PASSED" : "BOT " + failed + " FAILED");
        return failed;
    }

    /// <summary>
    /// Two bots that count as two copies of the game (copy ids 101 and 202). Copy 202 is ticked first, so without
    /// the head start it would always claim the host lock; host.txt names 101 as last run's host.
    /// </summary>
    static void RolesAndNewerRuns()
    {
        string folder = Path.Combine(Path.GetTempPath(), "cooptest-bot2-" + Guid.NewGuid().ToString("N"));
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
            for (double t = 0; t < seconds && !stop(); t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); Thread.Sleep(8); }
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
        File.WriteAllText(Path.Combine(auto, "run.txt"), "r4\nH pause\n");
        runUntil(120, () => done("r4"));
        string[] r3 = done("r3") ? File.ReadAllLines(Path.Combine(auto, "result-r3.txt")) : new string[0];
        string[] r4 = done("r4") ? File.ReadAllLines(Path.Combine(auto, "result-r4.txt")) : new string[0];
        Check(r3.Length > 0 && r3[0].Contains("stopped early"), "the stale run is abandoned when a newer one is waiting (" + (r3.Length > 0 ? r3[0] : "no result") + ")");
        Check(r4.Length > 0 && r4[0].Contains("finished: 1 passed, 0 failed") && s1.Mode == SessionMode.Host, "and the newer run starts and finishes, with the same host (" + (r4.Length > 0 ? r4[0] : "no result; " + b1.Status + " / " + b2.Status) + ")");

        s1.Stop(); s2.Stop();
    }
}

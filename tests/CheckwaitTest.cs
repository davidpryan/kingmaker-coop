using System;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>Full suite 2026-12-09: an expect-instep that times out with no state check says what held the checks (src/Checkwait.cs). Game-free.</summary>
static class CheckwaitTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[checkwait] " + what); if (!ok) failed++; }

    /// <summary>
    /// PC rerun 2026-12-14 (ch1-end-chapter-switch, -4, ch7-prize-choice): "expect-instep 90 -> differs (no state check
    /// arrived)" with the host's copy in a conversation. Two fake copies and their bots: while the host's game is story-busy
    /// the FAIL line names the host's conversation; once it ends the same step passes.
    /// </summary>
    static void HostBusyEndToEnd() {
        string folder = TestTemp.New("checkwait-host");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(auto);
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");
        var g1 = new FakeGame("checkwait-h"); var g2 = new FakeGame("checkwait-c");
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        var b1 = new TestBot(folder, null, s1, g1, 101);
        var b2 = new TestBot(folder, null, s2, g2, 202);
        Func<string, bool> done = id => File.Exists(Path.Combine(auto, "result-" + id + ".txt"));
        Action<double, Func<bool>> runUntil = (seconds, stop) => {
            for (double t = 0; t < seconds && !stop(); t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(2); }
        };
        try {
            g1.StoryBusy = true;
            File.WriteAllText(Path.Combine(auto, "run.txt"), "w1\nwait 2\nexpect-instep 4\n");
            runUntil(200, () => done("w1"));
            string[] r = done("w1") ? File.ReadAllLines(Path.Combine(auto, "result-w1.txt")) : new string[0];
            string all = string.Join(" | ", r);
            Check(r.Any(l => l.StartsWith("FAIL") && l.Contains(Checkwait.NoCheck) && l.Contains("conversation or cutscene is open on the host")),
                "a busy host: the FAIL line names the host's conversation (" + (r.Length > 0 ? all : "no result; " + b1.Status) + ")");
            g1.StoryBusy = false;
            File.WriteAllText(Path.Combine(auto, "run.txt"), "w2\nwait 2\nexpect-instep 20\n");
            runUntil(200, () => done("w2"));
            r = done("w2") ? File.ReadAllLines(Path.Combine(auto, "result-w2.txt")) : new string[0];
            Check(r.Any(l => l.StartsWith("PASS") && l.Contains("expect-instep 20") && !l.Contains("open on the host")),
                "the same step passes once the host's conversation is over (" + (r.Length > 0 ? string.Join(" | ", r) : "no result; " + b1.Status) + ")");
        }
        finally { s1.Stop(); s2.Stop(); }
    }

    public static int Run() {
        try {
            Check(Checkwait.Why(false, true, true, true, true) == "", "the host has nothing to wait for");
            Check(Checkwait.Why(true, false, false, false, false) == "", "a joined copy with nothing held says nothing");
            Check(Checkwait.Why(true, true, true, false, false).Contains("conversation"), "a held check in a conversation names it");
            Check(Checkwait.Why(true, true, false, true, false).Contains("save"), "a held check during a save names the save");
            Check(Checkwait.Why(true, false, false, false, true).Contains("another area"), "another area names it, held or not");
            Check(Checkwait.Note(Checkwait.NoCheck, "x") == " (x)" && Checkwait.Note("State check: 1 of 9 values differ", "x") == "" && Checkwait.Note(Checkwait.NoCheck, "") == "", "the note goes only on a missing check with a reason");
            Check(Checkwait.HostWhy(true, false) == "" && Checkwait.HostWhy(true, true).Contains("conversation or cutscene is open on the host")
                && Checkwait.HostWhy(false, false).Contains("not in a game"), "the host names its own reason: a conversation or cutscene, or out of the game");
            Check(Checkwait.HostNote("differs " + Checkwait.NoCheck, "x") == " [x]" && Checkwait.HostNote("State check: 1 of 9 values differ", "x") == ""
                && Checkwait.HostNote("differs " + Checkwait.NoCheck, "") == "", "the host's note goes only on a missing check with a reason");
            HostBusyEndToEnd();
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "CHECKWAIT PASSED" : "CHECKWAIT: " + failed + " FAILED");
        return failed;
    }
}

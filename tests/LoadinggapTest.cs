using System;
using System.Linq;
using System.Threading;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>#530 item 1 (a client that comes out of a loading screen between Connected and Welcome) and #529 item 3 (the host leaving during a save transfer). TCP ports 12971, 12972.</summary>
static class LoadinggapTest {
    static int failed;
    static double Clock;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[loadinggap] " + what); if (!ok) failed++; }
    static void Run(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { Clock += 0.25; foreach (var x in s) x.Update(0.25f); Thread.Sleep(3); } }

    public static int Run() {
        // The mid-transfer check measures the streamed whole-file path; with "savedelta" on (default since 2026-12-06) the
        // host reads the save in one frame instead (as LifeTest's savestream does).
        bool parts = FeatureSwitches.On(FeatureSwitches.SaveParts);
        FeatureSwitches.Set(FeatureSwitches.SaveParts, false);
        try { Gap(12971); HostLeaves(12972); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.SaveParts, parts); }
        Console.WriteLine(failed == 0 ? "LOADINGGAP PASSED" : "LOADINGGAP: " + failed + " FAILED");
        return failed;
    }

    static void Gap(int port) {
        var hg = new FakeGame("lg-h"); var cg = new FakeGame("lg-c");
        var host = new Session(hg); var c = new Session(cg);
        host.WrapTransport = t => new LagTransport(t, 2.0, 0.0, 0.0, () => Clock, 5);
        cg.InGame = false;
        host.StartHost(port, "H"); c.Join("127.0.0.1", port, "C");
        Run(1.0, host, c);
        Check(!c.Welcomed && host.Players.Count == 2, "the client is connected but not welcomed yet (the host's answers are 2 s late)");
        cg.InGame = true;   // its loading screen ends before the Welcome arrives
        Run(12, host, c);
        Check(c.Welcomed && !host.HandoffPending, "#530.1: the host is not left waiting for a Ready that never comes (pending " + host.HandoffPending + ")");
        Check(hg.Logs.Any(l => l.Contains("C is back in the game after loading")) && cg.Loads == 1, "#530.1: the save due to the newcomer was sent after the Welcome and its load sent the Ready (loads " + cg.Loads + ")");
        host.Stop(); c.Stop();
    }

    static void HostLeaves(int port) {
        var hg = new FakeGame("hl-h"); var cg = new FakeGame("hl-c");
        var big = new byte[3 * 1024 * 1024]; new Random(4).NextBytes(big);
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(hg.SaveFolder, "Big.zks"), big);
        var host = new Session(hg); var c = new Session(cg);
        host.AutoSendSaves = false; host.TransferClock = () => Clock;
        host.WrapTransport = t => new LagTransport(t, 0.05, 0.0, 0.0, () => Clock, 6) { BytesPerSecond = 400 * 1024 };
        host.StartHost(port, "H"); c.Join("127.0.0.1", port, "C");
        for (int i = 0; i < 40 && !c.Welcomed; i++) Run(0.25, host, c);
        host.SendLatestSave();
        Run(3, host, c);
        Check(c.Phase == SessionPhase.ReceivingSave && System.IO.Directory.GetFiles(cg.SaveFolder).Any(f => f.EndsWith(".part")), "#529.3: the save is half way (" + c.Phase + ")");
        host.Stop();
        Run(6, c);
        Check(c.Mode == SessionMode.Offline && !c.Welcomed && cg.Loads == 0 && System.IO.Directory.GetFiles(cg.SaveFolder).Length == 0,
            "#529.3: the host leaving mid transfer: the client is offline, loads nothing and keeps no partial file (" + c.Mode + ", loads " + cg.Loads + ")");
        // Known, not asserted: c.SaveNotice still reads "Receiving the host's save... 33%" after the host is gone (a stale line; noted in the pull request).
        c.Stop();
    }
}

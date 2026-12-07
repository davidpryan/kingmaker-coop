using System;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>Issue #530 (candidate 1 of #68): a joined copy that comes out of a loading screen between Connected and Welcome. TCP port 12996.</summary>
static class ArrivalgapTest {
    static int failed;
    static double Clock;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[arrivalgap] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Gap(12996); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "ARRIVALGAP PASSED" : "ARRIVALGAP: " + failed + " FAILED");
        return failed;
    }

    static void Step(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { Clock += 0.25; foreach (var x in s) x.Update(0.25f); TW.Nap(2); } }

    static void Gap(int port)
    {
        Clock = 0;
        var hg = new FakeGame("ag-h"); var cg = new FakeGame("ag-c");
        var host = new Session(hg);
        var c = new Session(cg);
        host.WrapTransport = t => new LagTransport(t, 3.0, 0, 0, () => Clock, 5);   // the Welcome reaches the client 3 s late
        cg.InGame = false;                                                           // the client is in a loading screen when it connects
        host.StartHost(port, "Hosty");
        c.Join("127.0.0.1", port, "Alice");
        Step(1.5, host, c);
        Check(!c.Welcomed, "the Welcome is still on its way");
        cg.InGame = true;                                                            // comes out of the loading screen before the Welcome
        Step(1, host, c);
        Check(!c.Welcomed, "still not welcomed after the client is in the game");
        bool held = false;
        for (int i = 0; i < 80 && !(c.Welcomed && host.PlayerCount == 2); i++) { Step(0.25, host, c); held |= host.HandoffPending; }
        Check(c.Welcomed && host.PlayerCount == 2, "welcomed and counted");
        for (int i = 0; i < 80; i++) { Step(0.25, host, c); held |= host.HandoffPending; }
        Check(held, "the host did hand a save over in this run (the check below is not empty)");
        Check(!host.HandoffPending, "the host's hand-over clears (no player held in 'still loading') after the arrival");
        host.Stop(); c.Stop();
    }
}

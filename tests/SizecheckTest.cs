// Issue #67: a message over Protocol.MaxMessageBytes is not sent (the receiving transport would close the connection),
// is counted and named in the sender's log, and the session goes on. Not part of the mod. Build together with
// LoopbackTest.cs. TCP ports 12720-12729.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using KingmakerCoop;
using KingmakerCoop.Net;

static class SizecheckTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        const int port = 12720;
        var hg = new FakeGame("size-h"); var cg = new FakeGame("size-c");
        var host = new Session(hg); host.AutoSendSaves = false; host.StartHost(port, "Hosty");
        var c = new Session(cg);
        c.Join("127.0.0.1", port, "Cleo");
        Action<double> fast = s => { for (double t = 0; t < s; t += 0.25) { host.Update(0.25f); c.Update(0.25f); TW.Nap(6); } };
        for (int i = 0; i < 80 && !c.Welcomed; i++) fast(0.25);
        Check(c.Welcomed && host.PlayerCount == 2, "joined");

        string big = new string('x', 1100 * 1024);
        host.SendGame("size.big", new Dictionary<string, string> { { "blob", big } });
        host.SendGame("size.small", new Dictionary<string, string> { { "n", "1" } });
        fast(3);
        Check(c.Welcomed && host.PlayerCount == 2, "host to player: one oversized game message does not end the session (client " + c.Mode + ", host players " + host.PlayerCount + ")");
        Check(hg.Logs.Any(l => l.StartsWith("Co-op: game message 'size.big' is too large to send")) && host.TooLargeRefused == 1,
            "the host names the topic in its log and counts it (" + host.TooLargeRefused + ")");
        Check(cg.GameMessages.Any(m => m.Contains(":size.small:")) && !cg.GameMessages.Any(m => m.Contains(":size.big:")), "the next message still arrives; the big one never does");

        c.SendGame("size.big", new Dictionary<string, string> { { "blob", big } });
        c.SendGame("size.big", new Dictionary<string, string> { { "blob", big } });
        c.SendGame("size.small2", new Dictionary<string, string> { { "n", "2" } });
        fast(3);
        Check(c.Welcomed && host.PlayerCount == 2 && hg.GameMessages.Any(m => m.Contains(":size.small2:")), "player to host: the same, and the session goes on");
        Check(c.TooLargeRefused == 2 && cg.Logs.Count(l => l.StartsWith("Co-op: game message 'size.big' is too large")) == 1, "both are counted, the log line is said once (" + c.TooLargeRefused + ")");

        Check(!host.SendGameBulk("size.bulk", new Dictionary<string, string> { { "blob", big } }) && c.Welcomed, "the bulk lane still refuses an oversized message itself");
        string fits = new string('y', 900 * 1024);
        host.SendGame("size.fits", new Dictionary<string, string> { { "blob", fits } });
        fast(3);
        Check(cg.GameMessages.Any(m => m.Contains(":size.fits:")) && host.TooLargeRefused == 1, "a message just under the limit is still sent");

        // Audit R11: a game message with more values than the decoder takes is refused by the sender, named, and the
        // connection stays up (the receiver would have dropped it).
        var many = new Dictionary<string, string>();
        for (int i = 0; i <= Protocol.MaxGameValues; i++) many["k" + i] = "";
        int refusedBefore = c.TooLargeRefused;
        c.SendGame("size.many", many);
        var justUnder = new Dictionary<string, string>();
        for (int i = 0; i < Protocol.MaxGameValues; i++) justUnder["k" + i] = "";
        c.SendGame("size.under", justUnder);
        fast(3);
        Check(c.TooLargeRefused == refusedBefore + 1 && cg.Logs.Any(l => l.StartsWith("Co-op: game message 'size.many' has too many values to send (5001, limit 5000")),
            "a game message over the decoder's value cap is refused and named (" + (c.TooLargeRefused - refusedBefore) + ")");
        Check(c.Welcomed && host.PlayerCount == 2 && !hg.GameMessages.Any(m => m.Contains(":size.many:")) && hg.GameMessages.Any(m => m.Contains(":size.under:")),
            "the connection stays up and a message at the cap still arrives");
        int cnt, lim;
        var flags = new Message { Type = MsgType.Flags };
        for (int i = 0; i <= Protocol.MaxFlagValues; i++) flags.Values["f" + i] = "";
        Check(Protocol.TooManyValues(Protocol.Encode(flags), out cnt, out lim) && cnt == Protocol.MaxFlagValues + 1 && lim == Protocol.MaxFlagValues,
            "a Flags message over its cap is seen from its head (" + cnt + "/" + lim + ")");
        flags.Values.Remove("f0");
        Check(!Protocol.TooManyValues(Protocol.Encode(flags), out cnt, out lim), "a Flags message at its cap is not");
        host.Stop(); c.Stop();
        Console.WriteLine(failed == 0 ? "SIZECHECK ALL PASSED" : "SIZECHECK " + failed + " FAILED");
        return failed;
    }
}

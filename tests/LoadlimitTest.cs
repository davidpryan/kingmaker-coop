using System;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>Issue #397 (switch "loadscale"): the loading limits scale with the loads measured on the slower copy. TCP port 12990.</summary>
static class LoadlimitTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[loadlimit] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rule(); PerPlayer(); Keep(); FileText(); Sessions(12990); Hang(12991); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "LOADLIMIT PASSED" : "LOADLIMIT: " + failed + " FAILED");
        return failed;
    }

    /// <summary>C5 (docs/risks/n-player-edge-cases.md): a wait on one player follows that player's loads (and this
    /// copy's own), not the slowest player's at the table.</summary>
    static void PerPlayer()
    {
        var l = new Loadlimit();
        l.NotePeer(30, 2); l.NotePeer(600, 4);
        Check(l.Scale(300) == 1200, "the table-wide limit follows the slowest player (" + l.Scale(300) + ")");
        Check(l.ScaleFor(300, 2) == 300, "C5: player 2 (30 s loads) keeps the fixed limit, not player 4's 1200 s (" + l.ScaleFor(300, 2) + ")");
        Check(l.ScaleFor(300, 4) == 1200, "C5: player 4 (600 s loads) gets twice their own load (" + l.ScaleFor(300, 4) + ")");
        Check(l.ScaleFor(300, 7) == 300, "C5: a player with no number yet: the fixed limit");
        l.NoteOwn(200);
        Check(l.ScaleFor(300, 2) == 400, "C5: this copy's own loads still count for each player (" + l.ScaleFor(300, 2) + ")");
        l.Enabled = () => false;
        Check(l.ScaleFor(300, 4) == 300, "C5: switch off: the fixed limit for each player too");
    }

    static void Rule()
    {
        Check(Loadlimit.Of(300, 0) == 300, "nothing measured: the fixed limit");
        Check(Loadlimit.Of(300, 28) == 300, "short loads (28 s): never shorter than the fixed limit");
        Check(Loadlimit.Of(300, 200) == 400, "a 200 s load: twice that (400 s)");
        Check(Loadlimit.Of(240, 927) == Loadlimit.Ceiling, "a 927 s load: the ceiling (" + Loadlimit.Of(240, 927) + ")");
        Check(Loadlimit.Of(2000, 927) == 2000, "a floor above the ceiling keeps its floor");
        Check(Loadlimit.Of(300, double.NaN) == 300, "NaN: the fixed limit");
        var l = new Loadlimit();
        l.NotePeer(250);
        Check(l.Scale(300) == 500 && l.Longest == 250 && l.OwnLongest == 0, "the other side's load counts (the slower copy's)");
        l.NoteOwn(100); l.NotePeer(50);
        Check(l.Longest == 250, "the longer of the two counts; a smaller peer number does not lower it");
        l.Enabled = () => false;
        Check(l.Scale(300) == 300, "switch off: the fixed limit");
        l.Enabled = () => true; l.ForgetPeer();
        Check(l.Scale(300) == 300 && l.Longest == 100, "the peer number is forgotten with the session");
        Check(!l.NoteOwn(0.3) && !l.NoteOwn(double.NaN) && !l.NoteOwn(-5), "blips, NaN and negative times are not loads");
        l.NoteOwn(100000);
        Check(l.OwnLongest == Loadlimit.Ceiling, "a load longer than the ceiling (a computer that slept) counts as the ceiling");
        Check(Loadlimit.Say(45) == "about 45 s" && Loadlimit.Say(200) == "about 3 min", "the window's wording (" + Loadlimit.Say(200) + ")");
    }

    static void Keep()
    {
        var l = new Loadlimit();
        l.NoteOwn(900);
        for (int i = 0; i < Loadlimit.Keep - 1; i++) l.NoteOwn(40);
        Check(l.OwnLongest == 900, "one slow load counts while it is among the last " + Loadlimit.Keep);
        l.NoteOwn(40);
        Check(l.OwnLongest == 40 && l.Own.Count == Loadlimit.Keep, "and ages out after " + Loadlimit.Keep + " later loads");
    }

    static void FileText()
    {
        var l = new Loadlimit();
        l.NoteOwn(61.25); l.NoteOwn(927);
        var m = new Loadlimit();
        m.Read(l.Write());
        Check(m.Own.Count == 2 && Math.Abs(m.Own[0] - 61.2) < 0.11 && m.Own[1] == 927, "written and read back (" + l.Write().Replace("\n", " ") + ")");
        var n = new Loadlimit();
        n.Read("abc\n\n12\n-4\n"); n.Read(null);
        Check(n.Own.Count == 1 && n.Own[0] == 12, "bad lines skipped, null is nothing");
    }

    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(2); } }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }
    /// <summary>The host alone, in big steps (the client is in a loading screen and sends nothing).</summary>
    static void HostOnly(Session h, double seconds) { for (double t = 0; t < seconds; t += 1) h.Update(1f); }

    static void Sessions(int port)
    {
        double wall = 1000;
        var hg = new FakeGame("ll-h"); var cg = new FakeGame("ll-c");
        var host = new Session(hg) { AutoSendSaves = false, TransferClock = () => wall };
        var c = new Session(cg) { TransferClock = () => wall };
        string dir = TestTemp.New("loadlimit"); Directory.CreateDirectory(dir);
        c.LoadTimesFile = Path.Combine(dir, "load-times.txt");
        host.StartHost(port, "Hosty");
        c.Join("127.0.0.1", port, "Alice");
        Until(() => c.Welcomed && host.PlayerCount == 2, 10, host, c); Fast(1, host, c);
        Check(c.Welcomed && host.PlayerCount == 2, "joined");

        // A 200 s load on the joined copy, measured on the wall clock (the session clock stops in a loading screen).
        cg.InGame = false; Fast(0.5, host, c);
        wall += 200;
        cg.InGame = true; Fast(3, host, c);
        Check(c.Loads.OwnLongest == 200, "the joined copy timed its own load (" + c.Loads.OwnLongest + ")");
        Check(cg.Logs.Any(x => x.StartsWith("Co-op: this copy's load took 200.0 s")), "and logged it");
        Check(File.Exists(c.LoadTimesFile) && File.ReadAllText(c.LoadTimesFile).Trim() == "200", "and kept it in its file");
        Check(host.Loads.PeerLongest == 200, "the host has the player's number from the keep-alive (" + host.Loads.PeerLongest + ")");
        Check(c.Loads.PeerLongest == 0, "the host had no load of its own to tell");

        // Next load: the client goes silent in a loading screen for longer than the old fixed 300 s.
        cg.InGame = false; Fast(1, host, c);
        HostOnly(host, 350);
        Check(host.PlayerCount == 2, "a player whose last load took 200 s is still waited for after 350 s of silence while loading (limit " + host.Loads.ScaleFor(host.PlayerLostLoadingSeconds, c.LocalId) + " s)");
        HostOnly(host, 60);
        Check(host.PlayerCount == 1, "and dropped once twice their last load (400 s) has passed");

        // Switch off: the fixed limit again.
        FeatureSwitches.Set("loadscale", false);
        try { Check(host.Loads.Scale(host.PlayerLostLoadingSeconds) == host.PlayerLostLoadingSeconds, "loadscale off: the fixed limit"); }
        finally { FeatureSwitches.Set("loadscale", true); }
        host.Stop(); c.Stop();
        Check(host.Loads.PeerLongest == 0, "the other side's number is forgotten when the session ends");

        // A new session on the same copy reads the kept times: the first load of the next session is already scaled.
        var c2 = new Session(new FakeGame("ll-c2")) { LoadTimesFile = c.LoadTimesFile };
        c2.Update(0.25f);
        Check(c2.Loads.OwnLongest == 200, "the kept load times are read back by the next session (" + c2.Loads.OwnLongest + ")");
    }

    /// <summary>A load that hangs for ever is still given up: the slowest load seen (927 s) raises the limit only to the ceiling.</summary>
    static void Hang(int port)
    {
        var hg = new FakeGame("llh-h"); var cg = new FakeGame("llh-c");
        var host = new Session(hg) { AutoSendSaves = false };
        var c = new Session(cg);
        host.StartHost(port, "Hosty");
        c.Join("127.0.0.1", port, "Alice");
        Until(() => c.Welcomed && host.PlayerCount == 2, 10, host, c); Fast(1, host, c);
        host.Loads.NotePeer(927, c.LocalId);
        double limit = host.Loads.ScaleFor(host.PlayerLostLoadingSeconds, c.LocalId);
        Check(limit == Loadlimit.Ceiling, "after a 927 s load the limit for a loading player is the ceiling (" + limit + " s)");
        cg.InGame = false; Fast(1, host, c);
        HostOnly(host, Loadlimit.Ceiling - 100);
        Check(host.PlayerCount == 2, "a load that has taken " + (Loadlimit.Ceiling - 100) + " s is still waited for");
        HostOnly(host, 200);
        Check(host.PlayerCount == 1, "a load that hangs for ever is dropped at the ceiling, not waited for without end");
        host.Stop(); c.Stop();
    }
}

using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>A fake game with a main character's alignment vector, the game's own Shift and the "alignsync" part's rules.</summary>
class AlignsyncFakeGame : FakeGame, IGame {
    public AlignsyncFakeGame(string n) : base(n) { }
    public readonly Alignsync Follow = new Alignsync();
    public double X, Y; public bool Bad; public int OwnShifts, Written;
    void IGame.OnGameMessage(string topic, Dictionary<string, string> v, int from)
    {
        if (topic == Alignsync.Topic) { if (!Follow.OnMessage(v)) Bad = true; }
        else OnGameMessage(topic, v, from);
    }
    /// <summary>The game's Shift: moves the vector, kept inside the unit circle.</summary>
    public void Shift(double dx, double dy)
    {
        OwnShifts++; X += dx; Y += dy;
        double len = Math.Sqrt(X * X + Y * Y);
        if (len > 1) { X /= len; Y /= len; }
    }
    /// <summary>One second of this copy, as GameBridge.AlignsyncTick.</summary>
    public void Second(Session s, double now)
    {
        if (!FeatureSwitches.On(FeatureSwitches.AlignSync)) return;
        if (s.Mode == SessionMode.Host) { var m = Follow.HostTick(now, X, Y, s.PlayerCount, s.Arrivals); if (m != null && s.PlayerCount > 1) s.SendGame(Alignsync.Topic, m); }
        else if (s.Welcomed) { double x, y; if (Follow.ClientTick(X, Y, out x, out y)) { X = x; Y = y; Written++; } }
    }
}

/// <summary>Thread "alignsync": the host sends its main character's alignment vector, a joined copy writes it. TCP port 13074.</summary>
static class AlignsyncTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[alignsync] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); Flow(13074); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.AlignSync, true); }
        Console.WriteLine(failed == 0 ? "ALIGNSYNC PASSED" : "ALIGNSYNC: " + failed + " FAILED");
        return failed;
    }

    static Dictionary<string, string> Msg(string x, string y) { var d = new Dictionary<string, string>(); if (x != null) d["x"] = x; if (y != null) d["y"] = y; return d; }

    static void Rules()
    {
        var h = new Alignsync();
        var m = h.HostTick(0, 0.5, -0.25, 2);
        Check(m != null && m["x"] == "0.5" && m["y"] == "-0.25", "host: the first look sends the vector (invariant numbers)");
        Check(h.HostTick(1, 0.5, -0.25, 2) == null && h.HostTick(19, 0.500001, -0.25, 2) == null, "host: nothing while it does not change (beyond the line's 5 decimals)");
        Check(h.HostTick(20.5, 0.5, -0.25, 2) != null, "host: sent again after " + Alignsync.ResendSeconds + " s (a lost line, a copy that loaded)");
        Check(h.HostTick(21, -0.7, 0.7, 2) != null && h.HostTick(22, -0.7, 0.7, 3) != null && h.HostTick(23, -0.7, 0.7, 3, 1) != null && h.Sent == 5, "host: sent at once on a shift, when the players change, and for a newcomer at the same count");

        var c = new Alignsync();
        double x, y;
        Check(!c.ClientTick(0.1, 0.2, out x, out y) && x == 0.1 && y == 0.2 && c.Writes == 0, "joined copy: before the host's first line nothing is written");
        Check(!c.OnMessage(null) && !c.OnMessage(Msg("0.5", null)) && !c.OnMessage(Msg("x", "0")) && !c.OnMessage(Msg("NaN", "0")) && !c.OnMessage(Msg("2", "0"))
            && !c.OnMessage(Msg("0.9", "0.9")) && !c.OnMessage(Msg("1e400", "0")) && !c.Known, "joined copy: an unreadable line or a point outside the circle changes nothing");
        Check(c.OnMessage(m) && c.Known && c.HostX == 0.5 && c.HostY == -0.25, "joined copy: the host's line is read");
        Check(c.ClientTick(0, 0, out x, out y) && x == 0.5 && y == -0.25 && c.Writes == 1, "joined copy: a different vector is set to the host's");
        Check(!c.ClientTick(0.5, -0.25, out x, out y) && !c.ClientTick(0.50004, -0.25003, out x, out y) && c.Writes == 1, "joined copy: the same vector (within rounding) is not written again");
        Check(Alignsync.Differs(0, 0, 0.001, 0) && !Alignsync.Differs(0.3, 0.3, 0.30005, 0.29995), "differs: more than rounding on either axis");
        Check(Alignsync.Number(-0.123456789) == "-0.12346" && Alignsync.Number(1) == "1", "numbers keep 5 decimals, no culture");
        c.Reset();
        Check(!c.Known && c.Received == 0 && c.Writes == 0 && !c.ClientTick(0, 0, out x, out y), "a new session starts without the host's vector");
        var info = FeatureSwitches.Find(FeatureSwitches.AlignSync);
        Check(info != null && info.Side == "both" && info.On && info.MustMatchOnAll && Array.IndexOf(FeatureSwitches.BothCopies, FeatureSwitches.AlignSync) >= 0,
            "the switch 'alignsync' exists (both copies, on by default, compared at join)");
    }

    static void Flow(int port)
    {
        var hg = new AlignsyncFakeGame("a-host");
        var cg = new AlignsyncFakeGame("a-c") { X = 0.1, Y = -0.1 };
        var host = new Session(hg); var c = new Session(cg);
        host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
        double now = 0;
        Action<int> run = seconds => { for (int i = 0; i < seconds; i++) { now += 1; hg.Second(host, now); cg.Second(c, now); for (int k = 0; k < 4; k++) { host.Update(0.25f); c.Update(0.25f); TW.Nap(3); } } };
        for (int i = 0; i < 40 && !c.Welcomed; i++) { host.Update(0.25f); c.Update(0.25f); TW.Nap(3); }
        run(3);
        Check(c.Welcomed && cg.Follow.Known && cg.X == 0 && cg.Y == 0, "a joined copy takes the host's alignment within seconds (" + cg.X + ":" + cg.Y + ")");

        hg.Shift(-1, -1);   // the scenario's ChaoticEvil step: only the host's game shifts
        run(2);
        Check(Math.Abs(cg.X - hg.X) < 1e-4 && Math.Abs(cg.Y - hg.Y) < 1e-4 && cg.OwnShifts == 0, "the host is shifted: the joined copy has the host's vector two seconds later, without a shift of its own (" + cg.X + ":" + cg.Y + ")");
        int written = cg.Written;
        run(25);
        Check(cg.Written == written && hg.Follow.Sent >= 3, "nothing is written again while the two agree, though the host resends (" + hg.Follow.Sent + " line(s))");

        // switched off on both: each keeps its own
        FeatureSwitches.Set(FeatureSwitches.AlignSync, false);
        hg.Shift(1, 1); hg.Shift(1, 1);
        run(3);
        Check(Math.Abs(cg.X - hg.X) > 0.1, "switch off: the joined copy keeps its own alignment (" + cg.X + " vs " + hg.X + ")");
        FeatureSwitches.Set(FeatureSwitches.AlignSync, true);
        run(2);
        Check(Math.Abs(cg.X - hg.X) < 1e-4 && Math.Abs(cg.Y - hg.Y) < 1e-4, "switch on again: the host's alignment is back");

        // a second player joining later gets it at once (the host sends when the players change)
        var dg = new AlignsyncFakeGame("a-d") { X = -0.5, Y = 0.5 };
        var d = new Session(dg);
        d.Join("127.0.0.1", port, "Dana");
        for (int i = 0; i < 60 && !d.Welcomed; i++) { host.Update(0.25f); c.Update(0.25f); d.Update(0.25f); TW.Nap(3); }
        for (int i = 0; i < 3; i++) { now += 1; hg.Second(host, now); cg.Second(c, now); dg.Second(d, now); for (int k = 0; k < 4; k++) { host.Update(0.25f); c.Update(0.25f); d.Update(0.25f); TW.Nap(3); } }
        Check(d.Welcomed && dg.Follow.Known && Math.Abs(dg.X - hg.X) < 1e-4 && Math.Abs(dg.Y - hg.Y) < 1e-4, "a player who joins later gets the host's alignment at once, not after the 20 s resend");
        Check(!hg.Bad && !cg.Bad && !dg.Bad && !hg.Follow.Known, "every line could be read; the host follows nobody");
        d.Stop(); c.Stop(); host.Stop();
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>Switch "syncpanel": the per-player rows under the sync light (words, colours, host/joined views, a dropped player). TCP port 12998.</summary>
static class SyncpanelTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[syncpanel] " + what); if (!ok) failed++; }
    /// <summary>Steps the sessions' fake clocks until done() is true. Each step waits for the messages on their way
    /// (TW.Nap, #300), so a busy machine cannot run the fake clock out before a ping's reply arrived; and the wait ends
    /// only when both the simulated seconds and some real time have passed (CI shard 1/7 failed the ping check with
    /// 30 simulated seconds done in under half a second of real time). At most ten times the simulated seconds.</summary>
    static void Until(Func<bool> done, double seconds, params Session[] s) {
        var real = System.Diagnostics.Stopwatch.StartNew();
        for (double t = 0; !done(); t += 0.25) {
            if (t >= seconds && (real.Elapsed.TotalSeconds >= TW.Ms(15000) / 1000.0 || t >= seconds * 10)) return;
            foreach (var x in s) x.Update(0.25f);
            TW.Nap(3);
        }
    }

    public static int Run() {
        try { Rule(); Flow(12998); Rejoin(); }   // 12998: a port of its own (12991 is also Decisions' and Loadlimit's, whose hang test can leave a host listening)
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.SyncPanel, true); }
        Console.WriteLine(failed == 0 ? "SYNCPANEL PASSED" : "SYNCPANEL: " + failed + " FAILED");
        return failed;
    }

    static void Rule()
    {
        int d; bool p;
        Check(Syncpanel.FromCode("ok", out d, out p) == Syncpanel.Sync.InStep, "ok is in sync");
        Check(Syncpanel.FromCode("diff:3", out d, out p) == Syncpanel.Sync.Drifting && d == 3 && !p, "diff:3 drifts with 3 differences, not persistent");
        Check(Syncpanel.FromCode("red:2", out d, out p) == Syncpanel.Sync.Drifting && d == 2 && p, "red:2 is persistent drift");
        Check(Syncpanel.FromCode("load", out d, out p) == Syncpanel.Sync.Loading && Syncpanel.FromCode("fix", out d, out p) == Syncpanel.Sync.Fixing && Syncpanel.FromCode("none", out d, out p) == Syncpanel.Sync.Unknown && Syncpanel.FromCode(null, out d, out p) == Syncpanel.Sync.Unknown, "load, fix, none, null");
        Check(Syncpanel.PingMs(0.0424) == 42 && Syncpanel.PingMs(-1) == -1, "ping in whole ms, -1 unmeasured");
        var good = new Syncpanel.Row { Name = "Cleo", Conn = Syncpanel.Conn.Connected, Sync = Syncpanel.Sync.InStep, SyncShown = true, PingMs = 40 };
        Check(Syncpanel.Level(good) == 1 && Syncpanel.Line(good) == "Cleo: connected | in sync | 40 ms", "green row: " + Syncpanel.Line(good));
        var slow = good; slow.PingMs = 500;
        Check(Syncpanel.Level(slow) == 2, "a slow link turns a green row yellow");
        slow.PingMs = 2000; Check(Syncpanel.Level(slow) == 3, "a very slow link is red");
        var drift = good; drift.Sync = Syncpanel.Sync.Drifting; drift.Diffs = 1;
        Check(Syncpanel.Level(drift) == 2 && Syncpanel.Line(drift).Contains("drifting (1 difference)"), "drift: yellow, singular");
        drift.Persistent = true; Check(Syncpanel.Level(drift) == 3, "persistent drift: red");
        var gone = new Syncpanel.Row { Name = "Zed", Conn = Syncpanel.Conn.Disconnected, PingMs = -1 };
        Check(Syncpanel.Level(gone) == 3 && Syncpanel.Line(gone) == "Zed: disconnected", "disconnected row says no more: " + Syncpanel.Line(gone));
        var recon = new Syncpanel.Row { Name = "Zed", Conn = Syncpanel.Conn.Reconnecting, PingMs = -1 };
        Check(Syncpanel.Level(recon) == 2, "reconnecting is yellow");
        var me = new Syncpanel.Row { Name = "Me", IsLocal = true, Conn = Syncpanel.Conn.Connected, Sync = Syncpanel.Sync.Drifting, Diffs = 4, Persistent = true, SyncShown = true, PingMs = -1 };
        Check(Syncpanel.Advice(new List<Syncpanel.Row> { me }, false).Contains("Sync to Host"), "a joined copy that stays out of step is told to press Sync to Host");
        Check(Syncpanel.Advice(new List<Syncpanel.Row> { good }, false) == "", "no advice when nothing is wrong");
        var host = new Syncpanel.Row { Name = "H", IsLocal = true, IsHost = true, Conn = Syncpanel.Conn.Connected, Sync = Syncpanel.Sync.InStep, SyncShown = true, PingMs = -1 };
        var other = good; other.Persistent = true; other.Sync = Syncpanel.Sync.Drifting; other.Diffs = 2;
        Check(Syncpanel.Advice(new List<Syncpanel.Row> { host, other }, true).StartsWith("Cleo"), "the host sees who can press the button");
        var t = new Syncpanel.Tracker();
        var one = new List<KeyValuePair<int, string>> { new KeyValuePair<int, string>(1, "A"), new KeyValuePair<int, string>(2, "B") };
        Check(t.Gone(one, 0).Count == 0, "nobody gone while all are connected");
        var left = t.Gone(one.Take(1), 10);
        Check(left.Count == 1 && left[0].Key == 2 && left[0].Value == "B", "B vanished: listed");
        Check(t.Gone(one.Take(1), 10 + Syncpanel.Tracker.KeepSeconds - 1).Count == 1, "still listed just before the time is up");
        Check(t.Gone(one.Take(1), 10 + Syncpanel.Tracker.KeepSeconds + 1).Count == 0, "forgotten after the time");
        Check(t.Gone(one, 300).Count == 0 && t.Gone(one.Take(1), 301).Count == 1, "a player who comes back is listed afresh when dropped again");
        var k = new Syncpanel.Tracker();
        Check(k.Gone(new[] { new Syncpanel.Seen(2, "id:bo", "Bo"), new Syncpanel.Seen(3, "id:cy", "Cy") }, 0).Count == 0, "by identity: nobody gone");
        Check(k.Gone(new[] { new Syncpanel.Seen(3, "id:cy", "Cy") }, 1).Count == 1, "by identity: Bo dropped: listed");
        var back = k.Gone(new[] { new Syncpanel.Seen(5, "id:bo", "Bo"), new Syncpanel.Seen(3, "id:cy", "Cy") }, 2);
        Check(back.Count == 0, "by identity: Bo back under a new id replaces his disconnected row (" + back.Count + ")");
        var again = k.Gone(new[] { new Syncpanel.Seen(3, "id:cy", "Cy") }, 3);
        Check(again.Count == 1 && again[0].Key == 5, "by identity: dropped again, listed under his last id");
        k.Clear();
        Check(k.Gone(new Syncpanel.Seen[0], 4).Count == 0, "cleared: nobody remembered");
    }

    /// <summary>Review M11/L5: host and three joined players over PartyHub; Ann drops and rejoins under a new id.</summary>
    static void Rejoin()
    {
        FeatureSwitches.Set(FeatureSwitches.SyncPanel, true);
        bool seats = FeatureSwitches.On(FeatureSwitches.Seats);
        FeatureSwitches.Set(FeatureSwitches.Seats, false);   // a rejoin under a new id (with seats, on since #714, she keeps her id)
        var hub = new PartyHub();
        var hg = new RecoverFakeGame("sp-rh"); hg.Digest["area"] = "Oleg";
        var host = new Session(hg) { ReadySaveMinutes = 0 };
        host.StartHost(hub, "Hosty", "hosting");
        var all = new List<Session> { host };
        var ends = new Dictionary<string, PartyHubEnd>();
        var byName = new Dictionary<string, Session>();
        foreach (string name in new[] { "Ann", "Bo", "Cy" })
        {
            var g = new RecoverFakeGame("sp-" + name); g.Digest["area"] = "Oleg";
            var s = new Session(g) { PlayerKey = "key-" + name };
            string n = name;
            Func<ITransport> connect = () => { ends[n] = hub.Connect(); return ends[n]; };
            s.Join(connect(), name, "joining", connect, "mem:" + name);
            all.Add(s); byName[name] = s;
        }
        Action<double> step = secs => { for (double e = 0; e < secs; e += 0.05) foreach (Session x in all) x.Update(0.05f); };
        try
        {
            for (double e = 0; e < 10 && !all.Skip(1).All(x => x.Welcomed); e += 0.05) step(0.05);
            step(2);
            Check(host.SyncRows().Count == 4 && host.SyncRows().All(r => r.Conn == Syncpanel.Conn.Connected), "rejoin: the host lists itself and three players (" + host.SyncPanelText() + ")");
            Session ann = byName["Ann"], bo = byName["Bo"];
            int oldId = ann.LocalId;
            ends["Ann"].Disconnect(0);
            step(0.1);
            Check(host.SyncRows().Count(r => r.Conn == Syncpanel.Conn.Disconnected && r.Name == "Ann") == 1, "rejoin: Ann's drop shows as disconnected (" + host.SyncPanelText() + ")");
            // switch "seats" (on by default since #714): a rejoin gets the player's old id back; off: a new id
            bool seatsNow = FeatureSwitches.On(FeatureSwitches.Seats);
            Func<bool> idOk = () => seatsNow ? ann.LocalId == oldId : ann.LocalId != oldId;
            for (double e = 0; e < 15 && !(ann.Welcomed && idOk() && host.SyncRows().All(r => r.Conn == Syncpanel.Conn.Connected)); e += 0.05) step(0.05);
            step(2);
            var hr = host.SyncRows();
            Check(ann.Welcomed && idOk() && hr.Count == 4 && hr.Count(r => r.Name == "Ann") == 1 && hr.All(r => r.Conn == Syncpanel.Conn.Connected), "rejoin: back under " + (seatsNow ? "the same id (seats)" : "a new id") + ", Ann shows once, connected (" + host.SyncPanelText() + ")");
            var br = bo.SyncRows();
            Check(br.Count == 4 && br.Count(r => r.Name == "Ann") == 1 && br.All(r => r.Conn == Syncpanel.Conn.Connected), "rejoin: Bo's panel shows Ann once too (" + bo.SyncPanelText() + ")");
            ends["Cy"].Disconnect(0); byName["Cy"].Stop(); all.Remove(byName["Cy"]);
            step(0.5);
            Check(host.SyncRows().Count(r => r.Conn == Syncpanel.Conn.Disconnected) == 1, "rejoin: Cy left: disconnected (" + host.SyncPanelText() + ")");
            host.Stop();   // no panel poll while stopped (the light hidden): the next session must still start clean
            host.StartHost(new PartyHub(), "Hosty", "hosting");
            Check(host.SyncRows().Count == 1, "a new session: nobody from the last one shows as disconnected (" + host.SyncPanelText() + ")");
        }
        finally { foreach (Session x in all) x.Stop(); FeatureSwitches.Set(FeatureSwitches.Seats, seats); }
    }

    static void Flow(int port)
    {
        FeatureSwitches.Set(FeatureSwitches.SyncPanel, true);
        var hg = new FakeGame("sp-host"); var cg = new FakeGame("sp-c"); var c2g = new FakeGame("sp-c2");
        var host = new Session(hg); var c = new Session(cg); var c2 = new Session(c2g);
        try
        {
            Check(host.SyncRows().Count == 0 && host.SyncPanelText() == "" || host.SyncRows().Count == 1, "an idle host has at most its own row");
            host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo"); c2.Join("127.0.0.1", port, "Dax");
            Until(() => c.Welcomed && c2.Welcomed, 30, host, c, c2);
            Until(() => host.SyncRows().Count(r => r.Sync == Syncpanel.Sync.InStep) == 3 && host.SyncRows().All(r => r.IsLocal || r.PingMs >= 0), 30, host, c, c2);
            Until(() => { var q = c.SyncRows(); return q.Count == 3 && q[1].IsHost && q[1].PingMs >= 0; }, 30, host, c, c2);   // the joined copy's own ping to the host comes a little later (slow CI)
            var hr = host.SyncRows();
            Check(hr.Count == 3 && hr[0].IsHost && hr[0].IsLocal && hr.Count(r => !r.IsHost) == 2, "the host lists itself and one row per joined player (" + host.SyncPanelText() + ")");
            Check(hr.All(r => r.Conn == Syncpanel.Conn.Connected), "all connected");
            var cr = c.SyncRows();
            Check(cr.Count == 3 && cr[0].IsLocal && cr[1].IsHost && cr[1].PingMs >= 0, "a joined copy lists itself, the host with a ping, and the other player (" + c.SyncPanelText() + ")");
            Check(cr[2].Name == "Dax" && !cr[2].SyncShown, "another joined player's sync state is not guessed");
            // c2 drops: the host lists it as disconnected.
            c2.Stop();
            Until(() => host.SyncRows().Any(r => r.Conn == Syncpanel.Conn.Disconnected), 30, host, c);
            var after = host.SyncRows();
            Check(after.Count == 3 && after.Count(r => r.Conn == Syncpanel.Conn.Disconnected) == 1 && after.First(r => r.Conn == Syncpanel.Conn.Disconnected).Name == "Dax", "the player who left is listed as disconnected (" + host.SyncPanelText() + ")");
            FeatureSwitches.Set(FeatureSwitches.SyncPanel, false);
            Check(host.SyncRows().Count == 0 && c.SyncRows().Count == 0, "switch off: no rows");
            FeatureSwitches.Set(FeatureSwitches.SyncPanel, true);
            c.Stop();
            Check(c.SyncRows().Count == 0, "a copy that left has no rows");
        }
        finally { host.Stop(); c.Stop(); c2.Stop(); }
    }
}

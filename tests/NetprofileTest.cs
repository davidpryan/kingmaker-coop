// The network test tier: the session's main flows under the named simulated networks (NetProfile.All: "good-wifi",
// "bad-link"), with loss per Steam-sized packet and a capped upload, on the in-memory link and the simulated clock of
// LifeTest (no ports, no sleeps). Flows: join, orders, a tracked request and its answer, a resync request (ask, host
// saves, client loads), a save transfer. C7: the party profiles (NetProfile.Party: "four-home", a shared host upload
// and one slow joiner) run three joiners and one save sent to all of them.
//
// Tiers: the normal suite runs every profile with one seed. COOP_TEST_NET=<n> (or "full" = 5) runs n seeds per profile
// and adds the same join and save over the Steam transport with a fake Steam (real seconds, so slower):
//     COOP_TEST_NET=full tools/test-quiet.sh Netprofile
// What loss means here: TCP and Steam's reliable sends (all the mod uses) never lose or reorder a message; a lost packet
// is sent again, and everything behind it on that connection waits. LagTransport models exactly that.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class NetprofileTest
{
    static int failed;
    static string _tag = "";
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[net] " + _tag + what); if (!ok) failed++; }
    static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
    static string S(double seconds) { return seconds.ToString("0.0", Inv) + " s"; }

    /// <summary>Seeds per profile: 1, or what COOP_TEST_NET says ("full"/"on" = 5, a number = that many, at most 50).</summary>
    public static int Seeds()
    {
        string v = Environment.GetEnvironmentVariable("COOP_TEST_NET");
        if (string.IsNullOrWhiteSpace(v) || v.Trim() == "0") return 1;
        int n;
        if (int.TryParse(v.Trim(), out n)) return Math.Max(1, Math.Min(n == 1 ? 5 : n, 50));
        return 5;
    }

    public static int Run()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        double simulated = 0;
        int seeds = Seeds();
        try
        {
            Profiles();
            foreach (NetProfile p in NetProfile.All)
                for (int seed = 1; seed <= seeds; seed++)
                {
                    _tag = p.Name + " seed " + seed + ": ";
                    simulated += Flows(p, seed);
                }
            foreach (NetProfile p in NetProfile.Party) { _tag = p.Name + " party: "; simulated += Party(p); }   // C7
            if (seeds > 1)
                foreach (NetProfile p in NetProfile.All) { _tag = p.Name + " steam: "; Steam(p); }
            else Console.WriteLine("info [net] the Steam-transport flows and more seeds run with COOP_TEST_NET=full");
        }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        _tag = "";
        Console.WriteLine((failed == 0 ? "NET PASSED" : "NET " + failed + " FAILED") + " (" + NetProfile.All.Length + " profiles x " + seeds + " seed(s), "
            + (int)simulated + " simulated s in " + watch.ElapsedMilliseconds + " ms)");
        return failed;
    }

    /// <summary>The profiles themselves and lag.txt naming one. No ports.</summary>
    static void Profiles()
    {
        NetProfile good, bad, any;
        bool both = NetProfile.TryGet("good-wifi", out good) & NetProfile.TryGet("bad-link", out bad);
        Check(both && good.LossPercent < bad.LossPercent && good.LatencyMs < bad.LatencyMs,
            "two standard profiles, good-wifi milder than bad-link (" + good + "; " + bad + ")");
        Check(NetProfile.TryGet("Good Wifi", out any) && any.Name == "good-wifi" && NetProfile.TryGet("BAD_LINK", out any) && any.Name == "bad-link" && !NetProfile.TryGet("dialup", out any) && !NetProfile.TryGet("", out any),
            "names ignore case, spaces and underscores; an unknown name is no profile");
        double l, j, loss, up, pk;
        Check(LagTransport.TryParseSettings("﻿bad-link  # soak: lag-every 20\r\n", out l, out j, out loss, out up, out pk) && l == bad.LatencyMs && j == bad.JitterMs && loss == bad.LossPercent && up == bad.UploadKBps && pk == bad.PacketBytes,
            "lag.txt holding a profile name sets all five numbers from it (byte-order mark and comment ignored)");
        Check(LagTransport.TryParseSettings("150 50 5", out l, out j, out loss, out up, out pk) && l == 150 && pk == -1 && !LagTransport.TryParseSettings("dialup", out l, out j, out loss, out up, out pk),
            "numbers still work as before; an unknown name is still refused");
        NetProfile home;
        LagTransport fromFile = LagTransport.FromSettings("Four_Home # three joiners\r\n", new RecordingTransport());
        LagTransport fromNumbers = LagTransport.FromSettings("150 50 5 1024", new RecordingTransport());
        Check(NetProfile.TryGet("four_home", out home) && fromFile != null && Math.Abs(fromFile.SharedUploadBytesPerSecond - home.SharedUploadKBps * 1024) < 1e-6
              && fromFile.SlowLinkOrdinal == 2 && Math.Abs(fromFile.SlowLinkBytesPerSecond - 250 * 1024) < 1e-6
              && fromNumbers != null && fromNumbers.SharedUploadBytesPerSecond == 0 && fromNumbers.BytesPerSecond == 1024 * 1024 && fromNumbers.PacketBytes == LagTransport.SteamPacketBytes
              && LagTransport.FromSettings("dialup", new RecordingTransport()) == null,
            "C7 lag.txt naming four-home gives its shared upload and slow link (" + home + "); numbers make the same link as before; nonsense makes none");
        LagTransport t = bad.Wrap(new RecordingTransport());
        Check(Math.Abs(t.LatencySeconds - 0.2) < 1e-9 && Math.Abs(t.LossFraction - 0.05) < 1e-9 && t.PacketBytes == LagTransport.SteamPacketBytes && Math.Abs(t.BytesPerSecond - 256 * 1024) < 1e-6,
            "a profile makes the LagTransport it names (" + t.Describe() + ")");
    }

    /// <summary>Join, orders, a tracked request, a resync request and a save transfer on one rig.</summary>
    static double Flows(NetProfile p, int seed)
    {
        var r = new LifeRig(seed: seed * 2, net: p);
        r.H.ReadySaveMinutes = 0;
        var hostLink = (LagTransport)r.H.Net; var clientLink = (LagTransport)r.C.Net;

        // join
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 30);
        double joinedAt = r.T;
        Check(joined, "the client joins and is in step (" + (joined ? S(joinedAt) : "not within 30 s, " + r.C.Phase + " / " + r.C.Status) + ")");
        r.H.Assign("u-amiri", r.C.LocalId);
        r.Step(3);

        // orders: every one arrives on the host, in the order given, whatever was lost and sent again
        int before = r.HG.Executed.Count(c => c.UnitId == "u-amiri");
        for (int i = 0; i < 20; i++)
        {
            r.C.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true, X = 1000 + i });
            r.Step(0.25);
        }
        r.Until(() => r.HG.Executed.Count(c => c.UnitId == "u-amiri") - before >= 20, 15);
        var got = r.HG.Executed.Where(c => c.UnitId == "u-amiri").Skip(before).Select(c => (int)c.X).ToList();
        Check(got.SequenceEqual(Enumerable.Range(1000, 20)), "20 orders reach the host complete and in order (" + got.Count + " arrived)");

        // a tracked request (#430 Hostask fields) and the host's answer
        int asked = r.HG.GameMessages.Count, acks = r.CG.GameMessages.Count(m => m.Contains(":" + Hostask.AckTopic + ":"));
        double askAt = r.T;
        r.C.SendGame("net.ask", new Dictionary<string, string> { { "user", "u-amiri" }, { Hostask.KeyField, "net:ask" }, { Hostask.ReqField, "1" }, { Hostask.EpochField, "0" } });
        bool reached = r.Until(() => r.HG.GameMessages.Skip(asked).Any(m => m.Contains(":net.ask:")), 15);
        double reachedAt = r.T;
        bool answered = r.Until(() => r.CG.GameMessages.Count(m => m.Contains(":" + Hostask.AckTopic + ":")) > acks, 15);
        Check(reached && answered, "a request reaches the host and its answer comes back (there " + (reached ? S(reachedAt - askAt) : "never") + ", round trip " + (answered ? S(r.T - askAt) : "never") + ")");

        // a resync request: the client asks, the host saves, the client loads it and is in step again
        int saves = r.HG.SavesStarted, loads = r.CG.Loads;
        double resyncAt = r.T;
        r.C.SendResync(byHand: true);   // straight to the save (RequestResync tries a live catch-up first, which an in-step copy needs no save for)
        bool loaded = r.Until(() => r.CG.Loads > loads, 40);
        double loadedAt = r.T;
        bool back = r.Until(() => r.C.Phase == SessionPhase.InStep && r.CG.InGame, 40);
        Check(loaded && back && r.HG.SavesStarted == saves + 1, "a resync request: one save on the host, loaded by the client, in step again (load after " + (loaded ? S(loadedAt - resyncAt) : "never") + ", " + (r.HG.SavesStarted - saves) + " saves, " + r.C.Phase + ")");

        // a 3 MB save; the limit allows for the upload speed, then slack for losses and the client's load
        var bytes = new byte[3 * 1024 * 1024 + 333]; new Random(seed).NextBytes(bytes);
        File.WriteAllBytes(Path.Combine(r.HG.SaveFolder, "Camp.zks"), bytes);
        loads = r.CG.Loads;
        double sentAt = r.T, limit = (p.UploadKBps > 0 ? bytes.Length / (p.UploadKBps * 1024) : 0) * 1.5 + 15;
        r.H.SendLatestSave();
        loaded = r.Until(() => r.CG.Loads > loads, limit);
        bool intact = r.CG.LoadedBytes != null && r.CG.LoadedBytes.SequenceEqual(bytes);
        Check(loaded && intact, "a 3 MB save arrives intact and is loaded within " + S(limit) + " (" + (loaded ? S(r.T - sentAt) : "not loaded") + (intact ? "" : ", bytes differ") + ")");
        r.Until(() => r.C.Phase == SessionPhase.InStep && r.CG.InGame, 40);
        r.Step(5);

        Check(r.C.Phase == SessionPhase.InStep && r.LostLines == 0 && r.C.Mode == SessionMode.Client,
            "in step at the end, nobody counted as lost (" + r.C.Phase + ", " + r.LostLines + " lost lines; host link: " + hostLink.Sent + " sent, " + hostLink.Resent + " packets resent; client link: " + clientLink.Resent + " resent)");
        r.Stop();
        return r.T;
    }

    /// <summary>
    /// C7: three joiners under a party profile (four-home: the host's 1.2 MB/s upload shared by all, the second joiner
    /// at 250 KB/s): all join, then one 3 MB save goes to all three. Before C7 every link had its own full speed, so
    /// the fan-out took as long as one transfer; now it cannot beat the shared upload, and the slow joiner its link.
    /// Whether the fast joiners wait for the slow one is C1/C2 (Session.PumpSave); this only reports their times.
    /// </summary>
    static double Party(NetProfile p)
    {
        double start = LifeGame.Clock, t = 0;
        var hub = new PartyHub();
        var hg = new LifeGame("np-h") { SaveSeconds = 2, LoadSeconds = 3 };
        var h = new Session(hg) { ReadySaveMinutes = 0 };
        var hostLink = p.Wrap(hub, () => LifeGame.Clock, 31);
        h.StartHost(hostLink, "H", "hosting");
        var games = new List<LifeGame>(); var joiners = new List<Session>();
        Action<double> step = seconds =>
        {
            for (double e = 0; e < seconds; e += 0.05)
            {
                t += 0.05; LifeGame.Clock += 0.05;
                foreach (Session s in new[] { h }.Concat(joiners)) { s.SaveWorker.WaitIdle(10000); s.Update(0.05f); }
            }
        };
        Func<Func<bool>, double, bool> until = (done, seconds) => { for (double e = 0; e < seconds && !done(); e += 0.25) step(0.25); return done(); };
        try
        {
            for (int i = 0; i < 3; i++)
            {
                var g = new LifeGame("np-c" + i) { SaveSeconds = 2, LoadSeconds = 3 };
                var s = new Session(g) { PlayerKey = "np-key-" + i };
                s.Join(p.Wrap(hub.Connect(), () => LifeGame.Clock, 40 + i), "C" + i, "joining");
                games.Add(g); joiners.Add(s);
                step(0.5);
            }
            bool joined = until(() => joiners.All(s => s.Welcomed && s.Phase == SessionPhase.InStep), 60);
            Check(joined && h.Mode == SessionMode.Host, "three joiners join and are in step (" + string.Join(", ", joiners.Select(s => s.Phase.ToString()).ToArray()) + ", " + S(t) + ")");
            step(3);
            int slowConn = hub.Ends.Keys.FirstOrDefault(c => hostLink.LinkBytesPerSecond(c) > 0);
            Check(slowConn > 0 && hub.Ends.Keys.Count(c => hostLink.LinkBytesPerSecond(c) > 0) == 1, "exactly one joiner's link is the slow one (connection " + slowConn + ": " + hostLink.Describe() + ")");

            var bytes = new byte[3 * 1024 * 1024 + 333]; new Random(7).NextBytes(bytes);
            File.WriteAllBytes(Path.Combine(hg.SaveFolder, "Camp.zks"), bytes);
            int[] loads = games.Select(g => g.Loads).ToArray();
            double sentAt = t;
            var doneAt = new double[3];
            h.SendLatestSave();
            for (double e = 0; e < 90 && doneAt.Any(d => d == 0); e += 0.25)
            {
                step(0.25);
                for (int i = 0; i < 3; i++) if (doneAt[i] == 0 && games[i].Loads > loads[i]) doneAt[i] = t - sentAt;
            }
            bool intact = games.All(g => g.LoadedBytes != null && g.LoadedBytes.SequenceEqual(bytes));
            int slowIndex = slowConn - 1;   // PartyHub numbers its ends 1, 2, 3 in the order they joined
            double total = 3.0 * bytes.Length / (p.SharedUploadKBps * 1024), slowOnly = bytes.Length / (p.SlowLinkKBps * 1024);
            Check(doneAt.All(d => d > 0) && intact, "the 3 MB save reaches all three intact (" + string.Join(", ", doneAt.Select(S).ToArray()) + ")");
            Check(doneAt.Max() >= total - 0.5 && slowIndex >= 0 && slowIndex < 3 && doneAt[slowIndex] >= slowOnly,
                "the fan-out is held to the shared upload (" + S(total) + " for three copies) and the slow joiner to its link (" + S(slowOnly) + "); slowest " + S(doneAt.Max()) + ", slow joiner " + (slowIndex >= 0 && slowIndex < 3 ? S(doneAt[slowIndex]) : "?"));
            Console.WriteLine("info [net] " + _tag + "save fan-out times " + string.Join(", ", doneAt.Select(S).ToArray()) + " (slow joiner C" + slowIndex + "; C1/C2: do the fast ones wait for it?)");
        }
        finally { h.Stop(); foreach (Session s in joiners) s.Stop(); }
        return LifeGame.Clock - start;
    }

    // ---------------------------------------------------------------- the Steam transport with a fake Steam (full tier)

    static double _clock;
    const float Dt = 0.05f;
    static void Step(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += Dt) { _clock += Dt; foreach (var x in s) x.Update(Dt); TW.Nap(1); } }

    /// <summary>Join through a fake Steam lobby and a 2 MB save in Steam pieces, the profile's network between the
    /// session and the Steam transport. The Steam transport's knocking runs on real seconds, so this takes real time.</summary>
    static void Steam(NetProfile p)
    {
        var hub = new FakeSteamHub { MaxPacket = 1024 * 1024, FailEvery = 5 };
        var hs = new FakeSteam(hub, 201); var cs = new FakeSteam(hub, 202);
        var hg = new FakeGame("net-sh"); var cg = new FakeGame("net-sc");
        var save = new byte[2 * 1024 * 1024 + 99]; new Random(7).NextBytes(save);
        File.WriteAllBytes(Path.Combine(hg.SaveFolder, "Big.zks"), save);
        var h = new Session(hg) { AutoSendSaves = false }; var c = new Session(cg);
        h.TransferClock = () => _clock; c.TransferClock = () => _clock;
        h.WrapTransport = t => p.Wrap(t, () => _clock, 71); c.WrapTransport = t => p.Wrap(t, () => _clock, 72);
        try
        {
            var ht = P2PTransport.Host(hs, "TestMod");
            h.StartHost(ht, "H", "Opening a Steam lobby..."); Step(1, h);
            c.Join(P2PTransport.Join(cs, ht.LobbyId, "TestMod"), "C", "Joining through Steam...");
            for (int i = 0; i < 600 && c.Status != "Joined"; i++) { Step(0.05, h, c); TW.Nap(10); }
            Step(3, h, c);
            Check(c.Status == "Joined", "joined through the (fake) Steam lobby (" + c.Status + ")");
            h.SendLatestSave();
            double started = _clock, doneAt = -1, limit = save.Length / (Math.Max(1, p.UploadKBps) * 1024) * 1.5 + 20;
            for (int i = 0; i < (int)(limit / Dt) && doneAt < 0; i++) { Step(0.05, h, c); if (cg.LoadedBytes != null) doneAt = _clock; }
            Check(cg.LoadedBytes != null && cg.LoadedBytes.SequenceEqual(save), "a 2 MB save arrives intact over Steam pieces with refused sends (" + (doneAt < 0 ? "not within " + S(limit) : S(doneAt - started)) + ")");
        }
        finally { h.Stop(); c.Stop(); }
    }
}

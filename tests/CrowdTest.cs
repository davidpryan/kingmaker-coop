// Crowd stress test (test bot: crowd-spawn, crowd-waves, crowd-report; scenarios crowd-40, crowd-100, crowd-aoe):
// where the units stand, the wave timer, the words, the snapshot counters in Session, the report line, and a
// 100-unit fight snapshot held to a size budget so growth of the snapshot format is caught without the game.
// Not part of the mod. Build together with LoopbackTest.cs. TCP ports 12970-12979.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class CrowdTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) failed++; }
    static string N(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }

    /// <summary>
    /// One unit as the host's Snapshot() sends it in a fight (GameBridge.Snapshot): a game unique id (a 36-character
    /// guid), position, damage, blueprint guid and faction (sent while in combat), the attack factions, three timed
    /// buffs, and a velocity and a move intent (#452) while it moves. Deliberately on the heavy side of a typical enemy.
    /// </summary>
    static UnitSnapshot FightUnit(int i)
    {
        var r = new Random(1000 + i);
        Func<string> guid32 = () => { var b = new byte[16]; r.NextBytes(b); return string.Concat(b.Select(x => x.ToString("x2")).ToArray()); };
        var u = new UnitSnapshot
        {
            UnitId = new Guid(Enumerable.Range(0, 16).Select(k => (byte)r.Next(256)).ToArray()).ToString(),
            X = (float)(r.NextDouble() * 200 - 100), Y = (float)(r.NextDouble() * 10), Z = (float)(r.NextDouble() * 200 - 100),
            Damage = r.Next(0, 60), InCombat = true,
            BlueprintGuid = guid32(), FactionGuid = guid32(),
            HasAttackFactions = true, AttackFactions = new List<string> { guid32() },
            HasBuffs = true,
            HasVelocity = i % 2 == 0, VX = (float)r.NextDouble() * 4, VZ = (float)r.NextDouble() * 4,
        };
        // #452: a moving unit also carries its move intent (switch "motion" on the host), relative and with a speed.
        if (u.HasVelocity) u.Motion = new MotionIntent { Kind = MotionKind.Move, X = u.X + 12.3f, Y = u.Y, Z = u.Z - 7.1f, Walk = 1, Speed = 4.5f, Approach = 1.2f };
        for (int b = 0; b < 3; b++) u.Buffs.Add(new BuffSnapshot { Guid = guid32(), SecondsLeft = b == 0 ? -1f : (float)(r.NextDouble() * 60) });
        return u;
    }

    static List<UnitSnapshot> Fight(int n) { return Enumerable.Range(0, n).Select(FightUnit).ToList(); }

    static int Encoded(List<UnitSnapshot> units)
    {
        return Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = "0123456789abcdef0123456789abcdef", Units = units, HasClock = true, HostTime = 1234.5, HostGameHours = 100 }).Length;
    }

    static double MinGap(List<float[]> p)
    {
        double m = double.MaxValue;
        for (int i = 0; i < p.Count; i++)
            for (int j = i + 1; j < p.Count; j++)
                m = Math.Min(m, Math.Sqrt((p[i][0] - p[j][0]) * (p[i][0] - p[j][0]) + (p[i][1] - p[j][1]) * (p[i][1] - p[j][1])));
        return m;
    }

    public static int Run()
    {
        // 2026-12-06: every opt-in is on by default now; this suite measures whole snapshots, so it pins snapdelta off (SnapdeltaTest covers the delta path)
        FeatureSwitches.Set(FeatureSwitches.SnapDelta, false);
        try { return RunPinned(); } finally { FeatureSwitches.Set(FeatureSwitches.SnapDelta, true); }
    }
    static int RunPinned()
    {
        failed = 0;

        // ---- where the units stand
        var ring40 = Crowd.Ring(40, 6f, 2.5f);
        Check(ring40.Count == 40 && ring40.All(p => Math.Sqrt(p[0] * p[0] + p[1] * p[1]) >= 5.99), "ring: 40 units, none nearer than the first ring (6 m)");
        Check(MinGap(ring40) >= 2.5 * 0.9, "ring: neighbours stand about gap apart (closest " + N(MinGap(ring40)) + " m)");
        var ring100 = Crowd.Ring(100, 6f, 2.5f);
        Check(ring100.Count == 100 && Crowd.Extent(ring100) < 25 && MinGap(ring100) >= 2.25, "ring: 100 units within " + N(Crowd.Extent(ring100)) + " m of the centre (closest pair " + N(MinGap(ring100)) + " m)");
        Check(Crowd.Ring(100, 6f, 2.5f).Zip(ring100, (x, y) => x[0] == y[0] && x[1] == y[1]).All(b => b), "ring: the same on every call (every copy and run)");
        Check(Crowd.Ring(0, 6, 2).Count == 0 && Crowd.Ring(3, 0, 0).Count == 3 && MinGap(Crowd.Ring(3, 0, 0)) >= 0.5, "ring: nothing for 0; radius and gap below the minimum are raised");
        var cluster = Crowd.Cluster(12, 1.5f);
        Check(cluster.Count == 12 && cluster[0][0] == 0 && cluster[0][1] == 0 && Crowd.Extent(cluster) <= 3.01, "cluster: 12 units packed within " + N(Crowd.Extent(cluster)) + " m (a fireball's 6 m radius holds them all)");

        // ---- the words
        var o = new Crowd.Options();
        Check(Crowd.Parse(new[] { "crowd-spawn", "40" }, 2, o) == null && o.Blueprint == "enemy" && !o.Cluster && o.SideOrDefault == "enemy" && o.Near == "0", "words: the defaults are the game's test enemy in rings, side enemy (" + o.Describe() + ")");
        o = new Crowd.Options();
        Check(Crowd.Parse(new[] { "crowd-spawn", "12", "bp", "goblin", "cluster", "near", "{mine}", "dist", "10", "gap", "1.5", "hp", "8", "enemy" }, 2, o) == null
            && o.Blueprint == "goblin" && o.Cluster && o.Near == "{mine}" && o.Dist == 10f && o.Gap == 1.5f && o.Hp == 8 && o.SideOrDefault == "enemy", "words: every option is read (" + o.Describe() + ")");
        Check(new Crowd.Options { Blueprint = "goblin" }.SideOrDefault == "asis" && new Crowd.Options { Blueprint = "vendor" }.SideOrDefault == "neutral", "words: the side follows spawn's rule when none is given");
        Check(Crowd.Parse(new[] { "x", "dist", "99" }, 1, new Crowd.Options()).StartsWith("fail: dist") && Crowd.Parse(new[] { "x", "gap", "0.1" }, 1, new Crowd.Options()).StartsWith("fail: gap")
            && Crowd.Parse(new[] { "x", "hp", "0" }, 1, new Crowd.Options()).StartsWith("fail: hp") && Crowd.Parse(new[] { "x", "loud" }, 1, new Crowd.Options()).Contains("'loud'"), "words: bad values and unknown words fail");
        Check(Crowd.Count("40") == 40 && Crowd.Count("200") == 200 && Crowd.Count("201") == -1 && Crowd.Count("0") == -1 && Crowd.Count("x") == -1, "words: a count is 1 to " + Crowd.MaxUnits);

        // ---- reinforcement waves on a timer
        var waves = new Crowd.Waves();
        Check(!waves.Active && !waves.Due(0) && waves.Describe(0) == "no waves", "waves: none before start");
        waves.Start(100, 3, 20, 15);
        Check(waves.Active && !waves.Due(110) && waves.Due(115) && waves.Out == 1, "waves: the first comes after one interval");
        Check(!waves.Due(116) && !waves.Due(129) && waves.Due(130) && waves.Out == 2, "waves: one per interval, not twice in one");
        Check(waves.Due(200) && waves.Out == 3 && !waves.Active && !waves.Due(400) && waves.Describe(400) == "all 3 wave(s) of 20 out", "waves: a late poll brings one wave, never several; then all are out");
        waves.Start(0, 4, 5, 10);
        waves.Due(50);
        Check(!waves.Due(52) && waves.NextAt >= 55, "waves: after a late wave the next is at least half an interval away (" + N(waves.NextAt) + ")");

        // ---- a 100-unit fight snapshot against its budget (no game needed)
        int one = Encoded(Fight(1)), size40 = Encoded(Fight(40)), size100 = Encoded(Fight(100)), size200 = Encoded(Fight(200));
        double perUnit = (size100 - one) / 99.0;
        Console.WriteLine("info crowd snapshot sizes (fight units: 36-char id, blueprint, faction, 1 attack faction, 3 buffs, velocity on half): 1 unit "
            + one + " B, 40 units " + size40 + " B, 100 units " + size100 + " B, 200 units " + size200 + " B; " + N(perUnit) + " B per unit; budget "
            + Crowd.BytesPerUnitBudget + " B per unit (" + (Crowd.BytesPerUnitBudget * 100) + " B for 100); at 4 snapshots/s, 100 units = "
            + N(size100 * 4 / 1024.0) + " KB/s per player");
        Check(size100 <= Crowd.BytesPerUnitBudget * 100, "snapshot: 100 fight units encode to " + size100 + " bytes, within the budget of " + (Crowd.BytesPerUnitBudget * 100));
        Check(size200 < Protocol.MaxMessageBytes / 4, "snapshot: even 200 units stay far below the wire limit (" + size200 + " of " + Protocol.MaxMessageBytes + ")");
        var back = Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = "a", Units = Fight(100) }));
        Check(back.Units.Count == 100 && back.Units[7].UnitId == FightUnit(7).UnitId && back.Units[7].Buffs.Count == 3 && back.Units[8].HasVelocity, "snapshot: the 100 units come back whole");

        // ---- the counters in Session and the report, over a loopback session with 100 units in the host's area
        {
            int port = 12970;
            var hg = new FakeGame("crowd-h"); var cg = new FakeGame("crowd-c");
            var crowd = Fight(100);
            hg.SnapshotOverride = () => crowd;
            var host = new Session(hg); host.AutoSendSaves = false; host.StartHost(port, "Hosty");
            var c = new Session(cg);
            c.Join("127.0.0.1", port, "Cleo");
            double clock = 0;
            Action<double> run = s => { for (double t = 0; t < s; t += 0.25) { host.Update(0.25f); c.Update(0.25f); clock += 0.25; TW.Nap(6); } };
            for (int i = 0; i < 80 && !c.Welcomed; i++) run(0.25);
            Check(c.Welcomed && host.PlayerCount == 2, "loopback: joined");
            run(1);
            var h0 = Crowd.Sample.Take(host, clock); var c0 = Crowd.Sample.Take(c, clock);
            run(5);
            var h1 = Crowd.Sample.Take(host, clock); var c1 = Crowd.Sample.Take(c, clock);
            long sent; host.SnapshotBytesTo.TryGetValue(c.LocalId, out sent);
            int sentN; host.SnapshotsSentTo.TryGetValue(c.LocalId, out sentN);
            Check(sent > 0 && sentN > 0 && host.LastSnapshotUnits == 100 && host.MaxSnapshotBytes >= host.LastSnapshotBytes,
                "host: counts snapshot bytes per player (" + sent + " bytes in " + sentN + " snapshots to player " + c.LocalId + "), the newest is " + host.LastSnapshotBytes + " bytes for " + host.LastSnapshotUnits + " units");
            Check(Math.Abs(host.LastSnapshotBytes - size100) < 64, "host: the snapshot the session sends is the size the budget test measured (" + host.LastSnapshotBytes + " vs " + size100 + ")");
            Check(c.SnapshotsReceived > 0 && c.SnapshotBytesReceived > 0 && c.LastSnapshotUnits == 100 && c.LastSnapshotBytes == host.LastSnapshotBytes,
                "client: counts snapshots received (" + c.SnapshotsReceived + ", " + c.SnapshotBytesReceived + " bytes), the newest has the host's 100 units and size");
            string hr = Crowd.Report(h0, h1, 104), cr = Crowd.Report(c0, c1, 104);
            Console.WriteLine("info " + hr);
            Console.WriteLine("info " + cr);
            double rate = (double)Crowd.Up(h0.BytesTo[c.LocalId], h1.BytesTo[c.LocalId]) / (h1.At - h0.At);
            Console.WriteLine("info crowd loopback: 100 units, " + N(rate / 1024) + " KB/s of snapshots to player " + c.LocalId + " (" + N(Crowd.Up(h0.SnapsTo[c.LocalId], h1.SnapsTo[c.LocalId]) / (h1.At - h0.At)) + " snapshots/s)");
            Check(hr.StartsWith("crowd 5.0 s on the host: 104 unit(s)") && hr.Contains("player " + c.LocalId + " ") && hr.Contains("KB/s") && hr.Contains("for 100 unit(s)") && !hr.Contains("OVER")
                && hr.Contains("state checks") && hr.Contains("catch-ups asked") && hr.Contains("save repairs: in place") && hr.Contains("mod frame cost"), "report (host): bytes/s per player, size, per unit, frame cost, checks, catch-ups, repairs");
            Check(cr.Contains("on the client") && cr.Contains("snapshots received") && cr.Contains(" differing)") && !cr.Contains("snapshots sent per player"), "report (client): what it received and its state checks");
            Check(rate > 0 && rate < size100 * 5, "loopback: about four snapshots a second reach the player, not more (" + N(rate) + " B/s)");
            Check(Crowd.Verdict(h1) == null, "verdict: nothing to fail on for 100 fight units");
            host.Stop(); c.Stop();
            Check(host.SnapshotBytesTo.Count == 0 && host.LastSnapshotBytes == 0 && c.SnapshotsReceived == 0, "stop: the counters start again with the next session");
        }

        // ---- the report's arithmetic without a session
        {
            var a = new Crowd.Sample { At = 10, Host = true, Frames = 100, FrameMsTotal = 50, Checks = 2, CatchUpsAsked = 1 };
            a.BytesTo[1] = 1000; a.SnapsTo[1] = 4;
            var b = new Crowd.Sample { At = 20, Host = true, Frames = 700, FrameMsTotal = 650, FramesOver4 = 3, FramesOver16 = 1, Checks = 5, ChecksDiffering = 1, CatchUpsAsked = 2, CatchUpsApplied = 1, StoryResyncs = 1, LastBytes = 50000, LastUnits = 100, MaxBytes = 60000, MaxUnits = 120 };
            b.BytesTo[1] = 1000 + 10 * 40 * 1024; b.SnapsTo[1] = 44; b.BytesTo[2] = 20480; b.SnapsTo[2] = 2;
            string r = Crowd.Report(a, b, 130);
            Check(r.Contains("player 1 40.0 KB/s (4.0/s, 400.0 KB)") && r.Contains("player 2 2.0 KB/s (0.2/s, 20.0 KB)"), "report: bytes per second per player over the window (" + r.Substring(0, Math.Min(r.Length, 60)) + "...)");
            Check(r.Contains("600 frames avg 1.00 ms, over 4/16 ms 3/1") && r.Contains("state checks 3 (1 differing)") && r.Contains("catch-ups asked 1 applied 1") && r.Contains("story saves 1"), "report: frame cost and counters over the window only");
            Check(r.Contains("(500 B/unit, OVER the budget of " + Crowd.BytesPerUnitBudget + ")") && Crowd.Verdict(b) != null && Crowd.Verdict(b).Contains("per unit"), "report: a snapshot over budget per unit is named, and the strict verdict fails on it");
            var restarted = new Crowd.Sample { At = 30, Checks = 1, Frames = 10, FrameMsTotal = 5 };
            Check(Crowd.Up(5, 1) == 1 && Crowd.Report(b, restarted, 0).Contains("state checks 1 (0 differing)"), "report: a counter that went down (new session) counts from zero");
        }

        Console.WriteLine(failed == 0 ? "CROWD ALL PASSED" : "CROWD " + failed + " FAILED");
        return failed;
    }
}

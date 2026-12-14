// Issue #435: the joined copy's message cost in a crowd. The pacer that makes the host's new units a few per frame
// (src/Spawnpace.cs), the pooled strings of snapshot decoding (Protocol.ReadPooled), the message budget per frame
// (Session.MessageBudgetMs), and a benchmark: 160-unit fight snapshots through a loopback session, with the time
// and the allocations per snapshot on the joined copy printed as "info" lines. TCP ports 12990-12993.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using KingmakerCoop;
using KingmakerCoop.Net;

static class SpawnpaceTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[spawnpace] " + what); if (!ok) failed++; }
    static string N(double v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }

    /// <summary>Bytes this thread allocated so far (Mono 6 and .NET have it), or -1.</summary>
    static readonly System.Reflection.MethodInfo _allocated = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
    static long Allocated() { return _allocated == null ? -1 : (long)_allocated.Invoke(null, null); }

    /// <summary>One fight unit as CrowdTest builds it (a 36-character id, blueprint, faction, one attack faction, three buffs).</summary>
    static UnitSnapshot FightUnit(int i)
    {
        var r = new Random(5000 + i);
        Func<string> guid32 = () => { var b = new byte[16]; r.NextBytes(b); return string.Concat(b.Select(x => x.ToString("x2")).ToArray()); };
        var u = new UnitSnapshot
        {
            UnitId = new Guid(Enumerable.Range(0, 16).Select(k => (byte)r.Next(256)).ToArray()).ToString(),
            X = (float)(r.NextDouble() * 200 - 100), Y = (float)(r.NextDouble() * 10), Z = (float)(r.NextDouble() * 200 - 100),
            Damage = r.Next(0, 60), InCombat = true, BlueprintGuid = guid32(), FactionGuid = guid32(),
            HasAttackFactions = true, AttackFactions = new List<string> { guid32() }, HasBuffs = true,
            HasVelocity = i % 2 == 0, VX = (float)r.NextDouble() * 4, VZ = (float)r.NextDouble() * 4,
        };
        for (int b = 0; b < 3; b++) u.Buffs.Add(new BuffSnapshot { Guid = guid32(), SecondsLeft = b == 0 ? -1f : (float)(r.NextDouble() * 60) });
        return u;
    }

    static string Flat(UnitSnapshot u)
    {
        return u.UnitId + "|" + u.X + "|" + u.Y + "|" + u.Z + "|" + u.Damage + "|" + u.Dead + u.FinallyDead + "|" + u.BlueprintGuid + "|" + u.InCombat + "|" + u.FactionGuid
            + "|" + u.HasAttackFactions + ":" + string.Join(",", u.AttackFactions.ToArray()) + "|" + u.HasBuffs + ":" + string.Join(",", u.Buffs.Select(b => b.Guid + "=" + b.SecondsLeft).ToArray())
            + "|" + u.HasVelocity + (u.HasVelocity ? u.VX + "," + u.VZ : "");
    }

    /// <summary>The snapshot part of Decode as it was before #435 (every string read new): the reference for equality and allocations.</summary>
    static List<UnitSnapshot> PlainDecode(byte[] data)
    {
        var list = new List<UnitSnapshot>();
        using (var r = new BinaryReader(new MemoryStream(data), Encoding.UTF8))
        {
            r.ReadByte(); r.ReadString();
            int n = r.ReadInt32();
            for (int i = 0; i < n; i++)
            {
                var u = new UnitSnapshot { UnitId = r.ReadString(), X = r.ReadSingle(), Y = r.ReadSingle(), Z = r.ReadSingle(), Damage = r.ReadInt32() };
                byte life = r.ReadByte(); u.Dead = life != 0; u.FinallyDead = life == 2;
                u.BlueprintGuid = r.ReadString(); u.InCombat = r.ReadBoolean(); u.FactionGuid = r.ReadString();
                u.HasAttackFactions = r.ReadBoolean();
                if (u.HasAttackFactions) { int c = r.ReadUInt16(); for (int f = 0; f < c; f++) u.AttackFactions.Add(r.ReadString()); }
                u.HasBuffs = r.ReadBoolean();
                if (u.HasBuffs) { int c = r.ReadUInt16(); for (int b = 0; b < c; b++) u.Buffs.Add(new BuffSnapshot { Guid = r.ReadString(), SecondsLeft = r.ReadSingle() }); }
                list.Add(u);
            }
        }
        return list;
    }

    public static int Run()
    {
        failed = 0;
        Pacer();
        Pooled();
        Budget();
        Benchmark();
        Console.WriteLine(failed == 0 ? "SPAWNPACE PASSED" : failed + " SPAWNPACE FAILED");
        return failed;
    }

    // ---------------------------------------------------------------- the pacer
    static void Pacer()
    {
        var p = new Spawnpace<string>();
        var made = new List<string>();
        Func<string, bool> make = s => { made.Add(s); return s != "bad"; };
        string dropped;
        bool added = true;
        for (int i = 0; i < 10; i++) added &= p.Add("u" + i, "A", "u" + i, 0f);
        Check(added && p.Count == 10, "add: ten new host ids are queued");
        Check(!p.Add("u3", "A", "again", 0f) && p.Count == 10, "add: the same host id twice is queued once");
        Check(p.Run(false, "A", 1f, () => 0, make, out dropped) == 0 && made.Count == 0 && p.Count == 10 && dropped == null, "not ready (loading): nothing made, nothing dropped");
        Check(p.Run(true, "A", 1f, () => 0, make, out dropped) == 4 && made.SequenceEqual(new[] { "u0", "u1", "u2", "u3" }) && p.Count == 6, "a frame makes at most MaxPerFrame (4), in arrival order");
        Check(!p.Waiting("u3") && p.Waiting("u4") && p.Add("u3", "A", "u3", 1f) && p.Count == 7, "a made id may be announced again (the maker checks it is here)");
        made.Clear();
        double spent = 0;
        Check(p.Run(true, "A", 2f, () => spent += 5, make, out dropped) == 2 && made.Count == 2, "the time budget (8 ms) stops a frame early: two makes of 5 ms each");
        made.Clear();
        Check(p.Run(true, "A", 3f, () => 1000, make, out dropped) == 1 && made.Count == 1, "at least one is made per frame however slow (" + made.Count + ")");
        p.Add("x1", "B", "x1", 3f); p.Add("bad", "A", "bad", 3f);
        made.Clear();
        int guard = 0;
        while (p.Count > 0 && guard++ < 20) p.Run(true, "A", 4f, () => 0, make, out dropped);
        Check(!made.Contains("x1") && p.Dropped == 1 && made.Contains("bad") && p.Refused == 1, "an entry for another area is dropped and counted, a refused make is counted (" + p.Stats() + ")");
        p.Add("old", "A", "old", 0f);
        p.Run(true, "A", 100f, () => 0, make, out dropped);
        Check(dropped != null && dropped.Contains("waited over 60") && p.Dropped == 2 && p.Count == 0, "an entry that waited over a minute is dropped (" + dropped + ")");
        var thrower = new Spawnpace<int>();
        thrower.Add("t", "A", 1, 0f);
        thrower.Run(true, "A", 0f, () => 0, i => { throw new InvalidOperationException(); }, out dropped);
        Check(thrower.Refused == 1 && thrower.Count == 0, "a make that throws counts as not made and the queue moves on");

        // A crowd of 60 announced in one frame; each make costs 115 ms (the joined copy's 6.9 s for 60 on 2026-12-02).
        var crowd = new Spawnpace<int>();
        for (int i = 0; i < 60; i++) crowd.Add("c" + i, "A", i, 0f);
        double frameMs = 0, worst = 0; int frames = 0; var order = new List<int>();
        while (crowd.Count > 0 && frames < 200)
        {
            frameMs = 0;
            crowd.Run(true, "A", frames * 0.2f, () => frameMs, i => { frameMs += 115; order.Add(i); return true; }, out dropped);
            worst = Math.Max(worst, frameMs); frames++;
        }
        Check(order.Count == 60 && order.SequenceEqual(Enumerable.Range(0, 60)) && worst <= 115 && frames == 60,
            "crowd of 60 at 115 ms a unit: one per frame, worst frame " + N(worst) + " ms instead of " + N(60 * 115) + " ms in one, all made in order over " + frames + " frames");
        var cheap = new Spawnpace<int>();
        for (int i = 0; i < 60; i++) cheap.Add("c" + i, "A", i, 0f);
        frames = 0;
        while (cheap.Count > 0 && frames < 100) { frameMs = 0; cheap.Run(true, "A", 0f, () => frameMs, i => { frameMs += 0.5; return true; }, out dropped); frames++; }
        Check(frames == 15 && cheap.MostInFrame == 4, "cheap units still go four per frame (" + frames + " frames for 60)");
    }

    // ---------------------------------------------------------------- pooled snapshot strings
    static void Pooled()
    {
        var units = Enumerable.Range(0, 160).Select(FightUnit).ToList();
        units[5].UnitId = "Ünïcödé-unit-ß";   // not ASCII: read the plain way
        units[6].BlueprintGuid = new string('x', 200);   // longer than PoolMaxLength
        units[7].FactionGuid = ""; units[7].HasBuffs = false; units[7].Buffs.Clear(); units[7].Dead = true; units[7].FinallyDead = true;
        byte[] data = Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = "area-1", Units = units, HasClock = true, HostTime = 12.5, HostGameHours = 3 });
        var a = Protocol.Decode(data); var b = Protocol.Decode(data); var plain = PlainDecode(data);
        bool same = a.Units.Count == 160 && b.Units.Count == 160 && Enumerable.Range(0, 160).All(i => Flat(a.Units[i]) == Flat(units[i]) && Flat(b.Units[i]) == Flat(units[i]));
        bool plainSame = plain.Count == 160 && Enumerable.Range(0, 160).All(i => plain[i].UnitId == units[i].UnitId && plain[i].BlueprintGuid == units[i].BlueprintGuid && plain[i].Buffs.Count == units[i].Buffs.Count);
        Check(plainSame, "decode: the test's reference decoder (the code before #435) reads the same snapshot");
        for (int i = 0; i < 160 && !same; i++) if (Flat(a.Units[i]) != Flat(units[i])) { Console.WriteLine("info [spawnpace] first difference at unit " + i + ": " + Flat(a.Units[i]) + " vs " + Flat(units[i])); break; }
        Check(same && a.Area == "area-1" && a.HasClock && a.HostTime == 12.5, "decode: every field of 160 units comes back as sent (non-ASCII, long and empty strings too)");
        Check(ReferenceEquals(a.Units[10].UnitId, b.Units[10].UnitId) && ReferenceEquals(a.Units[10].Buffs[1].Guid, b.Units[10].Buffs[1].Guid) && ReferenceEquals(a.Units[20].BlueprintGuid, b.Units[20].BlueprintGuid),
            "decode: the second snapshot hands out the first one's strings (no new ones)");
        Check(a.Units[5].UnitId == "Ünïcödé-unit-ß" && a.Units[6].BlueprintGuid.Length == 200, "decode: non-ASCII and long strings are read as before");
        long made0 = Protocol.PoolMade, reused0 = Protocol.PoolReused;
        Protocol.Decode(data);
        long made = Protocol.PoolMade - made0, reused = Protocol.PoolReused - reused0;
        Check(reused > 1000 && made < 50, "decode: a repeated 160-unit snapshot reuses " + reused + " strings and makes " + made + " (collisions in the table)");
        // Truncated data throws as before (the catch in Session.Update ends such a connection).
        int thrown = 0;
        for (int cut = 1; cut < 400; cut += 7)
        {
            try { Protocol.Decode(data.Take(cut).ToArray()); } catch (EndOfStreamException) { thrown++; } catch (InvalidDataException) { thrown++; } catch (FormatException) { thrown++; } catch (IOException) { thrown++; }
        }
        Check(thrown == Enumerable.Range(0, 400).Count(c => c >= 1 && (c - 1) % 7 == 0), "decode: a cut-short snapshot throws an end-of-stream or format error (" + thrown + " cuts)");

        if (_allocated == null) { Console.WriteLine("info [spawnpace] this runtime has no per-thread allocation counter; allocations not measured"); return; }
        for (int i = 0; i < 20; i++) { Protocol.Decode(data); PlainDecode(data); }
        long x0 = Allocated(); for (int i = 0; i < 50; i++) PlainDecode(data); long plainBytes = (Allocated() - x0) / 50;
        long y0 = Allocated(); for (int i = 0; i < 50; i++) Protocol.Decode(data); long pooledBytes = (Allocated() - y0) / 50;
        Console.WriteLine("info [spawnpace] decoding one 160-unit snapshot (" + data.Length + " bytes): before #435 " + plainBytes / 1024 + " KB allocated, now " + pooledBytes / 1024 + " KB");
        Check(pooledBytes < plainBytes * 0.6, "decode: a repeated 160-unit snapshot allocates under 60% of what it did (" + pooledBytes / 1024 + " KB vs " + plainBytes / 1024 + " KB)");
    }

    // ---------------------------------------------------------------- the message budget
    static void Budget()
    {
        bool was = FeatureSwitches.On(FeatureSwitches.MsgBudget);
        int port = 12990;
        var hg = new FakeGame("pace-h"); var cg = new FakeGame("pace-c");
        var host = new Session(hg); host.AutoSendSaves = false; host.StartHost(port, "Hosty");
        var c = new Session(cg);
        var heard = new List<string>();
        c.BotMessage = (from, text) => heard.Add(text);
        c.Join("127.0.0.1", port, "Cleo");
        for (int i = 0; i < 80 && !c.Welcomed; i++) { host.Update(0.25f); c.Update(0.25f); TW.Nap(6); }
        Check(c.Welcomed, "budget: joined");
        long ticks = 0, step = Stopwatch.Frequency / 50;   // every read of the clock: 20 ms later
        c.MessageClock = () => ticks += step;
        for (int i = 0; i < 10; i++) host.SendBot("step " + i);
        host.Update(0.01f);
        TW.Nap(150);
        int frames = 0;
        var perFrame = new List<int>();
        while (heard.Count < 10 && frames < 40) { int before = heard.Count; c.Update(0.01f); perFrame.Add(heard.Count - before); frames++; if (heard.Count == before) TW.Nap(20); }
        Check(heard.SequenceEqual(Enumerable.Range(0, 10).Select(i => "step " + i)) && c.MessageFramesCapped > 0 && perFrame.Max() <= 2,
            "budget on: a backlog of 10 messages at 40 ms each goes 2 per frame, all of them, in order (" + string.Join(",", perFrame.Select(x => x.ToString()).ToArray()) + ")");
        Check(c.SlowestMessageMs >= 20 && c.SlowestMessage != null && !cg.Logs.Any(l => l.StartsWith("Co-op: handling Bot 'step")) && cg.Logs.Count(l => l.Contains("message(s) took") && l.Contains("the rest wait for the next frame")) == 1,
            "budget on: the slowest message is named (" + c.SlowestMessage + ", " + N(c.SlowestMessageMs) + " ms) and the cap is said once");
        // switch off: the whole backlog in one frame, as before
        FeatureSwitches.Set(FeatureSwitches.MsgBudget, false);
        heard.Clear();
        for (int i = 0; i < 10; i++) host.SendBot("off " + i);
        host.Update(0.01f);
        TW.Nap(150);
        frames = 0; perFrame.Clear();
        while (heard.Count < 10 && frames < 40) { int before = heard.Count; c.Update(0.01f); perFrame.Add(heard.Count - before); frames++; if (heard.Count == before) TW.Nap(20); }
        Check(heard.Count == 10 && perFrame.Max() >= 5, "budget off: the backlog is handled as it comes, all in one frame when it is all there (" + string.Join(",", perFrame.Select(x => x.ToString()).ToArray()) + ")");
        // a slow message is named in the log
        FeatureSwitches.Set(FeatureSwitches.MsgBudget, true);
        step = Stopwatch.Frequency / 10;   // 100 ms a read
        host.SendBot("slow one"); host.Update(0.01f); TW.Nap(150);
        for (int i = 0; i < 10 && !heard.Contains("slow one"); i++) { c.Update(0.01f); TW.Nap(20); }
        Check(cg.Logs.Any(l => l.StartsWith("Co-op: handling Bot 'slow one' took ")), "a message over 50 ms is named in the log with its type and words");
        // Soak 2026-12-14: the soak's sample names the minute's slowest message (no log came back from the PC soak)
        var minute = new Dictionary<string, double>();
        c.TakeMessageMinute(minute);
        Check(minute.ContainsKey("mod.msg_slowest.Bot_slow_one") && minute["mod.msg_slowest_ms"] >= 100 && minute["mod.msg_batch_most"] >= 1 && minute["msg.capped_frames"] >= 1,
            "the soak's minute names the slowest message and its time (" + string.Join(" ", minute.Select(kv => kv.Key + "=" + kv.Value).ToArray()) + ")");
        var next = new Dictionary<string, double>();
        c.TakeMessageMinute(next);
        Check(next["mod.msg_slowest_ms"] == 0 && !next.Keys.Any(k => k.StartsWith("mod.msg_slowest.")), "the next minute starts again");
        Check(Session.SampleKeyWord("Game 'a=b;c'") == "Game_a_b_c", "a sample key word holds no space, '=', ';' or quote");
        c.MessageClock = null;
        FeatureSwitches.Set(FeatureSwitches.MsgBudget, was);
        host.Stop(); c.Stop();
    }

    // ---------------------------------------------------------------- the benchmark
    /// <summary>
    /// 160 fight units, the host's snapshot every 0.25 s, 20 frames a second on the joined copy for 8 s; then the joined
    /// copy stalls 3 s (a slow frame, alt-tab) and takes the backlog. Times are the joined copy's Session.Update
    /// (the fake game's apply costs nothing, so this is the session's own part: receiving, decoding, keeping the newest).
    /// </summary>
    static void Benchmark()
    {
        int port = 12992;
        var hg = new FakeGame("bench-h"); var cg = new FakeGame("bench-c");
        var crowd = Enumerable.Range(0, 160).Select(FightUnit).ToList();
        hg.SnapshotOverride = () => crowd;
        var host = new Session(hg); host.AutoSendSaves = false; host.StartHost(port, "Hosty");
        var c = new Session(cg);
        c.Join("127.0.0.1", port, "Cleo");
        for (int i = 0; i < 80 && !c.Welcomed; i++) { host.Update(0.25f); c.Update(0.25f); TW.Nap(6); }
        Check(c.Welcomed, "bench: joined");
        for (int i = 0; i < 20; i++) { host.Update(0.05f); c.Update(0.05f); TW.Nap(10); }   // warm up
        var times = new List<double>();
        int snaps0 = c.SnapshotsReceived; long alloc = 0, alloc0 = Allocated();
        int gc0 = GC.CollectionCount(0);
        for (int f = 0; f < 160; f++)
        {
            host.Update(0.05f);
            TW.Nap(4);
            long a0 = Allocated(), t0 = Stopwatch.GetTimestamp();
            c.Update(0.05f);
            times.Add((Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
            alloc += Allocated() - a0;
        }
        int snaps = c.SnapshotsReceived - snaps0;
        double avg = times.Average(), worst = times.Max();
        Console.WriteLine("info [spawnpace] bench: 160 units, " + snaps + " snapshots in " + times.Count + " joined-copy frames: avg " + N(avg) + " ms, worst " + N(worst) + " ms"
            + (alloc0 >= 0 ? ", " + (snaps > 0 ? alloc / snaps / 1024 : 0) + " KB allocated per snapshot" : "") + ", collections " + (GC.CollectionCount(0) - gc0));
        Check(snaps >= 20 && cg.Applied != null && cg.Applied.Count == 160, "bench: the snapshots arrive and the newest is applied (" + snaps + ")");
        Check(avg < 8, "bench: the joined copy's session update averages under 8 ms at 160 units (" + N(avg) + " ms)");
        // the stall: the host goes on for 3 s, the joined copy does not run
        for (int f = 0; f < 60; f++) { host.Update(0.05f); TW.Nap(2); }
        TW.Nap(100);
        int before = c.SnapshotsReceived;
        var backlog = new List<double>();
        for (int f = 0; f < 10; f++)
        {
            long t0 = Stopwatch.GetTimestamp();
            c.Update(0.05f);
            backlog.Add((Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
        }
        Console.WriteLine("info [spawnpace] bench: after a 3 s stall, " + (c.SnapshotsReceived - before) + " snapshots waiting; the frames that took them: " + string.Join(", ", backlog.Select(N).ToArray()) + " ms");
        Check(c.SnapshotsReceived - before >= 8 && backlog.Max() < 50, "bench: a backlog of " + (c.SnapshotsReceived - before) + " snapshots is taken with no frame over 50 ms (worst " + N(backlog.Max()) + " ms)");
        host.Stop(); c.Stop();
    }
}

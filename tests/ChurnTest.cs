// Design docs/design/efficiency.md stage 3: how much the session's own snapshot path allocates (the Boehm collector's
// pauses in game run C grew with what the mod allocated). A 160-unit fight, a fifth of the units changing per snapshot,
// one or three players, run through SnapdeltaHost.For on the host and Protocol.Decode + SnapdeltaClient on the joined
// copy, plus a small Game message's encode and decode. Allocated bytes per snapshot are printed as "info" lines and
// checked against ceilings set from this stage's numbers, so a change that brings the churn back fails here. No ports.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class ChurnTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[churn] " + what); if (!ok) failed++; }

    static readonly System.Reflection.MethodInfo _allocated = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
    static long Allocated() { return _allocated == null ? -1 : (long)_allocated.Invoke(null, null); }

    public static int Run()
    {
        try
        {
            if (Allocated() < 0) { Console.WriteLine("info [churn] this runtime does not count allocations; nothing measured"); return 0; }
            SameAsCarried();
            long one = Snapshots(1);
            long three = Snapshots(3);
            // audit item 1: players on the same base share one delta, so three cost about what one does on the host
            Check(three <= one * 3 / 2, "3 players: the host allocates at most 1.5 times what it does for one player per snapshot (" + three / 1024 + " KB against " + one / 1024 + " KB)");
            Small();
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "CHURN PASSED" : "CHURN: " + failed + " FAILED");
        return failed;
    }

    static string Id(Random r) { var b = new byte[16]; r.NextBytes(b); return new Guid(b).ToString(); }
    static string Guid32(Random r) { var b = new byte[16]; r.NextBytes(b); return string.Concat(b.Select(x => x.ToString("x2")).ToArray()); }

    sealed class World
    {
        public readonly List<UnitSnapshot> Units = new List<UnitSnapshot>();
        readonly Random _r = new Random(11);
        public World(int n)
        {
            for (int i = 0; i < n; i++)
            {
                var u = new UnitSnapshot
                {
                    UnitId = Id(_r), X = _r.Next(-100, 100), Y = 0, Z = _r.Next(-100, 100), Damage = _r.Next(0, 30), InCombat = true,
                    BlueprintGuid = Guid32(_r), FactionGuid = Guid32(_r), HasAttackFactions = true, HasBuffs = true,
                };
                u.AttackFactions.Add(Guid32(_r));
                for (int b = 0; b < 3; b++) u.Buffs.Add(new BuffSnapshot { Guid = Guid32(_r), SecondsLeft = b == 0 ? -1f : 300f });
                Units.Add(u);
            }
        }
        /// <summary>What the game side's Snapshot() hands the session: new objects, a fifth of the units changed.</summary>
        public List<UnitSnapshot> Snapshot()
        {
            var list = new List<UnitSnapshot>(Units.Count);
            for (int i = 0; i < Units.Count; i++)
            {
                UnitSnapshot o = Units[i];
                if (_r.Next(5) == 0) { o.X += 1.5f; o.Damage += 1; }
                foreach (BuffSnapshot b in o.Buffs) if (b.SecondsLeft > 0) b.SecondsLeft = b.SecondsLeft > 0.25f ? b.SecondsLeft - 0.25f : 600f;   // timed buffs run down with game time
                var u = new UnitSnapshot
                {
                    UnitId = o.UnitId, X = o.X, Y = o.Y, Z = o.Z, Damage = o.Damage, InCombat = true, BlueprintGuid = o.BlueprintGuid,
                    FactionGuid = o.FactionGuid, HasAttackFactions = true, HasBuffs = true,
                };
                u.AttackFactions.AddRange(o.AttackFactions);
                foreach (BuffSnapshot b in o.Buffs) u.Buffs.Add(new BuffSnapshot { Guid = b.Guid, SecondsLeft = b.SecondsLeft });
                list.Add(u);
            }
            return list;
        }
    }

    /// <summary>
    /// The host's record of what a player holds is now merged without carrying buff times (unchanged units stay the same
    /// object, their times named by BuffHours). Over 300 snapshots with timed buffs running down, buffs added and
    /// removed, units moving, it must make exactly the deltas the carried record made (the same slots and fields).
    /// </summary>
    static void SameAsCarried()
    {
        var w = new World(60);
        var r = new Random(5);
        double hours = 10;
        var first = new SnapFrame { Seq = 1, Area = "A", GameHours = hours, Units = w.Snapshot() };
        byte[] k = Protocol.Encode(Snapdelta.AsSnapshot(first));
        Message km = Protocol.Decode(k);
        var carried = new SnapFrame { Seq = 1, Area = "A", GameHours = km.HostGameHours, Units = km.Units };
        Message km2 = Protocol.Decode(k);
        foreach (UnitSnapshot u in km2.Units) u.BuffHours = km2.HostGameHours;
        var kept = new SnapFrame { Seq = 1, Area = "A", GameHours = km2.HostGameHours, Units = km2.Units };
        int steps = 0, same = 0, fields = 0, kept0 = 0;
        for (int i = 2; i < 302; i++)
        {
            hours += (r.Next(4) == 0 ? 2.0 : 0.25) / 3600;   // now and then a longer step (a pause, a rest)
            if (r.Next(10) == 0) { UnitSnapshot u = w.Units[r.Next(w.Units.Count)]; u.Buffs.Add(new BuffSnapshot { Guid = "new" + i, SecondsLeft = 6f }); }
            if (r.Next(10) == 0) { UnitSnapshot u = w.Units[r.Next(w.Units.Count)]; if (u.Buffs.Count > 1) u.Buffs.RemoveAt(u.Buffs.Count - 1); }
            var cur = new SnapFrame { Seq = i, Area = "A", GameHours = hours, Units = w.Snapshot() };
            DeltaBody a = Snapdelta.Make(carried, cur), b = Snapdelta.Make(kept, cur);
            steps++;
            if (a == null || b == null) { if (a == null && b == null) same++; continue; }
            string sa = string.Join(",", a.Units.Select(x => x.Slot + ":" + x.Mask).ToArray()) + "|" + string.Join(",", a.Removed.Select(x => x.ToString()).ToArray());
            string sb = string.Join(",", b.Units.Select(x => x.Slot + ":" + x.Mask).ToArray()) + "|" + string.Join(",", b.Removed.Select(x => x.ToString()).ToArray());
            if (sa == sb) same++;
            fields += a.Units.Count;
            byte[] data = Protocol.Encode(new Message { Type = MsgType.SnapDelta, Area = "A", HasClock = true, HostGameHours = cur.GameHours, Seq = i, BaseSeq = i - 1, Delta = a });
            Message back = Protocol.Decode(data), back2 = Protocol.Decode(data);
            var nextCarried = new SnapFrame { Seq = i, Area = "A", GameHours = back.HostGameHours, Units = Snapdelta.Merge(carried, back.Delta, back.HostGameHours) };
            var nextKept = new SnapFrame { Seq = i, Area = "A", GameHours = back2.HostGameHours, Units = Snapdelta.Merge(kept, back2.Delta, back2.HostGameHours, false) };
            for (int u = 0; u < nextKept.Units.Count && u < kept.Units.Count; u++) if (ReferenceEquals(nextKept.Units[u], kept.Units[u])) kept0++;
            carried = nextCarried; kept = nextKept;
        }
        Check(same == steps && fields > 0, "the record kept without carrying makes the same deltas as the carried one (" + same + " of " + steps + " snapshots, " + fields + " changed units)");
        Check(kept0 > steps * 30, "and keeps most unchanged units as the same object (" + kept0 + " kept over " + steps + " snapshots of 60 units)");
    }

    static long Snapshots(int players)
    {
        const int N = 160, Warm = 20, Count = 200;
        var w = new World(N);
        var host = new SnapdeltaHost();
        var clients = new SnapdeltaClient[players];
        for (int p = 0; p < players; p++) clients[p] = new SnapdeltaClient();
        long hostBytes = 0, clientBytes = 0, deltas = 0;
        double now = 0, hours = 10;
        for (int i = 0; i < Warm + Count; i++)
        {
            now += 0.25; hours += 0.25 / 3600;
            List<UnitSnapshot> units = w.Snapshot();   // the game side's part, not counted
            long a0 = Allocated();
            var f = new SnapFrame { Seq = host.NextSeq(), Area = "A", HostTime = now, GameHours = hours, Units = units };
            byte[] keyBytes = null;
            Func<byte[]> key = () => keyBytes ?? (keyBytes = Protocol.Encode(Snapdelta.AsSnapshot(f)));
            var sent = new byte[players][];
            for (int p = 0; p < players; p++) { bool isKey; sent[p] = host.For(p + 1, f, key, now, out isKey); if (!isKey && i >= Warm) deltas++; }
            long a1 = Allocated();
            for (int p = 0; p < players; p++)
            {
                Message m = Protocol.Decode(sent[p]);
                int got;
                if (m.Type == MsgType.Snapshot) { clients[p].OnKey(m); got = m.Seq; }
                else { bool ask; SnapFrame fr = clients[p].OnDelta(m, out ask); got = fr != null ? fr.Seq : -1; }
                if (got > 0) host.Ack(p + 1, got, now);
            }
            long a2 = Allocated();
            if (i >= Warm) { hostBytes += a1 - a0; clientBytes += a2 - a1; }
        }
        long hostPer = hostBytes / Count, clientPer = clientBytes / Count / players;
        Console.WriteLine("info [churn] " + N + " units, " + players + " player(s): host " + (hostPer / 1024).ToString(CultureInfo.InvariantCulture) + " KB per snapshot ("
            + (hostPer / players / 1024).ToString(CultureInfo.InvariantCulture) + " KB per player), joined copy " + (clientPer / 1024).ToString(CultureInfo.InvariantCulture)
            + " KB per snapshot; " + deltas + " deltas of " + Count * players + " sends; at 4 a second: host " + (hostPer * 4 * 900 / (1024 * 1024)).ToString(CultureInfo.InvariantCulture)
            + " MB and joined copy " + (clientPer * 4 * 900 / (1024 * 1024)).ToString(CultureInfo.InvariantCulture) + " MB in 15 minutes");
        Check(deltas >= Count * players * 8 / 10, players + " player(s): the run sent deltas, not keyframes, most of the time (" + deltas + ")");
        Check(hostPer / players <= HostCeiling, players + " player(s): the host allocates at most " + HostCeiling / 1024 + " KB per player per snapshot (" + hostPer / players / 1024 + " KB)");
        Check(clientPer <= ClientCeiling, players + " player(s): the joined copy allocates at most " + ClientCeiling / 1024 + " KB per snapshot (" + clientPer / 1024 + " KB)");
        return hostPer;
    }

    // Ceilings: this stage's measured figures with about 25% room (see the info lines and PROGRESS.md).
    const long HostCeiling = 48 * 1024, ClientCeiling = 24 * 1024;

    static void Small()
    {
        const int Count = 2000;
        var v = new Dictionary<string, string> { { "seq", "123" } };
        long a0 = Allocated();
        for (int i = 0; i < Count; i++)
        {
            byte[] data = Protocol.Encode(new Message { Type = MsgType.Game, Text = "snap.ack", Values = v });
            Protocol.Decode(data);
        }
        long per = (Allocated() - a0) / Count;
        Console.WriteLine("info [churn] one small Game message (snap.ack), encode + decode: " + per + " bytes");
        Check(per <= SmallCeiling, "a small Game message's encode and decode allocate at most " + SmallCeiling + " bytes (" + per + ")");
    }

    const long SmallCeiling = 3000;
}

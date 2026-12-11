// Issue #26: snapshots as a baseline plus changes (src/Snapdelta.cs, switch "snapdelta"). The codec, the host's keyframe
// rules, a fuzz that sends a changing fake-game world over a link with loss, reordering and delay in both directions and
// holds every rebuilt frame to the host's whole snapshot of the same number, and a loopback session with 100 moving
// units: bytes per unit and the joined copy's decode-and-rebuild time with whole snapshots and with deltas.
// Not part of the mod. Build together with LoopbackTest.cs. TCP ports 12994-12995.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class SnapdeltaTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) failed++; }
    static string N(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }

    // ---------------------------------------------------------------- a changing world (the fake game's units)

    sealed class Buff { public string Guid; public double End; }   // End: game seconds, or < 0 for permanent
    sealed class Unit
    {
        public string Id, Bp, Faction;
        public float X, Y, Z, VX, VZ;
        public bool Moving, Dead, Final, InCombat, HasAttack, HasBuffs;
        public int Damage;
        public List<string> Attack = new List<string>();
        public List<Buff> Buffs = new List<Buff>();
        // thread "motion" (#452): 0 stand, 1 move to (MX, MZ), 2 engage EngageId
        public int Intent; public float MX, MZ, Speed; public int Walk; public string EngageId;
    }

    sealed class World
    {
        public readonly Random R;
        public readonly List<Unit> Units = new List<Unit>();
        public double GameSeconds = 3600 * 100;
        public string Area = "area-1";
        public bool Paused, Quiet, Motion = true, Reorder = true;
        int _made;
        public World(int seed, int n) { R = new Random(seed); for (int i = 0; i < n; i++) Units.Add(NewUnit()); }
        string G() { return "g" + R.Next(40).ToString("00") + new string('x', 30); }
        Unit NewUnit()
        {
            var u = new Unit { Id = Guid.NewGuid().ToString() + "-" + (_made++), Bp = G(), Faction = G(), X = R.Next(100), Y = 1, Z = R.Next(100), Damage = R.Next(20) };
            u.InCombat = R.NextDouble() < 0.5; u.HasAttack = u.InCombat; if (u.HasAttack) u.Attack.Add(G());
            u.HasBuffs = R.NextDouble() < 0.6;
            if (u.HasBuffs) for (int b = R.Next(4); b > 0; b--) u.Buffs.Add(new Buff { Guid = G(), End = R.NextDouble() < 0.3 ? -1 : GameSeconds + R.Next(5, 120) });
            return u;
        }
        public void Step(double dt)
        {
            if (!Paused) GameSeconds += dt;
            if (Quiet || Paused) { foreach (Unit u in Units) u.Moving = false; return; }
            foreach (Unit u in Units)
            {
                if (R.NextDouble() < 0.1) { u.Moving = !u.Moving; double speed = R.NextDouble() < 0.2 ? R.NextDouble() * 0.06 : 1 + R.NextDouble() * 4; u.VX = (float)speed; u.VZ = (float)(R.NextDouble() - 0.5); }
                if (u.Moving) { u.X += u.VX * (float)dt; u.Z += u.VZ * (float)dt; }
                if (R.NextDouble() < 0.08) u.Damage += R.Next(1, 9);
                if (R.NextDouble() < 0.01) { u.Dead = !u.Dead; u.Final = u.Dead && R.NextDouble() < 0.3; }
                if (R.NextDouble() < 0.02) { u.InCombat = !u.InCombat; u.Faction = G(); }
                if (R.NextDouble() < 0.02) { u.HasAttack = !u.HasAttack; u.Attack = u.HasAttack ? new List<string> { G(), G() } : new List<string>(); }
                if (R.NextDouble() < 0.03) { u.HasBuffs = true; u.Buffs.Add(new Buff { Guid = G(), End = R.NextDouble() < 0.3 ? -1 : GameSeconds + R.Next(1, 60) }); }
                if (R.NextDouble() < 0.02 && u.Buffs.Count > 0) u.Buffs.RemoveAt(R.Next(u.Buffs.Count));
                if (R.NextDouble() < 0.01) u.Bp = G();
                if (R.NextDouble() < 0.06)
                {
                    u.Intent = R.Next(3); u.MX = u.X + R.Next(-30, 30) + (float)R.NextDouble(); u.MZ = u.Z + R.Next(-30, 30); u.Walk = R.Next(4); u.Speed = R.NextDouble() < 0.5 ? 0 : (float)(R.NextDouble() * 6);
                    u.EngageId = Units[R.Next(Units.Count)].Id;
                }
                else if (u.Intent == 1 && R.NextDouble() < 0.1) u.MX += 0.01f;   // a destination nudged under 5 cm: not resent
                u.Buffs.RemoveAll(b => b.End >= 0 && b.End <= GameSeconds);   // a timed buff ends on the host
            }
            if (R.NextDouble() < 0.05 && Units.Count > 5) Units.RemoveAt(R.Next(Units.Count));
            if (R.NextDouble() < 0.05) Units.Add(NewUnit());
            if (Reorder && R.NextDouble() < 0.02 && Units.Count > 2) { int a = R.Next(Units.Count), b = R.Next(Units.Count); Unit t = Units[a]; Units[a] = Units[b]; Units[b] = t; }   // another order: keyframe
        }
        /// <summary>A fresh list, as GameBridge.Snapshot() makes one each time.</summary>
        public List<UnitSnapshot> Snapshot()
        {
            var list = new List<UnitSnapshot>();
            foreach (Unit u in Units)
            {
                var s = new UnitSnapshot { UnitId = u.Id, X = u.X, Y = u.Y, Z = u.Z, Damage = u.Damage, Dead = u.Dead, FinallyDead = u.Final, BlueprintGuid = u.Bp,
                    InCombat = u.InCombat, FactionGuid = u.InCombat ? u.Faction : "", HasAttackFactions = u.HasAttack, AttackFactions = new List<string>(u.Attack),
                    HasBuffs = u.HasBuffs && !u.Dead, HasVelocity = u.Moving, VX = u.Moving ? u.VX : 0, VZ = u.Moving ? u.VZ : 0 };
                if (Motion) s.Motion = u.Intent == 1 ? new MotionIntent { Kind = MotionKind.Move, X = u.MX, Y = 1, Z = u.MZ, Walk = u.Walk, Speed = u.Speed, Approach = 0.3f }
                    : u.Intent == 2 ? new MotionIntent { Kind = MotionKind.Engage, TargetId = u.EngageId } : MotionIntent.Standing;
                if (s.HasBuffs) foreach (Buff b in u.Buffs) s.Buffs.Add(new BuffSnapshot { Guid = b.Guid, SecondsLeft = b.End < 0 ? -1f : (float)(b.End - GameSeconds) });
                list.Add(s);
            }
            // as GameBridge.Motion does: an engage names its target's index in this list, or stands when it is not there
            for (int i = 0; i < list.Count; i++)
            {
                MotionIntent m = list[i].Motion;
                if (m == null || m.Kind != MotionKind.Engage) continue;
                int t = list.FindIndex(x => x.UnitId == m.TargetId);
                if (t < 0 || t == i) list[i].Motion = MotionIntent.Standing; else m.TargetIndex = t;
            }
            return list;
        }
    }

    /// <summary>Null when b (rebuilt) is a's whole snapshot: exact, except a moving unit's position (PosMetres) and timed buffs (BuffSeconds).</summary>
    static string Differ(List<UnitSnapshot> a, List<UnitSnapshot> b, bool exact, double bHours = double.NaN)
    {
        if (a.Count != b.Count) return "count " + a.Count + " vs " + b.Count;
        for (int i = 0; i < a.Count; i++)
        {
            UnitSnapshot x = a[i], y = b[i];
            string at = "unit " + i + " ";
            if (x.UnitId != y.UnitId) return at + "id";
            double d = Math.Sqrt((x.X - y.X) * (x.X - y.X) + (x.Y - y.Y) * (x.Y - y.Y) + (x.Z - y.Z) * (x.Z - y.Z));
            if (exact || !x.HasVelocity ? d != 0 : d > Snapdelta.PosMetres + 1e-4) return at + "position off by " + d;
            if (x.Damage != y.Damage || x.Dead != y.Dead || x.FinallyDead != y.FinallyDead || x.BlueprintGuid != y.BlueprintGuid || x.InCombat != y.InCombat || x.FactionGuid != y.FactionGuid) return at + "fields";
            if (x.HasAttackFactions != y.HasAttackFactions || !x.AttackFactions.SequenceEqual(y.AttackFactions)) return at + "attack factions";
            if (x.HasVelocity != y.HasVelocity || x.VX != y.VX || x.VZ != y.VZ) return at + "velocity";
            if (!Snapdelta.SameMotion(x.Motion, y.Motion)) return at + "motion " + x.Motion + " vs " + y.Motion;
            if (x.HasBuffs != y.HasBuffs || x.Buffs.Count != y.Buffs.Count) return at + "buff list";
            for (int k = 0; k < x.Buffs.Count; k++)
            {
                BuffSnapshot p = x.Buffs[k], q = y.Buffs[k];
                float ql = Snapdelta.LeftAt(y, q, bHours);   // a joined copy's frame keeps buff times as measured (stage 3)
                if (p.Guid != q.Guid || (p.SecondsLeft < 0) != (ql < 0)) return at + "buff " + k;
                if (exact ? Math.Abs(p.SecondsLeft - ql) > 1e-3 : Math.Abs(p.SecondsLeft - ql) > Snapdelta.BuffSeconds + 1e-3) return at + "buff time " + p.SecondsLeft + " vs " + ql;
            }
        }
        return null;
    }

    // ---------------------------------------------------------------- the lossy link

    sealed class Packet { public double At; public long Order; public byte[] Data; }
    sealed class Link
    {
        readonly Random _r; readonly double _loss, _minDelay, _maxDelay; long _n;
        public readonly List<Packet> Queue = new List<Packet>();
        public Link(Random r, double loss, double minDelay, double maxDelay) { _r = r; _loss = loss; _minDelay = minDelay; _maxDelay = maxDelay; }
        public bool Lossless;
        public void Send(double now, byte[] data)
        {
            if (!Lossless && _r.NextDouble() < _loss) return;
            Queue.Add(new Packet { At = now + (Lossless ? _minDelay : _minDelay + _r.NextDouble() * (_maxDelay - _minDelay)), Order = _n++, Data = data });
        }
        public List<byte[]> Due(double now)
        {
            var due = Queue.Where(p => p.At <= now).OrderBy(p => p.At).ThenBy(p => p.Order).ToList();
            foreach (Packet p in due) Queue.Remove(p);
            return due.Select(p => p.Data).ToList();
        }
    }

    /// <summary>One run: host and joined copy over the lossy link. Returns (frames checked, problems).</summary>
    static void Fuzz(int seed, double loss, double maxDelay, out int checkedFrames, out int keys, out int deltas, out string problem, out string finalProblem)
    {
        var w = new World(seed, 40);
        var r = new Random(seed * 7 + 1);
        var down = new Link(r, loss, 0.02, maxDelay); var up = new Link(r, loss, 0.02, maxDelay);
        var host = new SnapdeltaHost(); var client = new SnapdeltaClient();
        var frames = new Dictionary<int, List<UnitSnapshot>>();
        const int conn = 1;
        double now = 0;
        checkedFrames = 0; problem = null; finalProblem = null;
        List<UnitSnapshot> lastApplied = null; int lastAppliedSeq = 0; double lastAppliedHours = double.NaN;
        for (int tick = 0; tick < 600; tick++)
        {
            now += 0.25;
            if (tick == 300) { w.Area = "area-2"; w.Units.RemoveRange(0, w.Units.Count / 2); }   // a load: another area
            if (tick >= 200 && tick < 220) w.Paused = true; else w.Paused = false;
            if (tick >= 540) { w.Quiet = true; w.Paused = true; down.Lossless = up.Lossless = true; }   // the end: everything stands, nothing lost
            w.Step(0.25);
            var f = new SnapFrame { Seq = host.NextSeq(), Area = w.Area, HostTime = now, GameHours = w.GameSeconds / 3600.0, Units = w.Snapshot() };
            frames[f.Seq] = f.Units;
            bool isKey;
            byte[] keyBytes = Protocol.Encode(Snapdelta.AsSnapshot(f));
            down.Send(now, host.For(conn, f, () => keyBytes, now, out isKey));
            foreach (byte[] data in up.Due(now))
            {
                Message m = Protocol.Decode(data);
                if (m.Text == Session.SnapAckTopic) host.Ack(conn, int.Parse(m.Values["s"]), now);
                else if (m.Text == Session.SnapKeyTopic) host.AskedKey(conn);
            }
            foreach (byte[] data in down.Due(now))
            {
                Message m = Protocol.Decode(data);
                SnapFrame got = null;
                if (m.Type == MsgType.Snapshot)
                {
                    if (m.Seq <= 0) { problem = problem ?? "a keyframe without a number"; continue; }
                    if (client.OnKey(m)) got = new SnapFrame { Seq = m.Seq, Units = m.Units };
                }
                else
                {
                    bool ask;
                    got = client.OnDelta(m, out ask);
                    if (ask) up.Send(now, Protocol.Encode(new Message { Type = MsgType.Game, Text = Session.SnapKeyTopic }));
                }
                if (got == null) continue;
                up.Send(now, Protocol.Encode(new Message { Type = MsgType.Game, Text = Session.SnapAckTopic, Values = new Dictionary<string, string> { { "s", got.Seq.ToString() } } }));
                string d = Differ(frames[got.Seq], got.Units, false, got.GameHours);
                checkedFrames++;
                if (d != null && problem == null) problem = "seed " + seed + " frame " + got.Seq + ": " + d;
                if (got.Seq > lastAppliedSeq) { lastAppliedSeq = got.Seq; lastApplied = got.Units; lastAppliedHours = got.GameHours; }
            }
        }
        // drain: what is still on its way arrives
        now += 5;
        foreach (byte[] data in down.Due(now))
        {
            Message m = Protocol.Decode(data); bool ask;
            SnapFrame got = m.Type == MsgType.Snapshot ? (client.OnKey(m) ? new SnapFrame { Seq = m.Seq, Units = m.Units } : null) : client.OnDelta(m, out ask);
            if (got != null && got.Seq > lastAppliedSeq) { lastAppliedSeq = got.Seq; lastApplied = got.Units; lastAppliedHours = got.GameHours; }
        }
        int newest = frames.Keys.Max();
        finalProblem = lastAppliedSeq != newest ? "the newest frame applied is " + lastAppliedSeq + ", the host's " + newest : Differ(frames[newest], lastApplied, true, lastAppliedHours);
        keys = host.Keys; deltas = host.Deltas;
    }

    public static int Run()
    {
        failed = 0;
        bool was = FeatureSwitches.On(FeatureSwitches.SnapDelta);

        // ---- the slot map of a base frame is made once and kept for the other players and snapshots that use it
        {
            var w = new World(6, 12) { Reorder = false };
            var b = new SnapFrame { Seq = 1, Area = "A", HostTime = 1, GameHours = w.GameSeconds / 3600, Units = w.Snapshot() };
            var cur = new SnapFrame { Seq = 2, Area = "A", HostTime = 2, GameHours = w.GameSeconds / 3600, Units = w.Snapshot() };
            cur.Units[3].Damage += 5;
            DeltaBody d1 = Snapdelta.Make(b, cur);
            var map = b.Slots;
            DeltaBody d2 = Snapdelta.Make(b, cur);
            Check(d1 != null && d2 != null && map != null && ReferenceEquals(map, b.Slots) && d1.Units.Count == d2.Units.Count && d1.Units.Count == 1, "base slot map: made once, the second player's delta uses it and comes out the same");
            b.Units.RemoveAt(b.Units.Count - 1);
            Snapdelta.Make(b, cur);
            Check(!ReferenceEquals(map, b.Slots) && b.Slots.Count == 11, "base slot map: a base whose units changed gets a new one (" + b.Slots.Count + " units)");
            b.Units.Add(b.Units[0]);
            Check(Snapdelta.Make(b, cur) == null && b.Slots == null, "base slot map: an id twice in the base still gives no delta (keyframe)");
        }

        // ---- the wire: a numbered keyframe and a delta survive the trip; the number block is the last
        {
            var w = new World(5, 20) { Reorder = false };
            var a = new SnapFrame { Seq = 7, Area = "A", HostTime = 1, GameHours = w.GameSeconds / 3600, Units = w.Snapshot() };
            a.Units[0].HasVelocity = true; a.Units[0].VX = 2;
            Message k = Protocol.Decode(Protocol.Encode(Snapdelta.AsSnapshot(a)));
            Check(k.Seq == 7 && k.HasClock && k.Units.Count == 20 && k.Units[0].HasVelocity && k.Units[0].VX == 2 && Differ(a.Units, k.Units, true) == null, "wire: a keyframe carries its number after the velocities, and the units whole");
            Message plain = Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = "A", Units = w.Snapshot(), HasClock = true }));
            Check(plain.Seq == 0 && plain.Units.Count == 20, "wire: a snapshot without a number (switch off, older host) reads as before");
            w.Step(0.25); w.Step(0.25);
            var b = new SnapFrame { Seq = 8, Area = "A", HostTime = 1.5, GameHours = w.GameSeconds / 3600, Units = w.Snapshot() };
            DeltaBody d = Snapdelta.Make(a, b);
            Message dm = Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.SnapDelta, Area = "A", Seq = 8, BaseSeq = 7, HostTime = 1.5, HostGameHours = b.GameHours, Delta = d }));
            List<UnitSnapshot> merged = Snapdelta.Merge(a, dm.Delta, dm.HostGameHours);
            Check(dm.Seq == 8 && dm.BaseSeq == 7 && dm.HasClock && Differ(b.Units, merged, false) == null, "wire: a delta rebuilds the next frame (" + d.Units.Count + " of " + b.Units.Count + " units changed, " + d.Removed.Count + " removed)");
            var same = new SnapFrame { Seq = 9, Area = "A", GameHours = b.GameHours, Units = w.Snapshot() };
            DeltaBody none = Snapdelta.Make(new SnapFrame { Seq = 8, Area = "A", GameHours = b.GameHours, Units = merged }, same);
            Check(none.Units.Count == 0 && none.Removed.Count == 0, "wire: nothing changed, nothing sent but the header");
            var swapped = new SnapFrame { Seq = 10, Area = "A", Units = new List<UnitSnapshot>(same.Units) };
            swapped.Units.Reverse();
            Check(Snapdelta.Make(same, swapped) == null, "wire: another order of units makes no delta (a keyframe goes)");
        }

        // ---- thresholds: a moving unit under 2 cm is not resent; a standing one always is; buff times by their end
        {
            var u = new UnitSnapshot { UnitId = "u", X = 1, HasVelocity = true, VX = 1, HasBuffs = true, Buffs = new List<BuffSnapshot> { new BuffSnapshot { Guid = "b", SecondsLeft = 10 } } };
            var v = new UnitSnapshot { UnitId = "u", X = 1.01f, HasVelocity = true, VX = 1, HasBuffs = true, Buffs = new List<BuffSnapshot> { new BuffSnapshot { Guid = "b", SecondsLeft = 9 } } };
            Check(Snapdelta.Diff(u, 100, v, 100 + 1 / 3600.0) == 0, "diff: moved 1 cm while moving, buff a second nearer its unchanged end: unchanged");
            v.HasVelocity = false; v.VX = 0;
            Check((Snapdelta.Diff(u, 100, v, 100 + 1 / 3600.0) & Snapdelta.FPos) != 0, "diff: a unit that stopped gets its exact position");
            v.Buffs[0].SecondsLeft = 12;
            Check((Snapdelta.Diff(u, 100, v, 100 + 1 / 3600.0) & Snapdelta.FBuffs) != 0, "diff: a buff whose end moved (cast again) is resent");
            var go = new MotionIntent { Kind = MotionKind.Move, X = 5, Z = 5, Walk = 1, Approach = 0.3f };
            var u2 = new UnitSnapshot { UnitId = "u", Motion = go };
            var v2 = new UnitSnapshot { UnitId = "u", Motion = new MotionIntent { Kind = MotionKind.Move, X = 5.01f, Z = 5, Walk = 1, Approach = 0.3f } };
            Check(Snapdelta.Diff(u2, 1, v2, 1) == 0, "diff (motion #452): the same move intent (destination within 5 cm) is not resent");
            v2.Motion = new MotionIntent { Kind = MotionKind.Move, X = 7, Z = 5, Walk = 1, Approach = 0.3f };
            Check(Snapdelta.Diff(u2, 1, v2, 1) == Snapdelta.FMotion, "diff (motion): a new destination is resent, and only the intent");
            v2.Motion = new MotionIntent { Kind = MotionKind.Engage, TargetId = "t" };
            u2.Motion = new MotionIntent { Kind = MotionKind.Engage, TargetId = "t2" };
            Check(Snapdelta.Diff(u2, 1, v2, 1) == Snapdelta.FMotion && Snapdelta.Diff(v2, 1, v2, 1) == 0, "diff (motion): another engaged unit is resent, the same one is not");
            Check(Snapdelta.Carry(0.2f, 100, 100 + 1 / 3600.0) == 0 && Snapdelta.Carry(-1, 1, 2) == -1, "carry: a timed buff never turns permanent, a permanent one stays");
        }

        // ---- audit item 1: links on the same base share one delta per snapshot; each link gets exactly the bytes the
        // host would send it without sharing, every frame it rebuilds is the host's, and links that drifted apart share
        // again after the next periodic keyframe (three players: two acknowledging in step, one late and lossy for a
        // while, keys forced now and then, an area change)
        {
            var w = new World(21, 40);
            var r = new Random(77);
            var shared = new SnapdeltaHost();
            var plain = new SnapdeltaHost { NoShare = true };
            var clients = new[] { new SnapdeltaClient(), new SnapdeltaClient(), new SnapdeltaClient() };
            var frames = new Dictionary<int, SnapFrame>();
            int compared = 0, differ = 0, keysSeen = 0, rebuilt = 0, hitsAt350 = 0;
            int[] keysOf = new int[3];
            string firstDiff = null, wrong = null;
            double now = 0;
            for (int tick = 0; tick < 400; tick++)
            {
                now += 0.25;
                if (tick == 200) { w.Area = "area-2"; w.Units.RemoveRange(0, w.Units.Count / 3); }
                w.Step(0.25);
                var f = new SnapFrame { Seq = shared.NextSeq(), Area = w.Area, HostTime = now, GameHours = w.GameSeconds / 3600.0, Units = w.Snapshot() };
                plain.NextSeq();
                frames[f.Seq] = f;
                byte[] kb = Protocol.Encode(Snapdelta.AsSnapshot(f));
                if (tick < 300 && r.Next(60) == 0) { int p = r.Next(3); shared.ForceKey(p + 1); plain.ForceKey(p + 1); }
                if (tick == 350) hitsAt350 = shared.MemoHits;
                for (int p = 0; p < 3; p++)
                {
                    bool k1, k2;
                    byte[] a = shared.For(p + 1, f, () => kb, now, out k1);
                    byte[] b = plain.For(p + 1, f, () => kb, now, out k2);
                    compared++;
                    if (k1) { keysSeen++; keysOf[p]++; }
                    if (k1 != k2 || !a.SequenceEqual(b)) { differ++; if (firstDiff == null) firstDiff = "tick " + tick + " player " + (p + 1) + (k1 != k2 ? " key/delta" : " bytes"); }
                    // player 3 loses a quarter of its snapshots and acknowledges late until tick 300; the others miss every ninth ack
                    bool lost = p == 2 && tick < 300 && r.Next(4) == 0;
                    if (lost) continue;
                    Message m = Protocol.Decode(a);
                    SnapFrame got;
                    if (m.Type == MsgType.Snapshot) got = clients[p].OnKey(m) ? new SnapFrame { Seq = m.Seq, Units = m.Units, GameHours = m.HostGameHours } : null;
                    else { bool ask; got = clients[p].OnDelta(m, out ask); if (ask) { shared.AskedKey(p + 1); plain.AskedKey(p + 1); } }
                    if (got == null) continue;
                    rebuilt++;
                    string d = Differ(frames[got.Seq].Units, got.Units, false, got.GameHours);
                    if (d != null && wrong == null) wrong = "player " + (p + 1) + " frame " + got.Seq + ": " + d;
                    if (p < 2 && tick < 300 && tick % 9 == 8) continue;
                    double at = now + (p == 2 && tick < 300 ? 0.1 + 0.25 * r.Next(3) : 0.1);
                    shared.Ack(p + 1, got.Seq, at); plain.Ack(p + 1, got.Seq, at);
                }
            }
            Check(differ == 0, "shared delta: every player got exactly the bytes the host makes it without sharing (" + compared + " sends, " + keysSeen + " keys" + (firstDiff != null ? "; first difference " + firstDiff : "") + ")");
            Check(wrong == null && rebuilt > 1000, "shared delta: every frame the players rebuilt is the host's (" + rebuilt + " frames" + (wrong != null ? "; " + wrong : "") + ")");
            Check(shared.MemoHits > 100, "shared delta: players on the same base shared one delta (" + shared.MemoHits + " shared)");
            Check(shared.MemoHits - hitsAt350 == 2 * 50, "shared delta: once the late player keeps up, the periodic keyframes bring all three onto one base (" + (shared.MemoHits - hitsAt350) + " of 100 possible shares in the last 50 snapshots)");
            int maxKeys = keysOf.Max();
            Check(maxKeys <= 400 * 0.25 / Snapdelta.KeyEverySeconds * 2 + 12, "shared delta: lining up periodic keyframes costs few extra ones (keys per player " + string.Join(", ", keysOf.Select(k => k.ToString()).ToArray()) + ")");
        }

        // ---- the host's keyframe rules
        {
            var w = new World(9, 30);
            var h = new SnapdeltaHost();
            bool key = false;
            Func<int, double, byte[]> send = (conn, t) => { w.Step(0.25); var f = new SnapFrame { Seq = h.NextSeq(), Area = w.Area, HostTime = t, GameHours = w.GameSeconds / 3600, Units = w.Snapshot() }; byte[] kb = Protocol.Encode(Snapdelta.AsSnapshot(f)); return h.For(conn, f, () => kb, t, out key); };
            send(1, 0.25); Check(key, "host: the first snapshot to a player is a keyframe");
            send(1, 0.5); Check(key, "host: a player that never acknowledged (older build, switch off) keeps getting keyframes, numbered");
            h.Ack(1, 2, 0.6);
            byte[] d = send(1, 0.75);
            Check(!key && d[0] == (byte)MsgType.SnapDelta, "host: after an acknowledgement, a delta (" + d.Length + " B)");
            h.Ack(1, 3, 0.8);
            send(1, 1.0); Check(!key, "host: deltas go on while acknowledgements come");
            send(1, 3.5); Check(key && h.AckWindowKeys == 1, "host: no acknowledgement for more than " + Snapdelta.AckWindowSeconds + " s: a keyframe");
            h.Ack(1, 5, 3.6); send(1, 3.75); Check(!key, "host: deltas again after it is acknowledged");
            h.ForceKey(1); send(1, 4.0); Check(key, "host: a keyframe when asked (join, after a load, a missing base)");
            h.Ack(1, 7, 4.1); w.Area = "other"; send(1, 4.25); Check(key, "host: a keyframe after an area change");
            h.Ack(1, 8, 4.3); send(1, 4.5); Check(!key, "host: then deltas again");
            double t2 = 4.5; for (int i = 0; i < 45; i++) { t2 += 0.25; h.Ack(1, 8 + i, t2 - 0.1); send(1, t2); }
            Check(h.Keys >= 6, "host: a keyframe at least every " + Snapdelta.KeyEverySeconds + " s as a safety net (" + h.Stats() + ")");
            send(2, 15); Check(key, "host: each player has its own baseline");
        }

        // ---- audit P6: the window line per link (keyframes vs deltas and their bytes, the fields the deltas carried)
        {
            var w = new World(12, 8) { Reorder = false };
            var h = new SnapdeltaHost();
            bool key;
            Func<int, int, double, byte[]> send = (conn, seq, t) => { var f = new SnapFrame { Seq = seq, Area = w.Area, HostTime = t, GameHours = w.GameSeconds / 3600, Units = w.Snapshot() }; byte[] kb = Protocol.Encode(Snapdelta.AsSnapshot(f)); return h.For(conn, f, () => kb, t, out key); };
            Check(h.WindowLine(null) == "", "window line: empty before anything is sent");
            byte[] k1 = send(1, h.NextSeq(), 0.25), k2 = send(2, h.NextSeq(), 0.25);
            h.Ack(1, 1, 0.3);
            w.Units[0].Damage += 3; w.Units[1].Damage += 1; w.Units[1].X += 2;
            byte[] d1 = send(1, h.NextSeq(), 0.5);
            string line = h.WindowLine(c => c == 1 ? "player 2" : null);
            Check(line.StartsWith("snapshots sent: player 2 ") && line.Contains("(keys 1 = ") && line.Contains("deltas 1 = ") && line.Contains("avg " + d1.Length + " B")
                && line.Contains("; connection 2 ") && line.Contains("delta units 2, fields pos 1 damage 2") && !line.Contains("life"),
                "window line: each link's keyframes and deltas, named by the session, and the fields that changed (" + line + ")");
            Check(h.WindowLine(null) == "" && h.Keys == 2 && h.Deltas == 1, "window line: the counts start again; the totals since the start stay");
        }

        // ---- the joined copy's rules: an older delta is dropped (never applied over a newer frame); a base in another area is not used
        {
            var w = new World(11, 10) { Reorder = false };
            var k5 = new SnapFrame { Seq = 5, Area = "A", HostTime = 1, GameHours = w.GameSeconds / 3600, Units = w.Snapshot() };
            w.Step(0.25);
            var f6 = new SnapFrame { Seq = 6, Area = "A", HostTime = 1.25, GameHours = w.GameSeconds / 3600, Units = w.Snapshot() };
            w.Step(0.25);
            var f7 = new SnapFrame { Seq = 7, Area = "A", HostTime = 1.5, GameHours = w.GameSeconds / 3600, Units = w.Snapshot() };
            Func<SnapFrame, SnapFrame, string, Message> delta = (b, f, area) => Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.SnapDelta, Area = area, Seq = f.Seq, BaseSeq = b.Seq, HasClock = true, HostTime = f.HostTime, HostGameHours = f.GameHours, Delta = Snapdelta.Make(b, f) }));
            var c = new SnapdeltaClient();
            bool ask;
            Check(c.OnKey(Protocol.Decode(Protocol.Encode(Snapdelta.AsSnapshot(k5)))), "client: a keyframe is kept as a base");
            Check(c.OnDelta(delta(k5, f7, "A"), out ask) != null && !ask, "client: a delta on that base rebuilds its frame");
            SnapFrame late = c.OnDelta(delta(k5, f6, "A"), out ask);
            Check(late == null && !ask && c.Stale == 1, "client: a delta older than the newest frame (it came late) is dropped, not applied over the newer one");
            var c2 = new SnapdeltaClient();
            c2.OnKey(Protocol.Decode(Protocol.Encode(Snapdelta.AsSnapshot(k5))));
            SnapFrame other = c2.OnDelta(delta(k5, f6, "B"), out ask);
            Check(other == null && ask && c2.MissingBase == 1, "client: a delta for another area than its base's is not merged; a keyframe is asked for");
        }

        // ---- the fuzz: loss, reorder and delay both ways; every rebuilt frame equals the host's whole one
        {
            var runs = new[] { new { Loss = 0.0, Delay = 0.1 }, new { Loss = 0.05, Delay = 0.6 }, new { Loss = 0.2, Delay = 1.5 }, new { Loss = 0.4, Delay = 3.0 } };
            int seed = 0;
            foreach (var run in runs)
            {
                int total = 0, keys = 0, deltas = 0; string first = null, finalFirst = null;
                for (int s = 0; s < 6; s++)
                {
                    int c, k, dl; string p, fp;
                    Fuzz(1000 + seed++, run.Loss, run.Delay, out c, out k, out dl, out p, out fp);
                    total += c; keys += k; deltas += dl;
                    if (p != null && first == null) first = p;
                    if (fp != null && finalFirst == null) finalFirst = fp;
                }
                Check(first == null && total > 100, "fuzz loss " + (int)(run.Loss * 100) + "%, delay up to " + N(run.Delay) + " s: every rebuilt frame (" + total + ") is the host's whole snapshot of the same number, within 2 cm for moving units and 0.5 s for buff times (" + keys + " keyframes, " + deltas + " deltas)" + (first != null ? "; " + first : ""));
                Check(finalFirst == null, "fuzz loss " + (int)(run.Loss * 100) + "%: after the world stands still, the joined copy ends exactly where whole snapshots leave it" + (finalFirst != null ? "; " + finalFirst : ""));
            }
        }

        // ---- a loopback session, 100 units: whole snapshots, then deltas (bytes per unit, the joined copy's cost)
        {
            double fullPerUnit, deltaPerUnit, fullUs, deltaUs; bool same;
            Session100(false, 12994, out fullPerUnit, out fullUs, out same);
            Check(same, "session, switch off: the joined copy applies the host's units as whole snapshots");
            string stats;
            Session100(true, 12995, out deltaPerUnit, out deltaUs, out same, out stats);
            Check(same, "session, switch on: the joined copy applies the same units, rebuilt from deltas (" + stats + ")");
            Console.WriteLine("info snapdelta 100 fight units, half of them moving: whole snapshots " + N(fullPerUnit) + " B/unit, joined copy " + N(fullUs) + " us per snapshot (decode)"
                + "; with deltas " + N(deltaPerUnit) + " B/unit, " + N(deltaUs) + " us per snapshot (decode and rebuild)");
            Check(LastHostSent > 20 && LastHostEncodedWhole * 4 < LastHostSent, "session, switch on: the host encodes the whole snapshot only for keyframes (" + LastHostEncodedWhole + " of " + LastHostSent + " snapshots sent)");
            Check(deltaPerUnit < fullPerUnit * 0.5, "session: deltas need less than half the bytes per unit (" + N(deltaPerUnit) + " vs " + N(fullPerUnit) + ")");
        }

        FeatureSwitches.Set(FeatureSwitches.SnapDelta, was);
        Console.WriteLine(failed == 0 ? "SNAPDELTA ALL PASSED" : "SNAPDELTA " + failed + " FAILED");
        return failed;
    }

    static int LastHostEncodedWhole, LastHostSent;

    static void Session100(bool on, int port, out double perUnit, out double usPerSnapshot, out bool same)
    {
        string stats; Session100(on, port, out perUnit, out usPerSnapshot, out same, out stats);
    }

    /// <summary>100 fight units (CrowdTest's shape), the even ones walking, a few hit each snapshot; 5 s measured.</summary>
    static void Session100(bool on, int port, out double perUnit, out double usPerSnapshot, out bool same, out string stats)
    {
        FeatureSwitches.Set(FeatureSwitches.SnapDelta, on);
        var hg = new FakeGame("sd-h"); var cg = new FakeGame("sd-c");
        var w = new World(77, 100);
        foreach (Unit u in w.Units) { u.InCombat = true; u.HasAttack = true; if (u.Attack.Count == 0) u.Attack.Add("f" + new string('a', 31)); u.HasBuffs = true; while (u.Buffs.Count < 3) u.Buffs.Add(new Buff { Guid = "b" + u.Buffs.Count + new string('c', 31), End = u.Buffs.Count == 0 ? -1 : w.GameSeconds + 60 }); }
        List<UnitSnapshot> last = null;
        hg.SnapshotOverride = () =>
        {
            for (int i = 0; i < w.Units.Count; i++)
            {
                Unit u = w.Units[i];
                u.Moving = i % 2 == 0; u.VX = 2; u.VZ = 1;
                if (u.Moving) { u.X += 0.5f; u.Z += 0.25f; }
                if (i % 13 == (int)(w.GameSeconds * 4) % 13) u.Damage++;
            }
            w.GameSeconds += 0.25;
            hg.GameHours = w.GameSeconds / 3600;
            return last = w.Snapshot();
        };
        hg.GameHours = w.GameSeconds / 3600;
        var host = new Session(hg); host.AutoSendSaves = false; host.StartHost(port, "Hosty");
        var c = new Session(cg);
        c.Join("127.0.0.1", port, "Cleo");
        Action<double> run = s => { for (double t = 0; t < s; t += 0.25) { host.Update(0.25f); c.Update(0.25f); TW.Nap(6); } };
        for (int i = 0; i < 80 && !c.Welcomed; i++) run(0.25);
        run(2);
        long bytes0 = c.SnapshotBytesReceived; int n0 = c.SnapshotsReceived; long ticks0 = c.SnapshotDecodeTicks;
        run(5);
        int n = c.SnapshotsReceived - n0;
        perUnit = n == 0 ? 0 : (double)(c.SnapshotBytesReceived - bytes0) / n / 100.0;
        usPerSnapshot = n == 0 ? 0 : (c.SnapshotDecodeTicks - ticks0) * 1e6 / Stopwatch.Frequency / n;
        // stop the world and let the last one arrive: the joined copy's units are the host's last whole list
        hg.SnapshotOverride = () => { hg.GameHours = w.GameSeconds / 3600; foreach (Unit u in w.Units) u.Moving = false; return last = w.Snapshot(); };
        run(2);
        same = cg.Applied != null && last != null && Differ(last, cg.Applied, true, c.AppliedGameHours) == null;
        stats = host.SnapHost.Stats() + "; joined copy: " + c.SnapClient.Stats();
        LastHostEncodedWhole = host.SnapshotsEncodedWhole; LastHostSent = host.SnapshotsSentTo.Values.Sum();
        host.Stop(); c.Stop();
    }
}

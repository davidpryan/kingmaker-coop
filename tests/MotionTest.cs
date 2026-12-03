// Thread "motion" (#452, docs/design/motion.md): the host's movement intent in the snapshot (an optional tagged block
// after the velocities), the joined copy's rules for its local move orders (Motion.Decide), the drift rule
// (Motion.CorrectionDue), and a small simulation that compares corrections with and without following the intent.
// Not part of the mod. Build together with LoopbackTest.cs. TCP port 12990.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class MotionTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) failed++; }
    static bool Near(float a, float b, float within) { return Math.Abs(a - b) <= within; }

    static UnitSnapshot Unit(string id, float x, float z) { return new UnitSnapshot { UnitId = id, X = x, Y = 1f, Z = z }; }

    static Message RoundTrip(List<UnitSnapshot> units, bool clock = true)
    {
        byte[] data = Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = "a", Units = units, HasClock = clock, HostTime = 5, HostGameHours = 6 });
        return Protocol.Decode(data);
    }

    public static int Run()
    {
        failed = 0;

        // ---- wire
        var units = new List<UnitSnapshot> { Unit("a", 0, 0), Unit("b", 10, 10), Unit("c", -5, 3), Unit("d", 1, 1), Unit("e", 2, 2) };
        units[0].Motion = new MotionIntent { Kind = MotionKind.Move, X = 12.34f, Y = 1.5f, Z = -7.77f, Walk = 1, Speed = 4.4f, Approach = 1.2f };
        units[1].Motion = new MotionIntent { Kind = MotionKind.Engage, TargetIndex = 2, TargetId = "c" };
        units[2].Motion = MotionIntent.Standing;
        units[3].Motion = new MotionIntent { Kind = MotionKind.Move, X = 5000f, Y = 2f, Z = -4000f, Walk = 0, Approach = 0.3f };   // beyond Int16 steps: absolute
        units[4].Motion = null;   // a party member: no intent from the host
        units[0].HasVelocity = true; units[0].VX = 3; units[0].VZ = -1;
        Message back = RoundTrip(units);
        var a = back.Units[0].Motion;
        Check(a != null && a.Kind == MotionKind.Move && Near(a.X, 12.34f, 0.03f) && Near(a.Y, 1.5f, 0.03f) && Near(a.Z, -7.77f, 0.03f) && a.Walk == 1 && Near(a.Speed, 4.4f, 0.051f) && Near(a.Approach, 1.2f, 0.051f),
            "wire: a move intent comes back within 5 cm, with walk type, speed and approach (" + a + ")");
        Check(back.Units[0].HasVelocity && back.Units[0].VX == 3, "wire: the velocity block before it still reads");
        var b = back.Units[1].Motion;
        Check(b != null && b.Kind == MotionKind.Engage && b.TargetId == "c", "wire: an engage intent names its target's unit id");
        Check(back.Units[2].Motion != null && back.Units[2].Motion.Kind == MotionKind.Stand && back.Units[4].Motion != null && back.Units[4].Motion.Kind == MotionKind.Stand,
            "wire: with the block present every unit not listed stands");
        var d = back.Units[3].Motion;
        Check(d.Kind == MotionKind.Move && d.X == 5000f && d.Z == -4000f && d.Speed == 0f && d.Walk == 0, "wire: a far destination goes as absolute floats; no speed when none was sent");

        var plain = new List<UnitSnapshot> { Unit("a", 0, 0), Unit("b", 1, 1) };
        plain[0].HasVelocity = true; plain[0].VX = 1;
        Message noBlock = RoundTrip(plain);
        Check(noBlock.Units.All(u => u.Motion == null) && noBlock.Units[0].HasVelocity, "wire: without the host's switch no unit carries an intent (null), velocities as before");
        int without = Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = "a", Units = plain, HasClock = true }).Length;
        plain[0].Motion = MotionIntent.Standing; plain[1].Motion = MotionIntent.Standing;
        int standing = Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = "a", Units = plain, HasClock = true }).Length;
        Check(standing - without == 5, "wire: a block where everyone stands costs its 5-byte header only (" + (standing - without) + ")");
        plain[0].Motion = new MotionIntent { Kind = MotionKind.Move, X = 3, Y = 1, Z = 3, Walk = 1, Speed = 4f, Approach = 1f };
        int one = Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = "a", Units = plain, HasClock = true }).Length;
        Check(one - standing == 11, "wire: one walking unit costs 11 bytes (" + (one - standing) + ")");

        var noClockUnits = new List<UnitSnapshot> { Unit("a", 0, 0) };
        noClockUnits[0].Motion = new MotionIntent { Kind = MotionKind.Move, X = 2, Y = 1, Z = 2, Approach = 0.5f };
        Message noClock = RoundTrip(noClockUnits, false);
        Check(noClock.Units[0].Motion != null && noClock.Units[0].Motion.Kind == MotionKind.Move, "wire: a snapshot without the clock still carries the block (the clock slot is written as zeros, as for velocities)");

        var selfEngage = new List<UnitSnapshot> { Unit("a", 0, 0), Unit("b", 0, 0) };
        selfEngage[0].Motion = new MotionIntent { Kind = MotionKind.Engage, TargetIndex = 0 };
        selfEngage[1].Motion = new MotionIntent { Kind = MotionKind.Engage, TargetIndex = 7 };
        Message se = RoundTrip(selfEngage);
        Check(se.Units.All(u => u.Motion.Kind == MotionKind.Stand), "wire: an engage of itself or of a unit not in the snapshot is sent as standing");

        bool threw = false;
        try
        {
            var bad = new MemoryStream();
            var w = new BinaryWriter(bad);
            w.Write(Motion.BlockTag); w.Write(1); w.Write((ushort)9); w.Write((byte)1);
            var r = new BinaryReader(new MemoryStream(bad.ToArray()));
            Motion.ReadBlock(r, new List<UnitSnapshot> { Unit("a", 0, 0) });
        }
        catch (InvalidDataException) { threw = true; }
        Check(threw, "wire: a bad unit index is refused (InvalidDataException), as for velocities");
        var other = new BinaryReader(new MemoryStream(new byte[] { 0x56, 0, 0, 0, 0, 1 }));
        var untouched = new List<UnitSnapshot> { Unit("a", 0, 0) };
        Motion.ReadBlock(other, untouched);
        Check(other.BaseStream.Position == 0 && untouched[0].Motion == null, "wire: another tag is left for its own reader (rewound)");

        // ---- the joined copy's rules
        var to = new MotionIntent { Kind = MotionKind.Move, X = 20, Z = 0, Walk = 1, Speed = 4, Approach = 1 };
        Check(Motion.Decide(to, null, false, false, true, 0, 0) == MotionStep.Start, "decide: a move intent and no order of ours: start");
        Check(Motion.Decide(to, null, false, false, false, 0, 0) == MotionStep.Nothing, "decide: not allowed (turn-based, paused, guard): nothing");
        Check(Motion.Decide(to, to, true, false, false, 5, 0) == MotionStep.Stop, "decide: not allowed any more while ours runs: stop");
        Check(Motion.Decide(to, to, true, false, true, 5, 0) == MotionStep.Nothing, "decide: the same intent while ours runs: keep it");
        var nudged = new MotionIntent { Kind = MotionKind.Move, X = 20.5f, Z = 0.3f, Walk = 1, Speed = 4.2f, Approach = 1 };
        Check(Motion.Decide(nudged, to, true, false, true, 5, 0) == MotionStep.Nothing, "decide: a destination moved by less than 0.75 m: keep the order");
        var far = new MotionIntent { Kind = MotionKind.Move, X = 60, Z = 0, Walk = 1, Speed = 4, Approach = 1 };
        var bit = new MotionIntent { Kind = MotionKind.Move, X = 62.5f, Z = 0, Walk = 1, Speed = 4, Approach = 1 };
        Check(Motion.Decide(bit, far, true, false, true, 0, 0) == MotionStep.Nothing, "decide: 2.5 m on a 60 m walk (under 20% of the way left): keep the order");
        Check(Motion.Decide(bit, far, true, false, true, 55, 0) == MotionStep.Replace, "decide: the same 2.5 m with 5 m left: replace");
        var walk = new MotionIntent { Kind = MotionKind.Move, X = 20, Z = 0, Walk = 0, Speed = 2, Approach = 1 };
        Check(Motion.Decide(walk, to, true, false, true, 5, 0) == MotionStep.Replace, "decide: walk type or speed changed: replace");
        var walkOnly = new MotionIntent { Kind = to.Kind, X = to.X, Y = to.Y, Z = to.Z, Walk = to.Walk == 1 ? 0 : 1, Speed = to.Speed, Approach = to.Approach };
        Check(Motion.Decide(walkOnly, to, true, false, true, 5, 0) == MotionStep.Replace, "decide: only the walk type changed (walk to run), same place and speed: replace");
        Check(Motion.Decide(to, to, false, true, true, 19.5f, 0) == MotionStep.Nothing, "decide: ours arrived and the intent is unchanged: nothing (no restart; drift is the glide's)");
        Check(Motion.Decide(to, null, false, false, true, 19.5f, 0) == MotionStep.Nothing, "decide: already within approach + 0.3 m: no order");
        Check(Motion.Decide(MotionIntent.Standing, to, true, false, true, 5, 0) == MotionStep.Stop && Motion.Decide(null, to, true, false, true, 5, 0) == MotionStep.Stop,
            "decide: the host's unit stands (or no intent came): stop ours");
        var fight = new MotionIntent { Kind = MotionKind.Engage, TargetId = "p" };
        Check(Motion.Decide(fight, to, true, false, true, 5, 0) == MotionStep.Stop, "decide: engaged while ours runs: stop ours (the attack is the host's)");
        Check(Motion.Decide(fight, null, false, false, true, 5, 0) == MotionStep.Face && Motion.Decide(fight, fight, false, false, true, 5, 0) == MotionStep.Nothing,
            "decide: engaged and standing: face the target once");

        Check(Motion.Decide(to, null, false, false, true, 0, 0, true) == MotionStep.Nothing && Motion.Decide(fight, null, false, false, true, 0, 0, true) == MotionStep.Nothing
            && Motion.Decide(MotionIntent.Standing, null, false, false, true, 0, 0, true) == MotionStep.Nothing,
            "decide: a relayed order walks or engages the unit here: no local order of ours, whatever the intent");
        Check(Motion.Decide(walk, to, true, false, true, 5, 0, true) == MotionStep.Replace, "decide: ours running (it is the unit's move here, so not relayed): the rules as before");

        // Never anything but a move, a stop, a turn or nothing, whatever comes in (the game part maps only these).
        var kinds = new[] { null, MotionIntent.Standing, to, nudged, walk, fight, new MotionIntent { Kind = MotionKind.Engage, TargetId = "q" } };
        var steps = new HashSet<MotionStep>();
        foreach (var want in kinds) foreach (var applied in kinds) foreach (bool running in new[] { false, true }) foreach (bool finished in new[] { false, true }) foreach (bool allowed in new[] { false, true }) foreach (bool relayed in new[] { false, true })
            steps.Add(Motion.Decide(want, applied, running, finished, allowed, 3, 0, relayed));
        Check(steps.SetEquals(new[] { MotionStep.Nothing, MotionStep.Start, MotionStep.Replace, MotionStep.Stop, MotionStep.Face }), "decide: every combination ends in nothing, start, replace, stop or face (" + string.Join(", ", steps.Select(x => x.ToString()).ToArray()) + ")");

        // ---- drift rule
        Check(Motion.CorrectionDue(1.0f, 2f, true, 0.75f, false) && !Motion.CorrectionDue(1.0f, 2f, true, 0.75f, true), "drift: 1 m behind a moving host unit glides today, not while this copy walks it");
        Check(Motion.CorrectionDue(2.5f, 2f, true, 0.75f, true) && !Motion.CorrectionDue(0.5f, 2f, false, 0.75f, false), "drift: beyond the tolerance it corrects either way; a standing unit within it never");

        // ---- simulation: a host unit walks 30 m at 4 m/s; snapshots every 0.5 s arrive 0.1 s late.
        int glideOnly = Simulate(false), following = Simulate(true);
        Check(following * 4 <= glideOnly && following <= 2, "simulation: corrections while following the intent " + following + ", glides only " + glideOnly);

        // ---- the game part makes only move orders (source check)
        string src = FindSource("src/Game/GameBridge.Motion.cs");
        if (src == null) Check(false, "source: src/Game/GameBridge.Motion.cs found");
        else
        {
            bool onlyMoves = !src.Contains("new UnitAttack") && !src.Contains("new UnitUseAbility") && !src.Contains("new UnitInteract") && !src.Contains("new UnitLoot")
                && !src.Contains("AddToQueue") && !src.Contains("RuleDealDamage") && !src.Contains("Rulebook.Trigger");
            Check(onlyMoves, "source: the motion part builds no attack, ability, interaction or rule (only UnitMoveTo)");
            int runs = src.Split(new[] { "Commands.Run(" }, StringSplitOptions.None).Length - 1;
            Check(runs <= 1, "source: the motion part runs orders in one place only (" + runs + ")");
        }

        // ---- loopback: the host's intents reach the joined copy's ApplySnapshot through the session, whole
        {
            int port = 12990;
            var hg = new FakeGame("motion-h"); var cg = new FakeGame("motion-c");
            var crowd = new List<UnitSnapshot>();
            for (int i = 0; i < 20; i++)
            {
                var u = Unit("enemy-" + i, i, -i);
                if (i % 3 == 0) u.Motion = new MotionIntent { Kind = MotionKind.Move, X = i + 10, Y = 1f, Z = 4f, Walk = 1, Speed = 4.5f, Approach = 1f };
                else if (i % 3 == 1) u.Motion = new MotionIntent { Kind = MotionKind.Engage, TargetIndex = 0, TargetId = "enemy-0" };
                else u.Motion = MotionIntent.Standing;
                crowd.Add(u);
            }
            hg.SnapshotOverride = () => crowd;
            var host = new Session(hg); host.AutoSendSaves = false; host.StartHost(port, "Hosty");
            var c = new Session(cg);
            c.Join("127.0.0.1", port, "Cleo");
            Action<double> run = sec => { for (double t = 0; t < sec; t += 0.25) { host.Update(0.25f); c.Update(0.25f); TW.Nap(6); } };
            for (int i = 0; i < 80 && !c.Welcomed; i++) run(0.25);
            Check(c.Welcomed, "loopback: joined");
            run(2);
            var got = cg.Applied;
            bool whole = got != null && got.Count == 20
                && got.Where((u, i) => i % 3 == 0).All(u => u.Motion != null && u.Motion.Kind == MotionKind.Move && Near(u.Motion.X, u.X + 10, 0.06f) && Near(u.Motion.Speed, 4.5f, 0.06f))
                && got.Where((u, i) => i % 3 == 1).All(u => u.Motion != null && u.Motion.Kind == MotionKind.Engage && u.Motion.TargetId == "enemy-0")
                && got.Where((u, i) => i % 3 == 2).All(u => u.Motion != null && u.Motion.Kind == MotionKind.Stand);
            Check(whole, "loopback: the client's ApplySnapshot gets every unit's intent (move, engage, stand) as the host made it");
            c.Stop(); host.Stop();
        }

        Console.WriteLine("MotionTest: " + (failed == 0 ? "all ok" : failed + " failed"));
        return failed;
    }

    static string FindSource(string rel)
    {
        string dir = Directory.GetCurrentDirectory();
        for (int i = 0; i < 4 && dir != null; i++)
        {
            string p = Path.Combine(dir, rel);
            if (File.Exists(p)) return File.ReadAllText(p);
            dir = Path.GetDirectoryName(dir);
        }
        return null;
    }

    /// <summary>
    /// Counts the corrections (glides or teleports) the joined copy makes for one walking unit. Glides only: the unit
    /// moves only by a glide of 0.5 s toward the host's position plus its velocity. Following: a move order to the
    /// host's destination at the host's speed, starting when the first snapshot arrives; the glide rule with
    /// following = true.
    /// </summary>
    static int Simulate(bool follow)
    {
        const float speed = 4f, length = 30f, dt = 0.02f, every = 0.5f, late = 0.1f, tolerance = 2f, followMin = 0.75f;
        float local = 0f, glideLeft = 0f, glideAim = 0f;
        bool walking = false;
        int corrections = 0;
        float nextSnap = 0f;
        for (float t = 0f; t < 12f; t += dt)
        {
            if (t >= nextSnap + late)
            {
                float taken = nextSnap;
                nextSnap += every;
                float host = Math.Min(length, speed * taken);
                bool hostMoving = host < length;
                if (follow && hostMoving && Motion.Decide(new MotionIntent { Kind = MotionKind.Move, X = length, Speed = speed, Approach = 0.3f, Walk = 1 }, walking ? new MotionIntent { Kind = MotionKind.Move, X = length, Speed = speed, Approach = 0.3f, Walk = 1 } : null, walking, false, true, local, 0) == MotionStep.Start)
                    walking = true;
                float aim = hostMoving ? host + speed * late : host;
                float off = Math.Abs(aim - local);
                if (glideLeft <= 0f && Motion.CorrectionDue(off, tolerance + (hostMoving ? speed * (late + every) : 0f), hostMoving, followMin, follow && walking))
                { corrections++; glideLeft = every; glideAim = aim; }
            }
            if (walking && local < length) local = Math.Min(length, local + speed * dt);
            if (glideLeft > 0f)
            {
                float step = (glideAim - local) * Math.Min(1f, dt / glideLeft);
                if (!walking) glideAim += (glideAim < length ? speed * dt : 0f);
                local += step; glideLeft -= dt;
            }
        }
        return corrections;
    }
}

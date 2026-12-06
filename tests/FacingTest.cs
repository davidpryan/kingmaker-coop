// Thread "facing" (#324 item 5): the host's facing of standing units in the snapshot (an optional tagged block at the
// end of a keyframe, and the delta field FFacing), and the joined copy's rule for turning a unit (Facing.Follower).
// Not part of the mod. Build together with LoopbackTest.cs. No TCP port.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class FacingTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) failed++; }

    static UnitSnapshot Unit(string id, float x) { return new UnitSnapshot { UnitId = id, X = x, Y = 1f, Z = 2f }; }

    static Message RoundTrip(Message m) { return Protocol.Decode(Protocol.Encode(m)); }

    static Message Key(List<UnitSnapshot> units, int seq = 0, bool clock = true)
    {
        return new Message { Type = MsgType.Snapshot, Area = "a", Units = units, HasClock = clock, HostTime = 5, HostGameHours = 6, Seq = seq };
    }

    public static int Run()
    {
        failed = 0;

        // ---- angles
        Check(Facing.Quant(0f) == 0 && Facing.Quant(360f) == 0 && Facing.Quant(-90f) == 192 && Facing.Quant(90f) == 64 && Facing.Quant(720f + 180f) == 128,
            "angles: 0, 360, -90, 90 and 900 degrees quantize to 0, 0, 192, 64, 128");
        Check(Facing.Quant(float.NaN) == 0 && Facing.Quant(float.PositiveInfinity) == 0, "angles: NaN and infinity quantize to 0 (no throw)");
        bool close = true;
        for (float deg = 0; deg < 360f; deg += 7.3f) if (Facing.Apart(Facing.Degrees(Facing.Quant(deg)), deg) > 0.71f) close = false;
        Check(close, "angles: a round trip is within 0.71 degrees (half of 360/256)");
        Check(Math.Abs(Facing.Apart(350f, 10f) - 20f) < 0.01f && Math.Abs(Facing.Apart(10f, 350f) - 20f) < 0.01f && Math.Abs(Facing.Apart(-170f, 170f) - 20f) < 0.01f,
            "angles: apart goes the short way round (350 and 10 are 20 apart, either order, negatives too)");
        Check(Math.Abs(Facing.Apart(0f, 180f) - 180f) < 0.01f && Facing.Apart(45f, 45f + 720f) < 0.01f, "angles: opposite is 180, whole turns are 0");

        // ---- wire: keyframe
        var units = new List<UnitSnapshot> { Unit("a", 1), Unit("b", 2), Unit("c", 3) };
        units[0].HasFacing = true; units[0].Facing = 200;
        units[2].HasFacing = true; units[2].Facing = 0;
        units[1].HasVelocity = true; units[1].VX = 3; units[1].VZ = -1;
        Message back = RoundTrip(Key(units, 42));
        Check(back.Units[0].HasFacing && back.Units[0].Facing == 200 && !back.Units[1].HasFacing && back.Units[2].HasFacing && back.Units[2].Facing == 0,
            "wire: facings of standing units come back on the right units (a byte 0 too); a unit without one has none");
        Check(back.Units[1].HasVelocity && back.Units[1].VX == 3 && back.Seq == 42, "wire: the velocity block and the keyframe number before it still read");

        var plain = new List<UnitSnapshot> { Unit("a", 1), Unit("b", 2) };
        int without = Protocol.Encode(Key(plain, 7)).Length;
        Message noBlock = RoundTrip(Key(plain, 7));
        Check(noBlock.Units.All(u => !u.HasFacing) && noBlock.Seq == 7, "wire: without the host's switch no unit carries a facing, the number as before");
        plain[1].HasFacing = true; plain[1].Facing = 9;
        int one = Protocol.Encode(Key(plain, 7)).Length;
        Check(one - without == 10, "wire: one facing costs 10 bytes (tag, count, index, byte) (" + (one - without) + ")");

        Message noSeq = RoundTrip(Key(plain, 0));
        Check(noSeq.Seq == 0 && noSeq.Units[1].HasFacing && noSeq.Units[1].Facing == 9, "wire: without a keyframe number the block still reads (the number's reader rewinds)");
        Message noClock = RoundTrip(Key(plain, 0, false));
        Check(noClock.Units[1].HasFacing && noClock.Units[1].Facing == 9, "wire: without the clock the block still goes (the clock slot is written as zeros)");

        // an older reader (no facing support) reads what it knows and ignores the rest: shown by reading up to the number
        byte[] withFacing = Protocol.Encode(Key(plain, 7));
        byte[] cut = new byte[without];
        Array.Copy(withFacing, cut, without);
        Message older = Protocol.Decode(cut);
        Check(older.Seq == 7 && older.Units.Count == 2, "wire: everything before the block is byte for byte what an older host sends (it is appended last)");

        var bad = new MemoryStream();
        var bw = new BinaryWriter(bad);
        bw.Write(Facing.BlockTag); bw.Write(1); bw.Write(5); bw.Write((byte)3);
        bool threw = false;
        try { Facing.ReadBlock(new BinaryReader(new MemoryStream(bad.ToArray())), new List<UnitSnapshot> { Unit("x", 0) }); }
        catch (InvalidDataException) { threw = true; }
        Check(threw, "wire: a bad unit index is refused (InvalidDataException)");
        bad = new MemoryStream(); bw = new BinaryWriter(bad);
        bw.Write(Facing.BlockTag); bw.Write(9); bw.Write(0); bw.Write((byte)3);
        threw = false;
        try { Facing.ReadBlock(new BinaryReader(new MemoryStream(bad.ToArray())), new List<UnitSnapshot> { Unit("x", 0) }); }
        catch (InvalidDataException) { threw = true; }
        Check(threw, "wire: a count above the number of units is refused");
        bad = new MemoryStream(); bw = new BinaryWriter(bad);
        bw.Write((byte)0x56); bw.Write(0);
        var other = new BinaryReader(new MemoryStream(bad.ToArray()));
        var untouched = new List<UnitSnapshot> { Unit("x", 0) };
        Facing.ReadBlock(other, untouched);
        Check(other.BaseStream.Position == 0 && !untouched[0].HasFacing, "wire: another tag is left for its own reader (rewound)");

        // ---- wire: deltas
        var b0 = new List<UnitSnapshot> { Unit("a", 1), Unit("b", 2) };
        b0[0].HasFacing = true; b0[0].Facing = 10;
        var c0 = new List<UnitSnapshot> { Unit("a", 1), Unit("b", 2) };
        c0[0].HasFacing = true; c0[0].Facing = 10;
        Check(Snapdelta.Diff(b0[0], 6, c0[0], 6) == 0, "delta: the same facing is no change");
        c0[0].Facing = 11;
        Check(Snapdelta.Diff(b0[0], 6, c0[0], 6) == Snapdelta.FFacing, "delta: one step of turning is a facing change, nothing else");
        c0[1].HasFacing = true; c0[1].Facing = 77;
        Check(Snapdelta.Diff(b0[1], 6, c0[1], 6) == Snapdelta.FFacing, "delta: a facing that starts being sent is a change");
        Check(Snapdelta.Diff(c0[1], 6, b0[1], 6) == Snapdelta.FFacing, "delta: a facing that stops being sent (the unit walks off) is a change");

        var bf = new SnapFrame { Seq = 1, Area = "a", HostTime = 5, GameHours = 6, Units = b0 };
        var cf = new SnapFrame { Seq = 2, Area = "a", HostTime = 6, GameHours = 6, Units = c0 };
        DeltaBody d = Snapdelta.Make(bf, cf);
        var dm = new Message { Type = MsgType.SnapDelta, Area = "a", Seq = 2, BaseSeq = 1, HostTime = 6, HostGameHours = 6, Delta = d };
        Message db = RoundTrip(dm);
        List<UnitSnapshot> merged = Snapdelta.Merge(bf, db.Delta, 6);
        Check(merged.Count == 2 && merged[0].HasFacing && merged[0].Facing == 11 && merged[1].HasFacing && merged[1].Facing == 77,
            "delta: a delta sent over the wire rebuilds both facings");
        var stopped = new List<UnitSnapshot> { Unit("a", 1), Unit("b", 2) };
        List<UnitSnapshot> m2 = Snapdelta.Merge(cf, RoundTrip(new Message { Type = MsgType.SnapDelta, Area = "a", Seq = 3, BaseSeq = 2, HostTime = 7, HostGameHours = 6, Delta = Snapdelta.Make(cf, new SnapFrame { Seq = 3, Area = "a", GameHours = 6, Units = stopped }) }).Delta, 6);
        Check(!m2[0].HasFacing && !m2[1].HasFacing, "delta: facings no longer sent are gone after the merge");
        List<UnitSnapshot> same = Snapdelta.Merge(cf, new DeltaBody(), 6);
        Check(same[0].HasFacing && same[0].Facing == 11, "delta: an unchanged unit keeps its facing from the base frame");
        var nu = new List<UnitSnapshot> { Unit("a", 1), Unit("b", 2), Unit("n", 9) };
        nu[2].HasFacing = true; nu[2].Facing = 250;
        List<UnitSnapshot> m3 = Snapdelta.Merge(cf, RoundTrip(new Message { Type = MsgType.SnapDelta, Area = "a", Seq = 4, BaseSeq = 2, HostTime = 7, HostGameHours = 6, Delta = Snapdelta.Make(cf, new SnapFrame { Seq = 4, Area = "a", GameHours = 6, Units = nu }) }).Delta, 6);
        Check(m3.Count == 3 && m3[2].UnitId == "n" && m3[2].HasFacing && m3[2].Facing == 250, "delta: a new unit arrives with its facing");

        // ---- host
        Check(Facing.Send(true, false, false), "host: a standing living unit's facing is sent");
        Check(!Facing.Send(true, false, true) && !Facing.Send(true, true, false) && !Facing.Send(false, false, false), "host: not for a moving or dead unit, or with the switch off");

        // ---- joined copy
        var f = new Facing.Follower();
        byte east = Facing.Quant(90f);
        Check(!f.Due("u", east, 90f, true, 0) && f.Count.Differed == 0, "follow: the same facing: nothing");
        Check(!f.Due("u", east, 90f + Facing.TurnDegrees - 1f, true, 0.25), "follow: under 20 degrees apart: nothing (no twitching)");
        Check(!f.Due("u", east, 180f, true, 0.5), "follow: apart once: wait for the next snapshot (a turn may be in progress)");
        Check(f.Due("u", east, 180f, true, 0.75), "follow: apart twice in a row: turn");
        Check(!f.Due("u", east, 180f, true, 1.0) && !f.Due("u", east, 180f, true, 1.25), "follow: right after a turn: the count starts again and a second turn waits a second");
        Check(f.Due("u", east, 180f, true, 1.80), "follow: still apart a second later: turn again");
        Check(f.Count.Turned == 2 && f.Count.Held >= 1, "follow: counters count turns and the ones held back (" + f.Count + ")");

        var g = new Facing.Follower();
        g.Due("v", east, 180f, true, 0);
        Check(!g.Due("v", east, 90f, true, 0.25) && !g.Due("v", east, 180f, true, 0.5), "follow: apart, then the same, then apart: the count starts again");
        Check(g.Due("v", east, 180f, true, 0.75), "follow: ... and turns on the second difference in a row");
        g.Due("w", east, 180f, true, 0);
        Check(!g.Due("w", east, 180f, false, 0.25) && !g.Due("w", east, 180f, true, 0.5), "follow: a unit not free (own, walking, paused) is never turned, and resets the count");
        g.Due("x", east, 180f, true, 0);
        Check(!g.Due("x", null, 180f, true, 0.25) && !g.Due("x", east, 180f, true, 0.5), "follow: no facing from the host (walking there, older host) resets the count");
        Check(!g.Due("", east, 0f, true, 0) && !g.Due(null, east, 0f, true, 0), "follow: no unit id: nothing");
        var h = new Facing.Follower();
        for (int i = 0; i < Facing.MaxWatched + 5; i++) h.Due("u" + i, east, 180f, true, 0);
        Check(h.Watched <= Facing.MaxWatched, "follow: the list of watched units stays bounded (" + h.Watched + ")");

        // ---- the switch
        FeatureInfo info = FeatureSwitches.Find(FeatureSwitches.FacingHost);
        Check(info != null && info.OptIn && !info.MustMatchOnAll, "switch: 'facing' is in the opt-in list and need not match (the host sends, a joined copy follows)");

        Console.WriteLine("FacingTest: " + (failed == 0 ? "all passed" : failed + " failed"));
        return failed;
    }
}

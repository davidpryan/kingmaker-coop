using System;
using System.Collections.Generic;
using System.IO;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    /// <summary>What a host-run unit is doing with its feet, as the host sees it (thread "motion", #452).</summary>
    public enum MotionKind : byte { Stand = 0, Move = 1, Engage = 2 }

    /// <summary>
    /// One unit's movement intent: stand, move to a point (walk type, speed, approach radius), or engage another unit
    /// (stand and face it). Sent by the host in an optional snapshot block when its switch "motion" is on.
    /// </summary>
    public sealed class MotionIntent
    {
        public MotionKind Kind;
        /// <summary>Move: the destination.</summary>
        public float X, Y, Z;
        /// <summary>Move: the game's WalkSpeedType as a number (0 Slow, 1 Normal, 2 Charge, 3 Stealth in 2.1.7b).</summary>
        public int Walk;
        /// <summary>Move: the host's current speed in m/s, 0 when not sent.</summary>
        public float Speed;
        /// <summary>Move: how near the destination counts as there, in metres.</summary>
        public float Approach;
        /// <summary>Engage: the target's index in the snapshot's unit list (writer), and its unit id (after reading).</summary>
        public int TargetIndex = -1;
        public string TargetId = "";

        /// <summary>The shared "stands" intent every unit gets that a present block does not list.</summary>
        public static readonly MotionIntent Standing = new MotionIntent { Kind = MotionKind.Stand };

        public override string ToString()
        {
            if (Kind == MotionKind.Move) return "move " + X.ToString("0.0") + "," + Z.ToString("0.0") + " walk " + Walk + (Speed > 0 ? " " + Speed.ToString("0.0") + " m/s" : "");
            if (Kind == MotionKind.Engage) return "engage " + TargetId;
            return "stand";
        }
    }

    /// <summary>What the joined copy does about one unit after a snapshot (game-free; the game part only ever turns
    /// Start and Replace into a UnitMoveTo, Stop into stopping that same order, Face into DesiredOrientation).</summary>
    public enum MotionStep { Nothing, Start, Replace, Stop, Face }

    /// <summary>
    /// Thread "motion" (#452, docs/design/motion.md): the wire block and the joined copy's rules. Game-free; the game
    /// part is src/Game/GameBridge.Motion.cs.
    /// </summary>
    public static class Motion
    {
        /// <summary>Tag of the optional trailing block, after the velocities (Protocol.VelocityBlockTag 0x56).</summary>
        public const byte BlockTag = 0x4D;
        /// <summary>Relative destinations are sent in steps of this many metres as Int16 (+-1638 m).</summary>
        public const float Step = 0.05f;
        const int HeadKindMask = 0x03, HeadWalkShift = 2, HeadSpeed = 0x10, HeadAbsolute = 0x20;

        /// <summary>A replacement is due when the destination moved by more than this, or by ReplaceShare of the way left.</summary>
        public const float ReplaceMetres = 0.75f;
        public const float ReplaceShare = 0.2f;
        /// <summary>Within approach + this the unit is there already: no order.</summary>
        public const float ArriveSlack = 0.3f;
        /// <summary>A speed change above this (m/s) replaces the order.</summary>
        public const float SpeedSlack = 0.5f;

        // ---------------------------------------------------------------- wire

        /// <summary>True when any unit carries an intent (the host's switch was on when the snapshot was made).</summary>
        public static bool Any(List<UnitSnapshot> units)
        {
            if (units == null) return false;
            for (int i = 0; i < units.Count; i++) if (units[i].Motion != null) return true;
            return false;
        }

        static byte Quant(float metresOrSpeed, float unit) { return (byte)Math.Max(0, Math.Min(255, (int)Math.Round(metresOrSpeed / unit))); }

        /// <summary>Writes the block when any unit carries an intent. Standing units are not listed.</summary>
        public static void WriteBlock(BinaryWriter w, List<UnitSnapshot> units)
        {
            if (!Any(units)) return;
            int listed = 0;
            for (int i = 0; i < units.Count; i++) if (Listed(units, i)) listed++;
            w.Write(BlockTag);
            w.Write(listed);
            for (int i = 0; i < units.Count; i++)
            {
                if (!Listed(units, i)) continue;
                UnitSnapshot u = units[i];
                MotionIntent m = u.Motion;
                w.Write((ushort)i);
                if (m.Kind == MotionKind.Engage) { w.Write((byte)MotionKind.Engage); w.Write((ushort)m.TargetIndex); continue; }
                float dx = (m.X - u.X) / Step, dy = (m.Y - u.Y) / Step, dz = (m.Z - u.Z) / Step;
                bool absolute = Math.Abs(dx) > short.MaxValue || Math.Abs(dy) > short.MaxValue || Math.Abs(dz) > short.MaxValue
                    || float.IsNaN(dx) || float.IsNaN(dy) || float.IsNaN(dz);
                byte head = (byte)((int)MotionKind.Move | ((m.Walk & 3) << HeadWalkShift) | (m.Speed > 0 ? HeadSpeed : 0) | (absolute ? HeadAbsolute : 0));
                w.Write(head);
                if (absolute) { w.Write(m.X); w.Write(m.Y); w.Write(m.Z); }
                else { w.Write((short)Math.Round(dx)); w.Write((short)Math.Round(dy)); w.Write((short)Math.Round(dz)); }
                w.Write(Quant(m.Approach, 0.1f));
                if (m.Speed > 0) w.Write(Quant(m.Speed, 0.1f));
            }
        }

        static bool Listed(List<UnitSnapshot> units, int i)
        {
            MotionIntent m = units[i].Motion;
            if (m == null || m.Kind == MotionKind.Stand) return false;
            if (m.Kind == MotionKind.Engage) return m.TargetIndex >= 0 && m.TargetIndex < units.Count && m.TargetIndex <= ushort.MaxValue && m.TargetIndex != i;
            return i <= ushort.MaxValue;
        }

        /// <summary>Reads the block if it is next; otherwise rewinds and leaves every unit's Motion null.</summary>
        public static void ReadBlock(BinaryReader r, List<UnitSnapshot> units)
        {
            Stream s = r.BaseStream;
            if (s.Length - s.Position < 5) return;
            long start = s.Position;
            if (r.ReadByte() != BlockTag) { s.Position = start; return; }
            int n = r.ReadInt32();
            if (n < 0 || n > units.Count) throw new InvalidDataException("Bad list length " + n + " in motion");
            for (int i = 0; i < units.Count; i++) units[i].Motion = MotionIntent.Standing;
            for (int k = 0; k < n; k++)
            {
                int i = r.ReadUInt16();
                if (i >= units.Count) throw new InvalidDataException("Bad unit index " + i + " in motion");
                byte head = r.ReadByte();
                var m = new MotionIntent { Kind = (MotionKind)(head & HeadKindMask) };
                if (m.Kind == MotionKind.Engage)
                {
                    int t = r.ReadUInt16();
                    if (t >= units.Count) throw new InvalidDataException("Bad target index " + t + " in motion");
                    m.TargetIndex = t; m.TargetId = units[t].UnitId;
                }
                else if (m.Kind == MotionKind.Move)
                {
                    UnitSnapshot u = units[i];
                    if ((head & HeadAbsolute) != 0) { m.X = r.ReadSingle(); m.Y = r.ReadSingle(); m.Z = r.ReadSingle(); }
                    else { m.X = u.X + r.ReadInt16() * Step; m.Y = u.Y + r.ReadInt16() * Step; m.Z = u.Z + r.ReadInt16() * Step; }
                    m.Walk = (head >> HeadWalkShift) & 3;
                    m.Approach = r.ReadByte() * 0.1f;
                    if ((head & HeadSpeed) != 0) m.Speed = r.ReadByte() * 0.1f;
                }
                else throw new InvalidDataException("Bad motion kind " + (head & HeadKindMask));
                units[i].Motion = m;
            }
        }

        // ---------------------------------------------------------------- the joined copy's rules

        static float Flat(float ax, float az, float bx, float bz) { float dx = ax - bx, dz = az - bz; return (float)Math.Sqrt(dx * dx + dz * dz); }

        /// <summary>
        /// Whether a running order for <paramref name="applied"/> still fits <paramref name="want"/>: same kind, walk type
        /// and speed (within SpeedSlack), destination moved by no more than max(ReplaceMetres, ReplaceShare of the way
        /// left from <paramref name="localX"/>, <paramref name="localZ"/>).
        /// </summary>
        public static bool Same(MotionIntent want, MotionIntent applied, float localX, float localZ)
        {
            if (want == null || applied == null || want.Kind != applied.Kind) return false;
            if (want.Kind == MotionKind.Engage) return want.TargetId == applied.TargetId;
            if (want.Kind != MotionKind.Move) return true;
#if COOP_MUT
            if (Mut.On("motion_walk_ignored")) applied = new MotionIntent { Kind = applied.Kind, X = applied.X, Y = applied.Y, Z = applied.Z, Walk = want.Walk, Speed = applied.Speed, Approach = applied.Approach };
#endif
            if (want.Walk != applied.Walk || Math.Abs(want.Speed - applied.Speed) > SpeedSlack) return false;
            float moved = Flat(want.X, want.Z, applied.X, applied.Z);
            float left = Flat(applied.X, applied.Z, localX, localZ);
            return moved <= Math.Max(ReplaceMetres, ReplaceShare * left);
        }

        /// <summary>
        /// The joined copy's step for one unit after a snapshot. <paramref name="want"/>: the host's intent (null: none
        /// sent). <paramref name="applied"/>: the intent of this copy's last own order for the unit (null: none).
        /// <paramref name="running"/>: that order is still running; <paramref name="finished"/>: the game ended it (arrived).
        /// <paramref name="allowed"/>: this copy may give the unit a move now (alive, can move, not turn-based, not
        /// paused, guard not tripped). <paramref name="relayed"/>: another command (an order the host relayed) is walking
        /// or engaging the unit here right now: this copy then leaves it alone (never fights a relayed order).
        /// Only Start, Replace, Stop, Face or Nothing: never an attack or anything else.
        /// </summary>
        public static MotionStep Decide(MotionIntent want, MotionIntent applied, bool running, bool finished, bool allowed, float localX, float localZ, bool relayed = false)
        {
#if COOP_MUT
            if (Mut.On("motion_relayed_started")) relayed = false;
#endif
            if (relayed && !running) return MotionStep.Nothing;
            if (want == null || want.Kind == MotionKind.Stand) return running ? MotionStep.Stop : MotionStep.Nothing;
            if (want.Kind == MotionKind.Engage)
            {
                if (running) return MotionStep.Stop;
                return allowed && !Same(want, applied, localX, localZ) ? MotionStep.Face : MotionStep.Nothing;
            }
#if COOP_MUT
            if (Mut.On("motion_refused_moves")) allowed = true;
#endif
            if (!allowed) return running ? MotionStep.Stop : MotionStep.Nothing;
            if (running) return Same(want, applied, localX, localZ) ? MotionStep.Nothing : MotionStep.Replace;
            if (finished && Same(want, applied, localX, localZ)) return MotionStep.Nothing;   // arrived; drift is the glide's
#if COOP_MUT
            if (!Mut.On("motion_start_when_arrived"))
#endif
            if (Flat(want.X, want.Z, localX, localZ) <= want.Approach + ArriveSlack) return MotionStep.Nothing;
            return MotionStep.Start;
        }

        /// <summary>
        /// The glide's rule (FeedbackSmooth), with "motion": a correction is due beyond the tolerance, or - only while
        /// this copy is not walking the unit itself - beyond <paramref name="followMin"/> while the host reports it moving.
        /// </summary>
        public static bool CorrectionDue(float distance, float tolerance, bool hostMoving, float followMin, bool following)
        {
#if COOP_MUT
            if (Mut.On("motion_correct_while_following")) return distance > tolerance || (hostMoving && distance > followMin);
#endif
            return distance > tolerance || (hostMoving && !following && distance > followMin);
        }

        // ---------------------------------------------------------------- counters

        /// <summary>The joined copy's counters (bot action "motion").</summary>
        public sealed class Counters
        {
            public int Started, Replaced, Arrived, Stopped, Lost, Faced, Relayed, DriftGlides, Teleports, Refused, Failed;
            /// <summary>Host: snapshots with the block, and listed moving and engaged units in them.</summary>
            public int Sent, SentMoving, SentEngaged;

            public Counters Copy() { return (Counters)MemberwiseClone(); }

            public Counters Since(Counters before)
            {
                if (before == null) return Copy();
                return new Counters
                {
                    Started = Started - before.Started, Replaced = Replaced - before.Replaced, Arrived = Arrived - before.Arrived,
                    Stopped = Stopped - before.Stopped, Lost = Lost - before.Lost, Faced = Faced - before.Faced, Relayed = Relayed - before.Relayed,
                    DriftGlides = DriftGlides - before.DriftGlides, Teleports = Teleports - before.Teleports,
                    Refused = Refused - before.Refused, Failed = Failed - before.Failed,
                    Sent = Sent - before.Sent, SentMoving = SentMoving - before.SentMoving, SentEngaged = SentEngaged - before.SentEngaged,
                };
            }

            public override string ToString()
            {
                return "moves started " + Started + ", replaced " + Replaced + ", arrived " + Arrived + ", stopped " + Stopped + ", lost " + Lost
                    + ", faced " + Faced + ", left to a relayed order " + Relayed + "; drift glides " + DriftGlides + ", teleports " + Teleports + "; guard refusals " + Refused + ", failures " + Failed
                    + "; host: snapshots with intent " + Sent + " (moving " + SentMoving + ", engaged " + SentEngaged + ")";
            }
        }
    }
}

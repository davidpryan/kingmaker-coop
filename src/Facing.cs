using System;
using System.Collections.Generic;
using System.IO;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "facing" (#324 item 5): which way a standing unit faces, from the host. Game-free; the game part is
    /// src/Game/GameBridge.Facing.cs.
    ///
    /// The snapshot carried position and velocity, never the unit's orientation, so a unit standing still could face one
    /// way on the host and another on a joined copy (an enemy that turned to a caster on the host, a party member that
    /// turned at the end of a walk only there). Flanking and other rules are decided on the host, so this is looks only.
    ///
    /// The host lists each standing living unit's orientation (one byte, 256 steps, about 1.4 degrees) in an optional
    /// tagged block at the very end of a keyframe (after the keyframe number) and as one field of a delta (FFacing).
    /// A joined copy turns a unit to the host's facing when the two differ by more than TurnDegrees in two snapshots
    /// in a row, the unit stands here too, nobody on this copy controls it and motion is not engaging it; at most once
    /// per unit every MinSeconds. It sets the game's DesiredOrientation, so the unit turns the way the game turns it.
    /// </summary>
    public static class Facing
    {
        /// <summary>Tag of the optional trailing block, after the keyframe number (Snapdelta.SeqBlockTag 0x53).</summary>
        public const byte BlockTag = 0x46;
        /// <summary>A difference below this (degrees) is left alone: turning in place for less looks like a twitch.</summary>
        public const float TurnDegrees = 20f;
        /// <summary>At most one turn per unit in this many seconds.</summary>
        public const double MinSeconds = 1.0;
        /// <summary>The difference must have lasted this many snapshots in a row (a turn in progress settles first).</summary>
        public const int Snapshots = 2;
        /// <summary>Units remembered at most; past it the list starts again (old areas' units are never seen again).</summary>
        public const int MaxWatched = 2000;

        // ---------------------------------------------------------------- angles

        /// <summary>Degrees (any value) to one byte: 0..255 for 0..360.</summary>
        public static byte Quant(float degrees)
        {
            if (float.IsNaN(degrees) || float.IsInfinity(degrees)) return 0;
            double d = degrees % 360.0;
            if (d < 0) d += 360.0;
            return (byte)((int)Math.Round(d * 256.0 / 360.0) & 0xFF);
        }

        /// <summary>One byte back to degrees, 0 to under 360.</summary>
        public static float Degrees(byte b) { return b * 360f / 256f; }

        /// <summary>The smaller angle between two headings in degrees, 0..180.</summary>
        public static float Apart(float a, float b)
        {
            if (float.IsNaN(a) || float.IsNaN(b)) return 0f;
            double d = Math.Abs((a - b) % 360.0);
            if (d > 180.0) d = 360.0 - d;
            return (float)d;
        }

        // ---------------------------------------------------------------- wire

        /// <summary>True when any unit carries the host's facing.</summary>
        public static bool Any(List<UnitSnapshot> units)
        {
            if (units == null) return false;
            for (int i = 0; i < units.Count; i++) if (units[i].HasFacing) return true;
            return false;
        }

        /// <summary>Writes the block when any unit carries a facing: tag, count, then (unit index, byte) per unit.</summary>
        public static void WriteBlock(BinaryWriter w, List<UnitSnapshot> units)
        {
            if (!Any(units)) return;
            int n = 0;
            foreach (UnitSnapshot u in units) if (u.HasFacing) n++;
            w.Write(BlockTag);
            w.Write(n);
            for (int i = 0; i < units.Count; i++)
                if (units[i].HasFacing) { w.Write(i); w.Write(units[i].Facing); }
        }

        /// <summary>Reads the block if it is next; otherwise rewinds and leaves every unit without a facing.</summary>
        public static void ReadBlock(BinaryReader r, List<UnitSnapshot> units)
        {
            Stream s = r.BaseStream;
            if (units == null || s.Length - s.Position < 5) return;
            long start = s.Position;
            if (r.ReadByte() != BlockTag) { s.Position = start; return; }
            int n = r.ReadInt32();
            if (n < 0 || n > units.Count) throw new InvalidDataException("Bad facing count " + n + " for " + units.Count + " units");
            for (int k = 0; k < n; k++)
            {
                int i = r.ReadInt32();
                byte f = r.ReadByte();
                if (i < 0 || i >= units.Count) throw new InvalidDataException("Bad unit index " + i + " in facings");
                units[i].HasFacing = true; units[i].Facing = f;
            }
        }

        // ---------------------------------------------------------------- the host's side

        /// <summary>
        /// Host: whether a unit's facing goes into the snapshot. Only standing living units: a moving unit faces where it
        /// walks on both copies, and a dead one does not matter.
        /// </summary>
        public static bool Send(bool switchOn, bool dead, bool moving) { return switchOn && !dead && !moving; }

        // ---------------------------------------------------------------- the joined copy's side

        /// <summary>
        /// Joined copy: what to do about one unit's facing after a snapshot. Keeps, per unit, how many snapshots in a
        /// row it has differed and when it was last turned.
        /// </summary>
        public sealed class Follower
        {
            sealed class Seen { public int Apart; public double TurnedAt = double.NegativeInfinity; }
            readonly Dictionary<string, Seen> _seen = new Dictionary<string, Seen>();
            public readonly Counters Count = new Counters();

            /// <summary>
            /// True when the unit should be turned to the host's facing now. <paramref name="hostFacing"/> null: the host
            /// sent none (moving there, switch off there, older host). <paramref name="free"/>: the unit stands here, is
            /// alive, nobody on this copy controls it, no order or motion is turning it, and the game is not paused.
            /// </summary>
            public bool Due(string unitId, byte? hostFacing, float hereDegrees, bool free, double now)
            {
                if (string.IsNullOrEmpty(unitId)) return false;
                Seen s;
                _seen.TryGetValue(unitId, out s);
                if (hostFacing == null || !free) { if (s != null) s.Apart = 0; return false; }
                Count.Compared++;
                float apart = Apart(Degrees(hostFacing.Value), hereDegrees);
#if COOP_MUT
                if (Mut.On("facing_no_threshold")) apart = apart > 0.5f ? 180f : 0f;
#endif
                if (apart <= TurnDegrees) { if (s != null) s.Apart = 0; return false; }
                if (s == null) { if (_seen.Count >= MaxWatched) _seen.Clear(); s = new Seen(); _seen[unitId] = s; }
                s.Apart++;
                Count.Differed++;
#if COOP_MUT
                if (!Mut.On("facing_first_snapshot"))
#endif
                if (s.Apart < Snapshots) return false;
                if (now - s.TurnedAt < MinSeconds) { Count.Held++; return false; }
                s.TurnedAt = now; s.Apart = 0;
                Count.Turned++;
                return true;
            }

            /// <summary>Forgets every unit (an area change, a new session).</summary>
            public void Clear() { _seen.Clear(); }

            /// <summary>Units being watched (tests).</summary>
            public int Watched { get { return _seen.Count; } }
        }

        /// <summary>Counters for the bot and the log.</summary>
        public sealed class Counters
        {
            /// <summary>Host: snapshots with the block, and facings listed in them.</summary>
            public int Sent, SentUnits;
            /// <summary>Joined copy: facings compared, found apart, turns made, turns held back by MinSeconds, failures.</summary>
            public int Compared, Differed, Turned, Held, Failed;

            public override string ToString()
            {
                return "facing: sent " + Sent + " (" + SentUnits + " units), compared " + Compared + ", apart " + Differed
                    + ", turned " + Turned + ", held " + Held + (Failed > 0 ? ", failed " + Failed : "");
            }
        }
    }
}

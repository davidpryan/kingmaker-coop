using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    /// <summary>One snapshot as a numbered whole: what the host made (keyframe) or what a delta rebuilds.</summary>
    public sealed class SnapFrame
    {
        public int Seq;
        public string Area = "";
        public double HostTime, GameHours;
        public List<UnitSnapshot> Units = new List<UnitSnapshot>();
        // Make's slot map of this frame as a base, kept for the next player and snapshot that use it (the same list, the
        // same count: units of a kept frame are not changed in place). Null Slots with SlotsOf set: a duplicate id.
        internal Dictionary<string, int> Slots;
        internal List<UnitSnapshot> SlotsOf;
        internal int SlotsCount = -1;
    }

    /// <summary>One unit in a delta: a slot in the base frame (or NewSlot with an id), which fields follow, and their values.</summary>
    public sealed class DeltaUnit
    {
        public int Slot;
        public ushort Mask;
        /// <summary>The values of the fields in Mask (the rest of this object is unused); UnitId is set for a new unit.</summary>
        public UnitSnapshot Values;   // Make: the current frame's unit; ReadBody: a new one
    }

    /// <summary>The body of a SnapDelta message: base frame slots removed, units changed or new.</summary>
    public sealed class DeltaBody
    {
        public List<int> Removed = new List<int>();
        public List<DeltaUnit> Units = new List<DeltaUnit>();
    }

    /// <summary>
    /// Issue #26: snapshots as a baseline plus the changes since it (switch "snapdelta", opt-in). Game-free.
    ///
    /// The host numbers each snapshot (Seq). A keyframe is today's Snapshot message with a trailing Seq block. A delta
    /// (MsgType.SnapDelta) names the frame it is based on (BaseSeq): one the joined copy acknowledged. It lists the base
    /// frame's units that are gone (by slot), and the units whose fields changed (slot, field mask, the changed fields)
    /// or that are new (full entry with id). The joined copy rebuilds the full list from its copy of the base frame and
    /// hands the full list to GameBridge.ApplySnapshot as before, so the game layer never sees a delta.
    ///
    /// The host keeps, per player, the frames exactly as that player will rebuild them (it decodes and merges its own
    /// delta with the same code), so thresholds never add up: a position is at most PosMetres off, a buff's time at most
    /// BuffSeconds, and a unit that stands still is always exact.
    /// </summary>
    public static class Snapdelta
    {
        /// <summary>Tag of the optional Snapshot block that carries the keyframe's number (after velocities and motion).</summary>
        public const byte SeqBlockTag = 0x53;
        /// <summary>A moving unit's position is resent when it is more than this far (m) from what the joined copy has.</summary>
        public const float PosMetres = 0.02f;
        /// <summary>A timed buff counts as the same while its end on the host's game clock moved by at most this (s).</summary>
        public const float BuffSeconds = 0.5f;
        /// <summary>A keyframe at least this often (s), whatever happens.</summary>
        public const double KeyEverySeconds = 10;
        /// <summary>No acknowledgement for this long (s) while sending: the next one is a keyframe.</summary>
        public const double AckWindowSeconds = 2;
        /// <summary>Frames each side keeps per player.</summary>
        public const int KeepFrames = 64;
        /// <summary>A delta that changes at least this share of the units goes as a keyframe.</summary>
        public const double KeyShare = 0.9;

        public const int NewSlot = 0xFFFF;
        public const ushort FPos = 1, FDamage = 2, FLife = 4, FBlueprint = 8, FSide = 16, FAttack = 32, FBuffs = 64, FVelocity = 128;
        /// <summary>The move intent of thread "motion" (#452): kind, destination, walk type, approach and speed as the
        /// motion block quantizes them, or the engaged unit (by its index in the new frame).</summary>
        public const ushort FMotion = 256;
        /// <summary>Thread "facing" (#324 item 5): whether the host sent a standing unit's facing, and the byte.</summary>
        public const ushort FFacing = 512;
        const byte NoMotion = 0xFF;

        // ---------------------------------------------------------------- comparing

        /// <summary>A timed buff's seconds left, carried from a frame at game hours fromH to one at toH (never below 0).</summary>
        public static float Carry(float left, double fromH, double toH)
        {
            if (left < 0 || fromH == toH) return left;
            return (float)Math.Max(0.0, left + (fromH - toH) * 3600.0);
        }

        static bool SameList(List<string> a, List<string> b)
        {
            int na = a == null ? 0 : a.Count, nb = b == null ? 0 : b.Count;
            if (na != nb) return false;
            for (int i = 0; i < na; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>The game hours a unit's buff times were measured at: its own (BuffHours) or its frame's.</summary>
        static double H(UnitSnapshot u, double frameHours) { return double.IsNaN(u.BuffHours) ? frameHours : u.BuffHours; }

        /// <summary>A buff's seconds left in a frame at game hours frameHours, wherever its time was measured (BuffHours).
        /// What reads a joined copy's applied frame uses this instead of SecondsLeft (stage 3: those frames are no longer
        /// copied to carry every unit's buff times). NaN frameHours: SecondsLeft as it is.</summary>
        public static float LeftAt(UnitSnapshot u, BuffSnapshot b, double frameHours)
        {
            if (u == null || b == null) return b == null ? -1f : b.SecondsLeft;
            if (double.IsNaN(frameHours) || double.IsNaN(u.BuffHours)) return b.SecondsLeft;
            return Carry(b.SecondsLeft, u.BuffHours, frameHours);
        }

        static bool HasTimedBuffs(UnitSnapshot u)
        {
            if (!u.HasBuffs || u.Buffs == null) return false;
            foreach (BuffSnapshot x in u.Buffs) if (x.SecondsLeft >= 0) return true;
            return false;
        }

        static bool SameBuffs(UnitSnapshot b, double bh, UnitSnapshot c, double ch)
        {
            bh = H(b, bh); ch = H(c, ch);
            if (b.HasBuffs != c.HasBuffs) return false;
            int nb = b.Buffs == null ? 0 : b.Buffs.Count, nc = c.Buffs == null ? 0 : c.Buffs.Count;
            if (nb != nc) return false;
            for (int i = 0; i < nb; i++)
            {
                BuffSnapshot x = b.Buffs[i], y = c.Buffs[i];
                if (x.Guid != y.Guid || (x.SecondsLeft < 0) != (y.SecondsLeft < 0)) return false;
                if (y.SecondsLeft < 0) { if (x.SecondsLeft != y.SecondsLeft) return false; continue; }
                if (Math.Abs(Carry(x.SecondsLeft, bh, ch) - y.SecondsLeft) > BuffSeconds) return false;
            }
            return true;
        }

        static byte Q(float v) { return (byte)Math.Max(0, Math.Min(255, (int)Math.Round(v / 0.1f))); }

        /// <summary>Thread "motion": the same intent as far as the joined copy can tell (destination within Motion.Step).</summary>
        public static bool SameMotion(MotionIntent a, MotionIntent b)
        {
            if (a == null || b == null) return a == null && b == null;
            if (a.Kind != b.Kind) return false;
            if (a.Kind == MotionKind.Engage) return (a.TargetId ?? "") == (b.TargetId ?? "");
            if (a.Kind != MotionKind.Move) return true;
            float dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
            return (a.Walk & 3) == (b.Walk & 3) && Q(a.Approach) == Q(b.Approach) && Q(a.Speed) == Q(b.Speed) && dx * dx + dy * dy + dz * dz <= Motion.Step * Motion.Step;
        }

        /// <summary>The fields of c (at game hours ch) that differ from b (what the joined copy has, at bh).</summary>
        public static ushort Diff(UnitSnapshot b, double bh, UnitSnapshot c, double ch)
        {
            ushort m = 0;
            if (b.X != c.X || b.Y != c.Y || b.Z != c.Z)
            {
                float dx = b.X - c.X, dy = b.Y - c.Y, dz = b.Z - c.Z;
                if (!c.HasVelocity || dx * dx + dy * dy + dz * dz > PosMetres * PosMetres || float.IsNaN(dx + dy + dz)) m |= FPos;
            }
            if (b.Damage != c.Damage) m |= FDamage;
            if (b.Dead != c.Dead || b.FinallyDead != c.FinallyDead) m |= FLife;
            if ((b.BlueprintGuid ?? "") != (c.BlueprintGuid ?? "")) m |= FBlueprint;
            if (b.InCombat != c.InCombat || (b.FactionGuid ?? "") != (c.FactionGuid ?? "")) m |= FSide;
            if (b.HasAttackFactions != c.HasAttackFactions || !SameList(b.AttackFactions, c.AttackFactions)) m |= FAttack;
            if (!SameBuffs(b, bh, c, ch)) m |= FBuffs;
            if (b.HasVelocity != c.HasVelocity || (c.HasVelocity && (b.VX != c.VX || b.VZ != c.VZ))) m |= FVelocity;
            if (!SameMotion(b.Motion, c.Motion)) m |= FMotion;
            if (b.HasFacing != c.HasFacing || (c.HasFacing && b.Facing != c.Facing)) m |= FFacing;
            return m;
        }

        // ---------------------------------------------------------------- the wire (called from Protocol)

        static void WriteFields(BinaryWriter w, ushort mask, UnitSnapshot u)
        {
            if ((mask & FPos) != 0) { w.Write(u.X); w.Write(u.Y); w.Write(u.Z); }
            if ((mask & FDamage) != 0) w.Write(u.Damage);
            if ((mask & FLife) != 0) w.Write((byte)(u.FinallyDead ? 2 : u.Dead ? 1 : 0));
            if ((mask & FBlueprint) != 0) w.Write(u.BlueprintGuid ?? "");
            if ((mask & FSide) != 0) { w.Write(u.InCombat); w.Write(u.FactionGuid ?? ""); }
            if ((mask & FAttack) != 0)
            {
                w.Write(u.HasAttackFactions);
                if (u.HasAttackFactions) { w.Write((ushort)u.AttackFactions.Count); foreach (string f in u.AttackFactions) w.Write(f ?? ""); }
            }
            if ((mask & FBuffs) != 0)
            {
                w.Write(u.HasBuffs);
                if (u.HasBuffs) { w.Write((ushort)u.Buffs.Count); foreach (BuffSnapshot b in u.Buffs) { w.Write(b.Guid ?? ""); w.Write(b.SecondsLeft); } }
            }
            if ((mask & FVelocity) != 0) { w.Write(u.HasVelocity); if (u.HasVelocity) { w.Write(u.VX); w.Write(u.VZ); } }
            if ((mask & FFacing) != 0) { w.Write(u.HasFacing); if (u.HasFacing) w.Write(u.Facing); }   // before motion, which may end the fields early
            if ((mask & FMotion) != 0)
            {
                MotionIntent m = u.Motion;
                if (m == null || (m.Kind == MotionKind.Engage && (m.TargetIndex < 0 || m.TargetIndex >= NewSlot))) { w.Write(m == null ? NoMotion : (byte)MotionKind.Stand); return; }
                w.Write((byte)m.Kind);
                if (m.Kind == MotionKind.Engage) w.Write((ushort)m.TargetIndex);
                else if (m.Kind == MotionKind.Move) { w.Write(m.X); w.Write(m.Y); w.Write(m.Z); w.Write((byte)(m.Walk & 3)); w.Write(Q(m.Approach)); w.Write(Q(m.Speed)); }
            }
        }

        static void ReadFields(BinaryReader r, ushort mask, UnitSnapshot u, Func<string> readText)
        {
            if ((mask & ~AllFields) != 0) throw new InvalidDataException("Unknown snapshot delta fields " + mask);
            if ((mask & FPos) != 0) { u.X = r.ReadSingle(); u.Y = r.ReadSingle(); u.Z = r.ReadSingle(); }
            if ((mask & FDamage) != 0) u.Damage = r.ReadInt32();
            if ((mask & FLife) != 0) { byte life = r.ReadByte(); u.Dead = life != 0; u.FinallyDead = life == 2; }
            if ((mask & FBlueprint) != 0) u.BlueprintGuid = readText();
            if ((mask & FSide) != 0) { u.InCombat = r.ReadBoolean(); u.FactionGuid = readText(); }
            if ((mask & FAttack) != 0)
            {
                u.HasAttackFactions = r.ReadBoolean();
                if (u.HasAttackFactions) { int n = r.ReadUInt16(); for (int i = 0; i < n; i++) u.AttackFactions.Add(readText()); }
            }
            if ((mask & FBuffs) != 0)
            {
                u.HasBuffs = r.ReadBoolean();
                if (u.HasBuffs) { int n = r.ReadUInt16(); for (int i = 0; i < n; i++) u.Buffs.Add(new BuffSnapshot { Guid = readText(), SecondsLeft = r.ReadSingle() }); }
            }
            if ((mask & FVelocity) != 0) { u.HasVelocity = r.ReadBoolean(); if (u.HasVelocity) { u.VX = r.ReadSingle(); u.VZ = r.ReadSingle(); } }
            if ((mask & FFacing) != 0) { u.HasFacing = r.ReadBoolean(); u.Facing = u.HasFacing ? r.ReadByte() : (byte)0; }
            if ((mask & FMotion) != 0)
            {
                byte k = r.ReadByte();
                if (k == NoMotion) u.Motion = null;
                else if (k == (byte)MotionKind.Stand) u.Motion = MotionIntent.Standing;
                else if (k == (byte)MotionKind.Engage) u.Motion = new MotionIntent { Kind = MotionKind.Engage, TargetIndex = r.ReadUInt16() };   // TargetId: set by Merge
                else if (k == (byte)MotionKind.Move) u.Motion = new MotionIntent { Kind = MotionKind.Move, X = r.ReadSingle(), Y = r.ReadSingle(), Z = r.ReadSingle(), Walk = r.ReadByte(), Approach = r.ReadByte() * 0.1f, Speed = r.ReadByte() * 0.1f };
                else throw new InvalidDataException("Bad motion kind " + k + " in snapshot delta");
            }
        }

        const ushort AllFields = FPos | FDamage | FLife | FBlueprint | FSide | FAttack | FBuffs | FVelocity | FMotion | FFacing;

        public static void WriteBody(BinaryWriter w, DeltaBody d)
        {
            w.Write((ushort)d.Removed.Count);
            foreach (int s in d.Removed) w.Write((ushort)s);
            w.Write((ushort)d.Units.Count);
            foreach (DeltaUnit du in d.Units)
            {
                w.Write((ushort)du.Slot);
                if (du.Slot == NewSlot) w.Write(du.Values.UnitId ?? "");
                ushort mask = du.Slot == NewSlot ? AllFields : du.Mask;
                if (du.Slot != NewSlot) w.Write(mask);
                WriteFields(w, mask, du.Values);
            }
        }

        public static DeltaBody ReadBody(BinaryReader r, Func<string> readText)
        {
            var d = new DeltaBody();
            int removed = r.ReadUInt16();
            for (int i = 0; i < removed; i++) d.Removed.Add(r.ReadUInt16());
            int n = r.ReadUInt16();
            for (int i = 0; i < n; i++)
            {
                var du = new DeltaUnit { Slot = r.ReadUInt16(), Values = new UnitSnapshot() };
                if (du.Slot == NewSlot) { du.Values.UnitId = readText(); du.Mask = AllFields; }
                else du.Mask = r.ReadUInt16();
                ReadFields(r, du.Mask, du.Values, readText);
                d.Units.Add(du);
            }
            return d;
        }

        // ---------------------------------------------------------------- making and merging

        /// <summary>
        /// Host: the delta that turns base (as the joined copy has it) into cur, or null when the order of cur is not the
        /// base's order without the removed units plus the new ones at the end (then a keyframe goes instead).
        /// </summary>
        public static DeltaBody Make(SnapFrame b, SnapFrame cur)
        {
            if (!ReferenceEquals(b.SlotsOf, b.Units) || b.SlotsCount != b.Units.Count)
            {
                var map = new Dictionary<string, int>(b.Units.Count, StringComparer.Ordinal);
                bool dup = false;
                for (int i = 0; i < b.Units.Count && !dup; i++) { string id = b.Units[i].UnitId ?? ""; if (map.ContainsKey(id)) dup = true; else map[id] = i; }
                b.Slots = dup ? null : map; b.SlotsOf = b.Units; b.SlotsCount = b.Units.Count;
            }
            Dictionary<string, int> slot = b.Slots;
            if (slot == null) return null;   // an id twice in the base
            if (b.Units.Count >= NewSlot) return null;
            var d = new DeltaBody();
            var present = new bool[b.Units.Count];
            var seen = new HashSet<string>(StringComparer.Ordinal);
            int last = -1;
            bool newStarted = false;
            foreach (UnitSnapshot c in cur.Units)
            {
                string id = c.UnitId ?? "";
                if (!seen.Add(id)) return null;
                int s;
                if (slot.TryGetValue(id, out s))
                {
#if COOP_MUT
                    if (!Mut.On("snapdelta_order_kept"))
#endif
                    if (newStarted || s < last) return null;   // another order: keyframe
                    last = s; present[s] = true;
                    ushort mask = Diff(b.Units[s], b.GameHours, c, cur.GameHours);
                    if (mask != 0) d.Units.Add(new DeltaUnit { Slot = s, Mask = mask, Values = c });
                }
                else { newStarted = true; d.Units.Add(new DeltaUnit { Slot = NewSlot, Mask = AllFields, Values = c }); }
            }
            for (int i = 0; i < present.Length; i++) if (!present[i]) d.Removed.Add(i);
            return d;
        }

        static UnitSnapshot CarryUnit(UnitSnapshot b, double bh, double ch)
        {
            bh = H(b, bh);
            if (bh == ch || !HasTimedBuffs(b)) return b;
            UnitSnapshot u = Clone(b, false);
            u.BuffHours = double.NaN;
            u.Buffs = new List<BuffSnapshot>(b.Buffs.Count);
            foreach (BuffSnapshot x in b.Buffs) u.Buffs.Add(new BuffSnapshot { Guid = x.Guid, SecondsLeft = Carry(x.SecondsLeft, bh, ch) });
            return u;
        }

        static UnitSnapshot Clone(UnitSnapshot b, bool lists)
        {
            return new UnitSnapshot(true)
            {
                UnitId = b.UnitId, X = b.X, Y = b.Y, Z = b.Z, Damage = b.Damage, Dead = b.Dead, FinallyDead = b.FinallyDead,
                BlueprintGuid = b.BlueprintGuid, InCombat = b.InCombat, FactionGuid = b.FactionGuid,
                HasAttackFactions = b.HasAttackFactions, AttackFactions = lists ? new List<string>(b.AttackFactions) : b.AttackFactions,
                HasBuffs = b.HasBuffs, Buffs = b.Buffs, HasVelocity = b.HasVelocity, VX = b.VX, VZ = b.VZ, Motion = b.Motion,
                HasFacing = b.HasFacing, Facing = b.Facing, BuffHours = b.BuffHours,
            };
        }

        /// <summary>
        /// Both sides: the full list a delta makes of base. Throws on a slot the base does not have. carry false (the
        /// host's record of what a player holds, never applied to the game): an unchanged unit stays the same object and
        /// keeps the hours its buff times were measured at (BuffHours) instead of being copied with its times carried;
        /// Diff and a later carry read them from there, so the result compares the same.
        /// </summary>
        public static List<UnitSnapshot> Merge(SnapFrame b, DeltaBody d, double gameHours, bool carry = true)
        {
            int n = b.Units.Count;
            var removed = new bool[n];
            foreach (int s in d.Removed) { if (s >= n) throw new InvalidDataException("Bad removed slot " + s + " in snapshot delta"); removed[s] = true; }
            var changed = new DeltaUnit[n];
            foreach (DeltaUnit du in d.Units)
                if (du.Slot != NewSlot) { if (du.Slot >= n) throw new InvalidDataException("Bad slot " + du.Slot + " in snapshot delta"); changed[du.Slot] = du; }
            var result = new List<UnitSnapshot>(n + 8);
            for (int i = 0; i < n; i++)
            {
                if (removed[i]) continue;
                DeltaUnit du = changed[i];
                if (du == null) { result.Add(carry ? CarryUnit(b.Units[i], b.GameHours, gameHours) : Stamp(b.Units[i], b.GameHours)); continue; }
                UnitSnapshot u = carry ? CarryUnit(b.Units[i], b.GameHours, gameHours) : Stamp(b.Units[i], b.GameHours);
                u = ReferenceEquals(u, b.Units[i]) ? Clone(u, false) : u;
                UnitSnapshot v = du.Values;
                ushort m = du.Mask;
                if ((m & FPos) != 0) { u.X = v.X; u.Y = v.Y; u.Z = v.Z; }
                if ((m & FDamage) != 0) u.Damage = v.Damage;
                if ((m & FLife) != 0) { u.Dead = v.Dead; u.FinallyDead = v.FinallyDead; }
                if ((m & FBlueprint) != 0) u.BlueprintGuid = v.BlueprintGuid;
                if ((m & FSide) != 0) { u.InCombat = v.InCombat; u.FactionGuid = v.FactionGuid; }
                if ((m & FAttack) != 0) { u.HasAttackFactions = v.HasAttackFactions; u.AttackFactions = v.AttackFactions; }
                if ((m & FBuffs) != 0) { u.HasBuffs = v.HasBuffs; u.Buffs = v.Buffs; u.BuffHours = carry ? double.NaN : gameHours; }
                if ((m & FVelocity) != 0) { u.HasVelocity = v.HasVelocity; u.VX = v.VX; u.VZ = v.VZ; }
                if ((m & FMotion) != 0) u.Motion = v.Motion;
                if ((m & FFacing) != 0) { u.HasFacing = v.HasFacing; u.Facing = v.Facing; }
                result.Add(u);
            }
            foreach (DeltaUnit du in d.Units) if (du.Slot == NewSlot) { if (!carry && double.IsNaN(du.Values.BuffHours)) du.Values.BuffHours = gameHours; result.Add(du.Values); }
            // an engage sent in this delta names its target by its place in the new frame (an unchanged one keeps its id)
            foreach (DeltaUnit du in d.Units)
            {
                MotionIntent mi = du.Values.Motion;
                if ((du.Mask & FMotion) == 0 || mi == null || mi.Kind != MotionKind.Engage) continue;
                if (mi.TargetIndex >= result.Count) throw new InvalidDataException("Bad engage target " + mi.TargetIndex + " in snapshot delta");
                mi.TargetId = result[mi.TargetIndex].UnitId;
            }
            return result;
        }

        /// <summary>A unit as kept without carrying: the same object when its buff times already name their hours (or it
        /// has none timed), otherwise a copy that names them (once per unit: the copy is kept from then on).</summary>
        static UnitSnapshot Stamp(UnitSnapshot u, double frameHours)
        {
            if (!double.IsNaN(u.BuffHours) || !HasTimedBuffs(u)) return u;
            UnitSnapshot s = Clone(u, false);
            s.BuffHours = frameHours;
            return s;
        }

        /// <summary>The Snapshot message that carries a frame whole (a keyframe), or a frame rebuilt from a delta.</summary>
        public static Message AsSnapshot(SnapFrame f)
        {
            return new Message { Type = MsgType.Snapshot, Area = f.Area, Units = f.Units, HasClock = true, HostTime = f.HostTime, HostGameHours = f.GameHours, Seq = f.Seq };
        }
    }

    /// <summary>
    /// Host side of #26: one link per connection. A keyframe goes to a player who never acknowledged one (an older build,
    /// switch off there), after ForceKey (join, after its load, when it asks), when its base is unknown or in another area,
    /// without an acknowledgement for AckWindowSeconds, and every KeyEverySeconds.
    /// </summary>
    public sealed class SnapdeltaHost
    {
        sealed class Link
        {
            public bool Capable, ForceKey = true;
            public int Base = -1;
            public double LastAckAt, LastKeyAt = double.MinValue;
            public readonly SortedDictionary<int, SnapFrame> Sent = new SortedDictionary<int, SnapFrame>();
        }

        readonly Dictionary<int, Link> _links = new Dictionary<int, Link>();
        int _seq;
        int _keyDecodedSeq = -1;
        SnapFrame _keyDecoded;
        public int Keys, Deltas, Acks, KeysAsked, AckWindowKeys, MemoHits;
        /// <summary>Tests only: make every link's delta itself, to show that sharing changes no byte.</summary>
        public bool NoShare;

        // Audit item 1: the last delta made, by frame and base object, so links on the same base share one Make/Encode/
        // Decode/Merge per snapshot. Held only until the next frame's first delta; Clear lets go of it.
        SnapFrame _memoFrame, _memoBase, _memoKeep;
        DeltaBody _memoDelta;
        byte[] _memoData;
        public long KeyBytes, DeltaBytes;

        public int NextSeq() { return ++_seq; }

        // Audit P6: what each link was sent since the last WindowLine, and which fields the deltas carried.
        sealed class Window { public int Keys, Deltas; public long KeyBytes, DeltaBytes; }
        readonly SortedDictionary<int, Window> _window = new SortedDictionary<int, Window>();
        static readonly string[] FieldNames = { "pos", "damage", "life", "blueprint", "side", "attack", "buffs", "velocity", "motion", "facing" };
        readonly int[] _windowFields = new int[FieldNames.Length];
        int _windowDeltaUnits;

        Window W(int conn) { Window w; if (!_window.TryGetValue(conn, out w)) _window[conn] = w = new Window(); return w; }

        /// <summary>
        /// Audit P6: one line on what went to each link since the last call, then the counts start again: keyframes and
        /// deltas with their bytes, and how many changed units the deltas carried with which fields (a unit counts once
        /// per field it changed). "" when nothing was sent. linkName names a connection (the session's player).
        /// </summary>
        public string WindowLine(Func<int, string> linkName)
        {
            if (_window.Count == 0) return "";
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new StringBuilder("snapshots sent:");
            bool first = true;
            foreach (KeyValuePair<int, Window> kv in _window)
            {
                Window w = kv.Value;
                string name = linkName != null ? linkName(kv.Key) : null;
                sb.Append(first ? " " : "; ").Append(string.IsNullOrEmpty(name) ? "connection " + kv.Key.ToString(ci) : name).Append(' ')
                  .Append((w.KeyBytes + w.DeltaBytes) / 1024).Append(" KB (keys ").Append(w.Keys.ToString(ci)).Append(" = ").Append(w.KeyBytes / 1024).Append(" KB, deltas ")
                  .Append(w.Deltas.ToString(ci)).Append(" = ").Append(w.DeltaBytes / 1024).Append(" KB");
                if (w.Deltas > 0) sb.Append(", avg ").Append((w.DeltaBytes / w.Deltas).ToString(ci)).Append(" B");
                sb.Append(')');
                first = false;
            }
            if (_windowDeltaUnits > 0)
            {
                sb.Append("; delta units ").Append(_windowDeltaUnits.ToString(ci)).Append(", fields");
                for (int i = 0; i < FieldNames.Length; i++) if (_windowFields[i] > 0) sb.Append(' ').Append(FieldNames[i]).Append(' ').Append(_windowFields[i].ToString(ci));
            }
            _window.Clear();
            Array.Clear(_windowFields, 0, _windowFields.Length);
            _windowDeltaUnits = 0;
            return sb.ToString();
        }

        // Audit item 1 (a): links take their periodic keyframes together, so they hold the same base object afterwards and
        // share their deltas again. Each link still gets one at least every KeyEverySeconds (its own clock, as before); when
        // one link's falls due, every link whose last keyframe is at least half that old takes the same frame's keyframe
        // too. A link that drifted apart (a late ack, a forced key) costs at most one early keyframe to come back.
        int _periodicSeq = -1, _scanSeq = -1;

        Link L(int conn) { Link l; if (!_links.TryGetValue(conn, out l)) _links[conn] = l = new Link(); return l; }

        public void Drop(int conn) { _links.Remove(conn); }
        public void Clear() { _links.Clear(); _periodicSeq = _scanSeq = -1; _memoFrame = _memoBase = _memoKeep = null; _memoDelta = null; _memoData = null; }
        public void ForceKey(int conn) { L(conn).ForceKey = true; }
        public void AskedKey(int conn) { KeysAsked++; L(conn).ForceKey = true; }
        public bool Capable(int conn) { Link l; return _links.TryGetValue(conn, out l) && l.Capable; }

        /// <summary>The player has frame seq: it becomes the base of the next delta.</summary>
        public void Ack(int conn, int seq, double now)
        {
            Link l = L(conn);
            Acks++;
            l.Capable = true;
            l.LastAckAt = now;
            if (seq <= l.Base || !l.Sent.ContainsKey(seq)) return;
            l.Base = seq;
            var old = new List<int>();
            foreach (int s in l.Sent.Keys) { if (s >= seq) break; old.Add(s); }
            foreach (int s in old) l.Sent.Remove(s);
        }

        /// <summary>What to send this player for frame f: a delta, or the keyframe (made once by key for everyone).</summary>
        public byte[] For(int conn, SnapFrame f, Func<byte[]> key, double now, out bool isKey)
        {
            Link l = L(conn);
            if (f.Seq != _scanSeq)   // the frame's first link: is any link's own periodic keyframe due on it?
            {
                _scanSeq = f.Seq;
                foreach (Link o in _links.Values) if (o.Capable && now - o.LastKeyAt >= Snapdelta.KeyEverySeconds) { _periodicSeq = f.Seq; break; }
            }
            SnapFrame b = null;
            bool sendKey = !l.Capable || l.ForceKey || l.Base < 0 || !l.Sent.TryGetValue(l.Base, out b) || b.Area != f.Area
                || now - l.LastKeyAt >= Snapdelta.KeyEverySeconds
                || (f.Seq == _periodicSeq && now - l.LastKeyAt >= Snapdelta.KeyEverySeconds / 2);
#if COOP_MUT
            if (!Mut.On("snapdelta_ack_window_ignored"))
#endif
            if (!sendKey && now - l.LastAckAt > Snapdelta.AckWindowSeconds) { sendKey = true; AckWindowKeys++; l.LastAckAt = now; }
            byte[] data = null;
            SnapFrame keep = f;
            if (!sendKey)
            {
                DeltaBody d;
                if (!NoShare && ReferenceEquals(f, _memoFrame) && ReferenceEquals(b, _memoBase))
                {
                    // Audit item 1: another link holds the very same base object for this very frame, so Make, Encode,
                    // Decode and Merge would give the same bytes and the same record; take them from that link's turn.
                    // Neither the bytes nor the kept frame is changed after this (Merge copies before it changes a unit).
                    d = _memoDelta; data = _memoData; keep = _memoKeep;
                    MemoHits++;
                }
                else
                {
                    d = Snapdelta.Make(b, f);
                    if (d != null && d.Units.Count < Math.Max(1, f.Units.Count * Snapdelta.KeyShare))
                    {
                        data = Protocol.Encode(new Message { Type = MsgType.SnapDelta, Area = f.Area, HasClock = true, HostTime = f.HostTime, HostGameHours = f.GameHours, Seq = f.Seq, BaseSeq = b.Seq, Delta = d });
                        // what the player will have: the same decode and merge it runs, so the two never drift apart
                        Message back = Protocol.Decode(data);
                        keep = new SnapFrame { Seq = f.Seq, Area = f.Area, HostTime = f.HostTime, GameHours = back.HostGameHours, Units = Snapdelta.Merge(b, back.Delta, back.HostGameHours, false) };
                    }
                    _memoFrame = f; _memoBase = b; _memoDelta = d; _memoData = data; _memoKeep = keep;
                }
                if (data == null) { sendKey = true; keep = f; }
                else
                {
                    foreach (DeltaUnit du in d.Units)   // audit P6: which fields change (counted per link, as before)
                    {
                        _windowDeltaUnits++;
                        for (int i = 0; i < FieldNames.Length; i++) if ((du.Mask & (1 << i)) != 0) _windowFields[i]++;
                    }
                }
            }
            if (sendKey)
            {
                data = key();
                // what the player will have: the keyframe as it decodes (the motion block quantizes destinations)
                if (_keyDecodedSeq != f.Seq) { Message back = Protocol.Decode(data); _keyDecodedSeq = f.Seq; _keyDecoded = new SnapFrame { Seq = f.Seq, Area = back.Area ?? "", HostTime = back.HostTime, GameHours = back.HostGameHours, Units = back.Units }; foreach (UnitSnapshot u in back.Units) u.BuffHours = back.HostGameHours; }
                keep = _keyDecoded;
                l.ForceKey = false; l.LastKeyAt = now;
                Keys++; KeyBytes += data.Length;
                Window w = W(conn); w.Keys++; w.KeyBytes += data.Length;
            }
            else { Deltas++; DeltaBytes += data.Length; Window w = W(conn); w.Deltas++; w.DeltaBytes += data.Length; }
            isKey = sendKey;
            l.Sent[f.Seq] = keep;
            int cap = l.Capable ? Snapdelta.KeepFrames : 4;
            while (l.Sent.Count > cap) { int first = -1; foreach (int s in l.Sent.Keys) { first = s; break; } l.Sent.Remove(first); if (first == l.Base) l.Base = -1; }
            return data;
        }

        public string Stats()
        {
            return "keyframes " + Keys + " (" + KeyBytes / 1024 + " KB), deltas " + Deltas + " (" + DeltaBytes / 1024 + " KB"
                + (Deltas > 0 ? ", avg " + DeltaBytes / Deltas + " B" : "") + "), acks " + Acks + ", keys asked " + KeysAsked + ", keys after a missed ack " + AckWindowKeys + (MemoHits > 0 ? ", deltas shared by players on one base " + MemoHits : "");
        }
    }

    /// <summary>Joined side of #26: keeps the frames it rebuilt, merges deltas onto the one named, says what to acknowledge.</summary>
    public sealed class SnapdeltaClient
    {
        readonly SortedDictionary<int, SnapFrame> _frames = new SortedDictionary<int, SnapFrame>();
        int _newest = -1;
        public int Keys, Deltas, Stale, MissingBase;

        public void Clear() { _frames.Clear(); _newest = -1; }

        void Keep(SnapFrame f)
        {
            _frames[f.Seq] = f;
            if (f.Seq > _newest) _newest = f.Seq;
            while (_frames.Count > Snapdelta.KeepFrames) { int first = -1; foreach (int s in _frames.Keys) { first = s; break; } _frames.Remove(first); }
        }

        /// <summary>A keyframe (a Snapshot with a Seq): kept as a base. False when an older one than the newest kept.</summary>
        public bool OnKey(Message m)
        {
            if (m.Seq <= 0) return false;
            if (m.Seq <= _newest && _newest - m.Seq <= 2 * Snapdelta.KeepFrames) { Stale++; return false; }
            if (m.Seq < _newest) Clear();   // far behind the newest: the host started counting again
            Keys++;
            Keep(new SnapFrame { Seq = m.Seq, Area = m.Area ?? "", HostTime = m.HostTime, GameHours = m.HostGameHours, Units = m.Units });
            return true;
        }

        /// <summary>A delta: the rebuilt frame, or null (older than the newest: dropped; base unknown: ask for a keyframe).</summary>
        public SnapFrame OnDelta(Message m, out bool askKey)
        {
            askKey = false;
#if COOP_MUT
            if (!Mut.On("snapdelta_stale_delta_applied"))
#endif
            if (m.Seq <= _newest) { Stale++; return null; }
            SnapFrame b;
#if COOP_MUT
            if (Mut.On("snapdelta_base_other_area") && _frames.TryGetValue(m.BaseSeq, out b))
            { var mf = new SnapFrame { Seq = m.Seq, Area = m.Area ?? "", HostTime = m.HostTime, GameHours = m.HostGameHours, Units = Snapdelta.Merge(b, m.Delta, m.HostGameHours) }; Deltas++; Keep(mf); return mf; }
#endif
            if (!_frames.TryGetValue(m.BaseSeq, out b) || b.Area != (m.Area ?? "")) { MissingBase++; askKey = true; return null; }
            // stage 3: not carried; whoever reads buff times of the applied frame uses Snapdelta.LeftAt
            var f = new SnapFrame { Seq = m.Seq, Area = m.Area ?? "", HostTime = m.HostTime, GameHours = m.HostGameHours, Units = Snapdelta.Merge(b, m.Delta, m.HostGameHours, false) };
            Deltas++;
            Keep(f);
            return f;
        }

        public string Stats() { return "keyframes " + Keys + ", deltas " + Deltas + ", stale " + Stale + ", base missing " + MissingBase; }
    }
}

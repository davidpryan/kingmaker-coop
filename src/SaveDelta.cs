using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace KingmakerCoop
{
    /// <summary>One entry of a zip file as its central directory gives it (nothing is decompressed).</summary>
    public sealed class ZipEntryInfo
    {
        public string Name;
        public uint Crc;
        public long Compressed, Size, Offset;
        /// <summary>Compression method from the central directory (0 stored, 8 deflate).</summary>
        public int Method;
    }

    /// <summary>
    /// Issue #25 step 1, free of game types: how much of a save the host sends is the same as in the previous save
    /// sent to that player. A Kingmaker save (.zks) is a zip with one entry per visited area plus player, party,
    /// statistic, history and header entries. Only the central directory at the end of the file is read; two entries
    /// count as the same when name, CRC-32 and both sizes match. Measuring only: nothing on the wire changes. The
    /// numbers say whether step 2 (send only changed entries) pays. Area entry names are the game's own area names;
    /// player names never appear (#79).
    /// </summary>
    public static class SaveDelta
    {
        /// <summary>Parts that are not areas, in the order they are written.</summary>
        public static readonly string[] FixedParts = { "player", "party", "history", "statistic", "header" };
        public const string AreaPrefix = "area:";
        public const string Other = "other";
        /// <summary>Most areas named one by one in the log line (all of them in the bot's breakdown, up to DetailAreas).</summary>
        public const int LogAreas = 12, DetailAreas = 200;

        // ---------------------------------------------------------------- reading the central directory

        /// <summary>The entries of a zip held in memory; null for anything not understood (zip64, encrypted, damaged).</summary>
        public static List<ZipEntryInfo> ReadCentralDirectory(byte[] zip)
        {
            if (zip == null) return null;
            return Parse((at, n) =>
            {
                if (at < 0 || n < 0 || at + n > zip.Length) return null;
                var b = new byte[n]; Buffer.BlockCopy(zip, (int)at, b, 0, n); return b;
            }, zip.Length);
        }

        /// <summary>The entries of a zip file, reading only its end and its central directory; null when not understood or unreadable.</summary>
        public static List<ZipEntryInfo> ReadCentralDirectory(string path)
        {
            try
            {
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096))
                {
                    return Parse((at, n) =>
                    {
                        if (at < 0 || n < 0 || at + n > f.Length) return null;
                        var b = new byte[n]; f.Position = at;
                        int got = 0;
                        while (got < n) { int r = f.Read(b, got, n - got); if (r <= 0) return null; got += r; }
                        return b;
                    }, f.Length);
                }
            }
            catch (Exception) { return null; }
        }

        const uint EndSig = 0x06054b50u, CentralSig = 0x02014b50u;
        const int EndBytes = 22, MaxComment = 65535;
        /// <summary>A directory larger than this is not read (a save has a few hundred entries at most).</summary>
        const int MaxDirectoryBytes = 16 * 1024 * 1024;

        static uint U32(byte[] b, int i) { return (uint)(b[i] | b[i + 1] << 8 | b[i + 2] << 16 | b[i + 3] << 24); }
        static int U16(byte[] b, int i) { return b[i] | b[i + 1] << 8; }

        static List<ZipEntryInfo> Parse(Func<long, int, byte[]> read, long length)
        {
            if (length < EndBytes) return null;
            int tailLen = (int)Math.Min(length, EndBytes + MaxComment);
            byte[] tail = read(length - tailLen, tailLen);
            if (tail == null) return null;
            int end = -1;
            for (int i = tailLen - EndBytes; i >= 0; i--)
                if (U32(tail, i) == EndSig && i + EndBytes + U16(tail, i + 20) == tailLen) { end = i; break; }
            if (end < 0) return null;
            if (U16(tail, end + 4) != 0 || U16(tail, end + 6) != 0) return null;   // split archives
            int count = U16(tail, end + 10);
            uint dirSize = U32(tail, end + 12), dirAt = U32(tail, end + 16);
            if (count == 0xFFFF || dirSize == 0xFFFFFFFFu || dirAt == 0xFFFFFFFFu) return null;   // zip64
            long endAt = length - tailLen + end;
#if COOP_MUT
            if (Mut.On("savedelta_dir_past_end")) { if (dirSize > MaxDirectoryBytes) return null; } else
#endif
            if (dirSize > MaxDirectoryBytes || (long)dirAt + dirSize > endAt) return null;
            byte[] dir = read(dirAt, (int)dirSize);
            if (dir == null) return null;
            var list = new List<ZipEntryInfo>(count);
            int p = 0;
            for (int k = 0; k < count; k++)
            {
                if (p + 46 > dir.Length || U32(dir, p) != CentralSig) return null;
                int flags = U16(dir, p + 8);
#if COOP_MUT
                if (!Mut.On("savedelta_encrypted"))
#endif
                if ((flags & 1) != 0) return null;   // encrypted
                int nameLen = U16(dir, p + 28), extraLen = U16(dir, p + 30), commentLen = U16(dir, p + 32);
                if (p + 46 + nameLen + extraLen + commentLen > dir.Length) return null;
                var e = new ZipEntryInfo
                {
                    Method = U16(dir, p + 10),
                    Crc = U32(dir, p + 16),
                    Compressed = U32(dir, p + 20),
                    Size = U32(dir, p + 24),
                    Offset = U32(dir, p + 42),
                    Name = Encoding.UTF8.GetString(dir, p + 46, nameLen),   // UTF-8 either way: no code page tables needed (the game's Mono may lack them)
                };
                if (e.Compressed == 0xFFFFFFFFu || e.Size == 0xFFFFFFFFu || e.Offset == 0xFFFFFFFFu) return null;   // zip64 entry
                list.Add(e);
                p += 46 + nameLen + extraLen + commentLen;
            }
            return list;
        }

        // ---------------------------------------------------------------- parts

        /// <summary>
        /// The part an entry belongs to: "player", "party", "history", "statistic", "header", "area:&lt;name&gt;" for an
        /// area's state or its fog image ("Name.json", "Name.fog.png": any other entry), or "other" (screenshots).
        /// </summary>
        public static string PartOf(string entryName)
        {
            string n = (entryName ?? "").Replace('\\', '/');
            int slash = n.LastIndexOf('/');
            if (slash >= 0) n = n.Substring(slash + 1);
            int dot = n.IndexOf('.');
            string stem = dot >= 0 ? n.Substring(0, dot) : n;
            string ext = dot >= 0 ? n.Substring(dot).ToLowerInvariant() : "";
            string low = stem.ToLowerInvariant();
            if (FixedParts.Contains(low)) return low;
            if (stem.Length == 0 || (ext.EndsWith(".png", StringComparison.Ordinal) && ext != ".fog.png")) return Other;
            return AreaPrefix + SafeName(stem);
        }

        /// <summary>A name fit for a log line: letters, digits, '_' and '-' only, at most 48 characters.</summary>
        public static string SafeName(string s)
        {
            var b = new StringBuilder();
            foreach (char c in s ?? "") { if (b.Length >= 48) break; b.Append((c < 128 && char.IsLetterOrDigit(c)) || c == '_' || c == '-' ? c : '_'); }
            return b.Length == 0 ? "?" : b.ToString();
        }

        public static bool Same(ZipEntryInfo a, ZipEntryInfo b)
        {
#if COOP_MUT
            if (Mut.On("savedelta_same_no_crc")) return a != null && b != null && a.Name == b.Name && a.Compressed == b.Compressed && a.Size == b.Size;
#endif
            return a != null && b != null && a.Name == b.Name && a.Crc == b.Crc && a.Compressed == b.Compressed && a.Size == b.Size;
        }

        /// <summary>One part of a save: its entries, bytes in the file (compressed) and how many of them the player has already.</summary>
        public sealed class Part
        {
            public string Name;
            public int Entries, SameEntries;
            public long Bytes, SameBytes;
            /// <summary>None of its entries was in the earlier save.</summary>
            public bool New;
        }

        /// <summary>A save compared with the one sent before it.</summary>
        public sealed class Breakdown
        {
            public long FileBytes, EntryBytes, SameBytes;
            public int Entries, SameEntries, Gone;
            /// <summary>No earlier save to compare with.</summary>
            public bool First;
            /// <summary>Not a zip this reads (null directory).</summary>
            public bool Unreadable;
            public List<Part> Parts = new List<Part>();
            public IEnumerable<Part> Areas { get { return Parts.Where(p => p.Name.StartsWith(AreaPrefix, StringComparison.Ordinal)); } }
        }

        /// <summary>Compares a save's entries with the earlier save's (null: none was sent). Bytes are compressed bytes, as sent.</summary>
        public static Breakdown Compare(long fileBytes, List<ZipEntryInfo> now, List<ZipEntryInfo> before)
        {
            var r = new Breakdown { FileBytes = fileBytes, First = before == null, Unreadable = now == null };
            if (now == null) return r;
            var old = new Dictionary<string, ZipEntryInfo>(StringComparer.Ordinal);
            if (before != null) foreach (ZipEntryInfo e in before) if (e != null && e.Name != null) old[e.Name] = e;
            var parts = new Dictionary<string, Part>(StringComparer.Ordinal);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (ZipEntryInfo e in now)
            {
                string name = PartOf(e.Name);
                Part part;
                if (!parts.TryGetValue(name, out part)) { part = new Part { Name = name, New = true }; parts[name] = part; }
                ZipEntryInfo was;
                bool had = old.TryGetValue(e.Name ?? "", out was);
                bool same = had && Same(e, was);
                if (had) part.New = false;
                seen.Add(e.Name ?? "");
                part.Entries++; part.Bytes += e.Compressed;
                r.Entries++; r.EntryBytes += e.Compressed;
                if (same) { part.SameEntries++; part.SameBytes += e.Compressed; r.SameEntries++; r.SameBytes += e.Compressed; }
            }
            if (before != null) r.Gone = old.Keys.Count(k => !seen.Contains(k));
            foreach (string f in FixedParts) { Part p; if (parts.TryGetValue(f, out p)) r.Parts.Add(p); }
            r.Parts.AddRange(parts.Values.Where(p => p.Name.StartsWith(AreaPrefix, StringComparison.Ordinal)).OrderByDescending(p => p.Bytes).ThenBy(p => p.Name, StringComparer.Ordinal));
            { Part p; if (parts.TryGetValue(Other, out p)) r.Parts.Add(p); }
            return r;
        }

        // ---------------------------------------------------------------- step 2: send only the changed entries
        //
        // The host builds a "parts" payload from the new save and the zip directory of the save the joined copy said it
        // keeps (by SHA-256). For each entry of the new file whose name, CRC-32 and both sizes are the same in that save,
        // the payload says "copy that entry's compressed data from your kept copy"; every other byte of the new file
        // (local headers, changed or new entries, the central directory) goes as it is. The joined copy rebuilds the
        // file, and uses it only when its SHA-256 and length are the host's. Format (little-endian):
        //   magic "KCSAVEDELTA1" | base SHA-256 (32) | full SHA-256 (32) | full length (int64) | op count (int32) | ops
        //   op 0: literal: int32 length, bytes          op 1: copy: uint16 name length, UTF-8 name, uint32 CRC-32,
        //                                                       int64 compressed size, int64 size
        // A zip starts with "PK", so a payload is never mistaken for a save.

        public static readonly byte[] Magic = Encoding.ASCII.GetBytes("KCSAVEDELTA1");
        public const int HashBytes = 32;
        /// <summary>An unchanged entry smaller than this goes as bytes (a copy op costs about 30 bytes plus the name).</summary>
        public const int MinCopyBytes = 64;
        /// <summary>The host sends parts only when they are at most this share of the whole save.</summary>
        public const double WorthShare = 0.9;
        /// <summary>Saves larger than this are always sent whole (the host holds the file in memory to build parts).</summary>
        public const long MaxDeltaFileBytes = 128L * 1024 * 1024;

        public static byte[] Sha256(byte[] data)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create()) return sha.ComputeHash(data ?? new byte[0]);
        }

        public static string Hex(byte[] b)
        {
            if (b == null) return "";
            var s = new StringBuilder(b.Length * 2);
            foreach (byte x in b) s.Append(x.ToString("x2", CultureInfo.InvariantCulture));
            return s.ToString();
        }

        /// <summary>The first bytes of a payload (true) or of anything else, a save among them (false).</summary>
        public static bool IsParts(byte[] head)
        {
            return StartsWith(head, Magic) || StartsWith(head, Savepack.Magic);   // savepack: a packed payload is parts too
        }

        internal static bool StartsWith(byte[] head, byte[] magic)
        {
            if (head == null || head.Length < magic.Length) return false;
            for (int i = 0; i < magic.Length; i++) if (head[i] != magic[i]) return false;
            return true;
        }

        /// <summary>A file starts like a payload (false when it cannot be read).</summary>
        public static bool IsPartsFile(string path)
        {
            try
            {
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 64))
                {
                    var head = new byte[Magic.Length];
                    int got = 0;
                    while (got < head.Length) { int r = f.Read(head, got, head.Length - got); if (r <= 0) return false; got += r; }
                    return IsParts(head);
                }
            }
            catch (Exception) { return false; }
        }

        /// <summary>Where an entry's compressed data starts in a zip held in memory (after its local header); -1 when the header is not where the directory says.</summary>
        public static long DataStart(byte[] zip, ZipEntryInfo e)
        {
            if (zip == null || e == null || e.Offset < 0 || e.Offset + 30 > zip.Length) return -1;
            int at = (int)e.Offset;
            if (U32(zip, at) != 0x04034b50u) return -1;
            long start = e.Offset + 30 + U16(zip, at + 26) + U16(zip, at + 28);
            if (start + e.Compressed > zip.Length) return -1;
            return start;
        }

        /// <summary>What a payload is made of.</summary>
        public sealed class PartsStats
        {
            public int Copies, Literals;
            public long CopiedBytes, LiteralBytes, PayloadBytes, FileBytes;
        }

        internal static Dictionary<string, ZipEntryInfo> ByName(List<ZipEntryInfo> dir)
        {
            var map = new Dictionary<string, ZipEntryInfo>(StringComparer.Ordinal);
            var twice = new HashSet<string>(StringComparer.Ordinal);
            if (dir == null) return map;
            foreach (ZipEntryInfo e in dir)
            {
                if (e == null || e.Name == null) continue;
                if (map.ContainsKey(e.Name)) twice.Add(e.Name); else map[e.Name] = e;
            }
            foreach (string n in twice) map.Remove(n);   // a name twice: never copied by name
            return map;
        }

        /// <summary>
        /// Host: the payload that turns the save with directory <paramref name="baseDir"/> and hash <paramref name="baseSha"/>
        /// into <paramref name="now"/>. Null when the new file's directory cannot be read (send it whole).
        /// </summary>
        public static byte[] BuildParts(byte[] now, byte[] baseSha, List<ZipEntryInfo> baseDir, out PartsStats stats)
        {
            return BuildParts(now, null, baseSha, baseDir, out stats);
        }

        /// <summary>
        /// The same, with the SHA-256 of <paramref name="now"/> when the caller has it already (null: made here). Hashing a
        /// 20 MB save takes about 180 ms on Mono, and the host used to do it twice in the frame the save was ready.
        /// </summary>
        public static byte[] BuildParts(byte[] now, byte[] nowSha, byte[] baseSha, List<ZipEntryInfo> baseDir, out PartsStats stats)
        {
            stats = new PartsStats { FileBytes = now == null ? 0 : now.Length };
            if (now == null || baseSha == null || baseSha.Length != HashBytes || baseDir == null) return null;
            List<ZipEntryInfo> dir = ReadCentralDirectory(now);
            if (dir == null) return null;
            Dictionary<string, ZipEntryInfo> old = ByName(baseDir);
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(Magic); w.Write(baseSha); w.Write(nowSha != null && nowSha.Length == HashBytes ? nowSha : Sha256(now)); w.Write((long)now.Length);
            long countAt = ms.Position; w.Write(0);
            int ops = 0;
            long pos = 0;
            PartsStats st = stats;
            Action<long, long> literal = (from, to) =>
            {
                if (to <= from) return;
                w.Write((int)(to - from)); w.Write(now, (int)from, (int)(to - from));
                st.Literals++; st.LiteralBytes += to - from;
            };
            foreach (ZipEntryInfo e in dir.OrderBy(x => x.Offset))
            {
                ZipEntryInfo was;
                if (e.Compressed < MinCopyBytes || !old.TryGetValue(e.Name ?? "", out was) || !Same(e, was)) continue;
                long start = DataStart(now, e);
                if (start < pos) continue;   // not where it should be, or overlapping: its bytes go as they are
                if (start > pos) { w.Write((byte)0); literal(pos, start); ops++; }
                byte[] name = Encoding.UTF8.GetBytes(e.Name);
                if (name.Length > 65535) continue;
                w.Write((byte)1); w.Write((ushort)name.Length); w.Write(name); w.Write(e.Crc); w.Write(e.Compressed); w.Write(e.Size);
                ops++; st.Copies++; st.CopiedBytes += e.Compressed;
                pos = start + e.Compressed;
            }
            if (pos < now.Length) { w.Write((byte)0); literal(pos, now.Length); ops++; }
            w.Flush();
            long end = ms.Position;
            ms.Position = countAt; w.Write(ops); w.Flush(); ms.Position = end;
            byte[] payload = ms.ToArray();
            st.PayloadBytes = payload.Length;
            return payload;
        }

        /// <summary>Host: parts pay when they are at most WorthShare of the whole file.</summary>
        public static bool Worth(long payloadBytes, long fileBytes)
        {
#if COOP_MUT
            if (Mut.On("savedelta_parts_always")) return true;   // twin: parts are sent even when larger than the save
#endif
            return fileBytes > 0 && payloadBytes <= fileBytes * WorthShare;
        }

        /// <summary>The base hash a payload was built against (null when it is not a payload).</summary>
        public static byte[] PartsBase(byte[] payload)
        {
            if (!IsParts(payload) || payload.Length < Magic.Length + HashBytes) return null;
            var b = new byte[HashBytes]; Buffer.BlockCopy(payload, Magic.Length, b, 0, HashBytes); return b;
        }

        /// <summary>
        /// Joined copy: the host's save rebuilt from a payload and the kept copy <paramref name="baseFile"/>. Null, with
        /// why, when the kept copy is not the one the parts were built against, the payload is damaged, an entry to copy
        /// is not in the kept copy as the host said, or the result's length or SHA-256 is not the host's. A result is
        /// never returned without that full-file hash match.
        /// </summary>
        public static byte[] Rebuild(byte[] payload, byte[] baseFile, long maxBytes, out string why)
        {
            byte[] fullSha;
            return Rebuild(payload, baseFile, null, maxBytes, out why, out fullSha);
        }

        /// <summary>
        /// The same, when the caller remembers the SHA-256 of the kept copy (<paramref name="baseFileSha"/>, null: made here;
        /// hashing 20 MB takes about 185 ms on Mono) and wants the rebuilt save's verified hash back (<paramref name="fullSha"/>).
        /// A kept file that no longer holds what was remembered still cannot pass: the rebuilt save's hash is checked
        /// against the host's below, so a damaged copy gives a miss (and the whole save), only with another reason text.
        /// </summary>
        public static byte[] Rebuild(byte[] payload, byte[] baseFile, byte[] baseFileSha, long maxBytes, out string why, out byte[] fullSha)
        {
            why = null; fullSha = null;
            if (StartsWith(payload, Savepack.Magic)) return Savepack.Rebuild(payload, baseFile, baseFileSha, maxBytes, Savepack.Codec, out why, out fullSha);   // savepack
            try
            {
                if (!IsParts(payload)) { why = "not a parts payload"; return null; }
                if (baseFile == null) { why = "no kept copy of the last save"; return null; }
                var r = new BinaryReader(new MemoryStream(payload));
                r.ReadBytes(Magic.Length);
                byte[] baseSha = r.ReadBytes(HashBytes), wantSha = r.ReadBytes(HashBytes);
                long fullLen = r.ReadInt64();
                int ops = r.ReadInt32();
                if (baseSha.Length != HashBytes || wantSha.Length != HashBytes) { why = "the payload is cut short"; return null; }
                if (!(baseFileSha != null && baseFileSha.Length == HashBytes ? baseFileSha : Sha256(baseFile)).SequenceEqual(baseSha)) { why = "the kept copy is not the save the parts were made against"; return null; }
                if (fullLen <= 0 || fullLen > maxBytes) { why = "the save's length is out of range (" + fullLen + ")"; return null; }
                if (ops < 0 || ops > payload.Length) { why = "the payload's op count is out of range"; return null; }
                Dictionary<string, ZipEntryInfo> kept = ByName(ReadCentralDirectory(baseFile));
                var full = new byte[fullLen];
                long at = 0;
                for (int k = 0; k < ops; k++)
                {
                    int op = r.ReadByte();
                    if (op == 0)
                    {
                        int n = r.ReadInt32();
                        if (n < 0 || n > payload.Length - r.BaseStream.Position || at + n > fullLen) { why = "a literal part runs past its end"; return null; }
                        int got = r.Read(full, (int)at, n);
                        if (got != n) { why = "the payload is cut short"; return null; }
                        at += n;
                    }
                    else if (op == 1)
                    {
                        int nameLen = r.ReadUInt16();
                        byte[] nb = r.ReadBytes(nameLen);
                        if (nb.Length != nameLen) { why = "the payload is cut short"; return null; }
                        var want = new ZipEntryInfo { Name = Encoding.UTF8.GetString(nb), Crc = r.ReadUInt32(), Compressed = r.ReadInt64(), Size = r.ReadInt64() };
                        ZipEntryInfo have;
                        if (!kept.TryGetValue(want.Name, out have) || !Same(want, have)) { why = "an unchanged part is not in the kept copy as the host has it (" + SafeName(want.Name) + ")"; return null; }
                        long start = DataStart(baseFile, have);
                        if (start < 0 || at + have.Compressed > fullLen) { why = "an unchanged part cannot be read from the kept copy (" + SafeName(want.Name) + ")"; return null; }
                        Buffer.BlockCopy(baseFile, (int)start, full, (int)at, (int)have.Compressed);
                        at += have.Compressed;
                    }
                    else { why = "unknown op " + op + " in the payload"; return null; }
                }
                if (r.BaseStream.Position != payload.Length) { why = "the payload has bytes after its last part"; return null; }
                if (at != fullLen) { why = "the rebuilt save has " + at + " of " + fullLen + " bytes"; return null; }
#if COOP_MUT
                if (Mut.On("savedelta_no_hash_check")) { fullSha = wantSha; return full; }   // twin: a rebuilt save is trusted without its hash
#endif
                if (!Sha256(full).SequenceEqual(wantSha)) { why = "the rebuilt save's SHA-256 is not the host's"; return null; }
                fullSha = wantSha;
                return full;
            }
            catch (Exception ex) { why = "the payload could not be read (" + ex.GetType().Name + ")"; return null; }
        }

        // ---------------------------------------------------------------- text

        /// <summary>Kilobytes: one decimal below 10 KB, whole above; the same on every machine.</summary>
        public static string Kb(long bytes)
        {
            double k = bytes / 1024.0;
            return k < 10 ? k.ToString("0.0", CultureInfo.InvariantCulture) : Math.Round(k).ToString("0", CultureInfo.InvariantCulture);
        }

        static string Pct(long part, long whole) { return whole <= 0 ? "0%" : Math.Round(100.0 * part / whole).ToString("0", CultureInfo.InvariantCulture) + "%"; }

        static string PartText(Part p, bool first)
        {
            string n = p.Name.StartsWith(AreaPrefix, StringComparison.Ordinal) ? p.Name.Substring(AreaPrefix.Length) : p.Name;
            string state = first ? "" : p.New ? " new" : p.SameEntries == p.Entries ? " same" : p.SameEntries == 0 ? " changed" : " changed (" + Kb(p.SameBytes) + " KB same)";
            return n + " " + Kb(p.Bytes) + " KB" + state;
        }

        /// <summary>
        /// The breakdown as one line without a prefix: totals, the share already sent, the fixed parts, the areas in sum,
        /// and the changed or new areas by name (all areas when <paramref name="everyArea"/>).
        /// </summary>
        public static string Text(Breakdown b, bool everyArea)
        {
            if (b == null) return "";
            if (b.Unreadable) return "save " + Kb(b.FileBytes) + " KB; its zip directory could not be read, no breakdown";
            var s = new StringBuilder();
            s.Append("save ").Append(Kb(b.FileBytes)).Append(" KB, ").Append(b.Entries).Append(" entries; ");
            if (b.First) s.Append("no earlier save sent to compare with");
            else s.Append("unchanged since the last save sent: ").Append(Kb(b.SameBytes)).Append(" KB (").Append(Pct(b.SameBytes, b.EntryBytes)).Append(") in ")
                  .Append(b.SameEntries).Append(" entries, changed or new: ").Append(Kb(b.EntryBytes - b.SameBytes)).Append(" KB in ").Append(b.Entries - b.SameEntries).Append(" entries")
                  .Append(b.Gone > 0 ? ", " + b.Gone + " gone" : "");
            var fixedParts = b.Parts.Where(p => !p.Name.StartsWith(AreaPrefix, StringComparison.Ordinal)).Select(p => PartText(p, b.First)).ToList();
            if (fixedParts.Count > 0) s.Append("; ").Append(string.Join(", ", fixedParts.ToArray()));
            List<Part> areas = b.Areas.ToList();
            long areaBytes = areas.Sum(p => p.Bytes), areaSame = areas.Sum(p => p.SameBytes);
            s.Append("; areas ").Append(areas.Count).Append(", ").Append(Kb(areaBytes)).Append(" KB");
            if (!b.First) s.Append(" (").Append(Kb(areaSame)).Append(" KB same)");
            List<Part> named = everyArea || b.First ? areas : areas.Where(p => p.SameEntries < p.Entries).ToList();
            int cap = everyArea ? DetailAreas : LogAreas;
            if (named.Count > 0)
            {
                s.Append(everyArea || b.First ? ": " : "; changed areas: ");
                s.Append(string.Join(", ", named.Take(cap).Select(p => PartText(p, b.First)).ToArray()));
                if (named.Count > cap) s.Append(", ").Append(named.Count - cap).Append(" more");
            }
            return s.ToString();
        }
    }
}

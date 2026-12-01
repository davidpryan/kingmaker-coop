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

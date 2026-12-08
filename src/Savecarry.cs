// Thread "savecarry": kept host saves outlive the session, so a player who reconnects, or comes back the next evening
// to the same campaign, is sent only what changed instead of the whole save. Game-free.
//
// Joined copy: when the session ends (a drop, Leave, quitting the game) its kept saves (Savebases) are no longer
// removed; each goes under its hash name. When it joins again they are found by name (newest by file time first, at
// most Savebases.Keep) and named in the Hello ("kept=<sha>,<sha>" in JoinFacts), before the host makes the first save.
// Host: it can build parts only against a save whose zip directory it knows, and it trusts only saves it sent itself.
// So it keeps the directories of the last saves it sent (SentDirs, a small file in the mod folder: names, CRCs and
// sizes, no contents) across sessions, and takes a kept hash from the Hello when it finds it there. A wrong or damaged
// kept file only costs one miss: the rebuilt save's SHA-256 is checked as for any parts, and the whole save follows.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace KingmakerCoop
{
    public static class Savecarry
    {
        public const string KeptFactKey = "kept";
        const string OlderPrefix = "kept-host-save-", OlderSuffix = ".bin";

        /// <summary>Joined copy, session over: the newest kept save goes under its hash name too, so every kept save is
        /// named by its hash on disk; nothing is removed.</summary>
        public static void Carry(string folder, string newestName, IList<byte[]> shas)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
            string newest = Path.Combine(folder, newestName);
            try { if (File.Exists(newest + ".tmp")) File.Delete(newest + ".tmp"); } catch (Exception) { }
            if (!File.Exists(newest)) return;
            if (shas == null || shas.Count == 0 || shas[0] == null || shas[0].Length != SaveDelta.HashBytes) { try { File.Delete(newest); } catch (Exception) { } return; }   // hash not known: not carried
            string named = Path.Combine(folder, OlderPrefix + SaveDelta.Hex(shas[0]) + OlderSuffix);
            if (File.Exists(named)) File.Delete(named);
            File.Move(newest, named);
        }

        /// <summary>Joined copy, joining: the carried saves, newest first (at most Savebases.Keep; older ones are removed).
        /// The newest goes back under <paramref name="newestName"/>, as Savebases keeps it during a session.</summary>
        public static List<byte[]> Load(string folder, string newestName)
        {
            var shas = new List<byte[]>();
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return shas;
            string newest = Path.Combine(folder, newestName);
            try { if (File.Exists(newest)) File.Delete(newest); } catch (Exception) { }   // a newest file whose hash is not known
            var files = new List<KeyValuePair<FileInfo, byte[]>>();
            foreach (string f in Directory.GetFiles(folder, OlderPrefix + "*" + OlderSuffix))
            {
                string hex = Path.GetFileName(f).Substring(OlderPrefix.Length);
                hex = hex.Substring(0, hex.Length - OlderSuffix.Length);
                byte[] sha = FromHex(hex);
                if (sha == null) { try { File.Delete(f); } catch (Exception) { } continue; }
                files.Add(new KeyValuePair<FileInfo, byte[]>(new FileInfo(f), sha));
            }
            files = files.OrderByDescending(x => x.Key.LastWriteTimeUtc).ToList();
            for (int i = 0; i < files.Count; i++)
            {
                if (i >= Savebases.Keep) { try { files[i].Key.Delete(); } catch (Exception) { } continue; }
                if (i == 0) File.Move(files[i].Key.FullName, newest);
                shas.Add(files[i].Value);
            }
            return shas;
        }

        public static byte[] FromHex(string hex)
        {
            if (hex == null || hex.Length != SaveDelta.HashBytes * 2) return null;
            var b = new byte[SaveDelta.HashBytes];
            for (int i = 0; i < b.Length; i++)
            {
                int hi = Nib(hex[2 * i]), lo = Nib(hex[2 * i + 1]);
                if (hi < 0 || lo < 0) return null;
                b[i] = (byte)(hi * 16 + lo);
            }
            return b;
        }

        static int Nib(char c) { return c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1; }

        /// <summary>";kept=&lt;sha&gt;,..." for the Hello (newest first; "" when none).</summary>
        public static string KeptFact(IList<byte[]> shas)
        {
            if (shas == null || shas.Count == 0) return "";
            return ";" + KeptFactKey + "=" + string.Join(",", shas.Where(s => s != null && s.Length == SaveDelta.HashBytes).Select(SaveDelta.Hex).ToArray());
        }
    }

    /// <summary>Host (thread "savecarry"): the zip directories of the last saves it sent, by hash, kept in a file between
    /// sessions. Names, CRC-32s and sizes only.</summary>
    public sealed class SentDirs
    {
        public const int Max = 8;
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("KCSENTDIRS01");
        /// <summary>Oldest first.</summary>
        readonly List<KeyValuePair<byte[], List<ZipEntryInfo>>> _list = new List<KeyValuePair<byte[], List<ZipEntryInfo>>>();
        public int Count { get { return _list.Count; } }

        /// <summary>The directory of the save with this hash (lower-case hex), or null; <paramref name="age"/> 0 for the newest.</summary>
        public List<ZipEntryInfo> Find(string hex, out int age)
        {
            for (int i = _list.Count - 1; i >= 0; i--)
                if (SaveDelta.Hex(_list[i].Key) == hex) { age = _list.Count - 1 - i; return _list[i].Value; }
            age = -1;
            return null;
        }

        public void Add(byte[] sha, List<ZipEntryInfo> dir)
        {
            if (sha == null || sha.Length != SaveDelta.HashBytes || dir == null) return;
            _list.RemoveAll(x => x.Key.SequenceEqual(sha));
            _list.Add(new KeyValuePair<byte[], List<ZipEntryInfo>>(sha, dir));
            while (_list.Count > Max) _list.RemoveAt(0);
        }

        public byte[] Encode()
        {
            var ms = new MemoryStream(); var w = new BinaryWriter(ms);
            w.Write(Magic); w.Write(_list.Count);
            foreach (var kv in _list)
            {
                w.Write(kv.Key); w.Write(kv.Value.Count);
                foreach (ZipEntryInfo e in kv.Value) { w.Write(e.Name ?? ""); w.Write(e.Crc); w.Write(e.Compressed); w.Write(e.Size); w.Write(e.Method); }
            }
            w.Flush();
            return ms.ToArray();
        }

        /// <summary>Reads Encode's bytes; an empty store for anything not understood.</summary>
        public static SentDirs Decode(byte[] data)
        {
            var s = new SentDirs();
            if (data == null || !SaveDelta.StartsWith(data, Magic)) return s;
            try
            {
                var r = new BinaryReader(new MemoryStream(data));
                r.ReadBytes(Magic.Length);
                int n = r.ReadInt32();
                if (n < 0 || n > Max) return s;
                for (int i = 0; i < n; i++)
                {
                    byte[] sha = r.ReadBytes(SaveDelta.HashBytes);
                    int m = r.ReadInt32();
                    if (sha.Length != SaveDelta.HashBytes || m < 0 || m > 100000) return new SentDirs();
                    var dir = new List<ZipEntryInfo>(m);
                    for (int k = 0; k < m; k++) dir.Add(new ZipEntryInfo { Name = r.ReadString(), Crc = r.ReadUInt32(), Compressed = r.ReadInt64(), Size = r.ReadInt64(), Method = r.ReadInt32() });
                    s._list.Add(new KeyValuePair<byte[], List<ZipEntryInfo>>(sha, dir));
                }
            }
            catch (Exception) { return new SentDirs(); }
            return s;
        }

        public static SentDirs Load(string path)
        {
            try { return string.IsNullOrEmpty(path) || !File.Exists(path) ? new SentDirs() : Decode(File.ReadAllBytes(path)); }
            catch (Exception) { return new SentDirs(); }
        }

        public void Save(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            File.WriteAllBytes(tmp, Encode());
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }
    }
}

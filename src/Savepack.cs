// Thread "savepack": smaller save hand-overs, free of game types. Measured on four test saves (2026-12-08, see
// docs/progress/2026-12-08-savepack.md): a Kingmaker save is a zip whose entries are JSON deflated one by one, and the
// game's own zip library (DotNetZip, "Ionic") deflates each entry the same way every time. So the host can send an
// entry's uncompressed bytes instead of its deflated bytes, compress the whole stream with bzip2 (which finds the
// repeats between entries that per-entry deflate cannot), and the joined copy deflates each entry again with the same
// library and gets the host's file byte for byte. The host checks that each entry deflates back to exactly its bytes
// before it sends it this way (an entry that does not goes as it is), and the joined copy uses the result only when
// the whole file's SHA-256 is the host's, as with parts (SaveDelta). On the epilogue test save: 2.7 MB to about 1.4 MB;
// on a save that is mostly area JSON, to about 40%.
//
// The payload is a parts payload with another magic (SaveDelta.IsParts accepts both): it may still copy unchanged
// entries from a save the joined copy keeps (base hash at the head), or need none (base hash all zeros: the first save
// after joining). Format (little-endian):
//   magic "KCSAVEPACK01" | base SHA-256 (32, zeros: none) | full SHA-256 (32) | full length (int64) |
//   codec name (byte length, ASCII) | chunks: int32 packed length, that many bytes through the codec's packer (each
//   ChunkBytes of the stream below, packed on its own thread), ..., int32 0 | the stream, unpacked and joined:
//     op 0 literal: int32 length, bytes      op 1 copy: as in SaveDelta (uint16 name length, name, uint32 CRC-32,
//     op 2 deflate again: byte method,                 int64 compressed size, int64 size)
//          int64 compressed size, int32 raw length, raw bytes        op 255: end
//
// The codec is found at run time by reflection (IonicCodec.Find), so this file names no game type and the mod still
// loads when it is missing (no codec: nothing is packed, and a packed payload is refused, which sends the save whole).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace KingmakerCoop
{
    /// <summary>What savepack needs from a compression library. Deflate must give the same bytes for the same input on
    /// every copy (the game's own library does); the packer only has to round-trip.</summary>
    /// <summary>Writes go in chunks of Savepack.ChunkBytes, each packed by the codec on a thread of its own (a few at
    /// once); Close writes them in order as "int32 length, bytes" and a 0 length. Parallel bzip2 without DotNetZip's own
    /// parallel stream.</summary>
    public sealed class ChunkPacker : Stream
    {
        readonly Stream _out; readonly ISaveCodec _codec;
        readonly List<Job> _jobs = new List<Job>();
        MemoryStream _cur;
        bool _closed;
        readonly System.Threading.Semaphore _slots;
        sealed class Job { public byte[] Packed; public Exception Error; public readonly System.Threading.ManualResetEvent Done = new System.Threading.ManualResetEvent(false); }

        public ChunkPacker(Stream output, ISaveCodec codec)
        {
            _out = output; _codec = codec;
            int n = Savepack.Threads;
            _slots = new System.Threading.Semaphore(n, n);
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (_closed) throw new ObjectDisposedException("ChunkPacker");
            while (count > 0)
            {
                if (_cur == null) _cur = new MemoryStream(Savepack.ChunkBytes);
                int n = (int)Math.Min(count, Savepack.ChunkBytes - _cur.Length);
                _cur.Write(buffer, offset, n);
                offset += n; count -= n;
                if (_cur.Length >= Savepack.ChunkBytes) Start();
            }
        }

        void Start()
        {
            byte[] raw = _cur.ToArray(); _cur = null;
            var job = new Job();
            _jobs.Add(job);
            _slots.WaitOne();
            var t = new System.Threading.Thread(() =>
            {
                try
                {
                    var ms = new MemoryStream(raw.Length / 4 + 64);
                    using (Stream p = _codec.PackTo(ms)) p.Write(raw, 0, raw.Length);
                    job.Packed = ms.ToArray();
                }
                catch (Exception ex) { job.Error = ex; }
                finally { _slots.Release(); job.Done.Set(); }
            });
            t.IsBackground = true; t.Name = "coop-savepack";
            t.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (!_closed)
            {
                _closed = true;
                if (_cur != null && _cur.Length > 0) Start();
                Exception error = null;
                var w = new BinaryWriter(_out);
                foreach (Job j in _jobs)
                {
                    j.Done.WaitOne();
                    if (error == null) error = j.Error;
                    if (error == null) { w.Write(j.Packed.Length); w.Write(j.Packed); }
                    j.Done.Close();
                }
                if (error == null) w.Write(0);
                w.Flush();
                _slots.Close();
                if (error != null) throw new IOException("a chunk could not be packed: " + error.Message, error);
            }
            base.Dispose(disposing);
        }

        public override void Flush() { }
        public override bool CanRead { get { return false; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return !_closed; } }
        public override long Length { get { throw new NotSupportedException(); } }
        public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
        public override int Read(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
    }

    /// <summary>Reads back what ChunkPacker wrote, as one stream: the chunks are unpacked on threads of their own, a few
    /// ahead of the reader, and read in order.</summary>
    public sealed class ChunkUnpacker : Stream
    {
        readonly BinaryReader _in; readonly ISaveCodec _codec;
        readonly Queue<Job> _ahead = new Queue<Job>();
        sealed class Job { public byte[] Raw; public Exception Error; public readonly System.Threading.ManualResetEvent Done = new System.Threading.ManualResetEvent(false); }
        byte[] _cur; int _at; bool _noMore;
        public ChunkUnpacker(Stream input, ISaveCodec codec) { _in = new BinaryReader(input); _codec = codec; Fill(); }

        void Fill()
        {
            while (!_noMore && _ahead.Count < Savepack.Threads)
            {
                int n = _in.ReadInt32();
                if (n == 0) { _noMore = true; break; }
                if (n < 0 || n > _in.BaseStream.Length - _in.BaseStream.Position) throw new InvalidDataException("a packed chunk runs past the end");
                byte[] packed = _in.ReadBytes(n);
                var job = new Job();
                _ahead.Enqueue(job);
                var t = new System.Threading.Thread(() =>
                {
                    try
                    {
                        var o = new MemoryStream(Savepack.ChunkBytes);
                        using (Stream u = _codec.UnpackFrom(new MemoryStream(packed, false))) u.CopyTo(o);
                        job.Raw = o.ToArray();
                    }
                    catch (Exception ex) { job.Error = ex; }
                    finally { job.Done.Set(); }
                });
                t.IsBackground = true; t.Name = "coop-saveunpack";
                t.Start();
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            while (_cur == null || _at >= _cur.Length)
            {
                if (_ahead.Count == 0) return 0;
                Job j = _ahead.Dequeue();
                j.Done.WaitOne(); j.Done.Close();
                if (j.Error != null) throw new IOException("a chunk could not be unpacked: " + j.Error.Message, j.Error);
                _cur = j.Raw; _at = 0;
                Fill();
            }
            int r = Math.Min(count, _cur.Length - _at);
            Buffer.BlockCopy(_cur, _at, buffer, offset, r);
            _at += r;
            return r;
        }

        protected override void Dispose(bool disposing)
        {
            while (_ahead.Count > 0) { Job j = _ahead.Dequeue(); j.Done.WaitOne(); j.Done.Close(); }   // no thread outlives the payload's reader
            base.Dispose(disposing);
        }
        public override void Flush() { }
        public override bool CanRead { get { return true; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return false; } }
        public override long Length { get { throw new NotSupportedException(); } }
        public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
    }

    public interface ISaveCodec
    {
        /// <summary>Short name, sent at the head of each payload and in the joiner's Hello; copies with another name do not pack for each other.</summary>
        string Name { get; }
        /// <summary>Deflates <paramref name="raw"/> as the game's zip writer does with <paramref name="method"/> (0 plain, 1 parallel).</summary>
        byte[] Deflate(byte[] raw, int method);
        /// <summary>Inflates count bytes of data at offset; exactly size bytes, or throws.</summary>
        byte[] Inflate(byte[] data, int offset, int count, long size);
        /// <summary>A stream that packs what is written into output (output stays open when it is closed).</summary>
        Stream PackTo(Stream output);
        /// <summary>A stream that reads back what PackTo wrote (input stays open when it is closed).</summary>
        Stream UnpackFrom(Stream input);
    }

    public static class Savepack
    {
        public static readonly byte[] Magic = Encoding.ASCII.GetBytes("KCSAVEPACK01");
        /// <summary>The codec of this copy (the game layer sets it when the game's zip library is found; null: none).</summary>
        public static ISaveCodec Codec;
        /// <summary>Deflated entries smaller than this go as they are (not worth an op).</summary>
        public const int MinEntryBytes = 256;
        /// <summary>Bytes of the stream packed as one chunk (bzip2 works in 900 KB blocks; bigger chunks lose nothing).</summary>
        public const int ChunkBytes = 1024 * 1024;
        /// <summary>Chunks packed or unpacked at once (one core is left to the game).</summary>
        public static int Threads { get { return Math.Max(1, Math.Min(8, Environment.ProcessorCount - 1)); } }
        /// <summary>DotNetZip deflates entries larger than this with its parallel stream (its ParallelDeflateThreshold).</summary>
        public const long ParallelAbove = 512 * 1024;
        /// <summary>An entry inflating to more than this is not repacked (keeps both copies' memory bounded).</summary>
        public const long MaxEntryRaw = 512L * 1024 * 1024;
        const byte OpLiteral = 0, OpCopy = 1, OpDeflate = 2, OpEnd = 255;
        /// <summary>Bytes at the head before the codec name.</summary>
        public static int HeadBytes { get { return Magic.Length + 2 * SaveDelta.HashBytes + 8; } }

        // ---------------------------------------------------------------- when packing pays
        // Packing costs time on both copies (about 0.5 s per MB of save on the host, a third of that on arrival, on a
        // 4-core machine; measured 2026-12-08), and saves what fewer bytes take on the link. On a fast link (a LAN, the
        // bot's copies on one machine) it costs more than it saves. The host decides from the slowest recipient's
        // speed as measured on the last save sent to them, and its own last packing time; with no measurement yet (the
        // first save after a join) it packs.

        /// <summary>Bytes a packed save saves, as a share of the save: a cautious guess (0.17 to 0.63 on the test saves).</summary>
        public const double GainShare = 0.4;
        public const double DefaultPackSecondsPerMB = 0.5, UnpackShare = 0.4;
        /// <summary>A save transfer smaller than this does not measure the link.</summary>
        public const long MinRateBytes = 256 * 1024;

        /// <summary>Whether packing a save of <paramref name="saveBytes"/> pays when the slowest recipient's link moved
        /// <paramref name="slowestKBps"/> (0 or less: not known) and packing takes <paramref name="packSecondsPerMB"/>.</summary>
        public static bool Pays(long saveBytes, double slowestKBps, double packSecondsPerMB, out string why)
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            if (slowestKBps <= 0) { why = "the link's speed is not known yet"; return true; }
            double mb = saveBytes / 1048576.0;
            double cost = mb * (packSecondsPerMB > 0 ? packSecondsPerMB : DefaultPackSecondsPerMB) * (1 + UnpackShare);
            double gain = saveBytes * GainShare / 1024.0 / slowestKBps;
            why = "about " + gain.ToString("0.0", ci) + " s less on a link of " + slowestKBps.ToString("0", ci) + " KB/s against " + cost.ToString("0.0", ci) + " s to pack and unpack";
            return gain > cost;
        }

        public sealed class PackStats
        {
            public int Copies, Repacked, NotReproduced, Literals;
            public long CopiedBytes, RepackedBytes, RawBytes, LiteralBytes, PayloadBytes, FileBytes;
            public double Ms;
        }

        public static bool IsPacked(byte[] head) { return SaveDelta.StartsWith(head, Magic); }

        static bool Zero(byte[] sha) { return sha == null || sha.All(b => b == 0); }

        /// <summary>A packed payload that copies nothing from a kept save (its base hash is all zeros).</summary>
        public static bool NeedsNoBase(byte[] head)
        {
            if (!IsPacked(head) || head.Length < Magic.Length + SaveDelta.HashBytes) return false;
            for (int i = 0; i < SaveDelta.HashBytes; i++) if (head[Magic.Length + i] != 0) return false;
            return true;
        }

        /// <summary>The first HeadBytes bytes of a file (null when shorter or unreadable).</summary>
        public static byte[] HeadOfFile(string path)
        {
            try
            {
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 128))
                {
                    var head = new byte[HeadBytes];
                    int got = 0;
                    while (got < head.Length) { int r = f.Read(head, got, head.Length - got); if (r <= 0) return null; got += r; }
                    return head;
                }
            }
            catch (Exception) { return null; }
        }

        /// <summary>The length of the save a packed payload rebuilds (0 when the head is not a packed payload's).</summary>
        public static long FullLength(byte[] head)
        {
            if (!IsPacked(head) || head.Length < HeadBytes) return 0;
            return BitConverter.ToInt64(head, Magic.Length + 2 * SaveDelta.HashBytes);
        }

        /// <summary>
        /// Host: the packed payload for <paramref name="now"/>, copying unchanged entries from the save with hash
        /// <paramref name="baseSha"/> and directory <paramref name="baseDir"/> (both null: none, the first save after a
        /// join). Null when the codec is missing or the file's directory cannot be read.
        /// </summary>
        public static byte[] Build(byte[] now, byte[] nowSha, byte[] baseSha, List<ZipEntryInfo> baseDir, ISaveCodec codec, out PackStats stats)
        {
            stats = new PackStats { FileBytes = now == null ? 0 : now.Length };
            var watch = System.Diagnostics.Stopwatch.StartNew();
            if (now == null || codec == null) return null;
            List<ZipEntryInfo> dir = SaveDelta.ReadCentralDirectory(now);
            if (dir == null) return null;
            bool withBase = baseSha != null && baseSha.Length == SaveDelta.HashBytes && baseDir != null && !Zero(baseSha);
            Dictionary<string, ZipEntryInfo> old = withBase ? SaveDelta.ByName(baseDir) : new Dictionary<string, ZipEntryInfo>();
            byte[] name = Encoding.ASCII.GetBytes(codec.Name ?? "");
            if (name.Length > 255) return null;
            var ms = new MemoryStream(Math.Max(1024, now.Length / 3));
            var head = new BinaryWriter(ms);
            head.Write(Magic); head.Write(withBase ? baseSha : new byte[SaveDelta.HashBytes]);
            head.Write(nowSha != null && nowSha.Length == SaveDelta.HashBytes ? nowSha : SaveDelta.Sha256(now)); head.Write((long)now.Length);
            head.Write((byte)name.Length); head.Write(name); head.Flush();
            PackStats st = stats;
            using (Stream packer = new ChunkPacker(ms, codec))
            using (var w = new BinaryWriter(packer))
            {
                long pos = 0;
                Action<long> literalTo = to =>
                {
                    if (to <= pos) return;
                    w.Write(OpLiteral); w.Write((int)(to - pos)); w.Write(now, (int)pos, (int)(to - pos));
                    st.Literals++; st.LiteralBytes += to - pos;
                    pos = to;
                };
                foreach (ZipEntryInfo e in dir.OrderBy(x => x.Offset))
                {
                    long start = SaveDelta.DataStart(now, e);
                    if (start < pos) continue;   // not where it should be, or overlapping: its bytes go as they are
                    ZipEntryInfo was;
                    byte[] nb = Encoding.UTF8.GetBytes(e.Name ?? "");
                    if (withBase && e.Compressed >= SaveDelta.MinCopyBytes && nb.Length <= 65535 && old.TryGetValue(e.Name ?? "", out was) && SaveDelta.Same(e, was))
                    {
                        literalTo(start);
                        w.Write(OpCopy); w.Write((ushort)nb.Length); w.Write(nb); w.Write(e.Crc); w.Write(e.Compressed); w.Write(e.Size);
                        st.Copies++; st.CopiedBytes += e.Compressed;
                        pos = start + e.Compressed;
                        continue;
                    }
                    if (e.Method != 8 || e.Compressed < MinEntryBytes || e.Size <= 0 || e.Size > MaxEntryRaw) continue;
                    byte[] raw; int method;
                    if (!Reproduce(now, start, e, codec, out raw, out method)) { st.NotReproduced++; continue; }
                    literalTo(start);
                    w.Write(OpDeflate); w.Write((byte)method); w.Write(e.Compressed); w.Write(raw.Length); w.Write(raw);
                    st.Repacked++; st.RepackedBytes += e.Compressed; st.RawBytes += raw.Length;
                    pos = start + e.Compressed;
                }
                literalTo(now.Length);
                w.Write(OpEnd);
                w.Flush();
            }
            byte[] payload = ms.ToArray();
            st.PayloadBytes = payload.Length;
            st.Ms = watch.Elapsed.TotalMilliseconds;
            return payload;
        }

        /// <summary>Host: the entry inflated, and the method that deflates it back to exactly its bytes; false when none does.</summary>
        static bool Reproduce(byte[] zip, long start, ZipEntryInfo e, ISaveCodec codec, out byte[] raw, out int method)
        {
            raw = null; method = -1;
            try { raw = codec.Inflate(zip, (int)start, (int)e.Compressed, e.Size); }
            catch (Exception) { return false; }
            int first = e.Size > ParallelAbove ? 1 : 0;
            foreach (int m in new[] { first, 1 - first })
            {
                byte[] again;
                try { again = codec.Deflate(raw, m); }
                catch (Exception) { continue; }
                if (again != null && again.Length == e.Compressed && Equal(again, zip, (int)start)) { method = m; return true; }
            }
            raw = null;
            return false;
        }

        static bool Equal(byte[] a, byte[] zip, int at)
        {
            for (int i = 0; i < a.Length; i++) if (a[i] != zip[at + i]) return false;
            return true;
        }

        static void ReadFully(Stream s, byte[] into, int at, int n)
        {
            while (n > 0)
            {
                int r = s.Read(into, at, n);
                if (r <= 0) throw new EndOfStreamException();
                at += r; n -= r;
            }
        }

        /// <summary>
        /// Fourth review pass: true when a failed rebuild of a packed payload was the unpacking's fault (codec missing
        /// or different, an entry that does not deflate to the host's bytes, a payload that cannot be read, a hash after
        /// unpacking that is not the host's), so the host should stop packing for that copy. A kept-save miss (no kept
        /// copy, another kept save, an unchanged part not in it) happens just the same without packing: the copy gets
        /// that save whole and packing goes on. Before, any miss of a packed file stopped packing for the whole group.
        /// </summary>
        public static bool UnpackFault(string why)
        {
            if (string.IsNullOrEmpty(why)) return true;
            foreach (string baseMiss in BaseMisses) if (why.StartsWith(baseMiss, StringComparison.Ordinal)) return false;
            return true;
        }

        /// <summary>The starts of the reasons for a miss that is the kept save's, not the unpacking's (see <see cref="UnpackFault"/>).</summary>
        public static readonly string[] BaseMisses = {
            "no kept copy of the last save", "no copy of the last save is kept here", "the kept copy is not the save the parts were made against",
            "the payload copies from a kept save but names none", "an unchanged part is not in the kept copy", "an unchanged part cannot be read from the kept copy",
            "could not read the parts or the kept copy",
        };

        /// <summary>
        /// Joined copy: the host's save from a packed payload (and the kept save <paramref name="baseFile"/> when the
        /// payload copies from one). Never returns a result whose length and SHA-256 are not the host's.
        /// </summary>
        public static byte[] Rebuild(byte[] payload, byte[] baseFile, byte[] baseFileSha, long maxBytes, ISaveCodec codec, out string why, out byte[] fullSha)
        {
            why = null; fullSha = null;
            try
            {
                if (!IsPacked(payload) || payload.Length < HeadBytes + 1) { why = "not a packed payload"; return null; }
                int at0 = Magic.Length;
                var baseSha = new byte[SaveDelta.HashBytes]; Buffer.BlockCopy(payload, at0, baseSha, 0, baseSha.Length); at0 += baseSha.Length;
                var wantSha = new byte[SaveDelta.HashBytes]; Buffer.BlockCopy(payload, at0, wantSha, 0, wantSha.Length); at0 += wantSha.Length;
                long fullLen = BitConverter.ToInt64(payload, at0); at0 += 8;
                int nameLen = payload[at0++];
                if (at0 + nameLen > payload.Length) { why = "the payload is cut short"; return null; }
                string codecName = Encoding.ASCII.GetString(payload, at0, nameLen); at0 += nameLen;
                if (codec == null) { why = "this copy cannot unpack saves (the game's zip library was not found)"; return null; }
                if (codecName != codec.Name) { why = "the save was packed with '" + SaveDelta.SafeName(codecName) + "', this copy has '" + SaveDelta.SafeName(codec.Name) + "'"; return null; }
                if (fullLen <= 0 || fullLen > maxBytes) { why = "the save's length is out of range (" + fullLen + ")"; return null; }
                bool withBase = !Zero(baseSha);
                Dictionary<string, ZipEntryInfo> kept = null;
                if (withBase)
                {
                    if (baseFile == null) { why = "no kept copy of the last save"; return null; }
                    if (!(baseFileSha != null && baseFileSha.Length == SaveDelta.HashBytes ? baseFileSha : SaveDelta.Sha256(baseFile)).SequenceEqual(baseSha)) { why = "the kept copy is not the save the parts were made against"; return null; }
                    kept = SaveDelta.ByName(SaveDelta.ReadCentralDirectory(baseFile));
                }
                var full = new byte[fullLen];
                long at = 0;
                using (Stream body = new ChunkUnpacker(new MemoryStream(payload, at0, payload.Length - at0, false), codec))
                {
                    var r = new BinaryReader(body);
                    for (;;)
                    {
                        byte op = r.ReadByte();
                        if (op == OpEnd) break;
                        if (op == OpLiteral)
                        {
                            int n = r.ReadInt32();
                            if (n < 0 || at + n > fullLen) { why = "a literal part runs past its end"; return null; }
                            ReadFully(body, full, (int)at, n);
                            at += n;
                        }
                        else if (op == OpCopy)
                        {
                            if (kept == null) { why = "the payload copies from a kept save but names none"; return null; }
                            int nl = r.ReadUInt16();
                            byte[] nb = r.ReadBytes(nl);
                            if (nb.Length != nl) { why = "the payload is cut short"; return null; }
                            var want = new ZipEntryInfo { Name = Encoding.UTF8.GetString(nb), Crc = r.ReadUInt32(), Compressed = r.ReadInt64(), Size = r.ReadInt64() };
                            ZipEntryInfo have;
                            if (!kept.TryGetValue(want.Name, out have) || !SaveDelta.Same(want, have)) { why = "an unchanged part is not in the kept copy as the host has it (" + SaveDelta.SafeName(want.Name) + ")"; return null; }
                            long start = SaveDelta.DataStart(baseFile, have);
                            if (start < 0 || at + have.Compressed > fullLen) { why = "an unchanged part cannot be read from the kept copy (" + SaveDelta.SafeName(want.Name) + ")"; return null; }
                            Buffer.BlockCopy(baseFile, (int)start, full, (int)at, (int)have.Compressed);
                            at += have.Compressed;
                        }
                        else if (op == OpDeflate)
                        {
                            int method = r.ReadByte();
                            long comp = r.ReadInt64();
                            int rawLen = r.ReadInt32();
                            if (method > 1 || comp < 0 || at + comp > fullLen) { why = "a packed entry runs past its end"; return null; }
                            if (rawLen < 0 || rawLen > MaxEntryRaw) { why = "a packed entry's size is out of range (" + rawLen + ")"; return null; }
                            var raw = new byte[rawLen];
                            ReadFully(body, raw, 0, rawLen);
                            byte[] again = codec.Deflate(raw, method);
                            if (again == null || again.Length != comp) { why = "an entry deflated here to " + (again == null ? 0 : again.Length) + " bytes, the host's has " + comp; return null; }
                            Buffer.BlockCopy(again, 0, full, (int)at, again.Length);
                            at += comp;
                        }
                        else { why = "unknown op " + op + " in the packed payload"; return null; }
                    }
                }
                if (at != fullLen) { why = "the rebuilt save has " + at + " of " + fullLen + " bytes"; return null; }
#if COOP_MUT
                if (Mut.On("savepack_no_hash_check")) { fullSha = wantSha; return full; }   // twin: an unpacked save is trusted without its hash
#endif
                if (!SaveDelta.Sha256(full).SequenceEqual(wantSha)) { why = "the unpacked save's SHA-256 is not the host's"; return null; }
                fullSha = wantSha;
                return full;
            }
            catch (Exception ex) { why = "the packed payload could not be read (" + ex.GetType().Name + ")"; return null; }
        }

        /// <summary>One line for the logs: what a packed payload is made of.</summary>
        public static string Text(PackStats st)
        {
            if (st == null) return "";
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            return SaveDelta.Kb(st.PayloadBytes) + " KB packed from " + SaveDelta.Kb(st.FileBytes) + " KB; " + st.Repacked + " entries (" + SaveDelta.Kb(st.RepackedBytes) + " KB deflated, "
                + SaveDelta.Kb(st.RawBytes) + " KB raw) to deflate again on arrival"
                + (st.Copies > 0 ? ", " + st.Copies + " entries (" + SaveDelta.Kb(st.CopiedBytes) + " KB) from the kept copy" : "")
                + (st.NotReproduced > 0 ? ", " + st.NotReproduced + " entries sent as they are (not reproduced here)" : "")
                + "; packed in " + st.Ms.ToString("0", ci) + " ms";
        }
    }

    /// <summary>
    /// The game's own zip library (DotNetZip: Ionic.Zlib and Ionic.BZip2), reached by reflection so no file of the mod
    /// names it: deflate as DotNetZip's ZipFile writes an entry (default level; its parallel stream above 512 KB), and
    /// bzip2 for the packed stream (Savepack.ChunkPacker runs several at once).
    /// </summary>
    public sealed class IonicCodec : ISaveCodec
    {
        public const string CodecName = "ionic-bzip2-1";
        public string Name { get { return CodecName; } }
        readonly Type _deflate, _parallel, _bzOut, _bzIn;
        readonly object _compress, _decompress, _level, _strategy;

        IonicCodec(Assembly a)
        {
            _deflate = a.GetType("Ionic.Zlib.DeflateStream", true);
            _parallel = a.GetType("Ionic.Zlib.ParallelDeflateOutputStream", true);
            _bzOut = a.GetType("Ionic.BZip2.BZip2OutputStream", true);   // not its parallel stream: that one hung on Close in the suite (Savepack runs its own chunks in parallel)
            _bzIn = a.GetType("Ionic.BZip2.BZip2InputStream", true);
            Type mode = a.GetType("Ionic.Zlib.CompressionMode", true), level = a.GetType("Ionic.Zlib.CompressionLevel", true), strategy = a.GetType("Ionic.Zlib.CompressionStrategy", true);
            _compress = Enum.Parse(mode, "Compress"); _decompress = Enum.Parse(mode, "Decompress");
            _level = Enum.Parse(level, "Default"); _strategy = Enum.Parse(strategy, "Default");
        }

        /// <summary>The codec from DotNetZip loaded in this process or found by name (or from <paramref name="assemblyPath"/>);
        /// null, with why, when it is not there or does not round-trip a test entry.</summary>
        public static IonicCodec Find(out string why, string assemblyPath = null)
        {
            why = null;
            try
            {
                Assembly a = null;
                if (!string.IsNullOrEmpty(assemblyPath)) a = Assembly.LoadFrom(assemblyPath);
                if (a == null) a = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x => x.GetName().Name == "DotNetZip");
                if (a == null) { Type t = Type.GetType("Ionic.Zlib.DeflateStream, DotNetZip", false); if (t != null) a = t.Assembly; }
                if (a == null) { why = "DotNetZip is not loaded"; return null; }
                var c = new IonicCodec(a);
                byte[] probe = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("{\"probe\":[1,2,3],\"name\":\"savepack\"}", 200).ToArray()));
                byte[] d = c.Deflate(probe, 0);
                if (!c.Inflate(d, 0, d.Length, probe.Length).SequenceEqual(probe)) { why = "deflate does not round-trip"; return null; }
                var ms = new MemoryStream();
                using (Stream p = c.PackTo(ms)) p.Write(probe, 0, probe.Length);
                var back = new MemoryStream();
                using (Stream u = c.UnpackFrom(new MemoryStream(ms.ToArray()))) u.CopyTo(back);
                if (!back.ToArray().SequenceEqual(probe)) { why = "bzip2 does not round-trip"; return null; }
                return c;
            }
            catch (Exception ex) { why = ex.GetType().Name + ": " + (ex.InnerException != null ? ex.InnerException.Message : ex.Message); return null; }
        }

        public byte[] Deflate(byte[] raw, int method)
        {
            var ms = new MemoryStream(raw.Length / 4 + 64);
            var s = (Stream)(method == 1 ? Activator.CreateInstance(_parallel, ms, _level, _strategy, true) : Activator.CreateInstance(_deflate, ms, _compress, _level, true));
            s.Write(raw, 0, raw.Length);
            s.Close();
            return ms.ToArray();
        }

        public byte[] Inflate(byte[] data, int offset, int count, long size)
        {
            var outb = new byte[size];
            using (var s = (Stream)Activator.CreateInstance(_deflate, new MemoryStream(data, offset, count, false), _decompress, true))
            {
                int at = 0;
                while (at < size) { int r = s.Read(outb, at, (int)Math.Min(size - at, 1 << 20)); if (r <= 0) throw new InvalidDataException("entry inflates to " + at + " of " + size + " bytes"); at += r; }
                if (s.Read(new byte[1], 0, 1) > 0) throw new InvalidDataException("entry inflates to more than " + size + " bytes");
            }
            return outb;
        }

        public Stream PackTo(Stream output) { return (Stream)Activator.CreateInstance(_bzOut, output, true); }
        public Stream UnpackFrom(Stream input) { return (Stream)Activator.CreateInstance(_bzIn, input, true); }
    }
}

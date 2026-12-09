// Thread "savepack": saves sent with their entries uncompressed and the whole packed, deflated again on arrival and
// checked by the whole file's SHA-256 (src/Savepack.cs). The suite's codec is System.IO.Compression (deflate, and gzip
// as the packer); the game's DotNetZip codec is checked too when COOP_DOTNETZIP names its dll. TCP ports 13461, 13462.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using KingmakerCoop;
using KingmakerCoop.Net;

static class SavepackTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[savepack] " + what); if (!ok) failed++; }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }

    /// <summary>Deflate of the suite's zips (method 0: Mono's deflate, which has one level only; 1: deflate's stored blocks,
    /// a weak writer for the large entries so packing pays), gzip as the packer.</summary>
    internal class TestCodec : ISaveCodec
    {
        public virtual string Name { get { return "test-gzip"; } }
        public int Unpacks;
        public byte[] Deflate(byte[] raw, int method)
        {
            if (method == 1) return Stored(raw, 65535);
            var ms = new MemoryStream();
            using (var z = new DeflateStream(ms, CompressionMode.Compress, true)) z.Write(raw, 0, raw.Length);
            return ms.ToArray();
        }
        public byte[] Inflate(byte[] data, int offset, int count, long size)
        {
            var o = new MemoryStream();
            using (var z = new DeflateStream(new MemoryStream(data, offset, count), CompressionMode.Decompress)) z.CopyTo(o);
            if (o.Length != size) throw new InvalidDataException("size");
            return o.ToArray();
        }
        public Stream PackTo(Stream output) { return new GZipStream(output, CompressionMode.Compress, true); }
        public virtual Stream UnpackFrom(Stream input) { Unpacks++; return new GZipStream(input, CompressionMode.Decompress, true); }
    }

    /// <summary>Packs like TestCodec but cannot unpack (a joined copy whose library misbehaves).</summary>
    class BrokenUnpack : TestCodec { public override Stream UnpackFrom(Stream input) { throw new IOException("broken on purpose"); } }
    class OtherName : TestCodec { public override string Name { get { return "other"; } } }

    public static int Run()
    {
        failed = 0;
        ISaveCodec was = Savepack.Codec;
        try
        {
            foreach (Action step in new Action[] { Units, Damage, Ionic, () => Flow(13461), () => Refused(13462) })
            {
                try { step(); }
                catch (Exception ex) { Check(false, "unexpected exception " + ex); }
            }
        }
        finally { Savepack.Codec = was; }
        Console.WriteLine(failed == 0 ? "SAVEPACK PASSED" : "SAVEPACK: " + failed + " FAILED");
        return failed;
    }

    /// <summary>JSON-like text that compresses well, different per seed in places.</summary>
    internal static byte[] Json(int n, int seed)
    {
        var r = new Random(seed); var s = new StringBuilder();
        while (s.Length < n) s.Append("{\"$id\":\"").Append(r.Next(1000)).Append("\",\"Blueprint\":\"5c3f1b2e").Append(r.Next(10)).Append("\",\"m_Facts\":[{\"Rank\":1,\"Active\":true}],\"Position\":{\"x\":").Append(r.Next(100)).Append("}},\n");
        return Encoding.ASCII.GetBytes(s.ToString(0, n));
    }

    static List<KeyValuePair<string, byte[]>> Save(int seed, int areaBytes = 40000)
    {
        return new List<KeyValuePair<string, byte[]>> {
            new KeyValuePair<string, byte[]>("header.json", Json(400, seed)),
            new KeyValuePair<string, byte[]>("player.json", Json(30000, 100 + seed)),
            new KeyValuePair<string, byte[]>("party.json", Json(20000, 7)),
            new KeyValuePair<string, byte[]>("tiny.json", Json(50, 8)),
            new KeyValuePair<string, byte[]>("random.bin", SaveDeltaTest.Filler(5000, 9)),
            new KeyValuePair<string, byte[]>("AreaA.json", Json(areaBytes, 10)),
            new KeyValuePair<string, byte[]>("AreaB.json", Json(areaBytes, 11 + seed)),
        };
    }

    static void Units()
    {
        var codec = new TestCodec();
        byte[] zip = TestZip(Save(1));
        Savepack.PackStats st;
        byte[] packed = Savepack.Build(zip, null, null, null, codec, out st);
        Check(packed != null && Savepack.IsPacked(packed) && SaveDelta.IsParts(packed) && Savepack.NeedsNoBase(packed), "a packed payload is a parts payload that needs no kept save");
        Check(st.Repacked >= 5 && st.Copies == 0 && st.NotReproduced == 0, "every deflated entry of 256 bytes or more is sent to be deflated again (" + Savepack.Text(st) + ")");
        Check(packed.Length < zip.Length + 1024, "packed is not larger than the save (" + packed.Length + " of " + zip.Length + " bytes; the gain shows with the large entries of the flow below)");
        string why; byte[] sha;
        byte[] back = Savepack.Rebuild(packed, null, null, Protocol.MaxSaveBytes, codec, out why, out sha);
        Check(back != null && back.SequenceEqual(zip) && sha.SequenceEqual(SaveDelta.Sha256(zip)), "unpacked byte for byte the host's save (" + why + ")");
        back = SaveDelta.Rebuild(packed, null, null, Protocol.MaxSaveBytes, out why, out sha);
        Check(back == null && why.Contains("cannot unpack"), "SaveDelta.Rebuild hands it to savepack; with no codec here it is refused (" + why + ")");
        Savepack.Codec = codec;
        back = SaveDelta.Rebuild(packed, null, null, Protocol.MaxSaveBytes, out why, out sha);
        Check(back != null && back.SequenceEqual(zip), "and with the codec set it is unpacked (" + why + ")");
        Savepack.Codec = null;
        Check(Savepack.Rebuild(packed, null, null, Protocol.MaxSaveBytes, new OtherName(), out why, out sha) == null && why.Contains("packed with"), "another codec name is refused (" + why + ")");
        Check(Savepack.FullLength(packed) == zip.Length, "the head says the length of the save it unpacks to");

        // against a kept save: unchanged entries are copied, changed ones deflated again
        byte[] older = TestZip(Save(2));
        byte[] withBase = Savepack.Build(zip, null, SaveDelta.Sha256(older), SaveDelta.ReadCentralDirectory(older), codec, out st);
        Check(!Savepack.NeedsNoBase(withBase) && st.Copies >= 2 && st.Repacked >= 2, "against a kept save: unchanged entries are copied (" + Savepack.Text(st) + ")");
        back = Savepack.Rebuild(withBase, older, null, Protocol.MaxSaveBytes, codec, out why, out sha);
        Check(back != null && back.SequenceEqual(zip), "rebuilt from the kept save and the packed changes (" + why + ")");
        Check(Savepack.Rebuild(withBase, zip, null, Protocol.MaxSaveBytes, codec, out why, out sha) == null && why.Contains("not the save"), "with the wrong kept save it is refused (" + why + ")");
        Check(Savepack.Rebuild(withBase, null, null, Protocol.MaxSaveBytes, codec, out why, out sha) == null && why.Contains("no kept copy"), "with none it is refused (" + why + ")");

        // an entry the codec cannot reproduce goes as it is, and the save still comes back whole
        byte[] odd = StoredBlockZip(Json(9000, 3));
        byte[] p2 = Savepack.Build(odd, null, null, null, codec, out st);
        back = Savepack.Rebuild(p2, null, null, Protocol.MaxSaveBytes, codec, out why, out sha);
        Check(st.NotReproduced == 1 && st.Repacked == 0 && back != null && back.SequenceEqual(odd), "an entry deflated some other way is sent as it is (" + Savepack.Text(st) + ")");
        Check(Savepack.Build(Encoding.ASCII.GetBytes("not a zip"), null, null, null, codec, out st) == null && Savepack.Build(zip, null, null, null, null, out st) == null, "no zip directory, or no codec: nothing is packed");

        // when packing pays: a 20 MB save
        long mb20 = 20L << 20;
        Check(Savepack.Pays(mb20, 0, 0, out why) && why.Contains("not known"), "no speed measured yet (the first save after a join): pack");
        Check(Savepack.Pays(mb20, 256, 0, out why), "a link of 256 KB/s: pack (" + why + ")");
        Check(!Savepack.Pays(mb20, 20000, 0, out why), "a LAN-fast link of 20 MB/s: do not pack (" + why + ")");
        Check(Savepack.Pays(mb20, 2000, 0.05, out why) && !Savepack.Pays(mb20, 2000, 2, out why), "a faster packer packs for faster links (" + why + ")");
    }

    static void Damage()
    {
        var codec = new TestCodec();
        byte[] zip = TestZip(Save(4));
        Savepack.PackStats st; string why; byte[] sha;
        byte[] packed = Savepack.Build(zip, null, null, null, codec, out st);
        var cut = packed.Take(packed.Length - 40).ToArray();
        Check(Savepack.Rebuild(cut, null, null, Protocol.MaxSaveBytes, codec, out why, out sha) == null && why != null, "a payload cut short is refused (" + why + ")");
        var wrongSha = (byte[])packed.Clone(); wrongSha[Savepack.Magic.Length + SaveDelta.HashBytes] ^= 1;
        Check(Savepack.Rebuild(wrongSha, null, null, Protocol.MaxSaveBytes, codec, out why, out sha) == null && why.Contains("SHA-256"), "a save that is not the host's by its hash is refused (" + why + "; mutation twin savepack_no_hash_check)");
        var big = (byte[])packed.Clone(); BitConverter.GetBytes(Protocol.MaxSaveBytes + 1).CopyTo(big, Savepack.Magic.Length + 2 * SaveDelta.HashBytes);
        Check(Savepack.Rebuild(big, null, null, Protocol.MaxSaveBytes, codec, out why, out sha) == null && why.Contains("out of range"), "a length past the limit is refused (" + why + ")");
        Check(Savepack.Rebuild(packed, null, null, Protocol.MaxSaveBytes, new BrokenUnpack(), out why, out sha) == null && why.Contains("could not be read"), "a codec that fails gives a reason, not a crash (" + why + ")");
    }

    /// <summary>The game's library (only when COOP_DOTNETZIP names DotNetZip.dll): it is found, and a zip deflated by it comes back byte for byte.</summary>
    static void Ionic()
    {
        string dll = Environment.GetEnvironmentVariable("COOP_DOTNETZIP");
        if (string.IsNullOrEmpty(dll) || !File.Exists(dll)) { Console.WriteLine("skip [savepack] DotNetZip not given (COOP_DOTNETZIP)"); return; }
        string why;
        IonicCodec c = IonicCodec.Find(out why, dll);
        Check(c != null, "DotNetZip found and round-trips (" + why + ")");
        if (c == null) return;
        var entries = Save(5, 700000);   // above 512 KB: DotNetZip's parallel deflate
        byte[] zip = ZipWith(entries, raw => c.Deflate(raw, raw.Length > Savepack.ParallelAbove ? 1 : 0));
        Savepack.PackStats st; byte[] sha;
        byte[] packed = Savepack.Build(zip, null, null, null, c, out st);
        byte[] back = Savepack.Rebuild(packed, null, null, Protocol.MaxSaveBytes, c, out why, out sha);
        Check(back != null && back.SequenceEqual(zip) && st.NotReproduced == 0, "DotNetZip: packed and unpacked byte for byte (" + Savepack.Text(st) + "; " + why + ")");
    }

    /// <summary>A zip whose one entry is deflate stored blocks of 1000 bytes: valid, but neither of the test codec's methods.</summary>
    static byte[] StoredBlockZip(byte[] data)
    {
        return ZipWith(new List<KeyValuePair<string, byte[]>> { new KeyValuePair<string, byte[]>("odd.json", data) }, raw => Stored(raw, 1000));
    }

    /// <summary>Deflate "stored" blocks of at most <paramref name="block"/> bytes.</summary>
    internal static byte[] Stored(byte[] raw, int block)
    {
        var o = new MemoryStream();
        int at = 0;
        do
        {
            int n = Math.Min(block, raw.Length - at);
            bool last = at + n >= raw.Length;
            o.WriteByte((byte)(last ? 1 : 0)); o.Write(BitConverter.GetBytes((ushort)n), 0, 2); o.Write(BitConverter.GetBytes((ushort)~n), 0, 2); o.Write(raw, at, n);
            at += n;
        } while (at < raw.Length);
        return o.ToArray();
    }

    static byte[] TestZip(IList<KeyValuePair<string, byte[]>> entries)
    {
        var c = new TestCodec();
        return ZipWith(entries, raw => c.Deflate(raw, raw.Length > Savepack.ParallelAbove ? 1 : 0));
    }

    /// <summary>A zip of deflated entries made by the given deflate.</summary>
    static byte[] ZipWith(IList<KeyValuePair<string, byte[]>> entries, Func<byte[], byte[]> deflate)
    {
        var file = new MemoryStream(); var w = new BinaryWriter(file);
        var dir = new MemoryStream(); var d = new BinaryWriter(dir);
        foreach (var e in entries)
        {
            byte[] name = Encoding.UTF8.GetBytes(e.Key), data = deflate(e.Value);
            uint crc = StoredZip.Crc32(e.Value), at = (uint)file.Position;
            w.Write(0x04034b50u); w.Write((ushort)20); w.Write((ushort)0x0800); w.Write((ushort)8); w.Write((ushort)0); w.Write((ushort)0);
            w.Write(crc); w.Write((uint)data.Length); w.Write((uint)e.Value.Length); w.Write((ushort)name.Length); w.Write((ushort)0); w.Write(name); w.Write(data);
            d.Write(0x02014b50u); d.Write((ushort)20); d.Write((ushort)20); d.Write((ushort)0x0800); d.Write((ushort)8); d.Write((ushort)0); d.Write((ushort)0);
            d.Write(crc); d.Write((uint)data.Length); d.Write((uint)e.Value.Length); d.Write((ushort)name.Length); d.Write((ushort)0); d.Write((ushort)0);
            d.Write((ushort)0); d.Write((ushort)0); d.Write(0u); d.Write(at); d.Write(name);
        }
        d.Flush();
        uint dirAt = (uint)file.Position;
        w.Write(dir.ToArray());
        w.Write(0x06054b50u); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)entries.Count); w.Write((ushort)entries.Count);
        w.Write((uint)dir.Length); w.Write(dirAt); w.Write((ushort)0);
        w.Flush();
        return file.ToArray();
    }

    sealed class Table
    {
        public FakeGame HostGame; public Session Host; public FakeGame[] Games; public Session[] Joined; public Session[] All; public string Path; int _stamp, _seed;
        public Table(int port, int players, string tag)
        {
            HostGame = new FakeGame(tag + "-host"); Host = new Session(HostGame);
            Games = Enumerable.Range(0, players).Select(i => new FakeGame(tag + "-" + i)).ToArray();
            Joined = Games.Select((g, i) => new Session(g) { SaveBaseFolder = TestTemp.New(tag + "-keep" + i) }).ToArray();
            All = new[] { Host }.Concat(Joined).ToArray();
            Host.StartHost(port, "Hosty");
            foreach (Session j in Joined) { j.Join("127.0.0.1", port, "P"); Until(() => j.Welcomed, 20, All); }
            Until(() => Host.Players.Count == players + 1, 20, All);
            Path = System.IO.Path.Combine(HostGame.SaveFolder, "Coop 1.zks");
        }
        /// <summary>A save of about 2.5 MB (the save worker's size) to everyone; true when every copy loaded it byte for byte.</summary>
        public bool Send()
        {
            var e = Save(++_seed, 600000);
            e.Add(new KeyValuePair<string, byte[]>("AreaBig.json", Json((int)Session.SaveWorkerMinBytes, 12)));   // over 512 KB: method 1
            byte[] bytes = TestZip(e);
            File.WriteAllBytes(Path, bytes); File.SetLastWriteTimeUtc(Path, DateTime.UtcNow.AddSeconds(_stamp += 5));
            foreach (var g in Games) { g.Loaded = null; g.LoadedBytes = null; }
            Host.SendLatestSave();
            Until(() => Games.All(g => g.LoadedBytes != null) && Host.SaveNotice.StartsWith("Sent"), 60, All);
            for (int k = 0; k < 10; k++) { foreach (var s in All) s.Update(0.25f); TW.Nap(3); }
            return Games.All(g => g.LoadedBytes != null && g.LoadedBytes.SequenceEqual(bytes));
        }
        public void Stop() { foreach (Session j in Joined) j.Stop(); Host.Stop(); }
    }

    static IDisposable Switches(params string[] names)
    {
        var sws = names.Select(FeatureSwitches.Find).ToList();
        var was = sws.Select(s => s.On).ToList();
        foreach (var s in sws) s.On = true;
        return new Undo(() => { for (int i = 0; i < sws.Count; i++) sws[i].On = was[i]; });
    }
    sealed class Undo : IDisposable { readonly Action _a; public Undo(Action a) { _a = a; } public void Dispose() { _a(); } }

    /// <summary>A host and three joined copies: the first save goes packed and whole, the next packed as parts.</summary>
    static void Flow(int port)
    {
        using (Switches(FeatureSwitches.SaveParts, FeatureSwitches.SaveWorkerSwitch, FeatureSwitches.SavePack))
        {
            var codec = new TestCodec();
            Savepack.Codec = codec;
            var t = new Table(port, 3, "sp");
            t.Host.PackAlways = true;   // the loopback link is fast: packing would not pay after the first save
            bool first = t.Send();
            Check(first && t.Host.PackSends == 1 && t.Host.LastPartsNote.StartsWith("whole: packed"), "the first save after joining goes packed to all three (" + t.Host.LastPartsNote + ")");
            Check(t.Joined.All(j => j.LastReceivedPacked && !j.LastReceivedAsParts && j.PacksUnpacked == 1), "each joined copy unpacked it and loaded the host's save byte for byte");
            Check(t.Host.PartsBytesSent < 3 * new FileInfo(t.Path).Length / 2, "the bytes sent to the three are less than half of three whole saves (" + t.Host.PartsBytesSent + " of " + 3 * new FileInfo(t.Path).Length + ")");
            Check(t.Joined.All(j => j.PartsBasesKept == 1), "each joined copy keeps the unpacked save as the base for the next parts");
            bool second = t.Send();
            Check(second && t.Host.PackSends == 2 && t.Host.LastPartsNote.StartsWith("parts: packed"), "the next save goes as packed parts against the kept save (" + t.Host.LastPartsNote + ")");
            Check(t.Joined.All(j => j.LastReceivedPacked && j.LastReceivedAsParts && j.PartsRebuilt == 1), "each joined copy rebuilt it from its kept save and the packed parts");
            var pack = FeatureSwitches.Find(FeatureSwitches.SavePack);
            pack.On = false;
            bool third = t.Send();
            Check(third && t.Host.PackSends == 2 && t.Host.LastPartsNote.StartsWith("parts:") && !t.Host.LastPartsNote.Contains("packed") && t.Joined.All(j => !j.LastReceivedPacked), "switch off on the host: parts as before, not packed (" + t.Host.LastPartsNote + ")");
            Check(t.Host.LastPackWhy == "switch savepack off here" && t.Host.PartsReport().Contains("; last not packed: switch savepack off here"), "the bot's save-delta answer says why the last save was not packed (" + t.Host.PartsReport() + ")");
            pack.On = true;
            t.Stop();
        }
    }

    /// <summary>A copy that cannot unpack asks for the whole save, and gets saves unpacked for the rest of the session;
    /// a copy that did not say it can unpack gets none packed.</summary>
    static void Refused(int port)
    {
        using (Switches(FeatureSwitches.SaveParts, FeatureSwitches.SaveWorkerSwitch, FeatureSwitches.SavePack))
        {
            var broken = new BrokenUnpack();
            Savepack.Codec = broken;   // the host packs with it; the joined copy (same process) cannot unpack with it
            var t = new Table(port, 1, "spr");
            t.Host.PackAlways = true;
            bool first = t.Send();
            Check(first && t.Host.PartsMisses == 1 && t.Host.PackSends == 1 && t.Joined[0].PartsRebuildMisses == 1, "a copy that cannot unpack says so and gets the save whole (misses " + t.Host.PartsMisses + ")");
            int sends = t.Host.PackSends;
            Check(t.Send() && t.Host.PackSends == sends && t.Host.PartsMisses == 1, "after that, saves go to that player unpacked (" + t.Host.LastPartsNote + ")");
            t.Stop();
            Savepack.Codec = null;   // joins with no codec: the Hello says nothing about packing
            var t2 = new Table(port, 1, "spn");
            Savepack.Codec = new TestCodec();
            t2.Host.PackAlways = true;
            Check(t2.Send() && t2.Host.PackSends == 0 && !t2.Joined[0].LastReceivedPacked, "a copy whose Hello did not say it can unpack is sent saves unpacked");
            t2.Stop();
            // fourth review pass: a copy with the save worker off would unpack in one frame: it does not ask for packed saves
            var worker = FeatureSwitches.Find(FeatureSwitches.SaveWorkerSwitch);
            worker.On = false;
            var t3 = new Table(port, 1, "spw");
            worker.On = true;
            t3.Host.PackAlways = true;
            Check(t3.Send() && t3.Host.PackSends == 0 && !t3.Joined[0].LastReceivedPacked, "a copy that joined with 'saveworker' off is sent saves unpacked");
            t3.Stop();
            // fourth review pass: only an unpacking fault stops packing; a kept-save miss does not
            Check(Savepack.BaseMisses.All(m => !Savepack.UnpackFault(m + " (detail)")), "kept-save misses are not unpacking faults");
            Check(Savepack.UnpackFault("an entry deflated here to 10 bytes, the host's has 12") && Savepack.UnpackFault("the unpacked save's SHA-256 is not the host's") && Savepack.UnpackFault("this copy cannot unpack saves (x)") && Savepack.UnpackFault(""),
                "codec, deflate and hash misses are unpacking faults");
        }
    }
}

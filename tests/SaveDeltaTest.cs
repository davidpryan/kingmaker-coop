using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>Issue #25 step 1: the save handoff measured by zip entry (SaveDelta) and the host's log line; step 2: only the
/// changed parts sent and the save rebuilt from them (build, rebuild, a fuzz, the session flow). TCP ports 12963, 12964.</summary>
static class SaveDeltaTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[savedelta] " + what); if (!ok) failed++; }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }

    public static int Run() {
        var carry = FeatureSwitches.Find(FeatureSwitches.SaveCarry); bool carryWas = carry.On;
        carry.On = false;   // these flows check what happens without savecarry (SavecarryTest has it on)
        try {
        foreach (Action step in new Action[] { Parser, Parts, () => Flow(12963), Rebuild, Fuzz, () => PartsFlow(12964), Wiring }) {
            try { step(); }
            catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        }
        } finally { carry.On = carryWas; }
        Console.WriteLine(failed == 0 ? "SAVEDELTA PASSED" : "SAVEDELTA: " + failed + " FAILED");
        return failed;
    }

    static byte[] Bytes(string s) { return Encoding.UTF8.GetBytes(s); }
    internal static byte[] Filler(int n, int seed) { var b = new byte[n]; new Random(seed).NextBytes(b); return b; }

    /// <summary>A zip as the game writes it (deflated entries, as DotNetZip does by default), with options to break it.</summary>
    internal static byte[] DeflateZip(IList<KeyValuePair<string, byte[]>> entries, string comment = "", ushort flags = 0x0800, bool zip64 = false, byte[] prefix = null) {
        var file = new MemoryStream(); var w = new BinaryWriter(file);
        var dir = new MemoryStream(); var d = new BinaryWriter(dir);
        if (prefix != null) w.Write(prefix);
        foreach (var e in entries) {
            byte[] name = Encoding.UTF8.GetBytes(e.Key);
            var packed = new MemoryStream();
            using (var z = new DeflateStream(packed, CompressionMode.Compress, true)) z.Write(e.Value, 0, e.Value.Length);
            byte[] data = packed.ToArray();
            uint crc = StoredZip.Crc32(e.Value), at = (uint)file.Position;
            w.Write(0x04034b50u); w.Write((ushort)20); w.Write(flags); w.Write((ushort)8); w.Write((ushort)0); w.Write((ushort)0);
            w.Write(crc); w.Write((uint)data.Length); w.Write((uint)e.Value.Length); w.Write((ushort)name.Length); w.Write((ushort)0); w.Write(name); w.Write(data);
            d.Write(0x02014b50u); d.Write((ushort)20); d.Write((ushort)20); d.Write(flags); d.Write((ushort)8); d.Write((ushort)0); d.Write((ushort)0);
            d.Write(crc); d.Write(zip64 ? 0xFFFFFFFFu : (uint)data.Length); d.Write((uint)e.Value.Length); d.Write((ushort)name.Length); d.Write((ushort)0); d.Write((ushort)0);
            d.Write((ushort)0); d.Write((ushort)0); d.Write(0u); d.Write(at); d.Write(name);
        }
        d.Flush();
        uint dirAt = (uint)file.Position; byte[] c = Encoding.ASCII.GetBytes(comment);
        w.Write(dir.ToArray());
        w.Write(0x06054b50u); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)entries.Count); w.Write((ushort)entries.Count);
        w.Write((uint)dir.Length); w.Write(dirAt); w.Write((ushort)c.Length); w.Write(c);
        w.Flush();
        return file.ToArray();
    }

    static List<KeyValuePair<string, byte[]>> Save(int playerSeed, int areaBSeed, bool withC = false) {
        var l = new List<KeyValuePair<string, byte[]>> {
            new KeyValuePair<string, byte[]>("header.json", Bytes("{\"time\":" + playerSeed + "}")),
            new KeyValuePair<string, byte[]>("header.png", Filler(3000, 1)),
            new KeyValuePair<string, byte[]>("player.json", Filler(40000, playerSeed)),
            new KeyValuePair<string, byte[]>("party.json", Filler(20000, 3)),
            new KeyValuePair<string, byte[]>("statistic.json", Filler(500, 4)),
            new KeyValuePair<string, byte[]>("history", Filler(9000, 5)),
            new KeyValuePair<string, byte[]>("Prologue_Courtyard.json", Filler(60000, 6)),
            new KeyValuePair<string, byte[]>("Prologue_Courtyard.fog.png", Filler(5000, 7)),
            new KeyValuePair<string, byte[]>("OlegsTradingPost.json", Filler(30000, areaBSeed)),
        };
        if (withC) l.Add(new KeyValuePair<string, byte[]>("BanditCamp.json", Filler(12000, 9)));
        return l;
    }

    static void Parser() {
        var entries = Save(2, 8);
        byte[] zip = DeflateZip(entries);
        List<ZipEntryInfo> dir = SaveDelta.ReadCentralDirectory(zip);
        Check(dir != null && dir.Count == entries.Count && dir.Select(e => e.Name).SequenceEqual(entries.Select(e => e.Key)), "a deflated zip: every entry, in order, by name");
        Check(dir != null && dir.Zip(entries, (e, x) => e.Crc == StoredZip.Crc32(x.Value) && e.Size == x.Value.Length && e.Compressed > 0).All(b => b), "CRC-32 and uncompressed size from the directory match the contents, without decompressing");
        Check(dir != null && dir[0].Offset == 0 && dir.Skip(1).All(e => e.Offset > 0) && dir.Select(e => e.Offset).Distinct().Count() == dir.Count, "each entry's local header offset");

        string folder = TestTemp.New("savedelta"); Directory.CreateDirectory(folder);
        string stored = Path.Combine(folder, "stored.zks");
        StoredZip.Write(stored, entries);
        List<ZipEntryInfo> sd = SaveDelta.ReadCentralDirectory(stored);
        Check(sd != null && sd.Count == entries.Count && sd.All(e => e.Compressed == e.Size) && sd.Sum(e => e.Size) == entries.Sum(e => (long)e.Value.Length), "a zip written by StoredZip, read from the file: stored entries, compressed size = size");
        Check(SaveDelta.ReadCentralDirectory(File.ReadAllBytes(stored)).Select(e => e.Name + e.Crc).SequenceEqual(sd.Select(e => e.Name + e.Crc)), "reading the file and reading its bytes give the same directory");

        Check(SaveDelta.ReadCentralDirectory(DeflateZip(entries, comment: "a comment at the end")).Count == entries.Count, "an archive comment after the end record is skipped");
        Check(SaveDelta.ReadCentralDirectory(DeflateZip(entries, prefix: Filler(100, 1))) == null || SaveDelta.ReadCentralDirectory(DeflateZip(entries, prefix: Filler(100, 1))).Count == entries.Count, "data before the zip: read or refused, never a crash");
        Check(SaveDelta.ReadCentralDirectory(DeflateZip(entries, zip64: true)) == null, "a zip64 entry: null (not understood)");
        Check(SaveDelta.ReadCentralDirectory(DeflateZip(entries, flags: 0x0801)) == null, "an encrypted entry: null");
        Check(SaveDelta.ReadCentralDirectory(new byte[0]) == null && SaveDelta.ReadCentralDirectory(Filler(5000, 2)) == null && SaveDelta.ReadCentralDirectory((byte[])null) == null, "not a zip, empty or null: null");
        byte[] cut = zip.Take(zip.Length - 30).ToArray();
        Check(SaveDelta.ReadCentralDirectory(cut) == null, "a cut-off file: null");
        byte[] bad = (byte[])zip.Clone(); bad[bad.Length - 22 + 16] ^= 0x40;   // the directory's offset points elsewhere
        Check(SaveDelta.ReadCentralDirectory(bad) == null, "a damaged directory offset: null");
        byte[] longDir = (byte[])zip.Clone(); BitConverter.GetBytes(BitConverter.ToUInt32(longDir, longDir.Length - 22 + 12) + 10).CopyTo(longDir, longDir.Length - 22 + 12);   // the directory's size runs into the end record
        Check(SaveDelta.ReadCentralDirectory(longDir) == null, "a directory whose size runs into the end record: null (mutation twin savedelta_dir_past_end)");
        Check(SaveDelta.ReadCentralDirectory(Path.Combine(folder, "missing.zks")) == null, "a file that is not there: null");
        Check(SaveDelta.ReadCentralDirectory(DeflateZip(new List<KeyValuePair<string, byte[]>>())).Count == 0, "an empty zip: no entries");
    }

    static void Parts() {
        Check(SaveDelta.PartOf("player.json") == "player" && SaveDelta.PartOf("party.json") == "party" && SaveDelta.PartOf("history") == "history" && SaveDelta.PartOf("statistic.json") == "statistic" && SaveDelta.PartOf("header.json") == "header" && SaveDelta.PartOf("header.png") == "header",
            "player, party, history, statistic and header by name");
        Check(SaveDelta.PartOf("Prologue_Courtyard.json") == "area:Prologue_Courtyard" && SaveDelta.PartOf("Prologue_Courtyard.fog.png") == "area:Prologue_Courtyard" && SaveDelta.PartOf("highres.png") == "other",
            "an area's state and its fog image are that area; another image is 'other'");
        Check(SaveDelta.PartOf("Some Area/../x y.json") == "area:x_y" && SaveDelta.SafeName("C:\\Users\\x") == "C__Users_x" && SaveDelta.SafeName(new string('a', 100)).Length == 48,
            "names in the log are letters, digits, '_' and '-' only, and short");

        List<ZipEntryInfo> one = SaveDelta.ReadCentralDirectory(DeflateZip(Save(2, 8)));
        List<ZipEntryInfo> two = SaveDelta.ReadCentralDirectory(DeflateZip(Save(12, 18, true)));
        SaveDelta.Breakdown first = SaveDelta.Compare(1000, one, null);
        Check(first.First && first.Entries == 9 && first.SameEntries == 0 && first.Parts.Count == 7, "nothing sent before: every entry counted, nothing compared (" + first.Parts.Count + " parts)");
        string ft = SaveDelta.Text(first, false);
        Check(ft.Contains("no earlier save sent to compare with") && ft.Contains("player ") && !ft.Contains(" same") && ft.Contains("areas 2, "), "its line says so and names the parts (" + ft + ")");

        SaveDelta.Breakdown b = SaveDelta.Compare(2000, two, one);
        Func<string, SaveDelta.Part> part = n => b.Parts.FirstOrDefault(p => p.Name == n);
        long sameWant = new[] { "header.png", "party.json", "statistic.json", "history", "Prologue_Courtyard.json", "Prologue_Courtyard.fog.png" }.Sum(n => two.First(e => e.Name == n).Compressed);
        Check(!b.First && b.Entries == 10 && b.SameEntries == 6 && b.SameBytes == sameWant && b.Gone == 0, "a later save: 6 of 10 entries the same, counted in compressed bytes (" + b.SameBytes + " of " + b.EntryBytes + ")");
        Check(part("player").SameEntries == 0 && part("party").SameEntries == 1 && part("history").SameEntries == 1 && part("header").Entries == 2 && part("header").SameEntries == 1, "player changed; party and history the same; the header half (its image is the same)");
        Check(part("area:Prologue_Courtyard").SameEntries == 2 && part("area:OlegsTradingPost").SameEntries == 0 && !part("area:OlegsTradingPost").New && part("area:BanditCamp").New, "areas: the untouched one the same, the visited one changed, a first visit new");
        string t = SaveDelta.Text(b, false);
        Check(t.Contains("unchanged since the last save sent: ") && t.Contains("in 6 entries") && t.Contains("player ") && t.Contains("KB changed") && t.Contains("party ") && t.Contains(" same") && t.Contains("; changed areas: ") && System.Text.RegularExpressions.Regex.IsMatch(t, @"BanditCamp [0-9.]+ KB new") && t.Contains("OlegsTradingPost") && !t.Contains("Prologue_Courtyard"),
            "the log line: the unchanged share, each part, and only the changed or new areas by name (" + t + ")");
        string all = SaveDelta.Text(b, true);
        Check(all.Contains("Prologue_Courtyard 64 KB same") && all.Contains("OlegsTradingPost ") && all.Contains("BanditCamp "), "the bot's breakdown names every area (" + all + ")");

        SaveDelta.Breakdown back = SaveDelta.Compare(1000, one, two);
        Check(back.Gone == 1 && SaveDelta.Text(back, false).Contains(", 1 gone"), "an entry the earlier save had and this one has not is counted as gone");
        SaveDelta.Breakdown none = SaveDelta.Compare(4096, null, one);
        Check(none.Unreadable && SaveDelta.Text(none, false) == "save 4.0 KB; its zip directory could not be read, no breakdown", "an unreadable save: its size only (" + SaveDelta.Text(none, false) + ")");
        Check(SaveDelta.Kb(512) == "0.5" && SaveDelta.Kb(10 * 1024) == "10" && SaveDelta.Kb(3612 * 1024 + 100) == "3612", "kilobytes are written the same on every machine");

        var many = new List<KeyValuePair<string, byte[]>>();
        for (int i = 0; i < 30; i++) many.Add(new KeyValuePair<string, byte[]>("Area" + i + ".json", Filler(100, i)));
        string capped = SaveDelta.Text(SaveDelta.Compare(1, SaveDelta.ReadCentralDirectory(DeflateZip(many)), new List<ZipEntryInfo>()), false);
        Check(capped.Contains(", 18 more") && capped.Split(new[] { " KB new" }, StringSplitOptions.None).Length == 13, "the log line names at most " + SaveDelta.LogAreas + " areas (" + capped.Length + " chars)");
    }

    static void Flow(int port) {
        var hg = new FakeGame("sd-host"); var ag = new FakeGame("sd-a"); var bg = new FakeGame("sd-b");
        var host = new Session(hg); var a = new Session(ag); var b = new Session(bg);
        host.StartHost(port, "Hosty"); a.Join("127.0.0.1", port, "Alice");
        Until(() => a.Welcomed, 20, host, a);
        Check(TestBot.SavePartsAction(new[] { "save-parts" }, host) == "ok: no save sent in this session yet" && TestBot.SavePartsAction(new[] { "save-parts" }, a).StartsWith("ok: only the host") && TestBot.SavePartsAction(new[] { "phase" }, host) == null,
            "bot 'save-parts' before any handoff, and on a joined copy");

        string path = Path.Combine(hg.SaveFolder, "Coop 1.zks");
        File.WriteAllBytes(path, DeflateZip(Save(2, 8)));
        host.SendLatestSave();
        Until(() => ag.Loaded != null && host.SaveNotice.StartsWith("Sent"), 30, host, a);
        Until(() => hg.Logs.Any(l => l.StartsWith("Co-op: save sent to player " + a.LocalId)), 10, host, a);
        string l1 = hg.Logs.LastOrDefault(l => l.StartsWith("Co-op: save parts for "));
        Check(l1 != null && l1.StartsWith("Co-op: save parts for player " + a.LocalId + ": save ") && l1.Contains("no earlier save sent"), "the first handoff: one line, by player id, nothing to compare (" + l1 + ")");

        // the second player joins; the save changes in one area and the player part
        b.Join("127.0.0.1", port, "Bob");
        Until(() => b.Welcomed, 20, host, a, b);
        Until(() => bg.Loaded != null, 30, host, a, b);
        int before = hg.Logs.Count;
        Thread.Sleep(20);
        File.WriteAllBytes(path, DeflateZip(Save(12, 18, true)));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(5));
        ag.Loaded = null; bg.Loaded = null;
        host.SendLatestSave();
        Until(() => ag.Loaded != null && bg.Loaded != null && host.SaveNotice.StartsWith("Sent"), 30, host, a, b);
        var lines = hg.Logs.Skip(before).Where(l => l.StartsWith("Co-op: save parts for ")).ToList();
        string both = string.Join(" | ", lines.ToArray());
        string la = lines.FirstOrDefault(l => l.StartsWith("Co-op: save parts for player " + a.LocalId + ": ")), lb = lines.FirstOrDefault(l => l.StartsWith("Co-op: save parts for player " + b.LocalId + ": "));
        Check(lines.Count == 2 && la != null && la.Contains("unchanged since the last save sent: ") && la.Contains("in 6 entries") && lb != null && lb.Contains("no earlier save sent"),
            "one line per player with a different earlier save: 6 of 10 entries unchanged for the first, nothing to compare for the joiner who got none (" + both + ")");
        string bot = TestBot.SavePartsAction(new[] { "save-parts" }, host);
        Check(bot.StartsWith("ok: player ") && bot.Contains(" || player ") && bot.Contains("Prologue_Courtyard 64 KB same") && bot.Contains("BanditCamp") && bot.Contains("player "), "bot 'save-parts': the last handoff with every area (" + bot + ")");
        Check(!hg.Logs.Any(l => l.StartsWith("Co-op: save parts") && (l.Contains("Alice") || l.Contains("Bob") || l.Contains("Hosty") || l.Contains("Coop 1") || l.Contains(hg.SaveFolder))) && !bot.Contains("Alice") && !bot.Contains("Bob") && !bot.Contains("Coop 1"),
            "no player names, save names or folders in the lines or the bot's answer (#79)");

        // a third save, unchanged: everything the same for both
        before = hg.Logs.Count;
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(10));
        ag.Loaded = null; bg.Loaded = null;
        host.SendLatestSave();
        Until(() => ag.Loaded != null && bg.Loaded != null && host.SaveNotice.StartsWith("Sent"), 30, host, a, b);
        string l3 = hg.Logs.Skip(before).FirstOrDefault(l => l.StartsWith("Co-op: save parts for "));
        Check(l3 != null && l3.StartsWith("Co-op: save parts for players ") && l3.Contains("(100%) in 10 entries") && l3.Contains("changed or new: 0.0 KB in 0 entries") && !l3.Contains("changed areas"), "the same save again: both players now in one line, all unchanged, no area named (" + l3 + ")");

        // a player who leaves is forgotten; a save that is not a zip is reported, not a crash
        b.Stop();
        Until(() => host.Players.Count == 2, 20, host, a);
        before = hg.Logs.Count;
        File.WriteAllBytes(path, Filler(70000, 3)); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(15));
        ag.Loaded = null;
        host.SendLatestSave();
        Until(() => ag.Loaded != null && host.SaveNotice.StartsWith("Sent"), 30, host, a);
        string l4 = hg.Logs.Skip(before).FirstOrDefault(l => l.StartsWith("Co-op: save parts for "));
        Check(l4 != null && l4.StartsWith("Co-op: save parts for player " + a.LocalId + ": ") && l4.Contains("could not be read") && ag.Loaded != null, "a save that is not a zip: one line saying so, and the save still goes (" + l4 + ")");
        bool had = host.LastSaveParts != "";
        host.Stop(); a.Stop();
        // #74: offline, the bot action answers "only the host" whatever is kept, so look at what is kept
        Check(had && host.LastSaveParts == "" && TestBot.SavePartsAction(new[] { "save-parts" }, host).StartsWith("ok: only the host"), "after the session the breakdown is gone (had one: " + had + ")");
    }

    // ---------------------------------------------------------------- step 2: parts

    static byte[] Parts(byte[] now, byte[] baseFile) {
        SaveDelta.PartsStats st;
        return SaveDelta.BuildParts(now, SaveDelta.Sha256(baseFile), SaveDelta.ReadCentralDirectory(baseFile), out st);
    }

    static void Rebuild() {
        byte[] one = DeflateZip(Save(2, 8)), two = DeflateZip(Save(12, 18, true));
        SaveDelta.PartsStats st;
        byte[] p = SaveDelta.BuildParts(two, SaveDelta.Sha256(one), SaveDelta.ReadCentralDirectory(one), out st);
        Check(p != null && SaveDelta.IsParts(p) && !SaveDelta.IsParts(two) && st.Copies == 6 && st.PayloadBytes == p.Length && p.Length < two.Length,
            "parts of a later save: the 6 unchanged entries of 64 bytes or more are copies, the rest goes as bytes (" + st.Copies + " copies, " + p.Length + " of " + two.Length + " bytes)");
        SaveDelta.PartsStats st2;
        byte[] withSha = SaveDelta.BuildParts(two, SaveDelta.Sha256(two), SaveDelta.Sha256(one), SaveDelta.ReadCentralDirectory(one), out st2);
        Check(withSha != null && withSha.SequenceEqual(p) && st2.Copies == st.Copies, "the caller's hash of the new save gives the same payload as hashing it again inside (the host hashed 20 MB twice in one frame before)");
        byte[] shortSha = SaveDelta.BuildParts(two, new byte[3], SaveDelta.Sha256(one), SaveDelta.ReadCentralDirectory(one), out st2);
        Check(shortSha != null && shortSha.SequenceEqual(p), "a hash of the wrong length is ignored: made inside, same payload");
        string why;
        byte[] back = SaveDelta.Rebuild(p, one, Protocol.MaxSaveBytes, out why);
        Check(back != null && back.SequenceEqual(two) && why == null, "rebuilt from the earlier save and the parts: byte for byte the later save (" + why + ")");
        byte[] fullSha;
        byte[] withKnown = SaveDelta.Rebuild(p, one, SaveDelta.Sha256(one), Protocol.MaxSaveBytes, out why, out fullSha);
        Check(withKnown != null && withKnown.SequenceEqual(two) && fullSha != null && fullSha.SequenceEqual(SaveDelta.Sha256(two)), "rebuilt with the kept copy's remembered hash: the same save, and its verified hash comes back (" + why + ")");
        Check(SaveDelta.Rebuild(p, one, SaveDelta.Sha256(two), Protocol.MaxSaveBytes, out why, out fullSha) == null && fullSha == null && why.Contains("not the save the parts were made against"), "a remembered hash of another save: refused as before (" + why + ")");
        byte[] damagedKept = (byte[])one.Clone(); damagedKept[damagedKept.Length / 2] ^= 0x55;
        Check(SaveDelta.Rebuild(p, damagedKept, SaveDelta.Sha256(one), Protocol.MaxSaveBytes, out why, out fullSha) == null, "a kept file damaged since it was stored (hash remembered, not recomputed): never accepted (" + why + ")");
        Check(SaveDelta.Rebuild(p, two, Protocol.MaxSaveBytes, out why) == null && why.Contains("not the save the parts were made against"), "another kept copy: refused by its hash (" + why + ")");
        Check(SaveDelta.Rebuild(p, null, Protocol.MaxSaveBytes, out why) == null && why.Contains("no kept copy"), "no kept copy: refused");
        Check(SaveDelta.Rebuild(two, one, Protocol.MaxSaveBytes, out why) == null && why.Contains("not a parts payload"), "a whole save is not taken for parts");
        Check(SaveDelta.Rebuild(p, one, 100, out why) == null && why.Contains("out of range"), "a save longer than the limit: refused before anything is made");

        // the same save again: nearly everything is copied; reordered, removed and added entries
        byte[] same = Parts(one, one);
        Check(SaveDelta.Rebuild(same, one, Protocol.MaxSaveBytes, out why).SequenceEqual(one) && same.Length < one.Length / 10, "the same save again: parts of " + same.Length + " bytes for " + one.Length);
        var reordered = Save(2, 8); reordered.Reverse(); reordered.RemoveAt(3); reordered.Add(new KeyValuePair<string, byte[]>("NewArea.json", Filler(7000, 77)));
        byte[] three = DeflateZip(reordered);
        Check(SaveDelta.Rebuild(Parts(three, one), one, Protocol.MaxSaveBytes, out why).SequenceEqual(three), "entries reordered, one removed, one added: rebuilt exactly (" + why + ")");
        byte[] stored = StoredZipBytes(Save(12, 18, true)), storedBase = StoredZipBytes(Save(2, 8));
        Check(SaveDelta.Rebuild(Parts(stored, storedBase), storedBase, Protocol.MaxSaveBytes, out why).SequenceEqual(stored), "stored (not deflated) zips with other timestamps in their headers: rebuilt exactly (" + why + ")");

        // a kept copy whose unchanged entry was damaged: the copy op takes the damaged bytes, the hash refuses the result
        byte[] damaged = (byte[])one.Clone();
        ZipEntryInfo court = SaveDelta.ReadCentralDirectory(one).First(e => e.Name == "Prologue_Courtyard.json");
        damaged[SaveDelta.DataStart(one, court) + 10] ^= 0x55;
        byte[] forDamaged = SaveDelta.BuildParts(two, SaveDelta.Sha256(damaged), SaveDelta.ReadCentralDirectory(one), out st);   // the host believes the copy is fine
        Check(SaveDelta.Rebuild(forDamaged, damaged, Protocol.MaxSaveBytes, out why) == null && why.Contains("SHA-256 is not the host's"), "a damaged entry in the kept copy: the full-file hash refuses the result (" + why + "; mutation twin savedelta_no_hash_check)");
        // the host's idea of the kept copy is wrong (an entry it thinks is there is not)
        var lost = Save(2, 8); lost.RemoveAll(e => e.Key == "party.json");
        byte[] lostZip = DeflateZip(lost);
        byte[] wrongDir = SaveDelta.BuildParts(two, SaveDelta.Sha256(lostZip), SaveDelta.ReadCentralDirectory(one), out st);
        Check(SaveDelta.Rebuild(wrongDir, lostZip, Protocol.MaxSaveBytes, out why) == null && why.Contains("not in the kept copy"), "an entry to copy that the kept copy lacks: refused (" + why + ")");
        Check(SaveDelta.Worth(90, 100) && !SaveDelta.Worth(91, 100) && !SaveDelta.Worth(0, 0), "parts are sent only at 90% of the save or less (mutation twin savedelta_parts_always)");
        Check(SaveDelta.BuildParts(Filler(5000, 1), SaveDelta.Sha256(one), SaveDelta.ReadCentralDirectory(one), out st) == null, "a new save that is not a zip: no parts (sent whole)");
    }

    static byte[] StoredZipBytes(List<KeyValuePair<string, byte[]>> entries) {
        string f = Path.Combine(TestTemp.New("savedelta-stored"), "s.zks"); Directory.CreateDirectory(Path.GetDirectoryName(f));
        StoredZip.Write(f, entries); return File.ReadAllBytes(f);
    }

    /// <summary>Random saves with random part changes, then random damage to the parts or the kept copy: a rebuilt
    /// save is the host's byte for byte, or there is none. Never a wrong save.</summary>
    static void Fuzz() {
        var rnd = new Random(2512);
        int exact = 0, refusedDamage = 0, wrong = 0, cleanRefused = 0, copiesSeen = 0, rounds = 300;
        for (int round = 0; round < rounds; round++) {
            var entries = new List<KeyValuePair<string, byte[]>>();
            int n = rnd.Next(1, 14);
            for (int i = 0; i < n; i++) entries.Add(new KeyValuePair<string, byte[]>((i % 4 == 0 ? "Area_" : i % 4 == 1 ? "player" : i % 4 == 2 ? "Zone_" : "fog") + i + (rnd.Next(3) == 0 ? ".fog.png" : ".json"), Filler(rnd.Next(0, 6000), rnd.Next())));
            byte[] baseZip = DeflateZip(entries);
            var next = entries.ToList();
            int changes = rnd.Next(0, 5);
            for (int c = 0; c < changes && next.Count > 0; c++) {
                int k = rnd.Next(next.Count);
                switch (rnd.Next(4)) {
                    case 0: next[k] = new KeyValuePair<string, byte[]>(next[k].Key, Filler(rnd.Next(0, 6000), rnd.Next())); break;   // changed
                    case 1: next.RemoveAt(k); break;   // gone
                    case 2: next.Insert(k, new KeyValuePair<string, byte[]>("New" + round + "_" + c + ".json", Filler(rnd.Next(0, 3000), rnd.Next()))); break;   // new
                    default: var e = next[k]; next.RemoveAt(k); next.Insert(rnd.Next(next.Count + 1), e); break;   // moved
                }
            }
            byte[] nowZip = rnd.Next(5) == 0 ? StoredZipBytes(next) : DeflateZip(next, comment: rnd.Next(4) == 0 ? "c" + round : "");
            SaveDelta.PartsStats st;
            byte[] parts = SaveDelta.BuildParts(nowZip, SaveDelta.Sha256(baseZip), SaveDelta.ReadCentralDirectory(baseZip), out st);
            if (parts == null) { wrong++; continue; }
            copiesSeen += st.Copies;
            string why;
            byte[] r = SaveDelta.Rebuild(parts, baseZip, Protocol.MaxSaveBytes, out why);
            if (r != null && r.SequenceEqual(nowZip)) exact++; else if (r == null) cleanRefused++; else wrong++;
            // damage: a byte of the parts, a byte of the kept copy, or the parts cut short
            byte[] p2 = (byte[])parts.Clone(), b2 = (byte[])baseZip.Clone();
            int kind = rnd.Next(3);
            if (kind == 0) p2[rnd.Next(SaveDelta.Magic.Length, p2.Length)] ^= (byte)(1 + rnd.Next(255));
            else if (kind == 1) b2[rnd.Next(b2.Length)] ^= (byte)(1 + rnd.Next(255));
            else p2 = p2.Take(rnd.Next(SaveDelta.Magic.Length, p2.Length)).ToArray();
            byte[] d = SaveDelta.Rebuild(p2, b2, Protocol.MaxSaveBytes, out why);
            if (d == null) refusedDamage++;
            else if (!d.SequenceEqual(nowZip)) wrong++;
            else refusedDamage++;   // the damage hit a byte that does not reach the result (e.g. a changed entry's old bytes in the kept copy) and the hash says so
        }
        Check(exact == rounds && cleanRefused == 0, "fuzz: " + rounds + " random saves with random part changes, entries added, removed, moved; every one rebuilt byte for byte (" + exact + " exact, " + cleanRefused + " refused, " + copiesSeen + " copies)");
        Check(wrong == 0 && refusedDamage == rounds, "fuzz: with a damaged byte in the parts or the kept copy, or the parts cut short, never a wrong save (" + wrong + " wrong, " + refusedDamage + " refused or exact)");
    }

    static void SetSwitch(bool on) { FeatureSwitches.Find(FeatureSwitches.SaveParts).On = on; }

    static void PartsFlow(int port) {
        var sw = FeatureSwitches.Find(FeatureSwitches.SaveParts);
        Check(sw != null && sw.OptIn && sw.On, "'savedelta' is an opt-in switch, on by default");
        bool was = sw.On;
        SetSwitch(true);
        try { PartsFlowOn(port); } finally { SetSwitch(was); }
    }

    static void PartsFlowOn(int port) {
        var hg = new FakeGame("sp-host"); var ag = new FakeGame("sp-a");
        var host = new Session(hg); var a = new Session(ag);
        string keepFolder = TestTemp.New("sp-session");
        a.SaveBaseFolder = keepFolder;
        string kept = Path.Combine(keepFolder, Session.SaveBaseFile);
        host.StartHost(port, "Hosty"); a.Join("127.0.0.1", port, "Alice");
        Until(() => a.Welcomed, 20, host, a);
        string path = Path.Combine(hg.SaveFolder, "Coop 1.zks");
        Func<byte[], int, bool> send = (bytes, stamp) => {
            File.WriteAllBytes(path, bytes); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(stamp));
            ag.Loaded = null; ag.LoadedBytes = null;
            host.SendLatestSave();
            Until(() => ag.Loaded != null && host.SaveNotice.StartsWith("Sent"), 30, host, a);
            Until(() => File.Exists(kept) && host.PartsSends + host.PartsFallbacks > 0 && hg.Logs.Count(l => l.StartsWith("Co-op: save sent to player")) > 0, 3, host, a);
            for (int i = 0; i < 8; i++) { host.Update(0.25f); a.Update(0.25f); TW.Nap(3); }   // the "have" reaches the host
            return ag.LoadedBytes != null && ag.LoadedBytes.SequenceEqual(bytes);
        };

        byte[] one = DeflateZip(Save(2, 8)), two = DeflateZip(Save(12, 18, true)), three = DeflateZip(Save(13, 18, true));
        bool ok1 = send(one, 5);
        Check(ok1 && host.PartsFallbacks == 1 && host.PartsSends == 0 && hg.Logs.Any(l => l.StartsWith("Co-op: save parts: sending the whole save (player " + a.LocalId + " keeps no earlier save")),
            "a new player gets the first save whole, counted as a fallback (" + host.PartsReport() + ")");
        Check(File.Exists(kept) && File.ReadAllBytes(kept).SequenceEqual(one), "the joined copy keeps a copy of it in its session folder");
        Check(TestBot.SavePartsAction(new[] { "save-delta", "whole" }, host).StartsWith("ok: host: 0 sent as parts, 1 whole") && TestBot.SavePartsAction(new[] { "save-delta", "parts" }, a).StartsWith("fail: no save came as parts"),
            "bot 'save-delta whole' on the host passes, 'parts' on the joined copy fails before any (" + TestBot.SavePartsAction(new[] { "save-delta" }, a) + ")");

        int before = hg.Logs.Count;
        bool ok2 = send(two, 10);
        string partsLine = hg.Logs.Skip(before).FirstOrDefault(l => l.StartsWith("Co-op: save parts: sending only the changed parts"));
        Check(ok2 && host.PartsSends == 1 && partsLine != null && a.PartsRebuilt == 1 && a.LastReceivedAsParts, "the next save goes as changed parts and the joined copy loads exactly the host's file (" + partsLine + ")");
        Check(host.PartsBytesSaved > 0 && host.PartsBytesSent == one.Length + (two.Length - host.PartsBytesSaved) && ag.Logs.Any(l => l.StartsWith("Co-op: save parts: the host's save (") && l.Contains("rebuilt from")),
            "counters: bytes sent and saved; the joined copy says it rebuilt the save (" + host.PartsReport() + ")");
        Check(File.ReadAllBytes(kept).SequenceEqual(two) && File.ReadAllBytes(Path.Combine(ag.SaveFolder, Session.ReceivedSaveFile)).SequenceEqual(two), "the rebuilt save is stored under the usual name and becomes the kept copy");
        Check(TestBot.SavePartsAction(new[] { "save-delta", "parts" }, host).StartsWith("ok: host: 1 sent as parts") && TestBot.SavePartsAction(new[] { "save-delta", "parts" }, a).StartsWith("ok: joined: 1 rebuilt"),
            "bot 'save-delta parts' passes on both copies");
        Check(a.DecideStore.Epoch == host.DecideHost.Epoch && a.DecideStore.PendingEpoch < 0, "#454: the epoch announced with the save is taken over when the rebuilt save loads (host " + host.DecideHost.Epoch + ", joined " + a.DecideStore.Epoch + ")");

        // the kept copy is damaged on disk: the parts are refused, the host sends that save whole, the joined copy loads it
        byte[] bad = File.ReadAllBytes(kept); bad[bad.Length / 2] ^= 0x21; File.WriteAllBytes(kept, bad);
        before = hg.Logs.Count; int agBefore = ag.Logs.Count;
        ag.Loaded = null; ag.LoadedBytes = null;
        File.WriteAllBytes(path, three); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(15));
        host.SendLatestSave();
        Until(() => ag.LoadedBytes != null && host.SaveNotice.StartsWith("Sent"), 40, host, a);
        for (int i = 0; i < 8; i++) { host.Update(0.25f); a.Update(0.25f); TW.Nap(3); }
        string miss = ag.Logs.Skip(agBefore).FirstOrDefault(l => l.StartsWith("Co-op: save parts: the host's save came as changed parts but could not be rebuilt"));
        Check(miss != null && a.PartsRebuildMisses == 1 && host.PartsMisses == 1 && ag.Loads == 3 && ag.LoadedBytes != null && ag.LoadedBytes.SequenceEqual(three),
            "a damaged kept copy: the parts are refused (" + miss + "), the joined copy never loads them, and the whole save follows and loads (" + host.PartsReport() + ")");
        Check(hg.Logs.Skip(before).Any(l => l.StartsWith("Co-op: save parts: player " + a.LocalId + " could not rebuild")) && !a.LastReceivedAsParts && File.ReadAllBytes(kept).SequenceEqual(three), "the host says so by player id, and the whole save becomes the kept copy");
        Check(a.DecideStore.Epoch == host.DecideHost.Epoch, "#454: the whole save's own epoch is taken over (host " + host.DecideHost.Epoch + ", joined " + a.DecideStore.Epoch + ")");

        // a joined copy that says it keeps another save than the one sent: the host sends whole
        a.SendGame(Session.PartsHaveTopic, new Dictionary<string, string> { { "sha", new string('0', 64) } });
        for (int i = 0; i < 8; i++) { host.Update(0.25f); a.Update(0.25f); TW.Nap(3); }
        int fb = host.PartsFallbacks;
        Check(send(one, 17) && host.PartsFallbacks == fb + 1 && host.LastPartsNote.Contains("keeps no earlier save"), "a kept save the host did not send (hash differs): the save goes whole (" + host.LastPartsNote + "; mutation twin savedelta_have_unchecked)");

        // the next one goes as parts again
        Check(send(two, 20) && host.PartsSends == 3 && host.PartsFallbacks == 3, "after the whole save, parts again (" + host.PartsReport() + ")");

        // a player who drops and comes back: the kept copy is removed on the joined copy, the host forgets, the save is whole
        int fallbacks = host.PartsFallbacks;
        a.DropConnectionForTest();
        Until(() => host.Players.Count == 1, 20, host, a);
        Until(() => a.Welcomed && host.Players.Count == 2, 30, host, a);
        Check(!File.Exists(kept), "a reconnect removes the joined copy's kept save");
        Check(send(three, 25) && host.PartsFallbacks == fallbacks + 1 && host.PartsSends == 3, "after a reconnect the save goes whole (" + host.LastPartsNote + ")");

        // the switch off on the joined copy: it takes its kept copy back and the host sends whole
        SetSwitch(false);
        // both share one process's switches: turn it off for the "have" only, then on for the host again
        byte[] four = DeflateZip(Save(14, 18, true));
        File.WriteAllBytes(path, four); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(30));
        ag.Loaded = null; host.SendLatestSave();
        Until(() => ag.Loaded != null && host.SaveNotice.StartsWith("Sent"), 30, host, a);
        for (int i = 0; i < 8; i++) { host.Update(0.25f); a.Update(0.25f); TW.Nap(3); }
        SetSwitch(true);
        fallbacks = host.PartsFallbacks;
        Check(!File.Exists(kept) && send(two, 35) && host.PartsFallbacks == fallbacks + 1 && host.LastPartsNote.Contains("keeps no earlier save"), "with the switch off the joined copy keeps no copy and says so; the host then sends whole (" + host.LastPartsNote + ")");
        Check(!hg.Logs.Concat(ag.Logs).Any(l => l.Contains("save parts") && (l.Contains("Alice") || l.Contains("Hosty") || l.Contains("Coop 1") || l.Contains(keepFolder))), "no player names, save names or folders in the parts lines (#79)");

        a.Stop();
        Check(!File.Exists(kept) && !File.Exists(kept + ".tmp"), "leaving the session removes the kept copy");
        host.Stop();
        Check(host.PartsSends == 0 && host.LastPartsNote == "", "after the session the host's counters are cleared");
    }

    /// <summary>The game layer gives the joined copy its session folder.</summary>
    static void Wiring() {
        string root = Directory.GetCurrentDirectory();
        while (root != null && !File.Exists(Path.Combine(root, "AGENTS.md"))) root = Path.GetDirectoryName(root);
        if (root == null) { Check(false, "no repository folder (AGENTS.md) above the current folder"); return; }
        string main = File.ReadAllText(Path.Combine(root, "src/Main.cs"));
        Check(main.Contains("_session.SaveBaseFolder = System.IO.Path.Combine(modEntry.Path, \"session\")"), "Main sets the kept copy's folder to the mod's session folder");
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using KingmakerCoop;

/// <summary>Issue #25 step 1: the save handoff measured by zip entry (SaveDelta) and the host's log line. TCP port 12963.</summary>
static class SaveDeltaTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[savedelta] " + what); if (!ok) failed++; }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); Thread.Sleep(3); } }

    public static int Run() {
        foreach (Action step in new Action[] { Parser, Parts, () => Flow(12963) }) {
            try { step(); }
            catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        }
        Console.WriteLine(failed == 0 ? "SAVEDELTA PASSED" : "SAVEDELTA: " + failed + " FAILED");
        return failed;
    }

    static byte[] Bytes(string s) { return Encoding.UTF8.GetBytes(s); }
    static byte[] Filler(int n, int seed) { var b = new byte[n]; new Random(seed).NextBytes(b); return b; }

    /// <summary>A zip as the game writes it (deflated entries, as DotNetZip does by default), with options to break it.</summary>
    static byte[] DeflateZip(IList<KeyValuePair<string, byte[]>> entries, string comment = "", ushort flags = 0x0800, bool zip64 = false, byte[] prefix = null) {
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
}

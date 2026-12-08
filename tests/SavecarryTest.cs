// Thread "savecarry": kept host saves outlive the session; the host remembers the directories of the saves it sent.
// A reconnect, a restarted game or a restarted host gets parts, not the whole save. TCP ports 13463, 13464.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class SavecarryTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[savecarry] " + what); if (!ok) failed++; }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }

    public static int Run()
    {
        failed = 0;
        var parts = FeatureSwitches.Find(FeatureSwitches.SaveParts); var carry = FeatureSwitches.Find(FeatureSwitches.SaveCarry);
        bool wasParts = parts.On, wasCarry = carry.On;
        parts.On = true; carry.On = true;
        try
        {
            foreach (Action step in new Action[] { Disk, Store, () => Flow(13463), () => Stranger(13464) })
            {
                try { step(); }
                catch (Exception ex) { Check(false, "unexpected exception " + ex); }
            }
        }
        finally { parts.On = wasParts; carry.On = wasCarry; }
        Console.WriteLine(failed == 0 ? "SAVECARRY PASSED" : "SAVECARRY: " + failed + " FAILED");
        return failed;
    }

    static byte[] Sha(int n) { return SaveDelta.Sha256(new[] { (byte)n }); }

    static void Disk()
    {
        string folder = TestTemp.New("carry-disk");
        var a = new byte[] { 1 }; var b = new byte[] { 2 }; var c = new byte[] { 3 }; var d = new byte[] { 4 };
        var kept = Savebases.Push(folder, Session.SaveBaseFile, a, SaveDelta.Sha256(a), new List<byte[]>());
        kept = Savebases.Push(folder, Session.SaveBaseFile, b, SaveDelta.Sha256(b), kept);
        Savecarry.Carry(folder, Session.SaveBaseFile, kept);
        Check(!File.Exists(Path.Combine(folder, Session.SaveBaseFile)) && Directory.GetFiles(folder).Length == 2, "at the session's end every kept save is named by its hash; none is removed");
        File.SetLastWriteTimeUtc(Path.Combine(folder, "kept-host-save-" + SaveDelta.Hex(SaveDelta.Sha256(a)) + ".bin"), DateTime.UtcNow.AddHours(-1));
        var back = Savecarry.Load(folder, Session.SaveBaseFile);
        Check(back.Count == 2 && back[0].SequenceEqual(SaveDelta.Sha256(b)) && File.ReadAllBytes(Path.Combine(folder, Session.SaveBaseFile)).SequenceEqual(b), "at the next join they are found, newest first, the newest under its usual name");
        File.WriteAllBytes(Path.Combine(folder, "kept-host-save-" + SaveDelta.Hex(SaveDelta.Sha256(c)) + ".bin"), c);
        File.WriteAllBytes(Path.Combine(folder, "kept-host-save-" + SaveDelta.Hex(SaveDelta.Sha256(d)) + ".bin"), d);
        File.WriteAllBytes(Path.Combine(folder, "kept-host-save-nothex.bin"), d);
        Savecarry.Carry(folder, Session.SaveBaseFile, back);
        back = Savecarry.Load(folder, Session.SaveBaseFile);
        Check(back.Count == Savebases.Keep && Directory.GetFiles(folder).Length == Savebases.Keep, "at most " + Savebases.Keep + " are carried; older ones and badly named files are removed (" + Directory.GetFiles(folder).Length + " files)");
        Savecarry.Carry(folder, Session.SaveBaseFile, new List<byte[]>());
        Check(!File.Exists(Path.Combine(folder, Session.SaveBaseFile)), "a newest save whose hash is not known is not carried");
        Check(Savecarry.KeptFact(new List<byte[]> { Sha(1), Sha(2) }) == ";kept=" + SaveDelta.Hex(Sha(1)) + "," + SaveDelta.Hex(Sha(2)) && Savecarry.KeptFact(new List<byte[]>()) == "", "the Hello names the carried saves, newest first");
        Check(JoinCheck.Decode("os=x;sw=a" + Savecarry.KeptFact(new List<byte[]> { Sha(1), Sha(2), Sha(3) }))["kept"].Length == 3 * 64 + 2, "three hashes fit the Hello's join facts");
    }

    static void Store()
    {
        var s = new SentDirs();
        for (int i = 0; i < SentDirs.Max + 2; i++) s.Add(Sha(i), new List<ZipEntryInfo> { new ZipEntryInfo { Name = "area" + i + ".json", Crc = (uint)i, Compressed = 10 + i, Size = 100 + i, Method = 8 } });
        int age;
        Check(s.Count == SentDirs.Max && s.Find(SaveDelta.Hex(Sha(0)), out age) == null && s.Find(SaveDelta.Hex(Sha(SentDirs.Max + 1)), out age) != null && age == 0, "the host keeps the directories of its last " + SentDirs.Max + " saves");
        string path = Path.Combine(TestTemp.New("carry-store"), "sent-save-dirs.bin");
        s.Save(path);
        var back = SentDirs.Load(path);
        var dir = back.Find(SaveDelta.Hex(Sha(5)), out age);
        Check(dir != null && dir.Count == 1 && dir[0].Name == "area5.json" && dir[0].Crc == 5 && dir[0].Compressed == 15 && dir[0].Size == 105 && age == 4, "they are read back from the file the same");
        File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
        Check(SentDirs.Load(path).Count == 0 && SentDirs.Load(null).Count == 0, "a damaged or missing file is an empty store");
    }

    sealed class Copy { public FakeGame Game; public Session Session; }

    /// <summary>Sends a new save to every joined copy; true when each loaded it byte for byte.</summary>
    static bool Send(Session host, FakeGame hg, Copy[] joined, ref int seed, Session[] all)
    {
        string path = Path.Combine(hg.SaveFolder, "Coop 1.zks");
        byte[] bytes = SaveDeltaTest.DeflateZip(Save(++seed));
        File.WriteAllBytes(path, bytes); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(seed * 5));
        foreach (var c in joined) { c.Game.Loaded = null; c.Game.LoadedBytes = null; }
        host.SendLatestSave();
        Until(() => joined.All(c => c.Game.LoadedBytes != null) && host.SaveNotice.StartsWith("Sent"), 30, all);
        for (int k = 0; k < 10; k++) { foreach (var s in all) s.Update(0.25f); TW.Nap(3); }
        return joined.All(c => c.Game.LoadedBytes != null && c.Game.LoadedBytes.SequenceEqual(bytes));
    }

    static Copy Joined(string folder, string tag, int port, Session host)
    {
        var c = new Copy { Game = new FakeGame(tag) };
        c.Session = new Session(c.Game) { SaveBaseFolder = folder };
        c.Session.Join("127.0.0.1", port, "P");
        Until(() => c.Session.Welcomed, 20, host, c.Session);
        return c;
    }

    /// <summary>Join, two saves; the joined copy's game restarts and joins again; then the host restarts too.</summary>
    static void Flow(int port)
    {
        string keep = TestTemp.New("carry-keep"), dirs = Path.Combine(TestTemp.New("carry-host"), "sent-save-dirs.bin");
        var hg = new FakeGame("carry-host");
        var host = new Session(hg) { SentDirsFile = dirs };
        host.StartHost(port, "Hosty");
        var a = Joined(keep, "carry-a", port, host);
        int seed = 0;
        Check(Send(host, hg, new[] { a }, ref seed, new[] { host, a.Session }) && host.LastPartsNote.StartsWith("whole"), "first join: the save goes whole (" + host.LastPartsNote + ")");
        Check(Send(host, hg, new[] { a }, ref seed, new[] { host, a.Session }) && host.LastPartsNote.StartsWith("parts"), "the next as parts, as before");
        a.Session.Stop();
        Check(Directory.GetFiles(keep).Length == 2, "leaving keeps the two host saves on disk (" + Directory.GetFiles(keep).Length + ")");
        Until(() => host.Players.Count == 1, 10, host);

        var a2 = Joined(keep, "carry-a2", port, host);   // the game restarted: a new session on the same folder
        Check(a2.Session.CarriedIn == 2, "joining again, the copy offers the two saves it kept");
        Check(Send(host, hg, new[] { a2 }, ref seed, new[] { host, a2.Session }) && host.LastPartsNote.StartsWith("parts"), "the first save after joining again goes as parts against a carried save (" + host.LastPartsNote + ")");
        a2.Session.Stop();
        host.Stop();
        Until(() => false, 1, host);

        var hg2 = new FakeGame("carry-host2");
        var host2 = new Session(hg2) { SentDirsFile = dirs };
        host2.StartHost(port, "Hosty");
        var a3 = Joined(keep, "carry-a3", port, host2);
        Check(Send(host2, hg2, new[] { a3 }, ref seed, new[] { host2, a3.Session }) && host2.LastPartsNote.StartsWith("parts"), "a restarted host still knows the saves it sent: parts (" + host2.LastPartsNote + ")");
        var off = FeatureSwitches.Find(FeatureSwitches.SaveCarry);
        off.On = false;
        a3.Session.Stop();
        Check(Directory.GetFiles(keep).Length == 0, "switch off: leaving removes the kept saves, as before");
        off.On = true;
        host2.Stop();
    }

    /// <summary>Saves kept from another host's game are offered but not used: the first save goes whole.</summary>
    static void Stranger(int port)
    {
        string keep = TestTemp.New("carry-stranger");
        var other = new byte[] { 9, 9, 9 };
        Savecarry.Carry(keep, Session.SaveBaseFile, Savebases.Push(keep, Session.SaveBaseFile, other, SaveDelta.Sha256(other), new List<byte[]>()));
        var hg = new FakeGame("carry-sh");
        var host = new Session(hg) { SentDirsFile = Path.Combine(TestTemp.New("carry-sh-dirs"), "d.bin") };
        host.StartHost(port, "Hosty");
        var a = Joined(keep, "carry-sa", port, host);
        int seed = 40;
        Check(a.Session.CarriedIn == 1 && Send(host, hg, new[] { a }, ref seed, new[] { host, a.Session }) && host.LastPartsNote.StartsWith("whole") && host.PartsMisses == 0, "a kept save this host never sent is not used: whole, no miss (" + host.LastPartsNote + ")");
        a.Session.Stop(); host.Stop();
    }

    static List<KeyValuePair<string, byte[]>> Save(int seed)
    {
        var e = new List<KeyValuePair<string, byte[]>>();
        e.Add(new KeyValuePair<string, byte[]>("header.json", SaveDeltaTest.Filler(300, seed)));
        e.Add(new KeyValuePair<string, byte[]>("player.json", SaveDeltaTest.Filler(4000, 1000 + seed)));
        for (int i = 0; i < 6; i++) e.Add(new KeyValuePair<string, byte[]>("area" + i + ".json", SaveDeltaTest.Filler(20000, 50 + i)));
        return e;
    }
}

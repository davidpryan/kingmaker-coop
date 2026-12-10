// Issue #396: taking turns at hosting. The host's hand-over at the end of a session (save + who controls whom), the
// kept file on the joined copy, and the round trip: the joined player hosts from it and the old host gets its
// characters back. No ports (ManyHost, tests/LifeTest.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class HostturnsTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[hostturns] " + what); if (!ok) failed++; }

    sealed class Copy
    {
        public readonly RecoverFakeGame G;
        public readonly string Folder;   // the mod's folder (party-<campaign>.txt)
        public readonly string Key, Name;
        public Session S;
        public Copy(string tag, string key, string name)
        {
            G = new RecoverFakeGame("ht-" + tag);
            Folder = Path.Combine(TestTemp.New("hostturns"), tag + "-mod");
            Directory.CreateDirectory(Folder);
            Key = key; Name = name;
        }
        public Session New() { S = new Session(G) { AutoSendSaves = false, ReadySaveMinutes = 0, PartyMemoryFolder = Folder, CampaignId = () => "camp-1", PlayerKey = Key }; return S; }
    }

    static ManyHost Host(Copy c) { var hub = new ManyHost(); c.New().StartHost(hub, c.Name, "hosting"); return hub; }
    static void Join(Copy c, ManyHost hub) { c.New().Join(hub.Connect(), c.Name, "joining"); }
    static void Step(double seconds, params Copy[] all) { for (double e = 0; e < seconds; e += 0.05) foreach (Copy c in all) c.S.Update(0.05f); }
    static bool Until(Func<bool> done, double seconds, params Copy[] all) { for (double e = 0; e < seconds && !done(); e += 0.25) Step(0.25, all); return done(); }

    public static int Run()
    {
        failed = 0;
        bool was = FeatureSwitches.On(FeatureSwitches.HostTurns);
        try { Rules(); Copying(); RoundTrip("steam-a", "steam-b"); RoundTrip("", ""); OneAccount(); ClientSwitchOff(); NoQuietMoment(); HostSwitchOff(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.HostTurns, was); }
        Console.WriteLine(failed == 0 ? "HOSTTURNS PASSED" : "HOSTTURNS " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        var at = new DateTime(2026, 12, 2, 21, 5, 0);
        string first = Hostturns.KeptFileName(at, n => false);
        string second = Hostturns.KeptFileName(at, n => n == first);
        Check(first == "Coop handed over 2026-12-02 21-05.zks" && second == "Coop handed over 2026-12-02 21-05 (2).zks", "the kept file's name says what it is and when, and never takes a name in use (" + first + ", " + second + ")");
        Check(Hostturns.IsKeptFileName(first) && Hostturns.IsKeptFileName(second) && !Hostturns.IsKeptFileName(Session.ReceivedSaveFile) && !Hostturns.IsKeptFileName("Manual_3_Coop_sync_2.zks"),
            "a kept file is told apart from the received save and the mod's own co-op saves");
        Check(!CoopSaveRules.IsOwnFileName(first) && first != Session.ReceivedSaveFile, "the mod's clean-up of its co-op saves can never pick a kept file, and the next received save does not replace it");

        var others = new Dictionary<string, List<string>> { { "b|", new List<string> { "u-amiri" } }, { "gone|", new List<string> { "u-valerie" } } };
        Dictionary<string, List<string>> map = Hostturns.WithHost(others, "a|", new[] { "u-main", "u-linzi", "u-valerie" });
        Check(map["a|"].OrderBy(u => u).SequenceEqual(new[] { "u-linzi", "u-main" }) && map["b|"].SequenceEqual(new[] { "u-amiri" }) && map["gone|"].SequenceEqual(new[] { "u-valerie" }),
            "the host's own line has what it controls, except a character a player who left still has a claim on");
        Check(Hostturns.WithHost(others, "", new[] { "u-main" }).Count == 2 && !Hostturns.WithHost(null, "a|", new string[0]).ContainsKey("a|"), "no host key or nothing controlled: no host line");

        string campaign, memory, host;
        Check(Hostturns.ReadEnd(Hostturns.EndValues("camp-1", "x\ty\n", "Ann", "s.zks"), out campaign, out memory, out host) && campaign == "camp-1" && memory == "x\ty\n" && host == "Ann"
            && !Hostturns.ReadEnd(Hostturns.EndValues("", "m", "Ann", "s"), out campaign, out memory, out host) && !Hostturns.ReadEnd(null, out campaign, out memory, out host),
            "the end message's values read back; without a campaign id nothing is stored by them");
        string line = Hostturns.HostDoneLine("Auto_1.zks", new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("Ben", "K.zks"), new KeyValuePair<string, string>("Cid", ""), new KeyValuePair<string, string>("Dee", null), new KeyValuePair<string, string>("Eve", "!") });
        Check(line.Contains("Ben kept it as 'K.zks'") && line.Contains("Cid has it only as the received save") && line.Contains("Dee did not answer") && line.Contains("Eve could not store it"), "the host's line says what each player did with the save");
    }

    static void Copying()
    {
        string dir = TestTemp.New("hostturns-copy");
        Directory.CreateDirectory(dir);
        string src = Path.Combine(dir, "src.zks"), dst = Path.Combine(dir, "dst.zks");
        File.WriteAllBytes(src, Enumerable.Range(0, 200000).Select(i => (byte)i).ToArray());
        SafeFile.Copy(src, dst);
        Check(File.ReadAllBytes(dst).SequenceEqual(File.ReadAllBytes(src)) && !File.Exists(SafeFile.TempPath(dst)), "a save is copied whole, with no temporary file left");
        bool threw = false;
        try { SafeFile.Copy(src, dst); } catch (IOException) { threw = true; }
        Check(threw && File.ReadAllBytes(dst).Length == 200000, "an existing file is never written over");
        string cut = Path.Combine(dir, "cut.zks");
        Func<string, Stream> open = SafeFile.Open;
        SafeFile.Open = p => new Short(new FileStream(p, FileMode.Create, FileAccess.Write), 1000);
        threw = false;
        try { SafeFile.Copy(src, cut); } catch (IOException) { threw = true; }
        finally { SafeFile.Open = open; }
        Check(threw && !File.Exists(cut) && !File.Exists(SafeFile.TempPath(cut)), "a copy cut short (a full disk) leaves nothing behind and is reported");
    }

    /// <summary>A file that takes only so many bytes and silently drops the rest (the length check must catch it).</summary>
    sealed class Short : Stream
    {
        readonly Stream _inner; long _room;
        public Short(Stream inner, long room) { _inner = inner; _room = room; }
        public override void Write(byte[] buffer, int offset, int count) { int n = (int)Math.Min(count, Math.Max(0, _room)); _inner.Write(buffer, offset, n); _room -= n; }
        public override void Flush() { _inner.Flush(); }
        protected override void Dispose(bool disposing) { if (disposing) _inner.Dispose(); base.Dispose(disposing); }
        public override bool CanRead { get { return false; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return true; } }
        public override long Length { get { return _inner.Length; } }
        public override long Position { get { return _inner.Position; } set { } }
        public override int Read(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
    }

    static string[] KeptFiles(Copy c) { return Directory.GetFiles(c.G.SaveFolder, Hostturns.FilePrefix + "*.zks").Select(Path.GetFileName).ToArray(); }

    /// <summary>Ann hosts, Ben has Amiri; Ann ends with a hand-over; Ben hosts from the kept save and Ann joins.</summary>
    static void RoundTrip(string keyA, string keyB)
    {
        string how = keyA == "" ? " (no Steam: by name)" : " (by Steam id)";
        FeatureSwitches.Set(FeatureSwitches.HostTurns, true);
        var a = new Copy("a" + keyA, keyA, "Ann"); var b = new Copy("b" + keyB, keyB, "Ben");
        a.G.NextSave = Enumerable.Range(0, 70000).Select(i => (byte)(i * 7)).ToArray();
        ManyHost hub = Host(a); Join(b, hub);
        Until(() => b.S.Welcomed, 10, a, b); Step(1, a, b);
        a.S.Assign("u-amiri", b.S.LocalId); Step(3, a, b);
        Check(a.S.CanHandOver && a.S.OwnerOf("u-amiri") == b.S.LocalId, "the hand-over is offered while someone is joined" + how);

        a.S.EndAndHandOver();
        Check(a.S.HandingOver && a.S.Mode == SessionMode.Host && !a.S.CanHandOver, "the session goes on until the save is handed over" + how);
        bool ended = Until(() => a.S.Mode == SessionMode.Offline, 120, a, b);
        Step(1, a, b);
        Check(ended && b.S.Mode == SessionMode.Offline && a.G.SavesStarted == 1, "the host saved once more, then the session ended for both" + how + " (saves " + a.G.SavesStarted + ", " + a.S.Mode + "/" + b.S.Mode + ")");
        string[] kept = KeptFiles(b);
        Check(kept.Length == 1 && File.ReadAllBytes(Path.Combine(b.G.SaveFolder, kept[0])).SequenceEqual(a.G.NextSave) && b.S.TurnKeptPath == Path.Combine(b.G.SaveFolder, kept[0]),
            "the joined copy keeps the host's new save whole in its own saves folder under a co-op name (" + string.Join(",", kept) + ")" + how);
        Check(b.G.Loaded == null, "the hand-over save is not loaded on the joined copy (it is in step already)" + how);
        Check(b.S.TurnNotice.Contains(kept.FirstOrDefault() ?? "?") && b.S.TurnNotice.Contains("To host next time") && b.S.TurnNotice.Contains("Ann"), "player 2's line says where the save went and how to host next time: " + b.S.TurnNotice);
        Check(a.S.TurnNotice.Contains("Ben kept it as '" + kept.FirstOrDefault() + "'") && a.S.TurnSaveName == "Auto_1.zks", "the host's line says who kept it: " + a.S.TurnNotice);
        string memFile = Path.Combine(b.Folder, "party-camp-1.txt");
        Dictionary<string, List<string>> mem = File.Exists(memFile) ? PartyMemory.Parse(File.ReadAllText(memFile)) : new Dictionary<string, List<string>>();
        string idA = keyA == "" ? "|Ann" : keyA + "|", idB = keyB == "" ? "|Ben" : keyB + "|";
        Check(b.S.TurnMemoryStored && mem.ContainsKey(idA) && mem[idA].OrderBy(u => u).SequenceEqual(FakeGame.FullParty.Select(p => p[0]).Where(u => u != "u-amiri").OrderBy(u => u)) && mem.ContainsKey(idB) && mem[idB].SequenceEqual(new[] { "u-amiri" }),
            "who controls whom went with it, the old host's own characters included" + how + " (" + (File.Exists(memFile) ? File.ReadAllText(memFile).Replace("\n", "; ").Replace("\t", "=") : "no file") + ")");

        // the turn: Ben hosts (from the kept save), Ann joins
        b.G.LoadedSavePath = b.S.TurnKeptPath;
        ManyHost hub2 = Host(b); Step(3, b);
        Join(a, hub2);
        Until(() => a.S.Welcomed, 10, a, b); Step(3, a, b);
        Check(b.S.OwnerOf("u-main") == a.S.LocalId && b.S.OwnerOf("u-linzi") == a.S.LocalId && b.S.OwnerOf("u-amiri") == Session.HostId && a.S.OwnerOf("u-main") == a.S.LocalId,
            "roles swapped: the old host gets back what it controlled, the new host keeps its own" + how + " (" + b.S.OwnerOf("u-main") + "," + b.S.OwnerOf("u-linzi") + "," + b.S.OwnerOf("u-amiri") + ")");
        b.S.Stop(); a.S.Stop();
    }

    /// <summary>Run A on 0.9.4: both test copies on one Steam account. The bot's turn steps skip with the reason.</summary>
    static void OneAccount()
    {
        FeatureSwitches.Set(FeatureSwitches.HostTurns, true);
        var a = new Copy("one-a", "steam-same", "Host bot"); var b = new Copy("one-b", "steam-same", "Client bot");
        ManyHost hub = Host(a); Join(b, hub);
        Until(() => b.S.Welcomed, 10, a, b); Step(1, a, b);
        Check(a.S.SharedAccountWith() == "Client bot" && b.S.SharedAccountWith() == null, "the host sees a joined player on its own account (" + a.S.SharedAccountWith() + ")");
        Check(a.S.TurnCheckReport().StartsWith("skip: the host and Client bot share one account") && a.S.TurnOwnersCheck().StartsWith("skip: the host and Client bot share one account"),
            "turn-check and turn-owners skip with the reason instead of failing on one merged line");
        Check(a.G.Logs.Count(l => l.Contains("share one account")) == 1, "the host's log says so once");
        Check(a.S.BotMemoryFile(1).StartsWith("skip: the host and Client bot share one account"), "memory-file skips with the reason: the joined player's line is the host's own (PC run q886, partymemory)");
        a.S.Stop(); b.S.Stop();

        var c = new Copy("two-a", "steam-a", "Ann"); var d = new Copy("two-b", "steam-b", "Ben");
        hub = Host(c); Join(d, hub);
        Until(() => d.S.Welcomed, 10, c, d); Step(1, c, d);
        Check(c.S.SharedAccountWith() == null, "two accounts: nothing shared");
        c.S.Stop(); d.S.Stop();
    }

    static void ClientSwitchOff()
    {
        FeatureSwitches.Set(FeatureSwitches.HostTurns, true);
        var a = new Copy("a-off", "k-a", "Ann"); var b = new Copy("b-off", "k-b", "Ben");
        ManyHost hub = Host(a); Join(b, hub);
        Until(() => b.S.Welcomed, 10, a, b); Step(1, a, b);
        a.S.EndAndHandOver();
        Step(0.1, a);   // the end message is out with the host's switch on; the joined copy's is off from here
        FeatureSwitches.Set(FeatureSwitches.HostTurns, false);
        bool ended = Until(() => a.S.Mode == SessionMode.Offline, 120, a, b);
        FeatureSwitches.Set(FeatureSwitches.HostTurns, true);
        Check(ended && KeptFiles(b).Length == 0 && File.Exists(Path.Combine(b.G.SaveFolder, Session.ReceivedSaveFile)) && !File.Exists(Path.Combine(b.Folder, "party-camp-1.txt")),
            "switched off on the joined copy: nothing is written beyond the received save");
        Check(b.S.TurnNotice.Contains(Session.ReceivedSaveFile) && b.S.TurnNotice.Contains("Taking turns at hosting") && a.S.TurnNotice.Contains("Ben has it only as the received save"),
            "both lines say so: " + b.S.TurnNotice + " / " + a.S.TurnNotice);
    }

    static void NoQuietMoment()
    {
        FeatureSwitches.Set(FeatureSwitches.HostTurns, true);
        var a = new Copy("a-busy", "k-a", "Ann"); var b = new Copy("b-busy", "k-b", "Ben");
        ManyHost hub = Host(a); Join(b, hub);
        Until(() => b.S.Welcomed, 10, a, b); Step(1, a, b);
        a.G.CanSave = false;
        byte[] older = { 4, 4, 4, 4 };
        File.WriteAllBytes(Path.Combine(a.G.SaveFolder, "older.zks"), older);
        a.S.EndAndHandOver();
        bool ended = Until(() => a.S.Mode == SessionMode.Offline, 120, a, b);
        string[] kept = KeptFiles(b);
        Check(ended && a.G.SavesStarted == 0 && kept.Length == 1 && File.ReadAllBytes(Path.Combine(b.G.SaveFolder, kept[0])).SequenceEqual(older) && a.G.Logs.Any(l => l.Contains("the game will not save now")),
            "the game will not save (a fight): the newest existing save is handed over instead, and the log says why");
    }

    static void HostSwitchOff()
    {
        FeatureSwitches.Set(FeatureSwitches.HostTurns, false);
        var a = new Copy("a-hoff", "k-a", "Ann"); var b = new Copy("b-hoff", "k-b", "Ben");
        ManyHost hub = Host(a); Join(b, hub);
        Until(() => b.S.Welcomed, 10, a, b); Step(1, a, b);
        Check(!a.S.CanHandOver, "switched off on the host: no hand-over offered");
        a.S.EndAndHandOver(); Step(2, a, b);
        Check(a.S.Mode == SessionMode.Offline && a.G.SavesStarted == 0 && !File.Exists(Path.Combine(b.G.SaveFolder, Session.ReceivedSaveFile)) && b.S.TurnNotice == "",
            "and ending is plain 'Stop hosting': no save made or sent");
        FeatureSwitches.Set(FeatureSwitches.HostTurns, true);
    }
}

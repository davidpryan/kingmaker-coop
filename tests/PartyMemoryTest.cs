// Issue #21: who controls which character is remembered per campaign across host restarts. No ports (ManyHost, tests/LifeTest.cs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class PartyMemoryTest
{
    static int failed;
    /// <summary>The schema line every party file starts with since thread "savecompat" (no mod version in the tests).</summary>
    static readonly string H = Savecompat.Header(Savecompat.ModVersion);
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[partymemory] " + what); if (!ok) failed++; }

    sealed class Rig
    {
        public readonly RecoverFakeGame HG = new RecoverFakeGame("pm-host");
        public Session H; public ManyHost Hub;
        public readonly List<Session> All = new List<Session>();
        public string Folder, Campaign = "camp-1";
        public Rig(string folder) { Folder = folder; Host(); }
        public void Host()
        {
            H = new Session(HG) { AutoSendSaves = false, ReadySaveMinutes = 0, PartyMemoryFolder = Folder, CampaignId = () => Campaign };
            Hub = new ManyHost();
            H.StartHost(Hub, "H", "hosting"); All.Add(H);
        }
        public Session Client(string name, string key)
        {
            var s = new Session(new RecoverFakeGame("pm-" + name)) { PlayerKey = key };
            s.Join(Hub.Connect(), name, "joining");
            All.Add(s);
            return s;
        }
        public void Step(double seconds) { for (double e = 0; e < seconds; e += 0.05) foreach (Session s in All) s.Update(0.05f); }
        public bool Until(Func<bool> done, double seconds) { for (double e = 0; e < seconds && !done(); e += 0.25) Step(0.25); return done(); }
        public void StopAll() { foreach (Session s in All) s.Stop(); All.Clear(); }
    }

    public static int Run()
    {
        failed = 0;
        try { Format(); Flow(); CampaignSwitch(); SafeFiles(); Renamed(); SameNameNoKey(); Layouts(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "PARTYMEMORY PASSED" : "PARTYMEMORY " + failed + " FAILED");
        return failed;
    }

    static void Format()
    {
        var map = new Dictionary<string, List<string>> { { "765|", new List<string> { "u-b", "u-a", "u-a" } }, { "|Tab\there, 100%\nline", new List<string> { "u,1", "u%2" } }, { "|Nobody", new List<string>() } };
        string text = PartyMemory.Format(map);
        Dictionary<string, List<string>> back = PartyMemory.Parse(text);
        Check(back.Count == 2 && back["765|"].SequenceEqual(new[] { "u-a", "u-b" }) && back["|Tab\there, 100%\nline"].SequenceEqual(new[] { "u%2", "u,1" }),
            "format and parse round-trip, with tabs, commas, newlines and % in names; a player with no characters is not written (" + back.Count + ")");
        Check(text.Split('\n').Length == 4 && text.StartsWith(H) && PartyMemory.Format(back) == text, "one line per player, and the same content gives the same text");
        var many = new Dictionary<string, List<string>>();
        for (int i = 0; i < 50; i++) many["|P" + i.ToString("00")] = new List<string> { "u" + i };
        Check(PartyMemory.Parse(PartyMemory.Format(many)).Count == PartyMemory.MaxIdentities, "at most " + PartyMemory.MaxIdentities + " players are kept");
        Check(PartyMemory.Parse(null).Count == 0 && PartyMemory.Parse("rubbish\n\tx\nname\t\n\n").Count == 0, "an empty or damaged file reads as nothing");
        Check(PartyMemory.FileName(null) == null && PartyMemory.FileName("") == null && PartyMemory.FileName("a/b\\..:c 1") == "party-a_b____c_1.txt" && PartyMemory.FileName(new string('x', 300)).Length == 6 + 64 + 4,
            "the file name is made from the campaign id only (no path characters, bounded); no id, no file");
    }

    static void Flow()
    {
        string folder = Path.Combine(TestTemp.New("game"), "pm-mod");
        Directory.CreateDirectory(folder);
        var r = new Rig(folder);
        Session c = r.Client("Cleo", "steam-7");
        r.Until(() => c.Welcomed, 10); r.Step(1);
        r.H.Assign("u-amiri", c.LocalId); r.H.Assign("u-linzi", c.LocalId); r.Step(3);
        string file = Path.Combine(folder, "party-camp-1.txt");
        Check(File.Exists(file) && PartyMemory.Parse(File.ReadAllText(file)).Values.Single().SequenceEqual(new[] { "u-amiri", "u-linzi" }), "an assignment is written to the campaign's file within a few seconds");
        r.H.Assign("u-linzi", Session.HostId); r.Step(3);
        Check(PartyMemory.Parse(File.ReadAllText(file)).Values.Single().SequenceEqual(new[] { "u-amiri" }), "taking a character back is written too");

        // the host stops hosting (or restarts its game) and hosts again; the player joins the new session
        r.StopAll(); r.Host(); r.Step(3);
        Check(r.HG.Logs.Any(l => l == "Co-op: remembered characters for 1 player(s) of this campaign"), "hosting again: the file is read and the log says for how many players");
        c = r.Client("Cleo", "steam-7");
        r.Until(() => c.Welcomed, 10); r.Step(2);
        Check(r.H.OwnerOf("u-amiri") == c.LocalId && c.OwnerOf("u-amiri") == c.LocalId && r.H.OwnerOf("u-linzi") == Session.HostId, "the same player in the next session has Amiri again, and not Linzi (owner " + r.H.OwnerOf("u-amiri") + ")");
        Session other = r.Client("Dana", "steam-8");
        r.Until(() => other.Welcomed, 10); r.Step(2);
        Check(r.H.Players.Count == 3 && !r.H.Party.Any(s => r.H.OwnerOf(s.UnitId) == other.LocalId), "another player gets nothing by it");

        // a player who is in before the host's campaign is known (the host was still loading)
        r.StopAll(); r.Campaign = null; r.Host();
        c = r.Client("Cleo", "steam-7");
        r.Until(() => c.Welcomed, 10); r.Step(3);
        bool notYet = r.H.OwnerOf("u-amiri") == Session.HostId;
        r.Campaign = "camp-1"; r.Step(3);
        Check(notYet && r.H.OwnerOf("u-amiri") == c.LocalId, "a player let in before the campaign is known gets their character once it is (" + notYet + ", owner " + r.H.OwnerOf("u-amiri") + ")");

        // another campaign: its own file, nothing carried over; no campaign id: nothing stored
        r.StopAll(); r.Campaign = "camp-2"; r.Host();
        c = r.Client("Cleo", "steam-7");
        r.Until(() => c.Welcomed, 10); r.Step(3);
        Check(r.H.OwnerOf("u-amiri") == Session.HostId && !File.Exists(Path.Combine(folder, "party-camp-2.txt")), "another campaign starts with nothing remembered, and writes no file while nothing is assigned");
        r.H.Assign("u-linzi", c.LocalId); r.Step(3);
        Check(File.Exists(Path.Combine(folder, "party-camp-2.txt")) && PartyMemory.Parse(File.ReadAllText(file)).Values.Single().SequenceEqual(new[] { "u-amiri" }), "its assignments go to its own file; the first campaign's file is untouched");

        // a remembered character that is not in the party now is skipped and stays remembered
        r.StopAll(); r.Campaign = "camp-1";
        File.WriteAllText(file, PartyMemory.Format(new Dictionary<string, List<string>> { { "steam-7|Cleo", new List<string> { "u-amiri", "u-ekundayo" } } }));
        r.Host();
        c = r.Client("Cleo", "steam-7");
        r.Until(() => c.Welcomed, 10); r.Step(3);
        Check(r.H.OwnerOf("u-amiri") == c.LocalId && r.H.OwnerOf("u-ekundayo") == Session.HostId && PartyMemory.Parse(File.ReadAllText(file))["steam-7|"].SequenceEqual(new[] { "u-amiri", "u-ekundayo" }),
            "a remembered character who is not in the party now is not handed out and stays in the file (" + File.ReadAllText(file).Trim() + ")");

        // switched off: neither read nor written
        r.StopAll();
        FeatureSwitches.Set(FeatureSwitches.PartyMemory, false);
        try
        {
            r.Host();
            c = r.Client("Cleo", "steam-7");
            r.Until(() => c.Welcomed, 10); r.Step(3);
            string before = File.ReadAllText(file);
            r.H.Assign("u-main", c.LocalId); r.Step(3);
            Check(r.H.OwnerOf("u-amiri") == Session.HostId && File.ReadAllText(file) == before, "switched off: nothing is given back and the file is left alone");
        }
        finally { FeatureSwitches.Set(FeatureSwitches.PartyMemory, true); }
        r.StopAll();
    }

    /// <summary>A file that takes only so many bytes, then fails as a full disk does.</summary>
    sealed class FullDisk : Stream
    {
        readonly Stream _inner; long _room;
        public FullDisk(Stream inner, long room) { _inner = inner; _room = room; }
        public override void Write(byte[] buffer, int offset, int count)
        {
            int n = (int)Math.Min(count, Math.Max(0, _room));
            _inner.Write(buffer, offset, n); _room -= n;
            if (n < count) throw new IOException("Disk full");
        }
        public override void Flush() { _inner.Flush(); }
        protected override void Dispose(bool disposing) { if (disposing) _inner.Dispose(); base.Dispose(disposing); }
        public override bool CanRead { get { return false; } }
        public override bool CanSeek { get { return false; } }
        public override bool CanWrite { get { return true; } }
        public override long Length { get { return _inner.Length; } }
        public override long Position { get { return _inner.Position; } set { throw new NotSupportedException(); } }
        public override int Read(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
        public override void SetLength(long value) { throw new NotSupportedException(); }
    }

    // #395: the small state files are replaced whole; a write that fails half-way leaves the previous file.
    static void SafeFiles()
    {
        Func<string, Stream> was = SafeFile.Open;
        try
        {
            string dir = TestTemp.New("safefile"); Directory.CreateDirectory(dir);
            string f = Path.Combine(dir, "switches.txt");
            SafeFile.Write(f, "old=on\n");
            Check(File.ReadAllText(f) == "old=on\n" && !File.Exists(f + ".tmp") && SafeFile.Read(f) == "old=on\n", "a new file is written whole, with nothing left beside it");
            SafeFile.Write(f, "new=off\n");
            Check(File.ReadAllText(f) == "new=off\n" && File.Exists(f + ".bak") && File.ReadAllText(f + ".bak") == "old=on\n" && !File.Exists(f + ".tmp"), "a rewrite puts the new text in place and keeps the previous file as .bak");
            SafeFile.Open = p => new FullDisk(SafeFile.DefaultOpen(p), 10);
            bool threw = false;
            try { SafeFile.Write(f, "a much longer text that does not fit on the disk\n"); } catch (IOException) { threw = true; }
            SafeFile.Open = was;
            Check(threw && File.ReadAllText(f) == "new=off\n" && !File.Exists(f + ".tmp"), "the disk fills half-way: the caller hears of it, the previous text is still there, no temporary file is left (" + File.ReadAllText(f).Trim() + ")");
            File.Delete(f); File.WriteAllText(f + ".tmp", "new");
            Check(SafeFile.Exists(f) && SafeFile.Read(f) == "old=on\n", "the file missing beside its temporary file (a swap stopped half-way): its backup is read");
            File.Delete(f + ".tmp");
            Check(!SafeFile.Exists(f) && SafeFile.Read(f) == null, "the file deleted by the player (no temporary file): nothing is read, the backup is not brought back");
            File.Delete(f + ".bak");
            Check(!SafeFile.Exists(f) && SafeFile.Read(f) == null, "neither file: nothing is read");
            SafeFile.Write(f, "");
            Check(File.Exists(f) && SafeFile.Read(f) == "", "an empty text is a valid file, read as empty");

            // the co-op save ledger
            string ledger = Path.Combine(dir, "coop-saves-made.txt");
            string s1 = Path.Combine(dir, "Coop_1.zks"), s2 = Path.Combine(dir, "Coop_2.zks");
            File.WriteAllText(s1, "x"); File.WriteAllText(s2, "x");
            CoopSaveRules.NoteMade(ledger, s1);
            SafeFile.Open = p => new FullDisk(SafeFile.DefaultOpen(p), 3);
            threw = false;
            try { CoopSaveRules.NoteMade(ledger, s2); } catch (IOException) { threw = true; }
            SafeFile.Open = was;
            List<string> made = CoopSaveRules.ReadMade(ledger);
            Check(threw && made.Count == 1 && made[0] == Path.GetFullPath(s1), "the save ledger: a failed write keeps the saves noted before (" + made.Count + ")");
            CoopSaveRules.NoteMade(ledger, s2);
            Check(CoopSaveRules.ReadMade(ledger).Count == 2, "and the next write adds the new one");

            // party memory: written, then a write fails; the next session still gives the character back
            string folder = Path.Combine(TestTemp.New("game"), "pm-full");
            Directory.CreateDirectory(folder);
            var r = new Rig(folder);
            Session c = r.Client("Cleo", "steam-7");
            r.Until(() => c.Welcomed, 10); r.Step(1);
            r.H.Assign("u-amiri", c.LocalId); r.Step(3);
            string file = Path.Combine(folder, "party-camp-1.txt");
            bool first = File.Exists(file) && PartyMemory.Parse(File.ReadAllText(file)).Values.Single().SequenceEqual(new[] { "u-amiri" });
            SafeFile.Open = p => new FullDisk(SafeFile.DefaultOpen(p), 5);
            r.H.Assign("u-linzi", c.LocalId); r.Step(3);
            SafeFile.Open = was;
            Check(first && PartyMemory.Parse(File.ReadAllText(file)).Values.Single().SequenceEqual(new[] { "u-amiri" }) && r.HG.Logs.Any(l => l.StartsWith("Co-op: could not read or write who controls whom") && l.Contains("Disk full")),
                "party memory: a write that fails half-way leaves the previous file whole, and the log says why");
            r.StopAll(); r.Host(); r.Step(3);
            c = r.Client("Cleo", "steam-7");
            r.Until(() => c.Welcomed, 10); r.Step(2);
            Check(r.H.OwnerOf("u-amiri") == c.LocalId, "the next session still gives the player their character back (owner " + r.H.OwnerOf("u-amiri") + ")");
            r.StopAll();
        }
        finally { SafeFile.Open = was; }
    }

    // #390: a player is filed under their Steam account alone; old "key|name" lines are read by the key.
    static void Renamed()
    {
        Check(PartyMemory.Current("steam-7|Cleo") == "steam-7|" && PartyMemory.Current("steam-7|") == "steam-7|" && PartyMemory.Current("|Player") == "|Player" && PartyMemory.Current("") == "",
            "an old key|name identity reads as the key alone; key-less and current ones are unchanged");
        var old = PartyMemory.Parse("steam-7|Cleo\tu-amiri\nsteam-7|Cleo the Bold\tu-linzi\n|Player\tu-main\n");
        Check(old.Count == 2 && old["steam-7|"].OrderBy(u => u).SequenceEqual(new[] { "u-amiri", "u-linzi" }) && old["|Player"].Single() == "u-main",
            "an old file with one account under two names reads as one player with both lines' characters (" + string.Join(" / ", old.Keys.ToArray()) + ")");

        string folder = Path.Combine(TestTemp.New("game"), "pm-rename");
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "party-camp-1.txt");
        var r = new Rig(folder);
        Session c = r.Client("Cleo", "steam-7");
        r.Until(() => c.Welcomed, 10); r.Step(1);
        r.H.Assign("u-amiri", c.LocalId); r.Step(3);
        Check(File.Exists(file) && File.ReadAllText(file) == H + "steam-7|\tu-amiri\n", "evening 1: the player is written under the Steam account alone (" + (File.Exists(file) ? File.ReadAllText(file).Trim() : "no file") + ")");

        r.StopAll(); r.Host();
        c = r.Client("Cleo the Bold", "steam-7");
        r.Until(() => c.Welcomed, 10); r.Step(3);
        Check(r.H.OwnerOf("u-amiri") == c.LocalId, "evening 2: the same Steam account under a new name gets Amiri back (owner " + r.H.OwnerOf("u-amiri") + ")");
        Check(File.ReadAllText(file) == H + "steam-7|\tu-amiri\n", "and the file still has one line for them (" + File.ReadAllText(file).Trim() + ")");
        Session d = r.Client("Cleo", "steam-9");
        r.Until(() => d.Welcomed, 10); r.Step(2);
        Check(!r.H.Party.Any(s => r.H.OwnerOf(s.UnitId) == d.LocalId), "another account using the old name gets nothing by it");

        // an old-format line is honoured for its key under any name, and rewritten in the new form
        r.StopAll();
        File.WriteAllText(file, "steam-7|Cleo\tu-linzi\n");
        r.Host();
        c = r.Client("Somebody Else", "steam-7");
        r.Until(() => c.Welcomed, 10); r.Step(3);
        Check(r.H.OwnerOf("u-linzi") == c.LocalId && File.ReadAllText(file) == H + "steam-7|\tu-linzi\n",
            "an old steam-7|Cleo line gives Linzi to steam-7 under another name, and the file is rewritten by the key (" + File.ReadAllText(file).Trim() + ")");
        r.StopAll();
    }

    // #390: without a Steam account two players called "Player" are not told apart; neither inherits the other's characters.
    static void SameNameNoKey()
    {
        string folder = Path.Combine(TestTemp.New("game"), "pm-samename");
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "party-camp-1.txt");
        File.WriteAllText(file, "|Player\tu-valerie\n|Solo\tu-main\n");
        var r = new Rig(folder);
        r.Step(3);
        Session a = r.Client("Player", "");
        r.Until(() => a.Welcomed, 10); r.Step(1);
        Session b = r.Client("Player", "");
        r.Until(() => b.Welcomed, 10); r.Step(1);
        r.H.Assign("u-amiri", a.LocalId); r.H.Assign("u-linzi", b.LocalId); r.Step(3);
        Dictionary<string, List<string>> now = PartyMemory.Parse(File.ReadAllText(file));
        Check(!now.ContainsKey("|Player") && now.ContainsKey("|Solo") && r.HG.Logs.Any(l => l.Contains("two players without a Steam account have the same name")),
            "two key-less players of one name: no line is written for that name (the old one is dropped), others stay, and the log says why (" + File.ReadAllText(file).Trim().Replace("\n", " / ") + ")");
        Check(r.H.OwnerOf("u-valerie") == Session.HostId || r.H.OwnerOf("u-valerie") == a.LocalId, "the second Player got nothing from the old line");
        b.Stop(); r.All.Remove(b);
        r.Until(() => r.H.Players.Count == 2, 30); r.Step(3);
        Check(r.H.OwnerOf("u-linzi") == Session.HostId && r.H.OwnerOf("u-amiri") == a.LocalId && !PartyMemory.Parse(File.ReadAllText(file)).ContainsKey("|Player"),
            "one of them leaves: their character returns to the host and is not filed under the other's name (" + File.ReadAllText(file).Trim().Replace("\n", " / ") + ")");
        Check(r.H.LeaveNotice.Contains("another player has the same name"), "the leave notice does not promise it back (" + r.H.LeaveNotice + ")");

        r.StopAll(); r.Host();
        Session first = r.Client("Player", "");
        r.Until(() => first.Welcomed, 10); r.Step(3);
        Check(r.H.OwnerOf("u-amiri") == Session.HostId && r.H.OwnerOf("u-linzi") == Session.HostId, "next session: the first Player to join gets neither one's characters");
        r.StopAll();
    }

    // #158: the host loads a save of another campaign without stopping hosting.
    static void CampaignSwitch()
    {
        string folder = Path.Combine(TestTemp.New("game"), "pm-switch");
        Directory.CreateDirectory(folder);
        string one = Path.Combine(folder, "party-sw-1.txt"), two = Path.Combine(folder, "party-sw-2.txt");
        string firstText = PartyMemory.Format(new Dictionary<string, List<string>> { { "k-p|", new List<string> { "u-amiri" } }, { "k-q|", new List<string> { "u-valerie" } } });
        string secondText = PartyMemory.Format(new Dictionary<string, List<string>> { { "k-p|", new List<string> { "u-linzi" } } });
        File.WriteAllText(one, firstText); File.WriteAllText(two, secondText);
        var r = new Rig(folder) { Campaign = "sw-1" };
        r.Step(4);
        r.Campaign = "sw-2"; r.Step(4);
        Check(File.ReadAllText(two) == secondText, "another campaign loaded in the same hosting session: its file keeps its own entries only (" + File.ReadAllText(two).Trim().Replace("\n", " / ").Replace("\t", " -> ") + ")");
        Check(File.ReadAllText(one) == firstText, "the first campaign's file is untouched by the switch");
        Check(r.HG.Logs.Any(l => l.StartsWith("Co-op: another campaign was loaded")), "the log says that the other campaign's memory was set aside");
        Session p = r.Client("Pat", "k-p");
        r.Until(() => p.Welcomed, 10); r.Step(3);
        Check(r.H.OwnerOf("u-linzi") == p.LocalId && r.H.OwnerOf("u-amiri") == Session.HostId, "a player known in both campaigns gets the second campaign's character (linzi " + r.H.OwnerOf("u-linzi") + ", amiri " + r.H.OwnerOf("u-amiri") + ")");

        // back to the first campaign with the player in: that file's entry comes before what they hold from the other campaign
        r.Campaign = "sw-1"; r.Step(4);
        Check(r.H.OwnerOf("u-amiri") == p.LocalId && r.H.OwnerOf("u-linzi") == Session.HostId, "a joined player gets what the newly loaded campaign's file says, not what they held in the other one (amiri " + r.H.OwnerOf("u-amiri") + ", linzi " + r.H.OwnerOf("u-linzi") + ")");
        Check(File.ReadAllText(one) == firstText && File.ReadAllText(two) == secondText, "and neither file has changed by switching back");

        // a player who left during the first campaign is not written into the second one's file
        Session d = r.Client("Dana", "k-d");
        r.Until(() => d.Welcomed, 10); r.Step(1);
        r.H.Assign("u-main", d.LocalId); r.Step(3);
        d.Stop(); r.All.Remove(d);
        r.Until(() => r.H.Players.Count == 2, 30); r.Step(3);
        bool kept = PartyMemory.Parse(File.ReadAllText(one)).ContainsKey("k-d|");
        r.Campaign = "sw-2"; r.Step(4);
        Check(kept && !PartyMemory.Parse(File.ReadAllText(two)).ContainsKey("k-d|") && PartyMemory.Parse(File.ReadAllText(one)).ContainsKey("k-d|"),
            "a player who left in one campaign stays in that campaign's file and is not carried into the other (" + kept + ")");
        r.StopAll();
    }

    // #383: player 2's own action bar order, helmet/backpack and formation, written down before a host save loads and put back after.
    static void Layouts()
    {
        int[] fp = PartyMemory.LayoutBook.FillPicks(new[] { "Ability:a", "Ability:b", "Ability:c" }, new[] { "", "", "Ability:a", "" }, new[] { 0, 1 });
        Check(fp.Length == 2 && fp[0] == 1 && fp[1] == 2, "layout-fill: empty slots 0 and 1 take the member's abilities not on the bar yet, each once");
        fp = PartyMemory.LayoutBook.FillPicks(new[] { "Ability:a" }, new[] { "Item:x", "", "" }, new[] { 0, 1, 2 });
        Check(fp[0] == -1 && fp[1] == 0 && fp[2] == -1, "layout-fill: a filled slot stays as it is, and with no candidate left a slot stays empty");
        Check(PartyMemory.LayoutBook.FillPicks(null, new[] { "" }, new[] { 0 })[0] == -1 && PartyMemory.LayoutBook.FillPicks(new[] { "Ability:a" }, null, new[] { 0 })[0] == -1
            && PartyMemory.LayoutBook.FillPicks(new[] { "Ability:a" }, new[] { "" }, new[] { 5 })[0] == -1, "layout-fill: no list or a slot outside the bar picks nothing");
        Check(FeatureSwitches.Find("ownlayout") != null && FeatureSwitches.On(FeatureSwitches.OwnLayout), "#383: the switch 'ownlayout' exists and is opt-in (on by default)");
        int dropped;
        string[] want = { "Ability:fire", "", "Spell:cure", "Item:potion", "" };
        string[] loaded = { "Spell:cure", "Item:potion", "Ability:fire", "", "" };   // the host's copy: the same slots, another order
        int[] o = PartyMemory.LayoutBook.Arrange(want, loaded, out dropped);
        Check(dropped == 0 && o.SequenceEqual(new[] { 2, -1, 0, 1, -1 }), "#383: the loaded slots are put into the remembered order (" + string.Join(",", o.Select(x => x.ToString()).ToArray()) + ")");
        Check(!PartyMemory.LayoutBook.Unchanged(o, loaded), "#383: that is a change");
        o = PartyMemory.LayoutBook.Arrange(loaded, loaded, out dropped);
        Check(PartyMemory.LayoutBook.Unchanged(o, loaded) && dropped == 0, "#383: the same order: nothing to do");
        string[] gained = { "Spell:cure", "Item:potion", "Ability:fire", "Ability:new", "" };   // a spell learnt since: keeps its own free place
        o = PartyMemory.LayoutBook.Arrange(want, gained, out dropped);
        Check(dropped == 0 && o.SequenceEqual(new[] { 2, 3, 0, 1, -1 }),
            "#383: a slot gained since the write-down gets a free place (" + string.Join(",", o.Select(x => x.ToString()).ToArray()) + ")");
        Check(o[1] == 3 || o[4] == 3, "#383: ... a free place, not one the remembered order uses");
        string[] lost = { "Item:potion", "", "", "", "" };   // the fire ability and the cure spell are gone (used up, unlearnt)
        o = PartyMemory.LayoutBook.Arrange(want, lost, out dropped);
        Check(dropped == 0 && o[3] == 0 && o.Count(x => x >= 0) == 1, "#383: a remembered slot whose ability is gone leaves an empty place; what is there is placed");
        string[] dup = { "Spell:cure@1", "Spell:cure@1", "", "" };
        o = PartyMemory.LayoutBook.Arrange(new[] { "", "Spell:cure@1", "", "Spell:cure@1" }, dup, out dropped);
        Check(dropped == 0 && o[1] == 0 && o[3] == 1 && o[0] == -1 && o[2] == -1, "#383: two slots with the same key are both placed, each once");
        string[] full = { "A:1", "A:2", "A:3" };
        o = PartyMemory.LayoutBook.Arrange(new[] { "A:1", "A:2", "A:9" }, full, out dropped);
        Check(dropped == 0 && o.SequenceEqual(new[] { 0, 1, 2 }), "#383: a full bar with one unknown key: the new slot takes the place no remembered slot filled");
        o = PartyMemory.LayoutBook.Arrange(new[] { "A:1" }, full, out dropped);
        Check(dropped == 0 && o.SequenceEqual(new[] { 0, 1, 2 }), "#383: a shorter remembered bar: the rest keep their places");
        o = PartyMemory.LayoutBook.Arrange(null, new string[0], out dropped);
        Check(o.Length == 0 && dropped == 0, "#383: no bar: nothing");

        var b = new PartyMemory.LayoutBook();
        Check(!b.Pending && b.Find("u") == null, "#383: an empty book");
        b.Remember("u", new PartyMemory.LayoutBook.Unit { Slots = want, ShowHelm = false, ShowBackpack = true });
        b.Remember("", new PartyMemory.LayoutBook.Unit());
        b.Formation = 2; b.MarkPending();
        Check(b.Pending && b.Count == 1 && b.Find("u").ShowBackpack && !b.Find("u").ShowHelm, "#383: written down per unit id, pending until put back");
        b.Done();
        Check(!b.Pending && b.Restores == 1 && b.Find("u") != null, "#383: put back once; the book is kept for the next load (a character handed away and back keeps its layout)");
        b.Forget();
        Check(b.Count == 0 && b.Formation == -1 && !b.Pending, "#383: left the session: forgotten");
    }
}

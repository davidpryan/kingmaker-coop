using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>A host game that can make backups under their own names, as GameBridge does (in memory, on a fake clock).</summary>
class AutobackupFakeGame : RecoverFakeGame, IAutobackupGame, IGame {
    public AutobackupFakeGame(string n) : base(n) { }
    public int Listings;
    /// <summary>The load is accepted but the game stays on the game screen until the test takes it out (a late start).</summary>
    public bool LateLoad;
    bool IGame.LoadSave(string path) {
        if (!LateLoad) return LoadSave(path);
        if (!LoadWorks) return false;
        Loaded = path; LoadedBytes = File.ReadAllBytes(path); Loads++;
        return true;
    }
    public int ChapterNo = 2, Day = -1, Started;
    public List<CoopSaveRules.Entry> Made = new List<CoopSaveRules.Entry>();
    public List<string> Pins = new List<string>();
    public bool RefuseBackup;
    string _last;
    static readonly DateTime Base = new DateTime(2026, 12, 7, 12, 0, 0);
    public bool QuietForBackup { get { return CanSave && !StoryBusy && !RefuseBackup; } }
    public int Chapter { get { return ChapterNo; } }
    public int KingdomDay { get { return Day; } }
    public IList<string> ExtraBossAreas { get { return new List<string> { "TestArena" }; } }
    public bool BeginAutoBackup(string saveName) {
        if (!QuietForBackup) return false;
        Started++;
        string slug = saveName.Replace("Coop auto backup ", "").Replace(' ', '_');
        _last = Path.Combine(SaveFolder, "Manual_" + Started + "_Coop_auto_backup_" + slug + ".zks");
        File.WriteAllBytes(_last, new byte[] { (byte)Started, 9, 9 });
        Made.Add(new CoopSaveRules.Entry { Path = _last, Name = saveName, Manual = true, Time = Base.AddMinutes(Started) });
        return true;
    }
    public string LastAutoBackupPath { get { return _last; } }
    public List<CoopSaveRules.Entry> AutoBackups() { Listings++; return Made.Where(e => File.Exists(e.Path)).ToList(); }
    public int TidyAutoBackups() {
        var gone = Autobackup.ToRemove(Made, SaveFolder, Made.Select(e => e.Path).ToList(), LoadedSavePath, Pins);
        foreach (var e in gone) { File.Delete(e.Path); Made.Remove(e); }
        return gone.Count;
    }
    public string PinNewestAutoBackup(double maxAgeSeconds) {
        var e = Autobackup.Newest(AutoBackups(), SaveFolder);
        if (e == null || Pins.Contains(e.Path)) return null;
        Pins.Add(e.Path); foreach (string r in Autobackup.PinsToRelease(Pins)) Pins.Remove(r);
        return Path.GetFileName(e.Path);
    }
}

/// <summary>Switch "autobackup": the host's own backups before risky moments, and the one-step restore for every player.
/// The rules (planner, tidy-up, names) and the session part with a host and two joined players. TCP ports 13700-13703.</summary>
static class AutobackupTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[autobackup] " + what); if (!ok) failed++; }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }

    public static int Run() {
        bool was = FeatureSwitches.On(FeatureSwitches.AutoBackup);
        try {
            Names();
            Planning();
            Tidy();
            Scenarios();
            FeatureSwitches.Set(FeatureSwitches.AutoBackup, true);
            FeatureInfo info = FeatureSwitches.Find("autobackup");
            Check(info != null && info.Side == "host" && info.On, "the switch 'autobackup' exists, acts on the host and is on by default");
            Making(13700);
            Restoring(13701);
            Refusals(13702);
            Off(13703);
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.AutoBackup, was); }
        Console.WriteLine(failed == 0 ? "AUTOBACKUP PASSED" : "AUTOBACKUP: " + failed + " FAILED");
        return failed;
    }

    // ---------------------------------------------------------------- rules

    static void Names() {
        foreach (Autobackup.Kind k in Enum.GetValues(typeof(Autobackup.Kind))) {
            string n = Autobackup.SaveName(k);
            Check(Autobackup.IsBackupName(n) && Autobackup.KindOf(n) == k && !CoopSaveRules.IsOwnName(n) && !Solobackup.IsBackupName(n), "the name '" + n + "' is a backup's, of its own kind, and neither a sync save's nor a solo backup's");
            string file = "Manual_7_" + n.Replace(' ', '_') + ".zks";
            Check(Autobackup.IsBackupFileName(file) && !CoopSaveRules.IsOwnFileName(file) && !Solobackup.IsBackupFileName(file), "the file '" + file + "' is a backup's");
        }
        Check(Autobackup.IsBackupName("Coop auto backup rolling 12") && !Autobackup.IsBackupName("Coop auto backup mine") && !Autobackup.IsBackupName("Coop backup rolling") && !Autobackup.IsBackupName(null), "the bot's 'Coop backup <label>' saves and other names are not automatic backups");
        Check(Autobackup.BossArea("IrovettiPalace", null) && Autobackup.BossArea("irovettipalacefw", null) && !Autobackup.BossArea("Oleg", null) && !Autobackup.BossArea("", null), "boss areas are found by name part, case ignored");
        Check(Autobackup.BossArea("MyTestArena_1", new[] { "testarena" }) && !Autobackup.BossArea("MyTestArena_1", null), "extra parts from the player's file count");
        Check(Autobackup.KingdomKey(276) == "troll@278" && Autobackup.KingdomKey(278 - 3) == null && Autobackup.KingdomKey(278) != "troll@278" && Autobackup.KingdomKey(-1) == null && Autobackup.KingdomKey(100) == null, "the kingdom key is two days before a game-over day of the calendar, once");
        string f = Path.Combine(TestTemp.New("ab-areas"), "areas.txt"); Directory.CreateDirectory(Path.GetDirectoryName(f));
        File.WriteAllText(f, "# comment\n\n  Lair of Doom \nSecond\r\n");
        var parts = Autobackup.ReadAreaFile(f);
        Check(parts.Count == 2 && parts[0] == "Lair of Doom" && parts[1] == "Second" && Autobackup.ReadAreaFile(Path.Combine(Path.GetDirectoryName(f), "none.txt")).Count == 0, "the area file: one part per line, comments and blanks skipped, a missing file is empty");
        Check(Autobackup.Ago(TimeSpan.FromSeconds(40)) == "40 s" && Autobackup.Ago(TimeSpan.FromMinutes(12)) == "12 min" && Autobackup.Ago(TimeSpan.FromHours(3)) == "3 h" && Autobackup.Ago(TimeSpan.FromDays(3)) == "3 days", "ages are said in words");
    }

    static Autobackup.Frame Fr(double now, bool quiet = true, int chapter = 2, string area = "Oleg", int day = -1, bool busy = false, bool inGame = true) {
        return new Autobackup.Frame { Now = now, InGame = inGame, Quiet = quiet, Chapter = chapter, Area = area, KingdomDay = day, StoryBusy = busy };
    }

    static void Planning() {
        var p = new Autobackup.Planner();
        Check(p.Poll(Fr(0)) == null && p.Poll(Fr(100)) == null && p.Poll(Fr(599)) == null, "rolling: nothing in the first ten minutes");
        Check(p.Poll(Fr(601)) == Autobackup.Kind.Rolling, "rolling: one after ten minutes of quiet");
        p.Started(Autobackup.Kind.Rolling, 601);
        Check(p.Poll(Fr(700)) == null && p.Poll(Fr(1200)) == null && p.Poll(Fr(1202)) == Autobackup.Kind.Rolling, "rolling: the clock restarts at each backup");

        p = new Autobackup.Planner(); p.RollingOn = false;
        p.Poll(Fr(0, chapter: 2, area: "Oleg"));
        Check(p.Poll(Fr(1000)) == null, "rolling off: no rolling backup");
        Check(p.Poll(Fr(1001, chapter: 3)) == Autobackup.Kind.Chapter, "chapter: a higher chapter number asks for a backup");
        p.Started(Autobackup.Kind.Chapter, 1001);
        Check(p.Poll(Fr(1100, chapter: 3)) == null && p.PendingCount == 0, "chapter: asked once");
        Check(p.Poll(Fr(1200, chapter: 2)) == null && p.PendingCount == 0, "chapter: a lower number (an older save was loaded) asks for nothing");

        p = new Autobackup.Planner(); p.RollingOn = false;
        Check(p.Poll(Fr(0, area: "IrovettiPalace")) == null, "boss area: the first area seen is a baseline (a loaded save is not an entry)");
        Check(p.Poll(Fr(50, area: "Oleg")) == null && p.Poll(Fr(60, area: "TartuccioHouse")) == null && p.PendingCount == 0, "boss area: ordinary areas ask for nothing");
        Check(p.Poll(Fr(100, area: "NyrissaHide")) == Autobackup.Kind.Boss, "boss area: entering one asks for a backup");
        p.ExtraBossParts = new[] { "Arena9" };
        p.Started(Autobackup.Kind.Boss, 100);
        Check(p.Poll(Fr(200, area: "Arena9")) == Autobackup.Kind.Boss, "boss area: the player's own part counts");

        p = new Autobackup.Planner(); p.RollingOn = false;
        p.Poll(Fr(0, day: 100));
        Check(p.Poll(Fr(60, day: 276)) == Autobackup.Kind.Kingdom, "kingdom: two days before a game-over day asks for a backup");
        p.Started(Autobackup.Kind.Kingdom, 60);
        Check(p.Poll(Fr(100, day: 277)) == null && p.PendingCount == 0, "kingdom: once per game-over day");

        p = new Autobackup.Planner(); p.RollingOn = false;
        p.Poll(Fr(0));
        Check(p.Poll(Fr(10, quiet: false, chapter: 3)) == null && p.PendingCount == 1, "a moment in a fight waits");
        Check(p.Poll(Fr(60, quiet: true, chapter: 3)) == Autobackup.Kind.Chapter, "and is made at the first quiet moment");
        p.Started(Autobackup.Kind.Chapter, 60);
        Check(p.Poll(Fr(70, quiet: false, chapter: 4)) == null, "a second moment");
        Check(p.Poll(Fr(80, quiet: true, chapter: 4)) == null, "never within " + Autobackup.MinGapSeconds + " s of the last backup");
        Check(p.Poll(Fr(106, quiet: true, chapter: 4)) == Autobackup.Kind.Chapter, "but after it");
        p.Started(Autobackup.Kind.Chapter, 106);
        p.Poll(Fr(200, quiet: false, chapter: 5));
        Check(p.Poll(Fr(200 + Autobackup.PendingSeconds + 1, quiet: false, chapter: 5)) == null && p.PendingCount == 0 && p.Notes.Count == 1 && p.Notes[0].Contains("dropped"), "a moment with no quiet time for " + Autobackup.PendingSeconds + " s is dropped, with a line");

        p = new Autobackup.Planner(); p.RollingOn = false;
        p.Poll(Fr(0, day: 100));
        p.Poll(Fr(1, quiet: false, chapter: 3, area: "FinalDungeon", day: 276));
        p.Poll(Fr(2, quiet: false, chapter: 3, area: "FinalDungeon", day: 276));
        var order = new List<Autobackup.Kind>();
        for (int i = 0; i < 3; i++) { var k = p.Poll(Fr(100 + 100 * i, chapter: 3, area: "FinalDungeon", day: 276)); if (k == null) break; order.Add(k.Value); p.Started(k.Value, 100 + 100 * i); }
        Check(order.Count == 3 && order[0] == Autobackup.Kind.Chapter && order[1] == Autobackup.Kind.Boss && order[2] == Autobackup.Kind.Kingdom, "chapter comes before boss and kingdom (here: " + string.Join(",", order.Select(k => k.ToString()).ToArray()) + ")");

        p = new Autobackup.Planner();
        p.Poll(Fr(0));
        p.Poll(Fr(1, busy: true));
        Check(p.TakePinWanted() && !p.TakePinWanted(), "a conversation beginning asks once to keep the newest backup");
        p.Poll(Fr(2, busy: false)); p.Poll(Fr(3, busy: true));
        Check(!p.TakePinWanted(), "not again within " + Autobackup.PinGapSeconds + " s");
        p.Poll(Fr(200, busy: false)); p.Poll(Fr(201, busy: true));
        Check(p.TakePinWanted(), "but later again");
        p.Poll(Fr(300, inGame: false, busy: true)); p.Poll(Fr(301, inGame: true, busy: true));
        p.Reset();
        Check(double.IsNaN(p.LastAt) && p.PendingCount == 0, "reset forgets everything");
    }

    static CoopSaveRules.Entry E(string folder, string file, string name, int minutes, bool manual = true) {
        return new CoopSaveRules.Entry { Path = Path.Combine(folder, file), Name = name, Manual = manual, Time = new DateTime(2026, 12, 7, 12, 0, 0).AddMinutes(minutes) };
    }

    static void Tidy() {
        string f = TestTemp.New("ab-tidy");
        var rolling = Enumerable.Range(1, 6).Select(i => E(f, "Manual_" + i + "_Coop_auto_backup_rolling.zks", "Coop auto backup rolling" + (i == 1 ? "" : " " + i), i)).ToList();
        var events = Enumerable.Range(10, 9).Select(i => E(f, "Manual_" + i + "_Coop_auto_backup_chapter.zks", "Coop auto backup chapter" + (i == 10 ? "" : " " + i), 100 + i)).ToList();
        var syncs = Enumerable.Range(30, 3).Select(i => E(f, "Manual_" + i + "_Coop_sync.zks", "Coop sync" + (i == 30 ? "" : " " + i), 200 + i)).ToList();
        var solo = E(f, "Manual_40_Coop_solo_backup.zks", "Coop solo backup", 300);
        var player = E(f, "Manual_41_My_save.zks", "My save", 301);
        var all = rolling.Concat(events).Concat(syncs).Concat(new[] { solo, player }).ToList();
        var ledger = all.Select(e => e.Path).ToList();
        var gone = Autobackup.ToRemove(all, f, ledger, null, null);
        Check(gone.Count(e => Autobackup.KindOf(e.Name) == Autobackup.Kind.Rolling) == 6 - Autobackup.KeepRolling && gone.Count(e => Autobackup.KindOf(e.Name) == Autobackup.Kind.Chapter) == 9 - Autobackup.KeepEvents, "the newest " + Autobackup.KeepRolling + " rolling and " + Autobackup.KeepEvents + " other backups stay (" + gone.Count + " removed)");
        Check(gone.All(e => Autobackup.IsBackupName(e.Name)) && !gone.Any(e => e.Path == syncs[0].Path || e.Path == solo.Path || e.Path == player.Path), "a sync save, a solo backup and the player's own save are never removed");
        Check(gone.Where(e => Autobackup.KindOf(e.Name) == Autobackup.Kind.Rolling).All(e => e.Time <= rolling[2].Time), "the oldest rolling ones go");
        Check(Autobackup.ToRemove(all, f, new List<string>(), null, null).Count == 0, "backups the mod did not note as its own are never removed");
        Check(!Autobackup.ToRemove(all, f, ledger, rolling[0].Path, null).Any(e => e.Path == rolling[0].Path), "the save in play is never removed");
        var pinned = Autobackup.ToRemove(all, f, ledger, null, new[] { rolling[0].Path, events[0].Path });
        Check(!pinned.Any(e => e.Path == rolling[0].Path || e.Path == events[0].Path) && pinned.Count(e => Autobackup.KindOf(e.Name) == Autobackup.Kind.Rolling) == 2, "a pinned backup is kept and does not count towards the newest ones (" + pinned.Count + " removed)");
        Check(Autobackup.ToRemove(all, Path.Combine(f, "other"), ledger, null, null).Count == 0, "another folder is not touched");
        Check(Autobackup.ToRemove(all.Select(e => { e.Manual = false; return e; }).ToList(), f, ledger, null, null).Count == 0, "an autosave or quicksave of that name is not a manual backup and is not touched");
        foreach (var e in all) e.Manual = true;
        var newest = Autobackup.Newest(all, f);
        Check(newest != null && newest.Path == events[8].Path, "the restore picks the newest backup (a sync save is not one)");
        Check(Autobackup.Newest(syncs, f) == null && Autobackup.Newest(null, f) == null && Autobackup.Newest(all, Path.Combine(f, "other")) == null, "none when there is none, or in another folder");
        var pins = new List<string> { "a", "b", "c", "d", "e" };
        Check(string.Join(",", Autobackup.PinsToRelease(pins).ToArray()) == "a,b" && Autobackup.PinsToRelease(new List<string> { "a" }).Count == 0, "pins: only the newest " + Autobackup.KeepPins + " are held");
        Check(CoopSaveRules.ToRemove(all, 1, f, ledger, syncs[0].Path, Path.Combine(f, "x.zks")).All(e => CoopSaveRules.IsOwnName(e.Name)), "the sync tidy-up never touches a backup");
        Ledger(f, rolling.Select(e => e.Path).ToList());
    }

    /// <summary>Review 2026-12-08 (low on 660): the ledger drops what the tidy-up removed and files that are gone.</summary>
    static void Ledger(string folder, List<string> paths) {
        var exists = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
        exists.Remove(paths[1]);                                   // deleted by the player
        var kept = Autobackup.PrunedLedger(paths, new[] { paths[0].ToUpperInvariant() }, p => exists.Contains(p));   // paths[0] removed by the tidy-up (case differs)
        Check(kept.Count == paths.Count - 2 && !kept.Contains(paths[0]) && !kept.Contains(paths[1]) && kept.SequenceEqual(paths.Skip(2)), "pruned ledger: the removed and the gone are dropped, the rest kept in order");
        Check(Autobackup.PrunedLedger(paths, null, p => { throw new IOException("x"); }).Count == paths.Count, "a file that cannot be checked is kept");
        Check(Autobackup.PrunedLedger(null, null, null).Count == 0, "nothing in, nothing out");
        string file = Path.Combine(folder, "autobackups-made.txt");
        Directory.CreateDirectory(folder);
        File.WriteAllText(file, string.Join("\n", paths.ToArray()) + "\n");
        Check(Autobackup.PruneLedger(file, new[] { paths[0] }, p => exists.Contains(p)) == 2, "the ledger file loses two lines");
        Check(CoopSaveRules.ReadMade(file).SequenceEqual(paths.Skip(2)), "and keeps the others");
        File.SetLastWriteTimeUtc(file, File.GetLastWriteTimeUtc(file).AddMinutes(-5));
        DateTime before = File.GetLastWriteTimeUtc(file);
        Check(Autobackup.PruneLedger(file, null, p => true) == 0 && File.GetLastWriteTimeUtc(file) == before, "nothing to drop: the file is not written");
        Check(Autobackup.PruneLedger(null, null, null) == 0 && Autobackup.PruneLedger(Path.Combine(folder, "none.txt"), null, null) == 0, "no ledger: nothing");
    }

    static void Scenarios() {
        string dir = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(typeof(AutobackupTest).Assembly.Location))) ?? ".", "tests", "scenarios");
        string root = Directory.GetCurrentDirectory();
        string sc = Directory.Exists(Path.Combine(root, "tests", "scenarios")) ? Path.Combine(root, "tests", "scenarios") : dir;
        if (!Directory.Exists(sc)) { Check(false, "scenario files not found from here: the backup scenarios were not looked at"); return; }
        foreach (string name in new[] { "backup-rolling", "backup-restore", "backup-events" }) {
            string file = Path.Combine(sc, name + ".txt");
            Check(File.Exists(file), "scenario " + name + " exists");
            if (!File.Exists(file)) continue;
            string[] lines = File.ReadAllLines(file);
            string text = string.Join("\n", lines);
            Check(lines.Length > 0 && lines[0].StartsWith("# Scenario: " + name) && text.Contains("# Passing:") && text.Contains("# features: autobackup"), name + ": the header names the scenario, what passing means and the switch");
            Check(lines.Any(l => l.StartsWith("H backup-now") || l.StartsWith("H backup-restore") || l.StartsWith("H chapter-set") || l.StartsWith("H calendar-jump")) && lines.Any(l => l.StartsWith("H backup-list") || l.Contains(" H backup-list")), name + ": makes or restores a backup on the host and lists them");
        }
        string restore = File.Exists(Path.Combine(sc, "backup-restore.txt")) ? File.ReadAllText(Path.Combine(sc, "backup-restore.txt")) : "";
        Check(restore.Contains("H backup-restore") && restore.Contains("expect-same") && restore.Contains("expect-instep"), "backup-restore: restores on the host and compares both copies afterwards");
    }

    // ---------------------------------------------------------------- the session

    static void Host3(int port, string tag, out AutobackupFakeGame hg, out RecoverFakeGame ag, out RecoverFakeGame bg, out Session host, out Session a, out Session b) {
        hg = new AutobackupFakeGame("ab-host" + port); ag = new RecoverFakeGame("ab-a" + port); bg = new RecoverFakeGame("ab-b" + port);
        host = new Session(hg); a = new Session(ag); b = new Session(bg);
        host.ReadySaveMinutes = 0; host.AutoSendSaves = true; a.AutoCatchUp = false; b.AutoCatchUp = false;
        host.StartHost(port, "Hosty"); a.Join("127.0.0.1", port, "Cleo"); b.Join("127.0.0.1", port, "Dax");
        Session pa = a, pb = b;
        Until(() => pa.Welcomed && pb.Welcomed, 30, host, a, b);
        Check(a.Welcomed && b.Welcomed, tag + ": host and two joined players are in");
        Fast(20, host, a, b);   // the joins' own saves settle
    }

    static void Making(int port) {
        AutobackupFakeGame hg; RecoverFakeGame ag, bg; Session host, a, b;
        Host3(port, "making", out hg, out ag, out bg, out host, out a, out b);
        host.BackupRollingSeconds = 40;
        int started = hg.Started;
        Fast(60, host, a, b);
        Check(hg.Started == started + 1 && host.BackupsMade == 1 && hg.Made.Last().Name == "Coop auto backup rolling", "rolling: one backup after the interval, named as a rolling backup (" + (hg.Started - started) + " made)");
        Check(host.BackupFile == Path.GetFileName(hg.Made.Last().Path) && host.BackupNotice.Contains(host.BackupFile) && host.BackupNotice.Contains("rolling"), "the window line names the file (" + host.BackupNotice + ")");
        Check(hg.Logs.Any(l => l.Contains("backing up (rolling)")) && hg.Logs.Any(l => l.Contains("Backup made")), "the log says why and when");
        Check(ag.Loads == 0 && bg.Loads == 0, "a backup is the host's own save: no player loads anything");

        host.BackupRollingSeconds = 100000;
        Fast(50, host, a, b);
        hg.ChapterNo = 3; Fast(5, host, a, b);
        Check(hg.Made.Last().Name == "Coop auto backup chapter" && host.BackupsMade == 2, "a new chapter makes a chapter backup");
        Fast(50, host, a, b);
        hg.AreaId = "NyrissaHide"; hg.StoryBusy = false; Fast(40, host, a, b);   // the arrival save for the players goes first
        Check(hg.Made.Last().Name == "Coop auto backup boss area" && host.BackupsMade == 3, "entering a boss area makes a boss-area backup (" + hg.Made.Last().Name + ")");
        Fast(50, host, a, b);
        hg.Day = 277; Fast(10, host, a, b);
        Check(hg.Made.Last().Name == "Coop auto backup kingdom event", "two days before a game-over day makes a kingdom backup");
        Fast(50, host, a, b);
        int before = hg.Started; hg.AreaId = "TestArena7"; hg.CanSave = false; Fast(10, host, a, b);
        Check(hg.Started == before, "no backup while the game cannot save (a fight on arrival)");
        hg.CanSave = true; Fast(8, host, a, b);
        Check(hg.Started == before + 1 && hg.Made.Last().Name == "Coop auto backup boss area", "it is made at the first quiet moment, for the player's own boss area");

        hg.StoryBusy = true; Fast(3, host, a, b);
        Check(hg.Pins.Count == 1 && hg.Logs.Any(l => l.Contains("kept as the state before it")), "a conversation beginning pins the newest backup");
        hg.StoryBusy = false;
        for (int i = 0; i < 12; i++) { Fast(60, host, a, b); hg.ChapterNo++; Fast(50, host, a, b); }
        Check(hg.Made.Count(e => Autobackup.KindOf(e.Name) != Autobackup.Kind.Rolling) <= Autobackup.KeepEvents + hg.Pins.Count, "backups stay bounded (" + hg.Made.Count + " kept, " + hg.Pins.Count + " pinned)");
        Check(hg.Pins.All(p => File.Exists(p)), "the pinned backup is still there");
        a.Stop(); b.Stop(); host.Stop();
    }

    static void Restoring(int port) {
        AutobackupFakeGame hg; RecoverFakeGame ag, bg; Session host, a, b;
        Host3(port, "restoring", out hg, out ag, out bg, out host, out a, out b);
        host.BackupRollingSeconds = 100000;
        Check(host.BackupNow("chapter").StartsWith("ok"), "backup-now: the host starts a backup by hand");
        Fast(4, host, a, b);
        Check(hg.Made.Count == 1 && host.RestoreOffer().Contains("Coop auto backup chapter"), "the window offers the newest backup (" + host.RestoreOffer() + ")");
        // Review M10: the window asks on every GUI event; the saves are listed at most every few seconds.
        int listed = hg.Listings, offers = host.RestoreOfferListings;
        string line = "";
        for (int i = 0; i < 50; i++) line = host.RestoreOffer();
        Check(hg.Listings == listed && host.RestoreOfferListings == offers && line.Contains("chapter"), "50 GUI events in a moment: the saves are not listed again (" + (hg.Listings - listed) + " listings)");
        Fast(Session.OfferRefreshSeconds + 1, host, a, b);
        host.RestoreOffer(); host.RestoreOffer();
        Check(host.RestoreOfferListings == offers + 1, "after a few seconds the line is listed afresh once (" + (host.RestoreOfferListings - offers) + ")");
        Check(host.BackupNow("rolling").StartsWith("ok"), "a second backup by hand");
        Fast(1, host, a, b);
        Check(host.RestoreOffer().Contains("rolling"), "a new backup refreshes the line at once (" + host.RestoreOffer() + ")");
        Fast(60, host, a, b);
        hg.ChapterNo = 3; Fast(3, host, a, b);   // a second backup
        byte[] wanted = File.ReadAllBytes(hg.Made.Last().Path);
        int hl = hg.Loads, al = ag.Loads, bl = bg.Loads;
        string answer = host.RestoreLastBackup();
        Check(answer.StartsWith("ok") && hg.Loads == hl + 1 && hg.LoadedBytes != null && hg.LoadedBytes.SequenceEqual(wanted), "restore: the host loads its newest backup (" + answer + ")");
        Check(host.BackupBusy && host.RestoreLastBackup().StartsWith("fail"), "a second restore while one is under way is refused");
        hg.NextSave = new byte[] { 77, 77, 77 };
        Until(() => ag.Loads > al && bg.Loads > bl, 60, host, a, b);
        Check(ag.Loads == al + 1 && bg.Loads == bl + 1, "restore: every connected player loads once (" + (ag.Loads - al) + ", " + (bg.Loads - bl) + ")");
        Check(ag.LoadedBytes != null && ag.LoadedBytes.SequenceEqual(new byte[] { 77, 77, 77 }) && bg.LoadedBytes.SequenceEqual(ag.LoadedBytes), "both load the same co-op save the host made after loading the backup");
        Check(host.RestoresDone == 1 && !host.BackupBusy && host.BackupNotice.Contains("being sent"), "the window says every player is being sent it (" + host.BackupNotice + ")");
        Check(hg.Logs.Any(l => l.Contains("Restoring")) && hg.Logs.Any(l => l.Contains("restored the backup")) || hg.Logs.Any(l => l.Contains("Saving for the others")), "the log shows the restore and the handoff");

        // Second review pass (L 660): a load that starts late is waited for; the state goes out only after it.
        Fast(30, host, a, b);
        hg.LateLoad = true;
        int done = host.RestoresDone;
        Check(host.RestoreLastBackup().StartsWith("ok"), "late load: the restore starts");
        Fast(6, host, a, b);
        Check(host.RestoresDone == done && host.BackupBusy, "late load: still on the game screen after 6 s, nothing is handed over yet");
        hg.InGame = false; Fast(1, host, a, b); hg.InGame = true; Fast(1, host, a, b);
        Check(host.RestoresDone == done + 1 && !host.BackupBusy, "late load: handed over once the load was seen (" + host.BackupNotice + ")");
        hg.LateLoad = false;
        a.Stop(); b.Stop(); host.Stop();
    }

    static void Refusals(int port) {
        AutobackupFakeGame hg; RecoverFakeGame ag, bg; Session host, a, b;
        Host3(port, "refusals", out hg, out ag, out bg, out host, out a, out b);
        Check(host.RestoreLastBackup().StartsWith("fail: no backup"), "restore with no backup: refused, nothing loaded");
        Check(hg.Loads == 0, "and the host's game was not touched");
        Check(a.RestoreLastBackup().StartsWith("fail: only the host") && a.BackupNow("rolling").StartsWith("fail: only the host"), "a joined player can neither back up nor restore");
        hg.StoryBusy = true;
        Check(host.BackupNow("chapter").StartsWith("fail"), "no backup in a conversation");
        hg.StoryBusy = false;
        Check(host.BackupNow("nonsense").StartsWith("fail"), "an unknown kind is refused");
        host.BackupNow("rolling"); Fast(4, host, a, b);
        // Second review pass (2026-12-08): with automatic saves off the others would never get it, so restore refuses.
        host.AutoSendSaves = false;
        Check(host.RestoreLastBackup().StartsWith("fail: 'send my save automatically' is off") && hg.Loads == 0, "restore with automatic saves off: refused, the host's game not touched");
        host.AutoSendSaves = true;
        hg.LoadWorks = false;
        Check(host.RestoreLastBackup().StartsWith("fail: the game would not load") && !host.BackupBusy, "a load the game refuses is reported and leaves nothing waiting");
        a.Stop(); b.Stop(); host.Stop();
    }

    static void Off(int port) {
        FeatureSwitches.Set(FeatureSwitches.AutoBackup, false);
        AutobackupFakeGame hg; RecoverFakeGame ag, bg; Session host, a, b;
        Host3(port, "off", out hg, out ag, out bg, out host, out a, out b);
        host.BackupRollingSeconds = 10; hg.ChapterNo = 4;
        Fast(60, host, a, b);
        Check(hg.Started == 0 && host.BackupsMade == 0 && host.BackupNow("rolling").StartsWith("fail: the switch") && host.BackupNotice == "", "switch off: no backups and none by hand");
        a.Stop(); b.Stop(); host.Stop();
        FeatureSwitches.Set(FeatureSwitches.AutoBackup, true);
    }
}

using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Follow-up to #24 (switch "solobackup"): after the host drops and this copy plays on alone, a backup save is
/// made before the host's save replaces that progress on rejoin. Fake game over TCP, ports 13030 and up.</summary>
/// <summary>A game that can make a save under the backup's own name, as GameBridge does.</summary>
class BackupFakeGame : RecoverFakeGame, IBackupGame {
    public BackupFakeGame(string n) : base(n) { }
    public int BackupsStarted; string _last;
    public bool BeginBackupSave() { if (!CanSave) return false; BackupsStarted++; _last = Path.Combine(SaveFolder, "Manual_" + BackupsStarted + "_Coop_solo_backup.zks"); File.WriteAllBytes(_last, new byte[] { 9, 9, (byte)BackupsStarted }); return true; }
    public string LastBackupSavePath { get { return _last; } }
}

static class SolobackupTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[solobackup] " + what); if (!ok) failed++; }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }

    public static int Run() { return NoHold.Around(RunWithoutHold); }   // switch "rejoinhold" off: these look at the path after a hold (tests/RejoinholdTest.cs)
    static int RunWithoutHold() {
        bool wasSolo = FeatureSwitches.On(FeatureSwitches.SoloBackup), wasRescue = FeatureSwitches.On(FeatureSwitches.Rescue);
        try {
            Rules();
            FeatureSwitches.Set(FeatureSwitches.Rescue, false);   // the rescue save is its own test; here only the backup counts saves
            FeatureSwitches.Set(FeatureSwitches.SoloBackup, true);
            FeatureInfo info = FeatureSwitches.Find("solobackup");
            Check(info != null && info.Side == "client" && info.On && !info.OptIn, "the switch 'solobackup' exists, acts on the client and is on by default");
            Case(13030, "30 s alone, switch on", 30, true, true, true);
            Case(13031, "30 s alone, switch off", 30, false, true, false);
            Case(13032, "5 s alone: too little to keep", 5, true, true, false);
            Case(13033, "30 s alone, the game cannot save", 30, true, false, false);
            NeverLost(13034);
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.SoloBackup, wasSolo); FeatureSwitches.Set(FeatureSwitches.Rescue, wasRescue); }
        Console.WriteLine(failed == 0 ? "SOLOBACKUP PASSED" : "SOLOBACKUP: " + failed + " FAILED");
        return failed;
    }

    static void Rules() {
        Tidy();
        Check(Solobackup.WhyNot(true, true, true, false, 30, 20) == "", "why not: nothing when it is due");
        bool[] sw = { false, true, true, true, true }, cs = { true, false, true, true, true }, tr = { true, true, false, true, true }, bk = { false, false, false, true, false };
        double[] secs = { 30, 30, 30, 30, 5 };
        for (int i = 0; i < 5; i++)
            Check(!Solobackup.Due(sw[i], cs[i], tr[i], bk[i], secs[i], 20) && Solobackup.WhyNot(sw[i], cs[i], tr[i], bk[i], secs[i], 20) != "", "why not: a reason for each refusal (" + i + ")");
        Check(Solobackup.Due(true, true, true, false, 30, 20), "due: switch on, can save, tracked, 30 s alone");
        Check(!Solobackup.Due(false, true, true, false, 30, 20), "not due: switch off");
        Check(!Solobackup.Due(true, false, true, false, 30, 20), "not due: the game cannot save");
        Check(!Solobackup.Due(true, true, false, false, 30, 20), "not due: the host was never lost");
        Check(!Solobackup.Due(true, true, true, true, 30, 20), "not due: already made for this loss");
        Check(!Solobackup.Due(true, true, true, false, 19.9, 20), "not due: under the minimum");
        Check(Solobackup.Notice("Auto_2.zks", true).Contains("Auto_2.zks") && Solobackup.Notice("", false).Contains("no backup"), "the notice names the file, or says none was made");
    }

    static void Case(int port, string tag, double soloSeconds, bool on, bool canSave, bool expectBackup) {
        FeatureSwitches.Set(FeatureSwitches.SoloBackup, on);
        tag = tag + ": ";
        var hg = new RecoverFakeGame("sb-host" + port); var cg = new BackupFakeGame("sb-c" + port);
        var host = new Session(hg); var c = new Session(cg);
        host.ReadySaveMinutes = 0; host.AutoSendSaves = false; c.AutoCatchUp = false;
        MuteNet net = null;
        host.WrapTransport = t => net = new MuteNet(t);
        host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
        Until(() => c.Welcomed, 20, host, c);
        Until(() => c.SyncLight.Text.EndsWith("in step"), 30, host, c);
        Check(c.Welcomed, tag + "joined");
        // the host's game dies; the client plays on alone
        net.Muted = true; host.Stop(); Until(() => c.Mode == SessionMode.Offline, 10, c);
        Check(c.Mode == SessionMode.Offline && c.Rejoining, tag + "the host is lost without a goodbye and the client tries to get back (" + c.LeaveNotice + ")");
        Fast(soloSeconds, c);
        // a host comes back on the same port (a restarted game) with a save the client's progress is not in
        var hg2 = new RecoverFakeGame("sb-host2-" + port); var host2 = new Session(hg2);
        host2.ReadySaveMinutes = 0; host2.AutoSendSaves = false;
        host2.StartHost(port, "Hosty");
        Until(() => c.Welcomed, 60, host2, c);
        Check(c.Welcomed, tag + "the client is back with the host");
        int savesBefore = cg.SavesStarted, loadsBefore = cg.Loads;
        int savesAtLoad = -1, backupsAtLoad = -1; cg.OnLoad = () => { savesAtLoad = cg.SavesStarted; backupsAtLoad = cg.BackupsStarted; };
        if (!canSave) cg.CanSave = false;
        hg2.NextSave = new byte[] { 42, 42, 42, 42 };
        hg2.BeginSave(); host2.SendLatestSave();
        Until(() => cg.Loads > loadsBefore, canSave ? 15 : 40, host2, c);
        Check(cg.Loads == loadsBefore + 1 && cg.LoadedBytes != null && cg.LoadedBytes.SequenceEqual(new byte[] { 42, 42, 42, 42 }), tag + "the host's save is loaded (" + (cg.Loads - loadsBefore) + " loads)");
        if (expectBackup) {
            Check(cg.BackupsStarted == 1 && cg.SavesStarted == savesBefore && savesAtLoad == savesBefore + 0 && backupsAtLoad == 1, tag + "one backup was made, as a backup and not as a sync save, and before the load (" + cg.BackupsStarted + " backups, " + (cg.SavesStarted - savesBefore) + " sync saves, " + backupsAtLoad + " backups at the load)");
            Check(c.SoloBackupsMade == 1 && c.SoloBackupFile != "" && c.SoloBackupNotice.Contains(c.SoloBackupFile), tag + "the window line names the backup file (" + c.SoloBackupNotice + ")");
            Check(c.SoloBackupFile == "Manual_1_Coop_solo_backup.zks" && File.Exists(Path.Combine(cg.SaveFolder, c.SoloBackupFile)), tag + "and that file is there (" + c.SoloBackupFile + ")");
            Check(cg.Logs.Any(l => l.Contains("played") && l.Contains("on alone after losing the host")), tag + "the log says why");
        } else if (!canSave && on) {
            Check(cg.SavesStarted == savesBefore && c.SoloBackupsMade == 0 && c.SoloBackupNotice.Contains("no backup could be made"), tag + "no backup possible: the host's save is loaded after the wait and the window says so (" + c.SoloBackupNotice + ")");
        } else {
            Check(cg.SavesStarted == savesBefore && c.SoloBackupsMade == 0 && c.SoloBackupNotice == "", tag + "no backup made and nothing claimed (" + (cg.SavesStarted - savesBefore) + " saves)");
        }
        c.Stop(); host2.Stop();
    }

    /// <summary>A joined copy that never lost the host gets its ordinary save with no backup.</summary>
    static void NeverLost(int port) {
        FeatureSwitches.Set(FeatureSwitches.SoloBackup, true);
        var hg = new RecoverFakeGame("sb-host" + port); var cg = new RecoverFakeGame("sb-c" + port);
        var host = new Session(hg); var c = new Session(cg);
        host.ReadySaveMinutes = 0; host.AutoSendSaves = false; c.AutoCatchUp = false;
        host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
        Until(() => c.Welcomed, 20, host, c);
        Fast(40, host, c);
        int loads = cg.Loads, saves = cg.SavesStarted;
        hg.BeginSave(); host.SendLatestSave();
        Until(() => cg.Loads > loads, 15, host, c);
        Check(cg.Loads == loads + 1 && cg.SavesStarted == saves && c.SoloBackupsMade == 0, "never lost the host: the host's save loads and no backup is made");
        c.Stop(); host.Stop();
    }

    static CoopSaveRules.Entry E(string folder, string file, string name, int minutes, bool manual = true) {
        return new CoopSaveRules.Entry { Path = Path.Combine(folder, file), Name = name, Manual = manual, Time = new DateTime(2026, 12, 7, 12, 0, 0).AddMinutes(minutes) };
    }

    /// <summary>The two tidy-ups leave each other's saves alone, and the backups keep the newest few.</summary>
    static void Tidy() {
        string f = TestTemp.New("sb-tidy-saves");
        var backups = Enumerable.Range(1, 5).Select(i => E(f, "Manual_" + i + "_Coop_solo_backup.zks", Solobackup.SaveName + (i == 1 ? "" : " " + i), i)).ToList();
        var syncs = Enumerable.Range(10, 6).Select(i => E(f, "Manual_" + i + "_Coop_sync.zks", "Coop sync" + (i == 10 ? "" : " " + i), 100 + i)).ToList();
        var player = E(f, "Manual_30_My_save.zks", "My save", 200);
        var all = backups.Concat(syncs).Concat(new[] { player }).ToList();
        var ledger = all.Select(e => e.Path).ToList();   // even if the mod noted them all as its own
        Check(!CoopSaveRules.IsOwnName(Solobackup.SaveName) && !CoopSaveRules.IsOwnName("Coop solo backup 3") && !CoopSaveRules.IsOwnFileName("Manual_1_Coop_solo_backup.zks"), "a backup's name and file name are not a sync save's");
        var justMade = syncs[0].Path;
        var syncRemoved = CoopSaveRules.ToRemove(all, 2, f, ledger, justMade, Path.Combine(f, "Manual_99_in_play.zks"));
        Check(syncRemoved.Count > 0 && !syncRemoved.Any(e => Solobackup.IsBackupName(e.Name) || e.Path.Contains("solo_backup")), "the sync tidy-up removes sync saves but never a backup (" + syncRemoved.Count + " removed)");
        var syncAlone = CoopSaveRules.ToRemove(backups, 1, f, ledger, justMade, Path.Combine(f, "Manual_99_in_play.zks"));
        Check(syncAlone.Count == 0, "with only backups in the folder the sync tidy-up removes nothing");
        var gone = Solobackup.ToRemove(all, Solobackup.Keep, f, ledger, null);
        Check(gone.Count == 3 && gone.All(e => Solobackup.IsBackupName(e.Name)) && gone.All(e => e.Time <= backups[2].Time), "the backup tidy-up, before a new one, removes all but the newest " + (Solobackup.Keep - 1) + " backups and nothing else (" + gone.Count + ")");
        Check(Solobackup.ToRemove(all, Solobackup.Keep, f, new List<string>(), null).Count == 0, "backups the mod did not note as its own are never removed");
        Check(!Solobackup.ToRemove(all, Solobackup.Keep, f, ledger, backups[0].Path).Any(e => e.Path == backups[0].Path), "the save in play is never removed");
        Check(Solobackup.ToRemove(all, Solobackup.Keep, Path.Combine(f, "other"), ledger, null).Count == 0, "another folder is not touched");
    }
}

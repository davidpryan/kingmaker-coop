using System;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>Follow-up to #24 (switch "solobackup"): after the host drops and this copy plays on alone, a backup save is
/// made before the host's save replaces that progress on rejoin. Fake game over TCP, ports 13030 and up.</summary>
static class SolobackupTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[solobackup] " + what); if (!ok) failed++; }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }

    public static int Run() {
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
        var hg = new RecoverFakeGame("sb-host" + port); var cg = new RecoverFakeGame("sb-c" + port);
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
        int savesAtLoad = -1; cg.OnLoad = () => savesAtLoad = cg.SavesStarted;
        if (!canSave) cg.CanSave = false;
        hg2.NextSave = new byte[] { 42, 42, 42, 42 };
        hg2.BeginSave(); host2.SendLatestSave();
        Until(() => cg.Loads > loadsBefore, canSave ? 15 : 40, host2, c);
        Check(cg.Loads == loadsBefore + 1 && cg.LoadedBytes != null && cg.LoadedBytes.SequenceEqual(new byte[] { 42, 42, 42, 42 }), tag + "the host's save is loaded (" + (cg.Loads - loadsBefore) + " loads)");
        if (expectBackup) {
            Check(cg.SavesStarted == savesBefore + 1 && savesAtLoad == savesBefore + 1, tag + "one backup was made, and before the load (" + (cg.SavesStarted - savesBefore) + " saves, " + (savesAtLoad - savesBefore) + " at the load)");
            Check(c.SoloBackupsMade == 1 && c.SoloBackupFile != "" && c.SoloBackupNotice.Contains(c.SoloBackupFile), tag + "the window line names the backup file (" + c.SoloBackupNotice + ")");
            Check(c.SoloBackupFile != "" && File.Exists(Path.Combine(cg.SaveFolder, c.SoloBackupFile)), tag + "and that file is there (" + c.SoloBackupFile + ")");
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
}

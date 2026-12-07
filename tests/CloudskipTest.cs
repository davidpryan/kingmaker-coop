using System;
using System.Linq;
using KingmakerCoop;

/// <summary>Issue #351 (switch "cloudskip"): which saves the game's Steam Cloud copy is kept away from.</summary>
static class CloudskipTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[cloudskip] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); Wiring(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "CLOUDSKIP PASSED" : "CLOUDSKIP: " + failed + " FAILED");
        return failed;
    }

    static void Rules() {
        string sync = "/x/Saved Games/Manual_12_Coop_sync.zks";
        Check(Cloudskip.SkipSave(true, false, "Coop sync", sync), "a 'Coop sync' save is skipped");
        Check(Cloudskip.SkipSave(true, false, "Coop sync 3", "/x/Manual_12_Coop_sync_3.zks"), "'Coop sync 3' is skipped");
        Check(Cloudskip.SkipSave(true, false, null, sync), "by file name alone");
        Check(Cloudskip.SkipSave(true, false, "Coop sync", null), "by name alone");
        Check(Cloudskip.SkipSave(true, false, "Coop solo backup", "/x/Manual_7_Coop_solo_backup.zks"), "a 'Coop solo backup' save is skipped");
        Check(Cloudskip.SkipSave(true, false, "Coop solo backup 2", null) && Cloudskip.SkipSave(true, false, null, "/x/Manual_7_Coop_solo_backup_2.zks"), "a numbered solo backup, by name or by file name alone");
        Check(!Cloudskip.SkipSave(true, false, "Coop solo backup plan", "/x/Manual_8_Coop_solo_backup_plan.zks"), "a similar solo-backup name is not the mod's");
        Check(!Cloudskip.SkipSave(false, false, "Coop solo backup", "/x/Manual_7_Coop_solo_backup.zks"), "solo backup, switch off: left to the game");
        Check(!Cloudskip.SkipSave(true, false, "My save", "/x/Manual_1_My_save.zks"), "a player's own save is left to the game");
        Check(!Cloudskip.SkipSave(true, false, "Coop synchronised plan", "/x/Manual_2_Coop_synchronised_plan.zks"), "a similar name is not the mod's");
        Check(!Cloudskip.SkipSave(true, false, "Autosave", "/x/Auto_5.zks"), "an autosave is left to the game");
        Check(!Cloudskip.SkipSave(true, false, "", ""), "no name, no folder: left to the game");
        Check(!Cloudskip.SkipSave(false, false, "Coop sync", sync) && !Cloudskip.SkipSave(false, true, "x", "y"), "switch off: nothing is skipped");
        Check(Cloudskip.SkipSave(true, true, "My save", "/x/Manual_1_My_save.zks"), "a test copy: every save is skipped");
        Check(Cloudskip.SkipSave(true, false, "Coop sync", "bad\0path"), "an odd path does not throw");
        Check(Cloudskip.SkipPull(true, true) && !Cloudskip.SkipPull(true, false) && !Cloudskip.SkipPull(false, true), "pull is skipped only on a test copy with the switch on");
        Check(Cloudskip.Say("upload", "Coop sync", false).Contains("#351") && Cloudskip.Say("upload", "", true).Contains("test copy"), "the log line names the issue and the kind");
    }

    static void Wiring() {
        var info = FeatureSwitches.Find(FeatureSwitches.CloudSkip);
        Check(info != null && info.Name == "cloudskip" && info.Side == "both", "the switch 'cloudskip' exists");
        Check(new[] { "CloudRegisterPrefix", "CloudDeletePrefix", "CloudPullPrefix" }.All(p => HookOwners.Patches[p] == FeatureSwitches.CloudSkip && HookOwners.Patches.From(p) == "src/Cloudskip.cs"), "its three patches belong to it");
    }
}

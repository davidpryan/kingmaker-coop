using System;
using System.IO;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The Steam Cloud hooks (src/Game/GameBridge.Cloudskip.cs) belong to the switch "cloudskip" (see OwnerPart).</summary>
        static readonly OwnerPart CloudskipOwners = new OwnerPart(FeatureSwitches.CloudSkip, "src/Cloudskip.cs")
            .Patches("CloudRegisterPrefix", "CloudDeletePrefix", "CloudPullPrefix");
    }

    /// <summary>
    /// Issue #351 (switch "cloudskip"), free of game types. Kingmaker's own Steam Cloud copy of saves
    /// (SteamSavesReplicator) uploads every save the game writes and, before each upload, deletes the OLDEST cloud
    /// files when less than the save's size plus 1 MB is free. A co-op session writes a multi-megabyte "Coop sync"
    /// handoff save at each handoff, so on a nearly full cloud each one can push a real old save out. The mod's own
    /// saves are therefore kept out of the replicator: RegisterSave (upload) and DeleteSave (cloud delete) are skipped
    /// for a "Coop sync" save (the exact name and file name CoopSaveRules uses), so neither an upload nor the
    /// space-making deletion happens for it. Test copies (cloudoff part, GameBridge.Cloudoff.cs) are kept out of the
    /// cloud wholly, also PullUpdates, which would download into the real save folder.
    /// The solo backup ("Coop solo backup", switch "solobackup", src/Solobackup.cs) is the mod's too: a multi-megabyte
    /// save made at each handoff-with-solo-play, so it is kept out the same way.
    /// Every other save of the player is left to the game.
    /// </summary>
    public static class Cloudskip
    {
        /// <summary>
        /// Whether the replicator is to skip this save. name = SaveInfo.Name, folderName = SaveInfo.FolderName (the save's
        /// file path). testCopy: this copy is a test copy (the bot is enabled or savefolder.txt is in use).
        /// </summary>
        public static bool SkipSave(bool featureOn, bool testCopy, string name, string folderName)
        {
            if (!featureOn) return false;
            if (testCopy) return true;
            if (CoopSaveRules.IsOwnName(name) || Solobackup.IsBackupName(name)) return true;
            string file = null;
            try { file = string.IsNullOrEmpty(folderName) ? null : Path.GetFileName(folderName); } catch (Exception) { }
            return CoopSaveRules.IsOwnFileName(file) || Solobackup.IsBackupFileName(file);
        }

        /// <summary>Whether the replicator's PullUpdates is to be skipped: only on a test copy (a real player's cloud list is the game's).</summary>
        public static bool SkipPull(bool featureOn, bool testCopy) { return featureOn && testCopy; }

        /// <summary>The log line for a skip (one per kind, the caller says it once).</summary>
        public static string Say(string what, string name, bool testCopy)
        {
            return "Co-op: Steam Cloud " + what + " skipped for " + (testCopy ? "a test copy's save" : "the mod's own co-op save") + (string.IsNullOrEmpty(name) ? "" : " \"" + name + "\"") + " (#351)";
        }
    }
}

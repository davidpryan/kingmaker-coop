using System;
using System.IO;

namespace KingmakerCoop
{
    // Part of GameBridge: the "cloudoff" part (issue #351). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // Kingmaker keeps its own Steam Cloud copy of saves (SteamSavesReplicator): every save the game writes, in any
    // folder, is uploaded to the Steam account's cloud, and before each upload the oldest cloud files are deleted
    // when space is short. A test copy runs under the owner's Steam account, so its co-op and bot saves would go to
    // the owner's real cloud. On a test copy (Mods/KingmakerCoop/autotest/enable.txt: the test bot is enabled, or a
    // non-empty savefolder.txt) this part switches that copy off for this run, and logs it once; when neither file
    // is there any more it puts the game's own setting back. Real players (neither file) are not touched.
    //
    // The switch: SteamSavesReplicator.RegisterSave, DeleteSave, PullUpdates and Initialize each return at once when
    // GameVersion.Mode == BuildMode.Betatest (1) (checked in the 2.1.7b IL, as is "StoreManager.Store != Steam", which
    // is left alone: DLC and achievements read it). GameVersion.Mode is a static auto-property with a public setter,
    // set once from BuildModeUtility.GetBuildMode() (StreamingAssets' startup json) in GameVersion's static
    // constructor. In 2.1.7b it is read only by the replicator, by GameStarter.Awake (one "Startup options" log line
    // at start-up) and by GameVersion.GetVersion, which returns the same text for Release and Betatest (only
    // Development adds "-development"); nothing in Assembly-CSharp or -firstpass reads its backing field directly.
    // So Betatest changes nothing for the player but the cloud copy. Not a hook, not a reflection lookup.
    // Not known: whether the game pulls its cloud list (main menu save list) before the mod's first frame; an
    // upload or delete already started on a worker thread is not stopped. Nothing here has run in the game.
    public partial class GameBridge
    {
        float _cloudoffPoll = 99f;
        bool _cloudoffMine;   // this mod set Betatest (so it puts the game's own value back)
        string _cloudoffSaid = "";
        /// <summary>This copy is a test copy (as of the last check); read by the "cloudskip" part.</summary>
        internal bool CloudoffTestCopy;

        /// <summary>Every frame from Main (and once at load): every two seconds, the game's Steam Cloud copy of saves
        /// off while this copy is a test copy, back to the game's own setting when it no longer is.</summary>
        public void CloudoffTick(string modPath, float dt)
        {
            _cloudoffPoll += dt;
            if (_cloudoffPoll < 2f || string.IsNullOrEmpty(modPath)) return;
            _cloudoffPoll = 0;
            try { string why = CloudoffWhy(modPath); CloudoffTestCopy = why != ""; CloudoffApply(why); }
            catch (Exception ex) { Once("cloudoff", "Co-op: could not check or switch the game's Steam Cloud copy of saves: " + ex.Message); }
        }

        /// <summary>Why this copy is a test copy ("" when it is not).</summary>
        static string CloudoffWhy(string modPath)
        {
            if (File.Exists(Path.Combine(Path.Combine(modPath, "autotest"), "enable.txt"))) return "the test bot is enabled (autotest/enable.txt)";
            string folder = Path.Combine(modPath, "savefolder.txt");
            if (File.Exists(folder) && File.ReadAllText(folder).Trim().Length > 0) return "it has its own save folder (savefolder.txt)";
            if (File.Exists(Path.Combine(modPath, Pairtag.PairFile))) return "it belongs to a test pair (pair.txt)";
            return "";
        }

#if !COOP_STUBS
        void CloudoffApply(string why)
        {
            var now = Kingmaker.GameVersion.Mode;
            if (why != "")
            {
                if (now == Kingmaker.Utility.BuildMode.Betatest)
                {
                    if (!_cloudoffMine && _cloudoffSaid == "") { _cloudoffSaid = "already"; Log("Co-op: test copy (" + why + "): the game's Steam Cloud copy of saves is already off on this copy (#351)"); }
                    return;
                }
                Kingmaker.GameVersion.Mode = Kingmaker.Utility.BuildMode.Betatest;
                _cloudoffMine = true; _cloudoffSaid = why;
                Log("Co-op: test copy (" + why + "): the game's Steam Cloud copy of saves is switched off for this copy (#351): saves are written here as usual but not uploaded, and no cloud save is deleted or downloaded (game mode " + now + " -> Betatest)");
                return;
            }
            // Not a test copy (any more). Put back the game's own value, also after a reload of the mod (the new
            // copy of this part did not set it, but Betatest is not what the game started with).
            var own = Kingmaker.Utility.BuildModeUtility.IsRelease ? Kingmaker.Utility.BuildMode.Release
                : Kingmaker.Utility.BuildModeUtility.IsBeta ? Kingmaker.Utility.BuildMode.Betatest : Kingmaker.Utility.BuildMode.Development;
            if (now == Kingmaker.Utility.BuildMode.Betatest && own != Kingmaker.Utility.BuildMode.Betatest)
            {
                Kingmaker.GameVersion.Mode = own;
                Log("Co-op: no longer a test copy: the game's Steam Cloud copy of saves is back on (game mode Betatest -> " + own + "; #351)");
            }
            _cloudoffMine = false; _cloudoffSaid = "";
        }
#else
        void CloudoffApply(string why) { }
#endif
    }
}

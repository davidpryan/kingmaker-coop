using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    // Part of GameBridge: the "cloudskip" part (issue #351, switch "cloudskip"). The rule is Cloudskip (src/Cloudskip.cs).
    // Hooks (Main.InstallCloudskipHooks): SteamSavesReplicator.RegisterSave(SaveInfo), DeleteSave(SaveInfo) and
    // PullUpdates(), each skipped (prefix returns false) per the rule. Guessed, never run: the member and parameter names
    // (from the issue's IL reading), the namespace of the type, and that a skipped RegisterSave is harmless to the game
    // (it returns void and keeps no state the save list needs). Skipping DeleteSave only leaves a cloud copy that was
    // uploaded before this switch existed. Test copies are also off through GameBridge.Cloudoff.cs.
    public partial class GameBridge
    {
        readonly HashSet<string> _cloudskipSaid = new HashSet<string>();

        /// <summary>True when the replicator is to skip this save's upload or delete (logged once per kind).</summary>
        public bool CloudskipSkip(string what, Kingmaker.EntitySystem.Persistence.SaveInfo save)
        {
            if (save == null) return false;
            bool test = CloudoffTestCopy;
            if (!Cloudskip.SkipSave(FeatureSwitches.On(FeatureSwitches.CloudSkip), test, save.Name, save.FolderName)) return false;
            if (_cloudskipSaid.Add(what)) Log(Cloudskip.Say(what, save.Name, test));
            return true;
        }

        public bool CloudskipSkipPull()
        {
            if (!Cloudskip.SkipPull(FeatureSwitches.On(FeatureSwitches.CloudSkip), CloudoffTestCopy)) return false;
            if (_cloudskipSaid.Add("download")) Log(Cloudskip.Say("download", null, true));
            return true;
        }
    }
}

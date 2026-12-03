using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The DLC import hooks (src/Game/GameBridge.Dlcimport.cs) belong to the switch "dlcimporthost" (see OwnerPart).</summary>
        static readonly OwnerPart DlcimportOwners = new OwnerPart(FeatureSwitches.DlcImportHost, "src/Dlcimport.cs")
            .Patches("DlcOfferPrefix", "DlcDoImportPrefix", "DlcCancelImportPrefix");
    }

    /// <summary>
    /// Issue #374 (switch "dlcimporthost"), free of game types. The game's DLC imports (Varnhold's Lot into the main
    /// campaign) read the save list of the copy they run on. After every area load, Game.MaybeSuggestDLCImport looks for
    /// a DLC campaign save that can be imported and, when it finds one, raises ICampaignImportHandler.HandleImportFromDLC,
    /// which opens the import window (SaveInjectorInGameViewModel). Accepting runs DlcImportSettings.DoImport (adds the
    /// DLC to Player.ImportedCampaignSaves, builds the character, sets flags, runs OnImport); declining runs CancelImport
    /// (adds the DLC to ImportedCampaignSaves). On a joined copy all of that would happen on player 2's copy alone, from
    /// player 2's own saves. With the switch on, a joined copy does not open the window (one line says the host decides
    /// imports), and refuses DoImport and CancelImport from any path; the host's own import reaches it with the host's save.
    /// </summary>
    public static class Dlcimport
    {
        /// <summary>The game step a hook stands in front of.</summary>
        public enum Step { Offer, Import, Decline }

        /// <summary>The same offer line is shown again after this long at most (the game offers again after every area load).</summary>
        public const float LineSeconds = 300f;

        /// <summary>
        /// Null: the game's step runs. Otherwise the reason it is skipped on this copy. Only a joined copy (welcomed
        /// client) with the switch on skips; the host and a copy playing alone always run the game's own step.
        /// </summary>
        public static string Refuse(Step step, bool joinedClient, bool switchOn, string dlc)
        {
#if COOP_MUT
            if (Mut.On("dlcimport_host_refuses")) joinedClient = true;
#endif
            if (!joinedClient || !switchOn) return null;
            string what = DlcName(dlc);
            switch (step)
            {
                case Step.Offer: return "the host decides DLC imports: the " + what + " import is not offered on your copy; if the host imports, its save brings the result here";
                case Step.Import: return "the host decides DLC imports: the " + what + " import was not made on your copy; if the host imports, its save brings the result here";
                default: return "the host decides DLC imports: declining the " + what + " import is the host's choice";
            }
        }

        /// <summary>The on-screen key of a refusal (one line per step and DLC in <see cref="LineSeconds"/>).</summary>
        public static string Key(Step step, string dlc) { return "dlcimport-" + step.ToString().ToLowerInvariant() + "-" + (dlc ?? ""); }

        /// <summary>A DLC's name for players ("Varnhold" is Varnhold's Lot); other values as the game names them.</summary>
        public static string DlcName(string dlc)
        {
            if (string.IsNullOrEmpty(dlc)) return "DLC";
            if (dlc == "Varnhold") return "Varnhold's Lot";
            if (dlc == "Endless") return "Beneath the Stolen Lands";
            return dlc;
        }

        /// <summary>One DLC's import state on this copy, for the bot's "dlc-import-state".</summary>
        public sealed class Entry
        {
            public string Dlc = "";
            public bool Enabled, CanImport, Condition;
            /// <summary>DlcSaveImporter.GetBestSaveForDLC's count on this copy (-1: not read).</summary>
            public int Saves = -1;
        }

        /// <summary>"imported &lt;a,b or -&gt; Varnhold:on,can,cond,saves=1 ...", sorted by DLC name so both copies print alike.</summary>
        public static string State(IEnumerable<string> imported, IEnumerable<Entry> entries)
        {
            var im = new List<string>();
            if (imported != null) foreach (string s in imported) if (!string.IsNullOrEmpty(s)) im.Add(s);
            im.Sort(StringComparer.Ordinal);
            var list = new List<Entry>();
            if (entries != null) foreach (Entry e in entries) if (e != null) list.Add(e);
            list.Sort((a, b) => string.CompareOrdinal(a.Dlc, b.Dlc));
            var parts = new List<string> { "imported " + (im.Count == 0 ? "-" : string.Join(",", im.ToArray())) };
            foreach (Entry e in list)
                parts.Add(e.Dlc + ":" + (e.Enabled ? "on" : "off") + "," + (e.CanImport ? "can" : "cannot") + "," + (e.Condition ? "cond" : "nocond") + ",saves=" + (e.Saves < 0 ? "?" : e.Saves.ToString()));
            return string.Join(" ", parts.ToArray());
        }

        /// <summary>True when a DLC could be offered on this copy at the next area load (what Game.MaybeSuggestDLCImport checks).</summary>
        public static bool WouldOffer(Entry e, bool alreadyImported, bool runningThatCampaign)
        {
            return e != null && !alreadyImported && !runningThatCampaign && e.Enabled && e.CanImport && e.Condition && e.Saves > 0;
        }
    }
}

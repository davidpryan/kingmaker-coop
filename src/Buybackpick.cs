using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Game-free rule of the test bot's "buyback any" (GameBridge.Botshop.cs), PC rerun 2026-12-14 vendor-buyback:
    /// "C buyback any -> fail: no sold goods (with a SellTime) in Bokken's stock on this copy" after "H sell-mark".
    ///
    /// The game marks goods the party sold with ItemEntity.SellTime (VendorLogic.Deal). The mod copies a vendor's goods to
    /// the joined copies by blueprint and count ("vendor.stock"), not SellTime, so on a joined copy the host's sale is in the
    /// stock (the scenario's fingerprints agree) but never carries a SellTime. [IL, 2.1.7b] SellTime is read only by
    /// VendorLogic.CleanupStoreItems (drops sold trash older than CleanupStoreItemsFrequency when trading opens) and copied by
    /// ItemEntity's split; no price and no window reads it, so a joined player sees and buys the host's sold goods like any
    /// other, and the host (whose list wins on every vendor.ask) still drops them on time.
    ///
    /// So "any" picks the first good with a SellTime (a sale made on this copy) and, when there is none, the first good the
    /// host's last list for this vendor added here (on a joined copy: the host's sale arrives this way).
    /// </summary>
    public static class Buybackpick
    {
        /// <summary>Index of the good to buy back in the vendor's stock, or -1. guids[i] and sold[i] describe the stock's i-th
        /// good (blueprint, has a SellTime); hostAdded: the blueprints the host's last list for this vendor added here (or null).</summary>
        public static int Pick(IList<string> guids, IList<bool> sold, ICollection<string> hostAdded)
        {
            int n = guids == null ? 0 : guids.Count;
            for (int i = 0; i < n; i++) if (guids[i] != null && sold != null && i < sold.Count && sold[i]) return i;
            if (hostAdded == null || hostAdded.Count == 0) return -1;
            for (int i = 0; i < n; i++) if (guids[i] != null && hostAdded.Contains(guids[i])) return i;
            return -1;
        }

        /// <summary>How the pick was made, for the step's answer.</summary>
        public static string How(bool sold) { return sold ? "sold here (SellTime)" : "added here by the host's goods list (the host's sale; SellTime is not copied)"; }
    }
}

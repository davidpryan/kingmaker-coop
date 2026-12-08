using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Words the joined copy shows after losing the host or when the host's save will not load (gaps 3, 5, 6). Game-free.
    /// </summary>
    public static class Rejoinnote
    {
        /// <summary>Shown instead of "Receiving the host's save... NN%" when the host goes away mid transfer.</summary>
        public const string TransferCut = "The host's save stopped arriving (the host is gone); the part received was removed.";

        /// <summary>
        /// A rejoin is a newcomer's join: the host's save is loaded and replaces what this copy did alone (there is no host
        /// migration). Said at the loss, while the player can still choose to save elsewhere.
        /// </summary>
        public static string SoloReplaced(bool backupOn)
        {
            return "When you rejoin, the host's save replaces anything you do alone; "
                + (backupOn ? "a backup save of your solo play is made first when the game is quiet, but save it under your own name if it matters."
                            : "save it under your own name first if you want to keep it.");
        }

        /// <summary>
        /// The player's line when the host's save was stored but would not load here. When the host's welcome noted a DLC or
        /// game version difference (Warnings), that is named as the likely cause; else only the log is pointed to.
        /// </summary>
        public static string LoadFailed(IEnumerable<string> warnings)
        {
            string cause = null;
            if (warnings != null)
                foreach (string w in warnings)
                {
                    if (string.IsNullOrEmpty(w)) continue;
                    int dash = w.IndexOf(" - ", StringComparison.Ordinal), end = w.IndexOf(". Expect", StringComparison.Ordinal);
                    string body = dash >= 0 && end > dash ? w.Substring(dash + 3, end - dash - 3) : w;
                    var parts = body.Split(new[] { "; " }, StringSplitOptions.RemoveEmptyEntries)
                        .Where(x => x.StartsWith("DLC only", StringComparison.Ordinal) || x.StartsWith("game version", StringComparison.Ordinal)).ToList();
                    if (parts.Count > 0) { cause = string.Join("; ", parts.ToArray()); break; }
                }
            string head = "The host's save would not load on this copy";
            if (cause == null) return head + " (see the log). Open Load Game and load the newest co-op save, or press 'Sync to Host'.";
            return head + ". Likely cause: " + cause + ". Make both copies match (same game version, same DLC), then press 'Sync to Host'.";
        }
    }
}

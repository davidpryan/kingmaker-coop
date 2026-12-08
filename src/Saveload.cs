using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace KingmakerCoop
{
    /// <summary>
    /// Game-free rules for the test bot's "load an existing save" words (thread "saveload", written 2026-12-08, never run in the game):
    /// which save of the player's own to load when a scenario says "the newest quicksave", "the newest autosave" or "the newest
    /// plain manual save", and what the one-line answers say. The game part is src/Game/GameBridge.Botloadsave.cs.
    /// "Existing" means a save the mod did not write: one made by a single-player game without the mod, by the game's own
    /// quicksave or autosave, or by a player in a game with the mod's session off. The mod's own saves ("Coop sync", "Coop auto
    /// backup", "Coop fixture", "Coop handed over", "Coop soak", "Coop solo backup", "Coop backup") are never picked, so a
    /// scenario cannot mistake a handoff save for the player's own.
    /// </summary>
    public static class Saveload
    {
        /// <summary>SaveInfo.SaveType in 2.1.7b: Manual 0, Quick 1, Auto 2, Remote 3, Bugreport 4, IronMan 5, ForImport 6.</summary>
        public const int Manual = 0, Quick = 1, Auto = 2, Remote = 3, Bugreport = 4, IronMan = 5, ForImport = 6;

        public sealed class Row
        {
            public string Path = "", Name = "";
            public int Type;
            public DateTime Time;
            /// <summary>SaveInfo.CompatibilityVersion and the game's CurrentCompatibilityVersion (0 when not read).</summary>
            public int Compat, CurrentCompat;
            /// <summary>SaveInfo.CampaignDLC, "" for the main campaign.</summary>
            public string Campaign = "";
            public string Area = "";
        }

        public const string OwnPrefix = "Coop ";

        /// <summary>The mod's own save by its name ("Coop sync", "Coop sync 3", "Coop auto backup chapter", ...).</summary>
        public static bool IsModSave(string name)
        {
            return name != null && name.TrimStart().StartsWith(OwnPrefix, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Kind word to SaveType; -1 when the word is not one of manual, quick, auto, import.</summary>
        public static int KindOf(string word)
        {
            switch ((word ?? "").Trim().ToLowerInvariant())
            {
                case "manual": case "plain": return Manual;
                case "quick": case "quicksave": return Quick;
                case "auto": case "autosave": return Auto;
                case "import": return ForImport;
                default: return -1;
            }
        }

        public static string KindWord(int type)
        {
            switch (type)
            {
                case Manual: return "manual";
                case Quick: return "quick";
                case Auto: return "auto";
                case Remote: return "remote";
                case Bugreport: return "bugreport";
                case IronMan: return "ironman";
                case ForImport: return "import";
                default: return "type" + type.ToString(CultureInfo.InvariantCulture);
            }
        }

        /// <summary>
        /// The save to load: the newest (older: the second newest) of the player's own saves of this kind in the main campaign.
        /// Rows without a path, the mod's own saves and DLC-campaign saves (campaign "" only; a DLC save has its own scenario) are
        /// left out. Null when there is none; why says which rule found nothing.
        /// </summary>
        public static Row Pick(IEnumerable<Row> rows, int type, bool older, string campaign, out string why)
        {
            why = null;
            if (rows == null) { why = "no list of saves"; return null; }
            string camp = campaign ?? "";
            List<Row> own = rows.Where(r => r != null && !string.IsNullOrEmpty(r.Path) && r.Type == type && !IsModSave(r.Name)
                                            && string.Equals(r.Campaign ?? "", camp, StringComparison.OrdinalIgnoreCase))
                                .OrderByDescending(r => r.Time).ToList();
            int want = older ? 1 : 0;
            if (own.Count <= want)
            {
                why = "no " + (older ? "second newest " : "") + KindWord(type) + " save of the player's own in " + (camp == "" ? "the main campaign" : "the " + camp + " campaign") + " (" + own.Count + " found)";
                return null;
            }
            return own[want];
        }

        /// <summary>One line for the report: counts per kind (the mod's own apart), then the newest of each own kind.</summary>
        public static string Describe(IEnumerable<Row> rows, DateTime now)
        {
            var all = (rows ?? new List<Row>()).Where(r => r != null).ToList();
            int mod = all.Count(r => IsModSave(r.Name));
            var sb = new StringBuilder("ok: ").Append(all.Count).Append(" save(s): ");
            var parts = new List<string>();
            foreach (var g in all.Where(r => !IsModSave(r.Name)).GroupBy(r => r.Type).OrderBy(g => g.Key))
            {
                Row n = g.OrderByDescending(r => r.Time).First();
                string stale = n.Compat > 0 && n.CurrentCompat > 0 && n.Compat < n.CurrentCompat ? " older-format" : "";
                string camp = string.IsNullOrEmpty(n.Campaign) ? "" : " campaign=" + n.Campaign.Replace(' ', '_');
                parts.Add(KindWord(g.Key) + "=" + g.Count() + " (newest '" + Clean(n.Name) + "' " + Age(now - n.Time) + stale + camp + ")");
            }
            sb.Append(parts.Count == 0 ? "none of the player's own" : string.Join("; ", parts.ToArray()));
            sb.Append("; the mod's own ").Append(mod);
            int dlc = all.Count(r => !IsModSave(r.Name) && !string.IsNullOrEmpty(r.Campaign));
            if (dlc > 0) sb.Append("; DLC campaign saves ").Append(dlc);
            return sb.ToString();
        }

        /// <summary>The verdict of "loaded-save": the save in play is of the wanted kind and not the mod's own.</summary>
        public static string Verdict(string wantedKind, string loadedName, int loadedType, string loadedPath, string loadedFileName)
        {
            if (string.IsNullOrEmpty(loadedPath)) return "fail: no save is known to be in play (the mod was loaded after it, or nothing was loaded)";
            int want = KindOf(wantedKind);
            if (want < 0) return "fail: loaded-save <manual|quick|auto|import>";
            string what = "'" + Clean(loadedName) + "' (" + KindWord(loadedType) + ", " + (loadedFileName ?? "") + ")";
            if (IsModSave(loadedName)) return "fail: the save in play is the mod's own " + what + "; the host's load of an existing save was replaced by a co-op save, or the load did not happen";
            if (loadedType != want) return "fail: the save in play is " + what + ", not a " + KindWord(want) + " save";
            return "ok: the save in play is " + what;
        }

        static string Clean(string s) { return (s ?? "").Replace('\n', ' ').Replace('\r', ' ').Replace(';', ','); }

        static string Age(TimeSpan t)
        {
            if (t < TimeSpan.Zero) return "from the future";
            if (t.TotalMinutes < 90) return ((int)t.TotalMinutes).ToString(CultureInfo.InvariantCulture) + " min old";
            if (t.TotalHours < 48) return ((int)t.TotalHours).ToString(CultureInfo.InvariantCulture) + " h old";
            return ((int)t.TotalDays).ToString(CultureInfo.InvariantCulture) + " d old";
        }
    }
}

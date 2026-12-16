using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Game-free rules of the kingdom risk shortcuts of the test bot (src/Game/GameBridge.BotKingdomRisk.cs): how a long
    /// speed-up is asked for, how a stat is named and bounded, and how the kingdom's numbers are written as single
    /// tokens so that "expect-same stats" (src/TestBot.cs WordsAfter, which compares words) can compare two copies.
    /// The scenarios kingdom-chain, kingdom-roll, kingdom-advisor-quit, kingdom-projects, kingdom-gameover,
    /// kingdom-artisan and kingdom-coronation use them (docs/risks/wiki-systems.md entries 1, 2, 6, A, B, C).
    /// </summary>
    public static class Kingdomrisk
    {
        /// <summary>The most kingdom days one "kingdom-days" step passes (a long speed-up: a project, an artisan's wait).</summary>
        public const int MaxDays = 120;

        /// <summary>The most a stat may be set to (the game's own stat ranks stop well below).</summary>
        public const int MaxStat = 500;

        /// <summary>"kingdom-days &lt;n&gt;" with n in 1..MaxDays. Null when fine, else a "fail:" answer.</summary>
        public static string Days(string[] w, out int days)
        {
            days = 0;
            if (w.Length < 2) return "fail: " + (w.Length > 0 ? w[0] : "kingdom-days") + " <n>: how many kingdom days (1 to " + MaxDays + ")";
            if (!int.TryParse(w[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out days) || days < 1 || days > MaxDays)
                return "fail: " + w[0] + " " + w[1] + ": the number of kingdom days must be 1 to " + MaxDays;
            return null;
        }

        /// <summary>"kingdom-stat &lt;name|number&gt; &lt;value&gt;": the stat's word and the new value. Null when fine, else a "fail:" answer.</summary>
        public static string StatArgs(string[] w, out string stat, out int value)
        {
            stat = null; value = 0;
            if (w.Length < 3) return "fail: kingdom-stat <stat name or number> <value 0 to " + MaxStat + ">";
            stat = w[1];
            if (!int.TryParse(w[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out value) || value < 0 || value > MaxStat)
                return "fail: kingdom-stat " + w[1] + " " + w[2] + ": the value must be 0 to " + MaxStat;
            return null;
        }

        /// <summary>
        /// Which of the stat names a script word means: an exact name (any case), else the only name starting with it,
        /// else the only one containing it. -1 when none or several match, with <paramref name="why"/>.
        /// </summary>
        public static int StatChoice(IList<string> names, string word, out string why)
        {
            why = null;
            if (string.IsNullOrEmpty(word)) { why = "no stat named"; return -1; }
            for (int i = 0; i < names.Count; i++) if (string.Equals(names[i], word, StringComparison.OrdinalIgnoreCase)) return i;
            foreach (Func<string, bool> match in new Func<string, bool>[] { n => n.StartsWith(word, StringComparison.OrdinalIgnoreCase), n => n.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0 })
            {
                var hits = new List<int>();
                for (int i = 0; i < names.Count; i++) if (match(names[i])) hits.Add(i);
                if (hits.Count == 1) return hits[0];
                if (hits.Count > 1) { why = "'" + word + "' fits several stats (" + string.Join(", ", hits.Select(i => names[i]).ToArray()) + ")"; return -1; }
            }
            why = "no stat is named like '" + word + "' (" + string.Join(", ", names.ToArray()) + ")";
            return -1;
        }

        /// <summary>Name:value:rank pairs joined by commas, no spaces: one word for expect-same.</summary>
        public static string StatsToken(IList<string> names, IList<int> values, IList<int> ranks)
        {
            var parts = new List<string>();
            for (int i = 0; i < names.Count; i++) parts.Add(Word(names[i]) + ":" + values[i].ToString(CultureInfo.InvariantCulture) + ":" + ranks[i].ToString(CultureInfo.InvariantCulture));
            return parts.Count == 0 ? "none" : string.Join(",", parts.ToArray());
        }

        /// <summary>A name or list of names as one word (spaces to '_', empty to "none"), each separated by commas.</summary>
        public static string ListToken(IEnumerable<string> items)
        {
            var parts = (items ?? new string[0]).Select(Word).ToList();
            return parts.Count == 0 ? "none" : string.Join(",", parts.ToArray());
        }

        /// <summary>One word out of any text: spaces, commas and colons become '_' ; empty becomes "none".</summary>
        public static string Word(string s)
        {
            if (string.IsNullOrEmpty(s)) return "none";
            var c = s.Trim().ToCharArray();
            for (int i = 0; i < c.Length; i++) if (char.IsWhiteSpace(c[i]) || c[i] == ',' || c[i] == ':' || c[i] == ';') c[i] = '_';
            return c.Length == 0 ? "none" : new string(c);
        }

        /// <summary>
        /// How many "every N days" penalties an ignored event has charged over a stretch of days (N from the game's text,
        /// 14 on the wiki's throne-room events, 2 for the Bald Hilltop chain); what a scenario's header expects.
        /// </summary>
        public static int Ticks(int fromDay, int toDay, int every)
        {
            if (every < 1 || toDay <= fromDay) return 0;
            return toDay / every - fromDay / every;
        }

        /// <summary>
        /// "kingdom-artisan-gift [collect]" after the gift was asked for (PC job 2026-12-16 hollow68, kingdom-artisan: "the game
        /// made no gift ... ends0"). [IL 2.1.7b] Artisan.ScheduleProoduction makes nothing while no tier is unlocked
        /// (TiersUnlocked all false), and HasGift needs CurrentDay &gt;= ProductionEndsOn and CanCollectGift. So the ask is "ok"
        /// once something is in production (the gift is days away), and "collect" fails, naming the day, while it is not ready.
        /// </summary>
        public static string GiftAnswer(bool collect, bool hasGift, int inProduction, int day, int endsOn, string line)
        {
            if (hasGift) return null;   // ready: the caller collects it
            if (inProduction <= 0) return (collect ? "fail: " : "skip: ") + "the game made no gift for " + line + " (nothing in production: no tier unlocked, or its deck gave nothing)";
            if (collect) return "fail: the gift of " + line + " is not ready: day " + day + (day < endsOn ? ", ready on day " + endsOn : ", its collect conditions (CanCollectGift) are not met");
            return "ok: gift asked from " + line + ": " + inProduction + " item(s) in production, ready on day " + endsOn + " (now " + day + "); pass kingdom days, then `kingdom-artisan-gift collect`";
        }
    }
}

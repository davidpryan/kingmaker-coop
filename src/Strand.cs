using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Risk list item H ("quests with timers and chapter order: stranded states", docs/risks/wiki-systems.md, PR 613),
    /// free of game types. A chapter change leaves some quests open that can no longer be finished (Second Breath without the
    /// berries: "not failed, not solved"). The host's quest state is the truth, however broken, and the joined copy's repair
    /// (GameBridge.Repair.cs, "story.quests") copies it towards the host in either direction; what must never happen is the
    /// joined copy "fixing" a stranded or failed quest on its own (back to Started), or the chapter going backwards.
    /// This file reads two quest reports and says which of those happened. The report is the bot's "quest-print": one word,
    /// "quests q=state,..." with no spaces; states are the game's quest numbers (0 none, 1 started, 2 completed, 3 failed,
    /// the range the repair accepts) [guess for the names].
    /// </summary>
    public static class Strand
    {
        public const int None = 0, Started = 1, Completed = 2, Failed = 3;

        public static string StateName(int s) { return s == None ? "none" : s == Started ? "started" : s == Completed ? "completed" : s == Failed ? "failed" : "?" + s; }

        /// <summary>"name=state" entries, sorted by name (ordinal), for the bot word. Names lose spaces, commas and '='.</summary>
        public static string Word(IEnumerable<KeyValuePair<string, int>> quests)
        {
            var list = (quests ?? Enumerable.Empty<KeyValuePair<string, int>>())
                .Select(kv => new KeyValuePair<string, int>(Clean(kv.Key), kv.Value)).OrderBy(kv => kv.Key, StringComparer.Ordinal).ToList();
            return "quests " + (list.Count == 0 ? "-" : string.Join(",", list.Select(kv => kv.Key + "=" + kv.Value.ToString(CultureInfo.InvariantCulture)).ToArray()));
        }

        static string Clean(string n) { return string.IsNullOrEmpty(n) ? "?" : n.Replace(' ', '_').Replace(',', '_').Replace('=', '_'); }

        public static Dictionary<string, int> Read(string word)
        {
            var d = new Dictionary<string, int>();
            if (word == null) return d;
            string w = word.StartsWith("quests ", StringComparison.Ordinal) ? word.Substring(7) : word;
            if (w == "-" || w.Length == 0) return d;
            foreach (string part in w.Split(','))
            {
                int eq = part.LastIndexOf('='), s;
                if (eq > 0 && int.TryParse(part.Substring(eq + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out s)) d[part.Substring(0, eq)] = s;
            }
            return d;
        }

        /// <summary>
        /// Differences between the host's report and a joined copy's, one line each. A quest the joined copy holds as Started
        /// where the host has it Completed or Failed is marked REVIVED: the copy "fixed" what the host closed. Empty when
        /// the copies agree.
        /// </summary>
        public static List<string> Differences(Dictionary<string, int> host, Dictionary<string, int> joined)
        {
            var lines = new List<string>();
            foreach (string q in host.Keys.Union(joined.Keys).OrderBy(x => x, StringComparer.Ordinal))
            {
                int h = host.ContainsKey(q) ? host[q] : None, j = joined.ContainsKey(q) ? joined[q] : None;
                if (h == j) continue;
                bool revived = j == Started && (h == Failed || h == Completed);
                lines.Add(q + ": host " + StateName(h) + ", joined " + StateName(j) + (revived ? " (REVIVED on the joined copy: it started again what the host finished or failed)" : ""));
            }
            return lines;
        }

        /// <summary>
        /// A stranded quest as the risk names it: open (Started) on both copies after the chapter moved past the quest's
        /// chapter. The bot passes the chapter the quest belongs to (from the scenario) and the chapter now.
        /// </summary>
        public static bool IsStranded(int state, int questChapter, int chapterNow) { return state == Started && chapterNow > questChapter; }

        /// <summary>
        /// The bot's "chapter-set &lt;n&gt;": only forward (the game's SwitchChapter writes Max(current, new)). Player.Chapter
        /// is chapter x 10 + part (11, 21, ... 71; see Fixture.ChapterOf), so 1 to 9 names a chapter and sets its first part
        /// (3 -> 31), and 10 to 99 is the game's own value. <paramref name="chapter"/> is the value to write. Null when fine.
        /// </summary>
        public static string CheckChapterSet(string[] w, int current, out int chapter)
        {
            chapter = 0;
            int n;
            if (w == null || w.Length < 2 || !int.TryParse(w[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out n) || n < 1 || n > 99)
                return "fail: chapter-set <1-9 | 10-99> (a chapter, or the game's chapter x 10 + part; host only; forward only, as the story's SwitchChapter action)";
            chapter = n < 10 ? n * 10 + 1 : n;
            if (chapter < current) return "skip: Player.Chapter is " + current + " already (chapter " + Fixture.ChapterOf(current) + "); the game's SwitchChapter never goes back";
            return null;
        }
    }
}

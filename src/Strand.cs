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
        /// The game's chapter is a code, not 1..7: the area scripts' SwitchChapter actions carry 11 (Oleg's Trading Post) and 71 (First
        /// World capital square), and the kingdom flags are KTC21, KTC31 ... (chapter, part). 1..9 means the start of that chapter
        /// (n*10+1); 10..99 is a raw code. [data: only 11 and 71 read, 21..61 are the pattern]
        /// </summary>
        public static int ChapterCode(int n) { return n < 10 ? n * 10 + 1 : n; }

        /// <summary>The bot's "chapter-set &lt;n&gt;": 1 to 9 (the chapter's first part) or a raw code 11 to 99, and only forward (the game's SwitchChapter writes Max(current, new)). <paramref name="chapter"/> is the code. Null when fine.</summary>
        public static string CheckChapterSet(string[] w, int current, out int chapter)
        {
            chapter = 0;
            if (w == null || w.Length < 2 || !int.TryParse(w[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out chapter) || chapter < 1 || chapter > 99 || chapter == 10)
                return "fail: chapter-set <1-9 or a code 11-99> (host only; forward only, as the story's SwitchChapter action)";
            chapter = ChapterCode(chapter);
            if (chapter < current) return "skip: the chapter is " + current + " already; the game's SwitchChapter never goes back";
            return null;
        }
    }
}

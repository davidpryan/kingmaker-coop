using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "storychoice" (docs/risks/walkthrough-early.md 17, walkthrough-middle.md 34 to 37): the rule of the test bot's
    /// "choice-print" report. After a one-way story choice (an Ancient Curse branch, the Hour of Rage alliance, an event
    /// keyed to leaving a dungeon, an alignment-keyed faction quest, a companion removed by a refused event) the two copies
    /// must hold the same flags, quests, etudes, kingdom events, roster entries and alignment. The report cuts each of those into one
    /// section, a sorted list of "name=value" entries filtered by name parts, and gives each section as "count:hash" so a
    /// scenario compares it with "expect-same". The entries themselves go to the log (a mismatch is then a diff of two logs).
    /// Game-free; the game side is src/Game/GameBridge.Botchoice.cs.
    /// </summary>
    public static class Storychoice
    {
        /// <summary>The sections, in the order of the line.</summary>
        public static readonly string[] Sections = { "flags", "quests", "etudes", "events", "roster", "align" };

        /// <summary>Most entries of a section written to the log.</summary>
        public const int LogEntries = 200;

        /// <summary>"a|b" or "a b" (the words of an action) to the parts that filter names; empty: no filter (everything).</summary>
        public static string[] Parts(string[] words, int from)
        {
            if (words == null || words.Length <= from) return new string[0];
            return string.Join(" ", words.Skip(from).ToArray()).Split('|').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
        }

        /// <summary>True when the name holds one of the parts (case ignored) or there is no part.</summary>
        public static bool Matches(string name, string[] parts)
        {
            if (parts == null || parts.Length == 0) return true;
            if (name == null) return false;
            foreach (string p in parts) if (name.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>One entry as it is compared: no spaces (the bot's words), no ';' or ':' inside the name.</summary>
        public static string Entry(string name, string value)
        {
            string n = (name ?? "?").Replace(' ', '_').Replace(';', '_').Replace(':', '_');
            string v = (value ?? "").Replace(' ', '_').Replace(';', '_');
            return n + "=" + v;
        }

        /// <summary>The entries kept by the filter, sorted by ordinal comparison (so both copies order them the same way), no duplicates.</summary>
        public static List<string> Select(IEnumerable<KeyValuePair<string, string>> all, string[] parts)
        {
            var set = new SortedSet<string>(StringComparer.Ordinal);
            if (all != null) foreach (var kv in all) if (Matches(kv.Key, parts)) set.Add(Entry(kv.Key, kv.Value));
            return set.ToList();
        }

        /// <summary>FNV-1a over the sorted entries, 8 hex digits; the same on every machine and run.</summary>
        public static string Hash(IList<string> sortedEntries)
        {
            uint h = 2166136261;
            if (sortedEntries != null)
                foreach (string e in sortedEntries)
                {
                    foreach (char c in e) { h ^= c; h *= 16777619; }
                    h ^= ';'; h *= 16777619;
                }
            return h.ToString("x8", CultureInfo.InvariantCulture);
        }

        /// <summary>"count:hash" of a section; "0:-" when it has no entry (so an empty section reads the same everywhere).</summary>
        public static string Token(IList<string> sortedEntries)
        {
            int n = sortedEntries == null ? 0 : sortedEntries.Count;
            return n == 0 ? "0:-" : n.ToString(CultureInfo.InvariantCulture) + ":" + Hash(sortedEntries);
        }

        /// <summary>The report line: "choice flags 3:1a2b3c4d quests 0:- ..." for the sections given (in the order of <see cref="Sections"/>).
        /// A section that this copy could not read is "n/a": two copies that both cannot read it still agree, and the log says why.</summary>
        public static string Line(IDictionary<string, List<string>> sections)
        {
            var sb = new StringBuilder("choice");
            foreach (string s in Sections)
            {
                List<string> list;
                sb.Append(' ').Append(s).Append(' ');
                sb.Append(sections != null && sections.TryGetValue(s, out list) && list != null ? Token(list) : "n/a");
            }
            return sb.ToString();
        }

        /// <summary>True when "expect-same <section>" would read a one-word token after the section's name (what the bot's WordsAfter does).</summary>
        public static bool WordsAfterOk(string line, string section)
        {
            string t = TestBot.WordsAfter(line, section, 1);
            return !string.IsNullOrEmpty(t) && t.IndexOf(' ') < 0;
        }

        /// <summary>The entries that are in one list and not in the other, for a log line about two copies' lists ("only-here a=1; only-there b=2").
        /// Both lists are sorted by <see cref="Select"/>; the answer is "same" when they agree.</summary>
        public static string Diff(IList<string> here, IList<string> there)
        {
            var a = new HashSet<string>(here ?? new List<string>()); var b = new HashSet<string>(there ?? new List<string>());
            var onlyA = a.Where(x => !b.Contains(x)).OrderBy(x => x, StringComparer.Ordinal).ToList();
            var onlyB = b.Where(x => !a.Contains(x)).OrderBy(x => x, StringComparer.Ordinal).ToList();
            if (onlyA.Count == 0 && onlyB.Count == 0) return "same";
            return "only-here " + (onlyA.Count == 0 ? "-" : string.Join(";", onlyA.ToArray())) + " only-there " + (onlyB.Count == 0 ? "-" : string.Join(";", onlyB.ToArray()));
        }

        /// <summary>The log text of a section: its name, the count and the entries (at most <see cref="LogEntries"/>), for a diff of two logs.</summary>
        public static string LogText(string section, IList<string> entries)
        {
            int n = entries == null ? 0 : entries.Count;
            return section + " " + n + ": " + (n == 0 ? "-" : string.Join(";", entries.Take(LogEntries).ToArray())) + (n > LogEntries ? ";... (" + (n - LogEntries) + " more)" : "");
        }
    }
}

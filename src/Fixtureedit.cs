using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Fixture edits for the test bot: the rules behind <c>H fixture-set ...</c> and <c>H fixture-find ...</c>, which build a
    /// later-chapter fixture from the early save by setting story state the way the game's own actions do (no playing).
    /// Game-free: parsing, name matching and the number rules. The game side is src/Game/GameBridge.BotFixtureEdit.cs.
    /// A fixture made this way is SYNTHETIC: the game's scripts did not run, so it is only as good as the state set here.
    /// Each recipe scenario says what it set; compare with a real save before calling a difference a co-op bug.
    /// </summary>
    public static class Fixtureedit
    {
        public enum Kind { Chapter, Day, KingdomDay, KingdomSyncDay, Flag, Unflag, Objective }

        public class Edit
        {
            public Kind Kind;
            public int Number;        // chapter, day, flag value (default 1)
            public string Name;       // flag or objective name (exact, or a part that matches one name)
            public string Verb;       // objective: give, complete, fail, reset
        }

        public static readonly string[] ObjectiveVerbs = { "give", "complete", "fail", "reset" };
        public const int MaxChapter = 9;
        // The game's chapter numbers are codes, not 1..7: the scripts' SwitchChapter actions in the area blueprints carry 11 (Oleg's
        // Trading Post) and 71 (the First World capital square, "c7_before"), and the kingdom flags are named KTC21, KTC22, KTC31 ...
        // (chapter, part). So "fixture-set chapter 3" means the start of chapter 3, code 31; 10..99 is taken as the raw code. [data: two
        // switches seen; 21, 31, 41, 51, 61 are the pattern, not read]
        public const int FirstPartOffset = 1;
        /// <summary>The code for a chapter number: 1..9 -> n*10+1 (the first part), 10..99 as given.</summary>
        public static int ChapterCode(int n) { return n < 10 ? n * 10 + FirstPartOffset : n; }
        public const int MaxDay = 5000;

        public const string Usage = "fixture-set chapter <n> | day <n> | kingdom-day <n> | kingdom-sync-day | flag <name> [value] | unflag <name> | objective <name> give|complete|fail|reset";

        /// <summary>Reads the words of a "fixture-set" line (w[0] is "fixture-set"). Null with <paramref name="error"/> set when it does not read.</summary>
        public static Edit Parse(string[] w, out string error)
        {
            error = null;
            if (w == null || w.Length < 2) { error = "usage: " + Usage; return null; }
            int n;
            switch (w[1])
            {
                case "chapter":
                    if (w.Length != 3 || !int.TryParse(w[2], NumberStyles.None, CultureInfo.InvariantCulture, out n) || n < 1 || n > 99 || (n >= 10 && n < 11)) { error = "usage: fixture-set chapter <1.." + MaxChapter + " (start of that chapter) or the raw code 11..99>"; return null; }
                    return new Edit { Kind = Kind.Chapter, Number = ChapterCode(n) };
                case "day":
                    if (w.Length != 3 || !int.TryParse(w[2], NumberStyles.None, CultureInfo.InvariantCulture, out n) || n < 1 || n > MaxDay) { error = "usage: fixture-set day <1.." + MaxDay + ">  (the game's day number, as the deadlines count it)"; return null; }
                    return new Edit { Kind = Kind.Day, Number = n };
                case "kingdom-day":
                    if (w.Length != 3 || !int.TryParse(w[2], NumberStyles.None, CultureInfo.InvariantCulture, out n) || n > MaxDay) { error = "usage: fixture-set kingdom-day <0.." + MaxDay + ">"; return null; }
                    return new Edit { Kind = Kind.KingdomDay, Number = n };
                case "kingdom-sync-day":
                    if (w.Length != 2) { error = "usage: fixture-set kingdom-sync-day"; return null; }
                    return new Edit { Kind = Kind.KingdomSyncDay };
                case "flag":
                    if (w.Length < 3 || w.Length > 4 || !NameOk(w[2])) { error = "usage: fixture-set flag <name> [value]"; return null; }
                    n = 1;
                    if (w.Length == 4 && !int.TryParse(w[3], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n)) { error = "the flag value must be a whole number"; return null; }
                    return new Edit { Kind = Kind.Flag, Name = w[2], Number = n };
                case "unflag":
                    if (w.Length != 3 || !NameOk(w[2])) { error = "usage: fixture-set unflag <name>"; return null; }
                    return new Edit { Kind = Kind.Unflag, Name = w[2] };
                case "objective":
                    if (w.Length != 4 || !NameOk(w[2]) || Array.IndexOf(ObjectiveVerbs, w[3]) < 0) { error = "usage: fixture-set objective <name> give|complete|fail|reset"; return null; }
                    return new Edit { Kind = Kind.Objective, Name = w[2], Verb = w[3] };
                default:
                    error = "unknown edit '" + w[1] + "'; usage: " + Usage; return null;
            }
        }

        /// <summary>A name is blueprint-name characters only (letters, digits, '_', '-', '.'), 2..120 long: no spaces or paths.</summary>
        public static bool NameOk(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 2 || s.Length > 120) return false;
            foreach (char c in s) if (!char.IsLetterOrDigit(c) && c != '_' && c != '-' && c != '.') return false;
            return true;
        }

        /// <summary>
        /// The one name <paramref name="wanted"/> stands for: an exact match (any case) wins, else the single name that contains it
        /// (any case). Null with <paramref name="error"/> naming up to 8 candidates when none or several match.
        /// </summary>
        public static string Resolve(IEnumerable<string> names, string wanted, out string error)
        {
            error = null;
            var all = (names ?? new string[0]).Where(s => !string.IsNullOrEmpty(s)).Distinct(StringComparer.Ordinal).ToList();
            var exact = all.Where(s => string.Equals(s, wanted, StringComparison.OrdinalIgnoreCase)).ToList();
            if (exact.Count == 1) return exact[0];
            if (exact.Count > 1) { error = "'" + wanted + "' matches several names that differ only in case: " + Sample(exact); return null; }
            var part = all.Where(s => s.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (part.Count == 1) return part[0];
            error = part.Count == 0 ? "no name holds '" + wanted + "' (find one with fixture-find)" : "'" + wanted + "' matches " + part.Count + " names, say which: " + Sample(part);
            return null;
        }

        static string Sample(List<string> l)
        {
            var s = l.OrderBy(x => x, StringComparer.Ordinal).Take(8).ToList();
            return string.Join(", ", s.ToArray()) + (l.Count > 8 ? ", ... (" + l.Count + " in all)" : "");
        }

        /// <summary>The chapter after "SwitchChapter": the game's own action only ever raises it (Math.Max).</summary>
        public static int ChapterAfter(int current, int wanted) { return Math.Max(current, wanted); }

        /// <summary>
        /// Days to add to the clock to reach the start of day <paramref name="wanted"/> (the game's day number is the clock's whole days).
        /// Time only moves forward: a day at or before the clock's is an error. Null with <paramref name="error"/> set.
        /// </summary>
        public static TimeSpan? DaysToAdd(double clockTotalDays, int wanted, out string error)
        {
            error = null;
            if (wanted <= Math.Floor(clockTotalDays)) { error = "the clock is already at day " + Math.Floor(clockTotalDays).ToString("0", CultureInfo.InvariantCulture) + "; time only moves forward"; return null; }
            return TimeSpan.FromDays(wanted - clockTotalDays);
        }

        /// <summary>The kingdom's day for a clock day: the game's own relation (clock day minus the kingdom's first day), never below 0.</summary>
        public static int KingdomDayFor(double clockTotalDays, int startDay) { return Math.Max(0, (int)Math.Floor(clockTotalDays) - startDay); }

        /// <summary>The kinds of name "fixture-find" lists.</summary>
        public static readonly string[] FindKinds = { "flag", "objective", "quest", "area" };

        /// <summary>The answer of fixture-find: "ok: N <kind>s hold 'part': a, b, ..." (at most 25 shown), or "ok: none ...".</summary>
        public static string FindAnswer(string kind, string part, IEnumerable<string> names)
        {
            var hit = (names ?? new string[0]).Where(s => !string.IsNullOrEmpty(s) && s.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0).Distinct(StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal).ToList();
            if (hit.Count == 0) return "ok: no " + kind + " name holds '" + part + "'";
            return "ok: " + hit.Count + " " + kind + (hit.Count == 1 ? "" : "s") + " hold" + (hit.Count == 1 ? "s" : "") + " '" + part + "': " + string.Join(", ", hit.Take(25).ToArray()) + (hit.Count > 25 ? ", ... (" + (hit.Count - 25) + " more; narrow the part)" : "");
        }
    }
}

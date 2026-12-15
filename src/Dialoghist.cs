using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// Blueprint scan S5 (switch "dialoghist", report only), free of game types. The game keeps a dialog history in
    /// Player.Dialog (DialogState): the cues shown, the answers chosen, the conversations seen, and each answer's
    /// skill-check result. Conditions read it everywhere (CueSeen 2,449 uses, AnswerSelected, DialogSeen), including
    /// area-load triggers that give items, summon units or start objectives; it reaches a joined copy only in the
    /// host's save. Nothing compared it. This puts it in the state check, the "npccheck" way: four "info." keys, listed
    /// with both values when they differ in two checks in a row, never counted, never corrected, never a reload.
    ///   info.dialog.cues      ShownCues        "&lt;count&gt;#&lt;hash&gt;"
    ///   info.dialog.answers   SelectedAnswers  "&lt;count&gt;#&lt;hash&gt;"
    ///   info.dialog.dialogs   ShownDialogs     "&lt;count&gt;#&lt;hash&gt;"
    ///   info.dialog.checks    AnswerChecks     "&lt;count&gt;#&lt;hash&gt;" over "&lt;answer&gt;=&lt;result&gt;"
    /// The lists run to thousands of entries late in the game, so only a count and an order-free hash (no sorting, so a
    /// copy can rebuild it cheaply) travel; the bot's "dialoghist-print names ..." lists the names on each copy to find
    /// the entry that differs.
    /// </summary>
    public static class Dialoghist
    {
        public const string Prefix = "info.dialog.";
        public const string CuesKey = Prefix + "cues", AnswersKey = Prefix + "answers", DialogsKey = Prefix + "dialogs", ChecksKey = Prefix + "checks";
        public static readonly string[] Parts = { "cues", "answers", "dialogs", "checks" };
        public const int MaxNames = 40;

        /// <summary>
        /// "&lt;count&gt;#&lt;hash&gt;" over a set of strings, the same whatever their order: the sum of each entry's own
        /// FNV-1a (a sum, not an xor, so an entry twice is not the same as none). "0" for none.
        /// </summary>
        public static string Fold(IEnumerable<string> items)
        {
            int n = 0; uint sum = 0;
            if (items != null)
                foreach (string s in items)
                {
                    uint h = 2166136261;
                    foreach (char c in s ?? "") { h ^= c; h *= 16777619; }
                    h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;   // spread, so near-equal strings do not add up alike
                    unchecked { sum += h; }
                    n++;
                }
            return n == 0 ? "0" : n.ToString(CultureInfo.InvariantCulture) + "#" + sum.ToString("x8", CultureInfo.InvariantCulture);
        }

        /// <summary>The key of a part ("cues" -> "info.dialog.cues"), or null for an unknown part.</summary>
        public static string KeyOf(string part) { return Array.IndexOf(Parts, part) < 0 ? null : Prefix + part; }

        /// <summary>The kind of a key this file makes ("dlgcues", "dlganswers", "dlgdialogs", "dlgchecks"), or null.</summary>
        public static string Kind(string key)
        {
            if (key == null || !key.StartsWith(Prefix, StringComparison.Ordinal)) return null;
            string part = key.Substring(Prefix.Length);
            return Array.IndexOf(Parts, part) < 0 ? null : "dlg" + part;
        }

        /// <summary>The bot line: "cues &lt;v&gt; answers &lt;v&gt; dialogs &lt;v&gt; checks &lt;v&gt;" in the order of Parts.</summary>
        public static string Line(IDictionary<string, string> values)
        {
            var parts = new List<string>();
            foreach (string p in Parts)
            {
                string v;
                parts.Add(p + " " + (values != null && values.TryGetValue(KeyOf(p), out v) && !string.IsNullOrEmpty(v) ? v : "0"));
            }
            return string.Join(" ", parts.ToArray());
        }

        /// <summary>
        /// The bot's name list: the names that contain the filter (case ignored; "" for all), sorted, at most MaxNames,
        /// "&lt;matched&gt; of &lt;total&gt;: a, b, ... +n".
        /// </summary>
        public static string Names(IEnumerable<string> names, string filter)
        {
            var hit = new List<string>();
            int total = 0;
            if (names != null)
                foreach (string s in names)
                {
                    total++;
                    if (string.IsNullOrEmpty(filter) || (s ?? "").IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0) hit.Add(s ?? "?");
                }
            hit.Sort(StringComparer.Ordinal);
            string shown = string.Join(", ", hit.GetRange(0, Math.Min(MaxNames, hit.Count)).ToArray());
            return hit.Count.ToString(CultureInfo.InvariantCulture) + " of " + total.ToString(CultureInfo.InvariantCulture) + ": "
                + (hit.Count == 0 ? "-" : shown) + (hit.Count > MaxNames ? " +" + (hit.Count - MaxNames).ToString(CultureInfo.InvariantCulture) : "");
        }

        /// <summary>Whether a state check's notes ("key: host=a here=b; ...") name one of the dialog keys.</summary>
        public static bool Noted(string notes)
        {
            foreach (string p in Parts) if (NotesName(notes, Prefix + p)) return true;
            return false;
        }

        /// <summary>Whether the notes text has an entry for exactly this key.</summary>
        public static bool NotesName(string notes, string key)
        {
            if (string.IsNullOrEmpty(notes) || string.IsNullOrEmpty(key)) return false;
            foreach (string entry in notes.Split(';'))
            {
                string e = entry.Trim();
                int colon = e.IndexOf(':');
                if (colon > 0 && e.Substring(0, colon) == key) return true;
            }
            return false;
        }

        /// <summary>
        /// A cache for one copy: the four values are rebuilt only when a list's count changed or the history object is
        /// another one (a save was loaded), so a state check every 5 s costs four integer compares most of the time.
        /// Guessed, not seen: the game's lists only grow between loads and a check result is written once, so a changed entry
        /// with an unchanged count does not happen.
        /// </summary>
        public sealed class Cache
        {
            object _owner;
            readonly int[] _counts = { -1, -1, -1, -1 };
            readonly string[] _values = new string[4];
            public int Rebuilds { get; private set; }

            /// <summary>Whether part i must be made again: another owner (all parts then), or its count changed.</summary>
            public bool Stale(object owner, int i, int count)
            {
                if (!ReferenceEquals(owner, _owner)) { _owner = owner; for (int k = 0; k < _counts.Length; k++) { _counts[k] = -1; _values[k] = null; } }
                return _counts[i] != count || _values[i] == null;
            }

            /// <summary>Keeps part i's new value for this count.</summary>
            public string Set(int i, int count, string value) { _counts[i] = count; _values[i] = value; Rebuilds++; return value; }

            /// <summary>Everything is made again at the next check (switch "dialogfix" changed the lists: a count can stay the
            /// same when as many entries were removed as added).</summary>
            public void Forget() { _owner = null; for (int k = 0; k < _counts.Length; k++) { _counts[k] = -1; _values[k] = null; } }

            /// <summary>Part i's kept value (null before the first Set).</summary>
            public string Value(int i) { return _values[i]; }
        }
    }
}

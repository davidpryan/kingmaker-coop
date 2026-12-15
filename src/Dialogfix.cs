using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace KingmakerCoop
{
    public static partial class Topicdrift
    {
        static readonly TopicPart DialogfixTopics = new TopicPart("src/Dialogfix.cs").Add(
            T(Dialogfix.AskTopic, TopicKind.Request).Resent(Dialogfix.RetrySeconds),
            T(Dialogfix.ListTopic, TopicKind.Answer).Checked(Dialoghist.Prefix));
    }

    /// <summary>
    /// Switch "dialogfix" (owner's answer, 2026-12-15: "should the mod fix conversation history when players' copies
    /// differ?" - yes; the host's copy is the truth), free of game types.
    ///
    /// The game's dialog history (Player.Dialog: cues shown, answers chosen, conversations seen, skill-check results) is
    /// read by conditions everywhere (CueSeen 2,449 uses, AnswerSelected, DialogSeen), including area triggers. Switch
    /// "dialoghist" compares it in the state check as four report-only "info.dialog.*" keys (count and hash). Before, a
    /// copy that missed a conversation (or a line of one) kept a different history until it loaded the host's save, and
    /// could pick other first cues or answers later.
    ///
    /// Now a joined copy whose "info.dialog.&lt;part&gt;" has been noted in <see cref="StableChecks"/> state checks in a row,
    /// while no conversation is open or waiting on either side, asks the host for that part's list ("dialoghist.ask",
    /// to the host only). The host answers that player only, in the bulk lane, with the whole list of guids
    /// ("dialoghist.list"; checks as "guid=result"), or "busy" while its own conversation is open. The joined copy then
    /// adds what it lacks and removes what the host does not have (<see cref="Diff"/>), so its history is the host's.
    /// The keys stay report-only: a difference never counts as one and never loads a save, so a correction that cannot
    /// be made costs nothing more than before. Tries per part are capped (<see cref="MaxTries"/>, then given up until the
    /// value changes or a save is loaded) and spaced (<see cref="RetrySeconds"/>). Each joined copy asks for itself, so
    /// it holds for every joined player of a table of up to four, and the host answers each one alone.
    /// Not run in the game when written.
    /// </summary>
    public sealed class Dialogfix
    {
        public const string AskTopic = "dialoghist.ask";
        public const string ListTopic = "dialoghist.list";
        /// <summary>State checks in a row a part must be noted in before it is asked for (a passing value is not drift).</summary>
        public const int StableChecks = 2;
        /// <summary>The least time between two asks for the same part, and how long an unanswered ask is waited for.</summary>
        public const double RetrySeconds = 20;
        /// <summary>Asks for one part before giving up on it (until its value changes or a save is loaded).</summary>
        public const int MaxTries = 3;
        /// <summary>The most bytes of list one answer carries; a longer list is not sent ("toolarge").</summary>
        public const int MaxListChars = 800000;

        // ---- client
        readonly Dictionary<string, int> _streak = new Dictionary<string, int>();
        readonly Dictionary<string, int> _tries = new Dictionary<string, int>();
        readonly Dictionary<string, double> _nextAt = new Dictionary<string, double>();
        readonly Dictionary<string, string> _triedNote = new Dictionary<string, string>();   // part -> the note when its tries began
        string _askId = "";
        double _askAt;
        int _serial;
        readonly List<string> _said = new List<string>();

        public int Asked, Answers, Busy, Fixed, Added, Removed, GaveUp, Dropped;

        /// <summary>The ask waiting for its answer ("" when none).</summary>
        public string Waiting { get { return _askId; } }

        /// <summary>
        /// Joined copy, after each state check. notes: Session.LastStateNotes; busy: a conversation is open here or the
        /// host's conversation steps are still being played here (or not in the game, another area). Returns the ask to send
        /// to the host now, or null.
        /// </summary>
        public Dictionary<string, string> AfterCheck(string notes, bool busy, double now, string me)
        {
            var due = new List<string>();
            foreach (string part in Dialoghist.Parts)
            {
                string key = Dialoghist.KeyOf(part);
                string note = NoteOf(notes, key);
                if (note == null)
                {
                    _streak.Remove(part);
                    _tries.Remove(part); _triedNote.Remove(part);
                    continue;
                }
                if (note.Contains("host=(none)")) { _streak.Remove(part); continue; }   // the host does not compare it (its switch off): nothing to ask for
                int n; _streak.TryGetValue(part, out n); _streak[part] = ++n;
                // a different difference (the host moved on, or a correction half took): its tries start again
                string before;
                if (_triedNote.TryGetValue(part, out before) && before != HostSide(note)) { _tries.Remove(part); _triedNote.Remove(part); }
                if (n < StableChecks) continue;
                int t; _tries.TryGetValue(part, out t);
                if (t >= MaxTries)
                {
                    if (t == MaxTries) { _tries[part] = t + 1; GaveUp++; _said.Add("Co-op: the dialog history (" + part + ") still differs from the host's after " + MaxTries + " corrections; not asking again until it changes (" + note + ")"); }
                    continue;
                }
                double at;
                if (_nextAt.TryGetValue(part, out at) && now < at) continue;
                due.Add(part);
            }
            if (_askId != "" && now - _askAt < RetrySeconds) return null;   // one ask at a time
            if (_askId != "") { _said.Add("Co-op: the host did not answer the dialog history ask in " + RetrySeconds + " s; asking again later"); _askId = ""; }
            if (busy || due.Count == 0) return null;
#if COOP_MUT
            if (Mut.On("dialogfix_never_asks")) return null;   // twin: a differing history is only reported, as before
#endif
            foreach (string part in due)
            {
                int t; _tries.TryGetValue(part, out t); _tries[part] = t + 1;
                if (!_triedNote.ContainsKey(part)) _triedNote[part] = HostSide(NoteOf(notes, Dialoghist.KeyOf(part)));
                _nextAt[part] = now + RetrySeconds;
            }
            _askId = (me ?? "") + "-" + (++_serial).ToString(CultureInfo.InvariantCulture);
            _askAt = now;
            Asked++;
            _said.Add("Co-op: the dialog history (" + string.Join(", ", due.ToArray()) + ") differs from the host's in " + StableChecks + " checks in a row; asking the host for its list");
            return new Dictionary<string, string> { { "id", _askId }, { "parts", string.Join(",", due.ToArray()) } };
        }

        /// <summary>What a joined copy is to change: per part, the entries to add and to remove.</summary>
        public sealed class Change
        {
            public readonly Dictionary<string, List<string>> Add = new Dictionary<string, List<string>>();
            public readonly Dictionary<string, List<string>> Remove = new Dictionary<string, List<string>>();
            public int Count { get { return Add.Values.Sum(l => l.Count) + Remove.Values.Sum(l => l.Count); } }
        }

        /// <summary>
        /// Joined copy, the host's answer. local: this copy's entries of a part (as the host writes them). busy: as in
        /// AfterCheck, now. Null when nothing is to change (not the ask waited for, the host busy, too large, this copy busy).
        /// </summary>
        public Change OnList(Dictionary<string, string> v, Func<string, IEnumerable<string>> local, bool busy)
        {
            string id;
            if (v == null || !v.TryGetValue("id", out id) || id != _askId || _askId == "") { Dropped++; return null; }
            _askId = "";
            Answers++;
            if (v.ContainsKey("busy")) { Busy++; GiveBackTries(v); _said.Add("Co-op: the host is in a conversation; the dialog history is asked for again afterwards"); return null; }
            if (v.ContainsKey("toolarge")) { _said.Add("Co-op: the host's dialog history is too long to send (" + Value(v, "toolarge") + "); left as it is"); return null; }
            if (busy) { Dropped++; GiveBackTries(v); _said.Add("Co-op: the host's dialog history arrived while a conversation is going on here; asked for again afterwards"); return null; }
            var change = new Change();
            foreach (string part in Dialoghist.Parts)
            {
                string list;
                if (!v.TryGetValue("p." + part, out list)) continue;
                List<string> add, remove;
                Diff(Split(list), local != null ? local(part) : null, out add, out remove);
                if (add.Count > 0) change.Add[part] = add;
                if (remove.Count > 0) change.Remove[part] = remove;
            }
            return change;
        }

        /// <summary>Joined copy, after applying a change: counted and said.</summary>
        public void Applied(Change c, int added, int removed, int unknown)
        {
            Added += added; Removed += removed;
            if (added + removed > 0) Fixed++;
            string parts = string.Join(", ", c.Add.Keys.Concat(c.Remove.Keys).Distinct().ToArray());
            _said.Add(added + removed == 0 && unknown == 0
                ? "Co-op: the host's dialog history is the same as this copy's now; nothing to change"
                : "Co-op: dialog history set to the host's (" + parts + "): " + added + " added, " + removed + " removed" + (unknown > 0 ? ", " + unknown + " unknown here" : ""));
        }

        void GiveBackTries(Dictionary<string, string> v)
        {
            foreach (string part in (Value(v, "parts") ?? "").Split(','))
            {
                int t;
                if (_tries.TryGetValue(part, out t) && t > 0) _tries[part] = t - 1;
            }
        }

        /// <summary>A save was loaded or the session restarted: everything starts again.</summary>
        public void Reset()
        {
            _streak.Clear(); _tries.Clear(); _nextAt.Clear(); _triedNote.Clear(); _askId = "";
        }

        public List<string> TakeSaid() { var l = new List<string>(_said); _said.Clear(); return l; }

        // ---- host

        /// <summary>
        /// Host: the answer to a joined copy's ask. busy: a conversation is open on the host (its history is still growing)
        /// or it is not in the game. list: the host's entries of a part. Unknown parts are left out.
        /// </summary>
        public static Dictionary<string, string> Answer(Dictionary<string, string> ask, bool busy, Func<string, IEnumerable<string>> list)
        {
            var v = new Dictionary<string, string> { { "id", Value(ask, "id") ?? "" }, { "parts", Value(ask, "parts") ?? "" } };
            if (busy) { v["busy"] = "1"; return v; }
            int chars = 0;
            foreach (string part in (Value(ask, "parts") ?? "").Split(','))
            {
                if (Array.IndexOf(Dialoghist.Parts, part) < 0 || v.ContainsKey("p." + part)) continue;
                string joined = Join(list != null ? list(part) : null);
                chars += joined.Length;
                v["p." + part] = joined;
            }
            if (chars > MaxListChars)
            {
                foreach (string part in Dialoghist.Parts) v.Remove("p." + part);
                v["toolarge"] = chars.ToString(CultureInfo.InvariantCulture) + " characters";
            }
            return v;
        }

        // ---- shared

        /// <summary>What to add (the host's entries missing here) and remove (entries here the host has not), each sorted.</summary>
        public static void Diff(IEnumerable<string> host, IEnumerable<string> here, out List<string> add, out List<string> remove)
        {
            var h = new HashSet<string>(host ?? new string[0], StringComparer.Ordinal);
            var m = new HashSet<string>(here ?? new string[0], StringComparer.Ordinal);
            add = h.Where(s => !m.Contains(s)).ToList();
            remove = m.Where(s => !h.Contains(s)).ToList();
#if COOP_MUT
            if (Mut.On("dialogfix_add_only")) remove.Clear();   // twin: entries the host never had stay here
#endif
            add.Sort(StringComparer.Ordinal); remove.Sort(StringComparer.Ordinal);
        }

        /// <summary>The list as one value: entries joined by ',' (guids and "guid=result" hold no comma).</summary>
        public static string Join(IEnumerable<string> items)
        {
            var sb = new StringBuilder();
            if (items != null)
                foreach (string s in items)
                {
                    if (string.IsNullOrEmpty(s)) continue;
                    if (sb.Length > 0) sb.Append(',');
                    sb.Append(s);
                }
            return sb.ToString();
        }

        public static List<string> Split(string value)
        {
            return string.IsNullOrEmpty(value) ? new List<string>() : value.Split(',').Where(s => s != "").ToList();
        }

        /// <summary>For a "checks" entry "guid=result": (guid, result); other entries: (entry, null).</summary>
        public static KeyValuePair<string, string> CheckEntry(string entry)
        {
            int eq = (entry ?? "").IndexOf('=');
            return eq < 0 ? new KeyValuePair<string, string>(entry ?? "", null) : new KeyValuePair<string, string>(entry.Substring(0, eq), entry.Substring(eq + 1));
        }

        /// <summary>The notes entry for exactly this key ("key: host=a here=b"), or null.</summary>
        static string NoteOf(string notes, string key)
        {
            if (string.IsNullOrEmpty(notes)) return null;
            foreach (string entry in notes.Split(';'))
            {
                string e = entry.Trim();
                int colon = e.IndexOf(':');
                if (colon > 0 && e.Substring(0, colon) == key) return e;
            }
            return null;
        }

        /// <summary>The host's value in a note ("... host=a here=b" -> "a"), to tell one difference from the next.</summary>
        static string HostSide(string note)
        {
            if (note == null) return "";
            int h = note.IndexOf("host=", StringComparison.Ordinal);
            if (h < 0) return note;
            int sp = note.IndexOf(' ', h);
            return sp < 0 ? note.Substring(h) : note.Substring(h, sp - h);
        }

        static string Value(Dictionary<string, string> v, string key) { string s; return v != null && v.TryGetValue(key, out s) ? s : null; }
    }
}

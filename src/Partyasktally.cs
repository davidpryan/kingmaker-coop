using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// What the party-ask path did on this copy, counted so the test bot can assert it from state instead of from a log
    /// line (#446, #447; the scenarios party-ask, party-ask-save, party-ask-out). Game-free: the game part
    /// (src/Game/GameBridge.Players.cs) calls Note at each step; the bot actions party-ask-mark and party-ask-report
    /// (src/Game/GameBridge.BotParty.cs) read it through Report.
    /// </summary>
    public sealed class Partyasktally
    {
        /// <summary>The events, in the order of the counters: host-took, host-refused, done-sent (host); answer-taken,
        /// answer-refused, done-applied (joined copy).</summary>
        public static readonly string[] Events = { "host-took", "host-refused", "done-sent", "answer-taken", "answer-refused", "done-applied", "save-asks" };

        // The last event, "save-asks", is not noted: the game part gives the session's count of fresh saves asked for
        // (host side: Session.StoryResyncs) to Mark and Report, so "save-asks=0" says no whole save was needed.
        readonly int[] _n = new int[Events.Length];
        int[] _mark;
        string _lastWhy = "";

        /// <summary>One event happened. <paramref name="why"/> is a refusal's reason (kept as the last one).</summary>
        public void Note(string ev, string why)
        {
            int i = Array.IndexOf(Events, ev);
            if (i < 0 || i == SaveAsksAt) throw new ArgumentException("unknown party-ask event " + ev);
            _n[i]++;
            if (!string.IsNullOrEmpty(why)) _lastWhy = why;
        }

        static readonly int SaveAsksAt = Array.IndexOf(Events, "save-asks");

        /// <summary>Remember the counts now; Report counts from here.</summary>
        public string Mark(int saveAsksNow)
        {
            _n[SaveAsksAt] = saveAsksNow;
            _mark = (int[])_n.Clone(); _lastWhy = "";
            return "ok: party-ask counts marked (since the mod loaded: " + Line(_n) + ")";
        }

        static string Line(int[] n)
        {
            return string.Join(", ", Events.Select((e, i) => e + " " + n[i].ToString(CultureInfo.InvariantCulture)).ToArray());
        }

        /// <summary>
        /// The answer to "party-ask-report [expectation ...]". Expectations: "name" (at least one since the mark),
        /// "name=N" (exactly N), "name>=N", and "why:text" (the last refusal's reason contains text, case ignored).
        /// With none it only reports ("ok:"). "fail:" names each unmet expectation, so a retry can wait for it.
        /// </summary>
        public string Report(IList<string> expect, int saveAsksNow)
        {
            _n[SaveAsksAt] = saveAsksNow;
            if (_mark == null) return "fail: party-ask-mark first";
            var d = new int[_n.Length];
            for (int i = 0; i < d.Length; i++) d[i] = _n[i] - _mark[i];
            var failed = new List<string>();
            foreach (string e in expect ?? new string[0])
            {
                if (e.StartsWith("why:", StringComparison.Ordinal))
                {
                    string text = e.Substring(4).Replace('_', ' ');
                    if (_lastWhy.IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0) failed.Add("the last refusal's reason was '" + _lastWhy + "', not '" + text + "'");
                    continue;
                }
                string name = e; string op = ">="; int want = 1;
                int at = e.IndexOf('=');
                if (at >= 0)
                {
                    op = at > 0 && e[at - 1] == '>' ? ">=" : "=";
                    name = e.Substring(0, op == ">=" ? at - 1 : at);
                    if (!int.TryParse(e.Substring(at + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out want)) { failed.Add("bad number in '" + e + "'"); continue; }
                }
                int k = Array.IndexOf(Events, name);
                if (k < 0) { failed.Add("unknown expectation '" + e + "' (" + string.Join(", ", Events) + ", why:<text>)"); continue; }
                if (op == "=" ? d[k] != want : d[k] < want) failed.Add(name + " " + d[k] + ", wanted " + (op == "=" ? "" : "at least ") + want);
            }
            string text2 = "since party-ask-mark: " + Line(d) + (_lastWhy.Length > 0 ? "; last refusal: " + _lastWhy : "");
            return failed.Count == 0 ? "ok: " + text2 : "fail: " + string.Join("; ", failed.ToArray()) + " (" + text2 + ")";
        }
    }
}

// Design docs/design/N-PLAYER.md F6: with three or four players, one-line notices overwrite each other ("Ann left",
// then "Bo is back" a second later, and Ann's line is gone before anyone read it). Session keeps one string per kind
// (leave, pause, travel, switches) for the code that reads it; every new line also goes into this short list, and the
// mod window shows the last few, newest first. Game-free.
using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    public sealed class Noticelog
    {
        /// <summary>How many lines are kept.</summary>
        public const int Keep = 5;
        /// <summary>Lines older than this are not shown (seconds).</summary>
        public const double ShowSeconds = 300;

        public sealed class Line
        {
            public string Kind = "", Text = "";
            public double At;
            public int Count = 1;   // the same line again soon after is counted, not repeated
            public bool Counting;   // set by Counter: a line whose numbers tick (seconds, attempts)
        }

        readonly List<Line> _lines = new List<Line>();

        /// <summary>A new line of this kind at this time. Empty text (a line taken away) adds nothing; the same text
        /// as the newest line within ShowSeconds counts it once more instead.</summary>
        public void Add(string kind, string text, double now) { Add(kind, text, now, false); }

        /// <summary>A line whose numbers tick every frame ("No word from the host for 12 s", "attempt 3"): it updates the
        /// newest counting line of its kind with the same shape in place instead of pushing the others out. Only lines
        /// added this way merge: two plain lines that differ only in digits ("Player 2 left", "Player 3 left") are
        /// different players and both stay.</summary>
        public void Counter(string kind, string text, double now) { Add(kind, text, now, true); }

        void Add(string kind, string text, double now, bool counting)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) return;
            if (text.Length > 300) text = text.Substring(0, 300);
            if (_lines.Count > 0)
            {
                Line last = _lines[_lines.Count - 1];
                if (last.Text == text && now - last.At < ShowSeconds) { last.Count++; last.At = now; return; }
                // A line that counts (seconds of silence, of a hold, attempts) is set every frame with new numbers: it
                // updates the newest line of its kind in place instead of pushing the others out.
                if (counting && last.Counting && last.Kind == (kind ?? "") && Shape(last.Text) == Shape(text) && now - last.At < ShowSeconds) { last.Text = text; last.At = now; return; }
            }
            _lines.Add(new Line { Kind = kind ?? "", Text = text, At = now, Counting = counting });
            while (_lines.Count > Keep) _lines.RemoveAt(0);
        }

        /// <summary>The text with every run of digits as "#": "No word for 12 s" and "No word for 13 s" have one shape.</summary>
        static string Shape(string text) { return System.Text.RegularExpressions.Regex.Replace(text ?? "", "[0-9]+", "#"); }

        /// <summary>The lines younger than ShowSeconds, newest first.</summary>
        public List<Line> Recent(double now)
        {
            return _lines.Where(l => now - l.At < ShowSeconds && now >= l.At - 1).Reverse().ToList();
        }

        /// <summary>One line for the window: "12 s ago: Ann left the session (x2)".</summary>
        public static string Show(Line l, double now)
        {
            int ago = (int)Math.Max(0, Math.Round(now - l.At));
            string when = ago < 2 ? "now" : ago < 120 ? ago + " s ago" : (ago / 60) + " min ago";
            return when + ": " + l.Text + (l.Count > 1 ? " (x" + l.Count + ")" : "");
        }

        public int Count { get { return _lines.Count; } }

        public void Clear() { _lines.Clear(); }
    }
}

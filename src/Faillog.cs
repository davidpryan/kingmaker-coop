// Audit 2026-12-08 R3: one limiter for errors that can repeat every frame or every call. The first failure of a kind
// is logged with its whole stack; after that at most one short line per kind every EverySeconds, saying how many were
// left out. Game-free (tests/FaillogTest.cs); Main, GameBridge and Session each keep one.
using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    public sealed class FailLog
    {
        public readonly double EverySeconds;
        /// <summary>Kinds remembered at most; past it the memory starts again (a stack may then be shown again).</summary>
        public const int MaxKinds = 500;
        readonly Dictionary<string, double> _at = new Dictionary<string, double>();
        readonly Dictionary<string, int> _quiet = new Dictionary<string, int>();
        readonly HashSet<string> _stackShown = new HashSet<string>();

        public FailLog(double everySeconds) { EverySeconds = everySeconds; }

        /// <summary>Failures not logged since the last call that was (all kinds).</summary>
        public int Suppressed { get; private set; }
        /// <summary>Kinds remembered now.</summary>
        public int Kinds { get { return _at.Count; } }

        /// <summary>A kind: the place (what), the exception's type and the method it was thrown from, so two different
        /// errors at the same place are each shown once with their stack.</summary>
        public static string KindOf(string what, Exception ex)
        {
            if (ex == null) return what ?? "";
            string site = "";
            try { site = ex.TargetSite != null ? ex.TargetSite.Name : ""; } catch (Exception) { }
            return (what ?? "") + "|" + ex.GetType().FullName + "|" + site;
        }

        /// <summary>The line to log for this failure, or null while its kind is in its quiet time. what is the start of
        /// the line ("Update failed"); the first line of a kind holds ex.ToString(), later ones the type and message.</summary>
        public string Line(string what, Exception ex, double now) { return Line(KindOf(what, ex), what, ex, now); }

        public string Line(string kind, string what, Exception ex, double now)
        {
            kind = kind ?? "";
            double at;
            if (_at.TryGetValue(kind, out at) && now - at < EverySeconds && now >= at)
            {
                int q; _quiet.TryGetValue(kind, out q); _quiet[kind] = q + 1;
                Suppressed++;
                return null;
            }
            if (!_at.ContainsKey(kind) && _at.Count >= MaxKinds) { _at.Clear(); _quiet.Clear(); _stackShown.Clear(); }
            _at[kind] = now;
            int quiet; _quiet.TryGetValue(kind, out quiet); _quiet[kind] = 0;
            bool stack = _stackShown.Add(kind);
            string text = ex == null ? "" : stack ? ex.ToString() : ex.GetType().Name + ": " + ex.Message;
            return (what ?? "") + ": " + text + (quiet > 0 ? " (" + quiet + " more like it not logged)" : "");
        }
    }
}

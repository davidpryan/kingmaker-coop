using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    // Thread "telemetry" (before the PC's full run, 2026-12-08). Log-only lines that let one failed run explain itself
    // without a rerun. Gaps seen that day: a game exception during an area load (ch3-varnhold, a NullReference in the
    // navmesh lookup) reached only the game's own log, without the area, the load stage or the bot step; a save flag
    // stuck "being written" gave no reason; a load that took 300 s said nothing until it was over. Game-free rules here;
    // the game side is src/Game/GameBridge.Telemetry.cs. Nothing here changes what the game or the session does.
    public static class Telemetry
    {
        /// <summary>
        /// The game's exceptions (Unity's log, any thread): the first of each kind (message + first stack line) is written
        /// with its stack and the context; repeats are only counted. At most MaxKinds kinds per run, so a broken frame that
        /// throws every frame costs one hash lookup per throw.
        /// </summary>
        public sealed class Exceptions
        {
            public const int MaxKinds = 40;
            public const int StackLines = 10;
            readonly HashSet<string> _seen = new HashSet<string>(StringComparer.Ordinal);
            readonly object _lock = new object();
            public int Repeats, OverCap;

            /// <summary>The line to write for this exception, or null (seen before, or over the cap).</summary>
            public string Line(string condition, string stack, string context)
            {
                condition = condition ?? "";
                string first = FirstLine(stack);
                lock (_lock)
                {
                    if (_seen.Contains(condition + "\n" + first)) { Repeats++; return null; }
                    if (_seen.Count >= MaxKinds) { OverCap++; return null; }
                    _seen.Add(condition + "\n" + first);
                }
                // The exception and its stack first, the context last: a run's bring-back keeps 300 characters of a line, and a long
                // context (the stall watch's marks) used to push the exception out of them (PC fixtures-r16, build-prologue-start).
                return "Co-op: telemetry: game exception: " + condition + " | at " + Top(stack, StackLines)
                    + " | (first of its kind" + (string.IsNullOrEmpty(context) ? "" : "; " + context) + ")";
            }

            static string FirstLine(string stack)
            {
                if (string.IsNullOrEmpty(stack)) return "";
                int n = stack.IndexOf('\n');
                return (n < 0 ? stack : stack.Substring(0, n)).Trim();
            }

            /// <summary>
            /// One stack line, shorter: Mono's " (at &lt;hash&gt;:0)" or " (at file:line)" goes, and the types in the argument list lose
            /// their namespaces. A run's bring-back keeps 300 characters of a line, and in the soak of 2026-12-17 that cut the
            /// stack after the second frame ("Player.UpdateCharacterLists () &lt;- Player.get_Party () &lt;- Kingmaker."), so the
            /// code that read the party was never seen.
            /// </summary>
            public static string Frame(string line)
            {
                string t = (line ?? "").Trim();
                int at = t.LastIndexOf(" (at ", StringComparison.Ordinal);
                if (at > 0 && t.EndsWith(")", StringComparison.Ordinal)) t = t.Substring(0, at).TrimEnd();
                int open = t.IndexOf('('), close = t.LastIndexOf(')');
                if (open < 0 || close < open) return t;
                string args = t.Substring(open + 1, close - open - 1);
                var parts = args.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    string a = parts[i].Trim();
                    int space = a.IndexOf(' ');
                    string type = space < 0 ? a : a.Substring(0, space), name = space < 0 ? "" : a.Substring(space);
                    int generic = type.IndexOf('<'), dot = type.Length == 0 ? -1 : type.LastIndexOf('.', generic < 0 ? type.Length - 1 : generic);
                    if (dot >= 0) type = type.Substring(dot + 1);
                    parts[i] = type + name;
                }
                return t.Substring(0, open) + "(" + string.Join(", ", parts) + ")" + t.Substring(close + 1);
            }

            static string Top(string stack, int lines)
            {
                if (string.IsNullOrEmpty(stack)) return "(no stack)";
                var parts = stack.Split('\n');
                var kept = new List<string>();
                foreach (string p in parts)
                {
                    string t = Frame(p);
                    if (t.Length == 0) continue;
                    kept.Add(t);
                    if (kept.Count == lines) break;
                }
                return string.Join(" <- ", kept.ToArray()) + (parts.Length > kept.Count + 1 ? " <- ..." : "");
            }
        }

        /// <summary>
        /// A save flag held without a break: one line at 30 s, 120 s and 600 s with the reason the game side gives, and
        /// one when it clears after a line was written. Update once a frame (cheap: a bool and a compare).
        /// </summary>
        public sealed class SaveWatch
        {
            public static readonly double[] At = { 30, 120, 600 };
            double _since = -1;
            int _said;

            public string Update(bool busy, double now, Func<string> why)
            {
                var inv = CultureInfo.InvariantCulture;
                if (!busy)
                {
                    string end = null;
                    if (_said > 0) end = "Co-op: telemetry: the save flags cleared after " + (now - _since).ToString("0", inv) + " s";
                    _since = -1; _said = 0;
                    return end;
                }
                if (_since < 0) { _since = now; return null; }
                if (_said >= At.Length || now - _since < At[_said]) return null;
                _said++;
                string reason;
                try { reason = why != null ? why() : "?"; } catch (Exception ex) { reason = "(the reason could not be read: " + ex.Message + ")"; }
                return "Co-op: telemetry: a save has counted as being written for " + (now - _since).ToString("0", inv) + " s: " + reason;
            }
        }

        /// <summary>
        /// The game's loading process: a line when it starts (with the area it leaves), when it ends (the area and how long),
        /// and while it lasts at 60 s, 180 s and 600 s (with the reason the game side gives: its process tag, the bot step).
        /// </summary>
        public sealed class LoadWatch
        {
            public static readonly double[] At = { 60, 180, 600 };
            bool _loading;
            double _since;
            int _said;

            public bool Loading { get { return _loading; } }

            public string Update(bool loading, string area, double now, Func<string> detail)
            {
                var inv = CultureInfo.InvariantCulture;
                if (loading && !_loading)
                {
                    _loading = true; _since = now; _said = 0;
                    return "Co-op: telemetry: loading started (from area " + (area ?? "none") + Detail(detail) + ")";
                }
                if (!loading && _loading)
                {
                    _loading = false;
                    return "Co-op: telemetry: loading ended after " + (now - _since).ToString("0.0", inv) + " s; area " + (area ?? "none");
                }
                if (!_loading || _said >= At.Length || now - _since < At[_said]) return null;
                _said++;
                return "Co-op: telemetry: still loading after " + (now - _since).ToString("0", inv) + " s (" + (area ?? "no area yet") + Detail(detail) + ")";
            }

            static string Detail(Func<string> detail)
            {
                if (detail == null) return "";
                try { string d = detail(); return string.IsNullOrEmpty(d) ? "" : "; " + d; } catch (Exception) { return ""; }
            }
        }

        /// <summary>One unit for a combat roster line: "name[id] hp left/max dmg d", ids cut to 8 characters.</summary>
        public static string RosterEntry(string name, string id, int hpLeft, int maxHp, int damage, bool dead)
        {
            string shortId = id == null ? "?" : (id.Length > 8 ? id.Substring(0, 8) : id);
            return (name ?? "?") + "[" + shortId + "] " + (dead ? "dead" : hpLeft + "/" + maxHp) + " dmg " + damage;
        }

        /// <summary>A roster line: at most <paramref name="max"/> entries, the rest counted.</summary>
        public static string Roster(string label, IList<string> entries, int max)
        {
            int n = entries == null ? 0 : entries.Count;
            var shown = new List<string>();
            for (int i = 0; i < n && i < max; i++) shown.Add(entries[i]);
            return "Co-op: telemetry: " + label + " (" + n + " unit(s), hp left/max per copy): " + string.Join("; ", shown.ToArray()) + (n > max ? "; ... " + (n - max) + " more" : "");
        }
    }
}

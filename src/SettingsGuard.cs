using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "settings guard" (owner, 2026-12-10, after q886: a tb-* scenario left turn-based combat on in the copy's own
    /// settings, and every later fight on it ran turn-based). Game-free rules of the bot's "settings-guard" action
    /// (src/Game/GameBridge.Settingsguard.cs reads and sets the game's options; this file decides).
    ///
    /// Every on/off option of the game that can change a result is listed by name. Its wanted value is, in this order: the line
    /// "name=on|off" of the copy's autotest/settings-baseline.txt (written by "settings-guard learn" on a known-good copy), else the
    /// game's own default (SettingsEntityBool.DefaultValue). A run starts, and ends every scenario, with "settings-guard reset":
    /// what differs is set to the wanted value, read again, and a value that does not take is a failure that names it.
    /// </summary>
    public static class SettingsGuard
    {
        public const string BaselineFile = "settings-baseline.txt";

        public sealed class Entry
        {
            public string Name; public bool Current, Default;
            public Entry(string name, bool current, bool dflt) { Name = name; Current = current; Default = dflt; }
        }

        /// <summary>"name=on|off" lines; '#' lines and nonsense are ignored. Names are kept as written, values must be on/off.</summary>
        public static Dictionary<string, bool> ParseBaseline(string text)
        {
            var d = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (string raw in (text ?? "").Replace("\r", "").Split('\n'))
            {
                string l = raw.Trim();
                if (l.Length == 0 || l[0] == '#') continue;
                int eq = l.IndexOf('=');
                if (eq <= 0) continue;
                string v = l.Substring(eq + 1).Trim().ToLowerInvariant();
                if (v != "on" && v != "off") continue;
                d[l.Substring(0, eq).Trim()] = v == "on";
            }
            return d;
        }

        public static string FormatBaseline(IEnumerable<Entry> entries)
        {
            var sb = new StringBuilder("# written by 'settings-guard learn': the values every run of this copy starts and ends each scenario with\n");
            foreach (Entry e in entries) sb.Append(e.Name).Append('=').Append(e.Current ? "on" : "off").Append('\n');
            return sb.ToString();
        }

        static string OnOff(bool b) { return b ? "on" : "off"; }

        public static bool Wanted(Entry e, Dictionary<string, bool> baseline)
        {
            bool w;
            return baseline != null && baseline.TryGetValue(e.Name, out w) ? w : e.Default;
        }

        /// <summary>The options whose current value is not the wanted one, as "name is on, wanted off".</summary>
        public static List<string> Diff(IEnumerable<Entry> entries, Dictionary<string, bool> baseline)
        {
            var l = new List<string>();
            foreach (Entry e in entries)
                if (e.Current != Wanted(e, baseline)) l.Add(e.Name + " is " + OnOff(e.Current) + ", wanted " + OnOff(Wanted(e, baseline)));
            return l;
        }

        /// <summary>
        /// The bot's answer. before: entries read first; after: entries read again after the reset (null for a check without reset).
        /// ok when nothing differed or every reset took; "fail:" names what differs (check) or what did not take (reset).
        /// The words "settings drift" and "did not take" are what tools/triage/triage.py looks for.
        /// </summary>
        public static string Answer(IList<Entry> before, IList<Entry> after, Dictionary<string, bool> baseline, int count)
        {
            List<string> d0 = Diff(before, baseline);
            if (after == null)
                return d0.Count == 0 ? "ok: settings agree with the baseline (" + count + " options)" : "fail: settings drift: " + string.Join("; ", d0.ToArray());
            List<string> d1 = Diff(after, baseline);
            if (d1.Count > 0) return "fail: settings drift, reset did not take: " + string.Join("; ", d1.ToArray()) + (d0.Count > d1.Count ? " (reset " + (d0.Count - d1.Count) + " others)" : "");
            return d0.Count == 0 ? "ok: settings agree with the baseline (" + count + " options)" : "ok: settings drift reset: " + string.Join("; ", d0.ToArray());
        }

        /// <summary>The ids the game part reads, in one place so a test can pin that the autopause names are all in it.</summary>
        public static readonly string[] FixedNames = { "tb", "autoend", "encumbrance" };
    }
}

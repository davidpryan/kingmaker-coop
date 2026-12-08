using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace KingmakerCoop
{
    /// <summary>
    /// Game-free rules of the test bot's "bp-dump" action (src/Game/GameBridge.Bpdump.cs): which blueprints a script's
    /// filter words select, how a file name is made safe, and the JSON text pieces. The game part reads the blueprints
    /// with the game's own loader (ResourcesLibrary) and writes one JSON object per line (JSON Lines).
    ///
    /// Filter words (all must match; each takes alternatives separated by '|'):
    ///   guid A|B   the blueprint's guid, 32 hex digits (dashes and case ignored)
    ///   type T     T equals (case ignored) the blueprint's class name or one of its base class names, or the class
    ///              name contains T ("type Area" finds BlueprintArea, BlueprintAreaPart, BlueprintAreaEnterPoint)
    ///   name N     the blueprint's name contains N (case ignored)
    ///   has X      the dumped text contains X (case ignored): "has 0123abcd..." finds everything that refers to a guid
    ///              (slow when nothing else narrows the list: every blueprint of the game is read and written)
    ///   max N      stop after N blueprints (default 500)
    ///   depth N    nesting depth of a blueprint's own parts (default 14)
    /// </summary>
    public class BpFilter
    {
        public List<string> Guids = new List<string>();
        public List<string> Types = new List<string>();
        public List<string> Names = new List<string>();
        public List<string> Has = new List<string>();
        public int Max = 500;
        public int Depth = 14;

        /// <summary>True when the guids alone decide (no enumeration of the game's blueprints is needed).</summary>
        public bool ByGuidOnly { get { return Guids.Count > 0 && Types.Count == 0 && Names.Count == 0 && Has.Count == 0; } }

        public static string NormGuid(string g)
        {
            if (g == null) return "";
            return g.Replace("-", "").Trim().ToLowerInvariant();
        }

        static List<string> Alternatives(string word)
        {
            var list = new List<string>();
            foreach (string part in word.Split('|')) { string p = part.Trim(); if (p.Length > 0) list.Add(p); }
            return list;
        }

        /// <summary>Reads the filter words from <paramref name="w"/> starting at <paramref name="from"/>; null and an
        /// error text when a word is unknown or lacks its value.</summary>
        public static BpFilter Parse(string[] w, int from, out string error)
        {
            error = null;
            var f = new BpFilter();
            int i = from;
            while (i < w.Length)
            {
                string key = w[i].ToLowerInvariant();
                if (i + 1 >= w.Length) { error = "'" + w[i] + "' needs a value"; return null; }
                string value = w[i + 1];
                i += 2;
                switch (key)
                {
                    case "guid": foreach (string g in Alternatives(value)) f.Guids.Add(NormGuid(g)); break;
                    case "type": f.Types.AddRange(Alternatives(value)); break;
                    case "name": f.Names.AddRange(Alternatives(value)); break;
                    case "has": f.Has.AddRange(Alternatives(value)); break;
                    case "max":
                        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out f.Max) || f.Max < 1 || f.Max > 100000) { error = "max must be 1 to 100000"; return null; }
                        break;
                    case "depth":
                        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out f.Depth) || f.Depth < 1 || f.Depth > 40) { error = "depth must be 1 to 40"; return null; }
                        break;
                    default: error = "unknown filter word '" + w[i - 2] + "' (guid, type, name, has, max, depth)"; return null;
                }
            }
            return f;
        }

        /// <summary>The cheap part of the filter: guid, type and name. <paramref name="chain"/> is the class name and then
        /// its base class names.</summary>
        public bool Matches(string guid, IList<string> chain, string name)
        {
            if (Guids.Count > 0 && !Guids.Contains(NormGuid(guid))) return false;
            if (Types.Count > 0)
            {
                bool any = false;
                foreach (string t in Types)
                {
                    for (int k = 0; k < chain.Count && !any; k++)
                        if (string.Equals(chain[k], t, StringComparison.OrdinalIgnoreCase) || (k == 0 && Contains(chain[k], t))) any = true;
                    if (any) break;
                }
                if (!any) return false;
            }
            if (Names.Count > 0)
            {
                bool any = false;
                foreach (string n in Names) if (Contains(name, n)) { any = true; break; }
                if (!any) return false;
            }
            return true;
        }

        /// <summary>The expensive part: the dumped text holds one of the "has" words (true when there are none).</summary>
        public bool TextMatches(string text)
        {
            if (Has.Count == 0) return true;
            foreach (string h in Has) if (Contains(text, h)) return true;
            return false;
        }

        static bool Contains(string s, string part)
        {
            return s != null && s.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    public static class Bpdump
    {
        /// <summary>A file name that stays inside the dump folder: letters, digits, '-', '_' and '.', at most 80 characters,
        /// never starting with a dot; "" when nothing is left.</summary>
        public static string SafeFileName(string name)
        {
            if (name == null) return "";
            int slash = Math.Max(name.LastIndexOf('/'), name.LastIndexOf('\\'));
            if (slash >= 0) name = name.Substring(slash + 1);
            var sb = new StringBuilder();
            foreach (char c in name)
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_' || c == '.') sb.Append(c);
            string s = sb.ToString().TrimStart('.');
            return s.Length > 80 ? s.Substring(0, 80) : s;
        }

        /// <summary>A JSON string literal.</summary>
        public static string Quote(string s)
        {
            if (s == null) return "null";
            var sb = new StringBuilder(s.Length + 2);
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }

        /// <summary>A number as JSON; NaN and infinities (not JSON) as strings.</summary>
        public static string Number(double d)
        {
            if (double.IsNaN(d) || double.IsInfinity(d)) return Quote(d.ToString(CultureInfo.InvariantCulture));
            return d.ToString("R", CultureInfo.InvariantCulture);
        }
    }
}

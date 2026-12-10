using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace KingmakerCoop
{
    /// <summary>
    /// A difference of the state check, as a game run's co-op log prints it ("state hash round 2 (party): ... differs from
    /// the host at 201 place(s): <place> | <place>"), turned back into a small pair of JSON texts, so the current
    /// <see cref="StateHashRules"/> can say whether it would still differ. Game-free; tools/runlog/places.py makes the
    /// fixture files from a run's logs and RunlogTest checks them.
    /// <para>A place is "&lt;path&gt;: only on the host (&lt;json&gt;)" or "&lt;path&gt;: host=&lt;json&gt; here=&lt;json&gt;". The path starts
    /// "#shared.#ref:&lt;label&gt;" (the hoisted object: "bp:&lt;guid&gt;" or a type name) and goes on with member names,
    /// "name[3]" (an element by index) and "name[Blueprint=&lt;guid&gt;]" (an element by its key).</para>
    /// </summary>
    public static class Runlog
    {
        public sealed class Place
        {
            public string Path, HostJson, HereJson;   // HostJson/HereJson: the leaf's JSON literal, null = the member is not there
            public override string ToString() { return Path + ": " + (HereJson == null ? "only on the host (" + HostJson + ")" : "host=" + HostJson + " here=" + HereJson); }
        }

        public static Place ParsePlace(string text)
        {
            if (text == null) return null;
            int colon = text.IndexOf(": ", StringComparison.Ordinal);
            // the path itself holds ':' ("#ref:bp:..."), so cut at the ": " that is followed by the difference
            int only = text.IndexOf(": only on the host (", StringComparison.Ordinal);
            int host = text.IndexOf(": host=", StringComparison.Ordinal);
            var p = new Place();
            if (only >= 0 && (host < 0 || only < host))
            {
                p.Path = text.Substring(0, only);
                string rest = text.Substring(only + ": only on the host (".Length).TrimEnd();
                if (!rest.EndsWith(")", StringComparison.Ordinal)) return null;
                p.HostJson = rest.Substring(0, rest.Length - 1);
            }
            else if (host >= 0)
            {
                p.Path = text.Substring(0, host);
                string rest = text.Substring(host + ": host=".Length);
                int here = rest.LastIndexOf(" here=", StringComparison.Ordinal);
                if (here < 0) return null;
                p.HostJson = rest.Substring(0, here); p.HereJson = rest.Substring(here + " here=".Length).Trim();
            }
            else return null;
            if (colon < 0 || p.Path.Length == 0 || p.HostJson.Length == 0) return null;
            return p;
        }

        /// <summary>The path's segments: the label of the hoisted object first (with a type, when it is one), then the members.</summary>
        static List<string> Segments(string path, out string label)
        {
            label = null;
            var segs = new List<string>();
            string s = path;
            if (s.StartsWith("#shared.", StringComparison.Ordinal)) s = s.Substring("#shared.".Length);
            if (s.StartsWith("#ref:", StringComparison.Ordinal))
            {
                s = s.Substring("#ref:".Length);
                int end;
                if (s.StartsWith("bp:", StringComparison.Ordinal)) end = Math.Min(s.Length, "bp:".Length + 32);
                else
                {   // a type name: dotted words that start with a capital, up to the first member
                    end = 0;
                    while (end < s.Length)
                    {
                        int dot = s.IndexOf('.', end);
                        string word = dot < 0 ? s.Substring(end) : s.Substring(end, dot - end);
                        if (word.Length == 0 || !char.IsUpper(word[0])) break;
                        end = dot < 0 ? s.Length : dot + 1;
                        if (word.IndexOf('[') >= 0) { end = dot < 0 ? s.Length : dot; break; }
                    }
                    if (end > 0 && end <= s.Length && s[end - 1] == '.') end--;
                }
                label = s.Substring(0, end);
                s = s.Substring(end);
                if (s.StartsWith("[", StringComparison.Ordinal)) { int close = s.IndexOf(']'); s = s.Substring(close + 1); }
                else if (label.IndexOf('[') >= 0) { }
                if (s.StartsWith(".", StringComparison.Ordinal)) s = s.Substring(1);
            }
            int depth = 0; var cur = new StringBuilder();
            foreach (char c in s)
            {
                if (c == '[') depth++;
                if (c == ']') depth--;
                if (c == '.' && depth == 0) { segs.Add(cur.ToString()); cur.Length = 0; }
                else cur.Append(c);
            }
            if (cur.Length > 0) segs.Add(cur.ToString());
            return segs;
        }

        static string Quote(string s) { return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }

        /// <summary>One side's JSON: every object on the path exists on both sides (with a "#probe" member), the leaf only where given.</summary>
        static string Build(List<string> segs, int i, string leafJson, string typeOfRoot)
        {
            var sb = new StringBuilder("{");
            if (i == 0 && typeOfRoot != null) sb.Append("\"$type\":" + Quote(typeOfRoot + ", Assembly-CSharp") + ",");
            sb.Append("\"#probe\":1");
            string seg = segs[i];
            bool last = i == segs.Count - 1;
            int br = seg.IndexOf('[');
            string name = br < 0 ? seg : seg.Substring(0, br);
            string inner;
            if (last) { if (leafJson != null) sb.Append("," + Quote(name) + ":" + leafJson); }
            else
            {
                inner = Build(segs, i + 1, leafJson, null);
                if (br >= 0)
                {
                    string idx = seg.Substring(br + 1, seg.Length - br - 2);
                    if (idx.StartsWith("Blueprint=", StringComparison.Ordinal)) inner = "{\"Blueprint\":" + Quote(idx.Substring("Blueprint=".Length)) + "," + inner.Substring(1);
                    inner = "[" + inner + "]";
                }
                sb.Append("," + Quote(name) + ":" + inner);
            }
            return sb.Append("}").ToString();
        }

        /// <summary>True when the rules still make the two copies' value at this place differ.</summary>
        public static bool StillDiffers(Place p, StateHashRules rules)
        {
            string label;
            List<string> segs = Segments(p.Path, out label);
            if (segs.Count == 0) return true;
            string type = label != null && !label.StartsWith("bp:", StringComparison.Ordinal) ? label : null;
            string host = Build(segs, 0, p.HostJson, type);
            string here = Build(segs, 0, p.HereJson, type);
            return StateHash.NormalizeText(host, rules) != StateHash.NormalizeText(here, rules);
        }
    }
}

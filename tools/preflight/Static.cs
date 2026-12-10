using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>
/// Scenario checks that need neither the game nor the mod's build (tools/preflight/run.sh --static; CI runs it on every
/// pull request). Added 2026-12-10 from the q886 party group's batch (/mnt/project-files/rerun886/party), where about half
/// the failures were of these two kinds:
///   log-line:  a log-seen / log-seen-run / log-unseen text that no log call in src/ can print any more (onesided-gone
///              and party-change waited for lines a newer code path had replaced). A text matches when it can be laid
///              over one statement's string literals in order, with the parts between literals free (they are the
///              values the code puts in, so without a space), and at least half of it (and 6 characters) comes from
///              the literals.
///   fixture:   a fixture's build and check steps disagree. For a fixture F made by "H fixture-save F" in build-*.txt:
///              every fixture-check in check-F.txt asks only what the build's last fixture-check asked, with the same
///              values; the fixture-checks of one scenario agree with each other; and a "# fixture: F chapter N" header
///              anywhere names the chapter the build's fixture-check says.
/// One line per finding: "file:line: [kind] text". A log-unseen of a line that is never printed passes on the PC for
/// the wrong reason, so it is a finding too.
/// </summary>
public static class PreflightStatic
{
    // ---------------------------------------------------------------- log lines
    static readonly Regex Literal = new Regex("@\"((?:[^\"]|\"\")*)\"|\\$?\"((?:[^\"\\\\\\n]|\\\\.)*)\"", RegexOptions.Compiled);
    static readonly Regex WaitLine = new Regex(@"^\s*(?:always\s+)?(?:retry\s+\d+\s+)?(?:[HC][0-9*]?\s+)?(log-seen|log-seen-run|log-unseen)\s+(.*\S)\s*$", RegexOptions.Compiled);

    /// <summary>The string literals of each statement (text between ';', '{' and '}' outside strings), in order.</summary>
    public static List<string[]> Statements(string source)
    {
        var all = new List<string[]>();
        var cur = new List<string>();
        int i = 0;
        while (i < source.Length)
        {
            char c = source[i];
            if (c == '/' && i + 1 < source.Length && source[i + 1] == '/') { int e = source.IndexOf('\n', i); i = e < 0 ? source.Length : e; continue; }
            if (c == '/' && i + 1 < source.Length && source[i + 1] == '*') { int e = source.IndexOf("*/", i + 2, StringComparison.Ordinal); i = e < 0 ? source.Length : e + 2; continue; }
            if (c == '\'') { int e = i + 1; while (e < source.Length && source[e] != '\'') e += source[e] == '\\' ? 2 : 1; i = e + 1; continue; }
            if (c == '"' || ((c == '@' || c == '$') && i + 1 < source.Length && source[i + 1] == '"'))
            {
                Match m = Literal.Match(source, i);
                if (m.Success && m.Index == i)
                {
                    cur.Add(m.Groups[1].Success ? m.Groups[1].Value.Replace("\"\"", "\"") : Unescape(m.Groups[2].Value, c == '$'));
                    i += m.Length; continue;
                }
            }
            if (c == ';' || c == '{' || c == '}') { if (cur.Count > 0) all.Add(cur.ToArray()); cur.Clear(); }
            i++;
        }
        if (cur.Count > 0) all.Add(cur.ToArray());
        return all;
    }

    static string Unescape(string s, bool interpolated)
    {
        var b = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '\\' && i + 1 < s.Length)
            {
                char n = s[++i];
                b.Append(n == 'n' ? '\n' : n == 't' ? '\t' : n == 'r' ? '\r' : n == '0' ? '\0' : n);
            }
            else if (interpolated && s[i] == '{' && !(i + 1 < s.Length && s[i + 1] == '{'))
            {
                // an interpolation hole: a free part, kept as a character no text has
                int e = s.IndexOf('}', i); b.Append('\u0001'); i = e < 0 ? s.Length : e;
            }
            else b.Append(s[i]);
        }
        return b.ToString();
    }

    /// <summary>
    /// The most characters of text that one statement's literals can give when the text is laid over them in order:
    /// text = [free] (end of literal i) [free] (literal i+1) ... [free] (start of literal j) [free]. -1: no way.
    /// </summary>
    public static int Cover(string text, string[] lits)
    {
        int n = text.Length, best = -1;
        // A text inside one literal (an interpolation hole splits a literal into two).
        var parts = new List<string>();
        foreach (string l in lits) parts.AddRange(l.Split('\u0001'));
        foreach (string p in parts) if (p.IndexOf(text, StringComparison.Ordinal) >= 0) return n;
        int k = parts.Count;
        // at[pos][li]: most covered characters with text[0..pos) laid and literal li next (whole, or as the last part)
        var at = new int[n + 1, k + 1];
        for (int p = 0; p <= n; p++) for (int li = 0; li <= k; li++) at[p, li] = -1;
        for (int li = 0; li <= k; li++) at[0, li] = 0;   // the text starts in a free part before literal li
        // ...or with the end of literal li-1 (a proper suffix of at least one character)
        for (int li = 0; li < k; li++)
        {
            string L = parts[li];
            for (int o = 1; o < L.Length; o++)
            {
                int len = L.Length - o;
                if (len <= n && string.CompareOrdinal(text, 0, L, o, len) == 0 && at[len, li + 1] < len) at[len, li + 1] = len;
            }
        }
        for (int p = 0; p <= n; p++)
            for (int li = 0; li <= k; li++)
            {
                int c = at[p, li];
                if (c < 0) continue;
                if (p == n) { best = Math.Max(best, c); continue; }
                // a free part: a value the code puts in (a name, a number, a key), so no space in it
                if (text[p] != ' ' && at[p + 1, li] < c) at[p + 1, li] = c;
                // a literal left out (the other side of a ?: or a branch not taken)
                if (li < k && at[p, li + 1] < c) at[p, li + 1] = c;
                if (li < k)
                {
                    string L = parts[li];
                    if (L.Length > 0 && p + L.Length <= n && string.CompareOrdinal(text, p, L, 0, L.Length) == 0 && at[p + L.Length, li + 1] < c + L.Length)
                        at[p + L.Length, li + 1] = c + L.Length;
                    // the rest of the text is the start of literal li: done
                    int rest = n - p;
                    if (rest > 0 && rest < L.Length && string.CompareOrdinal(text, p, L, 0, rest) == 0) best = Math.Max(best, c + rest);
                }
            }
        return best;
    }

    public static bool Printable(string text, IEnumerable<string[]> statements)
    {
        int need = Math.Max(Math.Min(6, text.Length), (text.Length + 1) / 2);
        foreach (string[] s in statements) if (Cover(text, s) >= need) return true;
        return false;
    }

    // ---------------------------------------------------------------- fixtures
    static readonly Regex Step = new Regex(@"^\s*(?:always\s+)?(?:retry\s+\d+\s+)?([HC][0-9*]?)\s+(fixture-check|fixture-save)\b\s*(.*?)\s*$", RegexOptions.Compiled);
    static readonly Regex Header = new Regex(@"^#\s*fixture:\s*(\S+)(?:\s+chapter\s+(\d+))?", RegexOptions.Compiled);

    /// <summary>"chapter 4 area X quest Q started objective O completed" as (key, value) pairs; repeated keys are kept in order.</summary>
    public static List<KeyValuePair<string, string>> Terms(string args)
    {
        var w = args.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var r = new List<KeyValuePair<string, string>>();
        for (int i = 0; i < w.Length; i++)
        {
            string key = w[i];
            // quest, objective and flag take a name and a state; the rest one value (dlc may be "none")
            int take = key == "quest" || key == "objective" || key == "flag" ? 2 : 1;
            string val = string.Join(" ", w.Skip(i + 1).Take(take).ToArray());
            r.Add(new KeyValuePair<string, string>(key, val));
            i += take;
        }
        return r;
    }

    static string Id(KeyValuePair<string, string> t)
    {
        // quest/objective/flag are told apart by their name; the rest by the key
        if (t.Key == "quest" || t.Key == "objective" || t.Key == "flag") { int sp = t.Value.IndexOf(' '); return t.Key + " " + (sp < 0 ? t.Value : t.Value.Substring(0, sp)); }
        return t.Key;
    }

    /// <summary>Findings about fixtures for the scenarios in the list (file name without .txt -> lines).</summary>
    public static List<string> FixtureFindings(IList<KeyValuePair<string, string[]>> scenarios)
    {
        var found = new List<string>();
        var built = new Dictionary<string, Tuple<string, int, List<KeyValuePair<string, string>>>>(StringComparer.Ordinal);   // fixture -> (build file, line, its last check's terms)
        foreach (var sc in scenarios)
        {
            int lastCheckLine = -1; string lastCheck = null;
            for (int i = 0; i < sc.Value.Length; i++)
            {
                Match m = Step.Match(sc.Value[i]);
                if (!m.Success || sc.Value[i].TrimStart().StartsWith("#")) continue;
                if (m.Groups[2].Value == "fixture-check" && m.Groups[1].Value == "H") { lastCheck = m.Groups[3].Value; lastCheckLine = i + 1; }
                else if (m.Groups[2].Value == "fixture-save" && m.Groups[3].Value.Length > 0)
                {
                    string fx = m.Groups[3].Value.Split(' ').Last();
                    if (lastCheck != null) built[fx] = Tuple.Create(sc.Key, lastCheckLine, Terms(lastCheck));
                }
            }
        }
        foreach (var sc in scenarios)
        {
            string checkOf = sc.Key.StartsWith("check-", StringComparison.Ordinal) ? sc.Key.Substring(6) : null;
            List<KeyValuePair<string, string>> first = null; int firstLine = 0;
            for (int i = 0; i < sc.Value.Length; i++)
            {
                string line = sc.Value[i];
                Match h = Header.Match(line);
                if (h.Success && h.Groups[2].Success)
                {
                    Tuple<string, int, List<KeyValuePair<string, string>>> b;
                    if (built.TryGetValue(h.Groups[1].Value, out b))
                    {
                        string ch = b.Item3.Where(t => t.Key == "chapter").Select(t => t.Value).FirstOrDefault();
                        if (ch != null && ch != h.Groups[2].Value)
                            found.Add(sc.Key + ":" + (i + 1) + ": [fixture] the header says " + h.Groups[1].Value + " is chapter " + h.Groups[2].Value + "; its build checks chapter " + ch + " (" + b.Item1 + ":" + b.Item2 + ")");
                    }
                }
                Match m = Step.Match(line);
                if (!m.Success || line.TrimStart().StartsWith("#") || m.Groups[2].Value != "fixture-check") continue;
                var terms = Terms(m.Groups[3].Value);
                if (first == null) { first = terms; firstLine = i + 1; }
                else if (checkOf != null)
                {
                    string a = string.Join(" ", first.Select(t => Id(t) + "=" + t.Value).OrderBy(x => x, StringComparer.Ordinal).ToArray());
                    string z = string.Join(" ", terms.Select(t => Id(t) + "=" + t.Value).OrderBy(x => x, StringComparer.Ordinal).ToArray());
                    if (a != z) found.Add(sc.Key + ":" + (i + 1) + ": [fixture] this fixture-check differs from the one at line " + firstLine + " (every copy should hold the same fixture)");
                }
                Tuple<string, int, List<KeyValuePair<string, string>>> bt;
                if (checkOf == null || !built.TryGetValue(checkOf, out bt)) continue;
                var byId = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var t in bt.Item3) byId[Id(t)] = t.Value;
                foreach (var t in terms)
                {
                    string v;
                    if (!byId.TryGetValue(Id(t), out v))
                        found.Add(sc.Key + ":" + (i + 1) + ": [fixture] checks " + Id(t) + " " + t.Value + ", which the build never checked before saving " + checkOf + " (" + bt.Item1 + ":" + bt.Item2 + ")");
                    else if (v != t.Value)
                        found.Add(sc.Key + ":" + (i + 1) + ": [fixture] checks " + Id(t) + " " + t.Value + "; the build checked " + v + " (" + bt.Item1 + ":" + bt.Item2 + ")");
                }
            }
        }
        return found;
    }

    // ---------------------------------------------------------------- the run
    public static List<string> LogFindings(IList<KeyValuePair<string, string[]>> scenarios, List<string[]> statements)
    {
        var found = new List<string>();
        var known = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var sc in scenarios)
            for (int i = 0; i < sc.Value.Length; i++)
            {
                if (sc.Value[i].TrimStart().StartsWith("#")) continue;
                Match m = WaitLine.Match(sc.Value[i]);
                if (!m.Success) continue;
                string text = m.Groups[2].Value;
                if (text.IndexOf('{') >= 0) continue;   // a {var} is filled in at run time
                bool ok;
                if (!known.TryGetValue(text, out ok)) known[text] = ok = Printable(text, statements);
                if (!ok) found.Add(sc.Key + ":" + (i + 1) + ": [log-line] " + m.Groups[1].Value + " '" + text + "': no log call in src/ prints this text"
                    + (m.Groups[1].Value == "log-unseen" ? " (so this step passes whatever happens)" : ""));
            }
        return found;
    }

    public static List<KeyValuePair<string, string[]>> ReadScenarios(IEnumerable<string> paths)
    {
        var list = new List<KeyValuePair<string, string[]>>();
        foreach (string p in paths)
        {
            var files = Directory.Exists(p) ? Directory.GetFiles(p, "*.txt").OrderBy(x => x, StringComparer.Ordinal).ToArray() : new[] { p };
            foreach (string f in files) list.Add(new KeyValuePair<string, string[]>(Path.GetFileNameWithoutExtension(f), File.ReadAllLines(f)));
        }
        return list;
    }

    public static int Run(string srcDir, IList<string> scenarioPaths, IList<string> only)
    {
        var statements = new List<string[]>();
        foreach (string f in Directory.GetFiles(srcDir, "*.cs", SearchOption.AllDirectories)) statements.AddRange(Statements(File.ReadAllText(f)));
        // The fixture rules need every scenario (a check-* file's build may not be among the changed ones).
        var all = ReadScenarios(scenarioPaths.Count > 0 ? scenarioPaths : new[] { "tests/scenarios" });
        var onlySet = only != null && only.Count > 0 ? new HashSet<string>(only.Select(Path.GetFileNameWithoutExtension), StringComparer.Ordinal) : null;
        var scope = onlySet == null ? all : all.Where(s => onlySet.Contains(s.Key)).ToList();
        var found = LogFindings(scope, statements);
        found.AddRange(FixtureFindings(all).Where(f => onlySet == null || onlySet.Contains(f.Substring(0, f.IndexOf(':')))));
        foreach (string f in found) Console.WriteLine(f);
        Console.WriteLine("static: " + scope.Count + " scenario(s), " + found.Count + " finding(s)" + (found.Count == 0 ? ": ok" : ""));
        return found.Count == 0 ? 0 : 1;
    }

    public static int Main(string[] args)
    {
        var paths = new List<string>(); var only = new List<string>(); string src = "src";
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--src" && i + 1 < args.Length) src = args[++i];
            else if (args[i] == "--only" && i + 1 < args.Length) only.Add(args[++i]);
            else paths.Add(args[i]);
        }
        return Run(src, paths, only);
    }
}

// Wiring checks (issue #52): names in one file that must match names in another, read from src/ and the hook list
// without the game. No ports, no threads. Each check is a function of the source text, so the test also runs it on
// mutated copies (a renamed parameter, a moved postfix, a second hook, a misspelt action, a renamed topic) and expects
// exactly that one check to fail.
//  1. patches: every prefix/postfix named in Hook() is a static method of class Hooks (src/Main.cs), not overloaded;
//     its parameters are the original's real names (from hooks/hooks-*.txt) or Harmony's special names, __instance only
//     on instance methods, __result only on non-void originals and of the same type, and a prefix returns bool or void.
//     A Prefix/Postfix method of Hooks that nothing uses is printed as a warning.
//  2. multi: an original hooked on more than one line is listed in HookOwners.MultiHooked (Harmony 2 runs every prefix).
//  3. actions: every bot action in tests/scenarios/*.txt and in the soak generator is handled in src/.
//  4. topics: every game-message topic sent from src/Game or src/Main.cs has a handler.
//  6. fields (#93): no field or auto-property of GameBridge, Main or Hooks names a feature-only game type (a source-level
//     stand-in for tools/coretypes/run.sh, which needs the game's assemblies and also sees lambdas' delegate caches).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using KingmakerCoop;

/// <summary>One source file: its name, its text and its text with comments blanked (same offsets).</summary>
sealed class WiringFile
{
    public string Name, Text, Clean;
    public WiringFile(string name, string text) { Name = name; Text = text ?? ""; Clean = HookSourceScan.Clean(Text); }
    int[] _starts;
    public int LineOf(int index)
    {
        if (_starts == null) { var l = new List<int> { 0 }; for (int i = 0; i < Text.Length; i++) if (Text[i] == '\n') l.Add(i + 1); _starts = l.ToArray(); }
        int at = Array.BinarySearch(_starts, index);
        return at >= 0 ? at + 1 : ~at;
    }
    public string At(int index) { return Name + ":" + LineOf(index); }
}

/// <summary>The checks. Each returns its problems (empty = passed); each problem names a file and line and the fix.</summary>
static class WiringChecks
{
    // ------------------------------------------------------------------ 1. patch methods against the hook list

    public sealed class PatchMethod
    {
        public string Name, Returns, Where;
        public List<KeyValuePair<string, string>> Params = new List<KeyValuePair<string, string>>();   // type, name
    }

    static readonly Regex MethodHead = new Regex(@"\bstatic\s+((?:[A-Za-z_][\w\.]*(?:<[^;{}()]*?>)?(?:\[\])?\??)\s+)([A-Za-z_]\w*)\s*\(", RegexOptions.Compiled);

    /// <summary>The static methods declared between <paramref name="from"/> and <paramref name="to"/> of a file.</summary>
    public static List<PatchMethod> Methods(WiringFile f, int from, int to)
    {
        var list = new List<PatchMethod>();
        string s = f.Clean;
        foreach (Match m in MethodHead.Matches(s))
        {
            if (m.Index < from || m.Index >= to) continue;
            string ret = m.Groups[1].Value.Trim();
            if (ret == "readonly" || ret == "class" || ret == "new" || ret == "extern" || ret == "event") continue;
            int open = m.Index + m.Length - 1, close = HookSourceScan.Matching(s, open);
            if (close < 0) continue;
            var pm = new PatchMethod { Name = m.Groups[2].Value, Returns = ret, Where = f.At(m.Index) };
            foreach (string raw in HookSourceScan.SplitArgs(s, open, close))
            {
                string p = Regex.Replace(raw, @"^\s*(\[[^\]]*\]\s*)+", "");
                int eq = p.IndexOf('=');
                if (eq >= 0) p = p.Substring(0, eq);
                p = Regex.Replace(p.Trim(), @"\s+", " ");
                int sp = p.LastIndexOf(' ');
                if (sp < 0) continue;
                pm.Params.Add(new KeyValuePair<string, string>(p.Substring(0, sp).Trim(), p.Substring(sp + 1)));
            }
            list.Add(pm);
        }
        return list;
    }

    /// <summary>The body of "static class Hooks" in a file: start and end offsets, or false.</summary>
    public static bool HooksClass(WiringFile f, out int from, out int to)
    {
        from = to = -1;
        Match m = Regex.Match(f.Clean, @"\bstatic\s+class\s+Hooks\b");
        if (!m.Success) return false;
        int open = f.Clean.IndexOf('{', m.Index);
        if (open < 0) return false;
        int close = HookSourceScan.Matching(f.Clean, open);
        if (close < 0) return false;
        from = open; to = close;
        return true;
    }

    /// <summary>The original's real signature as the hook list keeps it: static, return type, parameter (type, name) pairs.</summary>
    public static bool ParseSig(string sig, out bool isStatic, out string ret, out List<KeyValuePair<string, string>> ps)
    {
        isStatic = false; ret = ""; ps = new List<KeyValuePair<string, string>>();
        if (string.IsNullOrEmpty(sig) || sig == "-") return false;
        foreach (string part in sig.Split('|').Select(x => x.Trim()))
        {
            if (part.StartsWith("static=")) isStatic = part == "static=1";
            else if (part.StartsWith("ret=")) ret = part.Substring(4);
            else if (part.StartsWith("params="))
                foreach (string one in part.Substring(7).Split(';').Select(x => x.Trim()).Where(x => x != ""))
                {
                    int sp = one.LastIndexOf(' ');
                    if (sp > 0) ps.Add(new KeyValuePair<string, string>(one.Substring(0, sp), one.Substring(sp + 1)));
                }
        }
        return true;
    }

    static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>
    {
        { "bool", "Boolean" }, { "int", "Int32" }, { "uint", "UInt32" }, { "long", "Int64" }, { "ulong", "UInt64" }, { "short", "Int16" },
        { "ushort", "UInt16" }, { "byte", "Byte" }, { "sbyte", "SByte" }, { "float", "Single" }, { "double", "Double" }, { "decimal", "Decimal" },
        { "string", "String" }, { "object", "Object" }, { "char", "Char" }, { "void", "Void" },
    };

    /// <summary>A type as written in C# or as the hook list writes it, reduced to its last name: "ref bool" and "System.Boolean" are both "Boolean".</summary>
    public static string ShortType(string t)
    {
        t = Regex.Replace((t ?? "").Trim(), @"^(ref|out|in|params|this)\s+", "");
        t = t.TrimEnd('&');
        string alias;
        if (Aliases.TryGetValue(t, out alias)) return alias;
        int lt = t.IndexOfAny(new[] { '<', '`' });
        string head = lt >= 0 ? t.Substring(0, lt) : t, tail = lt >= 0 ? t.Substring(lt) : "";
        int dot = Math.Max(head.LastIndexOf('.'), head.LastIndexOf('+'));
        head = dot >= 0 ? head.Substring(dot + 1) : head;
        if (tail.StartsWith("`")) tail = Regex.Replace(tail, @"^`\d+", "");
        if (tail != "")
        {
            // generic arguments: each reduced the same way
            string inner = tail.Trim('<', '>');
            tail = "<" + string.Join(",", inner.Split(',').Select(ShortType).ToArray()) + ">";
        }
        if (head == "Nullable" && tail != "") return tail.Trim('<', '>') + "?";
        if (head.EndsWith("?")) return ShortType(head.TrimEnd('?')) + "?";
        return head + tail;
    }

    static readonly string[] Special = { "__instance", "__result", "__state", "__originalMethod", "__args", "__runOriginal", "__exception" };

    /// <summary>Check 1. <paramref name="unused"/> gets the Prefix/Postfix methods of Hooks that no hook names (warnings).</summary>
    public static List<string> Patches(List<WiringFile> files, HookManifest manifest, out List<string> unused)
    {
        var problems = new List<string>();
        unused = new List<string>();
        WiringFile main = files.FirstOrDefault(f => f.Name == "Main.cs");
        int from, to;
        if (main == null || !HooksClass(main, out from, out to)) { problems.Add("src/Main.cs: no 'static class Hooks' found (Hook() looks for patch methods there)"); return problems; }
        List<PatchMethod> hooks = Methods(main, from, to);
        var elsewhere = new List<PatchMethod>();
        foreach (WiringFile f in files)
        {
            var mine = Methods(f, 0, f.Clean.Length);
            if (f == main) mine = mine.Where(x => !hooks.Any(h => h.Where == x.Where)).ToList();
            elsewhere.AddRange(mine);
        }
        foreach (var g in hooks.GroupBy(h => h.Name).Where(g => g.Count() > 1))
            problems.Add(g.First().Where + ": Hooks." + g.Key + " is overloaded (" + string.Join(", ", g.Select(x => x.Where).ToArray()) + "): Hook() finds patch methods by name alone, give each its own name");

        List<HookSite> sites = HookSourceScan.Scan(files.Select(f => new KeyValuePair<string, string>(f.Name, f.Text)).ToList());
        var used = new HashSet<string>();
        foreach (HookSite s in sites.Where(x => x.Kind == HookSite.HookKind))
        {
            HookEntry e = manifest.Entries.FirstOrDefault(x => x.Src == s.SourceKey);
            bool isStatic = false; string ret = ""; List<KeyValuePair<string, string>> real = null;
            bool known = e != null && ParseSig(e.Sig, out isStatic, out ret, out real);
            foreach (string name in new[] { s.Prefix, s.Postfix })
            {
                if (string.IsNullOrEmpty(name)) continue;
                used.Add(name);
                bool isPrefix = name == s.Prefix;
                var found = hooks.Where(h => h.Name == name).ToList();
                if (found.Count == 0)
                {
                    var other = elsewhere.FirstOrDefault(h => h.Name == name);
                    problems.Add(s.Where + ": the patch method " + name + " is not in class Hooks" + (other != null ? " (it is at " + other.Where + "): move it into class Hooks" : ": add it there or fix the name in this Hook() call"));
                    continue;
                }
                if (!known || found.Count > 1) continue;   // not in the hook list: the hookcheck suite says so
                PatchMethod pm = found[0];
                if (isPrefix && ShortType(pm.Returns) != "Boolean" && ShortType(pm.Returns) != "Void")
                    problems.Add(pm.Where + ": the prefix " + name + " returns " + pm.Returns + ": a prefix returns bool or void");
                foreach (var p in pm.Params)
                {
                    string pn = p.Value;
                    if (pn.StartsWith("___")) continue;   // a private field of the original's class
                    if (pn == "__instance")
                    {
                        if (isStatic) problems.Add(pm.Where + ": " + name + " takes __instance but " + e.Key + " is static (used at " + s.Where + "): remove the parameter");
                        continue;
                    }
                    if (pn == "__result")
                    {
                        if (ShortType(ret) == "Void") problems.Add(pm.Where + ": " + name + " takes __result but " + e.Key + " returns void (used at " + s.Where + "): remove the parameter");
                        else if (ShortType(p.Key) != ShortType(ret)) problems.Add(pm.Where + ": " + name + "'s __result is " + p.Key + " but " + e.Key + " returns " + ret + " (used at " + s.Where + "): use the same type");
                        continue;
                    }
                    if (Special.Contains(pn) || Regex.IsMatch(pn, @"^__\d+$")) continue;
                    if (pn.StartsWith("__")) { problems.Add(pm.Where + ": " + name + " has the parameter " + pn + ", which is no Harmony name (" + string.Join(", ", Special) + ", __0.., ___field)"); continue; }
                    if (!real.Any(r => r.Value == pn))
                        problems.Add(pm.Where + ": " + name + " has the parameter '" + pn + "' but " + e.Key + " has only (" + string.Join(", ", real.Select(r => r.Value).ToArray())
                            + ") (used at " + s.Where + "): Harmony matches by the original's real names, rename it");
                }
            }
        }
        // Names used by hand (the autonomy loop's harmony.Patch, nameof, a string): not a leftover.
        string all = string.Join("\n", files.Select(f => f.Text).ToArray());
        foreach (PatchMethod h in hooks)
            if ((h.Name.EndsWith("Prefix") || h.Name.EndsWith("Postfix")) && !used.Contains(h.Name) && !all.Contains("\"" + h.Name + "\"") && !Regex.IsMatch(all, @"\b(nameof\s*\(\s*(Hooks\.)?|Hooks\.)" + h.Name + @"\b"))
                unused.Add(h.Where + ": Hooks." + h.Name + " is used by no hook (a leftover, or its name is mistyped in Hook())");
        return problems;
    }

    // ------------------------------------------------------------------ 2. originals hooked more than once

    public static List<string> Multi(HookManifest manifest, IDictionary<string, string> listed)
    {
        var problems = new List<string>();
        var groups = manifest.Entries.Where(e => e.Kind == "H").GroupBy(e => e.Key).Where(g => g.Count() > 1).ToList();
        foreach (var g in groups)
        {
            string why;
            if (!listed.TryGetValue(g.Key, out why) || string.IsNullOrEmpty(why))
                problems.Add("hooks list: " + g.Key + " is hooked " + g.Count() + " times (" + string.Join("; ", g.Select(e => e.Src.Substring(e.Src.LastIndexOf(' ') + 1)).ToArray())
                    + "). Harmony 2 runs every prefix and postfix even after one returns false (#19): check each one, then add it to HookOwners.MultiHooked in src/Hookcheck.cs with a reason");
        }
        foreach (string k in listed.Keys)
            if (!groups.Any(g => g.Key == k)) problems.Add("src/Hookcheck.cs: HookOwners.MultiHooked lists " + k + ", which is no longer hooked more than once: remove it");
        return problems;
    }

    // ------------------------------------------------------------------ 3. bot actions

    /// <summary>Words that TestBot reads itself (not handed to an action handler).</summary>
    public static readonly string[] BotKeywords = { "wait", "include", "scenarios:", "expect-same", "expect-min", "expect-instep", "scenario", "missing-scenario" };

    static readonly Regex Handled = new Regex(@"\bw\[0\]\s*[!=]=\s*""([^""]+)""|\bcase\s+""([^""]+)""\s*:", RegexOptions.Compiled);

    public static HashSet<string> HandledActions(IEnumerable<WiringFile> files)
    {
        var set = new HashSet<string>();
        foreach (WiringFile f in files) foreach (Match m in Handled.Matches(f.Clean)) set.Add(m.Groups[1].Success && m.Groups[1].Value != "" ? m.Groups[1].Value : m.Groups[2].Value);
        return set;
    }

    /// <summary>Check 3. <paramref name="scripts"/>: scenario files; <paramref name="soak"/>: the soak source, whose "H x"/"C x" literals are actions too.</summary>
    public static List<string> Actions(IEnumerable<WiringFile> handlers, IEnumerable<WiringFile> scripts, WiringFile soak, out int count)
    {
        var problems = new List<string>();
        HashSet<string> known = HandledActions(handlers);
        var used = new List<KeyValuePair<string, string>>();   // action, where
        foreach (WiringFile f in scripts)
        {
            string[] lines = f.Text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i];
                int hash = l.IndexOf('#');
                if (hash >= 0) l = l.Substring(0, hash);
                string[] w = l.Split(new[] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                if (w.Length == 0) continue;
                int letter;   // tables: C1, C2, C3 and C* are roles like H and C (docs/test-tables.md)
                // random play (fuzz-*.txt): "$who" is the copy the soak picks (src/Soak.cs, FuzzPlay), a role as well
                if ((w[0] == "H" || TestBot.ClientRole(w[0], out letter) || w[0].StartsWith("$")) && w.Length > 1) used.Add(new KeyValuePair<string, string>(w[1], f.Name + ":" + (i + 1)));
                else used.Add(new KeyValuePair<string, string>(w[0], f.Name + ":" + (i + 1)));
            }
        }
        if (soak != null)
            foreach (Match m in Regex.Matches(soak.Clean, @"""(?:[HC] )?([a-z][\w\-]*)(?: [^""]*)?"""))
            {
                string lit = m.Value.Trim('"');
                if (!Regex.IsMatch(lit, @"^[HC] [a-z]") && !Regex.IsMatch(lit, @"^(wait|expect-instep|expect-same)( |$)")) continue;
                string[] w = lit.Split(' ');
                used.Add(new KeyValuePair<string, string>(w[0] == "H" || w[0] == "C" ? w[1] : w[0], soak.At(m.Index)));
            }
        var bad = used.Where(u => !known.Contains(u.Key) && !BotKeywords.Contains(u.Key)).ToList();
        foreach (var g in bad.GroupBy(u => u.Key))
            problems.Add(g.First().Value + ": the bot action '" + g.Key + "' is handled nowhere (no w[0] == \"" + g.Key + "\" or case \"" + g.Key + "\": in src/Game, src/TestBot.cs, src/Botsteam.cs, src/Soak.cs, src/Main.cs)"
                + (g.Count() > 1 ? " - also " + string.Join(", ", g.Skip(1).Take(4).Select(u => u.Value).ToArray()) : "") + ": fix the spelling or add the action to a BotAction part");
        count = used.Select(u => u.Key).Distinct().Count();
        return problems;
    }

    // ------------------------------------------------------------------ 4. game-message topics

    /// <summary>Topics built at run time, by file: the expression as written, and why it is fine.</summary>
    public static readonly Dictionary<string, string> RuntimeTopics = new Dictionary<string, string>
    {
        { "GameBridge.Portraits.cs m.Key", "portraits.* topics chosen per message from a list of literals in the same method" },
        { "GameBridge.Vendor.cs topic", "GameBridge.SendBulk passes its caller's topic on; the callers' topics are checked" },
        { "GameBridge.Requests.cs topic", "GameBridge.SendRequest (#430 step 4) passes its caller's topic on; the callers' topics are checked" },
    };

    static readonly Regex ConstDecl = new Regex(@"\bconst\s+string\s+([^;]+);", RegexOptions.Compiled);

    public static Dictionary<string, string> Consts(IEnumerable<WiringFile> files)
    {
        var raw = new Dictionary<string, string>();
        foreach (WiringFile f in files)
            foreach (Match m in ConstDecl.Matches(f.Clean))
            {
                string body = m.Groups[1].Value;
                foreach (string part in HookSourceScan.SplitArgs("(" + body + ")", 0, body.Length + 1))
                {
                    int eq = part.IndexOf('=');
                    if (eq > 0) raw[part.Substring(0, eq).Trim()] = part.Substring(eq + 1).Trim();
                }
            }
        var values = new Dictionary<string, string>();
        for (int pass = 0; pass < 5; pass++)
            foreach (var kv in raw)
                if (!values.ContainsKey(kv.Key)) { string v = Eval(kv.Value, values); if (v != null) values[kv.Key] = v; }
        return values;
    }

    /// <summary>A string expression of literals and consts joined by '+'; null when anything else is in it.</summary>
    public static string Eval(string expr, IDictionary<string, string> consts)
    {
        expr = (expr ?? "").Trim();
        if (expr == "") return null;
        var parts = new List<string>();
        int depth = 0, start = 0;
        for (int i = 0; i < expr.Length; i++)
        {
            int lit = HookSourceScan.SkipLiteral(expr, i);
            if (lit > i) { i = lit - 1; continue; }
            char c = expr[i];
            if (c == '(') depth++; else if (c == ')') depth--;
            else if (c == '+' && depth == 0) { parts.Add(expr.Substring(start, i - start).Trim()); start = i + 1; }
        }
        parts.Add(expr.Substring(start).Trim());
        var b = new System.Text.StringBuilder();
        foreach (string p in parts)
        {
            string u = HookSourceScan.Unquote(p);
            if (u != null) { b.Append(u); continue; }
            string name = p.Contains('.') ? p.Substring(p.LastIndexOf('.') + 1) : p;
            string v;
            if (Regex.IsMatch(p, @"^[A-Za-z_][\w\.]*$") && consts.TryGetValue(name, out v)) { b.Append(v); continue; }
            return null;
        }
        return b.ToString();
    }

    static readonly Regex SendCall = new Regex(@"\b(SendGame|SendGameTo|SendBulk|SendBulkTo|SendGameBulk|SendRequest)\s*\(", RegexOptions.Compiled);

    public sealed class Sent { public string Topic, Expr, Where; }

    public static List<Sent> Sends(IEnumerable<WiringFile> files, IDictionary<string, string> consts, List<string> unresolved)
    {
        var list = new List<Sent>();
        foreach (WiringFile f in files)
            foreach (Match m in SendCall.Matches(f.Clean))
            {
                string before = f.Clean.Substring(Math.Max(0, m.Index - 40), Math.Min(40, m.Index));
                if (Regex.IsMatch(before, @"\b(void|bool|int)\s+$")) continue;   // the method's own declaration
                int open = m.Index + m.Length - 1, close = HookSourceScan.Matching(f.Clean, open);
                if (close < 0) continue;
                List<string> args = HookSourceScan.SplitArgs(f.Text, open, close);
                int at = m.Groups[1].Value == "SendGameTo" || m.Groups[1].Value == "SendBulkTo" ? 1 : 0;   // (player, topic, ...)
                if (args.Count <= at) continue;
                string expr = args[at];
                string v = Eval(expr, consts);
                if (v == null)
                {
                    string why;
                    if (!RuntimeTopics.TryGetValue(f.Name + " " + expr, out why)) unresolved.Add(f.At(m.Index) + ": the topic '" + expr + "' is built at run time: make it a literal or a const, or list it in WiringChecks.RuntimeTopics with a reason");
                    continue;
                }
                list.Add(new Sent { Topic = v, Expr = expr, Where = f.At(m.Index) });
            }
        return list;
    }

    /// <summary>Check 4b (audit 2026-12-08 A3): two topic consts (names ending in "Topic") with the same literal value, in
    /// different files or under different names. Two features that share a message name route each other's messages
    /// (Hostturns.EndTopic and the turn-based TurnsEndTopic were both "turns.end"). Allowed pairs go in SharedTopics.</summary>
    public static List<string> DuplicateTopics(IEnumerable<WiringFile> all)
    {
        var where = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (WiringFile f in all)
            foreach (Match m in ConstDecl.Matches(f.Clean))
            {
                string body = m.Groups[1].Value;
                foreach (string part in HookSourceScan.SplitArgs("(" + body + ")", 0, body.Length + 1))
                {
                    int eq = part.IndexOf('=');
                    if (eq <= 0) continue;
                    string name = part.Substring(0, eq).Trim(), v = HookSourceScan.Unquote(part.Substring(eq + 1).Trim());
                    if (v == null || v == "" || !name.EndsWith("Topic", StringComparison.Ordinal)) continue;
                    List<string> l;
                    if (!where.TryGetValue(v, out l)) where[v] = l = new List<string>();
                    string at = f.Name + " " + name;
                    if (!l.Contains(at)) l.Add(at);
                }
            }
        return where.Where(kv => kv.Value.Count > 1 && !SharedTopics.Contains(kv.Key))
            .Select(kv => "the topic '" + kv.Key + "' is declared by " + string.Join(" and ", kv.Value.ToArray()) + ": give each feature its own name (or list it in WiringChecks.SharedTopics with a reason)").ToList();
    }

    /// <summary>Topic values that two consts may share on purpose (one feature naming another's topic).</summary>
    public static readonly HashSet<string> SharedTopics = new HashSet<string>(StringComparer.Ordinal) { };

    /// <summary>Check 4. Exact handlers: topic == / != X, case X:, Kind == / != X (the conversation steps). A family handled
    /// only by topic.StartsWith(prefix) counts when no exact handler exists for any topic of that family (it is passed on whole).</summary>
    public static List<string> Topics(IEnumerable<WiringFile> senders, IEnumerable<WiringFile> handlers, IEnumerable<WiringFile> all, out int count)
    {
        var problems = new List<string>();
        Dictionary<string, string> consts = Consts(all);
        List<Sent> sent = Sends(senders, consts, problems);
        var exact = new HashSet<string>();
        var prefixes = new HashSet<string>();
        foreach (WiringFile f in handlers)
        {
            foreach (Match m in Regex.Matches(f.Clean, @"\b(?:topic|Kind)\s*[!=]=\s*((?:""[^""]*""|[A-Za-z_][\w\.]*)(?:\s*\+\s*(?:""[^""]*""|[A-Za-z_][\w\.]*))*)"))
            { string v = Eval(m.Groups[1].Value, consts); if (v != null) exact.Add(v); }
            foreach (Match m in Regex.Matches(f.Clean, @"\bcase\s+([^:\n]+?)\s*:"))
            { string v = Eval(m.Groups[1].Value, consts); if (v != null) exact.Add(v); }
            foreach (Match m in Regex.Matches(f.Clean, @"\btopic\.StartsWith\s*\(\s*([^,)]+)"))
            { string v = Eval(m.Groups[1].Value, consts); if (v != null) prefixes.Add(v); }
        }
        foreach (var g in sent.GroupBy(s => s.Topic))
        {
            if (exact.Contains(g.Key)) continue;
            string family = prefixes.Where(p => g.Key.StartsWith(p, StringComparison.Ordinal)).OrderByDescending(p => p.Length).FirstOrDefault();
            if (family != null && !exact.Any(x => x.StartsWith(family, StringComparison.Ordinal))) continue;
            problems.Add(g.First().Where + ": the topic '" + g.Key + "' is sent but nothing handles it (no topic == / case / Kind == for it" + (family != null ? "; the '" + family + "' handler matches its topics one by one" : "")
                + "): the other copy drops it without a word. Fix the name or add a handler");
        }
        count = sent.Select(s => s.Topic).Distinct().Count();
        return problems;
    }

    // ------------------------------------------------------------------ 6. class-level game types (#5, #93)
    // A source-level approximation of tools/coretypes/run.sh, which needs the built mod and the game's assemblies:
    // the fields and auto-properties of GameBridge, Main and Hooks (and of the mod's structs they hold) may name only
    // types known not to be feature-only game types. It cannot see the delegate caches the compiler adds for lambdas
    // (the tool can), and it goes by simple names, so tools/coretypes/run.sh stays the real check before a PR.

    public static readonly string[] FieldRoots = { "GameBridge", "Main", "Hooks" };

    /// <summary>Unity, UMM and Harmony types (not game types to tools/coretypes: only Assembly-CSharp and its firstpass are).</summary>
    static readonly HashSet<string> NotGame = new HashSet<string>
    {
        "Vector2", "Vector3", "Vector4", "Quaternion", "Color", "Color32", "Rect", "RectOffset", "Texture", "Texture2D", "Sprite", "GameObject", "Transform", "RectTransform",
        "MonoBehaviour", "Component", "KeyCode", "GUIStyle", "GUIContent", "GUILayoutOption", "Font", "Camera", "Bounds", "Coroutine", "AudioClip", "Material", "Mesh",
        "UnityModManager", "ModEntry", "ModSettings", "ModLogger", "HarmonyInstance", "HarmonyMethod",
    };
    static readonly string[] NotGamePrefixes = { "System.", "UnityEngine.", "UnityModManagerNet.", "Harmony12.", "KingmakerCoop." };
    static readonly HashSet<string> Keywords = new HashSet<string>
    {
        "bool", "byte", "sbyte", "short", "ushort", "int", "uint", "long", "ulong", "float", "double", "decimal", "char", "string", "object", "void", "dynamic",
    };
    static readonly HashSet<string> Modifiers = new HashSet<string> { "public", "private", "protected", "internal", "static", "readonly", "volatile", "const", "new", "event", "unsafe" };
    static HashSet<string> _bcl;
    static bool Bcl(string name)
    {
        if (_bcl == null)
        {
            var set = new HashSet<string>();
            foreach (var asm in new[] { typeof(object).Assembly, typeof(Uri).Assembly, typeof(Enumerable).Assembly })
                foreach (Type t in asm.GetTypes()) { if (!t.IsPublic && !t.IsNestedPublic) continue; string n = t.Name; int tick = n.IndexOf('`'); set.Add(tick < 0 ? n : n.Substring(0, tick)); }
            _bcl = set;
        }
        return _bcl.Contains(name);
    }

    /// <summary>The text with comments, literals and the preprocessor branches the real build leaves out blanked (same offsets).
    /// COOP_STUBS and NO_STEAM count as not defined.</summary>
    public static string RealBuildText(string text)
    {
        var b = new System.Text.StringBuilder(HookSourceScan.Clean(text));
        string[] lines = (text ?? "").Split('\n');
        var live = new Stack<bool>(); bool on = true; int at = 0;
        foreach (string line in lines)
        {
            string l = line.Trim();
            Match m = Regex.Match(l, @"^#\s*(if|elif|else|endif)\b\s*(!?)\s*(\w*)");
            if (m.Success)
            {
                string d = m.Groups[1].Value; bool cond = m.Groups[2].Value == "!";   // every symbol is undefined: "#if X" is off, "#if !X" is on
                if (d == "if") { live.Push(on); on = on && cond; }
                else if (d == "else" && live.Count > 0) on = live.Peek() && !on;
                else if (d == "elif" && live.Count > 0) on = live.Peek() && !on && cond;
                else if (d == "endif" && live.Count > 0) on = live.Pop();
            }
            else if (!on) for (int i = at; i < at + line.Length; i++) if (b[i] != '\r') b[i] = ' ';
            at += line.Length + 1;
        }
        string s = b.ToString();
        for (int i = 0; i < s.Length; i++)
        {
            int lit = HookSourceScan.SkipLiteral(s, i);
            if (lit > i) { for (int k = i; k < lit; k++) if (b[k] != '\n') b[k] = ' '; i = lit - 1; }
        }
        return b.ToString();
    }

    public sealed class FieldDecl { public string Owner, Type, Name, Where; }

    static int PlainAssign(string s)
    {
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '(' || s[i] == '[' || s[i] == '{') { int close = HookSourceScan.Matching(s, i); if (close < 0) return -1; i = close; continue; }   // a default value in a parameter list is no assignment
            if (s[i] != '=') continue;
            char prev = i > 0 ? s[i - 1] : ' ', next = i + 1 < s.Length ? s[i + 1] : ' ';
            if (next == '=') { i++; continue; }
            if (next == '>') return -2 - i;                         // "=>" first: an expression-bodied member, not a field
            if (prev == '!' || prev == '<' || prev == '>') continue;
            return i;
        }
        return -1;
    }

    static void AddField(List<FieldDecl> into, WiringFile f, string owner, string s, int from, int to)
    {
        string head = s.Substring(from, to - from);
        int lead = head.Length - head.TrimStart().Length;
        string h = head.Trim();
        while (h.StartsWith("[")) { int close = HookSourceScan.Matching(h, 0); if (close < 0) return; h = h.Substring(close + 1).TrimStart(); }
        while (true)
        {
            Match m = Regex.Match(h, @"^([a-z]+)\s+");
            if (!m.Success || !Modifiers.Contains(m.Groups[1].Value)) break;
            h = h.Substring(m.Length);
        }
        if (h.Length == 0 || h.StartsWith("using ") || h.StartsWith("delegate ") || h.StartsWith("return ") || h.IndexOf('(') >= 0) return;
        // The type ends at the first space outside <...> and [...] that is followed by a name and not part of a dotted name.
        int depth = 0, cut = -1;
        for (int i = 0; i < h.Length && cut < 0; i++)
        {
            char c = h[i];
            if (c == '<' || c == '[') depth++;
            else if (c == '>' || c == ']') depth--;
            else if (char.IsWhiteSpace(c) && depth == 0)
            {
                int j = i; while (j < h.Length && char.IsWhiteSpace(h[j])) j++;
                int k = i - 1; while (k >= 0 && char.IsWhiteSpace(h[k])) k--;
                if (j < h.Length && (char.IsLetter(h[j]) || h[j] == '_' || h[j] == '@') && k >= 0 && h[k] != '.' && h[k] != ',') cut = i;
            }
        }
        if (cut < 0) return;
        into.Add(new FieldDecl { Owner = owner, Type = Regex.Replace(h.Substring(0, cut), @"\s+", ""), Name = Regex.Replace(h.Substring(cut).Trim(), @"\s+", " "), Where = f.At(from + lead) });
    }

    static readonly Regex TypeHead = new Regex(@"\b(class|struct|interface|enum)\s+([A-Za-z_]\w*)", RegexOptions.Compiled);
    static readonly Regex AutoBody = new Regex(@"^(\s*(\[[^\]]*\]\s*)?((public|private|protected|internal)\s+)*(get|set)\s*;)+\s*$", RegexOptions.Compiled);

    /// <summary>Every field and auto-property (its backing field) declared in the classes and structs of a file, in the real build.</summary>
    public static List<FieldDecl> Fields(WiringFile f, HashSet<string> structs)
    {
        var list = new List<FieldDecl>();
        string s = RealBuildText(f.Text);
        var owners = new Stack<string>();   // null: a namespace
        int start = 0;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '(' || c == '[') { int close = HookSourceScan.Matching(s, i); if (close < 0) break; i = close; continue; }
            if (c == '}') { if (owners.Count > 0) owners.Pop(); start = i + 1; continue; }
            if (c == ';')
            {
                if (owners.Count > 0 && owners.Peek() != null)
                {
                    int eq = PlainAssign(s.Substring(start, i - start));
                    if (eq > -2) AddField(list, f, owners.Peek(), s, start, eq >= 0 ? start + eq : i);
                }
                start = i + 1; continue;
            }
            if (c != '{') continue;
            string head = s.Substring(start, i - start);
            int end = HookSourceScan.Matching(s, i);
            if (end < 0) break;
            int assign = PlainAssign(head);
            Match th = TypeHead.Match(head);
            if (Regex.IsMatch(head, @"^\s*namespace\b")) { owners.Push(null); start = i + 1; continue; }
            if (th.Success && assign == -1 && head.IndexOf('(') < 0)
            {
                if (th.Groups[1].Value == "enum" || th.Groups[1].Value == "interface") { i = end; start = i + 1; continue; }
                if (th.Groups[1].Value == "struct" && structs != null) structs.Add(th.Groups[2].Value);
                owners.Push(th.Groups[2].Value); start = i + 1; continue;
            }
            if (owners.Count == 0 || owners.Peek() == null) { i = end; start = i + 1; continue; }
            if (assign >= 0)
            {
                // A field with a braced initializer: the declaration ends at the next ';' outside brackets.
                AddField(list, f, owners.Peek(), s, start, start + assign);
                int j = end + 1;
                while (j < s.Length && s[j] != ';') { if (s[j] == '(' || s[j] == '[' || s[j] == '{') { int close = HookSourceScan.Matching(s, j); if (close < 0) break; j = close; } j++; }
                i = j; start = i + 1; continue;
            }
            if (assign == -1 && head.IndexOf('(') < 0 && AutoBody.IsMatch(s.Substring(i + 1, end - i - 1)))
            {
                AddField(list, f, owners.Peek(), s, start, i);
                int j = end + 1; while (j < s.Length && char.IsWhiteSpace(s[j])) j++;
                if (j < s.Length && s[j] == '=') { while (j < s.Length && s[j] != ';') { if (s[j] == '(' || s[j] == '[' || s[j] == '{') { int close = HookSourceScan.Matching(s, j); if (close < 0) break; j = close; } j++; } end = j; }
            }
            i = end; start = i + 1;   // a method, a property with code, an indexer: no field
        }
        return list;
    }

    /// <summary>"using Name = Some.Type;" lines of a file.</summary>
    static Dictionary<string, string> UsingAliases(WiringFile f)
    {
        var d = new Dictionary<string, string>();
        foreach (Match m in Regex.Matches(f.Clean, @"\busing\s+([A-Za-z_]\w*)\s*=\s*([\w\.]+)\s*;")) d[m.Groups[1].Value] = m.Groups[2].Value;
        return d;
    }

    /// <summary>The type names of the mod's own classes, structs, enums, interfaces and delegates in these files.</summary>
    public static HashSet<string> DeclaredTypes(IEnumerable<WiringFile> files)
    {
        var set = new HashSet<string>();
        foreach (WiringFile f in files)
        {
            foreach (Match m in TypeHead.Matches(f.Clean)) set.Add(m.Groups[2].Value);
            foreach (Match m in Regex.Matches(f.Clean, @"\bdelegate\s+[^;(]*?\b([A-Za-z_]\w*)\s*\(")) set.Add(m.Groups[1].Value);
        }
        return set;
    }

    /// <summary>The Core list of tools/coretypes/CoreTypes.cs (full names).</summary>
    public static HashSet<string> CoreList(string coreTypesSource)
    {
        var set = new HashSet<string>();
        Match m = Regex.Match(coreTypesSource ?? "", @"\bstring\[\]\s+Core\s*=\s*\{(.*?)\}\s*;", RegexOptions.Singleline);
        if (m.Success) foreach (Match q in Regex.Matches(HookSourceScan.Clean(m.Groups[1].Value), "\"([^\"]+)\"")) set.Add(q.Groups[1].Value);
        return set;
    }

    /// <summary>Check 6. <paramref name="count"/> is the number of root-class fields looked at.</summary>
    public static List<string> ClassFields(IEnumerable<WiringFile> game, HashSet<string> modTypes, HashSet<string> core, out int count)
    {
        var problems = new List<string>();
        var coreShort = new HashSet<string>(core.Select(c => c.Substring(c.LastIndexOf('.') + 1)));
        var structs = new HashSet<string>();
        var byOwner = new Dictionary<string, List<KeyValuePair<FieldDecl, Dictionary<string, string>>>>();
        foreach (WiringFile f in game)
        {
            var aliases = UsingAliases(f);
            foreach (FieldDecl d in Fields(f, structs))
            {
                List<KeyValuePair<FieldDecl, Dictionary<string, string>>> l;
                if (!byOwner.TryGetValue(d.Owner, out l)) byOwner[d.Owner] = l = new List<KeyValuePair<FieldDecl, Dictionary<string, string>>>();
                l.Add(new KeyValuePair<FieldDecl, Dictionary<string, string>>(d, aliases));
            }
        }
        count = 0;
        var todo = new Queue<string>(FieldRoots); var done = new HashSet<string>(FieldRoots);
        while (todo.Count > 0)
        {
            string owner = todo.Dequeue();
            List<KeyValuePair<FieldDecl, Dictionary<string, string>>> l;
            if (!byOwner.TryGetValue(owner, out l)) continue;
            foreach (var pair in l)
            {
                FieldDecl d = pair.Key; count++;
                foreach (Match m in Regex.Matches(d.Type, @"[A-Za-z_]\w*(\.[A-Za-z_]\w*)*"))
                {
                    string name = m.Value;
                    if (name.StartsWith("global::")) name = name.Substring(8);
                    string alias;
                    if (name.IndexOf('.') < 0 && pair.Value.TryGetValue(name, out alias)) name = alias;
                    string last = name.Substring(name.LastIndexOf('.') + 1);
                    bool ok;
                    if (name.IndexOf('.') >= 0) ok = core.Contains(name) || NotGamePrefixes.Any(p => name.StartsWith(p, StringComparison.Ordinal)) || modTypes.Contains(name.Substring(0, name.IndexOf('.'))) || NotGame.Contains(name.Substring(0, name.IndexOf('.')));
                    else ok = Keywords.Contains(name) || name == "global" || coreShort.Contains(name) || modTypes.Contains(name) || NotGame.Contains(name) || Bcl(name);
                    if (name.IndexOf('.') < 0 && structs.Contains(name) && done.Add(name)) todo.Enqueue(name);   // a struct field needs the struct's layout
                    if (!ok)
                        problems.Add(d.Where + ": " + owner + " field '" + d.Name + "' names " + m.Value + ", which is not a core game type: if that type is missing in a game build the whole class fails to load. "
                            + "Type the field object and read it through a private property of the real type (see _tbHostTurnBox in GameBridge.Turns.cs), then run tools/coretypes/run.sh. "
                            + "(If " + last + " is not a game type, add it to NotGame in tests/WiringTest.cs; if no part of the mod can run without it, to Core in tools/coretypes/CoreTypes.cs.)");
                }
            }
        }
        return problems;
    }
}

static class WiringTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[wiring] " + what); if (!ok) failed++; }
    static int Fields;   // check 6: the root-class fields the last RunAll looked at

    static string Repo()
    {
        string dir = Directory.GetCurrentDirectory();
        for (int i = 0; i < 4 && dir != null; i++) { if (File.Exists(Path.Combine(dir, "src/Main.cs")) && Directory.Exists(Path.Combine(dir, "src/Game"))) return dir; dir = Path.GetDirectoryName(dir); }
        return null;
    }

    sealed class Tree
    {
        public List<WiringFile> Game = new List<WiringFile>();   // Main.cs and src/Game/*.cs (the hook scan's set)
        public WiringFile TestBot, Soak, Session;
        public List<WiringFile> Scenarios = new List<WiringFile>();
        /// <summary>Check 4b: every other src/*.cs and src/Net/*.cs (the game-free rule files that declare topics).</summary>
        public List<WiringFile> Rules = new List<WiringFile>();
        public HookManifest Manifest;
        public HashSet<string> ModTypes = new HashSet<string>(), Core = new HashSet<string>();   // check 6
        public IEnumerable<WiringFile> ActionHandlers { get { return Game.Concat(new[] { TestBot, Soak }).Where(f => f != null); } }
        public IEnumerable<WiringFile> TopicHandlers { get { return Game.Concat(new[] { Session }).Where(f => f != null); } }
        public IEnumerable<WiringFile> All { get { return Game.Concat(new[] { TestBot, Soak, Session }).Where(f => f != null); } }

        public Tree Copy() { var t = (Tree)MemberwiseClone(); t.Game = new List<WiringFile>(Game); t.Scenarios = new List<WiringFile>(Scenarios); return t; }
        /// <summary>A copy with one replacement made in one file (exactly once; null if the text is not there once).</summary>
        public Tree With(string file, string from, string to)
        {
            Tree t = Copy();
            Func<WiringFile, WiringFile> swap = f =>
            {
                if (f == null || f.Name != file) return f;
                int i = f.Text.IndexOf(from, StringComparison.Ordinal);
                if (i < 0 || f.Text.IndexOf(from, i + 1, StringComparison.Ordinal) >= 0) return null;
                return new WiringFile(f.Name, f.Text.Substring(0, i) + to + f.Text.Substring(i + from.Length));
            };
            for (int i = 0; i < t.Game.Count; i++) { var n = swap(t.Game[i]); if (n == null) return null; t.Game[i] = n; }
            for (int i = 0; i < t.Scenarios.Count; i++) { var n = swap(t.Scenarios[i]); if (n == null) return null; t.Scenarios[i] = n; }
            return t;
        }
    }

    static Tree Load(string repo)
    {
        var t = new Tree();
        t.Game.Add(new WiringFile("Main.cs", File.ReadAllText(Path.Combine(repo, "src/Main.cs"))));
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "src/Game"), "*.cs").OrderBy(f => f, StringComparer.Ordinal)) t.Game.Add(new WiringFile(Path.GetFileName(f), File.ReadAllText(f)));
        t.TestBot = new WiringFile("TestBot.cs", File.ReadAllText(Path.Combine(repo, "src/TestBot.cs"))
            + (File.Exists(Path.Combine(repo, "src/Botsteam.cs")) ? "\n" + File.ReadAllText(Path.Combine(repo, "src/Botsteam.cs")) : ""));   // the bot's Steam-mode actions (partial TestBot)
        t.TestBot = new WiringFile("TestBot.cs", t.TestBot.Text + (File.Exists(Path.Combine(repo, "src/Botswitches.cs")) ? "\n" + File.ReadAllText(Path.Combine(repo, "src/Botswitches.cs")) : ""));   // the game-free actions of the run C gaps list
        t.Soak = new WiringFile("Soak.cs", File.ReadAllText(Path.Combine(repo, "src/Soak.cs")));
        t.Session = new WiringFile("Session.cs", File.ReadAllText(Path.Combine(repo, "src/Session.cs")));
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "tests/scenarios"), "*.txt").OrderBy(f => f, StringComparer.Ordinal)) t.Scenarios.Add(new WiringFile(Path.GetFileName(f), File.ReadAllText(f)));
        var loaded = new HashSet<string>(StringComparer.Ordinal) { "Main.cs", "TestBot.cs", "Botsteam.cs", "Botswitches.cs", "Soak.cs", "Session.cs" };
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "src"), "*.cs").Concat(Directory.GetFiles(Path.Combine(repo, "src/Net"), "*.cs")).OrderBy(f => f, StringComparer.Ordinal))
            if (!loaded.Contains(Path.GetFileName(f))) t.Rules.Add(new WiringFile(Path.GetFileName(f), File.ReadAllText(f)));
        string[] lists = Directory.GetFiles(Path.Combine(repo, "hooks"), "hooks-*.txt");
        t.Manifest = lists.Length == 1 ? HookManifest.Parse(File.ReadAllText(lists[0])) : null;
        t.ModTypes = WiringChecks.DeclaredTypes(Directory.GetFiles(Path.Combine(repo, "src"), "*.cs", SearchOption.AllDirectories).Select(f => new WiringFile(Path.GetFileName(f), File.ReadAllText(f))));
        string core = Path.Combine(repo, "tools/coretypes/CoreTypes.cs");
        t.Core = WiringChecks.CoreList(File.Exists(core) ? File.ReadAllText(core) : "");
        return t;
    }

    /// <summary>The checks' problems, by check name.</summary>
    static Dictionary<string, List<string>> RunAll(Tree t, out List<string> unused, out int actions, out int topics)
    {
        var r = new Dictionary<string, List<string>>();
        r["patches"] = WiringChecks.Patches(t.Game, t.Manifest, out unused);
        r["multi"] = WiringChecks.Multi(t.Manifest, HookOwners.MultiHooked);
        r["actions"] = WiringChecks.Actions(t.ActionHandlers, t.Scenarios, t.Soak, out actions);
        r["topics"] = WiringChecks.Topics(t.Game, t.TopicHandlers, t.All, out topics);
        r["duptopics"] = WiringChecks.DuplicateTopics(t.All.Concat(t.Rules));
        r["fields"] = WiringChecks.ClassFields(t.Game, t.ModTypes, t.Core, out Fields);
        return r;
    }

    public static int Run()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try { Units(); HeldNames(); Repo(Repo()); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine((failed == 0 ? "WIRING PASSED" : "WIRING: " + failed + " FAILED") + " (" + watch.ElapsedMilliseconds + " ms)");
        return failed;
    }

    /// <summary>
    /// #325: every request the host holds while saving (Session.HeldGameTopics) has its own name in its refusals
    /// (Session.HeldRequestName), not the fallback "request": a hand merge that drops one would leave the player
    /// with "request not done". Read by reflection; the two tables are private to Session.
    /// </summary>
    static void HeldNames()
    {
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
        var field = typeof(KingmakerCoop.Session).GetField("HeldGameTopics", flags);
        var topics = field == null ? null : field.GetValue(null) as IDictionary<string, bool>;
        Check(topics != null && topics.Count >= 10, "9. Session.HeldGameTopics is found (" + (topics == null ? "missing" : topics.Count + " topics") + ")");
        if (topics == null) return;
        Check(KingmakerCoop.Session.NotInGameAnswer("no.such.topic").StartsWith("request not done", StringComparison.Ordinal), "9. (an unknown topic gets the fallback name 'request')");
        var missing = new List<string>(); var seen = new Dictionary<string, string>(); var twice = new List<string>();
        foreach (string topic in topics.Keys)
        {
            string answer = KingmakerCoop.Session.NotInGameAnswer(topic);
            string name = answer.Substring(0, Math.Max(0, answer.IndexOf(" not done", StringComparison.Ordinal)));
            if (name == "" || name == "request") missing.Add(topic);
            else if (seen.ContainsKey(name)) twice.Add(topic + " and " + seen[name] + " both '" + name + "'");
            else seen[name] = topic;
        }
        Check(missing.Count == 0 && twice.Count == 0, "9. every held request topic has its own name in HeldRequestName (" + topics.Count + " topics): "
            + string.Join(" | ", missing.Select(m => m + " falls back to 'request'").Concat(twice).ToArray()));
    }

    static void Units()
    {
        Check(WiringChecks.ShortType("ref bool") == "Boolean" && WiringChecks.ShortType("System.Boolean") == "Boolean" && WiringChecks.ShortType("Kingmaker.Items.ItemEntity") == "ItemEntity"
            && WiringChecks.ShortType("System.Collections.Generic.List`1<Kingmaker.EntitySystem.Entities.UnitReference>") == WiringChecks.ShortType("List<UnitReference>")
            && WiringChecks.ShortType("System.Nullable`1<System.Int32>") == WiringChecks.ShortType("int?"),
            "type names compare the same written either way (ref bool / System.Boolean, List`1<...> / List<...>, Nullable`1<Int32> / int?)");
        var consts = new Dictionary<string, string> { { "Pre", "a." } };
        Check(WiringChecks.Eval("\"x\"", consts) == "x" && WiringChecks.Eval("Pre + \"b\"", consts) == "a.b" && WiringChecks.Eval("Foo.Pre", consts) == "a." && WiringChecks.Eval("m.Key", consts) == null && WiringChecks.Eval("\"a\" + x", consts) == null,
            "topic expressions: a literal, a const plus a literal, a qualified const; anything else is 'built at run time'");
        var f = new WiringFile("X.cs", "class A {\n  // static void Gone(int a) {}\n  static bool FooPrefix([HarmonyArgument(0)] ref int count, string name = \"(\", object __instance) { return true; }\n}\n");
        var ms = WiringChecks.Methods(f, 0, f.Clean.Length);
        Check(ms.Count == 1 && ms[0].Name == "FooPrefix" && ms[0].Where == "X.cs:3" && ms[0].Returns == "bool" && string.Join(",", ms[0].Params.Select(p => p.Key + " " + p.Value).ToArray()) == "ref int count,string name,object __instance",
            "a patch method's parameters are read past attributes, ref and defaults; commented-out methods are not read (" + string.Join("; ", ms.Select(m => m.Name + "@" + m.Where + " " + string.Join(",", m.Params.Select(p => p.Key + " " + p.Value).ToArray())).ToArray()) + ")");
    }

    static void Repo(string repo)
    {
        if (repo == null) { Check(false, "src/ not found from " + Directory.GetCurrentDirectory() + ": the wiring checks did not run"); return; }
        // #244: a test that builds its own path in the temp directory would be left behind; TestTemp hands out paths under the run's folder
        var strays = new List<string>();
        foreach (string tf in Directory.GetFiles(Path.Combine(repo, "tests"), "*.cs")) {
            string[] ls = File.ReadAllLines(tf);
            for (int i = 0; i < ls.Length; i++) if (ls[i].Contains("GetTemp" + "Path") && ls[i].Contains("Combine(") && !ls[i].Contains("Prefix")) strays.Add(Path.GetFileName(tf) + ":" + (i + 1));
            for (int i = 0; i < ls.Length; i++) if (ls[i].Contains("GetTemp" + "FileName")) strays.Add(Path.GetFileName(tf) + ":" + (i + 1));
        }
        Check(strays.Count == 0, "no test makes its own temp folder; all go through TestTemp (#244)" + (strays.Count == 0 ? "" : ": " + string.Join(", ", strays.ToArray())));
        Tree t = Load(repo);
        Check(t.Manifest != null && t.Manifest.Entries.Count > 100, "one hook list in hooks/ read");
        if (t.Manifest == null) return;

        List<string> unused; int actions, topics;
        var r = RunAll(t, out unused, out actions, out topics);
        int hooked = HookSourceScan.Scan(t.Game.Select(x => new KeyValuePair<string, string>(x.Name, x.Text)).ToList()).Count(s => s.Kind == HookSite.HookKind);
        Check(r["patches"].Count == 0 && hooked >= 80, "1. every patch method named in Hook() is in class Hooks, and its parameters match the original's real names, static-ness and return type (" + hooked + " hooks): " + string.Join(" | ", r["patches"].ToArray()));
        foreach (string u in unused) Console.WriteLine("warn [wiring] " + u);
        Check(r["multi"].Count == 0 && HookOwners.MultiHooked.Count >= 5, "2. each original hooked more than once is in HookOwners.MultiHooked with a reason (" + HookOwners.MultiHooked.Count + "): " + string.Join(" | ", r["multi"].ToArray()));
        Check(r["actions"].Count == 0 && actions >= 50, "3. every bot action in tests/scenarios and the soak generator is handled (" + actions + " actions): " + string.Join(" | ", r["actions"].ToArray()));
        Check(r["topics"].Count == 0 && topics >= 60, "4. every game-message topic sent has a handler (" + topics + " topics): " + string.Join(" | ", r["topics"].ToArray()));
        Check(r["duptopics"].Count == 0, "4b. no two topic consts share a message name (audit A3): " + string.Join(" | ", r["duptopics"].ToArray()));

        // #19/#33: Harmony 2 runs every prefix; the patches sharing an original with a blocking prefix must ask about the call.
        var asks = BlockedAsks(t);
        Check(asks.Count == 0, "5. the patches that share an original with a blocking prefix ask whether this call was blocked (#19, #33): " + string.Join(" | ", asks.ToArray()));

        // #93: the source-level stand-in for tools/coretypes/run.sh (which needs the game's assemblies).
        Check(r["fields"].Count == 0 && Fields >= 300 && t.Core.Count >= 10, "6. no field or auto-property of GameBridge, Main or Hooks names a feature-only game type (" + Fields + " fields, " + t.Core.Count
            + " core types; lambdas' delegate caches are only seen by tools/coretypes/run.sh): " + string.Join(" | ", r["fields"].ToArray()));

        // #79: names and the home folder out of the text logs.
        var scrub = ScrubbedWriters(t);
        Check(scrub.Count == 0, "7. every text log and report writer cleans player names and the home folder; Main logs through UmmLog (#79): " + string.Join(" | ", scrub.ToArray()));
        Tree noClean = t.With("GameBridge.cs", "text = LogScrub.Clean(text);", "");
        var s1 = noClean == null ? null : ScrubbedWriters(noClean);
        Check(s1 != null && s1.Count == 1 && s1[0].Contains("GameBridge.cs:") && s1[0].Contains("LogScrub.Clean(text)"), "mutation 'GameBridge.Log without the clean' fails check 7 once, naming the place (" + (s1 == null ? "text not found" : string.Join(" | ", s1.ToArray())) + ")");
        Tree direct = t.With("Main.cs", "UmmLog(modEntry, \"Hooks installed: \"", "modEntry.Logger.Log(\"Hooks installed: \"");
        var s2 = direct == null ? null : ScrubbedWriters(direct);
        Check(s2 != null && s2.Count == 1 && s2[0].Contains("Main.cs:") && s2[0].Contains("UmmLog"), "mutation 'a direct mod-manager log line in Main' fails check 7 once, naming the place (" + (s2 == null ? "text not found" : string.Join(" | ", s2.ToArray())) + ")");

        // #217 step 1: the auto-pause on damage is skipped exactly where the damage itself is.
        string mainText = t.Game.First(x => x.Name == "Main.cs").Text;
        string outcomeIf = FirstIf(MethodBody(mainText, "static bool OutcomePrefix()")), autoIf = FirstIf(MethodBody(mainText, "static bool AutopauseDamagePrefix()"));
        Check(outcomeIf != null && outcomeIf == autoIf && outcomeIf.Contains("HostDecidesOutcomes") && mainText.Contains("\"AutopauseDamagePrefix\")"),
            "8. AutopauseDamagePrefix skips the game's auto-pause on damage under the same condition as OutcomePrefix skips the damage (#217): '" + outcomeIf + "' / '" + autoIf + "'");
        Check(FirstIf("{ if (Main.HostDecidesOutcomes) return true; x++; }") != outcomeIf, "8. (the comparison sees a changed condition)");

        // The mutations of the issue: each must make exactly its own check fail, naming a file and line.
        Mutation(t, "a renamed patch parameter", "patches", s => s.Contains("'owner'") && s.Contains("Main.cs:"),
            tree => RenameParam(tree, "UseFromInventoryPrefix", "user", "owner"));
        Mutation(t, "a postfix moved out of class Hooks", "patches", s => s.Contains("CutsceneStopPostfix") && s.Contains("move it into class Hooks"),
            tree => MovePostfix(tree, "CutsceneStopPostfix"));
        Mutation(t, "a second hook on one original", "multi", s => s.Contains("RestController::Start"),
            tree => SecondHook(tree));
        Mutation(t, "a misspelt scenario action", "actions", s => s.Contains("loot-chst") && Regex.IsMatch(s, @"\.txt:\d+"),
            tree => FirstThatWorks(tree, "loot-chest.txt", new[] { "C loot-chest 0", "C loot-chest" }, "C loot-chst"));
        Mutation(t, "a renamed topic", "topics", s => s.Contains("traps.fird") && s.Contains("GameBridge.Traps.cs:"),
            tree => tree.With("GameBridge.Traps.cs", "SendGame(\"traps.fired\"", "SendGame(\"traps.fird\""));
        // #93: the three fields that got past the merges, written back as they were, and an auto-property.
        Mutation(t, "a feature-only game type in an instance field", "fields", x => x.Contains("BlueprintUnlockableFlag") && x.Contains("_flagsSeenOld") && x.Contains("GameBridge.Flagsig.cs:"),
            tree => tree.With("GameBridge.Flagsig.cs", "object _flagsSeenBox;", "readonly Dictionary<BlueprintUnlockableFlag, int> _flagsSeenOld = new Dictionary<BlueprintUnlockableFlag, int>(); object _flagsSeenBox;"));
        Mutation(t, "a feature-only game type in a static field inside #if !COOP_STUBS", "fields", x => x.Contains("ActivatableAbility") && x.Contains("GameBridge.Toggles.cs:"),
            tree => tree.With("GameBridge.Toggles.cs", "static object _togglesClickedBox;", "static Kingmaker.UnitLogic.ActivatableAbilities.ActivatableAbility _togglesClickedBox;"));
        Mutation(t, "a nullable feature-only game enum in a field", "fields", x => x.Contains("FullScreenUIType") && x.Contains("GameBridge.Activity.cs:"),
            tree => tree.With("GameBridge.Activity.cs", "object _botFullScreenBox;", "Kingmaker.UI.FullScreenUITypes.FullScreenUIType? _botFullScreenBox;"));
        Mutation(t, "a feature-only game type in an auto-property", "fields", x => x.Contains("TurnController") && x.Contains("LastTurn") && x.Contains("GameBridge.Turns.cs:"),
            tree => tree.With("GameBridge.Turns.cs", "object _tbHostTurnBox;", "public TurnBased.Controllers.TurnController LastTurn { get; private set; } object _tbHostTurnBox;"));
    }

    /// <summary>The text between the braces of the first method whose declaration contains <paramref name="sig"/>; null when absent.</summary>
    static string MethodBody(string text, string sig)
    {
        int i = text.IndexOf(sig, StringComparison.Ordinal);
        if (i < 0) return null;
        int open = text.IndexOf('{', i), depth = 0;
        for (int j = open; j >= 0 && j < text.Length; j++)
        {
            if (text[j] == '{') depth++;
            else if (text[j] == '}' && --depth == 0) return text.Substring(open, j - open + 1);
        }
        return null;
    }

    /// <summary>The first "if (...) return true;" statement of a body, spaces squeezed; null when none.</summary>
    static string FirstIf(string body)
    {
        if (body == null) return null;
        Match m = Regex.Match(body, @"if\s*\((.*?)\)\s*return\s+true\s*;");
        return m.Success ? Regex.Replace(m.Value, @"\s+", " ") : null;
    }

    /// <summary>#79: each (file, method, text it must contain): every writer of a text log or report cleans names, the home folder and Steam IDs.</summary>
    static readonly string[][] ScrubPairs =
    {
        new[] { "GameBridge.cs", "public void Log(string text)", "LogScrub.Clean(text)" },
        new[] { "GameBridge.Recover.cs", "public string WriteDiffReport(", "LogScrub.Clean(" },
        new[] { "GameBridge.Autonomy.cs", "void AutonomyWrite(", "LogScrub.Clean(" },
        new[] { "GameBridge.StateHash.cs", "void ShWriteFile(", "LogScrub.Clean(" },
        new[] { "GameBridge.Precheck.cs", "void PrecheckFinished(", "LogScrub.Clean(" },
        new[] { "GameBridge.Leave.cs", "static string WriteLogBundle(", "LogBundle.Write(" },
        new[] { "GameBridge.Leave.cs", "static string WriteLogBundle(", "LogScrub.Clean)" },   // #393: LogBundle cleans every text copy and about.txt with it (LogBundleTest)
        new[] { "GameBridge.Leave.cs", "void SaveLogsStart(", "LogScrub.AboutNote()" },
        new[] { "Main.cs", "static bool Load(", "LogScrub.SetHome(" },
        new[] { "Main.cs", "static bool Load(", "LogScrub.SetMachine(" },   // weak-spot sweep item 11
        new[] { "Main.cs", "static void TrySteam(", "LogScrub.Learn(_name" },
    };

    /// <summary>#79: the writers above clean their text, and Main writes to the mod manager's log only through UmmLog (or the bridge's own, already cleaned, sink).</summary>
    static List<string> ScrubbedWriters(Tree t)
    {
        var problems = new List<string>();
        foreach (string[] p in ScrubPairs)
        {
            WiringFile f = t.Game.FirstOrDefault(x => x.Name == p[0]);
            int at = f == null ? -1 : f.Text.IndexOf(p[1], StringComparison.Ordinal);
            if (at < 0) { problems.Add(p[0] + ": " + p[1] + " not found (update ScrubPairs in tests/WiringTest.cs)"); continue; }
            int end = f.Text.IndexOf("\n        }\n", at, StringComparison.Ordinal);
            string body = end < 0 ? f.Text.Substring(at) : f.Text.Substring(at, end - at);
            if (body.IndexOf(p[2], StringComparison.Ordinal) < 0) problems.Add(f.At(at) + ": " + p[1] + "...) no longer calls " + p[2] + ": its text would keep player names and the home folder (#79)");
        }
        WiringFile main = t.Game.FirstOrDefault(x => x.Name == "Main.cs");
        if (main != null)
            foreach (Match m in Regex.Matches(main.Clean, @"\.Logger\.Log\("))
            {
                int ls = main.Clean.LastIndexOf('\n', m.Index) + 1, le = main.Clean.IndexOf('\n', m.Index);
                string line = main.Clean.Substring(ls, (le < 0 ? main.Clean.Length : le) - ls);
                if (!line.Contains("static void UmmLog(") && !line.Contains("new GameBridge(")) problems.Add(main.At(m.Index) + ": writes to the mod manager's log directly; use UmmLog so names and the home folder are cleaned (#79)");
            }
        return problems;
    }

    /// <summary>Each (file, method, text it must contain): the blocking prefix notes or tests, the others ask (#19, #33).</summary>
    static readonly string[][] BlockedPairs =
    {
        new[] { "GameBridge.Players.cs", "public bool OnGameLoad(", "NoteBlocked(saveInfo)" },
        new[] { "GameBridge.Soak.cs", "public static void SoakSawLoad(", "LoadBlockedHere(saveInfo)" },
        new[] { "GameBridge.Leave.cs", "public static void OnLoadGame(", "LoadBlockedHere(saveInfo)" },
        new[] { "GameBridge.Autonomy.cs", "public void AutonomyRule(", "OutcomeLeftToHost(rule)" },
        new[] { "GameBridge.Autonomy.cs", "public void AutonomyActions(", "ActionLeftToHost(act)" },
        // #266: the prone prefixes and what the autonomy prefixes ask read one rule
        new[] { "Main.cs", "static bool ProneManeuverPrefix(", "GameBridge.ProneLeftToHost()" },
        new[] { "Main.cs", "static bool ProneKnockdownPrefix(", "GameBridge.ProneLeftToHost()" },
        new[] { "GameBridge.Blocked.cs", "public static bool OutcomeLeftToHost(", "ProneManeuverHooked && ProneLeftToHost()" },
        new[] { "GameBridge.Blocked.cs", "bool ActionLeftToHost(", "ProneKnockdownHooked && ProneLeftToHost()" },
        // #367: the kill prefix and what the autonomy prefix asks read one rule
        new[] { "Main.cs", "static bool KillhostPrefix(", "GameBridge.KillhostLeftToHost(__instance, true)" },
        new[] { "GameBridge.Blocked.cs", "bool ActionLeftToHost(", "KillhostHooked && KillhostLeftToHost(act, false)" },
        // #366: the buff prefixes and what the autonomy prefix asks read one rule
        new[] { "Main.cs", "static bool SavebuffApplyPrefix(", "GameBridge.SavebuffLeftToHost(__instance, __instance.ToCaster, false, true)" },
        new[] { "Main.cs", "static bool SavebuffRemovePrefix(", "GameBridge.SavebuffLeftToHost(__instance, __instance.ToCaster, true, true)" },
        new[] { "GameBridge.Blocked.cs", "bool ActionLeftToHost(", "SavebuffApplyHooked && SavebuffLeftToHost(apply, apply.ToCaster, false, false)" },
        new[] { "GameBridge.Blocked.cs", "bool ActionLeftToHost(", "SavebuffRemoveHooked && SavebuffLeftToHost(remove, remove.ToCaster, true, false)" },
    };

    static List<string> BlockedAsks(Tree t)
    {
        var problems = new List<string>();
        foreach (string[] p in BlockedPairs)
        {
            WiringFile f = t.Game.FirstOrDefault(x => x.Name == p[0]);
            int at = f == null ? -1 : f.Text.IndexOf(p[1], StringComparison.Ordinal);
            if (at < 0) { problems.Add(p[0] + ": " + p[1] + " not found (update BlockedPairs in tests/WiringTest.cs)"); continue; }
            int end = f.Text.IndexOf("\n        }\n", at, StringComparison.Ordinal);
            string body = end < 0 ? f.Text.Substring(at) : f.Text.Substring(at, end - at);
            if (body.IndexOf(p[2], StringComparison.Ordinal) < 0) problems.Add(p[0] + ": " + p[1] + "...) no longer calls " + p[2] + ": Harmony 2 runs it even when another prefix blocked the call");
        }
        return problems;
    }

    static Tree FirstThatWorks(Tree t, string file, string[] froms, string to)
    {
        foreach (string from in froms) { Tree m = t.With(file, from, to); if (m != null) return m; }
        // fall back to any line of that file starting with the first form
        WiringFile f = t.Scenarios.FirstOrDefault(x => x.Name == file);
        if (f == null) return null;
        string line = f.Text.Split('\n').FirstOrDefault(l => l.StartsWith(froms[froms.Length - 1]));
        return line == null ? null : t.With(file, line, line.Replace(froms[froms.Length - 1], to));
    }

    static Tree RenameParam(Tree t, string method, string from, string to)
    {
        WiringFile main = t.Game.First(f => f.Name == "Main.cs");
        Match m = Regex.Match(main.Text, @"static\s+bool\s+" + method + @"\s*\(([^)]*)\)");
        if (!m.Success) return null;
        string head = m.Value, renamed = Regex.Replace(head, @"\b" + from + @"\b(?=\s*[,)])", to);
        return renamed == head ? null : t.With("Main.cs", head, renamed);
    }

    static Tree MovePostfix(Tree t, string method)
    {
        WiringFile main = t.Game.First(f => f.Name == "Main.cs");
        int from, to;
        if (!WiringChecks.HooksClass(main, out from, out to)) return null;
        Match m = new Regex(@"static\s+void\s+" + method + @"\s*\(").Match(main.Clean, from);
        if (!m.Success || m.Index > to) return null;
        int body = main.Clean.IndexOf('{', m.Index), end = HookSourceScan.Matching(main.Clean, body);
        if (body < 0 || end < 0) return null;
        string text = main.Text.Substring(m.Index, end + 1 - m.Index);
        // Out of Hooks and into Main: removed here, added after "public static class Main {".
        Match cls = Regex.Match(main.Text, @"public\s+static\s+class\s+Main\s*\{");
        if (!cls.Success) return null;
        string moved = main.Text.Remove(m.Index, text.Length);
        moved = moved.Insert(cls.Index + cls.Length, "\n        " + text + "\n");
        Tree c = t.Copy();
        c.Game[c.Game.IndexOf(main)] = new WiringFile("Main.cs", moved);
        return c;
    }

    static Tree SecondHook(Tree t)
    {
        // What tools/hook-inventory would write for a second Hook() on RestController.Start: a copy of its line with another patch.
        HookEntry e = t.Manifest.Entries.FirstOrDefault(x => x.Kind == "H" && x.Key.Contains("RestController::Start"));
        if (e == null) return null;
        Tree c = t.Copy();
        c.Manifest = HookManifest.Parse(t.Manifest.ToText());
        c.Manifest.Entries.Add(new HookEntry { Kind = "H", Owner = e.Owner, Key = e.Key, Type = e.Type, Member = e.Member, Sig = e.Sig, Src = e.Src + "-copy", Label = "a second hook" });
        return c;
    }

    static void Mutation(Tree t, string what, string expect, Func<string, bool> names, Func<Tree, Tree> make)
    {
        Tree m = make(t);
        if (m == null) { Check(false, "mutation '" + what + "': the text to change was not found (update the mutation in tests/WiringTest.cs)"); return; }
        List<string> unused; int a, b;
        var r = RunAll(m, out unused, out a, out b);
        var failing = r.Where(kv => kv.Value.Count > 0).Select(kv => kv.Key).ToList();
        bool ok = failing.Count == 1 && failing[0] == expect && r[expect].Count == 1 && names(r[expect][0]);
        Check(ok, "mutation '" + what + "' fails check '" + expect + "' alone, once, naming the place (" + string.Join(" | ", r.Where(kv => kv.Value.Count > 0).Select(kv => kv.Key + ": " + string.Join("; ", kv.Value.ToArray())).ToArray()) + ")");
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Text.RegularExpressions;

// Thread "hookcheck": surviving a game update. Game-free (System.Reflection only, no game or Steam types), so the
// tests and tools/hook-inventory use exactly the code the mod runs.
//
// - HookSourceScan reads the mod's own source (src/Main.cs, src/Game/*.cs) and lists every Hook(...) call, every
//   manual harmony.Patch call and every reflection lookup by name (GetField/GetProperty/GetMethod/GetNestedType,
//   Assembly.GetType), with the feature switch that owns it (HookOwners).
// - HookFingerprint describes a game member: declaring type, name, parameter types and names, return type, static
//   or not, visibility, and a hash of the method's IL. The IL is hashed as a normalized opcode stream: each operand
//   that is a metadata token (a member, a type, a string) is written as the name it stands for. Raw bytes were not
//   used because tokens are module-relative: any patch that adds a member anywhere in Assembly-CSharp renumbers them,
//   and every hooked method would look changed.
// - HookManifest is the list made from the game the mod was built against (hooks/hooks-<version>.txt, embedded in
//   the dll; made by tools/hook-inventory). HookcheckRules.Run compares each entry with the live game and decides:
//   same / IL changed (kept on, warned) / signature changed or missing (the owning feature switch is turned off for
//   this run; a core hook cannot be switched off and is warned about loudly).
namespace KingmakerCoop
{
    /// <summary>One place in the mod's source that names a game member: a hook, a reflection lookup or a manual patch.</summary>
    public sealed class HookSite
    {
        public const string HookKind = "hook", LookupKind = "lookup", PatchKind = "patch";
        public string Kind = "";
        public string File = "";
        public int Line;
        /// <summary>Hooks: the label shown when it fails. Lookups: the field the result is kept in ("" if none).</summary>
        public string Label = "";
        /// <summary>The C# type as written (variables already replaced). "=Full.Name" for Assembly.GetType("Full.Name"); "" when the receiver is not known (dynamic).</summary>
        public string TypeExpr = "";
        public string Member = "";
        /// <summary>method, field, property, type (a nested type or Assembly.GetType).</summary>
        public string MemberKind = "";
        /// <summary>Parameter types as written; null: looked up by name only.</summary>
        public List<string> Args;
        public string Prefix = "", Postfix = "";
        public bool Quiet;
        public string Owner = "";
        /// <summary>The source file's using directives (namespaces) and aliases, for resolving TypeExpr.</summary>
        public List<string> Usings = new List<string>();
        public Dictionary<string, string> Aliases = new Dictionary<string, string>();

        /// <summary>Identity without line numbers (what the manifest's src= holds).</summary>
        public string SourceKey
        {
            get
            {
                string args = Args == null ? "" : "(" + string.Join(",", Args.ToArray()) + ")";
                if (Kind == HookKind) return "hook " + TypeExpr + "::" + Member + args + " " + Prefix + "/" + (Postfix ?? "");
                if (Kind == LookupKind) return "lookup " + MemberKind + " " + TypeExpr + "::" + Member + args;
                return "patch " + File + " " + Member;
            }
        }
        public string Where { get { return File + ":" + Line; } }
    }

    /// <summary>Reads the mod's source text. Comments are ignored; string literals are read properly (labels hold commas and brackets).</summary>
    public static class HookSourceScan
    {
        /// <summary>Every site in the given files (name, text). Files are scanned in the order given.</summary>
        public static List<HookSite> Scan(IList<KeyValuePair<string, string>> files)
        {
            var sites = new List<HookSite>();
            var cleaned = files.Select(f => new KeyValuePair<string, string>(f.Key, Clean(f.Value))).ToList();
            // Static Type fields can be used in another file (TbInfoType is made in Turns, used in Tbmore).
            var globals = new Dictionary<string, string>();
            foreach (var f in cleaned) foreach (var kv in TypeVariables(f.Value, int.MaxValue)) if (!globals.ContainsKey(kv.Key)) globals[kv.Key] = kv.Value;
            foreach (var f in cleaned)
            {
                List<string> usings; Dictionary<string, string> aliases;
                Usings(f.Value, out usings, out aliases);
                foreach (HookSite s in Hooks(f.Key, f.Value, globals).Concat(Lookups(f.Key, f.Value, globals)).Concat(Patches(f.Key, f.Value)))
                {
                    s.Usings = usings; s.Aliases = aliases;
                    s.Owner = HookOwners.OwnerOf(s) ?? "";
                    sites.Add(s);
                }
            }
            return sites;
        }

        /// <summary>The text with comments and preprocessor lines blanked (same length, same line breaks).</summary>
        public static string Clean(string text)
        {
            var b = new StringBuilder(text ?? "");
            string s = text ?? "";
            int i = 0;
            bool lineStart = true;
            while (i < s.Length)
            {
                char c = s[i];
                if (lineStart && c == '#') { while (i < s.Length && s[i] != '\n') b[i++] = ' '; continue; }
                if (c == '\n') { lineStart = true; i++; continue; }
                if (!char.IsWhiteSpace(c)) lineStart = false;
                int lit = SkipLiteral(s, i);
                if (lit > i) { i = lit; continue; }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != '\n') b[i++] = ' '; continue; }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '*')
                {
                    while (i < s.Length && !(s[i] == '*' && i + 1 < s.Length && s[i + 1] == '/')) { if (s[i] != '\n') b[i] = ' '; i++; }
                    if (i < s.Length) { b[i] = ' '; if (i + 1 < s.Length) b[i + 1] = ' '; i += 2; }
                    continue;
                }
                i++;
            }
            return b.ToString();
        }

        /// <summary>If a string or char literal starts at i, the index just after it; otherwise i.</summary>
        public static int SkipLiteral(string s, int i)
        {
            if (i >= s.Length) return i;
            char c = s[i];
            if (c == '@' && i + 1 < s.Length && s[i + 1] == '"')
            {
                int j = i + 2;
                while (j < s.Length) { if (s[j] == '"') { if (j + 1 < s.Length && s[j + 1] == '"') { j += 2; continue; } return j + 1; } j++; }
                return j;
            }
            if (c == '$' && i + 1 < s.Length && s[i + 1] == '"') return SkipLiteral(s, i + 1);
            if (c == '"' || c == '\'')
            {
                int j = i + 1;
                while (j < s.Length && s[j] != c && s[j] != '\n') { if (s[j] == '\\') j++; j++; }
                return Math.Min(s.Length, j + 1);
            }
            return i;
        }

        /// <summary>The index of the bracket that closes the one at open ('(', '[' or '{'), skipping literals; -1 if none.</summary>
        public static int Matching(string s, int open)
        {
            int depth = 0;
            for (int i = open; i < s.Length; i++)
            {
                int lit = SkipLiteral(s, i);
                if (lit > i) { i = lit - 1; continue; }
                char c = s[i];
                if (c == '(' || c == '[' || c == '{') depth++;
                else if (c == ')' || c == ']' || c == '}') { depth--; if (depth == 0) return i; }
            }
            return -1;
        }

        /// <summary>The arguments between open and close, split at top-level commas, trimmed.</summary>
        public static List<string> SplitArgs(string s, int open, int close)
        {
            var args = new List<string>();
            int depth = 0, start = open + 1;
            for (int i = open + 1; i < close; i++)
            {
                int lit = SkipLiteral(s, i);
                if (lit > i) { i = lit - 1; continue; }
                char c = s[i];
                if (c == '(' || c == '[' || c == '{') depth++;
                else if (c == ')' || c == ']' || c == '}') depth--;
                else if (c == ',' && depth == 0) { args.Add(s.Substring(start, i - start).Trim()); start = i + 1; }
            }
            string last = s.Substring(start, close - start).Trim();
            if (last != "" || args.Count > 0) args.Add(last);
            return args;
        }

        /// <summary>A plain "..." literal's text (escapes undone); null when the argument is not one literal.</summary>
        public static string Unquote(string arg)
        {
            arg = (arg ?? "").Trim();
            if (arg.Length < 2 || arg[0] != '"' || SkipLiteral(arg, 0) != arg.Length) return null;
            var b = new StringBuilder();
            for (int i = 1; i < arg.Length - 1; i++)
            {
                if (arg[i] == '\\' && i + 1 < arg.Length - 1)
                {
                    i++;
                    char e = arg[i];
                    b.Append(e == 'n' ? '\n' : e == 't' ? '\t' : e == 'r' ? '\r' : e == '0' ? '\0' : e);
                }
                else b.Append(arg[i]);
            }
            return b.ToString();
        }

        static int LineOf(string s, int index) { int n = 1; for (int i = 0; i < index && i < s.Length; i++) if (s[i] == '\n') n++; return n; }

        static void Usings(string s, out List<string> usings, out Dictionary<string, string> aliases)
        {
            usings = new List<string> { "KingmakerCoop" };
            aliases = new Dictionary<string, string>();
            foreach (Match m in Regex.Matches(s, @"(?m)^\s*using\s+(\w+)\s*=\s*([\w.]+(?:<[^;]*>)?)\s*;")) aliases[m.Groups[1].Value] = m.Groups[2].Value;
            foreach (Match m in Regex.Matches(s, @"(?m)^\s*using\s+([\w.]+)\s*;")) if (!usings.Contains(m.Groups[1].Value)) usings.Add(m.Groups[1].Value);
        }

        /// <summary>`var x = typeof(T);`, `Type x = typeof(T).GetNestedType("N", ...)`, `Type x = typeof(T).Assembly.GetType("Full")` before position.</summary>
        static Dictionary<string, string> TypeVariables(string s, int before)
        {
            var map = new Dictionary<string, string>();
            foreach (Match m in Regex.Matches(s, @"\b(?:var|Type)\s+(\w+)\s*=\s*typeof\s*\("))
            {
                if (m.Index >= before) break;
                int open = m.Index + m.Length - 1, close = Matching(s, open);
                if (close < 0) continue;
                string t = s.Substring(open + 1, close - open - 1).Trim();
                string rest = s.Substring(close + 1, Math.Min(400, s.Length - close - 1));
                Match nested = Regex.Match(rest, @"^\s*\.\s*GetNestedType\s*\(\s*""([^""]+)""");
                Match asm = Regex.Match(rest, @"^\s*\.\s*Assembly\s*\.\s*GetType\s*\(\s*""([^""]+)""");
                if (nested.Success) map[m.Groups[1].Value] = t + "+" + nested.Groups[1].Value;
                else if (asm.Success) map[m.Groups[1].Value] = "=" + asm.Groups[1].Value;
                else if (Regex.IsMatch(rest, @"^\s*;")) map[m.Groups[1].Value] = t;
            }
            // #430 step 3: `Type x = Type.GetType("Full.Name, Assembly");` (a type from an assembly the build does not reference)
            foreach (Match m in Regex.Matches(s, @"\bType\s+(\w+)\s*=\s*Type\s*\.\s*GetType\s*\(\s*""([^"",]+)(?:,[^""]*)?""\s*\)\s*;"))
            {
                if (m.Index >= before) break;
                map[m.Groups[1].Value] = "=" + m.Groups[2].Value.Trim();
            }
            return map;
        }

        static string Resolve(string expr, string s, int at, Dictionary<string, string> globals)
        {
            expr = (expr ?? "").Trim();
            Match t = Regex.Match(expr, @"^typeof\s*\((.*)\)$", RegexOptions.Singleline);
            if (t.Success) return Regex.Replace(t.Groups[1].Value.Trim(), @"\s+", "");
            if (Regex.IsMatch(expr, @"^\w+$"))
            {
                string v;
                if (TypeVariables(s, at).TryGetValue(expr, out v)) return v;
                if (globals.TryGetValue(expr, out v)) return v;
            }
            return "";
        }

        /// <summary>Parameter types from `new[] { typeof(A), typeof(B) }`, `new Type[0]`, `Type.EmptyTypes`; null when not given.</summary>
        static List<string> TypeList(string args)
        {
            if (args == null) return null;
            if (Regex.IsMatch(args, @"\bType\.EmptyTypes\b|new\s+Type\s*\[\s*0\s*\]")) return new List<string>();
            Match m = Regex.Match(args, @"new\s*(?:Type\s*)?\[\s*\]\s*\{");
            if (!m.Success) return null;
            int open = m.Index + m.Length - 1, close = Matching(args, open);
            if (close < 0) return null;
            var list = new List<string>();
            foreach (string a in SplitArgs(args, open, close))
            {
                Match t = Regex.Match(a, @"^typeof\s*\((.*)\)$", RegexOptions.Singleline);
                list.Add(t.Success ? Regex.Replace(t.Groups[1].Value.Trim(), @"\s+", "") : "?" + a.Trim());
            }
            return list;
        }

        static IEnumerable<HookSite> Hooks(string file, string s, Dictionary<string, string> globals)
        {
            foreach (Match m in Regex.Matches(s, @"\bHook\s*\(\s*harmony\s*,"))
            {
                int open = s.IndexOf('(', m.Index), close = Matching(s, open);
                if (close < 0) continue;
                List<string> a = SplitArgs(s, open, close);
                if (a.Count < 6) continue;
                var site = new HookSite { Kind = HookSite.HookKind, File = file, Line = LineOf(s, m.Index) };
                site.Label = Unquote(a[1]) ?? a[1];
                site.TypeExpr = Resolve(a[2], s, m.Index, globals);
                site.Member = Unquote(a[3]) ?? a[3];
                site.Args = TypeList(a[4]) ?? new List<string> { "?" + a[4] };
                if (site.Args.Any(x => x.StartsWith("?")))   // #430 step 3: a Type variable in the list (Type.GetType("..."))
                {
                    var vars = TypeVariables(s, m.Index);
                    site.Args = site.Args.Select(x => { string v; return x.StartsWith("?") && vars.TryGetValue(x.Substring(1), out v) ? v : x; }).ToList();
                }
                site.Prefix = Unquote(a[5]) ?? a[5];
                site.Quiet = a.Count > 6 && a[6].Trim() == "true";
                site.Postfix = a.Count > 7 ? (Unquote(a[7]) ?? "") : "";
                yield return site;
            }
        }

        static IEnumerable<HookSite> Lookups(string file, string s, Dictionary<string, string> globals)
        {
            foreach (Match m in Regex.Matches(s, @"\.\s*(GetField|GetProperty|GetMethod|GetNestedType)\s*\(\s*""([^""]+)"""))
            {
                // A nested type kept in a Type variable is listed as the variable's type (see TypeVariables) and its uses.
                string kind = m.Groups[1].Value == "GetField" ? "field" : m.Groups[1].Value == "GetProperty" ? "property" : m.Groups[1].Value == "GetMethod" ? "method" : "type";
                var site = new HookSite { Kind = HookSite.LookupKind, File = file, Line = LineOf(s, m.Index), Member = m.Groups[2].Value, MemberKind = kind };
                site.TypeExpr = Receiver(s, m.Index, globals);
                if (kind == "type" && site.TypeExpr != "") { site.TypeExpr = site.TypeExpr + "+" + site.Member; }
                int open = s.IndexOf('(', m.Index), close = Matching(s, open);
                if (kind == "method" && close > 0) site.Args = TypeList(s.Substring(open, close - open + 1));
                site.Label = Holder(s, m.Index);
                yield return site;
            }
            foreach (Match m in Regex.Matches(s, @"\.\s*Assembly\s*\.\s*GetType\s*\(\s*""([^""]+)"""))
                yield return new HookSite { Kind = HookSite.LookupKind, File = file, Line = LineOf(s, m.Index), Member = m.Groups[1].Value, MemberKind = "type", TypeExpr = "=" + m.Groups[1].Value, Label = Holder(s, m.Index) };
        }

        /// <summary>The receiver of a lookup at dot: typeof(T) or a Type variable; "" when it is something else.</summary>
        static string Receiver(string s, int dot, Dictionary<string, string> globals)
        {
            int i = dot - 1;
            while (i >= 0 && char.IsWhiteSpace(s[i])) i--;
            if (i < 0) return "";
            if (s[i] == ')')
            {
                int depth = 0, j = i;
                for (; j >= 0; j--) { if (s[j] == ')') depth++; else if (s[j] == '(') { depth--; if (depth == 0) break; } }
                if (j < 0) return "";
                int k = j - 1;
                while (k >= 0 && char.IsWhiteSpace(s[k])) k--;
                if (k >= 5 && s.Substring(k - 5, 6) == "typeof" && (k - 6 < 0 || !(char.IsLetterOrDigit(s[k - 6]) || s[k - 6] == '_')))
                    return Regex.Replace(s.Substring(j + 1, i - j - 1).Trim(), @"\s+", "");
                return "";
            }
            int end = i;
            while (i >= 0 && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i--;
            if (end == i || (i >= 0 && s[i] == '.')) return "";
            string name = s.Substring(i + 1, end - i);
            return Resolve(name, s, dot, globals);
        }

        /// <summary>The field or variable the lookup's result is kept in (`Name = typeof(...)...`), "" if none.</summary>
        static string Holder(string s, int at)
        {
            int start = Math.Max(s.LastIndexOf(';', Math.Max(0, at - 1)), Math.Max(s.LastIndexOf('{', Math.Max(0, at - 1)), s.LastIndexOf('}', Math.Max(0, at - 1)))) + 1;
            string before = s.Substring(start, at - start);
            Match m = Regex.Match(before, @"(\w+)\s*=(?!=)(?!.*\b\w+\s*=(?!=))", RegexOptions.Singleline);
            return m.Success ? m.Groups[1].Value : "";
        }

        static IEnumerable<HookSite> Patches(string file, string s)
        {
            foreach (Match m in Regex.Matches(s, @"\.\s*Patch\s*\("))
            {
                int open = s.IndexOf('(', m.Index), close = Matching(s, open);
                if (close < 0) continue;
                List<string> a = SplitArgs(s, open, close);
                yield return new HookSite { Kind = HookSite.PatchKind, File = file, Line = LineOf(s, m.Index), Member = a.Count > 0 ? a[0] : "" };
            }
        }

        static readonly Dictionary<string, string> Keywords = new Dictionary<string, string>
        {
            { "bool", "System.Boolean" }, { "int", "System.Int32" }, { "uint", "System.UInt32" }, { "long", "System.Int64" }, { "ulong", "System.UInt64" },
            { "short", "System.Int16" }, { "ushort", "System.UInt16" }, { "byte", "System.Byte" }, { "sbyte", "System.SByte" }, { "float", "System.Single" },
            { "double", "System.Double" }, { "decimal", "System.Decimal" }, { "string", "System.String" }, { "object", "System.Object" }, { "char", "System.Char" }, { "void", "System.Void" },
        };

        /// <summary>
        /// The Type a C# type expression names, as the compiler would find it from the file's usings: keywords, T?, T[],
        /// Generic&lt;A,B&gt;, aliases, a.b.Outer.Inner (nested), "=Full.Name" (runtime name), "Outer+Inner". byName looks up a
        /// runtime full name in the assemblies at hand (null if none).
        /// </summary>
        public static Type ResolveType(string expr, HookSite site, Func<string, Type> byName)
        {
            expr = (expr ?? "").Trim();
            if (expr == "" || expr.StartsWith("?")) return null;
            if (expr.StartsWith("=")) return byName(expr.Substring(1));
            string v;
            if (Keywords.TryGetValue(expr, out v)) return byName(v);
            if (expr.EndsWith("?")) { Type inner = ResolveType(expr.Substring(0, expr.Length - 1), site, byName); Type n = byName("System.Nullable`1"); return inner == null || n == null ? null : n.MakeGenericType(inner); }
            if (expr.EndsWith("[]")) { Type inner = ResolveType(expr.Substring(0, expr.Length - 2), site, byName); return inner == null ? null : inner.MakeArrayType(); }
            int plus = expr.IndexOf('+');
            if (plus > 0 && expr.IndexOf('<') < 0)
            {
                Type outer = ResolveType(expr.Substring(0, plus), site, byName);
                if (outer == null) return null;
                foreach (string part in expr.Substring(plus + 1).Split('+')) { outer = outer.GetNestedType(part, BindingFlags.Public | BindingFlags.NonPublic); if (outer == null) return null; }
                return outer;
            }
            int lt = expr.IndexOf('<');
            if (lt > 0 && expr.EndsWith(">"))
            {
                string head = expr.Substring(0, lt), inside = expr.Substring(lt, expr.Length - lt);
                List<string> parts = SplitArgs(inside.Replace('<', '(').Replace('>', ')'), 0, inside.Length - 1);
                var args = new List<Type>();
                foreach (string p in parts) { Type a = ResolveType(p.Replace('(', '<').Replace(')', '>'), site, byName); if (a == null) return null; args.Add(a); }
                Type def = Named(head + "`" + parts.Count, site, byName);
                return def == null ? null : def.MakeGenericType(args.ToArray());
            }
            return Named(expr, site, byName);
        }

        static Type Named(string name, HookSite site, Func<string, Type> byName)
        {
            string first = name.Split('.')[0], alias;
            if (site != null && site.Aliases.TryGetValue(first, out alias)) name = alias + name.Substring(first.Length);
            var candidates = new List<string> { name };
            if (site != null) foreach (string u in site.Usings) candidates.Add(u + "." + name);
            foreach (string c in candidates)
            {
                // a.b.Outer.Inner: try the dots from the right as nested-type separators
                string[] dots = c.Split('.');
                for (int nested = 0; nested < dots.Length; nested++)
                {
                    string full = string.Join(".", dots.Take(dots.Length - nested).ToArray()) + (nested > 0 ? "+" + string.Join("+", dots.Skip(dots.Length - nested).ToArray()) : "");
                    Type t = byName(full);
                    if (t != null) return t;
                }
            }
            return null;
        }
    }

    /// <summary>Which feature switch owns each hook and lookup ("core" when it has none). Kept next to the scan so a new hook without an owner fails the tests.</summary>
    /// <summary>Issue #44: one patch of another mod on a game method the co-op mod hooks.</summary>
    public sealed class ForeignPatch
    {
        /// <summary>The other mod's Harmony id (usually its Unity Mod Manager id).</summary>
        public string Owner = "";
        /// <summary>"prefix", "postfix" or "transpiler".</summary>
        public string Kind = "";
        /// <summary>"Type.Method" of the game method.</summary>
        public string Method = "";
        /// <summary>The co-op hook's label on that method.</summary>
        public string Label = "";
        /// <summary>A core co-op hook sits on that method.</summary>
        public bool Core;
    }

    /// <summary>
    /// Issue #44: wording and grading of other mods' patches on co-op's hooked methods, for "Check before playing".
    /// Under the Harmony that Unity Mod Manager 0.33.3 ships, another mod's prefix that returns false skips the game's
    /// method while co-op's prefix and postfix still run; a transpiler changes the method without changing the IL the
    /// game build check hashes. So: a transpiler anywhere, or a prefix on a method with a core hook, is a line to fix
    /// ("may break co-op on this copy: try without it"); anything else is information. Report only.
    /// </summary>
    public static class ForeignRules
    {
        /// <summary>Most patches sent and shown; the rest is a number.</summary>
        public const int Cap = 20;
        /// <summary>#226: at most this many patches of one mod are named in its line, within this many characters.</summary>
        public const int ListShown = 3, ListChars = 80;
        /// <summary>The Harmony id of the test bot's do-nothing patch.</summary>
        public const string FakeOwner = "coop-test-foreign";
        /// <summary>"foreignn": how many patches in all ("" when Harmony was not asked); "foreign": one per line, capped.</summary>
        public static readonly string[] FactKeys = { "foreign", "foreignn" };

        static string Clean(string s) { return (s ?? "").Replace('|', '/').Replace('\n', ' ').Replace('\r', ' ').Trim(); }

        /// <summary>A stable order: by owner, then method, then kind.</summary>
        public static List<ForeignPatch> Sorted(IEnumerable<ForeignPatch> found)
        {
            return (found ?? new ForeignPatch[0]).Where(p => p != null).OrderBy(p => p.Owner, StringComparer.Ordinal).ThenBy(p => p.Method, StringComparer.Ordinal).ThenBy(p => p.Kind, StringComparer.Ordinal).ToList();
        }

        public static void ToFacts(IEnumerable<ForeignPatch> found, IDictionary<string, string> v)
        {
            List<ForeignPatch> all = Sorted(found);
            // The ones that grade as problems go first, so the cap never hides them.
            var kept = all.Where(Serious).Concat(all.Where(p => !Serious(p))).Take(Cap);
            v["foreign"] = string.Join("\n", kept.Select(p => Clean(p.Owner) + "|" + Clean(p.Kind) + "|" + Clean(p.Method) + "|" + Clean(p.Label) + "|" + (p.Core ? "1" : "0")).ToArray());
            v["foreignn"] = all.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public static List<ForeignPatch> FromFacts(IDictionary<string, string> v)
        {
            var list = new List<ForeignPatch>();
            foreach (string line in PrecheckRules.Get(v, "foreign").Split('\n'))
            {
                string[] f = line.Split('|');
                if (f.Length < 5 || f[0].Trim() == "") continue;
                list.Add(new ForeignPatch { Owner = f[0].Trim(), Kind = f[1].Trim(), Method = f[2].Trim(), Label = f[3].Trim(), Core = f[4].Trim() == "1" });
            }
            return Sorted(list);
        }

        /// <summary>A transpiler, or a prefix where a core co-op hook sits.</summary>
        public static bool Serious(ForeignPatch p) { return p != null && (p.Kind == "transpiler" || (p.Kind == "prefix" && p.Core)); }

        static string Describe(ForeignPatch p) { return p.Kind + " on " + p.Method + (p.Label == "" ? "" : " (" + p.Label + ")"); }
        static int Total(IDictionary<string, string> v, int shown)
        {
            int n; return int.TryParse(PrecheckRules.Get(v, "foreignn"), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out n) && n > shown ? n : shown;
        }

        /// <summary>One line for the log: "other mods on co-op hooks: A: prefix on X.Y (label); ..." or "... none".</summary>
        public static string LogLine(IEnumerable<ForeignPatch> found)
        {
            List<ForeignPatch> all = Sorted(found);
            if (all.Count == 0) return "other mods on co-op hooks: none";
            return "other mods on co-op hooks: " + string.Join("; ", all.Take(Cap).Select(p => p.Owner + ": " + Describe(p)).ToArray()) + (all.Count > Cap ? "; and " + (all.Count - Cap) + " more" : "");
        }

        /// <summary>One line per other mod (owner), graded; an OK line when there is none; nothing when Harmony was not asked.</summary>
        static List<PrecheckLine> OwnerLines(IDictionary<string, string> v, string prefix, bool grade)
        {
            var lines = new List<PrecheckLine>();
            if (PrecheckRules.Get(v, "foreignn") == "") return lines;
            List<ForeignPatch> all = FromFacts(v);
            if (all.Count == 0)
            {
                if (grade) lines.Add(PrecheckLine.Ok("No other mod changes the game methods the co-op mod relies on"));
                return lines;
            }
            foreach (var g in all.GroupBy(p => p.Owner).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                int methods = g.Select(p => p.Method).Distinct().Count();
                var serious = g.Where(Serious).ToList();
                string text = prefix + g.Key + " also changes " + methods + " method" + (methods == 1 ? "" : "s") + " the co-op mod relies on";
                if (!grade)
                {
                    // #226: the other copy's patches are one short line per mod; the details are on that copy's own window
                    int n = g.Count();
                    lines.Add(PrecheckLine.Info(text + " with " + n + " patch" + (n == 1 ? "" : "es") + ", listed in that copy's window" + (serious.Count > 0 ? " (may break co-op on that copy)" : "")));
                    continue;
                }
                // #226: the serious ones first, a few by name, the rest as a number (the log line has them all)
                text += ": " + PrecheckRules.Few(g.Where(Serious).Concat(g.Where(p => !Serious(p))).Select(Describe), ListShown, ListChars, ", ", " (all in the log)");
                if (serious.Count == 0) lines.Add(PrecheckLine.Info(text));
                else lines.Add(PrecheckLine.ToFix("other mod " + g.Key + " changes co-op's game methods",
                    text + ". " + (serious.Any(p => p.Kind == "transpiler") ? "A transpiler rewrites the game's method, which the game build check cannot see" : "Its prefix can skip the game's method while the co-op mod still acts as if it ran")
                    + ": this may break co-op on this copy: try without " + g.Key));
            }
            int total = Total(v, all.Count);
            if (total > all.Count) lines.Add(PrecheckLine.Info(prefix + (total - all.Count) + " more patches of other mods on co-op's methods are not listed"));
            return lines;
        }

        /// <summary>This copy's lines.</summary>
        public static List<PrecheckLine> LocalLines(IDictionary<string, string> v) { return OwnerLines(v, "", true); }

        /// <summary>The other copy's patches, as information (its own lines to fix arrive with its "fix" list).</summary>
        public static List<PrecheckLine> CompareLines(IDictionary<string, string> theirs, string who) { return OwnerLines(theirs, who + "'s copy: ", false); }
    }

    /// <summary>
    /// A table of HookOwners (key to owner). Unlike a Dictionary initializer, a key given twice does not throw in the
    /// static constructor (which stopped every hook check, and the mod with it, after a merge doubled an entry): the
    /// first entry is kept and the second is noted in <see cref="Duplicates"/> with both owners and where each came from.
    /// tests/HookcheckTest.cs fails on any note.
    /// </summary>
    public sealed class OwnerTable : Dictionary<string, string>
    {
        public readonly string Name;
        readonly Dictionary<string, string> _from = new Dictionary<string, string>(StringComparer.Ordinal);
        /// <summary>"Patches 'PitTickPrefix': pithost (src/Hookcheck.cs) and core (src/Pitwire.cs)", one per key given twice.</summary>
        public readonly List<string> Duplicates = new List<string>();
        public OwnerTable(string name) : base(StringComparer.Ordinal) { Name = name; }
        /// <summary>For the collection initializers in src/Hookcheck.cs.</summary>
        public new void Add(string key, string owner) { Add(key, owner, "src/Hookcheck.cs"); }
        public void Add(string key, string owner, string from)
        {
            string had;
            if (TryGetValue(key, out had)) { Duplicates.Add(Name + " '" + key + "': " + had + " (" + _from[key] + ") and " + owner + " (" + from + ")"); return; }
            base.Add(key, owner); _from[key] = from;
        }
        /// <summary>Where a key's entry came from (src/Hookcheck.cs or a part's file); null when it has none.</summary>
        public string From(string key) { string f; return _from.TryGetValue(key, out f) ? f : null; }
    }

    /// <summary>
    /// One feature's own HookOwners entries, declared next to its game-free rule instead of in the shared tables below,
    /// so parallel changes do not edit the same lines. Declare it in that file as a static field of a
    /// <c>static partial class HookOwners</c> (src/Pitwire.cs is the example):
    /// <code>static readonly OwnerPart PitwireOwners = new OwnerPart(FeatureSwitches.PitHost, "src/Pitwire.cs").Patches("PitTickPrefix", ...);</code>
    /// (add <c>.Files("GameBridge.&lt;Part&gt;.cs")</c> or <c>.Lookups(...)</c> for its reflection lookups).
    /// HookOwners' static constructor adds every such field to the tables (by field name), after all field initializers
    /// of every part have run. A key that is also in the tables or in another part is a test failure naming both.
    /// </summary>
    public sealed class OwnerPart
    {
        public readonly string Owner, From;
        public readonly List<string> PatchNames = new List<string>(), LookupNames = new List<string>(), FileNames = new List<string>();
        public OwnerPart(string owner, string from) { Owner = owner; From = from; }
        /// <summary>Patch method names (prefix or postfix) of this owner.</summary>
        public OwnerPart Patches(params string[] names) { PatchNames.AddRange(names); return this; }
        /// <summary>Reflection lookups (kept field or member name) of this owner, where their file's default is another.</summary>
        public OwnerPart Lookups(params string[] names) { LookupNames.AddRange(names); return this; }
        /// <summary>GameBridge.&lt;Part&gt;.cs files whose lookups belong to this owner by default.</summary>
        public OwnerPart Files(params string[] names) { FileNames.AddRange(names); return this; }
    }

    public static partial class HookOwners
    {
        public const string Core = "core";

        /// <summary>Adds the parts' entries (see <see cref="OwnerPart"/>). Runs after every field initializer of every part.</summary>
        static HookOwners()
        {
            var parts = typeof(HookOwners).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(f => f.FieldType == typeof(OwnerPart)).OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
            foreach (FieldInfo f in parts)
            {
                var p = (OwnerPart)f.GetValue(null);
                if (p == null) continue;
                foreach (string n in p.PatchNames) Patches.Add(n, p.Owner, p.From);
                foreach (string n in p.LookupNames) Lookups.Add(n, p.Owner, p.From);
                foreach (string n in p.FileNames) FileDefaults.Add(n, p.Owner, p.From);
            }
        }

        /// <summary>Every key given twice, in any table or part (empty when none; tests/HookcheckTest.cs insists).</summary>
        public static List<string> Duplicates() { return Patches.Duplicates.Concat(Lookups.Duplicates).Concat(FileDefaults.Duplicates).Concat(MultiHooked.Duplicates).ToList(); }

        /// <summary>Patch method names (prefix or postfix, never NothingPrefix) to their feature.</summary>
        public static readonly OwnerTable Patches = new OwnerTable("Patches")
        {
            // core: orders, outcomes, conversations, vendors, saves, camp, cutscenes, rests, summons, level-ups, world map, kingdom actions, players, local rolls, leave
            { "RunPrefix", Core }, { "OutcomePrefix", Core }, { "DialogStartPrefix", Core }, { "DialogBeganPostfix", Core },
            { "DialogAnswerPrefix", Core }, { "DialogStopPrefix", Core }, { "SkillCheckPrefix", Core }, { "SkillCheckPostfix", Core }, { "DealPrefix", Core },
            { "SaveListFix", Core }, { "NewSaveFix", Core }, { "SpendChargesPostfix", Core }, { "UseFromInventoryPrefix", Core }, { "SpawnCampPlacePrefix", Core },
            { "RestInteractPrefix", Core }, { "RestStartPrefix", Core }, { "RestScriptedPrefix", Core }, { "RestStartPostfix", Core }, { "RestStopPostfix", Core }, { "CampEncounterPostfix", Core }, { "CampEncounterPrefix", Core },
            { "CutsceneStartPostfix", Core }, { "CutsceneFinishedPostfix", Core }, { "CutsceneStopPostfix", Core }, { "RestPostfix", Core }, { "SpawnMonsterPrefix", Core },
            { "SummonPostfix", Core }, { "LevelUpCommitPrefix", Core }, { "LevelUpCommitPostfix", Core }, { "MapGoToLocationPrefix", Core }, { "MapGoToMarkerPrefix", Core },
            { "MapDirectionPrefix", Core }, { "MapPositionPrefix", Core }, { "MapBreakPrefix", Core }, { "MapStopPrefix", Core }, { "MapEnterPrefix", Core },
            { "MapEncounterPrefix", Core }, { "MapTeleportPrefix", Core }, { "MapClaimPrefix", Core }, { "KingdomAlwaysPrefix", Core }, { "KingdomScreenPrefix", Core }, { "KingdomRenamePrefix", Core },
            { "LevelCheckPrefix", "levelcheck" },   // #430 step 3
            { "PlayersLoadPrefix", Core }, { "PlayersSetGroupPrefix", Core }, { "PlayersGroupShowPostfix", Core }, { "PlayersDismissPrefix", Core },
            { "PlayersCustomCompanionPrefix", Core }, { "PlayersRespecPrefix", Core }, { "PlayersStealthPrefix", Core }, { "PlayersDropPrefix", Core },
            { "LocalInteractPrefix", Core }, { "LocalTriggerTrapPrefix", Core }, { "LocalPerceptionPrefix", Core }, { "LocalIdentifyPrefix", Core },
            { "LocalKingdomDayPrefix", Core }, { "LocalMapRevealPrefix", Core }, { "LocalKingdomDayPostfix", Core }, { "LeaveLoadGamePrefix", Core }, { "DialogAnsweredPostfix", Core },
            // the confirm thread's postfix has its own fallback (the deal is sent from the prefix when it is missing)
            { "DealPostfix", Core },
            // #217: the auto-pause on damage reads the damage OutcomePrefix skips on a joined copy
            { "AutopauseDamagePrefix", Core },
            // the loot window hooks also carry the core fix "another player's chest opened the window on every copy"
            { "LootWindowItemsPrefix", Core }, { "LootWindowObjectsPrefix", Core },
            // features
            { "TurnsChooseNextPrefix", "turns" }, { "TurnsStartTurnPrefix", "turns" }, { "TurnsStartTurnPostfix", "turns" }, { "TurnsToEndPrefix", "turns" },
            { "TurnsPauseBindPrefix", "turns" }, { "TbhostTogglePrefix", "tbhost" }, { "TurnsDelayPrefix", "turns" }, { "TbmoreDelayDonePostfix", "turns" }, { "TbmoreTickBrainPrefix", "turns" },
            { "VendorBeginTradingPostfix", "vendorstock" }, { "VendorDealPostfix", "vendorstock" },
            { "TrapsTriggerPrefix", "traps" }, { "TrapsTriggerPostfix", "traps" },
            { "PartsTeleportPostfix", "floors" },
            { "LootwinDropLootPrefix", "lootlists" }, { "LootwinDropLootPostfix", "lootlists" }, { "LootwinSpawnViewPrefix", "lootlists" },
            { "IdsSpawnViewPrefix", "summonids" },
            { "SpellprepMemorizePostfix", "spellprep" }, { "SpellprepForgetPostfix", "spellprep" }, { "SpellprepSwapPostfix", "spellprep" },
            { "SpellprepCustomAddPostfix", "spellprep" }, { "SpellprepCustomRemovePostfix", "spellprep" },
            { "CopyitemCopyPrefix", "copyitem" }, { "TogglesClickPrefix", "toggles" }, { "TogglesClickPostfix", "toggles" }, { "TogglesSetPrefix", "toggles" },
            { "InspectPrefix", "inspecthost" }, { "KillhostPrefix", "killhost" },
            { "SavebuffBranchPrefix", "savebuffhost" }, { "SavebuffBranchPostfix", "savebuffhost" }, { "SavebuffApplyPrefix", "savebuffhost" }, { "SavebuffRemovePrefix", "savebuffhost" },
            { "SavebuffRandomPrefix", "savebuffhost" }, { "SavebuffRandomPostfix", "savebuffhost" },
            { "AutopausePausePostfix", "whopaused" }, { "AutopauseHostPrefix", "autopausehost" }, { "AutopauseFocusPrefix", "autopausehost" }, { "HoldslowTickPostfix", "holdslow" },
            { "ProneManeuverPrefix", "pronehost" }, { "ProneKnockdownPrefix", "pronehost" },
            { "AbilOutcomePrefix", "statdamage" }, { "AbilOutcomePostfix", "statdamage" }, { "StealthTickUnitPrefix", "stealthhost" },
            { "ConfuseTickPrefix", "confusionhost" }, { "ConfuseTickPostfix", "confusionhost" },
            { "OrderoriginFearPrefix", "orderorigin" }, { "OrderoriginFearPostfix", "orderorigin" }, { "OrderoriginClickPrefix", "orderorigin" }, { "OrderoriginClickPostfix", "orderorigin" }, { "OrderoriginFollowUpPrefix", "orderorigin" },
            // pithost: src/Pitwire.cs (OwnerPart)
            { "DispelPrefix", "dispelhost" }, { "DispelPostfix", "dispelhost" }, { "DispelBuffRemovePrefix", "dispelhost" }, { "DispelAreaEndPrefix", "dispelhost" }, { "DialogcuePrefix", "dialogcue" }, { "DialogcuePostfix", "dialogcue" }, { "SrCheckPrefix", "srhost" }, { "SrCheckPostfix", "srhost" }, { "AreaSrPrefix", "areahost" }, { "AreaSrPostfix", "areahost" },
            { "HostlistSkillCheckPostfix", "hostlists" }, { "HostlistTrapPostfix", "hostlists" }, { "HostlistDisarmPrefix", "hostlists" }, { "HostlistDisarmPostfix", "hostlists" },
            { "ScriptCheckPrefix", "scriptrolls" }, { "ScriptPartyActionPrefix", "scriptrolls" }, { "ScriptCheckPostfix", "scriptrolls" }, { "ScriptPartyRulePrefix", "scriptrolls" },
            { "ScriptPartyRulePostfix", "scriptrolls" }, { "ScriptRandomPrefix", "scriptrolls" }, { "TriggerHoldPrefix", "scriptrolls" }, { "ScriptPartyUnitPrefix", "scriptrolls" }, { "ScriptPartyUnitPostfix", "scriptrolls" },
            { "ClogLogAttackPrefix", "clogquiet" }, { "ClogTextAttackPrefix", "clogquiet" }, { "ClogTextSavePrefix", "clogquiet" },
            { "HealthtrigPrefix", "healthtrig" }, { "HealthtrigPostfix", "healthtrig" }, { "HealthtrigListPrefix", "healthtrig" },
            { "MirrorAbsorbPrefix", "mirrorhost" }, { "AttackDicePrefix", "attackhost" }, { "AttackDicePostfix", "attackhost" }, { "AttackRollPrefix", "attackhost" }, { "AttackRollPostfix", "attackhost" }, { "VholdLifePrefix", "visiblehold" }, { "VholdBuffPrefix", "visiblehold" }, { "StopholdStopPrefix", "stophold" }, { "StopholdHoldPrefix", "stophold" },
            { "RoundsaveStatusPrefix", "roundsavehost" }, { "RoundsaveDiePrefix", "roundsavehost" }, { "RoundsavePoisonPrefix", "roundsavehost" },
            { "QuestTickPrefix", "questclock" }, { "QuestTickPostfix", "questclock" }, { "QuestFailPostfix", "questclock" }, { "GameOverActionPrefix", "hostgameover" },
            { "StoryBoxDialogPrefix", "storybox" }, { "StoryBoxMessagePrefix", "storybox" }, { "StoryBoxKingdomPrefix", "storybox" }, { "StoryBoxActionPostfix", "storybox" }, { "StoryBoxShowPrefix", "storybox" },
            { "TravelsaveLoadAreaPrefix", "travelsave" }, { "TravelsaveAreaCompletePrefix", "travelsave" },
            { "OwnsaveSaveGamePrefix", "skipautosave" }, { "OwnsaveLoadAreaPrefix", "skipautosave" },
            { "ScriptunitsPrefix", "scriptunits" }, { "ScriptunitsPostfix", "scriptunits" },
            { "ScripttravelPrefix", "scripttravel" },
            { "StashTransferPrefix", "stash" }, { "StashTransferPostfix", "stash" },
            { "AutonomyModeTickPrefix", "autonomy" }, { "AutonomyModeTickPostfix", "autonomy" }, { "AutonomyActionsPrefix", "autonomy" }, { "AutonomyActionsPostfix", "autonomy" },
            { "AutonomyRulePrefix", "autonomy" }, { "RngDicePrefix", "rng" },
            { "RngGenLootPrefix", "rng" }, { "RngGenKingdomPrefix", "rng" }, { "RngGenCampPrefix", "rng" }, { "RngGenPostfix", "rng" }, { "SoakLoadPrefix", Core },
        };

        /// <summary>Reflection lookups by the field they are kept in (or the member name when not kept), where the file's default is wrong.</summary>
        public static readonly OwnerTable Lookups = new OwnerTable("Lookups")
        {
            { "LootwinRefreshAllSlots", "lootrefresh" }, { "LootwinCollectorField", "lootrefresh" }, { "LootwinUnitField", "lootlists" },
            { "DlcsaveEnabledField", "dlcitems" }, { "_atkSetResult", "attackhost" }, { "DlcsaveSteamInstance", Core },
            { "money", "vendorstock" }, { "_autoControllersField", "autonomy" }, { "togglesQuickBar", "toggles" },
        };

        /// <summary>Lookups in GameBridge.&lt;Part&gt;.cs belong to that part's switch unless listed above.</summary>
        public static readonly OwnerTable FileDefaults = new OwnerTable("FileDefaults")
        {
            { "GameBridge.Turns.cs", "turns" }, { "GameBridge.Tbmore.cs", "turns" }, { "GameBridge.Repair.cs", "repair" }, { "GameBridge.Kingdom.cs", "kingdom" },
            { "GameBridge.Autonomy.cs", "autonomy" }, { "GameBridge.Attackroll.cs", "attackhost" }, { "GameBridge.Rng.cs", "rng" }, { "GameBridge.Rnggen.cs", "rng" }, { "GameBridge.Vendor.cs", "vendorstock" }, { "GameBridge.Traps.cs", "traps" }, { "GameBridge.Stash.cs", "stash" },
            { "GameBridge.Portraits.cs", "portraits" }, { "GameBridge.Parts.cs", "floors" }, { "GameBridge.Ids.cs", "summonids" }, { "GameBridge.Itemstate.cs", "itemstate" },
            { "GameBridge.Vendorprice.cs", "vendorprice" }, { "GameBridge.Dlcsave.cs", "dlcitems" }, { "GameBridge.Lootwin.cs", "lootlists" }, { "GameBridge.Loot.cs", "lootwait" },
            { "GameBridge.Toggles.cs", "toggles" }, { "GameBridge.Copyitem.cs", "copyitem" }, { "GameBridge.Spellprep.cs", "spellprep" }, { "GameBridge.Buffparams.cs", "buffparams" },
            { "GameBridge.Campnote.cs", "campnote" },
            { "GameBridge.Inspect.cs", "inspecthost" },
            { "GameBridge.Killhost.cs", "killhost" },
            { "GameBridge.Savebuff.cs", "savebuffhost" },
            { "GameBridge.Combatcheck.cs", "combatcheck" },
        };

        /// <summary>Originals hooked on more than one line of the hook list (its key), each with why that is accepted. UMM 0.33.3's
        /// Harmony12 runs on Harmony 2: when one prefix returns false every other prefix and postfix still runs (#19), so each
        /// patch on such a method must check for itself whether to act. tests/WiringTest.cs fails on one that is not listed here.</summary>
        public static readonly OwnerTable MultiHooked = new OwnerTable("MultiHooked")
        {
            { "Kingmaker.Controllers.Rest.RestController::TryRollRandomEncounter()",
                "RngGenCampPrefix/RngGenPostfix (rng, report only: count the draws) and CampEncounterPrefix/CampEncounterPostfix (core, host: note the units before, announce the new ones after; catchpath): all void, none stops the roll" },
            { "Kingmaker.Controllers.AutoPauseController::Pause(System.Boolean,Kingmaker.EntitySystem.Entities.UnitEntityData)",
                "AutopauseHostPrefix (#450, switch autopausehost) may skip the pause on a joined copy and sets __result false; AutopausePausePostfix (whopaused) runs either way and sends a note only when __result is true, so a skipped pause sends none" },
            { "Kingmaker.Designers.EventConditionActionSystem.Actions.EnterKingdomArea::RunAction()",
                "StoryBoxKingdomPrefix only notes the box key and StoryBoxActionPostfix clears it (both run either way, #19); ScripttravelPrefix may skip the action on a joined copy (#371), then no box opens and the postfix clears the unused key" },
            { "Kingmaker.Controllers.Dialog.DialogController::SelectAnswer(Kingmaker.DialogSystem.Blueprints.BlueprintAnswer,Kingmaker.EntitySystem.Entities.UnitEntityData)",
                "DialogAnswerPrefix and DialogAnsweredPostfix: checked under the all-prefixes-run rule in #19/#30, harmless when the answer is blocked" },
            { "Kingmaker.Controllers.EntityCreationController::SpawnEntityWithView(Kingmaker.View.EntityViewBase,Kingmaker.EntitySystem.SceneEntitiesState)",
                "IdsSpawnViewPrefix (summons) and LootwinSpawnViewPrefix (loot bags): checked in #19/#30, harmless together" },
            { "Kingmaker.Game::LoadArea(Kingmaker.Blueprints.Area.BlueprintArea,Kingmaker.Blueprints.Area.BlueprintAreaEnterPoint,Kingmaker.EntitySystem.Persistence.AutoSaveMode,System.Boolean,Kingmaker.EntitySystem.Persistence.SaveInfo)",
                "TravelsaveLoadAreaPrefix (host: notes the area change) and OwnsaveLoadAreaPrefix (joined copy: autoSaveMode to None, #373): neither blocks the call, and the travel save does not read autoSaveMode" },
            { "Kingmaker.Game::LoadGame(Kingmaker.EntitySystem.Persistence.SaveInfo)",
                "PlayersLoadPrefix may block a client's own load; SoakLoadPrefix and LeaveLoadGamePrefix ask GameBridge.LoadBlockedHere and then record nothing (#19)" },
            { "Kingmaker.RuleSystem.RulebookEvent+Dice::D(System.Int32,Kingmaker.RuleSystem.DiceType)",
                "RngDicePrefix only counts (returns void, reads 'rolls' before the original counts it down); AttackDicePrefix (#369) may answer a draw from the host's tape and skip the original, then RngDicePrefix still counts it as a draw, which is what the rng meter wants; AttackDicePostfix only notes the value into an open tape" },
            { "Kingmaker.Items.VendorLogic::Deal()",
                "DealPrefix, DealPostfix and VendorDealPostfix: checked in #19/#30, host-only or harmless when the deal is blocked" },
            { "Kingmaker.ElementsSystem.ActionList::Run()",
                "AutonomyActionsPrefix/Postfix (log only) and HealthtrigListPrefix (#386, notes a list start on the host): both return void, neither stops the original" },
            { "Kingmaker.UI.MapObjectOvertip.InteractiveObjectOvertipController::OnClick()",
                "OrderoriginClickPrefix/Postfix (orderorigin: marks a click scope for orders) and ClickhostClickPrefix/Postfix (clickhost: marks a click scope for map-object uses): all four are void, none stops the click, each keeps its own scope" },
            { "Kingmaker.UI.UnitSettings.MechanicActionBarSlotItem::OnClick()",
                "TogglesClickPrefix/Postfix (#14) and OrderoriginClickPrefix/Postfix (design #436 step 2, only counts a click scope up and down, returns void): the scope pair stays balanced whether or not the toggles prefix blocks the click" },
            { "Kingmaker.View.MapObjects.TrapObjectView::TriggerTrap(Kingmaker.EntitySystem.Entities.UnitEntityData)",
                "LocalTriggerTrapPrefix and TrapsTriggerPrefix/Postfix: checked in #19/#30, host-only or harmless when the trap is blocked" },
        };

        public static readonly string[] KnownManualPatches = { "original", "own", "original" };   // Hook(), the autonomy rules loop, the bot's foreign-fake (#44)

        public static string HookOwner(string prefix, string postfix)
        {
            string o;
            foreach (string n in new[] { prefix, postfix })
                if (!string.IsNullOrEmpty(n) && n != "NothingPrefix" && Patches.TryGetValue(n, out o) && o != Core) return o;
            foreach (string n in new[] { prefix, postfix })
                if (!string.IsNullOrEmpty(n) && n != "NothingPrefix" && Patches.TryGetValue(n, out o)) return o;
            return null;
        }

        /// <summary>The owner of a site; null for a hook whose patch methods are in no table (the tests insist on one).</summary>
        public static string OwnerOf(HookSite s)
        {
            if (s.Kind == HookSite.HookKind) return HookOwner(s.Prefix, s.Postfix);
            if (s.Kind == HookSite.PatchKind) return s.Member == "own" ? "autonomy" : Core;
            string o;
            if (s.Label != "" && Lookups.TryGetValue(s.Label, out o)) return o;
            if (Lookups.TryGetValue(s.Member, out o)) return o;
            if (FileDefaults.TryGetValue(s.File, out o)) return o;
            return Core;
        }
    }

    /// <summary>The fingerprint of a game member (see the file comment for how the IL is hashed and why).</summary>
    public static class HookFingerprint
    {
        public const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        public const string IlMethod = "normalized: opcodes, operands that are tokens written as the names they stand for, locals; SHA-1, first 16 hex digits";

        /// <summary>A type's name without assembly versions: Ns.Outer+Inner, Generic`1&lt;Arg&gt;, T[], T&amp;, !T.</summary>
        public static string TypeName(Type t)
        {
            if (t == null) return "?";
            if (t.IsGenericParameter) return (t.DeclaringMethod != null ? "!!" : "!") + t.Name;
            if (t.IsArray) return TypeName(t.GetElementType()) + "[" + new string(',', t.GetArrayRank() - 1) + "]";
            if (t.IsByRef) return TypeName(t.GetElementType()) + "&";
            if (t.IsPointer) return TypeName(t.GetElementType()) + "*";
            string name = t.IsNested && t.DeclaringType != null ? TypeName(t.DeclaringType) + "+" + t.Name : (string.IsNullOrEmpty(t.Namespace) ? t.Name : t.Namespace + "." + t.Name);
            if (t.IsGenericType && !t.IsGenericTypeDefinition) name += "<" + string.Join(",", t.GetGenericArguments().Select(a => TypeName(a)).ToArray()) + ">";
            return name;
        }

        public static string ParamList(MethodBase m) { return string.Join(";", m.GetParameters().Select(p => TypeName(p.ParameterType)).ToArray()); }

        public static string Key(MethodBase m) { return TypeName(m.DeclaringType) + "::" + m.Name + "(" + ParamList(m).Replace(";", ",") + ")"; }

        public static string MethodSig(MethodInfo m)
        {
            return "static=" + (m.IsStatic ? "1" : "0") + " | vis=" + (m.IsPublic ? "public" : "nonpublic") + " | ret=" + TypeName(m.ReturnType)
                + " | params=" + string.Join("; ", m.GetParameters().Select(p => TypeName(p.ParameterType) + " " + p.Name).ToArray());
        }
        public static string FieldSig(FieldInfo f) { return "static=" + (f.IsStatic ? "1" : "0") + " | vis=" + (f.IsPublic ? "public" : "nonpublic") + " | type=" + TypeName(f.FieldType); }
        public static string PropertySig(PropertyInfo p)
        {
            MethodInfo get = p.GetGetMethod(true), set = p.GetSetMethod(true);
            MethodInfo any = get ?? set;
            return "static=" + (any != null && any.IsStatic ? "1" : "0") + " | type=" + TypeName(p.PropertyType)
                + " | get=" + (get == null ? "none" : get.IsPublic ? "public" : "nonpublic") + " | set=" + (set == null ? "none" : set.IsPublic ? "public" : "nonpublic");
        }

        static Dictionary<short, OpCode> _ops;
        static Dictionary<short, OpCode> Ops()
        {
            if (_ops != null) return _ops;
            var d = new Dictionary<short, OpCode>();
            foreach (FieldInfo f in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                object o = f.GetValue(null);
                if (o is OpCode) { var op = (OpCode)o; d[op.Value] = op; }
            }
            _ops = d;
            return d;
        }

        static string MemberName(MemberInfo mi)
        {
            var t = mi as Type;
            if (t != null) return TypeName(t);
            var mb = mi as MethodBase;
            if (mb != null) return TypeName(mb.DeclaringType) + "::" + mb.Name + (mb.IsGenericMethod && !mb.IsGenericMethodDefinition ? "<" + string.Join(",", mb.GetGenericArguments().Select(a => TypeName(a)).ToArray()) + ">" : "") + "(" + ParamList(mb) + ")";
            var f = mi as FieldInfo;
            if (f != null) return TypeName(f.DeclaringType) + "::" + f.Name;
            return mi.ToString();
        }

        /// <summary>The method's IL as text: one instruction per line, tokens as names. null when the method has no body.</summary>
        public static string NormalizedIl(MethodBase m)
        {
            MethodBody body = m.GetMethodBody();
            if (body == null) return null;
            byte[] il = body.GetILAsByteArray() ?? new byte[0];
            Module mod = m.Module;
            Type[] ga = m.DeclaringType != null && m.DeclaringType.IsGenericType ? m.DeclaringType.GetGenericArguments() : null;
            Type[] ma = m.IsGenericMethod ? m.GetGenericArguments() : null;
            var ops = Ops();
            var b = new StringBuilder();
            foreach (LocalVariableInfo l in body.LocalVariables) b.Append("local ").Append(TypeName(l.LocalType)).Append(l.IsPinned ? " pinned" : "").Append('\n');
            int i = 0;
            while (i < il.Length)
            {
                int at = i;
                short v = il[i++];
                if (v == 0xFE && i < il.Length) v = (short)(0xFE00 | il[i++]);
                OpCode o;
                if (!ops.TryGetValue(v, out o)) { b.Append("?").Append(v.ToString("x")).Append('\n'); continue; }
                b.Append(at).Append(' ').Append(o.Name);
                switch (o.OperandType)
                {
                    case OperandType.InlineNone: break;
                    case OperandType.ShortInlineBrTarget: b.Append(' ').Append(i + 1 + (sbyte)il[i]); i += 1; break;
                    case OperandType.ShortInlineI: case OperandType.ShortInlineVar: b.Append(' ').Append(il[i]); i += 1; break;
                    case OperandType.InlineVar: b.Append(' ').Append(BitConverter.ToInt16(il, i)); i += 2; break;
                    case OperandType.InlineBrTarget: b.Append(' ').Append(i + 4 + BitConverter.ToInt32(il, i)); i += 4; break;
                    case OperandType.InlineI: b.Append(' ').Append(BitConverter.ToInt32(il, i)); i += 4; break;
                    case OperandType.InlineI8: b.Append(' ').Append(BitConverter.ToInt64(il, i)); i += 8; break;
                    case OperandType.ShortInlineR: b.Append(' ').Append(BitConverter.ToInt32(il, i).ToString("x8")); i += 4; break;   // bits: no culture
                    case OperandType.InlineR: b.Append(' ').Append(BitConverter.ToInt64(il, i).ToString("x16")); i += 8; break;
                    case OperandType.InlineSwitch:
                        {
                            int n = BitConverter.ToInt32(il, i); i += 4;
                            int baseAt = i + 4 * n;
                            for (int k = 0; k < n; k++) { b.Append(' ').Append(baseAt + BitConverter.ToInt32(il, i)); i += 4; }
                            break;
                        }
                    case OperandType.InlineString:
                        {
                            int tok = BitConverter.ToInt32(il, i); i += 4;
                            string str;
                            try { str = mod.ResolveString(tok); } catch (Exception) { str = "?"; }
                            b.Append(" \"").Append((str ?? "").Replace("\\", "\\\\").Replace("\n", "\\n")).Append('"');
                            break;
                        }
                    case OperandType.InlineSig: i += 4; b.Append(" sig"); break;
                    default:
                        {
                            int tok = BitConverter.ToInt32(il, i); i += 4;
                            string name;
                            try { name = MemberName(mod.ResolveMember(tok, ga, ma)); } catch (Exception) { name = "?"; }
                            b.Append(' ').Append(name);
                            break;
                        }
                }
                b.Append('\n');
            }
            return b.ToString();
        }

        /// <summary>The IL hash ("none" without a body) and the raw IL length in bytes (-1 without a body).</summary>
        public static string IlHash(MethodBase m, out int length)
        {
            length = -1;
            MethodBody body = m.GetMethodBody();
            if (body == null) return "none";
            byte[] raw = body.GetILAsByteArray();
            length = raw == null ? 0 : raw.Length;
            return Hash(NormalizedIl(m));
        }

        public static string Hash(string text)
        {
            using (var sha = System.Security.Cryptography.SHA1.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(text ?? ""));
                return BitConverter.ToString(h, 0, 8).Replace("-", "").ToLowerInvariant();
            }
        }

        /// <summary>
        /// The method as Harmony's AccessTools.Method finds it: on the type or its base types, by name and parameter
        /// types (paramList: ParamList's text; null: by name, which only works when there is one). sameName gets
        /// every method of that name met on the way.
        /// </summary>
        public static MethodInfo FindMethod(Type start, string name, string paramList, out List<MethodInfo> sameName)
        {
            sameName = new List<MethodInfo>();
            MethodInfo found = null;
            for (Type t = start; t != null; t = t.BaseType)
            {
                MethodInfo[] methods;
                try { methods = t.GetMethods(All); } catch (Exception) { continue; }
                bool any = false;
                foreach (MethodInfo m in methods)
                {
                    if (m.Name != name) continue;
                    any = true;
                    sameName.Add(m);
                    if (found == null && paramList != null && ParamList(m) == paramList) found = m;
                }
                if (paramList == null && any) return sameName.Count == 1 ? sameName[0] : null;
                if (found != null) return found;
            }
            return found;
        }

        public static FieldInfo FindField(Type start, string name)
        {
            for (Type t = start; t != null; t = t.BaseType) { FieldInfo f = t.GetField(name, All); if (f != null) return f; }
            return null;
        }

        public static PropertyInfo FindProperty(Type start, string name)
        {
            for (Type t = start; t != null; t = t.BaseType)
            {
                PropertyInfo p = t.GetProperties(All).FirstOrDefault(x => x.Name == name && x.GetIndexParameters().Length == 0);
                if (p != null) return p;
            }
            return null;
        }

        /// <summary>A manifest entry for a member found now (the tool writes these; the tests make their own).</summary>
        public static HookEntry Describe(string kind, string owner, Type written, string member, string memberKind, string paramList)
        {
            var e = new HookEntry { Kind = kind, Owner = owner, Type = written.FullName, Asm = written.Assembly.GetName().Name, Member = member, MemberKind = memberKind, Params = paramList };
            Fill(e, written);
            return e;
        }

        /// <summary>Fills Key, Sig, Il, IlLength and Overloads from the live type (Sig "-" when the member is not there).</summary>
        public static void Fill(HookEntry e, Type written)
        {
            e.Sig = "-"; e.Il = "-"; e.IlLength = -1; e.Overloads = 0;
            e.Key = TypeName(written) + "::" + e.Member + (e.MemberKind == "method" && e.Params != null ? "(" + e.Params.Replace(";", ",") + ")" : "");
            if (e.MemberKind == "type") { e.Sig = "exists"; e.Key = TypeName(written); return; }
            if (e.MemberKind == "method")
            {
                List<MethodInfo> same;
                MethodInfo m = FindMethod(written, e.Member, e.Params, out same);
                e.Overloads = same.Count;
                if (m == null) return;
                e.Key = Key(m);
                e.Sig = MethodSig(m);
                int len;
                e.Il = IlHash(m, out len);
                e.IlLength = len;
                return;
            }
            if (e.MemberKind == "field") { FieldInfo f = FindField(written, e.Member); if (f != null) { e.Key = TypeName(f.DeclaringType) + "::" + f.Name; e.Sig = FieldSig(f); } return; }
            if (e.MemberKind == "property") { PropertyInfo p = FindProperty(written, e.Member); if (p != null) { e.Key = TypeName(p.DeclaringType) + "::" + p.Name; e.Sig = PropertySig(p); } }
        }
    }

    /// <summary>One line of the manifest: a hooked method (H), a hooked rule override from the autonomy loop (A) or a reflection lookup (R).</summary>
    public sealed class HookEntry
    {
        public string Kind = "H", Owner = HookOwners.Core, Key = "", Type = "", Asm = "", Member = "", MemberKind = "method";
        /// <summary>ParamList text for an exact lookup; null: by name.</summary>
        public string Params;
        /// <summary>"-": not in the game the list was made from.</summary>
        public string Sig = "-", Il = "-";
        public int IlLength = -1, Overloads = -1;
        public bool Quiet;
        public string Src = "", Label = "";
        public bool IsHook { get { return Kind == "H" || Kind == "A"; } }
        public string Shown { get { return Label != "" ? Label + " (" + Key + ")" : Key; } }
    }

    public sealed class HookManifest
    {
        public const int CurrentFormat = 1;
        public int Format = CurrentFormat;
        public string Game = "";
        public string Made = "";
        /// <summary>Assembly name to its module version id (changes with every build of that assembly).</summary>
        public Dictionary<string, string> Mvids = new Dictionary<string, string>();
        public List<HookEntry> Entries = new List<HookEntry>();
        /// <summary>Source sites the list does not check, with the reason ("srckey\treason").</summary>
        public List<KeyValuePair<string, string>> Skipped = new List<KeyValuePair<string, string>>();

        static string Field(string s) { return (s ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " "); }

        public string ToText()
        {
            var b = new StringBuilder();
            b.Append("# Kingmaker Co-op: the game members the mod hooks and reads by name, as found in the game it was built against.\n");
            b.Append("# Made by tools/hook-inventory (do not edit by hand). At load the mod compares each line with the running game.\n");
            b.Append("format\t").Append(Format).Append('\n');
            b.Append("game\t").Append(Field(Game)).Append('\n');
            if (Made != "") b.Append("made\t").Append(Field(Made)).Append('\n');
            b.Append("il\t").Append(HookFingerprint.IlMethod).Append('\n');
            foreach (var kv in Mvids.OrderBy(k => k.Key, StringComparer.Ordinal)) b.Append("asm\t").Append(kv.Key).Append('\t').Append(kv.Value).Append('\n');
            foreach (HookEntry e in Entries)
            {
                b.Append(e.Kind).Append('\t').Append(e.Owner).Append('\t').Append(Field(e.Key));
                b.Append("\ttype=").Append(Field(e.Type)).Append("\tasm=").Append(e.Asm).Append("\tmember=").Append(Field(e.Member)).Append("\tmk=").Append(e.MemberKind);
                b.Append("\tparams=").Append(e.Params == null ? "*" : Field(e.Params));
                b.Append("\tsig=").Append(Field(e.Sig)).Append("\tover=").Append(e.Overloads).Append("\til=").Append(e.Il).Append("\tlen=").Append(e.IlLength);
                if (e.Quiet) b.Append("\tquiet=1");
                b.Append("\tsrc=").Append(Field(e.Src)).Append("\tlabel=").Append(Field(e.Label)).Append('\n');
            }
            foreach (var kv in Skipped) b.Append("S\t").Append(Field(kv.Key)).Append('\t').Append(Field(kv.Value)).Append('\n');
            return b.ToString();
        }

        /// <summary>Reads ToText's format. Unknown lines are skipped (problems lists them).</summary>
        public static HookManifest Parse(string text, List<string> problems = null)
        {
            var m = new HookManifest();
            int n = 0;
            foreach (string raw in (text ?? "").Split('\n'))
            {
                n++;
                string line = raw.TrimEnd('\r');
                if (line.Trim() == "" || line.StartsWith("#")) continue;
                string[] f = line.Split('\t');
                switch (f[0])
                {
                    case "format": { int v; if (f.Length > 1 && int.TryParse(f[1], out v)) m.Format = v; continue; }
                    case "game": m.Game = f.Length > 1 ? f[1] : ""; continue;
                    case "made": m.Made = f.Length > 1 ? f[1] : ""; continue;
                    case "il": continue;
                    case "asm": if (f.Length > 2) m.Mvids[f[1]] = f[2]; continue;
                    case "S": m.Skipped.Add(new KeyValuePair<string, string>(f.Length > 1 ? f[1] : "", f.Length > 2 ? f[2] : "")); continue;
                    case "H": case "A": case "R":
                        {
                            if (f.Length < 3) break;
                            var e = new HookEntry { Kind = f[0], Owner = f[1], Key = f[2] };
                            for (int i = 3; i < f.Length; i++)
                            {
                                int eq = f[i].IndexOf('=');
                                if (eq <= 0) continue;
                                string k = f[i].Substring(0, eq), v = f[i].Substring(eq + 1);
                                int num;
                                switch (k)
                                {
                                    case "type": e.Type = v; break;
                                    case "asm": e.Asm = v; break;
                                    case "member": e.Member = v; break;
                                    case "mk": e.MemberKind = v; break;
                                    case "params": e.Params = v == "*" ? null : v; break;
                                    case "sig": e.Sig = v; break;
                                    case "over": if (int.TryParse(v, out num)) e.Overloads = num; break;
                                    case "il": e.Il = v; break;
                                    case "len": if (int.TryParse(v, out num)) e.IlLength = num; break;
                                    case "quiet": e.Quiet = v == "1"; break;
                                    case "src": e.Src = v; break;
                                    case "label": e.Label = v; break;
                                }
                            }
                            m.Entries.Add(e);
                            continue;
                        }
                }
                if (problems != null) problems.Add("line " + n + ": not understood");
            }
            return m;
        }
    }

    /// <summary>The check of one manifest entry against the running game.</summary>
    public sealed class HookResult
    {
        public HookEntry Entry;
        public int Verdict;
        public string Detail = "";
        public string Word { get { return HookcheckRules.Word(Verdict); } }
        /// <summary>The verdict counts for the decisions (a quiet hook missing is only a warning).</summary>
        public bool Serious { get { return (Verdict == HookcheckRules.SigChanged || Verdict == HookcheckRules.Missing) && !Entry.Quiet; } }
    }

    /// <summary>The whole check: what was compared, what it found and what it decided.</summary>
    public sealed class HookReport
    {
        public HookManifest Manifest;
        public string Source = "";
        public string LiveGame = "";
        public bool VersionDiffers;
        /// <summary>Every assembly the list names has the same module version id here: the game files are the same build.</summary>
        public bool SameBuild;
        public string LiveBuild = "";
        public string Problem = "";
        public List<HookResult> Results = new List<HookResult>();
        /// <summary>Feature to the reason it is off for this run.</summary>
        public Dictionary<string, string> FeaturesOff = new Dictionary<string, string>();
        public List<string> CoreProblems = new List<string>(), Warnings = new List<string>(), OwnFaults = new List<string>();
        /// <summary>Hooks: Hook() calls (H lines). Rules: the autonomy loop's rule overrides (A lines). Lookups: reflection by name (R lines).</summary>
        public int Hooks, HooksSame, Rules, RulesSame, Lookups, LookupsSame;
        /// <summary>Hooks Main installed that the list does not have (the list is older than this build).</summary>
        public List<string> NotListed = new List<string>();
        /// <summary>Features switched off because one of their hooks could not be installed (feature to reason); filled while Main installs them.</summary>
        public Dictionary<string, string> InstallFailed = new Dictionary<string, string>();

        /// <summary>Every feature off for this run, from either cause.</summary>
        public List<string> OffNames() { return FeaturesOff.Keys.Concat(InstallFailed.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList(); }

        /// <summary>Main's Hook() could not install a feature's hook: that feature goes off for this run. True when it is newly off.</summary>
        public bool NoteFailed(string owner, string label, string message)
        {
            if (string.IsNullOrEmpty(owner) || owner == HookOwners.Core || FeaturesOff.ContainsKey(owner) || InstallFailed.ContainsKey(owner)) return false;
            InstallFailed[owner] = "its hook '" + label + "' could not be installed: " + message;
            return true;
        }

        /// <summary>none (no list), same, il (changed inside only), off (features switched off), core (a core hook changed).</summary>
        public string State
        {
            get
            {
                if (CoreProblems.Count > 0) return "core";
                if (FeaturesOff.Count > 0 || InstallFailed.Count > 0) return "off";
                if (Manifest == null) return "none";
                if (Warnings.Count > 0) return "il";
                return "same";
            }
        }

        /// <summary>The one line for the mod window.</summary>
        public string WindowLine
        {
            get
            {
                List<string> off = OffNames();
                if (Manifest == null)
                    return "Game build check: " + (Problem == "" ? "no hook list in this build of the mod" : Problem) + (off.Count > 0 ? "; " + off.Count + " feature" + (off.Count == 1 ? "" : "s") + " off (" + string.Join(", ", off.ToArray()) + ") - see log" : "");
                string version = VersionDiffers ? "; game version " + (LiveGame == "" ? "unknown" : LiveGame) + ", the mod was made for " + Manifest.Game : "";
                if (FeaturesOff.Count == 0 && CoreProblems.Count == 0 && InstallFailed.Count > 0)
                    return "Game build matches the list, but " + InstallFailed.Count + " feature" + (InstallFailed.Count == 1 ? "" : "s") + " off: a hook could not be installed (" + string.Join(", ", InstallFailed.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray()) + ") - see log" + version;
                switch (State)
                {
                    case "same": return "Game build matches: " + HooksSame + " of " + Hooks + " hooks" + (Rules > 0 ? ", " + RulesSame + " of " + Rules + " rule hooks" : "") + ", " + LookupsSame + " of " + Lookups + " lookups ("
                        + (VersionDiffers ? "game " + Shown(LiveGame) + ", made for " + Manifest.Game : Manifest.Game) + ")";
                    case "il": return "Game changed: " + Warnings.Count + " hooked method" + (Warnings.Count == 1 ? "" : "s") + " changed inside; all features kept on - see log" + version;
                    case "off": return "Game changed: " + off.Count + " feature" + (off.Count == 1 ? "" : "s") + " off (" + string.Join(", ", off.ToArray()) + ") - see log" + version;
                    default:
                        return "Game changed: " + CoreProblems.Count + " core hook" + (CoreProblems.Count == 1 ? "" : "s") + " changed, co-op may misbehave"
                            + (off.Count > 0 ? "; " + off.Count + " feature" + (off.Count == 1 ? "" : "s") + " off (" + string.Join(", ", off.ToArray()) + ")" : "") + " - see log" + version;
                }
            }
        }

        static string Shown(string s) { return string.IsNullOrEmpty(s) ? "unknown" : s; }

        /// <summary>Lines for the log: the summary, then each finding.</summary>
        public List<string> LogLines()
        {
            var l = new List<string> { "Co-op: " + WindowLine + (Source != "" ? " [list: " + Source + "]" : "") };
            foreach (var kv in InstallFailed.OrderBy(k => k.Key, StringComparer.Ordinal)) l.Add("Co-op: game build check: feature " + kv.Key + " switched off for this run: " + kv.Value);
            if (Manifest == null) return l;
            if (VersionDiffers) l.Add("Co-op: game build check: this game says it is version " + Shown(LiveGame) + "; the mod's hook list was made from " + Manifest.Game + (SameBuild ? " (the game's code files are the same build all the same)" : ""));
            foreach (var kv in FeaturesOff.OrderBy(k => k.Key, StringComparer.Ordinal)) l.Add("Co-op: game build check: feature " + kv.Key + " switched off for this run: " + kv.Value);
            foreach (string c in CoreProblems) l.Add("Co-op: game build check: CORE hook changed (cannot be switched off; co-op may misbehave): " + c);
            foreach (string w in Warnings) l.Add("Co-op: game build check: changed inside, kept on: " + w);
            foreach (string o in OwnFaults) l.Add("Co-op: game build check: the game's files are the same build as the list's, so this difference is the check's own mistake (nothing switched off): " + o);
            foreach (string n in NotListed) l.Add("Co-op: game build check: hook not in the list (the list is older than this build of the mod; run tools/hook-inventory): " + n);
            return l;
        }

        /// <summary>Main's Hook(): a reason not to install this hook (its feature is off for this run), or null.</summary>
        public string SkipReason(string key, string owner)
        {
            if (string.IsNullOrEmpty(owner) || owner == HookOwners.Core) return null;
            string why;
            if (FeaturesOff.TryGetValue(owner, out why) || InstallFailed.TryGetValue(owner, out why)) return "feature " + owner + " is off for this run (" + why + ")";
            return null;
        }

        /// <summary>Main's Hook() installed a hook: note it when the list does not have it.</summary>
        public void NoteInstalled(string key, string label)
        {
            if (Manifest == null || string.IsNullOrEmpty(key)) return;
            if (!Manifest.Entries.Any(e => e.IsHook && e.Key == key) && !NotListed.Contains(label + " (" + key + ")")) NotListed.Add(label + " (" + key + ")");
        }

        /// <summary>For "Check before playing" (see HookcheckRules.FactKeys).</summary>
        public Dictionary<string, string> Facts()
        {
            var v = new Dictionary<string, string>();
            v["hc.state"] = State;
            v["hc.summary"] = WindowLine;
            v["hc.game"] = LiveGame ?? "";
            v["hc.made"] = Manifest != null ? Manifest.Game : "";
            v["hc.build"] = LiveBuild ?? "";
            v["hc.off"] = string.Join(",", OffNames().ToArray());
            v["hc.core"] = CoreProblems.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return v;
        }

        /// <summary>The bot's "hookcheck": every result that is not "same", or "all same".</summary>
        public string BotText()
        {
            if (Manifest == null) return "fail: " + WindowLine;
            var bad = Results.Where(r => r.Verdict != HookcheckRules.Same).Select(r => r.Word + ": " + r.Entry.Shown + (r.Detail != "" ? " - " + r.Detail : "")).ToList();
            return "ok: " + WindowLine + "; state " + State + (SameBuild ? "; same game files as the list" : "; game files differ from the list's") + (bad.Count == 0 ? "; all same" : "; " + string.Join(" | ", bad.Take(10).ToArray()) + (bad.Count > 10 ? " | and " + (bad.Count - 10) + " more" : ""));
        }
    }

    public static class HookcheckRules
    {
        public const int Same = 0, IlChanged = 1, SigChanged = 2, Missing = 3, Unchecked = 4;
        /// <summary>The keys "Check before playing" collects and sends to the other players.</summary>
        public static readonly string[] FactKeys = { "hc.state", "hc.summary", "hc.game", "hc.made", "hc.build", "hc.off", "hc.core" };

        public static string Word(int verdict)
        {
            return verdict == Same ? "same" : verdict == IlChanged ? "IL changed" : verdict == SigChanged ? "signature changed" : verdict == Missing ? "missing" : "not checked";
        }

        static HookResult R(HookEntry e, int verdict, string detail) { return new HookResult { Entry = e, Verdict = verdict, Detail = detail ?? "" }; }

        /// <summary>One entry against the live game. findType(assembly name, runtime full name) gives the type or null.</summary>
        public static HookResult Check(HookEntry e, Func<string, string, Type> findType)
        {
            bool wasMissing = e.Sig == "-";
            try
            {
                Type t = findType(e.Asm, e.Type);
                if (t == null) return wasMissing ? R(e, Same, "not in either game") : R(e, Missing, "type " + e.Type + " not found");
                if (e.MemberKind == "type") return R(e, Same, "");
                if (e.MemberKind == "method")
                {
                    List<MethodInfo> same;
                    MethodInfo m = HookFingerprint.FindMethod(t, e.Member, e.Params, out same);
                    if (m == null)
                    {
                        if (wasMissing) return R(e, Same, "not in either game");
                        if (same.Count > 0)
                            return R(e, SigChanged, e.Params == null ? e.Member + " now has " + same.Count + " overloads: a lookup by name fails"
                                : "no " + e.Member + "(" + e.Params.Replace(";", ", ") + ") any more; the game has " + string.Join(", ", same.Take(4).Select(x => x.Name + "(" + HookFingerprint.ParamList(x).Replace(";", ", ") + ")").ToArray()));
                        return R(e, Missing, e.Member + " not found on " + e.Type);
                    }
                    if (wasMissing) return R(e, IlChanged, "now present (the list's game did not have it)");
                    string sig = HookFingerprint.MethodSig(m);
                    if (sig != e.Sig) return R(e, SigChanged, "was " + e.Sig + "; now " + sig);
                    int len;
                    string il = HookFingerprint.IlHash(m, out len);
                    if (il != e.Il) return R(e, IlChanged, "IL " + e.Il + " (" + e.IlLength + " bytes) -> " + il + " (" + len + " bytes)");
                    return R(e, Same, "");
                }
                if (e.MemberKind == "field" || e.MemberKind == "property")
                {
                    string sig = null;
                    if (e.MemberKind == "field") { FieldInfo f = HookFingerprint.FindField(t, e.Member); if (f != null) sig = HookFingerprint.FieldSig(f); }
                    else { PropertyInfo p = HookFingerprint.FindProperty(t, e.Member); if (p != null) sig = HookFingerprint.PropertySig(p); }
                    if (sig == null) return wasMissing ? R(e, Same, "not in either game") : R(e, Missing, e.MemberKind + " " + e.Member + " not found on " + e.Type);
                    if (wasMissing) return R(e, IlChanged, "now present (the list's game did not have it)");
                    if (sig != e.Sig) return R(e, SigChanged, "was " + e.Sig + "; now " + sig);
                    return R(e, Same, "");
                }
                return R(e, Unchecked, "unknown kind " + e.MemberKind);
            }
            catch (Exception ex) { return R(e, Unchecked, "the check failed: " + ex.GetType().Name + ": " + ex.Message); }
        }

        /// <summary>The game versions are the same text (case and spaces ignored).</summary>
        public static bool SameVersion(string made, string live)
        {
            return string.Equals((made ?? "").Trim(), (live ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Every entry against the live game, and the decision: a feature whose hook or lookup is missing or whose
        /// signature changed is switched off for this run; a core one is reported (it cannot be switched off); changed
        /// IL is a warning. When the game's assemblies are the same build as the list's (same module version ids),
        /// any difference is the check's own mistake: nothing is switched off and it is logged as such.
        /// liveMvid(assembly name) gives the running assembly's module version id ("" when not loaded).
        /// </summary>
        public static HookReport Run(HookManifest manifest, Func<string, string, Type> findType, Func<string, string> liveMvid, string liveGame)
        {
            var r = new HookReport { Manifest = manifest, LiveGame = liveGame ?? "" };
            if (manifest == null) return r;
            r.VersionDiffers = !string.IsNullOrEmpty(liveGame) && !SameVersion(manifest.Game, liveGame);
            r.SameBuild = manifest.Mvids.Count > 0;
            foreach (var kv in manifest.Mvids)
            {
                string live = "";
                try { live = liveMvid(kv.Key) ?? ""; } catch (Exception) { }
                if (!string.Equals(live, kv.Value, StringComparison.OrdinalIgnoreCase)) r.SameBuild = false;
                if (kv.Key == "Assembly-CSharp") r.LiveBuild = live.Length >= 8 ? live.Substring(0, 8).ToLowerInvariant() : live;
            }
            foreach (HookEntry e in manifest.Entries)
            {
                HookResult res = Check(e, findType);
                r.Results.Add(res);
                bool same = res.Verdict == Same;
                if (!same && r.SameBuild) { r.OwnFaults.Add(res.Word + ": " + e.Shown + " - " + res.Detail); same = true; }
                if (e.Kind == "A") { r.Rules++; if (same) r.RulesSame++; }
                else if (e.IsHook) { r.Hooks++; if (same) r.HooksSame++; }
                else { r.Lookups++; if (same) r.LookupsSame++; }
                if (same) continue;
                string what = (e.IsHook ? "hook " : "lookup ") + e.Shown + ": " + res.Word + (res.Detail != "" ? " (" + res.Detail + ")" : "");
                if (res.Serious)
                {
                    if (e.Owner == HookOwners.Core || e.Owner == "") r.CoreProblems.Add(what);
                    else if (!r.FeaturesOff.ContainsKey(e.Owner)) r.FeaturesOff[e.Owner] = "the game changed: " + what;
                }
                else r.Warnings.Add(what);
            }
            return r;
        }

        /// <summary>A report for when the check itself could not run (nothing is switched off).</summary>
        public static HookReport Failed(string problem) { return new HookReport { Problem = problem ?? "" }; }

        // ---------------------------------------------------------------- "Check before playing"

        static string Get(IDictionary<string, string> v, string k) { return PrecheckRules.Get(v, k); }

        /// <summary>This copy's line (none when the facts have no result).</summary>
        public static List<PrecheckLine> PrecheckLines(IDictionary<string, string> v)
        {
            var lines = new List<PrecheckLine>();
            string state = Get(v, "hc.state"), summary = Get(v, "hc.summary");
            if (state == "") return lines;
            string game = Get(v, "hc.game"), made = Get(v, "hc.made");
            bool versionDiffers = game != "" && made != "" && !SameVersion(made, game);
            if (state == "same") lines.Add(PrecheckLine.Ok(summary));
            else if (state == "il" || state == "none") lines.Add(PrecheckLine.Info(summary));
            else lines.Add(PrecheckLine.ToFix(state == "core" ? "game changed: core hooks" : "game changed: off " + Get(v, "hc.off"), summary + " (Mods/KingmakerCoop logs; the mod needs an update for this game version)"));
            if (versionDiffers) lines.Add(PrecheckLine.Info("Game version " + game + "; the mod was made for " + made));
            return lines;
        }

        /// <summary>This copy beside another's: a different game build is a strong problem; their own result is shown.</summary>
        public static List<PrecheckLine> CompareLines(IDictionary<string, string> mine, IDictionary<string, string> theirs, string who)
        {
            var lines = new List<PrecheckLine>();
            string myBuild = Get(mine, "hc.build"), theirBuild = Get(theirs, "hc.build"), myGame = Get(mine, "hc.game"), theirGame = Get(theirs, "hc.game");
            if (myBuild != "" && theirBuild != "" && !string.Equals(myBuild, theirBuild, StringComparison.OrdinalIgnoreCase))
                lines.Add(PrecheckLine.ToFix("different game builds (" + Shown(myGame) + " " + myBuild + " / " + Shown(theirGame) + " " + theirBuild + ")",
                    "IMPORTANT: different game builds: " + Shown(myGame) + " (" + myBuild + ") here, " + Shown(theirGame) + " (" + theirBuild + ") for " + who + ". Update both games to the same version", true));
            else if (myBuild != "" && theirBuild != "") lines.Add(PrecheckLine.Ok("Same game build as " + who + " (" + Shown(myGame) + ", " + myBuild + ")"));
            string theirSummary = Get(theirs, "hc.summary");
            if (theirSummary != "") lines.Add(PrecheckLine.Info(who + "'s game build check: " + theirSummary));
            return lines;
        }

        static string Shown(string s) { return string.IsNullOrEmpty(s) ? "unknown" : s; }

        /// <summary>The inventory table (tools/hook-inventory writes it): one row per site.</summary>
        public static string InventoryTable(IEnumerable<HookSite> sites, HookManifest manifest)
        {
            var b = new StringBuilder();
            b.Append("# Hook inventory (made by tools/hook-inventory; line numbers are as of when it was made)\n\n");
            b.Append("kind   | owner       | where                         | target                                                          | patch / kept in                       | in the list\n");
            b.Append("-------|-------------|-------------------------------|-----------------------------------------------------------------|---------------------------------------|------------\n");
            foreach (HookSite s in sites.OrderBy(x => x.Kind == HookSite.HookKind ? 0 : x.Kind == HookSite.PatchKind ? 1 : 2).ThenBy(x => x.File, StringComparer.Ordinal).ThenBy(x => x.Line))
            {
                string target = s.Kind == HookSite.PatchKind ? "(manual Patch: " + s.Member + ")" : (s.TypeExpr == "" ? "(dynamic)" : s.TypeExpr) + "::" + s.Member + (s.Args == null ? "" : "(" + string.Join(", ", s.Args.ToArray()) + ")");
                string patch = s.Kind == HookSite.HookKind ? s.Prefix + (s.Postfix != "" ? " / " + s.Postfix : "") + (s.Quiet ? " (quiet)" : "") : s.Kind == HookSite.LookupKind ? (s.Label == "" ? "-" : s.Label) : "-";
                string listed = "-";
                if (manifest != null)
                {
                    HookEntry e = manifest.Entries.FirstOrDefault(x => x.Src == s.SourceKey);
                    if (e != null) listed = e.Sig == "-" ? "not in this game" : "yes";
                    else { var skip = manifest.Skipped.FirstOrDefault(x => x.Key == s.SourceKey); listed = skip.Key != null ? "skipped: " + skip.Value : "NO"; }
                }
                b.Append(s.Kind.PadRight(6)).Append(" | ").Append((s.Owner == "" ? "?" : s.Owner).PadRight(11)).Append(" | ").Append(s.Where.PadRight(29)).Append(" | ")
                    .Append(target.PadRight(63)).Append(" | ").Append(patch.PadRight(37)).Append(" | ").Append(listed).Append('\n');
            }
            return b.ToString();
        }
    }
}

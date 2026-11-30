// Thread "hookcheck": makes hooks/hooks-<version>.txt and tools/hook-inventory/inventory.txt (see run.sh).
// Reads the game's assemblies with reflection only (nothing is run, nothing is copied). Not part of the mod.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using KingmakerCoop;

static class HookInventory
{
    static readonly List<Assembly> Game = new List<Assembly>();
    static readonly List<string> Warnings = new List<string>();

    static Type ByName(string full)
    {
        foreach (Assembly a in Game) { Type t = a.GetType(full, false); if (t != null) return t; }
        foreach (Assembly a in new[] { typeof(object).Assembly, typeof(Uri).Assembly, typeof(Enumerable).Assembly })
        { Type t = a.GetType(full, false); if (t != null) return t; }
        return null;
    }

    static bool IsGame(Type t) { return t != null && Game.Contains(t.Assembly); }

    static int Main(string[] args)
    {
        if (args.Length < 3) { Console.WriteLine("usage: hook-inventory.exe <repo> <Managed folder> <game version>"); return 2; }
        string repo = args[0], managed = args[1], version = args[2];
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            string p = Path.Combine(managed, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(p) ? Assembly.LoadFrom(p) : null;
        };
        foreach (string dll in Directory.GetFiles(managed, "*.dll").OrderBy(f => f, StringComparer.Ordinal))
        {
            string n = Path.GetFileNameWithoutExtension(dll);
            if (n == "mscorlib" || n == "netstandard" || n.StartsWith("System") || n.StartsWith("Mono.") || n.StartsWith("I18N") || n.StartsWith("Microsoft.")) continue;
            try { Game.Add(Assembly.LoadFrom(dll)); } catch (Exception ex) { Console.WriteLine("(not loaded: " + n + ": " + ex.Message + ")"); }
        }

        var files = new List<KeyValuePair<string, string>>();
        files.Add(new KeyValuePair<string, string>("Main.cs", File.ReadAllText(Path.Combine(repo, "src/Main.cs"))));
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "src/Game"), "*.cs").OrderBy(f => f, StringComparer.Ordinal))
            files.Add(new KeyValuePair<string, string>(Path.GetFileName(f), File.ReadAllText(f)));
        List<HookSite> sites = HookSourceScan.Scan(files);

        var manifest = new HookManifest { Game = version, Made = DateTime.UtcNow.ToString("yyyy-MM-dd") + " by tools/hook-inventory" };
        var seen = new HashSet<string>();
        foreach (HookSite s in sites)
        {
            if (!seen.Add(s.SourceKey)) continue;   // the same lookup written twice is one line
            if (s.Owner == "") Warnings.Add(s.Where + ": " + s.SourceKey + " has no owner (HookOwners in src/Hookcheck.cs)");
            string skip = Add(manifest, s);
            if (skip != null) manifest.Skipped.Add(new KeyValuePair<string, string>(s.SourceKey, skip));
        }
        foreach (HookEntry e in manifest.Entries)
        {
            Type t = ByName(e.Type);
            if (t != null && IsGame(t)) manifest.Mvids[e.Asm] = t.Assembly.ManifestModule.ModuleVersionId.ToString();
        }

        Directory.CreateDirectory(Path.Combine(repo, "hooks"));
        string listFile = Path.Combine(repo, "hooks/hooks-" + version + ".txt");
        File.WriteAllText(listFile, manifest.ToText());
        File.WriteAllText(Path.Combine(repo, "tools/hook-inventory/inventory.txt"), HookcheckRules.InventoryTable(sites, manifest));

        int hooks = manifest.Entries.Count(e => e.Kind == "H"), rules = manifest.Entries.Count(e => e.Kind == "A"), lookups = manifest.Entries.Count(e => e.Kind == "R");
        Console.WriteLine("Sites in the source: " + sites.Count(s => s.Kind == HookSite.HookKind) + " Hook calls, " + sites.Count(s => s.Kind == HookSite.PatchKind) + " manual Patch calls, "
            + sites.Count(s => s.Kind == HookSite.LookupKind) + " lookups by name");
        Console.WriteLine("Written " + listFile + ": " + hooks + " hooks, " + rules + " autonomy rule overrides, " + lookups + " lookups, " + manifest.Skipped.Count + " skipped; "
            + manifest.Entries.Count(e => e.Sig == "-") + " not in this game");
        foreach (var kv in manifest.Skipped) Console.WriteLine("  skipped: " + kv.Key + " - " + kv.Value);
        foreach (HookEntry e in manifest.Entries.Where(e => e.Sig == "-")) Console.WriteLine("  not in this game: " + e.Kind + " " + e.Shown + (e.Quiet ? " (quiet)" : ""));

        // The check the mod makes at load, against the same files: it must find everything the same.
        HookManifest back = HookManifest.Parse(File.ReadAllText(listFile));
        HookReport report = HookcheckRules.Run(back, (asm, name) => { Type t = ByName(name); return t != null && t.Assembly.GetName().Name == asm ? t : null; },
            asm => { Assembly a = Game.FirstOrDefault(x => x.GetName().Name == asm); return a == null ? "" : a.ManifestModule.ModuleVersionId.ToString(); }, version);
        Console.WriteLine("Check against the same assemblies: " + report.WindowLine + "; " + report.Results.Count(r => r.Verdict != HookcheckRules.Same) + " not same, " + report.OwnFaults.Count + " own faults");
        foreach (string w in Warnings) Console.WriteLine("WARNING: " + w);
        return Warnings.Count == 0 && report.State == "same" && report.OwnFaults.Count == 0 ? 0 : 1;
    }

    /// <summary>Adds the site's entry (or entries); returns why it is skipped, or null.</summary>
    static string Add(HookManifest m, HookSite s)
    {
        if (s.Kind == HookSite.PatchKind)
        {
            if (s.Member == "original") return "Hook()'s own Patch call (its hooks are listed one by one)";
            if (s.Member == "own") { AddAutonomyRules(m); return "the autonomy loop (listed as A lines, one per rule type)"; }
            Warnings.Add(s.Where + ": manual Patch call '" + s.Member + "' not understood: teach tools/hook-inventory and HookOwners.KnownManualPatches about it");
            return "manual Patch call not understood";
        }
        if (s.TypeExpr == "") return "the receiver is not a type the source names (dynamic)";
        Type t = HookSourceScan.ResolveType(s.TypeExpr, s, ByName);
        if (t == null && s.TypeExpr.StartsWith("="))
        {
            // Assembly.GetType("...") of a type this game does not have: listed as missing, so a later game that has it is noticed.
            m.Entries.Add(new HookEntry { Kind = "R", Owner = s.Owner, Key = s.TypeExpr.Substring(1), Type = s.TypeExpr.Substring(1), Asm = "Assembly-CSharp", Member = s.Member, MemberKind = "type", Sig = "-", Src = s.SourceKey, Label = s.Label });
            return null;
        }
        if (t == null)
        {
            if (s.Kind == HookSite.HookKind) Warnings.Add(s.Where + ": hook type '" + s.TypeExpr + "' not found in the game");
            return "not a game type (" + s.TypeExpr + " is not in the game's Managed folder)";
        }
        if (!IsGame(t)) return "not a game type (" + HookFingerprint.TypeName(t) + " is in " + t.Assembly.GetName().Name + ")";
        string paramList = null;
        if (s.Args != null)
        {
            var types = new List<string>();
            foreach (string a in s.Args)
            {
                Type p = HookSourceScan.ResolveType(a, s, ByName);
                if (p == null) { Warnings.Add(s.Where + ": parameter type '" + a + "' of " + s.SourceKey + " not found"); return "parameter type " + a + " not found"; }
                types.Add(HookFingerprint.TypeName(p));
            }
            paramList = string.Join(";", types.ToArray());
        }
        string kind = s.MemberKind == "" ? "method" : s.MemberKind;
        HookEntry e;
        if (kind == "type") e = new HookEntry { Kind = "R", Owner = s.Owner, Type = t.FullName, Asm = t.Assembly.GetName().Name, Member = s.Member, MemberKind = "type", Sig = "exists", Key = HookFingerprint.TypeName(t) };
        else e = HookFingerprint.Describe(s.Kind == HookSite.HookKind ? "H" : "R", s.Owner, t, s.Member, kind, paramList);
        e.Quiet = s.Quiet; e.Src = s.SourceKey; e.Label = s.Label;
        if (e.Sig == "-" && s.Kind == HookSite.HookKind && !s.Quiet) Warnings.Add(s.Where + ": hook " + e.Key + " is not in this game (the mod's hook fails today)");
        if (e.Sig == "-" && s.Kind == HookSite.LookupKind) Warnings.Add(s.Where + ": lookup " + e.Key + " (" + kind + ") is not in this game");
        if (s.Kind == HookSite.LookupKind && kind == "method" && paramList == null && e.Overloads > 1) Warnings.Add(s.Where + ": lookup by name of " + e.Key + " has " + e.Overloads + " overloads (GetMethod throws)");
        m.Entries.Add(e);
        return null;
    }

    /// <summary>As Main.InstallAutonomyHooks: every rule type's own OnTrigger(RulebookEventContext) override.</summary>
    static void AddAutonomyRules(HookManifest m)
    {
        Type rule = ByName("Kingmaker.RuleSystem.RulebookEvent"), ctx = ByName("Kingmaker.RuleSystem.RulebookEventContext");
        if (rule == null || ctx == null) { Warnings.Add("RulebookEvent or RulebookEventContext not found: no autonomy rule lines"); return; }
        Type[] types;
        try { types = rule.Assembly.GetTypes(); } catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray(); }
        foreach (Type t in types.Where(t => rule.IsAssignableFrom(t)).OrderBy(t => t.FullName, StringComparer.Ordinal))
        {
            MethodInfo own = t.GetMethod("OnTrigger", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, new[] { ctx }, null);
            if (own == null || own.IsAbstract || t.ContainsGenericParameters || own.GetMethodBody() == null) continue;
            HookEntry e = HookFingerprint.Describe("A", "autonomy", t, "OnTrigger", "method", HookFingerprint.TypeName(ctx));
            e.Quiet = true;   // the loop takes whatever rule types the game has; a missing one is only a warning
            e.Src = "autonomy rule " + t.FullName;
            e.Label = "client-autonomy log: rule " + t.Name;
            m.Entries.Add(e);
        }
    }
}

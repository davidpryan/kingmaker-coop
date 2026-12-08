// Thread "hookcheck": the game build check, without the game. Ports 12660-12679.
// - the source scan (on made-up source and on the mod's own src/), with an owner for every hook;
// - the shipped hook list covers every hook and lookup in the source (else: run tools/hook-inventory/run.sh);
// - fingerprints and verdicts on stand-in "game" types in this file; the decisions; switches blocked for one run;
// - "Check before playing": the lines, and both copies seeing each other's result over a session (with lag too).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using KingmakerCoop;
using KingmakerCoop.Net;

namespace HookcheckFake
{
    public class Door
    {
        int _force;
        public int Hinges;
        public string Name { get; private set; }
        public bool Open(int force) { _force += force; return _force > 3; }
        public bool Open(int force, bool quietly) { return quietly && force > 1; }
        public void Close() { _force = 0; Name = "closed"; }
        void Creak(string sound) { Name = sound + "!"; }
        public static int Count(List<Door> doors) { return doors == null ? 0 : doors.Count(d => d.Hinges > 0); }
        public static string Knock(int times) { return Math.Max(times, 3) > 3 ? "loud" : string.Concat("soft", times.ToString()); }   // the same body as OtherDoor.Knock
    }
    public class OtherDoor
    {
        int _force;
        public bool Shut(int force) { _force -= force; return _force < 3; }
        public static string Knock(int times) { return Math.Max(times, 3) > 3 ? "loud" : string.Concat("soft", times.ToString()); }
    }
    public class Gate : Door { }
}

static class HookcheckTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[hookcheck] " + what); if (!ok) failed++; }
    static double Clock;
    static readonly List<PrecheckFakeGame> Games = new List<PrecheckFakeGame>();
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { Clock += 0.25; foreach (var x in s) x.Update(0.25f); foreach (var g in Games) if (g.Check != null) g.Check.Tick(); TW.Nap(5); } }

    // Issue #44: other mods' patches on the methods co-op hooks (report only).
    static void Foreign()
    {
        Func<string, string, string, string, bool, ForeignPatch> P = (o, k, m, l, c) => new ForeignPatch { Owner = o, Kind = k, Method = m, Label = l, Core = c };
        Check(ForeignRules.Serious(P("X", "transpiler", "A.B", "l", false)) && ForeignRules.Serious(P("X", "prefix", "A.B", "l", true)) && !ForeignRules.Serious(P("X", "prefix", "A.B", "l", false))
            && !ForeignRules.Serious(P("X", "postfix", "A.B", "l", true)) && !ForeignRules.Serious(null), "foreign: a transpiler anywhere and a prefix on a core hook are serious; other prefixes and all postfixes are not");

        var none = new Dictionary<string, string>();
        Check(ForeignRules.LocalLines(none).Count == 0 && ForeignRules.CompareLines(none, "Bob").Count == 0, "foreign: no facts (an older copy, or Harmony not asked) -> no line");
        ForeignRules.ToFacts(new List<ForeignPatch>(), none);
        var lines = ForeignRules.LocalLines(none);
        Check(none["foreignn"] == "0" && lines.Count == 1 && lines[0].Mark == PrecheckLine.Fine && lines[0].Text.StartsWith("No other mod changes") && ForeignRules.CompareLines(none, "Bob").Count == 0 && ForeignRules.LogLine(null) == "other mods on co-op hooks: none",
            "foreign: nothing found is one OK line here and no line about the other copy");

        var found = new List<ForeignPatch> { P("Tweaks", "postfix", "Game.PauseBind", "turns pause", false), P("BagOfTricks", "prefix", "UnitCommands.Run", "orders", true), P("BagOfTricks", "postfix", "UnitCommands.Run", "orders", true),
            P("Rewriter", "transpiler", "RuleSkillCheck.OnTrigger", "skill|check", false), P("Tweaks", "prefix", "Game.PauseBind", "turns pause", false) };
        var v = new Dictionary<string, string>();
        ForeignRules.ToFacts(found, v);
        var back = ForeignRules.FromFacts(v);
        Check(v["foreignn"] == "5" && back.Count == 5 && back[0].Owner == "BagOfTricks" && back[0].Kind == "postfix" && back[1].Kind == "prefix" && back[1].Core && back[2].Owner == "Rewriter" && back[2].Label == "skill/check" && !back[4].Core,
            "foreign: the facts carry owner, kind, method, label and core, in a stable order");
        lines = ForeignRules.LocalLines(v);
        Check(lines.Count == 3 && lines.Count(l => l.Mark == PrecheckLine.Fix) == 2 && lines.Count(l => l.Mark == PrecheckLine.Note) == 1, "foreign: one line per other mod (" + lines.Count + ")");
        Check(lines.Any(l => l.Mark == PrecheckLine.Fix && l.Short == "other mod BagOfTricks changes co-op's game methods" && l.Text.StartsWith("BagOfTricks also changes 1 method the co-op mod relies on: prefix on UnitCommands.Run (orders), postfix on UnitCommands.Run (orders). Its prefix can skip the game's method")
            && l.Text.EndsWith("this may break co-op on this copy: try without BagOfTricks")), "foreign: a prefix on a core hook is a line to fix that names the mod, the method and the co-op hook (the serious patch first, #226)");
        Check(lines.Any(l => l.Mark == PrecheckLine.Fix && l.Text.StartsWith("Rewriter also changes 1 method") && l.Text.Contains("transpiler on RuleSkillCheck.OnTrigger") && l.Text.Contains("which the game build check cannot see")), "foreign: a transpiler is a line to fix, core hook or not");
        Check(lines.Any(l => l.Mark == PrecheckLine.Note && l.Text == "Tweaks also changes 1 method the co-op mod relies on: postfix on Game.PauseBind (turns pause), prefix on Game.PauseBind (turns pause)"), "foreign: a prefix or postfix on a non-core hook is information");
        var cmp = ForeignRules.CompareLines(v, "Bob");
        Check(cmp.Count == 3 && cmp.All(l => l.Mark == PrecheckLine.Note && l.Text.StartsWith("Bob's copy: ")) && cmp.Count(l => l.Text.EndsWith("(may break co-op on that copy)")) == 2, "foreign: the other copy's patches are shown as information (its lines to fix come with its own result)");
        Check(ForeignRules.LogLine(found).StartsWith("other mods on co-op hooks: BagOfTricks: postfix on UnitCommands.Run (orders); BagOfTricks: prefix on UnitCommands.Run (orders); Rewriter: transpiler on"), "foreign: the log line lists them (" + ForeignRules.LogLine(found) + ")");

        // the cap: the serious ones are kept, the rest is a number
        var many = new List<ForeignPatch>();
        for (int i = 0; i < 30; i++) many.Add(P("Big", "postfix", "T.M" + i.ToString("00"), "h" + i, false));
        many.Add(P("Zed", "transpiler", "T.Z", "hz", false));
        v = new Dictionary<string, string>(); ForeignRules.ToFacts(many, v);
        lines = ForeignRules.LocalLines(v);
        Check(v["foreignn"] == "31" && ForeignRules.FromFacts(v).Count == ForeignRules.Cap && lines.Any(l => l.Mark == PrecheckLine.Fix && l.Text.StartsWith("Zed also changes")) && lines.Any(l => l.Mark == PrecheckLine.Note && l.Text == "11 more patches of other mods on co-op's methods are not listed")
            && ForeignRules.LogLine(many).EndsWith("; and 11 more"), "foreign: at most " + ForeignRules.Cap + " are sent, the serious ones first, and the rest is counted");

        // through the precheck rules: local problem lines, and the other copy's lines in a comparison
        HookReport good = RunFake(FakeManifest());
        var mine = Facts(good, "3e9e31ac"); var theirs = Facts(good, "3e9e31ac");
        ForeignRules.ToFacts(found, theirs); ForeignRules.ToFacts(new List<ForeignPatch>(), mine);
        var local = PrecheckRules.Local(theirs, false);
        string sum = PrecheckRules.Summary(local);
        Check(sum.Contains("other mod BagOfTricks changes co-op's game methods") && sum.Contains("other mod Rewriter changes co-op's game methods") && PrecheckRules.Summary(PrecheckRules.Local(mine, false)) == "Ready", "foreign: Check before playing is not Ready on the copy with a serious patch (" + sum + ")");
        theirs["fix"] = PrecheckRules.FixList(local);
        var both = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(both.Any(l => l.Mark == PrecheckLine.Fix && l.Text == "Bob's copy: other mod BagOfTricks changes co-op's game methods") && both.Any(l => l.Mark == PrecheckLine.Note && l.Text.StartsWith("Bob's copy: Tweaks also changes 1 method")),
            "foreign: the other player sees Bob's problem and Bob's list");
        Check(!PrecheckRules.Compare(theirs, mine, "Ann").Any(l => l.Text.Contains("also changes")), "foreign: a clean other copy adds no line");
    }

    public static int Run()
    {
        try { Scan(); RepoSource(); Fingerprints(); Decisions(); Switches(); Precheck(); Foreign(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        // Safe mode leaves opt-ins off and "all on" leaves them; every switch goes back to its default for the next suite.
        finally { FeatureSwitches.ClearBlocks(); FeatureSwitches.FilePath = null; FeatureSwitches.SetAll(true); FeatureSwitches.ResetToDefaults(); }
        Console.WriteLine(failed == 0 ? "HOOKCHECK PASSED" : "HOOKCHECK: " + failed + " FAILED");
        return failed;
    }

    static List<HookSite> ScanText(string name, string text) { return HookSourceScan.Scan(new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(name, text) }); }

    static void Scan()
    {
        string src = @"using System;
using Kingmaker.Items;
using UnitDescriptor = Kingmaker.UnitLogic.UnitDescriptor;
class Main {
    // Hook(harmony, ""commented out"", typeof(X), ""Nope"", new Type[0], ""NoPrefix"");
    /* Hook(harmony, ""block comment"", typeof(X), ""Nope"", new Type[0], ""NoPrefix""); */
    static void InstallX(HarmonyInstance harmony)
    {
        var items = typeof(ItemEntity);
        Hook(harmony, ""item charges (a client's potion, flickers) // not a comment"", items, ""SpendCharges"", new[] { typeof(UnitDescriptor) }, ""NothingPrefix"", false, ""SpendChargesPostfix"");
        Hook(harmony, ""drop"", typeof(Kingmaker.Items.ItemsCollection), ""DropItem"",
            new[] { typeof(ItemEntity), typeof(Vector3?), typeof(List<Kingmaker.EntitySystem.Entities.UnitReference>) }, ""PlayersDropPrefix"", true);
        Hook(harmony, ""none"", typeof(Kingmaker.Game), ""Tick"", new Type[0], ""TurnsPauseBindPrefix"");
        harmony.Patch(own, prefix: prefix);
        string url = ""http://example""; char c = '(';
    }
    static readonly System.Reflection.FieldInfo Restrictions = typeof(InteractionComponent).GetField(""m_Restrictions"", Flags);
    static readonly Type InfoType = typeof(TurnBased.Controllers.CombatController).GetNestedType(""TBUnitInfo"", Flags);
    static readonly System.Reflection.FieldInfo InfoUnit = InfoType != null ? InfoType.GetField(""Unit"", Flags) : null;
    static readonly Type Imported = typeof(UnitDescriptor).Assembly.GetType(""Kingmaker.Dungeon.Units.UnitPartImportableCompanion"");
    static readonly System.Reflection.MethodInfo Exact = typeof(Kingmaker.Controllers.Dialog.DialogController)
        .GetMethod(""StartDialog"", Flags, null, new[] { typeof(string), typeof(int) }, null);
    static readonly System.Reflection.MethodInfo ByName = typeof(Door).GetMethod(""Open"", Flags);
    void M() { var m = modEntry.GetType().GetMethod(""Reload"", Flags); if (_f == null) _f = typeof(GameMode).GetField(""m_Controllers"", Flags); }
}";
        List<HookSite> sites = ScanText("Main.cs", src);
        List<HookSite> hooks = sites.Where(s => s.Kind == HookSite.HookKind).ToList();
        Check(hooks.Count == 3, "three Hook calls found, none from comments (" + hooks.Count + ")");
        HookSite h0 = hooks[0];
        Check(h0.Label == "item charges (a client's potion, flickers) // not a comment" && h0.TypeExpr == "ItemEntity" && h0.Member == "SpendCharges" && h0.Args.SequenceEqual(new[] { "UnitDescriptor" })
            && h0.Prefix == "NothingPrefix" && h0.Postfix == "SpendChargesPostfix" && !h0.Quiet && h0.Line == 10 && h0.Owner == "core",
            "a label with commas, brackets and // is read whole; a Type variable is resolved; line and owner (" + h0.Label + " | " + h0.TypeExpr + " line " + h0.Line + ")");
        HookSite h1 = hooks[1];
        Check(h1.TypeExpr == "Kingmaker.Items.ItemsCollection" && h1.Args.SequenceEqual(new[] { "ItemEntity", "Vector3?", "List<Kingmaker.EntitySystem.Entities.UnitReference>" }) && h1.Quiet && h1.Postfix == "",
            "a call over two lines, nullable and generic parameter types, quiet, no postfix (" + string.Join(",", h1.Args.ToArray()) + ")");
        Check(hooks[2].Args.Count == 0 && hooks[2].Owner == "turns", "new Type[0] is no parameters; the owner comes from the patch name (" + hooks[2].Owner + ")");
        Check(h0.Usings.Contains("System") && h0.Usings.Contains("Kingmaker.Items") && h0.Aliases["UnitDescriptor"] == "Kingmaker.UnitLogic.UnitDescriptor", "the file's usings and aliases go with each site");
        var patches = sites.Where(s => s.Kind == HookSite.PatchKind).ToList();
        Check(patches.Count == 1 && patches[0].Member == "own" && patches[0].Owner == "autonomy", "a manual harmony.Patch is found");
        var look = sites.Where(s => s.Kind == HookSite.LookupKind).ToList();
        Func<string, HookSite> L = key => look.FirstOrDefault(s => s.SourceKey == key);
        Check(L("lookup field InteractionComponent::m_Restrictions") != null && L("lookup field InteractionComponent::m_Restrictions").Label == "Restrictions", "a field lookup and the field it is kept in");
        Check(L("lookup type TurnBased.Controllers.CombatController+TBUnitInfo::TBUnitInfo") != null && L("lookup field TurnBased.Controllers.CombatController+TBUnitInfo::Unit") != null,
            "a nested type kept in a Type field, and a lookup on that field (" + string.Join(" | ", look.Select(s => s.SourceKey).ToArray()) + ")");
        Check(L("lookup type =Kingmaker.Dungeon.Units.UnitPartImportableCompanion::Kingmaker.Dungeon.Units.UnitPartImportableCompanion") != null, "Assembly.GetType(\"...\") is a type lookup");
        Check(L("lookup method Kingmaker.Controllers.Dialog.DialogController::StartDialog(string,int)") != null, "typeof(...) and .GetMethod on the next line; parameter types read");
        Check(L("lookup method Door::Open") != null && L("lookup method Door::Open").Args == null, "a lookup by name has no parameter list");
        Check(L("lookup method ::Reload") != null && L("lookup field GameMode::m_Controllers") != null && L("lookup field GameMode::m_Controllers").Label == "_f", "a dynamic receiver is listed as such; an assignment after `if (x == null)` names the holder");

        Func<string, Type> by = n => typeof(object).Assembly.GetType(n, false) ?? typeof(HookcheckTest).Assembly.GetType(n, false) ?? typeof(Uri).Assembly.GetType(n, false);
        var site = new HookSite { Usings = new List<string> { "System", "HookcheckFake", "System.Collections.Generic" }, Aliases = new Dictionary<string, string> { { "Portal", "HookcheckFake.Door" } } };
        Check(HookSourceScan.ResolveType("int?", site, by) == typeof(int?) && HookSourceScan.ResolveType("Door[]", site, by) == typeof(HookcheckFake.Door[]) && HookSourceScan.ResolveType("List<Door>", site, by) == typeof(List<HookcheckFake.Door>)
            && HookSourceScan.ResolveType("Dictionary<string,Door>", site, by) == typeof(Dictionary<string, HookcheckFake.Door>) && HookSourceScan.ResolveType("Portal", site, by) == typeof(HookcheckFake.Door)
            && HookSourceScan.ResolveType("Action", site, by) == typeof(Action) && HookSourceScan.ResolveType("HookcheckFake.Door", site, by) == typeof(HookcheckFake.Door)
            && HookSourceScan.ResolveType("Nope", site, by) == null,
            "type expressions resolve as the compiler would: keywords, T?, T[], generics, aliases, usings, full names; unknown is null");
    }

    static string Repo()
    {
        string dir = Directory.GetCurrentDirectory();
        for (int i = 0; i < 4 && dir != null; i++) { if (File.Exists(Path.Combine(dir, "src/Main.cs")) && Directory.Exists(Path.Combine(dir, "src/Game"))) return dir; dir = Path.GetDirectoryName(dir); }
        return null;
    }

    static void RepoSource()
    {
        string repo = Repo();
        if (repo == null) { Console.WriteLine("(hookcheck: src/ not found from " + Directory.GetCurrentDirectory() + "; the source checks are skipped)"); return; }
        var files = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("Main.cs", File.ReadAllText(Path.Combine(repo, "src/Main.cs"))) };
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "src/Game"), "*.cs").OrderBy(f => f, StringComparer.Ordinal)) files.Add(new KeyValuePair<string, string>(Path.GetFileName(f), File.ReadAllText(f)));
        List<HookSite> sites = HookSourceScan.Scan(files);
        List<HookSite> hooks = sites.Where(s => s.Kind == HookSite.HookKind).ToList();
        // Counted another way: lines holding "Hook(harmony," that are not comments.
        int lines = files.Sum(f => f.Value.Split('\n').Count(l => l.Contains("Hook(harmony,") && !l.TrimStart().StartsWith("//")));
        Check(hooks.Count >= 80 && hooks.Count == lines, "every Hook(harmony, ...) call in src/ is found (" + hooks.Count + " found, " + lines + " lines)");
        // a key given twice in HookOwners (two merged changes, or a table and a part) is named with both owners, not a crash
        List<string> dups = HookOwners.Duplicates();
        Check(dups.Count == 0, "HookOwners: no key is given twice (Patches, Lookups, FileDefaults, MultiHooked and the OwnerPart fields): " + string.Join("; ", dups.ToArray()));
        var ot = new OwnerTable("Patches") { { "APrefix", "turns" }, { "BPrefix", HookOwners.Core } };
        ot.Add("APrefix", "traps", "src/Traps.cs");
        Check(ot["APrefix"] == "turns" && ot.Count == 2 && ot.Duplicates.Count == 1 && ot.Duplicates[0] == "Patches 'APrefix': turns (src/Hookcheck.cs) and traps (src/Traps.cs)",
            "HookOwners: a doubled key keeps the first owner and is noted with both (" + string.Join("; ", ot.Duplicates.ToArray()) + ")");
        Check(HookOwners.Patches["PitTickPrefix"] == FeatureSwitches.PitHost && HookOwners.Patches.From("PitTickPrefix") == "src/Pitwire.cs" && HookOwners.Patches.From("RunPrefix") == "src/Hookcheck.cs",
            "HookOwners: a part's entries (OwnerPart in src/Pitwire.cs) are in the tables, with where they came from");
        var noOwner = sites.Where(s => s.Kind == HookSite.HookKind && s.Owner == "").Select(s => s.Where + " " + s.Prefix + "/" + s.Postfix).ToList();
        Check(noOwner.Count == 0, "every hook has an owner: a feature switch or core (add new patch names to an OwnerPart beside the feature's rule, or to HookOwners.Patches in src/Hookcheck.cs): " + string.Join("; ", noOwner.ToArray()));
        var owners = sites.Select(s => s.Owner).Where(o => o != "" && o != HookOwners.Core).Distinct().ToList();
        var unknown = owners.Where(o => FeatureSwitches.Find(o) == null).ToList();
        Check(unknown.Count == 0 && owners.Count >= 8, "every owner is a real feature switch (" + string.Join(", ", owners.OrderBy(o => o).ToArray()) + (unknown.Count > 0 ? "; unknown: " + string.Join(", ", unknown.ToArray()) : "") + ")");
        var patches = sites.Where(s => s.Kind == HookSite.PatchKind).Select(s => s.Member).ToList();
        Check(patches.All(p => HookOwners.KnownManualPatches.Contains(p)) && patches.Count == HookOwners.KnownManualPatches.Length,
            "the manual harmony.Patch calls are the known ones (" + string.Join(", ", patches.ToArray()) + "): a new one needs HookOwners.KnownManualPatches and tools/hook-inventory");
        Check(sites.Count(s => s.Kind == HookSite.LookupKind) >= 40, "the reflection lookups by name are found (" + sites.Count(s => s.Kind == HookSite.LookupKind) + ")");

        string[] lists = Directory.Exists(Path.Combine(repo, "hooks")) ? Directory.GetFiles(Path.Combine(repo, "hooks"), "hooks-*.txt") : new string[0];
        Check(lists.Length == 1, "one hook list in hooks/ (" + string.Join(", ", lists.Select(Path.GetFileName).ToArray()) + ")");
        if (lists.Length != 1) return;
        var problems = new List<string>();
        HookManifest m = HookManifest.Parse(File.ReadAllText(lists[0]), problems);
        Check(problems.Count == 0 && m.Format == HookManifest.CurrentFormat && m.Game != "" && m.Mvids.ContainsKey("Assembly-CSharp") && m.Entries.Count > 100,
            "the hook list reads cleanly: format " + m.Format + ", game " + m.Game + ", " + m.Entries.Count + " lines, Assembly-CSharp's build id (" + string.Join("; ", problems.ToArray()) + ")");
        var srcs = new HashSet<string>(m.Entries.Select(e => e.Src).Concat(m.Skipped.Select(k => k.Key)));
        var stale = sites.Where(s => !srcs.Contains(s.SourceKey)).Select(s => s.Where + " " + s.SourceKey).Distinct().ToList();
        Check(stale.Count == 0, "the hook list knows every hook and lookup in src/ (else run tools/hook-inventory/run.sh <Managed> " + m.Game + "): " + string.Join("; ", stale.Take(8).ToArray()));
        var gone = m.Entries.Where(e => e.Kind != "A" && !sites.Any(s => s.SourceKey == e.Src)).Select(e => e.Src).ToList();
        Check(gone.Count == 0, "and nothing the source no longer has: " + string.Join("; ", gone.Take(8).ToArray()));
        var badOwner = m.Entries.Where(e => e.Owner != HookOwners.Core && FeatureSwitches.Find(e.Owner) == null).Select(e => e.Owner + " " + e.Key).ToList();
        Check(badOwner.Count == 0 && m.Entries.Where(e => e.Kind == "H").All(e => e.Sig != "-" || e.Quiet), "each line's owner is core or a switch; every non-quiet hook is in the list's game " + string.Join("; ", badOwner.ToArray()));
        Check(m.Entries.Count(e => e.Kind == "A") > 0 && m.Entries.Where(e => e.Kind == "A").All(e => e.Owner == "autonomy" && e.Quiet), "the autonomy loop's rule overrides are listed (quiet, owner autonomy)");
        // #263: a joined copy's world-map reveal rolls are skipped whatever "mappawn" says: the hook is core, in the local-rolls group, and listed
        var reveal = hooks.Where(s => s.Prefix == "LocalMapRevealPrefix").ToList();
        var revealLine = m.Entries.FirstOrDefault(e => e.Kind == "H" && e.Key == "Kingmaker.Controllers.GlobalMap.LocationRevealController::Tick()");
        Check(reveal.Count == 1 && reveal[0].Owner == HookOwners.Core && revealLine != null && revealLine.Owner == HookOwners.Core && !revealLine.Quiet,
            "#263: LocationRevealController.Tick() is hooked once by LocalMapRevealPrefix, owned by core (not mappawn), not quiet (" + reveal.Count + ", " + (revealLine != null ? revealLine.Owner : "not in the list") + ")");
    }

    static Type Find(string asm, string name)
    {
        Type t = typeof(HookcheckTest).Assembly.GetType(name, false);
        return t != null && t.Assembly.GetName().Name == asm ? t : null;
    }
    static string Asm { get { return typeof(HookcheckTest).Assembly.GetName().Name; } }

    static HookManifest FakeManifest()
    {
        var m = new HookManifest { Game = "2.1.7b" };
        Type door = typeof(HookcheckFake.Door);
        m.Entries.Add(Src(HookFingerprint.Describe("H", "turns", door, "Open", "method", "System.Int32"), "open door"));
        m.Entries.Add(Src(HookFingerprint.Describe("H", HookOwners.Core, door, "Close", "method", ""), "close door"));
        m.Entries.Add(Src(HookFingerprint.Describe("H", "traps", door, "Creak", "method", "System.String"), "creak"));
        m.Entries.Add(Src(HookFingerprint.Describe("H", "stash", door, "Count", "method", "System.Collections.Generic.List`1<HookcheckFake.Door>"), "count"));
        m.Entries.Add(Src(HookFingerprint.Describe("H", "floors", typeof(HookcheckFake.Gate), "Close", "method", ""), "gate close (inherited)"));
        m.Entries.Add(HookFingerprint.Describe("R", "repair", door, "_force", "field", null));
        m.Entries.Add(HookFingerprint.Describe("R", "portraits", door, "Name", "property", null));
        m.Entries.Add(HookFingerprint.Describe("R", "kingdom", typeof(HookcheckFake.OtherDoor), "Shut", "method", null));
        m.Entries.Add(new HookEntry { Kind = "R", Owner = HookOwners.Core, Type = "HookcheckFake.Door", Asm = Asm, Member = "Door", MemberKind = "type", Sig = "exists", Key = "HookcheckFake.Door" });
        m.Mvids[Asm] = "made-elsewhere";
        return m;
    }
    static HookEntry Src(HookEntry e, string label) { e.Label = label; e.Src = "test " + label; return e; }

    static HookReport RunFake(HookManifest m, bool sameBuild = false, string live = "2.1.7b")
    {
        return HookcheckRules.Run(HookManifest.Parse(m.ToText()), Find, a => sameBuild ? "made-elsewhere" : typeof(HookcheckTest).Assembly.ManifestModule.ModuleVersionId.ToString(), live);
    }

    static void Fingerprints()
    {
        var door = typeof(HookcheckFake.Door);
        List<System.Reflection.MethodInfo> same;
        var open = HookFingerprint.FindMethod(door, "Open", "System.Int32", out same);
        var knock = HookFingerprint.FindMethod(door, "Knock", "System.Int32", out same);
        var other = HookFingerprint.FindMethod(typeof(HookcheckFake.OtherDoor), "Knock", "System.Int32", out same);
        var shut = HookFingerprint.FindMethod(typeof(HookcheckFake.OtherDoor), "Shut", "System.Int32", out same);
        int len;
        Check(knock != null && other != null && HookFingerprint.IlHash(knock, out len) == HookFingerprint.IlHash(other, out len) && len > 0 && HookFingerprint.NormalizedIl(knock).Contains("\"soft\""),
            "the same body in two classes hashes the same (tokens are written as names, not numbers)");
        Check(HookFingerprint.IlHash(open, out len) != HookFingerprint.IlHash(shut, out len), "a different body hashes differently");
        Check(HookFingerprint.NormalizedIl(open).Contains("HookcheckFake.Door::_force") && HookFingerprint.NormalizedIl(HookFingerprint.FindMethod(door, "Count", "System.Collections.Generic.List`1<HookcheckFake.Door>", out same)).Contains("System.Linq.Enumerable::Count<HookcheckFake.Door>"),
            "the normalized IL names fields and generic method calls");
        HookFingerprint.FindMethod(door, "Open", null, out same);
        Check(same.Count == 2 && HookFingerprint.FindMethod(door, "Open", null, out same) == null, "a lookup by name of an overloaded method finds none (as GetMethod by name throws)");
        Check(HookFingerprint.FindMethod(typeof(HookcheckFake.Gate), "Close", "", out same) != null, "an inherited method is found on the base type, as AccessTools.Method does");
        Check(HookFingerprint.MethodSig(open) == "static=0 | vis=public | ret=System.Boolean | params=System.Int32 force", "the signature names return type and parameter names (" + HookFingerprint.MethodSig(open) + ")");
        Check(HookFingerprint.TypeName(typeof(Dictionary<string, List<int?>>)) == "System.Collections.Generic.Dictionary`2<System.String,System.Collections.Generic.List`1<System.Nullable`1<System.Int32>>>",
            "type names carry no assembly versions (" + HookFingerprint.TypeName(typeof(Dictionary<string, List<int?>>)) + ")");

        HookManifest m = FakeManifest();
        string text = m.ToText();
        HookManifest back = HookManifest.Parse(text);
        Check(back.ToText() == text && back.Entries.Count == m.Entries.Count && back.Entries[3].Params == m.Entries[3].Params && back.Entries[5].Params == null && back.Mvids[Asm] == "made-elsewhere",
            "the list's text reads back the same");
        HookReport r = RunFake(m);
        Check(r.State == "same" && r.Results.All(x => x.Verdict == HookcheckRules.Same) && r.Hooks == 5 && r.HooksSame == 5 && r.Lookups == 4 && !r.VersionDiffers && !r.SameBuild,
            "unchanged members are all 'same' (" + string.Join("; ", r.Results.Where(x => x.Verdict != 0).Select(x => x.Entry.Key + " " + x.Word + " " + x.Detail).ToArray()) + ")");
        Check(r.WindowLine == "Game build matches: 5 of 5 hooks, 4 of 4 lookups (2.1.7b)", "the window line: " + r.WindowLine);
        Check(r.Facts()["hc.state"] == "same" && r.Facts()["hc.made"] == "2.1.7b" && r.Facts()["hc.off"] == "" && r.BotText().Contains("all same"), "facts and the bot's text");
    }

    static void Decisions()
    {
        HookManifest m = FakeManifest();
        m.Entries[0].Il = "0000000000000000";                                    // turns: changed inside
        m.Entries[2].Sig = m.Entries[2].Sig.Replace("sound", "noise");           // traps: a parameter renamed
        m.Entries[3].Member = "CountAll";                                       // stash: gone
        m.Entries[4].Type = "HookcheckFake.Hatch";                              // floors: the type gone
        m.Entries[5].Sig = m.Entries[5].Sig.Replace("vis=nonpublic", "vis=public"); // repair: a field made public (GetField with NonPublic finds nothing)
        m.Entries[7].Type = "HookcheckFake.Door"; m.Entries[7].Member = "Open"; // kingdom: a lookup by name that is now overloaded
        HookReport r = RunFake(m);
        Func<int, int> V = i => r.Results[i].Verdict;
        Check(V(0) == HookcheckRules.IlChanged && V(2) == HookcheckRules.SigChanged && V(3) == HookcheckRules.Missing && V(4) == HookcheckRules.Missing && V(5) == HookcheckRules.SigChanged && V(7) == HookcheckRules.SigChanged,
            "verdicts: IL changed, parameter renamed, method gone, type gone, field visibility, now overloaded (" + string.Join(", ", r.Results.Select(x => x.Word).ToArray()) + ")");
        Check(r.Results[3].Detail.Contains("CountAll not found") && r.Results[7].Detail.Contains("2 overloads") && r.Results[2].Detail.Contains("noise") && r.Results[2].Detail.Contains("sound"), "the details say what changed (" + r.Results[2].Detail + ")");
        Check(!r.FeaturesOff.ContainsKey("turns") && r.Warnings.Count == 1 && r.FeaturesOff.Keys.OrderBy(k => k).SequenceEqual(new[] { "floors", "kingdom", "repair", "stash", "traps" }),
            "IL changed is a warning (kept on); missing and changed signatures switch their feature off (" + string.Join(", ", r.FeaturesOff.Keys.ToArray()) + ")");
        Check(r.State == "off" && r.WindowLine.StartsWith("Game changed: 5 features off (floors, kingdom, repair, stash, traps) - see log"), "window: " + r.WindowLine);
        Check(r.LogLines().Any(l => l.StartsWith("Co-op: game build check: feature traps switched off for this run: the game changed: hook creak")) && r.LogLines().Any(l => l.Contains("changed inside, kept on: hook open door")),
            "one log line per finding");
        Check(r.SkipReason("x", "traps") != null && r.SkipReason("x", "turns") == null && r.SkipReason("x", HookOwners.Core) == null, "Main's Hook() skips the hooks of a feature that is off, never a core one");

        m = FakeManifest(); m.Entries[1].Member = "Slam";   // core: gone
        r = RunFake(m);
        Check(r.State == "core" && r.CoreProblems.Count == 1 && r.FeaturesOff.Count == 0 && r.WindowLine.StartsWith("Game changed: 1 core hook changed, co-op may misbehave"), "a core hook gone cannot be switched off: loud (" + r.WindowLine + ")");
        m = FakeManifest(); m.Entries[0].Member = "Swing"; m.Entries[0].Quiet = true;
        r = RunFake(m);
        Check(r.State == "il" && r.FeaturesOff.Count == 0 && r.Warnings.Count == 1, "a quiet (optional) hook gone is only a warning");
        m = FakeManifest(); m.Entries[0].Member = "Swing"; m.Entries[0].Sig = "-"; m.Entries[0].Il = "-";
        r = RunFake(m);
        Check(r.State == "same" && r.Results[0].Detail == "not in either game", "a member the list's game did not have either is the same");
        m = FakeManifest(); m.Entries[0].Sig = "-";
        r = RunFake(m);
        Check(r.Results[0].Verdict == HookcheckRules.IlChanged && r.Results[0].Detail.Contains("now present"), "a member that appeared is noticed, kept on");

        m = FakeManifest(); m.Entries[3].Member = "CountAll"; m.Entries[0].Il = "0";
        r = RunFake(m, true);
        Check(r.SameBuild && r.State == "same" && r.FeaturesOff.Count == 0 && r.OwnFaults.Count == 2 && r.LogLines().Any(l => l.Contains("the check's own mistake")),
            "same game files as the list's: a difference is the check's own mistake, nothing is switched off (" + r.OwnFaults.Count + ")");
        r = RunFake(FakeManifest(), false, "2.1.8");
        Check(r.VersionDiffers && r.State == "same" && r.WindowLine.Contains("game 2.1.8, made for 2.1.7b") && r.LogLines().Any(l => l.Contains("this game says it is version 2.1.8; the mod's hook list was made from 2.1.7b")),
            "a different game version is said plainly (" + r.WindowLine + ")");
        Check(HookcheckRules.SameVersion("2.1.7b", " 2.1.7B ") && !HookcheckRules.SameVersion("2.1.7b", "2.1.7c"), "versions compare as text, case and spaces ignored");

        HookReport none = HookcheckRules.Failed("no hook list in this build of the mod");
        Check(none.State == "none" && none.WindowLine == "Game build check: no hook list in this build of the mod" && none.SkipReason("k", "turns") == null && none.Facts()["hc.state"] == "none", "no list: nothing is switched off, the window says so");
        Check(none.NoteFailed("turns", "turn start", "Parameter \"unit\" not found") && !none.NoteFailed("turns", "again", "x") && !none.NoteFailed(HookOwners.Core, "orders", "x") && none.State == "off"
            && none.SkipReason("k", "turns") != null && none.WindowLine.Contains("1 feature off (turns)"), "a feature hook that could not be installed takes its feature off (" + none.WindowLine + ")");
        r = RunFake(FakeManifest());
        r.NoteInstalled("HookcheckFake.Door::Open(System.Int32)", "open door"); r.NoteInstalled("HookcheckFake.Door::Kick()", "kick");
        Check(r.NotListed.Count == 1 && r.NotListed[0].StartsWith("kick") && r.LogLines().Any(l => l.Contains("hook not in the list")), "a hook installed that the list does not have is noted (the list is older than the mod)");
        r.NoteFailed("stash", "count", "Harmony said no");
        Check(r.State == "off" && r.WindowLine.StartsWith("Game build matches the list, but 1 feature off: a hook could not be installed (stash)"), "an install failure on a matching game is worded as such (" + r.WindowLine + ")");
    }

    static void Switches()
    {
        FeatureSwitches.FilePath = null; FeatureSwitches.SetAll(true); FeatureSwitches.ClearBlocks();
        string folder = TestTemp.New("hookcheck");
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "switches.txt");
        FeatureSwitches.Load(file);
        var seen = new List<string>();
        Action<string, bool> listen = (n, on) => seen.Add(n + "=" + (on ? "on" : "off"));
        FeatureSwitches.Changed += listen;
        try
        {
            Check(FeatureSwitches.Block("turns", "the game changed: hook x") && !FeatureSwitches.On("turns") && seen.SequenceEqual(new[] { "turns=off" }) && !File.Exists(file),
                "a block switches the part off for this run, says so once (Changed), and writes nothing");
            Check(!FeatureSwitches.Block("turns", "again") && seen.Count == 1 && FeatureSwitches.BlockedReason("turns") == "the game changed: hook x", "a second block changes nothing");
            Check(FeatureSwitches.Find("turns").On && FeatureSwitches.OffCount == 1 && FeatureSwitches.OffNames().SequenceEqual(new[] { "turns" }) && FeatureSwitches.UserOffNames().Count == 0,
                "the player's own choice is kept (on); counted as off; not among the player's own off switches");
            Check(FeatureSwitches.Summary().Contains("off for this run because the game changed: turns") && FeatureSwitches.List().Contains("turns=off(game)"), "summary and list name it (" + FeatureSwitches.Summary() + ")");
            Check(!FeatureSwitches.Set("turns", true) && !FeatureSwitches.On("turns"), "switching it on is refused for this run");
            var s = new Session(new FakeGame("hc-sw"));
            Check(s.SetFeature("turns", true, "test").StartsWith("fail: feature turns is off for this run: the game changed"), "the window's and the bot's switch say why");
            Check(TestBot.PhaseAction("feature-expect turns off".Split(' '), s).StartsWith("ok: feature turns is off for this run") && TestBot.PhaseAction("feature-expect turns on".Split(' '), s).StartsWith("fail"),
                "bot: feature-expect goes by what the mod does (a blocked part is off)");
            FeatureSwitches.SetAll(false); FeatureSwitches.SetAll(true);
            Check(!FeatureSwitches.On("turns") && FeatureSwitches.On("glide") && !seen.Contains("turns=on"), "safe mode and All on leave it off, without announcing it on");
            Check(File.ReadAllText(file).Contains("turns=on"), "switches.txt keeps the player's own choice for the next run");
            FeatureSwitches.Set("traps", false); FeatureSwitches.Block("traps", "gone"); seen.Clear();
            Check(!seen.Any(), "blocking a part the player had off announces nothing");
            FeatureSwitches.ClearBlocks();
            Check(FeatureSwitches.On("turns") && !FeatureSwitches.On("traps") && seen.SequenceEqual(new[] { "turns=on" }) && FeatureSwitches.BlockedNames().Count == 0, "lifting the blocks restores the player's choices");

            // issue #66: an opt-in switch (rng) can be blocked as well; the reports and ClearBlocks must cover it
            FeatureSwitches.Set(FeatureSwitches.Rng, true); seen.Clear();
            Check(FeatureSwitches.Block(FeatureSwitches.Rng, "RngDicePrefix: method changed") && !FeatureSwitches.On(FeatureSwitches.Rng) && seen.SequenceEqual(new[] { "rng=off" }), "an opt-in switch that is on can be blocked: off for this run, announced once");
            Check(FeatureSwitches.BlockedNames().Contains(FeatureSwitches.Rng), "a blocked opt-in switch is listed as blocked (" + string.Join(", ", FeatureSwitches.BlockedNames().ToArray()) + ")");
            Check(!FeatureSwitches.OptInOnNames().Contains(FeatureSwitches.Rng) && !FeatureSwitches.Summary().Contains("diagnostics on: rng") && FeatureSwitches.Summary().Contains("off for this run because the game changed: rng"),
                "the summary does not call a blocked opt-in on, and names it as off for this run (" + FeatureSwitches.Summary() + ")");
            seen.Clear();
            FeatureSwitches.ClearBlocks();
            Check(FeatureSwitches.BlockedReason(FeatureSwitches.Rng) == null && FeatureSwitches.On(FeatureSwitches.Rng) && seen.SequenceEqual(new[] { "rng=on" }) && FeatureSwitches.BlockedNames().Count == 0,
                "ClearBlocks lifts the opt-in block too: rng is on again, announced once");
            FeatureSwitches.Set(FeatureSwitches.Rng, false);
        }
        finally { FeatureSwitches.Changed -= listen; FeatureSwitches.ClearBlocks(); FeatureSwitches.FilePath = null; FeatureSwitches.SetAll(true); FeatureSwitches.ResetToDefaults(); try { Directory.Delete(folder, true); } catch (Exception) { } }
    }

    static Dictionary<string, string> Facts(HookReport r, string build)
    {
        var f = new Dictionary<string, string> {
            { "mod", "0.6.3" }, { "build", "abc12345" }, { "protocol", Protocol.Version.ToString() }, { "umm", "0.33.3" }, { "lang", "enGB" }, { "tb", "off" }, { "autoend", "on" },
            { "dlc", "" }, { "dlcwhy", "Tieflings: off: not owned" }, { "hooks.installed", "89" }, { "hooks.wanted", "89" }, { "steamok", "1" }, { "steam", "signed in" }, { "botfile", "" }, { "lag", "" },
            { "savefolder", "" }, { "diskmb", "50000" }, { "os", "mac" } };
        foreach (var kv in r.Facts()) f[kv.Key] = kv.Value;
        f["hc.build"] = build;
        return f;
    }

    static void Precheck()
    {
        HookReport good = RunFake(FakeManifest());
        HookManifest changed = FakeManifest(); changed.Entries[2].Member = "Groan";
        HookReport bad = RunFake(changed, false, "2.1.8");
        var lines = PrecheckRules.Local(Facts(good, "3e9e31ac"), false);
        Check(lines.Any(l => l.Mark == PrecheckLine.Fine && l.Text == good.WindowLine) && PrecheckRules.Summary(lines) == "Ready", "a matching game is an OK line and stays Ready");
        lines = PrecheckRules.Local(Facts(bad, "77777777"), false);
        string sum = PrecheckRules.Summary(lines);
        Check(lines.Any(l => l.Mark == PrecheckLine.Fix && l.Text.StartsWith("Game changed: 1 feature off (traps)")) && sum.Contains("game changed: off traps") && lines.Any(l => l.Mark == PrecheckLine.Note && l.Text == "Game version 2.1.8; the mod was made for 2.1.7b"),
            "a changed game is a line to fix, and the version difference is said plainly (" + sum + ")");
        Check(PrecheckRules.Local(new Dictionary<string, string>(), false).All(l => !l.Text.StartsWith("Game build")), "no facts from the check: no line (older copies)");
        var cmp = PrecheckRules.Compare(Facts(good, "3e9e31ac"), Facts(good, "3e9e31ac"), "Bob");
        Check(cmp.Any(l => l.Mark == PrecheckLine.Fine && l.Text == "Same game build as Bob (2.1.7b, 3e9e31ac)") && cmp.Any(l => l.Mark == PrecheckLine.Note && l.Text == "Bob's game build check: " + good.WindowLine) && PrecheckRules.Summary(cmp) == "Ready",
            "two matching games: same build, and the other's result is shown");
        cmp = PrecheckRules.Compare(Facts(good, "3e9e31ac"), Facts(bad, "77777777"), "Bob");
        Check(cmp.Any(l => l.Strong && l.Text.StartsWith("IMPORTANT: different game builds: 2.1.7b (3e9e31ac) here, 2.1.8 (77777777) for Bob")), "different game builds: a strong warning");

        foreach (bool lag in new[] { false, true })
        {
            string tag = lag ? "(lag) " : "";
            int port = lag ? 12661 : 12660;
            var hg = new PrecheckFakeGame("hch" + port); var cg = new PrecheckFakeGame("hcc" + port);
            Games.Clear(); Games.Add(hg); Games.Add(cg);
            var sh = new Session(hg); var sc = new Session(cg);
            if (lag) { sh.WrapTransport = t => new LagTransport(t, 0.15, 0.05, 0.0, () => Clock, 61); sc.WrapTransport = t => new LagTransport(t, 0.15, 0.05, 0.0, () => Clock, 62); }
            Dictionary<string, string> hostFacts = Facts(good, "3e9e31ac"), clientFacts = Facts(bad, "77777777");
            if (lag) foreach (var f in new[] { hostFacts }) { f["lag"] = "150 50 0"; f["botfile"] = "1"; }
            hg.Check = new PrecheckExchange(sh, () => Clock) { LocalFacts = () => new Dictionary<string, string>(hostFacts) };
            cg.Check = new PrecheckExchange(sc, () => Clock) { LocalFacts = () => new Dictionary<string, string>(clientFacts) };
            sh.StartHost(port, "H"); sc.Join("127.0.0.1", port, "C"); Fast(25, sh, sc);
            Check(sc.Phase == SessionPhase.InStep, tag + "the client is in step (" + sc.Phase + ")");
            Check(hg.Check.Start(lag), tag + "the host starts a check");
            Fast(4, sh, sc);
            Check(!hg.Check.Running && !cg.Check.Running && hg.Check.Runs == 1 && cg.Check.Runs == 1, tag + "it ran on both copies");
            Check(hg.Check.Summary.StartsWith("Fix: different game builds (2.1.7b 3e9e31ac / 2.1.8 77777777)") && cg.Check.Summary.StartsWith("Fix: different game builds (2.1.8 77777777 / 2.1.7b 3e9e31ac)"),
                tag + "both copies put the different game builds first (host: " + hg.Check.Summary + " | client: " + cg.Check.Summary + ")");
            Check(hg.Check.Lines.Any(l => l.Text == "C's game build check: " + bad.WindowLine) && cg.Check.Lines.Any(l => l.Text == "H's game build check: " + good.WindowLine)
                && hg.Check.Lines.Any(l => l.Mark == PrecheckLine.Fix && l.Text.Contains("C's copy: game changed: off traps")),
                tag + "each copy shows the other's result, and the host lists the client's switched-off feature");
            clientFacts = Facts(good, "3e9e31ac");
            if (lag) { clientFacts["lag"] = "150 50 0"; clientFacts["botfile"] = "1"; }
            Check(cg.Check.Start(lag), tag + "the client starts one");
            Fast(4, sh, sc);
            Check(hg.Check.Summary == "Ready" && cg.Check.Summary == "Ready" && hg.Check.Lines.Any(l => l.Text == "Same game build as C (2.1.7b, 3e9e31ac)"), tag + "matching games: Ready on both (" + hg.Check.Summary + " | " + cg.Check.Summary + ")");
            sh.Stop(); sc.Stop();
        }
        Games.Clear();
    }
}

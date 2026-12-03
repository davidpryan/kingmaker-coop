// The generated lists of the test build: tools/test-files.sh (which files go into test.exe) and Suites (which suites
// run). Both replaced hand-kept lists that every merge had to repair; these checks make a file or suite that drops
// out, or one that runs twice, fail at once. Not part of the mod.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

static class TestfilesTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[testfiles] " + what); if (!ok) failed++; }

    static string Repo()
    {
        string dir = Directory.GetCurrentDirectory();
        for (int i = 0; i < 4 && dir != null; i++) { if (File.Exists(Path.Combine(dir, "tools/test-files.sh")) && Directory.Exists(Path.Combine(dir, "src/Game"))) return dir; dir = Path.GetDirectoryName(dir); }
        return null;
    }

    /// <summary>The script's output lines; null when bash could not run it.</summary>
    static List<string> Script(string repo, string args)
    {
        try
        {
            var psi = new ProcessStartInfo("bash", "tools/test-files.sh" + (args == "" ? "" : " " + args)) { WorkingDirectory = repo, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            using (Process p = Process.Start(psi))
            {
                string o = p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd(); p.WaitForExit();
                if (p.ExitCode != 0) return null;
                return o.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim() != "").ToList();
            }
        }
        catch (Exception) { return null; }
    }

    static string Rel(string repo, string f) { return f.Substring(repo.Length).TrimStart('/', '\\').Replace('\\', '/'); }

    public static int Run()
    {
        failed = 0;
        string repo = Repo();
        if (repo == null) { Console.WriteLine("info [testfiles] not run from the repository folder: the file list is not checked"); }
        else Files(repo);
        SuiteList(repo);
        Console.WriteLine(failed == 0 ? "TESTFILES ALL PASSED" : "TESTFILES " + failed + " FAILED");
        return failed;
    }

    static void Files(string repo)
    {
        List<string> built = Script(repo, ""), excluded = Script(repo, "--excluded");
        if (built == null || excluded == null) { Console.WriteLine("info [testfiles] bash could not run tools/test-files.sh here: the file list is not checked"); return; }
        Check(built.Count > 0 && built.Distinct(StringComparer.Ordinal).Count() == built.Count, "tools/test-files.sh lists files, each once (" + built.Count + ")");
        Check(built.All(f => File.Exists(Path.Combine(repo, f))), "every listed file exists: " + string.Join(", ", built.Where(f => !File.Exists(Path.Combine(repo, f))).ToArray()));
        Check(!built.Any(f => f.StartsWith("src/Game/", StringComparison.Ordinal) || f == "src/Main.cs"), "no game-facing file (src/Game/, src/Main.cs) is in the test build");
        var reasons = excluded.Select(l => { int sp = l.IndexOf(' '); return new KeyValuePair<string, string>(sp < 0 ? l : l.Substring(0, sp), sp < 0 ? "" : l.Substring(sp + 1).Trim()); }).ToList();
        Check(reasons.Count > 0 && reasons.All(r => r.Value != ""), "each file left out has its reason in tools/test-files.sh");
        Check(!reasons.Any(r => built.Contains(r.Key)), "no file is both built and left out");
        // every C# file under src/ and tests/, and the Windows installer's, is either built or left out with a reason
        var all = new List<string>();
        foreach (string dir in new[] { "src", "tests", "tools/windows-installer" })
            if (Directory.Exists(Path.Combine(repo, dir)))
                all.AddRange(Directory.GetFiles(Path.Combine(repo, dir), "*.cs", SearchOption.AllDirectories).Select(f => Rel(repo, f)));
        Func<string, bool> covered = f => built.Contains(f) || reasons.Any(r => r.Key == f || (r.Key.EndsWith("/", StringComparison.Ordinal) && f.StartsWith(r.Key, StringComparison.Ordinal)));
        List<string> lost = all.Where(f => !covered(f)).OrderBy(f => f, StringComparer.Ordinal).ToList();
        Check(lost.Count == 0, "every .cs file under src/ and tests/ is in the test build or left out with a reason in tools/test-files.sh (a test file must be named *Test.cs): "
            + (lost.Count == 0 ? "all " + all.Count + " covered" : string.Join(", ", lost.ToArray())));
        // every built tests/*Test.cs has its suite class (LoopbackTest.cs is the runner and holds several)
        var suites = new HashSet<string>(Suites.Discover().Select(t => t.Name), StringComparer.Ordinal);
        List<string> noSuite = built.Where(f => f.StartsWith("tests/", StringComparison.Ordinal) && f != "tests/LoopbackTest.cs")
            .Select(f => Path.GetFileNameWithoutExtension(f)).Where(n => !suites.Contains(n)).ToList();
        Check(noSuite.Count == 0, "every tests/<Name>Test.cs has a suite class <Name>Test with public static int Run(): " + string.Join(", ", noSuite.ToArray()));
        // a suite that is also called by name from another one would run twice
        var rx = new Regex(@"\b([A-Za-z0-9_]+Test)\.Run\s*\(\s*\)");
        var twice = new List<string>();
        foreach (string f in built.Where(f => f.StartsWith("tests/", StringComparison.Ordinal)))
            foreach (Match m in rx.Matches(File.ReadAllText(Path.Combine(repo, f))))
                if (suites.Contains(m.Groups[1].Value)) twice.Add(m.Groups[1].Value + " in " + f);
        Check(twice.Count == 0, "no suite is also run by name from another one (it would run twice; make that Run internal, as JoinSaveTest's): " + string.Join(", ", twice.ToArray()));
    }

    static void SuiteList(string repo)
    {
        List<Type> order = Suites.Discover();
        List<string> names = order.Select(t => t.Name).ToList();
        Check(names.Distinct(StringComparer.Ordinal).Count() == names.Count, "each suite is found once (" + names.Count + ")");
        // 106 suites were on the hand-kept line when discovery replaced it (2026-12-02); fewer means some were lost
        Check(names.Count >= 106, "at least the 106 suites of the hand-kept line are found (" + names.Count + ")");
        Check(Suites.First.All(n => names.Contains(n)) && names.Take(Suites.First.Length).SequenceEqual(Suites.First), "the early suites run first, in their order: " + string.Join(", ", names.Take(Suites.First.Length).ToArray()));
        List<string> rest = names.Skip(Suites.First.Length).ToList();
        Check(rest.SequenceEqual(rest.OrderBy(n => n, StringComparer.Ordinal)), "the other suites run by name");
        Check(!names.Contains("JoinSaveTest") && !names.Contains("LoopbackTest") && names.Contains("RecoverTest") && names.Contains("TestfilesTest"),
            "JoinSaveTest runs inside RecoverTest only, LoopbackTest is the runner, and this suite is found like any other");
    }
}

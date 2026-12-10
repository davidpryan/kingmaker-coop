// Thread "savediff": compares two Kingmaker saves (.zks, a zip of JSON) the way the state check compares live copies:
// each JSON file in both (player.json, party.json, one per area) is parsed, normalized with the same rules
// (StateHashRules.Default(), src/StateHash.cs) and diffed with JSON paths. Game-free: no game files needed beyond the
// two saves. Build and run with tools/savediff/run.sh.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using KingmakerCoop;

static class SaveDiffTool
{
    // Files that differ between any two saves by design: the save's own name, time and picture, statistics, history.
    static readonly HashSet<string> Skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "header.json", "statistic.json" };

    static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--selftest") return Selftest();
        var files = args.Where(a => !a.StartsWith("--")).ToList();
        int max = 20;
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--max") int.TryParse(args[i + 1], out max);
        if (files.Count < 2 || files.Count % 2 != 0)
        {
            Console.WriteLine("usage: mono savediff.exe <host.zks> <other.zks> [<host2.zks> <other2.zks> ...] [--max N] [--places <file>]");
            Console.WriteLine("  exit 0: every JSON file in step after normalizing; 1: differences (listed with their paths); 2: usage or a bad file");
            return 2;
        }
        string placesFile = null;
        for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--places") placesFile = args[i + 1];
        files = files.Where(f => f != placesFile).ToList();
        int differ = 0;
        try
        {
            for (int p = 0; p < files.Count; p += 2) differ += Compare(files[p], files[p + 1], max);
        }
        catch (Exception ex) { Console.WriteLine("savediff: " + ex.GetType().Name + ": " + ex.Message); return 2; }
        if (placesFile != null) WritePlaces(placesFile);
        return differ == 0 ? 0 : 1;
    }

    /// <summary>JSON entries of a save, by name.</summary>
    public static Dictionary<string, string> Entries(string path)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using (ZipArchive z = ZipFile.OpenRead(path))
            foreach (ZipArchiveEntry e in z.Entries)
                if (e.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && !Skip.Contains(e.Name))
                    using (var r = new StreamReader(e.Open(), Encoding.UTF8)) d[e.Name] = r.ReadToEnd();
        return d;
    }

    static readonly List<string> AllDiffs = new List<string>();

    /// <summary>One example per distinct difference (list indexes and 32-hex guids folded), in the place format of tools/runlog (RunlogTest reads it).</summary>
    static void WritePlaces(string file)
    {
        var seen = new Dictionary<string, string>();
        foreach (string d in AllDiffs)
        {
            string key = System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(d, @"\[\d+\]", "[]"), @"\b[0-9a-f]{32}\b", "G");
            key = System.Text.RegularExpressions.Regex.Replace(key, @"(host=|here=|\()[^ )]+", "$1");
            if (!seen.ContainsKey(key)) seen[key] = d;
        }
        var lines = new List<string> { "## Distinct differences between two saves (tools/savediff --places)." };
        lines.AddRange(seen.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Value));
        File.WriteAllLines(file, lines.ToArray());
        Console.WriteLine(seen.Count + " distinct place(s) of " + AllDiffs.Count + " -> " + file);
    }

    static int Compare(string hostPath, string otherPath, int max)
    {
        Dictionary<string, string> a = Entries(hostPath), b = Entries(otherPath);
        StateHashRules rules = StateHashRules.Default();
        Console.WriteLine("== " + Path.GetFileName(hostPath) + " (host) against " + Path.GetFileName(otherPath));
        int differ = 0;
        foreach (string name in a.Keys.Union(b.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(x => Order(x)).ThenBy(x => x, StringComparer.Ordinal))
        {
            string ta, tb;
            bool inA = a.TryGetValue(name, out ta), inB = b.TryGetValue(name, out tb);
            if (!inA || !inB) { Console.WriteLine(name + ": only in " + (inA ? "the host's save" : "the other save")); differ++; continue; }
            if (ta == tb) { Console.WriteLine(name + ": identical"); continue; }
            JNode na = StateHash.Normalize(StateJson.Parse(ta.TrimStart('﻿')), rules), nb = StateHash.Normalize(StateJson.Parse(tb.TrimStart('﻿')), rules);
            List<string> diffs = StateHash.Diff(na, nb, max);
            if (diffs.Count == 0) { Console.WriteLine(name + ": in step after normalizing"); continue; }
            differ++;
            Console.WriteLine(name + ": " + diffs.Count + (diffs.Count >= max ? "+" : "") + " difference(s)");
            foreach (string d in diffs) { Console.WriteLine("  " + d); AllDiffs.Add(d); }
        }
        Console.WriteLine(differ == 0 ? "in step" : differ + " file(s) differ");
        return differ;
    }

    /// <summary>Two small saves made here: one value differs, one only by a dropped key (Position), one file only in one.</summary>
    static int Selftest()
    {
        string dir = Path.Combine(Path.GetTempPath(), "savediff-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Func<string, Dictionary<string, string>, string> zip = (name, files) =>
            {
                string path = Path.Combine(dir, name);
                using (ZipArchive z = ZipFile.Open(path, ZipArchiveMode.Create))
                    foreach (var kv in files)
                        using (var w = new StreamWriter(z.CreateEntry(kv.Key).Open(), new UTF8Encoding(true))) w.Write(kv.Value);
                return path;
            };
            string a = zip("a.zks", new Dictionary<string, string> { { "header.json", "{\"Name\":\"a\"}" }, { "player.json", "{\"Money\":10,\"RealTime\":5}" }, { "party.json", "{\"m_Damage\":0,\"Position\":{\"x\":1}}" } });
            string b = zip("b.zks", new Dictionary<string, string> { { "header.json", "{\"Name\":\"b\"}" }, { "player.json", "{\"Money\":60,\"RealTime\":9}" }, { "party.json", "{\"m_Damage\":0,\"Position\":{\"x\":2}}" }, { "area.json", "{}" } });
            int bad = 0;
            Action<bool, string> check = (ok, what) => { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[savediff] " + what); if (!ok) bad++; };
            check(Entries(a).Count == 2 && !Entries(a).ContainsKey("header.json"), "the header is left out (it names the save)");
            var sw = new StringWriter(); TextWriter was = Console.Out; Console.SetOut(sw);
            int differ; try { differ = Compare(a, b, 20); } finally { Console.SetOut(was); }
            string o = sw.ToString();
            check(differ == 2, "two files differ: player.json by a value, area.json only in one (" + differ + ")");
            check(o.Contains("Money: host=10 here=60") && !o.Contains("RealTime"), "the value is named with its path; RealTime is dropped by the state check's rules");
            check(o.Contains("party.json: in step after normalizing"), "a Position-only difference is in step (dropped like the live check does)");
            check(o.Contains("area.json: only in the other save"), "a file in one save only is named");
            string pf = Path.Combine(dir, "places.txt"); WritePlaces(pf);
            string ptxt = File.ReadAllText(pf);
            check(ptxt.Contains("Money: host=10 here=60"), "--places writes the difference in the place format");
            Console.WriteLine(bad == 0 ? "SAVEDIFF SELFTEST PASSED" : "SAVEDIFF SELFTEST " + bad + " FAILED");
            return bad == 0 ? 0 : 1;
        }
        finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
    }

    static int Order(string name) { return name == "player.json" ? 0 : name == "party.json" ? 1 : 2; }
}

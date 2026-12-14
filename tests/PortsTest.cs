// The suites' TCP ports and the shards of tools/test-quiet.sh --par (cloud-check, 2026-12-14): each shard runs with
// COOP_TEST_PORT_OFFSET = base + SHARD_PORT_STEP * i. With a step of 1000, ZonesyncTest's 13411 in one shard was
// KingdomTest's 12411 in the next: the joined copy found another suite's host and ZonesyncTest's Flow failed three
// checks ("runs the host's three events in order ()") in every 4-shard run where the two overlapped, and passed alone.
// A step wider than the whole span of the suites' ports cannot put two of them on one port. Game-free; reads sources.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

static class PortsTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[ports] " + what); if (!ok) failed++; }

    static string RepoRoot()
    {
        string dir = Directory.GetCurrentDirectory();
        for (int i = 0; i < 4 && dir != null; i++) { if (File.Exists(Path.Combine(dir, "tools/test-quiet.sh")) && Directory.Exists(Path.Combine(dir, "tests"))) return dir; dir = Path.GetDirectoryName(dir); }
        return null;
    }

    // a line that names a port: the word port, a host or join on loopback, a listen or connect, or a call with one
    // five-digit argument (Flow(13411), Making(13700): the suites' own "port" parameters)
    static readonly Regex Named = new Regex(@"port|StartHost|Join\(""127|Listen\(|Connect\(|\b\w+\(1\d{4}\)", RegexOptions.IgnoreCase);
    // five-digit numbers that are not ports: milliseconds and timeouts, experience figures, RNG seeds
    static readonly Regex NotPort = new Regex(@"\b(Ms|Line|FromSeed|Wanted|TryParse|WaitIdle|Wait|Sleep)\(\s*1\d{4}\s*[),]");
    static readonly Regex Number = new Regex(@"\b1\d{4}\b");

    public static int Run()
    {
        failed = 0;
        string root = RepoRoot();
        if (root == null) { Check(true, "no repository folder here (test.exe run elsewhere): nothing to read"); return 0; }
        string quiet = File.ReadAllText(Path.Combine(root, "tools/test-quiet.sh"));
        Match m = Regex.Match(quiet, @"^\s*SHARD_PORT_STEP=(\d+)", RegexOptions.Multiline);
        int step = m.Success ? int.Parse(m.Groups[1].Value) : 0;
        Check(step > 0 && quiet.Contains("SHARD_PORT_STEP * i"), "test-quiet.sh sets SHARD_PORT_STEP and spaces the shards' port offsets by it (" + step + ")");

        var ports = new SortedDictionary<int, string>();
        foreach (string f in Directory.GetFiles(Path.Combine(root, "tests"), "*.cs").OrderBy(x => x, StringComparer.Ordinal))
            foreach (string raw in File.ReadAllLines(f))
            {
                string line = NotPort.Replace(raw, "");
                if (!Named.IsMatch(line)) continue;
                foreach (Match n in Number.Matches(line))
                {
                    int p = int.Parse(n.Value);
                    if (!ports.ContainsKey(p)) ports[p] = Path.GetFileName(f);
                }
            }
        Check(ports.Count > 50, "the suites' TCP ports are found in tests/*.cs (" + ports.Count + ")");
        if (ports.Count == 0 || step == 0) return failed;
        int lo = ports.Keys.First(), hi = ports.Keys.Last();
        Check(hi - lo < step,
            "every suite port lies within one shard step, so two shards never meet on a port: " + lo + " (" + ports[lo] + ") .. " + hi + " (" + ports[hi] + "), span " + (hi - lo) + ", step " + step
            + (hi - lo < step ? "" : ": pick a port inside the span, or widen SHARD_PORT_STEP (offsets must stay below 20000, Transport.TestPortOffset)"));
        Check(step * 3 < 20000, "four shards' offsets stay below 20000, the most Transport.TestPortOffset takes (" + step * 3 + ")");
        return failed;
    }
}

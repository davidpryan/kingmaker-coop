// Thread "blackbox": reads a session recording (Mods/KingmakerCoop/logs/recordings/rec-*.bbx, also inside "Save my logs")
// and prints a timeline, replays it against the tests' fake game, or compares a host's and a client's recordings.
// Not part of the mod. Build and run with tools/replay/build.sh (mcs and mono).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using KingmakerCoop;

static class ReplayTool
{
    static int Usage()
    {
        Console.WriteLine("usage:");
        Console.WriteLine("  mono replay.exe info <rec.bbx>                      header, problems, records by kind, received while not in a game");
        Console.WriteLine("  mono replay.exe timeline <rec.bbx> [--topic T]... [--from S] [--to S] [--quiet] [--player N] [--kind send,recv,...]");
        Console.WriteLine("  mono replay.exe replay <rec.bbx> [--role host|client] [--step S] [--no-track]");
        Console.WriteLine("  mono replay.exe compare <host.bbx> <client.bbx> [--slow S]");
        Console.WriteLine("A file name stands for every segment of its recording (rec-X.s000.bbx, rec-X.s001.bbx, ...).");
        return 2;
    }

    /// <summary>The replayed copy reports the recorded copy's game, mod, DLC and other-mod lists (header), so a replayed host
    /// does not refuse the recorded players for a version the fake game made up (2026-12-10: every host recording from
    /// the PC was refused, "game version differs (2.1.7b, the host has 2.1.7)", and replayed 1 message of thousands).</summary>
    static void LikeRecorded(ReplayFakeGame game, Recording rec)
    {
        string v;
        if (rec.Header.TryGetValue("game", out v) && v != "") game.GameVersion = v;
        if (rec.Header.TryGetValue("mod", out v) && v != "") game.ModVersion = v;
        if (rec.Header.TryGetValue("dlcs", out v)) game.Dlcs = v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        if (rec.Header.TryGetValue("mods", out v)) game.OtherMods = v.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    static int Main(string[] args)
    {
        if (args.Length < 2) return Usage();
        try
        {
            var opts = new Dictionary<string, List<string>>();
            var files = new List<string>();
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i].StartsWith("--"))
                {
                    string k = args[i].Substring(2);
                    List<string> l; if (!opts.TryGetValue(k, out l)) opts[k] = l = new List<string>();
                    if (k != "quiet" && k != "no-track") { if (i + 1 >= args.Length) return Usage(); l.Add(args[++i]); }
                }
                else files.Add(args[i]);
            }
            Func<string, string> one = k => opts.ContainsKey(k) && opts[k].Count > 0 ? opts[k][0] : null;
            Func<string, double, double> num = (k, d) => one(k) == null ? d : double.Parse(one(k), CultureInfo.InvariantCulture);
            Recording rec = Recording.Load(files[0]);
            foreach (string p in rec.Problems) Console.WriteLine("problem: " + p);
            switch (args[0])
            {
                case "info":
                    Console.WriteLine("header: " + Blackbox.Values(rec.Header, 50));
                    Console.WriteLine(rec.Entries.Count + " records" + (rec.EndsCleanly ? ", ends cleanly" : ", no end record (the game may have stopped)") + ", " + rec.BadRecords + " damaged");
                    foreach (var g in rec.Entries.GroupBy(e => e.Kind)) Console.WriteLine("  " + g.Key + ": " + g.Count());
                    foreach (var g in rec.Entries.Where(e => e.IsMessage).GroupBy(e => e.Kind + " " + BlackboxReplay.KindOf(e.Payload)).OrderByDescending(g => g.Count()).Take(40))
                        Console.WriteLine("  " + g.Key + ": " + g.Count() + " (" + g.Sum(e => (long)e.FullLength) / 1024 + " KB)");
                    foreach (string l in GameTrack.InfoLines(rec)) Console.WriteLine(l);   // #56
                    return 0;
                case "timeline":
                    var f = new TimelineFilter { From = num("from", double.NegativeInfinity), To = num("to", double.PositiveInfinity), Quiet = opts.ContainsKey("quiet") };
                    if (opts.ContainsKey("topic")) f.Topics.AddRange(opts["topic"]);
                    if (one("player") != null) f.Player = int.Parse(one("player"), CultureInfo.InvariantCulture);
                    if (one("kind") != null) f.Kinds = new HashSet<RecKind>(one("kind").Split(',').Select(k => (RecKind)Enum.Parse(typeof(RecKind), k.Trim(), true)));
                    foreach (string l in BlackboxTimeline.Lines(rec, f)) Console.WriteLine(l);
                    return 0;
                case "replay":
                    var game = new ReplayFakeGame("replay");
                    LikeRecorded(game, rec);
                    game.Feed = BlackboxReplay.FeedFor(rec);
                    if (!opts.ContainsKey("no-track")) game.Track = rec.GameTrack();   // #56: the game states the recording saw
                    var res = BlackboxReplay.Run(rec, game, one("role"), game.Feed, s => s.AutoSendSaves = false, num("step", BlackboxReplay.MaxStep), game.Track);
                    Console.Write(res.Report());
                    if (res.ChecksMatching != res.ChecksCompared)
                        for (int i = 0; i < res.ChecksCompared; i++)
                            if (res.RecordedChecks[i] != res.ReplayedChecks[i]) Console.WriteLine("  check #" + (i + 1) + "\n    recorded: " + res.RecordedChecks[i] + "\n    replayed: " + res.ReplayedChecks[i]);
                    foreach (string l in game.Logs.Where(l => l.StartsWith("Co-op") || l.Contains("differs")).Take(60)) Console.WriteLine("  log: " + l);
                    return res.ChecksMatching == res.ChecksCompared ? 0 : 1;
                case "compare":
                    if (files.Count < 2) return Usage();
                    Recording other = Recording.Load(files[1]);
                    foreach (string p in other.Problems) Console.WriteLine("problem (second): " + p);
                    Recording host = rec, client = other;
                    if (rec.Role == "client" && other.Role == "host") { host = other; client = rec; }
                    Console.Write(BlackboxCompare.Run(host, client, num("slow", 1.0)).Report());
                    Console.WriteLine("Host:"); foreach (string l in GameTrack.InfoLines(host)) Console.WriteLine("  " + l);   // #56
                    Console.WriteLine("Client:"); foreach (string l in GameTrack.InfoLines(client)) Console.WriteLine("  " + l);
                    return 0;
                default: return Usage();
            }
        }
        catch (Exception ex) { Console.WriteLine("error: " + ex.Message); return 1; }
    }
}

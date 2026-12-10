// Thread "preflight": every scenario line through the mod's real bot handlers (GameBridge.BotAction), built against the
// real game dlls, with no game running. tools/preflight/run.sh stubs a scratch copy of the dlls first (Kingmaker.Game
// never starts; GameBridge.InGame says yes), so a handler that checks its words before it touches the game answers
// with its own usage line, and one that touches the game throws: that line got past its words, which is all this
// checks. Findings are lines the bot would fail on in any save (PreflightLines.Finding); nothing here says a line
// passes in the game.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using KingmakerCoop;

static class PreflightRunner
{
    static int Main(string[] args)
    {
        bool map = args.Contains("--map");
        var files = new List<string>();
        foreach (string a in args.Where(x => !x.StartsWith("--")))
        {
            if (Directory.Exists(a)) files.AddRange(Directory.GetFiles(a, "*.txt").OrderBy(x => x, StringComparer.Ordinal));
            else if (File.Exists(a)) files.Add(a);
            else { Console.Error.WriteLine("preflight: no file or folder " + a); return 2; }
        }
        if (files.Count == 0) { Console.Error.WriteLine("usage: mono preflight.exe [--map] <scenario.txt|folder> ..."); return 2; }

        var bridge = new GameBridge(s => { });
        Session host = NewSession(bridge, SessionMode.Host), client = NewSession(bridge, SessionMode.Client);
        int steps = 0, reached = 0, answered = 0;
        var findings = new List<string>();
        var handlers = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        foreach (string f in files)
        {
            string name = Path.GetFileNameWithoutExtension(f);
            string[] lines = File.ReadAllLines(f);
            for (int i = 0; i < lines.Length; i++)
            {
                PreflightLines.Step s = PreflightLines.Parse(lines[i]);
                if (s == null) continue;
                steps++;
                string answer = null;
                Session side = s.Role == "H" ? host : client;
                bridge.Session = side;   // some handlers ask the bridge's own session which side this copy is
                try { answer = bridge.BotAction(s.Words, side); answered++; }
                catch (Exception ex)
                {
                    reached++;
                    if (map)
                    {
                        string m = Regex.Matches(ex.StackTrace ?? "", @"KingmakerCoop\.GameBridge\.(\w+)").Cast<Match>().Select(x => x.Groups[1].Value).FirstOrDefault(x => x != "BotAction");
                        SortedSet<string> set; if (!handlers.TryGetValue(s.Words[0], out set)) handlers[s.Words[0]] = set = new SortedSet<string>(StringComparer.Ordinal);
                        set.Add(m ?? "BotAction");
                    }
                    continue;
                }
                string kind = PreflightLines.Finding(s.Words[0], answer);
                if (kind != null) findings.Add(name + ":" + (i + 1) + ": [" + kind + "] " + s.Text + " -> " + answer);
            }
        }
        foreach (string x in findings) Console.WriteLine(x);
        if (map) foreach (var kv in handlers) Console.WriteLine("MAP " + kv.Key + " " + string.Join(",", kv.Value.ToArray()));
        Console.WriteLine("preflight: " + files.Count + " scenario(s), " + steps + " game step(s): " + reached + " reached the game, " + answered + " answered without it, "
            + findings.Count + " finding(s)" + (findings.Count == 0 ? ": ok" : ""));
        return findings.Count == 0 ? 0 : 1;
    }

    static Session NewSession(GameBridge bridge, SessionMode mode)
    {
        var s = new Session(bridge);
        typeof(Session).GetProperty("Mode").SetValue(s, mode, null);
        if (mode == SessionMode.Client)
        {
            var f = typeof(Session).GetField("_welcomed", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (f != null) f.SetValue(s, true);
        }
        return s;
    }
}

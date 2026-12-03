using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using KingmakerCoop;

/// <summary>#430 step 0: whole-save asks counted by cause, with the last request sent before them (src/Saveasks.cs).
/// No network, no game; the story-check path is covered in LoopbackTest.</summary>
static class SaveasksTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[saveasks] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Counting(); Recent(); Keys(); Wiring(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "SAVEASKS PASSED" : "SAVEASKS: " + failed + " FAILED");
        return failed;
    }

    static void Counting() {
        var s = new Saveasks();
        Check(s.Total == 0 && s.Summary() == "none", "nothing counted at first");
        s.Record(Saveasks.StoryCause(new[] { "story.party", "story.levels", "story.party" }), 1);
        s.Record("story:story.levels+story.party", 2);
        s.Record("levelup-refused", 3);
        Check(s.Total == 3, "every ask is counted");
        Check(s.Summary() == "story:story.levels+story.party=2, levelup-refused=1", "counts by cause, most first, story keys sorted and deduplicated (" + s.Summary() + ")");
        for (int i = 0; i < Saveasks.MaxCauses + 5; i++) s.Record("cause" + i, 4);
        Check(s.Counts().Count <= Saveasks.MaxCauses + 1 && s.Counts().Any(kv => kv.Key == "other"), "the table is capped; the rest count as 'other'");
        s.Clear();
        Check(s.Total == 0 && s.Counts().Count == 0, "Clear empties it");
    }

    static void Recent() {
        var s = new Saveasks();
        s.NoteRequest("players.party", 100);
        s.NoteRequest("clog.batch", 101);   // a state report, not a request
        string line = s.Record("story:story.party", 105);
        Check(line.Contains("players.party") && line.Contains("5.0 s before"), "the last request within 10 s is named in the line (" + line + ")");
        line = s.Record("story:story.party", 111);
        Check(line.Contains("no request sent"), "a request older than 10 s is not named (" + line + ")");
        s.NoteRequest("camp.ask", 120);
        double ago;
        Check(s.RecentRequest(121, out ago) == "camp.ask", "any '.ask' topic is a request");
        Check(Saveasks.IsRequest("levelup") && Saveasks.IsRequest("item.use") && !Saveasks.IsRequest("levelup.done") && !Saveasks.IsRequest("mirror.state") && !Saveasks.IsRequest(null),
            "requests are the player's actions, not answers or reports");
    }

    static void Keys() {
        Check(Saveasks.Key(null) == "other" && Saveasks.Key("  ") == "other", "an empty cause is 'other'");
        Check(Saveasks.Key("Level Up refused!") == "level-up-refused", "a cause becomes a short key without spaces (" + Saveasks.Key("Level Up refused!") + ")");
        Check(Saveasks.Key(new string('a', 200)).Length == Saveasks.MaxCauseLength, "a long cause is cut");
        Check(!Saveasks.Key("a=b;c|d").Contains("=") && !Saveasks.Key("a=b;c|d").Contains(";") && !Saveasks.Key("a=b;c|d").Contains("|"), "a key never holds the metric separators");
    }

    static void Wiring() {
        string root = Directory.GetCurrentDirectory();
        while (root != null && !File.Exists(Path.Combine(root, "AGENTS.md"))) root = Path.GetDirectoryName(root);
        if (root == null) { Check(false, "no repository folder (AGENTS.md) above the current folder"); return; }
        var sw = FeatureSwitches.Find(FeatureSwitches.SaveAsks);
        Check(sw != null && !sw.OptIn && sw.Side == "client", "'saveasks' is a default-on switch for the joined copy");
        string session = File.ReadAllText(Path.Combine(root, "src/Session.cs"));
        Check(session.Contains("NoteSaveAsk(Saveasks.StoryCause(storyKeys))") && session.Contains("NoteSaveAsk(cause);") && session.Contains("SaveAsks.NoteRequest(topic, _now)"),
            "the session counts both places that send a save ask and remembers the requests it sends");
        Check(File.ReadAllText(Path.Combine(root, "src/TestBot.cs")).Contains("m[\"saveask.\" + kv.Key]"), "the counts go into the bot's metrics");
        // Every save ask from the game part names its cause (the button aside, which is 'button' by default).
        var bare = new List<string>();
        foreach (string f in Directory.GetFiles(Path.Combine(root, "src/Game"), "*.cs"))
            foreach (Match m in Regex.Matches(File.ReadAllText(f), @"(RequestResync|SendResync)\(([^)]*)\)"))
                if (!m.Groups[2].Value.Contains("\"") && !m.Groups[2].Value.Contains("true")) bare.Add(Path.GetFileName(f) + ": " + m.Value);
        Check(bare.Count == 0, "every automatic save ask in the game part names its cause" + (bare.Count > 0 ? "; not: " + string.Join("; ", bare.ToArray()) : ""));
    }
}

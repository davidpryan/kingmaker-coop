using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using KingmakerCoop;

/// <summary>Issue #140: the field-trip rules (which enter point a goto-area name means), the field-* scenario files,
/// and those files run through the bot against a stand-in game (found / not found / nothing to fight). TCP port 12911 (range 12910-12919).</summary>
static class FieldtripTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[fieldtrip] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); Files(); Trips(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "FIELDTRIP PASSED" : "FIELDTRIP: " + failed + " FAILED");
        return failed;
    }

    static KeyValuePair<string, string> P(string point, string area) { return new KeyValuePair<string, string>(point, area); }

    static void Rules()
    {
        var points = new List<KeyValuePair<string, string>> {
            P("Camp_FromMap", "Thorn_River_Camp"), P("Camp_FromCave", "Thorn_River_Camp"), P("Ford_Enter", "ThornFord"),
            P("Sycamore_Up", "OldSycamore_Caves"), P("Sycamore_Map", "OldSycamore"), P("Sycamore_Down", "OldSycamore"), P("Post_Gate", "TradingPost"),
        };
        bool amb; string why;
        Check(Fieldtrip.Norm("Thorn_River Camp-2") == "thornrivercamp2" && Fieldtrip.Norm(null) == "", "names are compared as lower-case letters and digits");
        Check(Fieldtrip.Pick(points, "post_gate", false, out amb, out why) == 6 && !amb, "an exact enter point name is taken, case ignored");
        Check(Fieldtrip.Pick(points, "Ford", false, out amb, out why) == 2, "one partial match (of the enter point's or the area's name) is taken");
        Check(Fieldtrip.Pick(points, "tradingpost", false, out amb, out why) == 6, "an area's name finds its only enter point");
        int i = Fieldtrip.Pick(points, "Thorn", false, out amb, out why);
        Check(i == -1 && amb && why.StartsWith("3 enter points match 'Thorn'") && why.Contains("Ford_Enter (ThornFord)") && why.Contains("Camp_FromMap (Thorn_River_Camp)"), "several partial matches are refused with the list: " + why);
        Check(Fieldtrip.Pick(points, "Thorn", true, out amb, out why) == 2, "'first' takes the area with the shortest name");
        Check(Fieldtrip.Pick(points, "ThornRiver", true, out amb, out why) == 1 && Fieldtrip.Pick(points, "thorn river", true, out amb, out why) == 1, "'ThornRiver' finds Thorn_River_Camp; within an area the first enter point by name");
        Check(Fieldtrip.Pick(points, "Sycamore", true, out amb, out why) == 5, "'Sycamore first' is OldSycamore before OldSycamore_Caves, and its first enter point by name (Sycamore_Down)");
        Check(Fieldtrip.Pick(points, "BanditCamp|ThornRiver|Thorn", true, out amb, out why) == 1, "alternatives are tried in order; the first that matches anything decides");
        i = Fieldtrip.Pick(points, "Troll|Lair", true, out amb, out why);
        Check(i == -1 && !amb && why == "no area enter point named like 'Troll' or 'Lair' (7 enter points known)", "nothing matched: " + why);
        Check(Fieldtrip.Pick(points, "|_|", true, out amb, out why) == -1 && !amb, "a name without letters or digits matches nothing");
        string list = Fieldtrip.List(points, "Sycamore|Troll");
        Check(list == "3 enter point(s) match 'Sycamore': Sycamore_Down (OldSycamore), Sycamore_Map (OldSycamore), Sycamore_Up (OldSycamore_Caves); 0 enter point(s) match 'Troll'", "the list form: " + list);
        var many = Enumerable.Range(0, 14).Select(n => P("E" + n.ToString("00"), "Big")).ToList();
        i = Fieldtrip.Pick(many, "Big", false, out amb, out why);
        Check(i == -1 && amb && why.Contains("E09 (Big), ... and 4 more") && !why.Contains("E10"), "at most 10 names are listed: " + why);
    }

    static string Repo()
    {
        string dir = Directory.GetCurrentDirectory();
        for (int i = 0; i < 4 && dir != null; i++) { if (File.Exists(Path.Combine(dir, "src/Main.cs")) && Directory.Exists(Path.Combine(dir, "src/Game"))) return dir; dir = Path.GetDirectoryName(dir); }
        return null;
    }

    static string[] Steps(string file) { return File.ReadAllLines(file).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#")).ToArray(); }

    static void Files()
    {
        string repo = Repo();
        if (repo == null) { Check(false, "not run from the repository: the scenario files are not looked at"); return; }
        string folder = Path.Combine(repo, "tests/scenarios");
        string[] parts = { "field-vendor", "field-sell", "field-dialog", "field-fight", "field-loot", "field-lootwin", "field-traps", "field-home" };
        foreach (string trip in new[] { "field-camp", "field-cave" })
        {
            string[] s = Steps(Path.Combine(folder, trip + ".txt"));
            Check(s.Length >= 4 && s.All(l => l.StartsWith("include field-")) && s[0] == "include " + trip + "-go" && s[s.Length - 1] == "include field-home"
                && s.All(l => File.Exists(Path.Combine(folder, l.Substring(8) + ".txt"))), trip + " is a list of parts that starts with the way out and ends with the way home (" + string.Join(", ", s.Select(l => l.Substring(8)).ToArray()) + ")");
            string[] go = Steps(Path.Combine(folder, trip + "-go.txt"));
            int list = Array.FindIndex(go, l => l.StartsWith("H goto-area list ")), load = Array.FindIndex(go, l => l.StartsWith("H goto-area ") && !l.StartsWith("H goto-area list "));
            Check(list >= 0 && load > list && go[load].EndsWith(" first try") && go[load].Split(' ').Length == 5 && Array.IndexOf(go, "H need trip") > load && Array.IndexOf(go, "H protect all") > Array.IndexOf(go, "H need trip"),
                trip + "-go prints the matching enter points, then loads leniently (first try), then checks it got there before protecting the party");
        }
        foreach (string part in parts)
        {
            string[] s = Steps(Path.Combine(folder, part + ".txt"));
            Check(s.Length > 1 && s[0] == "H need trip", part + " starts with the guard 'H need trip' (skipped when the trip did not get anywhere)");
        }
        // The trap hunt (find-traps), and the scenarios that begin with the bot's own material (#144, #145).
        string[] hunt = Steps(Path.Combine(folder, "field-trap-hunt.txt"));
        Check(hunt.Length == 9 && Enumerable.Range(0, 3).All(k => hunt[k * 3] == "include field-traps-go" + (k == 0 ? "" : (k + 1).ToString()) && hunt[k * 3 + 1] == "include field-traps" && hunt[k * 3 + 2] == "include field-home"),
            "field-trap-hunt tries three candidate areas in turn: way out, trap steps, way home, each");
        foreach (string go in new[] { "field-traps-go", "field-traps-go2", "field-traps-go3" })
        {
            string[] g = Steps(Path.Combine(folder, go + ".txt"));
            int list = Array.FindIndex(g, l => l.StartsWith("H goto-area list ")), load = Array.FindIndex(g, l => l.StartsWith("H goto-area ") && !l.StartsWith("H goto-area list "));
            int protect = Array.IndexOf(g, "H protect all"), near = Array.FindIndex(g, l => l.StartsWith("H find-traps go "));
            Check(list >= 0 && load > list && g[load].EndsWith(" first try") && Array.IndexOf(g, "H need trip") > load && protect > Array.IndexOf(g, "H need trip") && near > protect
                && Array.IndexOf(g, "C find-traps") > protect && Array.IndexOf(g, "C find-traps") < near && g[g.Length - 1].StartsWith("expect-instep "),
                go + " loads leniently, protects the party, reports the traps on both copies, then goes near one (after the protection) and checks the copies are in step");
            Check(File.ReadAllLines(Path.Combine(folder, go + ".txt")).Any(l => l == "# features: traps"), go + " names the traps switch");
        }
        string[] kingdom = Steps(Path.Combine(folder, "kingdom.txt"));
        string kingdomText = File.ReadAllText(Path.Combine(folder, "kingdom.txt"));
        Check(kingdom.Length > 5 && kingdom[0].StartsWith("H backup-save ") && kingdom[0].Split(' ').Length == 3 && kingdom[1].StartsWith("wait ") && kingdom[2] == "H kingdom-found"
            && Array.FindIndex(kingdom, l => l.StartsWith("H kingdom-bp")) > Array.FindIndex(kingdom, l => l.StartsWith("expect-instep")) && !kingdom.Any(l => l.StartsWith("C kingdom-found") || l.StartsWith("C backup-")),
            "kingdom makes a named backup save on the host first, then founds on the host only, and compares only after the client is in step");
        Check(kingdom.Length > 0 && kingdomText.Contains("H backup-load " + kingdom[0].Split(' ').Last()) && kingdomText.Contains("LAST") && !File.ReadAllText(Path.Combine(folder, "all.txt")).Contains("include kingdom"),
            "kingdom's header says it must be the last scenario of a run and how to go back to the backup it made; it is not part of 'all'");
        string[] cast = Steps(Path.Combine(folder, "castcheck.txt"));
        Check(cast.Length > 6 && cast[0].StartsWith("H pick res ") && cast[1] == "H uses {res} all restore" && cast[2] == "C uses {res} all restore" && Array.LastIndexOf(cast, "C uses {res} all restore") > Array.IndexOf(cast, "C drift-resource {res}") && cast[cast.Length - 1].StartsWith("expect-instep "),
            "castcheck fills the member's ability uses on both copies first and puts the client's back after the deliberate difference");
        Check(Steps(Path.Combine(folder, "copy-scroll.txt"))[0].StartsWith("H give list scroll") && Steps(Path.Combine(folder, "copy-scroll.txt")).Take(5).Contains("H give a4fbba95ffa58144ca7189bc350ed622") && Steps(Path.Combine(folder, "item-use-answers.txt"))[0].StartsWith("H give cheapest potion "),
            "copy-scroll and item-use-answers start by giving the party their scroll and potion on the host");
        string all = File.ReadAllText(Path.Combine(folder, "all.txt"));
        Check(!all.Contains("include field-"), "the field trips are not part of 'all'");
        string[] home = Steps(Path.Combine(folder, "field-home.txt"));
        Check(Array.IndexOf(home, "H protect all off") > 0 && Array.IndexOf(home, "H protect all off") < Array.FindIndex(home, l => l.StartsWith("H goto-area home")) && Array.IndexOf(home, "H trip-spot") > Array.FindIndex(home, l => l.StartsWith("H goto-area home")),
            "field-home takes the protection off before the load home (so the save sent there has none) and puts the party back after it");
    }

    /// <summary>What both copies' stand-in games share: where the party is.</summary>
    sealed class World { public bool AreaExists, Enemies, OnTrip; }

    /// <summary>The bot's game for these runs: answers the field-trip actions the way GameBridge words them; the rest as the fake does.</summary>
    sealed class TripGame : IBotGame
    {
        readonly FakeGame _g; readonly World _w;
        public readonly List<string> Did = new List<string>();
        public TripGame(FakeGame g, World w) { _g = g; _w = w; }
        public bool InGame { get { return _g.InGame; } }
        public bool AtMainMenu { get { return _g.AtMainMenu; } }
        public bool StoryEndedAtMenu { get { return ((IBotGame)_g).StoryEndedAtMenu; } }
        public bool Stuck { get { return _g.Stuck; } }
        public string LoadLatestCoopSave() { return _g.LoadLatestCoopSave(); }
        public void Log(string text) { _g.Log(text); }
        public Dictionary<string, double> Metrics() { return _g.Metrics(); }
        public string BotAction(string[] w, Session session)
        {
            string line = string.Join(" ", w);
            if (w[0] == "mode-check") return "ok: mode Default (active: Default)";   // #279: asked before each scenario, not one of its steps
            Did.Add(line);
            if (w[0] == "goto-area" && w[1] == "list") return "ok: 0 enter point(s) match 'x' (now in Post)";
            if (w[0] == "goto-area" && w[1] == "home") return _w.OnTrip ? "ok: loading Post at Post_Gate (home again; trip-spot next)" : "skip: no trip was made from here";
            if (w[0] == "goto-area") { if (!_w.AreaExists) return "skip: no area enter point named like '" + w[1] + "' (7 enter points known)"; _w.OnTrip = true; return "ok: loading Camp at Camp_FromMap from Post"; }
            if (w[0] == "trip-spot") { _w.OnTrip = false; return "ok: 4 party member(s) back where they stood in Post; the trip is over"; }
            if (w[0] == "need" && w[1] == "trip") return _w.OnTrip ? "ok: on a field trip in Camp (home is Post)" : "skip: not on a field trip (no goto-area got anywhere; the party is in Post)";
            if (w[0] == "need" && w[1] == "enemy") return _w.Enemies ? "ok: 3 living enemies within 120 m" : "skip: no living enemy within 120 m of Main in Camp";
            if (w[0] == "need" && w[1] == "trap") return "skip: no trap within 40 m of Main in Camp";
            if (w[0] == "need") return "ok: someone at 12 m has a conversation to offer";
            if (w[0] == "vendor-stock") return "ok: Merchant on the " + session.Mode.ToString().ToLowerInvariant() + ": 1 kind(s), 2 item(s), fingerprint abc123";
            if (w[0] == "dialog-state") return "ok: cue Cue_0001 here";
            if (w[0] == "objects") return "ok: 12 map objects";
            if (w[0] == "ident") return "ok: items 4 of 5";
            return "ok: did " + line;
        }
    }

    static void Trips()
    {
        string repo = Repo();
        if (repo == null) { Check(false, "not run from the repository: the trip through the scenario files is not run"); return; }
        string folder = TestTemp.New("trip");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(Path.Combine(auto, "scenarios"));
        foreach (string f in Directory.GetFiles(Path.Combine(repo, "tests/scenarios"), "field-*.txt")) File.Copy(f, Path.Combine(auto, "scenarios", Path.GetFileName(f)));
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "701");

        // The result file goes through LogScrub, which learns every player name any session in this process was given; a name
        // learned late by an earlier suite's lingering session (slow CI machines) turned the word "a" into an alias. Not what this suite tests.
        bool savedScrub = LogScrub.Enabled; LogScrub.Reset(); LogScrub.Enabled = false;
        int savedPort = TestBot.Port; float savedSettle = TestBot.ScenarioSettleSeconds;
        TestBot.Port = 12911; TestBot.ScenarioSettleSeconds = 1;
        var world = new World();
        var g1 = new FakeGame("trip-1"); var g2 = new FakeGame("trip-2");
        var t1 = new TripGame(g1, world); var t2 = new TripGame(g2, world);
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        var b1 = new TestBot(folder, null, s1, t1, 701);
        var b2 = new TestBot(folder, null, s2, t2, 702);
        Func<string, string[]> run = text =>
        {
            foreach (string old in Directory.GetFiles(auto, "result-*.txt")) File.Delete(old);
            t1.Did.Clear(); t2.Did.Clear();
            File.WriteAllText(Path.Combine(auto, "run.txt"), text);
            for (double t = 0; t < 900 && Directory.GetFiles(auto, "result-*.txt").Length == 0; t += 0.25) { s1.Update(0.25f); s2.Update(0.25f); b1.Tick(0.25f); b2.Tick(0.25f); TW.Nap(2); }
            string file = Directory.GetFiles(auto, "result-*.txt").FirstOrDefault();
            return file != null ? File.ReadAllLines(file) : new[] { "no result; " + b1.Status + " / " + b2.Status };
        };
        Func<string[], string> scenarios = r => string.Join(" | ", r.Where(l => l.StartsWith("SCENARIO") || l.StartsWith("FAIL")).ToArray());
        try
        {
            // (a) the area is not in this game's data: the way out says so, every part is skipped, nothing is changed
            world.AreaExists = false; world.Enemies = false; world.OnTrip = false;
            string[] r = run("trip-a\ninclude field-camp\n");
            var did = t1.Did.Concat(t2.Did).ToList();
            // (#323: field-sell's two "always ... close-trade force" lines run after the skip too: 2 more passes; run A:
            // field-dialog's end-dialog and two close-trade lines: 3 more; N-PLAYER P2: field-dialog switches dlgspeaker back on: 1 more)
            Check(r[0].Contains("finished: 8 passed, 0 failed") && r.Any(l => l.StartsWith("SCENARIO field-camp-go: 2 passed, 0 failed") && l.Contains("skipped (no area enter point named like"))
                && r.Any(l => l.StartsWith("SCENARIO field-sell: 2 passed, 0 failed") && l.Contains("(not on a field trip"))
                && r.Any(l => l.StartsWith("SCENARIO field-dialog: 4 passed, 0 failed") && l.Contains("(not on a field trip"))
                && r.Any(l => l.StartsWith("SCENARIO field-home: 0 passed, 0 failed") && l.Contains("(not on a field trip")) && !r.Any(l => l.StartsWith("FAIL")),
                "area not found: where and the list pass, the rest of the way out and every part are SKIPped with the reason (" + r[0] + " || " + scenarios(r) + ")");
            Check(!did.Any(d => d.StartsWith("protect") || d.StartsWith("clear-enemies") || d.StartsWith("goto-area home") || d == "buy" || d.StartsWith("attack")), "and no part acted on the game");

            // (b) the area is there but has nobody to fight (and no trap): those parts are skipped, the others and the way home run
            world.AreaExists = true;
            r = run("trip-b\ninclude field-cave\n");
            did = t1.Did.Concat(t2.Did).ToList();
            Check(r[0].Contains("0 failed") && !r.Any(l => l.StartsWith("FAIL")) && r.Any(l => l.StartsWith("SCENARIO field-cave-go:") && l.EndsWith("0 failed"))
                && r.Any(l => l.StartsWith("SCENARIO field-fight: 1 passed, 0 failed") && l.Contains("(no living enemy within 120 m"))
                && r.Any(l => l.StartsWith("SCENARIO field-traps: 6 passed, 0 failed") && l.Contains("(no trap within 40 m"))
                && r.Any(l => l.StartsWith("SCENARIO field-loot:") && l.EndsWith("0 failed")) && r.Any(l => l.StartsWith("SCENARIO field-home:") && l.EndsWith("0 failed")),
                "no enemy and no trap: only the fight part and the trap steps are skipped (" + r[0] + " || " + scenarios(r) + ")");
            Check(t1.Did.Contains("protect all") && t1.Did.Contains("protect all off") && t1.Did.Contains("goto-area home force") && t1.Did.Contains("trip-spot") && !world.OnTrip
                && t1.Did.IndexOf("protect all off") < t1.Did.IndexOf("goto-area home force") && !did.Contains("attack 0") && !did.Any(d => d.StartsWith("trap-fire")) && did.Count(d => d == "part-state") == 2,
                "the host protected the party, took the protection off, went home and put the party back; the fight and trap orders were not given");

            // (c) with enemies: every part of the camp trip runs
            world.Enemies = true;
            r = run("trip-c\ninclude field-camp\n");
            did = t1.Did.Concat(t2.Did).ToList();
            Check(r[0].Contains("0 failed") && !r[0].Contains("skipped") && !r.Any(l => l.StartsWith("FAIL")) && r.Count(l => l.StartsWith("SCENARIO field-")) == 7,
                "everything there: all seven parts of field-camp run with no step failed or skipped, expect-same lines included (" + r[0] + " || " + scenarios(r) + ")");
            Check(t2.Did.Contains("attack 0") && t2.Did.Contains("clog-count lines") && t1.Did.Contains("kill-enemy 2") && t2.Did.Count(d => d == "vendor-stock nearest") == 4 && t1.Did.Contains("vendor-price nearest") && t2.Did.Contains("sell-put") && t1.Did.Contains("talk 1 now"),
                "the fight, combat-log, vendor (nearest), sell-table and conversation steps reached the copies they are meant for");
        }
        finally
        {
            s1.Stop(); s2.Stop();
            TestBot.Port = savedPort; TestBot.ScenarioSettleSeconds = savedSettle;
            LogScrub.Enabled = savedScrub;
            try { Directory.Delete(folder, true); } catch (Exception) { }
        }
    }
}

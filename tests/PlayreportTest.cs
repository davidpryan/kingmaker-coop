// Thread "playreport" (switch "playreport"): playtest problem reports (src/Playreport.cs, src/Game/GameBridge.Playreport.cs).
// Game-free: the rules, the crash marker, the error burst, then a host and three players on RecoverFakeGame over
// PartyHub (no ports): the button on the host and on a player, a desync, an error burst, a lost player, a crash in
// the last run, a copy that does not answer, one that leaves, one whose bundle is too large, messages that are bad
// on purpose, and the wiring in the game part, Main and the scenario.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>A fake game whose game messages go to a playtest report exchange, as GameBridge does it.</summary>
class PlayreportFakeGame : RecoverFakeGame, IGame
{
    public Playreport Report;
    public PlayreportFakeGame(string n) : base(n) { }
    void IGame.OnGameMessage(string topic, Dictionary<string, string> v, int from) { if (Report == null || !Report.OnMessage(topic, v, from)) OnGameMessage(topic, v, from); }
}

/// <summary>Makes a "bundle" of Size bytes (a fixed pattern per copy) at once, or never (Stuck), or none (Fail).</summary>
class PlayreportFakeCopy : IPlayreportCopy
{
    public long Size; public bool Stuck, Fail; public byte Seed;
    public int Made; public string LastWhy = "";
    public readonly List<string> Lines = new List<string>();
    public void MakeBundle(string id, ReportWhy why, string detail, string target, Action<string, string> done)
    {
        Made++; LastWhy = PlayreportRules.Word(why);
        if (Stuck) return;
        if (Fail) { done(null, "could not read the logs"); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(target));
        File.WriteAllBytes(target, PlayreportTest.Pattern(Size, Seed));
        done(target, "ok");
    }
    public string Clean(string text) { return (text ?? "").Replace("Secret", "P0000"); }
    public void Log(string line) { Lines.Add(line); }
}

static class PlayreportTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[playreport] " + what); if (!ok) failed++; }
    static double Clock;

    public static byte[] Pattern(long size, byte seed)
    {
        var b = new byte[size];
        for (long i = 0; i < size; i++) b[i] = (byte)(seed + i * 7 + (i >> 9));
        return b;
    }

    public static int Run()
    {
        failed = 0;
        bool was = FeatureSwitches.On(FeatureSwitches.Playreport);
        try { Rules(); Marker(); Burst(); Copies(); Alone(); HostGone(); Stall(); Wiring(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.Playreport, was); }
        Console.WriteLine(failed == 0 ? "PLAYREPORT PASSED" : "PLAYREPORT " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        Check(PlayreportRules.ValidId("report-20261208-101500-desync") && PlayreportRules.ValidId("report-20261208-101500-button-2"), "a report id the host makes is valid");
        Check(!PlayreportRules.ValidId("report-../../x") && !PlayreportRules.ValidId("report-a/b") && !PlayreportRules.ValidId("report-a\\b") && !PlayreportRules.ValidId("x-20261208")
            && !PlayreportRules.ValidId("") && !PlayreportRules.ValidId(null) && !PlayreportRules.ValidId("report-" + new string('a', 60)), "an id from the network that could be a path, or is too long, is refused");
        Check(PlayreportRules.NewId(new DateTime(2026, 12, 8, 10, 15, 0), ReportWhy.Desync) == "report-20261208-101500-desync", "the id is the local time and the why");
        Check(PlayreportRules.CopyFile(Session.HostId) == "host.zip" && PlayreportRules.CopyFile(3) == "player3.zip", "files are named by player id, never by name");
        Check(PlayreportRules.PartsFor(0) == 1 && PlayreportRules.PartsFor(1) == 1 && PlayreportRules.PartsFor(PlayreportRules.PartBytes) == 1 && PlayreportRules.PartsFor(PlayreportRules.PartBytes + 1) == 2,
            "parts: at least one, then one per PartBytes");
        Check(PlayreportRules.PartBytes * 4 / 3 + 1000 < Protocol.MaxMessageBytes, "one part in base64 stays below the message limit");
        Check(PlayreportRules.PartBytes <= 64 * 1024, "one part is at most 64 KB raw (soak 2026-12-16: a 256 KB part held the host's frame 190-210 ms per part with four copies on one computer)");
        Check(PlayreportRules.PartsFor(PlayreportRules.MaxReceiveBytes) <= 256, "a whole bundle still fits in a bounded number of parts");
        Check(PlayreportRules.DigestReuseSeconds > 0 && PlayreportRules.DigestReuseSeconds <= 15, "a report reuses a state summary at most 15 s old");
        ReportWhy w;
        Check(PlayreportRules.TryParse("DESYNC", out w) && w == ReportWhy.Desync && !PlayreportRules.TryParse("boom", out w), "why words are read back, case aside");
        var last = new Dictionary<ReportWhy, double>();
        string reason;
        Check(PlayreportRules.MayStart(ReportWhy.Desync, 100, last, 0, true, out reason), "the first desync report may start");
        last[ReportWhy.Desync] = 100;
        Check(!PlayreportRules.MayStart(ReportWhy.Desync, 300, last, 1, true, out reason) && reason.Contains("next in 400 s"), "a second desync report within ten minutes is not made (" + reason + ")");
        Check(PlayreportRules.MayStart(ReportWhy.Desync, 701, last, 1, true, out reason), "after the gap it is");
        Check(PlayreportRules.MayStart(ReportWhy.Lost, 300, last, 1, true, out reason), "each kind has its own gap");
        Check(!PlayreportRules.MayStart(ReportWhy.Errors, 300, last, PlayreportRules.MaxAutoPerSession, true, out reason), "automatic reports stop at MaxAutoPerSession (" + reason + ")");
        Check(PlayreportRules.MayStart(ReportWhy.Button, 300, last, PlayreportRules.MaxAutoPerSession, false, out reason), "the button works with the switch off and after many automatic reports");
        Check(!PlayreportRules.MayStart(ReportWhy.Desync, 9000, last, 0, false, out reason) && reason.Contains("switched off"), "with the switch off nothing automatic is made");
        var names = new List<string> { "report-20261201-000000-button", "report-20261203-000000-desync", "report-20261202-000000-lost", "keep-me", "report-20261204-000000-crash" };
        var gone = PlayreportRules.ToRemove(names, 2);
        Check(gone.Count == 2 && gone[0] == "report-20261201-000000-button" && gone[1] == "report-20261202-000000-lost" && !gone.Contains("keep-me"), "the oldest report folders go, other folders never (" + string.Join(",", gone.ToArray()) + ")");
        string readme = PlayreportRules.Readme("report-x", ReportWhy.Lost, "player 2 lost", "the host", new DateTime(2026, 12, 8, 1, 2, 3), 12.5, new[] { "host.zip: done" });
        string withFacts = PlayreportRules.Readme("report-x", ReportWhy.Stall, "hold", "the host", new DateTime(2026, 12, 8, 1, 2, 3), 1, new[] { "host.zip: done" }, null, null, new[] { "host: mod 0.9.5, build aa", "player 1: mod 0.9.4, build bb" });
        Check(withFacts.Contains("Versions:\n  host: mod 0.9.5, build aa\n  player 1: mod 0.9.4, build bb") && !readme.Contains("Versions:"), "README lists each copy's mod version and build side by side, and no section when none are known");
        Check(PlayreportRules.TryParse("stall", out w) && w == ReportWhy.Stall && PlayreportRules.Gap(ReportWhy.Stall) > 0 && PlayreportRules.NewId(new DateTime(2026, 12, 8, 10, 15, 0), ReportWhy.Stall).EndsWith("-stall"), "stall is a report kind with its own gap and id");
        Check(readme.Contains("Why: lost - player 2 lost") && readme.Contains("  host.zip: done") && readme.Contains("2026-12-08 01:02:03"), "README names the why, the copies and the time");
    }

    static void Marker()
    {
        var start = new DateTime(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);
        string text = PlayreportRules.MarkerText(4242, start, start.AddMinutes(5), "0.9.5");
        Check(PlayreportRules.MarkerValue(text, "pid") == "4242" && PlayreportRules.MarkerValue(text, "version") == "0.9.5", "the marker keeps the process id and the version");
        Check(!PlayreportRules.Unclean(text, start.AddMinutes(6), pid => false), "a fresh heartbeat: that game still runs (another copy on this computer)");
        Check(PlayreportRules.Unclean(text, start.AddMinutes(30), pid => false), "an old heartbeat and no such process: the game ended without closing");
        Check(!PlayreportRules.Unclean(text, start.AddMinutes(30), pid => pid == 4242), "an old heartbeat but the process runs (a copy in the background): not a crash");
        Check(PlayreportRules.Unclean(text, start.AddMinutes(30), pid => { throw new InvalidOperationException(); }), "a process check that fails counts as not running");
        string fatalText = PlayreportRules.MarkerText(4242, start, start.AddMinutes(5), "0.9.5", "(fatal) NullReferenceException: x\nsecond line");
        Check(PlayreportRules.MarkerValue(fatalText, "fatal") == "(fatal) NullReferenceException: x second line" && PlayreportRules.MarkerValue(fatalText, "beat") != "" && PlayreportRules.Unclean(fatalText, start.AddMinutes(30), pid => false)
            && PlayreportRules.MarkerValue(text, "fatal") == "", "the marker keeps an unhandled exception on one line and stays readable");
        Check(PlayreportRules.Unclean("pid=1\nbeat=garbage", start, null) && PlayreportRules.Unclean("", start, null), "a marker cut off while being written is an unclean end");
    }

    static void Burst()
    {
        var b = new ErrorBurst();
        bool fired = false;
        for (int i = 0; i < PlayreportRules.ErrorBurstCount - 1; i++) fired |= b.Add(1, i * 5.0);
        Check(!fired, "errors spread over minutes are no burst");
        var c = new ErrorBurst();
        Check(!c.Add(PlayreportRules.ErrorBurstCount - 1, 10) && c.Add(1, 11), "ErrorBurstCount errors within the window are a burst");
        Check(!c.Add(30, 12), "a burst is reported once while it lasts");
        Check(!c.Add(1, 200) && c.Add(PlayreportRules.ErrorBurstCount, 201), "after a quiet window the next burst counts again");
        Check(c.Total == PlayreportRules.ErrorBurstCount + 31 + PlayreportRules.ErrorBurstCount, "every error is counted (" + c.Total + ")");
    }

    sealed class P { public PlayreportFakeGame G; public Session S; public PartyHubEnd End; public PlayreportFakeCopy Copy; public string Root; public Playreport R; }

    static string NewRoot(string name)
    {
        return TestTemp.New("pr-" + name);
    }

    static Playreport Attach(P p)
    {
        p.R = new Playreport(p.S, () => Clock, p.Copy, () => p.Root) { LocalNow = () => new DateTime(2026, 12, 8, 10, 0, 0).AddSeconds(Clock) };
        p.G.Report = p.R;
        return p.R;
    }

    static void Copies()
    {
        FeatureSwitches.Set(FeatureSwitches.Playreport, true);
        Clock = 1000;
        var hub = new PartyHub();
        var host = new P { G = new PlayreportFakeGame("pr-host"), Copy = new PlayreportFakeCopy { Size = 100000, Seed = 1 }, Root = NewRoot("host") };
        host.G.Digest["area"] = "Oleg";
        host.S = new Session(host.G) { ReadySaveMinutes = 0 };
        host.S.StartHost(hub, "Host", "hosting");
        Attach(host);
        var players = new List<P>();
        Func<string, long, byte, P> join = (name, size, seed) =>
        {
            var p = new P { G = new PlayreportFakeGame("pr-" + name), Copy = new PlayreportFakeCopy { Size = size, Seed = seed }, Root = NewRoot(name) };
            p.G.Digest["area"] = "Oleg";
            p.S = new Session(p.G) { PlayerKey = "key-" + name };
            P me = p;
            Func<ITransport> connect = () => { me.End = hub.Connect(); return me.End; };
            p.S.Join(connect(), name, "joining", connect, "mem:" + name);
            Attach(p);
            players.Add(p);
            return p;
        };
        Action<double> step = seconds =>
        {
            for (double e = 0; e < seconds; e += 0.05)
            {
                Clock += 0.05;
                host.S.Update(0.05f); foreach (P p in players.ToList()) p.S.Update(0.05f);
                host.R.Tick(); foreach (P p in players.ToList()) if (p.R != null) p.R.Tick();
            }
        };
        Func<Func<bool>, double, bool> until = (done, seconds) => { for (double e = 0; e < seconds && !done(); e += 0.25) step(0.25); return done(); };
        try
        {
            P ann = join("Ann", 700000, 2), bo = join("Secret", 10, 3), cy = join("Cy", 0, 4);
            until(() => players.All(p => p.S.Welcomed), 10);
            step(2);
            Check(players.All(p => p.S.Welcomed), "three players joined");

            // ---- soak 2026-12-16: a report reuses the state summary the session read in the last seconds instead of reading one on the main thread
            double hostAge = -1, annAge = -1;
            Check(until(() => host.S.RecentOwnDigest(PlayreportRules.DigestReuseSeconds, out hostAge) != null && ann.S.RecentOwnDigest(PlayreportRules.DigestReuseSeconds, out annAge) != null, 20),
                "host and player keep their newest state summary for a report (ages " + hostAge.ToString("0.00") + " / " + annAge.ToString("0.00") + " s)");
            Dictionary<string, string> kept = host.S.RecentOwnDigest(PlayreportRules.DigestReuseSeconds, out hostAge);
            Check(kept != null && kept.ContainsKey("area") && kept["area"] == "Oleg" && hostAge >= 0 && hostAge <= PlayreportRules.DigestReuseSeconds, "the kept summary is this copy's own, with its age");
            double tooOld;
            Check(host.S.RecentOwnDigest(-1, out tooOld) == null && tooOld >= 0, "a summary older than asked for is not handed out");

            // ---- the host presses the button: four copies in one folder
            Check(host.R.Start(ReportWhy.Button, "pressed by the player"), "the host's button starts a report");
            Check(host.R.Busy && !host.R.Start(ReportWhy.Button, "again"), "a second press while one is made is refused");
            Check(until(() => !host.R.Busy, 30), "the report is finished within seconds (" + host.R.Note + ")");
            string folder = host.R.LastFolder;
            Check(host.R.Gathered == 1 && host.R.LastCopies == 4 && Path.GetFileName(folder).EndsWith("-button"), "all four copies came (" + host.R.Note + ")");
            Func<string, long, byte, bool> same = (file, size, seed) => File.Exists(Path.Combine(folder, file)) && File.ReadAllBytes(Path.Combine(folder, file)).SequenceEqual(Pattern(size, seed));
            Check(same("host.zip", 100000, 1) && same("player" + ann.S.LocalId + ".zip", 700000, 2) && same("player" + bo.S.LocalId + ".zip", 10, 3) && same("player" + cy.S.LocalId + ".zip", 0, 4),
                "each copy's bundle arrived byte for byte (Ann's in " + PlayreportRules.PartsFor(700000) + " parts, an empty one too)");
            string readme = File.ReadAllText(Path.Combine(folder, "README.txt"));
            Check(readme.Split('\n').Count(l => l.Contains(": done")) == 4 && readme.Contains("Why: button"), "README lists four copies done");
            Check(!readme.Contains("Secret") && readme.Contains("P0000"), "names in README go through the same cleaning as the logs");
            Check(!Directory.GetFiles(folder).Any(f => f.EndsWith(".part")), "no half-received file is left");
            Check(players.All(p => p.R.Sent == 1 && p.Copy.Made == 1) && host.Copy.Made == 1, "every copy made and sent its bundle once");
            Check(!host.G.GameMessages.Any(m => m.Contains("playreport.")) && !players.Any(p => p.G.GameMessages.Any(m => m.Contains("playreport."))), "the report's messages are all taken by the exchange");

            // ---- a player presses: the host collects from everyone
            step(PlayreportRules.Gap(ReportWhy.Button) + 1);
            Check(ann.R.Start(ReportWhy.Button, "pressed by the player") && ann.R.Note.Contains("Asked the host"), "a player's button asks the host (" + ann.R.Note + ")");
            Check(until(() => host.R.Gathered == 2 && !host.R.Busy, 30) && host.R.LastCopies == 4, "the host collected from all four copies (" + host.R.Note + ")");
            Check(File.ReadAllText(Path.Combine(host.R.LastFolder, "README.txt")).Contains("asked by player " + ann.S.LocalId), "README says which player asked");

            // ---- third review pass: a player's crash ask while the host is collecting waits, then runs
            step(PlayreportRules.Gap(ReportWhy.Button) + 1);
            Check(host.R.Start(ReportWhy.Button, "pressed again"), "busy: the host starts a report");
            bo.S.SendGame(PlayreportRules.WantTopic, new Dictionary<string, string> { { "why", PlayreportRules.Word(ReportWhy.Crash) }, { "detail", "x" } });
            bool waited = false;
            for (int i = 0; i < 40 && !waited; i++) { step(0.05); waited = host.R.WantsWaiting == 1; }
            Check(waited, "busy: the crash ask waits while the host collects");
            Check(until(() => host.R.Gathered == 4 && !host.R.Busy && host.R.WantsWaiting == 0, 60) && Path.GetFileName(host.R.LastFolder).EndsWith("-crash"),
                "busy: the waiting crash ask is collected after the first report (" + host.R.Note + ")");
            host.R.ResetLimits();

            // ---- a desync on the host: automatic, once per gap
            int written = host.G.Reports.Count;
            host.S.WriteDiffReportNow("bot test");
            Check(host.G.Reports.Count == written + 1, "the host wrote its difference report");
            Check(until(() => host.R.Gathered == 5 && !host.R.Busy, 30) && Path.GetFileName(host.R.LastFolder).EndsWith("-desync") && host.R.LastCopies == 4, "a difference report makes a desync report from everyone (" + host.R.Note + ")");
            step(25);
            host.S.WriteDiffReportNow("bot test again");
            step(5);
            Check(host.R.Gathered == 5 && !host.R.Busy, "a second difference within the gap makes no second report");

            // ---- a player's difference report reaches the host and counts the same way
            host.R.ResetLimits();
            step(25);
            ann.S.WriteDiffReportNow("player's own");
            Check(until(() => host.R.Gathered == 6 && !host.R.Busy, 30) && Path.GetFileName(host.R.LastFolder).EndsWith("-desync"), "a joined copy's difference report makes the host collect (" + host.R.Note + ")");

            // ---- switched off: nothing automatic, the button still works
            FeatureSwitches.Set(FeatureSwitches.Playreport, false);
            host.R.ResetLimits();
            step(25);
            host.S.WriteDiffReportNow("switch off");
            step(5);
            Check(host.R.Gathered == 6 && !host.R.Busy, "with the switch off a difference makes no report");
            host.R.NoteErrors(50);
            step(2);
            Check(host.R.Gathered == 6 && !host.R.Busy, "nor does an error burst");
            Check(host.R.Start(ReportWhy.Button, "off") && until(() => host.R.Gathered == 7 && !host.R.Busy, 30), "the button does");
            FeatureSwitches.Set(FeatureSwitches.Playreport, true);

            // ---- an error burst on a player: it asks, the host collects
            ann.R.NoteErrors(PlayreportRules.ErrorBurstCount + 2);
            Check(until(() => host.R.Gathered == 8 && !host.R.Busy, 30) && Path.GetFileName(host.R.LastFolder).EndsWith("-errors"), "a player's error burst makes an errors report (" + host.R.Note + ")");

            // ---- one copy does not answer (an older build): the others still arrive, README says so
            cy.G.Report = null;
            step(PlayreportRules.Gap(ReportWhy.Button) + 1);
            host.R.Start(ReportWhy.Button, "no answer");
            step(10);
            Check(host.R.Busy, "a copy that does not answer is waited for");
            Check(until(() => !host.R.Busy, PlayreportRules.AnswerSeconds + 10) && host.R.LastCopies == 3 && host.R.LastReadme.Contains("no answer"), "then the report ends with the other three and says 'no answer' (" + host.R.Note + ")");
            cy.G.Report = cy.R;

            // ---- a copy that cannot make one, and one whose bundle is too large
            bo.Copy.Fail = true; ann.Copy.Size = PlayreportRules.MaxReceiveBytes + 1;
            step(PlayreportRules.Gap(ReportWhy.Button) + 1);
            host.R.Start(ReportWhy.Button, "failures");
            Check(until(() => !host.R.Busy, 30) && host.R.LastCopies == 2, "a copy without a bundle and one too large leave two (" + host.R.Note + ")");
            Check(host.R.LastReadme.Contains("none - no bundle: could not read the logs") && host.R.LastReadme.Contains("too large"), "README says why each is missing");
            bo.Copy.Fail = false; ann.Copy.Size = 700000;

            // ---- bad messages on purpose: wrong id, out of order, a path as id
            int gathered = host.R.Gathered;
            bo.S.SendGameBulk(PlayreportRules.PartTopic, new Dictionary<string, string> { { "id", "report-../../evil" }, { "n", "0" }, { "of", "1" }, { "data", Convert.ToBase64String(new byte[] { 1 }) } }, Session.HostId);
            step(1);
            Check(!Directory.GetFiles(host.Root, "*", SearchOption.AllDirectories).Any(f => f.Contains("evil")) && host.R.Gathered == gathered && !host.R.Busy, "a part for no running report is dropped, nothing is written");
            int made = bo.Copy.Made;
            string ask = "report-../../x";
            host.S.SendGameTo(bo.S.LocalId, PlayreportRules.AskTopic, new Dictionary<string, string> { { "id", ask }, { "why", "button" } });
            step(1);
            Check(bo.Copy.Made == made && !bo.R.Busy, "an ask whose id could be a path is ignored by the player");
            ann.Copy.Stuck = true;
            step(PlayreportRules.Gap(ReportWhy.Button) + 1);
            host.R.Start(ReportWhy.Button, "out of order");
            step(1);
            string id = Path.GetFileName(host.R.LastFolder);
            ann.S.SendGameBulk(PlayreportRules.PartTopic, new Dictionary<string, string> { { "id", id }, { "n", "1" }, { "of", "3" }, { "data", Convert.ToBase64String(new byte[] { 1 }) } }, Session.HostId);
            ann.Copy.Stuck = false;
            Check(until(() => !host.R.Busy, 120) && host.R.LastReadme.Contains("failed - a part came out of order"), "a part out of order fails that copy only (" + host.R.Note + ")");
            Check(host.R.LastCopies == 3, "the other three arrived (" + host.R.LastCopies + ")");
            step(PlayreportRules.AnswerSeconds * 2 + 5);   // Ann's stuck bundle is given up on her side too
            Check(!ann.R.Busy, "the player that never finished its bundle gives up (" + ann.R.Note + ")");

            // ---- a player leaves while the host waits for it; then a player is lost: a report of its own
            host.R.ResetLimits(); foreach (P p in players) p.R.ResetLimits();
            cy.Copy.Stuck = true;
            host.R.Start(ReportWhy.Button, "leaving");
            step(2);
            cy.S.Leave("quit the game");
            step(1);
            Check(until(() => !host.R.Busy, 30) && host.R.LastReadme.Contains("left - left the session"), "a player that says goodbye during a report is 'left', the report ends without waiting (" + host.R.Note + ")");
            int before = host.R.Gathered;
            step(30);
            Check(host.R.Gathered == before, "saying goodbye is no lost player: no report");
            bo.End.Disconnect(0);
            Check(until(() => host.R.Gathered == before + 1 && !host.R.Busy, 30) && Path.GetFileName(host.R.LastFolder).EndsWith("-lost") && host.R.LastCopies == 2,
                "a player lost without a goodbye makes a lost report from the copies left (" + host.R.Note + ")");

            // ---- a player whose game crashed in its last run: once joined, the host collects
            var dee = join("Dee", 5000, 9);
            dee.R.NoteUncleanLastRun("a run started 2026-12-08T09:00:00Z");
            Check(!dee.R.Busy, "a joined copy does not make a local bundle for a crash: it waits to ask the host");
            Check(until(() => dee.S.Welcomed, 10), "Dee joined");
            step(10);
            Check(host.R.Gathered == before + 1, "not at once: the copy settles first");
            Check(until(() => host.R.Gathered == before + 2 && !host.R.Busy, 40) && Path.GetFileName(host.R.LastFolder).EndsWith("-crash") && File.Exists(Path.Combine(host.R.LastFolder, "player" + dee.S.LocalId + ".zip")),
                "20 s after joining, the crash report holds Dee's bundle (" + host.R.Note + ")");

            // ---- reports folders are bounded
            Check(Directory.GetDirectories(host.Root, "report-*").Length <= PlayreportRules.KeepReports, "at most KeepReports report folders");
            Check(Directory.GetFiles(Path.Combine(ann.Root, "sent"), "report-*.zip").Length <= 5, "a player keeps at most five sent bundles");
        }
        finally { host.S.Stop(); foreach (P p in players) p.S.Stop(); }
    }

    static void Alone()
    {
        Clock = 5000;
        var p = new P { G = new PlayreportFakeGame("pr-alone"), Copy = new PlayreportFakeCopy { Size = 300, Seed = 5 }, Root = NewRoot("alone") };
        p.S = new Session(p.G);
        Attach(p);
        p.R.NoteUncleanLastRun("a run started yesterday");
        Check(p.R.Busy, "alone, a crash in the last run makes a local bundle at once");
        Clock += 1; p.R.Tick();
        Check(!p.R.Busy && p.R.Gathered == 1 && File.Exists(Path.Combine(p.R.LastFolder, "local.zip")) && Path.GetFileName(p.R.LastFolder).EndsWith("-crash"), "the local bundle is local.zip in a crash folder (" + p.R.Note + ")");
        Clock += 30;
        Check(p.R.Start(ReportWhy.Button, "alone") && !p.R.Busy == false, "the button alone makes a local bundle too");
        Clock += 1; p.R.Tick();
        Check(p.R.Gathered == 2, "and finishes it");
        p.R.NoteErrors(PlayreportRules.ErrorBurstCount + 5);
        Clock += 1; p.R.Tick();
        Check(p.R.Gathered == 2, "an error burst alone makes nothing (no one to compare with; Save my logs is there)");
        p.Copy.Stuck = true;
        Clock += 30;
        p.R.Start(ReportWhy.Button, "stuck");
        for (int i = 0; i < 200; i++) { Clock += 1; p.R.Tick(); }
        Check(!p.R.Busy && p.R.LastReadme.Contains("failed"), "a bundle that never finishes is given up after a while (" + p.R.Note + ")");
        p.R.Detach();
    }

    // Weak-spot sweep items 2 and 4: the host's game crashes and does not come back; a short drop that heals; the
    // automatic reports held back by their gap are listed in the next README.
    static void HostGone()
    {
        FeatureSwitches.Set(FeatureSwitches.Playreport, true);
        Clock = 20000;
        var hub = new PartyHub();
        bool hostDead = false;
        var host = new P { G = new PlayreportFakeGame("pr-gone-host"), Copy = new PlayreportFakeCopy { Size = 1000, Seed = 11 }, Root = NewRoot("gone-host") };
        host.G.Digest["area"] = "Oleg";
        host.S = new Session(host.G) { ReadySaveMinutes = 0 };
        host.S.StartHost(hub, "Host", "hosting");
        Attach(host);
        var players = new List<P>();
        foreach (string name in new[] { "Ann", "Bo" })
        {
            var p = new P { G = new PlayreportFakeGame("pr-gone-" + name), Copy = new PlayreportFakeCopy { Size = 2000, Seed = 12 }, Root = NewRoot("gone-" + name) };
            p.G.Digest["area"] = "Oleg";
            p.S = new Session(p.G) { PlayerKey = "key-" + name };
            P me = p;
            Func<ITransport> connect = () => { me.End = hub.Connect(); if (hostDead) me.End.Up = false; return me.End; };
            p.S.Join(connect(), name, "joining", connect, "mem:" + name);
            Attach(p);
            players.Add(p);
        }
        Action<double> step = seconds =>
        {
            for (double e = 0; e < seconds; e += 0.05)
            {
                Clock += 0.05;
                if (!hostDead) { host.S.Update(0.05f); host.R.Tick(); }
                foreach (P p in players) { p.S.Update(0.05f); p.R.Tick(); }
            }
        };
        Func<Func<bool>, double, bool> until = (done, seconds) => { for (double e = 0; e < seconds && !done(); e += 0.25) step(0.25); return done(); };
        try
        {
            P ann = players[0], bo = players[1];
            Check(until(() => players.All(p => p.S.Welcomed), 10), "gone: two players joined");
            step(5);

            // A short drop that heals: Ann's link is cut and she is back within seconds. No report.
            ann.End.Disconnect(0);
            Check(until(() => ann.R.HostLostWaiting, 5), "gone: a lost link starts the wait on the player's copy");
            Check(until(() => ann.S.Welcomed, PlayreportRules.HostLostReportSeconds - 5), "gone: Ann is back in the session");
            step(PlayreportRules.HostLostReportSeconds + 5);
            Check(!ann.R.HostLostWaiting && ann.R.Gathered == 0, "gone: a drop that heals before " + (int)PlayreportRules.HostLostReportSeconds + " s leaves no report on the player's copy");
            int hostReports = host.R.Gathered;

            // The host crashes: no goodbye, no answer to a reconnect.
            hostDead = true;
            foreach (P p in players) hub.Disconnect(p.End.Conn);
            step(3);
            Check(players.All(p => p.S.HostLostAt >= 0 && !p.S.Welcomed), "gone: both players lost the host without a goodbye");
            Check(players.All(p => p.R.HostLostWaiting && p.R.Gathered == 0), "gone: no report at once (the host may come back)");
            Check(until(() => players.All(p => p.R.Gathered == 1 && !p.R.Busy), PlayreportRules.HostLostReportSeconds + 10), "gone: after " + (int)PlayreportRules.HostLostReportSeconds + " s each player keeps a report of its own (" + ann.R.Note + " / " + bo.R.Note + ")");
            Check(players.All(p => Path.GetFileName(p.R.LastFolder).EndsWith("-lost") && File.Exists(Path.Combine(p.R.LastFolder, "local.zip"))), "gone: a lost report holding this copy's bundle (local.zip)");
            Check(players.All(p => p.R.LastReadme.Contains("lost the host without a goodbye") && p.R.LastReadme.Contains("Send this folder")), "gone: README says why and where to send it");
            Check(ann.R.Note.Contains("send that folder"), "gone: the window line says to send the folder (" + ann.R.Note + ")");
            step(PlayreportRules.HostLostReportSeconds * 2);
            Check(players.All(p => p.R.Gathered == 1), "gone: one report per loss, not one per minute");
            Check(host.R.Gathered == hostReports, "gone: the dead host made nothing (its crash marker covers it at its next start)");
        }
        finally { host.S.Stop(); foreach (P p in players) p.S.Stop(); }

        // Item 4: automatic reports held back are listed in the next README, then forgotten.
        Clock = 30000;
        var lone = new P { G = new PlayreportFakeGame("pr-skip"), Copy = new PlayreportFakeCopy { Size = 10, Seed = 13 }, Root = NewRoot("skip") };
        lone.S = new Session(lone.G);
        Attach(lone);
        lone.R.Start(ReportWhy.Desync, "first difference");
        Clock += 1; lone.R.Tick();
        Check(lone.R.Gathered == 1 && lone.R.SkippedWaiting == 0, "skipped: a first desync report alone");
        Clock += 5;
        Check(!lone.R.Start(ReportWhy.Desync, "second difference at 10:00") && lone.R.SkippedWaiting == 1, "skipped: a second within the gap is not made, and kept for the next README");
        Clock += PlayreportRules.Gap(ReportWhy.Button) + 1;
        lone.R.Start(ReportWhy.Button, "pressed");
        Clock += 1; lone.R.Tick();
        Check(lone.R.Gathered == 2 && lone.R.LastReadme.Contains("Automatic reports not made since the last report") && lone.R.LastReadme.Contains("desync - second difference at 10:00 (a desync report was made")
            && lone.R.SkippedWaiting == 0, "skipped: the next README lists it with its reason, then the list starts again");
        lone.R.Detach();
    }

    static string Root()
    {
        string root = Directory.GetCurrentDirectory();
        while (root != null && !File.Exists(Path.Combine(root, "AGENTS.md"))) root = Path.GetDirectoryName(root);
        return root;
    }

    static void Stall()
    {
        FeatureSwitches.Set(FeatureSwitches.Playreport, true);
        Clock = 30000;
        var hub = new PartyHub();
        var host = new P { G = new PlayreportFakeGame("pr-stall-host"), Copy = new PlayreportFakeCopy { Size = 1000, Seed = 21 }, Root = NewRoot("stall-host") };
        host.G.Digest["area"] = "Oleg";
        host.S = new Session(host.G) { ReadySaveMinutes = 0 };
        host.S.StartHost(hub, "Host", "hosting");
        Attach(host);
        var ann = new P { G = new PlayreportFakeGame("pr-stall-ann"), Copy = new PlayreportFakeCopy { Size = 2000, Seed = 22 }, Root = NewRoot("stall-ann") };
        ann.G.Digest["area"] = "Oleg";
        ann.S = new Session(ann.G) { PlayerKey = "key-Ann" };
        ann.S.LocalBuildSource = () => "ab12cd34"; ann.S.LocalOs = "windows";
        host.S.LocalBuildSource = () => "ab12cd34"; host.S.LocalOs = "windows";
        Func<ITransport> connect = () => { ann.End = hub.Connect(); return ann.End; };
        ann.S.Join(connect(), "Ann", "joining", connect, "mem:Ann");
        Attach(ann);
        Action<double> step = seconds =>
        {
            for (double e = 0; e < seconds; e += 0.05) { Clock += 0.05; host.S.Update(0.05f); ann.S.Update(0.05f); host.R.Tick(); ann.R.Tick(); }
        };
        Func<Func<bool>, double, bool> until = (done, seconds) => { for (double e = 0; e < seconds && !done(); e += 0.25) step(0.25); return done(); };
        try
        {
            Check(until(() => ann.S.Welcomed, 10), "stall: a player joined");
            step(2);
            double secs;
            Check(host.S.StallNow(out secs) == "" && ann.S.StallNow(out secs) == "", "stall: nothing waits, nothing stalls");
            // A hold that outlives its own limit (the session ends a hold itself, so the state is forced here).
            var f = typeof(Session).GetField("_holdActive", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var st = typeof(Session).GetField("_holdStart", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Check(f != null && st != null, "stall: the session's hold fields are found");
            f.SetValue(ann.S, true); st.SetValue(ann.S, ann.S.Now - (ann.S.RejoinHoldSeconds + 10));
            Check(ann.S.StallNow(out secs) == "", "stall: a hold a little past its limit is not yet a stall");
            st.SetValue(ann.S, ann.S.Now - (ann.S.RejoinHoldSeconds + 200));
            Check(ann.S.StallNow(out secs) == "rejoin hold" && secs > ann.S.RejoinHoldSeconds + 100, "stall: a hold far past its limit is one (" + secs + ")");
            int before = ann.R.Gathered;
            ann.R.Tick();
            Check(ann.R.Note.Contains("stall"), "stall: the player's copy asked the host for a stall report (" + ann.R.Note + ")");
            f.SetValue(ann.S, false);
            Check(until(() => host.R.Gathered >= 1 && !host.R.Busy, 30), "stall: the host collected the report (" + host.R.Note + ")");
            string readme = File.ReadAllText(Path.Combine(host.R.LastFolder, "README.txt"));
            Check(Path.GetFileName(host.R.LastFolder).EndsWith("-stall") && readme.Contains("Why: stall - asked by player") && readme.Contains("rejoin hold has lasted"), "stall: the folder and README say stall and which wait");
            Check(readme.Contains("Versions:") && readme.Contains("host (host.zip): mod ") && readme.Contains("build ab12cd34") && readme.Contains("player " + ann.S.LocalId + " (player" + ann.S.LocalId + ".zip): mod ") && readme.Contains("Windows"),
                "stall: README lists each copy's mod version, build and system (" + readme.Replace("\n", " | ") + ")");
            Check(readme.Contains("must-match switches: "), "stall: README says how a player's must-match switches stand against the host's");
            ann.R.Tick();
            Check(ann.R.Gathered == before, "stall: one report per stall, not one per frame");
        }
        catch (Exception ex) { Check(false, "stall: no exception: " + ex); }
        finally { host.S.Stop(); ann.S.Stop(); }
    }

    static void Wiring()
    {
        string root = Root();
        if (root == null) { Check(false, "the repository root is found"); return; }
        string bridge = File.ReadAllText(Path.Combine(root, "src/Game/GameBridge.cs"));
        string part = File.ReadAllText(Path.Combine(root, "src/Game/GameBridge.Playreport.cs"));
        string main = File.ReadAllText(Path.Combine(root, "src/Main.cs"));
        Check(bridge.Contains("if (PlayreportMessage(topic, v, fromPlayer)) return;") && bridge.Contains("PlayreportTick();") && bridge.Contains("BotPlayreport(w)"),
            "GameBridge hands the report's messages, the frame tick and the bot actions to the part");
        Check(part.Contains("logMessageReceivedThreaded") && part.Contains("LogType.Exception") && part.Contains("LogSourcesAt(logs, places, out recordingNotes, null)") && part.Contains("PlayreportRules.MaxCopyBytes") && part.Contains("QueueUserWorkItem"),
            "the part counts exceptions, takes Save my logs' files and writes the bundle on a worker thread within the limit");
        int queued = part.IndexOf("QueueUserWorkItem", part.IndexOf("IPlayreportCopy.MakeBundle"));
        Check(queued > 0 && part.IndexOf("LogSourcesAt(", part.IndexOf("IPlayreportCopy.MakeBundle")) > queued && part.IndexOf("PlayreportCrashFiles(sources, places)") > queued,
            "soak 2026-12-16: the bundle's file listing and crash files run on the worker, not in the frame that took the ask");
        string leave = File.ReadAllText(Path.Combine(root, "src/Game/GameBridge.Leave.cs"));
        int at = leave.IndexOf("List<KeyValuePair<string, string>> LogSourcesAt("), end = leave.IndexOf("void SaveLogsStart");
        Check(at > 0 && end > at && leave.Substring(at, end - at).IndexOf("UnityEngine.") < 0, "LogSourcesAt reads no Unity value (they come from ReadLogPlaces on the main thread)");
        Check(main.Contains("\"Report a problem\"") && main.Contains("PlayreportMarkerStart(") && main.Contains("PlayreportMarkerEnd()") && main.Contains("PlayreportTap()") && main.Contains("PlayreportAbout = LogsAbout"),
            "Main has the button, keeps the crash marker and taps the exceptions");
        Check(main.Contains("AppDomain.CurrentDomain.UnhandledException += OnUnhandled") && main.Contains("PlayreportFatal(e.ExceptionObject, e.IsTerminating)") && main.Contains("UnhandledException -= OnUnhandled")
            && part.Contains("_fatalPending") && part.Contains("ReportWhy.Crash, \"unhandled exception: \""), "Main hooks AppDomain.UnhandledException, notes it in the marker and starts a Crash report");
        string scenario = Path.Combine(root, "tests/scenarios/playreport.txt");
        Check(File.Exists(scenario) && File.ReadAllText(scenario).Contains("# features: playreport") && File.ReadAllText(scenario).Contains("report-expect"), "the in-game scenario playreport exists and names the switch");
    }
}

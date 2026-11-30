// Thread "blackbox": the session recorder, its file format, the timeline, replay and comparison. Ports 48620-48639.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>The tests' fake game for a replay: its state summary is the one recorded at that moment, when there is one.</summary>
class ReplayFakeGame : FakeGame
{
    public DigestFeed Feed;
    public ReplayFakeGame(string n) : base(n) { }
    public override Dictionary<string, string> GetDigest()
    {
        if (Feed == null || !Feed.Any) return base.GetDigest();
        return Feed.Take(() => base.GetDigest());
    }
}

/// <summary>A transport that drops everything, with or without a bulk lane, counting what it was given.</summary>
class BbNullNet : ITransport
{
    public int Sent;
    public readonly Queue<NetEvent> In = new Queue<NetEvent>();
    public int ConnectionCount { get { return 1; } }
    public void Poll() { }
    public bool TryDequeue(out NetEvent e) { if (In.Count > 0) { e = In.Dequeue(); return true; } e = null; return false; }
    public void Send(int connId, byte[] payload) { Sent++; }
    public void Disconnect(int connId) { }
    public void Dispose() { }
}
class BbNullLanes : BbNullNet, ISendLanes
{
    public int Bulk;
    public void SendBulk(int connId, byte[] payload) { Bulk++; }
    public long BulkBytesWaiting(int connId) { return 0; }
}

static class BlackboxTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[blackbox] " + what); if (!ok) failed++; }
    static double Clock;
    const float Dt = 0.05f;
    static void Run(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += Dt) { Clock += Dt; foreach (var x in s) x.Update(Dt); Thread.Sleep(1); } }
    static readonly List<string> _folders = new List<string>();
    static string NewFolder(string tag) { string d = Path.Combine(Path.GetTempPath(), "coop-bb-" + tag + "-" + Guid.NewGuid().ToString("N").Substring(0, 8)); Directory.CreateDirectory(d); _folders.Add(d); return d; }

    public static int Run()
    {
        string oldFolder = Blackbox.Folder; long seg = Blackbox.SegmentBytes, cap = Blackbox.SessionBytes; int keep = Blackbox.KeepSessions, maxPayload = Blackbox.MaxPayloadBytes;
        Func<double> oldTime = Blackbox.TimeSource; var oldExtra = Blackbox.ExtraHeader;
        try
        {
            Session_recorded_under_lag();
            Damaged_files();
            Cap_rotation_and_failures();
            Logs_zip_budget();
            Names_hidden();
            Cost();
            Reconnect_attempts_keep_the_dropped_session();
        }
        catch (Exception ex) { Check(false, "no exception escapes the blackbox tests (" + ex + ")"); }
        finally
        {
            Blackbox.Folder = oldFolder; Blackbox.SegmentBytes = seg; Blackbox.SessionBytes = cap; Blackbox.KeepSessions = keep; Blackbox.MaxPayloadBytes = maxPayload;
            Blackbox.TimeSource = oldTime; Blackbox.ExtraHeader = oldExtra; Blackbox.Current = null;
            FeatureSwitches.Set(FeatureSwitches.Recording, true);
            // COOP_BB_KEEP=1 keeps the recordings (to try tools/replay on them)
            if (Environment.GetEnvironmentVariable("COOP_BB_KEEP") != "1") foreach (string d in _folders) try { Directory.Delete(d, true); } catch (Exception) { }
            else Console.WriteLine("      recordings kept in: " + string.Join(" ", _folders.ToArray()));
        }
        Console.WriteLine(failed == 0 ? "BLACKBOX ALL PASSED" : "BLACKBOX " + failed + " FAILED");
        return failed;
    }

    static string _hostFile, _clientFile;

    // ---------------------------------------------------------------- issue #64: reconnect attempts must not prune the session that dropped
    // In-memory link and simulated clock (no ports). The host leaves; the client presses Rejoin and tries for 60 s
    // against a host that is gone (every attempt's link reports the connection lost at once).
    static void Reconnect_attempts_keep_the_dropped_session()
    {
        string folder = NewFolder("rejoin");
        Blackbox.Folder = folder; Blackbox.KeepSessions = 5; Blackbox.SegmentBytes = 10L * 1024 * 1024; Blackbox.SessionBytes = 50L * 1024 * 1024;
        FeatureSwitches.Set(FeatureSwitches.Recording, true);
        var hg = new FakeGame("bb-rj-h"); var cg = new FakeGame("bb-rj-c");
        var host = new Session(hg) { AutoSendSaves = false }; var c = new Session(cg);
        MemLink[] pair = MemLink.Pair();
        int attempts = 0;
        Func<ITransport> dead = () =>
        {
            attempts++;
            var l = new MemLink { Up = false }; l.Other = new MemLink(); l.OtherConn = 1;
            l.In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = 0, Text = "refused" });
            return l;
        };
        host.StartHost(pair[0], "Hosty", "hosting");
        c.Join(pair[1], "Cleo", "joining", dead, "mem");
        for (int i = 0; i < 200 && !c.Welcomed; i++) { host.Update(Dt); c.Update(Dt); }
        Check(c.Welcomed, "rejoin: the client is welcomed over the in-memory link");
        for (int i = 0; i < 40; i++) { host.Update(Dt); c.Update(Dt); }
        string sessionRec = c.Recorder != null ? c.Recorder.SessionKeyName : "";
        Check(sessionRec != "", "rejoin: the client's session is recorded");
        host.Stop();
        for (int i = 0; i < 20; i++) c.Update(Dt);
        if (!c.Rejoining) c.Rejoin();
        for (double t = 0; t < 60; t += 0.5) c.Update(0.5f);
        Check(attempts >= 5, "rejoin: the client tried to reconnect at least 5 times (" + attempts + ")");
        var keys = Blackbox.Sessions(folder).Select(kv => kv.Key).ToList();
        Check(keys.Contains(sessionRec), "rejoin: the recording of the session that dropped is still there after " + attempts + " attempts (" + keys.Count + " recordings in the folder)");
        int contactless = keys.Count(k => k.Contains("-client-") && k != sessionRec);
        Check(contactless >= 1 && contactless <= 2, "rejoin: of the failed attempts only the newest recording (and the one open now) stay (" + contactless + ")");
        c.Stop();
    }

    // ---------------------------------------------------------------- a real session over TCP with simulated lag
    static void Session_recorded_under_lag()
    {
        string folder = NewFolder("lag");
        Blackbox.Folder = folder;
        Blackbox.TimeSource = () => Clock;   // the lag runs on the simulated clock: record on it too
        Blackbox.ExtraHeader = () => new Dictionary<string, string> { { "build", "testbuild" } };
        const int port = 48620;
        var hg = new FakeGame("bb-h"); var ag = new FakeGame("bb-a");
        int seed = 11;
        Func<FakeGame, Session> lagged = g => { var s = new Session(g); int sd = seed++; s.WrapTransport = t => new LagTransport(t, 0.15, 0.05, 0.05, () => Clock, sd); return s; };
        var host = lagged(hg); var a = lagged(ag);
        host.AutoSendSaves = false;
        const string steamKey = "76561190000000001";   // issue #94: shaped like a Steam ID64
        a.PlayerKey = steamKey;
        host.StartHost(port, "Hosty"); a.Join("127.0.0.1", port, "Alice"); Run(4, host, a);
        Check(a.Status == "Joined" && host.Recorder != null && a.Recorder != null && host.Recorder.Active && a.Recorder.Active, "both sides of a lagged session are recorded (" + a.Status + ")");
        Check(host.Net is LagTransport && !(host.Net is BlackboxTransport), "Session.Net still shows the transport under the recorder (the lag here)");
        host.Assign("u-amiri", a.LocalId); Run(2, host, a);
        for (int i = 0; i < 10; i++) { a.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true, X = i }); Run(0.1, host, a); }
        host.SendGame("dialog.start", new Dictionary<string, string> { { "dialog", "d1" } });
        a.SendGame("bb.test", new Dictionary<string, string> { { "n", "1" } });
        Blackbox.NoteLocal("mark", new Dictionary<string, string> { { "text", "half way" } });   // goes to the newest recorder (the client's)
        ag.Paused = true; Run(1, host, a); ag.Paused = false;
        Run(12, host, a);
        ag.Digest["gold"] = "99"; Run(12, host, a);
        ag.Digest["gold"] = "100"; Run(12, host, a);
        Check(hg.Executed.Count(c => c.Kind == CommandKind.Move) == 10 && a.StateChecksDone >= 5 && a.StateChecksDiffering >= 1, "the session ran: 10 orders on the host, " + a.StateChecksDone + " state checks, " + a.StateChecksDiffering + " differing");
        BlackboxRecorder hostRec = host.Recorder, clientRec = a.Recorder;
        int me = a.LocalId;
        host.Stop(); Run(2, a); a.Stop();
        int hostRecords = (int)hostRec.Records, clientRecords = (int)clientRec.Records;
        Check(Blackbox.Current == null, "both recorders closed when their sessions stopped");

        var sessions = Blackbox.Sessions(folder);
        Check(sessions.Count == 2, "two recordings in the folder (" + sessions.Count + ")");
        Recording hr = null, cr = null;
        foreach (var g in sessions) { var r = Recording.Load(g.Value[0]); if (r.Role == "host") { hr = r; _hostFile = g.Value[0]; } else { cr = r; _clientFile = g.Value[0]; } }
        if (hr == null || cr == null) { Check(false, "a host and a client recording"); return; }
        Check(hr.Problems.Count == 0 && cr.Problems.Count == 0 && hr.EndsCleanly && cr.EndsCleanly, "both read back without problems and end cleanly (" + string.Join("; ", hr.Problems.Concat(cr.Problems).ToArray()) + ")");
        Check(hr.Entries.Count == hostRecords && cr.Entries.Count == clientRecords, "every record is read back (host " + hr.Entries.Count + "/" + hostRecords + ", client " + cr.Entries.Count + "/" + clientRecords + ")");
        var h = cr.Header; string v;
        Check(h.TryGetValue("protocol", out v) && v == Protocol.Version.ToString() && h["mod"] == "0.9.0" && h["game"] == "2.1.7" && h["dlcs"] == "Tieflings,Varnhold" && h["role"] == "client" && h["build"] == "testbuild" && h.ContainsKey("started") && h["switches"].StartsWith("all"),
            "the header has protocol, mod, game, DLC, role, build fingerprint, start time and switches (" + Blackbox.Values(h, 20) + ")");
        Check(hr.Entries.Any(e => e.Kind == RecKind.Recv && e.Player == me && e.Type == MsgType.Command) && hr.Entries.Any(e => e.Kind == RecKind.Recv && e.Type == MsgType.Hello && e.Player == -1),
            "host records carry the player once known (orders from player " + me + "; the Hello before the player had a number)");

        // issue #4: no player name in any recording file; the aliases are the same on both copies
        var nameHits = new List<string>();
        foreach (var g in sessions) foreach (string f in g.Value)
        {
            byte[] bytes = File.ReadAllBytes(f);
            foreach (string name in new[] { "Hosty", "Alice" }) if (IndexOf(bytes, System.Text.Encoding.UTF8.GetBytes(name)) >= 0) nameHits.Add(Path.GetFileName(f) + ": " + name);
        }
        Check(nameHits.Count == 0, "no player name is in the recording files (" + string.Join(", ", nameHits.ToArray()) + ")");
        // issue #94: neither the player key (a Steam ID) nor the other side's address is in any recording file
        var idHits = new List<string>();
        foreach (var g in sessions) foreach (string f in g.Value)
        {
            byte[] bytes = File.ReadAllBytes(f);
            foreach (string secret in new[] { steamKey, "127.0.0.1" }) if (IndexOf(bytes, System.Text.Encoding.UTF8.GetBytes(secret)) >= 0) idHits.Add(Path.GetFileName(f) + ": " + secret);
        }
        Check(idHits.Count == 0, "no player key and no address is in the recording files (" + string.Join(", ", idHits.ToArray()) + ")");
        string standIn = RecordingNames.KeyStandIn(steamKey);
        Check(hr.Entries.Any(e => e.Type == MsgType.Hello && e.Msg != null && e.Msg.PlayerKey == standIn) && cr.Entries.Any(e => e.Type == MsgType.Hello && e.Msg != null && e.Msg.PlayerKey == standIn),
            "the joiner's Hello carries the same stand-in key in both recordings (" + standIn + ")");
        var connected = hr.Entries.Where(e => e.Kind == RecKind.Connected).Select(e => e.Text ?? "").ToList();
        Check(connected.Count >= 1 && connected.All(t => t.StartsWith("remote:") && t.Length > 7 && t.Substring(7).All(char.IsDigit)),
            "the host's 'connected' record keeps the port only (" + string.Join(", ", connected.ToArray()) + ")");
        string aliasA = RecordingNames.AliasOf("Alice"), aliasH = RecordingNames.AliasOf("Hosty");
        Check(hr.Entries.Any(e => e.Type == MsgType.Hello && e.Msg != null && e.Msg.Text == aliasA) && cr.Entries.Any(e => e.Type == MsgType.Hello && e.Msg != null && e.Msg.Text == aliasA),
            "the joiner's Hello carries the same alias in both recordings (" + aliasA + ")");
        Check(cr.Entries.Any(e => e.Type == MsgType.Lobby && e.Msg != null && e.Msg.Players.Any(p => p.Name == aliasH && p.Id == 0) && e.Msg.Players.Any(p => p.Name == aliasA && p.Id == me)),
            "the lobby list keeps the player ids, with aliases for the names");
        var lines = BlackboxTimeline.Lines(cr);
        Func<string, bool> has = s => lines.Any(l => l.Contains(s));
        foreach (string want in new[] { "RECV  <- p0", "Welcome player " + me, "Command Move u-amiri", "Game bb.test n=1", "Game dialog.start", "statecheck", "local mark text=half way", "Pause on", "own state summary", "INPUT" })
            if (!has(want)) Console.WriteLine("      missing in the timeline: " + want);
        Check(has("RECV  <- p0") && has("Welcome player " + me) && has("Command Move u-amiri") && has("Game bb.test n=1") && has("Game dialog.start") && has("statecheck") && has("local mark text=half way") && has("Pause on") && has("own state summary") && has("INPUT"),
            "the timeline shows the join, orders, game messages both ways, pauses, state checks, local notes and own summaries (" + lines.Count + " lines)");
        var dialog = BlackboxTimeline.Lines(cr, new TimelineFilter { Topics = { "dialog." } });
        Check(dialog.Count == 1 && dialog[0].Contains("RECV") && dialog[0].Contains("dialog.start"), "filter by topic (" + string.Join(" | ", dialog.ToArray()) + ")");
        var quiet = BlackboxTimeline.Lines(cr, new TimelineFilter { Quiet = true });
        double mid = cr.Entries[cr.Entries.Count / 2].Seconds;
        var late = BlackboxTimeline.Lines(cr, new TimelineFilter { From = mid });
        Check(quiet.Count < lines.Count && !quiet.Any(l => l.Contains("Snapshot")) && lines.Any(l => l.Contains("Snapshot")) && late.Count > 0 && late.Count < lines.Count, "quiet leaves out snapshots; a time filter cuts the start (" + quiet.Count + ", " + late.Count + " of " + lines.Count + ")");
        Console.WriteLine("      sample timeline (quiet):");
        foreach (string l in quiet.Take(14)) Console.WriteLine("      " + l);

        // replay the client's recording against a fresh fake game fed with the recorded own summaries
        var rg = new ReplayFakeGame("bb-replay-c");
        rg.Feed = BlackboxReplay.FeedFor(cr);
        var res = BlackboxReplay.Run(cr, rg, null, rg.Feed, null, Dt);
        Console.Write("      " + res.Report().Replace("\n", "\n      "));
        Console.WriteLine();
        Check(res.RecordedChecks.Count >= 5 && res.RecordedChecks.Count == res.ReplayedChecks.Count && res.ChecksMatching == res.ChecksCompared && res.RecordedChecks.Any(c => c.Contains("gold: host=100 here=99")),
            "replayed client: the same " + res.ChecksCompared + " state-check outcomes, the gold difference among them (" + res.ChecksMatching + " match)");
        Check(res.Delivered == res.Incoming && rg.Applied != null && rg.Applied.Count == 3 && rg.Executed.Count == 0 && rg.GameMessages.Any(m => m.StartsWith("0:dialog.start")), "replayed client: every incoming event delivered, corrections applied, the host's conversation step reached the game (" + res.Delivered + "/" + res.Incoming + ", " + (rg.Applied == null ? "none" : rg.Applied.Count.ToString()) + " units, " + rg.Executed.Count + " executed, " + string.Join(" ", rg.GameMessages.ToArray()) + ")");

        // replay the host's: the client's orders run again, the character assignment is applied again
        var hgr = new ReplayFakeGame("bb-replay-h");
        hgr.Feed = BlackboxReplay.FeedFor(hr);
        var hres = BlackboxReplay.Run(hr, hgr, "host", hgr.Feed, s => s.AutoSendSaves = false, Dt);
        Console.Write("      " + hres.Report().Replace("\n", "\n      "));
        Console.WriteLine();
        Check(hgr.Executed.Where(c => c.Kind == CommandKind.Move).Select(c => (int)c.X).SequenceEqual(Enumerable.Range(0, 10)) && hres.AssignsApplied == 1 && hgr.GameMessages.Any(m => m.StartsWith("1:bb.test")),
            "replayed host: the 10 orders run again in order, after the assignment applied again; the client's game message arrives");
        Check(hres.FirstSendDivergence == "", "replayed host sends the same non-periodic messages in the same order (" + hres.FirstSendDivergence + ")");

        // compare the two
        var cmp = BlackboxCompare.Run(hr, cr);
        Console.Write("      " + cmp.Report().Replace("\n", "\n      "));
        Console.WriteLine();
        Check(cmp.ClientPlayer == me && cmp.MatchedDown > 50 && cmp.MatchedUp > 20 && cmp.MatchedDown >= cmp.HostToClient - 3 && cmp.MatchedUp >= cmp.ClientToHost - 3 && cmp.NeverArrived.Count == 0 && cmp.Unexpected.Count == 0, "comparison: every message matched both ways but the last ones sent as the session closed (" + cmp.MatchedDown + "/" + cmp.HostToClient + " down, " + cmp.MatchedUp + "/" + cmp.ClientToHost + " up)");
        Check(cmp.DelayMedian >= 0.09 && cmp.DelayMedian <= 0.3 && cmp.DelayMax >= cmp.DelayMedian && Math.Abs(cmp.ClockOffset) < 0.2, "comparison: delays as simulated (median " + (cmp.DelayMedian * 1000).ToString("0") + " ms, max " + (cmp.DelayMax * 1000).ToString("0") + " ms for 150+-50 ms and 5% loss)");
        Check(cmp.CheckDifferences.Count >= 1 && cmp.FirstDivergence.Contains("gold"), "comparison: the differing state check is the first divergence (" + cmp.FirstDivergence + ")");

        // a message the client never got: taken out of its recording
        var cut = new Recording();
        foreach (var kv in cr.Header) cut.Header[kv.Key] = kv.Value;
        cut.Entries.AddRange(cr.Entries.Where(e => !(e.Kind == RecKind.Recv && e.Topic == "dialog.start")));
        var cmp2 = BlackboxCompare.Run(hr, cut);
        Check(cmp2.NeverArrived.Count == 1 && cmp2.NeverArrived[0].Contains("dialog.start") && cmp2.FirstDivergence.Contains("never got") && cmp2.FirstDivergence.Contains("dialog.start"), "comparison: a message one side sent and the other never got is named first (" + cmp2.FirstDivergence + ")");
        Blackbox.TimeSource = null;
    }

    // ---------------------------------------------------------------- damaged files
    static void Damaged_files()
    {
        if (_clientFile == null) { Check(false, "a client recording to damage"); return; }
        byte[] data = File.ReadAllBytes(_clientFile);
        var whole = Recording.FromBytes(data);
        var trunc = Recording.FromBytes(data.Take(data.Length - 7).ToArray());
        Check(trunc.Entries.Count == whole.Entries.Count - 1 && trunc.Problems.Any(p => p.Contains("cut off")) && !trunc.EndsCleanly, "a cut-off file: every whole record read, the cut one reported (" + string.Join("; ", trunc.Problems.ToArray()) + ")");
        var bad = (byte[])data.Clone();
        int at = data.Length / 2;
        for (int i = 0; i < 40; i++) bad[at + i] ^= 0x5A;
        var damaged = Recording.FromBytes(bad);
        Check(damaged.Entries.Count < whole.Entries.Count && damaged.Entries.Count >= whole.Entries.Count - 4 && damaged.Problems.Any(p => p.Contains("damaged")) && damaged.EndsCleanly, "40 damaged bytes in the middle: the records around them lost, reading resumes after (" + damaged.Entries.Count + " of " + whole.Entries.Count + ")");
        var junk = new byte[5000]; new Random(3).NextBytes(junk);
        var garbage = Recording.FromBytes(junk);
        var empty = Recording.FromBytes(new byte[0]);
        Check(garbage.Entries.Count == 0 && garbage.Problems.Count > 0 && empty.Entries.Count == 0, "random bytes and an empty file: nothing read, no exception");
        bool threw = false;
        try { BlackboxReplay.Run(damaged, new ReplayFakeGame("bb-dmg"), "client"); BlackboxReplay.Run(garbage, new ReplayFakeGame("bb-junk"), "host"); BlackboxCompare.Run(garbage, damaged); BlackboxTimeline.Lines(damaged); }
        catch (Exception ex) { threw = true; Console.WriteLine("      " + ex); }
        Check(!threw, "replay, timeline and comparison of damaged recordings do not throw");
    }

    // ---------------------------------------------------------------- size cap, rotation, odd payloads, failures, switch
    // ---------------------------------------------------------------- issue #3: the recordings part of "Save my logs" is capped
    static List<KeyValuePair<string, long>> Segs(string key, params long[] mb)
    {
        var l = new List<KeyValuePair<string, long>>();
        for (int i = 0; i < mb.Length; i++) l.Add(new KeyValuePair<string, long>("/r/" + key + ".s" + i.ToString("000") + ".bbx", mb[i] * 1024 * 1024));
        return l;
    }

    static void Logs_zip_budget()
    {
        const long MB = 1024 * 1024;
        Check(Blackbox.LogsRecordingBytes == 20 * MB, "the recordings in a logs zip are capped at 20 MB by default");
        // three full recordings of 5 x 10 MB (the worst case before: 150 MB)
        var full = new List<List<KeyValuePair<string, long>>> { Segs("rec-c", 10, 10, 10, 10, 10), Segs("rec-b", 10, 10, 10, 10, 10), Segs("rec-a", 10, 10, 10, 10, 10) };
        var outs = new List<string>();
        var pick = Blackbox.PickForLogs(full, 3, 20 * MB, outs);
        Check(pick.Count == 2 && pick[0].EndsWith("rec-c.s000.bbx") && pick[1].EndsWith("rec-c.s004.bbx"), "three full recordings: the newest one's join and newest segment, nothing else (" + string.Join(",", pick.ToArray()) + ")");
        Check(outs.Count == 13 && outs.All(o => o.Contains("left out")), "every segment left out is named for about.txt (" + outs.Count + ")");
        // the middle is cut first, and the tail stays contiguous
        pick = Blackbox.PickForLogs(new List<List<KeyValuePair<string, long>>> { Segs("rec-x", 4, 4, 4, 4, 4, 2) }, 3, 13 * MB, null);
        Check(string.Join(",", pick.Select(p => p.Substring(p.Length - 8)).ToArray()) == "s000.bbx,s004.bbx,s005.bbx", "one long recording: the join, then the newest segments back to the budget (" + string.Join(",", pick.ToArray()) + ")");
        // small recordings all fit; the budget then serves older ones
        pick = Blackbox.PickForLogs(new List<List<KeyValuePair<string, long>>> { Segs("rec-3", 1, 2), Segs("rec-2", 3), Segs("rec-1", 4, 4) }, 3, 20 * MB, null);
        Check(pick.Count == 5, "small recordings under the budget are all taken (" + pick.Count + ")");
        pick = Blackbox.PickForLogs(new List<List<KeyValuePair<string, long>>> { Segs("rec-3", 1), Segs("rec-2", 1), Segs("rec-1", 1), Segs("rec-0", 1) }, 3, 20 * MB, null);
        Check(pick.Count == 3 && !pick.Any(p => p.Contains("rec-0")), "only the newest three recordings are offered");
        // a join segment larger than what is left: the newest segment is still taken
        pick = Blackbox.PickForLogs(new List<List<KeyValuePair<string, long>>> { Segs("rec-y", 12, 3, 6) }, 3, 10 * MB, null);
        Check(string.Join(",", pick.Select(p => p.Substring(p.Length - 8)).ToArray()) == "s001.bbx,s002.bbx", "a join bigger than the budget is left out, the newest segments still go in (" + string.Join(",", pick.ToArray()) + ")");
        Check(Blackbox.PickForLogs(new List<List<KeyValuePair<string, long>>>(), 3, 20 * MB, null).Count == 0 && Blackbox.PickForLogs(new List<List<KeyValuePair<string, long>>> { null, Segs("rec-z") }, 3, 20 * MB, null).Count == 0, "no recordings: nothing, no exception");

        // on disk: real files of known sizes, an old recording past the date filter
        string folder = NewFolder("zipcap");
        Action<string, long, DateTime> make = (name, bytes, when) =>
        {
            string f = Path.Combine(folder, name);
            using (var fs = new FileStream(f, FileMode.Create)) fs.SetLength(bytes);
            File.SetLastWriteTimeUtc(f, when);
        };
        DateTime now = DateTime.UtcNow;
        make("rec-new.s000.bbx", 3 * MB, now.AddMinutes(-30)); make("rec-new.s001.bbx", 3 * MB, now.AddMinutes(-20)); make("rec-new.s002.bbx", 3 * MB, now.AddMinutes(-10));
        make("rec-mid.s000.bbx", 2 * MB, now.AddHours(-2));
        make("rec-old.s000.bbx", 1 * MB, now.AddDays(-5));
        var diskOut = new List<string>();
        var onDisk = Blackbox.FilesForLogs(folder, 3, 8 * MB, now.AddDays(-3), diskOut).Select(Path.GetFileName).ToList();
        Check(string.Join(",", onDisk.ToArray()) == "rec-new.s000.bbx,rec-new.s002.bbx,rec-mid.s000.bbx", "on disk: newest first, middle segment cut, an old recording skipped by date (" + string.Join(",", onDisk.ToArray()) + ")");
        Check(diskOut.Count == 1 && diskOut[0].StartsWith("rec-new.s001.bbx"), "on disk: the cut segment is named (" + string.Join("; ", diskOut.ToArray()) + ")");
        Check(Blackbox.FilesForLogs(folder, 3).Count == 5, "the old two-argument call still takes everything of the newest three");
        Check(Blackbox.FilesForLogs(Path.Combine(folder, "missing"), 3, 8 * MB, now, null).Count == 0, "a missing folder: nothing");
    }

    static int IndexOf(byte[] hay, byte[] needle)
    {
        for (int i = 0; i + needle.Length <= hay.Length; i++)
        {
            int j = 0;
            while (j < needle.Length && hay[i + j] == needle[j]) j++;
            if (j == needle.Length) return i;
        }
        return -1;
    }

    // ---------------------------------------------------------------- issue #4: player names are replaced at write time
    static void Names_hidden()
    {
        var n = new RecordingNames();
        byte[] hello = Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = "Bo", GameVersion = "2.1.7", ModVersion = "0.9.0", HasFingerprint = true, PlayerKey = "7656" });
        byte[] keep = (byte[])hello.Clone();
        Message h = Protocol.Decode(n.Clean(hello, true));
        Check(h.Text == RecordingNames.AliasOf("Bo") && h.GameVersion == "2.1.7" && h.ModVersion == "0.9.0", "Hello: a short name is replaced by its alias, the rest kept (" + h.Text + ")");
        Keys_and_addresses_hidden(h.PlayerKey);
        Check(hello.SequenceEqual(keep), "the sender's array is never changed");
        var lobby = new Message { Type = MsgType.Lobby, Area = "a" };
        lobby.Players.Add(new PlayerInfo { Id = 0, Name = "Ærin Høst" }); lobby.Players.Add(new PlayerInfo { Id = 3, Name = "Alice" });
        lobby.Party.Add(new PartySlot { UnitId = "u-amiri", Name = "Amiri", OwnerId = 3 });
        Message l = Protocol.Decode(n.Clean(Protocol.Encode(lobby), true));
        Check(l.Players.Count == 2 && l.Players[0].Id == 0 && l.Players[1].Id == 3 && l.Players.All(p => p.Name.StartsWith("P")) && l.Party[0].Name == "Amiri" && l.Party[0].OwnerId == 3,
            "Lobby: player names become aliases, ids and character names stay (" + string.Join(",", l.Players.Select(p => p.Name).ToArray()) + ")");
        var game = new Message { Type = MsgType.Game, Text = "leave.notice", Values = new Dictionary<string, string> { { "text", "Alice left; Ærin Høst is hosting" }, { "n", "1" } } };
        byte[] g0 = Protocol.Encode(game), g1 = n.Clean(g0, true);
        Message g = Protocol.Decode(g1);
        Check(g1.Length == g0.Length && g.Values["text"] == RecordingNames.Fitted(RecordingNames.AliasOf("Alice"), 5) + " left; " + RecordingNames.Fitted(RecordingNames.AliasOf("Ærin Høst"), System.Text.Encoding.UTF8.GetByteCount("Ærin Høst")) + " is hosting" && g.Values["n"] == "1",
            "other messages: every known name (also non-ASCII) is replaced at the same length and the message still decodes (" + g.Values["text"] + ")");
        byte[] note = Blackbox.EncodeValues("leave", new Dictionary<string, string> { { "text", "Alice came back" } });
        Check(IndexOf(n.Clean(note, false), System.Text.Encoding.UTF8.GetBytes("Alice")) < 0, "notes are cleaned too");
        byte[] bo = Protocol.Encode(new Message { Type = MsgType.Game, Text = "x", Values = new Dictionary<string, string> { { "Bo", "Bob" } } });
        Check(n.Clean(bo, true) == bo, "a name under four bytes is only replaced in Hello and Lobby (no stray replacements elsewhere)");
        var hn = new RecordingNames(); hn.Learn("host"); hn.Learn("beef");
        byte[] role = Blackbox.EncodeValues("h", new Dictionary<string, string> { { "role", "host" }, { "id", "beefcafe" } });
        Check(hn.Clean(role, false) == role, "protocol words and hex-only names are not replaced outside Hello and Lobby");
        Check(new RecordingNames().Clean(g0, true) == g0, "nothing known yet: the same array, no copy");
        RecordingNames.Enabled = false;
        try { Check(Protocol.Decode(n.Clean(Protocol.Encode(lobby), true)).Players[1].Name == "Alice", "switched off: names are kept"); }
        finally { RecordingNames.Enabled = true; }
    }

    // ---------------------------------------------------------------- issue #94: the player key and the other side's address
    static void Keys_and_addresses_hidden(string shortKeyInHello)
    {
        Check(shortKeyInHello != "7656" && shortKeyInHello.Length == 4 && shortKeyInHello.All(char.IsDigit) && shortKeyInHello == RecordingNames.KeyStandIn("7656"),
            "Hello: the player key is replaced by a stand-in of the same shape (" + shortKeyInHello + ")");
        const string id = "76561198012345678", id2 = "76561198012345679";
        string s1 = RecordingNames.KeyStandIn(id), s2 = RecordingNames.KeyStandIn(id2);
        Check(s1.Length == id.Length && s1.All(char.IsDigit) && s1[0] != '0' && s1 != id && s1 == RecordingNames.KeyStandIn(id) && s1 != s2,
            "a Steam ID's stand-in: 17 digits, not the ID, the same every time, different for another ID (" + s1 + ", " + s2 + ")");
        int same = 0; for (int i = 0; i < id.Length; i++) if (s1[i] == id[i]) same++;
        Check(same <= 8, "the stand-in does not keep the ID's digits (" + same + " of 17 in place)");
        string mixed = RecordingNames.KeyStandIn("dev-Ab12");
        Check(mixed.Length == 8 && mixed[3] == '-' && char.IsLower(mixed[0]) && char.IsUpper(mixed[4]) && char.IsLower(mixed[5]) && char.IsDigit(mixed[6]) && mixed != "dev-Ab12", "letters stay letters, digits digits, other signs stay (" + mixed + ")");
        Check(RecordingNames.KeyStandIn("") == "" && RecordingNames.KeyStandIn("--") != "--", "an empty key stays empty; a key without letters or digits still changes");
        bool never = true; for (int i = 0; i < 2000 && never; i++) { string k = i.ToString(); if (RecordingNames.KeyStandIn(k) == k) never = false; }
        Check(never, "a stand-in is never the key itself (0..1999)");

        // two recorders (host and client) learn the key from the same Hello: equal keys stay equal, and the key is
        // replaced in later records too
        var hostSide = new RecordingNames(); var clientSide = new RecordingNames();
        byte[] hello = Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = "", HasFingerprint = true, PlayerKey = id });
        Message a = Protocol.Decode(hostSide.Clean(hello, true)), b = Protocol.Decode(clientSide.Clean(hello, true));
        Check(a.PlayerKey == s1 && b.PlayerKey == s1 && a.Text == "", "a Hello without a name: the key is still replaced, the same on both sides");
        var later = new Message { Type = MsgType.Game, Text = "x.note", Values = new Dictionary<string, string> { { "who", "player " + id + " came back" }, { "n", "7" } } };
        byte[] l0 = Protocol.Encode(later), l1 = hostSide.Clean(l0, true);
        Message lm = Protocol.Decode(l1);
        Check(l1.Length == l0.Length && lm.Values["who"] == "player " + s1 + " came back" && lm.Values["n"] == "7", "a known key is replaced in other messages too, at the same length (" + lm.Values["who"] + ")");
        var shortKey = new RecordingNames(); shortKey.LearnKey("7656");
        byte[] plain = Protocol.Encode(new Message { Type = MsgType.Game, Text = "x", Values = new Dictionary<string, string> { { "gold", "76561" } } });
        Check(shortKey.Clean(plain, true) == plain, "a key under eight bytes is only replaced in Hello (no stray replacements in numbers)");

        // the transport's texts: only the port stays
        Check(RecordingNames.NoAddress("192.168.1.20:51234") == "remote:51234", "an IPv4 address and port: " + RecordingNames.NoAddress("192.168.1.20:51234"));
        Check(RecordingNames.NoAddress("[fe80::1c2d:3e4f%en0]:7777") == "remote:7777" && RecordingNames.NoAddress("[::ffff:10.0.0.7]:7777") == "remote:7777", "an IPv6 address and port: " + RecordingNames.NoAddress("[fe80::1c2d:3e4f%en0]:7777") + ", " + RecordingNames.NoAddress("[::ffff:10.0.0.7]:7777"));
        string t1 = RecordingNames.NoAddress("Could not connect to my-pc.example.org:7777: no answer in 10 s (timed out)");
        Check(t1 == "Could not connect to remote:7777: no answer in 10 s (timed out)", "a host name after 'connect to': " + t1);
        string t2 = RecordingNames.NoAddress("Could not connect to 203.0.113.9:7777: Connection refused 203.0.113.9:7777");
        Check(t2 == "Could not connect to remote:7777: Connection refused remote:7777", "an address inside the system's own message: " + t2);
        string t3 = RecordingNames.NoAddress("Accept failed: 2001:db8:0:0:0:0:2:1 closed");
        Check(t3 == "Accept failed: remote closed", "a bare IPv6 address: " + t3);
        Check(RecordingNames.NoAddress("Could not connect: the host did not answer through Steam") == "Could not connect: the host did not answer through Steam" && RecordingNames.NoAddress(null) == "" && RecordingNames.NoAddress("refused at 12:30:45") == "refused at 12:30:45",
            "texts without an address are kept as they are");
    }

    static void Cap_rotation_and_failures()
    {
        string folder = NewFolder("cap");
        Blackbox.Folder = folder; Blackbox.SegmentBytes = 8192; Blackbox.SessionBytes = 3 * 8192; Blackbox.KeepSessions = 3;
        var game = new FakeGame("bb-cap");
        BlackboxRecorder lastRec = null; ITransport lastT = null;
        for (int k = 0; k < 5; k++)
        {
            var inner = new BbNullLanes();
            ITransport t = Blackbox.Wrap(inner, "host", game, () => 0, c => c);
            if (k == 0) Check(t is BlackboxLanesTransport && t is ISendLanes, "a transport with a bulk lane keeps it under the recorder");
            for (int i = 0; i < 300; i++) t.Send(1, Protocol.Encode(new Message { Type = MsgType.Game, Text = "bb.fill", Values = new Dictionary<string, string> { { "i", i.ToString() }, { "pad", new string('x', 200) } } }));
            ((ISendLanes)t).SendBulk(2, Protocol.Encode(new Message { Type = MsgType.Game, Text = "bb.bulk" }));
            if (k == 0) Check(inner.Sent == 300 && inner.Bulk == 1, "every message still reaches the transport");
            lastRec = Blackbox.Of(t); lastT = t;
            if (k < 4) t.Dispose();
            Thread.Sleep(20);   // distinct write times for the newest-first order
        }
        var sessions = Blackbox.Sessions(folder);
        var files = sessions[0].Value;
        long bytes = files.Sum(f => new FileInfo(f).Length);
        Check(sessions.Count == 3, "only the newest 3 recordings are kept (" + sessions.Count + ")");
        Check(files.Any(f => f.EndsWith(".s000.bbx")) && files.Count <= 4 && lastRec.SegmentsDeleted > 0 && bytes <= Blackbox.SessionBytes + Blackbox.SegmentBytes, "within one recording: the first segment kept, older middle ones deleted at the cap (" + files.Count + " files, " + bytes + " bytes, " + lastRec.SegmentsDeleted + " deleted)");
        // more of the same payloads: one send to two players is stored once; a save piece is elided; a huge one is cut
        byte[] snap = Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = "a", Units = new FakeGame("x").Snapshot() });
        long before = lastRec.BytesWritten;
        lastT.Send(1, snap); lastT.Send(2, snap);
        long two = lastRec.BytesWritten - before;
        lastT.Send(1, Protocol.Encode(new Message { Type = MsgType.SaveChunk, Bytes = new byte[100000] }));
        Blackbox.MaxPayloadBytes = 1000;
        lastT.Send(1, Protocol.Encode(new Message { Type = MsgType.Game, Text = "bb.huge", Values = new Dictionary<string, string> { { "pad", new string('y', 5000) } } }));
        Blackbox.MaxPayloadBytes = 256 * 1024;
        long total = lastRec.BytesWritten - before;
        lastT.Dispose();
        var r = Recording.Load(files[0]);
        var tail = r.Entries.Where(e => e.Kind == RecKind.Send).Reverse().Take(4).Reverse().ToList();
        Check(two < 2 * snap.Length + 80 && tail.Count == 4 && tail[0].Payload.SequenceEqual(snap) && tail[1].Payload.SequenceEqual(snap) && tail[1].Player == 2, "the host's same message to two players is stored once and read back twice (" + two + " bytes for 2 x " + snap.Length + ")");
        Check(tail[2].Elided && tail[2].Msg != null && tail[2].Msg.Type == MsgType.SaveChunk && tail[2].Msg.Bytes.Length == 100000 && tail[3].Truncated && tail[3].Summary().Contains("cut") && total < 2 * snap.Length + 1000 + 300 + 4 * 80,
            "a save piece is kept as its length only, a payload over the limit is cut (" + total + " bytes for these 4)");
        Check(r.Problems.Any(p => p.Contains("deleted to keep the size cap")) && r.Entries[0].Kind == RecKind.Header && r.Entries.Any(e => e.Kind == RecKind.Send && e.Bulk && e.Topic == "bb.bulk"), "reading a capped recording reports the gap; the bulk lane is marked (" + string.Join("; ", r.Problems.ToArray()) + ")");

        // I/O failure in the middle: the recorder stops, logs one line, the session's messages still go out
        string gone = NewFolder("gone");
        Blackbox.Folder = gone;
        var g2 = new FakeGame("bb-io");
        var net = new BbNullNet();
        ITransport w = Blackbox.Wrap(net, "client", g2, () => 0, c => 0);
        Directory.Delete(gone, true);
        bool threw = false;
        try { for (int i = 0; i < 300; i++) w.Send(0, Protocol.Encode(new Message { Type = MsgType.Game, Text = "bb.fill", Values = new Dictionary<string, string> { { "pad", new string('z', 200) } } })); w.Dispose(); }
        catch (Exception ex) { threw = true; Console.WriteLine("      " + ex); }
        BlackboxRecorder dead = Blackbox.Of(w);
        Check(!threw && net.Sent == 300 && dead != null && !dead.Active && g2.Logs.Count(l => l.StartsWith("Co-op: session recording stopped")) == 1, "a write failure (folder deleted) stops the recorder with one log line; nothing is thrown, every message still sent (" + string.Join(" | ", g2.Logs.Where(l => l.Contains("recording")).ToArray()) + ")");

        // a folder that cannot be made: not wrapped at all
        string file = Path.Combine(NewFolder("file"), "plain");
        File.WriteAllText(file, "x");
        Blackbox.Folder = file;
        var g3 = new FakeGame("bb-nofolder"); var n3 = new BbNullNet();
        Check(ReferenceEquals(Blackbox.Wrap(n3, "host", g3, () => 0, c => 0), n3) && g3.Logs.Any(l => l.StartsWith("Co-op: session recording off")), "a folder that cannot be made: the transport is used as it is, one log line");

        // the switch
        Blackbox.Folder = NewFolder("switch");
        var n4 = new BbNullNet();
        FeatureSwitches.Set(FeatureSwitches.Recording, false);
        Check(ReferenceEquals(Blackbox.Wrap(n4, "host", game, () => 0, c => 0), n4), "switched off: nothing is recorded");
        FeatureSwitches.Set(FeatureSwitches.Recording, true);
        ITransport w4 = Blackbox.Wrap(n4, "host", game, () => 0, c => 0);
        BlackboxRecorder r4 = Blackbox.Of(w4);
        FeatureSwitches.Set(FeatureSwitches.Recording, false);
        w4.Send(1, new byte[] { (byte)MsgType.Ready });
        Check(r4 != null && !r4.Active && Blackbox.Current == null && n4.Sent == 1, "switched off during a session: the recording ends at once, messages still go out");
        FeatureSwitches.Set(FeatureSwitches.Recording, true);
        Check(FeatureSwitches.Find("recording") != null && FeatureSwitches.Find("recording").Label == "Session recording" && FeatureSwitches.On("recording"), "the switch 'Session recording' exists and is on by default");
        Blackbox.Folder = null;
        var n5 = new BbNullNet();
        Check(ReferenceEquals(Blackbox.Wrap(n5, "host", game, () => 0, c => 0), n5), "no folder (tests, or before the mod set it): nothing is recorded");
        Blackbox.SegmentBytes = 10L * 1024 * 1024; Blackbox.SessionBytes = 50L * 1024 * 1024; Blackbox.KeepSessions = 5;
    }

    // ---------------------------------------------------------------- what it costs per message
    static void Cost()
    {
        Blackbox.Folder = NewFolder("cost");
        var game = new FakeGame("bb-cost");
        var rnd = new Random(9);
        var big = new byte[64][]; var small = new byte[64][];
        for (int i = 0; i < 64; i++)
        {
            var units = Enumerable.Range(0, 20).Select(u => new UnitSnapshot { UnitId = "unit-" + u + "-" + i, X = (float)rnd.NextDouble(), Damage = rnd.Next(50), HasBuffs = true, Buffs = new List<BuffSnapshot> { new BuffSnapshot { Guid = Guid.NewGuid().ToString("N"), SecondsLeft = 3 } } }).ToList();
            big[i] = Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = "area", Units = units });
            small[i] = Protocol.Encode(new Message { Type = MsgType.Command, Command = new CommandMsg { UnitId = "u-" + i, Kind = CommandKind.Move, HasPoint = true } });
        }
        const int N = 40000;
        var raw = new BbNullNet();
        ITransport rec = Blackbox.Wrap(new BbNullNet(), "host", game, () => 1.0, c => 1);
        Func<ITransport, byte[][], double> time = (t, set) =>
        {
            for (int i = 0; i < 2000; i++) t.Send(1, set[i & 63]);   // warm up
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < N; i++) t.Send(1, set[i & 63]);
            return sw.Elapsed.TotalMilliseconds * 1000.0 / N;
        };
        double rawBig = time(raw, big), recBig = time(rec, big), rawSmall = time(raw, small), recSmall = time(rec, small);
        BlackboxRecorder r = Blackbox.Of(rec);
        rec.Dispose();
        double perBig = recBig - rawBig, perSmall = recSmall - rawSmall;
        Console.WriteLine("      cost per message recorded: " + perSmall.ToString("0.00") + " us for a " + small[0].Length + "-byte order, " + perBig.ToString("0.00") + " us for a " + big[0].Length + "-byte snapshot (" + r.Records + " records, " + (r.BytesWritten / 1024) + " KB written)");
        Check(perSmall < 20 && perBig < 60, "recording costs little per message (" + perSmall.ToString("0.00") + " us small, " + perBig.ToString("0.00") + " us for " + big[0].Length + " bytes)");
        Blackbox.Folder = null;
    }
}

// Thread "blackbox": the session recorder, its file format, the timeline, replay and comparison. Ports 12620-12639.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>The tests' fake game for a replay: its state summary is the one recorded at that moment, when there is one.</summary>
class ReplayFakeGame : FakeGame, IGame
{
    public DigestFeed Feed;
    /// <summary>Issue #56: when set, in-a-game, area, saving and conversation are the recorded ones at the replayed time.</summary>
    public GameTrack Track;
    /// <summary>The replayed session time of each order carried out here (-1 without a track).</summary>
    public List<double> ExecutedAt = new List<double>();
    public ReplayFakeGame(string n) : base(n) { }
    GameState Now { get { return Track == null ? null : Track.Current; } }
    bool IGame.InGame { get { GameState g = Now; return g != null ? g.InGame : base.InGame; } }
    string IGame.AreaId { get { GameState g = Now; return g != null && g.Full && g.InGame && g.Area != "" ? g.Area : base.AreaId; } }
    bool IGame.SaveInProgress { get { GameState g = Now; return g != null && g.Full ? g.Saving : base.SaveInProgress; } }
    bool IGame.StoryBusy { get { GameState g = Now; return g != null && g.Full ? g.Story : base.StoryBusy; } }
    /// <summary>A track used only as the replay's clock (a replay without the game's states).</summary>
    public GameTrack ClockOnly;
    void IGame.Execute(CommandMsg c) { GameTrack t = Track ?? ClockOnly; ExecutedAt.Add(t == null ? -1 : t.Now); base.Execute(c); }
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
    static void Run(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += Dt) { Clock += Dt; foreach (var x in s) x.Update(Dt); TW.Nap(1); } }
    static readonly List<string> _folders = new List<string>();
    static string NewFolder(string tag) { string d = TestTemp.New("bb-" + tag); Directory.CreateDirectory(d); _folders.Add(d); return d; }

    public static int Run()
    {
        // 2026-12-06: every opt-in is on by default now; this suite measures whole snapshots, so it pins snapdelta off (SnapdeltaTest covers the delta path)
        FeatureSwitches.Set(FeatureSwitches.SnapDelta, false);
        try { return RunPinned(); } finally { FeatureSwitches.Set(FeatureSwitches.SnapDelta, true); }
    }
    static int RunPinned()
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
            Log_names_scrubbed();
            Cost();
            Reconnect_attempts_keep_the_dropped_session();
            Pruning_spares_what_is_being_recorded();
            Stopped_recording_starts_again();
            Reconnects_keep_the_first_recording();
            Game_track();
        }
        catch (Exception ex) { Check(false, "no exception escapes the blackbox tests (" + ex + ")"); }
        finally
        {
            Blackbox.Folder = oldFolder; Blackbox.SegmentBytes = seg; Blackbox.SessionBytes = cap; Blackbox.KeepSessions = keep; Blackbox.MaxPayloadBytes = maxPayload;
            Blackbox.TimeSource = oldTime; Blackbox.ExtraHeader = oldExtra; Blackbox.Current = null;
            Blackbox.SpareSeconds = 300; Blackbox.WatchSeconds = 10; Blackbox.MaxRestarts = 3; Blackbox.GameTrackOn = true;
            FeatureSwitches.Set(FeatureSwitches.Recording, true);
            // COOP_BB_KEEP=1 keeps the recordings (to try tools/replay on them)
            if (Environment.GetEnvironmentVariable("COOP_BB_KEEP") != "1") foreach (string d in _folders) try { Directory.Delete(d, true); } catch (Exception) { }
            else Console.WriteLine("      recordings kept in: " + string.Join(" ", _folders.ToArray()));
        }
        Console.WriteLine(failed == 0 ? "BLACKBOX ALL PASSED" : "BLACKBOX " + failed + " FAILED");
        return failed;
    }

    static string _hostFile, _clientFile;

    // ---------------------------------------------------------------- issue #56: the game-state track
    /// <summary>A recorded host and client over an in-memory link: the host saves for 4 s (not in a game) while the client sends two orders.</summary>
    static Recording[] Track_session(string tag, bool trackOn, out int executedDuringSave, out int executedAfter)
    {
        string folder = NewFolder(tag);
        Blackbox.Folder = folder; Blackbox.TimeSource = () => Clock; Blackbox.GameTrackOn = trackOn;
        FeatureSwitches.Set(FeatureSwitches.Recording, true);
        var hg = new FakeGame("bb-gt-h" + tag); var cg = new FakeGame("bb-gt-c" + tag);
        var host = new Session(hg) { AutoSendSaves = false }; var c = new Session(cg);
        MemLink[] pair = MemLink.Pair();
        host.StartHost(pair[0], "Hosty", "hosting"); c.Join(pair[1], "Cleo", "joining");
        for (int i = 0; i < 200 && !c.Welcomed; i++) { Clock += Dt; host.Update(Dt); c.Update(Dt); }
        host.Assign("u-amiri", c.LocalId); Run(2, host, c);
        hg.SaveInProgress = true; hg.InGame = false; Run(0.5, host, c);
        for (int i = 0; i < 2; i++) { c.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true, X = 40 + i }); Run(1, host, c); }
        Run(1.5, host, c);
        executedDuringSave = hg.Executed.Count;
        hg.SaveInProgress = false; hg.InGame = true; Run(3, host, c);
        executedAfter = hg.Executed.Count;
        hg.StoryBusy = true; Run(1, host, c); hg.StoryBusy = false; hg.AreaId = "Camp"; cg.AreaId = "Camp"; Run(8, host, c);
        host.Stop(); Run(1, c); c.Stop();
        Blackbox.GameTrackOn = true;
        Recording hr = null, cr = null;
        foreach (var g in Blackbox.Sessions(folder)) { var r = Recording.Load(g.Value[0]); if (r.Role == "host") hr = r; else cr = r; }
        return new[] { hr, cr };
    }

    static void Game_track()
    {
        int during, after;
        Recording[] recs = Track_session("track", true, out during, out after);
        Recording hr = recs[0], cr = recs[1];
        if (hr == null || cr == null) { Check(false, "#56: a host and a client recording"); return; }
        Check(during == 0 && after == 2, "#56: the recorded host carried out neither order while it saved, and both once it was back (" + during + ", " + after + ")");
        GameTrack track = hr.GameTrack();
        var st = track.States;
        string all = string.Join(" / ", st.Select(x => x.Describe()).ToArray());
        Check(!track.FromAlive && st.Count >= 5 && st[0].InGame && st[0].Area == "Oleg" && !st[1].InGame && st[1].Saving && st[2].InGame && !st[2].Saving,
            "#56: the host's recording has the game's states, with two notes around the save (" + all + ")");
        Check(st.Any(x => x.Story) && st.Last().Area == "Camp" && st.Last().InGame && !st.Last().Story, "#56: a conversation and the new area are in the track too");
        Check(Math.Abs((st[2].SessionTime - st[1].SessionTime) - 4.0) < 0.2 && track.At(st[1].SessionTime + 1).Saving && track.At(st[0].SessionTime - 1) == null && track.NextChangeAfter(st[1].SessionTime) == st[2].SessionTime,
            "#56: the save lasts 4 s of session time in the track; At and NextChangeAfter answer by time");
        Check(cr.GameTrack().States.Count >= 2 && cr.GameTrack().States.All(x => x.InGame), "#56: the client's recording has its own track (in a game throughout)");

        var info = GameTrack.InfoLines(hr);
        string infoText = string.Join(" | ", info.ToArray());
        Check(info.Any(l => l.StartsWith("received while not in a game: ") && l.Contains(" message(s)")) && info.Contains("  Command 2 (saving)") && !info.Any(l => l.Contains("leave.alive") || l.Contains("Snapshot")), "#56: info counts what was received while not in a game, by kind and cause (" + infoText + ")");
        Check(info.Any(l => l.StartsWith("frames: ") && l.Contains("mean 50 ms") && l.Contains("0 at the 1 s cap")), "#56: info sums up the recorded frame times (" + infoText + ")");
        Check(GameTrack.InfoLines(cr).Contains("received while not in a game: nothing (periodic messages and status lines not counted)"), "#56: nothing of the kind on the client");
        Check(GameTrack.IsStatus("Game recover.light") && GameTrack.IsStatus("Game party.xp") && GameTrack.IsStatus("Game " + Session.ClockTopic)
            && !GameTrack.IsStatus("Command") && !GameTrack.IsStatus("Game item.use") && !GameTrack.IsStatus("Game levelup") && !GameTrack.IsStatus("Game recover.ask")
            && !GameTrack.StatusTopics.Any(t => t.EndsWith(".ask") || t.EndsWith(".answer") || t.EndsWith(".pack")),
            "#329 item 3: low-rate status lines (recover.light, party.xp, log.clock ...) have their own list; orders and requests are never in it");
        var stat = new Dictionary<string, int>();
        var orders = GameTrack.ReceivedOutOfGame(hr, stat);
        Check(orders.ContainsKey("Command (saving)") || orders.Keys.Any(k => k.StartsWith("Command")), "#329 item 3: orders received while not in a game are still counted with the status lines split off (" + string.Join(", ", orders.Keys.ToArray()) + ")");
        Check(!orders.Keys.Any(k => GameTrack.IsStatus(k.Substring(0, k.LastIndexOf(" (", StringComparison.Ordinal)))), "#329 item 3: no status line among the orders and requests");
        var quiet = BlackboxTimeline.Lines(hr, new TimelineFilter { Quiet = true });
        var full = BlackboxTimeline.Lines(hr);
        Check(quiet.Any(l => l.Contains("game: not in a game (saving)")) && quiet.Any(l => l.Contains("game: in Oleg")) && quiet.Any(l => l.Contains("game: in Oleg (conversation or cutscene)")) && quiet.Any(l => l.Contains("game: in Camp")),
            "#56: the timeline shows the game's states in words, also with --quiet");
        Check(full.Any(l => l.Contains("frames: n=")) && !quiet.Any(l => l.Contains("frames: n=")), "#56: the frame-time notes are in the full timeline only");

        // replay as host: with the track the orders meet a host that is saving, as recorded; without it they are carried out at once
        double saveEnd = st[2].SessionTime;
        var with = new ReplayFakeGame("bb-gt-r1"); with.Feed = BlackboxReplay.FeedFor(hr); with.Track = hr.GameTrack();
        var r1 = BlackboxReplay.Run(hr, with, "host", with.Feed, s => s.AutoSendSaves = false, Dt, with.Track);
        Check(with.ExecutedAt.Count == 2 && with.ExecutedAt.All(t => t >= saveEnd - 1e-3) && with.ExecutedAt.All(t => t < saveEnd + 1), "#56: replayed with the track, neither order is carried out while the host saves; both right after, as recorded (at " + string.Join(", ", with.ExecutedAt.Select(t => (t - saveEnd).ToString("0.00")).ToArray()) + " s from the save's end)");
        Check(r1.Notes.Any(n => n.StartsWith("game-state track: " + st.Count + " state(s)")), "#56: the replay says it played the track back");
        var without = new ReplayFakeGame("bb-gt-r2"); without.Feed = BlackboxReplay.FeedFor(hr); without.ClockOnly = new GameTrack();
        var r2 = BlackboxReplay.Run(hr, without, "host", without.Feed, s => s.AutoSendSaves = false, Dt, without.ClockOnly);
        Check(without.ExecutedAt.Count == 2 && without.ExecutedAt.All(t => t < saveEnd - 1), "#56: replayed without the track, both orders are carried out during the recorded save: the track makes the difference (at " + string.Join(", ", without.ExecutedAt.Select(t => (t - saveEnd).ToString("0.00")).ToArray()) + " s)");
        Check(r2.Notes.Any(n => n.Contains("no game-state track")), "#56: and the replay says the game's states were not played back");
        Check(r1.SentReplayed > 0 && Math.Abs(r1.SentRecorded - r1.SentReplayed) <= Math.Abs(r2.SentRecorded - r2.SentReplayed) + 2, "#56: the replay with the track sends about what was recorded (" + r1.SentRecorded + " recorded, " + r1.SentReplayed + " with, " + r2.SentReplayed + " without)");
        var crg = new ReplayFakeGame("bb-gt-r3"); crg.Feed = BlackboxReplay.FeedFor(cr); crg.Track = cr.GameTrack();
        var r3 = BlackboxReplay.Run(cr, crg, null, crg.Feed, null, Dt, crg.Track);
        Check(r3.Delivered == r3.Incoming && r3.ChecksMatching == r3.ChecksCompared, "#56: the client's recording replays with its track too (" + r3.Delivered + "/" + r3.Incoming + " events, " + r3.ChecksMatching + "/" + r3.ChecksCompared + " checks)");

        // a recording as older builds wrote it: no notes, the own keep-alives say in a game or not
        Recording[] old = Track_session("oldtrack", false, out during, out after);
        Recording oh = old[0];
        if (oh == null) { Check(false, "#56: an old-format host recording"); return; }
        GameTrack ot = oh.GameTrack();
        Check(!oh.Entries.Any(e => e.Kind == RecKind.Note && e.Msg != null && (e.Msg.Text == GameTrack.Topic || e.Msg.Text == GameTrack.FramesTopic)), "#56: with the track off nothing new is recorded (an older build's recording)");
        Check(ot.FromAlive && ot.States.Count == 3 && ot.States[0].InGame && !ot.States[1].InGame && ot.States[2].InGame && !ot.States[1].Full && ot.States[1].Describe() == "not in a game",
            "#56: its track falls back to the own keep-alives: in a game or not, nothing else (" + string.Join(" / ", ot.States.Select(x => x.Describe()).ToArray()) + ")");
        var oinfo = GameTrack.InfoLines(oh);
        Check(oinfo[0].Contains("an older build") && oinfo.Contains("  Command 2 (cause not recorded)"), "#56: info still counts the orders received while not in a game, and says the cause is not known (" + string.Join(" | ", oinfo.ToArray()) + ")");
        var og = new ReplayFakeGame("bb-gt-r4"); og.Feed = BlackboxReplay.FeedFor(oh); og.Track = ot;
        var r4 = BlackboxReplay.Run(oh, og, "host", og.Feed, s => s.AutoSendSaves = false, Dt, og.Track);
        Check(r4.Notes.Any(n => n.Contains("an older build") && n.Contains("keep-alives")) && og.ExecutedAt.All(t => t >= ot.States[2].SessionTime - 1e-3), "#56: the replay says so in its notes, and carries out no order while the host was not in a game (" + og.ExecutedAt.Count + " carried out)");
        Check(new Recording().GameTrack().States.Count == 0 && GameTrack.InfoLines(new Recording())[0].Contains("none"), "#56: an empty recording has an empty track");
    }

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

    // ---------------------------------------------------------------- issue #125: pruning deleted a recording that was being written
    static byte[] Fill(int i) { return Protocol.Encode(new Message { Type = MsgType.Game, Text = "bb.fill", Values = new Dictionary<string, string> { { "i", i.ToString() }, { "pad", new string('x', 100) } } }); }

    /// <summary>One recording with contact (something came in), open or closed again.</summary>
    static ITransport Recorded(string role, FakeGame game, bool close)
    {
        var inner = new BbNullNet();
        ITransport t = Blackbox.Wrap(inner, role, game, () => 0, c => c);
        inner.In.Enqueue(new NetEvent { Kind = NetEventKind.Data, ConnId = 0, Data = Fill(0) });
        NetEvent e; t.TryDequeue(out e);
        t.Send(0, Fill(1));
        if (close) t.Dispose(); else Blackbox.Of(t).Flush();
        TW.Nap(15);   // distinct write times for the newest-first order
        return t;
    }

    static void Pruning_spares_what_is_being_recorded()
    {
        string folder = NewFolder("spare");
        Blackbox.Folder = folder; Blackbox.KeepSessions = 5; Blackbox.SegmentBytes = 10L * 1024 * 1024; Blackbox.SessionBytes = 50L * 1024 * 1024;
        Blackbox.WatchSeconds = 1000;
        FeatureSwitches.Set(FeatureSwitches.Recording, true);
        var game = new FakeGame("bb-spare");
        // a host recording is being written; six client recordings come and go in the same folder (one-machine tests)
        ITransport host = Recorded("host", game, false);
        BlackboxRecorder hr = Blackbox.Of(host);
        string hostFile = hr.CurrentFile;
        for (int k = 0; k < 6; k++) Recorded("client", game, true);
        long before = File.Exists(hostFile) ? new FileInfo(hostFile).Length : -1;
        for (int i = 0; i < 50; i++) host.Send(1, Fill(i));
        hr.Flush();
        long after = File.Exists(hostFile) ? new FileInfo(hostFile).Length : -1;
        var keys = Blackbox.Sessions(folder).Select(kv => kv.Key).ToList();
        Check(before > 0 && after > before && hr.Active, "#125: six client recordings later the host's recording is still in the folder and still growing (" + before + " -> " + after + " bytes)");
        Check(keys.Count(k => Blackbox.NameRole(k) == "client") == 5 && keys.Count(k => Blackbox.NameRole(k) == "host") == 1, "#125: the newest 5 are kept per role (" + keys.Count(k => Blackbox.NameRole(k) == "client") + " client, " + keys.Count(k => Blackbox.NameRole(k) == "host") + " host)");
        host.Dispose();

        // same role: recordings this process has open are never pruned, closed ones are
        string f2 = NewFolder("spare2");
        Blackbox.Folder = f2; Blackbox.KeepSessions = 2;
        var open = new List<ITransport>();
        for (int k = 0; k < 4; k++) open.Add(Recorded("host", game, false));
        Check(open.All(t => File.Exists(Blackbox.Of(t).CurrentFile)), "#125: four recordings open at once with 2 kept: none is deleted while it is being written (" + open.Count(t => File.Exists(Blackbox.Of(t).CurrentFile)) + " of 4 there)");
        foreach (ITransport t in open) { t.Dispose(); TW.Nap(15); }
        ITransport last = Recorded("host", game, false);
        Check(Blackbox.Sessions(f2).Count == 2, "#125: once they are closed the usual rule applies again (" + Blackbox.Sessions(f2).Count + " recordings, 2 kept)");
        last.Dispose();

        // another process's recording: spared while it was written to lately, pruned once it is old
        string f3 = NewFolder("spare3");
        Blackbox.Folder = f3; Blackbox.KeepSessions = 2;
        int otherPid = Process.GetCurrentProcess().Id + 1;
        string other = Path.Combine(f3, "rec-20261130-000000-client-" + otherPid + "-abcdef.s000.bbx");
        File.WriteAllBytes(other, Blackbox.Magic);
        TW.Nap(15);
        for (int k = 0; k < 3; k++) Recorded("client", game, true);
        bool spared = File.Exists(other);
        File.SetLastWriteTimeUtc(other, DateTime.UtcNow.AddMinutes(-10));
        Recorded("client", game, true);
        Check(spared && !File.Exists(other), "#125: another copy's recording written to in the last minutes is left alone; an old one is pruned (" + spared + ", " + !File.Exists(other) + ")");
        Check(Blackbox.NameRole("rec-20261130-101500-host-1234-abcdef") == "host" && Blackbox.NamePid("rec-20261130-101500-host-1234-abcdef") == 1234 && Blackbox.NameRole("rec-odd") == "" && Blackbox.NamePid("rec-odd") == -1, "#125: role and process id are read from a recording's name");
        Blackbox.KeepSessions = 5; Blackbox.WatchSeconds = 10;
    }

    static void Stopped_recording_starts_again()
    {
        string folder = NewFolder("again");
        Blackbox.Folder = folder; Blackbox.KeepSessions = 5; Blackbox.WatchSeconds = 0; Blackbox.MaxRestarts = 3;
        FeatureSwitches.Set(FeatureSwitches.Recording, true);
        var game = new FakeGame("bb-again");
        var inner = new BbNullNet();
        ITransport t = Blackbox.Wrap(inner, "host", game, () => 0, c => c);
        BlackboxRecorder first = Blackbox.Of(t);
        // the host's name is learned from the lobby before the file goes
        t.Send(1, Protocol.Encode(new Message { Type = MsgType.Lobby, Players = new List<PlayerInfo> { new PlayerInfo { Id = 0, Name = "Hostname Secret" } } }));
        for (int i = 0; i < 20; i++) t.Send(1, Fill(i));
        t.Poll();
        Check(ReferenceEquals(Blackbox.Of(t), first) && first.Active, "#125: a recording whose file is there is left alone by the check");
        File.Delete(first.CurrentFile);   // what the pruning of another copy did
        t.Poll();
        BlackboxRecorder second = Blackbox.Of(t);
        for (int i = 0; i < 20; i++) t.Send(1, Fill(i));
        t.Send(1, Protocol.Encode(new Message { Type = MsgType.Game, Text = "bb.say", Values = new Dictionary<string, string> { { "text", "Hostname Secret says hello" } } }));
        if (second != null) second.Flush();
        bool fresh = second != null && !ReferenceEquals(second, first) && second.Active && File.Exists(second.CurrentFile) && new FileInfo(second.CurrentFile).Length > 2000;
        Check(fresh && ReferenceEquals(Blackbox.Current, second), "#125: the file was deleted under the recorder: a new recording starts and is written to (" + (second != null ? second.Describe() : "none") + ")");
        Check(game.Logs.Count(l => l.StartsWith("Co-op: session recording started again")) == 1, "#125: one log line says so (" + string.Join(" | ", game.Logs.Where(l => l.Contains("again")).ToArray()) + ")");
        if (fresh)
        {
            Recording r = Recording.Load(second.CurrentFile);
            bool note = r.Entries.Any(e => e.Kind == RecKind.Note && e.Msg != null && e.Msg.Text == "continues" && e.Msg.Values != null && e.Msg.Values.ContainsKey("of") && e.Msg.Values["of"] == first.SessionKeyName);
            string text;   // the recorder still has the file open: Windows refuses File.ReadAllText, so share it
            using (var fs = new FileStream(second.CurrentFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs, System.Text.Encoding.UTF8)) text = sr.ReadToEnd();
            bool clean = !text.Contains("Hostname Secret");
            Check(note && clean, "#125: the new recording names the one it continues and keeps hiding the players' names (" + note + ", " + clean + ")");
        }
        else Check(false, "#125: the new recording names the one it continues and keeps hiding the players' names");
        // not for ever: at most MaxRestarts new recordings in one session
        for (int k = 0; k < 5; k++) { BlackboxRecorder cur = Blackbox.Of(t); if (cur.Active) File.Delete(cur.CurrentFile); t.Poll(); t.Send(1, Fill(k)); }
        var bt = (BlackboxTransport)t;
        Check(bt.Restarts == 3 && game.Logs.Count(l => l.StartsWith("Co-op: session recording started again")) == 3, "#125: one session starts a new recording at most 3 times (" + bt.Restarts + ")");
        t.Dispose();
        t.Poll();
        Check(!Blackbox.Of(t).Active && Blackbox.Current == null, "#125: a session that stopped does not start recording again");

        // stopped for another reason (here: switched off and on again): the next check, or the next player who connects, starts it again
        Blackbox.WatchSeconds = 1000;
        var inner2 = new BbNullNet();
        ITransport t2 = Blackbox.Wrap(inner2, "host", game, () => 0, c => c);
        BlackboxRecorder a2 = Blackbox.Of(t2);
        t2.Poll();
        FeatureSwitches.Set(FeatureSwitches.Recording, false);
        t2.Poll();
        bool offStays = !Blackbox.Of(t2).Active;
        FeatureSwitches.Set(FeatureSwitches.Recording, true);
        t2.Poll();
        bool notYet = !Blackbox.Of(t2).Active;   // the check is not due
        inner2.In.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = 1, Text = "connected" });
        NetEvent ev; t2.TryDequeue(out ev);
        BlackboxRecorder b2 = Blackbox.Of(t2);
        b2.Flush();
        Check(offStays && notYet && !ReferenceEquals(a2, b2) && b2.Active && Recording.Load(b2.CurrentFile).Entries.Any(e => e.Kind == RecKind.Connected), "#125: a stopped recorder starts again when a player connects, and records that (" + offStays + ", " + notYet + ", " + b2.Describe() + ")");
        t2.Dispose();
        Blackbox.WatchSeconds = 10;
    }

    /// <summary>The follow-up of PR #81: every successful reconnect is a new recording; they must not prune the first one of the session (the join).</summary>
    static void Reconnects_keep_the_first_recording()
    {
        string folder = NewFolder("chain");
        Blackbox.Folder = folder; Blackbox.KeepSessions = 3; Blackbox.WatchSeconds = 1000;
        FeatureSwitches.Set(FeatureSwitches.Recording, true);
        var hub = new ManyHost();
        var h = new Session(new LifeGame("bb-ch-h") { SaveSeconds = 0, LoadSeconds = 0 }) { AutoSendSaves = false, ReadySaveMinutes = 0 };
        h.StartHost(hub, "H", "hosting");
        var c = new Session(new LifeGame("bb-ch-c") { SaveSeconds = 0, LoadSeconds = 0 }) { PlayerKey = "steam-5" };
        ManyClient cur = hub.Connect();
        Func<ITransport> again = () => { cur = hub.Connect(); return cur; };
        c.Join(cur, "Cleo", "joining", again, "mem");
        Action<double, Func<bool>> step = (secs, done) => { for (double e = 0; e < secs && (done == null || !done()); e += 0.05) { LifeGame.Clock += 0.05; h.Update(0.05f); c.Update(0.05f); } };
        step(10, () => c.Welcomed); step(1, null);
        string firstRec = c.Recorder != null ? c.Recorder.SessionKeyName : "";
        string hostRec = h.Recorder != null ? h.Recorder.SessionKeyName : "";
        int back = 0;
        for (int k = 0; k < 7; k++)
        {
            int wc = c.WelcomeCount;   // a rejoin is a new Welcome; with seats the id may be the old one
            cur.Drop();
            step(1, null);
            step(15, () => c.Welcomed && c.WelcomeCount > wc);
            if (c.Welcomed && c.WelcomeCount > wc) back++;
            step(1, null);
            TW.Nap(15);
        }
        var keys = Blackbox.Sessions(folder).Select(kv => kv.Key).ToList();
        int clients = keys.Count(k => Blackbox.NameRole(k) == "client");
        Check(firstRec != "" && back == 7, "#125 reconnects: the client joined and got back in 7 times (" + back + ")");
        Check(keys.Contains(firstRec) && Blackbox.FirstOfSession("client") == firstRec, "#125 reconnects: the first recording of the session (the join) is still there after 7 reconnects with 3 kept (" + clients + " client recordings)");
        Check(clients <= 4 && keys.Contains(c.Recorder.SessionKeyName), "#125 reconnects: the recordings in between are pruned as usual (" + clients + " client recordings: the first, and the newest 3)");
        Check(keys.Contains(hostRec) && h.Recorder.Active, "#125 reconnects: the host's recording is untouched");
        c.Stop();
        // a new join the player starts is a new session: the earlier first recording is an ordinary one again
        ManyClient n = hub.Connect();
        c.Join(n, "Cleo", "joining", null, "mem");
        step(10, () => c.Welcomed);
        Check(Blackbox.FirstOfSession("client") == c.Recorder.SessionKeyName && Blackbox.FirstOfSession("client") != firstRec, "#125 reconnects: a join the player starts begins a new session for this rule");
        c.Stop(); h.Stop();
        Blackbox.KeepSessions = 5; Blackbox.WatchSeconds = 10;
    }

    // ---------------------------------------------------------------- a real session over TCP with simulated lag
    static void Session_recorded_under_lag()
    {
        string folder = NewFolder("lag");
        Blackbox.Folder = folder;
        Blackbox.TimeSource = () => Clock;   // the lag runs on the simulated clock: record on it too
        Blackbox.ExtraHeader = () => new Dictionary<string, string> { { "build", "testbuild" } };
        const int port = 12620;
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

    // ---------------------------------------------------------------- issue #79: names and the home folder out of the text logs
    static bool NoneOf(string text, params string[] secrets) { return secrets.All(s => text.IndexOf(s, StringComparison.OrdinalIgnoreCase) < 0); }

    static void Log_names_scrubbed()
    {
        LogScrub.Reset(); LogScrub.Enabled = true;
        try
        {
            string me = "Ærin Høst", friend = "xX_DarkSlayer_Xx", shorty = "Bo", hexy = "beef", knight = "Sir Lance", lance = "Lance";
            string aMe = RecordingNames.AliasOf(me), aFriend = RecordingNames.AliasOf(friend), aShort = RecordingNames.AliasOf(shorty), aHex = RecordingNames.AliasOf(hexy);
            LogScrub.SetHome("/Users/jdoe"); LogScrub.SetHome(@"C:\Users\JaneD");
            LogScrub.Learn(me, true); LogScrub.Learn(friend); LogScrub.Learn(shorty); LogScrub.Learn(hexy); LogScrub.Learn(lance); LogScrub.Learn(knight); LogScrub.Learn("Player"); LogScrub.Learn("host");
            string[] secrets = { me, friend, "jdoe", "JaneD", "76561198012345678" };

            // the mod's own lines, as GameBridge.Log and Main write them
            string l1 = LogScrub.Clean("Steam: signed in as '" + me + "' after 3 s; invites available");
            Check(l1 == "Steam: signed in as '" + aMe + "' after 3 s; invites available", "the Steam sign-in line names the alias, not the Steam name (" + l1 + ")");
            string l2 = LogScrub.Clean("Hosting as ærin høst (Steam lobby); " + friend.ToUpperInvariant() + " joined");
            Check(NoneOf(l2, me, friend) && l2.Contains(aMe) && l2.Contains(aFriend), "a name in other letter case is replaced too (" + l2 + ")");
            string l3 = LogScrub.Clean("Order for u-1 belongs to Bo; Bob and Boris are not Bo's");
            Check(l3 == "Order for u-1 belongs to " + aShort + "; Bob and Boris are not " + aShort + "'s", "a short name is replaced only as a whole word (" + l3 + ")");
            string l4 = LogScrub.Clean("unit 0beef12-beefcafe beef left; Party: Amiri=beef, Valerie=Player");
            Check(l4 == "unit 0beef12-beefcafe " + aHex + " left; Party: Amiri=" + aHex + ", Valerie=Player", "a hex-only name spares unit ids; the default name 'Player' is no name (" + l4 + ")");
            string l5 = LogScrub.Clean("Sir Lance joined; Lance left");
            Check(l5 == RecordingNames.AliasOf(knight) + " joined; " + RecordingNames.AliasOf(lance) + " left", "a longer name is replaced before a shorter one inside it (" + l5 + ")");
            string l6 = LogScrub.Clean("Could not find a part of the path '/Users/jdoe/Library/Application Support/Steam/Coop.zks'. jdoe's Mac, JDOE stays");
            Check(l6 == "Could not find a part of the path '~/Library/Application Support/Steam/Coop.zks'. user's Mac, JDOE stays", "the home folder becomes ~, the account name alone 'user' (" + l6 + ")");
            string l7 = LogScrub.Clean(@"Mono path[0] = 'c:/users/janed/AppData/LocalLow/Owlcat Games' and C:\Users\JaneD\Documents and D:\Users\Some One\x.log and /home/other/.config");
            Check(NoneOf(l7, "janed", "Some One", "other/") && l7.Contains("~/AppData/LocalLow/Owlcat Games") && l7.Contains(@"~\Documents") && l7.Contains(@"~\x.log") && l7.Contains("~/.config"),
                "Windows homes in either slash form and any letter case, and other users' folders (with a space) become ~ (" + l7 + ")");
            string l8 = LogScrub.Clean("player key 76561198012345678 (host 765611980123456789 is not one)");
            Check(!l8.Contains("76561198012345678 ") && l8.Contains(RecordingNames.KeyStandIn("76561198012345678")) && l8.Contains("765611980123456789"), "a Steam ID becomes the recordings' stand-in; a longer number is left (" + l8 + ")");
            string plain = "Co-op: state hash round 3 (party): in step";
            Check(ReferenceEquals(LogScrub.Clean(plain), plain), "a line without anything to hide comes back as the same string");
            Check(LogScrub.Clean(l2) == l2 && LogScrub.Clean(l6) == l6, "cleaning twice changes nothing more");
            LogScrub.Enabled = false;
            Check(LogScrub.Clean(me) == me && LogScrub.AboutNote() == "", "switched off: text as it is, no note");
            LogScrub.Enabled = true;

            // the mod's log file, written the way GameBridge.Log writes it (cleaned, then the Logfile writer)
            string folder = NewFolder("scrub");
            var log = new Logfile(folder, "coop-test");
            foreach (string line in new[] { "Steam: signed in as '" + me + "'", "Hosting as " + me + " (Steam)", friend + " joined", "Co-op: " + friend + " could not store the save: Access to /Users/jdoe/x.zks is denied", "Order for u-2 belongs to Bo" })
                log.Write(LogScrub.Clean(line));
            log.Close();
            string written = File.ReadAllText(log.Path);
            Check(NoneOf(written, secrets) && written.Contains(aMe) && written.Contains(aFriend) && written.Contains("~/x.zks") && written.Split('\n').Count(x => !x.StartsWith("log part ") && !x.Contains(" log part ")) == 6,
                "the mod's log file holds aliases, ~ and every line, and no name or home folder");

            // a difference report, as Session writes it and GameBridge.WriteDiffReport stores it
            string report = LogScrub.Clean(Session.DiffReportText("host", "asked", new Dictionary<string, string> { { "area", "Camp" } }, new Dictionary<string, string> { { "area", "Cave" } }, me, friend, 0.1, "",
                new[] { "12:00:00.000 " + friend + " joined", "12:00:01.000 save at C:\\Users\\JaneD\\Saved Games\\a.zks" }, "seen by " + me));
            Check(NoneOf(report, secrets) && report.Contains(aMe) && report.Contains(aFriend), "a difference report keeps its labels as aliases and no name or home folder");
            // the autonomy, state-hash and "Check before playing" reports' lines that name players
            string other = LogScrub.Clean("State hash, round 4, section party, " + friend + " (k-1)\nClient autonomy for " + me + "\n!! " + friend + ": switches differ\n");
            Check(NoneOf(other, secrets) && other.Split('\n').Length == 4, "the state-hash, autonomy and check-before-playing lines name aliases");

            // "Save my logs": the copies of the text files, Player.log of several MB included
            var big = new StringBuilder();
            int lines = 0;
            while (big.Length < 2600000) { big.Append(lines % 997 == 0 ? "Steam user " + me + " at /Users/jdoe/Library/Logs\r\n" : "[Owlcat] frame " + lines + " ok\r\n"); lines++; }
            big.Append("last line " + friend);
            byte[] raw = Encoding.UTF8.GetBytes(big.ToString());
            byte[] cleaned = LogScrub.ForBundle("game/Player.log", raw);
            string back = Encoding.UTF8.GetString(cleaned);
            Check(NoneOf(back, secrets) && back.Split('\n').Length == lines + 1 && back.EndsWith("last line " + aFriend) && back.Contains("frame 1500 ok\r\n"),
                "a large Player.log copy has no name or home folder left at any piece boundary, and every line (" + raw.Length + " bytes)");
            byte[] clean = Encoding.UTF8.GetBytes("nothing to hide\n");
            Check(ReferenceEquals(LogScrub.ForBundle("mod/coop-1.log", clean), clean), "a text file without names is copied as it is");
            byte[] bbx = Encoding.UTF8.GetBytes("binary " + me);
            Check(ReferenceEquals(LogScrub.ForBundle("recordings/x.bbx", bbx), bbx) && LogScrub.ForBundle("unitymodmanager/Log.txt", bbx) != bbx, "recordings are left to the recorder; .txt files are cleaned");
            string about = LogScrub.Clean("Session: Hosting as " + me + "\nFiles:\n  game/Player.log <- /Users/jdoe/Library/Logs/Owlcat Games/Pathfinder Kingmaker/Player.log (10 bytes)\n" + LogScrub.AboutNote());
            Check(NoneOf(about, secrets) && about.Contains("this copy's own name is " + aMe) && about.Contains("~/Library/Logs/Owlcat Games"), "about.txt names this copy's alias and no name or home folder");

            // weak-spot sweep item 11: a macOS crash report (a sample in the DiagnosticReports shape) and the computer's name
            LogScrub.Reset(); LogScrub.SetHome("/Users/jdoe"); LogScrub.SetMachine("Jdoes-MacBook-Pro"); LogScrub.SetMachine("PC");
            string crash = "Process:               Kingmaker [4321]\nPath:                  /Users/jdoe/Library/Application Support/Steam/steamapps/common/Pathfinder Kingmaker/Kingmaker.app/Contents/MacOS/Kingmaker\n"
                + "Identifier:            com.OwlcatGames.Kingmaker\nIncident Identifier:   5F0C7A52-1111-2222-3333-ABCDEF012345\nCrashReporter Key:    9a8b7c6d5e4f\nHardware Model:        MacBookPro18,3\n"
                + "Host Name:             Jdoes-MacBook-Pro.local\nAnonymous UUID:        0A1B2C3D-4444-5555-6666-ABCDEF012345\nSleep/Wake UUID:       11111111-2222-3333-4444-555555555555\n"
                + "Exception Type:        EXC_BAD_ACCESS (SIGSEGV)\nCrashed Thread:        0\nThread 0 Crashed:: tid 1 jdoes-macbook-pro mono_jit_exec\n"
                + "{\"machine_name\":\"Jdoes-MacBook-Pro\",\"incident\":\"AAAA-BBBB\",\"app_name\":\"Kingmaker\"}\nTemp: /Volumes/Jdoes-MacBook-Pro/tmp\n";
            string crashClean = LogScrub.Clean(crash);
            Check(NoneOf(crashClean, "jdoe", "Jdoes", "5F0C7A52", "9a8b7c6d5e4f", "0A1B2C3D", "11111111-2222", "AAAA-BBBB"), "a macOS crash report loses the host name, machine name, home folder and identifiers (" + crashClean.Replace("\n", " | ") + ")");
            Check(crashClean.Contains("Exception Type:        EXC_BAD_ACCESS") && crashClean.Contains("Thread 0 Crashed") && crashClean.Contains("Hardware Model:        MacBookPro18,3") && crashClean.Contains("Identifier:            com.OwlcatGames.Kingmaker"), "the crash itself (exception, thread, hardware model, bundle identifier) stays readable");
            string pcLine = LogScrub.Clean("The PC would not start; PC1 and a pc are other words");
            Check(pcLine == "The PC would not start; PC1 and a pc are other words", "a computer name under three letters is not hunted through ordinary text");
            LogScrub.Reset(); LogScrub.Enabled = true;

            // the session learns the names: the client hears the host's name only from the lobby list
            LogScrub.Reset();
            var hg = new FakeGame("bb-scrub-h"); var cg = new FakeGame("bb-scrub-c");
            var host = new Session(hg) { AutoSendSaves = false }; var c = new Session(cg);
            MemLink[] pair = MemLink.Pair();
            FeatureSwitches.Set(FeatureSwitches.Recording, false);
            host.StartHost(pair[0], "Hosty McHost", "hosting");
            LogScrub.Reset();   // as if this process were the client's alone
            c.Join(pair[1], "Cleo Quinn", "joining");
            for (int i = 0; i < 200 && !c.Welcomed; i++) { Clock += Dt; host.Update(Dt); c.Update(Dt); }
            Run(1, host, c);
            string seen = LogScrub.Clean("Hosty McHost and Cleo Quinn");
            Check(c.Welcomed && seen == RecordingNames.AliasOf("Hosty McHost") + " and " + RecordingNames.AliasOf("Cleo Quinn") && LogScrub.LocalAlias == RecordingNames.AliasOf("Cleo Quinn"),
                "after a join both names are known (the host's from the lobby list) and the own alias is the joiner's (" + seen + ")");
            host.Stop(); c.Stop();
            FeatureSwitches.Set(FeatureSwitches.Recording, true);
        }
        finally { LogScrub.Reset(); LogScrub.Enabled = true; }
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
            TW.Nap(20);   // distinct write times for the newest-first order
        }
        var sessions = Blackbox.Sessions(folder);
        var files = sessions[0].Value;
        long bytes = files.Sum(f => new FileInfo(f).Length);
        Check(sessions.Count == 3, "only the newest 3 recordings are kept (" + sessions.Count + ")");
        Check(files.Any(f => f.EndsWith(".s000.bbx")) && files.Count <= 4 && lastRec.SegmentsDeleted > 0 && bytes <= Blackbox.SessionBytes + Blackbox.SegmentBytes, "within one recording: the first segment kept, older middle ones deleted at the cap (" + files.Count + " files, " + bytes + " bytes, " + lastRec.SegmentsDeleted + " deleted)");
        // more of the same payloads: one send to two players is stored once; a save piece is elided; a huge one is cut
        byte[] snap = Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = "a", Units = new FakeGame("x").Snapshot() });
        long segmentBytes = Blackbox.SegmentBytes;
        Blackbox.SegmentBytes = 10L * 1024 * 1024;   // no segment change (a new segment's header holds the switch list, which grows with every switch) inside the byte counts below
        long before = lastRec.BytesWritten;
        lastT.Send(1, snap); lastT.Send(2, snap);
        long two = lastRec.BytesWritten - before;
        lastT.Send(1, Protocol.Encode(new Message { Type = MsgType.SaveChunk, Bytes = new byte[100000] }));
        Blackbox.MaxPayloadBytes = 1000;
        lastT.Send(1, Protocol.Encode(new Message { Type = MsgType.Game, Text = "bb.huge", Values = new Dictionary<string, string> { { "pad", new string('y', 5000) } } }));
        Blackbox.MaxPayloadBytes = 256 * 1024;
        long total = lastRec.BytesWritten - before;
        Blackbox.SegmentBytes = segmentBytes;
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

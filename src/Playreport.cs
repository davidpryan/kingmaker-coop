// Thread "playreport" (switch "playreport"): playtest problem reports. When a copy's game crashed in its last run, the
// state check finds the copies out of step, a copy's game throws a burst of errors, a player's connection is lost, or
// a player presses "Report a problem", every copy makes a small bundle (its logs, difference reports and a state
// snapshot, through the same collector as "Save my logs") and the joined copies send theirs to the host over the
// session's bulk lane, so all of them land in one folder on the host's computer:
//
//   <reports folder>/report-<yyyyMMdd-HHmmss>-<why>/host.zip, player1.zip, player2.zip, ..., README.txt
//
// The reports folder is Mods/KingmakerCoop/logs/reports, or the folder named in Mods/KingmakerCoop/report-folder.txt.
// Game-free: the rules (PlayreportRules), the exchange over a session (Playreport) and the crash marker. The game part
// (src/Game/GameBridge.Playreport.cs) makes the bundle on a worker thread and counts the game's exceptions.
// Kept off the hot path: nothing runs per frame but a few comparisons; a bundle is made on a worker thread, sent one
// part of PartBytes at a time only while the bulk lane is nearly empty, and bounded (MaxCopyBytes per copy, a gap
// per kind of trigger, MaxAutoPerSession automatic reports, KeepReports folders).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    /// <summary>Why a report was made. The word is in the folder name and in README.txt.</summary>
    public enum ReportWhy { Button, Desync, Crash, Errors, Lost, Stall }

    public static class PlayreportRules
    {
        public const string Prefix = "playreport.";
        /// <summary>Host to every player: make your bundle for report `id` and send it.</summary>
        public const string AskTopic = "playreport.ask";
        /// <summary>Player to host: please collect a report from everyone (button, a crash in the last run, an error burst).</summary>
        public const string WantTopic = "playreport.want";
        /// <summary>Player to host: one part of this copy's bundle (bulk lane).</summary>
        public const string PartTopic = "playreport.part";
        /// <summary>Player to host: no bundle from this copy for report `id`, and why.</summary>
        public const string NoneTopic = "playreport.none";

        /// <summary>The most bytes of logs in one copy's bundle (LogBundle's total), and per file (the end of a longer file is kept).</summary>
        public const long MaxCopyBytes = 8L * 1024 * 1024;
        public const long MaxFileBytes = 3L * 1024 * 1024;
        /// <summary>A received bundle larger than this is cut off (the zip's own headers come on top of MaxCopyBytes).</summary>
        public const long MaxReceiveBytes = MaxCopyBytes + 2L * 1024 * 1024;
        /// <summary>
        /// One part's raw bytes (base64 in the message: about 87 KB). Soak 2026-12-16: 256 KB parts held the host's frame for
        /// 190-210 ms per part (decoding and writing, four copies on one computer); a quarter of that per frame, in more parts.
        /// </summary>
        public const int PartBytes = 64 * 1024;
        /// <summary>A report reuses this copy's state summary when the session read it at most this many seconds ago.</summary>
        public const double DigestReuseSeconds = 10;
        /// <summary>A copy sends its next part only while less than this is waiting in its bulk lane.</summary>
        public const long LaneRoom = 2L * PartBytes;
        /// <summary>Host: how long a copy has to start sending (making a bundle reads up to 8 MB of logs).</summary>
        public const double AnswerSeconds = 90;
        /// <summary>Host: a copy that sent parts and then nothing for this long is given up.</summary>
        public const double StallSeconds = 45;
        /// <summary>Host: report folders kept; older ones (only folders named report-*) are removed.</summary>
        public const int KeepReports = 30;
        /// <summary>Automatic reports (all but the button) in one session at most.</summary>
        public const int MaxAutoPerSession = 8;
        /// <summary>Error burst: this many of the game's exceptions within ErrorWindowSeconds.</summary>
        public const int ErrorBurstCount = 20;
        public const double ErrorWindowSeconds = 60;
        /// <summary>Crash marker: a marker whose heartbeat is older than this belongs to a game that is not running any more.</summary>
        public const double MarkerStaleSeconds = 180;
        public const double MarkerBeatSeconds = 60;
        /// <summary>Weak-spot sweep item 2: a joined copy that lost the host without a goodbye and is not back in the
        /// session after this long keeps a report of its own (the host that would collect one is gone). Longer than a
        /// quick reconnect (rejoinhold holds 20 s), so a short drop that heals makes none.</summary>
        public const double HostLostReportSeconds = 45;
        /// <summary>At most this many automatic reports that were not made are listed in the next README.</summary>
        public const int MaxSkippedListed = 10;

        /// <summary>Seconds between two reports of the same kind (the button's is only against double presses).</summary>
        public static double Gap(ReportWhy why)
        {
            switch (why)
            {
                case ReportWhy.Button: return 20;
                case ReportWhy.Desync: return 600;
                case ReportWhy.Errors: return 900;
                case ReportWhy.Lost: return 300;
                case ReportWhy.Crash: return 120;
                case ReportWhy.Stall: return 600;
                default: return 600;
            }
        }

        public static string Word(ReportWhy why) { return why.ToString().ToLowerInvariant(); }

        public static bool TryParse(string word, out ReportWhy why)
        {
            foreach (ReportWhy w in Enum.GetValues(typeof(ReportWhy)))
                if (string.Equals(Word(w), word, StringComparison.OrdinalIgnoreCase)) { why = w; return true; }
            why = ReportWhy.Button;
            return false;
        }

        /// <summary>
        /// May a report of this kind start now? `last` is when each kind last started (session seconds), `autoCount` how
        /// many automatic ones this session. A refusal says why in `reason`.
        /// </summary>
        public static bool MayStart(ReportWhy why, double now, IDictionary<ReportWhy, double> last, int autoCount, bool switchOn, out string reason)
        {
            reason = "";
            if (why != ReportWhy.Button && !switchOn) { reason = "automatic reports are switched off (playreport)"; return false; }
            if (why != ReportWhy.Button && autoCount >= MaxAutoPerSession) { reason = "already " + autoCount + " automatic reports this session"; return false; }
            double at;
            if (last != null && last.TryGetValue(why, out at) && now - at < Gap(why))
            {
                reason = "a " + Word(why) + " report was made " + (int)(now - at) + " s ago (next in " + (int)Math.Ceiling(Gap(why) - (now - at)) + " s)";
                return false;
            }
            return true;
        }

        /// <summary>A report id: the folder name, "report-yyyyMMdd-HHmmss-why".</summary>
        public static string NewId(DateTime local, ReportWhy why)
        {
            return "report-" + local.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Word(why);
        }

        /// <summary>
        /// An id from the network becomes a folder name, so only "report-" and letters, digits and '-' (at most 48
        /// characters) are taken: never a path.
        /// </summary>
        public static bool ValidId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 48 || !id.StartsWith("report-", StringComparison.Ordinal)) return false;
            foreach (char c in id) if (!(c == '-' || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))) return false;
            return true;
        }

        /// <summary>A copy's file in the report folder: host.zip or player&lt;id&gt;.zip (ids, never names).</summary>
        public static string CopyFile(int playerId) { return playerId == Session.HostId ? "host.zip" : "player" + playerId.ToString(CultureInfo.InvariantCulture) + ".zip"; }

        /// <summary>How many parts a bundle of `bytes` is sent in (at least one, so an empty file still arrives).</summary>
        public static int PartsFor(long bytes) { return (int)Math.Max(1, (bytes + PartBytes - 1) / PartBytes); }

        /// <summary>Report folders to remove so that `keep` remain: the oldest by name (the name starts with the time).</summary>
        public static List<string> ToRemove(IEnumerable<string> folderNames, int keep)
        {
            var mine = (folderNames ?? new string[0]).Where(n => n != null && n.StartsWith("report-", StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal).ToList();
            return mine.Count <= keep ? new List<string>() : mine.Take(mine.Count - keep).ToList();
        }

        // ---- crash marker: logs/running-<pid>.txt while the game runs; left behind by a game that did not close

        /// <summary>The marker's text: process id, when this run started and the last heartbeat (UTC, round-trip format).</summary>
        public static string MarkerText(int pid, DateTime startedUtc, DateTime beatUtc, string version, string fatal = null)
        {
            return (string.IsNullOrEmpty(fatal) ? "" : "fatal=" + fatal.Replace('\r', ' ').Replace('\n', ' ') + "\n") + "pid=" + pid.ToString(CultureInfo.InvariantCulture) + "\nstarted=" + startedUtc.ToString("o", CultureInfo.InvariantCulture)
                + "\nbeat=" + beatUtc.ToString("o", CultureInfo.InvariantCulture) + "\nversion=" + (version ?? "") + "\n";
        }

        public static string MarkerValue(string text, string key)
        {
            foreach (string line in (text ?? "").Split('\n'))
                if (line.StartsWith(key + "=", StringComparison.Ordinal)) return line.Substring(key.Length + 1).Trim();
            return "";
        }

        /// <summary>
        /// Did the run that left this marker end without closing? Yes when its heartbeat is older than MarkerStaleSeconds
        /// and its process is not running (`alive` says whether a game process with that id runs; null when unknown).
        /// A marker that cannot be read is an unclean end too (it was being written when the game stopped).
        /// </summary>
        public static bool Unclean(string text, DateTime nowUtc, Func<int, bool> alive)
        {
            DateTime beat;
            if (!DateTime.TryParse(MarkerValue(text, "beat"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out beat)) return true;
            if ((nowUtc - beat.ToUniversalTime()).TotalSeconds < MarkerStaleSeconds) return false;
            int pid;
            if (alive != null && int.TryParse(MarkerValue(text, "pid"), NumberStyles.Integer, CultureInfo.InvariantCulture, out pid))
            {
                try { if (alive(pid)) return false; } catch (Exception) { }
            }
            return true;
        }

        /// <summary>README.txt of a report folder.</summary>
        public static string Readme(string id, ReportWhy why, string detail, string by, DateTime startedLocal, double seconds, IEnumerable<string> lines, IEnumerable<string> skipped = null, string sendTo = null, IEnumerable<string> facts = null)
        {
            var sb = new StringBuilder();
            sb.Append("Kingmaker Co-op playtest report ").Append(id).Append('\n');
            sb.Append("Why: ").Append(Word(why)).Append(string.IsNullOrEmpty(detail) ? "" : " - " + detail).Append('\n');
            sb.Append("Asked by: ").Append(by ?? "").Append('\n');
            sb.Append("Started: ").Append(startedLocal.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(", gathered in ").Append(((int)seconds).ToString(CultureInfo.InvariantCulture)).Append(" s\n");
            sb.Append("Copies:\n");
            foreach (string l in lines ?? new string[0]) sb.Append("  ").Append(l).Append('\n');
            // Weak-spot sweep item 13: each copy's mod version, build, OS and switches side by side, so a mixed build shows without opening every zip.
            List<string> versions = (facts ?? new string[0]).Where(l => !string.IsNullOrEmpty(l)).ToList();
            if (versions.Count > 0)
            {
                sb.Append("Versions:\n");
                foreach (string l in versions) sb.Append("  ").Append(l).Append('\n');
            }
            // Weak-spot sweep item 4: an automatic report held back by its gap or the session's cap left no trace but a log line.
            List<string> held = (skipped ?? new string[0]).ToList();
            if (held.Count > 0)
            {
                sb.Append("Automatic reports not made since the last report (their own gap or the session's limit):\n");
                foreach (string l in held) sb.Append("  ").Append(l).Append('\n');
            }
            if (!string.IsNullOrEmpty(sendTo)) sb.Append('\n').Append(sendTo).Append('\n');
            sb.Append("\nEach zip is one copy's \"Save my logs\" bundle (cut to ").Append(LogBundle.SizeText(MaxCopyBytes))
              .Append("): about.txt and state.txt (the copy's state summary at the moment of the report) first.\n");
            return sb.ToString();
        }
    }

    /// <summary>Counts the game's exceptions in a sliding window; Burst is true once per burst.</summary>
    public class ErrorBurst
    {
        readonly Queue<double> _times = new Queue<double>();
        bool _inBurst;
        public int Count { get { return _times.Count; } }
        public int Total { get; private set; }

        /// <summary>`n` new errors at `now`. True when this makes a burst (once, until the window has emptied below half).</summary>
        public bool Add(int n, double now)
        {
            for (int i = 0; i < n && i < 1000; i++) _times.Enqueue(now);
            Total += n;
            while (_times.Count > 0 && now - _times.Peek() > PlayreportRules.ErrorWindowSeconds) _times.Dequeue();
            while (_times.Count > 4 * PlayreportRules.ErrorBurstCount) _times.Dequeue();
            if (_inBurst && _times.Count < PlayreportRules.ErrorBurstCount / 2) _inBurst = false;
            if (!_inBurst && _times.Count >= PlayreportRules.ErrorBurstCount) { _inBurst = true; return true; }
            return false;
        }
    }

    /// <summary>What the playtest report needs from the game part.</summary>
    public interface IPlayreportCopy
    {
        /// <summary>
        /// Start making this copy's bundle at `target` (a .zip path) off the main thread: its logs plus a state snapshot,
        /// at most PlayreportRules.MaxCopyBytes. Calls `done(path, note)` from any thread when finished (path null: none).
        /// </summary>
        void MakeBundle(string id, ReportWhy why, string detail, string target, Action<string, string> done);
        /// <summary>Names in README.txt and lines, as the logs show them (aliases).</summary>
        string Clean(string text);
        void Log(string line);
    }

    /// <summary>
    /// The exchange over one session. Host: Start gathers from every copy into one folder. Joined copy: Start asks the
    /// host to gather; an ask from the host makes and sends this copy's bundle. Alone: Start makes a local bundle.
    /// Ticked every frame (cheap); messages through OnMessage.
    /// </summary>
    public class Playreport
    {
        readonly Session _session;
        readonly Func<double> _clock;
        readonly IPlayreportCopy _copy;
        readonly Func<string> _root;
        readonly object _lock = new object();
        /// <summary>Tests: whether automatic reports are on (default: the "playreport" switch).</summary>
        public Func<bool> SwitchOn = () => FeatureSwitches.On(FeatureSwitches.Playreport);
        /// <summary>Tests: the local time used in report ids.</summary>
        public Func<DateTime> LocalNow = () => DateTime.Now;

        readonly Dictionary<ReportWhy, double> _lastAt = new Dictionary<ReportWhy, double>();
        int _autoCount;
        readonly ErrorBurst _errors = new ErrorBurst();
        bool _crashPending;
        string _crashDetail = "";
        double _welcomedAt = -1;

        /// <summary>A line for the mod window ("" before the first report).</summary>
        public string Note { get; private set; } = "";
        /// <summary>Host: the newest report folder ("" before the first); joined copy: the newest local bundle.</summary>
        public string LastFolder { get; private set; } = "";
        /// <summary>Host: reports gathered (finished); copies that came in the last one; joined copy: bundles sent.</summary>
        public int Gathered { get; private set; }
        public int LastCopies { get; private set; }
        public int Sent { get; private set; }
        public string LastReadme { get; private set; } = "";
        public bool Busy { get { return _gather != null || _out != null; } }

        public Playreport(Session session, Func<double> clock, IPlayreportCopy copy, Func<string> root)
        {
            _session = session; _clock = clock; _copy = copy; _root = root;
            _session.DiffReported += OnDiffReported;
            _session.PlayerDropped += OnPlayerDropped;
        }

        /// <summary>The session object is being replaced: stop listening to it.</summary>
        public void Detach()
        {
            _session.DiffReported -= OnDiffReported;
            _session.PlayerDropped -= OnPlayerDropped;
            if (_gather != null) FinishGather("the session ended");
            CloseOut();
        }

        double Now { get { try { return _clock(); } catch (Exception) { return 0; } } }
        void Log(string line) { try { _copy.Log("Co-op: report: " + line); } catch (Exception) { } }
        string Root { get { try { return _root(); } catch (Exception) { return null; } } }

        /// <summary>
        /// Make a report. Host: gather from every copy. Joined: ask the host to. Alone: a local bundle. False (and Note
        /// says why) when it may not start now.
        /// </summary>
        public bool Start(ReportWhy why, string detail)
        {
            double now = Now;
            string reason;
            if (Busy) { Note = "A report is being made already"; return false; }
            if (!PlayreportRules.MayStart(why, now, _lastAt, _autoCount, SafeSwitch(), out reason))
            {
                if (why == ReportWhy.Button) Note = "Not now: " + reason;
                else NoteSkipped(why, detail, reason, now);
                Log(PlayreportRules.Word(why) + " report not made: " + reason);
                return false;
            }
            _lastAt[why] = now;
            if (why != ReportWhy.Button) _autoCount++;
            if (_session.Mode == SessionMode.Client && _session.Welcomed)
            {
                _session.SendGame(PlayreportRules.WantTopic, new Dictionary<string, string> { { "why", PlayreportRules.Word(why) }, { "detail", Short(detail) } });
                Note = "Asked the host to collect a report from everyone (" + PlayreportRules.Word(why) + ")";
                Log("asked the host for a " + PlayreportRules.Word(why) + " report: " + detail);
                return true;
            }
            return BeginGather(why, detail, _session.Mode == SessionMode.Host ? "the host" : "this copy (not joined)");
        }

        // Weak-spot sweep item 4: automatic reports that were not made, for the next README.
        readonly List<string> _skipped = new List<string>();
        int _skippedMore;
        /// <summary>Automatic reports not made since the last README (listed there, then cleared).</summary>
        public int SkippedWaiting { get { return _skipped.Count + _skippedMore; } }

        void NoteSkipped(ReportWhy why, string detail, string reason, double now)
        {
            if (_skipped.Count >= PlayreportRules.MaxSkippedListed) { _skippedMore++; return; }
            string at = LocalNow().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            _skipped.Add(at + " " + PlayreportRules.Word(why) + (string.IsNullOrEmpty(detail) ? "" : " - " + Short(Safe(detail))) + " (" + reason + ")");
        }

        List<string> TakeSkipped()
        {
            var l = new List<string>(_skipped);
            if (_skippedMore > 0) l.Add("and " + _skippedMore + " more");
            _skipped.Clear(); _skippedMore = 0;
            return l;
        }

        /// <summary>Test bot: forget the gaps between reports and the automatic count.</summary>
        public void ResetLimits() { _lastAt.Clear(); _autoCount = 0; }

        bool SafeSwitch() { try { return SwitchOn(); } catch (Exception) { return true; } }
        static string Short(string s) { s = s ?? ""; return s.Length > 300 ? s.Substring(0, 300) : s; }

        // ---- triggers

        /// <summary>From the game part at start: the last run on this computer ended without closing.</summary>
        public void NoteUncleanLastRun(string detail)
        {
            _crashPending = true;
            _crashDetail = detail ?? "";
            Log("the last run ended without closing (" + detail + ")");
            // A bundle now, alone: Player-prev.log is the crashed run's log, and it is replaced at the run after next.
            if (_session.Mode == SessionMode.Offline) BeginGather(ReportWhy.Crash, "the last run ended without closing: " + detail, "this copy, at start");
        }

        /// <summary>From the game part every frame (or less): exceptions the game logged since the last call.</summary>
        public void NoteErrors(int n)
        {
            if (n <= 0) return;
            if (_errors.Add(n, Now) && _session.Mode != SessionMode.Offline) Start(ReportWhy.Errors, PlayreportRules.ErrorBurstCount + "+ game exceptions within " + (int)PlayreportRules.ErrorWindowSeconds + " s");
        }

        public int ErrorsSeen { get { return _errors.Total; } }

        void OnDiffReported(string reason, int player)
        {
            if (_session.Mode != SessionMode.Host) return;   // the host gathers; a joined copy's report reaches the host as recover.report
            Start(ReportWhy.Desync, (player >= 0 ? "player " + player + ": " : "") + reason);
        }

        void OnPlayerDropped(int player, string name, string how, bool lost)
        {
            if (_gather != null)
            {
                Slot s;
                if (_gather.Slots.TryGetValue(player, out s) && !s.Final) EndSlot(s, "left", "left the session (" + how + ")");
            }
            if (!lost || _session.Mode != SessionMode.Host) return;
            Start(ReportWhy.Lost, "player " + player + " lost: " + how);
        }

        // ---- host: gathering

        class Slot
        {
            public int Player; public string Name = ""; public string State = "waiting"; public string Note = "";
            public int Next, Of; public long Bytes; public double LastAt; public FileStream File; public string Path = "";
            public bool Final { get { return State == "done" || State == "none" || State == "failed" || State == "left" || State == "no answer"; } }
        }

        class Gather
        {
            public string Id = "", Folder = "", Detail = "", By = ""; public ReportWhy Why; public double Started; public DateTime StartedLocal;
            public readonly Dictionary<int, Slot> Slots = new Dictionary<int, Slot>();
            public Slot Own;
        }

        Gather _gather;
        string _ownDone, _ownNote; bool _ownFinished; string _ownFor;   // set by the worker (under _lock)

        bool BeginGather(ReportWhy why, string detail, string by)
        {
            string root = Root;
            if (string.IsNullOrEmpty(root)) { Note = "No reports folder known"; return false; }
            string id = PlayreportRules.NewId(LocalNow(), why);
            string folder = Path.Combine(root, id);
            for (int n = 2; Directory.Exists(folder) && n < 50; n++) { id = PlayreportRules.NewId(LocalNow(), why) + "-" + n; folder = Path.Combine(root, id); }
            try { Directory.CreateDirectory(folder); }
            catch (Exception ex) { Note = "Could not make the report folder: " + ex.Message; Log(Note); return false; }
            Tidy(root);
            var g = new Gather { Id = id, Folder = folder, Why = why, Detail = detail ?? "", By = by ?? "", Started = Now, StartedLocal = LocalNow() };
            int me = _session.Mode == SessionMode.Client ? _session.LocalId : Session.HostId;
            g.Own = new Slot { Player = me, Name = "this copy", Path = Path.Combine(folder, _session.Mode == SessionMode.Host ? PlayreportRules.CopyFile(me) : "local.zip"), LastAt = g.Started };
            if (_session.Mode == SessionMode.Host)
                foreach (PlayerInfo p in _session.Players.ToList())
                {
                    if (p.Id == Session.HostId) continue;
                    g.Slots[p.Id] = new Slot { Player = p.Id, Name = Safe(p.Name), Path = Path.Combine(folder, PlayreportRules.CopyFile(p.Id)), LastAt = g.Started };
                    _session.SendGameTo(p.Id, PlayreportRules.AskTopic, new Dictionary<string, string> { { "id", id }, { "why", PlayreportRules.Word(why) }, { "detail", Short(detail) } });
                }
            _gather = g;
            LastFolder = folder;
            Note = "Collecting a report (" + PlayreportRules.Word(why) + ") from " + (g.Slots.Count + 1) + " cop" + (g.Slots.Count == 0 ? "y" : "ies") + "...";
            Log("collecting " + id + " (" + detail + ") into " + folder + " from " + (g.Slots.Count + 1) + " copies");
            MakeOwn(id, why, detail, g.Own.Path);
            return true;
        }

        string Safe(string text) { try { return _copy.Clean(text ?? ""); } catch (Exception) { return ""; } }

        void MakeOwn(string id, ReportWhy why, string detail, string target)
        {
            lock (_lock) { _ownFinished = false; _ownDone = null; _ownNote = ""; _ownFor = id; }
            try
            {
                _copy.MakeBundle(id, why, detail, target, (path, note) =>
                {
                    lock (_lock) { if (_ownFor != id) return; _ownDone = path; _ownNote = note ?? ""; _ownFinished = true; }
                });
            }
            catch (Exception ex) { lock (_lock) { _ownDone = null; _ownNote = ex.Message; _ownFinished = true; } }
        }

        /// <summary>The own bundle, once the worker is done: (true, path or null, note).</summary>
        bool OwnResult(string id, out string path, out string note)
        {
            lock (_lock)
            {
                path = _ownDone; note = _ownNote;
                if (!_ownFinished || _ownFor != id) return false;
                _ownFinished = false; _ownFor = null;
                return true;
            }
        }

        void Tidy(string root)
        {
            try
            {
                var names = new DirectoryInfo(root).GetDirectories("report-*").Select(d => d.Name).ToList();
                foreach (string old in PlayreportRules.ToRemove(names, PlayreportRules.KeepReports - 1))
                    try { Directory.Delete(Path.Combine(root, old), true); } catch (Exception) { }
            }
            catch (Exception) { }
        }

        void GatherTick(double now)
        {
            Gather g = _gather;
            string path, note;
            if (!g.Own.Final && OwnResult(g.Id, out path, out note))
            {
                if (path != null && File.Exists(path)) { g.Own.State = "done"; g.Own.Bytes = new FileInfo(path).Length; g.Own.Note = note; }
                else { g.Own.State = "failed"; g.Own.Note = note; }
            }
            if (!g.Own.Final && now - g.Started > 2 * PlayreportRules.AnswerSeconds) { g.Own.State = "failed"; g.Own.Note = "the bundle took too long"; lock (_lock) _ownFor = null; }
            foreach (Slot s in g.Slots.Values)
            {
                if (s.Final) continue;
                if (s.State == "waiting" && now - g.Started > PlayreportRules.AnswerSeconds) EndSlot(s, "no answer", "nothing came in " + (int)PlayreportRules.AnswerSeconds + " s (an older mod build, or the copy is stuck)");
                else if (s.State == "receiving" && now - s.LastAt > PlayreportRules.StallSeconds) EndSlot(s, "failed", "stopped after " + s.Next + " of " + s.Of + " parts");
            }
            if (g.Own.Final && g.Slots.Values.All(s => s.Final)) FinishGather("");
        }

        void EndSlot(Slot s, string state, string note)
        {
            s.State = state; s.Note = note ?? "";
            if (s.File != null) { try { s.File.Dispose(); } catch (Exception) { } s.File = null; }
            if (state != "done") try { if (File.Exists(s.Path + ".part")) File.Delete(s.Path + ".part"); } catch (Exception) { }
        }

        void FinishGather(string why)
        {
            Gather g = _gather;
            _gather = null;
            if (g == null) return;
            if (!g.Own.Final) g.Own.State = "failed";
            foreach (Slot s in g.Slots.Values) if (!s.Final) EndSlot(s, "failed", why == "" ? "not finished" : why);
            var lines = new List<string>();
            Func<Slot, string> line = s => System.IO.Path.GetFileName(s.Path) + " (" + (s == g.Own && _session.Mode != SessionMode.Host ? "this copy" : s.Player == Session.HostId ? "host" : "player " + s.Player) + (s.Name != "" && s.Name != "this copy" ? ", " + s.Name : "") + "): " + s.State
                + (s.State == "done" ? ", " + LogBundle.SizeText(s.Bytes) : "") + (s.Note != "" ? " - " + s.Note : "");
            lines.Add(line(g.Own));
            foreach (Slot s in g.Slots.Values.OrderBy(x => x.Player)) lines.Add(line(s));
            int copies = (g.Own.State == "done" ? 1 : 0) + g.Slots.Values.Count(s => s.State == "done");
            bool alone = _session.Mode != SessionMode.Host;
            string sendTo = alone ? "This report holds this copy only (no host collected it). Send this folder, zipped, with a few words on what happened, to whoever collects the playtest reports." : null;
            var facts = new List<string>();
            Action<string, int> fact = (label, id) => { string f = _session.CopyFactsLine(id); if (f != "") facts.Add(label + ": " + f); };
            if (alone) fact("this copy", g.Own.Player);
            else
            {
                fact("host (" + PlayreportRules.CopyFile(Session.HostId) + ")", Session.HostId);
                foreach (Slot s in g.Slots.Values.OrderBy(x => x.Player)) fact("player " + s.Player + " (" + PlayreportRules.CopyFile(s.Player) + ")", s.Player);
            }
            string readme = PlayreportRules.Readme(g.Id, g.Why, Safe(g.Detail), g.By, g.StartedLocal, Now - g.Started, lines, TakeSkipped(), sendTo, facts);
            try { File.WriteAllText(Path.Combine(g.Folder, "README.txt"), readme); } catch (Exception ex) { Log("could not write README.txt: " + ex.Message); }
            Gathered++; LastCopies = copies; LastReadme = readme;
            Note = "Report ready: " + g.Folder + " (" + copies + " of " + (g.Slots.Count + 1) + " copies" + (why != "" ? "; " + why : "") + ")"
                + (alone ? ": this copy only; send that folder to whoever collects the playtest reports" : "");
            Log("report " + g.Id + " ready: " + copies + " of " + (g.Slots.Count + 1) + " copies in " + g.Folder);
        }

        // Third review pass: a player's ask that comes while a report is being made was dropped, with the asker told
        // "Asked the host" (a crash ask is sent once). One per reason waits now, and starts when the current one is done;
        // an ask for the same reason as the report being made is already covered by it.
        readonly List<KeyValuePair<ReportWhy, string>> _wants = new List<KeyValuePair<ReportWhy, string>>();
        public const int MaxWaitingWants = 4;
        /// <summary>Host: players' asks waiting for the current report to finish.</summary>
        public int WantsWaiting { get { return _wants.Count; } }

        void OnWant(Dictionary<string, string> v, int from)
        {
            ReportWhy why;
            if (!PlayreportRules.TryParse(Get(v, "why"), out why)) why = ReportWhy.Button;
            string detail = "asked by player " + from + (Get(v, "detail") != "" ? ": " + Short(Get(v, "detail")) : "");
            if (Busy)
            {
                if (_gather != null && _gather.Why == why) { Log("player " + from + "'s " + PlayreportRules.Word(why) + " ask is covered by the report being made (" + _gather.Id + ")"); return; }
                if (_wants.Count >= MaxWaitingWants || _wants.Any(w => w.Key == why)) { Log("player " + from + "'s " + PlayreportRules.Word(why) + " ask not kept: one for that reason waits already"); return; }
                _wants.Add(new KeyValuePair<ReportWhy, string>(why, detail));
                Log("player " + from + "'s " + PlayreportRules.Word(why) + " ask waits for the report being made");
                return;
            }
            Start(why, detail);
        }

        void OnPart(Dictionary<string, string> v, int from)
        {
            Gather g = _gather;
            Slot s;
            if (g == null || Get(v, "id") != g.Id || !g.Slots.TryGetValue(from, out s) || s.Final) return;
            int n, of;
            if (!int.TryParse(Get(v, "n"), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) || !int.TryParse(Get(v, "of"), NumberStyles.Integer, CultureInfo.InvariantCulture, out of)
                || of < 1 || of > PlayreportRules.PartsFor(PlayreportRules.MaxReceiveBytes) || n != s.Next || (s.Of != 0 && of != s.Of))
            { EndSlot(s, "failed", "a part came out of order or with a bad count"); return; }
            byte[] data;
            try { data = Convert.FromBase64String(Get(v, "data")); }
            catch (Exception) { EndSlot(s, "failed", "a part could not be read"); return; }
            if (data.Length > PlayreportRules.PartBytes || s.Bytes + data.Length > PlayreportRules.MaxReceiveBytes) { EndSlot(s, "failed", "larger than " + LogBundle.SizeText(PlayreportRules.MaxReceiveBytes)); return; }
            try
            {
                if (s.File == null) s.File = new FileStream(s.Path + ".part", FileMode.Create, FileAccess.Write, FileShare.Read);
                s.File.Write(data, 0, data.Length);
            }
            catch (Exception ex) { EndSlot(s, "failed", "could not write: " + ex.Message); return; }
            s.State = "receiving"; s.Of = of; s.Next = n + 1; s.Bytes += data.Length; s.LastAt = Now;
            if (s.Next < of) return;
            try
            {
                s.File.Dispose(); s.File = null;
                if (File.Exists(s.Path)) File.Delete(s.Path);
                File.Move(s.Path + ".part", s.Path);
                s.State = "done"; s.Note = Short(Get(v, "note"));
            }
            catch (Exception ex) { EndSlot(s, "failed", "could not keep the file: " + ex.Message); }
        }

        void OnNone(Dictionary<string, string> v, int from)
        {
            Gather g = _gather;
            Slot s;
            if (g == null || Get(v, "id") != g.Id || !g.Slots.TryGetValue(from, out s) || s.Final) return;
            EndSlot(s, "none", Short(Get(v, "note")));
        }

        // ---- joined copy: making and sending this copy's bundle

        class Outgoing { public string Id = ""; public string Path; public bool Made; public FileStream File; public int Next, Of; public double Started; }
        Outgoing _out;

        void OnAsk(Dictionary<string, string> v)
        {
            string id = Get(v, "id");
            if (!PlayreportRules.ValidId(id)) { Log("an ask with a bad id was ignored"); return; }
            if (_out != null || _gather != null)
            {
                _session.SendGame(PlayreportRules.NoneTopic, new Dictionary<string, string> { { "id", id }, { "note", "still busy with an earlier report" } });
                return;
            }
            ReportWhy why;
            if (!PlayreportRules.TryParse(Get(v, "why"), out why)) why = ReportWhy.Button;
            string root = Root;
            if (string.IsNullOrEmpty(root)) { _session.SendGame(PlayreportRules.NoneTopic, new Dictionary<string, string> { { "id", id }, { "note", "no logs folder known" } }); return; }
            string path;
            try { string dir = Path.Combine(root, "sent"); Directory.CreateDirectory(dir); path = Path.Combine(dir, id + ".zip"); TidySent(dir); }
            catch (Exception ex) { _session.SendGame(PlayreportRules.NoneTopic, new Dictionary<string, string> { { "id", id }, { "note", "could not make a folder: " + ex.Message } }); return; }
            _out = new Outgoing { Id = id, Path = path, Started = Now };
            Note = "The host asked for a report (" + PlayreportRules.Word(why) + "); making this copy's part...";
            Log("the host asked for " + id + "; making this copy's bundle");
            MakeOwn(id, why, Get(v, "detail"), path);
        }

        static void TidySent(string dir)
        {
            try
            {
                var names = new DirectoryInfo(dir).GetFiles("report-*.zip").Select(f => f.Name).ToList();
                foreach (string old in PlayreportRules.ToRemove(names, 4)) try { File.Delete(Path.Combine(dir, old)); } catch (Exception) { }
            }
            catch (Exception) { }
        }

        void OutTick(double now)
        {
            Outgoing o = _out;
            if (_session.Mode != SessionMode.Client || !_session.Welcomed) { Log("left the session before " + o.Id + " was sent"); CloseOut(); return; }
            if (!o.Made)
            {
                string path, note;
                if (!OwnResult(o.Id, out path, out note))
                {
                    if (now - o.Started > PlayreportRules.AnswerSeconds) { _session.SendGame(PlayreportRules.NoneTopic, new Dictionary<string, string> { { "id", o.Id }, { "note", "the bundle took too long" } }); CloseOut(); }
                    return;
                }
                long size = 0;
                try { if (path != null) size = new FileInfo(path).Length; } catch (Exception) { path = null; }
                if (path == null || size > PlayreportRules.MaxReceiveBytes)
                {
                    _session.SendGame(PlayreportRules.NoneTopic, new Dictionary<string, string> { { "id", o.Id }, { "note", path == null ? "no bundle: " + note : "the bundle is too large (" + LogBundle.SizeText(size) + ")" } });
                    Note = "Could not send this copy's part of the report: " + note;
                    CloseOut();
                    return;
                }
                try { o.File = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read); }
                catch (Exception ex) { _session.SendGame(PlayreportRules.NoneTopic, new Dictionary<string, string> { { "id", o.Id }, { "note", "could not read the bundle: " + ex.Message } }); CloseOut(); return; }
                o.Made = true; o.Of = PlayreportRules.PartsFor(size);
                LastFolder = path;
                Note = "Sending this copy's part of the report to the host (" + LogBundle.SizeText(size) + ")...";
            }
            // One part per frame at most, and only while the bulk lane has room: never ahead of orders or snapshots.
            if (_session.BulkQueued(Session.HostId) >= PlayreportRules.LaneRoom) return;
            var buf = new byte[PlayreportRules.PartBytes];
            int have = 0, got;
            try { while (have < buf.Length && (got = o.File.Read(buf, have, buf.Length - have)) > 0) have += got; }
            catch (Exception ex) { _session.SendGame(PlayreportRules.NoneTopic, new Dictionary<string, string> { { "id", o.Id }, { "note", "could not read the bundle: " + ex.Message } }); CloseOut(); return; }
            var v = new Dictionary<string, string>
            {
                { "id", o.Id }, { "n", o.Next.ToString(CultureInfo.InvariantCulture) }, { "of", o.Of.ToString(CultureInfo.InvariantCulture) },
                { "data", Convert.ToBase64String(buf, 0, have) }
            };
            if (!_session.SendGameBulk(PlayreportRules.PartTopic, v, Session.HostId)) { Log("could not send a part of " + o.Id); CloseOut(); return; }
            o.Next++;
            if (o.Next >= o.Of)
            {
                Sent++;
                Note = "This copy's part of the report went to the host (" + o.Of + " part" + (o.Of == 1 ? "" : "s") + ")";
                Log("sent " + o.Id + " to the host in " + o.Of + " parts");
                CloseOut();
            }
        }

        void CloseOut()
        {
            if (_out == null) return;
            if (_out.File != null) try { _out.File.Dispose(); } catch (Exception) { }
            _out = null;
        }

        // ---- every frame and messages

        public void Tick()
        {
            double now = Now;
            if (_gather != null) GatherTick(now);
            if (_out != null) OutTick(now);
            if (_wants.Count > 0 && !Busy)
            {
                var w = _wants[0]; _wants.RemoveAt(0);
                if (_session.Mode == SessionMode.Host) { _lastAt.Remove(w.Key); Start(w.Key, w.Value); }   // asked while busy: the gap does not hold it back
            }
            if (_session.Mode == SessionMode.Client && _session.Welcomed) { if (_welcomedAt < 0) _welcomedAt = now; }
            else _welcomedAt = -1;
            HostLostTick(now);
            StallTick(now);
            // A crash in the last run: once the copies play together, collect from everyone (the others' logs of the
            // same time, and this copy's Player-prev.log). Joined: 20 s after being let in; host: once a player is in.
            if (_crashPending && !Busy)
            {
                bool ready = (_session.Mode == SessionMode.Client && _welcomedAt >= 0 && now - _welcomedAt > 20)
                    || (_session.Mode == SessionMode.Host && _session.Players.Any(p => p.Id != Session.HostId));
                if (ready) { _crashPending = false; _lastAt.Remove(ReportWhy.Crash); Start(ReportWhy.Crash, "the last run ended without closing: " + _crashDetail); }
            }
        }

        // Weak-spot sweep item 10: a hang left no report. When the rejoin hold, the host-save load wait or the host's
        // loading pause lasts well past its own limit (Session.StallNow), this copy makes a "stall" report (the host
        // gathers from everyone when this is the host or a joined copy that is in the session). A game that is frozen
        // for good runs no code at all, so the marker's last heartbeat is what the next start reports.
        string _stallKind = ""; bool _stallReported;
        void StallTick(double now)
        {
            double secs;
            string kind = _session.StallNow(out secs);
            if (kind == "") { _stallKind = ""; _stallReported = false; return; }
            if (kind != _stallKind) { _stallKind = kind; _stallReported = false; }
            if (_stallReported || Busy) return;
            _stallReported = true;
            Start(ReportWhy.Stall, kind + " has lasted " + (int)secs + " s, past its limit");
        }

        // Weak-spot sweep item 2: the host's game crashed (or its link died) and it did not come back. Only the host
        // gathers, and a dropped player's report is the host's job, so the two or three players left had nothing unless
        // one of them pressed the button. Now each joined copy keeps its own bundle once the host has been gone
        // HostLostReportSeconds without this copy getting back in; the host's own crash marker covers its side at its
        // next start.
        double _hostLostSeen = -1, _hostLostSince = -1;
        /// <summary>Joined copy: waiting to see whether the host comes back before keeping a report of its own.</summary>
        public bool HostLostWaiting { get { return _hostLostSince >= 0; } }

        void HostLostTick(double now)
        {
            if (_session.Mode == SessionMode.Host) { _hostLostSince = -1; return; }
            double at = _session.HostLostAt;
            if (at >= 0 && at != _hostLostSeen) { _hostLostSeen = at; _hostLostSince = now; Log("lost the host; a report of this copy is kept if it is not back within " + (int)PlayreportRules.HostLostReportSeconds + " s"); }
            if (_hostLostSince < 0) return;
            if (_session.Mode == SessionMode.Client && _session.Welcomed) { _hostLostSince = -1; Log("back with the host: no report for the lost connection"); return; }
            if (now - _hostLostSince < PlayreportRules.HostLostReportSeconds || Busy) return;
            _hostLostSince = -1;
            Start(ReportWhy.Lost, "lost the host without a goodbye and not back within " + (int)PlayreportRules.HostLostReportSeconds + " s" + (_session.HostLostAfterSleep ? " (this computer had been asleep or stalled)" : ""));
        }

        /// <summary>From the game part's OnGameMessage: true for the "playreport." topics.</summary>
        public bool OnMessage(string topic, Dictionary<string, string> v, int from)
        {
            if (topic == null || !topic.StartsWith(PlayreportRules.Prefix, StringComparison.Ordinal)) return false;
            v = v ?? new Dictionary<string, string>();
            try
            {
                if (_session.Mode == SessionMode.Host)
                {
                    if (topic == PlayreportRules.WantTopic) OnWant(v, from);
                    else if (topic == PlayreportRules.PartTopic) OnPart(v, from);
                    else if (topic == PlayreportRules.NoneTopic) OnNone(v, from);
                }
                else if (_session.Mode == SessionMode.Client && topic == PlayreportRules.AskTopic && from == Session.HostId) OnAsk(v);
            }
            catch (Exception ex) { Log("message " + topic + " failed: " + ex.Message); }
            return true;
        }

        static string Get(Dictionary<string, string> v, string k) { string s; return v != null && v.TryGetValue(k, out s) ? s ?? "" : ""; }
    }
}

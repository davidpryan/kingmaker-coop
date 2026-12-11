// Thread "blackbox": a session recorder ("black box") and its offline readers, so a co-op bug can be replayed.
// Game-free and Steam-free: it sees only transports, protocol bytes and IGame.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    /// <summary>What one record in a recording is.</summary>
    public enum RecKind : byte
    {
        /// <summary>Values: format, mod, protocol, build, game, dlcs, role, started... (first record of every segment).</summary>
        Header = 1,
        /// <summary>A message this copy sent (priority lane; Bulk flag for the bulk lane).</summary>
        Send = 2,
        /// <summary>A message this copy received (handed to the session).</summary>
        Recv = 3,
        Connected = 4,
        Disconnected = 5,
        /// <summary>A transport error or info line (payload: UTF-8 text).</summary>
        NetText = 6,
        /// <summary>A game-side input that does not go through a message (Blackbox.NoteLocal): a Game message kind+values.</summary>
        Local = 7,
        /// <summary>This copy's own state summary, as changes since the last one (a Game message "digest").</summary>
        Digest = 8,
        /// <summary>A session note (state-check report and such): a Game message kind+values.</summary>
        Note = 9,
        /// <summary>This copy closed a connection itself (ITransport.Disconnect).</summary>
        Drop = 10,
        /// <summary>The recording ends here (payload: UTF-8 reason).</summary>
        End = 11,
        /// <summary>A local input the session was given (SendGame, a sent order, SendBot): the protocol message as sent.
        /// The replay gives it to the fresh session again. The sends that follow store it as a repeat (no second copy).</summary>
        Input = 12,
    }

    /// <summary>
    /// Thread "blackbox": records every protocol message a Session sends and receives (both lanes), with a monotonic
    /// time, the session clock, direction, lane, connection and player, plus local inputs, this copy's state
    /// summaries and the state-check reports, to Mods/KingmakerCoop/logs/recordings/rec-*.bbx.
    ///
    /// The recorder sits around the session's transport (outside any simulated lag), so the one choke point is
    /// the transport: every Send, SendBulk, Disconnect and every event TryDequeue hands to the session.
    /// It never throws into the session: every failure is caught, the recorder switches itself off and logs one line.
    ///
    /// File: "KCBB" 0x01, then records: 0xB7, kind, flags (1 bulk, 2 truncated, 4 elided, 8 repeat of the previous
    /// payload), monotonic µs (int64), session µs (int64), conn (int32), player (int32), full length (int32),
    /// stored length (int32), stored payload, FNV-1a 32 of everything from kind to the end of the payload.
    /// Save pieces are elided (length only); payloads over MaxPayloadBytes are cut. A recording is split into
    /// segments of SegmentBytes; past SessionBytes the oldest segment but the first (the join) is deleted; only the
    /// newest KeepSessions recordings of each role (host, client) stay in the folder, and never deleted are a
    /// recording that is being written and the first recording of the session going on (issue #125).
    /// </summary>
    public static class Blackbox
    {
        public const byte Marker = 0xB7;
        public const int RecordHeaderBytes = 35;
        public const int FormatVersion = 1;
        public static readonly byte[] Magic = { (byte)'K', (byte)'C', (byte)'B', (byte)'B', 1 };
        public const byte FlagBulk = 1, FlagTruncated = 2, FlagElided = 4, FlagRepeat = 8;

        /// <summary>Folder for recordings; null: nothing is recorded (tests, or before the mod set it).</summary>
        public static string Folder;
        public static long SegmentBytes = 10L * 1024 * 1024;
        public static long SessionBytes = 50L * 1024 * 1024;
        public static int KeepSessions = 5;
        public static int MaxPayloadBytes = 256 * 1024;
        /// <summary>Cut payloads keep this many bytes (type and topic stay readable).</summary>
        public static int CutKeepBytes = 256;
        /// <summary>Extra header values from the game layer (build fingerprint, switches). Called on the game thread.</summary>
        public static Func<Dictionary<string, string>> ExtraHeader;
        /// <summary>Tests: the recorder's "monotonic" clock in seconds (null: a Stopwatch started with the recording).</summary>
        public static Func<double> TimeSource;
        /// <summary>The newest recorder still open (the game has one session); NoteLocal writes there.</summary>
        public static BlackboxRecorder Current;
        /// <summary>Issue #56: the game-state track ("game" and "frames" notes). Tests switch it off to make a recording as older builds wrote it.</summary>
        public static bool GameTrackOn = true;

        static bool _listening;

        // ---- issue #125: what pruning must leave alone, and starting again after a recording stopped
        /// <summary>Another process's recording written to in the last this many seconds is taken as still being recorded and is not pruned.</summary>
        public static double SpareSeconds = 300;
        /// <summary>How often an open recording checks that its file is still there and that it is still recording.</summary>
        public static double WatchSeconds = 10;
        /// <summary>How many times one session starts a new recording after its recording stopped or its file vanished.</summary>
        public static int MaxRestarts = 3;
        static readonly object _liveLock = new object();
        static readonly HashSet<string> _live = new HashSet<string>(StringComparer.Ordinal);                // recordings this process has open
        static readonly Dictionary<string, string> _firstOf = new Dictionary<string, string>(StringComparer.Ordinal);   // role -> first recording of the session going on (reconnects continue it)

        internal static void Live(string key, bool open) { lock (_liveLock) { if (open) _live.Add(key); else _live.Remove(key); } }

        /// <summary>A session starts (not a reconnect): its recording is the one reconnects must never prune.</summary>
        internal static void NoteSession(string folder, string role, string key, bool continues)
        {
            lock (_liveLock)
            {
                string first;
                bool there = false;
                if (continues && _firstOf.TryGetValue(role ?? "", out first))
                    try { there = File.Exists(Path.Combine(folder, first + ".s000.bbx")); } catch (Exception) { }
                if (!there) _firstOf[role ?? ""] = key;
            }
        }

        /// <summary>The recording that began the session this process is in for that role ("" when none).</summary>
        public static string FirstOfSession(string role) { lock (_liveLock) { string k; return _firstOf.TryGetValue(role ?? "", out k) ? k : ""; } }

        /// <summary>"rec-20261130-101500-host-1234-abcdef" -> "host" ("" when the name is not of that shape).</summary>
        public static string NameRole(string key) { string[] p = (key ?? "").Split('-'); return p.Length == 6 && p[0] == "rec" ? p[3] : ""; }
        /// <summary>The process id in a recording's name (-1 when the name is not of that shape).</summary>
        public static int NamePid(string key) { string[] p = (key ?? "").Split('-'); int pid; return p.Length == 6 && p[0] == "rec" && int.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out pid) ? pid : -1; }

        static int _pid = -2;
        internal static int Pid { get { if (_pid == -2) { try { _pid = Process.GetCurrentProcess().Id; } catch (Exception) { _pid = 0; } } return _pid; } }

        /// <summary>
        /// Pruning never deletes: a recording this process has open, the first recording of the session this process is
        /// in, and another process's recording that was written to in the last SpareSeconds (two copies of the game
        /// sharing one folder: the other copy is probably still recording into it).
        /// </summary>
        public static bool Spared(string key, DateTime lastWriteUtc, DateTime nowUtc)
        {
            lock (_liveLock)
            {
                if (_live.Contains(key)) return true;
                foreach (var kv in _firstOf) if (kv.Value == key) return true;
            }
            int pid = NamePid(key);
            return pid != Pid && (nowUtc - lastWriteUtc).TotalSeconds < SpareSeconds;
        }

        /// <summary>
        /// Session: wrap a transport in a recorder when recording is on (Folder set, switch on). Otherwise, or on any
        /// problem, the transport is returned as it is.
        /// </summary>
        public static ITransport Wrap(ITransport inner, string role, IGame game, Func<double> clock, Func<int, int> playerOf)
        {
            return Wrap(inner, role, game, clock, playerOf, false);
        }

        /// <summary>continues: this recording goes on with the session before it (a reconnect), so the session's first
        /// recording stays the one pruning never deletes (issue #125).</summary>
        public static ITransport Wrap(ITransport inner, string role, IGame game, Func<double> clock, Func<int, int> playerOf, bool continues)
        {
            if (inner == null || string.IsNullOrEmpty(Folder) || !FeatureSwitches.On(FeatureSwitches.Recording)) return inner;
            try
            {
                if (!_listening) { _listening = true; FeatureSwitches.Changed += SwitchChanged; }
                var rec = BlackboxRecorder.Open(Folder, role, game, clock, inner is ISendLanes);
                if (rec == null) return inner;
                Current = rec;
                NoteSession(Folder, rec.Role, rec.SessionKeyName, continues);
                return inner is ISendLanes ? new BlackboxLanesTransport(inner, rec, playerOf) : new BlackboxTransport(inner, rec, playerOf);
            }
            catch (Exception ex)
            {
                SafeLog(game, "Co-op: session recording could not start (" + ex.Message + "); playing on without it");
                return inner;
            }
        }

        static void SwitchChanged(string name, bool on)
        {
            if (on || !string.Equals(name, FeatureSwitches.Recording, StringComparison.OrdinalIgnoreCase)) return;
            BlackboxRecorder c = Current;
            if (c != null) c.Close("switched off");
        }

        /// <summary>The transport under a recorder (or the transport itself).</summary>
        public static ITransport Inner(ITransport t) { var b = t as BlackboxTransport; return b != null ? b.Inner : t; }
        /// <summary>The recorder around a transport, or null.</summary>
        public static BlackboxRecorder Of(ITransport t) { var b = t as BlackboxTransport; return b != null ? b.Recorder : null; }

        /// <summary>Game layer: a local input that does not travel as a message (an order cancelled here, a click...).</summary>
        public static void NoteLocal(string kind, Dictionary<string, string> values)
        {
            BlackboxRecorder c = Current;
            if (c != null) c.Note(RecKind.Local, kind, values);
        }

        /// <summary>Session: a note (for example the state-check report) on the recorder around this transport.</summary>
        public static void Note(ITransport t, string kind, string text)
        {
            var b = t as BlackboxTransport;
            if (b != null) b.Recorder.Note(RecKind.Note, kind, new Dictionary<string, string> { { "text", text ?? "" } });
        }

        /// <summary>Session: a note with values (a host's Assign, which the replay applies again).</summary>
        public static void Note(ITransport t, string kind, Dictionary<string, string> values)
        {
            var b = t as BlackboxTransport;
            if (b != null) b.Recorder.Note(RecKind.Note, kind, values);
        }

        /// <summary>Session: a local input about to be sent (the encoded message; the sends that follow repeat it).</summary>
        public static void Input(ITransport t, byte[] message)
        {
            var b = t as BlackboxTransport;
            if (b != null && message != null && b.Recorder.Active) b.Recorder.Write(RecKind.Input, -1, -1, message, false);
        }

        /// <summary>Session: this copy's state summary, just sampled.</summary>
        public static void Digest(ITransport t, Dictionary<string, string> d)
        {
            var b = t as BlackboxTransport;
            if (b != null && d != null) b.Recorder.NoteDigest(d);
        }

        /// <summary>"Save my logs": the newest recording files, newest first (flushes the open one first).</summary>
        public static List<string> FilesForLogs(string folder, int sessions)
        {
            return FilesForLogs(folder, sessions, long.MaxValue, DateTime.MinValue, null);
        }

        /// <summary>Most bytes of recordings that "Save my logs" puts into one zip (issue #3).</summary>
        public static long LogsRecordingBytes = 20L * 1024 * 1024;

        /// <summary>
        /// "Save my logs" with a size budget: the newest `sessions` recordings last written since `sinceUtc`, newest
        /// first, at most `maxBytes` in all (see PickForLogs). Files left out are added to `leftOut` with the reason.
        /// </summary>
        public static List<string> FilesForLogs(string folder, int sessions, long maxBytes, DateTime sinceUtc, List<string> leftOut)
        {
            var list = new List<string>();
            try
            {
                BlackboxRecorder c = Current;
                if (c != null) c.Flush();
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return list;
                var sized = new List<List<KeyValuePair<string, long>>>();
                foreach (var g in Sessions(folder))
                {
                    var files = g.Value.Select(f => new FileInfo(f)).ToList();
                    if (files.Count == 0 || files.Max(f => f.LastWriteTimeUtc) < sinceUtc) continue;
                    sized.Add(files.Select(f => new KeyValuePair<string, long>(f.FullName, f.Length)).ToList());
                }
                list = PickForLogs(sized, sessions, maxBytes, leftOut);
            }
            catch (Exception) { }
            return list;
        }

        /// <summary>
        /// Game-free choice of recording segments for the logs zip. `sessions`: newest first, each its segments in order
        /// (path, bytes). The newest session is served first. In each session the first segment (the join) comes first,
        /// then the newest segments going back in time; the first one that does not fit ends that session, so the
        /// segments cut are the middle ones. Nothing is split. Takes at most `maxSessions` sessions.
        /// </summary>
        public static List<string> PickForLogs(List<List<KeyValuePair<string, long>>> sessions, int maxSessions, long maxBytes, List<string> leftOut)
        {
            var picked = new List<string>();
            long left = maxBytes;
            int n = 0;
            foreach (var segs in sessions)
            {
                if (segs == null || segs.Count == 0) continue;
                if (n++ >= maxSessions) continue;   // older recordings are simply not offered (as before)
                var take = new bool[segs.Count];
                if (segs[0].Value <= left) { take[0] = true; left -= segs[0].Value; }
                for (int i = segs.Count - 1; i >= 1; i--)
                {
                    if (segs[i].Value > left) break;
                    take[i] = true; left -= segs[i].Value;
                }
                for (int i = 0; i < segs.Count; i++)
                {
                    if (take[i]) picked.Add(segs[i].Key);
                    else if (leftOut != null) leftOut.Add(Path.GetFileName(segs[i].Key) + " (" + segs[i].Value + " bytes): left out, recordings in the zip are capped at " + (maxBytes / (1024 * 1024)) + " MB");
                }
            }
            return picked;
        }

        /// <summary>Recordings in a folder, newest first: session key -> its segment files in order.</summary>
        public static List<KeyValuePair<string, List<string>>> Sessions(string folder)
        {
            var groups = new Dictionary<string, List<FileInfo>>();
            foreach (FileInfo f in new DirectoryInfo(folder).GetFiles("rec-*.bbx"))
            {
                string key = SessionKey(f.Name);
                List<FileInfo> l;
                if (!groups.TryGetValue(key, out l)) groups[key] = l = new List<FileInfo>();
                l.Add(f);
            }
            return groups.OrderByDescending(g => g.Value.Max(f => f.LastWriteTimeUtc)).ThenByDescending(g => g.Key, StringComparer.Ordinal)
                .Select(g => new KeyValuePair<string, List<string>>(g.Key, g.Value.OrderBy(f => f.Name, StringComparer.Ordinal).Select(f => f.FullName).ToList())).ToList();
        }

        /// <summary>"rec-X.s003.bbx" -> "rec-X".</summary>
        public static string SessionKey(string fileName)
        {
            string n = Path.GetFileName(fileName);
            if (n.EndsWith(".bbx", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
            int dot = n.LastIndexOf(".s", StringComparison.Ordinal);
            return dot > 0 ? n.Substring(0, dot) : n;
        }

        internal static void SafeLog(IGame game, string text)
        {
            try { if (game != null) game.Log(text); } catch (Exception) { }
        }

        // ---------------------------------------------------------------- small helpers shared by writer and reader

        public static uint Fnv(byte[] a, int start, int count, uint h)
        {
            for (int i = start, end = start + count; i < end; i++) { h ^= a[i]; h *= 16777619u; }
            return h;
        }
        public const uint FnvStart = 2166136261u;

        public static byte[] EncodeValues(string kind, Dictionary<string, string> values)
        {
            return Protocol.Encode(new Message { Type = MsgType.Game, Text = kind ?? "", Values = values ?? new Dictionary<string, string>() });
        }

        /// <summary>A short readable description of a protocol message ("Game dialog.answer answer=.. name=..").</summary>
        public static string Describe(Message m, int maxValues = 6)
        {
            if (m == null) return "(unreadable)";
            switch (m.Type)
            {
                case MsgType.Hello: return "Hello protocol " + m.ProtocolVersion + " mod " + m.ModVersion + " game " + m.GameVersion + " area " + m.Area;
                case MsgType.Welcome: return "Welcome player " + m.PlayerId + (m.Text != "" ? " (" + Cut(m.Text, 80) + ")" : "");
                case MsgType.Reject: return "Reject " + Cut(m.Text, 120);
                case MsgType.Bye: return "Bye " + Cut(m.Text, 80);
                case MsgType.Lobby: return "Lobby " + m.Area + " players " + m.Players.Count + " party " + string.Join(",", m.Party.Select(p => p.Name + "=" + p.OwnerId).ToArray());
                case MsgType.Command: return "Command " + m.Command.Kind + " " + m.Command.UnitId + (m.Command.HasPoint ? " at " + F(m.Command.X) + "," + F(m.Command.Y) + "," + F(m.Command.Z) : "") + (m.Command.TargetUnitId != "" ? " -> " + m.Command.TargetUnitId : "");
                case MsgType.Pause: return "Pause " + (m.Paused ? "on" : "off") + " by " + m.PlayerId;
                case MsgType.Snapshot: return "Snapshot " + m.Area + " " + m.Units.Count + " units" + (m.HasClock ? " t=" + F(m.HostTime) : "");
                case MsgType.SnapDelta: return "SnapDelta " + m.Area + " #" + m.Seq + " on #" + m.BaseSeq + " " + (m.Delta != null ? m.Delta.Units.Count + " changed, " + m.Delta.Removed.Count + " gone" : "") + " t=" + F(m.HostTime);   // #26
                case MsgType.SaveBegin: return "SaveBegin " + m.Text + " " + m.Size + " bytes" + (m.AutoLoad ? " autoload" : "");
                case MsgType.SaveChunk: return "SaveChunk " + m.PieceLength + " bytes";
                case MsgType.SaveEnd: return "SaveEnd";
                case MsgType.Inventory: return "Inventory gold " + m.Inventory.Gold + " xp " + m.Inventory.Xp + " kinds " + m.Inventory.Items.Count;
                case MsgType.LootTake: return "LootTake gold " + m.Inventory.Gold + " " + string.Join(",", m.Inventory.Items.Select(kv => kv.Key + "x" + kv.Value).Take(maxValues).ToArray());
                case MsgType.Equip: return "Equip " + m.UnitId + " " + m.Slots.Count + " slots";
                case MsgType.Resync: return "Resync" + (m.Urgent ? " urgent" : "");
                case MsgType.Digest: return "Digest " + m.Values.Count + " values" + (m.Urgent ? " urgent" : "") + (m.HasClock ? " t=" + F(m.HostTime) : "");
                case MsgType.Bot: return "Bot " + Cut(m.Text, 160);
                case MsgType.Ready: return "Ready";
                case MsgType.Flags: return "Flags " + m.Values.Count;
                case MsgType.Game: return "Game " + m.Text + " " + Values(m.Values, maxValues);
                default: return m.Type.ToString();
            }
        }

        public static string Values(Dictionary<string, string> v, int max)
        {
            if (v == null || v.Count == 0) return "";
            return string.Join(" ", v.Take(max).Select(kv => kv.Key + "=" + Cut(kv.Value, 40)).ToArray()) + (v.Count > max ? " (+" + (v.Count - max) + ")" : "");
        }

        static string F(double x) { return x.ToString("0.##", CultureInfo.InvariantCulture); }
        public static string Cut(string s, int n) { s = s ?? ""; s = s.Replace('\n', ' ').Replace('\r', ' '); return s.Length <= n ? s : s.Substring(0, n) + "..."; }
    }

    /// <summary>One open recording (all its segments). Thread-safe; never throws.</summary>
    public sealed class BlackboxRecorder
    {
        readonly object _lock = new object();
        readonly Stopwatch _watch = Stopwatch.StartNew();
        readonly Func<double> _clock;
        readonly IGame _game;
        readonly Dictionary<string, string> _header;
        readonly string _folder, _base;
        readonly byte[] _head = new byte[Blackbox.RecordHeaderBytes];
        readonly byte[] _tail = new byte[4];
        readonly List<KeyValuePair<string, long>> _segments = new List<KeyValuePair<string, long>>();
        FileStream _fs;
        long _segBytes;
        int _seg = -1;
        long _lastFlushMs;
        byte[] _lastPayload;
        RecordingNames _names = new RecordingNames();
        readonly bool _lanes;
        /// <summary>The players' names this recording replaced, and their aliases (for tests and the window).</summary>
        public RecordingNames Names { get { return _names; } }
        Dictionary<string, string> _lastDigest;
        int _digestsSinceFull;
        bool _contact;   // something came in from the other side (a Recv record): a session, not only an attempt

        public bool Active { get; private set; }
        public string Problem { get; private set; }
        public long Records { get; private set; }
        public long BytesWritten { get; private set; }
        public int SegmentsDeleted { get; private set; }
        public string Role { get; private set; }
        /// <summary>The file being written now.</summary>
        public string CurrentFile { get { var s = _segments; return s.Count > 0 ? s[s.Count - 1].Key : ""; } }
        public string SessionKeyName { get { return _base; } }
        public IList<string> Files { get { lock (_lock) return _segments.Select(s => s.Key).ToList(); } }

        BlackboxRecorder(string folder, string role, IGame game, Func<double> clock, bool lanes)
        {
            _folder = folder; _game = game; _clock = clock ?? (() => 0); Role = role ?? ""; _lanes = lanes;
            DateTime now = DateTime.UtcNow;
            int pid = Blackbox.Pid;
            _base = "rec-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Role + "-" + pid + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            var h = new Dictionary<string, string>();
            h["format"] = Blackbox.FormatVersion.ToString(CultureInfo.InvariantCulture);
            h["protocol"] = Protocol.Version.ToString(CultureInfo.InvariantCulture);
            h["role"] = Role;
            h["started"] = now.ToString("o", CultureInfo.InvariantCulture);
            h["startedTicks"] = now.Ticks.ToString(CultureInfo.InvariantCulture);
            h["sessionStart"] = Clock().ToString("R", CultureInfo.InvariantCulture);
            h["lanes"] = lanes ? "1" : "0";
            h["pid"] = pid.ToString(CultureInfo.InvariantCulture);
            try { h["mod"] = game.ModVersion ?? ""; } catch (Exception) { }
            try { h["game"] = game.GameVersion ?? ""; } catch (Exception) { }
            try { h["dlcs"] = string.Join(",", (game.Dlcs ?? new List<string>()).ToArray()); } catch (Exception) { }
            try { h["mods"] = string.Join(",", (game.OtherMods ?? new List<string>()).ToArray()); } catch (Exception) { }
            try { h["switches"] = FeatureSwitches.Summary(); } catch (Exception) { }
            try { Func<Dictionary<string, string>> extra = Blackbox.ExtraHeader; if (extra != null) foreach (var kv in extra() ?? new Dictionary<string, string>()) h[kv.Key] = kv.Value ?? ""; } catch (Exception) { }
            _header = h;
        }

        double Clock() { try { return _clock(); } catch (Exception) { return 0; } }

        /// <summary>Opens a new recording in folder (pruning older ones). Null when that fails (logged once).</summary>
        public static BlackboxRecorder Open(string folder, string role, IGame game, Func<double> clock, bool lanes)
        {
            var r = new BlackboxRecorder(folder, role, game, clock, lanes);
            try
            {
                Directory.CreateDirectory(folder);
                Prune(folder, Math.Max(0, Blackbox.KeepSessions - 1), r.Role);   // only this role's: a host never prunes client recordings (#125)
                r.Active = true;
                r.NextSegment();
                if (!r.Active) return null;
                Blackbox.Live(r._base, true);
                Blackbox.SafeLog(game, "Co-op: session recording on (" + r.Role + "): " + Path.Combine(folder, r._base) + ".s000.bbx");
                return r;
            }
            catch (Exception ex)
            {
                r.Active = false;
                try { if (r._fs != null) r._fs.Dispose(); } catch (Exception) { }
                Blackbox.SafeLog(game, "Co-op: session recording off: could not write in " + folder + " (" + ex.Message + ")");
                return null;
            }
        }

        /// <summary>Keep only the newest `keep` recordings of each role (host, client) in the folder.</summary>
        public static int Prune(string folder, int keep) { return Prune(folder, keep, null); }

        /// <summary>
        /// Keep only the newest `keep` recordings of one role (null: of each role) in the folder. Never deleted, whatever
        /// their age (issue #125): see Blackbox.Spared. Returns the number of files deleted.
        /// </summary>
        public static int Prune(string folder, int keep, string role)
        {
            int deleted = 0;
            DateTime now = DateTime.UtcNow;
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var g in Blackbox.Sessions(folder))
            {
                string r = Blackbox.NameRole(g.Key);
                if (role != null && r != role) continue;
                int n; seen.TryGetValue(r, out n); seen[r] = n + 1;
                if (n < keep) continue;
                DateTime written = DateTime.MinValue;
                foreach (string f in g.Value) try { DateTime w = File.GetLastWriteTimeUtc(f); if (w > written) written = w; } catch (Exception) { }
                if (Blackbox.Spared(g.Key, written, now)) continue;
                foreach (string f in g.Value)
                    try { File.Delete(f); deleted++; } catch (Exception) { }
            }
            return deleted;
        }

        /// <summary>Recording, and the file being written is still in the folder (something else may have deleted it).</summary>
        public bool FileThere
        {
            get
            {
                lock (_lock)
                {
                    if (!Active || _fs == null) return false;
                    try { return File.Exists(CurrentFile); } catch (Exception) { return true; }
                }
            }
        }

        /// <summary>
        /// Issue #125: this recording stopped (a write failed, or its file was deleted under it). Closes what is left of
        /// it and opens a new recording for the same session, which carries on with the same aliases for the players'
        /// names and says in a "continues" record which recording it follows. Null when that fails.
        /// </summary>
        public BlackboxRecorder StartAgain(string why)
        {
            try
            {
                string problem = Problem;
                Close(why);
                BlackboxRecorder r = Open(_folder, Role, _game, _clock, _lanes);
                if (r == null) return null;
                r._names = _names;
                r._contact = _contact;
                r.Note(RecKind.Note, "continues", new Dictionary<string, string> { { "of", _base }, { "why", why ?? "" }, { "problem", problem ?? "" }, { "records", Records.ToString(CultureInfo.InvariantCulture) } });
                Blackbox.SafeLog(_game, "Co-op: session recording started again (" + why + "); the earlier one ended after " + Records + " records");
                return r;
            }
            catch (Exception) { return null; }
        }

        void NextSegment()
        {
            if (_fs != null) { _fs.Flush(); _fs.Dispose(); _fs = null; }
            _seg++;
            string path = Path.Combine(_folder, _base + ".s" + _seg.ToString("000", CultureInfo.InvariantCulture) + ".bbx");
            _fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete, 64 * 1024);
            _fs.Write(Blackbox.Magic, 0, Blackbox.Magic.Length);
            _segBytes = Blackbox.Magic.Length;
            _segments.Add(new KeyValuePair<string, long>(path, _segBytes));
            _lastPayload = null; _lastDigest = null;
            var h = new Dictionary<string, string>(_header);
            h["segment"] = _seg.ToString(CultureInfo.InvariantCulture);
            WriteLocked(RecKind.Header, -1, -1, Blackbox.EncodeValues("header", h), 0);
            // Past the cap: the oldest segment after the first (the join) goes.
            long total = _segments.Sum(s => s.Value);
            while (total > Blackbox.SessionBytes && _segments.Count > 2)
            {
                KeyValuePair<string, long> old = _segments[1];
                try { File.Delete(old.Key); } catch (Exception) { }
                _segments.RemoveAt(1); SegmentsDeleted++;
                total -= old.Value;
            }
        }

        /// <summary>Records one message or event. Never throws.</summary>
        public void Write(RecKind kind, int conn, int player, byte[] payload, bool bulk)
        {
            if (!Active) return;
            lock (_lock)
            {
                if (!Active) return;
                try { WriteLocked(kind, conn, player, payload, bulk ? Blackbox.FlagBulk : (byte)0); }
                catch (Exception ex) { Fail(ex); }
            }
        }

        void WriteLocked(RecKind kind, int conn, int player, byte[] payload, byte flags)
        {
            byte[] original = payload;   // what the sender passed: the repeat test compares this one (issue #4)
            bool message = kind == RecKind.Send || kind == RecKind.Recv || kind == RecKind.Input;
            int full = payload == null ? 0 : payload.Length, stored = full;
            if (full > 0 && message)
            {
                if (payload[0] == (byte)MsgType.SaveChunk) { flags |= Blackbox.FlagElided; stored = 0; }
                else if (full > Blackbox.MaxPayloadBytes) { flags |= Blackbox.FlagTruncated; stored = Math.Min(full, Blackbox.CutKeepBytes); }
                else if (ReferenceEquals(payload, _lastPayload)) { flags |= Blackbox.FlagRepeat; stored = 0; }   // the host's same message to several players
            }
            if (stored > 0)
            {
                // Player names never reach the file: learned from Hello and Lobby, replaced by aliases (issue #4).
                payload = _names.Clean(payload, message && stored == full);
                if (stored == full) full = stored = payload.Length;
            }
            long need = Blackbox.RecordHeaderBytes + stored + 4;
            if (kind != RecKind.Header && _segBytes + need > Blackbox.SegmentBytes && _segBytes > 64)
            {
                NextSegment();
                if ((flags & Blackbox.FlagRepeat) != 0) { flags = (byte)(flags & ~Blackbox.FlagRepeat); payload = _names.Clean(payload, true); full = stored = payload.Length; need = Blackbox.RecordHeaderBytes + stored + 4; }
            }
            long ms = _watch.ElapsedMilliseconds;
            byte[] h = _head;
            h[0] = Blackbox.Marker; h[1] = (byte)kind; h[2] = flags;
            Func<double> ts = Blackbox.TimeSource;
            Put64(h, 3, ts != null ? (long)Math.Round(ts() * 1e6) : _watch.Elapsed.Ticks / 10);
            Put64(h, 11, (long)Math.Round(Clock() * 1e6));
            Put32(h, 19, conn); Put32(h, 23, player); Put32(h, 27, full); Put32(h, 31, stored);
            uint sum = Blackbox.Fnv(h, 1, h.Length - 1, Blackbox.FnvStart);
            if (stored > 0) sum = Blackbox.Fnv(payload, 0, stored, sum);
            Put32(_tail, 0, (int)sum);
            _fs.Write(h, 0, h.Length);
            if (stored > 0) _fs.Write(payload, 0, stored);
            _fs.Write(_tail, 0, 4);
            if (kind == RecKind.Recv) _contact = true;
            if (stored == full && full > 0 && message) _lastPayload = original;
            _segBytes += need; BytesWritten += need; Records++;
            int last = _segments.Count - 1;
            _segments[last] = new KeyValuePair<string, long>(_segments[last].Key, _segBytes);
            if (ms - _lastFlushMs >= 1000) { _lastFlushMs = ms; _fs.Flush(); }
        }

        static void Put32(byte[] a, int at, int v) { a[at] = (byte)v; a[at + 1] = (byte)(v >> 8); a[at + 2] = (byte)(v >> 16); a[at + 3] = (byte)(v >> 24); }
        static void Put64(byte[] a, int at, long v) { Put32(a, at, (int)v); Put32(a, at + 4, (int)(v >> 32)); }

        public void Note(RecKind kind, string name, Dictionary<string, string> values)
        {
            if (!Active) return;
            try { Write(kind, -1, -1, Blackbox.EncodeValues(name, values), false); }
            catch (Exception ex) { lock (_lock) Fail(ex); }
        }

        /// <summary>This copy's state summary: only the keys that changed since the last one (all of them every 30th).</summary>
        public void NoteDigest(Dictionary<string, string> d)
        {
            if (!Active) return;
            try
            {
                Dictionary<string, string> delta;
                lock (_lock)
                {
                    bool full = _lastDigest == null || ++_digestsSinceFull >= 30;
                    if (full) { _digestsSinceFull = 0; delta = new Dictionary<string, string>(d); delta[DigestFull] = "1"; }
                    else
                    {
                        delta = new Dictionary<string, string>();
                        foreach (var kv in d) { string old; if (!_lastDigest.TryGetValue(kv.Key, out old) || old != kv.Value) delta[kv.Key] = kv.Value; }
                        foreach (var kv in _lastDigest) if (!d.ContainsKey(kv.Key)) delta[DigestRemoved + kv.Key] = "";
                    }
                    _lastDigest = d;   // #155: the caller hands over a dictionary nobody changes afterwards (Session.SampleDigest)
                }
                Write(RecKind.Digest, -1, -1, Blackbox.EncodeValues("digest", delta), false);
            }
            catch (Exception ex) { lock (_lock) Fail(ex); }
        }
        public const string DigestFull = "\u0001full", DigestRemoved = "\u0001-";

        public void Flush()
        {
            lock (_lock)
            {
                if (!Active || _fs == null) return;
                try { _fs.Flush(); _lastFlushMs = _watch.ElapsedMilliseconds; } catch (Exception ex) { Fail(ex); }
            }
        }

        public void Close(string why)
        {
            lock (_lock)
            {
                if (Active)
                {
                    try { WriteLocked(RecKind.End, -1, -1, Encoding.UTF8.GetBytes(why ?? ""), 0); } catch (Exception) { }
                    Active = false;
                }
                try { if (_fs != null) { _fs.Flush(); _fs.Dispose(); } } catch (Exception) { }
                _fs = null;
            }
            if (ReferenceEquals(Blackbox.Current, this)) Blackbox.Current = null;
            Blackbox.Live(_base, false);
            if (!_contact && Role == "client") KeepOnlyThisAttempt();
        }

        // Issue #64: every reconnect attempt opens a recording, and opening prunes the folder to KeepSessions. Attempts
        // that never heard from the other side would push the recording of the session that dropped out of the folder.
        // So of the client recordings with no contact that this copy closed, only the newest stays (one failed attempt still
        // shows how it failed); the older one is deleted when the next one closes.
        static readonly object _attemptLock = new object();
        static List<string> _lastAttemptFiles;

        void KeepOnlyThisAttempt()
        {
            try
            {
                List<string> older;
                lock (_attemptLock) { older = _lastAttemptFiles; _lastAttemptFiles = _segments.Select(s => s.Key).ToList(); }
                if (older == null) return;
                foreach (string f in older)
                    if (!_segments.Any(s => s.Key == f) && string.Equals(Path.GetDirectoryName(f), Path.GetDirectoryName(Path.Combine(_folder, "x")), StringComparison.Ordinal)) try { File.Delete(f); } catch (Exception) { }
            }
            catch (Exception) { }
        }

        void Fail(Exception ex)
        {
            if (!Active) return;
            Active = false;
            Problem = ex.Message;
            try { if (_fs != null) _fs.Dispose(); } catch (Exception) { }
            _fs = null;
            if (ReferenceEquals(Blackbox.Current, this)) Blackbox.Current = null;
            Blackbox.Live(_base, false);
            Blackbox.SafeLog(_game, "Co-op: session recording stopped (" + ex.GetType().Name + ": " + ex.Message + "); the session carries on without it");
        }

        /// <summary>One line for the bot and the mod window.</summary>
        public string Describe()
        {
            return (Active ? "recording" : "stopped" + (Problem != null ? " (" + Problem + ")" : "")) + ": " + Records + " records, " + (BytesWritten / 1024) + " KB, "
                + _segments.Count + " segment(s)" + (SegmentsDeleted > 0 ? ", " + SegmentsDeleted + " older segment(s) deleted" : "") + ", " + Path.GetFileName(CurrentFile);
        }
    }

    /// <summary>The recorder around a transport without a bulk lane.</summary>
    public class BlackboxTransport : ITransport
    {
        public readonly ITransport Inner;
        /// <summary>The recording being written (a new one after the first stopped or its file vanished, issue #125).</summary>
        public BlackboxRecorder Recorder { get; private set; }
        readonly Func<int, int> _playerOf;
        readonly Stopwatch _watch = Stopwatch.StartNew();
        long _nextWatchMs;
        bool _disposed;
        /// <summary>How many times this session started a new recording.</summary>
        public int Restarts { get; private set; }

        public BlackboxTransport(ITransport inner, BlackboxRecorder recorder, Func<int, int> playerOf)
        {
            Inner = inner; Recorder = recorder; _playerOf = playerOf;
        }

        protected int PlayerOf(int conn)
        {
            try { return _playerOf != null ? _playerOf(conn) : -1; } catch (Exception) { return -1; }
        }

        public int ConnectionCount { get { return Inner.ConnectionCount; } }
        public void Poll() { Inner.Poll(); Watch(false); }

        /// <summary>
        /// Issue #125: every WatchSeconds (and when somebody connects), see that the recording is still being written and
        /// its file is still in the folder. If not, and recording is switched on, a new recording starts (at most
        /// MaxRestarts times in one session, so a disk that keeps failing does not fill the log).
        /// </summary>
        void Watch(bool now)
        {
            try
            {
                long ms = _watch.ElapsedMilliseconds;
                if (!now && ms < _nextWatchMs) return;
                _nextWatchMs = ms + (long)(Blackbox.WatchSeconds * 1000);
                BlackboxRecorder r = Recorder;
                if (_disposed || r == null || r.FileThere) return;
                if (Restarts >= Blackbox.MaxRestarts || string.IsNullOrEmpty(Blackbox.Folder) || !FeatureSwitches.On(FeatureSwitches.Recording)) return;
                Restarts++;
                BlackboxRecorder fresh = r.StartAgain(r.Active ? "its file was deleted" : "it had stopped");
                if (fresh == null) return;
                Recorder = fresh;
                if (Blackbox.Current == null) Blackbox.Current = fresh;
                Blackbox.NoteSession(Blackbox.Folder, fresh.Role, fresh.SessionKeyName, true);
            }
            catch (Exception) { }
        }

        public bool TryDequeue(out NetEvent e)
        {
            bool got = Inner.TryDequeue(out e);
            if (got && e != null && e.Kind == NetEventKind.Connected && !Recorder.Active) Watch(true);   // somebody joins: a stopped recording starts again
            if (got && e != null && Recorder.Active)
            {
                try
                {
                    switch (e.Kind)
                    {
                        case NetEventKind.Data: Recorder.Write(RecKind.Recv, e.ConnId, PlayerOf(e.ConnId), e.Data, false); break;
                        // Issue #94: the transport's texts name the other side's address (direct sessions); only the port is stored.
                        case NetEventKind.Connected: Recorder.Write(RecKind.Connected, e.ConnId, -1, Encoding.UTF8.GetBytes(RecordingNames.NoAddress(e.Text)), false); break;
                        case NetEventKind.Disconnected: Recorder.Write(RecKind.Disconnected, e.ConnId, PlayerOf(e.ConnId), Encoding.UTF8.GetBytes(RecordingNames.NoAddress(e.Text)), false); break;
                        default: Recorder.Write(RecKind.NetText, e.ConnId, (int)e.Kind, Encoding.UTF8.GetBytes(RecordingNames.NoAddress(e.Text)), false); break;
                    }
                }
                catch (Exception) { }
            }
            return got;
        }

        public void Send(int connId, byte[] payload)
        {
            Inner.Send(connId, payload);
            if (Recorder.Active) Recorder.Write(RecKind.Send, connId, PlayerOf(connId), payload, false);
        }

        public void Disconnect(int connId)
        {
            if (Recorder.Active) Recorder.Write(RecKind.Drop, connId, PlayerOf(connId), null, false);
            Inner.Disconnect(connId);
        }

        public void Dispose()
        {
            _disposed = true;
            try { Inner.Dispose(); }
            finally { Recorder.Close("session stopped"); }
        }
    }

    /// <summary>The recorder around a transport with a bulk lane (keeps ISendLanes visible to the session).</summary>
    public sealed class BlackboxLanesTransport : BlackboxTransport, ISendLanes, IBulkUnsent
    {
        readonly ISendLanes _lanes;
        public BlackboxLanesTransport(ITransport inner, BlackboxRecorder recorder, Func<int, int> playerOf) : base(inner, recorder, playerOf) { _lanes = (ISendLanes)inner; }
        public void SendBulk(int connId, byte[] payload)
        {
            _lanes.SendBulk(connId, payload);
            if (Recorder.Active) Recorder.Write(RecKind.Send, connId, PlayerOf(connId), payload, true);
        }
        public long BulkBytesWaiting(int connId) { return _lanes.BulkBytesWaiting(connId); }
        /// <summary>#332: the inner transport's figure, so a recorded Steam session still judges "sent" by the save's own bytes.</summary>
        public long BulkBytesUnsent(int connId) { var u = _lanes as IBulkUnsent; return u != null ? u.BulkBytesUnsent(connId) : _lanes.BulkBytesWaiting(connId); }
    }

    // ==================================================================== reading

    /// <summary>One record read back.</summary>
    public sealed class RecEntry
    {
        public RecKind Kind;
        public byte Flags;
        public long Micros;
        public double SessionTime;
        public int Conn, Player, FullLength;
        public byte[] Payload;
        public int Segment, Index;
        public bool Bulk { get { return (Flags & Blackbox.FlagBulk) != 0; } }
        public bool Truncated { get { return (Flags & Blackbox.FlagTruncated) != 0; } }
        public bool Elided { get { return (Flags & Blackbox.FlagElided) != 0; } }
        public bool IsMessage { get { return Kind == RecKind.Send || Kind == RecKind.Recv || Kind == RecKind.Input; } }
        public double Seconds { get { return Micros / 1e6; } }

        Message _msg; bool _decoded;
        /// <summary>The protocol message (Send, Recv) or the Game-message form of a Header, Local, Digest or Note; null if unreadable.</summary>
        public Message Msg
        {
            get
            {
                if (_decoded) return _msg;
                _decoded = true;
                if (IsMessage)
                {
                    if (Elided && FullLength > 0) { _msg = new Message { Type = MsgType.SaveChunk, Bytes = new byte[Math.Max(0, FullLength - 5)] }; return _msg; }
                    if (Truncated) { _msg = null; return null; }
                }
                if (IsMessage || Kind == RecKind.Header || Kind == RecKind.Local || Kind == RecKind.Digest || Kind == RecKind.Note)
                    try { _msg = Protocol.Decode(Payload); } catch (Exception) { _msg = null; }
                return _msg;
            }
        }
        /// <summary>The bytes as they went over the network (a stand-in save piece of the right length for an elided one).</summary>
        public byte[] WireBytes { get { return Elided && Msg != null ? Protocol.Encode(Msg) : Payload; } }
        public MsgType? Type { get { if (Payload != null && Payload.Length > 0 && IsMessage) return (MsgType)Payload[0]; if (Elided) return MsgType.SaveChunk; return null; } }
        public string Topic { get { Message m = IsMessage ? Msg : null; return m != null && m.Type == MsgType.Game ? m.Text : ""; } }
        public string Text { get { return Payload == null ? "" : Encoding.UTF8.GetString(Payload); } }

        /// <summary>For aligning two recordings: the message's identity (type, length and content).</summary>
        public string MatchKey
        {
            get
            {
                if (Elided || Truncated) return (Type.HasValue ? ((int)Type.Value).ToString(CultureInfo.InvariantCulture) : "?") + ":" + FullLength + ":cut";
                return FullLength + ":" + Blackbox.Fnv(Payload ?? new byte[0], 0, Payload == null ? 0 : Payload.Length, Blackbox.FnvStart).ToString("x8", CultureInfo.InvariantCulture);
            }
        }

        /// <summary>"Game dialog.answer ...", "State check ...", "(connected)"...</summary>
        public string Summary(int maxValues = 6)
        {
            switch (Kind)
            {
                case RecKind.Send:
                case RecKind.Recv:
                case RecKind.Input:
                    if (Truncated) return (Type.HasValue ? Type.Value.ToString() : "?") + " (cut, " + FullLength + " bytes)";
                    return Blackbox.Describe(Msg, maxValues) + (Elided ? " (elided)" : "");
                case RecKind.Header: return "header " + (Msg != null ? Blackbox.Values(Msg.Values, 30) : "(unreadable)");
                case RecKind.Local: return Msg != null ? "local " + Msg.Text + " " + Blackbox.Values(Msg.Values, maxValues) : "local (unreadable)";
                case RecKind.Note:
                    if (Msg != null && Msg.Text == GameTrack.Topic) return "game: " + GameState.From(Msg.Values, SessionTime).Describe();   // #56
                    return Msg != null ? Msg.Text + ": " + Blackbox.Values(Msg.Values, maxValues) : "note (unreadable)";
                case RecKind.Digest: return Msg != null ? "own state summary, " + Msg.Values.Count + (Msg.Values.ContainsKey(BlackboxRecorder.DigestFull) ? " values (all)" : " changed") : "digest (unreadable)";
                case RecKind.Connected: return "connected " + Text;
                case RecKind.Disconnected: return "disconnected " + Text;
                case RecKind.Drop: return "closed the connection here";
                case RecKind.NetText: return "net " + (NetEventKind)Player + ": " + Text;
                case RecKind.End: return "recording ends: " + Text;
                default: return Kind.ToString();
            }
        }
    }

    /// <summary>A recording read back from its segment files. Damaged parts are skipped and listed in Problems.</summary>
    public sealed class Recording
    {
        public readonly Dictionary<string, string> Header = new Dictionary<string, string>();
        public readonly List<RecEntry> Entries = new List<RecEntry>();
        public readonly List<string> Problems = new List<string>();
        public int SkippedBytes, BadRecords;
        public bool EndsCleanly;
        public string Role { get { string r; return Header.TryGetValue("role", out r) ? r : ""; } }
        public double SessionStart { get { string s; double d; return Header.TryGetValue("sessionStart", out s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : (Entries.Count > 0 ? Entries[0].SessionTime : 0); } }
        public DateTime StartedUtc { get { string s; long t; return Header.TryGetValue("startedTicks", out s) && long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out t) ? new DateTime(t, DateTimeKind.Utc) : DateTime.MinValue; } }

        /// <summary>Read a recording: one file, or every segment of the recording that file belongs to.</summary>
        public static Recording Load(string path, bool allSegments = true)
        {
            var files = new List<string> { path };
            try
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(path));
                if (allSegments && path.EndsWith(".bbx", StringComparison.OrdinalIgnoreCase))
                {
                    string key = Blackbox.SessionKey(path);
                    var all = Directory.GetFiles(dir, key + ".s*.bbx").OrderBy(f => f, StringComparer.Ordinal).ToList();
                    if (all.Count > 0) files = all;
                }
            }
            catch (Exception) { }
            var rec = new Recording();
            for (int i = 0; i < files.Count; i++)
            {
                byte[] data;
                try
                {
                    using (var s = new FileStream(files[i], FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var m = new MemoryStream()) { s.CopyTo(m); data = m.ToArray(); }
                }
                catch (Exception ex) { rec.Problems.Add(Path.GetFileName(files[i]) + ": could not be read (" + ex.Message + ")"); continue; }
                rec.Add(data, i, Path.GetFileName(files[i]));
            }
            return rec;
        }

        public static Recording FromBytes(byte[] data) { var r = new Recording(); r.Add(data, 0, "data"); return r; }

        void Add(byte[] d, int segment, string name)
        {
            int pos = 0;
            if (d.Length < Blackbox.Magic.Length || !Blackbox.Magic.Take(4).SequenceEqual(d.Take(4)))
                Problems.Add(name + ": not a recording (no KCBB mark); looking for records anyway");
            else
            {
                if (d[4] > Blackbox.FormatVersion) Problems.Add(name + ": written by a newer format (" + d[4] + "); reading what can be read");
                pos = Blackbox.Magic.Length;
            }
            byte[] last = null;
            int skippedHere = 0;
            while (pos < d.Length)
            {
                if (d[pos] != Blackbox.Marker) { pos++; skippedHere++; continue; }
                if (pos + Blackbox.RecordHeaderBytes + 4 > d.Length) { Problems.Add(name + ": cut off at byte " + pos + " (a record header is incomplete; the game probably stopped while writing)"); SkippedBytes += d.Length - pos; break; }
                int full = Get32(d, pos + 27), stored = Get32(d, pos + 31);
                byte kind = d[pos + 1];
                bool sane = kind >= 1 && kind <= 12 && stored >= 0 && full >= 0 && stored <= full && stored <= 64 * 1024 * 1024;
                if (!sane) { pos++; skippedHere++; BadRecords++; continue; }
                int end = pos + Blackbox.RecordHeaderBytes + stored + 4;
                if (end > d.Length) { Problems.Add(name + ": cut off at byte " + pos + " (the last record is incomplete)"); SkippedBytes += d.Length - pos; break; }
                uint sum = Blackbox.Fnv(d, pos + 1, Blackbox.RecordHeaderBytes - 1 + stored, Blackbox.FnvStart);
                if ((uint)Get32(d, end - 4) != sum) { pos++; skippedHere++; BadRecords++; continue; }
                if (skippedHere > 0) { Problems.Add(name + ": " + skippedHere + " damaged byte(s) skipped before byte " + pos); SkippedBytes += skippedHere; skippedHere = 0; }
                var e = new RecEntry
                {
                    Kind = (RecKind)kind, Flags = d[pos + 2], Micros = Get64(d, pos + 3), SessionTime = Get64(d, pos + 11) / 1e6,
                    Conn = Get32(d, pos + 19), Player = Get32(d, pos + 23), FullLength = full, Segment = segment, Index = Entries.Count,
                };
                var payload = new byte[stored];
                Buffer.BlockCopy(d, pos + Blackbox.RecordHeaderBytes, payload, 0, stored);
                if ((e.Flags & Blackbox.FlagRepeat) != 0)
                {
                    if (last != null && last.Length == full) { payload = last; e.Flags = (byte)(e.Flags & ~Blackbox.FlagRepeat); }
                    else { e.Flags = (byte)((e.Flags & ~Blackbox.FlagRepeat) | Blackbox.FlagTruncated); Problems.Add(name + ": a repeated message's original is missing (record " + Entries.Count + ")"); }
                }
                else if (e.IsMessage && stored == full && full > 0) last = payload;
                e.Payload = payload;
                pos = end;
                if (e.Kind == RecKind.Header)
                {
                    Message h = e.Msg;
                    if (h != null) foreach (var kv in h.Values) if (kv.Key != "segment" || !Header.ContainsKey("segment")) Header[kv.Key] = kv.Value;
                }
                if (e.Kind == RecKind.End) EndsCleanly = true;
                Entries.Add(e);
            }
            if (skippedHere > 0) { Problems.Add(name + ": " + skippedHere + " damaged byte(s) skipped at the end"); SkippedBytes += skippedHere; }
            if (Entries.Count > 0 && segment > 0)
            {
                // A deleted middle segment shows as a gap.
                int firstHere = Entries.FindIndex(x => x.Segment == segment);
                if (firstHere > 0)
                {
                    string want = (Entries[firstHere - 1].Segment + 1).ToString(CultureInfo.InvariantCulture);
                    Message h = Entries[firstHere].Kind == RecKind.Header ? Entries[firstHere].Msg : null;
                    string seg; if (h != null && h.Values.TryGetValue("segment", out seg) && seg != want) Problems.Add(name + ": segments before " + seg + " were deleted to keep the size cap (a gap in time)");
                }
            }
        }

        static int Get32(byte[] a, int at) { return a[at] | (a[at + 1] << 8) | (a[at + 2] << 16) | (a[at + 3] << 24); }
        static long Get64(byte[] a, int at) { return (uint)Get32(a, at) | ((long)Get32(a, at + 4) << 32); }

        /// <summary>This copy's own state summaries rebuilt from the recorded changes, by session time.</summary>
        public List<KeyValuePair<double, Dictionary<string, string>>> OwnDigests()
        {
            var list = new List<KeyValuePair<double, Dictionary<string, string>>>();
            Dictionary<string, string> cur = null;
            foreach (RecEntry e in Entries)
            {
                if (e.Kind != RecKind.Digest || e.Msg == null) continue;
                var v = e.Msg.Values;
                if (v.ContainsKey(BlackboxRecorder.DigestFull)) cur = new Dictionary<string, string>();
                else if (cur == null) continue;   // the first full one of this segment was lost
                else cur = new Dictionary<string, string>(cur);
                foreach (var kv in v)
                {
                    if (kv.Key == BlackboxRecorder.DigestFull) continue;
                    if (kv.Key.StartsWith(BlackboxRecorder.DigestRemoved, StringComparison.Ordinal)) cur.Remove(kv.Key.Substring(BlackboxRecorder.DigestRemoved.Length));
                    else cur[kv.Key] = kv.Value;
                }
                list.Add(new KeyValuePair<double, Dictionary<string, string>>(e.SessionTime, cur));
            }
            return list;
        }

        /// <summary>Issue #56: what the game was doing around the messages (see GameTrack.Of).</summary>
        public GameTrack GameTrack() { return KingmakerCoop.GameTrack.Of(this); }

        /// <summary>The recorded state-check reports, in order.</summary>
        public List<string> StateChecks()
        {
            return Entries.Where(e => e.Kind == RecKind.Note && e.Msg != null && e.Msg.Text == "statecheck").Select(e => { string t; return e.Msg.Values.TryGetValue("text", out t) ? t : ""; }).ToList();
        }

        /// <summary>Client recording: the player id the host gave (from Welcome), or -1.</summary>
        public int WelcomedAs()
        {
            foreach (RecEntry e in Entries) if (e.Kind == RecKind.Recv && e.Type == MsgType.Welcome && e.Msg != null) return e.Msg.PlayerId;
            return -1;
        }
    }

    // ==================================================================== issue #56: the game-state track

    /// <summary>What the game was doing from SessionTime on, as the session saw it at the start of a frame.</summary>
    public sealed class GameState
    {
        public double SessionTime;
        /// <summary>Paused: recorded for reading only; a replay does not play it back (see BlackboxReplay, #329 item 2).</summary>
        public bool InGame = true, Saving, Story, Paused;
        public string Area = "";
        /// <summary>False for a state taken from a keep-alive (older recordings): only InGame is known.</summary>
        public bool Full = true;

        public Dictionary<string, string> ToValues()
        {
            return new Dictionary<string, string> { { "ingame", InGame ? "1" : "0" }, { "area", Area ?? "" }, { "saving", Saving ? "1" : "0" }, { "story", Story ? "1" : "0" }, { "paused", Paused ? "1" : "0" } };
        }
        public static GameState From(Dictionary<string, string> v, double sessionTime)
        {
            var g = new GameState { SessionTime = sessionTime };
            if (v == null) return g;
            string x;
            g.InGame = !v.TryGetValue("ingame", out x) || x != "0";
            g.Area = v.TryGetValue("area", out x) ? x : "";
            g.Saving = v.TryGetValue("saving", out x) && x == "1";
            g.Story = v.TryGetValue("story", out x) && x == "1";
            g.Paused = v.TryGetValue("paused", out x) && x == "1";
            return g;
        }
        public string Key { get { return (InGame ? "1" : "0") + "|" + Area + "|" + (Saving ? "1" : "0") + (Story ? "1" : "0") + (Paused ? "1" : "0"); } }
        /// <summary>Why a message that came now did not find a game: "saving", "loading or at the menu", or "not known".</summary>
        public string Cause { get { return InGame ? "" : !Full ? "cause not recorded" : Saving ? "saving" : "loading or at the menu"; } }
        /// <summary>"in Camp", "in Camp (conversation or cutscene, paused)", "not in a game (saving)".</summary>
        public string Describe()
        {
            var extra = new List<string>();
            if (!InGame) { if (Full) extra.Add(Saving ? "saving" : "loading or at the menu"); }
            else { if (Saving) extra.Add("saving"); if (Story) extra.Add("conversation or cutscene"); if (Paused) extra.Add("paused"); }
            return (InGame ? "in " + (string.IsNullOrEmpty(Area) ? "a game" : Area) : "not in a game") + (extra.Count > 0 ? " (" + string.Join(", ", extra.ToArray()) + ")" : "");
        }
    }

    /// <summary>
    /// Issue #56: the states the recorded game went through, in order ("game" notes, written by the session when
    /// in-a-game, area, saving, conversation or pause changed). For a recording made before these notes it falls back
    /// to the copy's own keep-alives, which say only whether it was in a game. A replay moves Now; the replayed game
    /// answers from Current.
    /// </summary>
    public sealed class GameTrack
    {
        public const string Topic = "game", FramesTopic = "frames";
        public readonly List<GameState> States = new List<GameState>();
        /// <summary>The states come from keep-alives (no "game" notes in the recording).</summary>
        public bool FromAlive;
        /// <summary>Replay: the session time being replayed.</summary>
        public double Now = double.NegativeInfinity;

        public static GameTrack Of(Recording rec)
        {
            var t = new GameTrack();
            foreach (RecEntry e in rec.Entries)
                if (e.Kind == RecKind.Note && e.Msg != null && e.Msg.Text == Topic) t.States.Add(GameState.From(e.Msg.Values, e.SessionTime));
            if (t.States.Count > 0) return t;
            GameState last = null;
            foreach (RecEntry e in rec.Entries)
            {
                GameState g = FromAliveSend(e);
                if (g == null || (last != null && last.InGame == g.InGame)) continue;
                t.States.Add(g); last = g;
            }
            t.FromAlive = t.States.Count > 0;
            return t;
        }

        /// <summary>An own keep-alive (a Send of leave.alive with "ingame") as a state, or null.</summary>
        internal static GameState FromAliveSend(RecEntry e)
        {
            if (e.Kind != RecKind.Send || e.Type != MsgType.Game || e.Topic != Session.AliveTopic) return null;
            Message m = e.Msg; string x;
            if (m == null || m.Values == null || !m.Values.TryGetValue("ingame", out x)) return null;
            return new GameState { SessionTime = e.SessionTime, InGame = x != "0", Full = false };
        }

        /// <summary>The state at that session time (the last one that began at or before it); null before the first.</summary>
        public GameState At(double sessionTime)
        {
            GameState g = null;
            foreach (GameState s in States) { if (s.SessionTime > sessionTime + 1e-4) break; g = s; }
            return g;
        }
        public GameState Current { get { return At(Now); } }
        public double NextChangeAfter(double sessionTime)
        {
            foreach (GameState s in States) if (s.SessionTime > sessionTime) return s.SessionTime;
            return double.PositiveInfinity;
        }

        /// <summary>
        /// Messages this copy received while its game was not in a game (issue #23's count): "kind (cause)" -> how many.
        /// The periodic ones (snapshots, state summaries, keep-alives...) are left out. The state is the one in force
        /// where the message stands in the recording.
        /// </summary>
        public static Dictionary<string, int> ReceivedOutOfGame(Recording rec) { return ReceivedOutOfGame(rec, null); }

        /// <summary>
        /// Low-rate status lines (#329 item 3): what the other copy reports about itself (catch-up light, experience,
        /// clocks, weather, settings, acks). They are not orders or requests, so a few arriving while not in a game is
        /// expected; they are counted in <paramref name="status"/> (when given), not with the orders and requests.
        /// </summary>
        internal static readonly HashSet<string> StatusTopics = new HashSet<string>(StringComparer.Ordinal)
        {
            "recover.light", "recover.report", "party.xp", Session.MarkTopic, Session.ClockTopic, "weather", Alignsync.Topic, Neglsync.Topic, Factdata.Topic, Session.SnapAckTopic, Session.SnapKeyTopic,
            Session.LoadPauseTopic, Session.SwitchesTopic, Session.TravelTopic, Session.SaveGotTopic, "precheck.info", "precheck.done",
        };

        internal static bool IsStatus(string kind)
        {
            return kind != null && kind.StartsWith("Game ", StringComparison.Ordinal) && StatusTopics.Contains(kind.Substring(5));
        }

        /// <summary>As above; low-rate status lines go to <paramref name="status"/> (null: left out).</summary>
        public static Dictionary<string, int> ReceivedOutOfGame(Recording rec, Dictionary<string, int> status)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            bool notes = rec.Entries.Any(e => e.Kind == RecKind.Note && e.Msg != null && e.Msg.Text == Topic);
            GameState cur = null;
            foreach (RecEntry e in rec.Entries)
            {
                if (notes) { if (e.Kind == RecKind.Note && e.Msg != null && e.Msg.Text == Topic) cur = GameState.From(e.Msg.Values, e.SessionTime); }
                else { GameState g = FromAliveSend(e); if (g != null) cur = g; }
                if (e.Kind != RecKind.Recv || cur == null || cur.InGame) continue;
                string kind = e.Elided ? MsgType.SaveChunk.ToString() : BlackboxReplay.KindOf(e.Payload);
                if (BlackboxReplay.IsPeriodic(kind)) continue;
                string key = kind + " (" + cur.Cause + ")";
                Dictionary<string, int> into = IsStatus(kind) ? status : counts;
                if (into == null) continue;
                int n; into.TryGetValue(key, out n); into[key] = n + 1;
            }
            return counts;
        }

        /// <summary>The lines `replay info` and `compare` print: the count above, and the recorded frame times.</summary>
        public static List<string> InfoLines(Recording rec)
        {
            var lines = new List<string>();
            GameTrack t = Of(rec);
            if (t.States.Count == 0) { lines.Add("game-state track: none (and no own keep-alives): messages received while not in a game cannot be counted"); return lines; }
            lines.Add(t.FromAlive
                ? "game-state track: none (an older build); 'in a game or not' taken from " + t.States.Count + " change(s) in the own keep-alives"
                : "game-state track: " + t.States.Count + " state(s), not in a game " + t.States.Count(s => !s.InGame) + " time(s)");
            var status = new Dictionary<string, int>(StringComparer.Ordinal);
            var counts = ReceivedOutOfGame(rec, status);
            if (counts.Count == 0) lines.Add("received while not in a game: nothing (periodic messages and status lines not counted)");
            else
            {
                lines.Add("received while not in a game: " + counts.Values.Sum() + " message(s) (periodic ones and status lines not counted)");
                // "Command 2 (saving)"
                foreach (var kv in counts.OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.Ordinal))
                {
                    int at = kv.Key.LastIndexOf(" (", StringComparison.Ordinal);
                    lines.Add("  " + kv.Key.Substring(0, at) + " " + kv.Value + kv.Key.Substring(at));
                }
            }
            if (status.Count > 0)
                lines.Add("status lines while not in a game (expected, not counted above): " + status.Values.Sum() + " (" + string.Join(", ", status.OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.Ordinal).Take(6).Select(k => k.Key + " " + k.Value).ToArray()) + ")");
            int frames = 0, capped = 0; double sum = 0, max = 0;
            var inv = CultureInfo.InvariantCulture;
            foreach (RecEntry e in rec.Entries)
            {
                if (e.Kind != RecKind.Note || e.Msg == null || e.Msg.Text != FramesTopic) continue;
                string x; int n; double d;
                if (!e.Msg.Values.TryGetValue("n", out x) || !int.TryParse(x, NumberStyles.Integer, inv, out n) || n <= 0) continue;
                frames += n;
                if (e.Msg.Values.TryGetValue("mean", out x) && double.TryParse(x, NumberStyles.Float, inv, out d)) sum += d * n;
                if (e.Msg.Values.TryGetValue("max", out x) && double.TryParse(x, NumberStyles.Float, inv, out d)) max = Math.Max(max, d);
                if (e.Msg.Values.TryGetValue("capped", out x) && int.TryParse(x, NumberStyles.Integer, inv, out n)) capped += n;
            }
            if (frames > 0) lines.Add("frames: " + frames + " recorded, mean " + (sum / frames * 1000).ToString("0.#", inv) + " ms, longest " + (max * 1000).ToString("0", inv) + " ms, " + capped + " at the 1 s cap");
            return lines;
        }
    }

    // ==================================================================== timeline

    public sealed class TimelineFilter
    {
        /// <summary>Only lines whose summary contains one of these (case ignored); empty: all.</summary>
        public List<string> Topics = new List<string>();
        public double From = double.NegativeInfinity, To = double.PositiveInfinity;
        public HashSet<RecKind> Kinds;
        /// <summary>Leave out snapshots, own state summaries and the "alive" stamps (the noisy, periodic ones).</summary>
        public bool Quiet;
        public int Player = int.MinValue;
    }

    public static class BlackboxTimeline
    {
        static readonly HashSet<string> NoisyTopics = new HashSet<string> { Session.AliveTopic, Session.SnapAckTopic };

        public static bool Noisy(RecEntry e)
        {
            if (e.Kind == RecKind.Digest) return true;
            if (e.Kind == RecKind.Note && e.Msg != null && e.Msg.Text == GameTrack.FramesTopic) return true;   // #56: every 10 s ("game" notes are always shown)
            if (!e.IsMessage) return false;
            MsgType? t = e.Type;
            return t == MsgType.Snapshot || t == MsgType.SnapDelta || t == MsgType.SaveChunk || (t == MsgType.Game && NoisyTopics.Contains(e.Topic));
        }

        public static List<string> Lines(Recording r, TimelineFilter f = null)
        {
            f = f ?? new TimelineFilter();
            var lines = new List<string>();
            foreach (RecEntry e in r.Entries)
            {
                double t = e.Seconds;
                if (t < f.From || t > f.To) continue;
                if (f.Kinds != null && !f.Kinds.Contains(e.Kind)) continue;
                if (f.Quiet && Noisy(e)) continue;
                if (f.Player != int.MinValue && e.Player != f.Player) continue;
                string s = e.Summary();
                if (f.Topics.Count > 0 && !f.Topics.Any(x => s.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                lines.Add(Line(e, s));
            }
            return lines;
        }

        public static string Line(RecEntry e, string summary = null)
        {
            string dir;
            switch (e.Kind)
            {
                case RecKind.Send: dir = (e.Bulk ? "SEND~" : "SEND ") + " -> " + Who(e); break;
                case RecKind.Recv: dir = "RECV  <- " + Who(e); break;
                case RecKind.Connected: case RecKind.Disconnected: case RecKind.Drop: dir = "NET   ** c" + e.Conn; break;
                case RecKind.Local: dir = "LOCAL   "; break;
                case RecKind.Note: dir = "NOTE    "; break;
                case RecKind.Digest: dir = "STATE   "; break;
                case RecKind.Input: dir = "INPUT   "; break;
                default: dir = e.Kind.ToString().ToUpperInvariant().PadRight(8); break;
            }
            return e.Seconds.ToString("0.000", CultureInfo.InvariantCulture).PadLeft(10) + "s  [s " + e.SessionTime.ToString("0.00", CultureInfo.InvariantCulture) + "]  " + dir.PadRight(16) + " " + (summary ?? e.Summary())
                + (e.IsMessage ? "  (" + e.FullLength + " B)" : "");
        }

        static string Who(RecEntry e) { return (e.Player >= 0 ? "p" + e.Player : "p?") + " c" + e.Conn; }
    }

    // ==================================================================== replay

    /// <summary>Feeds the recorded own state summaries back to a replayed game, in order, as session time passes.</summary>
    public sealed class DigestFeed
    {
        readonly List<KeyValuePair<double, Dictionary<string, string>>> _list;
        int _next;
        Dictionary<string, string> _current;
        /// <summary>Replay: recorded session time up to which summaries may be handed out.</summary>
        public double Horizon = double.NegativeInfinity;
        public int Handed { get; private set; }
        public bool Any { get { return _list.Count > 0; } }
        public DigestFeed(List<KeyValuePair<double, Dictionary<string, string>>> list) { _list = list ?? new List<KeyValuePair<double, Dictionary<string, string>>>(); }

        /// <summary>The next recorded summary (when its time has come), else the last one, else the fallback.</summary>
        public Dictionary<string, string> Take(Func<Dictionary<string, string>> fallback)
        {
            // The latest one whose time has come (2026-12-10): one per Take let the feed fall behind when the replay asked less
            // often than the game did, and a state check then compared the host's digest with an older one of this copy's
            // (story.flags 12 vs 11, inCombat 1 vs 0 for seconds after the PC agreed). The ones skipped were superseded.
            bool moved = false;
            while (_next < _list.Count && _list[_next].Key <= Horizon + 1e-4) { _current = _list[_next].Value; _next++; moved = true; }
            if (moved) Handed++;
            return _current != null ? new Dictionary<string, string>(_current) : (fallback != null ? fallback() : new Dictionary<string, string>());
        }
    }

    /// <summary>The replayed session's network: recorded incoming events come out when their time comes; sends are kept.</summary>
    public class ReplayTransport : ITransport
    {
        readonly List<RecEntry> _incoming;
        int _next;
        public double Horizon = double.NegativeInfinity;   // recorded session time
        public readonly List<KeyValuePair<int, byte[]>> Sent = new List<KeyValuePair<int, byte[]>>();
        public readonly List<bool> SentBulk = new List<bool>();
        public readonly List<double> SentAt = new List<double>();
        public int Delivered { get { return _next; } }
        public int Total { get { return _incoming.Count; } }
        public ReplayTransport(List<RecEntry> incoming) { _incoming = incoming; }

        public double NextTime { get { return _next < _incoming.Count ? _incoming[_next].SessionTime : double.PositiveInfinity; } }
        /// <summary>The record number of the next event still to come out (int.MaxValue when none).</summary>
        public int NextIndex { get { return _next < _incoming.Count ? _incoming[_next].Index : int.MaxValue; } }
        public int ConnectionCount { get { return 1; } }
        public void Poll() { }
        public bool TryDequeue(out NetEvent e)
        {
            e = null;
            while (_next < _incoming.Count && _incoming[_next].SessionTime <= Horizon + 1e-4)
            {
                RecEntry r = _incoming[_next++];
                switch (r.Kind)
                {
                    case RecKind.Connected: e = new NetEvent { Kind = NetEventKind.Connected, ConnId = r.Conn, Text = r.Text }; return true;
                    case RecKind.Disconnected: e = new NetEvent { Kind = NetEventKind.Disconnected, ConnId = r.Conn, Text = r.Text }; return true;
                    case RecKind.Recv:
                        if (r.Truncated) continue;   // cut when recorded: cannot be replayed
                        e = new NetEvent { Kind = NetEventKind.Data, ConnId = r.Conn, Data = r.WireBytes }; return true;
                    case RecKind.NetText: e = new NetEvent { Kind = (NetEventKind)r.Player, ConnId = r.Conn, Text = r.Text }; return true;
                }
            }
            return false;
        }
        public void Send(int connId, byte[] payload) { Sent.Add(new KeyValuePair<int, byte[]>(connId, payload)); SentBulk.Add(false); SentAt.Add(Horizon); }
        public void Disconnect(int connId) { }
        public void Dispose() { }
    }

    public sealed class ReplayLanesTransport : ReplayTransport, ISendLanes
    {
        public ReplayLanesTransport(List<RecEntry> incoming) : base(incoming) { }
        public void SendBulk(int connId, byte[] payload) { Sent.Add(new KeyValuePair<int, byte[]>(connId, payload)); SentBulk.Add(true); SentAt.Add(Horizon); }
        public long BulkBytesWaiting(int connId) { return 0; }
    }

    public sealed class ReplayResult
    {
        public string Role = "";
        public Session Session;
        public int Delivered, Incoming;
        public List<string> RecordedChecks = new List<string>(), ReplayedChecks = new List<string>();
        public int ChecksCompared, ChecksMatching;
        public string FirstCheckMismatch = "";
        public int SentRecorded, SentReplayed;
        public Dictionary<string, int[]> SentByKind = new Dictionary<string, int[]>();   // kind -> recorded, replayed
        public string FirstSendDivergence = "";
        public int DigestsFed, AssignsApplied, InputsApplied;
        public List<string> Notes = new List<string>();

        public string Report()
        {
            var t = new StringBuilder();
            t.AppendLine("Replay as " + Role + ": " + Delivered + " of " + Incoming + " incoming events delivered; " + DigestsFed + " recorded own state summaries fed to the game" + "; " + InputsApplied + " local input(s) given again" + (AssignsApplied > 0 ? "; " + AssignsApplied + " character assignment(s) applied again" : ""));
            t.AppendLine("State checks: " + RecordedChecks.Count + " recorded, " + ReplayedChecks.Count + " replayed, " + ChecksMatching + " of " + ChecksCompared + " compared match" + (FirstCheckMismatch != "" ? "; first mismatch: " + FirstCheckMismatch : ""));
            t.AppendLine("Messages sent: " + SentRecorded + " recorded, " + SentReplayed + " replayed" + (FirstSendDivergence != "" ? "; first difference: " + FirstSendDivergence : "; same order of non-periodic messages"));
            foreach (var kv in SentByKind.OrderBy(k => k.Key, StringComparer.Ordinal)) if (kv.Value[0] != kv.Value[1]) t.AppendLine("  " + kv.Key + ": recorded " + kv.Value[0] + ", replayed " + kv.Value[1]);
            foreach (string n in Notes) t.AppendLine("Note: " + n);
            return t.ToString();
        }
    }

    /// <summary>
    /// Re-drives a fresh Session with a recording's incoming events at their recorded session times, against a game
    /// given by the caller (the tests' fake game). The game may take the recorded own state summaries from Feed.
    /// </summary>
    public static class BlackboxReplay
    {
        public const double MaxStep = 0.05;   // seconds per replayed Update, like a slow frame
        static readonly HashSet<MsgType> Periodic = new HashSet<MsgType> { MsgType.Snapshot, MsgType.SnapDelta, MsgType.Digest, MsgType.Inventory, MsgType.Flags, MsgType.Lobby, MsgType.Equip, MsgType.SaveChunk };

        public static DigestFeed FeedFor(Recording r) { return new DigestFeed(r.OwnDigests()); }

        /// <summary>A message's kind for comparing what was sent: "Game topic" or the type name.</summary>
        public static string KindOf(byte[] payload)
        {
            if (payload == null || payload.Length == 0) return "?";
            var t = (MsgType)payload[0];
            if (t != MsgType.Game) return t.ToString();
            try { return "Game " + Protocol.Decode(payload).Text; } catch (Exception) { return "Game ?"; }
        }

        internal static bool IsPeriodic(string kind)
        {
            MsgType t;
            if (Enum.TryParse(kind, out t) && Periodic.Contains(t)) return true;
            return kind == "Game " + Session.AliveTopic || kind == "Game " + Session.EntityTableTopic || kind == "Game " + Records.DeltaTopic || kind == "Game " + Records.AckTopic || kind == "Bot ?" || kind.StartsWith("Game precheck.ping", StringComparison.Ordinal) || kind.StartsWith("Game precheck.pong", StringComparison.Ordinal);
        }

        /// <param name="role">"host" or "client"; null: the recording's own.</param>
        /// <param name="feed">Optional: the feed the game reads its state summaries from (Horizon is moved here).</param>
        /// <param name="setup">Optional: set up the fresh session before it starts (AutoSendSaves and such).</param>
        /// <param name="track">Optional (#56): the recording's game-state track; its Now is moved here, the loop also
        /// stops at its changes, and the caller's game answers InGame, AreaId, SaveInProgress and StoryBusy from it.</param>
        public static ReplayResult Run(Recording rec, IGame game, string role = null, DigestFeed feed = null, Action<Session> setup = null, double maxStep = MaxStep, GameTrack track = null)
        {
            string folder = Blackbox.Folder;
            Blackbox.Folder = null;   // the replay itself is not recorded
            try { return RunUnrecorded(rec, game, role, feed, setup, maxStep, track); }
            finally { Blackbox.Folder = folder; }
        }

        static ReplayResult RunUnrecorded(Recording rec, IGame game, string role, DigestFeed feed, Action<Session> setup, double maxStep, GameTrack track)
        {
            var res = new ReplayResult();
            role = string.IsNullOrEmpty(role) ? rec.Role : role;
            res.Role = role;
            bool host = role == "host";
            var incoming = rec.Entries.Where(e => e.Kind == RecKind.Recv || e.Kind == RecKind.Connected || e.Kind == RecKind.Disconnected || e.Kind == RecKind.NetText).ToList();
            res.Incoming = incoming.Count;
            if (incoming.Any(e => e.Truncated)) res.Notes.Add(incoming.Count(e => e.Truncated) + " incoming message(s) were cut when recorded and are skipped");
            string lanesFlag; rec.Header.TryGetValue("lanes", out lanesFlag);
            ReplayTransport net = lanesFlag == "1" ? new ReplayLanesTransport(incoming) : new ReplayTransport(incoming);
            var s = new Session(game);
            res.Session = s;
            if (setup != null) setup(s);
            var replayed = new List<string>();
            Action<string> prev = s.StateChecked;
            s.StateChecked = r => { replayed.Add(r); if (prev != null) prev(r); };

            double t0 = rec.SessionStart;
            double end = rec.Entries.Count > 0 ? rec.Entries.Max(e => e.SessionTime) + 1 : t0;
            double now = 0;   // replayed session time since start, the way Session adds up its dt
            net.Horizon = t0;
            if (feed != null) feed.Horizon = t0;
            if (track != null)
            {
                track.Now = t0;
                if (track.States.Count == 0) res.Notes.Add("the recording has no game-state track: the replayed game is in a game, in one area, the whole time");
                else if (track.FromAlive) res.Notes.Add("the recording has no game-state track (an older build): 'in a game or not' is taken from its own keep-alives; area, saving and conversations are not known");
                else res.Notes.Add("game-state track: " + track.States.Count + " state(s) played back to the replayed game");
            }
            if (host) s.StartHost(net, "Replay host", "replaying");
            else s.Join(net, "Replay client", "replaying");
            // Local inputs are given to the fresh session again at their times: what the game layer sent (SendGame,
            // orders, bot lines), the host's character assignments, and this copy's own pause presses.
            // Pause source (#329 item 2): the replayed game's pause comes only from this copy's own recorded Pause sends.
            // The game-state track's "paused" is not played back: it is the outcome, which also holds pauses the other
            // copy asked for (they arrive again as recorded messages and the session applies them) and the game's own
            // auto-pauses; playing it back as well would pause the replay twice and hide a pause the session missed.
            int me = host ? Session.HostId : rec.WelcomedAs();
            var actions = rec.Entries.Where(e => (e.Kind == RecKind.Input && e.Msg != null)
                || (e.Kind == RecKind.Note && e.Msg != null && e.Msg.Text == "assign")
                || (e.Kind == RecKind.Send && e.Type == MsgType.Pause && e.Msg != null && e.Msg.PlayerId == me)
                || (e.Kind == RecKind.End && e.Text == "session stopped")).ToList();
            int nextAction = 0;
            int guard = 0;
            while (guard++ < 5000000)
            {
                net.Horizon = t0 + now;
                if (track != null) track.Now = t0 + now;
                // An input recorded after an event of the same moment (an answer the game layer gave to it) waits for that event.
                while (nextAction < actions.Count && actions[nextAction].SessionTime <= t0 + now + 1e-4
                    && !(net.NextIndex < actions[nextAction].Index && net.NextTime <= t0 + now + 1e-4))
                    Apply(actions[nextAction++], s, game, host, res);
                double next = Math.Min(net.NextTime, nextAction < actions.Count ? actions[nextAction].SessionTime : double.PositiveInfinity) - t0;
                if (double.IsPositiveInfinity(next) && now >= end - t0) break;
                // Events up to now come out in this Update (before the session adds dt, as when recorded).
                double target = Math.Min(next <= now + 1e-4 ? Math.Min(NextAfter(incoming, net.Delivered, t0 + now), nextAction < actions.Count ? actions[nextAction].SessionTime : double.PositiveInfinity) - t0 : next, end - t0);
                if (track != null) target = Math.Min(target, track.NextChangeAfter(t0 + now + 1e-4) - t0);   // #56: land on each change of the game's state
                // #251: land where the menu pause with the host's window falls due. The real copy's frames are ~12 ms apart,
                // so it took that pause before a press recorded a step later; a 50 ms replay step let the press (an
                // unpause, "play on now") come first and the pause after, and the replay stayed paused where the PC did not.
                double due = now + (s.MenuPauseDueAt - s.Now);   // the session counts its own time from its start
                if (due > now + 1e-4) target = Math.Min(target, due);
                double step = Math.Max(1e-3, Math.Min(maxStep, target - now));
                float dt = (float)step;
                if (feed != null) feed.Horizon = t0 + now + dt;
                s.Update(dt);
                now += dt;
            }
            res.Delivered = net.Delivered;
            res.DigestsFed = feed != null ? feed.Handed : 0;
            if (!host) res.Notes.Add("the replayed client was " + (s.Mode == SessionMode.Client && s.Welcomed ? "joined" : "not joined (" + s.Status + ")") + " at the end");

            res.RecordedChecks = rec.StateChecks();
            res.ReplayedChecks = replayed;
            res.ChecksCompared = Math.Min(res.RecordedChecks.Count, replayed.Count);
            for (int i = 0; i < res.ChecksCompared; i++)
            {
                if (res.RecordedChecks[i] == replayed[i]) res.ChecksMatching++;
                else if (res.FirstCheckMismatch == "") res.FirstCheckMismatch = "#" + (i + 1) + " recorded '" + Blackbox.Cut(res.RecordedChecks[i], 120) + "' replayed '" + Blackbox.Cut(replayed[i], 120) + "'";
            }

            var recordedSends = rec.Entries.Where(e => e.Kind == RecKind.Send).Select(e => e.Elided ? MsgType.SaveChunk.ToString() : KindOf(e.Payload)).ToList();
            var replayedSends = net.Sent.Select(kv => KindOf(kv.Value)).ToList();
            res.SentRecorded = recordedSends.Count; res.SentReplayed = replayedSends.Count;
            foreach (string k in recordedSends) Count(res.SentByKind, k, 0);
            foreach (string k in replayedSends) Count(res.SentByKind, k, 1);
            var a = recordedSends.Where(k => !IsPeriodic(k)).ToList();
            var b = replayedSends.Where(k => !IsPeriodic(k)).ToList();
            for (int i = 0; i < Math.Max(a.Count, b.Count); i++)
            {
                string x = i < a.Count ? a[i] : "(nothing)", y = i < b.Count ? b[i] : "(nothing)";
                if (x != y) { res.FirstSendDivergence = "non-periodic message #" + (i + 1) + ": recorded " + x + ", replayed " + y; break; }
            }
            return res;
        }

        static void Apply(RecEntry e, Session s, IGame game, bool host, ReplayResult res)
        {
            try
            {
                Message m = e.Msg;
                if (e.Kind == RecKind.End) { s.Stop(); res.Notes.Add("the session was stopped where the recording ends"); return; }
                if (e.Kind == RecKind.Note)
                {
                    string unit, who; int id;
                    if (host && m.Values.TryGetValue("unit", out unit) && m.Values.TryGetValue("player", out who) && int.TryParse(who, NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) { s.Assign(unit, id); res.AssignsApplied++; }
                    return;
                }
                if (e.Kind == RecKind.Send) { game.Paused = m.Paused; res.InputsApplied++; return; }   // own pause press
                switch (m.Type)
                {
                    case MsgType.Game: s.SendGame(m.Text, m.Values); break;
                    case MsgType.Bot: s.SendBot(m.Text); break;
                    case MsgType.Command: s.OnLocalCommand(m.Command.UnitId, m.Command, true); break;
                    default: return;
                }
                res.InputsApplied++;
            }
            catch (Exception ex) { res.Notes.Add("a recorded input could not be given again (" + ex.Message + ")"); }
        }

        static double NextAfter(List<RecEntry> incoming, int from, double t)
        {
            for (int i = from; i < incoming.Count; i++) if (incoming[i].SessionTime > t + 1e-4) return incoming[i].SessionTime;
            return double.PositiveInfinity;
        }

        static void Count(Dictionary<string, int[]> d, string k, int which)
        {
            int[] c;
            if (!d.TryGetValue(k, out c)) d[k] = c = new int[2];
            c[which]++;
        }
    }

    // ==================================================================== comparing two recordings

    public sealed class CompareResult
    {
        public int HostToClient, ClientToHost, MatchedDown, MatchedUp;
        public List<string> NeverArrived = new List<string>();   // "host sent X at t, client never got it"
        public List<string> Unexpected = new List<string>();     // received with no matching send on the other side
        public List<string> SlowOnes = new List<string>();
        public List<string> CheckDifferences = new List<string>();
        public double ClockOffset;   // client monotonic + offset = host monotonic
        public double DelayMedian, DelayP95, DelayMax;
        public string FirstDivergence = "";
        public int ClientPlayer = -1;
        public List<string> Notes = new List<string>();

        public string Report()
        {
            var t = new StringBuilder();
            t.AppendLine("Host -> player " + ClientPlayer + ": " + MatchedDown + " of " + HostToClient + " messages arrived; player -> host: " + MatchedUp + " of " + ClientToHost);
            t.AppendLine("One-way delay (clocks aligned by the fastest messages, offset " + ClockOffset.ToString("0.000", CultureInfo.InvariantCulture) + " s): median "
                + Ms(DelayMedian) + ", 95% " + Ms(DelayP95) + ", max " + Ms(DelayMax));
            if (FirstDivergence != "") t.AppendLine("First divergence: " + FirstDivergence);
            Section(t, "Sent but never received", NeverArrived);
            Section(t, "Received with no matching send", Unexpected);
            Section(t, "Slow messages", SlowOnes);
            Section(t, "State checks that found differences (client time, host time)", CheckDifferences);
            foreach (string n in Notes) t.AppendLine("Note: " + n);
            return t.ToString();
        }

        static void Section(StringBuilder t, string title, List<string> lines)
        {
            if (lines.Count == 0) return;
            t.AppendLine(title + " (" + lines.Count + "):");
            foreach (string l in lines.Take(40)) t.AppendLine("  " + l);
            if (lines.Count > 40) t.AppendLine("  ... " + (lines.Count - 40) + " more");
        }

        static string Ms(double s) { return double.IsNaN(s) ? "-" : (s * 1000).ToString("0", CultureInfo.InvariantCulture) + " ms"; }
    }

    public static class BlackboxCompare
    {
        /// <summary>Align a host's recording with one client's: which messages each side sent that the other never got, delays, state checks.</summary>
        static List<KeyValuePair<RecEntry, RecEntry>> Steady(List<KeyValuePair<RecEntry, RecEntry>> pairs, Recording sender)
        {
            if (pairs.Count == 0 || sender.Entries.Count == 0) return pairs;
            double end = sender.Entries.Max(e => e.Seconds) - 1.0;
            var kept = pairs.Where(p => p.Key.Seconds < end).ToList();
            return kept.Count > 0 ? kept : pairs;
        }

        public static CompareResult Run(Recording host, Recording client, double slowSeconds = 1.0)
        {
            var res = new CompareResult();
            int player = client.WelcomedAs();
            res.ClientPlayer = player;
            if (player < 0) { res.Notes.Add("the client's recording has no Welcome: cannot tell which player it is; using every connection of the host"); }
            var conns = new HashSet<int>(host.Entries.Where(e => e.Kind == RecKind.Send && e.Type == MsgType.Welcome && e.Msg != null && e.Msg.PlayerId == player).Select(e => e.Conn));
            Func<RecEntry, bool> ours = e => player < 0 || e.Player == player || conns.Contains(e.Conn);

            // Wall-clock bases: each side's start time plus its monotonic time.
            double hostBase = host.StartedUtc == DateTime.MinValue ? 0 : host.StartedUtc.Ticks / 1e7;
            double clientBase = client.StartedUtc == DateTime.MinValue ? hostBase : client.StartedUtc.Ticks / 1e7;
            double shift = clientBase - hostBase;   // client time + shift = host time, before the correction below

            var downSent = host.Entries.Where(e => e.Kind == RecKind.Send && ours(e)).ToList();
            var downGot = client.Entries.Where(e => e.Kind == RecKind.Recv).ToList();
            var upSent = client.Entries.Where(e => e.Kind == RecKind.Send).ToList();
            var upGot = host.Entries.Where(e => e.Kind == RecKind.Recv && ours(e)).ToList();
            res.HostToClient = downSent.Count; res.ClientToHost = upSent.Count;

            var down = Match(downSent, downGot);
            var up = Match(upSent, upGot);
            res.MatchedDown = down.Count; res.MatchedUp = up.Count;

            // Offset: the fastest message each way bounds it (NTP style); without both, the wall clocks are trusted.
            // Messages sent in the sender's last second are left out of it: a leave hands them over at once (a simulated
            // lag flushes its queue with the goodbye, #65), so they are faster than the network ever was.
            var downAlign = Steady(down, host); var upAlign = Steady(up, client);
            double minDown = downAlign.Count > 0 ? downAlign.Min(p => p.Value.Seconds + shift - p.Key.Seconds) : double.NaN;   // delay + error
            double minUp = upAlign.Count > 0 ? upAlign.Min(p => p.Value.Seconds - (p.Key.Seconds + shift)) : double.NaN;      // delay - error
            double err = !double.IsNaN(minDown) && !double.IsNaN(minUp) ? (minDown - minUp) / 2 : 0;
            double offset = shift - err;
            res.ClockOffset = offset;

            var delays = new List<double>();
            foreach (var p in down) { double d = p.Value.Seconds + offset - p.Key.Seconds; delays.Add(d); if (d > slowSeconds) res.SlowOnes.Add("host->client " + Ms(d) + " at host " + T(p.Key.Seconds) + ": " + p.Key.Summary(3)); }
            foreach (var p in up) { double d = p.Value.Seconds - (p.Key.Seconds + offset); delays.Add(d); if (d > slowSeconds) res.SlowOnes.Add("client->host " + Ms(d) + " at client " + T(p.Key.Seconds) + ": " + p.Key.Summary(3)); }
            delays.Sort();
            res.DelayMedian = delays.Count > 0 ? delays[delays.Count / 2] : double.NaN;
            res.DelayP95 = delays.Count > 0 ? delays[Math.Min(delays.Count - 1, (int)(delays.Count * 0.95))] : double.NaN;
            res.DelayMax = delays.Count > 0 ? delays[delays.Count - 1] : double.NaN;

            double clientEndHost = client.Entries.Count > 0 ? client.Entries.Max(e => e.Seconds) + offset : 0;
            double hostEndClient = host.Entries.Count > 0 ? host.Entries.Max(e => e.Seconds) - offset : 0;
            double clientStartHost = client.Entries.Count > 0 ? client.Entries.Min(e => e.Seconds) + offset : 0;
            var matchedDown = new HashSet<RecEntry>(down.Select(p => p.Key));
            var matchedUp = new HashSet<RecEntry>(up.Select(p => p.Key));
            var gotDown = new HashSet<RecEntry>(down.Select(p => p.Value));
            var gotUp = new HashSet<RecEntry>(up.Select(p => p.Value));
            double firstAt = double.PositiveInfinity;
            foreach (RecEntry e in downSent.Where(e => !matchedDown.Contains(e)))
            {
                bool late = e.Seconds > clientEndHost - 2 * Math.Max(0.5, res.DelayMax.Equals(double.NaN) ? 0.5 : res.DelayMax);
                bool early = e.Seconds < clientStartHost;
                if (late || early) continue;   // the client's recording had ended (or not begun): not a loss
                res.NeverArrived.Add("host " + T(e.Seconds) + " -> client: " + e.Summary(3));
                if (e.Seconds < firstAt) { firstAt = e.Seconds; res.FirstDivergence = "host " + T(e.Seconds) + ": the client never got " + e.Summary(3); }
            }
            foreach (RecEntry e in upSent.Where(e => !matchedUp.Contains(e)))
            {
                if (e.Seconds > hostEndClient - 2 * Math.Max(0.5, double.IsNaN(res.DelayMax) ? 0.5 : res.DelayMax)) continue;
                res.NeverArrived.Add("client " + T(e.Seconds) + " -> host: " + e.Summary(3));
                if (e.Seconds + offset < firstAt) { firstAt = e.Seconds + offset; res.FirstDivergence = "client " + T(e.Seconds) + " (host " + T(e.Seconds + offset) + "): the host never got " + e.Summary(3); }
            }
            foreach (RecEntry e in downGot.Where(e => !gotDown.Contains(e))) if (e.Seconds + offset >= (host.Entries.Count > 0 ? host.Entries[0].Seconds : 0)) res.Unexpected.Add("client got at " + T(e.Seconds) + ": " + e.Summary(3));
            foreach (RecEntry e in upGot.Where(e => !gotUp.Contains(e))) if (e.Seconds - offset >= (client.Entries.Count > 0 ? client.Entries[0].Seconds : 0)) res.Unexpected.Add("host got at " + T(e.Seconds) + ": " + e.Summary(3));

            foreach (RecEntry e in client.Entries.Where(x => x.Kind == RecKind.Note && x.Msg != null && x.Msg.Text == "statecheck"))
            {
                string text; e.Msg.Values.TryGetValue("text", out text);
                if (text != null && !text.Contains("in step"))
                {
                    res.CheckDifferences.Add("client " + T(e.Seconds) + ", host " + T(e.Seconds + offset) + ": " + Blackbox.Cut(text, 300));
                    if (e.Seconds + offset < firstAt) { firstAt = e.Seconds + offset; res.FirstDivergence = "client " + T(e.Seconds) + ": " + Blackbox.Cut(text, 200); }
                }
            }
            return res;
        }

        /// <summary>Pairs each sent record with the first later-unused received record of the same content, in order.</summary>
        static List<KeyValuePair<RecEntry, RecEntry>> Match(List<RecEntry> sent, List<RecEntry> got)
        {
            var byKey = new Dictionary<string, Queue<RecEntry>>();
            foreach (RecEntry g in got)
            {
                Queue<RecEntry> q;
                string k = g.MatchKey;
                if (!byKey.TryGetValue(k, out q)) byKey[k] = q = new Queue<RecEntry>();
                q.Enqueue(g);
            }
            var pairs = new List<KeyValuePair<RecEntry, RecEntry>>();
            foreach (RecEntry s in sent)
            {
                Queue<RecEntry> q;
                if (byKey.TryGetValue(s.MatchKey, out q) && q.Count > 0) pairs.Add(new KeyValuePair<RecEntry, RecEntry>(s, q.Dequeue()));
            }
            return pairs;
        }

        static string T(double s) { return s.ToString("0.000", CultureInfo.InvariantCulture) + "s"; }
        static string Ms(double s) { return (s * 1000).ToString("0", CultureInfo.InvariantCulture) + " ms"; }
    }

    /// <summary>
    /// Issue #4: recordings go into "Save my logs", which players send to others, so the players' (Steam display) names
    /// must not be in them. Names are learned from Hello (the joiner's name) and Lobby (every player) as they are
    /// recorded; in those two messages the name fields are replaced by an alias. In every other record each known name
    /// is replaced, byte for byte at the same length (so the length-prefixed strings around it stay valid), wherever it
    /// stands (also inside a longer word). The alias is "P" and hex digits of the name's hash, the same on every copy, so a host and
    /// a client recording still compare. Kept: player ids. Issue #94: the Hello's player key (a Steam ID in Steam
    /// sessions) is replaced by a stand-in of the same length and shape (digits for digits, letters for letters), the
    /// same on every copy, so equal keys stay equal and host/client matching and replay work as before; a key of eight
    /// bytes or more is also replaced wherever else it stands. The transport's own texts (connected, errors) lose
    /// the other side's address (NoAddress). Not covered: names shorter than four
    /// bytes, names made of hex digits only and a few protocol words ("host", "client"...) outside Hello and Lobby,
    /// and anything written before the name was first seen.
    /// </summary>
    public sealed class RecordingNames
    {
        /// <summary>Off: names are recorded as they are (tests).</summary>
        public static bool Enabled = true;
        const int MinGenericBytes = 4;
        static readonly string[] Reserved = { "host", "client", "player", "players", "party", "area", "unit", "name", "none", "game", "lobby", "hello", "welcome" };
        readonly Dictionary<string, string> _alias = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly List<KeyValuePair<byte[], byte[]>> _generic = new List<KeyValuePair<byte[], byte[]>>();

        /// <summary>Names seen so far -> their alias.</summary>
        public Dictionary<string, string> Known { get { return new Dictionary<string, string>(_alias); } }

        /// <summary>"P" and eight hex digits of the name's FNV-1a hash: stable across copies and runs.</summary>
        public static string AliasOf(string name)
        {
            byte[] b = Encoding.UTF8.GetBytes(name ?? "");
            return "P" + Blackbox.Fnv(b, 0, b.Length, Blackbox.FnvStart).ToString("x8", CultureInfo.InvariantCulture);
        }

        /// <summary>The alias fitted to exactly `bytes` ASCII bytes (cut, or padded with '_').</summary>
        public static string Fitted(string alias, int bytes) { return alias.Length >= bytes ? alias.Substring(0, bytes) : alias + new string('_', bytes - alias.Length); }

        const int MinGenericKeyBytes = 8;
        readonly Dictionary<string, string> _keys = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>
        /// Issue #94: the stand-in for a player key. Same length; a digit stays a digit (the first one never 0), a letter
        /// a letter of the same case, anything else is kept. It depends only on the key, so it is the same on every
        /// copy and in every run, and it is never the key itself.
        /// </summary>
        public static string KeyStandIn(string key)
        {
            if (string.IsNullOrEmpty(key)) return key ?? "";
            byte[] b = Encoding.UTF8.GetBytes(key);
            uint h = Blackbox.Fnv(b, 0, b.Length, Blackbox.FnvStart);
            var c = key.ToCharArray();
            int lastChanged = -1;
            for (int i = 0; i < c.Length; i++)
            {
                h = h * 1664525u + 1013904223u;
                uint x = h >> 16;
                if (c[i] >= '0' && c[i] <= '9') { c[i] = i == 0 ? (char)('1' + x % 9) : (char)('0' + x % 10); lastChanged = i; }
                else if (c[i] >= 'a' && c[i] <= 'z') { c[i] = (char)('a' + x % 26); lastChanged = i; }
                else if (c[i] >= 'A' && c[i] <= 'Z') { c[i] = (char)('A' + x % 26); lastChanged = i; }
            }
            if (lastChanged < 0) return "K" + Blackbox.Fnv(b, 0, b.Length, Blackbox.FnvStart).ToString("x8", CultureInfo.InvariantCulture);   // no letter or digit to change
            if (new string(c) == key)
            {
                char k = c[lastChanged];
                c[lastChanged] = k == '9' ? '1' : k == 'z' ? 'a' : k == 'Z' ? 'A' : (char)(k + 1);
            }
            return new string(c);
        }

        /// <summary>Remembers a player key and gives its stand-in; from then on a long enough key is replaced in every record.</summary>
        public string LearnKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return key;
            string a;
            if (_keys.TryGetValue(key, out a)) return a;
            a = KeyStandIn(key);
            _keys[key] = a;
            byte[] b = Encoding.UTF8.GetBytes(key), sb = Encoding.UTF8.GetBytes(a);
            if (b.Length >= MinGenericKeyBytes && sb.Length == b.Length)
            {
                _generic.Add(new KeyValuePair<byte[], byte[]>(b, sb));
                _generic.Sort((x, y) => y.Key.Length.CompareTo(x.Key.Length));
            }
            return a;
        }

        static readonly System.Text.RegularExpressions.Regex ConnectTo = new System.Text.RegularExpressions.Regex(@"(connect to )(\S+?)(:\d+)?(:?)(?=\s|$)");
        static readonly System.Text.RegularExpressions.Regex Bracketed = new System.Text.RegularExpressions.Regex(@"\[[0-9A-Fa-f:.%a-z]*:[0-9A-Fa-f:.%a-z]*\]");
        static readonly System.Text.RegularExpressions.Regex V4 = new System.Text.RegularExpressions.Regex(@"(?<![0-9.])(?:[0-9A-Fa-f:]*:)?\d{1,3}(?:\.\d{1,3}){3}(?![0-9.])");
        static readonly System.Text.RegularExpressions.Regex V6 = new System.Text.RegularExpressions.Regex(@"(?<![0-9A-Za-z:])(?:[0-9A-Fa-f]{0,4}:){3,7}[0-9A-Fa-f]{0,4}(?![0-9A-Za-z])");

        /// <summary>
        /// Issue #94: a transport text ("192.168.1.20:51234", "Could not connect to host.example:7777: ...") without
        /// the address: "remote:51234", "Could not connect to remote:7777: ...". The port stays (it tells direct
        /// sessions apart and is no secret). IPv4, IPv6 (bracketed or bare) and the host name after "connect to".
        /// </summary>
        public static string NoAddress(string text)
        {
            if (string.IsNullOrEmpty(text) || !Enabled) return text ?? "";
            try
            {
                text = ConnectTo.Replace(text, "$1remote$3$4");
                text = Bracketed.Replace(text, "remote");
                text = V4.Replace(text, "remote");
                text = V6.Replace(text, "remote");
                return text;
            }
            catch (Exception) { return "(text withheld)"; }
        }

        public string Learn(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            string a;
            if (_alias.TryGetValue(name, out a)) return a;
            a = AliasOf(name);
            _alias[name] = a;
            byte[] b = Encoding.UTF8.GetBytes(name);
            bool hexOnly = name.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F') || c == '-');
            if (b.Length >= MinGenericBytes && !hexOnly && !Reserved.Contains(name.ToLowerInvariant()))
            {
                _generic.Add(new KeyValuePair<byte[], byte[]>(b, Encoding.ASCII.GetBytes(Fitted(a, b.Length))));
                _generic.Sort((x, y) => y.Key.Length.CompareTo(x.Key.Length));   // longer names first ("Alice B" before "Alice")
            }
            return a;
        }

        /// <summary>
        /// The bytes to store for one record: the same array when nothing changes, otherwise a new one (the caller's is
        /// never changed). `wholeMessage`: the payload is a complete protocol message (Hello and Lobby are re-encoded).
        /// </summary>
        public byte[] Clean(byte[] data, bool wholeMessage)
        {
            if (!Enabled || data == null || data.Length == 0) return data;
            if (wholeMessage && (data[0] == (byte)MsgType.Hello || data[0] == (byte)MsgType.Lobby))
            {
                try
                {
                    Message m = Protocol.Decode(data);
                    if (m.Type == MsgType.Hello && (!string.IsNullOrEmpty(m.Text) || !string.IsNullOrEmpty(m.PlayerKey)))
                    {
                        m.Text = Learn(m.Text);
                        m.PlayerKey = LearnKey(m.PlayerKey);   // issue #94: a Steam ID leads to the profile and so to the name
                        data = Protocol.Encode(m);
                    }
                    else if (m.Type == MsgType.Lobby && m.Players.Any(p => !string.IsNullOrEmpty(p.Name)))
                    {
                        foreach (PlayerInfo p in m.Players) p.Name = Learn(p.Name);
                        data = Protocol.Encode(m);
                    }
                }
                catch (Exception) { }   // a message that does not decode is stored as it is (with the generic pass below)
            }
            byte[] copy = null;
            foreach (var kv in _generic)
            {
                byte[] name = kv.Key, alias = kv.Value;
                byte[] src = copy ?? data;
                for (int at = Array.IndexOf(src, name[0]); at >= 0 && at <= src.Length - name.Length; at = Array.IndexOf(src, name[0], at + 1))
                {
                    int i = 1;
                    while (i < name.Length && src[at + i] == name[i]) i++;
                    if (i < name.Length) continue;   // also inside longer words: hiding the name comes before readability
                    int end = at + name.Length;
                    if (copy == null) { copy = (byte[])data.Clone(); src = copy; }
                    Buffer.BlockCopy(alias, 0, copy, at, alias.Length);
                    at = end - 1;
                }
            }
            return copy ?? data;
        }
    }

    /// <summary>
    /// Issue #79: player names, the home folder and Steam IDs out of the mod's text logs and the "Save my logs" zip.
    /// Applied when a line is written (GameBridge.Log, the mod manager's log, difference, autonomy, state-hash and
    /// "Check before playing" files) and once more on the copies that go into the zip (Player.log and the mod
    /// manager's log hold lines this mod did not write; files from before 0.8.5 hold unscrubbed lines).
    ///
    /// - A player name becomes its recording alias, RecordingNames.AliasOf ("P" and eight hex digits). It is the same
    ///   on every copy, in every run and in the session recordings, so a host's and a client's log still line up and
    ///   a name in one file can be matched to the same player in another. "Save my logs" names this copy's own
    ///   alias in about.txt. Names of four characters or more are replaced wherever they stand, in any letter case;
    ///   shorter names and names made of hex digits only (they would hit unit ids) only as a whole word. The
    ///   default name "Player" and a few protocol words ("host", "client"...) are never treated as names.
    /// - The home folder becomes "~" (both slash forms, any letter case), and so does any other "/Users/x",
    ///   "/home/x", "C:\Users\x" folder; the account name (the home folder's last part) standing alone becomes "user".
    /// - A Steam ID (17 digits starting 7656119) becomes RecordingNames.KeyStandIn of it, as in the recordings.
    ///
    /// Names are learned as they are seen (Session.Clean, the lobby list, Steam sign-in); a line written before a
    /// name was first seen keeps it in the file, but the zip's copy is scrubbed again with every name known then.
    /// Not covered: names of players not seen in this run inside older files, names inside binary recordings
    /// (the recorder hides those itself, #78/#94). Thread-safe: the rule set is swapped whole under a lock.
    /// </summary>
    public static class LogScrub
    {
        /// <summary>Off: text is written as it is.</summary>
        public static volatile bool Enabled = true;
        const int MinAnywhere = 4;
        static readonly string[] Reserved = { "player", "host", "client", "players", "party", "area", "unit", "name", "none", "game", "lobby", "hello", "welcome", "user", "steam" };

        sealed class Rule { public string Find, Put; public bool WholeWord, CaseSensitive; }
        static readonly object Gate = new object();
        static volatile Rule[] _rules = new Rule[0];
        static volatile string[] _homes = new string[0];
        static string _localAlias = "";

        /// <summary>This copy's own name's alias ("" before one is known), for about.txt.</summary>
        public static string LocalAlias { get { lock (Gate) return _localAlias; } }

        /// <summary>Forget everything learned (tests).</summary>
        public static void Reset() { lock (Gate) { _rules = new Rule[0]; _homes = new string[0]; _localAlias = ""; } }

        /// <summary>A player name: from now on it is written as its alias. `local`: this copy's own name.</summary>
        public static void Learn(string name, bool local = false)
        {
            if (string.IsNullOrEmpty(name)) return;
            name = name.Trim();
            if (name.Length == 0 || Reserved.Contains(name.ToLowerInvariant())) return;
            string alias = RecordingNames.AliasOf(name);
            lock (Gate)
            {
                if (local) _localAlias = alias;
                if (_rules.Any(r => !r.CaseSensitive && string.Equals(r.Find, name, StringComparison.OrdinalIgnoreCase))) return;
                bool hexOnly = name.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F') || c == '-');
#if COOP_MUT
                if (Mut.On("logscrub_short_anywhere")) { Add(new Rule { Find = name, Put = alias }); return; }
#endif
                Add(new Rule { Find = name, Put = alias, WholeWord = name.Length < MinAnywhere || hexOnly });
            }
        }

        /// <summary>The home folder (HOME or USERPROFILE): it becomes "~"; its last part alone becomes "user".</summary>
        public static void SetHome(string home)
        {
            if (string.IsNullOrEmpty(home)) return;
            home = home.TrimEnd('/', '\\');
            if (home.Length < 2) return;
            lock (Gate)
            {
                var homes = new List<string>(_homes);
                foreach (string h in new[] { home, home.Replace('\\', '/'), home.Replace('/', '\\') })
                    if (!homes.Contains(h, StringComparer.OrdinalIgnoreCase)) homes.Add(h);
                homes.Sort((a, b) => b.Length.CompareTo(a.Length));
                _homes = homes.ToArray();
                int cut = Math.Max(home.LastIndexOf('/'), home.LastIndexOf('\\'));
                string account = cut >= 0 ? home.Substring(cut + 1) : "";
                if (account.Length >= 3 && !Reserved.Contains(account.ToLowerInvariant()) && !_rules.Any(r => r.CaseSensitive && r.Find == account))
                    Add(new Rule { Find = account, Put = "user", WholeWord = true, CaseSensitive = true });
            }
        }

        /// <summary>
        /// This computer's name (Environment.MachineName): it becomes "machine" wherever it stands (whole word, any letter
        /// case); macOS crash reports and Unity's crash text carry it in the host name and in paths like "/Volumes/name".
        /// Names under 3 letters or common words are left alone (they would damage ordinary text).
        /// </summary>
        public static void SetMachine(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            name = name.Trim();
            if (name.Length < 3 || Reserved.Contains(name.ToLowerInvariant()) || name.ToLowerInvariant() == "localhost") return;
            lock (Gate)
            {
                if (_rules.Any(r => r.Find == name && r.Put == "machine")) return;
                Add(new Rule { Find = name, Put = "machine", WholeWord = true });
            }
        }

        static void Add(Rule r)
        {
            var list = new List<Rule>(_rules) { r };
            list.Sort((a, b) => b.Find.Length.CompareTo(a.Find.Length));   // "Alice B" before "Alice"
            _rules = list.ToArray();
        }

        static readonly System.Text.RegularExpressions.Regex UserFolder = new System.Text.RegularExpressions.Regex(
            @"(?:\b[A-Za-z]:)?[\\/](?:Users|home|Documents and Settings)[\\/](?:[^\\/'"":;|<>\r\n]+(?=[\\/])|[^\\/\s'"":;|<>]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        // macOS crash reports (DiagnosticReports .crash/.ips) and Unity's crash text: lines whose value identifies the
        // computer or its owner. The value after the label goes, the label stays ("Host Name: (removed)").
        static readonly System.Text.RegularExpressions.Regex CrashIdentity = new System.Text.RegularExpressions.Regex(
            @"(?im)^([ \t]*(?:Host ?Name|Computer ?Name|Machine ?Name|Anonymous UUID|Sleep/Wake UUID|Incident Identifier|CrashReporter Key|Hardware UUID|Provisioning UUID|Serial Number|User ID|Beta Identifier)[ \t]*[:=][ \t]*)[^\r\n]+");
        static readonly System.Text.RegularExpressions.Regex CrashJsonIdentity = new System.Text.RegularExpressions.Regex(
            @"(?i)(""(?:machine_?name|host_?name|incident|crashReporterKey|anonymous_?uuid|sleepWakeUUID)""\s*:\s*"")[^""]*("")");
        static readonly System.Text.RegularExpressions.Regex SteamId = new System.Text.RegularExpressions.Regex(@"(?<!\d)7656119\d{10}(?!\d)");

        /// <summary>The text with names, home folders and Steam IDs replaced. Never throws; plain text comes back as the same string.</summary>
        public static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text) || !Enabled) return text;
            try
            {
                foreach (string h in _homes) text = ReplaceAll(text, h, "~", false, false);
                if (text.IndexOf('/') >= 0 || text.IndexOf('\\') >= 0) text = UserFolder.Replace(text, "~");
#if COOP_MUT
                if (!Mut.On("logscrub_no_steamid"))
#endif
                if (text.IndexOf("7656119", StringComparison.Ordinal) >= 0) text = SteamId.Replace(text, m => RecordingNames.KeyStandIn(m.Value));
                if (text.IndexOf(':') >= 0 || text.IndexOf('=') >= 0) { text = CrashIdentity.Replace(text, "$1(removed)"); text = CrashJsonIdentity.Replace(text, "$1(removed)$2"); }
                foreach (Rule r in _rules) text = ReplaceAll(text, r.Find, r.Put, r.WholeWord, r.CaseSensitive);
                return text;
            }
            catch (Exception) { return "(line withheld: it could not be cleaned of names)"; }
        }

        static bool WordChar(char c) { return char.IsLetterOrDigit(c) || c == '_'; }

        static string ReplaceAll(string text, string find, string put, bool wholeWord, bool caseSensitive)
        {
            StringComparison how = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            int at = text.IndexOf(find, how);
            if (at < 0) return text;
            var sb = new StringBuilder(text.Length + 16);
            int from = 0;
            for (; at >= 0; at = at + 1 <= text.Length - find.Length ? text.IndexOf(find, at + 1, how) : -1)
            {
                if (at < from) continue;
                int end = at + find.Length;
                if (wholeWord && ((at > 0 && WordChar(text[at - 1]) && WordChar(find[0])) || (end < text.Length && WordChar(text[end]) && WordChar(find[find.Length - 1])))) continue;
                sb.Append(text, from, at - from).Append(put);
                from = end;
            }
            if (from == 0) return text;
            sb.Append(text, from, text.Length - from);
            return sb.ToString();
        }

        /// <summary>
        /// #325: the lines of a test bot result file (autotest/result-*.txt, done-*), cleaned as the text logs are: its
        /// "assign" answers and {host}/{client} lines name players, and game-run issues quote these files.
        /// </summary>
        public static string[] CleanLines(IEnumerable<string> lines)
        {
            return lines == null ? new string[0] : lines.Select(l => Clean(l)).ToArray();
        }

        /// <summary>"Save my logs": a file's copy for the zip. .log and .txt cleaned; anything else (recordings, .bbx) as it is: the recorder hides names itself.</summary>
        public static byte[] ForBundle(string name, byte[] data)
        {
            string ext = Path.GetExtension(name ?? "").ToLowerInvariant();
            if (ext != ".log" && ext != ".txt") return data;
            try { return CleanBytes(data); }
            catch (Exception) { return Encoding.UTF8.GetBytes("(left out: this file could not be cleaned of names)"); }
        }

        /// <summary>For about.txt: how names appear in the files and which alias is this copy's own.</summary>
        public static string AboutNote()
        {
            if (!Enabled) return "";
            string me = LocalAlias;
            return Environment.NewLine + "Player names in these files are replaced by aliases (P and eight hex digits, the same on every copy and in the recordings)"
                + (me == "" ? "" : "; this copy's own name is " + me) + ". The home folder is shown as ~, Steam IDs by stand-ins." + Environment.NewLine;
        }

        /// <summary>
        /// A text file's bytes (UTF-8) cleaned, for the copies in "Save my logs". Worked in pieces cut at line ends,
        /// so a 300 MB Player.log is never one string. The same array when nothing changed.
        /// </summary>
        public static byte[] CleanBytes(byte[] data)
        {
            if (data == null || data.Length == 0 || !Enabled) return data;
            const int Piece = 1 << 20;
            var utf8 = new UTF8Encoding(false);
            MemoryStream outs = null;
            int start = 0;
            while (start < data.Length)
            {
                int end = Math.Min(data.Length, start + Piece);
                if (end < data.Length) { int nl = Array.LastIndexOf(data, (byte)'\n', end - 1, end - start); if (nl >= start) end = nl + 1; }
                string piece = utf8.GetString(data, start, end - start);
                string clean = Clean(piece);
                if (!ReferenceEquals(clean, piece) && clean != piece)
                {
                    if (outs == null) { outs = new MemoryStream(data.Length + 1024); outs.Write(data, 0, start); }
                    byte[] b = utf8.GetBytes(clean);
                    outs.Write(b, 0, b.Length);
                }
                else if (outs != null) outs.Write(data, start, end - start);
                start = end;
            }
            return outs == null ? data : outs.ToArray();
        }
    }
}

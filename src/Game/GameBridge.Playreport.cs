using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "playreport" part, playtest problem reports. The rules and the exchange are game-free
    // (src/Playreport.cs). This part
    // - makes this copy's bundle: the same files as "Save my logs" (LogSources) plus state.txt (this copy's state
    //   summary, the host's as last received and what differs), written by LogBundle on a worker thread, cut to
    //   PlayreportRules.MaxCopyBytes;
    // - keeps the crash marker logs/running-<pid>.txt (written at load, a heartbeat each minute, removed when the game
    //   closes or the mod unloads) and tells the exchange when the last run left one behind;
    // - counts the game's exceptions (Unity's threaded log callback, one Interlocked add per exception);
    // - finds the reports folder: Mods/KingmakerCoop/report-folder.txt (one line, a folder) or logs/reports;
    // - gives the test bot "report [why] [words]", "report-expect <copies> [why]", "report-state" and "report-reset".
    public partial class GameBridge : IPlayreportCopy
    {
        #region playreport
        static readonly int FcPlayreport = Framecost.Register("bridge.playreport");

        /// <summary>From Main: the about.txt text of "Save my logs" (version, session, switches, frame cost).</summary>
        public static Func<string> PlayreportAbout;

        Playreport _playreport;
        Session _playreportSession;
        string _playreportCrash;   // the last run's unclean end, found at load, until the exchange exists

        /// <summary>The exchange for the current session object (the window reads its Note).</summary>
        public Playreport PlayreportNow
        {
            get
            {
                if (Session == null) return null;
                if (_playreport == null || _playreportSession != Session)
                {
                    if (_playreport != null) _playreport.Detach();
                    _playreportSession = Session;
                    _playreport = new Playreport(Session, () => Time.realtimeSinceStartup, this, PlayreportRoot);
                    if (_playreportCrash != null) { _playreport.NoteUncleanLastRun(_playreportCrash); _playreportCrash = null; }
                }
                return _playreport;
            }
        }

        string PlayreportLogs() { return LeaveModFolder != null ? Path.Combine(LeaveModFolder, "logs") : LogFolder; }

        /// <summary>The reports folder: the one named in report-folder.txt (made if missing), else logs/reports.</summary>
        string PlayreportRoot()
        {
            try
            {
                if (LeaveModFolder != null)
                {
                    string named = SafeFile.Read(Path.Combine(LeaveModFolder, "report-folder.txt"));
                    if (!string.IsNullOrEmpty(named))
                    {
                        string line = named.Split('\n')[0].Trim().Trim('"');
                        if (line != "" && Path.IsPathRooted(line)) return line;
                        Once("playreport-folder", "Co-op: report-folder.txt does not name a full folder path; using logs/reports");
                    }
                }
            }
            catch (Exception ex) { Once("playreport-folder-read", "Co-op: could not read report-folder.txt: " + ex.Message); }
            string logs = PlayreportLogs();
            return logs == null ? null : Path.Combine(logs, "reports");
        }

        /// <summary>The window's button and the bot.</summary>
        public bool PlayreportStart(ReportWhy why, string detail)
        {
            Playreport p = PlayreportNow;
            return p != null && p.Start(why, detail);
        }

        bool PlayreportMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic == null || !topic.StartsWith(PlayreportRules.Prefix, StringComparison.Ordinal)) return false;
            Playreport p = PlayreportNow;
            if (p != null) p.OnMessage(topic, v, fromPlayer);
            return true;
        }

        void PlayreportTick()
        {
            Playreport p = PlayreportNow;
            if (p == null) return;
            int errors = System.Threading.Interlocked.Exchange(ref _playreportErrors, 0);
            if (errors > 0) p.NoteErrors(errors);
            string fatal = _fatalPending;
            if (fatal != null) { _fatalPending = null; p.Start(ReportWhy.Crash, "unhandled exception: " + fatal); }   // weak-spot sweep item 12
            p.Tick();
            PlayreportBeat();
        }

        // ---- the game's exceptions

        static int _playreportErrors;
        static bool _playreportTapped;

        /// <summary>From Main at load: count the game's exceptions (any thread; one add each, nothing else).</summary>
        public static void PlayreportTap()
        {
            if (_playreportTapped) return;
            _playreportTapped = true;
            Application.logMessageReceivedThreaded += PlayreportUnityLog;
        }

        /// <summary>From Main at unload.</summary>
        public static void PlayreportUntap()
        {
            if (!_playreportTapped) return;
            _playreportTapped = false;
            Application.logMessageReceivedThreaded -= PlayreportUnityLog;
        }

        static void PlayreportUnityLog(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Exception) { System.Threading.Interlocked.Increment(ref _playreportErrors); TelemetryUnityException(condition, stackTrace); }
        }

        // ---- the crash marker

        string _markerPath;
        DateTime _markerStarted;
        float _markerBeatAt = -1000f;

        /// <summary>From Main at load: look for markers that a game which did not close left behind, then write this run's.</summary>
        public void PlayreportMarkerStart(string version)
        {
            try
            {
                string logs = PlayreportLogs();
                if (logs == null) return;
                Directory.CreateDirectory(logs);
                int me = System.Diagnostics.Process.GetCurrentProcess().Id;
                var unclean = new List<string>();
                foreach (FileInfo f in new DirectoryInfo(logs).GetFiles("running-*.txt"))
                {
                    if (f.Name == "running-" + me + ".txt") continue;
                    string text = SafeFile.Read(f.FullName) ?? "";
                    if (!PlayreportRules.Unclean(text, DateTime.UtcNow, PlayreportAlive)) continue;
                    string started = PlayreportRules.MarkerValue(text, "started"), beat = PlayreportRules.MarkerValue(text, "beat");
                    string fatal = PlayreportRules.MarkerValue(text, "fatal");
                    unclean.Add("a run started " + started + ", last seen " + beat + " (mod " + PlayreportRules.MarkerValue(text, "version") + ")" + (fatal != "" ? ", ended by an unhandled exception: " + fatal : ""));
                    try { f.Delete(); } catch (Exception) { }
                }
                _markerStarted = DateTime.UtcNow;
                _markerVersion = version ?? "";
                _markerPath = Path.Combine(logs, "running-" + me + ".txt");
                PlayreportBeat();
                if (unclean.Count > 0)
                {
                    string detail = string.Join("; ", unclean.ToArray());
                    Log("Co-op: the game did not close cleanly last time: " + detail);
                    if (Session != null) PlayreportNow.NoteUncleanLastRun(detail);
                    else _playreportCrash = detail;
                }
            }
            catch (Exception ex) { Log("Co-op: crash marker not kept: " + ex.Message); }
        }

        string _markerVersion = "";
        string _markerFatal;                      // weak-spot sweep item 12: set by PlayreportFatal, written into the marker
        static volatile string _fatalPending;     // the same text, for the main thread to start a Crash report from

        /// <summary>
        /// Weak-spot sweep item 12: AppDomain.UnhandledException (Main hooks it). From any thread, possibly as the process
        /// dies, so it only writes: the exception, cleaned of folder names and player names, goes into the crash marker
        /// (the next start's Crash report names it) and to the log, and the main thread starts a Crash report from
        /// PlayreportTick if the game is still running.
        /// </summary>
        public void PlayreportFatal(object exceptionObject, bool terminating)
        {
            try
            {
                var ex = exceptionObject as Exception;
                string text = ex != null ? ex.GetType().Name + ": " + ex.Message : "non-exception object " + (exceptionObject ?? "null");
                text = LogScrub.Clean(Session.HidePaths(text));
                if (text.Length > 300) text = text.Substring(0, 300);
                text = (terminating ? "(fatal) " : "(survived) ") + text;
                _markerFatal = text;
                try { if (_markerPath != null) File.WriteAllText(_markerPath, PlayreportRules.MarkerText(System.Diagnostics.Process.GetCurrentProcess().Id, _markerStarted, DateTime.UtcNow, _markerVersion, text)); } catch (Exception) { }
                _fatalPending = text;
                try { Log("Co-op: unhandled exception " + text); LogfileFlush(); } catch (Exception) { }
            }
            catch (Exception) { }
        }

        void PlayreportBeat()
        {
            if (_markerPath == null) return;
            float now = Time.realtimeSinceStartup;
            if (now - _markerBeatAt < (float)PlayreportRules.MarkerBeatSeconds) return;
            _markerBeatAt = now;
            try { File.WriteAllText(_markerPath, PlayreportRules.MarkerText(System.Diagnostics.Process.GetCurrentProcess().Id, _markerStarted, DateTime.UtcNow, _markerVersion, _markerFatal)); }
            catch (Exception ex) { Once("playreport-beat", "Co-op: crash marker not written: " + ex.Message); }
        }

        /// <summary>From Main when the game closes or the mod unloads: a clean end leaves no marker.</summary>
        public void PlayreportMarkerEnd()
        {
            string path = _markerPath;
            _markerPath = null;
            try { if (path != null && File.Exists(path)) File.Delete(path); } catch (Exception) { }
        }

        static bool PlayreportAlive(int pid)
        {
            try
            {
                var p = System.Diagnostics.Process.GetProcessById(pid);
                if (p.HasExited) return false;
                string name = "";
                try { name = p.ProcessName ?? ""; } catch (Exception) { return true; }
                return name == "" || name.IndexOf("ingmaker", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("mono", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch (Exception) { return false; }
        }

        // ---- the bundle

        void IPlayreportCopy.MakeBundle(string id, ReportWhy why, string detail, string target, Action<string, string> done)
        {
            // Main thread: only what needs the game or Unity (soak 2026-12-16: the whole bundle set-up ran here and held a
            // frame for 80-400 ms on every copy at each drop). The file listing, crash files and writing go to a worker.
            string logs = PlayreportLogs();
            if (logs == null) { done(null, "the mod's folder is not known"); return; }
            LogPlaces places = ReadLogPlaces();
            AutonomyWriteForLogs();
            string state = null;
            try { state = PlayreportState(id, why, detail); } catch (Exception ex) { Log("Co-op: report: state summary not read: " + ex.Message); }
            string about = "";
            try { Func<string> a = PlayreportAbout; if (a != null) about = a(); } catch (Exception) { }
            about = "Playtest report " + id + " (" + PlayreportRules.Word(why) + ": " + detail + ")" + Environment.NewLine + about + Guard.Book.ReportText();
            LogfileFlush();
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string stateDir = Path.Combine(Path.GetDirectoryName(target), "state-" + id);
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                string result;
                try
                {
                    string recordingNotes;
                    List<KeyValuePair<string, string>> sources = LogSourcesAt(logs, places, out recordingNotes, null);
                    PlayreportCrashFiles(sources, places);
                    if (state != null)   // this copy's state at the moment of the report, first in the zip
                    {
                        try
                        {
                            string statePath = Path.Combine(stateDir, "state.txt");
                            Directory.CreateDirectory(Path.GetDirectoryName(target));
                            Directory.CreateDirectory(stateDir);
                            File.WriteAllText(statePath, state);
                            sources.Insert(0, new KeyValuePair<string, string>("state.txt", statePath));
                        }
                        catch (Exception) { }
                    }
                    result = LogBundle.Write(Path.GetDirectoryName(target), target, stamp, sources, about + recordingNotes + LogScrub.AboutNote(), LogScrub.Clean, PlayreportRules.MaxFileBytes, PlayreportRules.MaxCopyBytes);
                }
                catch (Exception ex) { result = "Could not make the bundle: " + ex.Message; }
                try { Directory.Delete(stateDir, true); } catch (Exception) { }
                done(File.Exists(target) ? target : null, result);
            });
        }

        /// <summary>
        /// The newest crash report the system or Unity wrote for this game in the last two days, as text (".txt" at the
        /// end of the name in the zip, so it is cleaned of names like the logs): Unity's Crashes folder under the
        /// temporary folder (Windows: error.log and crash text, never the .dmp) and macOS's DiagnosticReports.
        /// </summary>
        void PlayreportCrashFiles(List<KeyValuePair<string, string>> sources, LogPlaces places)
        {
            DateTime since = DateTime.Now.AddDays(-2);
            try
            {
                string company = places.Company, product = places.Product;   // read on the main thread (ReadLogPlaces)
                var crashes = new DirectoryInfo(Path.Combine(Path.Combine(Path.GetTempPath(), company), Path.Combine(product, "Crashes")));
                if (crashes.Exists)
                {
                    DirectoryInfo newest = crashes.GetDirectories().Where(d => d.LastWriteTime > since).OrderByDescending(d => d.LastWriteTimeUtc).FirstOrDefault();
                    if (newest != null)
                        foreach (FileInfo f in newest.GetFiles().Where(f => (f.Extension == ".log" || f.Extension == ".txt") && f.Length < PlayreportRules.MaxFileBytes))
                            sources.Insert(0, new KeyValuePair<string, string>("crash/" + f.Name + ".txt", f.FullName));
                }
            }
            catch (Exception) { }
            try
            {
                string home = Environment.GetEnvironmentVariable("HOME") ?? "";
                var reports = new DirectoryInfo(Path.Combine(home, "Library/Logs/DiagnosticReports"));
                if (home != "" && reports.Exists)
                {
                    FileInfo newest = reports.GetFiles().Where(f => f.LastWriteTime > since && f.Name.IndexOf("ingmaker", StringComparison.OrdinalIgnoreCase) >= 0 && f.Length < PlayreportRules.MaxFileBytes)
                        .OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
                    if (newest != null) sources.Insert(0, new KeyValuePair<string, string>("crash/" + newest.Name + ".txt", newest.FullName));
                }
            }
            catch (Exception) { }
        }

        string IPlayreportCopy.Clean(string text) { return LogScrub.Clean(text); }

        /// <summary>state.txt: the session, this copy's state summary, the host's as last received and what differs.</summary>
        string PlayreportState(string id, ReportWhy why, string detail)
        {
            var sb = new System.Text.StringBuilder();
            Action<string> line = t => sb.Append(t).Append(Environment.NewLine);
            line("Report " + id + " (" + PlayreportRules.Word(why) + "): " + detail);
            line("Time " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " (" + Logfile.ZoneText(DateTimeOffset.Now) + "), game time " + Time.realtimeSinceStartup.ToString("0.0") + " s since start");
            Session s = Session;
            if (s != null)
            {
                try
                {
                    line("Session: " + s.Mode + " - " + s.Status + "; phase " + s.Phase + "; player id " + s.LocalId);
                    line("Players: " + string.Join(", ", s.Players.Select(p => p.Id + " " + p.Name).ToArray()));
                    line("Sync light: " + s.SyncLight.Text);
                    line("Difference reports this session: " + s.DiffReportsWritten + (s.LastDiffReport != "" ? ", newest " + Path.GetFileName(s.LastDiffReport) : ""));
                    line("Game exceptions counted: " + (PlayreportNow != null ? PlayreportNow.ErrorsSeen : 0));
                    line("");
                    line("Last state check:");
                    line(s.LastStateCheck ?? "(none)");
                }
                catch (Exception ex) { line("(session not readable: " + ex.Message + ")"); }
            }
            Dictionary<string, string> mine = null;
            double age = -1;
            mine = s != null ? s.RecentOwnDigest(PlayreportRules.DigestReuseSeconds, out age) : null;   // read every few seconds anyway (soak 2026-12-16)
            if (mine != null) line("(this copy's state summary as read " + age.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s before the report)");
            else try { if (InGame) mine = GetDigest(); } catch (Exception ex) { line("(this copy's state summary not readable: " + ex.Message + ")"); }
            Dictionary<string, string> host = s != null && s.Mode == SessionMode.Client ? s.LastHostDigest : null;
            if (mine != null && host != null)
            {
                line("");
                line("Differences, this copy against the host's last summary:");
                foreach (string d in Session.DigestDifferences(host, mine)) line("  " + d);
            }
            if (mine != null)
            {
                line("");
                line("This copy's state summary:");
                foreach (var kv in mine.OrderBy(k => k.Key, StringComparer.Ordinal)) line("  " + kv.Key + " = " + kv.Value);
            }
            if (host != null)
            {
                line("");
                line("The host's state summary, as last received:");
                foreach (var kv in host.OrderBy(k => k.Key, StringComparer.Ordinal)) line("  " + kv.Key + " = " + kv.Value);
            }
            try { line(""); line("Recent log lines:"); foreach (string l in RecentLog(80)) line("  " + l); } catch (Exception) { }
            return sb.ToString();
        }

        // ---- test bot

        /// <summary>
        /// Bot actions: "report [why] [words]" starts a report (why: button, desync, errors, lost, crash, stall; default button);
        /// "report-expect &lt;copies&gt; [why]" passes when the newest finished report on the host has that many copies'
        /// bundles (and that why); "report-state" says where it stands; "report-reset" forgets the gaps between reports.
        /// </summary>
        string BotPlayreport(string[] w)
        {
            if (w == null || w.Length == 0 || !w[0].StartsWith("report", StringComparison.Ordinal)) return null;
            if (w[0] != "report" && w[0] != "report-expect" && w[0] != "report-state" && w[0] != "report-reset") return null;
            Playreport p = PlayreportNow;
            if (p == null) return "fail: no session object";
            if (w[0] == "report")
            {
                ReportWhy why = ReportWhy.Button;
                int skip = 1;
                if (w.Length > 1 && PlayreportRules.TryParse(w[1], out why)) skip = 2;
                string detail = "test bot" + (w.Length > skip ? ": " + string.Join(" ", w.Skip(skip).ToArray()) : "");
                return p.Start(why, detail) ? "ok: " + p.Note : "fail: " + p.Note;
            }
            if (w[0] == "report-reset") { p.ResetLimits(); return "ok: report gaps and counts forgotten"; }
            if (w[0] == "report-state") return "ok: " + (p.Busy ? "busy; " : "") + "gathered " + p.Gathered + ", sent " + p.Sent + "; " + p.Note;
            int want;
            if (w.Length < 2 || !int.TryParse(w[1], out want)) return "fail: report-expect <copies> [why]";
            if (p.Busy) return "fail: a report is still being made (" + p.Note + ")";
            if (p.Gathered == 0) return "fail: no report finished on this copy yet (" + p.Note + ")";
            string folder = p.LastFolder;
            int zips = 0;
            try { zips = Directory.GetFiles(folder, "*.zip").Length; } catch (Exception) { }
            bool whyOk = w.Length < 3 || folder.EndsWith("-" + w[2].ToLowerInvariant(), StringComparison.Ordinal) || Path.GetFileName(folder).Contains("-" + w[2].ToLowerInvariant());
            bool ok = p.LastCopies == want && zips == want && whyOk;
            return (ok ? "ok: " : "fail: expected " + want + " copies" + (w.Length > 2 ? " (" + w[2] + ")" : "") + "; got ") + p.LastCopies + " copies, " + zips + " zips in " + Path.GetFileName(folder);
        }
        #endregion
    }
}

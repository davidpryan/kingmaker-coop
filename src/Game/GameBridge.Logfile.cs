using System;
using System.Collections.Generic;
using System.IO;

namespace KingmakerCoop
{
    // Part of GameBridge: the "logfile" part (issue #153). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // The mod's own log (Mods/KingmakerCoop/logs/coop-<date>-<time>-<process>.log) was opened, appended to and closed
    // for every line. Now one writer stays open for the process (src/Logfile.cs has the rules and the test):
    // problem lines, the first 200 lines and everything after the game began to close are flushed at once, the rest
    // within a second (LogfileTick, from Tick, also outside a game); Main flushes on quit and on unload; "Save my
    // logs" flushes before it collects the files. A part is closed at 20 MB and "-2", "-3" follow (the first and the
    // two newest parts are kept). When the open writer fails, lines are appended one by one as before; when that
    // fails too, LogFolder is cleared as before. An empty file "log-flush-every-line.txt" in the mod's folder makes
    // every line reach the disk at once (for hunting a crash). Nothing here has run in the game.
    public partial class GameBridge
    {
        static Logfile _logfile;
        static readonly object LogfileGate = new object();

        void WriteOwnLog(string text)
        {
            string folder = LogFolder;
            if (string.IsNullOrEmpty(folder)) return;
            try
            {
                Logfile log = _logfile;
                if (log == null)
                {
                    lock (LogfileGate)
                    {
                        if (_logfile == null)
                        {
                            var made = new Logfile(folder, "coop-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + System.Diagnostics.Process.GetCurrentProcess().Id);
                            try { made.Eager = File.Exists(Path.Combine(Path.GetDirectoryName(folder.TrimEnd('/', '\\')) ?? folder, "log-flush-every-line.txt")); } catch (Exception) { }
                            _logfile = made;
                        }
                        log = _logfile;
                    }
                }
                if (!log.Write(text)) LogFolder = null;   // never let logging break the game
            }
            catch (Exception) { LogFolder = null; }
        }

        /// <summary>From Tick, every frame: what waits in the buffer reaches the disk within a second.</summary>
        void LogfileTick()
        {
            Logfile log = _logfile;
            if (log != null) log.Tick();
            string pruned = _logPruneNote;
            if (pruned != null) { _logPruneNote = null; Log(pruned); }
        }

        static volatile string _logPruneNote;

        /// <summary>
        /// #392: from Main.Load, once: old logs, bundles and reports in the logs folder are tidied on a worker thread
        /// (src/Logfile.cs, LogPrune, has the rules); the line saying what went is logged from the next Tick. An empty
        /// "logs-keep-all.txt" in the mod's folder turns it off.
        /// </summary>
        public static void LogPruneStart()
        {
            try
            {
                string folder = LogFolder;
                if (string.IsNullOrEmpty(folder)) return;
                string mod = Path.GetDirectoryName(folder.TrimEnd('/', '\\')) ?? folder;
                if (File.Exists(Path.Combine(mod, LogPrune.KeepAllFile))) { _logPruneNote = "Co-op: logs folder not tidied: " + LogPrune.KeepAllFile + " is in the mod's folder"; return; }
                int pid = System.Diagnostics.Process.GetCurrentProcess().Id;
                System.Threading.ThreadPool.QueueUserWorkItem(_ =>
                {
                    try { _logPruneNote = LogPrune.Run(folder, DateTime.UtcNow, pid); }
                    catch (Exception ex) { _logPruneNote = "Co-op: could not tidy the logs folder: " + ex.Message; }
                });
            }
            catch (Exception ex) { _logPruneNote = "Co-op: could not tidy the logs folder: " + ex.Message; }
        }

        /// <summary>Everything logged so far is in the file when this returns: before "Save my logs" collects files, on unload.</summary>
        public static void LogfileFlush()
        {
            try { Logfile log = _logfile; if (log != null) log.Flush(); } catch (Exception) { }
        }

        /// <summary>The game is closing (or the mod is being unloaded): flush, and flush every later line at once, since no tick may follow.</summary>
        public static void LogfileClosing(bool release)
        {
            try
            {
                Logfile log = _logfile;
                if (log == null) return;
                log.Eager = true;
                if (release) log.Close(); else log.Flush();   // unload: a reloaded build starts its own file; lines still logged by this one reopen and append
            }
            catch (Exception) { }
        }

        /// <summary>Bot, outside a game too: "logfile" (the writer's state). Null for others.</summary>
        string LogfileBotAction(string[] w)
        {
            if (w.Length == 0 || w[0] != "logfile") return null;
            Logfile log = _logfile;
            if (log == null) return "fail: no log file (" + (string.IsNullOrEmpty(LogFolder) ? "no folder" : "nothing logged yet") + ")";
            LogfileFlush();
            return (log.Dead ? "fail: " : "ok: ") + log.Describe();
        }
    }
}

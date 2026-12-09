using System;
using System.Threading;

namespace KingmakerCoop
{
    // Part of GameBridge: thread "stallwatch" (rule in src/Stallwatch.cs). Main.OnUpdate beats once a frame and names
    // the mod's frame part it is in; a background thread checks once a second and, on a stall, writes straight to the
    // mod's own log file and flushes it (Logfile takes a lock, so this is safe off the main thread; the other log
    // sinks, the mod manager's log and the bot's tap, are main-thread only and are left out). No game type.
    public partial class GameBridge
    {
        public static readonly Stallwatch Stalls = new Stallwatch();
        static Thread _stallThread;
        /// <summary>Thread "hostfreeze": set by Main to the test bot's WriteFrozenResult (cleared on unload); called on the
        /// watch's thread when the game finished no frame for Hostfreeze.ResultSeconds. True when a result was written.</summary>
        public static Func<string, bool> FrozenRun;

        /// <summary>Main thread, once a frame: the beat, and the watch's thread on the first one.</summary>
        public static void StallBeat()
        {
            Stalls.Beat();
            if (_stallThread != null) return;
            try
            {
                _stallThread = new Thread(StallLoop) { IsBackground = true, Name = "coop-stallwatch" };
                _stallThread.Start();
            }
            catch (Exception) { }
        }

        static void StallLoop()
        {
            while (true)
            {
                try
                {
                    Thread.Sleep(1000);
                    string line = Stalls.Check();
                    string frozen = Stalls.FrozenCheck();   // thread "hostfreeze": a run that cannot end by itself gets its result now
                    if (frozen != null)
                    {
                        bool wrote = false;
                        try { Func<string, bool> run = FrozenRun; wrote = run != null && run(frozen); } catch (Exception) { }
                        Logfile flog = _logfile;
                        if (flog != null) { flog.Write(LogScrub.Clean("Co-op: stall watch: " + frozen + (wrote ? "; this copy's test run was written as stopped (result file)" : ""))); flog.Flush(); }
                    }
                    if (line == null) continue;
                    Logfile log = _logfile;
                    if (log == null) continue;
                    log.Write(LogScrub.Clean(line));
                    log.Flush();
                }
                catch (ThreadAbortException) { return; }
                catch (Exception) { }
            }
        }
    }
}

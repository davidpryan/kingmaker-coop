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

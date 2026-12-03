using System;
using System.Collections.Generic;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "loadmem" part (issue #424). The readings, the watch and the queue are game-free in
    // src/Loadmem.cs; the session takes the readings around each load and holds work back (switch "loadquiet").
    //
    // ReadMemory adds Unity's own figures to the .NET ones: UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong,
    // GetTotalReservedMemoryLong, GetMonoHeapSizeLong and GetMonoUsedSizeLong (all static, in UnityEngine.CoreModule of
    // 2.1.7b, checked by reflection), and, for the before and after readings only, Process.WorkingSet64. GUESS: these
    // return real figures in a release player; a 0 is taken as "not known" and left out of the line.
    //
    // Work held back during a load (switch "loadquiet", Session.Deferred): the 5-minute client-autonomy log write
    // (newest only) and the portrait hashing worker's start (in order; the queue waits for it as for a slow worker).
    //
    // Bot: "mem" (memory now, the last load's line, what was held back).
    public partial class GameBridge
    {
        /// <summary>Main thread only (the Profiler calls).</summary>
        public static MemReading ReadMemory(bool full)
        {
            MemReading r = MemReading.Basic();
            try
            {
                r.UnityAllocated = Known(UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong());
                r.UnityReserved = Known(UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong());
                r.MonoHeap = Known(UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong());
                r.MonoUsed = Known(UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong());
            }
            catch (Exception) { }
            if (full)
            {
                try { using (var p = System.Diagnostics.Process.GetCurrentProcess()) r.Process = Known(p.WorkingSet64); } catch (Exception) { }
            }
            return r;
        }

        static long Known(long v) { return v > 0 ? v : -1; }

        /// <summary>Runs work now, or, while this copy loads with switch "loadquiet" on, after the load (newest per key; null key: in order).</summary>
        void LoadmemDefer(string key, Action work)
        {
            Session s = Session;
            if (s == null) { work(); return; }
            s.Deferred.Run(key, work);
        }

        bool _loadmemWired;

        /// <summary>From Tick: the portrait hashing worker starts through the load queue.</summary>
        void LoadmemTick()
        {
            if (_loadmemWired) return;
            _loadmemWired = true;
#if !COOP_STUBS
            _portraitHash.Start = work => LoadmemDefer(null, () => System.Threading.ThreadPool.QueueUserWorkItem(_ => work()));
#endif
        }

        string LoadmemBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "mem") return null;
            if (session == null) return "fail: no session";
            string text = session.MemText();
            int total = 0;
            try { total = SystemInfo.systemMemorySize; } catch (Exception) { }
            if (total > 0) text += "; this machine has " + total + " MB";
            Log("Co-op: " + text);
            return "ok: " + text;
        }
    }
}

using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #435: units the host made by itself (the test bot's crowds, camp attackers) are made on a joined copy a few
    /// per frame instead of all in the frame their news arrived. Making one unit (the game's SpawnUnit with its view)
    /// costs the game tens of milliseconds; sixty in one frame stopped the joined copy for about seven seconds
    /// (2026-12-02, crowd-100). Game-free: the game part (GameBridge.Spawnpace.cs) passes what to make and how.
    ///
    /// Add keeps one entry per host id, in arrival order. Run, once a frame, makes entries in that order until
    /// MaxPerFrame were made or BudgetMs have gone (at least one per frame, so the queue always moves); an entry for
    /// another area than this copy's (the host moved on, this copy loaded) or older than MaxWaitSeconds is dropped and
    /// counted, as the immediate path dropped a unit for another area or during a load. While this copy is not ready
    /// (loading, not in a game) nothing is made and nothing is dropped for age until it is ready again.
    /// </summary>
    public sealed class Spawnpace<T>
    {
        sealed class Entry { public string Key, Area; public float At; public T Item; }

        public int MaxPerFrame = 4;
        public double BudgetMs = 8;
        public float MaxWaitSeconds = 60;

        readonly List<Entry> _queue = new List<Entry>();
        readonly HashSet<string> _keys = new HashSet<string>(StringComparer.Ordinal);
        int _head;   // entries before it are done (the list is compacted when it empties or grows long)

        public int Count { get { return _queue.Count - _head; } }
        /// <summary>Counters since start: made (make returned true), refused (make returned false), dropped (area or age), most waiting at once, frames that made something.</summary>
        public int Made, Refused, Dropped, MostWaiting, BusyFrames;
        /// <summary>The most made in one frame.</summary>
        public int MostInFrame;

        /// <summary>Queues an entry; false (nothing queued) when one with this key is already waiting.</summary>
        public bool Add(string key, string area, T item, float now)
        {
#if COOP_MUT
            if (Mut.On("spawnpace_dupe_queued") && key != null) { _keys.Add(key); _queue.Add(new Entry { Key = key, Area = area ?? "", At = now, Item = item }); return true; }
#endif
            if (key == null || !_keys.Add(key)) return false;
            _queue.Add(new Entry { Key = key, Area = area ?? "", At = now, Item = item });
            if (Count > MostWaiting) MostWaiting = Count;
            return true;
        }

        public bool Waiting(string key) { return key != null && _keys.Contains(key); }

        public void Clear() { _queue.Clear(); _keys.Clear(); _head = 0; }

        /// <summary>
        /// Once a frame. ready: this copy is in a game and not loading; area: its area. elapsedMs: the time spent since
        /// this Run began (read after each make). make: makes one (true: made). dropped: a line for the log when entries
        /// were dropped, else null. Returns how many were made or refused this frame.
        /// </summary>
        public int Run(bool ready, string area, float now, Func<double> elapsedMs, Func<T, bool> make, out string dropped)
        {
            dropped = null;
#if COOP_MUT
            if (Mut.On("spawnpace_runs_not_ready")) ready = true;
#endif
            if (Count == 0 || !ready) return 0;
            int done = 0, gone = 0, wrongArea = 0;
            while (_head < _queue.Count)
            {
#if COOP_MUT
                if (Mut.On("spawnpace_no_frame_cap")) MaxPerFrame = int.MaxValue;
#endif
                if (done > 0 && (done >= MaxPerFrame || (elapsedMs != null && elapsedMs() >= BudgetMs))) break;
                Entry e = _queue[_head];
                _queue[_head] = null; _head++;
                _keys.Remove(e.Key);
                if (e.Area != (area ?? "")) { gone++; wrongArea++; continue; }
#if COOP_MUT
                if (!Mut.On("spawnpace_old_kept"))
#endif
                if (now - e.At > MaxWaitSeconds) { gone++; continue; }
                done++;
                bool ok;
                try { ok = make(e.Item); }
                catch (Exception) { ok = false; }
                if (ok) Made++; else Refused++;
            }
            if (_head == _queue.Count || _head > 256) { _queue.RemoveRange(0, _head); _head = 0; }
            if (done > 0) BusyFrames++;
            if (done > MostInFrame) MostInFrame = done;
            if (gone > 0)
            {
                Dropped += gone;
                dropped = gone + " unit(s) from the host not made here: " + (wrongArea > 0 ? wrongArea + " for another area than this copy's" : "")
                    + (gone > wrongArea ? (wrongArea > 0 ? ", " : "") + (gone - wrongArea) + " waited over " + MaxWaitSeconds + " s" : "");
            }
            return done;
        }

        /// <summary>One line for the bot and the log.</summary>
        public string Stats()
        {
            return "made " + Made + ", not made " + Refused + ", dropped " + Dropped + ", waiting " + Count + ", most waiting " + MostWaiting + ", most in one frame " + MostInFrame + ", frames " + BusyFrames;
        }
    }
}

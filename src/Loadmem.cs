using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #424: one reading of this copy's memory. Game-free: the managed heap and the collection count come from
    /// .NET; the game layer (GameBridge.Loadmem.cs) adds Unity's own figures (UnityEngine.Profiling.Profiler) and the
    /// process's resident size where it can read them. -1 means "not known" and is left out of the text.
    /// </summary>
    public sealed class MemReading
    {
        /// <summary>GC.GetTotalMemory(false): the managed heap in use, bytes.</summary>
        public long Managed = -1;
        /// <summary>GC.CollectionCount(0): collections so far (Mono's collector here has one generation).</summary>
        public int Collections = -1;
        /// <summary>Profiler.GetTotalAllocatedMemoryLong / GetTotalReservedMemoryLong: Unity's native memory, bytes.</summary>
        public long UnityAllocated = -1, UnityReserved = -1;
        /// <summary>Profiler.GetMonoHeapSizeLong / GetMonoUsedSizeLong: the Mono heap's size and its used part, bytes.</summary>
        public long MonoHeap = -1, MonoUsed = -1;
        /// <summary>The process's resident size (Process.WorkingSet64), bytes; only read for the before and after figures.</summary>
        public long Process = -1;

        /// <summary>The .NET figures only (what a copy without the game layer can read).</summary>
        public static MemReading Basic()
        {
            var r = new MemReading();
            try { r.Managed = GC.GetTotalMemory(false); } catch (Exception) { }
            try { r.Collections = GC.CollectionCount(0); } catch (Exception) { }
            return r;
        }

        public static string Mb(long bytes) { return bytes < 0 ? "?" : (bytes / (1024.0 * 1024.0)).ToString("0", CultureInfo.InvariantCulture); }

        /// <summary>"managed 512 MB, collections 120, Unity allocated 2100 MB, reserved 2600 MB, Mono heap 700 MB (used 512 MB), process 4100 MB".</summary>
        public string Text()
        {
            var parts = new List<string>();
            if (Managed >= 0) parts.Add("managed " + Mb(Managed) + " MB");
            if (Collections >= 0) parts.Add("collections " + Collections.ToString(CultureInfo.InvariantCulture));
            if (UnityAllocated >= 0) parts.Add("Unity allocated " + Mb(UnityAllocated) + " MB");
            if (UnityReserved >= 0) parts.Add("reserved " + Mb(UnityReserved) + " MB");
            if (MonoHeap >= 0) parts.Add("Mono heap " + Mb(MonoHeap) + " MB" + (MonoUsed >= 0 ? " (used " + Mb(MonoUsed) + " MB)" : ""));
            if (Process >= 0) parts.Add("process " + Mb(Process) + " MB");
            return parts.Count == 0 ? "not readable" : string.Join(", ", parts.ToArray());
        }
    }

    /// <summary>
    /// Issue #424: memory before, at the peak of, and after one load. Begin takes the "before" reading, Sample (once a
    /// frame while loading; frames are few in a loading screen) keeps the highest figure of each kind, End takes the
    /// "after" reading and returns the line "memory before/peak/after: ...". The peak is only what the frames saw: a
    /// load that is one long frame shows no peak above its before and after figures.
    /// </summary>
    public sealed class LoadMemWatch
    {
        MemReading _before, _peak;
        double _startedAt;
        int _samples;

        public bool Active { get { return _before != null; } }
        /// <summary>What the watch is for ("the host's save", "a load on the host"), as Begin was given it.</summary>
        public string What { get; private set; }
        /// <summary>Loads measured to the end, and the last one's line ("" before the first).</summary>
        public int Loads { get; private set; }
        public string LastSummary { get; private set; } = "";

        public void Begin(MemReading before, double wall, string what)
        {
            _before = before ?? new MemReading();
            _peak = new MemReading();
            Merge(_peak, _before);
            _startedAt = wall; _samples = 0;
            What = what ?? "";
        }

        public void Sample(MemReading now)
        {
            if (_before == null || now == null) return;
            Merge(_peak, now);
            _samples++;
        }

        public void Cancel() { _before = null; _peak = null; What = null; }

        /// <summary>The line for the end of the load ("" when the watch was not running).</summary>
        public string End(MemReading after, double wall)
        {
            if (_before == null) return "";
            after = after ?? new MemReading();
            Merge(_peak, after);
            string line = Summary(_before, _peak, after, _samples, wall - _startedAt);
            _before = null; _peak = null; What = null;
            Loads++;
            LastSummary = line;
            return line;
        }

        static void Merge(MemReading peak, MemReading r)
        {
            peak.Managed = Math.Max(peak.Managed, r.Managed);
            peak.UnityAllocated = Math.Max(peak.UnityAllocated, r.UnityAllocated);
            peak.UnityReserved = Math.Max(peak.UnityReserved, r.UnityReserved);
            peak.MonoHeap = Math.Max(peak.MonoHeap, r.MonoHeap);
            peak.MonoUsed = Math.Max(peak.MonoUsed, r.MonoUsed);
            peak.Process = Math.Max(peak.Process, r.Process);
            peak.Collections = Math.Max(peak.Collections, r.Collections);
        }

        static string Three(string name, long b, long p, long a)
        {
            if (b < 0 && p < 0 && a < 0) return null;
            return name + " " + MemReading.Mb(b) + "/" + MemReading.Mb(p) + "/" + MemReading.Mb(a) + " MB";
        }

        /// <summary>"memory before/peak/after: managed 500/700/600 MB, Unity allocated ..., 12 collections, 30 frames sampled".</summary>
        public static string Summary(MemReading b, MemReading p, MemReading a, int samples, double seconds)
        {
            var parts = new List<string>();
            foreach (string s in new[] {
                Three("managed", b.Managed, p.Managed, a.Managed),
                Three("Unity allocated", b.UnityAllocated, p.UnityAllocated, a.UnityAllocated),
                Three("reserved", b.UnityReserved, p.UnityReserved, a.UnityReserved),
                Three("Mono heap", b.MonoHeap, p.MonoHeap, a.MonoHeap),
                Three("process", b.Process, p.Process, a.Process) })
                if (s != null) parts.Add(s);
            var sb = new StringBuilder("memory before/peak/after: ");
            sb.Append(parts.Count == 0 ? "not readable" : string.Join(", ", parts.ToArray()));
            if (b.Collections >= 0 && a.Collections >= 0) sb.Append("; ").Append((a.Collections - b.Collections).ToString(CultureInfo.InvariantCulture)).Append(" collection(s) during it");
            sb.Append("; ").Append(samples.ToString(CultureInfo.InvariantCulture)).Append(" frame(s) sampled in ").Append(Math.Max(0, seconds).ToString("0.0", CultureInfo.InvariantCulture)).Append(" s");
            return sb.ToString();
        }
    }

    /// <summary>
    /// Issue #424 (switch "loadquiet", opt-in): while this copy loads a save (its own phase LoadingHostSave on a joined
    /// copy, HostLoading on the host), the mod's work that the load does not need is held back. Work given a key keeps
    /// only its newest copy (a 5-minute log write); work without a key keeps its order (portrait hashes, each waited
    /// for by a count). After the load, at most ReleasePerFrame held items run each frame. When more than Max are held,
    /// new work runs at once, as without the switch, so nothing waits without bound.
    /// </summary>
    public sealed class LoadDefer
    {
        sealed class Item { public string Key; public Action Work; }

        public int Max = 256;
        public int ReleasePerFrame = 2;
        readonly List<Item> _held = new List<Item>();

        public int Count { get { return _held.Count; } }
        /// <summary>Counters since start: held, replaced by a newer copy with the same key, run after a load, run at once because Max was reached, most held at once.</summary>
        public int Held, Replaced, Released, Overflow, MostHeld;
        /// <summary>Set by the owner each frame: true while a load is under way and the switch is on.</summary>
        public bool Quiet;

        /// <summary>Runs work now, or holds it while Quiet. Returns true when it ran now.</summary>
        public bool Run(string key, Action work)
        {
            if (work == null) return false;
            if (!Quiet) { Safe(work); return true; }
            if (key != null)
                for (int i = 0; i < _held.Count; i++)
                    if (_held[i].Key == key) { _held[i].Work = work; Replaced++; return false; }
            if (_held.Count >= Max) { Overflow++; Safe(work); return true; }
            _held.Add(new Item { Key = key, Work = work });
            Held++;
            if (_held.Count > MostHeld) MostHeld = _held.Count;
            return false;
        }

        /// <summary>Once a frame: when not Quiet, runs up to ReleasePerFrame held items in their order. Returns how many ran.</summary>
        public int Tick()
        {
            if (Quiet || _held.Count == 0) return 0;
            int n = Math.Min(Math.Max(1, ReleasePerFrame), _held.Count);
            var run = _held.GetRange(0, n);
            _held.RemoveRange(0, n);
            foreach (Item it in run) { Safe(it.Work); Released++; }
            return n;
        }

        /// <summary>Runs everything held now (the session ended, the game closes).</summary>
        public int Flush()
        {
            var run = new List<Item>(_held);
            _held.Clear();
            foreach (Item it in run) { Safe(it.Work); Released++; }
            return run.Count;
        }

        public string Describe()
        {
            return Count + " held now, " + Held + " held in all, " + Replaced + " replaced by newer, " + Released + " run after a load, " + Overflow + " run at once (full), most " + MostHeld;
        }

        static void Safe(Action a) { try { a(); } catch (Exception) { } }
    }

    /// <summary>Issue #424: when the "loadquiet" switch holds back the mod's own work.</summary>
    public static class LoadQuiet
    {
        /// <summary>This copy is loading a save: a joined copy loading the host's, or the host out of its game (loading screen or menu).</summary>
        public static bool Applies(SessionPhase own)
        {
            return own == SessionPhase.LoadingHostSave || own == SessionPhase.HostLoading;
        }

        /// <summary>A received message this copy can drop undecoded while loading: a snapshot (correction) from the host.
        /// Only the newest is ever applied, and none while this copy is not in a game; the host sends fresh ones after.</summary>
        public static bool Droppable(byte[] data)
        {
            return data != null && data.Length > 0 && (data[0] == (byte)MsgType.Snapshot || data[0] == (byte)MsgType.SnapDelta);   // #26: a delta too (the host sends a keyframe after the load)
        }
    }
}

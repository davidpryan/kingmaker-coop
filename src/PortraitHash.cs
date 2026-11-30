using System;
using System.Collections.Generic;
using System.IO;

namespace KingmakerCoop
{
    /// <summary>What is known about one portrait file: its size and time when it was read, the SHA-1 of its bytes and whether it starts like a PNG or JPEG.</summary>
    public sealed class PortraitFileHash
    {
        public long Length;
        public DateTime Time;
        /// <summary>Null for an empty, too large or unreadable file.</summary>
        public string Hash;
        public bool Image;
        /// <summary>Why the file could not be read ("" when it could, or was not tried).</summary>
        public string Error = "";
        internal double RetryAt = double.MaxValue;
    }

    /// <summary>
    /// Thread "portraithash" (issue #157): portrait files are read and hashed on one background worker instead of in
    /// the frame that first sees them (managed SHA-1 is about 16 ms per MB). Game-free; tests/PortraitHashTest.cs.
    ///
    /// The owner (the game's main thread) calls <see cref="Look"/> with a file's path, size and time: it answers with
    /// what is known for exactly that size and time, or null ("not known yet") after queuing the file. Results come
    /// back through a locked list and are taken in by <see cref="Drain"/>; one whose size or time is no longer the one
    /// asked for last is dropped (the file changed while it waited, and was queued again). The same path is never
    /// queued twice for the same size and time. A file that could not be read is known as "no hash" (the caller's
    /// "own picture only", as before) and is tried again after <see cref="RetrySeconds"/>.
    /// <see cref="RequestBytes"/>/<see cref="TryBytes"/> hash bytes the owner already has (the game's blank images).
    /// The worker touches only the path, the bytes and PortraitRules: no game or Unity object.
    /// Look, Drain, RequestBytes, TryBytes, Pending and Clear are for one thread (the owner's).
    /// </summary>
    public sealed class PortraitHashQueue
    {
        public const int MaxKnown = 200;
        public const double RetrySeconds = 30;

        sealed class Job { public string Path; public long Length; public DateTime Time; public byte[] Bytes; public string Hash; public bool Image; public string Error = ""; }

        // Owner's thread only.
        readonly Dictionary<string, PortraitFileHash> _known = new Dictionary<string, PortraitFileHash>(StringComparer.Ordinal);
        readonly Dictionary<string, Job> _pending = new Dictionary<string, Job>(StringComparer.Ordinal);
        readonly Dictionary<string, string> _bytesDone = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly HashSet<string> _bytesPending = new HashSet<string>(StringComparer.Ordinal);
        readonly System.Diagnostics.Stopwatch _watch = System.Diagnostics.Stopwatch.StartNew();

        // Shared with the worker, under _lock.
        readonly object _lock = new object();
        readonly Queue<Job> _jobs = new Queue<Job>();
        readonly List<Job> _done = new List<Job>();
        bool _working;
        volatile int _doneCount;

        /// <summary>Test hooks: how a file is read, how the worker is started, the seconds counter for retries.</summary>
        public Func<string, byte[]> Read = File.ReadAllBytes;
        public Action<Action> Start = work => System.Threading.ThreadPool.QueueUserWorkItem(_ => work());
        public Func<double> Seconds;

        /// <summary>Goes up whenever what is known changes (a result taken in, a file known at once, Clear): the owner's caches hang on it.</summary>
        public int Version { get; private set; }
        /// <summary>Counters for the bot's line and the tests.</summary>
        public int Hashed, Dropped, Failed;
        public long HashedBytes;

        public PortraitHashQueue() { Seconds = () => _watch.Elapsed.TotalSeconds; }

        /// <summary>Files queued or being read whose result has not been taken in yet.</summary>
        public int Pending { get { return _pending.Count + _bytesPending.Count; } }

        /// <summary>
        /// What is known about the file at this size and time, or null when it is being read (it is queued now if it
        /// was not). A file of no bytes or of more than PortraitRules.MaxFileBytes is known at once, without a hash.
        /// </summary>
        public PortraitFileHash Look(string path, long length, DateTime time)
        {
            PortraitFileHash known;
            if (_known.TryGetValue(path, out known) && known.Length == length && known.Time == time)
            {
                if (known.RetryAt > Seconds()) return known;
                _known.Remove(path);   // unreadable a while ago: read it again
            }
            Job waiting;
            if (_pending.TryGetValue(path, out waiting) && waiting.Length == length && waiting.Time == time) return null;
            if (length <= 0 || length > PortraitRules.MaxFileBytes)
            {
                _pending.Remove(path);
                return Know(path, new PortraitFileHash { Length = length, Time = time });
            }
            var job = new Job { Path = path, Length = length, Time = time };
            _pending[path] = job;   // an older request for this path is forgotten: its result will not match and is dropped
            Enqueue(job);
            return null;
        }

        /// <summary>Hash these bytes on the worker; ask with TryBytes. The same key is queued once.</summary>
        public void RequestBytes(string key, byte[] bytes)
        {
            if (_bytesDone.ContainsKey(key) || !_bytesPending.Add(key)) return;
            Enqueue(new Job { Path = key, Bytes = bytes ?? new byte[0] });
        }

        /// <summary>True when the hash for the key is in (after a Drain); hash is null when hashing failed.</summary>
        public bool TryBytes(string key, out string hash) { return _bytesDone.TryGetValue(key, out hash); }

        /// <summary>Takes in the finished results; returns how many were kept. Cheap when nothing is finished (no lock).</summary>
        public int Drain()
        {
            if (_doneCount == 0) return 0;
            Job[] done;
            lock (_lock) { done = _done.ToArray(); _done.Clear(); _doneCount = 0; }
            int kept = 0;
            foreach (Job job in done)
            {
                if (job.Bytes != null)
                {
                    if (_bytesPending.Remove(job.Path)) { _bytesDone[job.Path] = job.Hash; Version++; kept++; } else Dropped++;
                    continue;
                }
                Job asked;
                if (!_pending.TryGetValue(job.Path, out asked) || !ReferenceEquals(asked, job)) { Dropped++; continue; }   // asked again since (the file changed), or cleared
                _pending.Remove(job.Path);
                var f = new PortraitFileHash { Length = job.Length, Time = job.Time, Hash = job.Hash, Image = job.Image, Error = job.Error };
                if (job.Error != "") { Failed++; f.RetryAt = Seconds() + RetrySeconds; } else { Hashed++; HashedBytes += job.Length; }
                Know(job.Path, f);
                kept++;
            }
            return kept;
        }

        /// <summary>Forget everything known and asked for (results still on their way are dropped when they arrive).</summary>
        public void Clear() { _known.Clear(); _pending.Clear(); _bytesPending.Clear(); _bytesDone.Clear(); Version++; }

        public string Describe() { return Hashed + " file(s) hashed in the background (" + (HashedBytes / 1024) + " KB), " + Pending + " waiting, " + Failed + " unreadable, " + Dropped + " result(s) dropped"; }

        PortraitFileHash Know(string path, PortraitFileHash f)
        {
            if (_known.Count > MaxKnown) _known.Clear();
            _known[path] = f;
            Version++;
            return f;
        }

        void Enqueue(Job job)
        {
            bool start;
            lock (_lock) { _jobs.Enqueue(job); start = !_working; if (start) _working = true; }
            if (!start) return;
            try { Start(Work); }
            catch (Exception ex)
            {
                // No worker can be started: answer every waiting job as unreadable, so nothing waits for ever.
                lock (_lock)
                {
                    _working = false;
                    while (_jobs.Count > 0) { Job j = _jobs.Dequeue(); j.Error = "no background worker: " + ex.Message; _done.Add(j); }
                    _doneCount = _done.Count;
                }
            }
        }

        /// <summary>The worker: one at a time, until the queue is empty. Nothing but files, bytes and PortraitRules.</summary>
        void Work()
        {
            while (true)
            {
                Job job;
                lock (_lock)
                {
                    if (_jobs.Count == 0) { _working = false; return; }
                    job = _jobs.Dequeue();
                }
                try
                {
                    byte[] data = job.Bytes ?? Read(job.Path);
                    if (job.Bytes == null && data.LongLength != job.Length) job.Error = "the file changed while it was read";
                    else { job.Image = PortraitRules.LooksLikeImage(data); job.Hash = PortraitRules.Sha1(data); }
                }
                catch (Exception ex) { job.Error = ex.GetType().Name + ": " + ex.Message; job.Hash = null; job.Image = false; }
                lock (_lock) { _done.Add(job); _doneCount = _done.Count; }
            }
        }
    }
}

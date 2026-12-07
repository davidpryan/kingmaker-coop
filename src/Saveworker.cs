// Design stage 5 (docs/design/efficiency.md, change E): the pure-byte steps of a save handoff (reading the file whole,
// SHA-256, the zip directory, building or rebuilding the changed parts, writing the kept copy) run on one background
// thread instead of in the frame the save is ready. The main thread starts a job, keeps every decision and every call
// into the game, and picks the result up in a later Session.Update. Game-free: no game or Steam types here.
//
// One thread, jobs in the order they were started, so a later job never overtakes an earlier one that writes the same
// file. A job's work must not touch the session, the game or the log: it gets its inputs captured when it starts and
// returns a result object. A job that is dropped (the save was replaced, the session stopped) still runs to its end;
// its owner disposes what the result holds when it is done.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace KingmakerCoop
{
    public sealed class SaveWorker
    {
        public sealed class Job
        {
            internal Func<object> Work;
            volatile bool _done;
            /// <summary>The work's result (null until done, or when it threw).</summary>
            public object Result { get; internal set; }
            /// <summary>What the work threw, if anything.</summary>
            public Exception Error { get; internal set; }
            /// <summary>The work has finished (Result or Error is set). Read on the main thread.</summary>
            public bool Done { get { return _done; } internal set { _done = value; } }
            /// <summary>Milliseconds the work took on the worker.</summary>
            public double Ms { get; internal set; }
            /// <summary>Set by the owner: nobody waits for this result any more.</summary>
            public bool Dropped;
            public readonly string Name;
            internal Job(string name, Func<object> work) { Name = name; Work = work; }
        }

        /// <summary>Tests: run each job at once on the calling thread (same results, no thread).</summary>
        public bool Inline;

        readonly object _lock = new object();
        readonly Queue<Job> _todo = new Queue<Job>();
        Thread _thread;
        bool _stopping;

        /// <summary>Jobs started, and the longest one so far (ms), for the log.</summary>
        public int Started { get; private set; }
        public double LongestMs { get; private set; }

        public Job Start(string name, Func<object> work)
        {
            if (work == null) throw new ArgumentNullException("work");
            var job = new Job(name, work);
            Started++;
            if (Inline) { RunOne(job); NoteMs(job); return job; }
            lock (_lock)
            {
                _stopping = false;
                _todo.Enqueue(job);
                if (_thread == null)
                {
                    _thread = new Thread(Loop) { IsBackground = true, Name = "coop-save-worker" };
                    _thread.Start();
                }
                Monitor.Pulse(_lock);
            }
            return job;
        }

        /// <summary>Main thread: the job has finished; notes its time.</summary>
        public bool IsDone(Job job)
        {
            if (job == null || !job.Done) return false;
            NoteMs(job);
            return true;
        }

        void NoteMs(Job job) { if (job.Ms > LongestMs) LongestMs = job.Ms; }

        /// <summary>Jobs started but not finished (waiting or running).</summary>
        public int Pending { get { lock (_lock) return _todo.Count + (_running ? 1 : 0); } }
        bool _running;

        /// <summary>The thread ends after the jobs already started; a later Start makes a new one.</summary>
        public void Stop()
        {
            lock (_lock) { _stopping = true; Monitor.Pulse(_lock); }
        }

        /// <summary>Tests: wait until every started job is done (false after the timeout).</summary>
        public bool WaitIdle(int ms)
        {
            var sw = Stopwatch.StartNew();
            while (Pending > 0) { if (sw.ElapsedMilliseconds > ms) return false; Thread.Sleep(1); }
            return true;
        }

        void Loop()
        {
            while (true)
            {
                Job job;
                lock (_lock)
                {
                    while (_todo.Count == 0 && !_stopping) Monitor.Wait(_lock);
                    if (_todo.Count == 0) { _thread = null; return; }
                    job = _todo.Dequeue();
                    _running = true;
                }
                RunOne(job);
                lock (_lock) _running = false;
            }
        }

        static void RunOne(Job job)
        {
            var sw = Stopwatch.StartNew();
            try { job.Result = job.Work(); }
            catch (Exception ex) { job.Error = ex; }
            job.Work = null;
            job.Ms = sw.Elapsed.TotalMilliseconds;
            job.Done = true;   // last: the main thread reads Result and Error only after it sees this
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>Thread "logfile" (issue #153): the mod's log through one open writer. Game-free; files in a temp folder, no ports.</summary>
static class LogfileTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[logfile] " + what); if (!ok) failed++; }

    public static int Run() {
        string folder = TestTemp.New("logfile");
        try { Lines(folder); FlushRules(folder); Parts(folder); Failures(folder); Batch(); Cost(folder); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { try { Directory.Delete(folder, true); } catch (Exception) { } }
        Console.WriteLine(failed == 0 ? "LOGFILE PASSED" : "LOGFILE: " + failed + " FAILED");
        return failed;
    }

    /// <summary>What another program (or "Save my logs") sees in the file right now, while the writer holds it open.</summary>
    static string OnDisk(string path)
    {
        if (!File.Exists(path)) return "";
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var reader = new StreamReader(stream)) return reader.ReadToEnd();
    }
    /// <summary>Lines written through Write (#260: the UTC line at the top of a part is not one of them).</summary>
    static int LinesOnDisk(string path) { string[] parts = OnDisk(path).Split('\n'); return parts.Take(parts.Length - 1).Count(l => !IsZoneLine(l)); }
    static bool IsZoneLine(string l) { DateTime u; TimeSpan o; return Logfile.TryParseZoneLine(l, out u, out o); }

    static Logfile Quiet(string folder, string name, double[] clock)
    {
        var log = new Logfile(folder, name);
        log.Seconds = () => clock[0];
        for (int i = 0; i < Logfile.EagerLines; i++) log.Write("start line " + i);   // past the eager first lines
        return log;
    }

    static void Lines(string folder)
    {
        var log = new Logfile(Path.Combine(folder, "made"), "coop-a");
        log.Clock = () => new DateTime(2026, 11, 30, 7, 5, 9, 42);
        log.ZoneClock = () => new DateTimeOffset(2026, 11, 30, 7, 5, 9, 42, TimeSpan.FromHours(-6));
        Check(log.Write("Co-op: hello") && log.Write("") && log.Write(null) && log.Write("zwei Zeilen: äöü →"), "lines are written and the folder is made");
        string text = OnDisk(log.Path);
        string zone = "07:05:09.042 log part 1 opened 2026-11-30T13:05:09.042Z, local time UTC-06:00 (line times are local)" + Environment.NewLine;
        Check(text == zone + "07:05:09.042 Co-op: hello" + Environment.NewLine + "07:05:09.042 " + Environment.NewLine + "07:05:09.042 " + Environment.NewLine + "07:05:09.042 zwei Zeilen: äöü →" + Environment.NewLine,
            "#260: a new part starts with its UTC time and offset; each line is 'HH:mm:ss.fff text' as before, an empty or missing text gives an empty line, and the first lines of a process are on disk at once");
        byte[] raw; using (var s = new FileStream(log.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { raw = new byte[3]; s.Read(raw, 0, 3); }
        Check(raw[0] == (byte)'0' && Path.GetFileName(log.Path) == "coop-a.log", "the file is UTF-8 without a byte order mark and the first part keeps the plain name");
        log.Close();
        log.Write("after close");
        Check(LinesOnDisk(log.Path) == 5 && OnDisk(log.Path).EndsWith("after close" + Environment.NewLine) && OnDisk(log.Path).Split('\n').Count(IsZoneLine) == 1, "after Close the next line opens the same file again and appends (no second UTC line)");
        log.Close();
        DateTime utc; TimeSpan off;
        Check(Logfile.TryParseZoneLine(zone.TrimEnd(), out utc, out off) && utc == new DateTime(2026, 11, 30, 13, 5, 9, 42) && utc.Kind == DateTimeKind.Utc && off == TimeSpan.FromHours(-6)
            && Logfile.TryParseZoneLine(Logfile.ZoneLine(new DateTimeOffset(2026, 3, 1, 23, 59, 0, TimeSpan.FromMinutes(330)), 3), out utc, out off) && utc == new DateTime(2026, 3, 1, 18, 29, 0) && off == TimeSpan.FromMinutes(330)
            && !Logfile.TryParseZoneLine("07:05:09.042 Co-op: hello", out utc, out off) && !Logfile.TryParseZoneLine(null, out utc, out off),
            "#260: the UTC line parses back to the UTC moment and the offset (also +05:30), and no other line does");
    }

    static void FlushRules(string folder)
    {
        var clock = new[] { 100.0 };
        Logfile log = Quiet(folder, "coop-b", clock);
        int start = Logfile.EagerLines;
        Check(LinesOnDisk(log.Path) == start && log.Flushes == start, "the first " + start + " lines are each flushed at once");

        clock[0] = 100.2; log.Write("quiet 1"); log.Write("quiet 2");
        Check(LinesOnDisk(log.Path) == start, "ordinary lines inside the same second wait in the buffer");
        log.Tick();
        Check(LinesOnDisk(log.Path) == start, "a tick before the second is over does not flush");
        clock[0] = 101.1; log.Tick();
        Check(LinesOnDisk(log.Path) == start + 2, "a tick after a second flushes: a crash loses at most a second");
        int flushes = log.Flushes; log.Tick(); log.Tick(); log.Flush();
        Check(log.Flushes == flushes, "ticks and Flush with nothing waiting do nothing");

        clock[0] = 105; log.Write("alone after a quiet time");
        Check(LinesOnDisk(log.Path) == start + 3, "a line written when the last flush is older than a second is on disk at once (no tick needed)");

        clock[0] = 105.1; log.Write("quiet 3");
        log.Write("Co-op: vendor stock watcher failed: something");
        Check(LinesOnDisk(log.Path) == start + 5, "a line that reads like a failure is flushed at once, with what waited before it");
        foreach (string urgent in new[] { "Update failed: System.NullReferenceException", "Unhandled Exception in tick", "Warning: the host runs another build", "an error came back", "Could not read keep-coop-saves.txt", "BOT FAIL step 3" })
        {
            log.Write("quiet"); int before = LinesOnDisk(log.Path); log.Write(urgent);
            if (LinesOnDisk(log.Path) != before + 2) Check(false, "urgent line not flushed: " + urgent);
        }
        Check(Logfile.Urgent("x FAILED y") && Logfile.Urgent("warned") && !Logfile.Urgent("Last 5s: non-party orders run=3") && !Logfile.Urgent(null) && !Logfile.Urgent("In game: area 'x', paused=False"),
            "warnings, errors, exceptions and failures count as urgent in any letter case; ordinary lines do not");

        log.Write("quiet 4");
        int n = LinesOnDisk(log.Path);
        log.Flush();
        Check(LinesOnDisk(log.Path) == n + 1, "Flush (quit, unload, Save my logs) puts everything on disk");

        log.Eager = true; clock[0] += 0.01; log.Write("closing 1"); log.Write("closing 2");
        Check(LinesOnDisk(log.Path) == n + 3, "while the game is closing every line is flushed at once");
        log.Close();
        Check(LinesOnDisk(log.Path) == log.Lines, "nothing was lost: " + log.Lines + " lines written, as many in the file");
    }

    static void Parts(string folder)
    {
        string dir = Path.Combine(folder, "parts");
        var clock = new[] { 0.0 };
        var log = new Logfile(dir, "coop-c");
        log.Seconds = () => clock[0];
        log.CapBytes = 2000;
        string line = new string('x', 87);   // 13 + 87 + line end = about 101 bytes
        for (int i = 0; i < 30; i++) log.Write(line + i.ToString("00"));
        Check(log.Part == 2 && File.Exists(Logfile.PartPath(dir, "coop-c", 1)) && Path.GetFileName(log.Path) == "coop-c-2.log", "past the cap the part is closed and '-2' is started");
        Check(OnDisk(log.Path).Split('\n').Count(IsZoneLine) == 1 && OnDisk(log.Path).Contains(" log part 2 opened "), "#260: the new part starts with its own UTC line");
        long first = new FileInfo(Logfile.PartPath(dir, "coop-c", 1)).Length;
        Check(first >= 2000 && first < 2000 + 110, "a part ends with the line that passed the cap (" + first + " bytes for a cap of 2000)");
        for (int i = 30; i < 130; i++) log.Write(line + i.ToString("000"));
        log.Close();
        string[] files = Directory.GetFiles(dir, "coop-*.log").Select(Path.GetFileName).OrderBy(f => f, StringComparer.Ordinal).ToArray();
        Check(files.Length == Logfile.KeepParts && files.Contains("coop-c.log") && files.Contains("coop-c-" + log.Part + ".log") && files.Contains("coop-c-" + (log.Part - 1) + ".log") && log.Part >= 5,
            "at most " + Logfile.KeepParts + " parts stay: the first (how the session began) and the two newest (" + string.Join(", ", files) + "; " + log.PartsDeleted + " deleted)");
        Check(OnDisk(Logfile.PartPath(dir, "coop-c", 1)).Contains(line + "00") && OnDisk(log.Path).Contains(line + "129"), "the first and the last line are both still there");
        Check(Logfile.DefaultCapBytes == 20L * 1024 * 1024 && new Logfile(dir, "x").CapBytes == Logfile.DefaultCapBytes, "the cap is 20 MB unless a test changes it");

        // An existing file (Close and reopen, or the same name again) counts with its size.
        var again = new Logfile(dir, "coop-c-" + log.Part); again.CapBytes = 2000;
        again.Seconds = () => clock[0];
        long had = new FileInfo(log.Path).Length;
        for (int i = 0; i < 25; i++) again.Write(line);
        again.Close();
        Check(again.Part >= 2 && new FileInfo(log.Path).Length < 2000 + 110 && new FileInfo(log.Path).Length > had, "a file opened again counts the bytes it already has towards the cap (part " + again.Part + ", " + new FileInfo(log.Path).Length + " bytes, had " + had + ")");
    }

    static void Failures(string folder)
    {
        string dir = Path.Combine(folder, "fail");
        // The open writer cannot be made: line by line, as before #153.
        var log = new Logfile(dir, "coop-d");
        log.Open = path => { throw new IOException("locked for the test"); };
        Check(log.Write("one") && log.Write("two") && log.Plain && !log.Dead && LinesOnDisk(log.Path) == 2, "when the open writer fails, lines are appended one by one as before (" + log.Describe() + ")");

        // The writer breaks later: what was flushed stays, later lines are appended.
        var clock = new[] { 0.0 };
        var broken = new Logfile(dir, "coop-e");
        broken.Seconds = () => clock[0];
        BreakingStream stream = null;
        broken.Open = path => stream = new BreakingStream(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete));
        broken.Write("before");
        stream.Broken = true;
        bool ok = broken.Write("Co-op: something failed: now");
        Check(ok && broken.Plain && !broken.Dead && OnDisk(broken.Path).Contains("before") && OnDisk(broken.Path).Contains("something failed: now"), "a writer that breaks on a flush is dropped and the line is still written");
        Check(broken.Write("after") && LinesOnDisk(broken.Path) == 3, "and later lines keep coming");

        // A flush from the tick fails: no exception leaves the log.
        var tick = new Logfile(dir, "coop-f");
        tick.Seconds = () => clock[0];
        tick.Open = path => stream = new BreakingStream(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete));
        for (int i = 0; i < Logfile.EagerLines; i++) tick.Write("start");
        tick.Write("waits"); stream.Broken = true; clock[0] = 5;
        bool threw = false;
        try { tick.Tick(); tick.Flush(); tick.Close(); } catch (Exception) { threw = true; }
        Check(!threw && tick.Plain && tick.Write("goes on"), "a flush that fails in the tick throws nothing and the log goes on line by line");

        // Nothing can be written at all: dead, and Write says so (GameBridge then clears LogFolder, as before).
        string blocker = Path.Combine(folder, "a-file");
        File.WriteAllText(blocker, "x");
        var dead = new Logfile(Path.Combine(blocker, "logs"), "coop-g");
        threw = false; bool wrote = true;
        try { wrote = dead.Write("nowhere"); dead.Tick(); dead.Flush(); dead.Close(); } catch (Exception) { threw = true; }
        Check(!threw && !wrote && dead.Dead && !dead.Write("again"), "a folder that cannot be made: Write returns false, nothing throws (" + dead.Describe() + ")");
    }

    static void Batch()
    {
        Check(LogBatch.Line("Story flags copied from host", null) == null && LogBatch.Line("x", new List<string>()) == null, "no line for an empty batch");
        Check(LogBatch.Line("Story flags copied from host", new List<string> { "A=1 (was 0)" }) == "Story flags copied from host: 1 (A=1 (was 0))", "one flag: one line that names it");
        var many = new List<string>(); for (int i = 0; i < 37; i++) many.Add("F" + i + "=" + i);
        string line = LogBatch.Line("Story flags copied from host", many);
        Check(line == "Story flags copied from host: 37 (first: F0=0, F1=1, F2=2, F3=3, F4=4, F5=5, F6=6, F7=7, ...)", "37 flags: one line with the count and the first " + LogBatch.NamedMax + " (" + line.Length + " characters)");
        many.RemoveRange(8, 29);
        Check(LogBatch.Line("Story flags cleared to match host", many).EndsWith("F7=7)") && !LogBatch.Line("x", many).Contains("first"), "exactly " + LogBatch.NamedMax + " are all named");
    }

    /// <summary>Not a check of speed (machines differ): prints what the two ways cost here, and checks only that the open writer allocates less.</summary>
    static void Cost(string folder)
    {
        string dir = Path.Combine(folder, "cost");
        Directory.CreateDirectory(dir);
        const int N = 3000;
        string text = new string('y', 80);
        string plain = Path.Combine(dir, "plain.log");
        GC.Collect();
        int g0 = GC.CollectionCount(0); var w = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < N; i++) File.AppendAllText(plain, DateTime.Now.ToString("HH:mm:ss.fff") + " " + text + Environment.NewLine);
        double oldUs = w.Elapsed.TotalMilliseconds * 1000 / N; int oldGc = GC.CollectionCount(0) - g0;
        var log = new Logfile(dir, "open");
        for (int i = 0; i < Logfile.EagerLines; i++) log.Write(text);
        GC.Collect();
        g0 = GC.CollectionCount(0); w = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < N; i++) log.Write(text);
        log.Flush();
        double newUs = w.Elapsed.TotalMilliseconds * 1000 / N; int newGc = GC.CollectionCount(0) - g0;
        log.Close();
        Console.WriteLine("      #153 here: open-append-close " + oldUs.ToString("0.0") + " us/line, " + oldGc + " collection(s) for " + N + " lines; one open writer " + newUs.ToString("0.0") + " us/line, " + newGc + " collection(s)");
        long zoneBytes = OnDisk(log.Path).Split('\n').Where(IsZoneLine).Sum(l => (long)l.Length + 1);
        Check(new FileInfo(log.Path).Length - zoneBytes == (long)(N + Logfile.EagerLines) * (13 + 80 + Environment.NewLine.Length) && newGc <= oldGc, "the open writer wrote every line and caused no more collections than the old way");
    }

    /// <summary>A file stream that starts to throw on demand (a disk that fills up, a file taken away).</summary>
    sealed class BreakingStream : Stream
    {
        readonly Stream _inner; public bool Broken;
        public BreakingStream(Stream inner) { _inner = inner; }
        public override bool CanRead { get { return false; } }
        public override bool CanSeek { get { return _inner.CanSeek; } }
        public override bool CanWrite { get { return true; } }
        public override long Length { get { return _inner.Length; } }
        public override long Position { get { return _inner.Position; } set { _inner.Position = value; } }
        public override void Flush() { if (Broken) throw new IOException("broken for the test"); _inner.Flush(); }
        public override int Read(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin) { return _inner.Seek(offset, origin); }
        public override void SetLength(long value) { _inner.SetLength(value); }
        public override void Write(byte[] buffer, int offset, int count) { if (Broken) throw new IOException("broken for the test"); _inner.Write(buffer, offset, count); }
        protected override void Dispose(bool disposing) { if (disposing) _inner.Dispose(); base.Dispose(disposing); }
    }
}

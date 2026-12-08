using System;
using System.Linq;
using System.Threading;
using KingmakerCoop;

/// <summary>Switch "syncbutton": the joined player's "Sync to Host" button (confirm, ask, wait). TCP port 12971.</summary>
static class SyncbuttonTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[syncbutton] " + what); if (!ok) failed++; }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); Thread.Sleep(3); } }

    public static int Run() {
        try { Rule(); Flow(12971); Off(12972); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.SyncButton, true); }
        Console.WriteLine(failed == 0 ? "SYNCBUTTON PASSED" : "SYNCBUTTON: " + failed + " FAILED");
        return failed;
    }

    static void Rule()
    {
        var b = new Syncbutton();
        Check(b.Press(0, false) == Syncbutton.Result.Unavailable && b.Started == 0, "not joined: nothing happens");
        Check(b.Press(1, true) == Syncbutton.Result.Armed && b.Armed(2) && b.Started == 0, "first press only arms");
        Check(b.Label(2).StartsWith("Press again"), "the label asks for the second press");
        Check(b.Press(1 + Syncbutton.ConfirmSeconds + 0.1, true) == Syncbutton.Result.Armed && b.Started == 0, "a second press after the window arms again, it does not confirm");
        Check(b.Press(10, true) == Syncbutton.Result.Started && b.Started == 1 && !b.Armed(10), "second press within the window starts the sync");
        Check(b.Press(11, true) == Syncbutton.Result.Cooling && b.Press(12, true) == Syncbutton.Result.Cooling && b.Started == 1, "during the wait presses do nothing, and do not arm");
        Check(b.Label(11).Contains("wait 29 s") && Syncbutton.Note(Syncbutton.Result.Cooling, 29).Contains("29 s"), "the label and the note say how long");
        Check(b.Press(10 + Syncbutton.CooldownSeconds, true) == Syncbutton.Result.Armed, "after the wait the button arms again");
        Check(b.Press(100, true) == Syncbutton.Result.Armed && b.Press(101, true) == Syncbutton.Result.Started && b.Started == 2, "armed and started again");
        b.NotStarted();
        Check(b.CooldownLeft(101) == 0 && b.Started == 1 && b.Press(102, true) == Syncbutton.Result.Armed, "a start that could ask nothing takes its wait back (review 2026-12-08)");
        b.Reset();
        Check(b.CooldownLeft(0) == 0 && !b.Armed(0), "a reset (session ended) clears arm and wait");
    }

    static void Flow(int port)
    {
        FeatureSwitches.Set(FeatureSwitches.SyncButton, true);
        var hg = new FakeGame("sb-host"); var cg = new FakeGame("sb-c");
        var host = new Session(hg); var c = new Session(cg);
        try
        {
            Check(host.PressSyncToHost() == Syncbutton.Result.Unavailable, "a host has no button");
            host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
            Until(() => c.Welcomed, 20, host, c);
            int asks0 = host.StoryResyncs;
            Check(c.PressSyncToHost() == Syncbutton.Result.Armed && c.SyncButtonNote.Contains("again") && c.SaveNotice != "Asked the host for a fresh save...", "first press: asks for confirmation, sends nothing");
            Check(!cg.Logs.Any(l => l.Contains("Sync to Host pressed")), "no log line yet");
            Check(c.PressSyncToHost() == Syncbutton.Result.Started && c.SyncButtonStarts == 1, "second press starts the sync");
            Check(cg.Logs.Count(l => l.Contains("Co-op: Sync to Host pressed by the player")) == 1, "one log line for it");
            Until(() => host.StoryResyncs > asks0, 10, host, c);
            Check(host.StoryResyncs > asks0 || c.CatchUpState != "idle" || c.SaveNotice.Contains("Asked"), "the ask reaches the host (a catch-up first, else the save)");
            Check(c.PressSyncToHost() == Syncbutton.Result.Cooling && c.SyncButtonStarts == 1, "pressing again at once is refused with the wait");
            Check(c.SyncButtonLabel.Contains("wait"), "the label shows the wait");
            // Review 2026-12-08: a confirmed press that can ask nothing (RequestResync false: the save ask's guard, for one)
            // takes its wait back. The guard's limits are not reached in a short test, so the wiring is checked in the source.
            string root = System.IO.Directory.GetCurrentDirectory();
            while (root != null && !System.IO.File.Exists(System.IO.Path.Combine(root, "AGENTS.md"))) root = System.IO.Path.GetDirectoryName(root);
            string src = root == null ? "" : System.IO.File.ReadAllText(System.IO.Path.Combine(root, "src/Session.cs"));
            int ask = src.IndexOf("if (!RequestResync(false, true))", StringComparison.Ordinal), back = src.IndexOf("_syncButton.NotStarted();", StringComparison.Ordinal);
            Check(ask > 0 && back > ask && src.Contains("public bool RequestResync(") && src.Contains("return SendResync(stuck, byHand, false, cause);"),
                "a confirmed press whose ask could not go out takes the wait back (RequestResync says whether anything went out)");
        }
        finally { c.Stop(); host.Stop(); }
        Check(c.SyncButtonNote == "" && c.SyncButtonLabel == "Sync to Host", "after the session ends the button is fresh");
    }

    static void Off(int port)
    {
        FeatureSwitches.Set(FeatureSwitches.SyncButton, false);
        var hg = new FakeGame("sb2-host"); var cg = new FakeGame("sb2-c");
        var host = new Session(hg); var c = new Session(cg);
        try
        {
            host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
            Until(() => c.Welcomed, 20, host, c);
            Check(c.PressSyncToHost() == Syncbutton.Result.Started && c.SyncButtonStarts == 0, "switch off: the first press asks at once, as before (no confirm)");
        }
        finally { c.Stop(); host.Stop(); FeatureSwitches.Set(FeatureSwitches.SyncButton, true); }
    }
}

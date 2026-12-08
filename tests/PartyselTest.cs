// Risk S9 (switch "partysel"): a story's party screen opens only where the host picks; the host's party, marked as
// from a story screen, is what every joined copy ends with (src/Partysel.cs). No sockets.
using System;
using System.Collections.Generic;
using KingmakerCoop;

static class PartyselTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[partysel] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        Check(Partysel.SkipHere(true, true) && !Partysel.SkipHere(true, false) && !Partysel.SkipHere(false, true) && !Partysel.SkipHere(false, false),
            "only a welcomed joined copy with the switch on skips a story's party screen (the host and an offline game open it)");

        // Host: a story screen confirmed -> the next done says so, once; a screen the player opened (capital, world map) does not.
        var host = new Partysel();
        host.HostStoryScreen();
        host.HostConfirmed();
        host.ScreenClosed();
        Dictionary<string, string> done = host.MarkDone(Partyask.MakeDone(new[] { "a", "b" }));
        Check(done.ContainsKey(Partysel.FinishField) && done[Partysel.FinishField] == "1" && done["party"] == "a,b", "the host's done after a story screen carries the finish mark and the whole party");
        Check(host.MarkDone(Partyask.MakeDone(new[] { "a" }))[Partysel.FinishField] == "0", "the mark goes on one done only (the next says 0)");
        Check(!host.MarkDone(Partyask.MakeDone(new[] { "a" }), false).ContainsKey(Partysel.FinishField), "a host with the switch off sends no field");
        host.HostConfirmed();   // the player's own party screen, no story action before it
        Check(host.MarkDone(Partyask.MakeDone(new[] { "a" }))[Partysel.FinishField] == "0", "a party screen the story did not open sends finish=0");
        host.HostStoryScreen();
        host.ScreenClosed();    // closed without a pick
        host.HostConfirmed();
        Check(host.MarkDone(null)[Partysel.FinishField] == "0", "a story screen closed without a pick leaves no mark for a later change");
        Check(host.HostStory == 2, "the host counts its story screens");

        // Joined copy: skipped, then the host's done comes.
        var joined = new Partysel();
        joined.Skip(100);
        Check(joined.Waiting(100) && joined.Waiting(100 + Partysel.WaitSeconds - 1), "a joined copy that skipped the screen waits for the host's party");
        Check(joined.OnDone(new Dictionary<string, string> { { "party", "a" } }, 200), "an unmarked done while waiting still runs the screen's finish here (an older host)");
        Check(!joined.Waiting(201) && joined.Finished == 1 && joined.Skipped == 1, "the wait ends with the done");
        Check(!joined.OnDone(new Dictionary<string, string> { { "party", "a" } }, 300), "a later unmarked done (the host's own party screen) runs no finish");
        Check(joined.OnDone(new Dictionary<string, string> { { "party", "a" }, { Partysel.FinishField, "1" } }, 400),
            "a marked done runs the finish even where the story list never ran (a list that ran on the host only)");

        // Review 3rd pass M (688): the host closed its story screen without a pick, then recruits within the wait; its
        // done says finish=0, so the waiting joined copy brings nobody into play (the host's party stays out there).
        var waiting = new Partysel();
        waiting.Skip(0);
        Check(!waiting.OnDone(new Dictionary<string, string> { { "party", "a" }, { Partysel.FinishField, "0" } }, 30) && !waiting.Waiting(31) && waiting.Finished == 0,
            "a done the host says is not from its story screen ends the wait without the finish");

        // Joined copy: the host closed its screen without a pick (or partyask is off): the wait runs out once.
        var lone = new Partysel();
        lone.Skip(0);
        Check(!lone.Expire(Partysel.WaitSeconds - 1) && lone.Expire(Partysel.WaitSeconds + 1) && !lone.Expire(Partysel.WaitSeconds + 2) && lone.Expired == 1,
            "an unanswered wait ends once, after the wait");
        Check(!lone.OnDone(new Dictionary<string, string>(), Partysel.WaitSeconds + 3), "after it ran out an unmarked done runs no finish");

        // N players: each joined copy keeps its own wait; the host's one done (to every copy) ends each.
        var j2 = new Partysel(); var j3 = new Partysel(); var j4 = new Partysel();
        j2.Skip(0); j3.Skip(0);   // the fourth copy's list did not run (it was loading)
        var marked = new Dictionary<string, string> { { "party", "a" }, { Partysel.FinishField, "1" } };
        Check(j2.OnDone(marked, 10) && j3.OnDone(marked, 10) && j4.OnDone(marked, 10), "with four players every joined copy runs the finish from the host's one marked done");

        // The bot's report.
        var r = new Partysel();
        int[] mark = r.Mark();
        Check(r.Report(new[] { "skipped" }, mark, 0, false).StartsWith("fail:"), "report: skipped is unmet before a skip: " + r.Report(new[] { "skipped" }, mark, 0, false));
        r.Skip(0);
        Check(r.Report(new[] { "skipped", "waiting", "closed" }, mark, 1, false).StartsWith("ok:"), "report: a skip and the wait are seen: " + r.Report(new[] { "skipped", "waiting", "closed" }, mark, 1, false));
        Check(r.Report(new[] { "closed" }, mark, 1, true).StartsWith("fail:"), "report: an open screen fails 'closed'");
        Check(r.Report(new[] { "bogus" }, mark, 1, false).Contains("unknown word bogus"), "report: an unknown word fails and is named");
        r.OnDone(marked, 2);
        Check(r.Report(new[] { "finished", "not-waiting" }, r.Mark(), 3, false).StartsWith("fail:") && r.Report(new[] { "finished", "not-waiting" }, mark, 3, false).StartsWith("ok:"),
            "report: counts are since the mark");

        Check(FeatureSwitches.Find(FeatureSwitches.PartySel) != null && FeatureSwitches.On(FeatureSwitches.PartySel), "the switch partysel exists and is on by default");
        return failed;
    }
}

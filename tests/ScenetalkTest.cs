using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Switch "scenetalk": a joined copy's cutscene conversation the host started and ended before it got there. Fake guids and times.</summary>
static class ScenetalkTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[scenetalk] " + what); if (!ok) failed++; }

    public static int Run() {
        failed = 0;
        try { EndedBefore(); EndedAfter(); StartStillQueued(); NormalOrder(); OpenHere(); OldEnd(); NewConversationEndsLast(); Forgotten(); PerCopy(); Bot(); Switch(); CutsceneBehind(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "SCENETALK PASSED" : "SCENETALK: " + failed + " FAILED");
        return failed;
    }

    const string G = "dlg-welcome", H = "dlg-other";
    static readonly Func<string, bool> NoneQueued = g => false;

    // The rushlight run: the host's start and end arrived, then this copy's cutscene asked for it.
    static void EndedBefore() {
        var t = new SceneTalk();
        t.HostStarted(G, 10); t.HostEnded(18);
        t.LocalAsked(G, "Welcome", 25);
        Check(!t.MayStartInCutscene("nobody-asked"), "a start nobody here asked for still waits for the cutscene (old behaviour)");
        var due = t.Due(NoneQueued, "", 25.1);
        Check(due.Count == 1 && due[0].Guid == G && due[0].Why.Contains("already ended"), "ended before the ask: released at once, saying so (" + Say(due) + ")");
        Check(t.WaitingCount == 0 && t.Released == 1, "nothing waits after the release");
        Check(t.Due(NoneQueued, "", 30).Count == 0, "released only once");
    }

    // The ask came first; the host's end arrives later without its start having been played here (dropped as out of step).
    static void EndedAfter() {
        var t = new SceneTalk();
        t.LocalAsked(G, "Welcome", 5);
        Check(t.Due(NoneQueued, "", 6).Count == 0, "asked, host not started: waits");
        t.HostStarted(G, 7);
        Check(t.Due(NoneQueued, "", 8).Count == 0, "host in it: waits");
        t.HostEnded(40);
        var due = t.Due(NoneQueued, "", 40.2);
        Check(due.Count == 1 && due[0].Why.Contains("without it starting here"), "host's end after the ask, never started here: released (" + Say(due) + ")");
    }

    // The start (and end) are still queued here: they will be played; the start may run inside the cutscene.
    static void StartStillQueued() {
        var t = new SceneTalk();
        t.HostStarted(G, 10); t.HostEnded(12);
        t.LocalAsked(G, "Welcome", 13);
        Check(t.Due(g => g == G, "", 13.1).Count == 0, "a queued host start for it: not released (the conversation will be played)");
        Check(t.MayStartInCutscene(G) && t.StartsInCutscene == 1, "the host's start may run while the cutscene that asked is on screen");
        t.StartedHere(G);
        Check(t.WaitingCount == 0 && t.Due(NoneQueued, "", 14).Count == 0, "once started here, its own end finishes the command: nothing to release");
        Check(!t.MayStartInCutscene(G), "after that, no more starts in a cutscene for it");
    }

    // q886 rerun (PC 2026-12-09, load-varnhold-save): this copy's cutscene was 19 s behind; the host's start arrived first
    // and was dropped after 25 s; the cutscene asked 7 s later. The start must go on waiting while the host is still in it.
    static void CutsceneBehind() {
        var t = new SceneTalk();
        t.HostStarted(G, 0);
        Check(!t.MayStartInCutscene(G), "not asked here yet: the start may not run inside the cutscene");
        Check(t.KeepWaitingInCutscene(G, 25.1) && t.LongWaits == 1, "past the usual 25 s, the host's conversation still open: keep waiting");
        Check(t.KeepWaitingInCutscene(G, 30) && t.LongWaits == 1, "a long wait is counted once per playing");
        t.LocalAsked(G, "Welcome", 32);
        Check(t.MayStartInCutscene(G), "the cutscene got there and asked: the host's start runs inside it");
        Check(!t.KeepWaitingInCutscene(G, SceneTalk.CutsceneStartPatience + 1), "past the long patience: give up (out of step, as before)");
        Check(!t.KeepWaitingInCutscene(H, 26), "another conversation than the host's open one: no long wait");
        var u = new SceneTalk();
        u.HostStarted(G, 0); u.HostEnded(20);
        Check(!u.KeepWaitingInCutscene(G, 26), "the host has ended it: no long wait (Due releases the ask instead)");
        u.HostStarted(G, 60);
        Check(u.KeepWaitingInCutscene(G, 26) && u.LongWaits == 1, "a new playing of it waits again");
        Check(u.BotAnswer(null, true, true).Contains("long waits 1"), "the bot answer counts long waits");
    }

    // The ordinary order: ask, then the host's start is played here, then its end.
    static void NormalOrder() {
        var t = new SceneTalk();
        t.LocalAsked(G, "Welcome", 1);
        t.HostStarted(G, 2);
        t.StartedHere(G);
        t.HostEnded(9);
        Check(t.Due(NoneQueued, "", 9.5).Count == 0 && t.Released == 0, "played here in the normal order: nothing released");
    }

    static void OpenHere() {
        var t = new SceneTalk();
        t.LocalAsked(G, "Welcome", 1);
        t.HostStarted(G, 2); t.HostEnded(3);
        Check(t.Due(NoneQueued, G, 3.5).Count == 0, "open here: its own end finishes the command");
        Check(t.Due(NoneQueued, "", 4).Count == 1, "closed here afterwards: released");
    }

    // An end from a playing of the conversation long ago does not count.
    static void OldEnd() {
        var t = new SceneTalk();
        t.HostStarted(G, 0); t.HostEnded(10);
        t.LocalAsked(G, "Welcome", 10 + SceneTalk.OverSeconds + 5);
        Check(t.Due(NoneQueued, "", 10 + SceneTalk.OverSeconds + 6).Count == 0, "an end older than " + SceneTalk.OverSeconds + " s is a different playing: waits");
        Check(!t.HostOver(G, 10 + SceneTalk.OverSeconds + 6), "HostOver false for the old end");
        var u = new SceneTalk();
        u.HostStarted(G, 0); u.HostEnded(1);
        u.HostStarted(G, 50);
        u.LocalAsked(G, "Welcome", 51);
        Check(u.Due(NoneQueued, "", 52).Count == 0, "the host started it again: not over any more, waits");
    }

    // The host moves straight on to another conversation: the first is over there (dialog.end names none).
    static void NewConversationEndsLast() {
        var t = new SceneTalk();
        t.HostStarted(G, 1);
        t.HostStarted(H, 2);
        t.LocalAsked(G, "Welcome", 3);
        Check(t.HostOver(G, 3) && !t.HostOver(H, 3), "a new host start marks the previous conversation over");
        Check(t.Due(NoneQueued, "", 3.1).Count == 1, "so a cutscene waiting on the first goes on");
        t.LocalAsked(H, "Other", 4);
        t.HostEnded(6);
        var due = t.Due(NoneQueued, "", 6.1);
        Check(due.Count == 1 && due[0].Guid == H, "dialog.end ends the conversation the host began last (" + Say(due) + ")");
        t.HostEnded(7);   // a second end with nothing open changes nothing
        Check(t.Due(NoneQueued, "", 7.1).Count == 0, "an end with nothing open is ignored");
    }

    static void Forgotten() {
        var t = new SceneTalk();
        t.LocalAsked(G, "Welcome", 0);
        Check(t.Due(NoneQueued, "", SceneTalk.AskSeconds - 1).Count == 0 && t.WaitingCount == 1, "an ask with no word from the host waits");
        t.Due(NoneQueued, "", SceneTalk.AskSeconds + 1);
        var said = t.TakeSaid();
        Check(t.WaitingCount == 0 && t.Forgotten == 1 && said.Count == 1 && said[0].Contains("never started or ended"), "after " + SceneTalk.AskSeconds + " s it is forgotten and logged (" + string.Join(" | ", said) + ")");
        Check(t.TakeSaid().Count == 0, "said once");
    }

    // A table of four: each joined copy keeps its own state from the same host messages; one that is behind is released,
    // one that played the conversation is not.
    static void PerCopy() {
        var copies = Enumerable.Range(0, 3).Select(i => new SceneTalk()).ToList();
        foreach (var c in copies) { c.HostStarted(G, 10); }
        copies[0].LocalAsked(G, "Welcome", 9); copies[0].StartedHere(G);   // in step: played it
        foreach (var c in copies) { c.HostEnded(15); }
        copies[1].LocalAsked(G, "Welcome", 30);   // loading: got there after the end
        copies[2].LocalAsked(G, "Welcome", 31);
        int[] released = copies.Select(c => c.Due(NoneQueued, "", 32).Count).ToArray();
        Check(released[0] == 0 && released[1] == 1 && released[2] == 1, "per copy: the in-step copy releases nothing, both late copies go on (" + string.Join(",", released) + ")");
    }

    static void Bot() {
        var t = new SceneTalk();
        Check(t.BotAnswer("released", true, true).StartsWith("fail:"), "released fails before anything happened");
        Check(t.BotAnswer("released", true, false).StartsWith("skip:"), "host: skip");
        Check(t.BotAnswer("released", false, true).StartsWith("skip:"), "switch off: skip");
        t.LocalAsked(G, "Welcome", 1);
        Check(t.BotAnswer("settled", true, true).StartsWith("fail:"), "settled fails while an ask waits");
        t.HostStarted(G, 2); t.HostEnded(3); t.Due(NoneQueued, "", 4);
        Check(t.BotAnswer("released", true, true).StartsWith("ok:") && t.BotAnswer("settled", true, true).StartsWith("ok:"), "released and settled pass after a release");
        Check(t.BotAnswer("reset", true, true).StartsWith("ok:") && t.Released == 0 && t.BotAnswer("released", true, true).StartsWith("fail:"), "reset clears the counters");
        Check(t.BotAnswer("", true, true).StartsWith("ok: scene talk on"), "no word: the counters");
        Check(t.BotAnswer("bogus", true, true).StartsWith("fail:"), "an unknown word fails");
    }

    static void Switch() {
        var f = FeatureSwitches.All.Concat(FeatureSwitches.OptIn).FirstOrDefault(x => x.Name == FeatureSwitches.SceneTalk);
        Check(f != null && f.On, "switch scenetalk exists and is on by default");
    }

    static string Say(List<SceneTalk.Release> due) { return string.Join(" | ", due.Select(d => d.Name + ": " + d.Why)); }
}

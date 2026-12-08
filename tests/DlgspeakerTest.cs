// Thread "dlgspeaker" (docs/design/N-PLAYER.md section 5.1, the owner's decision D1): the player who starts a
// conversation picks the answers; the others suggest. Game-free: the rule in src/Dlgspeaker.cs.
using System;
using System.Collections.Generic;
using KingmakerCoop;

static class DlgspeakerTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[dlgspeaker] " + what); if (!ok) failed++; }

    const int H = Session.HostId, Ann = 2, Bo = 3, Cy = 4;

    public static int Run()
    {
        failed = 0;
        try { Speaker(); Chain(); Answers(); Suggestions(); Handing(); Away(); StandIn(); View(); Lines(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "DLGSPEAKER PASSED" : "DLGSPEAKER " + failed + " FAILED");
        return failed;
    }

    static void Speaker()
    {
        Check(DialogSpeaker.SpeakerFor(Ann, H) == Ann, "speaker: the controller of the party member who started it");
        Check(DialogSpeaker.SpeakerFor(-1, H) == H, "speaker: no party initiator (book event, script, map object): the host");
        Check(DialogSpeaker.SpeakerFor(H, H) == H, "speaker: the host's own character: the host");
        var d = new DialogSpeaker();
        Check(!d.Open && d.Speaker == -1, "closed at first");
        Check(d.Begin("dlg-1", Bo, H) == Bo && d.Open && d.Dialog == "dlg-1" && d.LastWhy == DialogSpeaker.WhyStarted, "begin: Bo started it");
        d.End();
        Check(!d.Open && d.Dialog == "", "end: closed");
    }

    static void Chain()
    {
        var d = new DialogSpeaker();
        d.Begin("a", Ann, H, 10);
        d.End(20);
        Check(d.Begin("b", -1, H, 21) == Ann && d.LastWhy == DialogSpeaker.WhyChained, "chain: a script's next conversation 1 s later keeps Ann");
        d.End(30);
        Check(d.Begin("c", -1, H, 30 + DialogSpeaker.ChainSeconds + 0.5) == H, "chain: later than " + DialogSpeaker.ChainSeconds + " s it is the host's");
        d.End(40);
        Check(d.Begin("d", Bo, H, 41) == Bo, "chain: a party initiator always wins");
        d.End(50);
        Check(d.Begin("e", -1, H, 50.5, p => p != Bo) == H, "chain: not to a speaker who is no longer present");
        d.End();
        Check(d.Begin("f", -1, H, 0) == H, "chain: after a session end nothing is kept");
    }

    static void Answers()
    {
        var d = new DialogSpeaker();
        Check(d.Ask(Bo, false) == DialogSpeaker.Verdict.Run, "no conversation known: anyone's click runs (the rule only acts inside one it announced)");
        d.Begin("dlg", Ann, H);
        Check(d.Ask(Ann, false) == DialogSpeaker.Verdict.Run, "the speaker's answer runs");
        Check(d.Ask(Bo, false) == DialogSpeaker.Verdict.Suggest, "another player's real answer is a suggestion");
        Check(d.Ask(H, false) == DialogSpeaker.Verdict.Suggest, "the host's real answer is a suggestion too when Ann speaks");
        Check(d.Ask(Bo, true) == DialogSpeaker.Verdict.Run && d.Ask(H, true) == DialogSpeaker.Verdict.Run, "continue/exit run for anyone (no choice in them)");
        Check(d.Runs == 4 && d.Suggestions == 2, "counted: " + d.Summary());
        d.Begin("book", -1, H);
        Check(d.Ask(H, false) == DialogSpeaker.Verdict.Run && d.Ask(Ann, false) == DialogSpeaker.Verdict.Suggest, "book event: the host answers, Ann suggests");
    }

    static void Suggestions()
    {
        var d = new DialogSpeaker();
        d.Begin("dlg", Ann, H);
        Check(d.Note(Bo, "cue-1", "a-yes"), "Bo suggests yes at line 1: shown");
        Check(!d.Note(Bo, "cue-1", "a-yes") && d.Repeats == 1, "the same suggestion again at the same line: not shown again");
        Check(d.Note(Bo, "cue-1", "a-no"), "Bo changes his mind: shown");
        Check(d.Note(Cy, "cue-1", "a-yes") && d.Suggested().Count == 2 && d.Suggested()[Bo] == "a-no", "Cy too: two suggestions at line 1, Bo's newest kept");
        Check(d.Note(Bo, "cue-2", "a-yes") && d.Suggested().Count == 1, "a new line forgets the last line's suggestions; the same answer is shown again there");
        for (int p = 10; p < 10 + DialogSpeaker.MaxSuggestions + 2; p++) d.Note(p, "cue-2", "x");
        Check(d.Suggested().Count == DialogSpeaker.MaxSuggestions, "at most " + DialogSpeaker.MaxSuggestions + " kept per line");
        d.End();
        Check(d.Suggested().Count == 0, "end forgets them");
    }

    static void Handing()
    {
        var d = new DialogSpeaker();
        Check(d.HandTo(Ann, Bo, true, H) != null, "hand: no conversation open");
        d.Begin("dlg", Ann, H);
        Check(d.HandTo(Bo, Cy, true, H) != null && d.Speaker == Ann, "hand: Bo is not the speaker: refused");
        Check(d.HandTo(Ann, Cy, false, H) != null && d.Speaker == Ann, "hand: not to a player who is not in the session");
        Check(d.HandTo(Ann, Bo, true, H) == null && d.Speaker == Bo && d.LastWhy == DialogSpeaker.WhyHanded && d.Handovers == 1, "hand: Ann hands it to Bo");
        Check(d.Ask(Ann, false) == DialogSpeaker.Verdict.Suggest && d.Ask(Bo, false) == DialogSpeaker.Verdict.Run, "hand: now Bo answers and Ann suggests");
        Check(d.HandTo(H, Cy, true, H) == null && d.Speaker == Cy, "hand: the host can always hand it on");
        Check(d.HandTo(Cy, H, true, H) == null && d.Speaker == H, "hand: to the host");
    }

    static void Away()
    {
        var d = new DialogSpeaker();
        d.Begin("dlg", Ann, H);
        Check(!d.Tick(100, true, false, H), "away: present, nothing");
        Check(!d.Tick(101, true, true, H), "away: Ann opens the Esc menu: not yet");
        Check(!d.Tick(101 + DialogSpeaker.AwaySeconds - 0.5, true, true, H) && d.Speaker == Ann, "away: still Ann before " + DialogSpeaker.AwaySeconds + " s");
        Check(!d.Tick(112, true, false, H) && !d.Tick(113, true, true, H) && !d.Tick(120, true, true, H), "away: back in between starts the clock again");
        Check(d.Tick(123, true, true, H) && d.Speaker == H && d.LastWhy == DialogSpeaker.WhyAway && d.Takeovers == 1, "away: after " + DialogSpeaker.AwaySeconds + " s the host answers");
        Check(!d.Tick(200, true, true, H), "away: the host never hands to itself again");
        d.Begin("dlg2", Bo, H);
        Check(d.Tick(300, false, false, H) && d.Speaker == H && d.LastWhy == DialogSpeaker.WhyGone, "gone: Bo dropped: the host answers at once");
        d.End();
        Check(!d.Tick(400, false, true, H), "closed: nothing to take over");
    }

    // D7 (docs/risks/n-player-edge-cases.md): the take-over goes to the first present player, not always to the host.
    static void StandIn()
    {
        var all = new[] { H, Cy, Bo, Ann };
        var here = new HashSet<int> { Bo, Cy };   // the host is in the Esc menu, Ann dropped
        var d = new DialogSpeaker();
        d.Begin("dlg", Ann, H);
        Check(d.Tick(10, false, false, H, here.Contains, all) && d.Speaker == Bo && d.LastWhy == DialogSpeaker.WhyGone, "stand-in: Ann drops while the host is away: Bo (lowest present id) answers, not the host");
        here.Add(H);
        d.Begin("dlg2", Cy, H);
        Check(d.Tick(20, false, false, H, here.Contains, all) && d.Speaker == H, "stand-in: the host first when present");
        here.Remove(H);
        d.Begin("book", -1, H);
        Check(!d.Tick(30, true, true, H, here.Contains, all) && !d.Tick(30 + DialogSpeaker.AwaySeconds - 0.5, true, true, H, here.Contains, all) && d.Speaker == H, "stand-in: a book event, the host away: not before " + DialogSpeaker.AwaySeconds + " s");
        Check(d.Tick(30 + DialogSpeaker.AwaySeconds, true, true, H, here.Contains, all) && d.Speaker == Bo && d.LastWhy == DialogSpeaker.WhyAway, "stand-in: then the host's book event goes to Bo");
        here.Clear();
        d.Begin("book2", -1, H);
        Check(!d.Tick(50, true, true, H, here.Contains, all) && !d.Tick(70, true, true, H, here.Contains, all) && d.Speaker == H && d.Takeovers == 3, "stand-in: nobody present: the host keeps it, no take-over counted");
        here.Add(Cy);
        Check(d.Tick(71, true, true, H, here.Contains, all) && d.Speaker == Cy, "stand-in: Cy comes back: she answers at once (the host was away long enough)");
        Check(DialogSpeaker.StandIn(H, null, all) == H && DialogSpeaker.StandIn(H, p => p == Ann, null) == H, "stand-in: without a predicate or a list: the host, as before");
    }

    static void View()
    {
        var v = new DialogSpeakerView();
        Check(v.WindowLine(Bo) == "", "view: no conversation, no line");
        Check(v.OnSpeaker(DialogSpeaker.SpeakerMessage(Ann, "Ann", DialogSpeaker.WhyStarted)) && v.Speaker == Ann && v.SpeakerName == "Ann", "view: the host's message read back");
        Check(!v.OnSpeaker(DialogSpeaker.SpeakerMessage(Ann, "Ann", DialogSpeaker.WhyStarted)), "view: the same speaker again is no change");
        Check(v.WindowLine(Bo).Contains("Ann picks") && v.WindowLine(Bo).Contains("suggestions"), "view: Bo's window says Ann picks (" + v.WindowLine(Bo) + ")");
        Check(v.WindowLine(Ann).Contains("you pick"), "view: Ann's window says she picks");
        v.OnSuggested(DialogSpeaker.SuggestLine("Bo", "Yes", false));
        Check(v.SuggestionsHeard == 1 && v.WindowLine(Ann).Contains("Bo suggests 'Yes'"), "view: the newest suggestion in the window (" + v.WindowLine(Ann) + ")");
        v.End();
        Check(v.Speaker == -1 && v.WindowLine(Ann) == "", "view: end clears it");
        v.OnSpeaker(DialogSpeaker.SpeakerMessage(Bo, "Bo", DialogSpeaker.WhyStarted, "dlg-2"));
        v.Closed("dlg-1");
        Check(v.Speaker == Bo && v.Dialog == "dlg-2", "view: closing the previous conversation late keeps the next one's speaker");
        v.Closed("dlg-2");
        Check(v.Speaker == -1, "view: closing that conversation forgets it");
        Check(DialogSpeaker.Id(new Dictionary<string, string> { { "s", "x" } }, "s") == -1 && DialogSpeaker.Id(null, "s") == -1 && DialogSpeaker.Id(DialogSpeaker.SpeakerMessage(3, "", ""), "s") == 3, "ids: read safely");
    }

    static void Lines()
    {
        Check(DialogSpeaker.SpeakerLine(Ann, "Ann", DialogSpeaker.WhyStarted, Ann).Contains("you pick"), "line: the speaker is told she picks");
        Check(DialogSpeaker.SpeakerLine(Ann, "Ann", DialogSpeaker.WhyStarted, Bo).Contains("Ann picks the answers") && DialogSpeaker.SpeakerLine(Ann, "Ann", DialogSpeaker.WhyStarted, Bo).Contains("suggestions"), "line: the others are told their clicks are suggestions");
        Check(DialogSpeaker.SpeakerLine(H, "Host", DialogSpeaker.WhyAway, Bo).Contains(" now"), "line: a take-over says 'now'");
        Check(DialogSpeaker.SuggestLine("Bo", "Yes", false) == "Co-op: Bo suggests 'Yes'", "line: a suggestion names who and what");
        Check(DialogSpeaker.SuggestLine("Bo", "Yes", true).Contains("you suggested"), "line: your own suggestion reads as yours");
    }
}

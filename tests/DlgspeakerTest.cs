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
        try { Speaker(); Chain(); Answers(); Suggestions(); Handing(); Away(); StandIn(); Back(); Newcomer(); View(); Lines(); }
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
        const DialogSpeaker.NoteResult Shown = DialogSpeaker.NoteResult.Shown;
        Check(d.Note(Bo, "cue-1", "a-yes") == Shown, "Bo suggests yes at line 1: shown");
        Check(d.Note(Bo, "cue-1", "a-yes") == DialogSpeaker.NoteResult.Repeat && d.Repeats == 1, "the same suggestion again at the same line: a repeat, not shown again");
        Check(d.Note(Bo, "cue-1", "a-no") == Shown, "Bo changes his mind: shown");
        Check(d.Note(Cy, "cue-1", "a-yes") == Shown && d.Suggested().Count == 2 && d.Suggested()[Bo] == "a-no", "Cy too: two suggestions at line 1, Bo's newest kept");
        Check(d.Note(Bo, "cue-2", "a-yes") == Shown && d.Suggested().Count == 1, "a new line forgets the last line's suggestions; the same answer is shown again there");
        for (int p = 10; p < 10 + DialogSpeaker.MaxSuggestions - 1; p++) d.Note(p, "cue-2", "x");
        var over = d.Note(99, "cue-2", "x");
        Check(d.Suggested().Count == DialogSpeaker.MaxSuggestions, "at most " + DialogSpeaker.MaxSuggestions + " kept per line");
        // D14: a full line is told apart from a repeat (the log said "suggested again" for both)
        Check(over == DialogSpeaker.NoteResult.Full && d.Overflows == 1 && d.Repeats == 1, "D14: a suggestion over the cap is Full, not a repeat (" + over + ", " + d.Summary() + ")");
        Check(d.Note(Bo, "cue-2", "a-no") == Shown, "D14: a player already counted at the line may still change his mind when it is full");
        d.End();
        Check(d.Suggested().Count == 0, "end forgets them");
        D8Answered();
        D13Units();
    }

    /// <summary>D8: an answer run at a line spends that line's suggestions at once (not when the next suggestion arrives).</summary>
    static void D8Answered()
    {
        var d = new DialogSpeaker();
        d.Begin("dlg", Ann, H);
        d.Note(Bo, "cue-1", "a-yes"); d.Note(Cy, "cue-1", "a-no");
        d.Answered("cue-1");
        Check(d.Suggested().Count == 0 && d.Summary().Contains("0 at this line"), "D8: Ann picks at line 1: Bo's and Cy's suggestions are gone (" + d.Summary() + ")");
        Check(d.Note(Bo, "cue-1", "a-yes") == DialogSpeaker.NoteResult.Shown, "D8: a line the conversation comes back to takes the same suggestion again");
        d.Note(Cy, "cue-2", "a-yes");
        Check(d.Suggested().Count == 1 && d.Suggested()[Cy] == "a-yes", "D8: the next line's suggestion is its own");
    }

    /// <summary>D13: a book event's character pick: the same answer with another character is a new suggestion.</summary>
    static void D13Units()
    {
        var d = new DialogSpeaker();
        d.Begin("book", -1, H);
        Check(d.Note(Bo, "cue-1", "a-climb", "valerie") == DialogSpeaker.NoteResult.Shown && d.SuggestedUnit(Bo) == "valerie", "D13: Bo suggests 'climb' with Valerie");
        Check(d.Note(Bo, "cue-1", "a-climb", "linzi") == DialogSpeaker.NoteResult.Shown && d.SuggestedUnit(Bo) == "linzi" && d.Repeats == 0, "D13: then 'climb' with Linzi: shown, not a repeat");
        Check(d.Note(Bo, "cue-1", "a-climb", "linzi") == DialogSpeaker.NoteResult.Repeat, "D13: 'climb' with Linzi again: a repeat");
        Check(d.Note(Cy, "cue-1", "a-talk") == DialogSpeaker.NoteResult.Shown && d.SuggestedUnit(Cy) == "", "D13: an answer with no character pick has none");
        var m = DialogSpeaker.SuggestMessage(Bo, "Bo", "a-climb", "Climb", "cue-1", "linzi", "Linzi");
        Check(m["unit"] == "linzi" && m["un"] == "Linzi" && !DialogSpeaker.SuggestMessage(Bo, "Bo", "a", "A", "c").ContainsKey("unit"), "D13: the message carries the character (only when there is one)");
        Check(DialogSpeaker.SuggestLine("Bo", "Climb", false, "Linzi") == "Co-op: Bo suggests 'Climb' with Linzi", "D13: the line names the character (" + DialogSpeaker.SuggestLine("Bo", "Climb", false, "Linzi") + ")");
        Check(DialogSpeaker.SuggestLine("Bo", "Climb", true, "Linzi").StartsWith("Co-op: you suggested 'Climb' with Linzi;"), "D13: your own suggestion names the character too");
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

    // n-edge D4: Ann is away > 10 s, the host takes over, Ann is back 2 s later before anyone picked: hers again.
    static void Back()
    {
        var d = new DialogSpeaker();
        d.Begin("dlg", Ann, H);
        d.Tick(100, true, true, H);
        Check(d.Tick(100 + DialogSpeaker.AwaySeconds + 0.5, true, true, H) && d.Speaker == H && d.TakenFrom == Ann, "back: the host took over from Ann");
        Check(!d.GiveBack(false) && d.Speaker == H, "back: Ann still away: the host keeps it");
        Check(d.Ask(H, true) == DialogSpeaker.Verdict.Run && d.TakenFrom == Ann, "back: a 'continue' meanwhile is no choice: Ann may still get it back");
        Check(d.GiveBack(true) && d.Speaker == Ann && d.LastWhy == DialogSpeaker.WhyBack && d.GiveBacks == 1 && d.TakenFrom == -1, "back: Ann present again before anyone picked: she answers again");
        Check(!d.GiveBack(true), "back: given back once");
        Check(d.Ask(Ann, false) == DialogSpeaker.Verdict.Run && d.Ask(H, false) == DialogSpeaker.Verdict.Suggest, "back: Ann's answer runs, the host's is a suggestion again");
        Check(DialogSpeaker.SpeakerLine(Ann, "Ann", DialogSpeaker.WhyBack, Ann).Contains("you pick") && DialogSpeaker.SpeakerLine(Ann, "Ann", DialogSpeaker.WhyBack, Bo).Contains("Ann picks the answers in this conversation now"), "back: the lines say who picks now");

        d.Begin("dlg2", Bo, H);
        d.Tick(200, true, true, H);
        d.Tick(200 + DialogSpeaker.AwaySeconds + 0.5, true, true, H);
        Check(d.Ask(H, false) == DialogSpeaker.Verdict.Run && d.TakenFrom == -1, "back: the host picked a real answer after the take-over");
        Check(!d.GiveBack(true) && d.Speaker == H, "back: then Bo coming back does not take the conversation from the host");

        d.Begin("dlg3", Bo, H);
        Check(d.Tick(300, false, false, H) && d.TakenFrom == Bo, "back: Bo dropped: the host took over");
        Check(d.HandTo(H, Cy, true, H) == null && d.TakenFrom == -1 && !d.GiveBack(true) && d.Speaker == Cy, "back: a hand-over meanwhile stands");
        d.Tick(400, false, false, H);   // Cy dropped too
        d.End();
        Check(d.TakenFrom == -1 && !d.GiveBack(true), "back: nothing to give back after the conversation ended");
    }

    // n-edge B7: with "seats", the speaker reconnects under the same id inside one Hello: never seen gone, so told again.
    static void Newcomer()
    {
        var d = new DialogSpeaker();
        var players = new List<int> { Ann, Bo, Cy };
        d.Arrived(3, players);
        d.Begin("dlg", Bo, H);
        Check(!d.RetellDue(p => true), "newcomer: nobody arrived: nothing to tell again");
        players.Remove(Bo); players.Add(Bo);   // Bo's old copy dropped and his new one let in under the same id
        d.Arrived(4, players);
        Check(!d.Tick(100, true, false, H) && d.Speaker == Bo, "newcomer: Bo never looked gone: still the speaker");
        Check(!d.RetellDue(p => p != Bo), "newcomer: Bo still loading: not yet");
        Check(d.RetellDue(p => true) && d.Retells == 1, "newcomer: Bo present: everyone is told again who answers (Bo's fresh copy learns it is him)");
        Check(!d.RetellDue(p => true), "newcomer: told once");
        d.Arrived(4, players);
        Check(!d.RetellDue(p => true), "newcomer: the same count again is no arrival");
        d.End();
        d.Arrived(5, players);
        d.Begin("dlg2", Ann, H);
        Check(!d.RetellDue(p => true), "newcomer: an arrival with no conversation open is told by the next Begin, not again");
        var fresh = new DialogSpeaker();
        fresh.Begin("dlg", Ann, H);
        fresh.Arrived(7, players);
        Check(!fresh.RetellDue(p => true), "newcomer: the first count seen is no arrival");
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
        // fourth review pass: the host's end message clears a view this copy has no close for (told again on arrival)
        v.OnSpeaker(DialogSpeaker.SpeakerMessage(Bo, "Bo", DialogSpeaker.WhyStarted, "dlg-7"));
        Check(!v.OnSpeaker(DialogSpeakerView.EndMessage("dlg-6")) && v.Speaker == Bo, "end: the end of another conversation leaves the next one's speaker");
        Check(v.OnSpeaker(DialogSpeakerView.EndMessage("dlg-7")) && v.Speaker == -1 && v.WindowLine(Ann) == "", "end: the host's end of this conversation clears the view");
        {
            // sync review O1: Ann's last answer (still a step to play here) raises a story box; the host's end arrives
            // before that step plays. The end waits behind it, so the box finds Ann as the speaker on her copy.
            var view = new DialogSpeakerView();
            view.OnSpeaker(DialogSpeaker.SpeakerMessage(Ann, "Ann", DialogSpeaker.WhyStarted, "dlg-9"));
            var steps = new List<Dictionary<string, string>> { new Dictionary<string, string> { { "kind", "answer" } } };
            Dictionary<string, string> end = DialogSpeakerView.EndMessage("dlg-9");
            if (DialogSpeakerView.EndWaitsForSteps(steps.Count)) steps.Add(end); else view.OnSpeaker(end);
            bool shows = StoryBoxOwners.SpeakerShows("box-key", view.Speaker, Ann, Session.HostId);   // the answer step plays: the box
            steps.RemoveAt(0);
            foreach (var st in steps) view.OnSpeaker(st);
            Check(shows && view.Speaker == -1, "end after the last answer: the box that answer raises shows on the speaker's copy, and the view ends after it (mutation twin dlgspeaker_end_overtakes)");
            Check(!DialogSpeakerView.EndWaitsForSteps(0), "end with no step left to play: applied at once");
        }
        Check(!v.OnSpeaker(DialogSpeakerView.EndMessage("dlg-7")) && DialogSpeakerView.IsEnd(DialogSpeakerView.EndMessage("x")) && !DialogSpeakerView.IsEnd(DialogSpeaker.SpeakerMessage(Ann, "Ann", "")), "end: a second end is no change; only s=-1 is an end");
        // D8: the host's dialog.answer for the line spends the suggestion shown for it
        v.OnSpeaker(DialogSpeaker.SpeakerMessage(Ann, "Ann", DialogSpeaker.WhyStarted, "dlg-1"));
        v.OnSuggested(DialogSpeaker.SuggestLine("Cy", "Yes", false), "cue-1");
        v.Answered("cue-1");
        Check(v.LastSuggestion == "" && !v.WindowLine(Bo).Contains("suggests"), "D8: view: Ann picked at line 1: Cy's suggestion leaves the window (" + v.WindowLine(Bo) + ")");
        v.OnSuggested(DialogSpeaker.SuggestLine("Cy", "No", false), "cue-2");
        v.Answered("cue-1");
        Check(v.WindowLine(Bo).Contains("Cy suggests 'No'"), "D8: view: an answer for another line leaves the next line's suggestion");
        v.OnSuggested(DialogSpeaker.SuggestLine("Cy", "No", false));
        v.Answered("cue-9");
        Check(v.LastSuggestion == "", "D8: view: a suggestion from an older host (no line) goes with any answer");
        v.End();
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

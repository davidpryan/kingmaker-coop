using System;
using KingmakerCoop;

/// <summary>src/Untilquiet.cs: "answer fresh until-quiet" walks a cutscene's conversations one after another and is met
/// only after the game has been quiet for Untilquiet.Hold s (PC fixtures job 2026-12-17-fixtures-r18, build-prologue-start:
/// the save failed on "cutscene mode True, dialog mode True" after a new game's opening).</summary>
static class UntilquietTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[untilquiet] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Words(); Opening(); NoOpening(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "UNTILQUIET PASSED" : "UNTILQUIET: " + failed + " FAILED");
        return failed;
    }

    static void Words()
    {
        Check(Untilquiet.Asked(new[] { "answer", "fresh", "until-quiet" }), "'answer fresh until-quiet' asks for it");
        Check(!Untilquiet.Asked(new[] { "answer", "fresh", "until-closed" }) && !Untilquiet.Asked(new[] { "until-quiet" }) && !Untilquiet.Asked(null), "until-closed, a bare word and nothing do not");
    }

    // The r18 opening as the fake host sees it, one try every 2 s: the first conversation, a gap in the cutscene (moves,
    // delays: no conversation, controls locked), the second conversation, then free play.
    static void Opening()
    {
        var u = new Untilquiet();
        double t = 0;
        // StartGame_cutscene before its first conversation: locked, nothing open
        Check(u.Next(false, false, t) == Untilquiet.Act.Wait, "the cutscene's fade, nothing open yet: wait");
        string r = u.NoneOpen(Untilquiet.Act.Wait, "game mode Cutscene", t);
        Check(r.StartsWith("fail: not yet:", StringComparison.Ordinal) && r.Contains("game mode Cutscene"), "and says why (" + r + ")");
        t += 2;
        Check(u.Next(true, false, t) == Untilquiet.Act.Answer, "Dialogue_FirstDialog_startPrologue open: answer it");
        r = u.Answered("Dialogue_FirstDialog_startPrologue", "DefaultContinue", 1, false);
        Check(r.StartsWith("fail: not yet:", StringComparison.Ordinal), "an answer is never the step met, even when it closed the conversation (" + r + ")");
        // the gap between two conversations: the old "until-closed" was met here; this must not be
        for (int i = 0; i < 4; i++) { t += 2; Check(u.Next(false, false, t) == Untilquiet.Act.Wait, "gap " + i + ": cutscene lock on, nothing open: wait, not met"); }
        // a quiet frame inside the cutscene, then the next conversation: not met, and the quiet count starts again
        t += 2; Check(u.Next(false, true, t) == Untilquiet.Act.Wait, "one quiet try inside the cutscene: wait");
        t += 2; Check(u.Next(true, false, t) == Untilquiet.Act.Answer, "Dialogue_JamandisDialog_Start opens: answer");
        u.Answered("Dialogue_JamandisDialog_Start", "Answer_0001", 3, true);
        t += 2; Check(u.Next(true, false, t) == Untilquiet.Act.Answer, "still open: answer again");
        u.Answered("Dialogue_JamandisDialog_Start", "Answer_0002", 2, false);
        // free play: met only after Hold seconds of quiet in a row
        double start = t + 2;
        t = start; Check(u.Next(false, true, t) == Untilquiet.Act.Wait, "first quiet try after the last answer: wait");
        r = u.NoneOpen(Untilquiet.Act.Wait, null, t);
        Check(r.StartsWith("fail: not yet: quiet for 0 of", StringComparison.Ordinal), "and says how long it has been quiet (" + r + ")");
        t = start + Untilquiet.Hold - 1; Check(u.Next(false, true, t) == Untilquiet.Act.Wait, "just under the hold: wait");
        t = start + Untilquiet.Hold; var act = u.Next(false, true, t);
        Check(act == Untilquiet.Act.Done, "quiet for the whole hold: met");
        r = u.NoneOpen(act, null, t);
        Check(r.StartsWith("ok: the game is quiet", StringComparison.Ordinal) && r.Contains("3 answer(s)") && r.Contains("Dialogue_FirstDialog_startPrologue, Dialogue_JamandisDialog_Start"), "the ok names the answers and the conversations walked (" + r + ")");
        Check(u.Next(false, true, t + 1) == Untilquiet.Act.Wait, "a met step starts afresh: the next use waits its own hold");
    }

    // A preset whose area opens nothing (build-dungeon-stage's shape): met after the hold, with no answer.
    static void NoOpening()
    {
        var u = new Untilquiet();
        Check(u.Next(false, true, 100) == Untilquiet.Act.Wait, "quiet at once: wait the hold first");
        var act = u.Next(false, true, 100 + Untilquiet.Hold);
        string r = u.NoneOpen(act, null, 100 + Untilquiet.Hold);
        Check(act == Untilquiet.Act.Done && r.Contains("0 answer(s) in no conversation"), "then met with no answer (" + r + ")");
        var v = new Untilquiet();
        v.Next(false, true, 50);
        Check(v.Next(false, true, 40) == Untilquiet.Act.Wait, "a clock that goes back restarts the hold, never meets it early");
    }
}

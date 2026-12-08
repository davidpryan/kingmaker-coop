using System;
using System.Linq;
using KingmakerCoop;

/// <summary>Thread "dlgcross" (issue #148): crossed and repeated conversation clicks. Game-free rules, no ports.</summary>
static class DlgcrossTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[dlgcross] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Host(); Gate(); EndRule(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "DLGCROSS PASSED" : "DLGCROSS: " + failed + " FAILED");
        return failed;
    }

    // known, open, cue current, system, offered
    static string H(bool known, bool open, bool cue, bool system, bool offered, bool on = true)
    {
        string reason;
        DialogCross.Verdict v = DialogCross.Host(known, open, cue, system, offered, on, out reason);
        return v + ":" + (reason ?? "");
    }

    static void Host()
    {
        Check(H(true, true, true, true, false) == "Run:" && H(true, true, true, false, true) == "Run:", "the current line: 'continue' and an offered answer are run");
        Check(H(true, true, false, true, false) == "Quiet:", "host at line B, 'continue' asked for line A: dropped, no refusal");
        Check(H(true, false, false, true, false) == "Quiet:" && H(true, false, true, true, false) == "Quiet:", "'continue' or 'exit' after the conversation ended on the host: dropped, no refusal");
        Check(H(true, true, false, false, false) == "Refuse:" + DialogCross.AlreadyAnsweredReason && H(true, true, false, false, true) == "Refuse:" + DialogCross.AlreadyAnsweredReason,
            "a real answer for a line the host has left: refused as information (" + DialogCross.AlreadyAnsweredReason + ")");
        Check(H(true, false, false, false, false) == "Refuse:" + DialogCross.OverReason, "a real answer after the conversation ended: refused, the conversation is over");
        Check(H(true, true, true, false, false) == "Refuse:" + DialogCross.NotOfferedReason, "the same line but an answer the host does not offer: refused, not offered");
        Check(H(false, true, true, false, false) == "Refuse:" + DialogCross.NotOfferedReason && H(false, true, false, true, true) == "Refuse:" + DialogCross.AlreadyAnsweredReason && H(false, false, false, true, false) == "Refuse:" + DialogCross.OverReason,
            "an answer the host's game does not know is never dropped quietly");
        // D9 (thread "dlgspeaker"): a suggester's real answer that crossed the speaker's pick is dropped quietly
        {
            string reason;
            Check(DialogCross.Host(true, true, false, false, true, true, true, out reason) == DialogCross.Verdict.Quiet && reason == null,
                "D9: a suggester's answer for a line the speaker has already answered: dropped, no 'the host had already answered' warning");
            Check(DialogCross.Host(true, true, false, false, true, true, false, out reason) == DialogCross.Verdict.Refuse && reason == DialogCross.AlreadyAnsweredReason,
                "D9: the speaker's own crossed answer is still refused as information");
            Check(DialogCross.Host(true, true, true, false, false, true, true, out reason) == DialogCross.Verdict.Refuse && reason == DialogCross.NotOfferedReason
                && DialogCross.Host(true, false, false, false, true, true, true, out reason) == DialogCross.Verdict.Refuse && reason == DialogCross.OverReason
                && DialogCross.Host(false, true, false, false, true, true, true, out reason) == DialogCross.Verdict.Refuse,
                "D9: a suggester is still told about an answer not offered, a conversation that is over, an unknown answer");
            Check(DialogCross.Host(true, true, false, false, true, false, true, out reason) == DialogCross.Verdict.Refuse && reason == DialogCross.MovedOnReason,
                "D9: switch dlgcross off: as before");
            Check(DialogCross.Host(true, true, true, false, true, true, true, out reason) == DialogCross.Verdict.Run, "D9: a suggester's current answer reaches the speaker rule (Run here)");
        }
        // switched off: as before #148
        Check(H(true, true, true, true, false, false) == "Run:" && H(true, true, false, true, false, false) == "Refuse:" + DialogCross.MovedOnReason && H(true, true, false, false, true, false) == "Refuse:" + DialogCross.MovedOnReason
            && H(true, false, false, true, false, false) == "Refuse:" + DialogCross.OverReason && H(true, true, true, false, false, false) == "Refuse:" + DialogCross.MovedOnReason,
            "switched off: every request that cannot be run is refused with the old wording");
        bool never = true;
        for (int i = 0; i < 64; i++)
        {
            string reason;
            DialogCross.Verdict v = DialogCross.Host((i & 1) != 0, (i & 2) != 0, (i & 4) != 0, (i & 8) != 0, (i & 16) != 0, (i & 32) != 0, out reason);
            if ((v == DialogCross.Verdict.Refuse) != (reason != null)) never = false;
            bool runnable = (i & 1) != 0 && (i & 2) != 0 && (i & 4) != 0 && ((i & 8) != 0 || (i & 16) != 0);
            if ((v == DialogCross.Verdict.Run) != runnable) never = false;   // the switch never changes what is run
        }
        Check(never, "all 64 cases: a refusal always has a reason, and what is run does not depend on the switch");
        Check(FeatureSwitches.All.Any(f => f.Name == FeatureSwitches.DlgCross && f.Side == "both" && !f.OptIn) && FeatureSwitches.On(FeatureSwitches.DlgCross), "the switch 'dlgcross' exists and is on by default");
    }

    /// <summary>#235: after the host's end, a joined copy still in the conversation closes it soon unless an answer was just played.</summary>
    static void EndRule()
    {
        Check(DialogCross.EndCloseAt(100, -1000) == 100.5, "#235: the host ended the conversation without an answer (its end-dialog): closed here half a second after the end's turn, not 4 s");
        Check(DialogCross.EndCloseAt(100, 90) == 100.5, "#235: an answer played long before the end does not hold it either");
        Check(Math.Abs(DialogCross.EndCloseAt(100, 99.9) - 103.9) < 1e-9, "#235: an exit answer played just before the end gets its 4 s to close the conversation here by itself");
        Check(DialogCross.EndCloseAt(100, 97) == 101, "#235: an answer played 3 s before: one more second");
        Check(DialogCross.EndCloseAt(100, 96.2) == 100.5, "#235: never sooner than half a second after the end's turn");
        bool within = true;
        for (double played = 80; played <= 101; played += 0.25) if (DialogCross.EndCloseAt(100, played) > 104 || DialogCross.EndCloseAt(100, played) < 100.5) within = false;
        Check(within, "#235: whatever the timing, between 0.5 s and the 4 s it was before");
    }

    static void Gate()
    {
        var g = new DialogAskGate();
        Check(g.Due("cue-a", 10) && g.Sent == 1, "the first click at a line is sent");
        Check(!g.Due("cue-a", 10.3) && !g.Due("cue-a", 11.9) && g.Held == 2 && g.Sent == 1, "an impatient second and third click at the same line within " + DialogAskGate.RepeatSeconds + " s are held");
        Check(g.Due("cue-b", 12) && g.Sent == 2, "the line changed: the next click is sent at once");
        Check(!g.Due("cue-b", 13) && g.Due("cue-b", 14.1) && g.Sent == 3, "the same line after " + DialogAskGate.RepeatSeconds + " s: sent again (the first may have been lost)");
        Check(!g.Due("cue-b", 15) && g.Due("cue-b", 16.2), "the 2 s count from the last request sent, not from the held click");
        g.Forget();
        Check(g.Due("cue-b", 16.3), "the conversation ended: the next click is sent whatever the line");
        Check(g.Due("", 20) && !g.Due(null, 20.5) && g.Due("cue-c", 20.6), "no line known counts as one line");
        var late = new DialogAskGate();
        Check(late.Due("cue-a", 100) && late.Due("cue-a", 5), "a clock that went back (a new run) never holds a click");
    }
}

using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Test bot: "answer check|fresh" picks, and a host answer that is only a suggestion (rerun 2026-12-14).</summary>
static class AnswerpickTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[answerpick] " + what); if (!ok) failed++; }

    public static int Run() {
        failed = 0;
        try { Hub(); CheckMode(); Empty(); Suggestion(); RetryGivesUp(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "ANSWERPICK PASSED" : "ANSWERPICK: " + failed + " FAILED");
        return failed;
    }

    static Answerpick.Option O(bool check = false, bool chosen = false, bool ends = false) {
        return new Answerpick.Option { Check = check, Chosen = chosen, Ends = ends };
    }

    // Collector_FinalDungeon_dialog Cue_0002 (blueprint dump): Answer_0014 -> Cue_0015 -> back to the same list,
    // Answer_0012 -> Cue_0013 -> back, Answer_0009 -> Cue_0011 (no answers: ends), Answer_0010 (no next cue: ends).
    static void Hub() {
        var list = new List<Answerpick.Option> { O(), O(), O(), O(ends: true) };
        Check(Answerpick.Pick("fresh", list) == 0, "fresh: the first answer when none was chosen");
        list[0] = O(chosen: true);
        Check(Answerpick.Pick("fresh", list) == 1, "fresh: the hub answer chosen before is passed over (answer 0 went round for ever)");
        list = new List<Answerpick.Option> { O(chosen: true), O(chosen: true), O(chosen: true, ends: true), O(chosen: true) };
        Check(Answerpick.Pick("fresh", list) == 2, "fresh: every answer chosen before: the one that ends the conversation");
        list = new List<Answerpick.Option> { O(chosen: true), O(chosen: true) };
        Check(Answerpick.Pick("fresh", list) == 1, "fresh: nothing new and nothing ends: the last one");
    }

    // LKBattle_FinalDungeon_dialog Cue_0061: Answer_0030 -> Check_0031, Answer_0022 -> Check_0045 (both checks).
    static void CheckMode() {
        var list = new List<Answerpick.Option> { O(), O(check: true), O(check: true) };
        Check(Answerpick.Pick("check", list) == 1, "check: the first answer that leads to a skill check");
        list[1] = O(check: true, chosen: true);
        Check(Answerpick.Pick("check", list) == 2, "check: a check answer taken before is passed over (the same one was taken 120 times)");
        list[2] = O(check: true, chosen: true);
        Check(Answerpick.Pick("check", list) == 0, "check: every check taken: the first answer not chosen yet");
        Check(Answerpick.IsMode("check") && Answerpick.IsMode("fresh") && !Answerpick.IsMode("0") && !Answerpick.IsMode("last"), "only check and fresh are modes of this rule");
    }

    static void Empty() {
        Check(Answerpick.Pick("fresh", new List<Answerpick.Option>()) == -1 && Answerpick.Pick("check", null) == -1, "nothing offered: -1 (the caller takes the game's Continue)");
    }

    static void Suggestion() {
        string must = Answerpick.SuggestionResult("Answer_0008", "Player 2", true);
        Check(must.StartsWith("fail: ") && must.Contains(Answerpick.SuggestionWords) && must.Contains("Player 2") && must.Contains("dlgspeaker hand host"),
            "until-closed/walk: fails, names who picks and how to hand it over");
        string plain = Answerpick.SuggestionResult("Answer_0008", "Player 2", false);
        Check(plain.StartsWith("ok: ") && plain.Contains(Answerpick.SuggestionWords) && plain.Contains("not run"), "a plain answer: ok, but says it ran nothing (n-dialog's suggestions stay valid)");
    }

    static void RetryGivesUp() {
        string last = null; int repeats = 0;
        string never = TestBot.RetryNever("retry 180 H answer fresh until-closed", Answerpick.SuggestionResult("Answer_0008", "Player 2", true), 1, ref last, ref repeats);
        Check(never != null && never.Contains("dlgspeaker"), "a retry of a host answer that is only a suggestion is given up at the first try");
        last = null; repeats = 0;
        Check(TestBot.RetryNever("retry 180 H answer 0 until-closed", "fail: chose 'Answer_0008' (4 offered) in 'X'; still open at cue Cue_0003", 1, ref last, ref repeats) == null,
            "an answer that ran but left the conversation open is retried as before");
    }
}

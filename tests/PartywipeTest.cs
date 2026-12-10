using System;
using KingmakerCoop;

/// <summary>Gap 2 (2026-12-07): a joined copy's party-defeated check waits for the host's game (src/Partywipe.cs). No ports.</summary>
static class PartywipeTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[partywipe] " + what); if (!ok) failed++; }

    public static int Run() {
        try {
            // the check
            Check(Partywipe.OwnCheck(true, true, "") == Partywipe.Check.WaitForHost, "welcomed joined copy, host plays on: the own check waits for the host");
            Check(Partywipe.OwnCheck(true, true, null) == Partywipe.Check.WaitForHost, "null host activity counts as playing on");
            foreach (string c in new[] { Activity.Esc, Activity.Kingdom, Activity.Away, Activity.Window })
                Check(Partywipe.OwnCheck(true, true, c) == Partywipe.Check.WaitForHost, "host activity '" + c + "': still the host's game goes on");
            foreach (string c in new[] { Activity.GameOver, Activity.GameOverMain, Activity.GameOverKingdom, Activity.GameOverQuest, Activity.GameOverOther, Activity.GameOverWon })
                Check(Partywipe.OwnCheck(true, true, c) == Partywipe.Check.FollowHost, "host on game-over '" + c + "': the own check stays off, the host's screen is followed");
            Check(Partywipe.OwnCheck(false, true, "") == Partywipe.Check.Run, "host, offline or not yet welcomed: the game's own check runs");
            Check(Partywipe.OwnCheck(true, false, "") == Partywipe.Check.Run, "switch off: the game's own check runs on the joined copy as before");
            Check(Partywipe.OwnCheck(true, false, Activity.GameOver) == Partywipe.Check.Run, "switch off, host over: the game's own check runs");

            // run 906b q906b018: the wipe's check names a member still standing (MarkedForDeath out of combat was undone at
            // once and the scenario failed three steps later on the host's activity, in every run since it was written)
            Check(Partywipe.DownCheck(7, 0, 0, null).StartsWith("ok:"), "every controllable character down: ok");
            string up = Partywipe.DownCheck(7, 7, 0, "Vyleen");
            Check(up.StartsWith("fail:") && up.Contains("7 of 7") && up.Contains("Vyleen"), "q906b018: all seven stood up again: fail at once, naming the first (" + up + ")");
            Check(Partywipe.DownCheck(7, 1, 0, "Dog").StartsWith("fail:"), "one still standing: no game over, fail");
            Check(Partywipe.DownCheck(7, 0, 1, null).StartsWith("fail:") && Partywipe.DownCheck(7, 0, 1, null).Contains("Immortal"), "an Immortal member: the game's check never ends on them, fail");
            Check(Partywipe.DownCheck(0, 0, 0, null).StartsWith("fail:"), "no controllable character: fail");

            // the notice
            var w = Partywipe.Check.WaitForHost;
            Check(Partywipe.NoticeDue(w, true, 1000), "everyone down here, host plays on: the line is due");
            Check(!Partywipe.NoticeDue(w, true, 29), "at most once per interval");
            Check(!Partywipe.NoticeDue(w, false, 1000), "someone stands: no line");
            Check(!Partywipe.NoticeDue(Partywipe.Check.FollowHost, true, 1000), "the host is over too: the game-over line speaks, not this one");
            Check(!Partywipe.NoticeDue(Partywipe.Check.Run, true, 1000), "the game's own check runs: no line");
            Check(Partywipe.WaitLine().Contains("host"), "the line names the host");

            // the stand-up of a character the host has alive (all down on one copy)
            Check(Partywipe.ReviveGate(false, true) == Partywipe.Gate.Pending, "revive: the difference has not lasted two corrections yet");
            Check(Partywipe.ReviveGate(false, false) == Partywipe.Gate.Pending, "revive: pending beats throttled");
            Check(Partywipe.ReviveGate(true, false) == Partywipe.Gate.Throttled, "revive: touched less than five seconds ago");
            Check(Partywipe.ReviveGate(true, true) == Partywipe.Gate.Go, "revive: lasted and due");
            Check(Partywipe.LifeChangeKey("u1", true) != Partywipe.LifeChangeKey("u1", false), "throttle: a revival right after a kill is not held back by the kill (q886 raise-after-death)");
            Check(Partywipe.LifeChangeKey("u1", true) == Partywipe.LifeChangeKey("u1", true) && Partywipe.LifeChangeKey("u1", false) == Partywipe.LifeChangeKey("u1", false), "throttle: a repeat of the same change is still held back");
            Check(Partywipe.LifeChangeKey("u1", true) != Partywipe.LifeChangeKey("u2", true), "throttle: per unit");
            Check(Partywipe.ReviveOutcome(false, false) == Partywipe.Outcome.Revived, "revive: the game's own revive worked");
            Check(Partywipe.ReviveOutcome(false, true) == Partywipe.Outcome.Revived, "revive: the direct path is not used when the game's worked");
            Check(Partywipe.ReviveOutcome(true, false) == Partywipe.Outcome.SetDirectly, "revive: the game's revive threw (whole party down, view touched): state set directly");
            Check(Partywipe.ReviveOutcome(true, true) == Partywipe.Outcome.GaveUp, "revive: both threw: given up, retried at the next correction");

            // wiring
            FeatureInfo f = FeatureSwitches.Find(FeatureSwitches.PartyWipe);
            Check(f != null && !f.OptIn && f.On && FeatureSwitches.All.Contains(f), "switch 'partywipe' is on by default");
            Check(HookOwners.Patches["GameOverPrefix"] == FeatureSwitches.PartyWipe, "the hook belongs to the switch");
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "PARTYWIPE PASSED" : "PARTYWIPE: " + failed + " FAILED");
        return failed;
    }
}

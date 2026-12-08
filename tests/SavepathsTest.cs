using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>#354 F / #331: the test bot's game-save watch, player 2's burst and the rescue-save verdict (src/Savepaths.cs). No network.</summary>
static class SavepathsTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[savepaths] " + what); if (!ok) failed++; }

    static SaveFrame F(bool inGame, bool saving, bool tag, bool canStart = false, bool loading = false, int held = 0)
    { return new SaveFrame { InGame = inGame, SaveInProgress = saving, SaveRunning = tag, CanStart = canStart, PlayerLoading = loading, HeldNow = held }; }

    public static int Run() {
        failed = 0;
        HostSaveRule();
        Watch();
        WatchWhenLoading();
        Burst();
        Later();
        Rescue();
        return failed;
    }

    /// <summary>#361: which loading processes count as the host saving (2.1.7b LoadingProcessTag values).</summary>
    static void HostSaveRule() {
        Check(HostSave.LoadingIsSave(true, 1), "#361: a loading process tagged Save (1) is a save");
        bool other = false;
        foreach (int tag in new[] { 0, 2, 3, 4, 5, 6 }) other |= HostSave.LoadingIsSave(true, tag);
        Check(!other, "#361: an area change (None), a reload, a rest, a teleport or the city builder is not a save");
        Check(!HostSave.LoadingIsSave(false, 1), "#361: no loading process running: not a save, whatever the last tag");
        Check(HostSave.Writing(false, false, true) && HostSave.Writing(true, false, false) && HostSave.Writing(false, true, false) && !HostSave.Writing(false, false, false),
            "#361: the host is saving during the mod's own save, the game's commit or the game's own save routine, and not otherwise");
    }

    static void Watch() {
        var w = new SaveWatch();
        Check(w.Report(null, null).StartsWith("fail: no game save"), "a report before anything was asked fails");
        Check(w.Arm("big", 0, false, 10) != null && w.Arm("quick", -1, false, 10) != null && w.State == SaveWatch.Phase.Idle, "a wrong kind or delay is refused");
        Check(w.Arm("quick", 2, false, 10) == null && w.State == SaveWatch.Phase.Armed, "armed");
        Check(w.Arm("auto", 0, false, 10) != null, "a second save is refused while one is armed");
        bool start = false;
        for (int i = 0; i < 10 && !start; i++) start = w.Frame(0.1, F(true, false, false, true));
        Check(!start, "nothing starts before the delay");
        for (int i = 0; i < 20 && !start; i++) start = w.Frame(0.1, F(true, false, false, false));
        Check(!start && w.State == SaveWatch.Phase.Armed, "nothing starts while the game cannot save");
        start = w.Frame(0.1, F(true, false, false, true));
        Check(start, "it starts at the first frame after the delay in which the game can save");
        Check(w.Report(null, null).Contains("has not started yet"), "the report says it has not started until Started");
        w.Started(null, new[] { 0, 0, 0, 0, 0 });
        Check(w.State == SaveWatch.Phase.Started && w.Report(null, null).StartsWith("fail: the quick save is still running"), "started: a report fails, so a retry waits");
        w.Frame(0.1, F(true, false, false));                    // the loading process starts next frame
        for (int i = 0; i < 6; i++) w.Frame(0.1, F(false, false, true, false, false, 2));   // the gap: out of the game, not "saving"
        for (int i = 0; i < 4; i++) w.Frame(0.1, F(false, true, true));                    // the commit while still in the loading screen
        for (int i = 0; i < 3; i++) w.Frame(0.1, F(true, true, false));                    // the commit after it: in the game, not counted
        Check(w.State == SaveWatch.Phase.Running, "running while the commit lasts");
        w.Frame(0.1, F(true, false, false));
        Check(w.State == SaveWatch.Phase.Done, "done once in the game with no save in progress");
        Check(w.OutFrames == 10 && w.GapFrames == 6 && Math.Abs(w.GapSeconds - 0.6) < 1e-6 && Math.Abs(w.SavingSeconds - 0.4) < 1e-6 && Math.Abs(w.TaggedSeconds - 1.0) < 1e-6 && w.MaxHeld == 2,
            "out 10 frames, gap 6 frames (0.6 s), saving 0.4 s, save process 1.0 s, held at most 2 (" + w.OutFrames + "/" + w.GapFrames + "/" + w.GapSeconds + "/" + w.MaxHeld + ")");
        string plain = w.Report(new[] { 3, 0, 1, 1, 2 }, null);
        Check(plain.StartsWith("ok: quick save: out of the game 1.0 s in 10 frames") && plain.Contains("the gap) for 0.6 s in 6 frames") && plain.Contains("replayed 3") && plain.Contains("refused-loading 1"), "the plain report gives the figures (" + plain + ")");
        Check(w.Report(new[] { 3, 0, 1, 1, 2 }, new[] { "nogap" }).StartsWith("fail: the session did not count 0.6 s"), "nogap fails when the session missed part of the save");
        Check(w.Report(new[] { 3, 0, 1, 1, 2 }, new[] { "norefused" }).StartsWith("fail: 1 order(s) refused"), "norefused fails when an order was refused as loading");
        Check(w.Report(new[] { 3, 0, 0, 1, 2 }, new[] { "held", "norefused", "tagged" }).StartsWith("ok: "), "held, norefused and tagged pass when they hold");
        Check(w.Report(new[] { 0, 0, 0, 0, 0 }, new[] { "bogus" }).Contains("unknown expectation 'bogus'"), "an unknown expectation fails and says which");
        Check(w.Report(null, null).Contains("replayed ?"), "without counters the differences are '?'");

        var z = new SaveWatch();
        z.Arm("auto", 0, false, 10);
        Check(z.Frame(0.1, F(true, false, false, true)), "delay 0: starts at once");
        z.Started(null, null);
        for (int i = 0; i < 60; i++) z.Frame(0.1, F(true, false, false));
        Check(z.State == SaveWatch.Phase.Failed && z.Report(null, null).Contains("did not start the save"), "a save the game never starts (autosave off) fails after " + SaveWatch.StartSeconds + " s");
        Check(z.Arm("quick", 0, false, 10) == null, "after a failure a new one can be armed");
        z.Started("boom", null);
        Check(z.State == SaveWatch.Phase.Failed && z.Why.Contains("boom"), "an exception from the game's call fails the watch");

        var n = new SaveWatch();
        n.Arm("quick", 1, false, 2);
        for (int i = 0; i < 40; i++) n.Frame(0.1, F(true, false, false, false));
        Check(n.State == SaveWatch.Phase.Failed && n.Why.Contains("could not save within"), "a game that never can save fails after the wait");
    }

    static void WatchWhenLoading() {
        var w = new SaveWatch();
        w.Arm("quick", 0, true, 30);
        bool start = false;
        for (int i = 0; i < 50 && !start; i++) start = w.Frame(0.1, F(true, false, false, true, false));
        Check(!start, "when-loading: nothing starts while nobody loads");
        start = w.Frame(0.1, F(true, false, false, true, true));
        Check(start && w.PlayerWasLoading, "when-loading: starts as soon as a player is loading");
        w.Started(null, new[] { 0, 0, 0, 0, 0 });
        w.Frame(0.1, F(false, false, true));
        w.Frame(0.1, F(true, false, false));
        Check(w.State == SaveWatch.Phase.Done && w.Report(new[] { 0, 0, 0, 0, 0 }, null).Contains("started while a player was loading"), "the report says a player was loading");
        var x = new SaveWatch();
        x.Arm("quick", 0, true, 3);
        for (int i = 0; i < 40; i++) x.Frame(0.1, F(true, false, false, true, false));
        Check(x.State == SaveWatch.Phase.Failed && x.Why.Contains("no player started loading"), "when-loading gives up when nobody loads");
    }

    static void Burst() {
        for (int count = 1; count <= 13; count++)
        {
            List<string[]> plan = SaveBurst.Plan(count);
            int dx = 0; bool on = false, paused = false;
            foreach (string[] w in plan)
            {
                if (w[0] == "move") dx += int.Parse(w[2]);
                else if (w[0] == "toggle") on = w[3] == "on";
                else if (w[0] == "pause") paused = true;
                else if (w[0] == "unpause") paused = false;
            }
            if (dx != 0 || !on || paused || plan.Count < count) { Check(false, "plan of " + count + " ends back at the start, toggle on, unpaused (dx " + dx + ", on " + on + ", paused " + paused + ")"); return; }
        }
        Check(true, "every plan of 1 to 13 requests ends back at the start, the toggle on and unpaused");
        Check(SaveBurst.Plan(6).Select(w => w[0]).SequenceEqual(new[] { "move", "toggle", "pause", "move", "toggle", "unpause", "toggle" }), "the order is move, toggle, pause in turn, then what puts it back");

        var b = new SaveBurst();
        Check(b.Report().StartsWith("fail: no burst"), "a report before a burst fails");
        Check(b.Start("", "x", 0, 8, 0.4) != null && b.Start("este", "Fight", 0, 500, 0.4) != null && b.Start("este", "Fight", 0, 8, 0.01) != null, "wrong arguments are refused");
        Check(b.Start("este", "Fight", 1, 2, 0.5) == null && b.Planned == 4 + 1, "2 s every 0.5 s: 4 requests and the unpause that puts it back (" + b.Planned + ")");
        Check(b.Start("este", "Fight", 0, 2, 0.5) != null, "a second burst is refused while one runs");
        var made = new List<string>();
        for (int i = 0; i < 100 && b.Running; i++)
        {
            string[] w = b.Frame(0.1);
            if (w == null) continue;
            made.Add(string.Join(" ", w));
            b.Answer(w[0] == "pause" ? "fail: test" : "ok: done");
        }
        Check(made.Count == 5 && made[0] == "move este 1 0" && made[1] == "toggle este Fight on" && !b.Running && b.Finished, "the requests are made with the unit and toggle filled in (" + string.Join(" | ", made.ToArray()) + ")");
        string rep = b.Report();
        Check(rep.StartsWith("fail: 5 of 5 requests made, 1 failed") && rep.Contains("fail: test"), "a failed request makes the report fail and names it (" + rep + ")");
        var t = new SaveBurst();
        t.Start("este", "Fight", 0.5, 1, 0.5);
        Check(t.Frame(0.2) == null && t.Frame(0.2) == null && t.Frame(0.2) != null, "the first request waits for the start delay");
    }

    static void Later() {
        var l = new BotLater();
        Check(l.Report().StartsWith("fail: nothing was run"), "later-report before anything fails");
        Check(l.Arm(1, new string[0]) != null && l.Arm(-1, new[] { "pause" }) != null && l.Arm(1, new[] { "later", "1", "pause" }) != null, "wrong arguments and a later of a later are refused");
        Check(l.Arm(1, new[] { "recover-ask-save" }) == null && l.Pending && l.Arm(1, new[] { "pause" }) != null, "armed; a second one is refused while it waits");
        Check(l.Report().StartsWith("fail: the later action has not run yet"), "the report fails while it waits (so a retry waits)");
        Check(l.Frame(0.5) == null, "not before its time");
        string[] w = l.Frame(0.6);
        Check(w != null && w[0] == "recover-ask-save" && !l.Pending && l.Frame(5) == null, "runs once, at its time");
        l.Answer("ok: asked");
        Check(l.Report() == "ok: the later action answered: ok: asked", "its answer is reported");
        l.Arm(0, new[] { "x" }); l.Frame(0); l.Answer("skip: nothing here");
        Check(l.Report() == "skip: nothing here", "a skip stays a skip");
        l.Arm(0, new[] { "x" }); l.Frame(0); l.Answer("fail: no");
        Check(l.Report().StartsWith("fail: the later action answered: fail: no"), "a failure stays a failure");
        // "when" (soak 2026-12-08): the action runs on the first frame its condition holds, or is skipped after the limit
        var wl = new BotLater();
        Check(wl.ArmWhen("nonsense", 10, new[] { "x" }) != null && wl.ArmWhen("host-busy", 0, new[] { "x" }) != null && wl.ArmWhen("host-busy", 10, new string[0]) != null, "when: an unknown condition, no time limit or no action is refused");
        Check(wl.ArmWhen("player-busy", 10, new[] { "refuse-players", "test" }) == null && wl.WaitsFor == "player-busy" && wl.Pending, "when: armed, waiting for its condition");
        Check(wl.Frame(3, false) == null && wl.Frame(3, false) == null && wl.Pending, "when: not while the condition does not hold, even past a plain delay's time");
        string[] ww = wl.Frame(0.02, true);
        Check(ww != null && ww[0] == "refuse-players" && !wl.Pending && wl.WaitsFor == null, "when: runs on the first frame the condition holds, once");
        wl.ArmWhen("host-busy", 5, new[] { "game-save", "quick" });
        Check(wl.Frame(4, false) == null && wl.Frame(2, false) == null && !wl.Pending && wl.Report().StartsWith("skip: host-busy did not happen within 5 s"), "when: past the limit the action is dropped and later-report skips (" + wl.Report() + ")");
        Check(wl.Arm(1, new[] { "x" }) == null && wl.Frame(0.5, true) == null && wl.Frame(0.6, false) != null, "a plain later still waits for its time, whatever the condition says");
    }

    static void Rescue() {
        Check(RescueCheck.Verdict(0, 1, false, "a.zks", true, true, 10).StartsWith("ok: rescue save made (1 since the mark)"), "a new rescue save with its file passes");
        Check(RescueCheck.Verdict(0, 1, false, "a.zks", false, true, 10).StartsWith("fail: a rescue save was counted but its file"), "a counted save without its file fails");
        Check(RescueCheck.Verdict(0, 0, true, "", false, true, 10).Contains("still waiting"), "still busy fails (so a retry waits)");
        Check(RescueCheck.Verdict(1, 1, false, "a.zks", true, true, -1).Contains("never lost the host"), "no loss: says so");
        Check(RescueCheck.Verdict(1, 1, false, "a.zks", true, false, 5).Contains("not known to be in step"), "lost while not known in step: no save by design, said so");
        Check(RescueCheck.Verdict(1, 1, false, "a.zks", true, true, 5).Contains("no rescue save was made"), "lost in step but none made: fails");
    }
}

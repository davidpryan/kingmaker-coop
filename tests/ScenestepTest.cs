using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Thread "scenestep" (scan row 2): a joined copy's cutscene steps at the host's pace. Fake ids and times; no ports.</summary>
static class ScenestepTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[scenestep] " + what); if (!ok) failed++; }

    public static int Run() {
        failed = 0;
        try { Messages(); Values(); Matching(); Stepping(); Ending(); Skipping(); Passes(); LettingGo(); Restored(); RestoredWaits(); Housekeeping(); Bot(); Owners(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "SCENESTEP PASSED" : "SCENESTEP: " + failed + " FAILED");
        return failed;
    }

    const string G = "gate1", Guid = "bp1";
    static readonly Scenestep.Verdict Go = Scenestep.Verdict.Go, Hold = Scenestep.Verdict.Hold, Skip = Scenestep.Verdict.Skip, Free = Scenestep.Verdict.Free;

    /// <summary>A joined copy whose cutscene "L" started at t=0 and opened gate G (tracks 0 and 1); the host's "H" started too.</summary>
    static Scenestep Pair(bool hostStarted = true, bool steps = true) {
        var s = new Scenestep();
        s.Activated("L", Guid, G, new[] { 0, 1 }, 0);   // inside Start, before its postfix
        s.LocalStarted("L", Guid, 0.1);
        if (hostStarted) s.HostStarted("H", Guid, "Scene", steps, 0.2);
        return s;
    }

    // n-edge U3: a cutscene that came in the host's save, while the host's tracks wait in its conversation: held, not let
    // go after 10 s, and it follows the host once the host's step comes; let go only after QuietSeconds of silence.
    static void RestoredWaits() {
        var st = new Scenestep();
        double t0 = 100;
        var v0 = st.Next("scene-1", "guid-a", "gate-1", 0, 2, 5, true, t0);
        var v1 = st.Next("scene-1", "guid-a", "gate-1", 0, 2, 5, true, t0 + 10.5);
        st.HostStep(Scenestep.Step("scene-1", "gate-1", 0, 1, 2, false, null), t0 + 30);
        var v2 = st.Next("scene-1", "guid-a", "gate-1", 0, 2, 5, false, t0 + 30.1);
        Check(v0 == Hold, "U3: a restored cutscene is held at first (" + v0 + ")");
        Check(v1 != Free, "U3: not let go after 10 s while a conversation is open here (" + v1 + ", " + st.LastFree + ")");
        Check(v2 == Go, "U3: it follows the host once its step comes (" + v2 + ")");
        var q = new Scenestep();
        q.Next("scene-2", "guid-b", "gate-1", 0, 2, 5, false, t0);
        var w1 = q.Next("scene-2", "guid-b", "gate-1", 0, 2, 5, false, t0 + Scenestep.QuietSeconds - 1);
        var w2 = q.Next("scene-2", "guid-b", "gate-1", 0, 2, 5, false, t0 + Scenestep.QuietSeconds + 1);
        Check(w1 == Hold && w2 == Free && q.LastFree.Contains("came in a save"), "U3: with no step from the host it is let go after " + Scenestep.QuietSeconds + " s, saying why (" + w1 + ", " + w2 + ", '" + q.LastFree + "')");
    }

    static void Step(Scenestep s, int track, int pass, int index, double now, bool skipped = false, string value = null, string scene = "H", string gate = G) {
        s.HostStep(Scenestep.Step(scene, gate, track, pass, index, skipped, value), now);
    }

    static void Messages() {
        var v = Scenestep.Step("H", G, 2, 3, 4, true, "d:1.5");
        Check(v["s"] == "H" && v["g"] == G && v["t"] == "2" && v["p"] == "3" && v["i"] == "4" && v["k"] == "1" && v["v"] == "d:1.5", "the step message carries scene, gate, track, pass, index, skipped and value");
        var plain = Scenestep.Step("H", G, 0, 1, 0, false, null);
        Check(!plain.ContainsKey("k") && !plain.ContainsKey("v"), "no skipped flag or value when there is none");
        var s = new Scenestep();
        Check(!s.HostStep(new Dictionary<string, string> { { "s", "H" } }, 0), "a step without its fields is refused");
        Check(!s.HostStep(new Dictionary<string, string> { { "s", "H" }, { "g", G }, { "t", "x" }, { "p", "1" }, { "i", "0" } }, 0), "a step with a bad number is refused");
        Check(!s.HostStep(null, 0) && s.StepsHeard == 0, "nothing: refused, not counted");
    }

    static void Values() {
        float f;
        Check(Scenestep.ParseValue(Scenestep.Value("d", 2.75f), "d", out f) && f == 2.75f, "a delay value round-trips");
        Check(Scenestep.ParseValue(Scenestep.Value("a", 0.1f), "a", out f) && f == 0.1f, "an animation time round-trips exactly (R format)");
        Check(!Scenestep.ParseValue(Scenestep.Value("a", 1f), "d", out f), "a value of another kind is not taken");
        Check(!Scenestep.ParseValue("d:NaN", "d", out f) && !Scenestep.ParseValue("d:", "d", out f) && !Scenestep.ParseValue(null, "d", out f), "NaN, empty and nothing are refused");
    }

    static void Matching() {
        var s = Pair(hostStarted: false);
        Check(s.Next("L", Guid, G, 0, 0, 3, false, 1) == Hold, "before the host starts the same cutscene the track holds");
        Check(s.Driven("L", Guid, 1), "and the cutscene counts as driven while it waits");
        s.HostStarted("H", Guid, "Scene", true, 2);
        Step(s, 0, 1, 0, 2.1);
        Check(s.Next("L", Guid, G, 0, 0, 3, false, 2.2) == Go && s.Matched == 1, "once the host's start and first step arrive, the scenes match and the first command starts");

        // two of the same blueprint: the oldest unmatched one is taken, running before ended
        var t = new Scenestep();
        t.HostStarted("H1", Guid, "S", true, 0); t.HostEnded("H1", 1);
        t.HostStarted("H2", Guid, "S", true, 2);
        t.HostStarted("H3", Guid, "S", true, 3);
        t.LocalStarted("A", Guid, 4); t.Activated("A", Guid, G, new[] { 0 }, 4);
        t.LocalStarted("B", Guid, 4); t.Activated("B", Guid, G, new[] { 0 }, 4);
        Step(t, 0, 1, 0, 5, scene: "H3");
        t.Next("A", Guid, G, 0, 0, 2, false, 5);
        t.Next("B", Guid, G, 0, 0, 2, false, 5);
        Check(t.Next("B", Guid, G, 0, 0, 2, false, 5) == Go && t.Next("A", Guid, G, 0, 0, 2, false, 5) == Hold, "the first local one took the oldest running host one (H2), the second H3");

        // another blueprint never matches
        var u = new Scenestep();
        u.HostStarted("H", "other", "O", true, 0);
        u.LocalStarted("L", Guid, 0); u.Activated("L", Guid, G, new[] { 0 }, 0);
        Check(u.Next("L", Guid, G, 0, 0, 2, false, 5) == Hold && u.Matched == 0, "a host cutscene of another blueprint is not this one");
        Check(u.Next("L", Guid, G, 0, 0, 2, false, Scenestep.MatchWaitSeconds + 0.5) == Free && u.Unmatched == 1, "after the wait, unmatched: plays on by itself");
        Check(u.FreeWhy("L") != null && u.FreeWhy("L").Contains("did not start"), "and says why (" + u.FreeWhy("L") + ")");
        Check(u.Next("L", Guid, G, 0, 1, 2, false, 20) == Free && u.Freed == 1, "stays free, said once");
        Check(!u.Driven("L", Guid, 20), "no longer driven");
        Check(u.TakeSaid().Count == 1 && u.TakeSaid().Count == 0, "one line to log, taken once");
    }

    static void Stepping() {
        var s = Pair();
        Check(s.Next("L", Guid, G, 0, 0, 3, false, 1) == Hold, "the host's track has not started: hold");
        Step(s, 0, 1, 0, 1.5, value: Scenestep.Value("d", 2.5f));
        Check(s.Next("L", Guid, G, 0, 0, 3, false, 1.6) == Go, "the host started command 0: go");
        Check(s.HostValue("L", G, 0, 0, 1.6) == "d:2.5" && s.ValuesUsed == 1, "and its random wait is there for this copy's command 0");
        Check(s.HostValue("L", G, 0, 1, 1.6) == null, "no value for a command the host has not sent one for");
        Check(s.Next("L", Guid, G, 0, 1, 3, false, 2) == Hold, "command 1 waits for the host's");
        Check(s.Next("L", Guid, G, 1, 0, 3, false, 2) == Hold, "another track waits for its own progress, not track 0's");
        Step(s, 0, 1, 2, 4);
        Check(s.Next("L", Guid, G, 0, 1, 3, false, 4.1) == Go && s.Next("L", Guid, G, 0, 2, 3, false, 4.2) == Go, "the host is at 2: commands 1 and 2 go at once here (catching up)");
        Check(s.LongestHold >= 2, "the longest hold is measured (" + s.LongestHold + ")");
        Step(s, 0, 1, 1, 4.3);
        Check(s.Next("L", Guid, G, 0, 2, 3, false, 4.4) == Go, "a late, older step never moves the host's index back");
    }

    static void Ending() {
        var s = Pair();
        Step(s, 0, 1, 1, 1);
        Check(s.Next("L", Guid, G, 0, 2, 2, false, 1) == Hold, "the track's end waits until the host's track ended (gates open in the host's order)");
        Step(s, 0, 1, 2, 2);
        Check(s.Next("L", Guid, G, 0, 2, 2, false, 2) == Go, "the host's track ended: end it here");
        s.HostEnded("H", 3);
        Check(s.Next("L", Guid, G, 1, 0, 2, false, 3) == Free && s.FreeWhy("L").Contains("finished"), "the host finished the cutscene before this track got there: play on (the catch-up stops it later)");
        Check(!s.Driven("L", Guid, 3), "no longer driven");
    }

    static void Skipping() {
        var s = Pair();
        Step(s, 1, 1, 2, 1, skipped: true);
        Check(s.Next("L", Guid, G, 1, 0, 2, false, 1) == Skip && s.Skips == 1, "the host's gate stopped track 1: skip it here too");
        Step(s, 0, 1, 0, 1);
        Check(s.Next("L", Guid, G, 0, 0, 2, false, 1) == Go, "the track the host kept goes");
        var t = Pair();
        Step(t, 1, 1, 2, 1, skipped: true);
        Check(t.Next("L", Guid, G, 1, 1, 2, false, 1) == Go, "a track already running here is not skipped half-way (it runs to the host's end)");
    }

    static void Passes() {
        var s = Pair();
        Step(s, 0, 1, 2, 1);
        Check(s.Next("L", Guid, G, 0, 2, 2, false, 1) == Go, "pass 1 ends");
        int[] p = s.Activated("L", Guid, G, new[] { 0, 1 }, 2);
        Check(p.Length == 2 && p[0] == 2 && p[1] == 2, "the gate opens again: second pass of its tracks");
        Check(s.Next("L", Guid, G, 0, 0, 2, false, 2) == Hold, "pass 2 does not take pass 1's progress");
        Step(s, 0, 2, 0, 3);
        Check(s.Next("L", Guid, G, 0, 0, 2, false, 3) == Go, "the host's pass 2 step lets it go");
        Check(s.Pass("L", Guid, G, 0, 3) == 2 && s.Pass("L", Guid, "other", 0, 3) == 0, "pass numbers per gate and track");
        Check(s.Activated(null, Guid, G, new[] { 0 }, 3)[0] == 0 && s.Activated("L", Guid, G, null, 3).Length == 0, "nothing in, nothing counted");
    }

    static void LettingGo() {
        var s = Pair();
        Step(s, 0, 1, 0, 1);
        Check(s.Next("L", Guid, G, 0, 1, 3, false, 2) == Hold, "held for command 1");
        Check(s.Next("L", Guid, G, 0, 1, 3, false, 50) == Hold, "still held 49 s later");
        Check(s.Next("L", Guid, G, 0, 1, 3, true, 70) == Hold, "a conversation open here: the host's silence does not count");
        Check(s.Next("L", Guid, G, 0, 1, 3, false, 100) == Hold, "less than the quiet time since the conversation");
        Check(s.Next("L", Guid, G, 0, 1, 3, false, 131) == Free && s.FreeWhy("L").Contains("no step"), "the host made no step for the quiet time: play on");

        var off = Pair(steps: false);
        Check(off.Next("L", Guid, G, 0, 0, 2, false, 1) == Free && off.FreeWhy("L").Contains("no steps"), "a host that sends no steps: play on at once");

        // steps before the start message: the host does send steps
        var early = new Scenestep();
        early.LocalStarted("L", Guid, 0); early.Activated("L", Guid, G, new[] { 0 }, 0);
        Step(early, 0, 1, 0, 0.5);
        early.HostStarted("H", Guid, "S", true, 0.6);
        Check(early.Next("L", Guid, G, 0, 0, 2, false, 0.7) == Go, "a step that came before the host's start message still counts");
    }

    static void Restored() {
        // This copy loaded the host's save mid-cutscene: same entity id, no start here.
        var s = new Scenestep();
        s.HostStarted("H", Guid, "S", true, 0);
        s.Activated("H", Guid, G, new[] { 0 }, 0);   // (the host's own count, on the host; here only to show ids do not clash)
        var c = new Scenestep();
        c.HostStarted("H", Guid, "S", true, 0);
        Step(c, 0, 3, 1, 1);
        Check(c.Pass("H", Guid, G, 0, 2) == 3, "a cutscene that came in the host's save takes the host's pass for a track it has not seen open");
        Check(c.Next("H", Guid, G, 0, 1, 3, false, 2) == Go && c.Matched == 1 && c.LastMatch.Contains("save"), "and matches the host's by its id");
        Check(c.Next("H", Guid, G, 0, 2, 3, false, 2) == Hold, "then follows the host's steps");
    }

    static void Housekeeping() {
        var s = Pair();
        s.HostEnded("H", 1);
        s.Tick(1 + Scenestep.KeepSeconds + 1);
        Check(s.HostScenes == 0, "an ended host cutscene is forgotten after the keep time");
        Check(s.LocalScenes == 1, "a local one is kept: a track may wait minutes and its pass numbers must last");
        s.Tick(Scenestep.IdleKeepSeconds + 10);
        Check(s.LocalScenes == 0, "one not looked at for the idle keep time goes");
        var q = Pair();
        Step(q, 0, 1, 0, 1);
        q.Tick(1 + Scenestep.KeepSeconds * 3);
        Check(q.HostScenes == 1 && q.Pass("L", Guid, G, 0, 400) == 1, "a running host cutscene quiet for minutes is kept, and so is the pass here");
        for (int i = 0; i < Scenestep.MaxLocal + 5; i++) q.LocalStarted("X" + i, Guid, 500 + i);
        q.Tick(1000);
        Check(q.LocalScenes == Scenestep.MaxLocal, "at most " + Scenestep.MaxLocal + " local cutscenes kept (least recently seen out)");
        var t = new Scenestep();
        for (int i = 0; i < Scenestep.MaxScenes + 10; i++) t.HostStarted("H" + i, Guid, "S", true, i);
        Check(t.HostScenes == Scenestep.MaxScenes, "at most " + Scenestep.MaxScenes + " host cutscenes kept");
        var u = Pair();
        Step(u, 0, 1, 0, 1);
        u.Next("L", Guid, G, 0, 0, 2, false, 1);
        u.LocalEnded("L");
        Check(u.LocalScenes == 0, "a local end forgets it");
        u.LocalStarted("L2", Guid, 2); u.Activated("L2", Guid, G, new[] { 0 }, 2);
        Check(u.Next("L2", Guid, G, 0, 0, 2, false, 2) == Go, "the host's cutscene is free again for the next local one of its blueprint");
        u.Reset();
        Check(u.HostScenes == 0 && u.LocalScenes == 0 && u.Matched == 0 && u.StepsHeard == 0, "reset clears everything");
        // Start again of the same entity later is a new run
        var w = Pair();
        Step(w, 0, 1, 0, 1);
        w.Next("L", Guid, G, 0, 0, 2, false, 1);
        w.LocalStarted("L", Guid, 30);
        w.Activated("L", Guid, G, new[] { 0 }, 30);
        Check(w.Pass("L", Guid, G, 0, 30) == 1, "the same entity started again later counts its passes from the start");
    }

    static void Bot() {
        var s = Pair();
        Check(s.BotAnswer(true, false, true).StartsWith("skip:"), "bot: switch off: skip");
        Check(s.BotAnswer(true, true, false).StartsWith("skip:"), "bot: the host: skip");
        Check(s.BotAnswer(true, true, true).StartsWith("fail:"), "bot: nothing matched yet: fail (retry)");
        Step(s, 0, 1, 0, 1);
        s.Next("L", Guid, G, 0, 0, 2, false, 1);
        string ok = s.BotAnswer(true, true, true);
        Check(ok.StartsWith("ok:") && ok.Contains("went 1"), "bot: matched and stepped: ok (" + ok + ")");
        s.HostEnded("H", 2);
        s.Next("L", Guid, G, 1, 0, 2, false, 2);
        Check(s.BotAnswer(true, true, true).StartsWith("fail:") && s.BotAnswer(false, true, true).StartsWith("ok:"), "bot: one let go: synced fails, the plain report still answers");
        s.ResetCounters();
        Check(s.Freed == 0 && s.Matched == 0 && s.BotAnswer(true, true, true).StartsWith("fail: no cutscene"), "bot: reset between rounds clears the counters only");
        Check(s.FreeWhy("L") != null, "and keeps what it knows about the cutscenes");
    }

    static void Owners() {
        bool listed = false;
        foreach (var f in FeatureSwitches.OptIn) if (f.Name == FeatureSwitches.SceneSteps) listed = f.On;
        Check(listed, "the switch is listed with the opt-ins, on by default");
    }
}

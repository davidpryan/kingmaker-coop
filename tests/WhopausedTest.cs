using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using KingmakerCoop;

/// <summary>Thread "whopaused" (issue #35, the naming part): who paused, said on the copies that did not. LifeRig, no ports.</summary>
static class WhopausedTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[whopaused] " + what); if (!ok) failed++; }

    public static int Run() {
        try { HostOnly(); Units(); Flow(); AutoFlow(); AutoRelay(); Crossing(); PressBeforeMessage(); HoldUnits(); HoldFlow(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.WhoPaused, true); FeatureSwitches.Set(FeatureSwitches.HoldSlow, true); }
        Console.WriteLine(failed == 0 ? "WHOPAUSED PASSED" : "WHOPAUSED: " + failed + " FAILED");
        return failed;
    }

    /// <summary>#450 item 3, #217 step 4 (switch "autopausehost"): which of a joined copy's own auto-pauses are left to the host.</summary>
    static void HostOnly()
    {
        Check(AutopauseRules.LeaveToHost(true, true, false, true), "#450: a joined copy's auto-pause on a fight event (a copy of the host's) is left to the host");
        Check(!AutopauseRules.LeaveToHost(true, true, true, true), "#450: the joined player's own window losing focus still pauses");
        Check(!AutopauseRules.LeaveToHost(false, true, false, true), "#450: the host's own auto-pause pauses everyone as before");
        Check(!AutopauseRules.LeaveToHost(true, false, false, true), "#450: with autopausehost off the joined copy's auto-pause pauses as before");
        Check(!AutopauseRules.LeaveToHost(true, true, false, false), "#450: a check whose option is off is not counted (nothing would pause)");
        Check(FeatureSwitches.All.Any(f => f.Name == FeatureSwitches.AutopauseHost && f.On && !f.OptIn && f.Side == "client"), "#450: switch autopausehost is there, on by default, a joined copy's");
    }

    /// <summary>#342 (#35, order of events): the host pauses and unpauses at once while the client's own pause is on its
    /// way. The host's order is host pause, host unpause, client pause: all end paused. The client, whose pause crossed the
    /// host's two changes, ignores them and waits for its own echo, so its game never unpauses in between.</summary>
    static void Crossing()
    {
        var r = new LifeRig(0.2);
        r.H.ReadySaveMinutes = 0;
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 20);
        r.Step(3);
        bool calm = !r.HG.Paused && !r.CG.Paused;
        r.HG.Paused = true; r.Step(0.05);
        r.HG.Paused = false; r.Step(0.05);
        r.CG.Paused = true;   // before the host's pause reaches it (0.2 s each way)
        int offBefore = r.CG.PausesOff;
        r.Step(3);
        Check(joined && calm && r.HG.Paused && r.CG.Paused, "#342: crossing pause changes end with both paused, in the host's order (host " + r.HG.Paused + ", client " + r.CG.Paused + ")");
        Check(r.CG.PausesOff == offBefore, "#342: the client's game is not unpaused by the host's changes that crossed its own pause (" + (r.CG.PausesOff - offBefore) + " unpause(s))");
    }

    /// <summary>A pause pressed on a joined copy in the frame a Pause message reaches it (the echo of that player's own
    /// earlier unpause, or another player's change) is not overwritten by the message: it is sent, and the host's order
    /// of events decides. Four copies on an in-memory hub, updated one by one by hand, so which copy hears what in which
    /// frame is fixed (no ports, no threads, no timing luck).</summary>
    static void PressBeforeMessage()
    {
        var hub = new ManyHost();
        var games = new List<LifeGame>();
        var all = new List<Session>();
        string[] names = { "Hosty", "Bob", "Carol", "Dan" };
        for (int i = 0; i < names.Length; i++)
        {
            var g = new LifeGame("pbm-" + i); var s = new Session(g) { AutoSendSaves = false, ReadySaveMinutes = 0 };
            if (i == 0) s.StartHost(hub, names[i], "hosting"); else s.Join(hub.Connect(), names[i], "joining");
            games.Add(g); all.Add(s);
        }
        Action<Session> up = s => { LifeGame.Clock += 0.02; s.Update(0.02f); };
        Action<double> step = secs => { for (double e = 0; e < secs; e += 0.02) foreach (Session s in all) up(s); };
        for (int i = 0; i < 300 && !all.Skip(1).All(s => s.Welcomed); i++) step(0.1);
        step(2);
        Session host = all[0], bob = all[1], carol = all[2];
        LifeGame hg = games[0], bg = games[1], cg = games[2];
        Func<bool> same = () => games.All(g => g.Paused == bg.Paused);
        Func<string> states = () => string.Join(" ", games.Select((g, i) => names[i] + "=" + (g.Paused ? "paused" : "running")).ToArray());
        Check(all.Skip(1).All(s => s.Welcomed) && !games.Any(g => g.Paused), "press before message: four copies joined, nobody paused (" + states() + ")");

        // 1. Bob pauses, then unpauses; the host's echo of his unpause is on its way back when he pauses again.
        bg.Paused = true; step(1);
        bool allPaused = games.All(g => g.Paused);
        bg.Paused = false; up(bob);   // Bob's unpause goes to the host
        up(host);                     // the host applies it and relays it to everyone, Bob too (his echo)
        bg.Paused = true;             // Bob presses pause before his copy's next frame, in which the echo is taken
        up(bob); up(carol); up(all[3]); up(host);
        step(1);
        Check(allPaused && bg.Paused && hg.Paused && same(), "press before message: a pause pressed while the echo of the player's own unpause is in flight is kept on every copy (" + states() + ")");
        Check(hg.Logs.Count(l => l == "Co-op: Paused by Bob") == 2, "press before message: the host heard Bob's second pause (" + hg.Logs.Count(l => l == "Co-op: Paused by Bob") + " \"Paused by Bob\" lines)");

        // 2. Another player's quick unpause-pause-unpause reaches Bob in one frame, the one in which Bob presses pause.
        cg.Paused = false; up(carol); up(host); step(1);   // everyone running again (Carol unpaused)
        bool running = !games.Any(g => g.Paused);
        cg.Paused = true; up(carol); cg.Paused = false; up(carol);   // Carol pauses and unpauses at once
        up(host);                     // the host applies both and relays them; Bob has not taken them yet
        bg.Paused = true;             // Bob presses pause
        up(bob); up(carol); up(all[3]); up(host);
        step(1);
        Check(running && bg.Paused && hg.Paused && same(), "press before message: a pause pressed in the frame another player's changes arrive is sent; the host's order (Carol's, then Bob's) holds on every copy (" + states() + ")");
        foreach (Session s in all) s.Stop();
    }

    static void Flow()
    {
        FeatureSwitches.Set(FeatureSwitches.WhoPaused, true);
        var r = new LifeRig();
        r.H.ReadySaveMinutes = 0;
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 20);
        Check(joined, "the client joined (" + r.C.Phase + ")");
        r.Step(3);
        Check(r.C.PauseByNotice == "" && r.H.PauseByNotice == "", "nothing said before any pause");

        r.HG.Paused = true;
        r.Until(() => r.CG.Paused, 2);
        Check(r.CG.Paused && r.C.PauseByNotice == "Paused by H" && r.C.PauseBySerial == 1, "the host pauses: the client is told who (" + r.C.PauseByNotice + ")");
        Check(r.H.PauseByNotice == "", "the host is not told about its own pause");
        r.Step(1);
        r.CG.Paused = false;
        r.Until(() => !r.HG.Paused, 2);
        Check(!r.HG.Paused && r.H.PauseByNotice == "Unpaused by C" && r.C.PauseBySerial == 1, "the client unpauses: the host is told who (" + r.H.PauseByNotice + "), the client says nothing about its own");
        Check(r.CG.Logs.Count(l => l == "Co-op: Paused by H") == 1 && r.HG.Logs.Count(l => l == "Co-op: Unpaused by C") == 1, "each is logged once");
        r.Step(2);

        // The host's loading pause: its own note explains it, so no "Paused by" line.
        int before = r.C.PauseBySerial;
        r.CG.LoadFor(6);
        r.Step(4);
        bool hostPausedForLoad = r.HG.Paused;
        r.Step(8);
        Check(hostPausedForLoad, "the host paused while the client loaded (the loading pause)");
        r.Until(() => !r.HG.Paused && !r.CG.Paused, 10);
        Check(r.C.PauseBySerial == before, "the loading pause and its end are not announced as someone's (" + r.C.PauseByNotice + ", " + (r.C.PauseBySerial - before) + " new)");
        r.Step(2);

        // Switched off: nothing said.
        FeatureSwitches.Set(FeatureSwitches.WhoPaused, false);
        int serial = r.C.PauseBySerial;
        r.HG.Paused = true; r.Until(() => r.CG.Paused, 2);
        Check(r.CG.Paused && r.C.PauseBySerial == serial, "switched off: the pause still arrives, nothing is said");
        FeatureSwitches.Set(FeatureSwitches.WhoPaused, true);
        r.HG.Paused = false; r.Until(() => !r.CG.Paused, 2);
        Check(r.C.PauseByNotice == "Unpaused by H", "switched on again: said again");
        r.Stop();
    }

    // #217 step 2: the wording and the notes, without a session.
    static void Units()
    {
        Check(AutoPauseNotes.Line(true, "Bob", false, "x") == "Paused by Bob" && AutoPauseNotes.Line(false, "Bob", true, "x") == "Unpaused by Bob",
            "#217: a pause without a note, and any unpause, keep the old wording");
        Check(AutoPauseNotes.Line(true, "Bob", true, "") == "Paused by Bob's auto-pause" && AutoPauseNotes.Line(true, "Bob", true, "Valerie") == "Paused by Bob's auto-pause (Valerie)",
            "#217: an auto-pause says so, with the character when there is one");
        Check(AutoPauseNotes.Line(true, "Bob", true, "a\nb" + new string('x', 80)).Length <= "Paused by Bob's auto-pause ()".Length + AutoPauseNotes.MaxWho && !AutoPauseNotes.Line(true, "Bob", true, "a\nb").Contains("\n"),
            "#217: the character name is cut to " + AutoPauseNotes.MaxWho + " characters, control characters removed");
        var v = AutoPauseNotes.Values(3, "Valerie");
        Check(AutoPauseNotes.By(v) == 3 && AutoPauseNotes.Who(v) == "Valerie" && AutoPauseNotes.By(new Dictionary<string, string>()) == -1 && AutoPauseNotes.By(null) == -1,
            "#217: the note's values read back; a note without 'by' names nobody");
        var n = new AutoPauseNotes(); string who;
        n.Note(2, "Amiri", 10);
        Check(n.Take(2, 10.5, out who) && who == "Amiri", "#217: a note taken within a second names the character");
        Check(!n.Take(2, 10.6, out who), "#217: and is used once");
        n.Note(2, "Amiri", 10);
        Check(!n.Take(1, 10.2, out who) && !n.Take(2, 11.5, out who) && !n.Take(2, 11.6, out who), "#217: another player's note does not count; a note older than a second is dropped");
    }

    // #217 step 2: through a session (LifeRig, no ports): host and client both ways, the reverse order, a note without a pause.
    static void AutoFlow()
    {
        FeatureSwitches.Set(FeatureSwitches.WhoPaused, true);
        var r = new LifeRig();
        r.H.ReadySaveMinutes = 0;
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 20);
        Check(joined, "#217: the client joined (" + r.C.Phase + ")");
        r.Step(3);

        r.C.NoteOwnAutoPause("Valerie"); r.CG.Paused = true;
        r.Until(() => r.HG.Paused, 2);
        Check(r.HG.Paused && r.H.PauseByNotice == "Paused by C's auto-pause (Valerie)", "#217: the client's auto-pause is named on the host (" + r.H.PauseByNotice + ")");
        Check(r.CG.Logs.Count(l => l.Contains("this copy's auto-pause paused the game")) == 1, "#217: the client logs that it told the others, once");
        r.Step(1);
        r.CG.Paused = false; r.Until(() => !r.HG.Paused, 2);
        Check(r.H.PauseByNotice == "Unpaused by C", "#217: the unpause after it is an ordinary line (" + r.H.PauseByNotice + ")");
        r.Step(1);

        r.H.NoteOwnAutoPause(""); r.H.NoteOwnAutoPause("again"); r.HG.Paused = true;
        r.Until(() => r.CG.Paused, 2);
        Check(r.CG.Paused && r.C.PauseByNotice == "Paused by H's auto-pause", "#217: the host's auto-pause is named on the client, the first note of that change counts (" + r.C.PauseByNotice + ")");
        Check(r.HG.Logs.Count(l => l.Contains("this copy's auto-pause paused the game")) == 1, "#217: a second auto-pause in the same change is not sent again");
        r.Step(1);
        int sent = r.HG.Logs.Count(l => l.Contains("this copy's auto-pause paused the game"));
        r.H.NoteOwnAutoPause("x");
        Check(r.HG.Logs.Count(l => l.Contains("this copy's auto-pause paused the game")) == sent, "#217: an auto-pause while already paused sends nothing (no Pause message would follow)");
        r.HG.Paused = false; r.Until(() => !r.CG.Paused, 2);
        r.Step(1);

        // a note whose pause does not come within a second: the later key press is an ordinary pause
        r.C.NoteOwnAutoPause("Linzi");
        r.Step(2);
        r.CG.Paused = true; r.Until(() => r.HG.Paused, 2);
        Check(r.H.PauseByNotice == "Paused by C", "#217: a note without its pause within a second is dropped (" + r.H.PauseByNotice + ")");
        // the reverse order (should not happen on one connection): the note right after rewrites that line once
        int serial = r.H.PauseBySerial;
        r.H.OnAutoPauseNote(r.C.LocalId, "Linzi");
        Check(r.H.PauseByNotice == "Paused by C's auto-pause (Linzi)" && r.H.PauseBySerial == serial + 1, "#217: a note right after its pause rewrites the line (" + r.H.PauseByNotice + ")");
        r.H.OnAutoPauseNote(r.C.LocalId, "Linzi");
        Check(r.H.PauseBySerial == serial + 1, "#217: only once");
        r.CG.Paused = false; r.Until(() => !r.HG.Paused, 2);
        r.Step(2);
        r.CG.Paused = true; r.Until(() => r.HG.Paused, 2);
        Check(r.H.PauseByNotice == "Paused by C", "#217: the note used by the rewrite does not label the next pause (" + r.H.PauseByNotice + ")");
        r.Step(2);
        serial = r.H.PauseBySerial;
        r.H.OnAutoPauseNote(r.C.LocalId, "late");
        Check(r.H.PauseBySerial == serial, "#217: a note more than a second after the pause rewrites nothing");
        r.CG.Paused = false; r.Until(() => !r.HG.Paused, 2);
        r.Stop();
    }

    // #217 step 2: three players over loopback: the host passes a client's note on before the pause, named by the sender's id.
    static void AutoRelay()
    {
        const int port = 11991;
        var hg = new FakeGame("host"); var ag = new FakeGame("a"); var bg = new FakeGame("b");
        var host = new Session(hg); var a = new Session(ag); var b = new Session(bg);
        host.AutoSendSaves = false;
        try
        {
            host.StartHost(port, "Hosty");
            a.Join("127.0.0.1", port, "Alice"); Pump(host, a);
            b.Join("127.0.0.1", port, "Bob"); Pump(host, a, b);
            Check(a.Welcomed && b.Welcomed, "#217: three players joined");
            a.NoteOwnAutoPause("Valerie"); ag.Paused = true;
            Pump(host, a, b);
            Check(hg.Paused && bg.Paused, "#217: Alice's pause reached everyone");
            Check(host.PauseByNotice == "Paused by Alice's auto-pause (Valerie)" && b.PauseByNotice == "Paused by Alice's auto-pause (Valerie)",
                "#217: the host and the other client name Alice's auto-pause (" + host.PauseByNotice + " / " + b.PauseByNotice + ")");
            Check(a.PauseByNotice == "", "#217: Alice is not told about her own");
        }
        finally { a.Stop(); b.Stop(); host.Stop(); }
    }

    static void Pump(params Session[] s) { for (int i = 0; i < 40; i++) { foreach (var x in s) x.Update(0.05f); TW.Nap(10); } }
    /// <summary>#380: who holds the hold-to-play key (game-free).</summary>
    static void HoldUnits()
    {
        var h = new HoldSlow();
        Check(HoldSlow.Scale == 0.6f && HoldSlow.Percent == "60%", "#380: the game's own slowed speed (UnpauseController.Tick in 2.1.7b: 0.6)");
        Check(h.Note(2, true, 10) && !h.Note(2, true, 11) && h.AnyOther(0, 11) && !h.AnyOther(2, 11) && h.Count(0, 11) == 1, "#380: a hold is noted once, counts for the others, not for the holder itself");
        Check(h.AnyOther(0, 11 + HoldSlow.ExpireSeconds) && !h.AnyOther(0, 11.1 + HoldSlow.ExpireSeconds), "#380: a hold not repeated is forgotten " + HoldSlow.ExpireSeconds + " s after its last note");
        Check(h.Note(2, true, 30) && h.Note(3, true, 30) && h.Count(0, 30) == 2 && h.Note(2, false, 31) && h.Count(0, 31) == 1 && !h.Note(2, false, 32), "#380: two holders; one lets go, the other still counts; a second release changes nothing");
        Check(!h.AnyOther(0, 29), "#380: a clock from before the note (a new session) does not count it");
        h.Forget(3);
        Check(!h.AnyOther(0, 31), "#380: a player gone is forgotten");
        h.Note(4, true, 40); h.Clear();
        Check(!h.AnyOther(0, 40), "#380: cleared with the session");
        var v = HoldSlow.Values(7, true);
        Check(HoldSlow.By(v) == 7 && HoldSlow.Held(v) && !HoldSlow.Held(HoldSlow.Values(7, false)) && !HoldSlow.Held(null) && HoldSlow.By(null) == -1, "#380: the note's values");
        Check(FeatureSwitches.OptIn.Any(f => f.Name == FeatureSwitches.HoldSlow && f.Side == "both" && f.Default), "#380: the switch 'holdslow' is opt-in and on by default");
    }

    /// <summary>#380: one player holds the key; the other copy runs at the same slowed speed while they do.</summary>
    static void HoldFlow()
    {
        FeatureSwitches.Set(FeatureSwitches.HoldSlow, false);
        var r = new LifeRig();
        r.H.ReadySaveMinutes = 0;
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 20);
        r.Step(2);
        bool cHold = false, hHold = false;
        r.EachTick = () => { r.C.NoteOwnHold(cHold); r.H.NoteOwnHold(hHold); };
        cHold = true; r.Step(2);
        Check(joined && r.H.HoldScale == 0f && r.C.HoldScale == 0f, "#380: switched off: the client's hold slows nobody else (the old behaviour)");
        cHold = false; r.Step(1);

        FeatureSwitches.Set(FeatureSwitches.HoldSlow, true);
        cHold = true; r.Step(1);
        Check(r.H.HoldScale == HoldSlow.Scale && r.H.HoldersNow == 1 && r.C.HoldScale == 0f, "#380: the client holds the key: the host's copy runs at 0.6, the client's own game sets its own (host " + r.H.HoldScale + ", client " + r.C.HoldScale + ")");
        Check(r.HG.Logs.Any(l => l.StartsWith("Co-op: C holds the hold-to-play key: this copy plays at 60% speed")), "#380: said in the host's log");
        r.Step(HoldSlow.ExpireSeconds * 2);
        Check(r.H.HoldScale == HoldSlow.Scale, "#380: a long hold stays (repeated every " + HoldSlow.RefreshSeconds + " s)");
        int sent = r.CG.Logs.Count(l => l.Contains("the hold-to-play key; the others are told"));
        cHold = false; r.Step(1);
        Check(r.H.HoldScale == 0f && r.H.HoldersNow == 0 && sent == 1, "#380: let go: the host is back to the game's own speed at once");

        hHold = true; r.Step(1);
        Check(r.C.HoldScale == HoldSlow.Scale && r.H.HoldScale == 0f, "#380: the host holds it: the client's copy runs at 0.6");
        hHold = false; r.Step(1);
        Check(r.C.HoldScale == 0f, "#380: and back to full speed on release");

        // a release that never arrives: the hold ends by itself
        cHold = true; r.Step(1);
        r.EachTick = null;   // the client's copy says nothing more (a lost connection, a crash)
        r.Step(HoldSlow.ExpireSeconds + 1);
        Check(r.H.HoldScale == 0f, "#380: a hold not repeated ends on its own after " + HoldSlow.ExpireSeconds + " s");

        // switched off while held: the hold is ended for the others
        r.EachTick = () => { r.C.NoteOwnHold(cHold); r.H.NoteOwnHold(hHold); };
        r.Step(1);
        Check(r.H.HoldScale == HoldSlow.Scale, "#380: held again");
        FeatureSwitches.Set(FeatureSwitches.HoldSlow, false);
        r.Step(1);
        FeatureSwitches.Set(FeatureSwitches.HoldSlow, true);
        Check(r.H.HoldersNow == 0, "#380: switched off on the holder's copy: the others are told it let go");
        FeatureSwitches.Set(FeatureSwitches.HoldSlow, false);
        r.EachTick = null;
        r.Stop();
    }
}

using System;
using System.IO;
using KingmakerCoop;

/// <summary>Verify round 2, scenario "turns" (q931x001): a turn-based fight the game never set up on a copy is set up the
/// game's own way. No network, no game: the controller is a small fake with the game's rules (src/Tbstart.cs header).</summary>
static class TbstartTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[tbstart] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Replay(); Healthy(); Tries(); Words(); Wiring(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "TBSTART PASSED" : "TBSTART: " + failed + " FAILED");
        return failed;
    }

    /// <summary>The game's CombatController as far as this matters [IL 2.1.7b]: subscribed only while Default is on top
    /// of the mode stack; Enable is a no-op when already enabled; HandleCombatStart fills the units and the round.</summary>
    sealed class FakeController {
        public bool Subscribed = true, Enabled, Initialized; public int Units, Round;
        public bool ThrowInStart;
        public int PartyUnitsInCombat = 8;
        public void HandleCombatStart() { if (ThrowInStart) throw new InvalidOperationException("thrown in HandleCombatStart"); Units = PartyUnitsInCombat; Round = 1; Initialized = true; }
        public void Reset(bool tryInit, bool settingOn, bool partyInCombat) { if (tryInit && settingOn && partyInCombat) HandleCombatStart(); else if (Initialized) { Units = 0; Round = 0; Initialized = false; } }
        public void ModeSwitch(bool on, bool partyInCombat) { if (!Subscribed) return; if (on) { if (Enabled) return; try { Reset(true, true, partyInCombat); Enabled = true; } catch (Exception) { /* EventBus swallows it */ } } else Enabled = false; }
        public void PartyCombat(bool start, bool settingOn) { if (!Subscribed) return; try { Reset(start, settingOn, start); } catch (Exception) { } }
        public void Activate(bool settingOn, bool partyInCombat) { Subscribed = true; ModeSwitch(settingOn, partyInCombat); }
    }

    /// <summary>Drives the rule against the fake for a number of frames; returns true when the fight ends up set up.</summary>
    static bool Run(TbstartRule rule, FakeController cc, double from, double to, bool inTb)
    {
        for (double t = from; t <= to; t += 0.1)
            if (rule.Tick(true, inTb, TbstartRule.SetUp(cc.Initialized, cc.Units), t))
                try { cc.Reset(true, true, true); } catch (Exception) { }
        return TbstartRule.SetUp(cc.Initialized, cc.Units);
    }

    static void Replay()
    {
        // q931x001 as the joined copy saw it: an exception (or anything else) stops the game's set-up at the switch.
        var cc = new FakeController { ThrowInStart = true };
        cc.ModeSwitch(true, true);
        Check(!TbstartRule.SetUp(cc.Initialized, cc.Units) && cc.Units == 0 && cc.Round == 0, "replay q931x001: after the switch the fight has no units and round 0 (the run's tb-state)");
        cc.ThrowInStart = false;   // the next frames are fine
        var rule = new TbstartRule();
        Check(Run(rule, cc, 0, 5, true) && cc.Units == 8 && cc.Round == 1, "the rule runs the game's set-up: every unit in the fight, round 1");
        Check(rule.Starts == 1, "one set-up was enough");

        // The IL-confirmed path: the party fight starts while Pause is on top (the host's auto-pause reached this copy
        // first); the setting is on and m_Enabled is true, so neither the missed event nor Activate's Enable sets it up.
        var p = new FakeController { Enabled = true };
        p.Subscribed = false;            // Pause on top
        p.PartyCombat(true, true);       // missed
        p.Activate(true, true);          // back to Default: Enable, already enabled
        Check(!TbstartRule.SetUp(p.Initialized, p.Units), "a party fight that starts under Pause with turn-based mode on is not set up by the game");
        Check(Run(new TbstartRule(), p, 0, 3, true), "... and the rule sets it up");
    }

    static void Healthy()
    {
        var r = new TbstartRule();
        Check(!r.Tick(true, true, true, 0) && !r.Tick(true, true, true, 10), "a fight the game set up: nothing to do");
        Check(!r.Tick(true, false, false, 11) && !r.Tick(true, false, false, 20), "not in turn-based combat: nothing to do");
        Check(!r.Tick(false, true, false, 21) && !r.Tick(false, true, false, 30), "switch off: nothing to do");
        Check(!r.Tick(true, true, false, 31) && !r.Tick(true, true, false, 31.5), "not set up for less than " + TbstartRule.HoldSeconds + " s: the game may still be doing it");
        Check(r.Tick(true, true, false, 32.1), "... and set up after it");
        Check(!r.Tick(true, true, true, 32.2) && !r.Tick(true, true, false, 32.3) && !r.Tick(true, true, false, 33.2), "set up, then not again: the hold starts over");
    }

    static void Tries()
    {
        var r = new TbstartRule();
        int starts = 0;
        for (double t = 0; t < 60; t += 0.05) if (r.Tick(true, true, false, t)) starts++;
        Check(starts == TbstartRule.MaxTries && r.GaveUp == 1, "a set-up that never takes: " + TbstartRule.MaxTries + " tries in a fight, then a give-up counted once (got " + starts + ", gave up " + r.GaveUp + ")");
        r.Tick(true, false, false, 61);
        Check(r.TriesThisFight == 0 && !r.Tick(true, true, false, 62) && r.Tick(true, true, false, 63.1), "the next fight gets its own tries");
        var q = new TbstartRule();
        q.Tick(true, true, false, 0); q.Tick(true, true, false, 1.1);
        Check(!q.Tick(true, true, false, 2) && q.Tick(true, true, false, 1.1 + TbstartRule.RetrySeconds + 0.01), "tries are " + TbstartRule.RetrySeconds + " s apart");
    }

    static void Words()
    {
        string ok = TbstartRule.Line(false, 0, 0, 8, 1, null, 1);
        Check(ok.Contains("not set up here (initialized no, 0 unit(s), round 0)") && ok.Contains("8 unit(s), round 1"), "the line says the state before and after: " + ok);
        string bad = TbstartRule.Line(true, 0, 1, 0, 1, "NullReferenceException at X", 2);
        Check(bad.Contains("failed (try 2 of " + TbstartRule.MaxTries + ")") && bad.Contains("NullReferenceException at X"), "a failure names the exception: " + bad);
    }

    static void Wiring()
    {
        string root = Directory.Exists("src") ? "." : "..";
        string game = Path.Combine(root, "src/Game/GameBridge.Turns.cs");
        if (!File.Exists(game)) { Check(false, "src/Game/GameBridge.Turns.cs not found"); return; }
        string text = File.ReadAllText(game);
        Check(text.Contains("TurnsStartTick()") && text.Contains("_tbStart.Tick("), "the game side calls the rule every frame");
        Check(text.Contains("GetMethod(\"Reset\"") && text.Contains("typeof(bool), typeof(bool)"), "the set-up is the game's own Reset(bool, bool) (the body of Enable)");
        int tick = text.IndexOf("void TurnsTick()", StringComparison.Ordinal);
        int call = tick < 0 ? -1 : text.IndexOf("TurnsStartTick();", tick, StringComparison.Ordinal);
        int host = tick < 0 ? -1 : text.IndexOf("if (Session.Mode == SessionMode.Host) TurnsHostTick();", tick, StringComparison.Ordinal);
        Check(call > 0 && host > 0 && call < host, "it runs on every copy (host and every joined copy), before the host's and the joined copy's turn ticks");
    }
}

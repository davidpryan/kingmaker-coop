// src/Tbclock.cs: a turn-based fight whose start time was never set on this copy must not take the game clock back.
// Nightly 2026-12-13 turns-4: three joined copies at story.hours 0.00 against the host's 12.14 after "tb-set on" mid-fight.
// The fake controller below does what CombatController.TickTime and Clear do [IL 2.1.7b].
using System;
using KingmakerCoop;

static class TbclockTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[tbclock] " + what); if (!ok) failed++; }

    sealed class FakeTb
    {
        public long Clock;            // Player.GameTime
        public long Start;            // m_StartTime: zero until Clear runs (a new CombatController)
        public float SinceStart;      // TimeSinceStart
        public bool InTb;
        public void Clear() { Start = Clock; SinceStart = 0; }   // HandleCombatStart -> Clear
        /// <summary>One TimeController.Tick of dt seconds.</summary>
        public void Tick(float dt)
        {
            if (!InTb) { Clock += TimeSpan.FromSeconds(dt).Ticks; return; }
            SinceStart += dt;
            Clock = Start + TimeSpan.FromSeconds(SinceStart).Ticks;   // TickTime
        }
    }

    static double Hours(long t) { return TimeSpan.FromTicks(t).TotalHours; }

    /// <summary>A copy whose setting comes on mid-fight without HandleCombatStart; TbstartRule's set-up (Clear) after 1 s.</summary>
    static FakeTb Fight(TbclockRule rule, bool withRule)
    {
        var g = new FakeTb { Clock = TimeSpan.FromHours(12.14).Ticks };
        for (int i = 0; i < 20; i++) { g.Tick(0.05f); if (withRule) rule.Tick(true, true, g.InTb, g.Clock, g.Start); }
        g.InTb = true;   // the host's setting written here, the party already in combat
        for (int i = 0; i < 400; i++)
        {
            g.Tick(0.05f);
            if (i == 20) g.Clear();   // TbstartRule runs the game's own set-up
            if (!withRule) continue;
            long? fix = rule.Tick(true, true, g.InTb, g.Clock, g.Start);
            if (fix != null) g.Start = fix.Value;
        }
        return g;
    }

    public static int Run()
    {
        failed = 0;
        try
        {
            FakeTb bare = Fight(new TbclockRule(), false);
            Check(Hours(bare.Clock) < 0.1, "without the rule the copy's clock falls to about zero, as in turns-4 (" + Hours(bare.Clock).ToString("0.00") + " h)");

            var rule = new TbclockRule();
            FakeTb g = Fight(rule, true);
            Check(Math.Abs(Hours(g.Clock) - 12.14 - 20.0 / 3600) < 0.01, "with the rule the clock goes on from 12.14 h (" + Hours(g.Clock).ToString("0.000") + " h)");
            Check(rule.Fixes >= 1 && rule.Fixes <= 2, "fixed once before the set-up and at most once after it (" + rule.Fixes + ")");

            // a fight the game set up itself: never touched
            var r2 = new TbclockRule();
            var ok = new FakeTb { Clock = TimeSpan.FromHours(5).Ticks };
            r2.Tick(true, true, false, ok.Clock, 0);
            ok.InTb = true; ok.Clear();
            int touched = 0;
            for (int i = 0; i < 100; i++) { ok.Tick(0.05f); if (r2.Tick(true, true, true, ok.Clock, ok.Start) != null) touched++; }
            Check(touched == 0 && Math.Abs(Hours(ok.Clock) - 5 - 5.0 / 3600) < 0.001, "a fight set up by the game is left alone (" + touched + " fixes)");

            // switch off, unknown clock, a load
            var r3 = new TbclockRule();
            Check(r3.Tick(true, true, true, 10, 0) == null, "nothing remembered (joined mid-fight after a load): left alone");
            r3.Tick(true, true, false, TimeSpan.FromHours(3).Ticks, 0);
            Check(r3.Tick(false, true, true, 10, 0) == null, "the switch off: left alone");
            r3.Tick(true, false, false, 0, 0);
            Check(!r3.Known && r3.Tick(true, true, true, 10, 0) == null, "leaving the game (a load) forgets the clock");
            r3.Tick(true, true, false, TimeSpan.FromHours(3).Ticks, 0);
            Check(r3.Tick(true, true, true, TimeSpan.FromHours(3).Ticks, TimeSpan.FromHours(3).Ticks - TimeSpan.FromSeconds(0.5).Ticks) == null, "a start half a second early is within the slack");
            Check(TbclockRule.Line(0, 36, TimeSpan.FromHours(12.14).Ticks).Contains("12.14 h"), "the log line names the new start");
        }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "TBCLOCK PASSED" : "TBCLOCK " + failed + " FAILED");
        return failed;
    }
}

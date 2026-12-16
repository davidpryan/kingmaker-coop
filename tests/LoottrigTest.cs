// Scene scan High risk (switch "loottrig"): a loot container's own item-taken and window-closed lists run once, on the
// host (src/Loottrig.cs). No sockets.
using System;
using System.Collections.Generic;
using KingmakerCoop;

static class LoottrigTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[loottrig] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        Check(Loottrig.SkipHere(true, true) && !Loottrig.SkipHere(true, false) && !Loottrig.SkipHere(false, true), "a joined copy skips a container's lists only with the switch on and the host deciding");

        // The game's own test (2.1.7b IL), one condition at a time.
        Check(Loottrig.WillRun(true, false, false, false, false, false, false), "a plain list runs");
        Check(!Loottrig.WillRun(false, false, false, false, false, false, false), "no actions: nothing runs");
        Check(!Loottrig.WillRun(true, true, false, false, false, false, false) && Loottrig.WillRun(true, true, true, false, false, false, false), "'only when empty' waits for the last lootable item");
        Check(!Loottrig.WillRun(true, false, false, true, false, false, false) && Loottrig.WillRun(true, false, false, true, true, false, false), "'on a specific item' needs that item");
        Check(!Loottrig.WillRun(true, false, false, false, false, true, true) && Loottrig.WillRun(true, false, false, false, false, true, false) && Loottrig.WillRun(true, false, false, false, false, false, true),
            "'once' stops a second run, and only with the flag set");

        // The message.
        string tag, area;
        Check(Loottrig.Decode(Loottrig.Encode("mo:abc#0#LootComponent", "FinalDungeon2"), out tag, out area) && tag == "mo:abc#0#LootComponent" && area == "FinalDungeon2", "a close reads back");
        Check(!Loottrig.Decode(new Dictionary<string, string>(), out tag, out area) && !Loottrig.Decode(Loottrig.Encode("", "x"), out tag, out area) && !Loottrig.Decode(null, out tag, out area), "a close without a container is refused");

        // The host's queue: each close runs once after the delay, in order, for up to 4 players.
        var q = new Loottrig.Closes();
        for (int p = 1; p <= 3; p++) q.Add("mo:chest#0#LootComponent", "A", p, 10f + p * 0.1f);
        Check(q.Due(10.5f, "A").Count == 0 && q.Count == 3, "nothing runs before the delay (the player's last takes arrive first)");
        List<Loottrig.Closes.Close> due = q.Due(10f + Loottrig.CloseDelaySeconds + 0.35f, "A");
        Check(due.Count == 3 && due[0].Player == 1 && due[2].Player == 3 && q.Count == 0, "three joined players' closes each run once, in the order they came");
        Check(q.Due(100f, "A").Count == 0, "and never again");

        q.Add("mo:x#0#LootComponent", "A", 1, 0f);
        Check(q.Due(Loottrig.CloseDelaySeconds + 1f, "B").Count == 0 && q.Count == 0 && q.Dropped == 1, "a close from another area is dropped");
        q.Add("mo:x#0#LootComponent", "A", 1, 0f);
        Check(q.Due(Loottrig.CloseDropSeconds + 1f, "A").Count == 0 && q.Dropped == 2, "a close far too old (the host was loading) is dropped");
        q.Add("mo:x#0#LootComponent", "", 1, 0f);
        Check(q.Due(Loottrig.CloseDelaySeconds, "A").Count == 1, "a close that named no area runs in the host's");

        var full = new Loottrig.Closes();
        for (int i = 0; i < Loottrig.MaxPending; i++) full.Add("t" + i, "A", 1, 0f);
        Check(!full.Add("over", "A", 1, 0f) && full.Dropped == 1 && full.Count == Loottrig.MaxPending, "the queue is capped");
        full.Clear();
        Check(full.Count == 0, "and can be cleared (left the game)");

        Check(Loottrig.SkippedLine(false, "Chest_FD2").Contains("window-closed") && Loottrig.SkippedLine(true, null).Contains("'?'"), "the skip line");
        Check(Loottrig.RanLine(false, "Chest", 2).Contains("for player 2") && !Loottrig.RanLine(true, "Chest", -1).Contains("for player"), "the ran line");

        // PC job 2026-12-16-r16-rerun (loot-trigger-p2): a host and three joined players; joined player 2's character opens a
        // container whose close list runs once (the run's backpack: StartCombat). Every other copy refuses the window; before the
        // fix each called the close callback (LootComponent.OnLootClosed) right then: the host ran the list at the open, and
        // players 1 and 3 sent "loot.closed" for a window nobody closed. The list must run once, on the host, at player 2's close.
        {
            int runs = 0; bool flag = false, atOpen = false;
            bool on = true;
            for (int copy = 0; copy <= 3; copy++)
            {
                if (copy == 2) continue;                                   // the owner's copy shows the window
                if (!Loottrig.RefusedWindowRunsClose(on)) continue;        // refused window: the close callback is left alone
                if (!flag) { runs++; flag = true; atOpen = true; }         // host: OnLootClosed now; joined: a close the host runs
            }
            if (!flag) { runs++; flag = true; }                            // player 2 closes: their copy sends it, the host runs it
            Check(runs == 1 && !atOpen, "a refused window (another player's character) does not run the container's close list at the open; it runs once, at the owner's close (4 players)");
            Check(Loottrig.RefusedWindowRunsClose(false), "switch off: a refused window still runs its close at once, as before");
        }

        Check(Loottrig.NoWindowNote(false, false, false, null, null, -1) == "", "no window, nothing known: no note");
        string note = Loottrig.NoWindowNote(true, true, true, "Vyleen", "UnitInteractWithObject", 2.345);
        Check(note.Contains("waits for the host") && note.Contains("paused") && note.Contains("in combat") && note.EndsWith("Vyleen doing UnitInteractWithObject, 2.3 m from the container"), "loottrig-close's note names a held window, a pause, a fight and the member's command and distance (" + note + ")");
        Check(Loottrig.NoWindowNote(false, false, false, "Vyleen", null, -1) == "; Vyleen doing nothing", "the member idle, no container known");

        FeatureInfo info = FeatureSwitches.Find(FeatureSwitches.LootTrig);
        Check(info != null && FeatureSwitches.On(FeatureSwitches.LootTrig) && info.MustMatchOnAll, "the switch loottrig exists, is on by default and must match on every copy");
        return failed;
    }
}

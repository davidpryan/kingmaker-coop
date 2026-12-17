using System;

namespace KingmakerCoop
{
    static class PresetstartTest
    {
        static int _bad;
        static void Check(bool c, string what) { Console.WriteLine((c ? "ok   " : "FAIL ") + "[presetstart] " + what); if (!c) _bad++; }

        // A fake host copy: the facts the bridge reads each frame, and what the game does to them after each act.
        sealed class FakeHost
        {
            public bool Loading, Area, Menu;
            public int Resets, Starts, StartsOverArea;
            public void Do(Presetstart.Act a)
            {
                if (a == Presetstart.Act.ResetToMenu) { Resets++; Loading = true; }   // ResetToMainMenu starts LoadMainMenuCoroutine
                if (a == Presetstart.Act.EnterGame) { Starts++; if (Area) StartsOverArea++; Menu = false; Loading = true; }
            }
        }

        public static int Run()
        {
            string answer, preset, say;

            // r17 (build-prologue-start, coop-20261216-191409-17756): fixture-preset with OlegsTradingPost loaded. Before the
            // fix LoadNewGame ran at once over the loaded game; now the host goes to the main menu first.
            var ps = new Presetstart();
            var h = new FakeHost { Area = true };
            var act = ps.Ask("JamandisMansionThroneroom_StartGame_Preset", h.Loading, h.Area, h.Menu, 0f, out answer);
            h.Do(act);
            Check(act == Presetstart.Act.ResetToMenu && h.Starts == 0, "a game is loaded: the main menu first, no new game yet");
            Check(answer.StartsWith("ok: a game is loaded") && answer.Contains("main menu first"), "the answer says so (ok, so retry stops): " + answer);
            Check(ps.Pending == "JamandisMansionThroneroom_StartGame_Preset", "the preset waits");
            // Frames: still in the area while the reset begins, then loading, then the area gone, then the menu.
            float t = 0f;
            for (int frame = 0; frame < 40; frame++)
            {
                t += 0.5f;
                if (frame == 3) h.Area = false;
                if (frame == 10) { h.Loading = false; h.Menu = true; }
                h.Do(ps.Tick(h.Loading, h.Area, h.Menu, t, out preset, out say));
            }
            Check(h.Starts == 1 && h.StartsOverArea == 0, "the new game starts once, from the main menu, never over a loaded area (starts " + h.Starts + ", over an area " + h.StartsOverArea + ")");
            Check(ps.Pending == null, "nothing waits after the start");

            // The menu shown while a load still runs (the menu scene loads first): no start until the load is over.
            ps = new Presetstart();
            ps.Ask("P", false, true, false, 0f, out answer);
            Check(ps.Tick(true, false, true, 5f, out preset, out say) == Presetstart.Act.Nothing, "menu while loading: wait");
            Check(ps.Tick(false, true, true, 6f, out preset, out say) == Presetstart.Act.Nothing, "an area still loaded: wait, even with a menu found");
            Check(ps.Tick(false, false, true, 7f, out preset, out say) == Presetstart.Act.EnterGame && preset == "P" && say.Contains("new game from preset P"), "menu, no load, no area: start P");

            // Asked twice while it waits: refused, no second reset.
            ps = new Presetstart();
            ps.Ask("P", false, true, false, 0f, out answer);
            Check(ps.Ask("Q", false, true, false, 1f, out answer) == Presetstart.Act.Nothing && answer.StartsWith("fail") && answer.Contains("already under way"), "a second ask while waiting: fail, nothing done");

            // Already at the main menu: start now.
            ps = new Presetstart();
            Check(ps.Ask("P", false, false, true, 0f, out answer) == Presetstart.Act.EnterGame && answer.StartsWith("ok: at the main menu") && ps.Pending == null, "at the main menu: start now");
            // Loading: refused (retry asks again).
            Check(new Presetstart().Ask("P", true, true, false, 0f, out answer) == Presetstart.Act.Nothing && answer == "fail: still loading", "loading: fail, nothing done");
            // r17's dead state (a Player, no area, not loading, no menu): refused with the way back.
            Check(new Presetstart().Ask("P", false, false, false, 0f, out answer) == Presetstart.Act.Nothing && answer.StartsWith("fail: neither in an area nor at the main menu") && answer.Contains("backup-load"), "no area and no menu: fail naming the way back");
            Check(new Presetstart().Ask("", false, true, false, 0f, out answer) == Presetstart.Act.Nothing && answer.StartsWith("fail"), "no preset: fail");

            // The menu never comes: given up once, logged.
            ps = new Presetstart();
            ps.Ask("P", false, true, false, 0f, out answer);
            Check(ps.Tick(true, false, false, Presetstart.MenuLimitSeconds - 1, out preset, out say) == Presetstart.Act.Nothing, "before the limit: wait");
            Check(ps.Tick(true, false, false, Presetstart.MenuLimitSeconds + 1, out preset, out say) == Presetstart.Act.GiveUp && say.StartsWith("gave up") && ps.Pending == null, "past the limit: give up");
            Check(ps.Tick(false, false, true, Presetstart.MenuLimitSeconds + 2, out preset, out say) == Presetstart.Act.Nothing, "after giving up: no late start");
            Check(new Presetstart().Tick(false, false, true, 0f, out preset, out say) == Presetstart.Act.Nothing, "nothing asked: nothing done");
            return _bad;
        }
    }
}

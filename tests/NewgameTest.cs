using System;

namespace KingmakerCoop
{
    static class NewgameTest
    {
        static int _bad;
        static void Check(bool c, string what) { Console.WriteLine((c ? "ok   " : "FAIL ") + "[newgame] " + what); if (!c) _bad++; }

        public static int Run()
        {
            Check(Newgame.StartAnswer(true, false, false, false, "Tarantino", null).StartsWith("ok: started a new game as Tarantino"), "start at the menu: ok, names the character");
            Check(Newgame.StartAnswer(true, false, false, false, "", null).Contains("first pregenerated character"), "start: no name known");
            Check(Newgame.StartAnswer(false, true, false, false, "", null).StartsWith("skip"), "start in a game: skip, not a fail");
            Check(Newgame.StartAnswer(false, false, true, false, "", null).StartsWith("fail") && Newgame.StartAnswer(false, false, false, false, "", null).StartsWith("fail"), "start while loading or elsewhere: fail");
            Check(Newgame.StartAnswer(true, false, false, true, "", null).StartsWith("ok: a new game was already started"), "start twice: ok, no second call");
            Check(Newgame.StartAnswer(true, false, false, false, "", "boom").StartsWith("fail") && Newgame.StartAnswer(true, false, false, false, "", "boom").Contains("boom"), "a throw is a fail naming it");

            Newgame.Todo t;
            Check(Newgame.Poll(false, true, false, true, false, false, false, 0, out t).StartsWith("fail") && t == Newgame.Todo.Nothing, "poll before the start: fail");
            Check(Newgame.Poll(true, false, false, false, false, false, false, 12, out t).StartsWith("wait: loading") && t == Newgame.Todo.Nothing, "poll while the area loads: wait");
            Check(Newgame.Poll(true, true, false, false, false, false, false, 40, out t).StartsWith("wait") && t == Newgame.Todo.Nothing, "in the area but not quiet: wait, no save yet");
            Check(Newgame.Poll(true, true, false, true, false, false, false, 41, out t).StartsWith("wait") && t == Newgame.Todo.RequestSave, "first quiet moment: asks for the save");
            Check(Newgame.Poll(true, true, false, true, true, true, false, 42, out t).StartsWith("wait: the Coop sync save is being written") && t == Newgame.Todo.Nothing, "save running: wait, asks only once");
            Check(Newgame.Poll(true, true, false, true, true, false, false, 50, out t).StartsWith("wait") && t == Newgame.Todo.Nothing, "save asked but no file yet: wait");
            Check(Newgame.Poll(true, true, false, true, true, false, true, 55, out t).StartsWith("ok"), "save asked, file written, not busy: ok");
            Check(Newgame.Poll(true, true, false, true, true, true, true, 55, out t).StartsWith("wait"), "file there but a save still running: wait");
            Check(Newgame.Poll(true, true, true, true, false, false, false, 60, out t).StartsWith("fail") && t == Newgame.Todo.Nothing, "game over screen: fail");
            Check(Newgame.Poll(true, false, false, false, false, false, false, Newgame.StartLimitSeconds + 1, out t).StartsWith("fail: no co-op save after") && Newgame.Poll(true, false, false, false, false, false, false, Newgame.StartLimitSeconds + 1, out t).Contains("did not load"), "limit passed while loading: fail");
            Check(Newgame.Poll(true, true, false, true, true, false, true, Newgame.StartLimitSeconds + 1, out t).StartsWith("ok"), "done wins over the limit");

            var start = new DateTime(2026, 12, 8, 10, 0, 0);
            Check(Newgame.SaveIsFresh(start.AddSeconds(30), start) && Newgame.SaveIsFresh(start.AddSeconds(-1), start) && !Newgame.SaveIsFresh(start.AddMinutes(-5), start), "a save older than the start is not this game's");
            return _bad;
        }
    }
}

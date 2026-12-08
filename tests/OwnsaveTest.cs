using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>#381, #373: a joined copy's own save. The rules (src/Ownsave.cs) and the session's hold of the host's
/// orders and game messages while the client writes a save of its own (fake game, loopback network).</summary>
static class OwnsaveTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[ownsave] " + what); if (!ok) failed++; }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(4); } }

    public static int Run() {
        failed = 0;
        Rules();
        Switches();
        try { Held(); } catch (Exception ex) { Check(false, "the session part threw: " + ex); }
        return failed;
    }

    static void Rules() {
        Check(ClientHold.Holds(true, false, false, true, 0), "#381: out of the game while this copy saves: the host's message is held");
        Check(!ClientHold.Holds(true, false, false, false, 0), "#381: out of the game without a save (a load, an area change): not held, as before");
        Check(!ClientHold.Holds(true, false, true, false, 0), "#381: in the game with nothing held: handed on at once");
        Check(ClientHold.Holds(true, false, true, false, 3), "#381: back in the game while older messages are still held: held behind them (order kept)");
        Check(!ClientHold.Holds(false, false, false, true, 0) && !ClientHold.Holds(true, true, false, true, 2), "#381: switch off, or a held message being handed on: not held");
        Check(ClientHold.Next(false, true, false, "Oleg", "") == ClientHold.Step.Wait && ClientHold.Next(true, true, false, "Oleg", "Oleg") == ClientHold.Step.Wait,
            "#381: still saving: the held messages wait");
        Check(ClientHold.Next(true, false, false, "Oleg", "Oleg") == ClientHold.Step.Replay, "#381: back in the game in the same area: handed on");
        Check(ClientHold.Next(true, false, false, "Oleg", "Tuskdale") == ClientHold.Step.Drop, "#381: back in another area: dropped");
        Check(ClientHold.Next(true, false, true, "Oleg", "Oleg") == ClientHold.Step.Drop && ClientHold.Next(false, false, true, "Oleg", "") == ClientHold.Step.Drop,
            "#381: a load or an area change came after the save: dropped (that world was replaced)");
        Check(ClientHold.OtherLoading(false, false) && !ClientHold.OtherLoading(false, true) && !ClientHold.OtherLoading(true, false), "#381: only a loading screen that is not a save counts as another loading");

        // #373: SaveInfo.SaveType Manual 0, Quick 1, Auto 2, Remote 3, Bugreport 4, IronMan 5, ForImport 6 (2.1.7b)
        Check(AutosaveSkip.SkipsSave(true, true, false, 2), "#373: an autosave on a joined copy is skipped with the switch on");
        bool other = false;
        foreach (int t in new[] { 0, 1, 3, 4, 5, 6 }) other |= AutosaveSkip.SkipsSave(true, true, false, t);
        Check(!other, "#373: quicksaves, manual saves, iron-man and import saves are never skipped");
        Check(!AutosaveSkip.SkipsSave(false, true, false, 2) && !AutosaveSkip.SkipsSave(true, false, false, 2) && !AutosaveSkip.SkipsSave(true, true, true, 2),
            "#373: switch off, the host or a copy alone, or the mod's own save: not skipped");
        Check(AutosaveSkip.AreaMode(true, true, 1) == 0 && AutosaveSkip.AreaMode(true, true, 2) == 0, "#373: an area change before exit or after entry makes no autosave on a joined copy");
        Check(AutosaveSkip.AreaMode(true, true, 3) == 3 && AutosaveSkip.AreaMode(true, true, 0) == 0, "#373: LoadFromSave and None are left as they are");
        Check(AutosaveSkip.AreaMode(false, true, 1) == 1 && AutosaveSkip.AreaMode(true, false, 2) == 2, "#373: switch off, or not a joined copy: the game's mode is kept");
    }

    static void Switches() {
        FeatureInfo hold = FeatureSwitches.Find(FeatureSwitches.OwnSaveHold), skip = FeatureSwitches.Find(FeatureSwitches.SkipAutosave);
        Check(hold != null && !hold.OptIn && hold.Side == "client" && FeatureSwitches.On(FeatureSwitches.OwnSaveHold), "#381: switch 'ownsavehold' exists, on the client side, on by default (a plain fix)");
        Check(skip != null && skip.OptIn && skip.Side == "client" && FeatureSwitches.On(FeatureSwitches.SkipAutosave), "#373: switch 'skipautosave' exists, on the client side, and is opt-in, on by default");
    }

    static Dictionary<string, string> V(string k, string v) { return new Dictionary<string, string> { { k, v } }; }

    static void Held() {
        const int port = 12977;
        var hg = new FakeGame("host"); var ag = new FakeGame("a");
        var host = new Session(hg); var a = new Session(ag);
        host.AutoSendSaves = false;
        try {
            host.StartHost(port, "Hosty"); a.Join("127.0.0.1", port, "Alice"); Fast(3, host, a);
            Check(a.Welcomed, "the player joined");

            // the player's own quicksave: out of the game, the game's save routine running
            ag.InGame = false; ag.GameSaveRunning = true; Fast(0.5, host, a);
            int execBefore = ag.Executed.Count, msgBefore = ag.GameMessages.Count;
            host.OnLocalCommand("u-main", new CommandMsg { UnitId = "u-main", Kind = CommandKind.Move, HasPoint = true, X = 1 });
            host.SendGame("rested", V("unit", "u-amiri"));
            host.OnLocalCommand("u-main", new CommandMsg { UnitId = "u-main", Kind = CommandKind.Move, HasPoint = true, X = 2 });
            host.SendGame("summon", V("id", "s1"));
            Fast(1.5, host, a);
            Check(ag.Executed.Count == execBefore && ag.GameMessages.Count == msgBefore && a.ClientHeldCount == 4,
                "#381: during the player's own save the host's orders and messages are held, not run (" + a.ClientHeldCount + " held)");
            ag.InGame = true; ag.GameSaveRunning = false; Fast(1, host, a);
            var exec = ag.Executed.Skip(execBefore).ToList(); var msgs = ag.GameMessages.Skip(msgBefore).ToList();
            Check(exec.Count == 2 && exec[0].X == 1 && exec[1].X == 2, "#381: after the save both host orders are run, in order (" + exec.Count + ")");
            Check(msgs.Count == 2 && msgs[0].Contains("rested") && msgs[1].Contains("summon"), "#373: after the save 'rested' and 'summon' reach the game layer, in order (" + string.Join(" | ", msgs.ToArray()) + ")");
            Check(a.ClientHeldCount == 0 && a.ClientHeldReplayed == 4 && a.ClientHeldDropped == 0, "#381: nothing left held; 4 handed on");
            Check(ag.Logs.Any(l => l.Contains("held 4 message(s) from the host while this copy saved; handed on 4")), "#381: one log line says what was held and handed on");

            // a message in the game is handed on at once, as before
            msgBefore = ag.GameMessages.Count;
            host.SendGame("rested", V("unit", "u-linzi")); Fast(1, host, a);
            Check(ag.GameMessages.Count == msgBefore + 1 && a.ClientHeldCount == 0, "#381: in the game nothing is held");

            // the save is followed by a load (the host's save, or the player's own load): held messages are dropped
            ag.InGame = false; ag.GameSaveRunning = true; Fast(0.5, host, a);
            msgBefore = ag.GameMessages.Count;
            host.SendGame("rested", V("unit", "u-main")); Fast(1, host, a);
            ag.GameSaveRunning = false; Fast(1, host, a);   // still out of the game: now a loading screen, not the save
            ag.InGame = true; Fast(1, host, a);
            Check(ag.GameMessages.Count == msgBefore && a.ClientHeldCount == 0 && a.ClientHeldDropped == 1, "#381: a load after the save: the held message is dropped, not run in the new world");

            // switch off: dropped as before the fix (the game-layer handlers see InGame false; the fake just records)
            FeatureSwitches.Set(FeatureSwitches.OwnSaveHold, false);
            try {
                ag.InGame = false; ag.GameSaveRunning = true; Fast(0.5, host, a);
                execBefore = ag.Executed.Count;
                host.OnLocalCommand("u-main", new CommandMsg { UnitId = "u-main", Kind = CommandKind.Move, HasPoint = true, X = 3 });
                Fast(1, host, a);
                ag.InGame = true; ag.GameSaveRunning = false; Fast(1, host, a);
                Check(ag.Executed.Count == execBefore && a.ClientHeldCount == 0, "#381: switch off: an order during the player's save is dropped as before");
            } finally { FeatureSwitches.Set(FeatureSwitches.OwnSaveHold, true); }

            // the host's own save is not this copy's: a host that is saving does not make the client hold
            hg.InGame = false; hg.GameSaveRunning = true; Fast(0.5, host, a);
            Check(a.ClientHeldCount == 0, "#381: the host saving does not make the player's copy hold anything");
            hg.InGame = true; hg.GameSaveRunning = false; Fast(1, host, a);

            // soak 2026-12-08 (fuzz seed 1000023, 4 players, long run): a refusal from the host that reaches this copy while
            // it writes its own save is held and handed on with the rest, and counted once (it was noted on arrival and
            // again when handed on, so RefusalsReceived, which the bot's checks read, ran one ahead of what was sent)
            host.Assign("u-amiri", a.LocalId); Fast(1, host, a);
            int refusalsBefore = a.RefusalsReceived, replayedBefore = a.ClientHeldReplayed;
            hg.InGame = false; Fast(0.5, host, a);   // the host is in a loading screen: it refuses the order
            a.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true, X = 70 });
            ag.InGame = false; ag.GameSaveRunning = true; Fast(1, host, a);   // the refusal arrives during the player's own save
            Check(a.ClientHeldCount == 1 && a.RefusalsReceived == refusalsBefore + 1, "a refusal arriving during the player's own save is counted at once and held for the game layer (held " + a.ClientHeldCount + ", counted " + (a.RefusalsReceived - refusalsBefore) + ")");
            ag.InGame = true; ag.GameSaveRunning = false; hg.InGame = true; Fast(1, host, a);
            Check(a.RefusalsReceived == refusalsBefore + 1 && a.ClientHeldReplayed == replayedBefore + 1 && a.LastRefusal == "order not done: " + Session.LoadingRefusal,
                "after the save the refusal is handed on and counted once (" + (a.RefusalsReceived - refusalsBefore) + ", " + a.LastRefusal + ")");
            // ... and when a load follows the save, the held refusal is dropped with the rest, but it was counted (fuzz seed 12001910)
            refusalsBefore = a.RefusalsReceived; int droppedBefore = a.ClientHeldDropped;
            ag.InGame = false; ag.GameSaveRunning = true; Fast(0.5, host, a);
            host.Refuse(a.LocalId, "a refusal during the save, then a load"); Fast(1, host, a);
            ag.GameSaveRunning = false; Fast(1, host, a);   // still out of the game: a loading screen after the save
            ag.InGame = true; Fast(1, host, a);
            Check(a.ClientHeldDropped == droppedBefore + 1 && a.RefusalsReceived == refusalsBefore + 1,
                "a refusal held during the player's save and dropped by a load after it was still counted once (" + (a.RefusalsReceived - refusalsBefore) + ", dropped " + (a.ClientHeldDropped - droppedBefore) + ")");

            // soak 2026-12-08 (fuzz seed 12002008, 4 players): the host's save arriving while this copy writes its own save
            // (the backup made when the host was lost, a quicksave) waits for that save, then loads; it used to be handed
            // to the game at once, which loads nothing while it saves, and the refusal stopped the automatic asks for good
            host.AutoSendSaves = true; Fast(12, host, a);
            int loadsBefore = ag.Loads, waitedBefore = a.LoadsWaitedForOwnSave;
            a.RequestResync(); Fast(0.5, host, a);
            ag.InGame = false; ag.GameSaveRunning = true;
            bool loadedDuring = false;
            for (int i = 0; i < 40; i++) { Fast(0.25, host, a); loadedDuring |= ag.Loads != loadsBefore; }
            Check(!loadedDuring && a.LoadsWaitedForOwnSave == waitedBefore + 1, "the host's save arriving during the player's own save is not loaded while that save runs (waited " + (a.LoadsWaitedForOwnSave - waitedBefore) + ", loads " + (ag.Loads - loadsBefore) + ")");
            ag.GameSaveRunning = false; ag.InGame = true; Fast(2, host, a);
            Check(ag.Loads == loadsBefore + 1 && a.SaveStoreProblem == null, "once the player's save is written the host's save loads (" + (ag.Loads - loadsBefore) + " load(s), problem: " + (a.SaveStoreProblem ?? "none") + ")");
        } finally { a.Stop(); host.Stop(); }
    }
}

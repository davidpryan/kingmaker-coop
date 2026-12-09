using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>Thread "activity" (issue #55, step 1): the host's window or menu on the keep-alive, the client's light, the
/// host's light per player, the switch, and older peers. In-memory link with lag (LifeRig), no ports.</summary>
static class ActivityTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[activity] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Words(); Expect(); Flow(); MenuPause(); MenuPauseStateCheck(); ThirdPlayers(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.HostWindows, true); FeatureSwitches.Set(FeatureSwitches.MenuPause, true); }
        Console.WriteLine(failed == 0 ? "ACTIVITY PASSED" : "ACTIVITY: " + failed + " FAILED");
        return failed;
    }

    static void Words()
    {
        Check(Activity.FromWindowKind("Inventory") == "inventory" && Activity.FromWindowKind("ChracterScreen") == "character" && Activity.FromWindowKind("EscapeMenu") == "esc"
            && Activity.FromWindowKind("LevelUp") == "levelup" && Activity.FromWindowKind("SomethingNew") == "window", "the game's window kinds become codes (unknown: 'window')");
        Check(Activity.HostLine("inventory") == "the host is in the inventory (its game is stopped)" && Activity.HostLine("away") == "the host is not in the game's window (alt-tabbed)" && Activity.HostLine("") == "",
            "light words: " + Activity.HostLine("inventory") + " / " + Activity.HostLine("away"));
        Check(Activity.StopsWorld("esc") && Activity.StopsWorld("vendor") && !Activity.StopsWorld("away") && !Activity.StopsWorld(""), "a window or the Esc menu stops that world; out of focus does not by itself");
        Check(Activity.Clean("x-from-a-newer-build") == "window" && Activity.Clean(new string('z', 100)) == "" && Activity.Clean(null) == "", "unknown codes: a short one is 'a window', a long one is ignored");
        Check(Activity.HostNotice("levelup").StartsWith("The host is in level-up: their game is stopped"), "the on-screen line: " + Activity.HostNotice("levelup"));
        // #215: the host's game-over screen
        Check(Activity.FromGameOverReason("PartyIsDefeated") == "gameover" && Activity.FromGameOverReason("") == "gameover" && Activity.FromGameOverReason(null) == "gameover"
            && Activity.FromGameOverReason("EssentialUnitIsDead") == "gameover-main" && Activity.FromGameOverReason("KingdomIsDestroyed") == "gameover-kingdom"
            && Activity.FromGameOverReason("QuestFailed") == "gameover-quest" && Activity.FromGameOverReason("Won") == "gameover-won" && Activity.FromGameOverReason("SomethingNew") == "gameover-other",
            "#215: the game's game-over reasons become codes (no reason: the party was defeated; Won: the epilogue's end; unknown: 'the game's end screen')");
        foreach (string over in new[] { "gameover", "gameover-main", "gameover-kingdom", "gameover-quest", "gameover-other", "gameover-won" })
            Check(Activity.Clean(over) == over && Activity.IsGameOver(over) && Activity.StopsWorld(over) && Activity.Describe(over).StartsWith("on the game"), "#215: '" + over + "' is a known code, a game over, and stops that world: " + Activity.Describe(over));
        Check(!Activity.IsGameOver("") && !Activity.IsGameOver("inventory") && !Activity.IsGameOver("away") && !Activity.IsGameOver("gameoverx") && !Activity.IsGameOver(null), "#215: nothing else is a game over");
        Check(Activity.HostLine("gameover") == "the host is on the game-over screen (the party was defeated); waiting for them to load a save", "#215: light words: " + Activity.HostLine("gameover"));
        Check(Activity.HostNotice("gameover").StartsWith("The host is on the game-over screen (the party was defeated).") && Activity.HostNotice("gameover").Contains("wait for the host to load a save")
            && Activity.HostNotice("gameover-main").Contains("a character the story needs has died"), "#215: the on-screen line: " + Activity.HostNotice("gameover"));
        Check(Activity.HostLine("gameover-won").EndsWith("the game is finished") && !Activity.HostLine("gameover-won").Contains("load a save")
            && Activity.HostNotice("gameover-won", true).Contains("story is finished") && !Activity.HostNotice("gameover-won", true).Contains("load a save"),
            "the epilogue's end (Won) is not described as waiting for a save: " + Activity.HostNotice("gameover-won", true));
        Check(Activity.Clean("gameover-newer") == "window" && !Activity.IsGameOver("gameover-newer"), "#215: a game-over code this build does not know is shown as a window (as an older build shows ours)");
        Check(Activity.ExpectHost("gameover", "gameover").StartsWith("ok") && Activity.ExpectHost("gameover", "gameover-main").StartsWith("ok") && Activity.ExpectHost("gameover", "").StartsWith("fail")
            && Activity.ExpectHost("gameover", "inventory").StartsWith("fail") && Activity.ExpectHost("gameover-main", "gameover").StartsWith("fail") && Activity.ExpectHost("none-or-away", "gameover").StartsWith("fail"),
            "#215: expect-host-activity gameover passes for every game-over reason, and only for those");
    }

    static void Expect()
    {
        Check(Activity.ExpectHost("none", "").StartsWith("ok") && Activity.ExpectHost("none", "away").StartsWith("fail: the host's activity is 'away'"), "expect-host-activity none: only a focused host in the game passes");
        Check(Activity.ExpectHost("none-or-away", "").StartsWith("ok") && Activity.ExpectHost("none-or-away", "away").StartsWith("ok") && Activity.ExpectHost("none-or-away", "away").Contains("not focused"), "none-or-away also passes for a host whose window is not focused (two copies on one machine), and says so");
        Check(Activity.ExpectHost("none-or-away", "inventory").StartsWith("fail") && Activity.ExpectHost("none-or-away", "esc").StartsWith("fail") && Activity.ExpectHost("none-or-away", "window").StartsWith("fail"), "none-or-away still fails for a window or the Esc menu");
        Check(Activity.ExpectHost("inventory", "inventory") == "ok: the host is in the inventory" && Activity.ExpectHost("inventory", "away").StartsWith("fail") && Activity.ExpectHost("away", "away").StartsWith("ok") && Activity.ExpectHost(null, null).StartsWith("ok"), "a code is compared as before");
    }

    static void Flow()
    {
        FeatureSwitches.Set(FeatureSwitches.HostWindows, true);
        var r = new LifeRig();
        string hostAct = "", clientAct = "";
        r.EachTick = () => { r.H.LocalActivity = hostAct; r.C.LocalActivity = clientAct; };
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 20);
        Check(joined, "the client joined (" + r.C.Phase + ")");
        r.Step(3);
        string before = r.C.SyncLight.Text;
        Check(r.C.HostActivity == "" && !before.Contains("the host is in"), "nothing open: nothing shown (" + before + ")");

        hostAct = "inventory";
        bool seen = r.Until(() => r.C.HostActivity == "inventory", 1.0);
        Check(seen, "the host opens the inventory: the client knows within a second (not only at the next 2 s keep-alive)");
        var light = r.C.SyncLight;
        Check(light.Text.Contains("the host is in the inventory (its game is stopped)") && light.Level >= 2, "the client's light names it and is at least yellow: " + light.Level + " " + light.Text);
        r.Step(3);
        Check(r.C.HostActivitySeconds >= 2.5 && r.CG.Logs.Count(l => l.Contains("Co-op: the host is in the inventory")) == 1, "it is logged once on the client, and its duration counts (" + r.C.HostActivitySeconds.ToString("0.0") + " s)");

        hostAct = "levelup"; r.Until(() => r.C.HostActivity == "levelup", 1.5);
        Check(r.C.HostActivity == "levelup", "a change of window is passed on");
        hostAct = ""; bool back = r.Until(() => r.C.HostActivity == "", 1.5);
        Check(back && !r.C.SyncLight.Text.Contains("the host is"), "the host closes it: the light goes back (" + r.C.SyncLight.Text + ")");
        Check(r.CG.Logs.Any(l => l.Contains("the host is back in the game (was in level-up)")), "and the client's log says so");

        // Flicker: many changes within a short time are sent at most every half second; the last state wins.
        int sentBefore = r.H.LocalActivity == "" ? 0 : 1;
        for (int i = 0; i < 20; i++) { hostAct = i % 2 == 0 ? "inventory" : "character"; r.Step(0.02); }
        hostAct = "journal"; r.Until(() => r.C.HostActivity == "journal", 1.5);
        Check(r.C.HostActivity == "journal" && sentBefore == 0, "quick window changes: the newest arrives");
        int changes = r.CG.Logs.Count(l => l.StartsWith("Co-op: the host is ") || l.StartsWith("Co-op: the host is back"));
        Check(changes <= 10, "quick window changes are not sent each frame (" + changes + " changes logged on the client for 20 frames of flicker)");
        hostAct = ""; r.Until(() => r.C.HostActivity == "", 1.5);

        // The client's window on the host's light (shown, colour unchanged).
        clientAct = "vendor";
        r.Until(() => r.H.PlayerActivity(r.C.LocalId) != "", 1.5);
        Check(r.H.PlayerActivity(r.C.LocalId) == "vendor" && r.H.SyncLight.Text.Contains("trading with a vendor"), "the host's light names a player's window: " + r.H.SyncLight.Text);
        clientAct = ""; r.Until(() => r.H.PlayerActivity(r.C.LocalId) == "", 1.5);
        Check(!r.H.SyncLight.Text.Contains("vendor"), "and clears it");

        // Out of focus: named, not raised to yellow by itself.
        hostAct = "away"; r.Until(() => r.C.HostActivity == "away", 1.5);
        light = r.C.SyncLight;
        Check(light.Text.Contains("not in the game's window") && !light.Text.Contains("stopped"), "out of focus is named without 'stopped': " + light.Text);
        hostAct = ""; r.Until(() => r.C.HostActivity == "", 1.5);

        // Switched off on the host: nothing sent.
        FeatureSwitches.Set(FeatureSwitches.HostWindows, false);
        hostAct = "inventory"; r.Step(3);
        FeatureSwitches.Set(FeatureSwitches.HostWindows, true);
        Check(r.CG.Logs.Count(l => l.Contains("Co-op: the host is in the inventory")) == 1, "switched off: the host sends nothing");
        // An older host never sends "act": a keep-alive without it means nothing open (the rig's host here sends "" when off).
        r.H.LocalActivity = ""; hostAct = ""; r.Step(3);
        Check(r.C.HostActivity == "", "a keep-alive without 'act' (older builds) means nothing open");
        // #74: after Stop the getters say "" whatever is stored (they ask the mode), so look again in a new session.
        int playerId = r.C.LocalId;
        hostAct = "inventory"; clientAct = "vendor"; r.Step(3);
        bool had = r.C.HostActivity == "inventory" && r.H.PlayerActivity(playerId) == "vendor";
        r.Stop();
        r.H.StartHost(MemLink.Pair()[0], "H", "hosting again");
        r.C.Join(MemLink.Pair()[1], "C", "joining again");
        Check(had && r.H.PlayerActivity(playerId) == "" && r.C.HostActivity == "", "after leaving: nothing remembered into the next session (had both: " + had + ")");
        r.Stop();
    }

    // ---- U4 (docs/risks/n-player-edge-cases.md): every joined copy learns every other joined player's activity

    static void ThirdPlayers()
    {
        FeatureSwitches.Set(FeatureSwitches.HostWindows, true);
        Check(Activity.Rows(new Dictionary<int, string> { { 2, "inventory" }, { 3, "" }, { 4, "esc" } }).Count == 2 && Activity.FromRows(new Dictionary<string, string> { { "2", "inventory" } }, 2) == "inventory"
            && Activity.FromRows(new Dictionary<string, string> { { "2", "inventory" } }, 3) == "" && Activity.FromRows(null, 2) == "", "U4: the records: one per player with something open, keyed by id");
        Check(Activity.Known(false, 3, 2, 1, "", "esc", new Dictionary<string, string> { { "3", "vendor" } }, null) == "vendor" && Activity.Known(false, 1, 2, 1, "", "esc", null, null) == "esc"
            && Activity.Known(false, 2, 2, 1, "map", "esc", null, null) == "map" && Activity.Known(true, 1, 1, 1, "map", "", null, new Dictionary<int, string>()) == "",
            "U4: a joined copy knows its own, the host's and a third player's; the host as before (its own is LocalActivity)");
        var hub = new PartyHub();
        var hg = new RecoverFakeGame("act-u4-host"); hg.Digest["area"] = "Oleg";
        var host = new Session(hg);
        host.StartHost(hub, "Host", "hosting");
        var acts = new Dictionary<Session, string>();
        var joined = new List<Session>();
        foreach (string name in new[] { "Ann", "Bo", "Cy" })
        {
            var g = new RecoverFakeGame("act-u4-" + name); g.Digest["area"] = "Oleg";
            var s = new Session(g) { PlayerKey = "key-" + name };
            s.Join(hub.Connect(), name, "joining");
            joined.Add(s); acts[s] = "";
        }
        var all = new[] { host }.Concat(joined).ToList();
        Func<double, Func<bool>, bool> until = (sec, done) =>
        {
            for (double e = 0; e < sec && !done(); e += 0.05) foreach (Session s in all) { if (s != host) s.LocalActivity = acts[s]; s.Update(0.05f); }
            return done();
        };
        try
        {
            Session ann = joined[0], bo = joined[1], cy = joined[2];
            bool in3 = until(20, () => joined.All(s => s.Welcomed && s.Phase == SessionPhase.InStep));
            Check(in3, "U4: three joined copies in step (" + string.Join(",", joined.Select(s => s.Phase.ToString()).ToArray()) + ")");
            until(1, () => false);
            Check(ann.PlayerActivity(bo.LocalId) == "" && !ann.SyncPanelText().Contains("in the inventory"), "U4: nothing open: nothing shown (" + ann.SyncPanelText() + ")");
            acts[bo] = "inventory";
            bool annSees = until(3, () => ann.PlayerActivity(bo.LocalId) == "inventory" && cy.PlayerActivity(bo.LocalId) == "inventory");
            Check(host.PlayerActivity(bo.LocalId) == "inventory", "U4: the host knows Bo's inventory (keep-alive, as before)");
            Check(annSees, "U4: Ann's and Cy's copies know Bo is in the inventory (Ann '" + ann.PlayerActivity(bo.LocalId) + "', Cy '" + cy.PlayerActivity(bo.LocalId) + "')");
            string panel = ann.SyncPanelText();
            Check(panel.Contains("Bo: connected") && panel.Contains("in the inventory") && !panel.Contains("Cy: connected | in the inventory"), "U4: Ann's panel names Bo's inventory: " + panel);
            Check(Orderorigin.OwnerAwayFor(false, bo.LocalId, ann.LocalId, ann.LocalActivity, ann.PlayerActivity(bo.LocalId)), "U4: on Ann's copy Bo's characters' owner is away (owneraway)");
            int sent = host.RecordMessagesSent;
            until(3, () => false);
            Check(host.RecordMessagesSent == sent, "U4: nothing changes, nothing more is sent (" + (host.RecordMessagesSent - sent) + " record messages in 3 s)");
            acts[cy] = "esc";
            bool both = until(3, () => ann.PlayerActivity(cy.LocalId) == "esc" && bo.PlayerActivity(cy.LocalId) == "esc" && ann.PlayerActivity(bo.LocalId) == "inventory");
            Check(both, "U4: two players at once: Ann knows Bo's inventory and Cy's Esc menu");
            acts[bo] = ""; acts[cy] = "";
            bool back = until(3, () => ann.PlayerActivity(bo.LocalId) == "" && cy.PlayerActivity(bo.LocalId) == "" && ann.PlayerActivity(cy.LocalId) == "");
            Check(back && !ann.SyncPanelText().Contains("in the"), "U4: back in the game: nothing shown any more (" + ann.SyncPanelText() + ")");
            acts[bo] = "vendor";
            FeatureSwitches.Set(FeatureSwitches.HostWindows, false);
            until(2, () => false);
            Check(ann.PlayerActivity(bo.LocalId) == "", "U4: switch hostwindows off: not shown");
        }
        finally { FeatureSwitches.Set(FeatureSwitches.HostWindows, true); foreach (Session s in all) s.Stop(); }
    }

    // ---- #251: player 2's game pauses while the host is in a window or the Esc menu

    static string hostWin = "";
    static LifeRig MenuRig()
    {
        hostWin = "";
        var r = new LifeRig();
        // as the game layer does it: out of its game (a save, a loading screen) the host reports nothing open
        r.EachTick = () => { r.H.LocalActivity = r.HG.InGame ? hostWin : ""; r.C.LocalActivity = ""; };
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 20);
        Check(joined, "#251: the client joined (" + r.C.Phase + ")");
        r.Step(2);
        return r;
    }

    static bool Paused(LifeRig r) { return r.CG.Paused; }

    // PC run 2026-12-08 (camp-ask): the host's rest camp window stayed open, player 2 was paused with it (#251), and every state
    // check counted "paused: host=False here=True" as a difference (catch-ups, difference reports, expect-instep failed).
    static void MenuPauseStateCheck()
    {
        FeatureSwitches.Set(FeatureSwitches.HostWindows, true);
        FeatureSwitches.Set(FeatureSwitches.MenuPause, true);
        var r = MenuRig();
        Action pausedInDigest = () => { r.HG.Digest["paused"] = r.HG.Paused.ToString(); r.CG.Digest["paused"] = r.CG.Paused.ToString(); };
        Action before = r.EachTick;
        r.EachTick = () => { before(); pausedInDigest(); };
        hostWin = "rest";
        Check(r.Until(() => r.C.MenuPauseActive, 2), "menu pause and state check: the host's rest camp window pauses player 2");
        int done = r.C.StateChecksDone, differing = r.C.StateChecksDiffering;
        r.Step(16);
        Check(r.C.StateChecksDone > done && r.C.StateChecksDiffering == differing && r.C.Phase == SessionPhase.InStep,
            "menu pause and state check: player 2 paused with the host's window is in step (checks " + (r.C.StateChecksDone - done) + ", differing " + (r.C.StateChecksDiffering - differing) + ", phase " + r.C.Phase + ")");
        hostWin = ""; r.Until(() => !Paused(r), 2); r.Step(1);
        r.EachTick = before; r.Step(1);
    }

    static void MenuPause()
    {
        FeatureSwitches.Set(FeatureSwitches.HostWindows, true);
        FeatureSwitches.Set(FeatureSwitches.MenuPause, true);
        Check(FeatureSwitches.Find(FeatureSwitches.MenuPause) != null && FeatureSwitches.On(FeatureSwitches.MenuPause) && !FeatureSwitches.Find(FeatureSwitches.MenuPause).OptIn, "#251: switch 'menupause' exists and is on by default");
        Check(Activity.PausesClient("inventory") && Activity.PausesClient("esc") && Activity.PausesClient("levelup") && Activity.PausesClient("window") && !Activity.PausesClient("away")
            && !Activity.PausesClient("") && !Activity.PausesClient("gameover") && !Activity.PausesClient("gameover-main"), "#251: windows and the Esc menu pause player 2; out of focus, nothing open and the game-over screen do not");
        Check(Activity.MenuPauseLine("inventory").StartsWith("Paused: the host is in the inventory."), "#251: the line: " + Activity.MenuPauseLine("inventory"));

        var r = MenuRig();
        int hostPausesBefore = r.HG.PausesOn;
        // 1. the host opens the inventory: player 2 pauses, nothing goes back to the host
        hostWin = "inventory";
        bool paused = r.Until(() => Paused(r), 2);
        Check(paused && r.C.MenuPauseActive && r.C.MenuPausesTaken == 1, "#251: the host opens the inventory: player 2's game pauses (" + r.C.MenuPauseNotice + ")");
        r.Step(2);
        Check(!r.HG.Paused && r.HG.PausesOn == hostPausesBefore, "#251: the mod's pause is not sent: the host's game is not paused");
        Check(r.C.MenuPauseNotice.StartsWith("Paused: the host is in the inventory") && r.C.MenuPauseSerial > 0, "#251: the line says why: " + r.C.MenuPauseNotice);
        Check(r.C.SyncLight.Text.Contains("your game is paused with it"), "#251: and the light: " + r.C.SyncLight.Text);
        hostWin = "character"; r.Step(1.5);
        Check(Paused(r) && r.C.MenuPauseActive && r.C.MenuPausesTaken == 1, "#251: a change of window keeps the one pause");
        // 2. the host closes it: unpaused
        hostWin = "";
        bool un = r.Until(() => !Paused(r), 2);
        Check(un && !r.C.MenuPauseActive && r.C.MenuPauseNotice.StartsWith("Unpaused: the host is back"), "#251: the host closes it: player 2's game unpauses (" + r.C.MenuPauseNotice + ")");
        r.Step(1);
        Check(!r.HG.Paused && r.HG.PausesOn == hostPausesBefore, "#251: and the host never saw a pause");

        // 3. the host's own pause was on first: it stays the host's, the window closing changes nothing
        r.HG.Paused = true; r.Until(() => Paused(r), 2);
        hostWin = "inventory"; r.Step(2);
        Check(Paused(r) && !r.C.MenuPauseActive, "#251: host paused first, then the inventory: player 2 stays paused by the host's pause, not the mod's");
        hostWin = ""; r.Step(2);
        Check(Paused(r) && r.HG.Paused, "#251: the host closes the window: still paused (the host's own pause)");
        r.HG.Paused = false; bool runs = r.Until(() => !Paused(r), 2);
        Check(runs, "#251: the host unpauses: player 2 runs");

        // 3b. the host unpauses while in its window: the window's pause takes over
        r.HG.Paused = true; r.Until(() => Paused(r), 2);
        hostWin = "esc"; r.Step(1.5);
        r.HG.Paused = false; r.Step(2);
        Check(Paused(r) && r.C.MenuPauseActive && !r.HG.Paused, "#251: the host unpauses while in the Esc menu: player 2 stays paused, now the window's pause");
        hostWin = ""; r.Until(() => !Paused(r), 2);
        Check(!Paused(r) && !r.C.MenuPauseActive, "#251: and runs again when the host closes it");

        // 4. player 2 paused first: their pause is theirs
        r.CG.Paused = true; r.Until(() => r.HG.Paused, 2);
        hostWin = "inventory"; r.Step(2);
        Check(Paused(r) && !r.C.MenuPauseActive, "#251: player 2 paused first: the window takes no pause of its own");
        hostWin = ""; r.Step(2);
        Check(Paused(r) && r.HG.Paused, "#251: the host closes it: player 2's own pause stays (and the host's with it)");
        r.CG.Paused = false; r.Until(() => !r.HG.Paused, 2); r.Step(1);

        // 5. player 2 unpauses during it: they play on, nothing is sent, no new pause until the window closes
        int hostOffBefore = r.HG.PausesOff, hostOnBefore = r.HG.PausesOn;
        hostWin = "inventory"; r.Until(() => r.C.MenuPauseActive, 2);
        r.CG.Paused = false; r.Step(3);
        Check(!Paused(r) && !r.C.MenuPauseActive && r.C.MenuPauseNotice.Contains("not pausing again until they close it"), "#251: player 2 unpauses during it: plays on (" + r.C.MenuPauseNotice + ")");
        Check(r.HG.PausesOff == hostOffBefore && r.HG.PausesOn == hostOnBefore && !r.HG.Paused, "#251: and the host's game saw nothing");
        hostWin = "levelup"; r.Step(2);
        Check(!Paused(r), "#251: another window in the same stop: still not paused again");
        hostWin = ""; r.Step(1.5); hostWin = "inventory";
        Check(r.Until(() => r.C.MenuPauseActive, 2), "#251: the next window after the host was back pauses again");

        // 6. another player's pause during it becomes theirs
        r.HG.Paused = true; r.Step(2);
        Check(Paused(r) && !r.C.MenuPauseActive, "#251: the host's own pause during it: the pause is the host's now");
        hostWin = ""; r.Step(2);
        Check(Paused(r), "#251: the window closes: the host's pause stays");
        r.HG.Paused = false; r.Until(() => !Paused(r), 2); r.Step(1);

        // 6b. a third player's unpause, relayed by the host during it: the window's pause stays (it is not that player's to end)
        hostWin = "inventory"; r.Until(() => r.C.MenuPauseActive, 2);
        int offBefore = r.CG.PausesOff, takenBefore = r.C.MenuPausesTaken;
        r.ClientEnd.In.Enqueue(new NetEvent { Kind = NetEventKind.Data, ConnId = 0, Data = Protocol.Encode(new Message { Type = MsgType.Pause, Paused = false, PlayerId = 3 }) });
        r.Step(1.5);
        Check(Paused(r) && r.C.MenuPauseActive && r.CG.PausesOff == offBefore && r.C.MenuPausesTaken == takenBefore,
            "#251: another player's unpause while the host is in its window: player 2 stays paused with the window, never unpaused in between");
        hostWin = ""; r.Until(() => !Paused(r), 2); r.Step(1);

        // 7. out of focus: no pause; a window then alt-tab keeps the window code (game layer) so only "away" alone is tested
        hostWin = "away"; r.Step(2);
        Check(!Paused(r) && !r.C.MenuPauseActive, "#251: the host alt-tabbed (its game runs on): player 2 is not paused");
        hostWin = "inventory"; r.Until(() => r.C.MenuPauseActive, 2);
        hostWin = "away"; r.Until(() => !Paused(r), 2);
        Check(!Paused(r) && !r.C.MenuPauseActive, "#251: window closed while out of focus: unpaused");
        hostWin = ""; r.Step(1);

        // 8. game-over screen: no pause
        hostWin = "gameover"; r.Step(2);
        Check(!Paused(r), "#251: the host's game-over screen does not pause player 2");
        hostWin = ""; r.Step(1);

        // 9. the switch goes off during it: unpaused at once
        hostWin = "inventory"; r.Until(() => r.C.MenuPauseActive, 2);
        FeatureSwitches.Set(FeatureSwitches.MenuPause, false); r.Step(0.5);
        Check(!Paused(r) && !r.C.MenuPauseActive, "#251: switched off during it: unpaused");
        r.Step(2);
        Check(!Paused(r), "#251: switched off: no pause");
        FeatureSwitches.Set(FeatureSwitches.MenuPause, true);
        Check(r.Until(() => r.C.MenuPauseActive, 2), "#251: switched on again: paused");
        FeatureSwitches.Set(FeatureSwitches.HostWindows, false); r.Step(0.5);
        Check(!Paused(r) && !r.C.MenuPauseActive, "#251: 'hostwindows' off on the client: unpaused too");
        FeatureSwitches.Set(FeatureSwitches.HostWindows, true);
        hostWin = ""; r.Step(2);

        // 10. a short host save from its window keeps the pause; a long absence lets go
        hostWin = "saveload"; r.Until(() => r.C.MenuPauseActive, 2);
        Check(r.HG.BeginSave(), "#251: the host starts a save from the save window");
        r.Step(2.5);
        Check(Paused(r) && r.C.MenuPauseActive, "#251: during the host's save (out of its game) player 2 stays paused");
        r.Step(4);
        Check(Paused(r) && r.C.MenuPauseActive, "#251: back in the save window after the save: still paused");
        hostWin = ""; r.Until(() => !Paused(r), 2);
        Check(!Paused(r), "#251: the host closes the save window: unpaused");
        hostWin = "esc"; r.Until(() => r.C.MenuPauseActive, 2);
        r.HG.LoadFor(40); r.Step(r.C.MenuPauseLoadHold + 3);
        Check(!r.C.MenuPauseActive && (!r.CG.InGame || !Paused(r)), "#251: the host out of its game for longer (a load, the main menu): let go after " + r.C.MenuPauseLoadHold + " s");
        hostWin = ""; r.Until(() => r.HG.InGame && r.C.Phase == SessionPhase.InStep, 60); r.Step(3);
        Check(!Paused(r) && !r.C.MenuPauseActive, "#251: after the host's load: player 2 runs (" + r.C.Phase + ")");

        // 11. player 2 in a loading screen during it: forgotten, taken again on arrival, let go when the host closes
        hostWin = "inventory"; r.Until(() => r.C.MenuPauseActive, 2);
        r.CG.LoadFor(3); r.Step(1);
        Check(!r.C.MenuPauseActive, "#251: player 2 loading: the pause is forgotten");
        bool again = r.Until(() => r.CG.InGame && r.C.MenuPauseActive && Paused(r), 8);
        Check(again, "#251: player 2 back from loading while the host is still in its window: paused again");
        hostWin = ""; r.Until(() => !Paused(r), 2);
        Check(!Paused(r), "#251: and unpaused when the host closes it");

        // 12. the host goes quiet (a frozen host): let go after HostQuietSeconds
        hostWin = "inventory"; r.Until(() => r.C.MenuPauseActive, 2);
        r.Hitch(r.C.HostQuietSeconds + 3); r.Step(r.C.HostQuietSeconds + 2);
        Check(!Paused(r) && !r.C.MenuPauseActive, "#251: no word from the host: unpaused (" + r.C.MenuPauseNotice + ")");
        r.Step(3);
        bool back = r.Until(() => r.C.MenuPauseActive, 4);
        Check(back, "#251: the host heard again, still in its window: paused again");

        // 13. the host is lost without a goodbye: unpaused
        r.H.DropConnectionForTest();
        bool free = r.Until(() => r.C.Mode == SessionMode.Offline || r.C.Rejoining, 15);
        Check(free && !Paused(r) && !r.C.MenuPauseActive, "#251: the host's connection is lost: player 2 is unpaused (" + r.C.Mode + ")");
        r.Stop();

        // 14. the host leaves with a goodbye while in its window: unpaused
        r = MenuRig();
        hostWin = "esc"; r.Until(() => r.C.MenuPauseActive, 2);
        r.H.Stop(); r.Step(2);
        Check(r.C.Mode == SessionMode.Offline && !Paused(r) && !r.C.MenuPauseActive, "#251: the host stops hosting from the Esc menu: player 2 is unpaused");
        r.Stop();

        // 15. switch off from the start: nothing paused
        FeatureSwitches.Set(FeatureSwitches.MenuPause, false);
        r = MenuRig();
        hostWin = "inventory"; r.Step(3);
        Check(!Paused(r) && r.C.MenuPausesTaken == 0 && r.C.HostActivity == "inventory", "#251: switch off: the host's window is shown, nothing is paused");
        r.Stop();
        FeatureSwitches.Set(FeatureSwitches.MenuPause, true);
    }
}

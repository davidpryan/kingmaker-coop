using System;
using System.Linq;
using KingmakerCoop;

/// <summary>Thread "activity" (issue #55, step 1): the host's window or menu on the keep-alive, the client's light, the
/// host's light per player, the switch, and older peers. In-memory link with lag (LifeRig), no ports.</summary>
static class ActivityTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[activity] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Words(); Expect(); Flow(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.HostWindows, true); }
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
            && Activity.FromGameOverReason("QuestFailed") == "gameover-quest" && Activity.FromGameOverReason("Won") == "gameover-other" && Activity.FromGameOverReason("SomethingNew") == "gameover-other",
            "#215: the game's game-over reasons become codes (no reason: the party was defeated; unknown: 'the game's end screen')");
        foreach (string over in new[] { "gameover", "gameover-main", "gameover-kingdom", "gameover-quest", "gameover-other" })
            Check(Activity.Clean(over) == over && Activity.IsGameOver(over) && Activity.StopsWorld(over) && Activity.Describe(over).StartsWith("on the game"), "#215: '" + over + "' is a known code, a game over, and stops that world: " + Activity.Describe(over));
        Check(!Activity.IsGameOver("") && !Activity.IsGameOver("inventory") && !Activity.IsGameOver("away") && !Activity.IsGameOver("gameoverx") && !Activity.IsGameOver(null), "#215: nothing else is a game over");
        Check(Activity.HostLine("gameover") == "the host is on the game-over screen (the party was defeated); waiting for them to load a save", "#215: light words: " + Activity.HostLine("gameover"));
        Check(Activity.HostNotice("gameover").StartsWith("The host is on the game-over screen (the party was defeated).") && Activity.HostNotice("gameover").Contains("wait for the host to load a save")
            && Activity.HostNotice("gameover-main").Contains("a character the story needs has died"), "#215: the on-screen line: " + Activity.HostNotice("gameover"));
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
        r.Stop();
        Check(r.C.HostActivity == "" && r.H.PlayerActivity(1) == "", "after leaving: nothing remembered");
    }
}

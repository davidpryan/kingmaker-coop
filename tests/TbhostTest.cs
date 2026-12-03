using System;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>Issue #379 (switch "tbhost"): the host's turn-based setting wins on a joined copy. No network, no game.</summary>
static class TbhostTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[tbhost] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Gate(); Follow(); Leave(); Words(); Wiring(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "TBHOST PASSED" : "TBHOST: " + failed + " FAILED");
        return failed;
    }

    static void Gate()
    {
        var r = new TbhostRule();
        Check(!r.AllowLocalChange(true, true, true) && r.Refused == 1, "a joined, welcomed copy with the switch on refuses its own button and key");
        Check(r.AllowLocalChange(false, true, true) && r.AllowLocalChange(true, false, true) && r.AllowLocalChange(true, true, false) && r.Refused == 1,
            "switch off, the host, or not welcomed yet: the button works as in the game");
        Check(TbhostRule.RefuseLine == "the host decides turn-based mode", "the refusal line's wording");
    }

    static void Follow()
    {
        var r = new TbhostRule();
        bool restore;
        Check(r.Tick(true, true, true, null, false, true, true, 0, out restore) == null, "nothing before the host's setting is heard");
        Check(r.Tick(true, true, true, true, false, false, true, 0, out restore) == null, "nothing while not in the game (loading the host's save)");
        bool? w = r.Tick(true, true, true, true, false, true, true, 1, out restore);
        Check(w == true && !restore && r.Own == false && r.Applied == 1, "at join: the host's value is set here and this player's own is kept");
        Check(r.Tick(true, true, true, true, false, true, true, 1.5, out restore) == null, "a write the game did not keep is not tried every frame");
        Check(r.Tick(true, true, true, true, false, true, true, 3.5, out restore) == true && r.Applied == 2, "... but again after " + TbhostRule.RetrySeconds + " s");
        Check(r.Tick(true, true, true, true, true, true, true, 4, out restore) == null, "the same as the host's: nothing to do");
        Check(r.Tick(true, true, true, false, true, true, true, 10, out restore) == false && r.Own == false, "the host switches off: so does this copy; the own value stays the first one kept");
        Check(r.Tick(true, true, false, false, false, true, true, 11, out restore) == null && r.Own == false, "a rejoin (joined, not welcomed): nothing is put back yet");
    }

    static void Leave()
    {
        var r = new TbhostRule();
        bool restore;
        r.Tick(true, true, true, true, false, true, true, 0, out restore);
        Check(r.Tick(false, false, false, null, true, false, false, 1, out restore) == null && r.Own == false, "leaving during a loading screen: the own value waits");
        bool? w = r.Tick(false, false, false, null, true, false, true, 2, out restore);
        Check(w == false && restore && r.Own == null && r.Restored == 1, "after leaving: this player's own value comes back once");
        Check(r.Tick(false, false, false, null, false, false, true, 3, out restore) == null, "... and only once");
        var s = new TbhostRule();
        s.Tick(true, true, true, true, false, true, true, 0, out restore);
        Check(s.Tick(false, true, true, true, true, true, true, 1, out restore) == false && restore, "the switch turned off while joined: the own value comes back");
        var same = new TbhostRule();
        same.Tick(true, true, true, true, false, true, true, 0, out restore);
        Check(same.Tick(false, false, false, null, false, true, true, 1, out restore) == null && same.Own == null && same.Restored == 0, "already the own value on leaving: nothing written");
        Check(TbhostRule.AppliedLine(true) == "turn-based mode on: the host's setting", "the line when the host's value is set here");
    }

    /// <summary>The 2026-12-02 game run: "expect-same order 3" compared "host turn" (host) with "host in" (joined copy)
    /// because the per-copy words came after the order. The order is the last field now.</summary>
    static void Words()
    {
        string host = "ok: setting on, turn-based combat yes, round 1, current Linzi (Acting, owner P2), host turn 3, order Linzi:18,Kobold:12";
        string client = "ok: setting on, turn-based combat yes, round 1, current Linzi (Acting, mine), host in turn-based combat, host turn 3 (Linzi, round 1), started here 3, following yes, corrections 0, host setting on, host decides yes, own setting kept off, order Linzi:18,Kobold:12";
        Check(TestBot.WordsAfter(host, "order", 3) == TestBot.WordsAfter(client, "order", 3) && TestBot.WordsAfter(host, "order", 3) == "Linzi:18,Kobold:12", "expect-same order 3 reads only the order on both copies");
        Check(TestBot.WordsAfter(host, "setting", 1) == "on" && TestBot.WordsAfter(client, "setting", 1) == "on" && TestBot.WordsAfter(client, "turn-based", 2) == "combat yes",
            "expect-same setting 1 / turn-based 2 read this copy's own setting and mode first");
        string repo = Repo();
        if (repo == null) { Check(false, "repository not found"); return; }
        string turns = File.ReadAllText(Path.Combine(repo, "src/Game/GameBridge.Turns.cs"));
        int order = turns.IndexOf("sb.Append(\", order \"", StringComparison.Ordinal), hostTurn = turns.IndexOf("sb.Append(\", host turn \"", StringComparison.Ordinal);
        Check(order > 0 && hostTurn > 0 && order > hostTurn, "tb-state appends the order after the per-copy fields");
    }

    static void Wiring()
    {
        string repo = Repo();
        if (repo == null) { Check(false, "repository not found"); return; }
        var sw = FeatureSwitches.Find(FeatureSwitches.TbHost);
        Check(sw != null && sw.On && !sw.OptIn, "switch tbhost exists and is on by default");
        Check(HookOwners.Patches.ContainsKey("TbhostTogglePrefix") && HookOwners.Patches["TbhostTogglePrefix"] == FeatureSwitches.TbHost, "the button hook belongs to it");
        string main = File.ReadAllText(Path.Combine(repo, "src/Main.cs"));
        Check(main.Contains("\"OnTBMToggle\", new Type[0], \"TbhostTogglePrefix\""), "the hook is on IngameMenuController.OnTBMToggle (the HUD button and the SwitchTBM key)");
        string turns = File.ReadAllText(Path.Combine(repo, "tests/scenarios/turns.txt"));
        var lines = turns.Split('\n').Select(l => l.Trim()).ToList();
        int toggle = lines.IndexOf("C tb-toggle"), off = lines.IndexOf("H tb-set off");
        Check(toggle > 0 && off > toggle && lines.Contains("# features: turns, tbhost") && lines.Skip(off).Contains("expect-same setting 1"),
            "turns scenario: player 2 presses the button mid-fight, then the host switches off and both copies compare the setting");
    }

    static string Repo()
    {
        string d = Directory.GetCurrentDirectory();
        for (int i = 0; i < 6 && d != null; i++, d = Path.GetDirectoryName(d))
            if (File.Exists(Path.Combine(d, "AGENTS.md")) && Directory.Exists(Path.Combine(d, "tests/scenarios"))) return d;
        return null;
    }
}

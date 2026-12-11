// Risk walkthrough-middle 7 (switch "dlgactor"): a conversation answer spoken by a random party member takes the host's
// draw on a joined copy (src/Dlgactor.cs). No sockets.
using System;
using System.Collections.Generic;
using KingmakerCoop;

static class DlgactorTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[dlgactor] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        // CharacterSelection.Type in 2.1.7b: Clear 0, Keep 1, Random 2, Player 3, Manual 4, Companion 5.
        Check(Dlgactor.IsRandom(2) && !Dlgactor.IsRandom(0) && !Dlgactor.IsRandom(1) && !Dlgactor.IsRandom(3) && !Dlgactor.IsRandom(4) && !Dlgactor.IsRandom(5), "only the Random selection type is this feature's");

        Check(Dlgactor.HostRecords(true, true, 2, true), "the host records a Random answer's draw inside its own answer");
        Check(!Dlgactor.HostRecords(true, false, 2, true), "not a draw outside an answer (the answer list's display calls SelectUnit too)");
        Check(Dlgactor.KeepDrawn(null, "u1") == "u1" && Dlgactor.KeepDrawn("u1", "u2") == "u1", "review L 681: a second draw in the same answer keeps the first");
        Check(!Dlgactor.HostRecords(false, true, 2, true) && !Dlgactor.HostRecords(true, true, 4, true) && !Dlgactor.HostRecords(true, true, 2, false), "not on a joined copy, not a Manual answer, not with the switch off");

        var marker = new Dictionary<string, string> { { "answer", "g1" } };
        Dlgactor.AddTo(marker, null);
        Check(!marker.ContainsKey(Dlgactor.Field), "nothing drawn: the marker stays as before (older joined copies read it unchanged)");
        Dlgactor.AddTo(marker, "unit-7");
        Check(marker[Dlgactor.Field] == "unit-7", "a draw goes with the answer's marker");

        Check(Dlgactor.ClientDecides(true, true, 2, true, "unit-7", true) == "host", "a joined copy playing the host's Random answer takes the host's unit");
        Check(Dlgactor.ClientDecides(true, true, 2, true, null, false) == "own", "no unit from the host: draws its own (and says so)");
        Check(Dlgactor.ClientDecides(true, true, 2, true, "unit-7", false) == "own", "the host's unit is not one this copy could pick: draws its own");
        Check(Dlgactor.ClientDecides(true, false, 2, true, "unit-7", true) == "game", "outside the host's answer (the answer list's display) the game runs untouched");
        Check(Dlgactor.ClientDecides(false, true, 2, true, "unit-7", true) == "game" && Dlgactor.ClientDecides(true, true, 4, true, "unit-7", true) == "game"
              && Dlgactor.ClientDecides(true, true, 2, false, "unit-7", true) == "game", "the host, a Manual answer and the switch off are left to the game");

        Check(Dlgactor.OwnLine("RefuseName", null, false).Contains("did not come") && Dlgactor.OwnLine("RefuseName", "u1", false).Contains("not a character"), "the own-draw line says why");
        Check(Dlgactor.Report(true, 2, 0, 0, "u1").StartsWith("ok: host: 2"), "bot word on the host");
        Check(Dlgactor.Report(false, 0, 3, 0, null).StartsWith("ok: joined: 3 from the host") && Dlgactor.Report(false, 0, 3, 1, null).StartsWith("fail:"), "bot word on a joined copy fails when it drew its own");

        Check(FeatureSwitches.Find(FeatureSwitches.DialogActor) != null && FeatureSwitches.On(FeatureSwitches.DialogActor), "the switch dlgactor exists and is on by default");
        // 2026-12-11 (dlc2-centaur-check, PC run 2026-12-10-fix-threads-pairs-1): the game's BlueprintCue.CanShow refuses a cue whose speaker
        // unit is not in the area, so "dialog-open" of such a conversation never began. The bot word must start it with the
        // speakers not required (and give that back), the way the game's own tools do.
        string root = System.IO.Directory.GetCurrentDirectory();
        while (root != null && !System.IO.File.Exists(System.IO.Path.Combine(root, "AGENTS.md"))) root = System.IO.Path.GetDirectoryName(root);
        if (root == null) Check(false, "no repository folder (AGENTS.md) above the current folder");
        else
        {
            string part = System.IO.File.ReadAllText(System.IO.Path.Combine(root, "src/Game/GameBridge.Dlgactor.cs"));
            int open = part.IndexOf("string BotDialogOpen(", StringComparison.Ordinal);
            int end = open < 0 ? -1 : part.IndexOf("string BotDlgactorSeek(", open, StringComparison.Ordinal);
            string body = open < 0 || end < 0 ? "" : part.Substring(open, end - open);
            int make = body.IndexOf("MakeSpeakersNotRequired()", StringComparison.Ordinal), start = body.IndexOf("StartDialogWithoutTarget(", StringComparison.Ordinal);
            Check(make > 0 && start > make && part.Contains("BotDialogOpenRelease()") && part.Contains("token.Dispose()"),
                "dialog-open turns the game's required-speaker rule off before it starts the conversation and gives it back later (a cue whose speaker unit is absent cannot be shown)");
        }
        return failed;
    }
}

using System;
using System.Linq;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Thread "itemuse" (issue #146): the host answers an item use it does not carry out. Game-free wording and a LifeRig, no ports.</summary>
static class ItemuseTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[itemuse] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Wording(); Answers(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "ITEMUSE PASSED" : "ITEMUSE: " + failed + " FAILED");
        return failed;
    }

    static void Wording()
    {
        Check(ItemUseAnswers.HostRefusal(true, true, "Linzi", "", true, false, true, "Potion of Cure Light Wounds") == null, "used: nothing to say");
        string notTheirs = ItemUseAnswers.HostRefusal(true, false, "Valerie", "Hosty", true, false, true, "Potion of Cure Light Wounds");
        Check(notTheirs == "Valerie is not your character: ask Hosty to use Potion of Cure Light Wounds", "not the asker's character: named, with its player (" + notTheirs + ")");
        string none = ItemUseAnswers.HostRefusal(true, true, "Linzi", "", false, false, false, "Potion of Cure Light Wounds");
        Check(none == "the host's party has no usable Potion of Cure Light Wounds left", "no usable copy on the host (" + none + ")");
        string combat = ItemUseAnswers.HostRefusal(true, true, "Linzi", "", false, true, false, "Potion of Cure Light Wounds");
        Check(combat.StartsWith("the host's party is in combat: Potion of Cure Light Wounds cannot be used from the inventory window"), "no usable copy because the host is in combat: said so (" + combat + ")");
        string refused = ItemUseAnswers.HostRefusal(true, true, "Linzi", "", true, false, false, "Scroll of Bless");
        Check(refused == "the host's game refused to use Scroll of Bless now", "the game refused (" + refused + ")");
        string unknown = ItemUseAnswers.HostRefusal(false, false, "", "", false, false, false, "");
        Check(unknown == "the host's game does not know that character: that item was not used", "an unknown user, no item name (an older copy): still a full sentence (" + unknown + ")");
        Check(ItemUseAnswers.HostRefusal(true, false, "", "", false, false, false, null) == "that character is not your character: ask its player to use that item", "no names at all: stand-in words");
        Check(new[] { notTheirs, none, combat, refused, unknown }.Distinct().Count() == 5, "each way out has its own line (the same line again is rate-limited, another is not)");

        Check(ItemUseAnswers.NotYoursLine("Valerie", "Hosty") == "Valerie is Hosty's character: only they can use an item for them (it stays in the shared inventory)", "the line on the joined copy for another player's character");
        Check(ItemUseAnswers.NotYoursLine("", "").StartsWith("that character is another player's character"), "without names: stand-in words");
        Check(ItemUseAnswers.NotYoursKey("u1") != ItemUseAnswers.NotYoursKey("u2") && ItemUseAnswers.NotYoursKey(null) == "itemuse-", "one line per character");
        string odd = ItemUseAnswers.Clean("  A\nB\t" + new string('x', 200));
        Check(odd.Length <= ItemUseAnswers.MaxName && !odd.Contains("\n") && !odd.Contains("\t") && odd.StartsWith("A B"), "a name from the other copy: no line breaks, capped at " + ItemUseAnswers.MaxName + " (" + odd.Length + ")");
        Check(ItemUseAnswers.Clean(null) == "" && ItemUseAnswers.Clean("   ") == "", "no name: empty");
        Check(FeatureSwitches.All.Any(f => f.Name == FeatureSwitches.ItemAnswers && f.Side == "both" && !f.OptIn) && FeatureSwitches.On(FeatureSwitches.ItemAnswers), "the switch 'itemanswers' exists and is on by default");
    }

    /// <summary>What the host's game layer does with each answer (GameBridge.ItemuseAnswer): Session.Refuse to the asker.</summary>
    static void Answers()
    {
        var r = new LifeRig();
        r.H.ReadySaveMinutes = 0;
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 20);
        Check(joined, "the client joined (" + r.C.Phase + ")");
        r.Step(2);
        var detail = new Dictionary<string, string> { { "kind", ItemUseAnswers.Kind } };
        string[] reasons = {
            ItemUseAnswers.HostRefusal(true, false, "Valerie", "H", true, false, true, "Potion"),
            ItemUseAnswers.HostRefusal(true, true, "Linzi", "", false, false, false, "Potion"),
            ItemUseAnswers.HostRefusal(true, true, "Linzi", "", true, false, false, "Potion"),
        };
        int got0 = r.C.RefusalsReceived, sent0 = r.H.RefusalsSent;
        for (int i = 0; i < reasons.Length; i++)
        {
            Check(r.H.Refuse(r.C.LocalId, reasons[i], detail), "path " + (i + 1) + ": the host answers the asking player");
            r.Until(() => r.C.RefusalsReceived == got0 + i + 1, 3);
            Check(r.C.LastRefusal == reasons[i], "path " + (i + 1) + ": it reaches the asker in plain words (" + r.C.LastRefusal + ")");
            Check(!r.H.Refuse(r.C.LocalId, reasons[i], detail), "path " + (i + 1) + ": a repeated click within " + Session.RefusalRepeatSeconds + " s does not send the line again");
        }
        r.Step(1);
        Check(r.C.RefusalsReceived == got0 + 3 && r.H.RefusalsSent == sent0 + 3, "three ways out, one line each (" + (r.C.RefusalsReceived - got0) + " received)");
        Check(r.CG.GameMessages.Count(m => m.Contains(Session.RefusedTopic) && m.Contains("kind=" + ItemUseAnswers.Kind)) == 3 && !r.HG.GameMessages.Any(m => m.Contains(Session.RefusedTopic)),
            "the asker's game layer gets them (for the screen), the host's own does not");
        Check(!r.CG.GameMessages.Any(m => m.Contains(Session.RefusedTopic) && m.Contains("cancel=1")), "none of them cancels an order on the asker's copy");
        r.Stop();
    }
}

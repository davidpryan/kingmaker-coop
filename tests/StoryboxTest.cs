using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Issue #375: story message boxes are answered by the host (src/Storybox.cs). No ports.</summary>
static class StoryboxTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[storybox] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Keys(); Pairing(); Expiry(); Lines(); Switch(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "STORYBOX PASSED" : "STORYBOX: " + failed + " FAILED");
        return failed;
    }

    static void Keys() {
        Check(StoryBoxes.Key("ShowDialogBox", "abc") == "ShowDialogBox:abc" && StoryBoxes.Key("ShowDialogBox", "") == "ShowDialogBox" && StoryBoxes.Key(null, null) == "?", "a box's key is its action type and text key");
        Check(StoryBoxes.Key(StoryBoxes.KingdomKey, null) == StoryBoxes.KingdomKey, "the kingdom box's key is its action type");
        Check(!StoryBoxes.CallbackRunsOnClient(StoryBoxes.KingdomKey), "the kingdom's 'spend time' answer never runs a kingdom day on a joined copy");
        Check(StoryBoxes.CallbackRunsOnClient("ShowDialogBox:abc") && StoryBoxes.CallbackRunsOnClient("ShowMessageBox"), "a story box's own branch runs on the joined copy with the host's button");
        var m = StoryBoxes.Answer("ShowDialogBox:abc", "Yes");
        Check(m["key"] == "ShowDialogBox:abc" && m["button"] == "Yes" && m.Count == 2, "the host's answer message carries key and button");
    }

    static void Pairing() {
        // The joined copy's box opens first: it waits, and the host's answer is for it.
        var b = new StoryBoxes();
        int id;
        Check(b.Open("K", 0, out id) == null && id > 0 && b.Waiting == 1, "a box opened before the host answered waits");
        Check(b.HostAnswer("K", "Yes", 3) == id && b.Waiting == 0 && b.AnswersKept == 0, "the host's answer answers the waiting box");
        // The host was quicker: its answer is kept and used by the next box with that key.
        Check(b.HostAnswer("K", "No", 4) == 0 && b.AnswersKept == 1, "an answer no box asked for yet is kept");
        int id2;
        Check(b.Open("Other", 5, out id2) == null && id2 > 0, "a box with another key does not take it");
        int id3;
        Check(b.Open("K", 6, out id3) == "No" && id3 == 0 && b.AnswersKept == 0, "the next box with that key takes the kept answer at once");
        Check(b.HostAnswer("Other", "Close", 7) == id2 && b.Waiting == 0, "the other box gets its own answer");
        // Two boxes with the same key: oldest first.
        int x1, x2;
        b.Open("D", 10, out x1); b.Open("D", 11, out x2);
        Check(b.HostAnswer("D", "Yes", 12) == x1 && b.HostAnswer("D", "No", 13) == x2, "boxes with the same key are answered oldest first");
        // Kept answers in order too.
        b.HostAnswer("E", "Yes", 20); b.HostAnswer("E", "No", 21);
        int e;
        Check(b.Open("E", 22, out e) == "Yes" && b.Open("E", 23, out e) == "No", "kept answers are used oldest first");
        // Bounded.
        var c = new StoryBoxes();
        for (int i = 0; i < StoryBoxes.MaxKept + 5; i++) c.HostAnswer("k" + i, "Yes", 0);
        int w;
        for (int i = 0; i < StoryBoxes.MaxKept + 5; i++) c.Open("w" + i, 0, out w);
        Check(c.AnswersKept == StoryBoxes.MaxKept && c.Waiting == StoryBoxes.MaxKept, "at most " + StoryBoxes.MaxKept + " answers and waiting boxes are kept");
    }

    static void Expiry() {
        var b = new StoryBoxes();
        int id;
        b.Open("K", 0, out id);
        Check(b.Expire(StoryBoxes.PendingKeep - 1).Count == 0 && b.Waiting == 1, "a waiting box is kept while the host may still answer");
        List<int> gone = b.Expire(StoryBoxes.PendingKeep + 1);
        Check(gone.Count == 1 && gone[0] == id && b.Waiting == 0, "a box the host never answered is dropped after " + StoryBoxes.PendingKeep + " s");
        Check(b.HostAnswer("K", "Yes", StoryBoxes.PendingKeep + 2) == 0 && b.AnswersKept == 1, "a late answer for a dropped box is only kept");
        int id2;
        Check(b.Open("K", StoryBoxes.PendingKeep + 2 + StoryBoxes.HostAnswerKeep + 1, out id2) == null && id2 > 0, "a kept answer is forgotten after " + StoryBoxes.HostAnswerKeep + " s (an old answer never decides a new box)");
        List<int> cleared = b.Clear();
        Check(cleared.Count == 1 && cleared[0] == id2 && b.Waiting == 0 && b.AnswersKept == 0, "a load or the end of the session drops everything");
    }

    static void Lines() {
        string wait = StoryBoxes.WaitLine("Spend time in the kingdom?");
        Check(wait.Contains("host") && wait.Contains("'Spend time in the kingdom?'"), "the waiting line says the question and that the host answers (" + wait + ")");
        string done = StoryBoxes.AnsweredLine("Q", "Yes", true), kept = StoryBoxes.AnsweredLine("Q", "Yes", false);
        Check(done.Contains("'Yes'") && done.Contains("did the same") && kept.Contains("host's state"), "the answered line says the host's button and what this copy did");
        Check(StoryBoxes.Short(new string('x', 200)).Length <= 82 && StoryBoxes.Short("a\nb") == "'a b'" && StoryBoxes.Short(null) == "a story question", "the question is shortened to one line");
        Check(StoryBoxes.DroppedLine("Q").Contains("did not ask") && StoryBoxes.KingdomLine().Contains("kingdom"), "dropped and kingdom lines");
    }

    static void Switch() {
        FeatureInfo f = FeatureSwitches.Find(FeatureSwitches.StoryBox);
        Check(f != null && f.OptIn && !f.On && FeatureSwitches.OptIn.Contains(f), "'storybox' is an opt-in switch, off by default");
        foreach (string p in new[] { "StoryBoxDialogPrefix", "StoryBoxMessagePrefix", "StoryBoxKingdomPrefix", "StoryBoxActionPostfix", "StoryBoxShowPrefix" })
            Check(HookOwners.Patches.ContainsKey(p) && HookOwners.Patches[p] == FeatureSwitches.StoryBox, p + " belongs to the switch 'storybox'");
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Issue #375: story message boxes are answered by the host (src/Storybox.cs). No ports.</summary>
static class StoryboxTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[storybox] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Keys(); Pairing(); Expiry(); Lines(); Switch(); SpeakerOwns(); SpeakerAsks(); HostTakesBack(); SpeakerSwitch(); }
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
        Check(f != null && f.OptIn && f.On && FeatureSwitches.OptIn.Contains(f), "'storybox' is an opt-in switch, on by default");
        foreach (string p in new[] { "StoryBoxDialogPrefix", "StoryBoxMessagePrefix", "StoryBoxKingdomPrefix", "StoryBoxActionPostfix", "StoryBoxShowPrefix" })
            Check(HookOwners.Patches.ContainsKey(p) && HookOwners.Patches[p] == FeatureSwitches.StoryBox, p + " belongs to the switch 'storybox'");
    }
    // ---- finding U5 (n-player sweep F): under "dlgspeaker" a story box in a conversation belongs to its speaker

    const int Host = 0, P2 = 2, P3 = 3, P4 = 4;

    static void SpeakerOwns() {
        Check(StoryBoxOwners.OwnerFor("ShowDialogBox:sure", true, P3, Host, true) == P3, "U5: a box opened in a conversation whose speaker is player 3 (present) is player 3's");
        Check(StoryBoxOwners.OwnerFor("ShowDialogBox:sure", true, Host, Host, true) == Host, "U5: the host's own conversation: the host answers");
        Check(StoryBoxOwners.OwnerFor("ShowDialogBox:sure", false, -1, Host, false) == Host && StoryBoxOwners.OwnerFor("ShowDialogBox:sure", false, P3, Host, true) == Host, "U5: no conversation open (a cutscene, an area script): the host answers");
        Check(StoryBoxOwners.OwnerFor("ShowDialogBox:sure", true, P3, Host, false) == Host, "U5: a speaker who is not present (away, loading, elsewhere) does not get the box: the host answers");
        Check(StoryBoxOwners.OwnerFor(StoryBoxes.KingdomKey, true, P3, Host, true) == Host, "U5: the kingdom's 'spend time' box is always the host's");
        Check(StoryBoxOwners.SpeakerShows("ShowDialogBox:sure", P3, P3, Host), "U5: the speaker's copy shows the box itself");
        Check(!StoryBoxOwners.SpeakerShows("ShowDialogBox:sure", P3, P2, Host) && !StoryBoxOwners.SpeakerShows("ShowDialogBox:sure", P3, P4, Host), "U5: players 2 and 4 do not show it (they wait for the answer)");
        Check(!StoryBoxOwners.SpeakerShows("ShowDialogBox:sure", -1, P3, Host) && !StoryBoxOwners.SpeakerShows(StoryBoxes.KingdomKey, P3, P3, Host), "U5: no conversation, or the kingdom box: no copy but the host's shows it");
    }

    static void SpeakerAsks() {
        var o = new StoryBoxOwners();
        int id = o.Hold("K", P3, 0);
        string why;
        Check(o.Ask(P2, "K", "Yes", out why) == 0 && why == StoryBoxOwners.WhyNotOwner && o.Count == 1, "U5: player 2's answer to player 3's box is refused, the box stays open (" + why + ")");
        Check(o.Ask(Host, "K", "Yes", out why) == 0 && o.Count == 1, "U5: a box.ask in the host's name does not answer it either");
        Check(o.Ask(P3, "K", "Maybe", out why) == 0 && why == StoryBoxOwners.WhyButton && o.Count == 1, "U5: a button the box has not is refused");
        Check(o.Ask(P3, "Other", "Yes", out why) == 0 && why == StoryBoxOwners.WhyNoBox, "U5: an answer for a box that is not open is refused");
        Check(o.Ask(P3, "K", "No", out why) == id && why == null && o.Count == 0, "U5: the speaker's answer answers the box the host holds for them");
        Check(o.Ask(P3, "K", "Yes", out why) == 0 && why == StoryBoxOwners.WhyNoBox, "U5: a second click (the box is answered) is refused, nothing runs twice");
        // Two boxes with the same key, two owners: each answers their own, oldest first.
        int a = o.Hold("D", P3, 1), b = o.Hold("D", P4, 2), c = o.Hold("D", P3, 3);
        Check(o.Ask(P4, "D", "Yes", out why) == b && o.Ask(P3, "D", "Yes", out why) == a && o.Ask(P3, "D", "Yes", out why) == c && o.Count == 0, "U5: same key, two owners: each answers their own box, oldest first");
        Check(o.OwnerOf(a) == -1 && o.OwnerOf(o.Hold("E", P2, 4)) == P2, "U5: the owner of a held box is known until it is answered");
        var m = StoryBoxOwners.AskMessage("K", "Yes");
        Check(m["key"] == "K" && m["button"] == "Yes" && StoryBoxOwners.AskTopic == "box.ask" && StoryBoxOwners.AskTopic != StoryBoxes.Topic, "U5: the speaker's click goes as box.ask with key and button");
    }

    static void HostTakesBack() {
        Func<int, bool> all = p => true, none = p => false;
        var o = new StoryBoxOwners();
        int id = o.Hold("K", P3, 0);
        Check(o.Reclaim(5, all, all, P3).Count == 0 && o.Count == 1, "U5: the speaker present and still the speaker: the box stays theirs");
        Check(o.Reclaim(6, all, all, -1).Count == 0 && o.Count == 1, "U5: the conversation ended after the answer: the box outlives it and stays the speaker's");
        var back = o.Reclaim(7, p => p != P3, all, P3);
        Check(back.Count == 1 && back[0].Key == id && back[0].Value == StoryBoxOwners.ReclaimGone && o.Count == 0, "U5: the speaker left the session: the host takes the box at once");
        id = o.Hold("K", P3, 10);
        back = o.Reclaim(11, all, all, Host);
        Check(back.Count == 1 && back[0].Key == id && back[0].Value == StoryBoxOwners.ReclaimHanded, "U5: the host took the conversation over (or it was handed on): the host takes the box");
        id = o.Hold("K", P3, 20);
        Check(o.Reclaim(21, all, none, P3).Count == 0 && o.Reclaim(21 + DialogSpeaker.AwaySeconds - 1, all, none, P3).Count == 0, "U5: the speaker away (Esc menu): kept for " + DialogSpeaker.AwaySeconds + " s");
        Check(o.Reclaim(22 + DialogSpeaker.AwaySeconds - 1, all, all, P3).Count == 0, "U5: back in time: kept");
        Check(o.Reclaim(23 + DialogSpeaker.AwaySeconds, all, none, P3).Count == 0, "U5: away again: the wait starts again");
        back = o.Reclaim(23 + 2 * DialogSpeaker.AwaySeconds, all, none, P3);
        Check(back.Count == 1 && back[0].Value == StoryBoxOwners.ReclaimAway, "U5: away for " + DialogSpeaker.AwaySeconds + " s: the host takes the box");
        id = o.Hold("K", P3, 100);
        Check(o.Reclaim(100 + StoryBoxOwners.OwnerKeep - 1, all, all, P3).Count == 0, "U5: the speaker is thinking: kept");
        back = o.Reclaim(100 + StoryBoxOwners.OwnerKeep, all, all, P3);
        Check(back.Count == 1 && back[0].Value == StoryBoxOwners.ReclaimLate, "U5: no answer in " + StoryBoxOwners.OwnerKeep + " s: the host takes the box");
        Check(StoryBoxOwners.OwnerKeep + DialogSpeaker.AwaySeconds < StoryBoxes.PendingKeep, "U5: the host takes the box back well before the other copies drop their waiting box (" + StoryBoxes.PendingKeep + " s)");
        string why;
        Check(o.Ask(P3, "K", "Yes", out why) == 0 && why == StoryBoxOwners.WhyNoBox, "U5: the speaker's late click after the host took the box is refused");
        o.Hold("K", P3, 200); o.Hold("L", P4, 200);
        Check(o.Clear().Count == 2 && o.Count == 0, "U5: a load or the session's end gives every held box back to the host");
        Check(StoryBoxOwners.HoldLine("Ann", "Are you sure?").Contains("Ann") && StoryBoxOwners.ReclaimLine("Ann", "Q", StoryBoxOwners.ReclaimAway).Contains("host answers") && StoryBoxOwners.AskLine("Q").Contains("for everyone"), "U5: lines name who answers");
    }

    static void SpeakerSwitch() {
        FeatureInfo f = FeatureSwitches.Find(FeatureSwitches.BoxSpeaker);
        Check(f != null && f.OptIn && f.MustMatchOnAll, "U5: 'boxspeaker' is an opt-in switch that must match on every copy");
    }
}

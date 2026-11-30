using System;
using KingmakerCoop;

/// <summary>Thread "localrefuse" (issue #38): refusals made on a joined player's own copy go to the screen. Game-free rules, no ports.</summary>
static class LocalrefuseTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[localrefuse] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rate(); Hold(); Wording(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "LOCALREFUSE PASSED" : "LOCALREFUSE: " + failed + " FAILED");
        return failed;
    }

    static void Rate()
    {
        var r = new LocalRefusals();
        Check(r.Offer("load", "Co-op: a", 10, 20f, false) == "Co-op: a" && r.Shown == 1 && r.Last == "Co-op: a", "the first refusal of a kind is shown");
        Check(r.Offer("load", "Co-op: a", 15, 20f, false) == null && r.Shown == 1 && r.Skipped == 1, "the same kind again within 20 s is not (repeated clicks)");
        Check(r.Offer("drop", "Co-op: b", 15, 20f, false) == "Co-op: b" && r.Shown == 2, "another kind is shown at once");
        Check(r.Offer("load", "Co-op: a", 30.5, 20f, false) == "Co-op: a" && r.Shown == 3, "the same kind after 20 s is shown again");
        Check(r.Offer("", "x", 40, 20f, false) == null && r.Offer("k", "", 40, 20f, false) == null && r.Offer(null, null, 40, 20f, false) == null && r.Shown == 3, "no key or no text: nothing");
        r.Forget();
        Check(r.Offer("load", "Co-op: a", 31, 20f, false) == "Co-op: a" && r.Shown == 4, "a new session: every kind may be shown again, the counters stay");
    }

    static void Hold()
    {
        var r = new LocalRefusals();
        Check(r.Offer("party", "Co-op: p", 100, 20f, true) == null && r.Shown == 0, "the screen's line is busy: held back");
        Check(r.Tick(100.5, true) == null && r.Shown == 0, "still busy: still held");
        Check(r.Tick(101.6, false) == "Co-op: p" && r.Shown == 1 && r.Last == "Co-op: p", "shown once the screen is free");
        Check(r.Tick(101.7, false) == null, "and only once");
        Check(r.Offer("party", "Co-op: p", 105, 20f, false) == null, "a held line counts as said for its kind");

        r = new LocalRefusals();
        r.Offer("kingdom", "Co-op: k", 200, 20f, true);
        Check(r.Tick(200 + LocalRefusals.HoldSeconds + 0.1, false) == null && r.Shown == 0 && r.Skipped == 1, "held longer than " + LocalRefusals.HoldSeconds + " s: dropped (old news)");

        r = new LocalRefusals();
        r.Offer("levelup-1", "Co-op: level-up refused", 300, 20f, true, true);
        r.Offer("drop", "Co-op: d", 300.2, 20f, true);
        Check(r.Tick(301.6, false) == "Co-op: level-up refused" && r.Skipped == 1, "an urgent held line (a loading screen follows) is not pushed out by another");
        r.Offer("a", "Co-op: a", 310, 20f, true);
        r.Offer("b", "Co-op: b", 310.1, 20f, true);
        Check(r.Tick(311.7, false) == "Co-op: b", "otherwise the newest held line wins");
    }

    static void Wording()
    {
        Check(LocalRefusals.OwnerFromVerdict("cancelled here: belongs to Host") == "Host", "the owner is read from the order verdict");
        Check(LocalRefusals.OwnerFromVerdict("run and sent") == null && LocalRefusals.OwnerFromVerdict(null) == null
            && LocalRefusals.OwnerFromVerdict("cancelled here: the host decides this") == null, "other verdicts are not explained");
        Check(LocalRefusals.OrderLine("Amiri", "cancelled here: belongs to Host") == "Amiri is Host's character: only they can give orders", "the order line: " + LocalRefusals.OrderLine("Amiri", "cancelled here: belongs to Host"));
        Check(LocalRefusals.OrderLine("", "cancelled here: belongs to ") == "That character is another player's character: only they can give orders", "the order line without names");
        Check(LocalRefusals.OrderLine("Amiri", "cancelled here: not a kind that is sent, host only") == null, "no order line for other cancellations");
        Check(LocalRefusals.LevelUpLine("Valerie", "not her level", 0, false) == "the host could not apply Valerie's level-up (not her level); loading the host's save - your choices here are lost", "a refused level-up says why and what follows");
        Check(LocalRefusals.LevelUpLine("Valerie", "", 2, false) == "the host applied Valerie's level-up without 2 of your choices; loading the host's save", "a level-up with choices refused");
        Check(LocalRefusals.LevelUpLine("", "", 0, true) == "the host did not answer a character's level-up; the host's save will follow", "a level-up the host did not answer");
        Check(LocalRefusals.RollLine("lockpicking") == "Lockpicking is rolled on the host; the result follows" && LocalRefusals.RollLine("") == "This check is rolled on the host; the result follows", "a roll left to the host");

        // The verdict text is the session's: if Session changes it, the game part would stop explaining cancelled orders.
        var rig = new LifeRig();
        rig.H.ReadySaveMinutes = 0;
        bool joined = rig.Until(() => rig.C.Welcomed && rig.C.Phase == SessionPhase.InStep, 20);
        Check(joined, "the client joined (" + rig.C.Phase + ")");
        string owned = "u-main";   // nobody handed it to the client: it is the host's
        bool allowed = rig.C.OnLocalCommand(owned, new KingmakerCoop.Net.CommandMsg { UnitId = owned, Kind = KingmakerCoop.Net.CommandKind.Move, HasPoint = true }, true);
        Check(!allowed && LocalRefusals.OwnerFromVerdict(rig.C.LastVerdict) == "H", "an order for the host's character is cancelled with a verdict the line understands (" + rig.C.LastVerdict + ")");
    }
}

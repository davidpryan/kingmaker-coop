using System;
using KingmakerCoop;

/// <summary>Thread "localrefuse" (issue #38): refusals made on a joined player's own copy go to the screen. Game-free rules, no ports.</summary>
static class LocalrefuseTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[localrefuse] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rate(); Hold(); Screen(); Wording(); }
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

    // #160: the screen's one line is shared; a host refusal that comes right after a line made here is not lost.
    static void Screen()
    {
        var s = new ScreenLines();
        string roll = "Co-op: Lockpicking is rolled on the host; the result follows", host = "Co-op: not done on the host - the lock is jammed";
        Check(s.Offer(roll, 50, ScreenLines.Local) == roll && s.Shown == 1, "a line made on this copy goes to a free screen at once");
        string early = s.Offer(host, 50.3, ScreenLines.HostRefusal);
        string before = s.Tick(51.0), after = s.Tick(51.55);
        Check(early == null && before == null && after == host && s.Shown == 2 && s.Dropped == 0, "the host's refusal 0.3 s later waits and comes out once the 1.5 s are over (" + (after ?? "lost") + ")");
        Check(s.Tick(51.6) == null && s.Waiting == 0, "and only once");
        Check(s.Offer(host, 54, ScreenLines.HostRefusal) == null && s.Dropped == 1 && s.Offer(host, 56.6, ScreenLines.HostRefusal) == host, "the same text within 5 s is not repeated; after that it is");

        s = new ScreenLines();
        s.Offer("Co-op: a", 100, ScreenLines.Notice);
        s.Offer("Co-op: here", 100.1, ScreenLines.Local);
        s.Offer("Co-op: not done on the host - x", 100.2, ScreenLines.HostRefusal);
        Check(s.Offer("Co-op: here", 100.3, ScreenLines.Local) == null && s.Waiting == 2, "a text that already waits is not queued twice");
        string first = s.Tick(101.5), none = s.Tick(102.0), second = s.Tick(103.0);
        Check(first == "Co-op: not done on the host - x" && none == null && second == "Co-op: here", "of two waiting lines the host's refusal goes first, the local one 1.5 s later (" + first + " / " + second + ")");

        s = new ScreenLines();
        s.Offer("Co-op: a", 200, ScreenLines.Notice);
        s.Offer("Co-op: old news", 200.1, ScreenLines.Local);
        Check(s.Tick(200.1 + ScreenLines.HoldSeconds + 0.1) == null && s.Waiting == 0 && s.Dropped == 1, "a line that waited more than " + ScreenLines.HoldSeconds + " s is dropped");

        s = new ScreenLines();
        s.Offer("Co-op: a", 300, ScreenLines.Notice);
        s.Offer("Co-op: l1", 300.1, ScreenLines.Local); s.Offer("Co-op: h1", 300.2, ScreenLines.HostRefusal); s.Offer("Co-op: l2", 300.3, ScreenLines.Local);
        s.Offer("Co-op: load", 300.4, ScreenLines.Urgent);
        Check(s.Waiting == ScreenLines.MaxHeld && s.Dropped == 1 && s.Tick(301.5) == "Co-op: load" && s.Tick(303.0) == "Co-op: h1", "at most " + ScreenLines.MaxHeld + " wait: the oldest least important one gives way; a line before a loading screen goes first");
        Check(s.Offer("Co-op: next", 303.2, ScreenLines.Notice) == null && s.Tick(304.5) == "Co-op: next" && s.Dropped == 1 && s.Waiting == 1, "a newer notice goes before a line made here, which keeps its place while more important lines are shown (#225)");
        Check(s.Tick(306.0) == "Co-op: l2" && s.Waiting == 0 && s.TakeDropped().Count == 1, "and is shown when its turn comes; the one pushed out earlier is reported as dropped");
        s.Forget();
        Check(s.Offer("", 400, 0) == null && s.Offer(null, 400, 0) == null && s.Shown == 5, "no text: nothing");

        // #225: who paused behind two host refusals
        s = new ScreenLines(); string got = "";
        s.Offer("Co-op: a line", 0, ScreenLines.Local);
        s.Offer("Co-op: not done on the host - Amiri cannot do that", 0.1, ScreenLines.HostRefusal);
        s.Offer("Co-op: not done on the host - Linzi cannot do that", 0.2, ScreenLines.HostRefusal);
        s.Offer("Co-op: Paused by Bob", 0.3, ScreenLines.Notice);
        for (double t = 0.35; t < 12; t += 0.05) { string l = s.Tick(t); if (l != null) got += "[" + t.ToString("0.0") + " " + l + "]"; }
        Check(got.Contains("Paused by Bob"), "who paused is shown although two host refusals were waiting before it (shown: " + got + "; dropped " + s.Dropped + ")");

        // #225: a refusal made here behind host lines (the issue's check, queue and key timer not connected)
        var r = new LocalRefusals(); s = new ScreenLines(); int shown = 0;
        s.Offer("Co-op: a line", 100, ScreenLines.Notice);
        s.Offer("Co-op: not done on the host - x", 100.1, ScreenLines.HostRefusal);
        s.Offer("Co-op: not done on the host - y", 100.2, ScreenLines.HostRefusal);
        Func<double, bool> click = t => { string l = r.Offer("drop", "Co-op: only the host can drop items", t, LocalRefusals.DefaultSeconds, false); if (l != null && s.Offer(l, t, ScreenLines.Local) != null) shown++; return l != null; };
        click(100.3);
        for (double t = 100.35; t < 106; t += 0.05) { string l = s.Tick(t); if (l != null && l.Contains("drop items")) shown++; }
        bool again = click(106);
        for (double t = 106.05; t < 110; t += 0.05) { string l = s.Tick(t); if (l != null && l.Contains("drop items")) shown++; }
        Check(shown > 0, "a refusal made here that never reached the screen is shown at the next click (offered again: " + again + ", shown " + shown + ", local 'Shown' counter " + r.Shown + ")");

        // #225: a line the queue does drop (three host refusals wait: no room for a line made here) is reported, and
        // the key's timer and the 'Shown' counter are taken back, the way GameBridge.FeedbackDropped does it
        r = new LocalRefusals(); s = new ScreenLines(); shown = 0;
        s.Offer("Co-op: a line", 500, ScreenLines.Notice);
        s.Offer("Co-op: h1", 500.1, ScreenLines.HostRefusal); s.Offer("Co-op: h2", 500.2, ScreenLines.HostRefusal); s.Offer("Co-op: h3", 500.3, ScreenLines.HostRefusal);
        Func<double, bool> wired = t =>
        {
            string l = r.Offer("drop", "Co-op: only the host can drop items", t, LocalRefusals.DefaultSeconds, false);
            if (l != null && s.Offer(l, t, ScreenLines.Local) != null) shown++;
            var gone = s.TakeDropped();
            if (gone != null) foreach (string g in gone) r.NotShown(g);
            return l != null;
        };
        bool firstClick = wired(500.4);
        Check(firstClick && s.Waiting == 3 && s.Dropped == 1 && r.Shown == 0 && r.Skipped == 1 && r.Last == "", "a line made here that finds three host refusals waiting is dropped and does not count as shown (waiting " + s.Waiting + ", local shown " + r.Shown + ")");
        string order = "";
        for (double t = 500.45; t < 506; t += 0.05) { string l = s.Tick(t); if (l != null) order += l.Substring(7) + " "; }
        Check(order == "h1 h2 h3 ", "the three host refusals are all shown, in order (" + order + ")");
        Check(wired(506.5) && shown == 1 && r.Shown == 1, "and the next click, 6 s later and inside the 20 s, shows the refusal made here (shown " + shown + ")");
        Check(!wired(508) && r.Shown == 1 && !r.NotShown("Co-op: some other text") && r.Shown == 1, "a line that was shown keeps its 20 s; an unknown text takes nothing back");

        // #225: notices and host refusals are not dropped for waiting; past MaxImportant the oldest least important gives way
        s = new ScreenLines(); order = "";
        s.Offer("Co-op: a line", 600, ScreenLines.Notice);
        for (int i = 1; i <= 5; i++) s.Offer("Co-op: h" + i, 600 + i * 0.01, ScreenLines.HostRefusal);
        s.Offer("Co-op: n1", 600.1, ScreenLines.Notice);
        for (double t = 600.2; t < 612; t += 0.05) { string l = s.Tick(t); if (l != null) order += l.Substring(7) + " "; }
        Check(order == "h1 h2 h3 h4 h5 n1 " && s.Dropped == 0, "five host refusals and a notice all reach the screen, 1.5 s apart (" + order + ", dropped " + s.Dropped + ")");
        s = new ScreenLines();
        s.Offer("Co-op: a line", 700, ScreenLines.Notice);
        s.Offer("Co-op: n0", 700.01, ScreenLines.Notice);
        for (int i = 1; i <= ScreenLines.MaxImportant; i++) s.Offer("Co-op: h" + i, 700.02 + i * 0.01, ScreenLines.HostRefusal);
        var over = s.TakeDropped();
        Check(s.Waiting == ScreenLines.MaxImportant && over != null && over.Count == 1 && over[0] == "Co-op: n0" && s.TakeDropped() == null, "the queue is bounded: one line more than " + ScreenLines.MaxImportant + " pushes out the oldest least important one, reported once");

        // #225: a line that states what is true now ("Paused by") is replaced in place by a newer one of its slot
        s = new ScreenLines(); order = "";
        s.Offer("Co-op: a line", 800, ScreenLines.Local);
        s.Offer("Co-op: Paused by Bob", 800.1, ScreenLines.Notice, "pause");
        s.Offer("Co-op: the host is in the inventory", 800.2, ScreenLines.Notice);
        s.Offer("Co-op: Unpaused by Bob", 800.3, ScreenLines.Notice, "pause");
        Check(s.Waiting == 2 && s.TakeDropped() == null, "a newer pause line takes the waiting one's place (waiting " + s.Waiting + ")");
        for (double t = 800.35; t < 806; t += 0.05) { string l = s.Tick(t); if (l != null) order += l.Substring(7) + " | "; }
        Check(order == "Unpaused by Bob | the host is in the inventory | ", "only the newest pause line is shown, in the older one's turn (" + order + ")");
        s.Offer("Co-op: Paused by Bob", 810, ScreenLines.Notice, "pause");
        s.Offer("Co-op: Unpaused by Bob", 810.2, ScreenLines.Notice, "pause");
        Check(s.Offer("Co-op: Paused by Bob", 810.4, ScreenLines.Notice, "pause") == null && s.Waiting == 0, "paused, unpaused, paused within a moment: the line on screen is already right, nothing stale waits");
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
        // #309: only a character's owner may send its level-up; the refusal reads through LevelUpLine on the sender's copy.
        Check(LocalRefusals.LevelUpOwnerWhy(2, 2, "Player 2") == null && LocalRefusals.LevelUpOwnerWhy(1, 1, "Host") == null, "#309: a level-up for the sender's own character is not refused");
        Check(LocalRefusals.LevelUpOwnerWhy(1, 2, "Host") == "it belongs to Host; only they can level it up", "#309: a level-up for the host's character from player 2 is refused: " + LocalRefusals.LevelUpOwnerWhy(1, 2, "Host"));
        Check(LocalRefusals.LevelUpOwnerWhy(3, 2, "") == "it belongs to another player; only they can level it up", "#309: a third player's character, no name");
        Check(LocalRefusals.LevelUpLine("Valerie", LocalRefusals.LevelUpOwnerWhy(1, 2, "Host"), 0, false) == "the host could not apply Valerie's level-up (it belongs to Host; only they can level it up); loading the host's save - your choices here are lost", "#309: the sender's line for an owner refusal");
        Check(LocalRefusals.HostLevelledLine("Valerie", 3) == "the host levelled up Valerie to level 3; the host's choices are applied here"
            && LocalRefusals.HostLevelledLine("", 0) == "the host levelled up one of your characters; the host's choices are applied here", "#309: the owner's line for the host's own level-up of their character");
        Check(LocalRefusals.KingdomViewLine.StartsWith("view only") && LocalRefusals.KingdomViewLine.Length <= 100, "#269: the kingdom screen's view-only line is short (" + LocalRefusals.KingdomViewLine.Length + " characters): " + LocalRefusals.KingdomViewLine);
        Check(LocalRefusals.RollLine("lockpicking") == "Lockpicking is rolled on the host; the result follows" && LocalRefusals.RollLine("") == "This check is rolled on the host; the result follows", "a roll left to the host");
        // #308: the host refuses orders while a cutscene holds the character or has locked the controls.
        {
            var K = typeof(KingmakerCoop.Net.CommandKind);
            bool allRun = true, playerRefused = true, ruleRun = true, heldRefused = true;
            foreach (KingmakerCoop.Net.CommandKind k in Enum.GetValues(K))
            {
                bool rule = k == KingmakerCoop.Net.CommandKind.AttackOfOpportunity || k == KingmakerCoop.Net.CommandKind.RunAway
                    || k == KingmakerCoop.Net.CommandKind.SelfHarm || k == KingmakerCoop.Net.CommandKind.DoNothing;
                if (LocalRefusals.SceneHoldWhy("Amiri", false, false, k) != null) allRun = false;
                if (!rule && LocalRefusals.SceneHoldWhy("Amiri", false, true, k) != "a scripted scene is playing on the host; try again when it ends") playerRefused = false;
                if (rule && LocalRefusals.SceneHoldWhy("Amiri", false, true, k) != null) ruleRun = false;
                if (LocalRefusals.SceneHoldWhy("Amiri", true, false, k) != "Amiri is in a scripted scene on the host; try again when it ends"
                    || LocalRefusals.SceneHoldWhy("Amiri", true, true, k) == null) heldRefused = false;
            }
            Check(allRun, "#308: no cutscene: every order runs");
            Check(playerRefused, "#308: controls locked by a cutscene: every player's order is refused");
            Check(ruleRun, "#308: controls locked: orders the rules make (attack of opportunity, run away, self-harm, do nothing) still run");
            Check(heldRefused, "#308: a character a cutscene holds: every order is refused, naming it");
            Check(LocalRefusals.SceneHoldWhy("", true, false, KingmakerCoop.Net.CommandKind.Move) == "that character is in a scripted scene on the host; try again when it ends", "#308: held, no name");
            // full suite 2026-12-09 (companion-away): a character the host's rules hold (PreventDirectControl) takes no player's order
            bool heldAll = true, ruleRuns = true;
            foreach (KingmakerCoop.Net.CommandKind k in Enum.GetValues(typeof(KingmakerCoop.Net.CommandKind)))
            {
                bool rule = (int)k >= (int)KingmakerCoop.Net.CommandKind.AttackOfOpportunity;
                if (LocalRefusals.ControlHoldWhy("Amiri", false, k) != null) heldAll = false;
                if (!rule && LocalRefusals.ControlHoldWhy("Amiri", true, k) != "Amiri cannot be controlled for now on the host (a scene or the story holds them); try again when it ends") heldAll = false;
                if (rule && LocalRefusals.ControlHoldWhy("Amiri", true, k) != null) ruleRuns = false;
            }
            Check(heldAll, "companion-away: a held character's player orders are refused, naming it; a free one's are not");
            Check(ruleRuns, "companion-away: orders the rules make (attack of opportunity, run away, self-harm, do nothing) still run for a held character");
            Check(LocalRefusals.ControlHoldWhy("", true, KingmakerCoop.Net.CommandKind.Move).StartsWith("that character cannot be controlled for now"), "companion-away: held, no name");
        }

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

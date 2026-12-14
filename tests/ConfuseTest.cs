using System.Collections.Generic;
using System;
using System.Threading;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>Thread "confuse" (issue #218 step 1): a confused character's forced order is the host's call. TCP port 12957.</summary>
static class ConfuseTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[confuse] " + what); if (!ok) failed++; }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }

    public static int Run() {
        try { Rules(); Notes(); Bot(); Flow(12957); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "CONFUSE PASSED" : "CONFUSE: " + failed + " FAILED");
        return failed;
    }

    /// <summary>#218 step 3: the game-free parts of the bot's buff, last-order and confusion-state actions.</summary>
    static void Bot()
    {
        var log = new OrderLog();
        Check(log.Answer("u1", "Amiri", null, 0).StartsWith("ok: Amiri: no order traced"), "last-order: no order yet is said, not failed");
        Check(log.Answer("u1", "Amiri", "host decides", 0).StartsWith("fail: "), "last-order expect: no order yet fails");
        log.Add("u1", "UnitAttack: host decides: run and sent", 10);
        log.Add("u1", "UnitAttack: cancelled here: belongs to P2", 12);
        string a = log.Answer("u1", "Amiri", null, 13);
        Check(a.StartsWith("ok: Amiri: newest UnitAttack: cancelled here: belongs to P2 (1 s ago) | UnitAttack: host decides: run and sent (3 s ago)"), "last-order: newest first, with the age (" + a + ")");
        Check(log.Answer("u1", "Amiri", "host decides", 13).StartsWith("ok: "), "last-order expect: an older kept order with the text passes");
        Check(log.Answer("u1", "Amiri", "the host decides this", 13).StartsWith("fail: none of the last 2 orders"), "last-order expect: text in none of them fails");
        for (int i = 0; i < 20; i++) log.Add("u1", "UnitMoveTo: run and sent", 20 + i);
        Check(!log.Answer("u1", "Amiri", null, 40).Contains("host decides") && log.Answer("u1", "Amiri", null, 40).Split('|').Length == OrderLog.Keep, "last-order keeps the newest " + OrderLog.Keep + " only");
        Check(log.Answer("u2", "Linzi", null, 0).Contains("no order"), "last-order: units are kept apart");

        Check(Confusebot.Rounds(null) == 10 && Confusebot.Rounds("3") == 3 && Confusebot.Rounds("0") == -1 && Confusebot.Rounds("101") == -1 && Confusebot.Rounds("x") == -1, "buff rounds: 10 by default, 1 to 100");
        var names = new List<string> { "ConfusionBuff", "ConfusionBuffSpell", "HideousLaughterBuff", "Confused" };
        string why;
        Check(Confusebot.Pick(names, "confusionbuff", out why) == 0, "buff: an exact name (case ignored) wins over longer names containing it");
        Check(Confusebot.Pick(names, "Laughter", out why) == 2, "buff: the only name containing the part");
        Check(Confusebot.Pick(names, "Confus", out why) == -1 && why.StartsWith("fail: 3 buffs are named like 'Confus'"), "buff: several names fail and are listed (" + why + ")");
        Check(Confusebot.Pick(names, "Nothing", out why) == -1 && why.StartsWith("skip: "), "buff: no such buff skips");
        string list = Confusebot.List(names, "confus", 2);
        Check(list == "ok: 3 buff(s) named like 'confus': Confused, ConfusionBuff, ...", "buff list: shortest first, capped (" + list + ")");

        string line = Confusebot.StateLine("Amiri", true, 3, 1, "UnitAttack", 3);
        Check(line == "Amiri: confused yes, state AttackNearest, orders held (PreventDirectControl 1), order UnitAttack, host round AttackNearest", "confusion-state line (" + line + ")");
        Check(Confusebot.StateLine("Amiri", false, -1, 0, null, null) == "Amiri: confused no, state none, orders free (PreventDirectControl 0), order none", "confusion-state line without the part, on the host");
        Check(Confusebot.Follows(true, 3, 1, 3) == null && Confusebot.Follows(true, 0, 0, 0) == null, "follows: same state and orders held exactly when forced");
        Check(Confusebot.Follows(true, 0, 1, 0) != null && Confusebot.Follows(true, 2, 0, 2) != null, "follows: orders held in an act-normally round, or free in a forced one, fail");
        Check(Confusebot.FollowsIfHost(false, -1) != null && Confusebot.FollowsIfHost(false, -1).StartsWith("skip:"), "follows if-host: no round from the host and not confused here is a skip (nightly 2026-12-13 ch6-house-bosses)");
        Check(Confusebot.FollowsIfHost(true, -1) == null && Confusebot.FollowsIfHost(false, 2) == null && Confusebot.FollowsIfHost(true, 3) == null, "follows if-host: confused here, or a host round known, is judged by Follows (a missing round or a copy not following still fails)");
        Check(Confusebot.Follows(true, 1, 1, 3) != null && Confusebot.Follows(true, 1, 1, -1) != null && Confusebot.Follows(false, 1, 1, 1) != null, "follows: another state, no round yet, or not confused fail");
    }

    static void Rules()
    {
        Check(Confuse.HostDecides(true, true, true), "a party member's forced order from the confusion controller: the host decides");
        Check(!Confuse.HostDecides(true, true, false), "the same confused character's own order (an act-normally round): ownership as before");
        Check(!Confuse.HostDecides(true, false, true) && !Confuse.HostDecides(true, false, false), "not confused (the condition is gone): ownership as before");
        Check(!Confuse.HostDecides(false, true, true), "not a party member: already the host's, nothing to change");
        // #428: the game's other orders (its AI's attacks) while control is held, with "confusionhost" on.
        Check(Confuse.HostDecides(true, true, false, true, true), "#428: an AI order for a confused party member whose control is held, switch on: the host decides");
        Check(!Confuse.HostDecides(true, true, false, true, false), "#428: the same with the switch off: ownership as before (step 1 only)");
        Check(!Confuse.HostDecides(true, true, false, false, true), "#428: control free (an act-normally round), switch on: the player's own order keeps ownership");
        Check(!Confuse.HostDecides(true, false, false, true, true), "#428: control held but not confused (another cause): not this rule");
        Check(!Confuse.HostDecides(false, true, false, true, true), "#428: not a party member: already the host's, nothing to change");
        Check(Confuse.HostDecides(true, true, true, false, false) && Confuse.HostDecides(true, true, true, false, true), "#428: the controller's own order stays the host's either way");
        Check(Confuse.HostDecides(true, true, true) == Confuse.HostDecides(true, true, true, false, false) && Confuse.HostDecides(true, true, false) == Confuse.HostDecides(true, true, false, true, false), "#428: the three-argument form is the rule with the switch off");
        Check(Confuse.Line("Amiri") == "Co-op: Amiri is confused: the host's game decides what they do" && Confuse.Line(null).Contains("a character"), "the log line");
    }

    static void Notes()
    {
        var n = new ConfuseNotes();
        Check(n.Offer("u-amiri", "Amiri", 10) != null && n.Said == 1, "the first forced order of a character is logged");
        Check(n.Offer("u-amiri", "Amiri", 15) == null && n.Offer("u-amiri", "Amiri", 10 + Confuse.NoteSeconds - 1) == null && n.Folded == 2, "the next ones within a minute are not (one each round)");
        Check(n.Offer("u-linzi", "Linzi", 16) != null, "another character is logged at once");
        Check(n.Offer("u-amiri", "Amiri", 10 + Confuse.NoteSeconds + 0.5) != null && n.Said == 3, "after a minute again");
        Check(n.Offer("u-amiri", "Amiri", 5) != null, "a clock that went back (a new session) does not silence it");
        Check(n.Offer("", "x", 100) == null && n.Offer(null, "x", 100) == null, "no id: nothing");
    }

    static CommandMsg Attack(string unit, string target) { return new CommandMsg { UnitId = unit, Kind = CommandKind.Attack, TargetUnitId = target }; }

    static void Flow(int port)
    {
        var hg = new FakeGame("cf-host"); var cg = new FakeGame("cf-c");
        var host = new Session(hg); var c = new Session(cg);
        try
        {
            host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
            Until(() => c.Welcomed, 20, host, c);
            host.Assign("u-amiri", c.LocalId);
            Until(() => c.OwnerOf("u-amiri") == c.LocalId, 10, host, c);
            Check(c.Welcomed && c.OwnerOf("u-amiri") == c.LocalId && host.OwnerOf("u-amiri") == c.LocalId, "joined; Amiri belongs to the joined player");

            // Today (before #218) the host's forced attack for Amiri was refused there and the client's own was sent.
            Check(!host.OnLocalCommand("u-amiri", Attack("u-amiri", "wolf"), true) && host.LastVerdict.StartsWith("cancelled here: belongs to"), "as a party order the host's forced attack would be refused (" + host.LastVerdict + ")");

            int before = cg.Executed.Count;
            bool ran = host.OnLocalCommand("u-amiri", Attack("u-amiri", "wolf"), Confuse.HostDecides(true, true, true) ? false : true);
            Check(ran && host.LastVerdict == "host decides: run and sent", "flagged as forced: the host runs it and sends it (" + host.LastVerdict + ")");
            Until(() => cg.Executed.Count > before, 10, host, c);
            Check(cg.Executed.Count == before + 1 && cg.Executed[cg.Executed.Count - 1].UnitId == "u-amiri" && cg.Executed[cg.Executed.Count - 1].TargetUnitId == "wolf", "the joined copy runs the host's forced attack on the same target");

            int hb = hg.Executed.Count;
            Check(!c.OnLocalCommand("u-amiri", Attack("u-amiri", "u-main"), false) && c.LastVerdict == "cancelled here: the host decides this", "the joined copy's own forced order is cancelled there (" + c.LastVerdict + ")");
            Fast(1, host, c);
            Check(hg.Executed.Count == hb, "and nothing of it reaches the host");

            // An act-normally round: the player's own order is not the controller's, so ownership applies as before.
            Check(c.OnLocalCommand("u-amiri", Attack("u-amiri", "wolf"), Confuse.HostDecides(true, true, false) ? false : true) && c.LastVerdict == "run and sent", "the player's own order for the confused character runs and is sent (" + c.LastVerdict + ")");
            Until(() => hg.Executed.Count > hb, 10, host, c);
            Check(hg.Executed.Count == hb + 1, "and the host runs it");
            Check(!host.OnLocalCommand("u-amiri", Attack("u-amiri", "wolf"), Confuse.HostDecides(true, true, false) ? false : true) && host.LastVerdict.StartsWith("cancelled here: belongs to"), "the host still may not order another player's character");

            // #428 (game run 2026-12-02): in a forced round the game's AI also orders the confused character (an idle
            // unit of a group in combat gets its brain's attack). With "confusionhost" off that order keeps ownership:
            // the host cancels it as another player's, which left the host with no order for the character.
            Check(!host.OnLocalCommand("u-amiri", Attack("u-amiri", "wolf"), !Confuse.HostDecides(true, true, false, true, false)) && host.LastVerdict.StartsWith("cancelled here: belongs to"), "#428 switch off: the host's AI attack for the held character is cancelled as before (" + host.LastVerdict + ")");
            // With it on, the host runs and sends it, and the joined copy cancels its own AI attack (no longer sent as the player's).
            int cb = cg.Executed.Count;
            Check(host.OnLocalCommand("u-amiri", Attack("u-amiri", "wolf"), !Confuse.HostDecides(true, true, false, true, true)) && host.LastVerdict == "host decides: run and sent", "#428 switch on: the host's AI attack for the held character runs and is sent (" + host.LastVerdict + ")");
            Until(() => cg.Executed.Count > cb, 10, host, c);
            Check(cg.Executed.Count == cb + 1 && cg.Executed[cg.Executed.Count - 1].UnitId == "u-amiri", "#428: the joined copy runs the host's AI attack");
            int hb2 = hg.Executed.Count;
            Check(!c.OnLocalCommand("u-amiri", Attack("u-amiri", "u-main"), !Confuse.HostDecides(true, true, false, true, true)) && c.LastVerdict == "cancelled here: the host decides this", "#428: the joined copy's own AI attack in a held round is cancelled there (" + c.LastVerdict + ")");
            Fast(1, host, c);
            Check(hg.Executed.Count == hb2, "#428: and is not sent to the host as the player's order");
            // An act-normally round (control free): the player's order still runs and is sent from the joined copy.
            Check(c.OnLocalCommand("u-amiri", Attack("u-amiri", "wolf"), !Confuse.HostDecides(true, true, false, false, true)) && c.LastVerdict == "run and sent", "#428: control free: the player's own order runs and is sent (" + c.LastVerdict + ")");
            Until(() => hg.Executed.Count > hb2, 10, host, c);

            // The host's own confused character: run and sent either way.
            Check(host.OnLocalCommand("u-main", Attack("u-main", "wolf"), false) && host.LastVerdict == "host decides: run and sent", "the host's own confused character: the forced order runs and is sent");
        }
        finally { c.Stop(); host.Stop(); }
    }
}

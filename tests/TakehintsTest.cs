// n-edge E8, E9 (docs/risks/n-player-edge-cases.md): the host's notes of which container a player took items or coins
// from are that player's own, and a pick-up is carried out for the player who sent it. Fake game only: not a run in the game.
using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class TakehintsTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[takehints] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        try { Rules(); } catch (Exception ex) { Check(false, "rules: no exception " + ex); }
        try { PickupsNamePlayer(); } catch (Exception ex) { Check(false, "session: no exception " + ex); }
        Console.WriteLine(failed == 0 ? "TAKEHINTS PASSED" : "TAKEHINTS " + failed + " FAILED");
        return failed;
    }

    static string Show(List<Takehints.Claim> c) { return string.Join(", ", c.Select(x => x.Want + "@" + x.From).ToArray()); }
    static int Sum(List<Takehints.Claim> c) { return c.Sum(x => x.Want); }

    static void Rules()
    {
        Func<string, bool> all = id => true;
        var potion = new[] { "potion" };

        // E9: Ann (2) and Bo (3) take the same kind of item from different containers; Bo's note arrives first.
        var h = new Takehints();
        h.Note(3, "potion", "chest-B", 1, 0);
        h.Note(2, "potion", "chest-A", 1, 0.1);
        var ann = h.Take(2, potion, 1, 0.5, all);
        Check(ann.Count == 1 && ann[0].From == "chest-A" && ann[0].Want == 1, "E9: Ann's pick-up uses Ann's own note (chest-A), not Bo's earlier one (" + Show(ann) + ")");
        var bo = h.Take(3, potion, 1, 0.6, all);
        Check(bo.Count == 1 && bo[0].From == "chest-B", "E9: Bo's note is still there for Bo's pick-up (" + Show(bo) + ")");
        Check(h.Count == 0, "E9: both notes are used up");

        // a player without a note of their own: the old way (no claim), even when another player has one
        h.Note(3, "potion", "chest-B", 2, 1);
        Check(h.Take(4, potion, 1, 1.1, all).Count == 0 && h.Count == 1, "E9: Cy's pick-up uses none of Bo's notes (the old way applies to Cy)");

        // E8: coins. Ann and Bo both took the same body's 50 coins on their copies.
        var coins = new HashSet<string> { "coin", "goldcoin" };
        var g = new Takehints();
        g.Note(2, "coin", "unit:body1", 50, 0);
        g.Note(3, "coin", "unit:body1", 50, 0);
        var ga = g.Take(2, coins, 50, 0.5, all);
        var gb = g.Take(3, coins, 50, 0.5, all);
        Check(Sum(ga) == 50 && ga.All(c => c.From == "unit:body1") && Sum(gb) == 50 && gb.All(c => c.From == "unit:body1"),
            "E8: both players' coins are claimed from the body they named (" + Show(ga) + " / " + Show(gb) + "): the host takes the second 50 from that body only, never from a body nobody opened");
        Check(g.Count == 0, "E8: the coin notes are used up");
        g.Note(2, "goldcoin", "chest-A", 10, 1);
        Check(Sum(g.Take(2, coins, 10, 1.1, all)) == 10, "E8: either coin blueprint counts");

        // part covered, rest the old way; over-count never claimed
        var p = new Takehints();
        p.Note(2, "potion", "chest-A", 2, 0);
        var part = p.Take(2, potion, 5, 0.1, all);
        Check(Sum(part) == 2, "a take larger than the notes: only the noted part is claimed (" + Show(part) + ")");
        p.Note(2, "potion", "chest-A", 3, 0); p.Note(2, "potion", "chest-C", 3, 0);
        var two = p.Take(2, potion, 4, 0.1, all);
        Check(Sum(two) == 4 && two.Count == 2 && two[0].From == "chest-A" && two[0].Want == 3 && two[1].Want == 1, "notes are used oldest first and never past the take (" + Show(two) + ")");
        Check(p.Count == 1 && Sum(p.Take(2, potion, 9, 0.2, all)) == 2, "the rest of a partly used note stays for the next take");

        // unknown container: skipped and kept; expired notes: dropped; other items: untouched
        var u = new Takehints();
        u.Note(2, "potion", "mo:unknown", 1, 0);
        Check(u.Take(2, potion, 1, 0.1, id => id != "mo:unknown").Count == 0 && u.Count == 1, "a container the host does not know is skipped and the note kept (the old way applies)");
        Check(u.Take(2, potion, 1, Takehints.Seconds + 1, all).Count == 0 && u.Count == 0, "an expired note is not used and is dropped");
        u.Note(2, "sword", "chest-A", 1, 0);
        Check(u.Take(2, potion, 1, 0.1, all).Count == 0 && u.Count == 1, "a note for another item is not used");

        // an older sender: no count
        var o = new Takehints();
        Check(!o.Note(2, "potion", "chest-A", 0, 0) && !o.Note(2, "", "chest-A", 1, 0) && !o.Note(2, "potion", "", 1, 0) && !o.Note(2, "potion", "chest-A", Takehints.MaxCount + 1, 0) && o.Count == 0,
            "a message without a usable count, item or container is not noted (older builds: the old way)");
        o.Note(2, "potion", "chest-A", 1, 0); o.Clear();
        Check(o.Count == 0, "Clear forgets every note");

        Check(Takehints.Key(2, "potion") != Takehints.Key(3, "potion") && Takehints.Key(2, "potion") == Takehints.Key(2, "potion"), "E9: the order-first key is per player and item");
    }

    // E9 in the session: with three players, each pick-up reaches the host's TakeLoot / TakeGold with the id of the
    // player who sent it (before, neither took a player).
    static void PickupsNamePlayer()
    {
        var hub = new PartyHub();
        var hg = new FakeGame("th-host"); hg.Digest["area"] = "Oleg";
        var host = new Session(hg);
        host.StartHost(hub, "Host", "hosting");
        var names = new[] { "Ann", "Bo", "Cy" };
        var games = new List<FakeGame>(); var sessions = new List<Session>();
        foreach (string n in names)
        {
            var g = new FakeGame("th-" + n); g.Digest["area"] = "Oleg";
            var s = new Session(g) { PlayerKey = "key-" + n };
            games.Add(g); sessions.Add(s);
            PartyHubEnd end = null;
            Func<ITransport> connect = () => { end = hub.Connect(); return end; };
            s.Join(connect(), n, "joining", connect, "mem:" + n);
        }
        var everyone = new List<Session> { host }; everyone.AddRange(sessions);
        Action<double> step = secs => { for (double e = 0; e < secs; e += 0.05) foreach (Session s in everyone) s.Update(0.05f); };
        try
        {
            for (double t = 0; t < 10 && !sessions.All(s => s.Welcomed); t += 0.25) step(0.25);
            step(5);
            Check(sessions.All(s => s.Welcomed), "session: three players joined");
            hg.Chest["potion"] = 5; hg.ChestGold = 100;
            step(3);
            hg.TakeFor.Clear();
            games[1].Inv.Items["potion"] = games[1].Inv.Items["potion"] + 1;   // Bo
            step(3);
            games[2].Inv.Gold += 20;   // Cy
            step(3);
            int bo = sessions[1].LocalId, cy = sessions[2].LocalId;
            Check(hg.TakeFor.Count == 2 && hg.TakeFor[0] == bo && hg.TakeFor[1] == cy,
                "E9: the host carried out Bo's pick-up for Bo (" + bo + ") and Cy's coins for Cy (" + cy + "): " + string.Join(",", hg.TakeFor.Select(x => x.ToString()).ToArray()));
        }
        finally { foreach (Session s in everyone) s.Stop(); }
    }
}

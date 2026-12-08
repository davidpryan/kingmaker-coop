using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>Issue #312: a joined player's mercenary as a request to the host (src/Mercask.cs). A fake host (gold, a
/// reserve, a hire book) and a fake joined copy pass the real turn, request and answer messages: a hire the host takes
/// is paid once, lands in the host's reserve owned by the asker; a refused one changes nothing on either side.
/// No network, no game.</summary>
static class MercaskTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[mercask] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Chooser(); TurnArgs(); Rules(); Flow(); Refusals(); Turns(); Book(); Requests(); Wiring(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "MERCASK PASSED" : "MERCASK: " + failed + " FAILED");
        return failed;
    }

    const int Host = 0, P2 = 1, P3 = 2;

    static void Chooser() {
        Func<int, bool> here = id => id == P2;
        Check(Mercask.Chooser(-1, Host, here) == Host, "no answer chosen (no conversation, or the host's click): the host makes it");
        Check(Mercask.Chooser(Host, Host, here) == Host, "the host's answer: the host makes it");
        Check(Mercask.Chooser(P2, Host, here) == P2, "player 2's answer: player 2 makes it");
        Check(Mercask.Chooser(P3, Host, here) == Host, "a player who has left: the host makes it");
        Check(Mercask.Chooser(P2, Host, null) == Host, "nobody known present: the host");
        // D6 (docs/risks/n-player-edge-cases.md): under "dlgspeaker" the conversation's speaker makes it, not whoever
        // ran the last "continue" (anyone may run continue). P4 is here too.
        const int P4 = 3;
        Func<int, bool> four = id => id == P2 || id == P4;
        Check(Mercask.Chooser(P4, P2, Host, four) == P2, "D6: P2 is the speaker, P4 clicked the continue that reached the hire: P2 makes it");
        Check(Mercask.Chooser(P4, Host, Host, four) == Host, "D6: the host is the speaker, P4 clicked continue: the host makes it");
        Check(Mercask.Chooser(P4, -1, Host, four) == P4, "D6: no conversation under the speaker rule: the last chooser as before");
        Check(Mercask.Chooser(P4, P3, Host, four) == Host, "D6: the speaker has left: the host, not the continue's clicker");
    }

    static Mercask.Facts Good() {
        return new Mercask.Facts { InGame = true, HireWaiting = true, Money = 5000, Cost = 400, PlanRead = true, PlanLevel = 1, PlanActions = 20, Name = "Bertil" };
    }

    static void TurnArgs() {
        bool free;
        Check(Mercask.TurnName(TestBot.FillNames("merc-turn {client} free", "Host bot", "Client bot").Split(' '), out free) == "Client bot" && free,
            "run A: 'merc-turn {client} free' names the player 'Client bot' and keeps 'free'");
        Check(Mercask.TurnName(new[] { "merc-turn", "Client", "bot" }, out free) == "Client bot" && !free, "a name with spaces, paid by the host");
        Check(Mercask.TurnName(new[] { "merc-turn" }, out free) == "any" && !free && Mercask.TurnName(new[] { "merc-turn", "free" }, out free) == "any" && free,
            "no name: any joined player");
    }

    static void Rules() {
        Check(Mercask.Decide(Good()) == null, "all well: made");
        Mercask.Facts f;
        f = Good(); f.InGame = false; Check((Mercask.Decide(f) ?? "").Contains("not in a game"), "host loading: refused");
        f = Good(); f.HireWaiting = false; Check((Mercask.Decide(f) ?? "").Contains("no hire is waiting"), "no hire booked for the asker: refused (no mercenary anywhere at will)");
        f = Good(); f.Busy = true; Check((Mercask.Decide(f) ?? "").Contains("another mercenary"), "one at a time");
        f = Good(); f.InCombat = true; Check((Mercask.Decide(f) ?? "").Contains("combat"), "combat: refused");
        f = Good(); f.HostWindowOpen = true; Check((Mercask.Decide(f) ?? "").Contains("character window"), "the host's own character window open (it shares the preview thread): refused");
        f = Good(); f.PlanRead = false; Check((Mercask.Decide(f) ?? "").Contains("could not be read"), "unreadable plan: refused");
        f = Good(); f.PlanLevel = 2; Check((Mercask.Decide(f) ?? "").Contains("first level"), "a level-2 plan is not a new character");
        f = Good(); f.PlanActions = 0; Check(Mercask.Decide(f) != null, "an empty plan: refused");
        f = Good(); f.Name = "  "; Check((Mercask.Decide(f) ?? "").Contains("no name"), "no name: refused");
        f = Good(); f.Money = 399; Check((Mercask.Decide(f) ?? "").Contains("not enough gold: 400 needed, the party has 399"), "not enough gold: refused with both figures");
        f = Good(); f.Money = 0; f.Free = true; Check(Mercask.Decide(f) == null, "a free hire needs no gold");
        f = Good(); f.Money = 400; Check(Mercask.Decide(f) == null, "exactly the cost is enough (the game's own check: cost > money refuses)");
        Check(Mercask.Decide(null) != null, "no facts: refused");
        Check(Mercask.Check(20, 20, 1) == null, "every choice taken, level 1: fine");
        Check((Mercask.Check(19, 20, 1) ?? "").Contains("19 of the 20"), "a choice the host's game refused: not made");
        Check((Mercask.Check(20, 20, 0) ?? "").Contains("level 0"), "no level gained: not made");
    }

    /// <summary>A fake host: gold, the reserve with owners, the book; and the fake joined copy.</summary>
    sealed class FakeHost {
        public long Money = 1000, Cost = 400;
        public Dictionary<string, int> Reserve = new Dictionary<string, int>();   // unit -> owner
        public Mercask.HireBook Book = new Mercask.HireBook();
        public int Made;
        public Dictionary<string, string> Handle(Dictionary<string, string> ask, int from, double now, bool inCombat = false) {
            Mercask.Hire hire = Book.Waiting(from, now);
            var f = new Mercask.Facts { InGame = true, InCombat = inCombat, HireWaiting = hire != null, Money = Money, Cost = Cost, Free = hire != null && hire.Free,
                PlanRead = ask.ContainsKey(Mercask.PlanField), PlanLevel = int.Parse(ask["level"]), PlanActions = 12, Name = ask[Mercask.NameField] };
            string why = Mercask.Decide(f);
            string unit = null;
            if (why == null) {
                unit = "merc-" + (++Made);
                Reserve[unit] = from;
                if (!hire.Free) Money -= Cost;
                Book.Done(from);
            }
            return Mercask.MakeAnswer(ask, why, unit);
        }
    }

    static Dictionary<string, string> Ask(Hostask table, string name, double now, int level = 1) {
        var v = new Dictionary<string, string> { { Mercask.NameField, name }, { Mercask.PlanField, "{}" }, { "level", level.ToString() } };
        return table.Ask(Mercask.RequestKey, Mercask.WhatLine(name), now, Mercask.AnswerSeconds, v);
    }

    static void Flow() {
        var host = new FakeHost();
        var client = new Mercask.ClientSide();
        var table = new Hostask();
        // the conversation answer was player 2's: the host books and sends the turn
        host.Book.Book(P2, 10, false, null, null, false);
        Check(client.OnTurn(Mercask.MakeTurn(P2, false), P2, 10.2), "the turn reaches player 2");
        Check(client.MayOpen(10.5), "player 2's copy opens the window");
        Check(!client.MayOpen(10.6), "the same turn opens one window only");
        Check(client.TakeCommit(200), "the window's done is taken (sent, not made here)");
        Check(!client.TakeCommit(201), "a second done (a later window) is not taken");
        var ask = Ask(table, "Bertil", 200);
        client.Sent("Bertil");
        Check(ask != null && ask[Hostask.KeyField] == Mercask.RequestKey, "sent as a tracked request");
        var answer = host.Handle(ask, P2, 200.5);
        Check(answer[Mercask.OkField] == "1" && host.Money == 600 && host.Reserve.Count == 1 && host.Reserve.Values.First() == P2, "made once on the host: paid once, in the reserve, owned by player 2");
        string line = client.OnAnswer(answer);
        Check(line.Contains("the host made your mercenary Bertil") && !client.Asked, "player 2 told: made, theirs, with the host's save");
        Check(table.OnAnswer(answer).Verdict == Hostask.Verdict.Taken, "the tracked request ends");
        var again = host.Handle(ask, P2, 201);
        Check(again[Mercask.OkField] == "0" && host.Reserve.Count == 1 && host.Money == 600, "the same request again (a repeat): refused, nothing made or paid twice (the hire is used)");
        Check(client.OnAnswer(again) == "", "an answer with nothing asked shows nothing");
    }

    static void Refusals() {
        var host = new FakeHost { Money = 100 };
        var client = new Mercask.ClientSide();
        host.Book.Book(P2, 0, false, null, null, false);
        client.OnTurn(Mercask.MakeTurn(P2, false), P2, 0); client.MayOpen(1); client.TakeCommit(2);
        var ask = Ask(new Hostask(), "Bertil", 2);
        client.Sent("Bertil");
        var answer = host.Handle(ask, P2, 3);
        Check(answer[Mercask.OkField] == "0" && host.Money == 100 && host.Reserve.Count == 0, "not enough gold: nothing made, nothing paid");
        string line = client.OnAnswer(answer);
        Check(line.Contains("did not take your mercenary Bertil") && line.Contains("not enough gold") && line.EndsWith("nothing changed here"), "player 2 told why: " + line);
        Check(host.Book.Waiting(P2, 4) != null, "the hire stays booked after a refusal (player 2 can try again)");

        var host2 = new FakeHost();
        host2.Book.Book(P2, 0, false, null, null, false);
        var a2 = host2.Handle(Ask(new Hostask(), "X", 1), P2, 1, inCombat: true);
        Check(a2[Mercask.OkField] == "0" && host2.Reserve.Count == 0 && host2.Money == 1000, "combat: nothing changes");
        var a3 = new FakeHost().Handle(Ask(new Hostask(), "Y", 1), P3, 1);
        Check(a3[Mercask.OkField] == "0" && a3[Mercask.WhyField].Contains("no hire"), "a player without a booked hire is refused");
        var host4 = new FakeHost { Money = 0 };
        host4.Book.Book(P2, 0, true, null, null, false);
        var a4 = host4.Handle(Ask(new Hostask(), "Z", 1), P2, 1);
        Check(a4[Mercask.OkField] == "1" && host4.Money == 0, "a free hire: made without gold");
        var host5 = new FakeHost();
        host5.Book.Book(P2, 0, false, null, null, false);
        var a5 = host5.Handle(Ask(new Hostask(), "L2", 1, level: 2), P2, 1);
        Check(a5[Mercask.OkField] == "0" && host5.Reserve.Count == 0, "a plan that is not level 1: refused");
    }

    static void Turns() {
        var c = new Mercask.ClientSide();
        Check(!c.MayOpen(5), "no turn: the window does not open (the old refusal)");
        Check(!c.OnTurn(Mercask.MakeTurn(P3, false), P2, 0), "another player's turn is not this copy's");
        Check(!c.MayOpen(1), "... and opens nothing here");
        c.OnTurn(Mercask.MakeTurn(P2, false), P2, 0);
        Check(!c.MayOpen(Mercask.TurnSeconds + 1), "a turn too old opens nothing");
        c.OnTurn(Mercask.MakeTurn(P2, false), P2, 100);
        Check(c.MayOpen(101) && c.WindowOpen, "a fresh turn opens");
        c.Reset();
        Check(!c.WindowOpen && !c.TakeCommit(102), "a load forgets the open window: a later done is the game's own");
        c.OnTurn(Mercask.MakeTurn(P2, false), P2, 0); c.MayOpen(0);
        Check(!c.TakeCommit(Mercask.HireSeconds + 10), "a done long after the window opened is not taken (the host's hire has run out)");
        c.Sent("A");
        var refused = Mercask.MakeAnswer(new Dictionary<string, string> { { Mercask.NameField, "" } }, "x", null);
        Check(c.OnAnswer(refused).Contains("your mercenary A"), "the asked name is used when the answer has none");
    }

    static void Book() {
        var b = new Mercask.HireBook();
        b.Book(P2, 0, false, null, 1000, true);
        Check(b.Waiting(P2, 10) != null && b.Waiting(P2, 10).Xp == 1000 && b.Waiting(P2, 10).Importable, "the hire keeps the game's experience and importable values");
        b.Book(P2, 20, true, null, null, false);
        Check(b.Count == 1 && b.Waiting(P2, 21).Free, "a newer hire replaces the older");
        Check(b.Waiting(P2, 20 + Mercask.HireSeconds + 1) == null && b.Count == 0, "a hire too old is forgotten");
        var rb = new Mercask.HireBook();
        rb.Book(2, 0, false, null, null, false); rb.Book(3, 0, true, null, null, false); rb.Book(4, 0, false, null, null, false);
        int freed = rb.ReleaseAbsent(id => id != 3);
        Check(freed == 1 && rb.Count == 2 && rb.Waiting(2, 1) != null && rb.Waiting(4, 1) != null && rb.Waiting(3, 1) == null, "a booked hire of a player who left is released; the other players' hires stay (3-4 players)");
        b.Book(P3, 0, false, null, null, false); b.Clear();
        Check(b.Count == 0, "a session's end clears the book");
    }

    static void Requests() {
        var table = new Hostask();
        var first = Ask(table, "A", 0);
        Check(first != null && Ask(table, "B", 1) == null, "one mercenary request at a time per copy");
        var answer = Mercask.MakeAnswer(first, null, "u1");
        Check(answer[Hostask.ReqField] == first[Hostask.ReqField] && answer[Hostask.EpochField] == first[Hostask.EpochField], "the answer carries the request's number and epoch");
        table.NewEpoch();
        Check(table.OnAnswer(answer).Verdict == Hostask.Verdict.Ignored, "a load drops the request; the old answer is ignored");
        var t2 = new Hostask();
        Ask(t2, "C", 0);
        Check(t2.Expire(Mercask.AnswerSeconds + 1).Count == 1, "no answer in time: dropped (nothing was made here)");
    }

    static void Wiring() {
        string root = Directory.GetCurrentDirectory();
        string game = File.ReadAllText(Path.Combine(root, "src/Game/GameBridge.Mercask.cs")).Replace("\r\n", "\n");
        string main = File.ReadAllText(Path.Combine(root, "src/Main.cs")).Replace("\r\n", "\n");
        string core = File.ReadAllText(Path.Combine(root, "src/Game/GameBridge.cs")).Replace("\r\n", "\n");
        string players = File.ReadAllText(Path.Combine(root, "src/Game/GameBridge.Players.cs"));
        string session = File.ReadAllText(Path.Combine(root, "src/Session.cs"));
        Check(main.Contains("\"Commit\", new Type[0], \"MercCommitPrefix\"") && main.Contains("static bool MercCommitPrefix("), "the window's done is hooked");
        Check(main.Contains("PlayersCustomCompanionPrefix(Action successCallback, int? xp, bool importable)"), "the hire hook passes the game's arguments (real names)");
        Check(players.Contains("bool? merc = MercOnHire(successCallback, xp, importable);"), "the hire hook asks mercask first");
        Check(core.Contains("if (MercMessage(topic, v, fromPlayer)) return;"), "the messages reach the part");
        Check(core.Contains("_mercAskFrom = fromPlayer;") && core.Contains("finally { _mercAskFrom = -1; }") && core.Contains("MercNoteAnswer();"), "who chose a conversation answer is noted on the host");
        Check(core.Contains("BotMercAction(w, session)"), "the bot actions are reachable");
        Check(session.Contains("{ \"merc.ask\", false }"), "the request is held while the host saves");
        Check(FeatureSwitches.BothCopies.Contains(FeatureSwitches.MercAsk), "mercask must match on both copies");
        Check(FeatureSwitches.OptIn.Any(x => x.Name == FeatureSwitches.MercAsk) && FeatureSwitches.On(FeatureSwitches.MercAsk), "mercask is opt-in and on by default");
        Check(game.Contains("SendRequest(\"merc.ask\", Mercask.RequestKey") && Mercask.AskTopic == "merc.ask", "the joined copy sends a tracked request");
        Check(game.Contains("topic == \"" + Mercask.TurnTopic + "\"") && game.Contains("topic == \"" + Mercask.AnswerTopic + "\"") && game.Contains("topic == \"" + Mercask.AskTopic + "\""), "the game part's literal topics are Mercask's (wiring check 4 reads literals)");
        Check(game.Contains("MercHideAnswer.Invoke(window") && game.IndexOf("MercHideAnswer.Invoke(window") < game.IndexOf("return false;\n        }\n\n        /// <summary>Host: a joined player's"), "the joined copy closes the window the game's own way and skips its Commit");
        Check(game.Contains("Session.Assign(unitId, fromPlayer);") && game.Contains("Session.RequestHandoff(line);"), "the host hands the unit to the asker and sends its save");
        int callback = game.IndexOf("if (callback != null) callback();"), commit = game.IndexOf("lc.Commit();");
        Check(callback > commit && commit > 0, "the gold is paid after the game made the unit (as the window's success callback)");
        Check(game.Contains("if (why != null) { lc.Cancel(); return why; }") && game.IndexOf("lc.Cancel(); return why;") < commit, "choices the host's game refuses: cancelled before anything is added");
    }
}

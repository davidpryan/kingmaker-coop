using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>Issue #425: a joined copy's party-screen confirm is a request (src/Partyask.cs). A fake host and a fake
/// joined copy (party lists of ids) pass the real ask and answer messages; a refusal puts the host's party back on
/// the joined copy, so the two party lists match without a save. No network, no game.</summary>
static class PartyaskTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[partyask] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Refused(); Taken(); Stale(); Fallbacks(); Wiring(); Requests(); HostDone(); OtherCopy(); Targets(); RequestWiring(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "PARTYASK PASSED" : "PARTYASK: " + failed + " FAILED");
        return failed;
    }

    /// <summary>A fake copy of the game: a party, a reserve, and the roster that holds both.</summary>
    sealed class FakeCopy {
        public List<string> Party = new List<string>();
        public List<string> Reserve = new List<string>();
        public bool Has(string id) { return Party.Contains(id) || Reserve.Contains(id); }
        public void SetParty(List<string> ids) {   // as Player.ReInitPartyCharacters: the rest goes to the reserve
            var all = Party.Concat(Reserve).ToList();
            Party = ids.ToList();
            Reserve = all.Where(id => !Party.Contains(id)).ToList();
        }
        public string Print { get { return string.Join(",", Party.OrderBy(x => x, StringComparer.Ordinal).ToArray()); } }
    }

    static FakeCopy Copy() { return new FakeCopy { Party = new List<string> { "main", "linzi", "amiri" }, Reserve = new List<string> { "harrim" } }; }

    /// <summary>The joined copy confirms its screen (its party changes at once, as in the game) and asks the host.</summary>
    static Dictionary<string, string> Confirm(Partyask ask, FakeCopy joined, List<string> pick) {
        joined.SetParty(pick);
        return ask.MakeAsk(pick, "area-1", false);
    }

    /// <summary>The host's side of ApplyPartyAsk: refuse with a reason, or take the pick.</summary>
    static Dictionary<string, string> HostAnswers(Dictionary<string, string> sent, FakeCopy host, string why) {
        if (why == null) host.SetParty(Partyask.SplitIds(sent["ids"]));
        return Partyask.MakeAnswer(sent, why, host.Party);
    }

    static Partyask.Plan Answer(Partyask ask, FakeCopy joined, Dictionary<string, string> answer) {
        Partyask.Plan plan = ask.OnAnswer(answer, joined.Party, joined.Has);
        if (plan.Step == Partyask.Step.Restore) joined.SetParty(plan.Ids);
        return plan;
    }

    static void Refused() {
        FakeCopy host = Copy(), joined = Copy();
        var ask = new Partyask();
        var sent = Confirm(ask, joined, new List<string> { "main", "linzi", "harrim" });
        Check(sent["ids"] == "main,linzi,harrim" && sent["area"] == "area-1" && sent["map"] == "0" && sent["n"] == "1", "the ask carries the ids, area, map flag and its number: " + string.Join(";", sent.Select(kv => kv.Key + "=" + kv.Value).ToArray()));
        Check(ask.Pending == "1", "the ask is awaited");
        Check(host.Print != joined.Print, "before the answer the joined copy has its own pick (as the game run saw: story.party differs)");
        var answer = HostAnswers(sent, host, "the host has the party screen open itself");
        Check(Partyask.IsRefusal(answer) && answer["result"] == "not taken: the host has the party screen open itself" && answer["n"] == "1", "the refusal names the reason and the ask");
        Check(answer["party"] == "main,linzi,amiri", "the refusal carries the host's party: " + answer["party"]);
        var plan = Answer(ask, joined, answer);
        Check(plan.Step == Partyask.Step.Restore, "a refusal puts the host's party back: " + plan);
        Check(host.Print == joined.Print, "the party lists match after the answer (no save needed): host " + host.Print + ", joined " + joined.Print);
        Check(joined.Reserve.SequenceEqual(new[] { "harrim" }), "the pick went back to the reserve: " + string.Join(",", joined.Reserve.ToArray()));
        Check(ask.Pending == null, "nothing is awaited after the answer");
        Check(Answer(ask, joined, answer).Step == Partyask.Step.Nothing, "the same answer again changes nothing");
    }

    static void Taken() {
        FakeCopy host = Copy(), joined = Copy();
        var ask = new Partyask();
        var sent = Confirm(ask, joined, new List<string> { "main", "harrim" });
        var answer = HostAnswers(sent, host, null);
        Check(answer["result"] == "taken" && !answer.ContainsKey("party"), "a taken pick is answered 'taken' without a list");
        var plan = Answer(ask, joined, answer);
        Check(plan.Step == Partyask.Step.Nothing && host.Print == joined.Print && joined.Print == "harrim,main", "a taken pick stays on the joined copy and the host has it too: " + plan);
    }

    static void Stale() {
        FakeCopy host = Copy(), joined = Copy();
        var ask = new Partyask();
        var first = Confirm(ask, joined, new List<string> { "main", "harrim" });
        var firstAnswer = HostAnswers(first, host, "the host is busy (Dialog)");
        var second = Confirm(ask, joined, new List<string> { "main", "linzi", "harrim" });
        var plan = Answer(ask, joined, firstAnswer);
        Check(plan.Step == Partyask.Step.Nothing && joined.Print == "harrim,linzi,main", "the answer to an earlier pick does not undo a later one: " + plan);
        var secondAnswer = HostAnswers(second, host, null);
        Check(Answer(ask, joined, secondAnswer).Step == Partyask.Step.Nothing && host.Print == joined.Print, "the later pick's own answer settles it");

        var ask2 = new Partyask();
        var sent = Confirm(ask2, joined, new List<string> { "main", "amiri" });
        ask2.Forget();   // the host's save loaded in the meantime
        Check(ask2.OnAnswer(HostAnswers(sent, host, "the host is in another area"), joined.Party, joined.Has).Step == Partyask.Step.Nothing, "after a load of the host's save an answer still on its way changes nothing");

        var ask3 = new Partyask();
        Check(ask3.OnAnswer(Partyask.MakeAnswer(null, "x", host.Party), joined.Party, joined.Has).Step == Partyask.Step.Nothing, "an answer nobody asked for changes nothing");
    }

    static void Fallbacks() {
        FakeCopy joined = Copy();
        Func<Dictionary<string, string>, Partyask.Plan> one = a => { var ask = new Partyask(); ask.MakeAsk(new[] { "main" }, "x", false); return ask.OnAnswer(a, joined.Party, joined.Has); };
        var old = new Dictionary<string, string> { { "result", "not taken: the host has the party screen open itself" } };
        Check(one(old).Step == Partyask.Step.LeaveToCheck, "an older host's refusal (no number, no list) is left to the state check as before");
        Check(one(new Dictionary<string, string> { { "result", "not taken: x" }, { "n", "1" }, { "party", "main,ghost" } }).Step == Partyask.Step.LeaveToCheck, "a host party with a character this copy does not have is left to the state check");
        Check(one(new Dictionary<string, string> { { "result", "not taken: x" }, { "n", "1" }, { "party", "a,b,c,d,e,f,g" } }).Step == Partyask.Step.LeaveToCheck, "a list of more than six is not used");
        Check(one(new Dictionary<string, string> { { "result", "not taken: x" }, { "n", "1" }, { "party", "main,main" } }).Step == Partyask.Step.LeaveToCheck, "a list with a repeated id is not used");
        Check(one(new Dictionary<string, string> { { "result", "not taken: x" }, { "n", "1" }, { "party", "amiri,linzi,main" } }).Step == Partyask.Step.Nothing, "a copy that already has the host's party (any order) changes nothing");
        Check(one(new Dictionary<string, string> { { "result", "taken" } }).Step == Partyask.Step.Nothing, "an older host's 'taken' (no number) is taken");
        Check(Partyask.SplitIds(" a, ,b,,").SequenceEqual(new[] { "a", "b" }) && Partyask.JoinIds(new[] { "a", "", null, "b" }) == "a,b", "ids are split and joined without blanks");
    }

    /// <summary>The game part uses the rule, the switch exists and is on by default, and the scenario names it.</summary>
    static void Wiring() {
        string root = Directory.GetCurrentDirectory();
        while (root != null && !File.Exists(Path.Combine(root, "AGENTS.md"))) root = Path.GetDirectoryName(root);
        if (root == null) { Check(false, "no repository folder (AGENTS.md) above the current folder"); return; }
        string players = File.ReadAllText(Path.Combine(root, "src/Game/GameBridge.Players.cs"));
        Check(players.Contains("_partyAsk.MakeAsk(") && players.Contains("Partyask.MakeAnswerFor(v, why,") && players.Contains("_partyAsk.OnAnswer(") && players.Contains("_partyAsk.Forget()"),
            "GameBridge.Players asks, answers with the host's party, applies the answer and forgets it on a load");
        Check(players.Contains("FeatureSwitches.On(FeatureSwitches.PartyUndo)"), "the restore is behind the 'partyundo' switch");
        var sw = FeatureSwitches.Find(FeatureSwitches.PartyUndo);
        Check(sw != null && !sw.OptIn && sw.Side == "client", "'partyundo' is a default-on switch for the joined copy");
        string scenario = File.ReadAllText(Path.Combine(root, "tests/scenarios/party-change.txt"));
        Check(scenario.Contains("# features: partyundo") && scenario.Contains("C log-seen the host's party is back here") && players.Contains("the host's party is back here: "),
            "party-change checks the joined copy's restore line, which the game part logs");
    }

    // ---- #430 step 2: with "partyask" the joined copy changes nothing until the host's party comes back

    /// <summary>A joined copy with "partyask": the confirm is cancelled (nothing changes), the ask goes out with Hostask's
    /// fields, and the party changes only from the host's answer or .done.</summary>
    sealed class AskingCopy {
        public FakeCopy Game = Copy();
        public Partyask Ask = new Partyask();
        public Hostask Requests = new Hostask();
        public int Id;
        public Dictionary<string, string> Confirm(List<string> pick, double now) {   // SetGroup cancelled: Game unchanged
            if (Requests.IsPending("party")) return null;
            return Requests.Ask("party", "your party pick", now, 10, Ask.MakeAsk(pick, "area-1", false), "story.party", "story.levels");
        }
        public void Apply(string ids) {
            var plan = Partyask.TargetPlan(ids, Game.Party, Game.Has, "host");
            if (plan.Step == Partyask.Step.Restore) Game.SetParty(plan.Ids);
        }
        public void OnAnswer(Dictionary<string, string> a) {
            if (!Partyask.ForMe(a, Id)) return;
            var o = Requests.OnAnswer(a);
            if (o.Verdict == Hostask.Verdict.Ignored) return;
            var asked = Ask.AskedIds; Ask.Forget();
            if (o.Verdict == Hostask.Verdict.Taken) Apply(Partyask.JoinIds(asked));
            else Apply(a.ContainsKey("party") ? a["party"] : "");
        }
        public void OnDone(Dictionary<string, string> d) { if (Requests.TakeDone(d)) Apply(d["party"]); }
    }

    static void Requests() {
        var host = Copy(); var hostT = new Hostask();
        var joined = new AskingCopy { Id = 2 };
        string before = joined.Game.Print;
        var ask = joined.Confirm(new List<string> { "main", "linzi", "harrim" }, 0);
        Check(ask != null && ask.ContainsKey(Hostask.KeyField) && joined.Game.Print == before, "partyask: the confirm changes nothing here and the ask carries the request fields");
        Check(joined.Confirm(new List<string> { "main", "amiri" }, 1) == null, "partyask: a second pick while the first waits is not sent");
        // refused: the host's own party screen is open
        var refusal = Partyask.MakeAnswerFor(ask, "the host has the party screen open itself", host.Party, 2);
        joined.OnAnswer(refusal);
        Check(joined.Game.Print == before && !joined.Requests.IsPending("party"), "partyask: a refused pick leaves the party as it was (oracle: a refused request changes nothing on the asker)");
        // taken
        ask = joined.Confirm(new List<string> { "main", "linzi", "harrim" }, 2);
        host.SetParty(Partyask.SplitIds(ask["ids"]));
        joined.OnAnswer(Partyask.MakeAnswerFor(ask, null, null, 2));
        Check(joined.Game.Print == host.Print, "partyask: a taken pick is made here from the answer (" + joined.Game.Print + " / " + host.Print + ")");
        joined.OnDone(hostT.MakeDone("party", Partyask.MakeDone(host.Party)));
        Check(joined.Game.Print == host.Print, "partyask: the .done that follows changes nothing more");
        // an answer after a load (new epoch) is ignored
        ask = joined.Confirm(new List<string> { "main", "amiri" }, 3);
        joined.Requests.NewEpoch(); joined.Ask.Forget();
        string now = joined.Game.Print;
        joined.OnAnswer(Partyask.MakeAnswerFor(ask, null, null, 2));
        Check(joined.Game.Print == now, "partyask: an answer from before a load is ignored");
    }

    /// <summary>#447: a change the host makes itself reaches the joined copy as .done; an older or repeated one is not applied.</summary>
    static void HostDone() {
        var host = Copy(); var hostT = new Hostask();
        var joined = new AskingCopy { Id = 2 };
        host.SetParty(new List<string> { "main", "harrim" });
        var d1 = hostT.MakeDone("party", Partyask.MakeDone(host.Party));
        host.SetParty(new List<string> { "main", "harrim", "amiri" });
        var d2 = hostT.MakeDone("party", Partyask.MakeDone(host.Party));
        joined.OnDone(d2); joined.OnDone(d1);
        Check(joined.Game.Print == host.Print, "#447: the host's own change reaches the joined copy, and an overtaken .done is not applied (" + joined.Game.Print + ")");
        var stranger = hostT.MakeDone("party", Partyask.MakeDone(new[] { "main", "nobody" }));
        joined.OnDone(stranger);
        Check(joined.Game.Print == host.Print, "#447: a .done naming a character this copy does not have is left to the state check");
    }

    /// <summary>The host's answers reach every joined copy: one for another copy changes nothing here.</summary>
    static void OtherCopy() {
        var a = new AskingCopy { Id = 2 }; var b = new AskingCopy { Id = 3 };
        var askA = a.Confirm(new List<string> { "main", "harrim" }, 0);
        var askB = b.Confirm(new List<string> { "main", "amiri" }, 0);
        Check(askA[Hostask.ReqField] == askB[Hostask.ReqField], "(two copies number their asks alike)");
        string bBefore = b.Game.Print;
        b.OnAnswer(Partyask.MakeAnswerFor(askA, null, null, 2));
        Check(b.Game.Print == bBefore && b.Requests.IsPending("party"), "an answer for another joined copy is not taken here (field 'for')");
        Check(Partyask.ForMe(new Dictionary<string, string> { { "result", "taken" } }, 3), "an answer without 'for' (an older host) is taken as ours");
    }

    static void Targets() {
        Func<string, bool> has = id => id != "ghost";
        Check(Partyask.TargetPlan("a,b", new[] { "a", "b" }, has, null).Step == Partyask.Step.Nothing, "target: the same list in the same order: nothing");
        Check(Partyask.TargetPlan("b,a", new[] { "a", "b" }, has, null).Step == Partyask.Step.Restore, "target: the host's order counts");
        Check(Partyask.TargetPlan("a,ghost", new[] { "a" }, has, null).Step == Partyask.Step.LeaveToCheck, "target: a character this copy lacks: left to the state check");
        Check(Partyask.TargetPlan("", new[] { "a" }, has, null).Step == Partyask.Step.LeaveToCheck, "target: no list: left to the state check");
        Check(Partyask.TargetPlan("a,b,c,d,e,f,g", new[] { "a" }, has, null).Step == Partyask.Step.LeaveToCheck, "target: more than six: left to the state check");
        var plain = Partyask.MakeAnswerFor(new Dictionary<string, string> { { "n", "4" } }, "busy", new[] { "a" }, 7);
        Check(!plain.ContainsKey(Hostask.KeyField) && plain["for"] == "7" && plain["n"] == "4" && plain["party"] == "a", "an ask without request fields (partyask off) gets the #425 answer plus 'for'");
    }

    static void RequestWiring() {
        string root = Directory.GetCurrentDirectory();
        while (root != null && !File.Exists(Path.Combine(root, "AGENTS.md"))) root = Path.GetDirectoryName(root);
        if (root == null) { Check(false, "no repository folder (AGENTS.md) above the current folder"); return; }
        string players = File.ReadAllText(Path.Combine(root, "src/Game/GameBridge.Players.cs"));
        string main = File.ReadAllText(Path.Combine(root, "src/Main.cs"));
        var sw = FeatureSwitches.Find(FeatureSwitches.PartyAsk);
        Check(sw != null && sw.OptIn && sw.Side == "both" && FeatureSwitches.BothCopies.Contains(FeatureSwitches.PartyAsk), "'partyask' is opt-in and needs both copies");
        Check(main.Contains("static bool PlayersSetGroupPrefix") && main.Contains("return Main.Bridge.OnPartyChosen(newCompanions)"), "the SetGroup prefix can cancel the confirm");
        Check(players.Contains("public bool OnPartyChosen") && players.Contains("_requests.Ask(\"party\"") && players.Contains("return false;"), "the joined copy asks and cancels with 'partyask'");
        Check(Partyask.ShowScreenLine(true, true, true) && !Partyask.ShowScreenLine(false, true, true) && !Partyask.ShowScreenLine(true, false, true) && !Partyask.ShowScreenLine(true, true, false), "#310: the screen line shows when a joined, welcomed copy's screen opens with 'partyask' on, and not otherwise");
        Check(players.Contains("LocalRefuseShow(Partyask.ScreenKey, Partyask.ScreenLine)") && Partyask.ScreenLine.Contains("host picks"), "#310: the game part shows the line on the joined copy's screen");
        Check(players.Contains("case \"players.party.done\":") && players.Contains("SendGame(\"players.party.done\""), "#447: the host sends players.party.done and the joined copy applies it");
        Check(players.Contains("_hostPartyDoneDue = true") && players.Contains("SendPartyDone(\"the host's party screen\")"), "#447: the host's own party screen sends it too");
        Check(players.Contains("_requests.NewEpoch()") && players.Contains("_requests.Expire("), "a load drops pending requests; unanswered ones expire with a line");
        int notInGame = players.IndexOf("!InGame && topic == \"players.party\"", StringComparison.Ordinal), drop = players.IndexOf("if (!InGame) return true;", StringComparison.Ordinal);
        Check(notInGame >= 0 && notInGame < drop, "#446: a host out of the game answers a party pick instead of dropping it");
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
        var held = typeof(Session).GetField("HeldGameTopics", flags).GetValue(null) as IDictionary<string, bool>;
        Check(held != null && held.ContainsKey("players.party") && held["players.party"], "#446: players.party is held while the host saves (area-bound)");
        string scenario = File.ReadAllText(Path.Combine(root, "tests/scenarios/party-ask.txt"));
        Check(scenario.Contains("# features: partyask") && scenario.Contains("party-ask-report answer-refused why:party_screen_open") && scenario.Contains("party-ask-report answer-taken") && scenario.Contains("done-applied")
            && players.Contains("the host has the party screen open itself") && players.Contains("_partyTally.Note(\"done-applied\"") && players.Contains("_partyTally.Note(\"host-refused\""),
            "party-ask's report lines name what the game part counts (state, not log text)");
        string save = File.ReadAllText(Path.Combine(root, "tests/scenarios/party-ask-save.txt")), outg = File.ReadAllText(Path.Combine(root, "tests/scenarios/party-ask-out.txt"));
        Check(save.Contains("game-save-report held") && save.Contains("save-asks=0") && outg.Contains("why:not_in_a_game") && players.Contains("the host is not in a game")
            && save.Contains("# features: partyask") && outg.Contains("# features: partyask"), "#446's two scenarios assert the held ask and the refusal from state");
    }
}

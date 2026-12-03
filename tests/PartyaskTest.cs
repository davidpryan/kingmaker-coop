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
        try { Refused(); Taken(); Stale(); Fallbacks(); Wiring(); }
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
        Check(players.Contains("_partyAsk.MakeAsk(") && players.Contains("Partyask.MakeAnswer(v, why,") && players.Contains("_partyAsk.OnAnswer(") && players.Contains("_partyAsk.Forget()"),
            "GameBridge.Players asks, answers with the host's party, applies the answer and forgets it on a load");
        Check(players.Contains("FeatureSwitches.On(FeatureSwitches.PartyUndo)"), "the restore is behind the 'partyundo' switch");
        var sw = FeatureSwitches.Find(FeatureSwitches.PartyUndo);
        Check(sw != null && !sw.OptIn && sw.Side == "client", "'partyundo' is a default-on switch for the joined copy");
        string scenario = File.ReadAllText(Path.Combine(root, "tests/scenarios/party-change.txt"));
        Check(scenario.Contains("# features: partyundo") && scenario.Contains("C log-seen the host's party is back here") && players.Contains("the host's party is back here: "),
            "party-change checks the joined copy's restore line, which the game part logs");
    }
}

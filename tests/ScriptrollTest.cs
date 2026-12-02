using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Thread "scriptroll" (#376, #387, #370, switch "scriptrolls"): the host's scripted skill checks and random picks. No network.</summary>
static class ScriptrollTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[scriptroll] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Wire(); Pick(); Queue(); Late(); Gate(); Agree(); Switch(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.ScriptRolls, false); }
        Console.WriteLine(failed == 0 ? "SCRIPTROLL PASSED" : "SCRIPTROLL: " + failed + " FAILED");
        return failed;
    }

    static void Wire()
    {
        string k, t, v;
        string key = Scriptroll.Key("$RollSkillCheck$1c3d", Scriptroll.Check);
        Check(Scriptroll.Decode(Scriptroll.Encode(key, Scriptroll.Check, Scriptroll.Passed(true)), out k, out t, out v) && k == key && t == Scriptroll.Check && v == "1", "a passed check goes through with its key");
        Check(Scriptroll.Decode(Scriptroll.Encode("p", Scriptroll.Party, "0"), out k, out t, out v) && v == "0", "a failed party check goes through");
        Check(Scriptroll.Decode(Scriptroll.Encode("r", Scriptroll.Pick, Scriptroll.Index(3)), out k, out t, out v) && Scriptroll.ParseIndex(v) == 3, "a pick index goes through");
        Check(Scriptroll.Decode(Scriptroll.Encode("u", Scriptroll.Unit, "unit-id-1"), out k, out t, out v) && v == "unit-id-1", "a unit id goes through");
        Check(!Scriptroll.Decode(Scriptroll.Encode("", Scriptroll.Check, "1"), out k, out t, out v) && !Scriptroll.Decode(null, out k, out t, out v), "no key or no message: refused");
        Check(!Scriptroll.Decode(Scriptroll.Encode("x", "dice", "1"), out k, out t, out v), "an unknown kind: refused");
        Check(!Scriptroll.Decode(Scriptroll.Encode("x", Scriptroll.Check, "yes"), out k, out t, out v) && !Scriptroll.Decode(Scriptroll.Encode("x", Scriptroll.Party, ""), out k, out t, out v), "a check value that is not 0 or 1: refused");
        Check(!Scriptroll.Decode(Scriptroll.Encode("x", Scriptroll.Pick, "-1"), out k, out t, out v) && !Scriptroll.Decode(Scriptroll.Encode("x", Scriptroll.Pick, "two"), out k, out t, out v), "a pick that is not a number of 0 or more: refused");
        Check(!Scriptroll.Decode(Scriptroll.Encode(new string('k', Scriptroll.MaxKey + 1), Scriptroll.Check, "1"), out k, out t, out v) && !Scriptroll.Decode(Scriptroll.Encode("x", Scriptroll.Unit, new string('u', Scriptroll.MaxValue + 1)), out k, out t, out v), "an overlong key or value: refused");
        Check(Scriptroll.Key("a", Scriptroll.Check) != Scriptroll.Key("a", Scriptroll.Pick), "the same element name of two kinds gives two keys");
        Check(Scriptroll.ParseIndex(null) == -1 && Scriptroll.ParseIndex("x") == -1, "no or a bad pick value: no index");
    }

    /// <summary>The game's own RandomAction loop (2.1.7b IL), written out once more, to compare against.</summary>
    static int GameLoop(int[] w, bool[] ok, int roll)
    {
        var kept = Enumerable.Range(0, w.Length).Where(i => ok[i]).ToArray();
        int acc = 0;
        foreach (int i in kept) { int next = acc + w[i]; if (acc <= roll && roll < next) return i; acc = next; }
        return -1;
    }

    static void Pick()
    {
        var w = new[] { 1, 3, 0, 2 };
        var all = new[] { true, true, true, true };
        Check(Scriptroll.WeightSum(w, all) == 6 && Scriptroll.WeightSum(w, null) == 6, "all branches allowed: the weights are summed");
        var counts = new int[w.Length];
        for (int r = 0; r < 6; r++) counts[Scriptroll.PickWeighted(w, all, r)]++;
        Check(counts[0] == 1 && counts[1] == 3 && counts[2] == 0 && counts[3] == 2, "each branch is picked for as many rolls as its weight (" + string.Join(",", counts.Select(c => c.ToString()).ToArray()) + ")");
        Check(Scriptroll.PickWeighted(w, all, 0) == 0 && Scriptroll.PickWeighted(w, all, 1) == 1 && Scriptroll.PickWeighted(w, all, 3) == 1 && Scriptroll.PickWeighted(w, all, 4) == 3, "the branch with start <= roll < start + weight runs");
        var some = new[] { true, false, true, true };
        Check(Scriptroll.WeightSum(w, some) == 3 && Scriptroll.PickWeighted(w, some, 0) == 0 && Scriptroll.PickWeighted(w, some, 1) == 3, "a branch whose conditions fail is left out; the index still points into the full array");
        Check(Scriptroll.PickWeighted(w, new[] { false, false, false, false }, 0) == -1 && Scriptroll.PickWeighted(new int[0], new bool[0], 0) == -1, "nothing allowed: no branch runs");
        Check(Scriptroll.PickWeighted(w, all, 6) == -1, "a roll past the sum: no branch (the game's loop runs none either)");
        var rnd = new Random(7);
        bool same = true;
        for (int n = 0; n < 2000 && same; n++)
        {
            int len = rnd.Next(0, 6);
            var ww = Enumerable.Range(0, len).Select(_ => rnd.Next(0, 5)).ToArray();
            var oo = Enumerable.Range(0, len).Select(_ => rnd.Next(0, 3) > 0).ToArray();
            int sum = Scriptroll.WeightSum(ww, oo);
            int roll = sum > 0 ? rnd.Next(0, sum) : 0;
            same = Scriptroll.PickWeighted(ww, oo, roll) == GameLoop(ww, oo, roll);
        }
        Check(same, "2000 random weight lists: the same branch as the game's own loop");
    }

    static void Queue()
    {
        var q = new ScriptRolls();
        string own;
        Check(q.Take("k", 10) == null, "nothing received: no result (this copy rolls its own)");
        Check(q.Put("k", "1", 10, out own) == ScriptRollArrival.Queued && q.Waiting == 1, "a host result waits for its element");
        Check(q.Take("other", 10.5) == null && q.Take("k", 10.5) == "1" && q.Take("k", 10.5) == null && q.Used == 1, "taken once, only for its own key");
        q.Put("k", "0", 20, out own); q.Put("k", "1", 20.1, out own);
        Check(q.Take("k", 21) == "0" && q.Take("k", 21) == "1", "two runs of the same element take the host's results in order");
        q.Put("k", "1", 30, out own);
        Check(q.Take("k", 30 + Scriptroll.KeepSeconds + 1) == null && q.Expired == 1, "a result nobody took within " + Scriptroll.KeepSeconds + " s is dropped");
        q.Put("k", "1", 40, out own); q.Put("k", "0", 50, out own);
        Check(q.Take("k", 40 + Scriptroll.KeepSeconds + 1) == "0", "an old result is skipped and the fresh one behind it used");
        q.Put("k", "1", 60, out own); q.Forget();
        Check(q.Take("k", 60) == null && q.Waiting == 0, "Forget drops everything");
        Check(q.Put("", "1", 1, out own) == ScriptRollArrival.Dropped && q.Put("k", null, 1, out own) == ScriptRollArrival.Dropped, "no key or no value: not kept");
        var one = new ScriptRolls();
        for (int i = 0; i < ScriptRolls.MaxPerKey + 4; i++) one.Put("k", Scriptroll.Index(i), 1, out own);
        Check(one.Waiting == ScriptRolls.MaxPerKey && one.Take("k", 1) == Scriptroll.Index(4), "one element keeps only its newest " + ScriptRolls.MaxPerKey + " results");
        var big = new ScriptRolls();
        for (int i = 0; i < ScriptRolls.MaxEntries + 10; i++) big.Put("k" + i, "1", 1, out own);
        Check(big.Waiting <= ScriptRolls.MaxEntries, "never more than " + ScriptRolls.MaxEntries + " kept");
    }

    static void Late()
    {
        var q = new ScriptRolls();
        string own;
        q.Own("k", "1", 10);
        Check(q.OwnRolls == 1 && q.Put("k", "1", 10.3, out own) == ScriptRollArrival.LateSame && own == "1", "the host's result after this copy's own roll: compared, same");
        Check(q.Take("k", 10.4) == null, "a result that answered an own roll is not kept for the next run of the element");
        q.Own("k", "2", 20);
        Check(q.Put("k", "0", 20.2, out own) == ScriptRollArrival.LateDiffers && own == "2" && q.LateDiffers == 1, "differs: counted, with both values for the log");
        q.Own("k", "1", 30);
        Check(q.Put("k", "1", 30 + Scriptroll.KeepSeconds + 1, out own) == ScriptRollArrival.Queued, "an own roll older than the keep time is no longer matched; the result waits for the next run");
        q.Own("a", "1", 40);
        Check(q.Put("b", "1", 40.1, out own) == ScriptRollArrival.Queued, "an own roll of another element is not matched");
    }

    static void Gate()
    {
        var g = new ScriptRollGate();
        int allowed = 0;
        for (int i = 0; i < Scriptroll.MaxPerSecond + 5; i++) if (g.Allow(100 + i * 0.001)) allowed++;
        Check(allowed == Scriptroll.MaxPerSecond && g.Dropped == 5, "at most " + Scriptroll.MaxPerSecond + " results in a second");
        Check(g.Allow(101.1), "the next second sends again");
    }

    /// <summary>The host rolls and sends; the joined copy, a little later, runs the same branches.</summary>
    static void Agree()
    {
        var hostDice = new Random(1); var clientDice = new Random(2);
        var q = new ScriptRolls();
        var w = new[] { 1, 1, 1 }; var ok = new[] { true, true, true };
        int same = 0, n = 50;
        string own;
        for (int i = 0; i < n; i++)
        {
            int hostPick = Scriptroll.PickWeighted(w, ok, hostDice.Next(0, 3));
            q.Put(Scriptroll.Key("$RandomAction$ab", Scriptroll.Pick), Scriptroll.Index(hostPick), i, out own);
            string got = q.Take(Scriptroll.Key("$RandomAction$ab", Scriptroll.Pick), i + 0.5);
            int clientPick = got != null ? Scriptroll.ParseIndex(got) : Scriptroll.PickWeighted(w, ok, clientDice.Next(0, 3));
            if (clientPick == hostPick) same++;
        }
        Check(same == n, "host result first: the joined copy takes the host's branch every time (" + same + "/" + n + ")");
    }

    static void Switch()
    {
        var info = FeatureSwitches.Find(FeatureSwitches.ScriptRolls);
        Check(info != null && info.OptIn && info.Side == "both" && !FeatureSwitches.On(FeatureSwitches.ScriptRolls), "the switch 'scriptrolls' exists, opt-in, off by default, both copies");
        Check(FeatureSwitches.OptIn.Any(f => f.Name == FeatureSwitches.ScriptRolls) && !FeatureSwitches.All.Any(f => f.Name == FeatureSwitches.ScriptRolls), "it stands with the other opt-in switches");
        Check(new[] { "ScriptCheckPrefix", "ScriptPartyActionPrefix", "ScriptCheckPostfix", "ScriptPartyRulePrefix", "ScriptPartyRulePostfix", "ScriptRandomPrefix", "ScriptPartyUnitPrefix", "ScriptPartyUnitPostfix" }
            .All(p => HookOwners.Patches.ContainsKey(p) && HookOwners.Patches[p] == FeatureSwitches.ScriptRolls), "its eight patches belong to it");
    }
}

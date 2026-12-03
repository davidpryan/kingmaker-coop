using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Thread "scriptroll" (#376, #387, #370, switch "scriptrolls"): the host's scripted skill checks and random picks. No network.</summary>
static class ScriptrollTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[scriptroll] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Wire(); Pick(); Queue(); Late(); Shift(); Fuzz(); Realign(); Words(); Gate(); Agree(); Switch(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.ScriptRolls, false); }
        Console.WriteLine(failed == 0 ? "SCRIPTROLL PASSED" : "SCRIPTROLL: " + failed + " FAILED");
        return failed;
    }

    static void Wire()
    {
        string k, t, v; long q;
        string key = Scriptroll.Key("$RollSkillCheck$1c3d", Scriptroll.Check);
        Check(Scriptroll.Decode(Scriptroll.Encode(key, Scriptroll.Check, Scriptroll.Passed(true), 7), out k, out t, out v, out q) && k == key && t == Scriptroll.Check && v == "1" && q == 7, "a passed check goes through with its key and the host's run number");
        Check(Scriptroll.Decode(Scriptroll.Encode("p", Scriptroll.Party, "0", 0), out k, out t, out v, out q) && v == "0" && q == 0, "a failed party check goes through");
        Check(Scriptroll.Decode(Scriptroll.Encode("r", Scriptroll.Pick, Scriptroll.Index(3), 1), out k, out t, out v, out q) && Scriptroll.ParseIndex(v) == 3, "a pick index goes through");
        Check(Scriptroll.Decode(Scriptroll.Encode("u", Scriptroll.Unit, "unit-id-1", 2), out k, out t, out v, out q) && v == "unit-id-1", "a unit id goes through");
        Check(!Scriptroll.Decode(Scriptroll.Encode("", Scriptroll.Check, "1", 0), out k, out t, out v, out q) && !Scriptroll.Decode(null, out k, out t, out v, out q), "no key or no message: refused");
        Check(!Scriptroll.Decode(Scriptroll.Encode("x", "dice", "1", 0), out k, out t, out v, out q), "an unknown kind: refused");
        Check(!Scriptroll.Decode(Scriptroll.Encode("x", Scriptroll.Check, "yes", 0), out k, out t, out v, out q) && !Scriptroll.Decode(Scriptroll.Encode("x", Scriptroll.Party, "", 0), out k, out t, out v, out q), "a check value that is not 0 or 1: refused");
        Check(!Scriptroll.Decode(Scriptroll.Encode("x", Scriptroll.Pick, "-1", 0), out k, out t, out v, out q) && !Scriptroll.Decode(Scriptroll.Encode("x", Scriptroll.Pick, "two", 0), out k, out t, out v, out q), "a pick that is not a number of 0 or more: refused");
        Check(!Scriptroll.Decode(Scriptroll.Encode(new string('k', Scriptroll.MaxKey + 1), Scriptroll.Check, "1", 0), out k, out t, out v, out q) && !Scriptroll.Decode(Scriptroll.Encode("x", Scriptroll.Unit, new string('u', Scriptroll.MaxValue + 1), 0), out k, out t, out v, out q), "an overlong key or value: refused");
        var noSeq = Scriptroll.Encode("x", Scriptroll.Check, "1", 0); noSeq.Remove("seq");
        var badSeq = Scriptroll.Encode("x", Scriptroll.Check, "1", 0); badSeq["seq"] = "-3";
        Check(!Scriptroll.Decode(noSeq, out k, out t, out v, out q) && !Scriptroll.Decode(badSeq, out k, out t, out v, out q), "#429: a result without the host's run number (or a negative one): refused");
        Check(Scriptroll.Key("a", Scriptroll.Check) != Scriptroll.Key("a", Scriptroll.Pick), "the same element name of two kinds gives two keys");
        Check(Scriptroll.ParseIndex(null) == -1 && Scriptroll.ParseIndex("x") == -1, "no or a bad pick value: no index");
        var seq = new ScriptRollSeq();
        Check(seq.Next("a") == 0 && seq.Next("a") == 1 && seq.Next("b") == 0 && seq.Next("a") == 2 && seq.Keys == 2, "the host counts the runs of each element on its own");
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
        q.Forget();
        Check(q.Put("k", 0, "1", 10, out own) == ScriptRollArrival.Queued && q.Waiting == 1, "a host result waits for its element");
        Check(q.Take("other", 10.5) == null && q.Take("k", 10.5) == "1" && q.Take("k", 10.5) == null && q.Used == 1, "taken once, only for its own key");
        q.Forget();
        q.Put("k", 0, "0", 20, out own); q.Put("k", 1, "1", 20.1, out own);
        Check(q.Take("k", 21) == "0" && q.Take("k", 21) == "1", "two runs of the same element take the host's results in order");
        q.Forget();
        q.Put("k", 1, "b", 20, out own); q.Put("k", 0, "a", 20.1, out own);
        Check(q.Take("k", 21) == "a" && q.Take("k", 21) == "b", "#429: results that come out of order are still used for their own runs");
        q.Forget();
        q.Put("k", 0, "1", 30, out own);
        Check(q.Take("k", 30 + Scriptroll.KeepSeconds + 1) == null && q.Expired == 1, "a result nobody took within " + Scriptroll.KeepSeconds + " s is dropped");
        q.Forget();
        q.Put("k", 0, "1", 40, out own); q.Put("k", 1, "0", 50, out own);
        Check(q.Take("k", 40 + Scriptroll.KeepSeconds + 1) == "0", "an old result is skipped and the fresh one behind it used");
        q.Put("k", 2, "1", 60, out own); q.Forget();
        Check(q.Take("k", 60) == null && q.Waiting == 0, "Forget drops everything");
        Check(q.Put("", 0, "1", 1, out own) == ScriptRollArrival.Dropped && q.Put("k", 0, null, 1, out own) == ScriptRollArrival.Dropped && q.Put("k", -1, "1", 1, out own) == ScriptRollArrival.Dropped, "no key, no value or no run number: not kept");
        var one = new ScriptRolls();
        for (int i = 0; i < ScriptRolls.MaxPerKey + 4; i++) one.Put("k", i, Scriptroll.Index(i), 1, out own);
        Check(one.Waiting == ScriptRolls.MaxPerKey && one.Full == 4 && one.Take("k", 1) == Scriptroll.Index(0), "#429: a full element refuses the newest results (counted), never drops the oldest");
        var twenty = new ScriptRolls();
        for (int i = 0; i < 20; i++) twenty.Put("k", i, Scriptroll.Index(i), 1, out own);
        bool all = true;
        for (int i = 0; i < 20; i++) all &= twenty.Take("k", 1.5) == Scriptroll.Index(i);
        Check(all && twenty.Used == 20 && twenty.OwnRolls == 0, "#429 (game run 2026-12-02): 20 host results waiting, 20 runs in one frame: all 20 used, each for its own run (used 20, own 0; was used 16, own 4, host[4..])");
        var big = new ScriptRolls();
        for (int i = 0; i < ScriptRolls.MaxEntries + 10; i++) big.Put("k" + i, 0, "1", 1, out own);
        Check(big.Waiting <= ScriptRolls.MaxEntries, "never more than " + ScriptRolls.MaxEntries + " kept");
    }

    static void Late()
    {
        var q = new ScriptRolls();
        string own;
        Check(q.Take("k", 10) == null, "this copy runs the element before the host's result came");
        q.Own("k", "1", 10);
        Check(q.OwnRolls == 1 && q.Put("k", 0, "1", 10.3, out own) == ScriptRollArrival.LateSame && own == "1", "the host's result after this copy's own roll: compared, same");
        Check(q.Take("k", 10.4) == null, "a result that answered an own roll is not kept for the next run of the element");
        q.Own("k", "2", 10.4);
        Check(q.Put("k", 1, "0", 10.6, out own) == ScriptRollArrival.LateDiffers && own == "2" && q.LateDiffers == 1, "differs: counted, with both values for the log");
        Check(q.Put("k", 0, "1", 10.7, out own) == ScriptRollArrival.Stale && q.Stale == 1 && q.Waiting == 0, "#429: a second result for a run already answered: dropped, not kept for a later run");
        var r = new ScriptRolls();
        r.Take("k", 30); r.Own("k", "1", 30);
        Check(r.Put("k", 0, "1", 30 + Scriptroll.AlignSeconds + 1, out own) == ScriptRollArrival.Queued, "#429: an own roll older than " + Scriptroll.AlignSeconds + " s is no one's: the host's first result is not paired with it");
        Check(r.Take("k", 37) == "1", "... and waits for this copy's next run");
        var a = new ScriptRolls();
        a.Take("a", 40); a.Own("a", "1", 40);
        Check(a.Put("b", 0, "1", 40.1, out own) == ScriptRollArrival.Queued, "an own roll of another element is not matched");
    }

    /// <summary>
    /// #429, the game run of 2026-12-02 (script-roll, 0.8.7): the joined copy pairs host results with its picks in arrival
    /// order (the code before the fix, written out here). Own rolls whose host result never came took the next host
    /// results, and every later pick used the host's pick for another run: client[1..] == host[5..].
    /// </summary>
    sealed class ArrivalOrder
    {
        readonly Queue<string> _host = new Queue<string>(), _own = new Queue<string>();
        public void Put(string v) { if (_own.Count > 0) _own.Dequeue(); else _host.Enqueue(v); }
        public string Take() { return _host.Count > 0 ? _host.Dequeue() : null; }
        public void Own(string v) { _own.Enqueue(v); }
    }

    static List<string> Picks(int n, Random dice) { var l = new List<string>(); for (int i = 0; i < n; i++) l.Add(Scriptroll.Index(dice.Next(0, 2))); return l; }

    static void Shift()
    {
        string own;
        const string key = "pick|coopbot-pick";
        // An earlier try: the joined copy ran the element 4 times while the host's results did not come (the host had
        // the switch off, or its gate dropped them). Then, 10 s later, the scenario: the host runs 20 picks, all 20
        // results come, and the joined copy, 2 s later, runs 20 picks in one frame.
        var host = Picks(20, new Random(11));
        var dice = new Random(12);
        var before = new ArrivalOrder();
        for (int i = 0; i < 4; i++) before.Own("x");
        foreach (var h in host) before.Put(h);
        var oldClient = new List<string>();
        for (int i = 0; i < 20; i++) { string g = before.Take(); if (g == null) { g = Scriptroll.Index(dice.Next(0, 2)); before.Own(g); } oldClient.Add(g); }
        Check(oldClient.Skip(0).Take(16).SequenceEqual(host.Skip(4)) && !oldClient.SequenceEqual(host), "the shift reproduced with arrival-order pairing: client[0..15] == host[4..19]");

        var q = new ScriptRolls();
        for (int i = 0; i < 4; i++) { q.Take(key, 93); q.Own(key, "x", 93); }
        var seq = new ScriptRollSeq();
        var hostKeys = new List<long>();
        for (int i = 0; i < 4; i++) seq.Next(key);   // those 4 host runs were never sent (or ran with the switch off there)
        foreach (var h in host) q.Put(key, seq.Next(key), h, 103, out own);
        var client = new List<string>();
        for (int i = 0; i < 20; i++) { string g = q.Take(key, 105); if (g == null) { g = "own"; q.Own(key, g, 105); } client.Add(g); }
        Check(client.SequenceEqual(host), "#429 fixed: own rolls older than " + Scriptroll.AlignSeconds + " s take no host result; all 20 picks are the host's (" + string.Join(",", client.ToArray()) + ")");

        // Paired once, the joined copy rolls its own for a run whose result is late; the result then comes; the next
        // runs still use the result for their own run, never the one before.
        var p = new ScriptRolls();
        var hs = new ScriptRollSeq();
        var h2 = Picks(10, new Random(21));
        p.Put(key, hs.Next(key), h2[0], 200, out own);
        var c2 = new List<string> { p.Take(key, 200.1) };
        long late = hs.Next(key);                                  // run 1: its result is delayed
        string mine = p.Take(key, 200.2); p.Own(key, "1", 200.2); c2.Add(mine ?? "own");
        for (int i = 2; i < 10; i++) p.Put(key, hs.Next(key), h2[i], 200.3, out own);
        ScriptRollArrival got = p.Put(key, late, h2[1], 200.4, out own);
        Check(mine == null && (got == ScriptRollArrival.LateSame || got == ScriptRollArrival.LateDiffers) && own == "1", "a late result for a run already rolled here is compared and dropped (host's came later: same/differs)");
        for (int i = 2; i < 10; i++) c2.Add(p.Take(key, 200.5));
        Check(c2.Skip(2).SequenceEqual(h2.Skip(2)) && c2[0] == h2[0], "the runs after it use their own results: no shift");

        // A result the host's gate dropped: the gap is a run of its own; the next result is not used for it.
        var g3 = new ScriptRolls();
        var s3 = new ScriptRollSeq();
        var h3 = Picks(6, new Random(31));
        for (int i = 0; i < 6; i++) { long n = s3.Next(key); if (i != 2) g3.Put(key, n, h3[i], 300, out own); }
        var c3 = new List<string>();
        for (int i = 0; i < 6; i++) { string x = g3.Take(key, 300.5); if (x == null) { x = "own"; g3.Own(key, x, 300.5); } c3.Add(x); }
        Check(c3[2] == "own" && c3.Where((x, i) => i != 2).SequenceEqual(h3.Where((x, i) => i != 2)), "a run whose result never came rolls its own; the others are the host's (" + string.Join(",", c3.ToArray()) + ")");

        // Scripted checks share the channel: a party check and a pick of the same name never pair with each other.
        var m = new ScriptRolls();
        string ck = Scriptroll.Key("coopbot-check-SkillPerception-15", Scriptroll.Party), pk = Scriptroll.Key("coopbot-check-SkillPerception-15", Scriptroll.Pick);
        m.Take(ck, 400); m.Own(ck, "0", 400);
        m.Put(pk, 0, "1", 400.2, out own);
        Check(m.Put(ck, 0, "1", 400.3, out own) == ScriptRollArrival.LateDiffers && m.Take(pk, 400.4) == "1", "script-check: its run numbers are its own; a late check result is compared, not used for a pick");
    }

    /// <summary>
    /// Random delays and lost results: whatever the joined copy uses for a run is the host's result for that run. The
    /// first host result of the element always comes, and results come in the order sent (one ordered link): the
    /// first pairing needs that (see Scriptroll.AlignSeconds for when it cannot tell: the first result lost while
    /// this copy ran first).
    /// </summary>
    static void Fuzz()
    {
        var rnd = new Random(5);
        int wrong = 0, used = 0, runs = 0;
        for (int trial = 0; trial < 200; trial++)
        {
            var q = new ScriptRolls(); var seq = new ScriptRollSeq();
            string own; const string key = "pick|r";
            int n = rnd.Next(5, 40);
            var host = Picks(n, rnd);
            var arrive = new double[n];
            double t = 0;
            double last = 0;   // one ordered link: results arrive in the order the host sent them
            for (int i = 0; i < n; i++) { seq.Next(key); if (i > 0 && rnd.Next(0, 5) == 0) arrive[i] = -1; else arrive[i] = last = Math.Max(last, t + rnd.NextDouble() * 0.8); t += 0.1; }
            // The host runs first; the joined copy runs each run 0.5 s after the host did, in order; results arrive at their times.
            var events = new List<Tuple<double, int, bool>>();
            for (int i = 0; i < n; i++) { if (arrive[i] >= 0) events.Add(Tuple.Create(arrive[i], i, true)); events.Add(Tuple.Create(i * 0.1 + 0.5, i, false)); }
            foreach (var e in events.OrderBy(e => e.Item1).ThenBy(e => e.Item3 ? 0 : 1))
            {
                if (e.Item3) { q.Put(key, e.Item2, host[e.Item2], e.Item1, out own); continue; }
                runs++;
                string got = q.Take(key, e.Item1);
                if (got == null) { q.Own(key, "own", e.Item1); continue; }
                used++;
                if (got != host[e.Item2]) wrong++;
            }
        }
        Check(wrong == 0 && used > runs / 3, "200 runs with random delays and lost results: no host result used for another run (" + used + " of " + runs + " used, " + wrong + " wrong)");
    }

    static void Realign()
    {
        var q = new ScriptRolls();
        string own;
        q.Put("k", 5, "a", 10, out own); Check(q.Take("k", 10) == "a", "paired at host run 5");
        q.Realign();
        q.Put("k", 0, "b", 11, out own);   // the host's own runs after its save
        Check(q.Take("k", 12) == "b", "after this copy loads a save, the element is paired anew with the next host result");
        Check(q.ReadyFor("k", 12) == 0, "nothing ready");
        q.Put("k", 1, "c", 12, out own); q.Put("k", 2, "d", 12, out own); q.Put("k", 4, "e", 12, out own);
        Check(q.ReadyFor("k", 12) == 2, "ready for the next 2 runs (run 3's result is missing)");
        Check(q.ReadyFor("k", 12 + Scriptroll.KeepSeconds + 1) == 0, "expired results are not ready");
        q.Realign();
        Check(q.Waiting == 0 && q.Take("k", 13) == null, "#429: a load clears the host results waiting from before it");
        var u = new ScriptRolls();
        u.Put("j", 7, "x", 1, out own); u.Put("j", 8, "y", 1, out own);
        Check(u.ReadyFor("j", 2) == 2 && u.ReadyFor("none", 2) == 0, "not paired yet: every fresh result counts");
    }

    static void Words()
    {
        Check(TestBot.WordsAfter("ok: 20 of 20 passed; switch on; all 20 from the host", "ok:", 1) == "20", "#427/#429: \"expect-same ok:\" reads the pass count after \"ok:\"");
        Check(TestBot.WordsAfter("ok: 3 in a pit: kobold; switch on, sent 2", "ok:", 1) == "3" && TestBot.WordsAfter("ok: 3 in a pit", "ok", 1) == "3", "... and the pit count (pit scenario); \"ok\" and \"ok:\" are the same word");
        Check(TestBot.WordsAfter("ok: picks 1,0,1; switch on", "picks", 1) == "1,0,1" && TestBot.WordsAfter("ok: none", "picks", 1) == null, "other words read as before");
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
            q.Put(Scriptroll.Key("$RandomAction$ab", Scriptroll.Pick), i, Scriptroll.Index(hostPick), i, out own);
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

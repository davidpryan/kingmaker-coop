using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Thread "scriptroll" (#376, #387, #370, switch "scriptrolls"): the host's scripted skill checks and random picks. No network.</summary>
static class ScriptrollTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[scriptroll] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Wire(); Pick(); Queue(); Late(); Shift(); Fuzz(); Realign(); Words(); NoSilentDrop(); Agree(); Switch(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.ScriptRolls, false); }
        Console.WriteLine(failed == 0 ? "SCRIPTROLL PASSED" : "SCRIPTROLL: " + failed + " FAILED");
        return failed;
    }

    const string D = Decisions.Script;

    static void Wire()
    {
        Check(Scriptroll.Key("a", Scriptroll.Check) != Scriptroll.Key("a", Scriptroll.Pick), "the same element name of two kinds gives two subjects");
        Check(Scriptroll.ParseIndex(null) == -1 && Scriptroll.ParseIndex("x") == -1 && Scriptroll.ParseIndex("3") == 3, "a pick value: its index, or -1");
        Check(Scriptroll.IsKind(Scriptroll.Unit) && !Scriptroll.IsKind("dice"), "the four kinds");
    }

    /// <summary>The host's results go through its batch into the joined copy's store, as on the wire.</summary>
    static void Feed(DecisionHost h, DecisionStore s, double now, int budget = int.MaxValue)
    {
        long e; List<DecisionItem> got;
        foreach (var m in h.Flush(now, budget)) { Decisions.Decode(m, out e, out got); s.Arrive(e, got); }
    }

    static string Take(DecisionStore s, string key) { var a = s.Ask(D, key, false, 0, 0); return a.Verdict == DecisionVerdict.Use ? a.Value : null; }
    static string TakeOrOwn(DecisionStore s, string key, string mine) { var a = s.Ask(D, key, false, 0, 0); if (a.Verdict == DecisionVerdict.Use) return a.Value; s.Own(D, key, a.Occ, mine); return null; }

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
        var h = new DecisionHost(); var q = new DecisionStore();
        Check(Take(q, "k") == null && q.Counters(D).Own == 1, "nothing received: no result (this copy rolls its own)");
        q.Forget(); h = new DecisionHost();
        h.Decide(D, "k", "1", 0); Feed(h, q, 0);
        Check(q.Waiting(D) == 1 && Take(q, "other") == null && Take(q, "k") == "1" && Take(q, "k") == null && q.Counters(D).Used == 1, "a host result waits for its element, is taken once, only for its own key");
        var r = new DecisionStore();
        r.Arrive(new DecisionItem { Domain = D, Subject = "k", Occ = 1, Value = "b", Seq = 0, Epoch = 1 });
        r.Arrive(new DecisionItem { Domain = D, Subject = "k", Occ = 0, Value = "a", Seq = 1, Epoch = 1 });
        Check(Take(r, "k") == "a" && Take(r, "k") == "b", "#429: results that come out of order are still used for their own runs");
        var twenty = new DecisionStore(); var h20 = new DecisionHost();
        for (int i = 0; i < 20; i++) h20.Decide(D, "k", Scriptroll.Index(i), 1);
        Feed(h20, twenty, 1);
        bool all = true;
        for (int i = 0; i < 20; i++) all &= Take(twenty, "k") == Scriptroll.Index(i);
        Check(all && twenty.Counters(D).Used == 20 && twenty.Counters(D).Own == 0, "#429 (game run 2026-12-02): 20 host results waiting, 20 runs in one frame: all 20 used, each for its own run (was used 16, own 4, host[4..])");
        var small = new DecisionStore(16); var hs = new DecisionHost();
        for (int i = 0; i < 20; i++) hs.Decide(D, "k", Scriptroll.Index(i), 1);
        Feed(hs, small, 1);
        var got = new List<string>(); for (int i = 0; i < 20; i++) got.Add(TakeOrOwn(small, "k", "own"));
        Check(small.Counters(D).Evicted == 4 && got.Take(16).SequenceEqual(Enumerable.Range(0, 16).Select(Scriptroll.Index)) && got.Skip(16).All(x => x == null), "#429: a full store drops the results furthest ahead (counted), never the oldest: the first 16 runs get theirs, the last 4 roll their own");
        var big = new DecisionStore(); var hb = new DecisionHost();
        for (int i = 0; i < DecisionStore.DefaultCap + 10; i++) hb.Decide(D, "k" + i, "1", 1);
        Feed(hb, big, 1);
        Check(big.Waiting(D) <= DecisionStore.DefaultCap, "never more than " + DecisionStore.DefaultCap + " kept");
    }

    static void Late()
    {
        var q = new DecisionStore();
        Check(TakeOrOwn(q, "k", "1") == null, "this copy runs the element before the host's result came");
        q.Arrive(new DecisionItem { Domain = D, Subject = "k", Occ = 0, Value = "1", Seq = 0, Epoch = 1 });
        Check(q.Counters(D).LateSame == 1 && q.Waiting(D) == 0, "the host's result after this copy's own roll: compared, same, dropped");
        Check(TakeOrOwn(q, "k", "2") == null, "a result that answered an own roll is not kept for the next run of the element");
        q.Arrive(new DecisionItem { Domain = D, Subject = "k", Occ = 1, Value = "0", Seq = 1, Epoch = 1 });
        Check(q.Counters(D).LateDiffers == 1, "differs: counted (and logged with both values)");
        q.Arrive(new DecisionItem { Domain = D, Subject = "k", Occ = 0, Value = "1", Seq = 2, Epoch = 1 });
        Check(q.Waiting(D) == 0 && q.Counters(D).Expired == 1, "#429: a second result for a run already answered: dropped, not kept for a later run");
        var a = new DecisionStore();
        TakeOrOwn(a, "a", "1");
        a.Arrive(new DecisionItem { Domain = D, Subject = "b", Occ = 0, Value = "1", Seq = 0, Epoch = 1 });
        Check(a.Counters(D).LateSame + a.Counters(D).LateDiffers == 0 && Take(a, "b") == "1", "an own roll of another element is not matched");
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
        const string key = "pick|coopbot-pick";
        var host = Picks(20, new Random(11));
        var dice = new Random(12);
        var before = new ArrivalOrder();
        for (int i = 0; i < 4; i++) before.Own("x");
        foreach (var x in host) before.Put(x);
        var oldClient = new List<string>();
        for (int i = 0; i < 20; i++) { string g = before.Take(); if (g == null) { g = Scriptroll.Index(dice.Next(0, 2)); before.Own(g); } oldClient.Add(g); }
        Check(oldClient.Take(16).SequenceEqual(host.Skip(4)) && !oldClient.SequenceEqual(host), "the shift reproduced with arrival-order pairing: client[0..15] == host[4..19]");

        // The same story on the channel: the joined copy ran the element 4 times while the host had the switch off (the
        // host counted those runs, sending nothing), then the host runs 20 picks and the joined copy 20 in one frame.
        var hc = new DecisionHost(); var q = new DecisionStore();
        for (int i = 0; i < 4; i++) { TakeOrOwn(q, key, "x"); hc.Count(D, key); }
        foreach (var x in host) hc.Decide(D, key, x, 103);
        Feed(hc, q, 103);
        var client = new List<string>(); for (int i = 0; i < 20; i++) client.Add(TakeOrOwn(q, key, "own") ?? "own");
        Check(client.SequenceEqual(host), "#429 fixed: both copies count every run, switch on or off; all 20 picks are the host's (" + string.Join(",", client.ToArray()) + ")");
        // The other way round: the joined copy had the switch off for 4 runs (counted, results dropped), then on.
        var h2 = new DecisionHost(); var p = new DecisionStore();
        for (int i = 0; i < 4; i++) h2.Decide(D, key, "early" + i, 1);
        Feed(h2, p, 1);
        for (int i = 0; i < 4; i++) p.Pass(D, key);
        foreach (var x in host) h2.Decide(D, key, x, 2);
        Feed(h2, p, 2);
        var c2 = new List<string>(); for (int i = 0; i < 20; i++) c2.Add(Take(p, key));
        Check(c2.SequenceEqual(host) && p.Counters(D).Expired == 4, "switch off on the joined copy for 4 runs: those results are dropped, the next 20 runs get their own");

        // Paired, the joined copy rolls its own for a run whose result is late; the runs after it use their own results.
        var h3 = new DecisionHost(); var s3 = new DecisionStore();
        var v3 = Picks(10, new Random(21));
        h3.Decide(D, key, v3[0], 200); Feed(h3, s3, 200);
        var c3 = new List<string> { Take(s3, key) };
        string mine = TakeOrOwn(s3, key, "1"); c3.Add(mine ?? "own");      // run 1: its result is still on its way
        for (int i = 1; i < 10; i++) h3.Decide(D, key, v3[i], 200.3);
        Feed(h3, s3, 200.3);
        Check(mine == null && s3.Counters(D).LateSame + s3.Counters(D).LateDiffers == 1, "a late result for a run already rolled here is compared and dropped");
        for (int i = 2; i < 10; i++) c3.Add(Take(s3, key));
        Check(c3.Skip(2).SequenceEqual(v3.Skip(2)) && c3[0] == v3[0], "the runs after it use their own results: no shift");

        // Scripted checks share the channel: a party check and a pick of the same name never pair with each other.
        var m = new DecisionStore();
        string ck = Scriptroll.Key("coopbot-check-SkillPerception-15", Scriptroll.Party), pk = Scriptroll.Key("coopbot-check-SkillPerception-15", Scriptroll.Pick);
        TakeOrOwn(m, ck, "0");
        m.Arrive(new DecisionItem { Domain = D, Subject = pk, Occ = 0, Value = "1", Seq = 0, Epoch = 1 });
        m.Arrive(new DecisionItem { Domain = D, Subject = ck, Occ = 0, Value = "1", Seq = 1, Epoch = 1 });
        Check(m.Counters(D).LateDiffers == 1 && Take(m, pk) == "1", "script-check: its runs are its own; a late check result is compared, not used for a pick");
    }

    /// <summary>Random delays and lost results (a cut link): whatever the joined copy uses for a run is the host's result for that run.</summary>
    static void Fuzz()
    {
        var rnd = new Random(5);
        int wrong = 0, used = 0, runs = 0;
        for (int trial = 0; trial < 200; trial++)
        {
            var q = new DecisionStore(); const string key = "pick|r";
            int n = rnd.Next(5, 40);
            var host = Picks(n, rnd);
            var arrive = new double[n];
            double t = 0, last = 0;
            for (int i = 0; i < n; i++) { if (i > 0 && rnd.Next(0, 5) == 0) arrive[i] = -1; else arrive[i] = last = Math.Max(last, t + rnd.NextDouble() * 0.8); t += 0.1; }
            var events = new List<Tuple<double, int, bool>>();
            for (int i = 0; i < n; i++) { if (arrive[i] >= 0) events.Add(Tuple.Create(arrive[i], i, true)); events.Add(Tuple.Create(i * 0.1 + 0.5, i, false)); }
            long seq = 0;
            foreach (var e in events.OrderBy(e => e.Item1).ThenBy(e => e.Item3 ? 0 : 1))
            {
                if (e.Item3) { q.Arrive(new DecisionItem { Domain = D, Subject = key, Occ = e.Item2, Value = host[e.Item2], Seq = seq++, Epoch = 1 }); continue; }
                runs++;
                string got = TakeOrOwn(q, key, "own");
                if (got == null) continue;
                used++;
                if (got != host[e.Item2]) wrong++;
            }
        }
        Check(wrong == 0 && used > runs / 3, "200 runs with random delays and lost results: no host result used for another run (" + used + " of " + runs + " used, " + wrong + " wrong)");
    }

    static void Realign()
    {
        var h = new DecisionHost(); var q = new DecisionStore();
        for (int i = 0; i < 3; i++) h.Decide(D, "k", "v" + i, 10);
        Feed(h, q, 10);
        Check(Take(q, "k") == "v0" && q.ReadyFor(D, "k") == 2, "ready for the next 2 runs");
        h.Decide(D, "k", "v3", 11); h.DecideSkip(D, "k", 11); h.Decide(D, "k", "v5", 11); Feed(h, q, 11);
        Check(q.ReadyFor(D, "k") == 3, "a skip ends the row of ready runs");
        TakeOrOwn(q, "k", "mine");
        q.LoadedUnannounced();
        Check(q.Waiting(D) == 0 && Take(q, "k") == null, "#429: a load clears the host results waiting from before it");
        // the host's save sent for loading: the copy takes the host's table and pairs from there
        var h2 = new DecisionHost(); var p = new DecisionStore();
        for (int i = 0; i < 5; i++) h2.Decide(D, "k", "old" + i, 1);
        Feed(h2, p, 1);
        long e, ns; string loads; Dictionary<string, long> t; bool cut;
        Decisions.DecodeEpoch(h2.NewEpoch("1"), out e, out ns, out loads, out t, out cut);
        p.Announce(e, ns, t, cut, true, false);
        h2.Decide(D, "k", "after", 2); Feed(h2, p, 2);
        p.Loaded();
        Check(Take(p, "k") == "after" && p.Counters(D).Expired == 5, "the host's save loaded: results the save already holds go, the next run is the host's run after the save");
    }

    /// <summary>#429 again: the host's gate dropped results silently (30 a second). Now a result that waited too long for the byte budget goes as a skip.</summary>
    static void NoSilentDrop()
    {
        var h = new DecisionHost(); var q = new DecisionStore();
        for (int i = 0; i < 100; i++) h.Decide(D, "k", Scriptroll.Index(i % 2), 0);
        int sent = 0;
        for (double now = 0; h.Pending > 0 && now < 10; now += 0.5) { Feed(h, q, now, 200); sent++; }
        var hc = h.Counters(D);
        int used = 0, own = 0;
        for (int i = 0; i < 100; i++) { var a = q.Ask(D, "k", false, 0, 20); if (a.Verdict == DecisionVerdict.Use) { used++; if (a.Value != Scriptroll.Index(i % 2)) own += 1000; } else own++; }
        Check(hc.Sent == 100 && hc.Skipped > 0 && q.Counters(D).HostSkipped == hc.Skipped && used + own == 100 && used == 100 - hc.Skipped,
            "100 results over a small budget: every one is sent, " + hc.Skipped + " as skips (the joined copy rolls its own for those at once, counted); each used result is its own run's");
    }

    static void Words()
    {
        Check(TestBot.WordsAfter("ok: 20 of 20 passed; switch on; all 20 from the host", "ok:", 1) == "20", "#427/#429: \"expect-same ok:\" reads the pass count after \"ok:\"");
        Check(TestBot.WordsAfter("ok: 3 in a pit: kobold; switch on, sent 2", "ok:", 1) == "3" && TestBot.WordsAfter("ok: 3 in a pit", "ok", 1) == "3", "... and the pit count (pit scenario); \"ok\" and \"ok:\" are the same word");
        Check(TestBot.WordsAfter("ok: picks 1,0,1; switch on", "picks", 1) == "1,0,1" && TestBot.WordsAfter("ok: none", "picks", 1) == null, "other words read as before");
    }

    /// <summary>The host rolls and sends; the joined copy, a little later, runs the same branches.</summary>
    static void Agree()
    {
        var hostDice = new Random(1); var clientDice = new Random(2);
        var h = new DecisionHost(); var q = new DecisionStore();
        var w = new[] { 1, 1, 1 }; var ok = new[] { true, true, true };
        string key = Scriptroll.Key("$RandomAction$ab", Scriptroll.Pick);
        int same = 0, n = 50;
        for (int i = 0; i < n; i++)
        {
            int hostPick = Scriptroll.PickWeighted(w, ok, hostDice.Next(0, 3));
            h.Decide(D, key, Scriptroll.Index(hostPick), i); Feed(h, q, i);
            string got = Take(q, key);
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

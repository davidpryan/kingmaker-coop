using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>
/// Scripted rolls inside area effect rounds (src/Arearound.cs; thread "scriptroll", switch "scriptrolls"; blueprint scan
/// row 2): the area tag, the subjects, the round scopes, the explicit-occurrence decisions (DecisionHost.DecideAt,
/// DecisionStore.AskAt), forgetting ended areas, and a simulation of a host and joined copies whose area rounds come on
/// their own clocks over a delayed link, with units inside on one copy only and two areas of one blueprint whose rounds
/// come in another order: the old pairing by a count of runs goes wrong there, the keyed one never does. No network,
/// no game.
/// </summary>
static class ArearoundTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[arearound] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Tags(); Scopes(); Stale(); PickLog(); AskAt(); Forget(); LoadMidArea(); Rename(); Simulate(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "AREAROUND PASSED" : "AREAROUND: " + failed + " FAILED");
        return failed;
    }

    const string D = Decisions.AreaRound;
    const string Gaze = "04f6b9af9fa6fac479e655f2331b1716";   // WildGazeAreaEffect (blueprint dump)
    const string Elem = "$RandomAction$077eadbe-22d1-43bc-9a77-cf23bb25006b";

    static void Feed(DecisionHost h, DecisionStore s, double now)
    {
        long e; List<DecisionItem> got;
        foreach (var m in h.Flush(now, int.MaxValue)) { Decisions.Decode(m, out e, out got); s.Arrive(e, got); }
    }

    static void Tags()
    {
        string onUnit = Arearound.Tag(Gaze, "caster-1", true, "caster-1", 3.3, 4.4);
        Check(onUnit == Gaze + "@caster-1@u:caster-1", "an area on a unit is named by its blueprint, caster and unit, not by where it is now (" + onUnit + ")");
        Check(Arearound.Tag(Gaze, "c", true, "t", 1, 2) == Arearound.Tag(Gaze, "c", true, "t", 50, -7), "an area on a unit keeps its tag while it moves");
        string ground = Arearound.Tag(Gaze, "c", false, null, 12.345, -0.04);
        Check(ground == Gaze + "@c@p:12.3,0.0" || ground == Gaze + "@c@p:12.3,-0.0", "an area on the ground: its point, one decimal (" + ground + ")");
        Check(Arearound.Tag(Gaze, "c", false, null, 12.3, 5) == Arearound.Tag(Gaze, "c", false, null, double.Parse("12.3", System.Globalization.CultureInfo.InvariantCulture), 5.0),
            "the host's point as the area list carries it (one decimal) gives the same tag on the joined copy");
        Check(Arearound.Tag(Gaze, "", false, null, 0, 0).Contains("@none@") && Arearound.Tag(null, "c", false, null, 0, 0) == null, "no caster: 'none'; no blueprint: no tag");
        Check(Arearound.Tag(Gaze, "c", true, null, 1.04, 2) == Gaze + "@c@p:1.0,2.0", "an area on a unit whose unit cannot be named falls back to its point");
        string sub = Arearound.Subject(Scriptroll.Pick, Elem, onUnit, "unit-7");
        Check(sub == "pick|" + Elem + "@" + Arearound.Key(onUnit) + "|unit-7" && Arearound.KeyOf(sub) == Arearound.Key(onUnit), "a roll's subject: kind, element, area key, unit; the key reads back (" + sub + ")");
        Check(Arearound.KeyOf(Arearound.RoundSubject(onUnit)) == Arearound.Key(onUnit) && Arearound.KeyOf("nonsense") == null, "a round counter's key reads back; anything else has none");
        Check(Arearound.Key("x") == "aaf63f54c86021707" && Arearound.Key(onUnit) != Arearound.Key(Arearound.Tag(Gaze, "caster-2", true, "caster-2", 0, 0)) && Arearound.Key(onUnit).Length == 17,
            "the area key: a fixed 64-bit FNV-1a hash, the same on every copy; two gazers' areas differ");
        string g1 = Guid.NewGuid().ToString(), g2 = Guid.NewGuid().ToString(), g3 = Guid.NewGuid().ToString();
        string real = Arearound.Subject(Scriptroll.Pick, Elem, Arearound.Tag(Gaze, g1, true, g2, 0, 0), g3);
        Check(real != null && real.Length <= Decisions.MaxSubject && Arearound.Subject(Scriptroll.Party, "$RollPartySkillCheck$" + g1, Arearound.Tag(Gaze, g1, false, null, -1234.5, 6789.1), g3) != null,
            "PC run 2026-12-08: a Wild Gaze pick with game-sized ids (three 36-character unit ids) fits the channel (" + (real ?? "null").Length + " characters)");
        Check(Arearound.Subject(Scriptroll.Pick, Elem, onUnit, null) == null && Arearound.Subject(Scriptroll.Pick, Elem, null, "u") == null, "no unit or no area: no keyed subject (the count is used)");
        Check(Arearound.Subject(Scriptroll.Pick, new string('x', 300), onUnit, "u") == null, "a subject too long for the channel: none");
        string odd = Arearound.Subject(Scriptroll.Pick, "a|b@c", onUnit, "u|1");
        Check(odd != null && Arearound.KeyOf(odd) == Arearound.Key(onUnit), "separators inside an element or unit name do not break the tag (" + odd + ")");
        Check(Scriptroll.KeyIn("e", Scriptroll.Pick, "Varnhold") != Scriptroll.KeyIn("e", Scriptroll.Pick, "VarnholdBefore") && Scriptroll.KeyIn("e", Scriptroll.Pick, null) == Scriptroll.Key("e", Scriptroll.Pick),
            "outside areas: two scenes that share an element name count apart (Varnhold, VarnholdBefore); without a scene the old key");
    }

    static void Scopes()
    {
        var r = new RoundScopes();
        Check(r.Current(1) == null, "no round open: not inside an area round");
        r.Push("a", 3, 10); r.Push("b", 0, 10);
        Check(r.Current(10).Tag == "b" && r.Current(11) == null, "the innermost round of this frame; none in another frame");
        r.Pop();
        Check(r.Current(10).Tag == "a" && r.Current(10).Round == 3, "after the inner round ends, the outer one is current again");
        r.Push("c", 1, 12);
        Check(r.Count == 1 && r.Current(12).Tag == "c", "a round left open by an exception in an earlier frame is dropped at the next push");
        r.Pop(); r.Pop();
        Check(r.Count == 0, "popping an empty stack does nothing");
    }

    static void Stale()
    {
        var t = new RoundTags();
        t.Seen("a", 0); t.Seen("b", 0); t.Seen("c", 50);
        var live = new HashSet<string> { "b" };
        Check(t.TakeStale(live, 30).Count == 0, "nothing goes before the forget time");
        var gone = t.TakeStale(live, 70);
        Check(gone.Count == 1 && gone[0] == "a" && t.Count == 2, "an ended area without a round for 60 s goes; a live one stays however old its last round; a recent one stays");
        t.Seen("a", 80);
        Check(t.TakeStale(live, 100).Count == 0, "a tag that comes back starts its time again");
    }

    static void PickLog()
    {
        var a = new RoundPickLog(); var b = new RoundPickLog();
        a.Note("t2", 1, "u1", "0", true); a.Note("t1", 0, "u2", "1", true); a.Note("t1", 0, "u1", "0", true);
        b.Note("t1", 0, "u1", "0", true); b.Note("t1", 0, "u2", "1", false); b.Note("t2", 1, "u1", "0", true);
        int ownA, ownB, nA, nB;
        string da = a.Digest(0, 5, out ownA, out nA), db = b.Digest(0, 5, out ownB, out nB);
        Check(da == db && nA == 3 && ownA == 0 && ownB == 1, "two copies that made the same picks in another order give the same text; own rolls are counted (" + da + ")");
        Check(a.Digest(1, 1, out ownA, out nA) == "a0r1:u1=0" && nA == 1, "only the rounds asked for");
        Check(a.Digest(9, 9, out ownA, out nA) == "(none)", "no picks: (none)");
    }

    static void AskAt()
    {
        var h = new DecisionHost(); var s = new DecisionStore();
        h.DecideAt(D, "pick|e@t|u", 0, "1", 0); h.DecideAt(D, "pick|e@t|u", 1, "0", 0); h.DecideAt(D, "pick|e@t|u", 3, "1", 0);
        Check(h.Occurrences(D, "pick|e@t|u") == 0 && !h.Table().ContainsKey(Decisions.TableKey(D, "pick|e@t|u")), "a keyed result counts nothing on the host and stays out of its table");
        Feed(h, s, 0);
        var r1 = s.AskAt(D, "pick|e@t|u", 1, 1);
        Check(r1.Verdict == DecisionVerdict.Use && r1.Value == "0" && r1.Occ == 1, "the joined copy's round 1 gets the host's round 1, though it never had round 0 for this unit");
        Check(s.Counters(D).Expired == 1 && s.Waiting(D) == 1, "the host's round 0 (this unit was not inside here) is dropped as expired, not used later");
        var r2 = s.AskAt(D, "pick|e@t|u", 2, 2);
        Check(r2.Verdict == DecisionVerdict.RollOwn && r2.Occ == 2, "a round the host had no result for: this copy rolls its own");
        s.Own(D, "pick|e@t|u", 2, "1");
        var r3 = s.AskAt(D, "pick|e@t|u", 3, 3);
        Check(r3.Verdict == DecisionVerdict.Use && r3.Value == "1", "round 3 still gets the host's round 3: the own roll shifted nothing");
        h.DecideAt(D, "pick|e@t|u", 2, "0", 4); Feed(h, s, 4);
        Check(s.Counters(D).LateDiffers == 1 && s.Waiting(D) == 0, "the host's round 2, late, is compared with this copy's own and dropped");
        s.AskAt(D, "pick|e@t|v", 9, 5);
        for (int i = 0; i < 3; i++) { h.DecideAt(D, "pick|e@t|v", 5 + i, "x", 6); }
        var store2 = new DecisionStore { DriftThreshold = 2 };
        for (int i = 0; i < 4; i++) { var a = store2.AskAt(D, "k", i, 0); store2.Own(D, "k", a.Occ, "mine"); }
        var h2 = new DecisionHost();
        for (int i = 0; i < 4; i++) h2.DecideAt(D, "k", i, "theirs", 1);
        Feed(h2, store2, 1);
        Check(store2.Counters(D).Rebased == 0 && store2.Counters(D).LateDiffers == 4 && store2.Next(D, "k") == 4, "the drift rule never rebases a keyed subject (its occurrence is not a count)");
        h.DecideAt(D, "pick|e@t|u", -1, "1", 7);
        Check(h.Pending == 3, "a negative occurrence is not sent");
    }

    static void Forget()
    {
        var h = new DecisionHost(); var s = new DecisionStore();
        string t1 = Arearound.Tag(Gaze, "c1", true, "c1", 0, 0), t2 = Arearound.Tag(Gaze, "c2", true, "c2", 0, 0);
        for (int i = 0; i < 3; i++) { h.Count(D, Arearound.RoundSubject(t1)); h.Count(D, Arearound.RoundSubject(t2)); }
        h.Count(Decisions.Script, "pick|other");
        h.DecideAt(D, Arearound.Subject(Scriptroll.Pick, Elem, t1, "u"), 5, "1", 0);
        Feed(h, s, 0);
        s.Pass(D, Arearound.RoundSubject(t1));
        int nh = h.ForgetSubjects(D, x => Arearound.KeyOf(x) == Arearound.Key(t1));
        int ns = s.ForgetSubjects(D, x => Arearound.KeyOf(x) == Arearound.Key(t1));
        Check(nh == 1 && !h.Table().ContainsKey(Decisions.TableKey(D, Arearound.RoundSubject(t1))) && h.Occurrences(D, Arearound.RoundSubject(t2)) == 3 && h.Occurrences(Decisions.Script, "pick|other") == 1,
            "the host forgets an ended area's round count only (other areas and other domains keep theirs)");
        Check(ns == 2 && s.Waiting(D) == 0 && s.Counters(D).Expired == 1 && s.Next(D, Arearound.RoundSubject(t1)) == 0, "the joined copy forgets its count and the results waiting for that area (counted as expired)");
    }

    /// <summary>A joined copy that loads the host's save while an area lives takes the area's round count from the table.</summary>
    static void LoadMidArea()
    {
        var h = new DecisionHost(); var s = new DecisionStore();
        long e, ns; string loads; Dictionary<string, long> t; bool cut;
        Decisions.DecodeEpoch(h.EpochMessage(""), out e, out ns, out loads, out t, out cut);
        s.Announce(e, ns, t, cut, true, true); s.Loaded();
        string tag = Arearound.Tag(Gaze, "c", true, "c", 0, 0), rs = Arearound.RoundSubject(tag);
        for (int i = 0; i < 7; i++) h.Count(D, rs);
        Decisions.DecodeEpoch(h.NewEpoch("1"), out e, out ns, out loads, out t, out cut);
        s.Announce(e, ns, t, cut, true, false);
        long hostRound = h.Count(D, rs);
        string sub = Arearound.Subject(Scriptroll.Pick, Elem, tag, "u");
        h.DecideAt(D, sub, hostRound, "1", 1); Feed(h, s, 1);
        s.Loaded();
        long here = s.Next(D, rs); s.Pass(D, rs);
        var a = s.AskAt(D, sub, here, 2);
        Check(hostRound == 7 && here == 7 && a.Verdict == DecisionVerdict.Use && a.Value == "1", "after loading the host's save the area's next round here is the host's round 7, and its pick is the host's");
    }

    /// <summary>
    /// Review M6: on a joined copy the area's tag changes during its life (round 0 runs before "areafollow" pairs it with
    /// the host's area, so it is named by its own point; the pairing can also be dropped and made again). Counting
    /// rounds by the tag restarted the count under the new name: every later pick took the host's previous round.
    /// Counted per local area, every round after the pairing takes the host's pick for that round. Also after loading
    /// the host's save mid-area, when the first round after the load runs before the pairing.
    /// </summary>
    static void Rename()
    {
        string hostTag = Arearound.Tag(Gaze, "c", false, null, 10, 20), ownTag = Arearound.Tag(Gaze, "c", false, null, 10.4, 19.8);
        const int Rounds = 8;
        foreach (bool perArea in new[] { false, true })
        {
            var h = new DecisionHost(); var s = new DecisionStore(); var counts = new AreaRoundCounter();
            for (int r = 0; r < Rounds; r++)
            {
                long hr = h.Count(D, Arearound.RoundSubject(hostTag));
                h.DecideAt(D, Arearound.Subject(Scriptroll.Pick, Elem, hostTag, "u"), hr, "v" + r, r);
            }
            Feed(h, s, Rounds);
            int right = 0, wrong = 0;
            for (int r = 0; r < Rounds; r++)
            {
                string tag = r == 0 || r == 4 ? ownTag : hostTag;   // round 0 before the pairing; round 4 after the host's list went old
                string rs = Arearound.RoundSubject(tag);
                long here = perArea ? counts.Begin("local-area-1", tag, s.Next(D, rs)) : s.Next(D, rs);
                s.Pass(D, rs);
                var a = s.AskAt(D, Arearound.Subject(Scriptroll.Pick, Elem, tag, "u"), here, Rounds + r);
                if (a.Verdict != DecisionVerdict.Use) continue;
                if (a.Value == "v" + r) right++; else wrong++;
            }
            if (!perArea) Check(wrong > 0, "the bug: counted by the tag, a renamed area takes the host's pick of another round (" + wrong + " wrong)");
            else Check(right == Rounds - 2 && wrong == 0, "counted per local area: every round under the host's tag takes the host's pick for that round (right " + right + ", wrong " + wrong + ")");
        }
        // after loading the host's save mid-area: the host's table says 7 rounds; the first round here runs before the pairing
        {
            var h = new DecisionHost(); var s = new DecisionStore(); var counts = new AreaRoundCounter();
            long e, ns; string loads; Dictionary<string, long> t; bool cut;
            Decisions.DecodeEpoch(h.EpochMessage(""), out e, out ns, out loads, out t, out cut);
            s.Announce(e, ns, t, cut, true, true); s.Loaded();
            string rs = Arearound.RoundSubject(hostTag);
            for (int i = 0; i < 7; i++) h.Count(D, rs);
            Decisions.DecodeEpoch(h.NewEpoch("1"), out e, out ns, out loads, out t, out cut);
            s.Announce(e, ns, t, cut, true, false);
            for (int r = 7; r < 10; r++) { long hr = h.Count(D, rs); h.DecideAt(D, Arearound.Subject(Scriptroll.Pick, Elem, hostTag, "u"), hr, "v" + r, 1); }
            Feed(h, s, 1);
            s.Loaded();
            long first = counts.Begin("area-x", ownTag, s.Next(D, Arearound.RoundSubject(ownTag))); s.Pass(D, Arearound.RoundSubject(ownTag));
            long second = counts.Begin("area-x", hostTag, s.Next(D, rs)); s.Pass(D, rs);
            var a = s.AskAt(D, Arearound.Subject(Scriptroll.Pick, Elem, hostTag, "u"), second, 2);
            long third = counts.Begin("area-x", hostTag, s.Next(D, rs));
            Check(first == 0 && second == 8 && third == 9 && a.Verdict == DecisionVerdict.Use && a.Value == "v8",
                "after a load, a first round before the pairing: once paired, the count takes the host's table (7) plus the rounds run here (" + first + ", " + second + ", " + third + ")");
        }
        var c = new AreaRoundCounter();
        c.Begin("a", "t", 0); c.Begin("b", "t2", 3);
        c.Retain(new HashSet<string> { "b" });
        Check(c.Count == 1 && c.Next("a") == -1 && c.Next("b") == 4, "areas no longer live here are forgotten; a live one keeps its count");
        c.Clear(); Check(c.Count == 0 && c.Begin("b", "t2", 5) == 5, "after a load the count is seeded again from the store");
    }

    // ------------------------------------------------------------------------------------------------------------------
    // Simulation: one host and joined copies. Each copy has the same areas, each with its own round clock (a start time
    // and 6 s rounds) that differs per copy; units are inside an area per round, and on a joined copy some (area, round,
    // unit) are missing or extra ("walked in or out on one copy only"). The host picks at random per unit and round and
    // sends; the link delivers each result after a delay (lag with jitter). Two pairings are compared on the same events:
    // the old one (element name + count of runs, DecisionStore.Ask) and the keyed one (area + unit + round, AskAt).
    // A pairing is wrong when a joined copy uses a host value made for another (area, unit, round).

    sealed class Ev { public double At; public string Tag; public long Round; public string Unit; }

    static List<Ev> Rounds(Dictionary<string, double> starts, Dictionary<string, List<string>> units, int rounds, Func<string, long, string, bool> keep)
    {
        var list = new List<Ev>();
        foreach (var kv in starts)
            for (long r = 0; r < rounds; r++)
                foreach (string u in units[kv.Key])
                    if (keep(kv.Key, r, u)) list.Add(new Ev { At = kv.Value + 6 * r, Tag = kv.Key, Round = r, Unit = u });
        // in one round the units go in list order; areas whose rounds fall in the same instant keep the order given
        return list.OrderBy(x => x.At).ThenBy(x => x.Tag, StringComparer.Ordinal).ToList();
    }

    sealed class Outcome { public int Used, Wrong, Own; }

    static Outcome RunOne(int seed, bool keyed, int players, out string note)
    {
        var rnd = new Random(seed);
        string a1 = Arearound.Tag(Gaze, "gazer-1", true, "gazer-1", 0, 0), a2 = Arearound.Tag(Gaze, "gazer-2", true, "gazer-2", 0, 0);
        var units = new Dictionary<string, List<string>> { { a1, new List<string> { "u1", "u2" } }, { a2, new List<string> { "u2", "u3", "u4" } } };
        const int rounds = 20;
        // The host: gazer-1's area first, gazer-2's 2 s later.
        var hostStarts = new Dictionary<string, double> { { a1, 0 }, { a2, 2 } };
        var hostEvents = Rounds(hostStarts, units, rounds, (t, r, u) => true);
        var host = new DecisionHost();
        var truth = new Dictionary<string, string>();   // (tag, round, unit) -> the host's pick
        var sent = new List<KeyValuePair<double, List<DecisionItem>>>();
        foreach (var ev in hostEvents)
        {
            string v = rnd.Next(2).ToString(System.Globalization.CultureInfo.InvariantCulture);
            truth[ev.Tag + "#" + ev.Round + "#" + ev.Unit] = v;
            if (keyed) host.DecideAt(D, Arearound.Subject(Scriptroll.Pick, Elem, ev.Tag, ev.Unit), ev.Round, v, ev.At);
            else host.Decide(Decisions.Script, Scriptroll.Key(Elem, Scriptroll.Pick), v, ev.At);
            long e; List<DecisionItem> got; var batch = new List<DecisionItem>();
            foreach (var m in host.Flush(ev.At, int.MaxValue)) { Decisions.Decode(m, out e, out got); batch.AddRange(got); }
            sent.Add(new KeyValuePair<double, List<DecisionItem>>(ev.At, batch));
        }
        var total = new Outcome();
        var notes = new List<string>();
        for (int p = 0; p < players - 1; p++)
        {
            // Each joined copy: its areas start later, in the other order (gazer-2's first), and with lag; some units are
            // inside on this copy only or missing here for a round.
            double lag = 0.15 + 0.1 * p, jitter = 0.08;
            var starts = new Dictionary<string, double> { { a2, 2.4 + p * 0.3 }, { a1, 3.1 + p * 0.2 } };
            var extra = new HashSet<string>(); var missing = new HashSet<string>();
            for (int i = 0; i < 4; i++) missing.Add(a2 + "#" + rnd.Next(rounds) + "#u3");
            for (int i = 0; i < 3; i++) extra.Add(a1 + "#" + rnd.Next(rounds) + "#u4");
            var myUnits = new Dictionary<string, List<string>> { { a1, new List<string> { "u1", "u2", "u4" } }, { a2, units[a2] } };
            var events = Rounds(starts, myUnits, rounds, (t, r, u) =>
            {
                string k = t + "#" + r + "#" + u;
                if (missing.Contains(k)) return false;
                if (t == a1 && u == "u4") return extra.Contains(k);
                return true;
            });
            var arrive = new List<KeyValuePair<double, List<DecisionItem>>>();
            double last = 0;
            foreach (var kv in sent) { last = Math.Max(last, kv.Key + lag + rnd.NextDouble() * jitter); arrive.Add(new KeyValuePair<double, List<DecisionItem>>(last, kv.Value)); }   // in order
            var store = new DecisionStore();
            int next = 0;
            var o = new Outcome();
            foreach (var ev in events)
            {
                while (next < arrive.Count && arrive[next].Key <= ev.At) { store.Arrive(0, arrive[next].Value); next++; }
                DecisionAnswer ans = keyed
                    ? store.AskAt(D, Arearound.Subject(Scriptroll.Pick, Elem, ev.Tag, ev.Unit), ev.Round, ev.At)
                    : store.Ask(Decisions.Script, Scriptroll.Key(Elem, Scriptroll.Pick), false, 0, ev.At);
                if (ans.Verdict != DecisionVerdict.Use) { o.Own++; continue; }
                o.Used++;
                // Which host event the value was made for. Keyed: the subject and occurrence name it; the value must be
                // the host's for (tag, round, unit). Counted: the occurrence is the host's ans.Occ-th run of the element.
                // A value that happens to be equal still counts as wrong when it was made for another event.
                Ev from = keyed ? ev : (ans.Occ < hostEvents.Count ? hostEvents[(int)ans.Occ] : null);
                string want;
                bool right = from != null && from.Tag == ev.Tag && from.Round == ev.Round && from.Unit == ev.Unit
                    && truth.TryGetValue(ev.Tag + "#" + ev.Round + "#" + ev.Unit, out want) && want == ans.Value;
                if (!right) o.Wrong++;
            }
            while (next < arrive.Count) { store.Arrive(0, arrive[next].Value); next++; }
            notes.Add("copy " + (p + 2) + ": used " + o.Used + ", wrong " + o.Wrong + ", own " + o.Own + ", lateDiffers " + store.Counters(keyed ? D : Decisions.Script).LateDiffers);
            total.Used += o.Used; total.Wrong += o.Wrong; total.Own += o.Own;
        }
        note = string.Join("; ", notes.ToArray());
        return total;
    }

    static void Simulate()
    {
        string n1, n2;
        var old = RunOne(5, false, 2, out n1);
        var now = RunOne(5, true, 2, out n2);
        Check(old.Wrong > old.Used / 4, "the old pairing (element name + count of runs) uses the host's pick of another area, unit or round when rounds interleave differently and a unit is inside on one copy only (" + n1 + ")");
        Check(now.Wrong == 0 && now.Used > 0, "keyed by area, unit and round: never a pick of another event (" + n2 + ")");
        Check(now.Used >= (now.Used + now.Own) * 3 / 4, "with 150-250 ms lag and the joined copy's rounds later than the host's, most picks are the host's (" + n2 + ")");
        int wrong = 0, used = 0, runs = 0;
        string last = "";
        for (int seed = 1; seed <= 40; seed++)
        {
            string note;
            var r = RunOne(seed, true, 4, out note);
            wrong += r.Wrong; used += r.Used; runs++; last = note;
        }
        Check(wrong == 0 && used > 0, "four players (three joined copies with their own lag, clocks and units), 40 seeds: no pick paired with another event (used " + used + "; last: " + last + ")");
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>
/// src/Dialogfix.cs (switch "dialogfix", owner's answer 2026-12-15): a dialog history that keeps differing is set to the
/// host's. Rules first, then a host and three joined players on the in-memory hub, each copy with its own history, the
/// state check's info.dialog.* keys made from it as GameBridge.Dialoghist.cs makes them, and the ask and answer played as
/// GameBridge.Dialogfix.cs plays them.
/// </summary>
static class DialogfixTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[dialogfix] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        Rules();
        HostAnswer();
        Table();
        return failed;
    }

    const string CuesNote = "info.dialog.cues: host=3#aa here=2#bb";

    static void Rules()
    {
        List<string> add, remove;
        Dialogfix.Diff(new[] { "a", "b", "c" }, new[] { "b", "d" }, out add, out remove);
        Check(add.SequenceEqual(new[] { "a", "c" }) && remove.SequenceEqual(new[] { "d" }), "diff: the host's missing entries are added, entries the host has not are removed");
        Dialogfix.Diff(new[] { "q=Passed" }, new[] { "q=Failed" }, out add, out remove);
        Check(add.SequenceEqual(new[] { "q=Passed" }) && remove.SequenceEqual(new[] { "q=Failed" }), "diff: a check with another result is replaced");
        Check(Dialogfix.Split(Dialogfix.Join(new[] { "x", "", "y" })).SequenceEqual(new[] { "x", "y" }) && Dialogfix.Split("").Count == 0, "join and split");
        var ce = Dialogfix.CheckEntry("g=Passed");
        Check(ce.Key == "g" && ce.Value == "Passed" && Dialogfix.CheckEntry("g").Value == null, "a check entry is guid=result");

        var f = new Dialogfix();
        Check(f.AfterCheck(CuesNote, false, 0, "2") == null, "one check noting it: not yet (a passing value)");
        var ask = f.AfterCheck(CuesNote, false, 5, "2");
        Check(ask != null && ask["parts"] == "cues" && f.Waiting != "", "two checks in a row: the part is asked for");
        Check(f.AfterCheck(CuesNote, false, 10, "2") == null, "one ask at a time");
        var none = f.OnList(new Dictionary<string, string> { { "id", "other" }, { "p.cues", "a" } }, p => new string[0], false);
        Check(none == null && f.Dropped == 1 && f.Waiting != "", "an answer to another ask is dropped");
        var c = f.OnList(new Dictionary<string, string> { { "id", ask["id"] }, { "parts", "cues" }, { "p.cues", "a,b,c" } }, p => p == "cues" ? new[] { "b", "z" } : new string[0], false);
        Check(c != null && c.Add["cues"].SequenceEqual(new[] { "a", "c" }) && c.Remove["cues"].SequenceEqual(new[] { "z" }) && f.Waiting == "", "the answer gives what to change");
        Check(f.AfterCheck(CuesNote, false, 15, "2") == null, "not again before " + Dialogfix.RetrySeconds + " s");
        Check(f.AfterCheck(CuesNote, false, 26, "2") != null, "still differing after that: asked again (try 2)");

        // busy here: not asked; host busy: the try is given back
        var g = new Dialogfix();
        g.AfterCheck(CuesNote, true, 0, "2");
        Check(g.AfterCheck(CuesNote, true, 5, "2") == null, "a conversation going on here: not asked");
        var a2 = g.AfterCheck(CuesNote, false, 10, "2");
        Check(a2 != null, "the conversation over: asked");
        Check(g.OnList(new Dictionary<string, string> { { "id", a2["id"] }, { "parts", "cues" }, { "busy", "1" } }, p => new string[0], false) == null && g.Busy == 1, "the host busy: nothing changed");
        Check(g.OnList(new Dictionary<string, string> { { "id", a2["id"] }, { "p.cues", "a" } }, p => new string[0], false) == null, "the ask is over once answered");

        // given up after MaxTries, again once the difference changes
        var h = new Dialogfix();
        double t = 0;
        int asks = 0;
        for (int i = 0; i < 40; i++, t += 5)
        {
            var q = h.AfterCheck(CuesNote, false, t, "2");
            if (q != null) { asks++; h.OnList(new Dictionary<string, string> { { "id", q["id"] }, { "p.cues", "a" } }, p => new string[0], false); }
        }
        Check(asks == Dialogfix.MaxTries && h.GaveUp == 1 && h.TakeSaid().Count(l => l.Contains("not asking again")) == 1, "a correction that never takes: " + Dialogfix.MaxTries + " asks, then given up once (" + asks + ")");
        Check(h.AfterCheck("info.dialog.cues: host=4#cc here=2#bb", false, t, "2") != null || h.AfterCheck("info.dialog.cues: host=4#cc here=2#bb", false, t + 5, "2") != null, "the host's value moved on: tried again");
        var k = new Dialogfix();
        k.AfterCheck("info.dialog.cues: host=(none) here=2#bb", false, 0, "2");
        Check(k.AfterCheck("info.dialog.cues: host=(none) here=2#bb", false, 5, "2") == null, "the host does not compare it (switch off there): nothing asked");
        var m = new Dialogfix();
        m.AfterCheck(CuesNote, false, 0, "2");
        m.AfterCheck(CuesNote, false, 5, "2");
        Check(m.AfterCheck(CuesNote, false, 30, "2") != null && m.TakeSaid().Any(l => l.Contains("did not answer")), "an ask nobody answers is given up after " + Dialogfix.RetrySeconds + " s and made again");
    }

    static void HostAnswer()
    {
        var lists = new Dictionary<string, string[]> { { "cues", new[] { "c1", "c2" } }, { "checks", new[] { "a1=Passed" } } };
        Func<string, IEnumerable<string>> list = p => lists.ContainsKey(p) ? lists[p] : new string[0];
        var v = Dialogfix.Answer(new Dictionary<string, string> { { "id", "2-1" }, { "parts", "cues,checks,bogus" } }, false, list);
        Check(v["id"] == "2-1" && v["p.cues"] == "c1,c2" && v["p.checks"] == "a1=Passed" && !v.ContainsKey("p.bogus"), "the host answers the parts asked for, unknown ones left out");
        var b = Dialogfix.Answer(new Dictionary<string, string> { { "id", "2-2" }, { "parts", "cues" } }, true, list);
        Check(b.ContainsKey("busy") && !b.ContainsKey("p.cues"), "a host in a conversation answers busy");
        var big = Dialogfix.Answer(new Dictionary<string, string> { { "id", "2-3" }, { "parts", "cues" } }, false, p => Enumerable.Range(0, 30000).Select(i => Guid.NewGuid().ToString("N")));
        Check(big.ContainsKey("toolarge") && !big.ContainsKey("p.cues"), "a list over the limit is not sent");
    }

    // ---- a table of four on the hub
    static void Table()
    {
        var hg = new HistGame("df-host");
        var host = new Session(hg) { ReadySaveMinutes = 0, AutoSendSaves = false, AutoLoadSaves = false };
        hg.S = host;
        var hub = new PartyHub();
        host.StartHost(hub, "H", "hosting");
        var all = new List<Session> { host };
        var gs = new List<HistGame>();
        var cs = new List<Session>();
        for (int i = 0; i < 3; i++)
        {
            var g = new HistGame("df-c" + i);
            var s = new Session(g) { AutoLoadSaves = false };
            g.S = s;
            s.Join(hub.Connect(), "P" + (i + 2), "joining");
            all.Add(s); cs.Add(s); gs.Add(g);
        }
        double now = 0;
        Action<double> step = sec => { for (double e = 0; e < sec; e += 0.05) { now += 0.05; foreach (Session s in all) s.Update(0.05f); foreach (HistGame g in gs) g.Tick(now); } };
        for (double e = 0; e < 20 && !cs.All(s => s.Welcomed); e += 0.25) step(0.25);
        step(6);
        Check(cs.All(s => s.Welcomed) && gs.All(g => g.Same(hg)), "host and three joined players, the same history");

        // P2 missed a conversation: cues, answers, the conversation and a check are missing there. P4 has a cue the host never showed.
        foreach (var kv in new[] { "cues:Cue_A", "cues:Cue_B", "answers:Ans_A", "dialogs:Dlg_A", "checks:Ans_A=Passed" }) hg.Add(kv);
        gs[1].Add("cues:Cue_A"); gs[1].Add("cues:Cue_B"); gs[1].Add("answers:Ans_A"); gs[1].Add("dialogs:Dlg_A"); gs[1].Add("checks:Ans_A=Passed");
        gs[2].Add("cues:Cue_A"); gs[2].Add("cues:Cue_B"); gs[2].Add("answers:Ans_A"); gs[2].Add("dialogs:Dlg_A"); gs[2].Add("checks:Ans_A=Failed"); gs[2].Add("cues:Cue_Stray");
        // P3 is in a conversation for now: it waits
        gs[1].Busy = true;
        gs[1].Remove("cues:Cue_B");
        step(30);
        Check(gs[0].Same(hg), "P2's missing history is now the host's (" + gs[0].Fix.Added + " added)");
        Check(gs[2].Same(hg) && gs[2].Fix.Removed >= 2, "P4's stray cue and its other check result are gone, the host's put in (" + gs[2].Fix.Added + " added, " + gs[2].Fix.Removed + " removed)");
        Check(!gs[1].Same(hg) && gs[1].Fix.Asked == 0, "P3, in a conversation, has not asked yet");
        gs[1].Busy = false;
        step(30);
        Check(gs[1].Same(hg) && gs[1].Fix.Asked >= 1, "P3's conversation over: its history too is the host's");
        Check(hg.Answered >= 3 && hg.AnsweredTo.Distinct().Count() == 3, "the host answered each player alone (" + string.Join(",", hg.AnsweredTo.Select(x => x.ToString()).ToArray()) + ")");
        step(15);
        Check(cs.All(s => !Dialoghist.Noted(s.LastStateNotes)), "the state checks note no dialog key any more");
        int asked = gs.Sum(g => g.Fix.Asked);
        step(60);
        Check(gs.Sum(g => g.Fix.Asked) == asked, "in step: no more asks");

        // The host in a conversation answers busy; the copy asks again afterwards.
        hg.Busy = true;
        hg.Add("cues:Cue_C");
        step(25);
        Check(!gs[0].Same(hg) && gs.Sum(g => g.Fix.Busy) >= 1, "the host's own conversation going on: busy, nothing changed yet");
        hg.Busy = false;
        step(45);
        Check(gs.All(g => g.Same(hg)), "the host's conversation over: every copy has its history");
        foreach (Session s in all) s.Stop();
    }
}

/// <summary>A copy with a dialog history (four lists of entries) and the dialogfix part's game side, as GameBridge plays it.</summary>
class HistGame : RecoverFakeGame, IGame {
    public HistGame(string n) : base(n) { }
    public Session S;
    public bool Busy;
    public readonly Dialogfix Fix = new Dialogfix();
    public int Answered; public readonly List<int> AnsweredTo = new List<int>();
    readonly Dictionary<string, HashSet<string>> _h = Dialoghist.Parts.ToDictionary(p => p, p => new HashSet<string>(StringComparer.Ordinal));
    int _seen = -1;

    public void Add(string partEntry) { int c = partEntry.IndexOf(':'); _h[partEntry.Substring(0, c)].Add(partEntry.Substring(c + 1)); }
    public void Remove(string partEntry) { int c = partEntry.IndexOf(':'); _h[partEntry.Substring(0, c)].Remove(partEntry.Substring(c + 1)); }
    IEnumerable<string> Entries(string part) { return _h.ContainsKey(part) ? _h[part].ToList() : new List<string>(); }
    public bool Same(HistGame o) { return Dialoghist.Parts.All(p => _h[p].SetEquals(o._h[p])); }

    public override Dictionary<string, string> GetDigest()
    {
        var d = base.GetDigest();
        foreach (string p in Dialoghist.Parts) d[Dialoghist.KeyOf(p)] = Dialoghist.Fold(_h[p]);
        return d;
    }

    public void Tick(double now)
    {
        if (S.Mode != SessionMode.Client || S.StateChecksDone == _seen) return;
        _seen = S.StateChecksDone;
        var ask = Fix.AfterCheck(S.LastStateNotes, Busy, now, S.LocalId.ToString());
        if (ask != null) S.SendGame(Dialogfix.AskTopic, ask);
    }

    void IGame.OnGameMessage(string topic, Dictionary<string, string> v, int from)
    {
        if (topic == Dialogfix.AskTopic && S.Mode == SessionMode.Host)
        {
            Answered++; AnsweredTo.Add(from);
            S.SendGameBulk(Dialogfix.ListTopic, Dialogfix.Answer(v, Busy, Entries), from);
            return;
        }
        if (topic == Dialogfix.ListTopic && S.Mode == SessionMode.Client)
        {
            var c = Fix.OnList(v, Entries, Busy);
            if (c == null) return;
            int added = 0, removed = 0;
            foreach (var kv in c.Remove) foreach (string e in kv.Value) if (_h[kv.Key].Remove(e)) removed++;
            foreach (var kv in c.Add) foreach (string e in kv.Value) if (_h[kv.Key].Add(e)) added++;
            Fix.Applied(c, added, removed, 0);
            return;
        }
        OnGameMessage(topic, v, from);
    }
}

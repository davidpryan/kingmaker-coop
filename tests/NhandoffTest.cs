// Save hand-over with a host and three joined players (sync review 2026-12-10, docs/progress/2026-12-10-sync-review-nplayer.md).
// Game-free: real Sessions on RecoverFakeGame over PartyHub (in memory).
//   gone while saving   a newcomer leaves while the host writes the save made for them: the three in step load nothing
//                       (before: an empty recipient list meant "everyone")
//   fallback keeps ask  a player's own resync ask is not forgotten when a newcomer gets an existing save during a
//                       conversation: their fresh save follows once the host can save
//   busy at save end    a whole save still being sent when the hand-over save is written: the fresh save waits for it
//                       and then goes, instead of being dropped ("still sending the previous save")
//   fresh join counts  a player who joins in the host's area (no save) counts host decisions on from the host's table,
//                       so the host's zone and trigger results pair with this copy's events (before: from 0, never paired)
//   ready too early     a copy that arrives in the game by itself while the host's save is still coming to it is not
//                       taken as having loaded that save
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class NhandoffTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[nhandoff] " + what); if (!ok) { failed++; if (Last != null) foreach (string l in Last.HG.Logs.Skip(Math.Max(0, Last.HG.Logs.Count - 25))) Console.WriteLine("info [nhandoff]   host: " + l); } }
    static Rig Last;

    sealed class P { public string Name; public RecoverFakeGame G; public Session S; public PartyHubEnd End; }

    sealed class Rig
    {
        public readonly RecoverFakeGame HG = new RecoverFakeGame("nh-host");
        public readonly Session H;
        public readonly PartyHub Hub = new PartyHub();
        public readonly List<P> Players = new List<P>();
        public Rig()
        {
            HG.Digest["area"] = "Oleg";
            H = new Session(HG) { ReadySaveMinutes = 0, MaxPlayers = 4 };   // three players and a newcomer
            H.StartHost(Hub, "Host", "hosting");
            Last = this;
        }
        public P Join(string name, bool atMenu = false)
        {
            var p = new P { Name = name, G = new RecoverFakeGame("nh-" + name) };
            p.G.Digest["area"] = "Oleg";
            if (atMenu) { p.G.InGame = false; RecoverFakeGame g = p.G; g.OnLoad = () => g.InGame = true; }
            p.S = new Session(p.G) { PlayerKey = "key-" + name, RejoinHoldSeconds = 0 };
            P me = p;
            Func<ITransport> connect = () => { me.End = Hub.Connect(); return me.End; };
            p.S.Join(connect(), name, "joining", connect, "mem:" + name);
            Players.Add(p);
            return p;
        }
        public IEnumerable<Session> All { get { return new[] { H }.Concat(Players.Select(p => p.S)); } }
        public void Step(double seconds) { for (double e = 0; e < seconds; e += 0.05) foreach (Session s in All.ToList()) s.Update(0.05f); }
        public bool Until(Func<bool> done, double seconds) { for (double e = 0; e < seconds && !done(); e += 0.05) Step(0.05); return done(); }
        public void Stop() { foreach (Session s in All) s.Stop(); }
    }

    static Rig Three(out P a, out P b, out P c)
    {
        var r = new Rig();
        a = r.Join("Ann"); b = r.Join("Bo"); c = r.Join("Cy");
        r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(2);
        r.H.Assign("u-amiri", a.S.LocalId); r.H.Assign("u-linzi", b.S.LocalId); r.H.Assign("u-main", c.S.LocalId);
        r.Step(2);
        return r;
    }

    public static int Run()
    {
        failed = 0;
        try { GoneWhileSaving(); FallbackKeepsAsk(); BusyAtSaveEnd(); ReadyTooEarly(); FreshJoinCounts(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "NHANDOFF PASSED" : "NHANDOFF " + failed + " FAILED");
        return failed;
    }

    static void GoneWhileSaving()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        int la = a.G.Loads, lb = b.G.Loads, lc = c.G.Loads, saves = r.HG.SavesStarted;
        r.HG.OnBeginSave = () => r.HG.SaveInProgress = true;   // the save takes a while to write
        P d = r.Join("Di", true);
        bool started = r.Until(() => r.HG.SavesStarted > saves, 15);
        Check(started && d.S.Welcomed, "gone while saving: the host starts a save for the newcomer from the menu (" + r.H.SaveNotice + ")");
        d.End.Disconnect(0); r.Step(0.3); d.S.StopRejoining();
        r.Step(1);
        r.HG.OnBeginSave = null; r.HG.SaveInProgress = false;   // written
        r.Step(10);
        Check(r.H.Players.Count == 4, "gone while saving: Di is gone, the three stay (" + r.H.Players.Count + " players)");
        Check(a.G.Loads == la && b.G.Loads == lb && c.G.Loads == lc,
            "gone while saving: the save made for Di goes to nobody; the three in step load nothing (loads " + (a.G.Loads - la) + "/" + (b.G.Loads - lb) + "/" + (c.G.Loads - lc) + "; mutation twin handoff_gone_to_all)");
        Check(!r.H.HandoffPending, "gone while saving: nothing is left owed (" + r.H.SaveNotice + ")");
        r.Stop();
    }

    static void FallbackKeepsAsk()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        r.HG.BeginSave();   // a co-op save made earlier this session: the fallback for a newcomer
        r.HG.CanSave = false; r.HG.StoryBusy = true;   // a conversation: the game will not save
        int la = a.G.Loads, lb = b.G.Loads, lc = c.G.Loads;
        b.S.SendResync();   // Bo's story differs: an ordinary (not urgent) ask
        r.Step(1);
        P d = r.Join("Di", true);
        bool fell = r.Until(() => d.G.Loads > 0, 30); r.Step(1);
        Check(fell && b.G.Loads == lb, "fallback: the newcomer gets an existing save during the conversation; Bo is not sent that one (" + d.G.Loads + ", " + (b.G.Loads - lb) + ")");
        r.HG.CanSave = true; r.HG.StoryBusy = false;   // the conversation ends
        bool bo = r.Until(() => b.G.Loads > lb, 20); r.Step(3);
        Check(bo, "fallback: Bo's own ask is still owed, and a fresh save reaches him once the host can save (mutation twin fallback_drops_askers; " + r.H.SaveNotice + ")");
        Check(a.G.Loads == la && c.G.Loads == lc, "fallback: Ann and Cy, in step, load nothing (" + (a.G.Loads - la) + "/" + (c.G.Loads - lc) + ")");
        r.Stop();
    }

    static void BusyAtSaveEnd()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        r.HG.NextSave = new byte[1536 * 1024 + 17];   // six pieces: several frames on the way
        new Random(5).NextBytes(r.HG.NextSave);
        int saves = r.HG.SavesStarted;
        r.HG.OnBeginSave = () => r.HG.SaveInProgress = true;
        P d = r.Join("Di", true);
        bool started = r.Until(() => r.HG.SavesStarted > saves, 15);
        r.H.SendLatestSaveToForTest(new[] { b.S.LocalId });   // a whole save for Bo starts while the host writes Di's (as a parts resend did)
        r.Step(0.1);
        r.HG.OnBeginSave = null; r.HG.SaveInProgress = false;   // written while Bo's is still on its way
        bool di = r.Until(() => d.G.Loads > 0, 30); r.Step(2);
        Check(started && di, "busy at save end: the save made for Di still reaches Di after the one still going to Bo (mutation twin handoff_drop_when_busy; " + r.H.SaveNotice + ")");
        r.Step(10);
        Check(!r.H.HandoffPending, "busy at save end: nothing is left owed (" + r.H.SaveNotice + ")");
        r.Stop();
    }

    static void ReadyTooEarly()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        string path = Path.Combine(r.HG.SaveFolder, "Big.zks");
        var big = new byte[1536 * 1024 + 3]; new Random(9).NextBytes(big);
        File.WriteAllBytes(path, big); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(60));
        int lb = b.G.Loads, logs = r.HG.Logs.Count;
        r.H.SendLatestSaveToForTest(new[] { b.S.LocalId });
        r.Step(0.05);
        // Bo's copy changes area by itself (a follow) and arrives while the save is still coming
        b.G.InGame = false; r.Step(0.1); b.G.InGame = true;
        int arrivedAt = -1, loadedAt = -1;
        for (int i = 0; i < 600 && (arrivedAt < 0 || loadedAt < 0); i++)
        {
            r.Step(0.05);
            if (loadedAt < 0 && b.G.Loads > lb) loadedAt = i;
            if (arrivedAt < 0 && r.HG.Logs.Skip(logs).Any(l => l.StartsWith("Bo is back in the game after loading"))) arrivedAt = i;
        }
        if (loadedAt < 0) foreach (string l in b.G.Logs.Skip(Math.Max(0, b.G.Logs.Count - 25))) Console.WriteLine("info [nhandoff]   bo: " + l);
        Check(loadedAt >= 0 && arrivedAt >= loadedAt, "ready too early: the host counts Bo as loaded only after the save it sent has loaded (loaded at frame " + loadedAt + ", counted at " + arrivedAt + "; mutation twin ready_before_save)");
        r.Stop();
    }

    static void FreshJoinCounts()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        const string subject = "Z1|u-linzi";
        for (int i = 0; i < 3; i++) r.H.DecideHost.Decide(Decisions.ZoneDomain, subject, "enter", 0);   // Bo's character went through zone Z1 three times
        r.Step(1);
        Check(b.S.DecideStore.Next(Decisions.ZoneDomain, subject) == 0 && b.S.DecideStore.Waiting(Decisions.ZoneDomain) == 3, "fresh join: Bo's copy has the host's three zone results waiting (" + b.S.DecideStore.Waiting(Decisions.ZoneDomain) + ")");
        P d = r.Join("Di");   // joins in the host's area: no save
        r.Until(() => d.S.Welcomed, 10); r.Step(1);
        Check(d.G.Loads == 0 && d.S.DecideStore.Next(Decisions.ZoneDomain, subject) == 3,
            "fresh join: Di joined in the host's area without a save and counts zone Z1 on from 3, where the host is (" + d.S.DecideStore.Next(Decisions.ZoneDomain, subject) + "; mutation twin decide_first_join_from_zero)");
        r.H.DecideHost.Decide(Decisions.ZoneDomain, subject, "exit", 0); r.Step(1);
        var ans = d.S.DecideStore.Ask(Decisions.ZoneDomain, subject, false, 0, 0);
        Check(ans.Verdict == DecisionVerdict.Use && ans.Value == "exit" && ans.Occ == 3, "fresh join: the host's next zone result is used on Di's copy (" + ans.Verdict + " " + ans.Value + " #" + ans.Occ + ")");
        r.Stop();
    }
}

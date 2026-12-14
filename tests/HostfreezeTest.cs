// Thread "hostfreeze" (src/Hostfreeze.cs; PC full suite 2026-12-09 on 9b326b9): reload-state froze the host's game for
// good after "negl-apply"; the run left no result file and the runner blamed four innocent scenarios. Game-free.
//   rules      the joined copy's lost-host line, the busy hold's start after the host's own load, the frozen result's lines
//   watch      Stallwatch.FrozenCheck: once per stall past Hostfreeze.ResultSeconds, with the part and the step
//   botresult  the host's bot writes result-<id>.txt for a frozen game, once, with the steps so far; a joined copy's does not
//   busyhold   a busy hold ends after about BusyHoldSeconds although the host saved every 50 s meanwhile (n-join-menu)
//   holdonce   a player who stays loading costs one hold, not one per step (q886 rerun: n-join-menu held 240 s a step and
//              ran past the runner's 17 min); a new busy state holds again; the key and spent rules on their own
//   longfreeze a host frozen for 330 s (past the 20 s hold and the bot's 300 s): all three joined copies are still
//              reconnecting, and all are back with their own characters once the host runs again
//   hoststall  PC run q940g001 (host-stall, main 9e3c674): the joined copy's bot took "rejoinhold-mark" and
//              "rejoinhold-expect" for "rejoin" (a prefix match) and left and rejoined on each; after the scenario's own
//              40 s host stall the host's bot failed the run at once ("the client left before step 62") while the copy
//              was reconnecting by itself, and the runner, seeing "stopped early", called it a hang
//   kingdomrejoin nightly 2026-12-13 (ch2-audience-stuck, n-drop-kingdom, HUNG twice): a joined copy that leaves and
//              rejoins (or drops) while the host is in the kingdom screens is back in the session, in the area the host
//              left from; its bot waited for the host's area and gave up after 300 s, and the host's bot waited for ever
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class HostfreezeTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[hostfreeze] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        try { Rules(); Watch(); BotResult(); BusyHold(); BusyHoldOnce(); LongFreeze(); RejoinVerb(); HostStall(); KingdomRejoin(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "HOSTFREEZE PASSED" : "HOSTFREEZE " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        string still = Hostfreeze.LostHostEnd(300, 300, true, "Waiting for the host to come back");
        string early = Hostfreeze.LostHostEnd(12.4, 300, false, "The host refused: the table is full");
        Check(still.Contains("no reconnect within 300 s") && still.Contains("still trying"), "lost host, wait used up: says so, and that the session keeps trying (" + still + ")");
        Check(early.Contains("after 12 s") && early.Contains("stopped trying") && early.Contains("the table is full") && !early.Contains("within 300"),
            "lost host, reconnecting ended early: the real time and the session's reason, not the 300 s line (" + early + ")");
        Check(Hostfreeze.LostHostEnd(5, 300, false, null).Contains("no reason given"), "lost host, no notice: says none was given");
        Check(Hostfreeze.BusySinceAfterHostBack(false, 10f, 100f, 130f) == 130f, "busy hold: none under way, the host's return starts its clock now (as before)");
        Check(Hostfreeze.BusySinceAfterHostBack(true, 10f, 200f, 202f) == 12f, "busy hold: one under way, the host's own 2 s out moves its start by 2 s, never to now");
        List<string> lines = Hostfreeze.FrozenResult("r9", 3, 1, 2, 12, "reload-state", "the game finished no frame for 301 s; last bot step: H negl-apply 0 1",
            new[] { new KeyValuePair<string, int[]>("main", new[] { 1, 0, 0 }), new KeyValuePair<string, int[]>("reload-buffs", new[] { 2, 1, 2 }) },
            new[] { "PASS step 1 [main:0]: x" });
        Check(lines[0] == "run r9 stopped early: 3 passed, 2 failed, 2 skipped", "frozen result: the run line counts the freeze as one failure (" + lines[0] + ")");
        Check(lines.Contains("SCENARIO reload-buffs: 2 passed, 1 failed, 2 skipped") && lines.Contains("SCENARIO reload-state: 0 passed, 1 failed") && !lines.Any(l => l.StartsWith("SCENARIO main")),
            "frozen result: the freeze is charged to the scenario it happened in, not to the chunk's first (" + string.Join(" | ", lines.Where(l => l.StartsWith("SCENARIO")).ToArray()) + ")");
        Check(lines.Contains("PASS step 1 [main:0]: x") && lines.Last().StartsWith("FAIL step 12 [reload-state:-1]: the host's game froze: ") && lines.Last().Contains("H negl-apply 0 1"),
            "frozen result: the steps so far, then a FAIL line with the stall watch's reason (" + lines.Last() + ")");
    }

    static void Watch()
    {
        double now = 100;
        var w = new Stallwatch { Seconds = () => now };
        Check(w.FrozenCheck() == null, "watch: nothing before the first beat");
        w.Beat(); w.Part("bridge"); w.Step("H negl-apply 0 1");
        now += Hostfreeze.ResultSeconds - 1; w.Check();
        Check(w.FrozenCheck() == null, "watch: nothing before " + Hostfreeze.ResultSeconds + " s without a frame");
        now += 2;
        string f = w.FrozenCheck();
        Check(f != null && f.Contains("301 s") && f.Contains("\"bridge\"") && f.Contains("H negl-apply 0 1"), "watch: past the limit, once, with the time, the part and the step (" + f + ")");
        now += 60;
        Check(w.FrozenCheck() == null, "watch: once per stall");
        w.Beat(); now += 1;
        Check(w.FrozenCheck() == null, "watch: frames again: nothing");
        now += Hostfreeze.ResultSeconds + 1;
        Check(w.FrozenCheck() != null, "watch: a second long stall is reported again");
    }

    static void Pair(string tag, out string auto, out FakeGame g1, out FakeGame g2, out Session s1, out Session s2, out TestBot b1, out TestBot b2)
    {
        string folder = TestTemp.New(tag);
        auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(auto);
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");
        g1 = new FakeGame(tag + "-1"); g2 = new FakeGame(tag + "-2");
        s1 = new Session(g1); s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        b1 = new TestBot(folder, null, s1, g1, 101);
        b2 = new TestBot(folder, null, s2, g2, 202);
    }

    static void BotResult()
    {
        string auto; FakeGame g1, g2; Session s1, s2; TestBot b1, b2;
        Pair("hostfreeze-bot", out auto, out g1, out g2, out s1, out s2, out b1, out b2);
        string result = Path.Combine(auto, "result-fz1.txt");
        Check(!b1.WriteFrozenResult("x"), "bot result: no run, nothing written");
        File.WriteAllText(Path.Combine(auto, "run.txt"), "fz1\nH pause\nwait 600\nH unpause\n");
        for (double t = 0; t < 90 && g1.BotDid.Count < 1; t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(8); }
        for (double t = 0; t < 2; t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(8); }
        Check(g1.BotDid.Count == 1 && !File.Exists(result), "bot result: a run is under way, in its long wait (host steps " + g1.BotDid.Count + ")");
        Check(!b2.WriteFrozenResult("the game finished no frame for 301 s"), "bot result: a joined copy's bot writes none (its own wait ends its run)");
        bool wrote = b1.WriteFrozenResult("the game finished no frame for 301 s (main thread outside the mod's frame part); last bot step: H negl-apply 0 1");
        string[] r = File.Exists(result) ? File.ReadAllLines(result) : new string[0];
        Check(wrote && r.Length > 0 && r[0].StartsWith("run fz1 stopped early: 1 passed, 1 failed"), "bot result: the host's bot writes the result of a frozen run (" + (r.Length > 0 ? r[0] : "no file") + ")");
        // the copy letters may come out as recording aliases ("P" + hash) when another suite registered names (RecordingNames)
        Check(r.Any(l => l.StartsWith("PASS") && l.Contains(" pause -> ")) && r.Any(l => l.StartsWith("FAIL") && l.Contains("the host's game froze") && l.Contains(" negl-apply 0 1")),
            "bot result: the steps so far and the freeze's reason (" + string.Join(" | ", r) + ")");
        Check(!b1.WriteFrozenResult("again"), "bot result: once per run");
        s1.Stop(); s2.Stop();
    }

    static void BusyHold()
    {
        string auto; FakeGame g1, g2; Session s1, s2; TestBot b1, b2;
        Pair("hostfreeze-hold", out auto, out g1, out g2, out s1, out s2, out b1, out b2);
        double clock = 0;
        File.WriteAllText(Path.Combine(auto, "run.txt"), "hb1\nH pause\nH unpause\n");
        for (double t = 0; t < 90 && g1.BotDid.Count < 1; t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); clock += 0.25; TW.Nap(2); }
        Check(g1.BotDid.Count == 1, "busy hold: the run's first step ran (" + g1.BotDid.Count + ")");
        g2.InGame = false;   // the joined copy goes into a loading screen and stays there
        for (double t = 0; t < 10 && !s1.AnyPlayerBusyLoading; t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); clock += 0.25; TW.Nap(2); }
        Check(s1.AnyPlayerBusyLoading, "busy hold, set-up: the host sees the joined copy as loading (" + s1.PhaseSummary() + ")");
        double began = clock;
        // the host saves for 1 s every 50 s meanwhile (its own saves run as a loading process: not in the game)
        for (double t = 0; t < 420 && g1.BotDid.Count < 2; t += 0.25)
        {
            double m = t % 50;
            g1.InGame = !(m >= 25 && m < 26);
            s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); clock += 0.25; TW.Nap(2);
        }
        g1.InGame = true;
        double held = clock - began;
        int outs = g1.Logs.Count(l => l.Contains("the host is back in the game after"));
        Check(outs >= 3, "busy hold, set-up: the host was out of the game several times during the hold (" + outs + ")");
        Check(g1.BotDid.Count >= 2 && held < TestBot.BusyHoldSeconds + 30,
            "busy hold: ends after about " + TestBot.BusyHoldSeconds + " s although the host saved every 50 s (held " + held.ToString("0") + " s, host steps " + g1.BotDid.Count + ")");
        g2.InGame = true;
        s1.Stop(); s2.Stop();
    }

    static void BusyHoldOnce()
    {
        var phases = new Dictionary<int, SessionPhase> { { 3, SessionPhase.InStep }, { 2, SessionPhase.PlayerLoading } };
        string key = Hostfreeze.BusyKey(phases, false);
        Check(key == "2:PlayerLoading", "hold once: the key names the busy player and its phase, not the ones in step (" + key + ")");
        Check(Hostfreeze.BusyKey(new Dictionary<int, SessionPhase> { { 2, SessionPhase.InStep } }, false) == "", "hold once: nothing busy is an empty key");
        Check(Hostfreeze.BusyKey(phases, true) == "2:PlayerLoading,save", "hold once: a save on its way is part of the key");
        Check(Hostfreeze.HoldSpent(key, key) && !Hostfreeze.HoldSpent(key, null) && !Hostfreeze.HoldSpent("", ""),
            "hold once: spent only for the same non-empty state");
        Check(!Hostfreeze.HoldSpent(Hostfreeze.BusyKey(new Dictionary<int, SessionPhase> { { 2, SessionPhase.SendingSave } }, false), key),
            "hold once: the parked player getting a save (another phase) holds again");

        string auto; FakeGame g1, g2; Session s1, s2; TestBot b1, b2;
        Pair("hostfreeze-once", out auto, out g1, out g2, out s1, out s2, out b1, out b2);
        File.WriteAllText(Path.Combine(auto, "run.txt"), "ho1\nH pause\nH unpause\nH pause\nH unpause\nH pause\n");
        for (double t = 0; t < 90 && g1.BotDid.Count < 1; t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(2); }
        Check(g1.BotDid.Count == 1, "hold once: the run's first step ran (" + g1.BotDid.Count + ")");
        g2.InGame = false;   // the joined copy stays out of the game (as C3 parked at the menu with menu-hold on)
        for (double t = 0; t < 10 && !s1.AnyPlayerBusyLoading; t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(2); }
        Check(s1.AnyPlayerBusyLoading, "hold once, set-up: the host sees the joined copy as loading (" + s1.PhaseSummary() + ")");
        double clock = 0;
        for (double t = 0; t < 900 && g1.BotDid.Count < 5; t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); clock += 0.25; TW.Nap(1); }
        Check(g1.BotDid.Count >= 5 && clock < TestBot.BusyHoldSeconds + 60,
            "hold once: the four steps after the first ran within one hold (" + clock.ToString("0") + " s, host steps " + g1.BotDid.Count + "; the old rule took about 4 x " + TestBot.BusyHoldSeconds + " s)");
        Check(g1.Logs.Count(l => l.Contains("ran out after")) == 1, "hold once: the bot says once that the hold ran out");
        g2.InGame = true;
        s1.Stop(); s2.Stop();
    }

    sealed class Joined { public string Name; public RecoverFakeGame G; public Session S; public PartyHubEnd End; }

    static void LongFreeze()
    {
        bool was = FeatureSwitches.On(FeatureSwitches.RejoinHold);
        FeatureSwitches.Set(FeatureSwitches.RejoinHold, true);
        var host = (Session)null; var players = new List<Joined>();
        try
        {
            var hg = new RecoverFakeGame("hf-host"); hg.Digest["area"] = "Oleg";
            var hub = new PartyHub();
            host = new Session(hg) { ReadySaveMinutes = 0 };
            host.StartHost(hub, "Host", "hosting");
            foreach (string name in new[] { "Ann", "Bo", "Cy" })
            {
                var p = new Joined { Name = name, G = new RecoverFakeGame("hf-" + name) };
                p.G.Digest["area"] = "Oleg";
                p.S = new Session(p.G) { PlayerKey = "key-" + name };
                Joined me = p;
                Func<ITransport> connect = () => { me.End = hub.Connect(); return me.End; };
                p.S.Join(connect(), name, "joining", connect, "mem:" + name);
                players.Add(p);
            }
            bool frozen = false;
            Session h = host;
            Action<double> step = seconds => { for (double e = 0; e < seconds; e += 0.05) { if (!frozen) h.Update(0.05f); foreach (Joined p in players) p.S.Update(0.05f); } };
            Func<Func<bool>, double, bool> until = (done, seconds) => { for (double e = 0; e < seconds && !done(); e += 0.05) step(0.05); return done(); };
            until(() => players.All(p => p.S.Welcomed), 10); step(2);
            host.Assign("u-amiri", players[0].S.LocalId); host.Assign("u-linzi", players[1].S.LocalId); host.Assign("u-main", players[2].S.LocalId);
            step(2);
            Check(players.All(p => p.S.Welcomed) && host.Players.Count == 4, "long freeze, set-up: a host and three joined players (" + host.Players.Count + ")");
            frozen = true; step(330);
            Check(players.All(p => !p.S.Welcomed && p.S.Rejoining), "long freeze: after 330 s every joined copy has lost the host and is still reconnecting ("
                + string.Join(" | ", players.Select(p => p.Name + " welcomed " + p.S.Welcomed + " rejoining " + p.S.Rejoining + " attempts " + p.S.RejoinAttempts).ToArray()) + ")");
            frozen = false;
            host.Update(1f);   // the frozen frame: Main caps it at 1 s
            bool back = until(() => players.All(p => p.S.Welcomed) && host.Players.Count == 4, 90);
            step(3);
            Check(back && host.Players.Count == 4, "long freeze: once the host runs again all three are back within 90 s, and the host lists exactly three players ("
                + host.Players.Count + "; " + string.Join(" | ", players.Select(p => p.Name + ": " + p.S.LeaveNotice).ToArray()) + ")");
            Check(host.OwnerOf("u-amiri") == players[0].S.LocalId && host.OwnerOf("u-linzi") == players[1].S.LocalId && host.OwnerOf("u-main") == players[2].S.LocalId,
                "long freeze: everyone has their own character back");
        }
        finally
        {
            FeatureSwitches.Set(FeatureSwitches.RejoinHold, was);
            try { if (host != null) host.Stop(); foreach (Joined p in players) p.S.Stop(); } catch (Exception) { }
        }
    }

    static void RejoinVerb()
    {
        Check(Hostfreeze.IsRejoinStep("rejoin") && Hostfreeze.IsRejoinStep("rejoin 8"), "rejoin verb: 'rejoin' and 'rejoin N' leave and come back");
        Check(!Hostfreeze.IsRejoinStep("rejoinhold-mark") && !Hostfreeze.IsRejoinStep("rejoinhold-expect resumed") && !Hostfreeze.IsRejoinStep("rejoinhold") && !Hostfreeze.IsRejoinStep("rejoin-units"),
            "rejoin verb: rejoinhold-mark, rejoinhold-expect, rejoinhold and other rejoin* words are not a rejoin (q940g001)");
        Check(Hostfreeze.ClientAwayAfterStall(40) > 40 && Hostfreeze.ClientAwayAfterStall(15) == 0 && Hostfreeze.ClientAwayAfterStall(0) == 0,
            "stall: the joined copies may be away after a host stall long enough to lose the host, not after a short one");
    }

    /// <summary>The host-stall scenario's shape on two bots over TCP: the joined copy answers the rejoinhold verbs without
    /// leaving; the host's own 40 s stall drops it (it counts the host lost after 30 s), it reconnects by itself, and the
    /// run goes on to its end instead of failing with "the client left".</summary>
    static void HostStall()
    {
        bool was = FeatureSwitches.On(FeatureSwitches.RejoinHold);
        FeatureSwitches.Set(FeatureSwitches.RejoinHold, true);
        string auto; FakeGame g1, g2; Session s1, s2; TestBot b1, b2;
        Pair("hostfreeze-stall", out auto, out g1, out g2, out s1, out s2, out b1, out b2);
        try
        {
            double frozen = 0, late = 0;
            s1.StallForTest = sec => frozen = sec;
            File.WriteAllText(Path.Combine(auto, "run.txt"), "hs1\nH rejoinhold-mark\nC rejoinhold-mark\nC rejoinhold-expect noholds\nH stall 40\nwait 15\nretry 60 C rejoinhold-expect resumed\nC rejoinhold-expect noload\nH pause\n");
            string result = Path.Combine(auto, "result-hs1.txt");
            for (double t = 0; t < 600 && !File.Exists(result); t += 0.25)
            {
                if (frozen > 0)
                {
                    // the host's game does nothing; once the joined copy has lost the host it waits, so its next reconnect
                    // attempt comes 10 s after the host runs again (as in q940g001: the host saw the copy gone first)
                    frozen -= 0.25; if (frozen <= 0) late = 10;
                    if (!s2.Rejoining) { s2.Update(0.25f); b2.Tick(0.25f); }
                    TW.Nap(1); continue;
                }
                if (late > 0) { late -= 0.25; s1.Update(0.25f); b1.Tick(0.25f); TW.Nap(2); continue; }
                s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(2);
            }
            int leaves = g2.Logs.Count(l => l.Contains("leaving for") && l.Contains("then rejoining"));
            Check(leaves == 0, "host stall: the joined copy answered the rejoinhold steps without leaving the session (" + leaves + " leave(s))");
            string[] r = File.Exists(result) ? File.ReadAllLines(result) : new string[0];
            Check(r.Length > 0 && r[0].StartsWith("run hs1 finished"), "host stall: the run finished (" + (r.Length > 0 ? r[0] : "no result") + ")");
            Check(!r.Any(l => l.Contains("the client left before step")), "host stall: no 'the client left' failure while the joined copy reconnected by itself (" + string.Join(" | ", r.Where(l => l.StartsWith("FAIL")).ToArray()) + ")");
            Check(r.Any(l => l.StartsWith("PASS") && l.Contains("rejoinhold-expect resumed")), "host stall: the joined copy held and was back with the host (" + string.Join(" | ", r.Where(l => l.Contains("rejoinhold-expect")).ToArray()) + ")");
        }
        finally { FeatureSwitches.Set(FeatureSwitches.RejoinHold, was); s1.Stop(); s2.Stop(); }
    }

    /// <summary>"C rejoin 5" while the host manages the kingdom (an area of its own): the joined copy is back with the host
    /// although its area is not the host's, the step passes and the run finishes (it hung in the nightly).</summary>
    static void KingdomRejoin()
    {
        string auto; FakeGame g1, g2; Session s1, s2; TestBot b1, b2;
        Pair("hostfreeze-kingdom", out auto, out g1, out g2, out s1, out s2, out b1, out b2);
        try
        {
            File.WriteAllText(Path.Combine(auto, "run.txt"), "kr1\nH pause\nC rejoin 5\nH unpause\n");
            string result = Path.Combine(auto, "result-kr1.txt");
            bool inKingdom = false;
            for (double t = 0; t < 600 && !File.Exists(result); t += 0.25)
            {
                if (!inKingdom && g1.BotDid.Count >= 1) { inKingdom = true; g1.AreaId = "KingdomArea"; s1.LocalActivity = Activity.Kingdom; }
                s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(2);
            }
            string[] r = File.Exists(result) ? File.ReadAllLines(result) : new string[0];
            Check(g2.Logs.Any(l => l.Contains("rejoined")) && !g2.Logs.Any(l => l.Contains("could not rejoin")),
                "kingdom rejoin: the joined copy counts itself back while the host is in the kingdom screens (" + string.Join(" | ", g2.Logs.Where(l => l.Contains("BOT") && l.Contains("rejoin")).ToArray()) + ")");
            Check(r.Length > 0 && r[0].StartsWith("run kr1 finished") && r.Any(l => l.StartsWith("PASS") && l.Contains("rejoin 5")),
                "kingdom rejoin: the rejoin step passes and the run finishes (" + (r.Length > 0 ? string.Join(" | ", r) : "no result") + ")");
        }
        finally { s1.Stop(); s2.Stop(); }
    }
}

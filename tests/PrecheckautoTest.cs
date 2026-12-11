// Switch "precheckauto" (src/Precheckauto.cs): "Check before playing" runs by itself after a join. Game-free: the
// notice rule, then a host and two players on RecoverFakeGame over PartyHub (no ports): one run once both are in step,
// the language difference shown on the two copies it concerns and kept in the warnings, no second run without a new
// player, a rejoin checked again, the switch off and a test bot run that did not ask for it.
using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

class PrecheckautoFakeGame : RecoverFakeGame, IGame
{
    public PrecheckExchange Check;
    public PrecheckautoFakeGame(string n) : base(n) { }
    void IGame.OnGameMessage(string topic, Dictionary<string, string> v, int from) { if (Check == null || !Check.OnMessage(topic, v, from)) OnGameMessage(topic, v, from); }
}

static class PrecheckautoTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[precheckauto] " + what); if (!ok) failed++; }
    static double Clock;

    public static int Run()
    {
        failed = 0;
        bool was = FeatureSwitches.On(FeatureSwitches.PrecheckAuto);
        try { Rules(); Flow(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.PrecheckAuto, was); }
        Console.WriteLine(failed == 0 ? "PRECHECKAUTO PASSED" : "PRECHECKAUTO " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        Check(PrecheckautoRules.Notice(new[] { PrecheckLine.Ok("fine"), PrecheckLine.Info("info") }) == "", "nothing to fix: no notice");
        Check(PrecheckautoRules.Notice(null) == "", "no lines: no notice");
        Check(PrecheckautoRules.Notice(new[] { PrecheckLine.ToFix("no answer from Bo", "No answer"), PrecheckLine.ToFix("no reply from Bo", "No reply") }) == "",
            "a copy that did not answer an automatic run is no news for the player");
        string n = PrecheckautoRules.Notice(new[] { PrecheckLine.ToFix("languages differ (enGB / deDE)", "Languages differ"), PrecheckLine.ToFix("no answer from Cy", "x") });
        Check(n.StartsWith("Check before playing (run by itself after a join) found: languages differ (enGB / deDE).") && !n.Contains("Cy") && !n.Contains("Fix: "), "the notice names what to fix and where to read more (" + n + ")");
        Check(PrecheckautoRules.Playing(SessionPhase.InStep) && PrecheckautoRules.Playing(SessionPhase.StoryBusy) && !PrecheckautoRules.Playing(SessionPhase.LoadingHostSave) && !PrecheckautoRules.Playing(SessionPhase.AtMenuWaitingForSave),
            "only a player playing along counts for the settle clock");
    }

    static Dictionary<string, string> Facts(string lang)
    {
        return new Dictionary<string, string> {
            { "mod", "0.9.5" }, { "build", "abc12345" }, { "protocol", Protocol.Version.ToString() }, { "umm", "0.33.3" }, { "lang", lang }, { "tb", "off" }, { "autoend", "on" },
            { "dlc", "" }, { "dlcwhy", "" }, { "steamok", "1" }, { "steam", "signed in" }, { "botfile", "" }, { "lag", "" }, { "savefolder", "" }, { "diskmb", "50000" }, { "os", "windows" } };
    }

    sealed class P { public PrecheckautoFakeGame G; public Session S; public PartyHubEnd End; public PrecheckAuto A; public string Lang = "enGB"; }

    static void Attach(P p)
    {
        P me = p;
        p.G.Check = new PrecheckExchange(p.S, () => Clock) { LocalFacts = () => Facts(me.Lang) };
        p.A = new PrecheckAuto(p.S, () => me.G.Check, () => Clock);
        p.G.Check.Finished = x => me.A.OnFinished(x);
    }

    static void Flow()
    {
        FeatureSwitches.Set(FeatureSwitches.PrecheckAuto, true);
        Clock = 1000;
        var hub = new PartyHub();
        var host = new P { G = new PrecheckautoFakeGame("pa-host") };
        host.G.Digest["area"] = "Oleg";
        host.S = new Session(host.G) { ReadySaveMinutes = 0 };
        host.S.StartHost(hub, "Host", "hosting");
        Attach(host);
        var players = new List<P>();
        Func<string, string, P> join = (name, lang) =>
        {
            var p = new P { G = new PrecheckautoFakeGame("pa-" + name), Lang = lang };
            p.G.Digest["area"] = "Oleg";
            p.S = new Session(p.G) { PlayerKey = "key-" + name };
            P me = p;
            Func<ITransport> connect = () => { me.End = hub.Connect(); return me.End; };
            p.S.Join(connect(), name, "joining", connect, "mem:" + name);
            Attach(p);
            players.Add(p);
            return p;
        };
        Action<double> step = seconds =>
        {
            for (double e = 0; e < seconds; e += 0.05)
            {
                Clock += 0.05;
                host.S.Update(0.05f); foreach (P p in players.ToList()) p.S.Update(0.05f);
                host.A.Tick(); foreach (P p in players.ToList()) p.A.Tick();
                if (host.G.Check.Running) host.G.Check.Tick();
                foreach (P p in players.ToList()) if (p.G.Check.Running) p.G.Check.Tick();
            }
        };
        Func<Func<bool>, double, bool> until = (done, seconds) => { for (double e = 0; e < seconds && !done(); e += 0.25) step(0.25); return done(); };
        try
        {
            P ann = join("Ann", "enGB"), bo = join("Bo", "deDE");
            Check(until(() => players.All(p => p.S.Welcomed), 10), "two players joined");
            Check(until(() => players.All(p => PrecheckautoRules.Playing(host.S.PlayerPhase(p.S.LocalId))), 20), "the host sees both playing along (" + string.Join(", ", players.Select(p => host.S.PlayerPhase(p.S.LocalId).ToString()).ToArray()) + ")");
            step(PrecheckautoRules.SettleSeconds - 5);
            Check(host.A.Runs == 0, "not before the players have been in step for " + PrecheckautoRules.SettleSeconds + " s");
            Check(until(() => host.A.Runs == 1, 10), "then the host runs the check by itself, once for both");
            Check(until(() => host.A.Results == 1 && ann.A.Results == 1 && bo.A.Results == 1, PrecheckExchange.AnswerSeconds + 5), "every copy finishes the automatic run (" + host.A.Results + "/" + ann.A.Results + "/" + bo.A.Results + ")");
            Check(host.A.LastNotice.Contains("languages differ") && host.S.Warnings.Any(w => w.Contains("languages differ")) && host.S.Notices.Recent(host.S.Now).Any(l => l.Text.Contains("languages differ")),
                "the host's window shows the language difference, in the notices and the warnings that stay (" + host.A.LastNotice + ")");
            Check(bo.A.LastNotice.Contains("languages differ (deDE / enGB)") && bo.S.Warnings.Any(w => w.Contains("languages differ")), "the player with the other language sees it too (" + bo.A.LastNotice + ")");
            Check(ann.A.LastNotice == "" && !ann.S.Warnings.Any(w => w.Contains("Check before playing")), "the player whose settings match the host's gets no notice");
            Check(players.All(p => p.G.Check.Auto) && host.G.Check.Auto && !host.G.Check.BotRun, "the run is marked automatic on every copy, and is no bot run");

            step(PrecheckautoRules.GapSeconds + 10);
            Check(host.A.Runs == 1, "no second run while nobody new joins");
            Check(host.S.Warnings.Count(w => w.Contains("languages differ")) == 1, "the warning is kept once");

            // A player pressing the button runs a normal check: it is not marked automatic and adds no notice.
            int results = host.A.Results;
            Check(ann.G.Check.Start(false), "Ann presses Check before playing");
            Check(until(() => !ann.G.Check.Running && !host.G.Check.Running, PrecheckExchange.AnswerSeconds + 5) && !host.G.Check.Auto && host.A.Results == results, "a pressed check is not automatic and adds no notice");

            // Bo leaves and comes back with the language fixed: checked again, nothing to say.
            bo.End.Disconnect(0);
            step(3);
            players.Remove(bo);
            bo.S.Stop();
            P bo2 = join("Bo", "enGB");
            Check(until(() => bo2.S.Welcomed, 15), "Bo joined again");
            Check(until(() => host.A.Runs == 2, PrecheckautoRules.SettleSeconds + 30), "a player who comes back is checked again (runs " + host.A.Runs + ")");
            Check(until(() => bo2.A.Results == 1 && !host.G.Check.Running, PrecheckExchange.AnswerSeconds + 5) && bo2.A.LastNotice == "", "and with the same language now nothing is to fix (" + bo2.A.LastNotice + ")");

            // Switch off: a newcomer is not checked. A bot run that did not ask: not either.
            FeatureSwitches.Set(FeatureSwitches.PrecheckAuto, false);
            P cy = join("Cy", "frFR");
            Check(until(() => cy.S.Welcomed, 15), "Cy joined");
            step(PrecheckautoRules.SettleSeconds + PrecheckautoRules.GapSeconds + 5);
            Check(host.A.Runs == 2, "with the switch off nobody is checked by itself");
            FeatureSwitches.Set(FeatureSwitches.PrecheckAuto, true);
            host.A.Allowed = () => false;
            step(5);
            Check(host.A.Runs == 2, "while a test bot run has not asked for it, nothing runs either");
            host.A.Allowed = () => true;
            Check(until(() => host.A.Runs == 3, 10), "once allowed, the waiting newcomer is checked");
            Check(until(() => cy.A.Results == 1 && !host.G.Check.Running, PrecheckExchange.AnswerSeconds + 5) && cy.A.LastNotice.Contains("languages differ"), "and told about the language (" + cy.A.LastNotice + ")");

            // Sync review O3: a player who joins while a check runs is not waited for (they were never asked); the
            // run ends once the copies it asked have answered, with no "no answer from" line for the newcomer.
            Check(until(() => !host.G.Check.Running && !players.Any(p => p.G.Check.Running), 20), "no check running");
            step(1);
            host.S.MaxPlayers = 4;   // a fourth joined player for this case
            players.Remove(ann);   // Ann's copy is busy for a moment: the run waits for her answer
            double started = Clock;
            Check(host.G.Check.Start(false), "the host presses Check before playing");
            P di = join("Di", "enGB");
            Check(until(() => di.S.Welcomed && host.S.Players.Count == 5, 5), "Di joins while the check waits for Ann");
            players.Add(ann);
            bool ended = until(() => !host.G.Check.Running, PrecheckExchange.AnswerSeconds + 5);
            Check(ended && Clock - started < PrecheckExchange.AnswerSeconds - 1 && !host.G.Check.Lines.Any(l => l.Text.Contains("from Di")),
                "a player who joins mid-check is not waited for: the run ends at once without a 'no answer from Di' line (" + (Clock - started).ToString("0.0") + " s; mutation twin precheck_waits_newcomer)");

            // A joined copy never starts one itself.
            Check(players.All(p => p.A.Runs == 0), "joined copies never start an automatic run");
        }
        finally { host.S.Stop(); foreach (P p in players) p.S.Stop(); }
    }
}

// Weak-spot list 2026-12-08 item 9 (switch "ruleswatch", src/Ruleswatch.cs): a rules setting changed mid-session runs
// "Check before playing" by itself with everyone. Game-free: the rules, then a host and three players on
// RecoverFakeGame over PartyHub (no ports): no run while nothing changes, a joined player's encumbrance change shows
// on that player's copy and the host's (and not on the two whose settings match), a host's change too, a change
// still being clicked through waits until it is steady, the host's half-hourly round, the switch off and a bot run.
using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

class RuleswatchFakeGame : RecoverFakeGame, IGame
{
    public PrecheckExchange Check;
    public RuleswatchFakeGame(string n) : base(n) { }
    void IGame.OnGameMessage(string topic, Dictionary<string, string> v, int from) { if (Check == null || !Check.OnMessage(topic, v, from)) OnGameMessage(topic, v, from); }
}

static class RuleswatchTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[ruleswatch] " + what); if (!ok) failed++; }
    static double Clock;

    public static int Run()
    {
        failed = 0;
        bool was = FeatureSwitches.On(FeatureSwitches.RulesWatch), wasAuto = FeatureSwitches.On(FeatureSwitches.PrecheckAuto);
        try { Rules(); Flow(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.RulesWatch, was); FeatureSwitches.Set(FeatureSwitches.PrecheckAuto, wasAuto); }
        Console.WriteLine(failed == 0 ? "RULESWATCH PASSED" : "RULESWATCH " + failed + " FAILED");
        return failed;
    }

    static string Diff(string encumbrance, string truedeath = "off")
    {
        return DifficultyRules.Format("enemy", "Normal", "damage", "1", "truedeath", truedeath, "encumbrance", encumbrance);
    }

    static Dictionary<string, string> Rules(string diff, string lang = "enGB")
    {
        return new Dictionary<string, string> { { "lang", lang }, { "tb", "off" }, { "autoend", "on" }, { DifficultyRules.ValuesKey, diff }, { DifficultyRules.ModeKey, DifficultyRules.Custom }, { AutopauseRules.ValuesKey, "" } };
    }

    static void Rules()
    {
        string a = RuleswatchRules.Print(Rules(Diff("on"))), b = RuleswatchRules.Print(Rules(Diff("off")));
        Check(a != "" && a != b, "the print changes with a difficulty option");
        Check(RuleswatchRules.Changed(a, b) == DifficultyRules.ValuesKey, "the change is named (" + RuleswatchRules.Changed(a, b) + ")");
        Check(RuleswatchRules.Changed(a, RuleswatchRules.Print(Rules(Diff("off"), "deDE"))) == DifficultyRules.ValuesKey + ", lang", "two changes named in order");
        Check(RuleswatchRules.Print(null) == "" && RuleswatchRules.Print(new Dictionary<string, string>()) == "", "nothing read: empty print (the watch waits)");
        Check(RuleswatchRules.Print(new Dictionary<string, string> { { "unrelated", "1" }, { "lang", "enGB" } }) == RuleswatchRules.Print(new Dictionary<string, string> { { "lang", "enGB" }, { "dlc", "x" } }),
            "facts the watch does not compare (content, disk, dlc) do not change the print");
        string sv = RuleswatchRules.StateValue(Rules(Diff("on")));
        Check(sv.StartsWith("custom ") && sv.Contains("encumbrance=on") && !sv.Contains(" truedeath") && sv != RuleswatchRules.StateValue(Rules(Diff("off"))), "info.rules: mode and the difficulty options, no spaces inside (" + sv + ")");
        Check(RuleswatchRules.StateValue(null) == "", "info.rules unread: empty");
        Check(RuleswatchRules.RulesKey.StartsWith("info.") && Session.IsReportOnly(RuleswatchRules.RulesKey), "info.rules is report only");
        string n = PrecheckautoRules.Notice(new[] { PrecheckLine.ToFix("difficulty options differ (Weight slows the party on / off)", "x") }, RuleswatchRules.WhyChanged);
        Check(n.StartsWith("Check before playing (run by itself after a setting changed) found: difficulty options differ"), "the notice says why it ran (" + n + ")");
        Check(PrecheckautoRules.Notice(new[] { PrecheckLine.ToFix("x y", "x") }, null).StartsWith("Check before playing (run by itself after a join)"), "no reason: after a join, as before");
        Check(FeatureSwitches.Find(FeatureSwitches.RulesWatch) != null && FeatureSwitches.On(FeatureSwitches.RulesWatch), "the switch ruleswatch exists and is on by default");
    }

    static Dictionary<string, string> Facts(Dictionary<string, string> rules)
    {
        var f = new Dictionary<string, string> {
            { "mod", "0.9.5" }, { "build", "abc12345" }, { "protocol", Protocol.Version.ToString() }, { "umm", "0.33.3" },
            { "dlc", "" }, { "dlcwhy", "" }, { "steamok", "1" }, { "steam", "signed in" }, { "botfile", "" }, { "lag", "" }, { "savefolder", "" }, { "diskmb", "50000" }, { "os", "windows" } };
        foreach (var kv in rules) f[kv.Key] = kv.Value;
        return f;
    }

    sealed class P
    {
        public RuleswatchFakeGame G; public Session S; public PartyHubEnd End; public PrecheckAuto A; public RulesWatch W;
        public string Diff = RuleswatchTest.Diff("on");
    }

    static void Attach(P p)
    {
        P me = p;
        p.G.Check = new PrecheckExchange(p.S, () => Clock) { LocalFacts = () => Facts(Rules(me.Diff)) };
        p.A = new PrecheckAuto(p.S, () => me.G.Check, () => Clock);
        p.W = new RulesWatch(p.S, () => me.G.Check, () => Clock, () => RuleswatchRules.Print(Rules(me.Diff)));
        p.G.Check.Finished = x => { me.A.OnFinished(x); me.W.OnFinished(x); };
    }

    static void Flow()
    {
        FeatureSwitches.Set(FeatureSwitches.RulesWatch, true);
        FeatureSwitches.Set(FeatureSwitches.PrecheckAuto, false);   // only this watch starts runs here
        Clock = 5000;
        var hub = new PartyHub();
        var host = new P { G = new RuleswatchFakeGame("rw-host") };
        host.G.Digest["area"] = "Oleg";
        host.S = new Session(host.G) { ReadySaveMinutes = 0 };
        host.S.StartHost(hub, "Host", "hosting");
        Attach(host);
        var players = new List<P>();
        Func<string, P> join = name =>
        {
            var p = new P { G = new RuleswatchFakeGame("rw-" + name) };
            p.G.Digest["area"] = "Oleg";
            p.S = new Session(p.G) { PlayerKey = "key-" + name };
            P me = p;
            Func<ITransport> connect = () => { me.End = hub.Connect(); return me.End; };
            p.S.Join(connect(), name, "joining", connect, "mem:" + name);
            Attach(p);
            players.Add(p);
            return p;
        };
        Func<IEnumerable<P>> all = () => new[] { host }.Concat(players);
        Action<double> step = seconds =>
        {
            for (double e = 0; e < seconds; e += 0.05)
            {
                Clock += 0.05;
                foreach (P p in all().ToList()) p.S.Update(0.05f);
                foreach (P p in all().ToList()) { p.A.Tick(); p.W.Tick(); }
                foreach (P p in all().ToList()) if (p.G.Check.Running) p.G.Check.Tick();
            }
        };
        Func<Func<bool>, double, bool> until = (done, seconds) => { for (double e = 0; e < seconds && !done(); e += 0.25) step(0.25); return done(); };
        Func<int> runs = () => all().Sum(p => p.W.ChangeRuns + p.W.Rechecks);
        Func<bool> idle = () => all().All(p => !p.G.Check.Running);
        try
        {
            P ann = join("Ann"), bo = join("Bo"), cy = join("Cy");
            Check(until(() => players.All(p => p.S.Welcomed && PrecheckautoRules.Playing(p.S.Phase)), 20), "three players joined and play along");
            step(60);
            Check(runs() == 0, "nothing changed: no run");

            // Bo switches encumbrance off in the game's options mid-session.
            bo.Diff = Diff("off");
            step(RuleswatchRules.PollSeconds + 1);
            Check(runs() == 0, "not at once: the setting must stay for " + RuleswatchRules.SteadySeconds + " s");
            Check(until(() => bo.W.ChangeRuns == 1, RuleswatchRules.SteadySeconds + RuleswatchRules.PollSeconds + 2), "then Bo's copy starts the check itself (" + bo.W.LastChange + ")");
            Check(bo.W.LastChange == DifficultyRules.ValuesKey, "the log names what changed");
            Check(until(() => idle() && all().All(p => p.A.Results == 1), PrecheckExchange.AnswerSeconds + 5), "the host asked every other copy, and all four finished the run (" + string.Join("/", all().Select(p => p.A.Results.ToString()).ToArray()) + ")");
            Check(bo.A.LastNotice.Contains("after a setting changed") && bo.A.LastNotice.Contains("difficulty") && bo.S.Warnings.Any(w => w.Contains("difficulty")), "Bo's window says the difficulty options differ from the host's (" + bo.A.LastNotice + ")");
            Check(host.A.LastNotice.Contains("difficulty") && host.A.LastNotice.Contains("after a setting changed"), "the host's window says so too, with the reason (" + host.A.LastNotice + ")");
            Check(ann.A.LastNotice == "" && cy.A.LastNotice == "", "the players whose settings match the host's get no notice");
            Check(all().All(p => p.G.Check.Auto && p.G.Check.AutoWhy == RuleswatchRules.WhyChanged), "every copy's run is automatic and carries the reason");
            step(60);
            Check(runs() == 1, "no second run while nothing changes again");

            // Bo clicks through the options: several changes in a row make one run, once they stop.
            int before = bo.W.ChangeRuns;
            for (int i = 0; i < 5; i++) { bo.Diff = Diff(i % 2 == 0 ? "on" : "off", i % 2 == 0 ? "on" : "off"); step(RuleswatchRules.PollSeconds + 0.5); }
            Check(bo.W.ChangeRuns == before, "while the settings keep changing, nothing runs");
            Check(until(() => bo.W.ChangeRuns == before + 1, RuleswatchRules.SteadySeconds + RuleswatchRules.PollSeconds + 2) && until(idle, PrecheckExchange.AnswerSeconds + 5), "once they stop, one run");
            step(30);
            Check(bo.W.ChangeRuns == before + 1, "and only one");

            // The host changes true death: the host starts it.
            host.Diff = Diff("on", "on");
            Check(until(() => host.W.ChangeRuns == 1, RuleswatchRules.SteadySeconds + RuleswatchRules.PollSeconds + 2), "a change on the host starts a run from the host");
            Check(until(idle, PrecheckExchange.AnswerSeconds + 5) && ann.A.LastNotice.Contains("difficulty") && cy.A.LastNotice.Contains("difficulty"), "and every player whose settings now differ is told (" + ann.A.LastNotice + ")");
            Check(players.All(p => p.W.ChangeRuns == (p == bo ? before + 1 : 0)), "the others did not start runs of their own for the host's change");
            foreach (P p in all()) p.Diff = Diff("on");
            step(RuleswatchRules.SteadySeconds + 2 * RuleswatchRules.PollSeconds + PrecheckExchange.AnswerSeconds + 5);
            until(idle, PrecheckExchange.AnswerSeconds + 5);

            // The half-hourly round from the host.
            int rechecks = host.W.Rechecks;
            step(60);
            Check(host.W.Rechecks == rechecks, "no round before " + RuleswatchRules.RecheckSeconds / 60 + " min");
            Clock += RuleswatchRules.RecheckSeconds;
            Check(until(() => host.W.Rechecks == rechecks + 1, 10), "then the host runs it for everyone");
            Check(until(idle, PrecheckExchange.AnswerSeconds + 5) && host.G.Check.AutoWhy == RuleswatchRules.WhyRecheck, "with its own reason");
            Check(players.All(p => p.W.Rechecks == 0), "joined copies never run the round");

            // Switch off: a change runs nothing, and switching it on again does not run for what changed meanwhile.
            FeatureSwitches.Set(FeatureSwitches.RulesWatch, false);
            int total = runs();
            cy.Diff = Diff("off");
            step(RuleswatchRules.SteadySeconds + 3 * RuleswatchRules.PollSeconds);
            Check(runs() == total, "with the switch off a change runs nothing");
            FeatureSwitches.Set(FeatureSwitches.RulesWatch, true);
            step(RuleswatchRules.SteadySeconds + 3 * RuleswatchRules.PollSeconds);
            Check(runs() == total, "switched on again, an old change is not run for");

            // A bot run that did not ask: nothing.
            cy.W.Allowed = () => false;
            cy.Diff = Diff("on");
            step(RuleswatchRules.SteadySeconds + 3 * RuleswatchRules.PollSeconds);
            Check(runs() == total, "while a test bot run has not asked for it, nothing runs");
            cy.W.Allowed = () => true;
            Check(until(() => cy.W.ChangeRuns == 1, 2 * RuleswatchRules.PollSeconds + 1), "once allowed, the waiting change is run");
            until(idle, PrecheckExchange.AnswerSeconds + 5);

            // A player who leaves: their watch stops and starts afresh on return.
            players.Remove(ann); ann.End.Disconnect(0); ann.S.Stop();
            step(2);
            ann.W.Tick();
            int annRuns = ann.W.ChangeRuns;
            ann.Diff = Diff("off");
            step(RuleswatchRules.SteadySeconds + 3 * RuleswatchRules.PollSeconds); ann.W.Tick();
            Check(ann.W.ChangeRuns == annRuns, "a copy that is not with anyone runs nothing");
        }
        finally { host.S.Stop(); foreach (P p in players) p.S.Stop(); }
    }
}

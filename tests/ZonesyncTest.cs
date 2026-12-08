using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using KingmakerCoop;

/// <summary>Switch "zonehost": script zones decided by the host (game data scan risk #1). TCP port 13411.</summary>
static class ZonesyncTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[zonesync] " + what); if (!ok) failed++; }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); Thread.Sleep(3); } }

    public static int Run() {
        try { Wire(); Skip(); Steps(); Follow(); Drift(); Switch(); Flow(13411); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "ZONESYNC PASSED" : "ZONESYNC: " + failed + " FAILED");
        return failed;
    }

    static Zonesync.Event E(string zone, string unit, bool enter) { return new Zonesync.Event { ZoneId = zone, UnitId = unit, Enter = enter }; }

    static void Wire()
    {
        Zonesync.Event e;
        Zonesync.Event a = E("zone-1", "u-7", true);
        Check(Zonesync.Subject(a) == "zone-1|u-7" && Zonesync.Value(a) == Zonesync.In, "an enter goes as subject 'zone|unit', value 'in'");
        Check(Zonesync.FromDecision(Zonesync.Subject(a), Zonesync.Value(a), out e) && e.ZoneId == "zone-1" && e.UnitId == "u-7" && e.Enter, "and comes back whole");
        Check(Zonesync.FromDecision("zone-1|u-7", Zonesync.Out, out e) && !e.Enter, "an exit is 'out'");
        // Review 2026-12-08, finding 4: the host's conditions verdict travels with the event.
        Zonesync.Event held = a; held.Held = 1; Zonesync.Event not = a; not.Held = -1; not.Enter = false;
        Check(Zonesync.Value(a) == "in" && Zonesync.Value(held) == "in:1" && Zonesync.Value(not) == "out:0", "the value says whether the zone's conditions held on the host ('in:1', 'out:0'), nothing when not known");
        Check(Zonesync.FromDecision("zone-1|u-7", "in:1", out e) && e.Enter && e.Held == 1 && Zonesync.FromDecision("zone-1|u-7", "out:0", out e) && !e.Enter && e.Held == -1
            && Zonesync.FromDecision("zone-1|u-7", "in", out e) && e.Held == 0, "and comes back (an older host's plain 'in' is 'not known')");
        Check(!Zonesync.FromDecision("zone-1|u-7", "in:2", out e) && !Zonesync.FromDecision("zone-1|u-7", "up:1", out e) && !Zonesync.FromDecision("zone-1|u-7", "in:", out e), "a bad verdict is refused");
        Check(Zonesync.ActionsVerdict(true, true, 1) == true && Zonesync.ActionsVerdict(true, true, -1) == false, "a decided call runs the actions by the verdict, without checking again");
        Check(Zonesync.ActionsVerdict(true, true, 0) == null && Zonesync.ActionsVerdict(true, false, 1) == null && Zonesync.ActionsVerdict(false, true, 1) == null,
            "not known, not this call, or the switch off: the game checks its own conditions as before");
        {
            string root = System.IO.Directory.GetCurrentDirectory();
            while (root != null && !System.IO.File.Exists(System.IO.Path.Combine(root, "AGENTS.md"))) root = System.IO.Path.GetDirectoryName(root);
            string part = root == null ? "" : System.IO.File.ReadAllText(System.IO.Path.Combine(root, "src/Game/GameBridge.Zonesync.cs"));
            string main = root == null ? "" : System.IO.File.ReadAllText(System.IO.Path.Combine(root, "src/Main.cs"));
            int send = part.IndexOf("Held = ZoneConditionsHold(zone, unit, enter)", StringComparison.Ordinal), decide = part.IndexOf("Session.DecideHost.Decide(Zonesync.Domain", StringComparison.Ordinal);
            // Second review pass (2026-12-08): the check runs in the AddUnit/RemoveUnit prefix, before the game changes
            // m_Inside, so it puts the unit in (or out) for the check, as the game's own later check would see it.
            Check(part.Contains("changed = enter ? inside.Add(unit) : inside.Remove(unit);") && part.Contains("if (changed) { if (enter) inside.Remove(unit); else inside.Add(unit); }"),
                "the host's condition check sees the zone's units as the game's own check would (unit in on enter, out on exit), and puts them back");
            Check(send > 0 && decide > send && part.Contains("ZoneVerdictSet(_zones[e.ZoneId], U(e.UnitId), e.Enter, e.Held)")
                && main.Contains("\"OnUnitEnter\"") && main.Contains("\"OnUnitExit\"") && HookOwners.Patches.ContainsKey("ZoneEnterActionsPrefix") && HookOwners.Patches["ZoneExitActionsPrefix"] == FeatureSwitches.ZoneHost,
                "the host works the verdict out before sending, the joined copy hands the host's to the game, and the actions hooks are installed and owned by zonehost");
            Check(part.Contains("DecisionVerdict.RollOwn) Once(\"zone-lost|"), "a zone event that came without its value is said once (finding 3)");
        }
        Check(!Zonesync.FromDecision("zone-1|u-7", "maybe", out e) && !Zonesync.FromDecision("zone-1", Zonesync.In, out e) && !Zonesync.FromDecision("|u", Zonesync.In, out e)
            && !Zonesync.FromDecision("a|b|c", Zonesync.In, out e) && !Zonesync.FromDecision(null, Zonesync.In, out e), "anything else is refused");
        Check(Zonesync.Subject(E("z|x", "u", true)) == null && Zonesync.Subject(E("z", "", true)) == null && Zonesync.Subject(E("z", "a,b", true)) == null,
            "an id with a separator, or none, is not sent");
        Check(Zonesync.Subject(E(new string('z', 150), new string('u', 60), true)) == null, "a subject longer than the channel takes is not sent");
        Check(Zonesync.Domain.Length <= Decisions.MaxDomain, "the domain fits the channel");
        Check(Zonesync.Payload(new[] { "b", "a", "b", "c|d" }) == "a,b" && Zonesync.Payload(new string[0]) == "", "an inside set is sorted, once each, without ids that cannot travel");
        Check(Zonesync.Units("a,b").SetEquals(new[] { "a", "b" }) && Zonesync.Units("").Count == 0 && Zonesync.Units(null).Count == 0, "and read back");
    }

    static void Skip()
    {
        Check(Zonesync.SkipLocal(true, true, true, false), "joined, on, host decides: this copy's own enter/exit is skipped");
        Check(!Zonesync.SkipLocal(true, true, true, true), "the host's event run here is not skipped");
        Check(!Zonesync.SkipLocal(false, true, true, false), "the host's copy always decides its own");
        Check(!Zonesync.SkipLocal(true, false, true, false), "switch off: each copy decides its own, as before");
        Check(!Zonesync.SkipLocal(true, true, false, false), "a joined copy that deals its own outcomes decides its own");
    }

    static void Steps()
    {
        Check(Zonesync.Decide(E("z", "u", true), true, true, false, 0) == Zonesync.Step.Run, "enter, not inside here: run");
        Check(Zonesync.Decide(E("z", "u", true), true, true, true, 0) == Zonesync.Step.AlreadyThere, "enter, already inside here (a load filled it): nothing to run");
        Check(Zonesync.Decide(E("z", "u", false), true, true, false, 0) == Zonesync.Step.AlreadyThere, "exit, not inside here: nothing");
        Check(Zonesync.Decide(E("z", "u", false), true, true, true, 0) == Zonesync.Step.Run, "exit, inside here: run");
        Check(Zonesync.Decide(E("z", "u", true), true, false, false, 1) == Zonesync.Step.Wait && Zonesync.Decide(E("z", "u", true), false, false, false, 1) == Zonesync.Step.Wait,
            "a unit or zone not here yet: wait");
        Check(Zonesync.Decide(E("z", "u", true), true, false, false, Zonesync.MaxWaitSeconds) == Zonesync.Step.Drop, "and drop it after the wait");
    }

    sealed class FakeZones : ZoneFollower.IZones
    {
        public readonly Dictionary<string, HashSet<string>> Inside = new Dictionary<string, HashSet<string>>();
        public readonly HashSet<string> Units = new HashSet<string>();
        public readonly List<string> Ran = new List<string>();
        public bool Throw;
        public bool HasZone(string z) { return Inside.ContainsKey(z); }
        public bool HasUnit(string u) { return Units.Contains(u); }
        bool ZoneFollower.IZones.Inside(string z, string u) { return Inside[z].Contains(u); }
        public bool Run(Zonesync.Event e)
        {
            if (Throw) return false;
            Ran.Add(e.ZoneId + (e.Enter ? "+" : "-") + e.UnitId);
            if (e.Enter) Inside[e.ZoneId].Add(e.UnitId); else Inside[e.ZoneId].Remove(e.UnitId);
            return true;
        }
    }

    static void Follow()
    {
        var z = new FakeZones();
        z.Inside["z1"] = new HashSet<string>(); z.Inside["z2"] = new HashSet<string>();
        z.Units.Add("a");
        var f = new ZoneFollower();
        var log = new List<string>();
        f.Add(E("z1", "a", true), 0); f.Add(E("z1", "a", false), 0); f.Add(E("z1", "a", true), 0);
        f.Tick(z, 0, log.Add);
        Check(string.Join(" ", z.Ran) == "z1+a z1-a z1+a" && f.Ran == 3 && f.Pending == 0, "enter, exit, enter of one unit run in the host's order, each once (" + string.Join(" ", z.Ran) + ")");
        f.Tick(z, 1, log.Add);
        Check(z.Ran.Count == 3, "nothing runs twice");
        f.Add(E("z1", "a", true), 2);
        f.Tick(z, 2, log.Add);
        Check(z.Ran.Count == 3 && f.AlreadyThere == 1, "an enter for a unit already inside here runs nothing (no second cutscene)");

        // a unit this copy has not made yet (a script's spawn on its way): its events wait, others go on
        z.Ran.Clear();
        f.Add(E("z2", "b", true), 10); f.Add(E("z2", "b", false), 10); f.Add(E("z2", "a", true), 10);
        f.Tick(z, 10, log.Add);
        Check(string.Join(" ", z.Ran) == "z2+a" && f.Pending == 2, "the missing unit's two events wait, in order; the other unit's runs");
        z.Units.Add("b");
        f.Tick(z, 11, log.Add);
        Check(string.Join(" ", z.Ran) == "z2+a z2+b z2-b" && f.Pending == 0, "once the unit is here both run, enter before exit");

        f.Add(E("z9", "a", true), 20); f.Add(E("z1", "ghost", true), 20);
        f.Tick(z, 21, log.Add);
        Check(f.Pending == 2 && f.Dropped == 0, "a zone or unit missing for a second still waits");
        f.Tick(z, 20 + Zonesync.MaxWaitSeconds, log.Add);
        Check(f.Pending == 0 && f.Dropped == 2 && log.Count == 2 && log.Any(l => l.Contains("no such zone")) && log.Any(l => l.Contains("no such unit")), "after the wait both are dropped, each with a log line saying why");

        z.Throw = true;
        f.Add(E("z1", "a", false), 30);
        f.Tick(z, 30, log.Add);
        Check(f.Failed == 1 && f.Pending == 0, "a run that threw is counted and not retried");
        z.Throw = false;

        var big = new ZoneFollower();
        for (int i = 0; i < Zonesync.MaxPending + 5; i++) big.Add(E("nowhere", "u" + i, true), 0);
        Check(big.Pending == Zonesync.MaxPending && big.Dropped == 5, "the queue is bounded: the oldest go first");
        big.Clear();
        Check(big.Pending == 0, "a load clears what waits");
        Check(f.Report().Contains("ran 6") && f.Report().Contains("dropped 2"), "the report counts (" + f.Report() + ")");
    }

    static void Drift()
    {
        var host = new Dictionary<string, string> { { "z1", "a,b" }, { "z2", "" }, { "z3", "c" } };
        var here = new Dictionary<string, HashSet<string>> {
            { "z1", new HashSet<string> { "a" } }, { "z2", new HashSet<string> { "x" } }, { "z4", new HashSet<string> { "y" } } };
        List<Zonesync.Diff> d = Zonesync.Compare(host, here);
        Check(d.Count == 2 && d[0].Key == "z1|b" && d[0].HostHas && d[1].Key == "z2|x" && !d[1].HostHas, "differences: in on the host only, in here only; zones only one side knows are not compared");
        Check(Zonesync.Compare(null, here).Count == 0 && Zonesync.Compare(host, null).Count == 0, "no records yet: nothing compared");

        var f = new ZoneFollower();
        Check(f.Drift(d, 0).Count == 0, "a difference just seen does not count yet");
        Check(f.Drift(d, Zonesync.DriftSeconds - 0.5).Count == 0, "nor before it has lasted");
        List<Zonesync.Diff> lasting = f.Drift(d, Zonesync.DriftSeconds + 0.1);
        Check(lasting.Count == 2 && f.DriftsSeen == 2, "both have lasted: reported once");
        Check(f.Drift(d, Zonesync.DriftSeconds + 0.2).Count == 0, "and then start again (not reported every frame)");
        f.Drift(new List<Zonesync.Diff>(), 10);
        Check(f.Drift(d, 10.5).Count == 0, "a difference that went away and came back starts its wait again");
        f.Add(E("z1", "b", true), 11);
        Check(f.Drift(d, 20).Count == 1, "a difference with the host's event still waiting here is not drift");
    }

    static void Switch()
    {
        FeatureInfo s = FeatureSwitches.Find(FeatureSwitches.ZoneHost);
        Check(s != null && s.OptIn && s.Side == "both", "switch 'zonehost' exists, opt-in, on both copies");
        Check(s != null && s.MustMatchOnAll && FeatureSwitches.BothCopies.Contains(FeatureSwitches.ZoneHost), "it must match on every copy (a joined copy that skips its own zones needs the host's)");
        Check(HookOwners.Patches.ContainsKey("ZoneAddPrefix") && HookOwners.Patches["ZoneAddPrefix"] == FeatureSwitches.ZoneHost && HookOwners.Patches["ZoneRemovePrefix"] == FeatureSwitches.ZoneHost, "its patches belong to the switch");
    }

    static void Flow(int port)
    {
        var hg = new FakeGame("zs-host"); var cg = new FakeGame("zs-c");
        var host = new Session(hg); var c = new Session(cg);
        bool tableWas = FeatureSwitches.On(FeatureSwitches.Entitytable), recWas = FeatureSwitches.On(FeatureSwitches.RecStream);
        FeatureSwitches.Set(FeatureSwitches.Entitytable, true); FeatureSwitches.Set(FeatureSwitches.RecStream, true);   // the record stream rides on the entity table's tick
        try
        {
            host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
            Until(() => c.Welcomed, 20, host, c);
            // the host decides: enter, exit, enter again of one unit and one zone
            string subject = Zonesync.Subject(E("zone-1", "u-7", true));
            host.DecideHost.Decide(Zonesync.Domain, subject, Zonesync.In, 0);
            host.DecideHost.Decide(Zonesync.Domain, subject, Zonesync.Out, 0);
            host.DecideHost.Decide(Zonesync.Domain, subject, Zonesync.In, 0);
            Until(() => c.DecideStore.ReadyFor(Zonesync.Domain, subject) >= 3, 10, host, c);
            var f = new ZoneFollower();
            for (int frame = 0; frame < 5; frame++)
                foreach (string s in c.DecideStore.ReadySubjects(Zonesync.Domain))
                {
                    DecisionAnswer a = c.DecideStore.Ask(Zonesync.Domain, s, false, 0, 0);
                    Zonesync.Event e;
                    if (a.Verdict == DecisionVerdict.Use && Zonesync.FromDecision(s, a.Value, out e)) f.Add(e, 0);
                }
            var z = new FakeZones(); z.Inside["zone-1"] = new HashSet<string>(); z.Units.Add("u-7");
            f.Tick(z, 0, null);
            Check(string.Join(" ", z.Ran) == "zone-1+u-7 zone-1-u-7 zone-1+u-7", "the joined copy runs the host's three events in order (" + string.Join(" ", z.Ran) + ")");

            // the host's inside sets reach the joined copy on the record stream
            host.PutRecords(Zonesync.RecordType, new[] { new KeyValuePair<string, string>("zone-1", Zonesync.Payload(new[] { "u-7", "u-3" })) });
            Until(() => { string p; return c.RecordsOf(Zonesync.RecordType).TryGetValue("zone-1", out p) && p == "u-3,u-7"; }, 10, host, c);
            Dictionary<string, string> rec = c.RecordsOf(Zonesync.RecordType);
            Check(rec.ContainsKey("zone-1") && rec["zone-1"] == "u-3,u-7", "the host's inside set arrives as a record");
            List<Zonesync.Diff> d = Zonesync.Compare(rec, z.Inside);
            Check(d.Count == 1 && d[0].UnitId == "u-3" && d[0].HostHas, "and the joined copy sees the one unit it lacks");
        }
        finally { c.Stop(); host.Stop(); FeatureSwitches.Set(FeatureSwitches.Entitytable, tableWas); FeatureSwitches.Set(FeatureSwitches.RecStream, recWas); }
    }
}

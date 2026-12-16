using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>
/// twins-taldor-leave (PC run 2026-12-16): the host's exit trigger left Kalikke in its party AND on its lost list
/// (ExCompanions), so out of play there. Every joined copy loaded the host's save three times and each time had her in
/// play, because the game's Player.PostLoad takes party members off the lost list (2.1.7b IL). The roster repair refused
/// ("a companion here that the host ... has lost"), so the copies asked for saves that could not help. src/Lostmark.cs puts
/// the mark back here. Host and three joined players on the in-memory hub (lesson 8); the fake game keeps its lists as the
/// game does (StoryfixFlowTest) and its load applies the PostLoad rule.
/// </summary>
static class LostmarkTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[lostmark] " + what); if (!ok) failed++; }

    static Storyfix.RosterEntry E(string id, string bp, bool inParty, bool lost = false, bool pet = false)
    {
        return new Storyfix.RosterEntry { Id = id, Blueprint = bp, InParty = inParty, Lost = lost, Pet = pet };
    }

    public static int Run()
    {
        failed = 0;
        try { Rule(); Plan(); Flow(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "LOSTMARK PASSED" : "LOSTMARK: " + failed + " FAILED");
        return failed;
    }

    static void Rule()
    {
        var host = new List<Storyfix.RosterEntry> { E("main", "bpM", true), E("kal", "bpK", true, true), E("kan", "bpN", false, true), E("wolf", "bpW", true, true, true) };
        Check(Lostmark.ToMark(host, new[] { E("main", "bpM", true), E("kal", "bpK", true), E("kan", "bpN", false, true) }).SequenceEqual(new[] { "kal" }),
            "in the host's party and lost there, in the party here and not lost: marked");
        Check(Lostmark.ToMark(host, new[] { E("kal", "bpK", false) }).Count == 0, "not in the party here: not marked (the roster repair's other rules decide)");
        Check(Lostmark.ToMark(host, new[] { E("kal", "bpK", true, true) }).Count == 0, "already lost here: nothing to do");
        Check(Lostmark.ToMark(host, new[] { E("kal", "bpOther", true) }).Count == 0, "another blueprint here: not marked");
        Check(Lostmark.ToMark(host, new[] { E("kan", "bpN", true) }).Count == 0, "lost on the host but not in its party (its save carries that): not marked");
        Check(Lostmark.ToMark(host, new[] { E("wolf", "bpW", true) }).Count == 0, "a pet: never marked (it goes with its master)");
        Check(Lostmark.ToMark(null, null).Count == 0, "no lists: nothing");
    }

    static void Plan()
    {
        var host = new List<Storyfix.RosterEntry> { E("main", "bpM", true), E("kal", "bpK", true, true) };
        var p = Storyfix.PlanRoster(host, new List<Storyfix.RosterEntry> { E("main", "bpM", true), E("kal", "bpK", true) }, bp => 0);
        Check(p.Why == null && p.Mark.SequenceEqual(new[] { "kal" }) && p.Recruit.Count == 0, "the roster plan marks Kalikke instead of refusing (" + (p.Why ?? "no refusal") + ")");
        p = Storyfix.PlanRoster(new List<Storyfix.RosterEntry> { E("main", "bpM", true), E("kal", "bpK", false, true) }, new List<Storyfix.RosterEntry> { E("main", "bpM", true), E("kal", "bpK", true) }, bp => 0);
        Check(p.Why != null && p.Mark.Count == 0, "lost on the host and out of its party: still refused, the host's save brings it (" + p.Why + ")");
    }

    sealed class U { public string Id, Bp; public int Level; public bool InParty, Lost; public U Copy() { return (U)MemberwiseClone(); } }

    sealed class Game : RepairFakeGame, IStoryRepair
    {
        public List<U> Units = new List<U>();
        public Game(string n) : base(n) { Patchable = new HashSet<string> { Storyfix.PartyKey, Storyfix.RosterKey, Storyfix.LevelsKey }; }
        IEnumerable<U> InPlay { get { return Units.Where(u => u.InParty && !u.Lost); } }
        U Find(string id) { return Units.FirstOrDefault(u => u.Id == id); }

        /// <summary>A load of the host's save: its lists, then Player.PostLoad takes party members off the lost list.</summary>
        public void LoadFrom(Game g) { Units = g.Units.Select(u => u.Copy()).ToList(); foreach (U u in Units) if (u.InParty) u.Lost = false; }

        public override Dictionary<string, string> GetDigest()
        {
            var d = base.GetDigest();
            d[Storyfix.PartyKey] = string.Join(",", InPlay.Select(u => u.Id).OrderBy(x => x, StringComparer.Ordinal).ToArray());
            d[Storyfix.RosterKey] = string.Join(",", Units.Select(u => Storyfix.RosterToken(u.Id, u.Lost)).OrderBy(x => x, StringComparer.Ordinal).ToArray());
            d[Storyfix.LevelsKey] = InPlay.Sum(u => u.Level).ToString();
            return d;
        }

        public new Dictionary<string, string> GetStoryDetail(ICollection<string> keys)
        {
            var d = new Dictionary<string, string>();
            if (keys.Contains(Storyfix.PartyKey)) Storyfix.PutParty(d, Units.Where(u => u.InParty).Select(u => u.Id));
            if (keys.Contains(Storyfix.PartyKey) || keys.Contains(Storyfix.LevelsKey)) Storyfix.PutControllable(d, InPlay.Select(u => u.Id));
            if (keys.Contains(Storyfix.RosterKey)) Storyfix.PutRoster(d, Units.Select(u => new Storyfix.RosterEntry { Id = u.Id, Blueprint = u.Bp, InParty = u.InParty, Lost = u.Lost }));
            if (keys.Contains(Storyfix.LevelsKey)) Storyfix.PutLevels(d, InPlay.Select(u => new KeyValuePair<string, int>(u.Id, u.Level)));
            return d;
        }

        public new ICollection<string> ApplyStoryDetail(ICollection<string> keys, Dictionary<string, string> v)
        {
            Applies++;
            var refused = new List<string>();
            foreach (string key in Storyfix.ApplyOrder(keys))
            {
                string why = key == Storyfix.RosterKey ? Roster(v) : key == Storyfix.PartyKey || key == Storyfix.LevelsKey ? InPlayLeft(v) : "not here";
                if (why != null) { refused.Add(key); Log("Co-op: " + key + " not corrected in place: " + why); }
            }
            return refused;
        }

        string Roster(Dictionary<string, string> v)
        {
            string why;
            List<Storyfix.RosterEntry> host = Storyfix.ReadRoster(v, out why);
            if (host == null) return why;
            var here = Units.Select(u => new Storyfix.RosterEntry { Id = u.Id, Blueprint = u.Bp, InParty = u.InParty, Lost = u.Lost }).ToList();
            Storyfix.RosterPlan plan = Storyfix.PlanRoster(host, here, bp => Units.Count(u => u.Lost && u.Bp == bp));
            if (plan.Why != null) return plan.Why;
            foreach (string id in plan.Mark) Find(id).Lost = true;   // as GameBridge.Repair.cs: ExCompanions.Add
            return Storyfix.InPlayLeft(host.Select(x => Storyfix.RosterToken(x.Id, x.Lost)).ToList(), Units.Select(x => Storyfix.RosterToken(x.Id, x.Lost)).ToList(), null);
        }

        string InPlayLeft(Dictionary<string, string> v)
        {
            return Storyfix.InPlayLeft(Storyfix.ReadControllable(v), InPlay.Select(u => u.Id).ToList(), null);
        }
    }

    static void Flow()
    {
        var hg = new Game("lm-host");
        hg.Units = new List<U> {
            new U { Id = "main", Bp = "bpM", Level = 4, InParty = true },
            new U { Id = "amiri", Bp = "bpA", Level = 5, InParty = true },
            new U { Id = "kal", Bp = "bpK", Level = 5, InParty = true },
        };
        var host = new Session(hg) { ReadySaveMinutes = 0 };
        var hub = new PartyHub();
        host.StartHost(hub, "H", "hosting");
        var all = new List<Session> { host };
        var gs = new List<Game>();
        var cs = new List<Session>();
        for (int i = 0; i < 3; i++)
        {
            var g = new Game("lm-c" + i);
            g.LoadFrom(hg);
            Game me = g;
            g.OnLoad = () => me.LoadFrom(hg);
            var s = new Session(g);
            s.Join(hub.Connect(), "P" + (i + 2), "joining");
            all.Add(s); cs.Add(s); gs.Add(g);
        }
        Action<double> step = sec => { for (double e = 0; e < sec; e += 0.05) foreach (Session s in all) s.Update(0.05f); };
        for (double e = 0; e < 20 && !cs.All(s => s.Welcomed); e += 0.25) step(0.25);
        step(12);
        Check(cs.All(s => s.Welcomed && s.LastStateCheck != null && s.LastStateCheck.StartsWith("State check: in step")), "three joined, in step (" + string.Join(" | ", cs.Select(s => s.LastStateCheck ?? "none").ToArray()) + ")");
        int loadsBefore = gs.Sum(g => g.Loads);

        // The host's exit trigger: Kalikke on the lost list, still in its party list (out of play there).
        hg.Units.First(u => u.Id == "kal").Lost = true;
        step(120);
        Check(cs.All(s => s.LastStateCheck != null && s.LastStateCheck.StartsWith("State check: in step")),
            "4 copies: every joined copy in step with the host after its trip home (" + string.Join(" | ", cs.Select(s => s.LastStateCheck ?? "none").ToArray()) + ")");
        Check(gs.All(g => g.Units.First(u => u.Id == "kal").Lost), "Kalikke is on each joined copy's lost list, as on the host");
        Check(gs.Sum(g => g.Loads) - loadsBefore <= 3, "no copy keeps loading saves that cannot help (" + (gs.Sum(g => g.Loads) - loadsBefore) + " loads on 3 copies)");
        foreach (Session s in all) s.Stop();
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>
/// #483 follow-up: the in-place repairs of story.party, story.roster and story.levels over a real session, on a fake game
/// that keeps its character lists the way the game does (2.1.7b IL, Player.AddCharacterToLists): AllCharacters keeps
/// lost companions; ControllableCharacters, what story.party and story.levels are made of, holds only units in the game
/// and not lost. "Old" repairs do what 0.9.2 did (and said done); the session must not count them done, because the
/// key still differs (game run 2026-12-02: "done" 2, fell back 7). "New" repairs follow the rules of src/Storyfix.cs as
/// GameBridge.Repair.cs does. Ports 12760-12769.
/// </summary>
static class StoryfixFlowTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[storyfix-flow] " + what); if (!ok) failed++; }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.5) { foreach (var x in s) x.Update(0.5f); TW.Nap(6); } }

    sealed class U { public string Id, Bp; public int Level; public bool InParty, InGame = true, Lost; public U Copy() { return (U)MemberwiseClone(); } }

    /// <summary>The fake game: the game's list rules, and the three repairs in either the 0.9.2 way or the new one.</summary>
    sealed class Game : RepairFakeGame, IStoryRepair {
        public bool Old;                 // repair as 0.9.2 did
        public bool HideRepairOnce;      // the next repair shows in the state summary one summary late (a change the game makes a frame later)
        int HideChanges;
        public List<U> Units = new List<U>();
        public Dictionary<string, string> Plans = new Dictionary<string, string>();   // host: "lp:" entries (Storyfix.PlanBook)
        Dictionary<string, string> _shown;

        public Game(string n) : base(n) { Patchable = new HashSet<string> { Storyfix.PartyKey, Storyfix.RosterKey, Storyfix.LevelsKey }; }

        IEnumerable<U> InPlay { get { return Units.Where(u => u.InGame && !u.Lost); } }
        U Find(string id) { return Units.FirstOrDefault(u => u.Id == id); }
        public void CopyFrom(Game g) { Units = g.Units.Select(u => u.Copy()).ToList(); }

        Dictionary<string, string> Fresh()
        {
            var d = base.GetDigest();
            d[Storyfix.PartyKey] = string.Join(",", InPlay.Select(u => u.Id).OrderBy(x => x, StringComparer.Ordinal).ToArray());
            d[Storyfix.RosterKey] = string.Join(",", Units.Select(u => Storyfix.RosterToken(u.Id, u.Lost)).OrderBy(x => x, StringComparer.Ordinal).ToArray());
            d[Storyfix.LevelsKey] = InPlay.Sum(u => u.Level).ToString();
            return d;
        }
        public override Dictionary<string, string> GetDigest()
        {
            if (HideChanges > 0 && _shown != null) { HideChanges--; return new Dictionary<string, string>(_shown); }
            _shown = Fresh();
            return new Dictionary<string, string>(_shown);
        }

        public new Dictionary<string, string> GetStoryDetail(ICollection<string> keys)
        {
            var d = new Dictionary<string, string>();
            if (keys.Contains(Storyfix.PartyKey)) Storyfix.PutParty(d, Units.Where(u => u.InParty).Select(u => u.Id));
            if (keys.Contains(Storyfix.PartyKey) || keys.Contains(Storyfix.LevelsKey)) Storyfix.PutControllable(d, InPlay.Select(u => u.Id));
            if (keys.Contains(Storyfix.RosterKey)) Storyfix.PutRoster(d, Units.Select(u => new Storyfix.RosterEntry { Id = u.Id, Blueprint = u.Bp, InParty = u.InParty, Lost = u.Lost }));
            if (keys.Contains(Storyfix.LevelsKey)) { Storyfix.PutLevels(d, InPlay.Select(u => new KeyValuePair<string, int>(u.Id, u.Level))); foreach (var kv in Plans) d[kv.Key] = kv.Value; }
            return d;
        }

        public new ICollection<string> ApplyStoryDetail(ICollection<string> keys, Dictionary<string, string> v)
        {
            Applies++;
            if (HideRepairOnce) { HideRepairOnce = false; _shown = Fresh(); HideChanges = 1; }   // the summary before this repair, once more
            var refused = new List<string>();
            foreach (string key in Storyfix.ApplyOrder(keys))
            {
                string why = key == Storyfix.PartyKey ? Party(v) : key == Storyfix.RosterKey ? Roster(v) : key == Storyfix.LevelsKey ? Levels(v) : "not here";
                if (why != null) { refused.Add(key); Log("Co-op: " + key + " not corrected in place: " + why); }
            }
            return refused;
        }

        string Party(Dictionary<string, string> v)
        {
            string why;
            List<string> ids = Storyfix.ReadParty(v, out why);
            if (ids == null) return why;
            if (Old) { foreach (U u in Units) u.InParty = ids.Contains(u.Id); Log("Co-op: party corrected in place to the host's: " + string.Join(", ", ids.ToArray())); return null; }
            Partyask.Plan plan = Partyask.TargetPlan(v["party"], Units.Where(u => u.InParty).Select(u => u.Id), id => Find(id) != null, "the state check");
            if (plan.Step == Partyask.Step.LeaveToCheck) return plan.Why;
            if (plan.Step == Partyask.Step.Restore)
            {
                why = Storyfix.PartyBlocked(plan.Ids, id => Find(id).Lost, null, null);
                if (why != null) return why;
                foreach (U u in Units) u.InParty = plan.Ids.Contains(u.Id);
            }
            foreach (U u in Units.Where(u => u.InParty && !u.InGame)) u.InGame = true;   // as BringPartyIntoPlay
            why = Storyfix.InPlayLeft(Storyfix.ReadControllable(v), InPlay.Select(u => u.Id).ToList(), null);
            return why == null ? null : "after the change, still not as on the host: " + why;
        }

        string Roster(Dictionary<string, string> v)
        {
            string why;
            List<Storyfix.RosterEntry> host = Storyfix.ReadRoster(v, out why);
            if (host == null) return why;
            if (Old) return null;   // 0.9.2: every host id is in AllCharacters here (the lost one too), so nothing to recruit
            var here = Units.Select(u => new Storyfix.RosterEntry { Id = u.Id, Blueprint = u.Bp, InParty = u.InParty, Lost = u.Lost }).ToList();
            Storyfix.RosterPlan plan = Storyfix.PlanRoster(host, here, bp => Units.Count(u => u.Lost && u.Bp == bp));
            if (plan.Why != null) return plan.Why;
            foreach (var e in plan.Recruit) { U u = Find(e.Id); u.Lost = false; u.InParty = false; u.InGame = false; }   // Recruit, AddToParty false: to the reserve
            return Storyfix.InPlayLeft(host.Select(x => Storyfix.RosterToken(x.Id, x.Lost)).ToList(), Units.Select(x => Storyfix.RosterToken(x.Id, x.Lost)).ToList(), null);
        }

        string Levels(Dictionary<string, string> v)
        {
            string why;
            Dictionary<string, int> host = Storyfix.ReadLevels(v, out why);
            if (host == null) return why;
            Func<IEnumerable<U>> pool = () => Old ? Units : InPlay;   // 0.9.2 looked a unit up among all characters
            Storyfix.LevelsPlan plan = Storyfix.PlanLevels(host, id => { U u = pool().FirstOrDefault(x => x.Id == id); return u == null ? -1 : u.Level; },
                (id, l) => { bool drop; return Storyfix.ReadPlan(v, id, l, out drop) != null; }, 0);
            if (plan.Why != null) return plan.Why;
            foreach (var s in plan.Steps) Find(s.Id).Level = s.To;
            if (Old) return null;
            return Storyfix.LevelsLeft(host, InPlay.ToDictionary(u => u.Id, u => u.Level), null);
        }
    }

    static List<U> StartUnits() {
        return new List<U> {
            new U { Id = "main", Bp = "bpMain", Level = 4, InParty = true },
            new U { Id = "linzi", Bp = "bpLinzi", Level = 5, InParty = true },
            new U { Id = "tartuccio", Bp = "bpTart", Level = 3, InParty = true },
        };
    }

    public static int Run() {
        failed = 0;
        try {
            Flow(12760, true, "roster", "0.9.2 repairs, a companion lost here");
            Flow(12762, false, "roster", "new repairs, a companion lost here");
            Flow(12764, true, "party", "0.9.2 repairs, a member sent out of the game to the reserve here");
            Flow(12766, false, "party", "new repairs, a member sent out of the game to the reserve here");
            Flow(12768, false, "levels", "new repairs, a missed level-up");
            Late(12770);
        }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "STORYFIX-FLOW PASSED" : "STORYFIX-FLOW: " + failed + " FAILED");
        return failed;
    }

    static void Flow(int port, bool old, string brk, string tag) {
        var hg = new Game("sfh-" + port); var cg = new Game("sfc-" + port) { Old = old };
        hg.Units = StartUnits(); cg.CopyFrom(hg);
        cg.OnLoad = () => cg.CopyFrom(hg);
        var sh = new Session(hg); var sc = new Session(cg);
        try {
            sh.StartHost(port, "H"); sc.Join("127.0.0.1", port, "C"); Fast(16, sh, sc);
            Check(sc.LastStateCheck != null && sc.LastStateCheck.StartsWith("State check: in step") && cg.Loads == 0, tag + ": starts in step (" + sc.LastStateCheck + ")");
            U linzi = cg.Units.First(u => u.Id == "linzi");
            if (brk == "roster") { linzi.Lost = true; linzi.InParty = false; linzi.InGame = false; }   // the game's Unrecruit
            else if (brk == "party") { linzi.InParty = false; linzi.InGame = false; }                  // Player.RemoveCompanion(unit, false)
            else { U h = hg.Units.First(u => u.Id == "linzi"); h.Level = 6; hg.Plans[Storyfix.PlanKey("linzi", 6)] = "0|{plan}"; }
            Fast(45, sh, sc);
            var f = sc.StoryFixes;
            string line = f.Line();
            var keys = brk == "roster" ? new[] { Storyfix.RosterKey, Storyfix.PartyKey, Storyfix.LevelsKey } : brk == "party" ? new[] { Storyfix.PartyKey, Storyfix.LevelsKey } : new[] { Storyfix.LevelsKey };
            if (old) {
                // Before the fix the session counted these as done and the bot's storyfix-done passed while the host's save was loaded.
                Check(cg.Loads >= 1, tag + ": the difference stays after the 0.9.2 repair and the host's save is loaded (" + cg.Loads + " loads)");
                Check(keys.Where(k => k != Storyfix.RosterKey).All(k => f.AppliedOf(k) >= 1 && f.DoneOf(k) == 0 && f.UnverifiedOf(k) >= 1),
                    tag + ": applied but never counted done, counted as still differing (" + line + ")");
                Check(cg.Logs.Any(l => l.StartsWith("Co-op: story.party was corrected in place but still differs (host=")), tag + ": the log says the correction did not take, with both values");
                if (brk == "roster") Check(f.TriedOf(Storyfix.RosterKey) >= 1, tag + ": story.roster now differs too (lost companions are marked), so the roster repair is asked for (" + line + ")");
            } else {
                Check(cg.Loads == 0, tag + ": corrected in place, no save loaded (" + cg.Loads + " loads; " + line + ")");
                Check(keys.All(k => f.DoneOf(k) >= 1 && f.FellBackOf(k) == 0 && f.UnverifiedOf(k) == 0), tag + ": every key counted done, none still differing, no fallback (" + line + ")");
                Check(sc.LastStateCheck.StartsWith("State check: in step"), tag + ": in step afterwards (" + sc.LastStateCheck + ")");
                if (brk != "levels") Check(linzi.InParty && linzi.InGame && !linzi.Lost, tag + ": Linzi is in the party and in play again");
                if (brk == "roster") Check(sc.StoryRepairsAsked == 1, tag + ": one ask for roster, party and levels together (" + sc.StoryRepairsAsked + ")");
            }
        } finally { sh.Stop(); sc.Stop(); }
    }

    /// <summary>A repair the game shows only a frame later: not done at once, done at the next check, and no second try.</summary>
    static void Late(int port) {
        var hg = new Game("sfl-h"); var cg = new Game("sfl-c");
        hg.Units = StartUnits(); cg.CopyFrom(hg); cg.OnLoad = () => cg.CopyFrom(hg);
        var sh = new Session(hg); var sc = new Session(cg);
        try {
            sh.StartHost(port, "H"); sc.Join("127.0.0.1", port, "C"); Fast(16, sh, sc);
            U linzi = cg.Units.First(u => u.Id == "linzi"); linzi.InParty = false; linzi.InGame = false;
            cg.HideRepairOnce = true;
            Fast(45, sh, sc);
            var f = sc.StoryFixes;
            Check(cg.Loads == 0 && f.DoneOf(Storyfix.PartyKey) == 1 && f.UnverifiedOf(Storyfix.PartyKey) == 0 && sc.StoryRepairsAsked == 1,
                "a correction seen only at the next check counts done then, once, with no second ask and no save (" + f.Line() + ", asks " + sc.StoryRepairsAsked + ", loads " + cg.Loads + ")");
            Check(cg.Logs.Any(l => l.Contains("applied but not yet in step: ") && l.Contains("story.party (host=")) && cg.Logs.Any(l => l == "Co-op: story.party is in step after the correction in place"),
                "the log says it was not in step at once and was at the next check (" + string.Join(" | ", cg.Logs.Where(l => l.Contains("story")).ToArray()) + ")");
        } finally { sh.Stop(); sc.Stop(); }
    }
}

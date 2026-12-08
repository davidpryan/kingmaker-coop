using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>
/// Thread "restdrift" (src/Restdrift.cs): the random encounter timers, the camp state and the companion stories are
/// compared in the state check and corrected in place from the host's detail, with a host and three joined players.
/// The fake game keeps the three values the way GameBridge.Restdrift.cs reads and writes them. Ports 13800-13809.
/// </summary>
static class RestdriftTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[restdrift] " + what); if (!ok) failed++; }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.5) { foreach (var x in s) x.Update(0.5f); TW.Nap(6); } }

    const long H = TimeSpan.TicksPerHour;

    /// <summary>A copy's state of this part, as GameBridge.Restdrift.cs reads it from the game.</summary>
    sealed class Game : RepairFakeGame, IStoryRepair {
        public Restdrift.Encounters Enc = new Restdrift.Encounters();
        public Restdrift.Camp Camp = new Restdrift.Camp();
        public List<string> Stories = new List<string>();
        /// <summary>Blueprints this game does not have (a DLC it lacks): not written, noted as absent.</summary>
        public HashSet<string> Missing = new HashSet<string>();
        public readonly Restdrift.Absent Absent = new Restdrift.Absent();
        public bool RefuseCamp;   // this copy cannot write the camp state

        public Game(string n) : base(n) { Patchable = new HashSet<string>(Restdrift.StoryKeys); }

        public void CopyFrom(Game g) {
            Enc = new Restdrift.Encounters { Seq = g.Enc.Seq, CampTicks = g.Enc.CampTicks, Regions = new SortedDictionary<int, long>(g.Enc.Regions) };
            Camp = new Restdrift.Camp { Extra = g.Camp.Extra.Where(x => !Missing.Contains(x)).ToList(), Recipes = g.Camp.Recipes.ToList() };
            foreach (var kv in g.Camp.Banters) Camp.Banters[kv.Key] = kv.Value;
            Stories = g.Stories.Where(x => !Missing.Contains(x)).ToList();
        }

        public override Dictionary<string, string> GetDigest() {
            var d = base.GetDigest();
            d[Restdrift.EncountersKey] = Restdrift.EncountersText(Enc);
            d[Restdrift.CampKey] = Restdrift.CampText(Absent.Fold(Camp));
            d[Restdrift.StoriesKey] = Restdrift.StoriesText(Absent.FoldStories(Stories));
            d[Restdrift.VendorsKey] = "tables=1;goods=3;h=" + Name;   // report only: differs on every copy, never counts
            return d;
        }

        public new Dictionary<string, string> GetStoryDetail(ICollection<string> keys) {
            DetailsGiven++;
            var d = new Dictionary<string, string>();
            if (keys.Contains(Restdrift.EncountersKey)) Restdrift.PutEncounters(d, Enc);
            if (keys.Contains(Restdrift.CampKey)) Restdrift.PutCamp(d, Camp);
            if (keys.Contains(Restdrift.StoriesKey)) Restdrift.PutStories(d, Stories);
            return d;
        }

        public new ICollection<string> ApplyStoryDetail(ICollection<string> keys, Dictionary<string, string> v) {
            Applies++;
            var refused = new List<string>();
            foreach (string key in keys) {
                string why = null;
                if (key == Restdrift.EncountersKey) {
                    var host = Restdrift.ReadEncounters(v, out why);
                    if (host != null) Enc = host;
                } else if (key == Restdrift.CampKey) {
                    var host = Restdrift.ReadCamp(v, out why);
                    if (RefuseCamp) why = "refused here";
                    else if (host != null) {
                        Absent.Clear("enc");
                        Camp = new Restdrift.Camp { Recipes = host.Recipes.ToList(), Banters = host.Banters };
                        foreach (string g in host.Extra) if (Missing.Contains(g)) Absent.Note("enc", g); else Camp.Extra.Add(g);
                    }
                } else if (key == Restdrift.StoriesKey) {
                    var host = Restdrift.ReadStories(v, out why);
                    if (host != null) {
                        Absent.Clear("story");
                        var plan = Restdrift.PlanList(host, Stories);
                        foreach (string g in plan.Remove) Stories.Remove(g);
                        foreach (string g in plan.Add) if (Missing.Contains(g)) Absent.Note("story", g); else Stories.Add(g);
                    }
                } else why = "not here";
                if (why != null) { refused.Add(key); Log("Co-op: " + key + " not corrected in place: " + why); }
            }
            return refused;
        }
    }

    static Game HostGame(string n) {
        var g = new Game(n);
        g.Enc.Seq = 2; g.Enc.CampTicks = 30 * H; g.Enc.Regions[1] = 12 * H; g.Enc.Regions[5] = 40 * H;
        g.Camp.Extra.AddRange(new[] { "encB", "encA" }); g.Camp.Recipes.Add("rec1"); g.Camp.Banters["ban1"] = 2; g.Camp.Banters["ban2"] = 1;
        g.Stories.AddRange(new[] { "storyLinzi1", "storyValerie1" });
        return g;
    }

    public static int Run() {
        failed = 0;
        try {
            Texts();
            Plans();
            Flow(13800);
            Clocks(13802);
            AbsentHere(13804);
            Refused(13806);
            SwitchOff(13808);
        }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "RESTDRIFT PASSED" : "RESTDRIFT: " + failed + " FAILED");
        return failed;
    }

    static void Texts() {
        var e = new Restdrift.Encounters { Seq = 3, CampTicks = 120 * H + H / 2 };
        e.Regions[5] = 50 * H; e.Regions[1] = 100 * H;
        string t = Restdrift.EncountersText(e);
        Check(t == "seq=3;camp=120.5;r=1@100.0,5@50.0", "story.encounters: run, last camp encounter and region times in game hours, regions in order (" + t + ")");
        Check(Restdrift.EncountersText(new Restdrift.Encounters()) == "seq=0;camp=0.0;r=", "no encounter yet: zeros and no regions");
        Check(Restdrift.Same(Restdrift.EncountersKey, t, "seq=3;camp=121.0;r=1@100.9,5@49.4"), "times within an hour are the same (each copy stamps an encounter with its own clock)");
        Check(!Restdrift.Same(Restdrift.EncountersKey, t, "seq=3;camp=122.0;r=1@100.0,5@50.0"), "a camp encounter two hours apart differs");
        Check(!Restdrift.Same(Restdrift.EncountersKey, t, "seq=4;camp=120.5;r=1@100.0,5@50.0"), "one more normal encounter in the run differs (the next hard-encounter chance)");
        Check(!Restdrift.Same(Restdrift.EncountersKey, t, "seq=3;camp=120.5;r=1@100.0"), "a region with no time here differs");
        Check(!Restdrift.Same(Restdrift.EncountersKey, t, "seq=3;camp=120.5;r=1@100.0,6@50.0"), "a time in another region differs");
        Check(!Restdrift.Same(Restdrift.EncountersKey, t, "") && !Restdrift.Same(Restdrift.EncountersKey, t, "garbage"), "an empty or unreadable value differs");
        Check(Restdrift.Same(Restdrift.CampKey, "enc=0;rec=0;ban=0", "enc=0;rec=0;ban=0") && !Restdrift.Same(Restdrift.CampKey, "enc=0;rec=0;ban=0", "enc=0;rec=0;ban=1:x"), "other keys compare exactly");

        var d = new Dictionary<string, string>(); string why;
        Restdrift.PutEncounters(d, e);
        var back = Restdrift.ReadEncounters(d, out why);
        Check(back != null && Restdrift.EncountersText(back) == t && back.CampTicks == e.CampTicks, "the encounter detail reads back exactly, ticks and all (" + why + ")");
        Check(Restdrift.ReadEncounters(new Dictionary<string, string>(), out why) == null && why.Contains("no encounter timers"), "no detail: refused with a reason");
        d["re.r"] = "1=x";
        Check(Restdrift.ReadEncounters(d, out why) == null && why.Contains("region"), "an unreadable region time: refused (" + why + ")");

        var c = new Restdrift.Camp { Extra = { "b", "a" }, Recipes = { "r" } }; c.Banters["x"] = 2;
        string ct = Restdrift.CampText(c);
        Check(ct.StartsWith("enc=2:") && ct.Contains(";rec=1:") && ct.Contains(";ban=1:"), "story.camp: counts and short prints of the three lists (" + ct + ")");
        Check(ct == Restdrift.CampText(new Restdrift.Camp { Extra = { "a", "b" }, Recipes = { "r" }, Banters = c.Banters }), "the order of the camp encounters does not change the print");
        var c3 = new Restdrift.Camp { Extra = c.Extra, Recipes = c.Recipes }; c3.Banters["x"] = 3;
        Check(ct != Restdrift.CampText(c3), "a banter played once more changes the print");
        d.Clear(); Restdrift.PutCamp(d, c);
        var cb = Restdrift.ReadCamp(d, out why);
        Check(cb != null && cb.Extra.SequenceEqual(new[] { "b", "a" }) && cb.Recipes.SequenceEqual(new[] { "r" }) && cb.Banters["x"] == 2, "the camp detail reads back with the host's order of camp encounters");
        d["camp.b"] = "x";
        Check(Restdrift.ReadCamp(d, out why) == null && why.Contains("banter"), "an unreadable banter count: refused (" + why + ")");
        Check(Restdrift.StoriesText(new string[0]) == "0" && Restdrift.StoriesText(new[] { "s2", "s1" }) == Restdrift.StoriesText(new[] { "s1", "s2", "s1" }), "story.compstories: \"0\" when none; order and repeats do not matter");

        var tables = new List<KeyValuePair<string, IEnumerable<KeyValuePair<string, int>>>> {
            new KeyValuePair<string, IEnumerable<KeyValuePair<string, int>>>("t1", new[] { new KeyValuePair<string, int>("i1", 2), new KeyValuePair<string, int>("i1", 1), new KeyValuePair<string, int>("i2", 4) }) };
        string vt = Restdrift.VendorsText(tables);
        Check(vt.StartsWith("tables=1;goods=7;h="), "info.vendors: tables, goods (stacks added up) and a print (" + vt + ")");
        Check(Session.IsReportOnly(Restdrift.VendorsKey), "info.vendors is report only: trading takes the host's goods anyway");
        Check(Restdrift.StoryKeys.All(k => k.StartsWith("story.")) && Restdrift.StoryKeys.All(Restdrift.IsStoryKey) && !Restdrift.IsStoryKey("story.flags"), "the three keys are story keys of this part, and only they");
    }

    static void Plans() {
        var p = Restdrift.PlanList(new[] { "a", "b", "c" }, new[] { "c", "d", "a" });
        Check(p.Add.SequenceEqual(new[] { "b" }) && p.Remove.SequenceEqual(new[] { "d" }) && p.ToString() == "+1 -1", "a list plan: what the host has and this copy lacks, and the reverse");
        Check(Restdrift.PlanList(new[] { "a" }, new[] { "a" }).Nothing, "the same list: nothing to do");
        var abs = new Restdrift.Absent();
        abs.Note("ban", "dlcBanter", 4); abs.Note("enc", "dlcEnc"); abs.Note("story", "dlcStory");
        var here = new Restdrift.Camp { Extra = { "e" } };
        var folded = abs.Fold(here);
        Check(folded.Extra.Contains("dlcEnc") && folded.Banters["dlcBanter"] == 4 && !here.Extra.Contains("dlcEnc"), "absent blueprints count as present in this copy's value, with the host's banter count; the state itself is untouched");
        Check(abs.FoldStories(new[] { "s" }).SequenceEqual(new[] { "s", "dlcStory" }) && abs.Count == 3, "absent stories count as unlocked here");
        abs.Clear("ban");
        Check(abs.Count == 2 && !abs.Fold(here).Banters.ContainsKey("dlcBanter"), "a kind is forgotten before a fresh correction notes it again");
        string line = Restdrift.Line(Restdrift.CampKey, new[] { "recipes +1 -0" }, 2);
        Check(line == "Co-op: story.camp corrected in place from the host's: recipes +1 -0 (2 of the host's blueprint(s) are not in this game; counted as present)", "the log line (" + line + ")");
    }

    sealed class Table { public Game HG; public Session SH; public List<Game> CG = new List<Game>(); public List<Session> SC = new List<Session>();
        public Session[] All { get { return new[] { SH }.Concat(SC).ToArray(); } }
        public void Stop() { foreach (var s in All) s.Stop(); } }

    /// <summary>A host and three joined players, in step with the host's state of this part.</summary>
    static Table Start(int port, Action<Game> setup = null) {
        var t = new Table { HG = HostGame("rdh-" + port) };
        t.SH = new Session(t.HG); t.SH.StartHost(port, "H");
        for (int i = 0; i < 3; i++) {
            var g = new Game("rdc" + i + "-" + port);
            if (setup != null) setup(g);
            g.CopyFrom(t.HG);
            Game hg = t.HG; g.OnLoad = () => g.CopyFrom(hg);
            var s = new Session(g);
            t.CG.Add(g); t.SC.Add(s);
            s.Join("127.0.0.1", port, "C" + i);
        }
        Fast(16, t.All);
        return t;
    }

    static bool InStep(Session s) { return s.LastStateCheck != null && s.LastStateCheck.StartsWith("State check: in step"); }

    /// <summary>Each joined copy drifted in another value (a missed encounter, a banter of its own, a story the host locked).</summary>
    static void Flow(int port) {
        var t = Start(port);
        try {
            Check(t.SC.All(InStep) && t.CG.All(g => g.Loads == 0), "four copies start in step (" + string.Join(" | ", t.SC.Select(s => s.LastStateCheck).ToArray()) + ")");
            t.HG.Enc.Seq = 3; t.HG.Enc.Regions[5] = 52 * H;       // the host had an encounter in region 5 the others did not run
            t.CG[0].Enc = new Restdrift.Encounters { Seq = 3, CampTicks = 30 * H, Regions = new SortedDictionary<int, long> { { 1, 12 * H }, { 5, 52 * H } } };   // player 1 did follow it
            t.CG[1].Camp.Banters["ban1"] = 3;                      // player 2 played a banter of its own
            t.CG[2].Stories.Remove("storyValerie1");               // player 3 missed a story's unlock
            t.HG.Camp.Recipes.Add("rec2");                         // and the host learnt a recipe the others did not
            Fast(45, t.All);
            Check(t.CG.All(g => g.Loads == 0), "every difference corrected in place, no save loaded (" + string.Join(",", t.CG.Select(g => g.Loads.ToString()).ToArray()) + ")");
            Check(t.SC.All(InStep), "all three joined copies in step afterwards (" + string.Join(" | ", t.SC.Select(s => s.LastStateCheck).ToArray()) + ")");
            Check(t.CG.All(g => g.Enc.Seq == 3 && g.Enc.Regions[5] == 52 * H && g.Camp.Recipes.Contains("rec2") && g.Camp.Banters["ban1"] == 2 && g.Stories.Contains("storyValerie1")),
                "each copy has the host's timers, recipes, banter counts and stories");
            Check(t.SC.All(s => s.StoryFixes.DoneOf(Restdrift.CampKey) >= 1 && s.StoryFixes.FellBackOf(Restdrift.CampKey) == 0), "story.camp counted done on every copy, never fell back (" + string.Join(" | ", t.SC.Select(s => s.StoryFixes.Line()).ToArray()) + ")");
            Check(t.SC[1].StoryFixes.DoneOf(Restdrift.EncountersKey) >= 1 && t.SC[2].StoryFixes.DoneOf(Restdrift.StoriesKey) >= 1 && t.SC[0].StoryFixes.TriedOf(Restdrift.EncountersKey) == 0,
                "only the copies that differed asked for the encounters and stories (" + t.SC[0].StoryFixes.Line() + ")");
            Check(t.SC.All(s => !s.LastStateCheck.Contains(Restdrift.VendorsKey)), "info.vendors differs on every copy but is never counted");
        } finally { t.Stop(); }
    }

    /// <summary>The joined copies' clocks stamp encounters a little apart: no repair, no save.</summary>
    static void Clocks(int port) {
        var t = Start(port);
        try {
            foreach (var g in t.CG) { g.Enc.CampTicks += H / 2; g.Enc.Regions[1] -= H / 3; }
            Fast(25, t.All);
            Check(t.SC.All(InStep) && t.SC.All(s => s.StoryRepairsAsked == 0) && t.CG.All(g => g.Loads == 0),
                "times within an hour of the host's: in step, nothing asked, nothing loaded (" + string.Join(" | ", t.SC.Select(s => s.LastStateCheck).ToArray()) + ")");
        } finally { t.Stop(); }
    }

    /// <summary>A blueprint the host has that one joined game lacks (a DLC): one correction, then in step, no save loop.</summary>
    static void AbsentHere(int port) {
        var t = Start(port, g => { if (g.Name.StartsWith("rdc1")) g.Missing.Add("dlcStory"); });
        try {
            t.HG.Stories.Add("dlcStory"); t.HG.Camp.Extra.Add("encC");
            Fast(45, t.All);
            Game lacking = t.CG[1];
            Check(lacking.Loads == 0 && InStep(t.SC[1]) && !lacking.Stories.Contains("dlcStory") && lacking.Absent.Of("story").Contains("dlcStory"),
                "the copy without the DLC notes the story as absent, counts it as present, and is in step with no save (" + t.SC[1].LastStateCheck + ", loads " + lacking.Loads + ")");
            Check(t.SC[1].StoryRepairsAsked <= 2, "and does not ask again and again (" + t.SC[1].StoryRepairsAsked + " asks)");
            Check(t.CG[0].Stories.Contains("dlcStory") && t.CG[2].Stories.Contains("dlcStory") && t.CG.All(g => g.Camp.Extra.Contains("encC")), "the others unlock it; everyone takes the camp encounter");
        } finally { t.Stop(); }
    }

    /// <summary>A copy that cannot write the camp state falls back to the host's save, as any refused story key.</summary>
    static void Refused(int port) {
        var t = Start(port, g => { if (g.Name.StartsWith("rdc2")) g.RefuseCamp = true; });
        try {
            t.HG.Camp.Banters["ban3"] = 1;
            Fast(60, t.All);
            Check(t.CG[2].Loads >= 1 && InStep(t.SC[2]), "refused in place: the host's save is loaded and the copy is in step (" + t.CG[2].Loads + " loads)");
            Check(t.SC[0].StoryFixes.DoneOf(Restdrift.CampKey) >= 1 && t.SC[1].StoryFixes.DoneOf(Restdrift.CampKey) >= 1 && t.SC[0].StoryFixes.FellBackOf(Restdrift.CampKey) == 0,
                "the copies that could write it corrected it in place first (the host's save then goes to every copy, as for any save) (" + t.SC[0].StoryFixes.Line() + ")");
        } finally { t.Stop(); }
    }

    /// <summary>Switch off on the joined copies: the differences are notes only, nothing asked, nothing loaded.</summary>
    static void SwitchOff(int port) {
        FeatureSwitches.Set(FeatureSwitches.RestDrift, false);
        try {
            var t = Start(port);
            try {
                t.HG.Enc.Seq = 9; t.HG.Stories.Add("storyNew");
                Fast(30, t.All);
                Check(t.SC.All(s => s.StoryRepairsAsked == 0) && t.CG.All(g => g.Loads == 0) && t.SC.All(InStep),
                    "switched off: in step (the keys are notes), nothing asked, nothing loaded");
                Check(t.SC.All(s => s.LastStateNotes.Contains(Restdrift.EncountersKey) && s.LastStateNotes.Contains(Restdrift.StoriesKey)), "both differences are shown as notes (" + t.SC[0].LastStateNotes + ")");
            } finally { t.Stop(); }
        } finally { FeatureSwitches.Set(FeatureSwitches.RestDrift, true); }
    }
}

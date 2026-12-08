using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>
/// Thread "catch up after time skips" (src/Rearm.cs, src/Mapkey.cs): switches "rearm", "readyonce" and "mapcatch".
/// From the PC run of PR 712 (artisan-tier): a stale save kept ready, three fruitless reloads, then a 30-day skip that
/// never reached the joined copy. No ports (PartyHub).
/// </summary>
static class RearmTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[rearm] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        try { Rules(); ReadyBookRules(); Switches(); NewDifferenceAfterGivingUp(4); NewDifferenceAfterGivingUp(2); SameKeyStaysStopped(); StuckKeyCostsOneReloadPerChange(); ReadyOnce(); ReadyFromLoadingScreen(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.Rearm, true); FeatureSwitches.Set(FeatureSwitches.ReadyOnce, true); FeatureSwitches.Set(FeatureSwitches.MapCatch, true); }
        Console.WriteLine(failed == 0 ? "REARM PASSED" : "REARM " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        var fresh = Rearm.NewKeys(new[] { "story.map" }, new[] { "story.quests", "story.hours", "story.map", "story.kingdom", "story.hours" });
        Check(fresh.SequenceEqual(new[] { "story.hours", "story.kingdom", "story.quests" }), "the keys not asked about before are new, sorted, once each (" + string.Join(",", fresh.ToArray()) + ")");
        Check(Rearm.NewKeys(new[] { "story.flags", "story.hours" }, new[] { "story.hours" }).Count == 0, "a key that was asked about is not new, whatever its value now");
        Check(Rearm.NewKeys(null, new[] { "story.hours", "" }).SequenceEqual(new[] { "story.hours" }) && Rearm.NewKeys(new[] { "a" }, null).Count == 0, "nulls and empty names are safe");
        string line = Rearm.Line(fresh, new[] { "story.map" });
        Check(line.Contains("story.hours, story.kingdom, story.quests") && line.Contains("stopped for story.map") && line.Contains("trying again"), "the line names the new keys and the stopped one (" + line + ")");
    }

    static void ReadyBookRules()
    {
        var book = new Rearm.ReadyBook();
        string s1 = Rearm.ReadyBook.Identity("/saves/Coop_1.zks", new DateTime(2026, 12, 8, 4, 55, 0, DateTimeKind.Utc));
        string s1Again = Rearm.ReadyBook.Identity("/saves/Coop_1.zks", new DateTime(2026, 12, 8, 4, 59, 0, DateTimeKind.Utc));
        Check(s1 != s1Again && Rearm.ReadyBook.Identity("", DateTime.UtcNow) == "", "a save slot written over is another save; no path, no identity");
        Check(!book.AlreadySent(1, s1), "nothing sent yet: not a repeat");
        book.Sent(1, s1); book.Sent(2, s1);
        Check(book.AlreadySent(1, s1) && book.AlreadySent(2, s1) && !book.AlreadySent(3, s1) && book.Refused == 2, "each player who has that save would get it again; another player would not");
        Check(!book.AlreadySent(1, s1Again) && !book.AlreadySent(1, ""), "the slot written over since is a new save for them");
        book.Sent(1, s1Again);
        Check(!book.AlreadySent(1, s1) && book.AlreadySent(1, s1Again), "only the last save sent counts");
        book.Forget(2); Check(!book.AlreadySent(2, s1), "a player who left is forgotten");
        book.Clear(); Check(book.Refused == 0 && !book.AlreadySent(1, s1Again), "cleared with the session");
    }

    static void Switches()
    {
        var rearm = FeatureSwitches.Find(FeatureSwitches.Rearm);
        var once = FeatureSwitches.Find(FeatureSwitches.ReadyOnce);
        var map = FeatureSwitches.Find(FeatureSwitches.MapCatch);
        Check(rearm != null && rearm.Side == "client" && FeatureSwitches.On(FeatureSwitches.Rearm), "switch 'rearm' exists (client, on)");
        Check(once != null && once.Side == "host" && FeatureSwitches.On(FeatureSwitches.ReadyOnce), "switch 'readyonce' exists (host, on)");
        Check(map != null && map.Side == "both" && FeatureSwitches.On(FeatureSwitches.MapCatch), "switch 'mapcatch' exists (both, on)");
    }

    // ---------------------------------------------------------------- flows (no ports)

    sealed class Rig
    {
        public readonly RecoverFakeGame HG = new RecoverFakeGame("ra-host");
        public readonly Session H;
        public readonly PartyHub Hub = new PartyHub();
        public readonly List<Session> All = new List<Session>();
        public readonly Dictionary<Session, RecoverFakeGame> Game = new Dictionary<Session, RecoverFakeGame>();
        public Rig(double readyMinutes)
        {
            HG.Digest["area"] = "Oleg";
            H = new Session(HG) { ReadySaveMinutes = readyMinutes, MaxPlayers = 4 };
            H.StartHost(Hub, "H", "hosting"); All.Add(H);
        }
        public Session Client(string name, bool atMenu = false)
        {
            var g = new RecoverFakeGame("ra-" + name);
            g.Digest["area"] = "Oleg";
            if (atMenu) { g.InGame = false; g.OnLoad = () => g.InGame = true; }
            g.Patchable.Clear();   // every story difference goes to the host's save, as story.hours past 3 h does in the game
            var s = new Session(g);
            s.Join(Hub.Connect(), name, "joining");
            All.Add(s); Game[s] = g;
            return s;
        }
        public void Step(double seconds) { for (double e = 0; e < seconds; e += 0.05) foreach (Session s in All) s.Update(0.05f); }
        public bool Until(Func<bool> done, double seconds) { for (double e = 0; e < seconds && !done(); e += 0.25) Step(0.25); return done(); }
        public void Stop() { foreach (Session s in All) s.Stop(); }
        /// <summary>A load brings the host's values, except the story flag of a stubborn copy.</summary>
        public void CopyOnLoad(Session s, Func<bool> stubborn)
        {
            RecoverFakeGame g = Game[s];
            g.OnLoad = () => { g.GameHours = HG.GameHours; g.PartyLevelSum = HG.PartyLevelSum; g.AreaId = HG.AreaId; g.Flags = new Dictionary<string, string>(HG.Flags); g.StoryFlag = stubborn() ? "stubborn" : HG.StoryFlag; };
        }
    }

    /// <summary>The PC run's case, with <paramref name="players"/> copies: two give up on a difference loading does not cure; a later time skip still reaches every copy.</summary>
    static void NewDifferenceAfterGivingUp(int players)
    {
        FeatureSwitches.Set(FeatureSwitches.Rearm, true);
        var r = new Rig(0);   // no save kept ready: each ask is a fresh save
        var clients = new List<Session>();
        string[] names = { "Ann", "Bo", "Cy" };
        for (int i = 0; i < players - 1; i++) clients.Add(r.Client(names[i]));
        r.Until(() => clients.All(c => c.Welcomed), 10); r.Step(15);
        bool stubbornOn = true;
        var stubbornOnes = clients.Where((c, i) => i != 1).ToList();   // Bo (the second) is never stubborn
        foreach (Session c in clients) r.CopyOnLoad(c, stubbornOnes.Contains(c) ? (Func<bool>)(() => stubbornOn) : () => false);
        foreach (Session c in stubbornOnes) r.Game[c].StoryFlag = "stubborn";
        r.Until(() => stubbornOnes.All(c => (c.SaveNotice ?? "").StartsWith("Still out of step")), 400);
        Check(stubbornOnes.All(c => (c.SaveNotice ?? "").StartsWith("Still out of step") && r.Game[c].Loads == 3),
            players + " players: each stubborn copy stops after three reloads (" + string.Join(", ", stubbornOnes.Select(c => r.Game[c].Loads.ToString()).ToArray()) + ")");
        var loads = clients.ToDictionary(c => c, c => r.Game[c].Loads);
        r.Step(60);
        Check(clients.All(c => r.Game[c].Loads == loads[c]), "and nothing reloads while nothing new differs");

        // the 30-day skip: the host's clock and story move far ahead (game hours 12 -> 732 in the run)
        stubbornOn = false;
        r.HG.GameHours += 720; r.HG.PartyLevelSum += 2;
        r.Until(() => clients.All(c => r.Game[c].GameHours == r.HG.GameHours), 300); r.Step(30);
        Check(clients.All(c => r.Game[c].GameHours == r.HG.GameHours && r.Game[c].PartyLevelSum == r.HG.PartyLevelSum),
            players + " players: after the skip every copy has the host's clock and levels, the stopped ones too (" + string.Join(", ", clients.Select(c => r.Game[c].Name + " " + r.Game[c].GameHours).ToArray()) + ")");
        Check(stubbornOnes.All(c => c.Rearms == 1 && r.Game[c].Logs.Any(l => l.Contains("a new story difference (") && l.Contains("story.hours") && l.Contains("since automatic reloads stopped for story.flag"))),
            "each stopped copy says it tries again, naming the new keys and the stopped one (" + string.Join(", ", stubbornOnes.Select(c => c.Rearms.ToString()).ToArray()) + ")");
        Check(clients.All(c => c.LastStateCheck.StartsWith("State check: in step")), "and all end in step (" + string.Join(" | ", clients.Select(c => c.LastStateCheck).ToArray()) + ")");
        Check(clients.Where(c => !stubbornOnes.Contains(c)).All(c => c.Rearms == 0), "a copy that never stopped never re-arms");
        r.Stop();
    }

    /// <summary>The cap still holds for the difference it was for: the host's value of the same key moving is not new.</summary>
    static void SameKeyStaysStopped()
    {
        var r = new Rig(0);
        Session a = r.Client("Ann");
        r.Until(() => a.Welcomed, 10); r.Step(15);
        r.CopyOnLoad(a, () => true);
        r.Game[a].StoryFlag = "stubborn";
        r.Until(() => (a.SaveNotice ?? "").StartsWith("Still out of step"), 400);
        int loads = r.Game[a].Loads;
        for (int k = 0; k < 4; k++) { r.HG.StoryFlag = "host moved " + k; r.Step(30); }
        Check(r.Game[a].Loads == loads && a.Rearms == 0, "the host's story flag moving four times: still stopped, no reload (" + (r.Game[a].Loads - loads) + ")");
        FeatureSwitches.Set(FeatureSwitches.Rearm, false);
        r.HG.GameHours += 50; r.Step(90);
        Check(r.Game[a].Loads == loads && a.Rearms == 0, "switch 'rearm' off: a new difference after stopping reloads nothing, as before");
        FeatureSwitches.Set(FeatureSwitches.Rearm, true);
        r.Step(90);
        Check(r.Game[a].Loads > loads && a.Rearms == 1, "switched on again: the clock difference starts the tries again (" + (r.Game[a].Loads - loads) + " loads)");
        r.Stop();
    }

    /// <summary>
    /// Fourth review pass: a copy stopped on a difference loading does not cure; each later host story change (here the
    /// clock, three times) is caught up with one reload, and then the copy stops again at once instead of spending three
    /// more reloads on the old difference.
    /// </summary>
    static void StuckKeyCostsOneReloadPerChange()
    {
        var r = new Rig(0);
        Session a = r.Client("Ann");
        r.Until(() => a.Welcomed, 10); r.Step(15);
        r.CopyOnLoad(a, () => true);
        r.Game[a].StoryFlag = "stubborn";
        r.Until(() => (a.SaveNotice ?? "").StartsWith("Still out of step"), 400);
        Check(r.H.LoadedArrivals == r.Game[a].Loads && r.H.ResendPoint == r.H.Arrivals + r.H.LoadedArrivals && r.H.LoadedArrivals > 0,
            "the host counts each load of a save it sent as an arrival for the full resends (" + r.H.LoadedArrivals + " of " + r.Game[a].Loads + " loads)");
        for (int k = 1; k <= 3; k++)
        {
            int loads = r.Game[a].Loads;
            r.HG.GameHours += 50;
            r.Until(() => r.Game[a].GameHours == r.HG.GameHours, 200); r.Step(120);
            Check(r.Game[a].GameHours == r.HG.GameHours && r.Game[a].Loads - loads == 1 && a.Rearms == k,
                "change " + k + ": the clock is caught up with one reload, then automatic reloads stop again (" + (r.Game[a].Loads - loads) + " loads, " + a.Rearms + " re-arms)");
        }
        Check(r.Game[a].Logs.Any(l => l.Contains("automatic reloads stop again")), "the copy says it stops again");
        r.Stop();
    }

    /// <summary>readyonce: a player who asks again after loading the save kept ready gets a fresh save, not the same one.</summary>
    static void ReadyOnce()
    {
        foreach (bool on in new[] { true, false })
        {
            FeatureSwitches.Set(FeatureSwitches.ReadyOnce, on);
            var r = new Rig(10);
            Session a = r.Client("Ann");
            r.Until(() => a.Welcomed, 10); r.Step(3);
            r.H.MakeReadySaveNow(); r.Until(() => r.H.ReadySaveAt >= 0, 10); r.Step(15);
            int saves = r.HG.SavesStarted, sent = r.H.ReadySavesSent;
            r.CopyOnLoad(a, () => true);
            r.Game[a].StoryFlag = "stubborn";
            r.Until(() => (a.SaveNotice ?? "").StartsWith("Still out of step"), 400);
            if (on)
                Check(r.H.ReadySavesSent - sent == 1 && r.HG.SavesStarted - saves == 2 && r.H.ReadyBook.Refused == 2
                    && r.HG.Logs.Any(l => l.Contains("Ann asked again after loading the save kept ready") && l.Contains("a fresh save is made")),
                    "readyonce: three asks get the save kept ready once, then two fresh saves (" + (r.H.ReadySavesSent - sent) + " kept, " + (r.HG.SavesStarted - saves) + " fresh)");
            else
                Check(r.H.ReadySavesSent - sent == 3 && r.HG.SavesStarted == saves, "switched off: the same kept save three times, as before (" + (r.H.ReadySavesSent - sent) + " kept, " + (r.HG.SavesStarted - saves) + " fresh)");
            r.Stop();
        }
        FeatureSwitches.Set(FeatureSwitches.ReadyOnce, true);
    }

    /// <summary>readyonce: a save kept ready whose world-map value could not be judged then ("" in a loading screen) is out of date once the map shows more.</summary>
    static void ReadyFromLoadingScreen()
    {
        const string G1 = "11111111aaaaaaaaaaaaaaaaaaaaaaaa", G2 = "22222222bbbbbbbbbbbbbbbbbbbbbbbb";
        string onMap = Mapkey.Text("Capital", G1, "", "", 0f, new[] { G1, G2 }, new[] { G1 }, new string[0]);
        foreach (bool on in new[] { true, false })
        {
            FeatureSwitches.Set(FeatureSwitches.ReadyOnce, on);
            var r = new Rig(10);
            r.HG.Digest[Mapkey.Key] = "";   // the save is made in a loading screen
            Session a = r.Client("Ann");
            r.Until(() => a.Welcomed, 10); r.Step(3);
            r.H.MakeReadySaveNow(); r.Until(() => r.H.ReadySaveAt >= 0, 10); r.Step(2);
            int saves = r.HG.SavesStarted;
            r.HG.Digest[Mapkey.Key] = onMap;   // on the world map, one more location revealed than the save has
            Session d = r.Client("Dee", true);
            r.Until(() => r.Game[d].Loads > 0, 20); r.Step(3);
            if (on)
                Check(r.HG.SavesStarted == saves + 1 && r.HG.Logs.Any(l => l.Contains("the save kept ready is out of date (story.map changed since)")),
                    "readyonce: a newcomer gets a fresh save, not one made in a loading screen before the map was read (" + (r.HG.SavesStarted - saves) + " fresh)");
            else
                Check(r.HG.SavesStarted == saves && r.H.ReadySavesSent == 1 && r.Game[d].Loads == 1, "switched off: the save from the loading screen counts as current, as before");
            r.Stop();
        }
        FeatureSwitches.Set(FeatureSwitches.ReadyOnce, true);
    }
}

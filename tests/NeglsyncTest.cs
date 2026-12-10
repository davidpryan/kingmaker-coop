using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>
/// A fake game with each unit's negative levels (UnitPartNegativeLevels, split into permanent and not permanent) and the
/// "neglsync" part's rules, as GameBridge.NeglsyncTick drives them. `OwnDrain` is the game's own drain on this copy.
/// </summary>
class NeglsyncFakeGame : FakeGame, IGame {
    public NeglsyncFakeGame(string n) : base(n) { }
    public readonly Neglsync Follow = new Neglsync();
    public readonly Dictionary<string, Neglsync.Levels> Units = new Dictionary<string, Neglsync.Levels>();
    public readonly HashSet<string> Party = new HashSet<string>();
    /// <summary>Units the game refuses levels on here (an immunity): adds do nothing.</summary>
    public readonly HashSet<string> Refuses = new HashSet<string>();
    public bool Bad; public int Adds, Removes;
    void IGame.OnGameMessage(string topic, Dictionary<string, string> v, int from)
    {
        if (topic == Neglsync.Topic) { if (Follow.OnMessage(v) < v.Count) Bad = true; }
        else OnGameMessage(topic, v, from);
    }
    public Neglsync.Levels Of(string id) { Neglsync.Levels l; Units.TryGetValue(id, out l); return l; }
    /// <summary>The game's own drain (RuleDrainEnergy -> UnitPartNegativeLevels.Add) on this copy.</summary>
    public void OwnDrain(string id, int permanent, int temporary, int seconds = 0)
    {
        var l = Of(id);
        Units[id] = new Neglsync.Levels(l.Permanent + permanent, l.Temporary + temporary, Math.Max(l.Seconds, seconds));
    }
    /// <summary>One second of this copy, as GameBridge.NeglsyncTick.</summary>
    public void Second(Session s, double now)
    {
        if (!FeatureSwitches.On(FeatureSwitches.NeglSync)) return;
        if (s.Mode == SessionMode.Host)
        {
            if (s.PlayerCount < 2) return;
            var m = Follow.HostLook(now, s.ResendPoint, Units.Select(kv => new Neglsync.HostUnit(kv.Key, Party.Contains(kv.Key), kv.Value)).ToList());
            if (m != null) s.SendGame(Neglsync.Topic, m);
            return;
        }
        if (!s.Welcomed) return;
        foreach (string id in Follow.Units.ToList())
        {
            if (!Units.ContainsKey(id)) { Follow.Missing(id); continue; }
            Neglsync.Plan p = Follow.ClientLook(id, Of(id));
            if (p == null || !p.Any) continue;
            var l = Of(id);
            int t = l.Temporary - p.RemoveTemporary, perm = l.Permanent - p.RemovePermanent;
            if (!Refuses.Contains(id)) { perm += p.AddPermanent; t += p.AddTemporary; }
            Units[id] = new Neglsync.Levels(perm, t, p.AddTemporary > 0 ? p.Seconds : l.Seconds);
            Adds += p.AddPermanent + p.AddTemporary; Removes += p.RemovePermanent + p.RemoveTemporary;
        }
    }
}

/// <summary>
/// Thread "neglsync": the host's negative levels per unit reach every joined copy (PC runs q944-2, q940x002/x003:
/// energy-drain and reload-state, host negl 1, joined 0). Host and three joined players. TCP port 13812.
/// </summary>
static class NeglsyncTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[neglsync] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); Host(); Joined(); Flow(13812); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.NeglSync, true); }
        Console.WriteLine(failed == 0 ? "NEGLSYNC PASSED" : "NEGLSYNC: " + failed + " FAILED");
        return failed;
    }

    static Neglsync.Levels L(int p, int t, int s = 0) { return new Neglsync.Levels(p, t, s); }

    static void Rules()
    {
        Check(Neglsync.Line(L(0, 0)) == "" && Neglsync.Line(L(1, 0)) == "1,0" && Neglsync.Line(L(2, 3, 50)) == "2,3", "line: none is \"\", else permanent,temporary (seconds left out)");
        Check(Neglsync.Value(L(1, 0, 99)) == "1,0" && Neglsync.Value(L(0, 2, 86400)) == "0,2,86400" && Neglsync.Value(L(0, 0)) == "", "value: seconds only with temporary levels that end");
        Neglsync.Levels l;
        Check(Neglsync.TryParse("", out l) && l.Count == 0 && Neglsync.TryParse("1,2,30", out l) && l.Permanent == 1 && l.Temporary == 2 && l.Seconds == 30, "parse: none and a full value");
        Check(!Neglsync.TryParse(null, out l) && !Neglsync.TryParse("1", out l) && !Neglsync.TryParse("-1,0", out l) && !Neglsync.TryParse("a,b", out l)
            && !Neglsync.TryParse("1,2,3,4", out l) && !Neglsync.TryParse("999,0", out l) && !Neglsync.TryParse("1e3,0", out l), "parse: anything else is refused");
        var p = Neglsync.Steps(L(0, 2), L(1, 0, 0));
        Check(p.AddPermanent == 1 && p.RemoveTemporary == 2 && p.AddTemporary == 0 && p.RemovePermanent == 0, "steps: two temporary taken, one permanent added (" + p + ")");
        p = Neglsync.Steps(L(3, 0), L(1, 1, 120));
        Check(p.RemovePermanent == 2 && p.AddTemporary == 1 && p.Seconds == 120, "steps: permanent taken down, a temporary one added with the host's seconds (" + p + ")");
        var info = FeatureSwitches.Find(FeatureSwitches.NeglSync);
        Check(info != null && info.Side == "both" && info.On && info.MustMatchOnAll && Array.IndexOf(FeatureSwitches.BothCopies, FeatureSwitches.NeglSync) >= 0,
            "the switch 'neglsync' exists (both copies, on by default, compared at join)");
        var d = Topicdrift.Find(Neglsync.Topic);
        Check(d != null && d.Kind == TopicKind.State && d.ResendSeconds > 0, "the topic is declared as state, resent");
    }

    static List<Neglsync.HostUnit> U(params object[] a)
    {
        var r = new List<Neglsync.HostUnit>();
        for (int i = 0; i < a.Length; i += 3) r.Add(new Neglsync.HostUnit((string)a[i], (bool)a[i + 1], (Neglsync.Levels)a[i + 2]));
        return r;
    }

    static void Host()
    {
        var h = new Neglsync();
        var m = h.HostLook(0, 0, U("u-main", true, L(0, 0), "u-amiri", true, L(1, 0), "wolf", false, L(0, 0)));
        Check(m != null && m.Count == 2 && m["u-main"] == "" && m["u-amiri"] == "1,0" && !m.ContainsKey("wolf"), "host: party members always, an enemy without levels never");
        Check(h.HostLook(1, 0, U("u-main", true, L(0, 0), "u-amiri", true, L(1, 0), "wolf", false, L(0, 0))) == null, "host: nothing new, nothing sent");
        m = h.HostLook(2, 0, U("u-main", true, L(0, 0), "u-amiri", true, L(1, 0), "wolf", false, L(0, 2, 60)));
        Check(m != null && m.Count == 1 && m["wolf"] == "0,2,60", "host: an enemy drained is sent with its seconds");
        Check(h.HostLook(3, 0, U("u-main", true, L(0, 0), "u-amiri", true, L(1, 0), "wolf", false, L(0, 2, 59))) == null, "host: seconds alone going down are not a change");
        m = h.HostLook(4, 0, U("u-main", true, L(0, 0), "u-amiri", true, L(1, 0), "wolf", false, L(0, 0)));
        Check(m != null && m.Count == 1 && m["wolf"] == "", "host: the enemy's levels gone: \"\" is sent once");
        m = h.HostLook(16, 0, U("u-main", true, L(0, 0), "u-amiri", true, L(1, 0), "wolf", false, L(0, 0)));
        Check(m != null && m.Count == 2 && m.ContainsKey("u-main") && m.ContainsKey("u-amiri"), "host: party members again after " + Abil.ResendSeconds + " s, the enemy not");
        m = h.HostLook(17, 1, U("u-main", true, L(0, 0), "u-amiri", true, L(1, 0), "wolf", false, L(0, 1)));
        Check(m != null && m.Count == 3, "host: a player arrived (resend point): every line at once (lesson 8)");
    }

    static void Joined()
    {
        var c = new Neglsync();
        Check(c.ClientLook("u-amiri", L(0, 0)) == null, "joined: no host line, nothing done");
        Check(c.OnMessage(new Dictionary<string, string> { { "u-amiri", "1,0" }, { "bad", "x" } }) == 1 && c.Bad == 1, "joined: a readable line is kept, a bad one counted");
        Check(c.ClientLook("u-amiri", L(0, 0)) == null, "joined: the first look at a difference waits (a line on its way is not fought)");
        var p = c.ClientLook("u-amiri", L(0, 0));
        Check(p != null && p.AddPermanent == 1 && c.Fixes == 1, "joined: the same difference a second time: one permanent level added");
        Check(c.ClientLook("u-amiri", L(1, 0)) == null, "joined: agreed, nothing more");
        // the joined copy's own drain (rolled here too) that the host did not have
        Check(c.ClientLook("u-amiri", L(2, 0)) == null, "joined: an own extra level waits one look");
        p = c.ClientLook("u-amiri", L(2, 0));
        Check(p != null && p.RemovePermanent == 1, "joined: then it is taken back");
        // the game refuses: three tries, then this copy stops until the host's line changes
        int tries = 0;
        for (int i = 0; i < 20; i++) if (c.ClientLook("u-amiri", L(0, 0)) != null) tries++;
        Check(tries == Neglsync.MaxTries && c.GaveUp == 1, "joined: a level the game refuses is tried " + Neglsync.MaxTries + " times, not every second (" + tries + ")");
        c.OnMessage(new Dictionary<string, string> { { "u-amiri", "2,0" } });
        Check(c.ClientLook("u-amiri", L(0, 0)) == null && c.ClientLook("u-amiri", L(0, 0)) != null, "joined: a new host line is tried again");
        c.Reset();
        Check(c.Units.Count == 0 && c.Received == 0 && c.ClientLook("u-amiri", L(0, 0)) == null, "a new session starts with no host lines");
    }

    static void Flow(int port)
    {
        var hg = new NeglsyncFakeGame("n-host");
        var players = new List<NeglsyncFakeGame> { new NeglsyncFakeGame("n-b"), new NeglsyncFakeGame("n-c"), new NeglsyncFakeGame("n-d") };
        foreach (var g in new[] { hg }.Concat(players)) { foreach (var slot in FakeGame.FullParty) { g.Units[slot[0]] = L(0, 0); g.Party.Add(slot[0]); } g.Units["specter"] = L(0, 0); }
        var host = new Session(hg);
        host.StartHost(port, "Hosty");
        var joined = new List<Session>();
        var names = new[] { "Bea", "Cleo", "Dana" };
        double now = 0;
        Action pump = () => { for (int k = 0; k < 4; k++) { host.Update(0.25f); foreach (var s in joined) s.Update(0.25f); TW.Nap(3); } };
        Action<int> run = seconds => { for (int i = 0; i < seconds; i++) { now += 1; hg.Second(host, now); for (int j = 0; j < joined.Count; j++) players[j].Second(joined[j], now); pump(); } };
        for (int j = 0; j < 2; j++)
        {
            var s = new Session(players[j]); joined.Add(s); s.Join("127.0.0.1", port, names[j]);
            for (int i = 0; i < 60 && !s.Welcomed; i++) pump();
        }
        run(2);
        Check(joined.All(s => s.Welcomed) && host.PlayerCount == 3, "a host and two joined players");

        // energy-drain: the host's drain gives the character one permanent level; the joined copies roll none of their own
        hg.OwnDrain("u-amiri", 1, 0);
        run(4);
        Check(players.Take(2).All(g => g.Of("u-amiri").Permanent == 1 && g.Of("u-amiri").Temporary == 0),
            "energy-drain: every joined copy has the host's 1 permanent level within 4 s (" + string.Join(", ", players.Take(2).Select(g => g.Of("u-amiri").ToString()).ToArray()) + ")");

        // a fourth player joins later: all lines at once, not after the 15 s resend
        var d = new Session(players[2]); joined.Add(d); d.Join("127.0.0.1", port, names[2]);
        for (int i = 0; i < 60 && !d.Welcomed; i++) pump();
        run(3);
        Check(d.Welcomed && host.PlayerCount == 4 && players[2].Of("u-amiri").Permanent == 1, "a fourth player who joins later has the level within 3 s");

        // an enemy drained with temporary levels (seconds carried), then a joined copy's own roll the host did not have
        hg.OwnDrain("specter", 0, 2, 3600);
        players[0].OwnDrain("u-linzi", 0, 1, 3600);
        run(4);
        Check(players.All(g => g.Of("specter").Temporary == 2 && g.Of("specter").Seconds == 3600), "an enemy's temporary levels reach every copy with the host's seconds");
        Check(players[0].Of("u-linzi").Count == 0, "a level only this copy rolled is taken back (the host has none)");

        // negl-clear on the host
        hg.Units["u-amiri"] = L(0, 0); hg.Units["specter"] = L(0, 0);
        run(4);
        Check(players.All(g => g.Of("u-amiri").Count == 0 && g.Of("specter").Count == 0), "negl-clear: every copy back to 0");

        // reload-state: a joined copy that loaded the host's save without the level gets it again from the resend
        hg.OwnDrain("u-valerie", 1, 0);
        run(4);
        players[1].Units["u-valerie"] = L(0, 0);   // what a load of an older state looks like here
        run(3);
        Check(players[1].Of("u-valerie").Permanent == 1, "a copy that lost the level (a load of an older state) has it again within 3 s");

        // the bug as it was: switch off, nothing carries the count (the corrections only copied the buff)
        FeatureSwitches.Set(FeatureSwitches.NeglSync, false);
        hg.OwnDrain("u-harrim", 1, 0);
        run(4);
        Check(players.All(g => g.Of("u-harrim").Count == 0), "switch off: the joined copies stay at 0 (the failure in q944-2: host negl 1, joined 0)");
        FeatureSwitches.Set(FeatureSwitches.NeglSync, true);
        run(4);
        Check(players.All(g => g.Of("u-harrim").Permanent == 1), "switch on again: the level arrives");
        Check(!hg.Bad && players.All(g => !g.Bad) && hg.Follow.Units.Count == 0 && hg.Adds == 0, "every line could be read; the host follows nobody and changes nothing");
        foreach (var s in joined) s.Stop();
        host.Stop();
    }
}

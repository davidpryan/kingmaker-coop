using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>
/// A fake game with each unit's fact data (temporary hit points and damage-resistance pools per buff, kineticist burn)
/// and the "factdata" part's rules, as GameBridge.FactdataTick drives them. A joined copy runs no damage of its own
/// (OutcomePrefix skips RuleDealDamage.OnTrigger), so only the host's `Hit` takes temporary hit points and pools down.
/// </summary>
class FactdataFakeGame : FakeGame, IGame {
    public FactdataFakeGame(string n) : base(n) { }
    public readonly Factdata Follow = new Factdata();
    public readonly Dictionary<string, Dictionary<string, int>> Units = new Dictionary<string, Dictionary<string, int>>();
    public readonly HashSet<string> Party = new HashSet<string>();
    /// <summary>Keys the game will not let this copy set (a modifier already gone): sets do nothing.</summary>
    public readonly HashSet<string> Refuses = new HashSet<string>();
    public bool Bad; public int Sets;
    void IGame.OnGameMessage(string topic, Dictionary<string, string> v, int from)
    {
        if (topic == Factdata.Topic) { if (Follow.OnMessage(v) < v.Count) Bad = true; }
        else OnGameMessage(topic, v, from);
    }
    public Dictionary<string, int> Of(string id) { Dictionary<string, int> d; if (!Units.TryGetValue(id, out d)) Units[id] = d = new Dictionary<string, int>(); return d; }
    public int Get(string id, string key) { int v; return Of(id).TryGetValue(key, out v) ? v : -1; }
    /// <summary>A buff with temporary hit points or a pool put on (on every copy: the cast itself, or MatchBuffs).</summary>
    public void Buff(string id, string key, int value) { Of(id)[key] = value; }
    /// <summary>The host's damage rule: temporary hit points or a pool spent.</summary>
    public void Hit(string id, string key, int amount) { var d = Of(id); d[key] = Math.Max(0, d[key] - amount); }
    public void Second(Session s, double now)
    {
        if (!FeatureSwitches.On(FeatureSwitches.FactData)) return;
        if (s.Mode == SessionMode.Host)
        {
            if (s.PlayerCount < 2) return;
            var m = Follow.HostLook(now, s.ResendPoint, Units.Select(kv => new Factdata.HostUnit(kv.Key, Party.Contains(kv.Key), kv.Value)).ToList());
            if (m != null) s.SendGame(Factdata.Topic, m);
            return;
        }
        if (!s.Welcomed) return;
        foreach (string id in Follow.Units.ToList())
        {
            if (!Units.ContainsKey(id)) { Follow.Missing(id); continue; }
            var set = Follow.ClientLook(id, Of(id));
            if (set == null) continue;
            foreach (var kv in set) { if (Refuses.Contains(kv.Key)) continue; Of(id)[kv.Key] = kv.Value; Sets++; }
        }
    }
}

/// <summary>
/// Thread "factdata" (never-synced audit 2026-12-11): temporary hit points, damage-resistance pools and kineticist burn
/// reach every joined copy. Host and three joined players. TCP port 13814.
/// </summary>
static class FactdataTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[factdata] " + what); if (!ok) failed++; }

    const string FalseLife = "b6f1d4c2a0e64c6d8f2a1e0c9d7b5a31", Stoneskin = "c7a2e5d3b1f74d7e9a3b2f1dae8c6b42";
    static readonly string T = Factdata.TempKey(FalseLife, 0), P = Factdata.PoolKey(Stoneskin, 0), B = Factdata.BurnKey;

    // PC rerun after PR 992 (reports, 2026-12-14): Harrim (the host's character) DestructionDomainBaseResource host 2, here 3.
    static void Rerun1214() {
        Check(Factdata.HasResources(false, false), "rerun 2026-12-14: a unit outside the party carries its resources, as before");
        Check(!Factdata.HasResources(true, false), "rerun 2026-12-14: a party member's line without the ask has none (the bot's lines stay as they were)");
        Check(Factdata.HostSendsPartyResources && Factdata.HasResources(true, Factdata.HostSendsPartyResources), "rerun 2026-12-14: the host sends party members' resources");
        Check(Factdata.ClientTakesPartyResources(false), "rerun 2026-12-14: a joined copy takes the resources of a character it does not own (the host's Harrim)");
        Check(!Factdata.ClientTakesPartyResources(true), "rerun 2026-12-14: but not of its own player's characters (castfix keeps those)");
        // the joined copy sets the host's value the second look a difference is seen
        var host = new Factdata();
        string guid = "9acceeadcc1538544ac5176eb168b4a1";
        var units = new List<Factdata.HostUnit> { new Factdata.HostUnit("harrim", true, new Dictionary<string, int> { { Factdata.ResourceKey(guid), 2 } }) };
        Dictionary<string, string> msg = host.HostLook(0, 0, units);
        var client = new Factdata();
        client.OnMessage(msg);
        var here = new Dictionary<string, int> { { Factdata.ResourceKey(guid), 3 } };
        Dictionary<string, int> first = client.ClientLook("harrim", here), second = client.ClientLook("harrim", here);
        int v;
        Check((first == null || first.Count == 0) && second != null && second.TryGetValue(Factdata.ResourceKey(guid), out v) && v == 2, "rerun 2026-12-14: a party member's resource 3 here is set to the host's 2 on the second look");
    }

    public static int Run() {
        try { Rules(); Joined(); Flow(13814); Rerun1214(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.FactData, true); }
        Console.WriteLine(failed == 0 ? "FACTDATA PASSED" : "FACTDATA: " + failed + " FAILED");
        return failed;
    }

    static Dictionary<string, int> D(params object[] a)
    {
        var d = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < a.Length; i += 2) d[(string)a[i]] = (int)a[i + 1];
        return d;
    }

    static void Rules()
    {
        Check(Factdata.Line(D()) == "" && Factdata.Line(D(T, 12, B, 3)) == T + "=12;burn=3", "line: sorted k=v pairs, none is \"\"");
        Dictionary<string, int> v;
        Check(Factdata.TryParse("", out v) && v.Count == 0 && Factdata.TryParse("burn=3;" + P + "=40", out v) && v[B] == 3 && v[P] == 40, "parse: none and a full line");
        Check(!Factdata.TryParse(null, out v) && !Factdata.TryParse("burn", out v) && !Factdata.TryParse("burn=-1", out v) && !Factdata.TryParse("x=1", out v)
            && !Factdata.TryParse("burn=1;burn=2", out v) && !Factdata.TryParse("burn=9999999", out v) && !Factdata.TryParse(FalseLife + ".q0=1", out v)
            && !Factdata.TryParse(FalseLife + ".t=1", out v), "parse: anything else is refused");
        string g; int n;
        Check(Factdata.KindOf(T, out g, out n) == "temp" && g == FalseLife && n == 0 && Factdata.KindOf(Factdata.PoolKey(Stoneskin, 2), out g, out n) == "pool" && n == 2
            && Factdata.KindOf(B, out g, out n) == "burn", "keys: temporary hit points, pool and burn told apart");
        var diff = Factdata.Differences(D(T, 20, P, 50, B, 1), D(T, 7, B, 1, Factdata.TempKey("other", 0), 5));
        Check(diff.Count == 1 && diff[T] == 7, "differences: only keys both copies have (a buff only on the host is MatchBuffs' job)");
        diff = Factdata.Differences(D(T, 7), D(T, 7, Factdata.HoldCantMove, 1, Factdata.HoldCantAct, 1));
        Check(diff.Count == 2 && diff[Factdata.HoldCantMove] == 1 && diff[Factdata.HoldCantAct] == 1, "hold keys: a condition only the host holds counts (missing is 0)");
        diff = Factdata.Differences(D(Factdata.HoldUntargetable, 1), D());
        Check(diff.Count == 1 && diff[Factdata.HoldUntargetable] == 0, "hold keys: one held only here is let go");
        Check(Factdata.KindOf(Factdata.HoldCantAct, out g, out n) == "hold" && Factdata.TryParse("hold.cm=1;hold.ut=1", out v) && v.Count == 2, "hold keys parse");
        // smaller gaps (rows 11-16)
        Check(Factdata.KindOf(Factdata.FlagsKey(FalseLife), out g, out n) == "flags" && Factdata.KindOf(Factdata.CounterKey(FalseLife, 2), out g, out n) == "counter" && n == 2
            && Factdata.KindOf(Factdata.SpotKey("u-guard"), out g, out n) == "spot" && g == "u-guard" && Factdata.KindOf(Factdata.ResourceKey(Stoneskin), out g, out n) == "res"
            && Factdata.KindOf(Factdata.MarkKey, out g, out n) == "mark" && Factdata.KindOf(Factdata.AlignX, out g, out n) == "align" && Factdata.KindOf(Factdata.RespecsKey, out g, out n) == "respecs"
            && Factdata.KindOf("spot.", out g, out n) == null && Factdata.KindOf("r.", out g, out n) == null, "keys: flags, counters, spotters, resources, death mark, alignment, respecs");
        diff = Factdata.Differences(D(Factdata.SpotKey("u-a"), 1), D(Factdata.SpotKey("u-b"), 1, Factdata.MarkKey, 1));
        Check(diff.Count == 3 && diff[Factdata.SpotKey("u-a")] == 0 && diff[Factdata.SpotKey("u-b")] == 1 && diff[Factdata.MarkKey] == 1, "presence keys: spotters and the death mark counted when only one copy has them");
        Check(Factdata.AlignValue(-1f) == 0 && Factdata.AlignValue(1f) == 20000 && Math.Abs(Factdata.AlignFloat(Factdata.AlignValue(0.3333f)) - 0.3333f) < 0.0001f, "alignment axis carried to 1/10000");
        var info = FeatureSwitches.Find(FeatureSwitches.FactData);
        Check(info != null && info.Side == "both" && info.On && info.MustMatchOnAll && Array.IndexOf(FeatureSwitches.BothCopies, FeatureSwitches.FactData) >= 0,
            "the switch 'factdata' exists (both copies, on by default, compared at join)");
        var d = Topicdrift.Find(Factdata.Topic);
        Check(d != null && d.Kind == TopicKind.State && d.ResendSeconds > 0, "the topic is declared as state, resent");
    }

    static void Joined()
    {
        var c = new Factdata();
        Check(c.ClientLook("u-amiri", D(T, 20)) == null, "joined: no host line, nothing done");
        Check(c.OnMessage(new Dictionary<string, string> { { "u-amiri", T + "=8" }, { "bad", "zz" } }) == 1 && c.Bad == 1, "joined: a readable line kept, a bad one counted");
        Check(c.ClientLook("u-amiri", D(T, 20)) == null, "joined: the first look at a difference waits");
        var set = c.ClientLook("u-amiri", D(T, 20));
        Check(set != null && set.Count == 1 && set[T] == 8, "joined: the same difference again: set to the host's 8");
        Check(c.ClientLook("u-amiri", D(T, 8)) == null, "joined: agreed, nothing more");
        int tries = 0;
        for (int i = 0; i < 20; i++) if (c.ClientLook("u-amiri", D(T, 20)) != null) tries++;
        Check(tries == Factdata.MaxTries && c.GaveUp == 1, "joined: a value the game will not take is tried " + Factdata.MaxTries + " times (" + tries + ")");
        c.OnMessage(new Dictionary<string, string> { { "u-amiri", T + "=4" } });
        Check(c.ClientLook("u-amiri", D(T, 20)) == null && c.ClientLook("u-amiri", D(T, 20)) != null, "joined: a new host line is tried again");
        c.Reset();
        Check(c.Units.Count == 0 && c.ClientLook("u-amiri", D(T, 20)) == null, "a new session starts with no host lines");
    }

    static void Flow(int port)
    {
        var hg = new FactdataFakeGame("f-host");
        var players = new List<FactdataFakeGame> { new FactdataFakeGame("f-b"), new FactdataFakeGame("f-c"), new FactdataFakeGame("f-d") };
        var all = new[] { hg }.Concat(players).ToList();
        foreach (var g in all) foreach (var slot in FakeGame.FullParty) { g.Of(slot[0]); g.Party.Add(slot[0]); }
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

        // False Life on Amiri (every copy has the buff, 20 temporary hit points), Stoneskin on Valerie (pool 60), burn 0
        foreach (var g in all) { g.Buff("u-amiri", T, 20); g.Buff("u-valerie", P, 60); g.Buff("u-main", B, 0); }
        run(3);
        // the host's damage takes them down; a joined copy runs none of its own
        hg.Hit("u-amiri", T, 13); hg.Hit("u-valerie", P, 25); hg.Buff("u-main", B, 2);
        run(4);
        Check(players.Take(2).All(g => g.Get("u-amiri", T) == 7), "temporary hit points: every joined copy has the host's 7 left (not the buff's full 20) within 4 s");
        Check(players.Take(2).All(g => g.Get("u-valerie", P) == 35), "Stoneskin: every joined copy's pool is the host's 35 within 4 s");
        Check(players.Take(2).All(g => g.Get("u-main", B) == 2), "kineticist burn: every joined copy has the host's 2 within 4 s");

        // a fourth player joins later: all lines at once
        var d = new Session(players[2]); joined.Add(d); d.Join("127.0.0.1", port, names[2]);
        for (int i = 0; i < 60 && !d.Welcomed; i++) pump();
        players[2].Buff("u-amiri", T, 20); players[2].Buff("u-valerie", P, 60); players[2].Buff("u-main", B, 0);
        run(4);
        Check(d.Welcomed && host.PlayerCount == 4 && players[2].Get("u-amiri", T) == 7 && players[2].Get("u-main", B) == 2, "a fourth player who joins later has the host's values within 4 s");

        // spent to 0 on the host (the buff stays: no RemoveWhenHitPointsEnd); a rest clears burn
        hg.Hit("u-amiri", T, 50); hg.Buff("u-main", B, 0);
        run(4);
        Check(players.All(g => g.Get("u-amiri", T) == 0 && g.Get("u-main", B) == 0), "spent to 0 and burn cleared: every copy follows");

        // second audit: the host's shambling mound grapples Amiri (CantMove from the part, no buff behind it), then a
        // purple worm swallows Valerie (CantMove, CantAct, untargetable); the joined copies hold the same, then let go
        hg.Buff("u-amiri", Factdata.HoldCantMove, 1);
        hg.Buff("u-valerie", Factdata.HoldCantMove, 1); hg.Buff("u-valerie", Factdata.HoldCantAct, 1); hg.Buff("u-valerie", Factdata.HoldUntargetable, 1);
        run(4);
        Check(players.All(g => g.Get("u-amiri", Factdata.HoldCantMove) == 1 && g.Get("u-valerie", Factdata.HoldUntargetable) == 1 && g.Get("u-valerie", Factdata.HoldCantAct) == 1),
            "grapple and swallow: every joined copy holds the host's conditions within 4 s");
        hg.Units["u-amiri"].Remove(Factdata.HoldCantMove);
        foreach (string k in new[] { Factdata.HoldCantMove, Factdata.HoldCantAct, Factdata.HoldUntargetable }) hg.Units["u-valerie"].Remove(k);
        run(4);
        Check(players.All(g => g.Get("u-amiri", Factdata.HoldCantMove) == 0 && g.Get("u-valerie", Factdata.HoldUntargetable) == 0), "grapple and swallow ended on the host: every copy lets go");

        // the smaller gaps: a copied buff's flags and poison counters, an enemy's uses left, a stealthy scout spotted,
        // the death mark from stat damage, a companion's alignment, the respecs used
        string poison = "a1b2c3d4e5f60718293a4b5c6d7e8f90", breath = Factdata.ResourceKey("d1d2d3d4d5d6d7d8d9d0e1e2e3e4e5e6");
        foreach (var g in all) { g.Buff("u-linzi", Factdata.FlagsKey(poison), 0); g.Buff("u-linzi", Factdata.CounterKey(poison, 0), 0); g.Buff("dragon", breath, 3); g.Buff("u-jaethal", Factdata.AlignX, 10000); g.Buff(Factdata.PlayerId, Factdata.RespecsKey, 0); }
        hg.Buff("u-linzi", Factdata.FlagsKey(poison), Factdata.FlagFromSpell | Factdata.FlagNotDispelable); hg.Buff("u-linzi", Factdata.CounterKey(poison, 0), 4);
        hg.Buff("dragon", breath, 1); hg.Buff("u-valerie", Factdata.SpotKey("dragon"), 1); hg.Buff("u-harrim", Factdata.MarkKey, 1);
        hg.Buff("u-jaethal", Factdata.AlignX, 6000); hg.Buff(Factdata.PlayerId, Factdata.RespecsKey, 1);
        run(4);
        Check(players.All(g => g.Get("u-linzi", Factdata.FlagsKey(poison)) == 3 && g.Get("u-linzi", Factdata.CounterKey(poison, 0)) == 4), "a copied buff gets the host's flags and its poison counter");
        Check(players.All(g => g.Get("dragon", breath) == 1), "an enemy's uses left follow the host's");
        Check(players.All(g => g.Get("u-valerie", Factdata.SpotKey("dragon")) == 1 && g.Get("u-harrim", Factdata.MarkKey) == 1), "who spotted a scout, and the death mark, follow the host's");
        Check(players.All(g => g.Get("u-jaethal", Factdata.AlignX) == 6000 && g.Get(Factdata.PlayerId, Factdata.RespecsKey) == 1), "a companion's alignment and the respecs used follow the host's");

        // a buff only one copy has is left alone (MatchBuffs adds or removes it first)
        players[0].Buff("u-linzi", T, 15);
        run(3);
        Check(players[0].Get("u-linzi", T) == 15 && players[0].Sets > 0, "a buff the host has not got is not touched here");

        // the bug as it was: switch off, the joined copies keep the buff's full values
        FeatureSwitches.Set(FeatureSwitches.FactData, false);
        foreach (var g in all) g.Buff("u-harrim", T, 30);
        hg.Hit("u-harrim", T, 18);
        run(4);
        Check(players.All(g => g.Get("u-harrim", T) == 30), "switch off: the joined copies keep the full 30 (host 12): the gap the audit found");
        FeatureSwitches.Set(FeatureSwitches.FactData, true);
        run(4);
        Check(players.All(g => g.Get("u-harrim", T) == 12), "switch on again: the host's 12 arrives");
        Check(!hg.Bad && players.All(g => !g.Bad) && hg.Follow.Units.Count == 0 && hg.Sets == 0, "every line could be read; the host follows nobody and changes nothing");
        foreach (var s in joined) s.Stop();
        host.Stop();
    }
}

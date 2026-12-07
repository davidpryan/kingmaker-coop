// Step S1 of docs/research/players-architecture.md: the entity table (src/Entities.cs) and the session reading
// ownership, summons and authority from it. Game-free: the table alone, then a host and three joined players on
// RecoverFakeGame over PartyHub (in-memory, as LinklossTest).
using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class EntitiesTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[entities] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        bool summonWas = FeatureSwitches.On(FeatureSwitches.SummonOwner);
        try { Owners(); Parents(); Grants(); Digests(); Copies(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.SummonOwner, summonWas); }
        Console.WriteLine(failed == 0 ? "ENTITIES PASSED" : "ENTITIES " + failed + " FAILED");
        return failed;
    }

    const int Host = 1;

    static void Owners()
    {
        var t = new EntityTable(8);
        Check(t.Resolve("u-a", Host, true) == Host && t.Resolve(null, Host, true) == Host, "an unknown unit (or none) is the host's");
        t.SetOwner("u-a", 2);
        int v = t.Version, e = t.EpochOf("u-a");
        Check(t.Resolve("u-a", Host, false) == 2 && e == 1, "an owner entry answers, epoch 1");
        t.SetOwner("u-a", 2);
        Check(t.Version == v && t.EpochOf("u-a") == e, "setting the same owner changes nothing");
        t.SetOwner("u-a", 3);
        Check(t.Resolve("u-a", Host, false) == 3 && t.EpochOf("u-a") == 2 && t.Version > v, "a new owner raises the unit's epoch and the version");
        Check(!t.IsCurrent("u-a", 1) && t.IsCurrent("u-a", 2), "a request made under the old epoch is stale");
        t.SetOwner("u-b", 3); t.SetOwner("u-c", 4);
        Check(t.UnitsOwnedBy(3).OrderBy(x => x).SequenceEqual(new[] { "u-a", "u-b" }) && t.AnyOwnedBy(4) && !t.AnyOwnedBy(9), "units by owner");
        Check(t.RemoveOwner("u-c") && !t.RemoveOwner("u-c") && t.Resolve("u-c", Host, true) == Host, "a removed entry falls back to the host");
        t.ClearOwners();
        Check(t.OwnerCount == 0 && t.EpochOf("u-a") == 3, "clearing owners raises every cleared unit's epoch");
    }

    static void Parents()
    {
        var t = new EntityTable(4);
        t.SetOwner("u-amiri", 2);
        Check(t.NoteParent("s-wolf", "u-amiri") && t.Resolve("s-wolf", Host, true) == 2, "a summon follows its summoner's owner");
        Check(t.Resolve("s-wolf", Host, false) == Host, "not when summons are not followed (switch 'summonowner' off)");
        Check(t.NoteParent("s-pup", "s-wolf") && t.Resolve("s-pup", Host, true) == 2, "a summon's summon follows the chain up");
        Check(!t.NoteParent("u-amiri", "s-pup") && t.ParentOf("u-amiri") == null, "a link that would make a loop is refused");
        Check(!t.NoteParent("s-x", "s-x") && !t.NoteParent("", "u-amiri") && !t.NoteParent("s-x", null), "a unit is not its own summoner; empty ids are refused");
        t.SetOwner("s-pup", 3);
        Check(t.Resolve("s-pup", Host, true) == 3, "a summon's own entry beats its summoner's");
        // Full: the oldest link goes, not all of them (the old list was cleared whole at 256).
        t.NoteParent("s-1", "u-amiri"); t.NoteParent("s-2", "u-amiri");
        Check(t.ParentCount == 4 && t.Evicted == 0, "four links: full");
        t.NoteParent("s-3", "u-amiri");
        Check(t.ParentCount == 4 && t.Evicted == 1 && t.ParentOf("s-wolf") == null && t.ParentOf("s-pup") == "s-wolf" && t.ParentOf("s-3") == "u-amiri", "a fifth link forgets only the oldest");
        t.NoteParent("s-pup", "u-amiri");
        t.NoteParent("s-4", "u-amiri");
        Check(t.ParentOf("s-pup") == "u-amiri" && t.ParentOf("s-1") == null, "a link noted again counts as new (the next oldest goes)");
        var deep = new EntityTable(64);
        deep.SetOwner("u-root", 2);
        string prev = "u-root";
        for (int i = 0; i < EntityTable.MaxDepth + 3; i++) { deep.NoteParent("d-" + i, prev); prev = "d-" + i; }
        Check(deep.Resolve("d-" + (EntityTable.MaxDepth - 1), Host, true) == 2 && deep.Resolve(prev, Host, true) == Host, "a chain is followed " + EntityTable.MaxDepth + " links up, no further");
    }

    static void Grants()
    {
        var t = new EntityTable(16);
        t.SetOwner("u-amiri", 2); t.SetOwner("u-linzi", 2); t.SetOwner("u-main", Host);
        t.NoteParent("s-wolf", "u-amiri");
        Check(t.AuthorityOf("u-amiri", Host, true) == 2 && t.AuthorityOf("s-wolf", Host, true) == 2 && t.AuthorityOf("x", Host, true) == Host, "without a grant, authority is the owner's");
        int e = t.EpochOf("u-amiri");
        List<string> taken = t.GrantAllOf(2, Host, "away");
        Check(taken.Count == 2 && t.AuthorityOf("u-amiri", Host, true) == Host && t.Resolve("u-amiri", Host, true) == 2, "a grant moves authority to the host and leaves the owner");
        Check(t.AuthorityOf("s-wolf", Host, true) == Host, "the grant covers the character's summon");
        Check(t.EpochOf("u-amiri") == e + 1 && t.GrantReason("u-amiri") == "away" && t.GrantCount == 2, "a grant raises the epoch and keeps its reason");
        t.SetOwner("u-linzi", 3);
        List<string> back = t.ReturnAllOf(2);
        Check(back.SequenceEqual(new[] { "u-amiri" }) && t.AuthorityOf("u-amiri", Host, true) == 2 && t.AuthorityOf("u-linzi", Host, true) == Host, "handing back covers only what the player still owns (Linzi went to player 3 meanwhile: her grant stays)");
        Check(t.Revoke("u-linzi") && t.AuthorityOf("u-linzi", Host, true) == 3 && !t.Revoke("u-linzi"), "revoking one grant");
        t.GrantTo("s-wolf", 4, "test");
        Check(t.AuthorityOf("s-wolf", Host, true) == 4 && t.Resolve("s-wolf", Host, true) == 2, "a grant on the summon itself beats its summoner's owner");
        t.ClearGrants();
        Check(t.GrantCount == 0 && t.AuthorityOf("s-wolf", Host, true) == 2, "clearing grants");
    }

    static void Digests()
    {
        var a = new EntityTable(16); var b = new EntityTable(16);
        a.SetOwner("u-1", 2); a.SetOwner("u-2", 3);
        b.SetOwner("u-2", 3); b.SetOwner("u-1", 2);
        Check(a.Digest() == b.Digest(), "the digest does not depend on the order entries were made");
        b.SetOwner("u-1", 3);
        Check(a.Digest() != b.Digest(), "a different owner gives a different digest");
        var units = new[] { "u-1", "u-2", "u-3" };
        var c = new EntityTable(16); c.SetOwner("u-1", 2); c.SetOwner("u-2", 3); c.SetOwner("u-3", Host);
        Check(a.ResolvedDigest(units, Host, true) == c.ResolvedDigest(units, Host, true), "resolved digests agree when one copy keeps a host entry the other leaves out");
        c.GrantTo("u-1", Host, "away");
        Check(a.ResolvedDigest(units, Host, true) != c.ResolvedDigest(units, Host, true), "a grant shows in the resolved digest");
        Check(a.Summary().Contains("owners=2") && a.Row("u-1", Host, true).Contains("owner=2 authority=2"), "summary and row for the bot");
    }

    // ------------------------------------------------------------ sessions

    sealed class P { public string Name; public RecoverFakeGame G; public Session S; public PartyHubEnd End; }

    sealed class Rig
    {
        public readonly RecoverFakeGame HG = new RecoverFakeGame("en-host");
        public readonly Session H;
        public readonly PartyHub Hub = new PartyHub();
        public readonly List<P> Players = new List<P>();
        public Rig()
        {
            HG.Digest["area"] = "Oleg";
            H = new Session(HG) { ReadySaveMinutes = 0 };
            H.StartHost(Hub, "Host", "hosting");
        }
        public P Join(string name)
        {
            var p = new P { Name = name, G = new RecoverFakeGame("en-" + name) };
            p.G.Digest["area"] = "Oleg";
            p.S = new Session(p.G) { PlayerKey = "key-" + name };
            P me = p;
            Func<ITransport> connect = () => { me.End = Hub.Connect(); return me.End; };
            p.S.Join(connect(), name, "joining", connect, "mem:" + name);
            Players.Add(p);
            return p;
        }
        public IEnumerable<Session> All { get { return new[] { H }.Concat(Players.Select(p => p.S)); } }
        public void Step(double seconds) { for (double e = 0; e < seconds; e += 0.05) foreach (Session s in All.ToList()) s.Update(0.05f); }
        public bool Until(Func<bool> done, double seconds) { for (double e = 0; e < seconds && !done(); e += 0.25) Step(0.25); return done(); }
        public void Stop() { foreach (Session s in All) s.Stop(); }
        public bool Agree() { string d = H.EntityDigest(); return Players.All(p => p.S.EntityDigest() == d); }
        public string Digests() { return string.Join(" ", All.Select(s => s.EntityDigest()).ToArray()); }
    }

    static CommandMsg Move(string unit) { return new CommandMsg { UnitId = unit, Kind = CommandKind.Move, HasPoint = true, X = 3 }; }
    static int Ran(RecoverFakeGame g, string unit) { return g.Executed.Count(c => c.UnitId == unit && c.Kind == CommandKind.Move); }

    static void Copies()
    {
        FeatureSwitches.Set(FeatureSwitches.SummonOwner, true);
        var r = new Rig();
        try
        {
            P a = r.Join("Ann"), b = r.Join("Bo"), c = r.Join("Cy");
            r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(2);
            r.H.Assign("u-amiri", a.S.LocalId); r.H.Assign("u-linzi", b.S.LocalId); r.H.Assign("u-main", c.S.LocalId);
            r.Step(2);
            Check(r.Players.All(p => p.S.Welcomed) && r.H.Party.Count > 0, "copies: three players joined, party known (" + r.H.Party.Count + ")");
            Check(r.Agree(), "copies: all four agree on who owns and controls the party (" + r.Digests() + ")");
            Check(r.All.All(s => s.AuthorityOf("u-amiri") == a.S.LocalId && s.OwnerOf("u-amiri") == a.S.LocalId), "copies: Amiri is Ann's everywhere, owner and authority");

            // Ann's summon, and its summon, noted on every copy (the host when its summon rule runs, the others on a click).
            foreach (Session s in r.All) { s.NoteSummoner("s-wolf", "u-amiri"); s.NoteSummoner("s-pup", "s-wolf"); }
            Check(r.All.All(s => s.OwnerOf("s-wolf") == a.S.LocalId && s.OwnerOf("s-pup") == a.S.LocalId), "copies: Ann's summon and its summon are hers on every copy");
            int hostRan = Ran(r.HG, "s-pup");
            Check(a.S.OnLocalCommand("s-pup", Move("s-pup")), "copies: Ann orders the summon's summon (" + a.S.LastVerdict + ")");
            r.Step(1);
            Check(Ran(r.HG, "s-pup") == hostRan + 1, "copies: the host accepts it (the chain resolves to Ann there too)");
            Check(!b.S.OnLocalCommand("s-wolf", Move("s-wolf")), "copies: Bo may not order Ann's summon (" + b.S.LastVerdict + ")");

            // Many summons: the oldest are forgotten one by one, not all at once.
            for (int i = 0; i < Session.MaxSummoners + 10; i++) r.H.NoteSummoner("s-many-" + i, "u-linzi");
            Check(r.H.SummonerOf("s-many-20") == "u-linzi" && r.H.SummonerOf("s-many-0") == null && r.H.SummonerOf("s-many-" + (Session.MaxSummoners + 9)) == "u-linzi",
                "copies: past " + Session.MaxSummoners + " summons only the oldest are forgotten (the old list was cleared whole)");
            foreach (Session s in r.All) s.NoteSummoner("s-wolf", "u-amiri");   // forgotten as one of the oldest; noted again on its next order

            // Ann drops: the host takes Amiri; the others hear it and agree.
            a.End.Disconnect(0);
            r.Step(1);
            Check(r.H.OwnerOf("u-amiri") == Session.HostId && r.H.AuthorityOf("u-amiri") == Session.HostId, "drop: the host has Amiri");
            r.Until(() => b.S.OwnerOf("u-amiri") == Session.HostId && c.S.OwnerOf("u-amiri") == Session.HostId, 10);
            Check(r.H.EntityDigest() == b.S.EntityDigest() && r.H.EntityDigest() == c.S.EntityDigest(), "drop: the host, Bo and Cy agree again (" + r.Digests() + ")");
            Check(r.H.OwnerOf("s-wolf") == Session.HostId, "drop: Ann's summon follows Amiri to the host");

            // Ann comes back by herself and gets Amiri, and with Amiri the summon.
            bool back = r.Until(() => a.S.Welcomed && r.H.Players.Count == 4 && r.H.OwnerOf("u-amiri") == a.S.LocalId, 90);
            r.Step(2);
            Check(back && r.H.OwnerOf("s-wolf") == a.S.LocalId, "rejoin: Ann has Amiri and the summon again (" + r.H.LeaveNotice + ")");
            Check(r.Agree(), "rejoin: all four agree again (" + r.Digests() + ")");
            hostRan = Ran(r.HG, "s-wolf");
            Check(a.S.OnLocalCommand("s-wolf", Move("s-wolf")), "rejoin: Ann orders the summon (" + a.S.LastVerdict + ")");
            r.Step(1);
            Check(Ran(r.HG, "s-wolf") == hostRan + 1, "rejoin: the host runs it");
            Check(r.H.EntitySummary().Contains("grants=0"), "S1 sets no grants: authority is ownership (" + r.H.EntitySummary() + ")");
        }
        finally { r.Stop(); }
    }
}

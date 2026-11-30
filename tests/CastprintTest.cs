using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Thread "castcheck" (issue #89, step 1 of #18): the report-only texts for ability uses, spell slots and known spells. No ports, no game.</summary>
static class CastprintTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[castprint] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Resources(); Slots(); Known(); Print(); Switch(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "CASTPRINT PASSED" : "CASTPRINT: " + failed + " FAILED");
        return failed;
    }

    static KeyValuePair<string, int> R(string name, int amount) { return new KeyValuePair<string, int>(name, amount); }

    static void Resources()
    {
        var a = new Dictionary<string, int>(); a["RageResource"] = 7; a["ChannelEnergyResource"] = 3; a["LayOnHandsResource"] = 0;
        var b = new Dictionary<string, int>(); b["LayOnHandsResource"] = 0; b["ChannelEnergyResource"] = 3; b["RageResource"] = 7;
        string text = Castprint.Resources(a);
        Check(text == "ChannelEnergyResource=3,LayOnHandsResource=0,RageResource=7", "resources are name=amount, sorted by name (" + text + ")");
        Check(Castprint.Resources(b) == text, "the dictionary's order does not matter");
        b["RageResource"] = 6;
        Check(Castprint.Resources(b) != text, "one use spent: another text");
        Check(Castprint.Resources(null) == "none" && Castprint.Resources(new Dictionary<string, int>()) == "none", "no resources is \"none\"");
        Check(Castprint.Resources(new[] { R("b", 2), R("a", 1), R("b", 1) }) == "a=1,b=1,b=2", "two resources of one name are both listed, in a fixed order");
        Check(Castprint.Resources(new[] { R(null, 4) }) == "=4", "a resource without a name does not throw");
    }

    static void Slots()
    {
        Check(Castprint.Spontaneous(new[] { 0, 5, 3, 0, 0, 0, 0, 0, 0, 0 }) == "sp=5/3", "spontaneous slots per level 1-9, later empty levels left out");
        Check(Castprint.Spontaneous(new[] { 9, 4, 0, 2, 0, 0, 0, 0, 0, 0 }) == "sp=4/0/2", "cantrips (level 0) are not written; a 0 between levels is");
        Check(Castprint.Spontaneous(new int[10]) == "sp=0" && Castprint.Spontaneous(null) == "sp=0" && Castprint.Spontaneous(new int[0]) == "sp=0", "an empty book is sp=0");
        Check(Castprint.Spontaneous(new[] { 0, 1, 1, 1, 1, 1, 1, 1, 1, 6 }) == "sp=1/1/1/1/1/1/1/1/6", "all nine levels");
        Check(Castprint.Spontaneous(new[] { 0, 2, 2 }) != Castprint.Spontaneous(new[] { 0, 2, 1 }), "one cast spent: another text");

        var ready = new[] { 0, 3, 1, 0, 0, 0, 0, 0, 0, 0 };
        var filled = new[] { 4, 4, 2, 1, 0, 0, 0, 0, 0, 0 };
        Check(Castprint.Memorized(ready, filled, null) == "mem=3.4/1.2/0.1", "prepared slots: ready.filled per level, a level with only spent slots is kept (" + Castprint.Memorized(ready, filled, null) + ")");
        Check(Castprint.Memorized(null, null, null) == "mem=0.0" && Castprint.Memorized(new int[10], new int[10], null) == "mem=0.0", "an empty prepared book is mem=0.0");

        var x = new Castprint.Bag(); x.Add(1, "aaa", 1); x.Add(1, "bbb", 0); x.Add(2, "ccc", 1);
        var y = new Castprint.Bag(); y.Add(2, "ccc", 1); y.Add(1, "aaa", 1); y.Add(1, "bbb", 0);
        string withHash = Castprint.Memorized(ready, filled, x);
        Check(withHash.StartsWith("mem=3.4/1.2/0.1 #") && withHash.Length == "mem=3.4/1.2/0.1 #".Length + 8, "the hash of what is prepared follows (" + withHash + ")");
        Check(Castprint.Memorized(ready, filled, y) == withHash, "the order of the slots does not matter");
        var z = new Castprint.Bag(); z.Add(1, "aaa", 1); z.Add(1, "bbb", 0); z.Add(2, "ddd", 1);
        Check(Castprint.Memorized(ready, filled, z) != withHash, "another spell in a slot, same counts: another text");
        var s = new Castprint.Bag(); s.Add(1, "aaa", 0); s.Add(1, "bbb", 1); s.Add(2, "ccc", 1);
        Check(Castprint.Memorized(ready, filled, s) != withHash, "the other of two slots spent, same counts: another text");
        var l = new Castprint.Bag(); l.Add(2, "aaa", 1); l.Add(1, "bbb", 0); l.Add(1, "ccc", 1);
        Check(l.Hash != x.Hash, "two spells swapped between levels: another hash");
    }

    static void Known()
    {
        var a = new Castprint.Bag(); var b = new Castprint.Bag();
        var guids = new List<string>();
        for (int i = 0; i < 200; i++) guids.Add((i * 7919).ToString("x8") + "0123456789abcdef01234567");
        for (int i = 0; i < guids.Count; i++) a.Add(i % 10, guids[i]);
        for (int i = guids.Count - 1; i >= 0; i--) b.Add(i % 10, guids[i]);
        string text = Castprint.Known(a);
        Check(text.StartsWith("200:") && text.Length == 12, "known spells are count:hash (" + text + ")");
        Check(Castprint.Known(b) == text, "the same spells in another order: same text");
        b.Add(3, "ffffffffffffffffffffffffffffffff");
        Check(Castprint.Known(b).StartsWith("201:") && Castprint.Known(b) != text, "one spell more (a copied scroll): another text");
        var c = new Castprint.Bag();
        for (int i = 0; i < guids.Count; i++) c.Add(i % 10, i == 77 ? "ffffffffffffffffffffffffffffffff" : guids[i]);
        Check(Castprint.Known(c).StartsWith("200:") && Castprint.Known(c) != text, "one spell replaced, same count: another text");
        var d = new Castprint.Bag(); d.Add(1, "x"); d.Add(1, "x");
        var e = new Castprint.Bag(); e.Add(1, "x");
        Check(d.Hash != e.Hash && d.Count == 2 && d.Hash != new Castprint.Bag().Hash, "the same entry twice is not the same as once, or as none");
        Check(Castprint.Known(null) == Castprint.Known(new Castprint.Bag()) && Castprint.Known(null).StartsWith("0:"), "no known spells is 0:hash");
        // No two of 2000 one-entry bags share a hash (a weak mix would).
        var seen = new HashSet<string>(); bool unique = true;
        for (int i = 0; i < 2000; i++) { var one = new Castprint.Bag(); one.Add(i % 10, (i * 31).ToString("x8")); if (!seen.Add(one.Hash)) unique = false; }
        Check(unique, "2000 different entries give 2000 different hashes");
    }

    static void Print()
    {
        string p = Castprint.Print("a=1", new[] { "sp=3/1" }, new[] { "12:abcdef01" });
        string[] w = p.Split(' ');
        Check(w.Length == 6 && w[0] == "res" && w[2] == "slots" && w[4] == "known" && w[1].Length == 8 && w[3].Length == 8 && w[5].Length == 8, "the bot line is res <hash> slots <hash> known <hash> (" + p + ")");
        Check(Castprint.Print("a=1", new[] { "sp=3/1" }, new[] { "12:abcdef01" }) == p, "the same values give the same line");
        string q = Castprint.Print("a=0", new[] { "sp=3/1" }, new[] { "12:abcdef01" });
        Check(q.Split(' ')[1] != w[1] && q.Split(' ')[3] == w[3] && q.Split(' ')[5] == w[5], "a spent resource changes only the res hash");
        string r = Castprint.Print("a=1", new[] { "sp=3/0" }, new[] { "12:abcdef01" });
        Check(r.Split(' ')[1] == w[1] && r.Split(' ')[3] != w[3], "a spent slot changes only the slots hash");
        Check(Castprint.Print(null, null, null).Split(' ').Length == 6, "nothing at all still gives a full line");
        Check(Castprint.Hash(new[] { "ab", "c" }) != Castprint.Hash(new[] { "a", "bc" }), "the hash keeps the parts apart");
    }

    static void Switch()
    {
        FeatureInfo info = null;
        foreach (FeatureInfo f in FeatureSwitches.All) if (f.Name == FeatureSwitches.CastCheck) info = f;
        Check(info != null && info.Side == "both" && !info.OptIn, "the castcheck switch exists, for host and players, and is not opt-in");
        Check(FeatureSwitches.On(FeatureSwitches.CastCheck), "castcheck is on by default (report only)");
        Check(Session.IsReportOnly("info.party.Valerie.res") && Session.IsReportOnly("info.party.Octavia_Companion.slots.WizardSpellbook") && Session.IsReportOnly("info.party.Linzi~1234abcd.known.BardSpellbook"),
            "the casting keys are report-only keys (never a difference, never a reload)");
    }
}

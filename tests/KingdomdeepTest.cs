// Thread "kingdom across copies" (switch "kingdomdeep"): the whole kingdom as one word per part (src/Kingdomdeep.cs),
// and the fingerprint's "deep" part that the in-place patch never copies. No sockets.
using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

static class KingdomdeepTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[kingdomdeep] " + what); if (!ok) failed++; }

    static Dictionary<string, IList<string>> Sample()
    {
        var d = new Dictionary<string, IList<string>>();
        foreach (string p in Kingdomdeep.AllParts) d[p] = new List<string>();
        d["day"] = new List<string> { "day=40", "turn=40", "start=0" };
        d["stats"] = new List<string> { "Community:12:2", "Loyalty:8:1" };
        d["buffs"] = new List<string> { "KingdomBuffFeast@Capital:52", "KingdomBuffPlague@Region2:47" };
        d["decks"] = new List<string> { "E1", "E2", "E3" };
        d["history"] = new List<string> { "ClaimRegion@R1:3:5:Solution", "Bandits@R1:20:4:Solution" };
        d["artisans"] = new List<string> { "Smith@R1:b:t100:0-0:p30-45:n1" };
        return d;
    }

    public static int Run()
    {
        failed = 0;
        try { Tokens(); DeepPart(); BotLine(); Patch(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        return failed;
    }

    static void Tokens()
    {
        Check(Kingdomdeep.Token("buffs", new[] { "a", "b" }) == Kingdomdeep.Token("buffs", new[] { "b", "a" }), "an unordered part (buffs) hashes the same in any order");
        Check(Kingdomdeep.Token("decks", new[] { "a", "b" }) != Kingdomdeep.Token("decks", new[] { "b", "a" }), "an ordered part (a deck is drawn from its front) does not");
        Check(Kingdomdeep.Token("history", new[] { "a", "b" }) != Kingdomdeep.Token("history", new[] { "b", "a" }), "nor does the event history");
        Check(Kingdomdeep.Token("buffs", new string[0]).StartsWith("0#") && Kingdomdeep.Token("buffs", null).StartsWith("0#"), "an empty part counts 0");
        Check(Kingdomdeep.Token("buffs", new[] { "ab", "c" }) != Kingdomdeep.Token("buffs", new[] { "a", "bc" }), "entries are kept apart in the hash");
        Check(Kingdomdeep.Token("buffs", new[] { "x" }).Split('#')[1].Length == 8, "the hash is 8 hex digits");
        foreach (string p in Kingdomdeep.DeepParts) Check(Array.IndexOf(Kingdomdeep.AllParts, p) >= 0, "deep part " + p + " is also reported by kingdom-full");
        Check(Kingdomdeep.AllParts.Distinct().Count() == Kingdomdeep.AllParts.Length, "no part is named twice");
    }

    static void DeepPart()
    {
        var a = Sample();
        string print = Kingdomdeep.Print(a);
        Check(print.Length == 8 && print == Kingdomdeep.Print(Sample()), "the deep value is stable: " + print);

        // A kingdom buff ran out on the host's day; the joined copy (which runs no kingdom day) still has it.
        var host = Sample(); host["buffs"] = new List<string> { "KingdomBuffFeast@Capital:52" };
        Check(Kingdomdeep.Print(host) != print, "a buff that ran out on one copy only changes the deep value");
        var deck = Sample(); deck["decks"] = new List<string> { "E2", "E3" };
        Check(Kingdomdeep.Print(deck) != print, "a card drawn from the deck changes it");
        var art = Sample(); art["artisans"] = new List<string> { "Smith@R1:b:t110:0-0:p45-60:n1" };
        Check(Kingdomdeep.Print(art) != print, "an artisan's new production days change it");

        // Parts the patch already copies (or compares) are not in "deep": no second reload for them.
        var stats = Sample(); stats["stats"] = new List<string> { "Community:13:2", "Loyalty:8:1" };
        var day = Sample(); day["day"] = new List<string> { "day=41", "turn=41", "start=0" };
        Check(Kingdomdeep.Print(stats) == print && Kingdomdeep.Print(day) == print, "stats and the day (copied by the patch) do not change the deep value");

        var missing = Sample(); missing.Remove("timeline");
        var missing2 = Sample(); missing2["timeline"] = null;
        Check(Kingdomdeep.Print(missing) == Kingdomdeep.Print(missing2) && Kingdomdeep.Print(missing) != print, "a part that could not be read counts as '?' the same way on every copy");
    }

    static void BotLine()
    {
        string a = "ok: " + Kingdomdeep.Line(Sample());
        Check(a.StartsWith("ok: kfull "), "the bot line starts with kfull and a hash: " + a.Substring(0, Math.Min(60, a.Length)));
        foreach (string p in Kingdomdeep.AllParts)
        {
            string w = TestBot.WordsAfter(a, p, 1);
            Check(w != null && w.Contains("#"), "expect-same " + p + " reads one word: " + w);
        }
        var other = Sample(); other["buffs"] = new List<string>();
        string b = "ok: " + Kingdomdeep.Line(other);
        Check(string.Join(",", Kingdomdeep.Differing(a, b).ToArray()) == "buffs", "Differing names the one part: " + string.Join(",", Kingdomdeep.Differing(a, b).ToArray()));
        Check(TestBot.WordsAfter(a, "kfull", 1) != TestBot.WordsAfter(b, "kfull", 1), "expect-same kfull reads one word over every part");
        Check(Kingdomdeep.Differing(a, a).Count == 0, "the same line: nothing differs");

        var none = new Dictionary<string, IList<string>>();
        Check(Kingdomdeep.Line(none).Contains(" buffs ? "), "a part not read shows ?");

        Check(Kingdomdeep.PartFor("BUFFS") == "buffs" && Kingdomdeep.PartFor("nothing") == null && Kingdomdeep.PartFor(null) == null, "part names for kingdom-full <part>, any case");
        string list = Kingdomdeep.List("buffs", new[] { "b x", "a" });
        Check(list.StartsWith("buffs 2#") && list.EndsWith(" a,b_x"), "kingdom-full <part> lists the entries sorted, one word each: " + list);
        Check(Kingdomdeep.List("decks", new[] { "b", "a" }).EndsWith(" b,a"), "an ordered part keeps its order");
        var many = Enumerable.Range(0, 50).Select(i => "e" + i.ToString("00")).ToList();
        Check(Kingdomdeep.List("buffs", many, 40).EndsWith(" +10 more"), "a long part is cut with a count");
        Check(Kingdomdeep.List("buffs", null).Contains("not readable") && Kingdomdeep.List("buffs", new string[0]).EndsWith(" -"), "none readable / none at all");
    }

    static void Patch()
    {
        // The fingerprint with the deep part: a difference there is never copied in place, it loads the host's save.
        string a = "founded=True;turn=3;bp=50;unrest=Stable;name#1f;resources=0;finished=3;events=2:aa;regions=1:rr;deep=11111111;leaders=3:ll";
        string b = a.Replace("deep=11111111", "deep=22222222");
        List<int> rm;
        string why = KingdomPatch.Plan(b, a, null, null, out rm);
        Check(why != null && why.Contains(Kingdomdeep.PartName), "a deep difference is left to the host's save: " + why);
        Check(Array.IndexOf(KingdomPatch.PlainParts, Kingdomdeep.PartName) < 0, "deep is not a plain part");
        string c = b.Replace("turn=3", "turn=4");
        why = KingdomPatch.Plan(c, a, null, null, out rm);
        Check(why != null && why.Contains("deep") && !why.Contains("turn"), "with a plain difference beside it, only deep is named: " + why);
        Check(KingdomPatch.Plan(a.Replace("turn=3", "turn=4"), a, null, null, out rm) == null, "the same deep value and a new turn: still copied in place");

        FeatureInfo f = FeatureSwitches.Find(FeatureSwitches.KingdomDeep);
        Check(f != null && f.Default, "the switch kingdomdeep exists and is on by default");
        Check(f != null && f.MustMatchOnAll, "it must be the same on every copy (otherwise the fingerprints never agree)");
    }
}

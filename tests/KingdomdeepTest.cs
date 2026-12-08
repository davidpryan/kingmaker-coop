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
        try { Tokens(); DeepPart(); BotLine(); Patch(); ArtisanDay(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        return failed;
    }

    /// <summary>Third review pass: a production day on the host (started-on, count, turns without masterpiece move) does
    /// not change the compared artisan line; a story change (building, tier, masterpiece) does.</summary>
    static void ArtisanDay()
    {
        string before = Kingdomdeep.ArtisanLine("Smith", "Oleg", true, "100", false, false, 3, 10, 17, 0, false);
        string after = Kingdomdeep.ArtisanLine("Smith", "Oleg", true, "100", false, false, 4, 17, 24, 1, false);
        Check(before == after, "artisans: a production day does not change the compared line (" + before + ")");
        Check(before != Kingdomdeep.ArtisanLine("Smith", "Oleg", true, "110", false, false, 3, 10, 17, 0, false), "artisans: a tier unlocked does");
        Check(before != Kingdomdeep.ArtisanLine("Smith", "Oleg", true, "100", true, false, 3, 10, 17, 0, false), "artisans: a masterpiece unlocked does");
        Check(Kingdomdeep.ArtisanLine("Smith", "Oleg", true, "100", false, false, 3, 10, 17, 2, true).Contains(":p10-17:n2"), "artisans: the bot's full line keeps the production fields");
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

    static string P(Dictionary<string, IList<string>> d) { return string.Join(";", Kingdomdeep.PrintParts(d).ToArray()); }
    static string Part(Dictionary<string, IList<string>> d, string name) { return Kingdomdeep.PrintParts(d).First(x => x.StartsWith(name + "=")); }

    static void DeepPart()
    {
        var a = Sample();
        string print = P(a);
        Check(print == P(Sample()) && print.StartsWith("kbuffs=2#") && print.Contains(";kdecks=3#") && print.Contains(";ktimeline=0#") && print.Contains(";deep="), "the fingerprint parts: " + print);

        // A kingdom buff ran out on the host's day; the joined copy (which runs no kingdom day) still has it.
        var host = Sample(); host["buffs"] = new List<string> { "KingdomBuffFeast@Capital:52" };
        Check(Part(host, "kbuffs") != Part(a, "kbuffs") && Part(host, "deep") == Part(a, "deep"), "a buff that ran out changes kbuffs (copied in place), not deep");
        var deck = Sample(); deck["decks"] = new List<string> { "E2", "E3" };
        Check(Part(deck, "kdecks") != Part(a, "kdecks") && Part(deck, "deep") == Part(a, "deep"), "a card drawn changes kdecks only");
        var art = Sample(); art["artisans"] = new List<string> { "Smith@R1:b:t110:0-0:p45:n1" };
        Check(Part(art, "deep") != Part(a, "deep"), "an artisan's new production changes deep (the host's save)");
        var hist = Sample(); hist["history"] = new List<string> { "ClaimRegion@R1:3:5:Solution" };
        Check(Part(hist, "deep") != Part(a, "deep"), "the event history changes deep");

        var stats = Sample(); stats["stats"] = new List<string> { "Community:13:2", "Loyalty:8:1" };
        var day = Sample(); day["day"] = new List<string> { "day=41", "turn=41", "start=0" };
        // PR 749 game run: they were not "compared elsewhere" (story.kingdom held neither), so they are parts of their own now
        Check(Part(stats, "deep") == Part(a, "deep") && Part(day, "deep") == Part(a, "deep"), "stats and the day (copied by the patch) leave deep alone");
        Check(Part(stats, "kstats") != Part(a, "kstats") && Part(day, "kday") != Part(a, "kday"), "but change kstats and kday, which the patch copies");

        var missing = Sample(); missing.Remove("npcs");
        var missing2 = Sample(); missing2["npcs"] = null;
        Check(P(missing) == P(missing2) && P(missing) != print, "a part that could not be read counts as '?' the same way on every copy");

        // the in-place copy's rules
        var here = new List<string> { "A@R:10", "B@R:-1", "C@R:12", "D@R:30" };
        List<int> rm = Kingdomdeep.BuffRemovals(here, new List<string> { "B@R:-1", "D@R:30" }, 12);
        Check(rm != null && rm.SequenceEqual(new[] { 2, 0 }), "buffs that ran out by the host's day are removed here, highest first");
        Check(Kingdomdeep.BuffRemovals(here, new List<string> { "A@R:10", "C@R:12", "D@R:30" }, 12) == null, "a never-ending buff gone on the host: not copied (the save)");
        Check(Kingdomdeep.BuffRemovals(here, new List<string> { "B@R:-1", "C@R:12", "D@R:30" }, 9) == null, "a buff gone before its day: not copied");
        Check(Kingdomdeep.BuffRemovals(here, new List<string> { "B@R:-1", "D@R:30", "E@R:40" }, 12) == null, "a buff added on the host: not copied");
        Check(Kingdomdeep.BuffRemovals(here, here, 12).Count == 0, "the same buffs: nothing to do");
        Check(Kingdomdeep.Appended(new[] { "a:1:y" }, new[] { "a:1:y", "b:2:n" }).SequenceEqual(new[] { "b:2:n" }), "timeline: the host's new entries are added at the end");
        Check(Kingdomdeep.Appended(new[] { "x:1:y" }, new[] { "a:1:y", "b:2:n" }) == null && Kingdomdeep.Appended(new[] { "a", "b" }, new[] { "a" }) == null, "timeline: not a continuation, not copied");
        Check(Kingdomdeep.IsCopiedPrintPart("kbuffs") && Kingdomdeep.IsCopiedPrintPart("ktimeline") && !Kingdomdeep.IsCopiedPrintPart("deep") && !Kingdomdeep.IsCopiedPrintPart("buffs"), "copied fingerprint parts");
        // PR 749 game run: a stat or build-point figure that changed alone on the host never started a correction
        List<int> rmFin;
        foreach (string p in new[] { "day", "econ", "stats", "unrestlog" })
        {
            Check(Kingdomdeep.IsCopiedPrintPart(Kingdomdeep.PrintName(p)), "k" + p + " is copied in place");
            var pa = Sample(); var pb = Sample(); pb[p] = new List<string>(pb[p]) { "changed=1" };
            var differ = KingdomPatch.Differing(string.Join(";", Kingdomdeep.PrintParts(pa).ToArray()), string.Join(";", Kingdomdeep.PrintParts(pb).ToArray()));
            Check(differ.Count == 1 && differ.Contains("k" + p), "a change of only " + p + " shows in the fingerprint as k" + p + " (" + string.Join(",", differ.ToArray()) + ")");
            Check(KingdomPatch.Plan("turn=1;" + string.Join(";", Kingdomdeep.PrintParts(pa).ToArray()), "turn=1;" + string.Join(";", Kingdomdeep.PrintParts(pb).ToArray()), null, new List<string>(), out rmFin) == null,
                "and the in-place correction takes it (no save)");
        }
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
        string a = "founded=True;turn=3;bp=50;unrest=Stable;name#1f;resources=0;finished=3;events=2:aa;regions=1:rr;kbuffs=2#aa;kdecks=3#bb;ktimeline=1#cc;deep=11111111;leaders=3:ll";
        List<int> rm;
        string why = KingdomPatch.Plan(a.Replace("deep=11111111", "deep=22222222"), a, null, null, out rm);
        Check(why != null && why.Contains(Kingdomdeep.PartName), "a deep difference is left to the host's save: " + why);
        Check(Array.IndexOf(KingdomPatch.PlainParts, Kingdomdeep.PartName) < 0, "deep is not a plain part");
        string day = a.Replace("turn=3", "turn=4").Replace("kbuffs=2#aa", "kbuffs=1#ab").Replace("kdecks=3#bb", "kdecks=2#bc").Replace("ktimeline=1#cc", "ktimeline=2#cd");
        Check(KingdomPatch.Plan(day, a, null, null, out rm) == null, "a plain kingdom day (turn, a buff ran out, a card drawn, a timeline entry) is copied in place: no save");
        why = KingdomPatch.Plan(day.Replace("deep=11111111", "deep=33333333"), a, null, null, out rm);
        Check(why != null && why.Contains("deep") && !why.Contains("kbuffs") && !why.Contains("turn"), "with a deep difference beside them, only deep is named: " + why);

        FeatureInfo f = FeatureSwitches.Find(FeatureSwitches.KingdomDeep);
        Check(f != null && f.Default, "the switch kingdomdeep exists and is on by default");
        Check(f != null && f.MustMatchOnAll, "it must be the same on every copy (otherwise the fingerprints never agree)");
    }
}

using System;
using System.Linq;
using KingmakerCoop;

/// <summary>Issue #546 (switch "itemenchant"): the enchantment part of an item's state text, and what a joined copy adds.</summary>
static class ItemenchantTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[itemenchant] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Format(); Plan(); Wiring(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "ITEMENCHANT PASSED" : "ITEMENCHANT: " + failed + " FAILED");
        return failed;
    }

    static void Format() {
        Check(Itemenchant.Part(null) == "" && Itemenchant.Part(new string[0]) == "", "no enchantments: no part");
        Check(Itemenchant.Part(new[] { "bb11", "aa22" }) == "en=aa22+bb11", "guids are sorted, so equal sets give equal text");
        Check(Itemenchant.Part(new[] { "aa22", "x;y", "c/d", "" }) == "en=aa22", "a guid that could break the separators is left out");
        Check(Itemenchant.Part(Enumerable.Range(0, 20).Select(i => "a" + i.ToString("x2"))).Split('+').Length == Itemenchant.MaxPerItem, "the list is capped per item");
        Check(Itemenchant.Append("c=1;id=1", new[] { "aa22" }) == "c=1;id=1;en=aa22", "the part follows the other parts");
        Check(Itemenchant.Append("", new[] { "aa22" }) == "en=aa22" && Itemenchant.Append("c=1", null) == "c=1" && Itemenchant.Append(null, null) == "", "empty cases");
        Check(string.Join(",", Itemenchant.Parse("c=2;en=bb11+aa22;nr=1").ToArray()) == "aa22,bb11", "Parse finds the guids, sorted, whatever the part's place");
        Check(Itemenchant.Parse("c=2;id=1").Count == 0 && Itemenchant.Parse("").Count == 0 && Itemenchant.Parse(null).Count == 0, "no part: none");
        Check(Itemenchant.Parse("en=aa22+;x+bb11").Count == 1, "an unsafe guid in a received text is dropped");
        Check(Itemenchant.Strip("c=1;en=aa22;nr=0") == "c=1;nr=0" && Itemenchant.Strip("en=aa22") == "" && Itemenchant.Strip(null) == "", "Strip removes only the enchantment part");
        string s = Itemenchant.Append("id=1", new[] { "cc33", "aa22" });
        Check(Itemenchant.Part(Itemenchant.Parse(s)) == "en=aa22+cc33" && Itemenchant.Strip(s) == "id=1", "format and parse round-trip");
    }

    static void Plan() {
        System.Collections.Generic.List<string> add, extra;
        Itemenchant.Plan(new string[0], new[] { "aa22" }, out add, out extra);
        Check(add.Count == 1 && add[0] == "aa22" && extra.Count == 0, "an enchantment only the host has is added");
        Itemenchant.Plan(new[] { "aa22" }, new[] { "aa22" }, out add, out extra);
        Check(add.Count == 0 && extra.Count == 0, "equal sets: nothing to do");
        Itemenchant.Plan(new[] { "aa22", "bb11" }, new[] { "aa22" }, out add, out extra);
        Check(add.Count == 0 && extra.Count == 1 && extra[0] == "bb11", "one only here is reported, never planned for removal");
        Itemenchant.Plan(new[] { "aa22" }, new[] { "aa22", "aa22" }, out add, out extra);
        Check(add.Count == 1 && add[0] == "aa22", "the same enchantment twice on the host: the second is added");
        Itemenchant.Plan(null, null, out add, out extra);
        Check(add.Count == 0 && extra.Count == 0, "null lists are empty lists");
        string line = Itemenchant.Say("Longsword", new[] { "a" }, new[] { "b", "c" }, new string[0]);
        Check(line.Contains("#546") && line.Contains("1 enchantment(s) added") && line.Contains("2 not on the host"), "the log line names the issue and the counts");
    }

    static void Wiring() {
        var info = FeatureSwitches.Find(FeatureSwitches.ItemEnchant);
        Check(info != null && info.Name == "itemenchant" && info.Side == "both", "the switch 'itemenchant' exists");
        Check(info != null && info.OptIn, "it is an opt-in switch");
    }
}

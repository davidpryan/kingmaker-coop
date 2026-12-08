using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>The filter words and text pieces of the bot's "bp-dump" action (src/Bpdump.cs). No game, no network.</summary>
static class BpdumpTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[bpdump] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Filters(); Text(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "BPDUMP PASSED" : "BPDUMP: " + failed + " FAILED");
        return failed;
    }

    static void Filters()
    {
        string err;
        BpFilter f = BpFilter.Parse(new[] { "bp-dump", "out.jsonl", "type", "Area|Flag", "name", "Stolen", "max", "7" }, 2, out err);
        Check(f != null && err == null && f.Types.Count == 2 && f.Names.Count == 1 && f.Max == 7 && f.Depth == 14, "type, name and max are read; depth keeps its default");
        var chain = new List<string> { "BlueprintAreaPart", "BlueprintArea", "BlueprintScriptableObject" };
        Check(f.Matches("0123", chain, "StolenLands_Part1"), "a base class name equal to a type alternative matches, and a name part");
        Check(!f.Matches("0123", chain, "Kingdom"), "a name that lacks the part does not match");
        Check(!f.Matches("0123", new List<string> { "BlueprintUnit", "BlueprintScriptableObject" }, "StolenLands"), "a class that is neither of the types does not match");
        BpFilter g = BpFilter.Parse(new[] { "type", "area" }, 0, out err);
        Check(g.Matches("x", new List<string> { "BlueprintAreaEnterPoint", "BlueprintScriptableObject" }, "n"), "the class name containing the type matches, case ignored");
        Check(!g.Matches("x", new List<string> { "BlueprintUnit", "BlueprintArea" }, "n"), "a base class name only matches when equal, not when it merely contains the type");
        BpFilter h = BpFilter.Parse(new[] { "guid", "AAAA-bbbb|0f0f" }, 0, out err);
        Check(h.ByGuidOnly && h.Matches("aaaabbbb", chain, "n") && h.Matches("0F0F", chain, "n") && !h.Matches("aaaa", chain, "n"), "guids ignore dashes and case; guid alone needs no enumeration");
        Check(BpFilter.Parse(new[] { "type" }, 0, out err) == null && err != null, "a word without a value is refused");
        Check(BpFilter.Parse(new[] { "color", "red" }, 0, out err) == null && err.Contains("unknown"), "an unknown word is refused");
        Check(BpFilter.Parse(new[] { "max", "0" }, 0, out err) == null && BpFilter.Parse(new[] { "depth", "99" }, 0, out err) == null, "max and depth are bounded");
        BpFilter t = BpFilter.Parse(new[] { "has", "DEADbeef|cafe" }, 0, out err);
        Check(t.TextMatches("... deadbeef ...") && t.TextMatches("CAFE") && !t.TextMatches("nothing"), "has looks in the text, case ignored");
        Check(BpFilter.Parse(new string[0], 0, out err).TextMatches("anything"), "no has word: every text passes");
    }

    static void Text()
    {
        Check(Bpdump.SafeFileName("../../etc/pas swd.json") == "passwd.json", "a file name loses its folders and odd characters");
        Check(Bpdump.SafeFileName("..\\.hidden") == "hidden" && Bpdump.SafeFileName("///") == "", "a leading dot goes; nothing left gives an empty name");
        Check(Bpdump.Quote("a\"b\\c\nd\u0001") == "\"a\\\"b\\\\c\\nd\\u0001\"" && Bpdump.Quote(null) == "null", "strings are escaped for JSON");
        Check(Bpdump.Number(1.5) == "1.5" && Bpdump.Number(double.NaN) == "\"NaN\"" && Bpdump.Number(3) == "3", "numbers use the invariant culture; NaN becomes a string");
    }
}

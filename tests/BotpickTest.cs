using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>The rule of the bot's "spawn-first" action (src/Botpick.cs: which blueprint name a list of alternatives
/// means) and the shape of the spawn-* scenario files that use it. No network.</summary>
static class BotpickTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[botpick] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); Files(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "BOTPICK PASSED" : "BOTPICK: " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        var names = new List<string> { "Zarcie_Vendor", "Book_Peddler", "C2_Hassuf", "Hassuf", "OldMerchant", "Merchant_Travelling", null, "Arms_Peddler" };
        string used, why;
        Check(Botpick.First(names, "hassuf", "", out used, out why) == 3 && used == "hassuf", "an exact name is taken before a name that only contains it, case ignored");
        Check(Botpick.First(names, "Merchant", "", out used, out why) == 5, "among the names containing a part, the first by ordinal order is taken (Merchant_Travelling before OldMerchant)");
        Check(Botpick.First(names, "merchant travelling", "", out used, out why) == 5 && Botpick.First(names, "zarcie-vendor", "", out used, out why) == 0, "parts are compared as lower-case letters and digits");
        Check(Botpick.First(names, "Bokken|Oleg|Zarcie|Hassuf", "", out used, out why) == 0 && used == "Zarcie", "alternatives are tried in order; the first that matches decides and is reported");
        Check(Botpick.First(names, "Peddler", "", out used, out why) == 7 && Botpick.First(names, "Peddler", "Arms", out used, out why) == 1, "a part's first match by name is taken; 'except' rules names out");
        Check(Botpick.First(names, "Peddler|any", "Book|Arms", out used, out why) == 2 && used == "any", "'any' is the first name of the list by ordinal order, after the exceptions");
        Check(Botpick.First(names, "any", "", out used, out why) == 7, "'any' alone: the first by ordinal order (Arms_Peddler)");
        int i = Botpick.First(names, "Bokken|Oleg", "Book", out used, out why);
        Check(i == -1 && used == null && why == "none of 6 name(s) is like 'Bokken' or 'Oleg' (left out: names containing 'Book')", "nothing matched: -1 and a reason with the alternatives and the exceptions (" + why + ")");
        Check(Botpick.First(names, "", "", out used, out why) == -1 && why == "no name was given" && Botpick.First(names, "|", "", out used, out why) == -1, "no alternative at all is answered as such");
        Check(Botpick.First(new List<string>(), "any", "", out used, out why) == -1 && Botpick.First(names, "any", "e|a|o", out used, out why) == -1, "an empty list, or one emptied by the exceptions, has no 'any'");
        Check(Botpick.First(new List<string> { "b", "a", "a" }, "a", "", out used, out why) == 1, "equal names: the earlier entry (the caller sorts equal names by guid)");
        Check(Botpick.Describe(names) == "Arms_Peddler, Book_Peddler, C2_Hassuf, Hassuf, Merchant_Travelling, OldMerchant, Zarcie_Vendor" && Botpick.Describe(new List<string>()) == "none", "the list shown is in ordinal order, without empty entries");
        string holds;
        bool v, t, pl, ck;
        Check(Botpick.KindOf("check-talker", out v, out t, out pl, out ck) && !v && t && !pl && ck && Botpick.KindOf("", out v, out t, out pl, out ck) && !t && !ck
            && Botpick.KindOf("vendor-plain-talker", out v, out t, out pl, out ck) && v && t && pl && !ck && !Botpick.KindOf("chatter", out v, out t, out pl, out ck),
            "run C: 'check-talker' is a talker that must have a check, plain or not (run C found no plain one); the other kinds are as before; an unknown kind is refused");
        Check(Botpick.Fits(true, true, true, 1) && !Botpick.Fits(true, true, true, 0) && !Botpick.Fits(true, true, false, 3) && Botpick.Fits(true, false, true, 0) && Botpick.Fits(false, false, false, 0),
            "run B: a check-talker's conversation is plain and holds a skill check; plain-talker needs no check");
        Check(Botpick.Fits(false, true, false, 2) && !Botpick.Fits(false, true, false, 0), "run C: a check-talker may have a conversation that is not plain, but needs a check");
        var order = new List<string[]> { new[] { "0", "Zed", "z1" }, new[] { "1", "Bob", "b2" }, new[] { "0", "Amy", "a1" }, new[] { "1", "Bob", "b1" } };
        order.Sort((a, b) => Botpick.PlainFirst(a[0] == "1", a[1], a[2], b[0] == "1", b[1], b[2]));
        Check(string.Join(",", order.Select(x => x[2]).ToArray()) == "b1,b2,a1,z1", "run C: plain conversations come first, then by name, then by id (" + string.Join(",", order.Select(x => x[2]).ToArray()) + ")");
        Check(Botpick.PlainConversation(new string[0], false, true, out holds) && holds == "no actions" && Botpick.PlainConversation(null, false, true, out holds), "a conversation without any action is plain");
        Check(Botpick.PlainConversation(new[] { "StartTrade", "StartTrade" }, false, true, out holds) && holds == "StartTrade x2", "opening the trade window is the one action a plain conversation may hold (" + holds + ")");
        Check(!Botpick.PlainConversation(new[] { "StartTrade", "UnlockFlag", "GiveItem", "UnlockFlag" }, false, true, out holds) && holds == "GiveItem x1, StartTrade x1, UnlockFlag x2", "any other action makes it not plain, and all are named with counts (" + holds + ")");
        Check(!Botpick.PlainConversation(new[] { "StartTradeAndFight" }, false, true, out holds) && !Botpick.PlainConversation(new[] { "unknown node BlueprintX" }, false, true, out holds), "action names are compared whole; a node kind the walk does not know is not plain");
        Check(!Botpick.PlainConversation(new string[0], true, true, out holds) && holds == "no actions, alignment shift" && !Botpick.PlainConversation(new[] { "StartTrade" }, false, false, out holds) && holds == "StartTrade x1, not read to the end",
            "an alignment shift, or a graph that was not read to the end, is not plain");
        var many = Enumerable.Range(0, 20).Select(n => "n" + n.ToString("00")).ToList();
        Check(Botpick.Describe(many).EndsWith("n11, ... and 8 more") && Botpick.Describe(many).StartsWith("n00, n01"), "a long list shows " + Botpick.ListLimit + " names and how many more");
    }

    static void Files()
    {
        string dir = Directory.GetCurrentDirectory(), repo = null;
        for (int i = 0; i < 4 && dir != null; i++) { if (Directory.Exists(Path.Combine(dir, "tests/scenarios"))) { repo = dir; break; } dir = Path.GetDirectoryName(dir); }
        if (repo == null) { Check(false, "tests/scenarios was not found from " + Directory.GetCurrentDirectory() + " (run the tests from the repository)"); return; }
        foreach (string name in new[] { "spawn-turns", "spawn-dialog", "spawn-trade" })
        {
            string path = Path.Combine(repo, "tests/scenarios", name + ".txt");
            if (!File.Exists(path)) { Check(false, name + ".txt is in tests/scenarios"); continue; }
            string[] lines = File.ReadAllLines(path);
            string[] steps = lines.Where(l => l.Trim().Length > 0 && !l.StartsWith("#")).ToArray();
            Check(lines[0].StartsWith("# Scenario: " + name + " - ") && lines.Any(l => l.StartsWith("# features: ")) && lines.Any(l => l.StartsWith("# Needs:")) && lines.Any(l => l.StartsWith("# Passing:")),
                name + ": header with what it is, '# features:', what it needs and what passing means");
            Check(steps[0] == "H pick mine 0" && steps[1] == "H assign {mine} C" && steps.Any(l => l.StartsWith("expect-instep ")) && steps.Contains("always H assign {mine} {mine.owner}") && steps.Last() == "always H cleanup", name + ": gives member 0 to the client first (#305: picked, and given back at the end; #427: cleaned up last) and checks the copies are in step");
            if (name == "spawn-turns")
            {
                int on = Array.IndexOf(steps, "H tb-set on"), spawn = Array.FindIndex(steps, l => l.StartsWith("H spawn enemy ")), kill = Array.FindIndex(steps, l => l.StartsWith("H kill-enemy")), back = Array.IndexOf(steps, "always H tb-set restore");
                Check(on >= 0 && steps.Contains("C tb-set on") && on < spawn && spawn < kill && kill < back && steps.Contains("always C tb-set restore"), name + ": mode on (both copies) before the spawn, the kill before both copies' old setting is put back (always, #323: after a skip too)");
                Check(steps.Count(l => l == "C tb-end-mine") >= 2 && steps.Count(l => l == "H tb-end-mine") >= 2 && steps.Count(l => l == "C attack {mine}") == 2 && steps.Contains("expect-same order 3"), name + ": turns ended on both copies, two client attacks, the order compared");
            }
            else
            {
                string first = steps.FirstOrDefault(l => l.StartsWith("H spawn-first ")) ?? "";
                string[] w = first.Split(' ');
                Check(w.Length > 6 && w[2].EndsWith("|any") && w[2].Split('|').Length >= 4 && w[3] == (name == "spawn-trade" ? "vendor" : "vendor-plain-talker") && w[4] == "except" && w[5] == "Book" && first.EndsWith(" neutral"),
                    name + ": names its merchant with a list of alternatives ending in 'any' (for the conversation: only a plain one), leaves the book peddler of #179 out, and spawns it neutral");
                Check(!steps.Any(l => l.StartsWith("H spawn vendor")), name + ": does not depend on the rule-picked 'spawn vendor'");
            }
            if (name == "spawn-dialog")
                Check(steps.Count(l => l == "H need talker {hosts}") == 2 && steps.Count(l => l == "H talk {hosts} now") == 2 && steps.Contains("C dlgcross-mark") && steps.Count(l => l == "H end-dialog") == 2 && steps.Contains("expect-same cue"),
                    name + ": guarded by 'need talker', two rounds each ended by the host, the cue compared, the crossed-click steps of #148");
            if (name == "spawn-trade")
                Check(steps.Contains("C buy") && steps.Contains("H buy") && steps.Contains("C sell-put") && steps.Contains("C sell-end deal") && steps.Count(l => l == "expect-same fingerprint") == 3
                    && Array.IndexOf(steps, "C buy") < Array.IndexOf(steps, "expect-same fingerprint") && steps.Contains("H vendor-price nearest") && steps.Contains("C vendor-price nearest"),
                    name + ": client buy (which fetches the host's list) before the first fingerprint comparison, host buy, sell table deal, prices on both copies");
        }
    }
}

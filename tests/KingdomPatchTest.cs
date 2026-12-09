using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Thread "kingdom": the game-free rules of KingdomPatch (src/Session.cs): which parts of the kingdom fingerprint a client may copy in place. Moved here from the kingdom loopback suite; game-free, no ports.</summary>
static class KingdomPatchTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[kingdompatch] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); BreakIt(); Reload(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "KINGDOMPATCH PASSED" : "KINGDOMPATCH: " + failed + " FAILED");
        return failed;
    }

    // Full suite 2026-12-09: a reload of the host's save brought the kingdom when only parts copied in place still differ
    // (KingdomState.BPPerTurnTotal is not in the save, so "kecon" differs after every load until the next correction).
    static void Reload() {
        string a = "founded=True;turn=30;bp=1220;unrest=Worried;name#1f;resources=0;finished=44;events=2:aa;regions=3:rr;kday=3#d1;kecon=8#11;kstats=10#s1;deep=ab;leaders=5:ll";
        Check(KingdomPatch.OnlyCopyable(a, a), "the same fingerprint");
        Check(KingdomPatch.OnlyCopyable(a, a.Replace("kecon=8#11", "kecon=8#22").Replace("bp=1220", "bp=1000").Replace("kday=3#d1", "kday=3#d2")), "econ, day and build points are copied in place: the reload brought the rest");
        foreach (string part in new[] { "events=3:ab", "regions=3:rs", "leaders=5:lm", "deep=cd", "finished=45", "resources=1" })
        {
            string key = part.Substring(0, part.IndexOf('='));
            string here = System.Text.RegularExpressions.Regex.Replace(a, "(^|;)" + key + "=[^;]*", "$1" + part);
            Check(!KingdomPatch.OnlyCopyable(a, here), "a difference in " + key + " is not brought by copying: the reload did not bring it");
        }
        Check(KingdomPatch.OnlyCopyable("none", "none") && !KingdomPatch.OnlyCopyable(a, "none") && !KingdomPatch.OnlyCopyable(a, ""), "no kingdom on one copy is not copyable");
    }

    static void Rules() {
        string a = "founded=True;turn=3;bp=50;unrest=Stable;name#1f;resources=0;finished=3;events=2:aa;regions=1:rr;leaders=3:ll";
        List<int> rm;
        Check(KingdomPatch.Plan(a, a, null, null, out rm) == null && rm.Count == 0, "the same fingerprint needs nothing");
        string b = a.Replace("turn=3;bp=50;unrest=Stable;name#1f", "turn=4;bp=61;unrest=Worried;name#2e");
        Check(KingdomPatch.Plan(b, a, null, null, out rm) == null && string.Join(",", KingdomPatch.Differing(b, a).ToArray()) == "turn,bp,unrest,name", "turn, build points, unrest and name are plain values, copied in place");
        foreach (string part in new[] { "events=3:ab", "regions=1:rs", "leaders=3:lm", "resources=1", "founded=False" })
        {
            string key = part.Substring(0, part.IndexOf('='));
            string host = System.Text.RegularExpressions.Regex.Replace(a, key + "=[^;]*", part);
            string why = KingdomPatch.Plan(host, a, null, null, out rm);
            Check(why != null && why.Contains(key), "a difference in " + key + " is left to the save (" + why + ")");
        }
        string trimmed = a.Replace("finished=3", "finished=2");
        Check(KingdomPatch.Plan(trimmed, a, new[] { "e1", "e3" }, new[] { "e1", "e2", "e3" }, out rm) == null && rm.SequenceEqual(new[] { 1 }), "entries the host trimmed from the finished history are dropped here (" + string.Join(",", rm.Select(i => i.ToString()).ToArray()) + ")");
        Check(KingdomPatch.Plan(a.Replace("finished=3", "finished=4"), a, new[] { "e1", "e2", "e3", "e4" }, new[] { "e1", "e2", "e3" }, out rm) != null, "a finished entry this copy lacks (an event resolved on the host) is left to the save");
        Check(KingdomPatch.Plan(trimmed, a, null, new[] { "e1", "e2", "e3" }, out rm) != null, "a finished history the host did not send is left to the save");
        Check(KingdomPatch.Plan(trimmed, a, new[] { "e3", "e1" }, new[] { "e1", "e2", "e3" }, out rm) != null, "a finished history in another order is left to the save");
        Check(KingdomPatch.RemovalsToMatch(new[] { "x", "y", "x", "z" }, new[] { "x", "z" }).SequenceEqual(new[] { 2, 1 }), "removals are given highest first");
        Check(KingdomPatch.Plan("none", "none", null, null, out rm) == null && KingdomPatch.Plan(a, "none", null, null, out rm) != null, "no kingdom on both is fine, on one only is left to the save");
        Check(KingdomPatch.Plan(a + ";stats=1", a, null, null, out rm) != null, "a part this build does not know is left to the save");
    }

    // Checks that fail if the rule is loosened (the "break the code" style of #529): each names what must stay refused.
    static void BreakIt() {
        string a = "founded=True;turn=3;bp=50;unrest=Stable;name#1f;resources=0;finished=3;events=2:aa;regions=1:rr;leaders=3:ll";
        List<int> rm;
        Check(KingdomPatch.Plan(null, a, null, null, out rm) != null && KingdomPatch.Plan(a, "", null, null, out rm) != null, "a missing fingerprint on either side is refused");
        Check(KingdomPatch.Plan("none", "none", null, null, out rm) == null && rm.Count == 0, "no kingdom on both needs nothing");
        Check(KingdomPatch.Plan("none", a, null, null, out rm) != null, "a kingdom only here (host has none) is left to the save");
        // a plain change together with an unsafe one must still be refused (a loosened rule that only looks at the first part would pass)
        string mixed = a.Replace("turn=3", "turn=9").Replace("events=2:aa", "events=3:zz");
        string why = KingdomPatch.Plan(mixed, a, null, null, out rm);
        Check(why != null && why.Contains("events") && !why.Contains("turn"), "a plain change next to an unsafe one is refused and names only the unsafe part (" + why + ")");
        // the name part is 'name#hash': a changed name is plain, a changed founding is not
        Check(KingdomPatch.Plan(a.Replace("name#1f", "name#ff"), a, null, null, out rm) == null, "a changed name hash is a plain value");
        Check(KingdomPatch.Plan(a.Replace("founded=True", "founded=False"), a, null, null, out rm) != null, "a changed founding is never copied");
        // a part only this copy has is a difference too (the host's print lacks it)
        string extra = a + ";stats=1";
        Check(KingdomPatch.Differing(a, extra).Contains("stats") && KingdomPatch.Plan(a, extra, null, null, out rm) != null, "a part only this copy has is a difference and is left to the save");
        // finished history
        string trimmed = a.Replace("finished=3", "finished=2");
        Check(KingdomPatch.Plan(trimmed, a, new[] { "e9" }, new[] { "e1" }, out rm) != null && rm.Count == 0, "a host entry this copy lacks is refused and leaves nothing to remove");
        Check(KingdomPatch.Plan(trimmed, a, new[] { "e1", "e2", "e3" }, new[] { "e1", "e2", "e3" }, out rm) == null && rm.Count == 0, "equal lists with a differing count part remove nothing");
        Check(KingdomPatch.RemovalsToMatch(new[] { "a", "b" }, new[] { "a", "b", "c" }) == null, "a longer host list is not a trimmed copy");
        Check(KingdomPatch.RemovalsToMatch(null, new[] { "a" }) == null && KingdomPatch.RemovalsToMatch(new[] { "a" }, null) == null, "a null list is refused, not a crash");
        Check(KingdomPatch.RemovalsToMatch(new[] { "a", "b" }, new string[0]).SequenceEqual(new[] { 1, 0 }), "an empty host list removes everything, highest first");
        Check(KingdomPatch.RemovalsToMatch(new[] { "a", "b" }, new[] { "a", "b" }).Count == 0, "an equal list removes nothing");
        var parts = KingdomPatch.Parts("founded=True;name#1f;;flag");
        Check(parts["founded"] == "True" && parts["name"] == "1f" && parts["flag"] == "" && parts.Count == 3 && KingdomPatch.Parts(null).Count == 0, "the fingerprint is split into named parts; empty pieces and null are harmless");
    }
}

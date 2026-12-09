using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Switch "rejoinunits" (src/Rejoinunits.cs): what the host sends again to a copy that rejoins in its area. Game-free; no ports.</summary>
static class RejoinunitsTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[rejoinunits] " + what); if (!ok) failed++; }
    static Dictionary<string, string> V(string id) { return new Dictionary<string, string> { { "id", id }, { "x", "1" } }; }

    public static int Run() {
        var r = new Rejoinunits();
        var standing = new HashSet<string> { "kobold", "wolf", "camp1", "far" };
        r.Note("kobold", "Oleg", "botspawn", V("kobold"));
        r.Note("wolf", "Oleg", "summon", V("wolf"));
        r.Note("camp1", "Oleg", "script.units", V("camp1"));
        r.Note("far", "Tuskdale", "summon", V("far"));
        r.Note("dead", "Oleg", "summon", V("dead"));
        int gone;
        List<Rejoinunits.Resend> list = r.For("Oleg", standing.Contains, out gone);
        Check(list.Select(x => x.Id).SequenceEqual(new[] { "kobold", "wolf", "camp1" }), "the units of the rejoiner's area that still stand, oldest first, each with its own topic (" + string.Join(",", list.Select(x => x.Id + ":" + x.Topic).ToArray()) + ")");
        Check(list.Select(x => x.Topic).SequenceEqual(new[] { "botspawn", "summon", "script.units" }), "each keeps the topic it was announced with");
        Check(gone == 1 && r.Count == 4, "a unit no longer standing is forgotten, the other area's is kept (gone " + gone + ", kept " + r.Count + ")");
        list[0].Values["x"] = "99";
        Check(r.For("Oleg", standing.Contains, out gone)[0].Values["x"] == "1", "the caller may change the message it sends (today's position) without changing the kept one");

        // Up to four players: every rejoiner gets the same list, and nothing is used up by a send.
        int a = r.For("Oleg", standing.Contains, out gone).Count, b = r.For("Oleg", standing.Contains, out gone).Count, c = r.For("Oleg", standing.Contains, out gone).Count;
        Check(a == 3 && b == 3 && c == 3, "three players rejoining one after another each get all three (" + a + ", " + b + ", " + c + ")");

        // A unit noted again (announced twice) is kept once.
        r.Note("kobold", "Oleg", "botspawn", V("kobold"));
        Check(r.For("Oleg", standing.Contains, out gone).Count(x => x.Id == "kobold") == 1, "a unit announced twice is sent once");

        // A standing check that throws counts as not standing.
        Check(r.For("Oleg", id => { if (id == "wolf") throw new InvalidOperationException(); return true; }, out gone).All(x => x.Id != "wolf") && gone == 1, "a unit that cannot be read is forgotten, not sent");

        // Caps.
        var big = new Rejoinunits();
        for (int i = 0; i < Rejoinunits.Cap + 10; i++) big.Note("u" + i, "A", "summon", V("u" + i));
        Check(big.Count == Rejoinunits.Cap, "at most " + Rejoinunits.Cap + " units are kept (" + big.Count + ")");
        List<Rejoinunits.Resend> many = big.For("A", id => true, out gone);
        Check(many.Count == Rejoinunits.MaxResend && many.Last().Id == "u" + (Rejoinunits.Cap + 9), "at most " + Rejoinunits.MaxResend + " are sent again, the newest (" + many.Count + ", last " + many.Last().Id + ")");
        Check(!big.For("A", id => true, out gone).Any(x => x.Id == "u0"), "the oldest were forgotten first");
        big.Note(null, "A", "summon", V("x")); big.Note("y", "A", "", V("y")); big.Note("z", "A", "summon", null);
        Check(big.Count == Rejoinunits.Cap, "an entry without id, topic or message is not kept");

        Check(FeatureSwitches.All.Any(f => f.Name == FeatureSwitches.RejoinUnits && f.On), "switch rejoinunits is there and on by default");
        Console.WriteLine(failed == 0 ? "REJOINUNITS PASSED" : "REJOINUNITS: " + failed + " FAILED");
        return failed;
    }
}

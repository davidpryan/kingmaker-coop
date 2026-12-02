using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using KingmakerCoop;

/// <summary>Issue #366 (switch "buffparams"): a copied buff carries the host's caster level, DC and spell level. TCP port 12971.</summary>
static class BuffparamsTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[buffparams] " + what); if (!ok) failed++; }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); Thread.Sleep(3); } }

    public static int Run() {
        try { Pack(); Wire(); Host(); Table(); Switch(); Flow(12971); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "BUFFPARAMS PASSED" : "BUFFPARAMS: " + failed + " FAILED");
        return failed;
    }

    static void Pack()
    {
        int cl, dc, sl;
        Check(Buffparams.IsDefault(1, 11, 1) && !Buffparams.IsDefault(5, 11, 1) && !Buffparams.IsDefault(1, 15, 1) && !Buffparams.IsDefault(1, 11, 2), "the defaults are AbilityParams' own (caster level 1, DC 11, spell level 1)");
        Check(Buffparams.Unpack(Buffparams.Pack(7, 16, 3), out cl, out dc, out sl) && cl == 7 && dc == 16 && sl == 3, "caster level, DC and spell level go through");
        Check(Buffparams.Unpack("0,0,0", out cl, out dc, out sl) && cl == 0 && dc == 0 && sl == 0, "zeros are values (a cantrip's spell level 0)");
        Check(!Buffparams.Unpack("7,16", out cl, out dc, out sl) && !Buffparams.Unpack("", out cl, out dc, out sl) && !Buffparams.Unpack(null, out cl, out dc, out sl), "a short or empty value: refused");
        Check(!Buffparams.Unpack("7,x,3", out cl, out dc, out sl) && cl == 1 && dc == 11 && sl == 1, "a value that is no number: refused, and the outputs are the defaults");
        Check(!Buffparams.Unpack("7,999,3", out cl, out dc, out sl) && !Buffparams.Unpack("-1,15,3", out cl, out dc, out sl) && !Buffparams.Unpack("7,15,40", out cl, out dc, out sl), "numbers no buff can have: refused");
    }

    static void Wire()
    {
        var list = new List<Buffparams.Entry>();
        for (int i = 0; i < 70; i++) list.Add(new Buffparams.Entry { UnitId = "u" + i, BuffGuid = "b" + i, CasterLevel = 3 + i % 5, DC = 14, SpellLevel = 2 });
        Dictionary<string, string> first = Buffparams.Encode(list, 0, Buffparams.MaxPerMessage), rest = Buffparams.Encode(list, Buffparams.MaxPerMessage, Buffparams.MaxPerMessage);
        int bad;
        List<Buffparams.Entry> a = Buffparams.Decode(first, out bad), b = Buffparams.Decode(rest, out bad);
        Check(a.Count == Buffparams.MaxPerMessage && b.Count == 70 - Buffparams.MaxPerMessage && bad == 0, "entries are split into messages of at most " + Buffparams.MaxPerMessage + " and all come back (" + a.Count + " + " + b.Count + ")");
        Check(a[5].UnitId == "u5" && a[5].BuffGuid == "b5" && a[5].CasterLevel == 3 && a[5].DC == 14 && a[5].SpellLevel == 2 && b[0].UnitId == "u64", "each entry keeps its unit, buff and numbers");
        first["p3"] = "garbage"; first.Remove("b4");
        a = Buffparams.Decode(first, out bad);
        Check(a.Count == Buffparams.MaxPerMessage - 2 && bad == 2 && !a.Any(e => e.UnitId == "u3" || e.UnitId == "u4"), "an unreadable entry is left out and counted; the others are kept");
        Check(Buffparams.Decode(null, out bad).Count == 0 && bad == 1 && Buffparams.Decode(new Dictionary<string, string> { { "n", "9999" } }, out bad).Count == 0 && bad == 1, "no message, or a count above the limit: nothing taken");
    }

    static void Host()
    {
        var h = new BuffparamsHost();
        h.Note("wolf", "sleep", 1, 11, 1);
        Check(h.Pending == 0, "a buff with the default numbers is not sent");
        h.Note("wolf", "sleep", 3, 15, 1);
        h.Note("wolf", "sleep", 3, 15, 1);
        Check(h.Pending == 1, "a buff with other numbers is sent once, however often it is seen");
        List<Dictionary<string, string>> m = h.Take();
        Check(m.Count == 1 && h.Pending == 0 && h.Sent == 1, "Take hands out one message and empties the list");
        h.Note("wolf", "sleep", 3, 15, 1);
        Check(h.Pending == 0 && h.Take().Count == 0, "the same numbers seen again later: nothing sent");
        h.Note("wolf", "sleep", 5, 17, 1);
        Check(h.Pending == 1, "new numbers for the same buff (cast again by a stronger caster): sent again");
        h.Note("wolf", "sleep", 1, 11, 1);
        int bad;
        List<Buffparams.Entry> back = Buffparams.Decode(h.Take()[0], out bad);
        Check(back.Count == 1 && back[0].CasterLevel == 1 && back[0].DC == 11, "back to the defaults before sending: only the newest numbers go, the defaults (so the joined copy forgets)");
        h.Note("wolf", "sleep", 3, 999, 1);
        h.Note("", "sleep", 3, 15, 1);
        Check(h.Pending == 0, "implausible numbers or no unit: not sent");
        h.Note("bear", "web", 4, 14, 2); h.Take();
        h.Clear();
        h.Note("bear", "web", 4, 14, 2);
        Check(h.Pending == 1, "after Clear (someone joined) everything is sent again");
    }

    static void Table()
    {
        var t = new BuffparamsTable();
        Buffparams.Entry e;
        Check(!t.TryGet("wolf", "sleep", out e), "nothing from the host: no numbers (the buff gets the defaults)");
        t.Put(new[] { new Buffparams.Entry { UnitId = "wolf", BuffGuid = "sleep", CasterLevel = 3, DC = 15, SpellLevel = 1 } }, 0);
        Check(t.TryGet("wolf", "sleep", out e) && e.CasterLevel == 3 && e.DC == 15 && e.SpellLevel == 1, "the host's numbers are found by unit and buff");
        Check(!t.TryGet("bear", "sleep", out e) && !t.TryGet("wolf", "web", out e) && !t.TryGet(null, "sleep", out e), "another unit or another buff: not found");
        t.Put(new[] { new Buffparams.Entry { UnitId = "wolf", BuffGuid = "sleep", CasterLevel = 1, DC = 11, SpellLevel = 1 } }, 1);
        Check(!t.TryGet("wolf", "sleep", out e) && t.Count == 0 && t.Received == 2 && t.Bad == 1, "the defaults from the host remove the entry; counters count");
        var many = new List<Buffparams.Entry>();
        for (int i = 0; i <= Buffparams.MaxKept; i++) many.Add(new Buffparams.Entry { UnitId = "u" + i, BuffGuid = "b", CasterLevel = 2, DC = 12, SpellLevel = 1 });
        t.Put(many, 0);
        Check(t.Count <= Buffparams.MaxKept, "the table never keeps more than " + Buffparams.MaxKept + " entries (" + t.Count + ")");
    }

    static void Switch()
    {
        FeatureInfo f = FeatureSwitches.Find(FeatureSwitches.BuffParams);
        Check(f != null && !f.OptIn && f.On && f.Side == "both", "switch 'buffparams' exists, on by default (a plain bug fix), for both sides");
    }

    static void Flow(int port)
    {
        var hg = new FakeGame("bp-host"); var cg = new FakeGame("bp-c");
        var host = new Session(hg); var c = new Session(cg);
        try
        {
            host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
            Until(() => c.Welcomed, 20, host, c);
            var h = new BuffparamsHost();
            h.Note("wolf", "sleep", 3, 15, 1);
            foreach (var v in h.Take()) host.SendGame(Buffparams.Topic, v);
            Until(() => cg.GameMessages.Any(m => m.Contains(Buffparams.Topic)), 10, host, c);
            string got = cg.GameMessages.FirstOrDefault(m => m.Contains(Buffparams.Topic));
            Check(got != null && got.Contains("u0=wolf") && got.Contains("b0=sleep") && got.Contains("p0=3,15,1"), "the host's numbers reach the joined copy as a game message (" + (got ?? "none") + ")");
        }
        finally { c.Stop(); host.Stop(); }
    }
}

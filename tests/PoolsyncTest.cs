// Game data scan row 4 (switch "poolsync"): the summon pools of units a script made, sent with "script.units"
// (src/Poolsync.cs). No sockets.
using System;
using System.Collections.Generic;
using KingmakerCoop;

static class PoolsyncTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[poolsync] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        var per = new List<IList<string>>
        {
            new List<string> { "a1b2c3d4e5f60718293a4b5c6d7e8f90" },
            null,
            new List<string> { "1111", "2222" },
            new List<string>(),
        };
        string v = Poolsync.Encode(per);
        Check(v == "0=a1b2c3d4e5f60718293a4b5c6d7e8f90;2=1111+2222", "units without pools are left out, indexes kept: " + v);
        Dictionary<int, List<string>> back = Poolsync.Decode(v);
        Check(back.Count == 2 && back[0][0] == "a1b2c3d4e5f60718293a4b5c6d7e8f90" && back[2].Count == 2 && back[2][1] == "2222", "reads back per index");
        Check(Poolsync.Encode(new List<IList<string>> { null, new List<string>() }) == "" && Poolsync.Encode(null) == "", "no pools at all: an empty value (the key is not sent)");

        // Nothing odd gets through, and nothing throws.
        Check(Poolsync.Decode("x=1;5=;=abc;3=ok+bad;guid;7=a+a").Count == 2 && Poolsync.Decode("x=1;5=;=abc;3=ok+bad;guid;7=a+a")[7].Count == 1, "bad items are skipped, a pool given twice counts once");
        Check(Poolsync.Decode("1=a b+c,d").Count == 0, "separators and spaces inside a guid are refused");
        Check(Poolsync.Decode(null).Count == 0 && Poolsync.Decode(new string('a', Poolsync.MaxLength + 1)).Count == 0, "null and an over-long value: nothing");
        var many = new List<string>();
        for (int i = 0; i < 20; i++) many.Add("p" + i);
        Check(Poolsync.Decode(Poolsync.Encode(new List<IList<string>> { many }))[0].Count == Poolsync.MaxPerUnit, "at most " + Poolsync.MaxPerUnit + " pools per unit");

        Check(Poolsync.JoinHere(true, true, true, 1) && !Poolsync.JoinHere(true, false, true, 1) && !Poolsync.JoinHere(false, true, true, 1) && !Poolsync.JoinHere(true, true, true, 0),
            "a joined copy joins the pools only with the switch on and pools named");

        // The message: Campwire's format with the extra key still decodes (an older joined copy ignores it).
        var units = new List<CampUnit> { new CampUnit("h1", "0123456789abcdef0123456789abcdef", 1, 2, 3) };
        Dictionary<string, string> msg = Campwire.Encode("Area", units);
        msg[Poolsync.Key] = Poolsync.Encode(new List<IList<string>> { new List<string> { "p1" } });
        string area, why; List<CampUnit> got;
        Check(Campwire.TryDecode(msg, out area, out got, out why) && got.Count == 1 && Poolsync.Decode(msg[Poolsync.Key])[0][0] == "p1", "script.units with \"pools\" still reads as before");

        Check(FeatureSwitches.Find(FeatureSwitches.PoolSync) != null && FeatureSwitches.On(FeatureSwitches.PoolSync), "the switch poolsync exists and is on by default");
        return failed;
    }
}

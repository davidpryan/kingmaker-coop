// Blueprint scan S4 (switch "zonecheck"): script zones switched off in the state check (src/Zonecheck.cs), report only.
// No sockets.
using System;
using System.Collections.Generic;
using KingmakerCoop;

static class ZonecheckTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[zonecheck] " + what); if (!ok) failed++; }

    static Zonecheck.Zone Z(string id, string name, bool active, bool inGame = true) { return new Zonecheck.Zone { Id = id, Name = name, Active = active, InGame = inGame }; }

    public static int Run()
    {
        failed = 0;
        var zones = new List<Zonecheck.Zone>
        {
            Z("aaaaaaaa-1111", "TrollZone_Night", true),
            Z("bbbbbbbb-2222", "TrollZone_Day", false),
            Z("cccccccc-3333", "Ambush Zone", true, false),
            Z("dddddddd-4444", "Plain", true),
        };
        Check(Zonecheck.Off(zones) == "2 Ambush_Zone~cccccccc-out,TrollZone_Day~bbbbbbbb", "off: the switched-off zone and the one out of the game, sorted, names cleaned: " + Zonecheck.Off(zones));
        Check(Zonecheck.Off(new List<Zonecheck.Zone>()) == "0" && Zonecheck.Off(null) == "0", "nothing off: \"0\"");

        var reversed = new List<Zonecheck.Zone>(zones); reversed.Reverse();
        Check(Zonecheck.Off(reversed) == Zonecheck.Off(zones), "the order of the zones does not matter");
        Check(Zonecheck.Line(reversed) == Zonecheck.Line(zones), "nor in the bot line");

        // A night trigger that ran on one copy only: the zone is off there and on here.
        var other = new List<Zonecheck.Zone>(zones); other[0] = Z("aaaaaaaa-1111", "TrollZone_Night", false);
        Check(Zonecheck.Off(other) != Zonecheck.Off(zones), "a zone off on one copy only shows as a difference: " + Zonecheck.Off(other));
        string offsumA = TestBot.WordsAfter("ok: " + Zonecheck.Line(zones), "offsum", 1), offsumB = TestBot.WordsAfter("ok: " + Zonecheck.Line(other), "offsum", 1);
        Check(offsumA != null && offsumB != null && offsumA != offsumB, "expect-same offsum reads one word that differs: " + offsumA + " / " + offsumB);
        Check(Zonecheck.Line(zones).StartsWith("zones 4 offsum 2#"), "the bot line counts the zones looked at: " + Zonecheck.Line(zones));

        // Many zones off: a hash covers the ones not shown.
        var many = new List<Zonecheck.Zone>();
        for (int i = 0; i < 20; i++) many.Add(Z("id" + i.ToString("00") + "xxxxxx", "Z", false));
        var many2 = new List<Zonecheck.Zone>(many); many2[19] = Z("id19xxxxxx", "Z", true);
        Check(Zonecheck.Off(many).StartsWith("20 #") && Zonecheck.Off(many) != Zonecheck.Off(many2), "over " + Combatprint.MaxShown + " entries: count and hash; one zone back on shows");

        Check(Zonecheck.OffKey.StartsWith(Session.ReportOnlyPrefix) && Session.IsReportOnly(Zonecheck.OffKey), "the key is report only: listed, never counted, never a reload");
        Check(Zonecheck.Kind(Zonecheck.OffKey) == "zoneoff" && Zonecheck.Kind("info.npcs.out") == null, "the kind");
        Check(Zonecheck.Noted("info.npcs.out: host=0 here=1; info.zones.off: host=0 here=1 X~aaaaaaaa"), "notes naming the key are seen");
        Check(!Zonecheck.Noted("info.zones.offx: host=0 here=1") && !Zonecheck.Noted("") && !Zonecheck.Noted(null), "only the exact key");
        Check(FeatureSwitches.Find(FeatureSwitches.ZoneCheck) != null && FeatureSwitches.Find(FeatureSwitches.ZoneCheck).Default, "the switch zonecheck exists and is on by default");
        return failed;
    }
}

// Game data scan row 5 (switch "npccheck"): other units' hidden state and sides in the state check (src/Npccheck.cs),
// and that the state check treats the keys as report only. No sockets.
using System;
using System.Collections.Generic;
using KingmakerCoop;

static class NpccheckTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[npccheck] " + what); if (!ok) failed++; }

    static Npccheck.Unit U(string id, string bp, bool inGame, string faction = "Neutrals", string own = "Neutrals", bool party = false, bool dead = false)
    {
        return new Npccheck.Unit { HostId = id, Blueprint = bp, InGame = inGame, Faction = faction, OwnFaction = own, Party = party, Dead = dead };
    }

    public static int Run()
    {
        failed = 0;
        var units = new List<Npccheck.Unit>
        {
            U("aaaaaaaa-1111", "Jhod", true),
            U("bbbbbbbb-2222", "Tartuk", false),                        // hidden by a script
            U("cccccccc-3333", "Bandit", true, "Enemies", "Neutrals"),  // turned hostile by a script
            U("dddddddd-4444", "Valerie", false, party: true),         // the party: left out
            U("eeeeeeee-5555", "Kobold", false, dead: true),           // dead: left out
            U("ffffffff-6666", "Guard", true, "Neutrals", "Neutrals"),  // its own side: left out of "side"
        };
        Check(Npccheck.Out(units) == "1 Tartuk~bbbbbbbb", "out: only the hidden unit that is neither party nor dead: " + Npccheck.Out(units));
        Check(Npccheck.Side(units) == "1 Bandit~cccccccc>Enemies", "side: only the unit whose faction is not its blueprint's: " + Npccheck.Side(units));
        Check(Npccheck.Out(new List<Npccheck.Unit>()) == "0" && Npccheck.Side(null) == "0", "nothing: \"0\"");

        // The same units in another order give the same text (both copies list State.Units in their own order).
        var reversed = new List<Npccheck.Unit>(units); reversed.Reverse();
        Check(Npccheck.Out(reversed) == Npccheck.Out(units) && Npccheck.Side(reversed) == Npccheck.Side(units), "the order of the units does not matter");

        // One copy ran a HideUnit the other did not: the texts differ.
        var other = new List<Npccheck.Unit>(units); other[0] = U("aaaaaaaa-1111", "Jhod", false);
        Check(Npccheck.Out(other) != Npccheck.Out(units), "a unit hidden on one copy only shows as a difference: " + Npccheck.Out(other));

        // Many units: a hash covers the ones not shown, so a difference beyond the first few still shows.
        var many = new List<Npccheck.Unit>();
        for (int i = 0; i < 20; i++) many.Add(U("id" + i.ToString("00") + "xxxxxx", "Hidden", false));
        var many2 = new List<Npccheck.Unit>(many); many2[19] = U("id19yyyyyy", "Hidden", false);
        string t1 = Npccheck.Out(many), t2 = Npccheck.Out(many2);
        Check(t1.StartsWith("20 #") && t1 != t2, "over " + Combatprint.MaxShown + " entries: count and hash, and a difference in an entry not shown still shows (" + t1 + " / " + t2 + ")");

        Check(Npccheck.OutKey.StartsWith("info.") && Npccheck.SideKey.StartsWith("info."), "both keys are info. keys: listed, never counted, never a reload");
        Check(Npccheck.Kind(Npccheck.OutKey) == "npcout" && Npccheck.Kind(Npccheck.SideKey) == "npcside" && Npccheck.Kind("info.areas") == null, "the kinds");
        Check(Npccheck.Line(units).Contains("6 unit(s) looked at"), "the bot line");
        Check(FeatureSwitches.Find(FeatureSwitches.NpcCheck) != null && FeatureSwitches.On(FeatureSwitches.NpcCheck), "the switch npccheck exists and is on by default");
        return failed;
    }
}

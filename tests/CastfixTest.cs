using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Thread "castfix" (issue #208, step 2 of #18): the texts the host's ability uses and spell slots travel in, what a copy changes to reach them, and when it asks. No ports, no game.</summary>
static class CastfixTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[castfix] " + what); if (!ok) failed++; }

    const string A = "0123456789abcdef0123456789abcdef", B = "fedcba9876543210fedcba9876543210", C = "aaaabbbbccccddddeeeeffff00001111";

    public static int Run() {
        try { Switch(); Counts(); Levels(); Slots(); Notes(); Watching(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "CASTFIX PASSED" : "CASTFIX: " + failed + " FAILED");
        return failed;
    }

    static void Switch()
    {
        FeatureInfo info = FeatureSwitches.Find(FeatureSwitches.CastFix);
        Check(info != null && info.OptIn && info.Side == "client", "the castfix switch exists, is opt-in and acts on the joined copy");
        Check(!FeatureSwitches.On(FeatureSwitches.CastFix), "castfix is off by default");
        bool inAll = false;
        foreach (FeatureInfo f in FeatureSwitches.All) if (f.Name == FeatureSwitches.CastFix) inAll = true;
        Check(!inAll, "castfix is not among the switches that 'all on' turns on");
    }

    static void Counts()
    {
        var host = new Dictionary<string, int> { { B, 3 }, { A, 7 }, { C, 0 } };
        string text = Castfix.EncodeCounts(host);
        Check(text == A + "=7," + C + "=0," + B + "=3", "counts are sorted by name (" + text + ")");
        var back = Castfix.ParseCounts(text);
        Check(back != null && back.Count == 3 && back[A] == 7 && back[B] == 3 && back[C] == 0, "counts round-trip");
        Check(Castfix.EncodeCounts(null) == "" && Castfix.ParseCounts("") != null && Castfix.ParseCounts("").Count == 0, "no counts is the empty string");
        Check(Castfix.ParseCounts(null) == null && Castfix.ParseCounts(A + "=x") == null && Castfix.ParseCounts(A) == null && Castfix.ParseCounts(A + "=1," + A + "=2") == null && Castfix.ParseCounts(A + "=-1") == null,
            "bad counts give null, never throw");
        Check(Castfix.EncodeCounts(new Dictionary<string, int> { { "bad name", 1 }, { A, -2 }, { B, 1 } }) == B + "=1", "a name that would break the text, or a negative amount, is left out");

        var here = new Dictionary<string, int> { { A, 6 }, { B, 5 }, { "onlyHere", 1 } };
        int oneSided;
        var changes = Castfix.CountChanges(host, here, out oneSided);
        Check(changes.Count == 2 && changes[0].Key == A && changes[0].Value == 1 && changes[1].Key == B && changes[1].Value == -2,
            "the host has one use more of one resource and two fewer of another: +1 and -2");
        Check(oneSided == 2, "a resource only the host has and one only this copy has are left alone and counted (" + oneSided + ")");
        Check(Castfix.CountChanges(host, new Dictionary<string, int>(host), out oneSided).Count == 0 && oneSided == 0, "equal counts: nothing to change");
        Check(Castfix.CountChanges(null, here, out oneSided).Count == 0 && Castfix.CountChanges(host, null, out oneSided).Count == 0, "an unreadable side changes nothing");
    }

    static void Levels()
    {
        var host = new[] { 0, 4, 3, 0, 0, 0, 0, 0, 0, 0 };
        Check(Castfix.EncodeLevels(host) == "0/4/3/0/0/0/0/0/0/0", "levels text");
        int[] back = Castfix.ParseLevels("0/4/3/0/0/0/0/0/0/0");
        Check(back != null && back.Length == 10 && back[1] == 4 && back[2] == 3, "levels round-trip");
        Check(Castfix.ParseLevels("") == null && Castfix.ParseLevels(null) == null && Castfix.ParseLevels("1/x/2") == null && Castfix.ParseLevels("1/-2") == null, "bad levels give null");
        int[] delta = Castfix.LevelChanges(host, new[] { 0, 3, 5, 0, 0, 0, 0, 0, 0, 0 });
        Check(delta != null && delta[1] == 1 && delta[2] == -2 && delta[3] == 0, "the host has one cast more at level 1 and two fewer at level 2");
        Check(Castfix.LevelChanges(host, new[] { 0, 3 }) == null && Castfix.LevelChanges(null, host) == null && Castfix.LevelChanges(host, null) == null, "another number of levels, or a missing side, changes nothing");
    }

    static void Slots()
    {
        var emp = new SpellRef(A, 1, 2, 0);
        var s10 = new SlotAddr(1, 0, 0); var s11 = new SlotAddr(1, 0, 1); var s12 = new SlotAddr(1, 0, 2); var s20 = new SlotAddr(2, 0, 0); var s23 = new SlotAddr(2, 3, 0); var s30 = new SlotAddr(3, 0, 0);
        var host = new Dictionary<SlotAddr, Castfix.SlotState>
        {
            { s11, new Castfix.SlotState(new SpellRef(B), false) }, { s10, new Castfix.SlotState(new SpellRef(A), true) }, { s12, new Castfix.SlotState(null, false) },
            { s20, new Castfix.SlotState(emp, true) }, { s23, new Castfix.SlotState(new SpellRef(C), true) }, { s30, new Castfix.SlotState(new SpellRef(A), false) },
        };
        string text = Castfix.EncodeSlots(host);
        Check(text == "1.0.0=" + A + "@1,1.0.1=" + B + "@0,1.0.2=-@0,2.0.0=" + A + "*1*2*0@1,2.3.0=" + C + "@1,3.0.0=" + A + "@0", "slots are sorted by address, with the spell and ready or not (" + text + ")");
        var back = Castfix.ParseSlots(text);
        Check(back != null && back.Count == 6 && back[s10].Ready && !back[s11].Ready && back[s12].Spell == null && back[s20].Spell.Equals(emp), "slots round-trip, metamagic and empty slot included");
        Check(Castfix.EncodeSlots(null) == "" && Castfix.ParseSlots("") != null && Castfix.ParseSlots("").Count == 0, "no slots is the empty string");
        Check(Castfix.ParseSlots(null) == null && Castfix.ParseSlots("1.0.0=" + A) == null && Castfix.ParseSlots("1.0.0=" + A + "@2") == null && Castfix.ParseSlots("x=" + A + "@1") == null
            && Castfix.ParseSlots("1.0.0=" + A + "@1,1.0.0=" + A + "@0") == null, "bad slots give null, never throw");

        var here = new Dictionary<SlotAddr, Castfix.SlotState>
        {
            { s10, new Castfix.SlotState(new SpellRef(A), false) },   // spent here, ready on the host: made ready
            { s11, new Castfix.SlotState(new SpellRef(B), true) },    // ready here, spent on the host: spent
            { s12, new Castfix.SlotState(null, false) },              // empty on both: nothing
            { s20, new Castfix.SlotState(new SpellRef(A), false) },   // the same spell without the metamagic: another spell, left alone
            { s23, new Castfix.SlotState(new SpellRef(C), true) },    // the same: nothing
            { new SlotAddr(4, 0, 0), new Castfix.SlotState(new SpellRef(A), true) },   // only here
        };
        int other;
        var changes = Castfix.SlotChanges(host, here, out other);
        Check(changes.Count == 2 && changes[0].Key.Equals(s10) && changes[0].Value && changes[1].Key.Equals(s11) && !changes[1].Value,
            "a slot spent here but ready on the host is made ready, one ready here but spent on the host is spent; nothing else");
        Check(other == 3, "another spell (or metamagic) in the slot, a slot only on the host and one only here are left alone and counted (" + other + ")");
        Check(Castfix.SlotChanges(host, new Dictionary<SlotAddr, Castfix.SlotState>(host), out other).Count == 0 && other == 0, "equal slots: nothing to change");
        Check(Castfix.SlotChanges(null, here, out other).Count == 0 && Castfix.SlotChanges(host, null, out other).Count == 0, "an unreadable side changes nothing");
    }

    static void Notes()
    {
        string notes = "info.units.onlyHost: host=1 here=0; info.party.Valerie.res: host=" + A + "=3 here=" + A + "=2; info.party.Octavia_Companion.slots.WizardSpellbook: host=mem=3/4 here=mem=2/4; "
            + "info.party.Octavia_Companion.res: host=x=1 here=x=0; info.party.Linzi~1234abcd.known.BardSpellbook: host=12:aa here=11:bb; info.party.Amiri.res: host=combat here=Rage=3; info.party.Harrim.slots.ClericSpellbook: host=mem=1/2 here=combat";
        List<string> who = Castfix.NotedMembers(notes);
        Check(who.Count == 2 && who[0] == "Valerie" && who[1] == "Octavia_Companion", "members with an ability-use or spell-slot note, each once (" + string.Join(",", who.ToArray()) + ")");
        Check(!who.Contains("Linzi~1234abcd"), "a known-spells note is not this part's business");
        Check(!who.Contains("Amiri") && !who.Contains("Harrim"), "a note where one copy was in combat does not count");
        Check(Castfix.NotedMembers("").Count == 0 && Castfix.NotedMembers(null).Count == 0 && Castfix.NotedMembers("info.party.: host=1 here=2; info.party.X.res").Count == 0, "no notes, or broken ones, name nobody");
        Check(Castfix.NotedMembers("info.party.Linzi~1234abcd.res: host=a=1 here=a=0")[0] == "Linzi~1234abcd", "a doubled member keeps the id part of its name");
    }

    static void Watching()
    {
        var w = new Castfix.Watch();
        Check(!w.Tick("V", true, true, 100f), "a note seen for the first time: not asked yet");
        Check(!w.Tick("V", true, true, 100f + Castfix.StayFor - 1f), "still under the waiting time: not asked");
        Check(w.Tick("V", true, true, 100f + Castfix.StayFor), "the note stayed: asked");
        Check(!w.Tick("V", true, true, 101f + Castfix.StayFor), "not asked again a second later");
        Check(!w.Tick("V", true, true, 99f + Castfix.StayFor + Castfix.AskEvery), "nor just before the pause between asks is over");
        Check(w.Tick("V", true, true, 100f + Castfix.StayFor + Castfix.AskEvery), "asked again after the pause when the note is still there");
        Check(!w.Tick("O", true, true, 200f) && !w.Tick("O", false, true, 205f) && !w.Tick("O", true, true, 206f) && !w.Tick("O", true, true, 211f) && w.Tick("O", true, true, 216f),
            "a note that went away starts its count again");
        Check(!w.Tick("H", true, true, 300f) && !w.Tick("H", true, false, 305f) && !w.Tick("H", true, true, 311f) && w.Tick("H", true, true, 315f),
            "a fight in between starts the count again: asked 10 s after the fight, not 10 s after the note");
        Check(!w.Tick("N", false, true, 400f) && !w.Tick(null, true, true, 400f), "nothing noted, or nobody named: not asked");
        w.Clear();
        Check(!w.Tick("V", true, true, 500f), "after a clear everything starts again");
    }
}

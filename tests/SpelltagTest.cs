using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Thread "spelltag" (issue #88, step 1 of #16): the shared spell text format. No ports, no game.</summary>
static class SpelltagTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[spelltag] " + what); if (!ok) failed++; }

    const string A = "0123456789abcdef0123456789abcdef";
    const string B = "fedcba9876543210fedcba9876543210";
    const string Book = "aaaabbbbccccddddeeeeffff00001111";

    public static int Run() {
        try { Refs(); CastTags(); Slots(); Tables(); Customs(); Bad(); Picks(); Prep(); Plans(); Gate(); CustomPlans(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "SPELLTAG PASSED" : "SPELLTAG: " + failed + " FAILED");
        return failed;
    }

    static void Refs()
    {
        SpellRef r;
        Check(new SpellRef(A).Encode() == A, "a plain spell is its bare guid");
        Check(SpellRef.TryParse(A, out r) && r.Guid == A && !r.HasMetamagic, "a bare guid reads back as a plain spell");
        var m = new SpellRef(A, 1 | 16, 3, 5);
        Check(m.Encode() == A + "*17*3*5", "metamagic adds *mask*cost*heighten (" + m.Encode() + ")");
        Check(SpellRef.TryParse(m.Encode(), out r) && r.Equals(m) && r.Mask == 17 && r.Cost == 3 && r.Heighten == 5, "a metamagic spell round-trips");
        Check(new SpellRef(A, 0, 1, 0).Encode() == A + "*0*1*0" && new SpellRef(A, 0, 0, 2).Encode() == A + "*0*0*2", "any one number that is not 0 writes all three");
        Check(SpellRef.TryParse(A + "*4*1*0*future*x", out r) && r.Equals(new SpellRef(A, 4, 1, 0)), "unknown trailing fields of a spell are ignored");
        Check(!new SpellRef(A, 1, 1, 0).Equals(new SpellRef(A, 1, 2, 0)) && !new SpellRef(A).Equals(new SpellRef(B)), "another cost or another guid is another spell");
        Check(SpellRef.Same(null, null) && !SpellRef.Same(null, m) && !SpellRef.Same(m, null) && SpellRef.Same(m, new SpellRef(A, 17, 3, 5)), "Same handles empty on either side");
        Check(SpellRef.TryParseOrNone("-", out r) && r == null, "\"-\" reads as no spell");
        Check(SpellRef.EncodeOrNone(null) == "-" && SpellRef.EncodeOrNone(m) == m.Encode(), "no spell writes \"-\"");
    }

    static void CastTags()
    {
        CastTag t;
        Check(Spelltag.EncodeCastTag(Book, 0, 0, 0, null) == Book, "a plain cast encodes to the bare book guid");
        Check(Spelltag.EncodeCastTag(null, 0, 0, 0, null) == "" && Spelltag.EncodeCastTag("", 0, 0, 0, null) == "", "a plain ability without a book encodes to the empty string, as before");
        Check(!Spelltag.IsSpellTag(Book) && !Spelltag.IsSpellTag("") && !Spelltag.IsSpellTag(null), "a bare book guid, \"\" and null are not spell tags");
        Check(!Spelltag.IsSpellTag("item:" + A + ":3") && !Spelltag.TryParseCastTag("item:" + A + ":3", out t) && t == null, "an item tag is not a spell tag");
        Check(!Spelltag.TryParseCastTag(Book, out t) && t == null, "a bare book guid does not parse as a tag");

        string meta = Spelltag.EncodeCastTag(Book, 4, 4, 0, null);
        Check(meta == "spell:" + Book + ":4*4*0:-", "metamagic cast tag (" + meta + ")");
        Check(Spelltag.IsSpellTag(meta) && Spelltag.TryParseCastTag(meta, out t) && t.Book == Book && t.Mask == 4 && t.Cost == 4 && t.Heighten == 0 && t.From == null, "metamagic cast tag round-trips");

        var from = new SpellRef(B, 8, 1, 0);
        string conv = Spelltag.EncodeCastTag(Book, 0, 0, 0, from);
        Check(conv == "spell:" + Book + ":0*0*0:" + B + "*8*1*0", "converted cast tag (" + conv + ")");
        Check(Spelltag.TryParseCastTag(conv, out t) && t.Book == Book && t.Mask == 0 && t.From != null && t.From.Equals(from), "converted cast tag round-trips with the source spell's metamagic");

        string noBook = Spelltag.EncodeCastTag("", 0, 0, 0, new SpellRef(B));
        Check(noBook == "spell::0*0*0:" + B, "a variant of an ability without a book (" + noBook + ")");
        Check(Spelltag.TryParseCastTag(noBook, out t) && t.Book == "" && t.From.Equals(new SpellRef(B)), "the tag without a book round-trips");

        Check(Spelltag.TryParseCastTag("spell:" + Book + ":17*3*5*9:" + B + "*1*1*0*7:later:fields", out t)
            && t.Mask == 17 && t.Cost == 3 && t.Heighten == 5 && t.From.Equals(new SpellRef(B, 1, 1, 0)), "unknown trailing fields of a cast tag are ignored at every level");
    }

    static void Slots()
    {
        SlotAddr a;
        Check(new SlotAddr(3, 4, 12).Encode() == "3.4.12", "slot address is level.type.index");
        Check(SlotAddr.TryParse("3.4.12", out a) && a.Level == 3 && a.Type == 4 && a.Index == 12, "slot address round-trips");
        Check(SlotAddr.TryParse("0.0.0", out a) && a.Equals(new SlotAddr(0, 0, 0)), "the first cantrip slot");
        Check(SlotAddr.TryParse("2.1.0.later", out a) && a.Equals(new SlotAddr(2, 1, 0)), "unknown trailing fields of a slot address are ignored");
        Check(new SlotAddr(2, 0, 10).CompareTo(new SlotAddr(2, 0, 9)) > 0 && new SlotAddr(10, 0, 0).CompareTo(new SlotAddr(9, 3, 5)) > 0
            && new SlotAddr(1, 3, 0).CompareTo(new SlotAddr(1, 0, 4)) > 0, "addresses sort by number (level, type, index), not by text");
    }

    static void Tables()
    {
        var t = new Dictionary<SlotAddr, SpellRef>();
        t[new SlotAddr(2, 0, 10)] = new SpellRef(B);
        t[new SlotAddr(1, 0, 0)] = new SpellRef(A);
        t[new SlotAddr(2, 0, 9)] = null;
        t[new SlotAddr(1, 3, 0)] = new SpellRef(A, 2, 3, 0);
        string text = PrepTable.Encode(t);
        Check(text == "1.0.0=" + A + ",1.3.0=" + A + "*2*3*0,2.0.9=-,2.0.10=" + B, "table is sorted by address, empty slot is \"-\" (" + text + ")");
        var back = PrepTable.Parse(text);
        Check(back != null && back.Count == 4 && PrepTable.Diff(t, back).Count == 0 && back[new SlotAddr(2, 0, 9)] == null, "table round-trips");
        Check(PrepTable.Encode(back) == text, "encoding the parsed table gives the same text");
        Check(PrepTable.Encode(null) == "" && PrepTable.Encode(new Dictionary<SlotAddr, SpellRef>()) == "", "an empty table is the empty string");
        var none = PrepTable.Parse("");
        Check(none != null && none.Count == 0, "the empty string is an empty table");

        // Same content, filled in another order.
        var u = new Dictionary<SlotAddr, SpellRef>();
        u[new SlotAddr(1, 3, 0)] = new SpellRef(A, 2, 3, 0);
        u[new SlotAddr(2, 0, 9)] = null;
        u[new SlotAddr(2, 0, 10)] = new SpellRef(B);
        u[new SlotAddr(1, 0, 0)] = new SpellRef(A);
        Check(PrepTable.Diff(t, u).Count == 0 && PrepTable.Diff(u, t).Count == 0 && PrepTable.Encode(u) == text, "equal tables built in another order do not differ");

        u[new SlotAddr(1, 0, 0)] = new SpellRef(B);          // changed
        u.Remove(new SlotAddr(2, 0, 10));                    // only in t
        u[new SlotAddr(3, 0, 0)] = new SpellRef(A);          // only in u
        List<SlotAddr> d = PrepTable.Diff(t, u);
        Check(d.Count == 3 && d[0].Equals(new SlotAddr(1, 0, 0)) && d[1].Equals(new SlotAddr(2, 0, 10)) && d[2].Equals(new SlotAddr(3, 0, 0)),
            "Diff finds one changed, one removed and one added slot, sorted (" + Join(d) + ")");
        List<SlotAddr> e = PrepTable.Diff(u, t);
        Check(Join(e) == Join(d), "Diff gives the same slots in either direction");

        var v = new Dictionary<SlotAddr, SpellRef>(t);
        v[new SlotAddr(1, 3, 0)] = new SpellRef(A, 2, 2, 0);
        Check(Join(PrepTable.Diff(t, v)) == "1.3.0", "the same spell with other metamagic numbers differs");
        v = new Dictionary<SlotAddr, SpellRef>(t);
        v[new SlotAddr(2, 0, 9)] = new SpellRef(A);
        Check(Join(PrepTable.Diff(t, v)) == "2.0.9", "an empty slot against a filled one differs");
        v = new Dictionary<SlotAddr, SpellRef>(t);
        v.Remove(new SlotAddr(2, 0, 9));
        Check(Join(PrepTable.Diff(t, v)) == "2.0.9", "an empty slot against a missing one differs");
        Check(PrepTable.Diff(null, null).Count == 0 && PrepTable.Diff(t, null).Count == 4 && PrepTable.Diff(null, t).Count == 4, "a null table counts as empty");

        var w = PrepTable.Parse("1.0.0.x=" + A + "*1*1*0*y=later,2.0.0=-=z");
        Check(w != null && w.Count == 2 && w[new SlotAddr(1, 0, 0)].Equals(new SpellRef(A, 1, 1, 0)) && w[new SlotAddr(2, 0, 0)] == null, "unknown trailing fields of a table entry are ignored");
    }

    // Thread "copyitem" (#90): the spells a copied scroll taught, as the host sends them back.
    static void Learned()
    {
        var one = new LearnedSpell(Book, 3, A); var two = new LearnedSpell(Book, 0, B);
        string text = LearnedList.Encode(new[] { one, null, two });
        Check(text == Book + "@3@" + A + "," + Book + "@0@" + B, "learned list is book@level@spell, in the order given, null left out (" + text + ")");
        var back = LearnedList.Parse(text);
        Check(back != null && back.Count == 2 && back[0].Book == Book && back[0].Level == 3 && back[0].Spell == A && back[1].Level == 0 && back[1].Spell == B, "learned list round-trips");
        Check(LearnedList.Encode(null) == "" && LearnedList.Encode(new LearnedSpell[0]) == "" && LearnedList.Parse("") != null && LearnedList.Parse("").Count == 0, "nothing learned (a recipe, a refusal) is the empty string");
        Check(LearnedList.Parse(null) == null && LearnedList.Parse("x") == null && LearnedList.Parse(Book + "@x@" + A) == null && LearnedList.Parse(Book + "@1@") == null
            && LearnedList.Parse(text + ",") == null && LearnedList.Parse("@1@" + A) == null, "bad learned lists give null, never throw");
        var extra = LearnedList.Parse(Book + "@2@" + A + "@later@fields");
        Check(extra != null && extra.Count == 1 && extra[0].Level == 2 && extra[0].Spell == A, "unknown trailing fields of a learned entry are ignored");
        var before = new[] { new LearnedSpell(Book, 1, A) };
        var after = new[] { new LearnedSpell(Book, 1, A), new LearnedSpell(Book, 2, B), new LearnedSpell(B, 1, A), new LearnedSpell(Book, 2, B) };
        var added = LearnedList.Added(before, after);
        Check(added.Count == 2 && added[0].Spell == B && added[0].Level == 2 && added[1].Book == B, "Added gives what the books gained, each once; the same spell in another book counts (" + LearnedList.Encode(added) + ")");
        Check(LearnedList.Added(null, null).Count == 0 && LearnedList.Added(after, before).Count == 0 && LearnedList.Added(null, before).Count == 1, "Added handles null and nothing gained");
    }

    static void Customs()
    {
        var list = new List<KeyValuePair<int, SpellRef>>();
        list.Add(new KeyValuePair<int, SpellRef>(4, new SpellRef(B, 4, 4, 0)));
        list.Add(new KeyValuePair<int, SpellRef>(2, new SpellRef(B, 8, 1, 0)));
        list.Add(new KeyValuePair<int, SpellRef>(2, new SpellRef(A, 8, 1, 0)));
        list.Add(new KeyValuePair<int, SpellRef>(2, null));
        string text = CustomList.Encode(list);
        Check(text == "2=" + A + "*8*1*0,2=" + B + "*8*1*0,4=" + B + "*4*4*0", "custom list is sorted by level, then spell; null left out (" + text + ")");
        var back = CustomList.Parse(text);
        Check(back != null && back.Count == 3 && back[0].Key == 2 && back[0].Value.Equals(new SpellRef(A, 8, 1, 0)) && back[2].Key == 4, "custom list round-trips");
        list.Reverse();
        Check(CustomList.Encode(list) == text && CustomList.Encode(back) == text, "the order of the input does not matter");
        Check(CustomList.Encode(null) == "" && CustomList.Parse("") != null && CustomList.Parse("").Count == 0, "an empty custom list is the empty string");
        var extra = CustomList.Parse("3=" + A + "*1*2*0*x=later");
        Check(extra != null && extra.Count == 1 && extra[0].Key == 3 && extra[0].Value.Equals(new SpellRef(A, 1, 2, 0)), "unknown trailing fields of a custom entry are ignored");
        Learned();
    }

    // Thread "spellprep" (#198, step 1 of #15): the list of second slots and the quiet period before a table is sent.
    static void Prep()
    {
        var l = new List<SlotAddr> { new SlotAddr(2, 0, 3), new SlotAddr(1, 2, 0), new SlotAddr(1, 0, 4) };
        string text = SlotList.Encode(l);
        Check(text == "1.0.4,1.2.0,2.0.3", "a slot list is sorted by address (" + text + ")");
        HashSet<SlotAddr> back = SlotList.Parse(text);
        Check(back != null && back.Count == 3 && back.Contains(new SlotAddr(1, 2, 0)) && SlotList.Encode(back) == text, "a slot list round-trips");
        Check(SlotList.Encode(null) == "" && SlotList.Parse("") != null && SlotList.Parse("").Count == 0 && SlotList.Parse(null).Count == 0, "no list (an older copy) is an empty list");
        Check(SlotList.Parse("1.0.4,x") == null && SlotList.Parse("1.0") == null, "a bad slot list is refused");

        var d = new PrepDebounce();
        Check(d.Count == 0 && d.Due(100).Count == 0, "nothing touched: nothing due");
        d.Touch("u1|b", 10.0); d.Touch("u2|b", 10.2);
        Check(d.Pending("u1|b") && d.Due(10.9).Count == 0 && d.Count == 2, "a book is not due before it was quiet for " + PrepDebounce.QuietSeconds + " s");
        d.Touch("u1|b", 10.9);
        List<string> due = d.Due(11.25);
        Check(due.Count == 1 && due[0] == "u2|b" && d.Pending("u1|b") && !d.Pending("u2|b"), "a book touched again waits again; the quiet one is due once");
        Check(d.Due(11.5).Count == 0, "a due book is not due twice");
        due = d.Due(11.95);
        Check(due.Count == 1 && due[0] == "u1|b" && d.Count == 0, "ten clicks in a row give one table, a second after the last");
        d.Touch("u1|b", 500.0);
        Check(d.Due(3.0).Count == 1, "a clock that went back does not hold a book for ever");
        d.Touch(null, 1); d.Touch("", 1);
        Check(d.Count == 0 && !d.Pending(null), "no key: nothing kept");
        d.Touch("a|b", 1); d.Clear();
        Check(d.Count == 0, "Clear forgets everything");
    }

    // Thread "spellcast" (step 3 of #16, issue #196): a cast made from another spell or ability.
    static void Converts()
    {
        var slotSpell = new SpellRef(A); var empSlot = new SpellRef(A, 1, 2, 0);
        // sender
        string conv = SpellPick.CastField(Book, 0, 0, 0, slotSpell, true);
        Check(conv == "spell:" + Book + ":0*0*0:" + A, "a converted cast names the spell it spends (" + conv + ")");
        Check(SpellPick.CastField(Book, 0, 0, 0, empSlot, true) == "spell:" + Book + ":0*0*0:" + A + "*1*2*0", "the source keeps its metamagic numbers (the slot is found by them)");
        Check(SpellPick.CastField("", 0, 0, 0, slotSpell, true) == "spell::0*0*0:" + A && SpellPick.CastField(null, 0, 0, 0, slotSpell, true) == "spell::0*0*0:" + A,
            "a class-ability variant is tagged with an empty book");
        Check(SpellPick.CastField(Book, 0, 0, 0, slotSpell, false) == Book && SpellPick.CastField("", 0, 0, 0, slotSpell, false) == "",
            "switch off: a converted cast sends what it sent before (bare book guid, or nothing)");
        CastTag tag;
        Check(Spelltag.TryParseCastTag(conv, out tag) && tag.Book == Book && tag.From != null && tag.From.Equals(slotSpell) && tag.Mask == 0, "the tag reads back with its source");
        Check(Spelltag.TryParseCastTag("spell::0*0*0:" + A, out tag) && tag.Book == "" && tag.From.Equals(slotSpell), "the tag without a book reads back with its source");
        Check(Spelltag.TryParseCastTag(SpellPick.CastField(Book, 1, 2, 0, empSlot, true), out tag) && tag.Mask == 1 && tag.Cost == 2 && tag.From.Equals(empSlot), "a cast that carries metamagic itself keeps both sets of numbers");
        Check(!Spelltag.IsSpellTag("item:" + A + ":3"), "an item tag is still not a spell tag");

        Check(SpellConvert.Tagged(false, true, true, false) && SpellConvert.Tagged(false, true, true, true), "a spellbook cast with a spellbook source is tagged");
        Check(SpellConvert.Tagged(false, false, false, false), "a class-ability variant that is not itself an ability of the unit is tagged");
        Check(!SpellConvert.Tagged(false, false, false, true), "a cast that is itself an ability of the unit is found as before: not tagged");
        Check(!SpellConvert.Tagged(true, false, false, false) && !SpellConvert.Tagged(true, true, true, false), "an item's ability keeps the item tag");
        Check(!SpellConvert.Tagged(false, true, false, false) && !SpellConvert.Tagged(false, false, true, false), "cast and source disagree on the spellbook: not tagged");

        // replaying copy
        string why;
        var variants = new List<string> { B, "v2" }; var cures = new List<string> { "cure1", "cure2" }; var none = new List<string>();
        Check(SpellConvert.Kind(B, SpellPick.Slot, false, 2, variants, none, out why) == SpellConvert.Variant && why == null, "a variant of the prepared spell");
        Check(SpellConvert.Kind("cure1", SpellPick.Slot, false, 1, none, cures, out why) == SpellConvert.Conversion && why == null, "a spontaneous conversion of the prepared spell");
        Check(SpellConvert.Kind("cure1", SpellPick.Slot, false, 1, null, cures, out why) == SpellConvert.Conversion, "no variant list is the same as an empty one");
        Check(SpellConvert.Kind(B, SpellPick.Slot, false, 1, variants, new List<string> { B }, out why) == SpellConvert.Variant, "in both lists: a variant");
        Check(SpellConvert.Kind("cure1", SpellPick.Known, false, 1, none, cures, out why) == -1 && why.Contains("not prepared"),
            "a book that prepares its spells: the source must be a ready slot, a known spell is not enough (" + why + ")");
        Check(SpellConvert.Kind("cure1", SpellPick.Custom, false, 3, none, cures, out why) == -1 && why.Contains("used up"), "the same for a custom spell standing in for a spent slot");
        Check(SpellConvert.Kind(B, SpellPick.Known, false, 0, variants, none, out why) == SpellConvert.Variant, "level 0 of a prepared book needs no slot");
        Check(SpellConvert.Kind(B, SpellPick.Known, true, 3, variants, none, out why) == SpellConvert.Variant && SpellConvert.Kind(B, SpellPick.Custom, true, 5, variants, none, out why) == SpellConvert.Variant,
            "a spontaneous book casts a variant of its known or custom spell");
        Check(SpellConvert.Kind("other", SpellPick.Slot, false, 1, variants, none, out why) == -1 && why.Contains("not a variant of that spell"), "not among the variants: refused naming the variant (" + why + ")");
        Check(SpellConvert.Kind("other", SpellPick.Slot, false, 1, none, cures, out why) == -1 && why.Contains("conversion"), "not among the conversions: refused naming the conversion (" + why + ")");
        Check(SpellConvert.Kind("other", SpellPick.Slot, false, 1, variants, cures, out why) == -1 && why.Contains("variant") && why.Contains("conversion"), "neither: both named (" + why + ")");
        Check(SpellConvert.Kind("other", SpellPick.Slot, false, 1, none, none, out why) == -1 && why.Contains("no variants and no conversions"), "a source with neither is refused (" + why + ")");
        Check(SpellConvert.Kind(B, SpellConvert.Ability, false, 0, variants, null, out why) == SpellConvert.Variant, "a class ability's variant");
        Check(SpellConvert.Kind("cure1", SpellConvert.Ability, false, 0, variants, cures, out why) == -1 && why.Contains("not a variant of that ability"), "an ability has no conversions, whatever list is given (" + why + ")");
        Check(SpellConvert.Kind(B, SpellConvert.Ability, false, 0, none, null, out why) == -1 && why.Contains("no variants"), "an ability without variants is refused (" + why + ")");
        Check(SpellConvert.Kind("", SpellPick.Slot, false, 1, variants, cures, out why) == -1 && SpellConvert.Kind(null, SpellPick.Slot, false, 1, null, null, out why) == -1 && why != null, "bad input is refused, nothing throws");
    }

    // Thread "spellprep" (#199, step 2 of #15): the steps that make one prepared table match another, and the host's gate.
    static Dictionary<SlotAddr, SpellRef> T(params object[] pairs)
    {
        var t = new Dictionary<SlotAddr, SpellRef>();
        for (int i = 0; i + 1 < pairs.Length; i += 2) { SlotAddr a; SlotAddr.TryParse((string)pairs[i], out a); t[a] = (SpellRef)pairs[i + 1]; }
        return t;
    }
    static string Steps(List<PrepStep> steps) { var l = new List<string>(); foreach (PrepStep s in steps) l.Add(s.ToString()); return string.Join("; ", l.ToArray()); }

    static void Plans()
    {
        SpellRef a = new SpellRef(A), b = new SpellRef(B), am = new SpellRef(A, 1, 2, 0);
        int oneSided;

        // the two properties the switch's default rests on
        var same1 = T("1.0.0", a, "1.0.1", null, "2.0.0", am, "1.3.0", b);
        var same2 = PrepTable.Parse(PrepTable.Encode(same1));
        Check(PrepPlan.Make(same1, same2, null, out oneSided).Count == 0 && oneSided == 0, "an identical table gives no step at all: nothing is memorized again, no ready slot is spent");
        Check(PrepPlan.Make(same1, same1, null, out oneSided).Count == 0 && PrepPlan.Make(T(), T(), null, out oneSided).Count == 0, "the same table object, and two empty tables: no step");
        Check(!PrepPlan.SenderOwns(1, 2) && !PrepPlan.SenderOwns(0, 2) && PrepPlan.SenderOwns(2, 2), "only the player who controls the character owns its table (the host's own characters are owner 0 or the host's id)");
        bool anyAllowed = false;
        for (int bits = 0; bits < 32; bits++)
            if (PrepPlan.Refusal(1, 2, (bits & 1) != 0, (bits & 2) != 0, (bits & 4) != 0, (bits & 8) != 0, (bits & 16) != 0) != "not your character") anyAllowed = true;
        Check(!anyAllowed, "a table for a character the sender does not own is refused whatever else is true (32 combinations), and with that reason only");
        Check(PrepPlan.Refusal(2, 2, true, true, true, false, false) == null, "the owner's table for a book that prepares spells, in a game, out of combat, switch on: may be applied");
        Check(PrepPlan.Refusal(2, 2, false, true, true, false, false).Contains("switched off") && PrepPlan.Refusal(2, 2, true, false, true, false, false).Contains("saving or loading")
            && PrepPlan.Refusal(2, 2, true, true, false, false, false).Contains("not there") && PrepPlan.Refusal(2, 2, true, true, true, true, false).Contains("does not prepare")
            && PrepPlan.Refusal(2, 2, true, true, true, false, true).Contains("in combat"), "each other refusal names its reason (switch, saving, missing book, spontaneous book, combat)");

        // memorize, forget, replace
        var have = T("1.0.0", null, "1.0.1", a, "1.0.2", a);
        var want = T("1.0.0", b, "1.0.1", null, "1.0.2", am);
        List<PrepStep> steps = PrepPlan.Make(have, want, null, out oneSided);
        Check(Steps(steps) == "forget 1.0.1; forget 1.0.2; memorize 1.0.0 " + B + "; memorize 1.0.2 " + A + "*1*2*0", "forgets come before memorizes, each sorted by slot; another metamagic in a slot is forget + memorize (" + Steps(steps) + ")");
        Check(PrepTable.Diff(PrepPlan.After(have, steps), want).Count == 0, "after the steps the table is the wanted one");

        // a spell dragged to another slot is a swap (the game's swap keeps the ready state with the spell)
        have = T("1.0.0", a, "1.0.1", b, "1.0.2", null, "2.0.0", a, "1.3.0", b);
        want = T("1.0.0", b, "1.0.1", a, "1.0.2", null, "2.0.0", a, "1.3.0", b);
        steps = PrepPlan.Make(have, want, null, out oneSided);
        Check(Steps(steps) == "swap 1.0.0 1.0.1", "two spells that changed places are one swap (" + Steps(steps) + ")");
        steps = PrepPlan.Make(T("1.0.0", a, "1.0.3", null), T("1.0.0", null, "1.0.3", a), null, out oneSided);
        Check(Steps(steps) == "swap 1.0.0 1.0.3", "a spell moved to an empty slot of its level is a swap too (" + Steps(steps) + ")");
        steps = PrepPlan.Make(T("1.0.0", a, "2.0.0", null), T("1.0.0", null, "2.0.0", a), null, out oneSided);
        Check(Steps(steps) == "forget 1.0.0; memorize 2.0.0 " + A, "never a swap across levels (" + Steps(steps) + ")");
        steps = PrepPlan.Make(T("1.0.0", a, "1.3.0", null), T("1.0.0", null, "1.3.0", a), null, out oneSided);
        Check(Steps(steps) == "forget 1.0.0; memorize 1.3.0 " + A, "never a swap across slot types (the game's SwapSlots refuses it) (" + Steps(steps) + ")");
        have = T("1.0.0", a, "1.0.1", b, "1.0.2", a, "1.0.3", null);
        want = T("1.0.0", b, "1.0.1", a, "1.0.2", null, "1.0.3", b);
        steps = PrepPlan.Make(have, want, null, out oneSided);
        Check(Steps(steps) == "swap 1.0.0 1.0.1; forget 1.0.2; memorize 1.0.3 " + B && PrepTable.Diff(PrepPlan.After(have, steps), want).Count == 0, "a swap and other changes together (" + Steps(steps) + ")");

        // slots only one copy has are never touched; second slots of two-slot spells are left to the game
        have = T("1.0.0", a, "1.0.1", null, "3.0.0", b);
        want = T("1.0.0", a, "1.0.1", b, "2.0.0", a, "2.0.1", null);
        steps = PrepPlan.Make(have, want, null, out oneSided);
        Check(Steps(steps) == "memorize 1.0.1 " + B && oneSided == 3, "a slot only the player has cannot be filled, a slot only the host has is not emptied; both are counted (" + Steps(steps) + ", one-sided " + oneSided + ")");
        have = T("1.0.0", null, "1.0.1", null, "1.0.2", a);
        want = T("1.0.0", b, "1.0.1", b, "1.0.2", a);
        steps = PrepPlan.Make(have, want, new HashSet<SlotAddr> { new SlotAddr(1, 0, 1) }, out oneSided);
        Check(Steps(steps) == "memorize 1.0.0 " + B, "the second slot of a two-slot spell gets no step of its own (" + Steps(steps) + ")");
        Check(PrepPlan.Make(null, want, null, out oneSided).Count == 0 && PrepPlan.Make(have, null, null, out oneSided).Count == 0, "no table: no step");

        // any pair of tables over the same slots: the steps lead to the wanted table, and applying it twice changes nothing more
        var rnd = new Random(15);
        SpellRef[] pool = { null, a, b, am, new SpellRef(B, 4, 4, 0) };
        bool reached = true, idempotent = true, inside = true;
        for (int round = 0; round < 300; round++)
        {
            var h = new Dictionary<SlotAddr, SpellRef>(); var w = new Dictionary<SlotAddr, SpellRef>();
            for (int level = 0; level < 3; level++)
                for (int index = 0; index < 4; index++)
                {
                    var addr = new SlotAddr(level, index == 3 ? 3 : 0, index);
                    h[addr] = pool[rnd.Next(pool.Length)]; w[addr] = pool[rnd.Next(pool.Length)];
                }
            steps = PrepPlan.Make(h, w, null, out oneSided);
            Dictionary<SlotAddr, SpellRef> after = PrepPlan.After(h, steps);
            if (PrepTable.Diff(after, w).Count != 0) reached = false;
            if (PrepPlan.Make(after, w, null, out oneSided).Count != 0) idempotent = false;
            foreach (PrepStep s in steps) if (!h.ContainsKey(s.A) || !h.ContainsKey(s.B)) inside = false;
        }
        Check(reached, "300 random pairs of tables: the steps always lead to the wanted table");
        Check(idempotent, "and a second pass over the result has nothing left to do");
        Check(inside, "and no step names a slot the copy does not have");
    }

    // #199: the game part is not run by these tests, so its source is read: the host's handler asks the game-free
    // gate before the one method that changes a spellbook, and nothing else in the part changes one.
    static string Body(string text, string head)
    {
        int at = text.IndexOf(head, StringComparison.Ordinal);
        if (at < 0) return "";
        int open = text.IndexOf('{', at), depth = 0;
        for (int i = open; i >= 0 && i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}' && --depth == 0) return text.Substring(open, i - open + 1);
        }
        return "";
    }
    static int Count(string text, string what) { int n = 0; for (int at = text.IndexOf(what, StringComparison.Ordinal); at >= 0; at = text.IndexOf(what, at + what.Length, StringComparison.Ordinal)) n++; return n; }

    static void Gate()
    {
        string dir = System.IO.Directory.GetCurrentDirectory(), file = null;
        for (int i = 0; i < 4 && dir != null; i++)
        {
            string f = System.IO.Path.Combine(dir, "src/Game/GameBridge.Spellprep.cs");
            if (System.IO.File.Exists(f)) { file = f; break; }
            dir = System.IO.Path.GetDirectoryName(dir);
        }
        if (file == null) { Console.WriteLine("(spelltag: src/Game/GameBridge.Spellprep.cs not found from " + System.IO.Directory.GetCurrentDirectory() + "; the gate checks are skipped)"); return; }
        var code = new List<string>();
        foreach (string line in System.IO.File.ReadAllLines(file)) if (!line.TrimStart().StartsWith("//", StringComparison.Ordinal)) code.Add(line);   // comment lines name the game's methods too
        string text = string.Join("\n", code.ToArray());
        string host = Body(text, "void SpellprepFromPlayer("), carry = Body(text, "int SpellprepCarryOut("), follow = Body(text, "void SpellprepResult("), bot = Body(text, "string SpellprepBotAction(");
        int owns = host.IndexOf("if (!PrepPlan.SenderOwns(owner, fromPlayer))", StringComparison.Ordinal), ownsEnd = owns < 0 ? -1 : host.IndexOf('\n', owns);
        int gate = host.IndexOf("string refusal = PrepPlan.Refusal(owner, fromPlayer,", StringComparison.Ordinal);
        int stop = host.IndexOf("if (refusal != null) {", StringComparison.Ordinal), stopEnd = stop < 0 ? -1 : host.IndexOf('\n', stop);
        int plan = host.IndexOf("PrepPlan.Make(", StringComparison.Ordinal), apply = host.IndexOf("SpellprepCarryOut(", StringComparison.Ordinal);
        int read = host.IndexOf("FindUnit(", StringComparison.Ordinal);
        Check(owns >= 0 && host.Substring(owns, ownsEnd - owns).Contains("return; }") && host.IndexOf("int owner = Session.OwnerOf(unitId);", StringComparison.Ordinal) >= 0 && owns < read,
            "#199: the host's handler leaves at once for a table whose sender does not control the character, before it looks the character up");
        Check(gate > owns && stop > gate && host.Substring(stop, stopEnd - stop).Contains("return; }") && plan > stopEnd && apply > plan,
            "#199: the host plans and applies only after PrepPlan.Refusal answered null (owner, switch, in a game, book, combat)");
        Check(Count(host, "SpellprepCarryOut(") == 1 && Count(follow, "SpellprepCarryOut(") == 1 && Count(text, "SpellprepCarryOut(") == 3,
            "#199: the one method that changes a spellbook is called from the host's handler and from the joined copy's follow, nowhere else");
        Check(host.IndexOf("if (steps.Count > 0)", StringComparison.Ordinal) > plan && host.IndexOf("if (steps.Count > 0)", StringComparison.Ordinal) < apply,
            "#199: with no step (an identical table) the host does not call it at all");
        int changes = Count(text, ".Memorize(") + Count(text, ".ForgetMemorized(") + Count(text, ".SwapSlots(");
        int inside = Count(carry, ".Memorize(") + Count(carry, ".ForgetMemorized(") + Count(carry, ".SwapSlots(") + Count(bot, ".Memorize(") + Count(bot, ".ForgetMemorized(");
        Check(changes == inside && Count(carry, ".Memorize(") == 1 && carry.Contains("ApplyingRemote = true;") && carry.Contains("finally { ApplyingRemote = was; }"),
            "#199: Memorize, ForgetMemorized and SwapSlots are called only there (under ApplyingRemote, so the change is not sent back) and by the test bot's own actions (" + inside + " of " + changes + ")");
        // #223 (step 3): the written metamagic spells go through the same gate
        string write = Body(text, "int SpellprepWriteCustom(");
        int writeAt = host.IndexOf("SpellprepWriteCustom(", StringComparison.Ordinal);
        Check(writeAt > stopEnd && Count(host, "SpellprepWriteCustom(") == 1 && Count(follow, "SpellprepWriteCustom(") == 1 && Count(text, "SpellprepWriteCustom(") == 3
            && host.IndexOf("if (customPlanned > 0)", StringComparison.Ordinal) > stopEnd && host.IndexOf("if (customPlanned > 0)", StringComparison.Ordinal) < writeAt,
            "#223: the host writes or removes a metamagic spell only after PrepPlan.Refusal answered null, and not at all when the lists are the same");
        int customChanges = Count(text, ".AddCustomSpell(") + Count(text, ".RemoveCustomSpell(");
        int customInside = Count(write, ".AddCustomSpell(") + Count(write, ".RemoveCustomSpell(") + Count(bot, ".AddCustomSpell(") + Count(bot, ".RemoveCustomSpell(");
        Check(customChanges == customInside && Count(write, ".AddCustomSpell(") == 1 && Count(write, ".RemoveCustomSpell(") == 1 && write.Contains("ApplyingRemote = true;") && write.Contains("CustomPlan.Sane("),
            "#223: AddCustomSpell and RemoveCustomSpell are called only there (under ApplyingRemote, numbers checked) and by the test bot's own actions (" + customInside + " of " + customChanges + ")");
        Check(Count(follow, "v.ContainsKey(\"custom\")") == 1, "#223: a joined copy follows the host's written spells only when the result has the list (an older host sends none; an absent list is not an empty one)");
        Check(Count(follow, "SenderOwns") == 0 && follow.Contains("Session.Mode") == false && text.Contains("if (topic == \"spellprep.result\") { if (Session.Mode == SessionMode.Client) SpellprepResult(v); return true; }")
            && text.Contains("if (topic == \"spellprep.book\") { if (Session.Mode == SessionMode.Host) SpellprepFromPlayer(v, fromPlayer); return true; }"),
            "#199: a table is taken from a player only on the host, and the host's result is followed only on a joined copy");
    }

    // Thread "spellprep" (#223, step 3 of #15): which written metamagic spells to add and remove.
    static void CustomPlans()
    {
        SpellRef ae = new SpellRef(A, 8, 1, 0), be = new SpellRef(B, 8, 1, 0), aq = new SpellRef(A, 4, 4, 0);
        var add = new List<KeyValuePair<int, SpellRef>>(); var remove = new List<KeyValuePair<int, SpellRef>>();
        var have = CustomList.Parse("2=" + ae.Encode() + ",2=" + be.Encode() + ",5=" + aq.Encode());
        CustomPlan.Make(have, CustomList.Parse(CustomList.Encode(have)), add, remove);
        Check(add.Count == 0 && remove.Count == 0, "equal lists of written spells: nothing to add, nothing to remove");
        CustomPlan.Make(null, null, add, remove);
        Check(add.Count == 0 && remove.Count == 0, "no lists: nothing to do");
        var want = CustomList.Parse("2=" + be.Encode() + ",3=" + ae.Encode() + ",5=" + aq.Encode() + ",5=" + aq.Encode());
        CustomPlan.Make(have, want, add, remove);
        Check(CustomList.Encode(add) == "3=" + ae.Encode() + ",5=" + aq.Encode() && CustomList.Encode(remove) == "2=" + ae.Encode(),
            "the missing ones are added (a spell written twice counts twice, the same spell at another level is another entry), the extra one is removed (add " + CustomList.Encode(add) + "; remove " + CustomList.Encode(remove) + ")");
        var after = new List<KeyValuePair<int, SpellRef>>(have);
        foreach (var r in remove) after.RemoveAt(after.FindIndex(x => x.Key == r.Key && x.Value.Equals(r.Value)));
        after.AddRange(add);
        Check(CustomList.Encode(after) == CustomList.Encode(want), "after adding and removing, the list is the wanted one");
        add.Clear(); remove.Clear();
        CustomPlan.Make(have, null, add, remove);
        Check(add.Count == 0 && remove.Count == 3, "an empty wanted list removes all");
        Check(CustomPlan.Sane(2, ae) && CustomPlan.Sane(9, new SpellRef(A, 16, 2, 9)) && CustomPlan.Sane(0, new SpellRef(A, 0, 1, 0)), "usual written spells are accepted");
        Check(!CustomPlan.Sane(2, new SpellRef(A)) && !CustomPlan.Sane(2, null) && !CustomPlan.Sane(10, ae) && !CustomPlan.Sane(2, new SpellRef(A, 8, 10, 0)) && !CustomPlan.Sane(2, new SpellRef(A, 8, 1, 10)) && !CustomPlan.Sane(2, new SpellRef(A, 0x10000, 1, 0)),
            "a plain spell, a level over 9, a cost or heighten over 9, an unknown mask: not accepted");
    }

    // Thread "spellcast" (step 3 of #16, issue #196): a cast made from another spell or ability.
    static void Converts()
    {
        var slotSpell = new SpellRef(A); var empSlot = new SpellRef(A, 1, 2, 0);
        // sender
        string conv = SpellPick.CastField(Book, 0, 0, 0, slotSpell, true);
        Check(conv == "spell:" + Book + ":0*0*0:" + A, "a converted cast names the spell it spends (" + conv + ")");
        Check(SpellPick.CastField(Book, 0, 0, 0, empSlot, true) == "spell:" + Book + ":0*0*0:" + A + "*1*2*0", "the source keeps its metamagic numbers (the slot is found by them)");
        Check(SpellPick.CastField("", 0, 0, 0, slotSpell, true) == "spell::0*0*0:" + A && SpellPick.CastField(null, 0, 0, 0, slotSpell, true) == "spell::0*0*0:" + A,
            "a class-ability variant is tagged with an empty book");
        Check(SpellPick.CastField(Book, 0, 0, 0, slotSpell, false) == Book && SpellPick.CastField("", 0, 0, 0, slotSpell, false) == "",
            "switch off: a converted cast sends what it sent before (bare book guid, or nothing)");
        CastTag tag;
        Check(Spelltag.TryParseCastTag(conv, out tag) && tag.Book == Book && tag.From != null && tag.From.Equals(slotSpell) && tag.Mask == 0, "the tag reads back with its source");
        Check(Spelltag.TryParseCastTag("spell::0*0*0:" + A, out tag) && tag.Book == "" && tag.From.Equals(slotSpell), "the tag without a book reads back with its source");
        Check(Spelltag.TryParseCastTag(SpellPick.CastField(Book, 1, 2, 0, empSlot, true), out tag) && tag.Mask == 1 && tag.Cost == 2 && tag.From.Equals(empSlot), "a cast that carries metamagic itself keeps both sets of numbers");
        Check(!Spelltag.IsSpellTag("item:" + A + ":3"), "an item tag is still not a spell tag");

        Check(SpellConvert.Tagged(false, true, true, false) && SpellConvert.Tagged(false, true, true, true), "a spellbook cast with a spellbook source is tagged");
        Check(SpellConvert.Tagged(false, false, false, false), "a class-ability variant that is not itself an ability of the unit is tagged");
        Check(!SpellConvert.Tagged(false, false, false, true), "a cast that is itself an ability of the unit is found as before: not tagged");
        Check(!SpellConvert.Tagged(true, false, false, false) && !SpellConvert.Tagged(true, true, true, false), "an item's ability keeps the item tag");
        Check(!SpellConvert.Tagged(false, true, false, false) && !SpellConvert.Tagged(false, false, true, false), "cast and source disagree on the spellbook: not tagged");

        // replaying copy
        string why;
        var variants = new List<string> { B, "v2" }; var cures = new List<string> { "cure1", "cure2" }; var none = new List<string>();
        Check(SpellConvert.Kind(B, SpellPick.Slot, false, 2, variants, none, out why) == SpellConvert.Variant && why == null, "a variant of the prepared spell");
        Check(SpellConvert.Kind("cure1", SpellPick.Slot, false, 1, none, cures, out why) == SpellConvert.Conversion && why == null, "a spontaneous conversion of the prepared spell");
        Check(SpellConvert.Kind("cure1", SpellPick.Slot, false, 1, null, cures, out why) == SpellConvert.Conversion, "no variant list is the same as an empty one");
        Check(SpellConvert.Kind(B, SpellPick.Slot, false, 1, variants, new List<string> { B }, out why) == SpellConvert.Variant, "in both lists: a variant");
        Check(SpellConvert.Kind("cure1", SpellPick.Known, false, 1, none, cures, out why) == -1 && why.Contains("not prepared"),
            "a book that prepares its spells: the source must be a ready slot, a known spell is not enough (" + why + ")");
        Check(SpellConvert.Kind("cure1", SpellPick.Custom, false, 3, none, cures, out why) == -1 && why.Contains("used up"), "the same for a custom spell standing in for a spent slot");
        Check(SpellConvert.Kind(B, SpellPick.Known, false, 0, variants, none, out why) == SpellConvert.Variant, "level 0 of a prepared book needs no slot");
        Check(SpellConvert.Kind(B, SpellPick.Known, true, 3, variants, none, out why) == SpellConvert.Variant && SpellConvert.Kind(B, SpellPick.Custom, true, 5, variants, none, out why) == SpellConvert.Variant,
            "a spontaneous book casts a variant of its known or custom spell");
        Check(SpellConvert.Kind("other", SpellPick.Slot, false, 1, variants, none, out why) == -1 && why.Contains("not a variant of that spell"), "not among the variants: refused naming the variant (" + why + ")");
        Check(SpellConvert.Kind("other", SpellPick.Slot, false, 1, none, cures, out why) == -1 && why.Contains("conversion"), "not among the conversions: refused naming the conversion (" + why + ")");
        Check(SpellConvert.Kind("other", SpellPick.Slot, false, 1, variants, cures, out why) == -1 && why.Contains("variant") && why.Contains("conversion"), "neither: both named (" + why + ")");
        Check(SpellConvert.Kind("other", SpellPick.Slot, false, 1, none, none, out why) == -1 && why.Contains("no variants and no conversions"), "a source with neither is refused (" + why + ")");
        Check(SpellConvert.Kind(B, SpellConvert.Ability, false, 0, variants, null, out why) == SpellConvert.Variant, "a class ability's variant");
        Check(SpellConvert.Kind("cure1", SpellConvert.Ability, false, 0, variants, cures, out why) == -1 && why.Contains("not a variant of that ability"), "an ability has no conversions, whatever list is given (" + why + ")");
        Check(SpellConvert.Kind(B, SpellConvert.Ability, false, 0, none, null, out why) == -1 && why.Contains("no variants"), "an ability without variants is refused (" + why + ")");
        Check(SpellConvert.Kind("", SpellPick.Slot, false, 1, variants, cures, out why) == -1 && SpellConvert.Kind(null, SpellPick.Slot, false, 1, null, null, out why) == -1 && why != null, "bad input is refused, nothing throws");
    }

    // Thread "spellcast" (step 2 of #16): the field a cast order carries, and which of the copy's spells it stands for.
    static void Picks()
    {
        Check(SpellPick.CastField(Book, 0, 0, 0, null, true) == Book && SpellPick.CastField(Book, 0, 0, 0, null, false) == Book,
            "a plain spellbook cast sends the bare book guid, switch on or off (unchanged from before)");
        Check(SpellPick.CastField("", 0, 0, 0, null, true) == "" && SpellPick.CastField(null, 4, 4, 0, null, true) == "",
            "an ability without a spellbook sends the empty field, as before (the item tag still follows)");
        Check(SpellPick.CastField(Book, 4, 4, 0, null, true) == "spell:" + Book + ":4*4*0:-", "a metamagic cast sends the tag");
        Check(SpellPick.CastField(Book, 4, 4, 0, null, false) == Book, "switch off: a metamagic cast sends the bare book guid, as before");
        Converts();

        var plain = new SpellRef(A); var emp = new SpellRef(A, 1, 2, 0); var quick = new SpellRef(A, 4, 4, 0);
        string why;
        var book = new List<SpellCandidate>
        {
            new SpellCandidate(plain, SpellPick.Slot, true),      // 0
            new SpellCandidate(emp, SpellPick.Slot, false),       // 1: spent
            new SpellCandidate(emp, SpellPick.Slot, true),        // 2
            new SpellCandidate(new SpellRef(B), SpellPick.Slot, true),
            new SpellCandidate(emp, SpellPick.Custom),            // 4
            new SpellCandidate(quick, SpellPick.Custom),          // 5
            new SpellCandidate(plain, SpellPick.Known),           // 6
            null,
        };
        Check(SpellPick.Choose(book, emp, true, false, out why) == 2 && why == null, "a tagged order picks the metamagic slot that is not spent, not the plain one and not the spent one");
        Check(SpellPick.Choose(book, plain, true, false, out why) == 0, "a plain spell picks its own prepared slot");
        Check(SpellPick.Choose(book, quick, true, false, out why) == -1 && why.Contains("not with that metamagic"),
            "a cast needs the prepared slot: the custom spell alone is refused, naming the metamagic (" + why + ")");
        Check(SpellPick.Choose(book, quick, false, false, out why) == 5, "for preparing (not a cast) the custom spell is the answer");
        book[2].Available = false;
        Check(SpellPick.Choose(book, emp, true, false, out why) == -1 && why.Contains("used up"), "every slot with that metamagic spent: refused as used up (" + why + ")");
        Check(SpellPick.Choose(book, emp, false, false, out why) == 4, "not a cast: the custom spell stands in for the spent slots");
        book[0].Available = false;
        Check(SpellPick.Choose(book, plain, true, false, out why) == 6, "a plain spell without a ready slot falls back to the known spell (as before this step; the game then refuses the cast)");

        var sorc = new List<SpellCandidate> { new SpellCandidate(plain, SpellPick.Known), new SpellCandidate(new SpellRef(A, 4, 3, 0), SpellPick.Custom), new SpellCandidate(quick, SpellPick.Custom) };
        Check(SpellPick.Choose(sorc, quick, true, true, out why) == 2, "a spontaneous book casts the custom spell with the same mask, cost and heighten level");
        Check(SpellPick.Choose(sorc, plain, true, true, out why) == 0, "a spontaneous book's plain spell is the known spell");
        Check(SpellPick.Choose(sorc, new SpellRef(A, 2, 3, 0), true, true, out why) == -1 && why.Contains("not written"), "a metamagic version the host's book lacks is refused (" + why + ")");
        Check(SpellPick.Choose(sorc, new SpellRef(B), true, true, out why) == -1 && why.Contains("not known"), "an unknown spell is refused (" + why + ")");
        Check(SpellPick.Choose(null, plain, true, true, out why) == -1 && SpellPick.Choose(sorc, null, true, true, out why) == -1 && SpellPick.Choose(new List<SpellCandidate>(), emp, true, true, out why) == -1,
            "nothing to choose from, or nothing wanted, is -1 and never throws");
    }

    static void Bad()
    {
        SpellRef r; SlotAddr a; CastTag t;
        string[] badRefs = { null, "", "-", "*1*0*0", A + "*", A + "*1", A + "*1*2", A + "*x*0*0", A + "*1*-2*0", A + "*1*0*1.5", A + "*99999999999*0*0", "a b", A + ":1", A + "=1", A + "," + B };
        bool allBad = true;
        foreach (string s in badRefs) if (SpellRef.TryParse(s, out r) || r != null) { allBad = false; Console.WriteLine("     accepted bad spell: " + s); }
        Check(allBad, "bad spell texts give false and null (empty, missing fields, non-numbers, separators)");

        string[] badAddrs = { null, "", "1", "1.2", "1..3", "a.0.0", "1.0.-1", "1,0,0", " 1.0.0", "1.0.x" };
        allBad = true;
        foreach (string s in badAddrs) if (SlotAddr.TryParse(s, out a)) { allBad = false; Console.WriteLine("     accepted bad address: " + s); }
        Check(allBad, "bad slot addresses give false");

        string[] badTags = { null, "", "spell:", "spell:" + Book, "spell:" + Book + ":1*0*0", "spell:" + Book + ":1*0:-", "spell:" + Book + ":x*0*0:-", "spell:" + Book + ":1*0*0:",
            "spell:" + Book + ":1*0*0:" + A + "*1", "spell:bad book:1*0*0:-", "spell:-:1*0*0:-", "Spell:" + Book + ":1*0*0:-", " spell:" + Book + ":1*0*0:-" };
        allBad = true;
        foreach (string s in badTags) if (Spelltag.TryParseCastTag(s, out t) || t != null) { allBad = false; Console.WriteLine("     accepted bad tag: " + s); }
        Check(allBad, "bad cast tags give false and null");

        string[] badTables = { null, ",", "1.0.0", "1.0.0=", "1.0=" + A, "=" + A, "1.0.0=" + A + ",", "1.0.0=" + A + ",1.0.0=" + B, "1.0.0=" + A + "*1", "x" };
        allBad = true;
        foreach (string s in badTables) if (PrepTable.Parse(s) != null) { allBad = false; Console.WriteLine("     accepted bad table: " + s); }
        Check(allBad, "bad tables give null (missing parts, the same slot twice)");

        string[] badLists = { null, ",", "2", "2=", "2=-", "x=" + A, "=" + A, "2=" + A + ",", "-1=" + A };
        allBad = true;
        foreach (string s in badLists) if (CustomList.Parse(s) != null) { allBad = false; Console.WriteLine("     accepted bad list: " + s); }
        Check(allBad, "bad custom lists give null (an entry must name a spell)");
    }

    static string Join(List<SlotAddr> list)
    {
        var parts = new List<string>();
        foreach (SlotAddr a in list) parts.Add(a.Encode());
        return string.Join(",", parts.ToArray());
    }
}

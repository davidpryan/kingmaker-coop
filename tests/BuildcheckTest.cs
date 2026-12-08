// Weak spots 6, 7 and 14 (switch "buildcheck"): party builds, hit-point buffers, conditions, load and camp settings in
// the state check (src/Buildcheck.cs), report only. A host and three joined players: four copies' members compared.
// No sockets.
using System;
using System.Collections.Generic;
using KingmakerCoop;

static class BuildcheckTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[buildcheck] " + what); if (!ok) failed++; }

    static Buildcheck.Member Fighter()
    {
        return new Buildcheck.Member
        {
            Race = "HumanRace",
            Classes = new List<Buildcheck.ClassEntry>
            {
                new Buildcheck.ClassEntry { Name = "FighterClass", Level = 3, Archetypes = new List<string> { "TwoHandedFighterArchetype" } },
                new Buildcheck.ClassEntry { Name = "RogueClass", Level = 1 },
            },
            Stats = new[] { 17, 14, 14, 10, 12, 8 },
            Skills = new Dictionary<string, int> { { "Athletics", 4 }, { "Perception", 2 }, { "UMD", 0 } },
            Feats = new List<Buildcheck.FeatEntry> { new Buildcheck.FeatEntry { Name = "PowerAttackFeature", Rank = 1 }, new Buildcheck.FeatEntry { Name = "WeaponFocus", Rank = 2 } },
            Conditions = new List<string>(),
            CarryWeight = 42.25, Encumbrance = "Light", WearyStacks = 0, FatigueHours = 3.7,
        };
    }

    static Dictionary<string, string> Keys(Buildcheck.Member m)
    {
        var d = new Dictionary<string, string>();
        Buildcheck.Keys(d, "Valerie", m);
        return d;
    }

    static List<string> Differ(Dictionary<string, string> a, Dictionary<string, string> b)
    {
        var list = new List<string>();
        foreach (KeyValuePair<string, string> kv in a) { string v; if (!b.TryGetValue(kv.Key, out v) || v != kv.Value) list.Add(kv.Key); }
        foreach (string k in b.Keys) if (!a.ContainsKey(k)) list.Add(k);
        list.Sort(StringComparer.Ordinal);
        return list;
    }

    public static int Run()
    {
        failed = 0;
        Buildcheck.Member m = Fighter();
        Check(Buildcheck.ClassText(m) == "HumanRace;FighterClass=3/TwoHandedFighterArchetype,RogueClass=1", "classes: race, sorted classes with level and archetype: " + Buildcheck.ClassText(m));
        Check(Buildcheck.StatsText(m) == "Str=17,Dex=14,Con=14,Int=10,Wis=12,Cha=8", "base ability scores in fixed order: " + Buildcheck.StatsText(m));
        Check(Buildcheck.SkillsText(m) == "Athletics=4,Perception=2", "skill ranks above 0, sorted: " + Buildcheck.SkillsText(m));
        Check(Buildcheck.FeatsText(m) == "2 PowerAttackFeature,WeaponFocus*2", "features with rank: " + Buildcheck.FeatsText(m));
        Check(Buildcheck.TempHpText(m) == "0" && Buildcheck.NonLethalText(m) == "0" && Buildcheck.CondText(m) == "0", "no buffer, no nonlethal, no condition: \"0\"");
        Check(Buildcheck.CarryText(m) == "42.2 Light" || Buildcheck.CarryText(m) == "42.3 Light", "carry: weight to one decimal and encumbrance: " + Buildcheck.CarryText(m));
        Check(Buildcheck.WearyText(m) == "0 3h", "weary: stacks and whole hours: " + Buildcheck.WearyText(m));

        Dictionary<string, string> keys = Keys(m);
        Check(keys.Count == 9, "nine keys per member: " + keys.Count);
        foreach (string k in keys.Keys)
        {
            Check(k.StartsWith("info.party.Valerie."), "an info. key, so report only (never counted, never a reload): " + k);
            Check(Buildcheck.Kind(k) != null, "a kind for " + k);
            Check(!Session.IsCastingKey(k), "not taken for a casting key by the ready save: " + k);
        }
        Check(Buildcheck.CampKey.StartsWith(Session.ReportOnlyPrefix) && Buildcheck.Kind(Buildcheck.CampKey) == "camp", "info.camp is report only");
        Check(Buildcheck.Kind("info.party.Valerie.res") == null && Buildcheck.Kind("party.Valerie.level") == null, "other keys are not this file's");

        // Order-free: two copies list classes, skills, features and conditions in their own order.
        Buildcheck.Member r = Fighter();
        r.Classes.Reverse(); r.Feats.Reverse();
        r.Skills = new Dictionary<string, int> { { "UMD", 0 }, { "Perception", 2 }, { "Athletics", 4 } };
        Check(Differ(Keys(m), Keys(r)).Count == 0, "the same build listed in another order gives the same keys");

        // Four copies (a host and three joined players): one level-up replayed differently on the third copy only.
        var copies = new List<Buildcheck.Member> { Fighter(), Fighter(), Fighter(), Fighter() };
        copies[2].Feats.Add(new Buildcheck.FeatEntry { Name = "CleaveFeature", Rank = 1 });
        copies[2].Skills["Athletics"] = 5;
        for (int i = 1; i < 4; i++)
        {
            List<string> diff = Differ(Keys(copies[0]), Keys(copies[i]));
            if (i == 2) Check(diff.Count == 2 && diff.Contains("info.party.Valerie.build.feats") && diff.Contains("info.party.Valerie.build.skills"), "copy 3: the other feat and skill rank are named: " + string.Join(",", diff.ToArray()));
            else Check(diff.Count == 0, "copy " + (i + 1) + ": in step");
        }

        // Base ability scores and archetypes.
        Buildcheck.Member s = Fighter(); s.Stats[0] = 18;
        Check(Differ(Keys(m), Keys(s)).Contains("info.party.Valerie.build.stats"), "a different ability increase shows in build.stats");
        Buildcheck.Member a = Fighter(); a.Classes[0] = new Buildcheck.ClassEntry { Name = "FighterClass", Level = 3 };
        Check(Differ(Keys(m), Keys(a)).Contains("info.party.Valerie.build.cls"), "an archetype on one copy only shows in build.cls");

        // A level-up waiting for the host: the four build keys say "levelup" and nothing else changes.
        Buildcheck.Member p = Fighter(); p.LevelUpPending = true;
        Dictionary<string, string> pk = Keys(p);
        Check(pk["info.party.Valerie.build.cls"] == Buildcheck.LevelUp && pk["info.party.Valerie.build.feats"] == Buildcheck.LevelUp
            && pk["info.party.Valerie.build.stats"] == Buildcheck.LevelUp && pk["info.party.Valerie.build.skills"] == Buildcheck.LevelUp, "a level-up in flight is not compared");
        Check(pk["info.party.Valerie.cond"] == "0" && pk["info.party.Valerie.carry"] == keys["info.party.Valerie.carry"], "the other keys still are");

        // Hit-point buffers and conditions (weak spot 7).
        Buildcheck.Member c = Fighter(); c.TempHp = 7; c.NonLethal = 3; c.Conditions = new List<string> { "Stunned", "Fatigued" };
        List<string> cd = Differ(Keys(m), Keys(c));
        Check(cd.Count == 3 && cd.Contains("info.party.Valerie.temphp") && cd.Contains("info.party.Valerie.nonlethal") && cd.Contains("info.party.Valerie.cond"), "temporary hit points, nonlethal damage and conditions are named: " + string.Join(",", cd.ToArray()));
        Check(Buildcheck.CondText(c) == "2 Fatigued,Stunned", "conditions sorted: " + Buildcheck.CondText(c));
        Buildcheck.Member dead = Fighter(); dead.IsDead = true; dead.Conditions = new List<string> { "Unconscious" };
        Check(Buildcheck.CondText(dead) == Buildcheck.Dead, "a dead member's conditions are \"dead\"");
        Buildcheck.Member neg = Fighter(); neg.TempHp = -2; neg.NonLethal = -1; neg.CarryWeight = double.NaN; neg.Encumbrance = null; neg.FatigueHours = -1;
        Check(Buildcheck.TempHpText(neg) == "0" && Buildcheck.NonLethalText(neg) == "0" && Buildcheck.CarryText(neg) == "0.0 ?" && Buildcheck.WearyText(neg) == "0 0h", "odd values are written plainly");
        foreach (string w in new[] { "Stunned", "Paralyzed", "Fatigued", "Exhausted", "Blindness", "Prone", "Sleeping" })
            Check(Array.IndexOf(Buildcheck.Watched, w) >= 0, "watched condition " + w);

        // Load and weariness (weak spot 14).
        Buildcheck.Member l = Fighter(); l.Encumbrance = "Medium"; l.WearyStacks = 1;
        List<string> ld = Differ(Keys(m), Keys(l));
        Check(ld.Count == 2 && ld.Contains("info.party.Valerie.carry") && ld.Contains("info.party.Valerie.weary"), "encumbrance and weariness are named: " + string.Join(",", ld.ToArray()));
        Buildcheck.Member h = Fighter(); h.FatigueHours = 3.2;
        Check(Differ(Keys(m), Keys(h)).Count == 0, "moments of clock within an hour do not show as weariness");
        Check(Buildcheck.Camp(true, "MushroomStew", "Light") == "stash=on recipe=MushroomStew load=Light" && Buildcheck.Camp(false, null, null) == "stash=off recipe=none load=?", "info.camp: " + Buildcheck.Camp(true, "MushroomStew", "Light"));

        // Many features: a hash covers the ones not shown.
        Buildcheck.Member f1 = Fighter(), f2 = Fighter();
        for (int i = 0; i < 30; i++) { f1.Feats.Add(new Buildcheck.FeatEntry { Name = "F" + i.ToString("00"), Rank = 1 }); f2.Feats.Add(new Buildcheck.FeatEntry { Name = "F" + i.ToString("00"), Rank = i == 29 ? 2 : 1 }); }
        Check(Buildcheck.FeatsText(f1) != Buildcheck.FeatsText(f2) && Buildcheck.FeatsText(f1).StartsWith("32 #"), "a rank beyond the shown entries still shows: " + Buildcheck.FeatsText(f1));

        // The bot line: one word per value.
        string line = Buildcheck.Line(m);
        Check(line.StartsWith("cls ") && line.Contains(" feats " + Buildcheck.Fp(Buildcheck.FeatsText(m)) + " ") && line.Contains(" temphp 0 nonlethal 0 "), "the bot line: " + line);
        Check(Buildcheck.Line(null) == "no member", "the bot line without a member");
        Check(FeatureSwitches.Find(FeatureSwitches.BuildCheck) != null && FeatureSwitches.On(FeatureSwitches.BuildCheck), "the switch buildcheck exists and is on by default");
        return failed;
    }
}

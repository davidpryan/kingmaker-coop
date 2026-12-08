using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace KingmakerCoop
{
    /// <summary>
    /// Weak spots 6, 7 and 14 of the 2026-12-08 ranked list (switch "buildcheck", report only), free of game types.
    /// The state check compared each party member's level, XP, damage, worn gear and buffs, but not what a level-up
    /// chose, nor hit-point buffers, conditions or carried weight. A level-up replayed differently on one copy, a
    /// condition stuck on one copy or a different carrying load change attacks, saves, speed and who dies for the rest
    /// of the campaign without the state check seeing it. This puts them in the state check the "npccheck" way: "info."
    /// keys, listed with both values when they differ in two checks in a row, never counted, never corrected, never a
    /// reload. A game run can then count how often they really differ before anything is made the host's.
    ///
    /// Per party member (&lt;who&gt; as AuditPartyKeys names it), under info.party.&lt;who&gt;.:
    ///   build.cls      race and classes:            "&lt;race&gt;;&lt;class&gt;=&lt;level&gt;[/&lt;archetype&gt;...],..." sorted
    ///   build.stats    the six base ability scores:  "Str=16,Dex=14,Con=12,Int=10,Wis=10,Cha=8" (fixed order)
    ///   build.skills   skill ranks above 0:          "Athletics=3,Perception=5,..." sorted, "0" for none
    ///   build.feats    features with rank:           Combatprint.List of "&lt;name&gt;[*rank]" (count, hash, first few)
    ///   temphp         temporary hit points          "0" or the number
    ///   nonlethal      nonlethal damage              "0" or the number
    ///   cond           conditions held (Watched)     "0" or Combatprint.List of their names; "dead" when dead
    ///   carry          equipment weight, encumbrance "&lt;pounds, 1 decimal&gt; &lt;Light|Medium|Heavy|Overload&gt;"
    ///   weary          weariness (travel fatigue)    "&lt;stacks&gt; &lt;whole hours&gt;h"
    /// Party-wide:
    ///   info.camp      the camp settings and the party's load: "stash=&lt;on|off&gt; recipe=&lt;name|none&gt; load=&lt;encumbrance&gt;"
    ///
    /// The four build keys say "levelup" while this copy has a level-up of that member waiting for the host's answer
    /// (the joined copy commits its own first), so a level-up in flight is not listed. Rations are items of the party's
    /// inventory or stash: items.print and the stash keys already count them; info.camp adds where the camp takes
    /// them from and what it cooks. Kingmaker's backpack is the party's, not each character's: what a character
    /// carries on their own is their equipment (party.&lt;who&gt;.equip names it, carry weighs it).
    /// </summary>
    public static class Buildcheck
    {
        public const string Cls = "build.cls", Stats = "build.stats", Skills = "build.skills", Feats = "build.feats";
        public const string TempHp = "temphp", NonLethal = "nonlethal", Cond = "cond", Carry = "carry", Weary = "weary";
        public const string CampKey = "info.camp";
        public const string LevelUp = "levelup", Dead = "dead", None = "0";

        /// <summary>The order of build.stats (the game's six attributes, short names).</summary>
        public static readonly string[] StatNames = { "Str", "Dex", "Con", "Int", "Wis", "Cha" };

        /// <summary>
        /// The conditions cond lists (names of the game's UnitCondition values, 2.1.7b). Left out: those that follow a
        /// unit's position or what it sees for a moment (DifficultTerrain, ForceMove, SeeInvisibility, TrueSeeing) and
        /// rule flags that come only with features (ImmuneTo..., UseMobility..., AttackOfOpportunityBeforeInitiative).
        /// </summary>
        public static readonly string[] Watched =
        {
            "Blindness", "Nauseated", "Fatigued", "Exhausted", "Paralyzed", "Petrified", "DeathDoor", "Staggered",
            "Dazed", "Stunned", "Slowed", "Entangled", "Frightened", "Shaken", "Sickened", "Sleeping", "Prone",
            "Confusion", "Cowering", "Helpless", "CantAct", "CantMove", "Dazzled", "Unconscious", "Invisible",
            "CanNotAttack", "MovementBan", "SpellCastingIsDifficult", "LoseDexterityToAC",
        };

        public struct ClassEntry { public string Name; public int Level; public List<string> Archetypes; }
        public struct FeatEntry { public string Name; public int Rank; }

        /// <summary>One party member as one copy reads it. Null lists count as empty.</summary>
        public class Member
        {
            public string Race;
            public List<ClassEntry> Classes;
            public int[] Stats;                        // base values in StatNames order; null: not read
            public Dictionary<string, int> Skills;     // skill name -> ranks
            public List<FeatEntry> Feats;
            public bool LevelUpPending, IsDead;
            public int TempHp, NonLethal;
            public List<string> Conditions;            // names from Watched that the unit holds
            public double CarryWeight;
            public string Encumbrance;
            public int WearyStacks;
            public double FatigueHours;
        }

        static string N(int v) { return v.ToString(CultureInfo.InvariantCulture); }

        public static string ClassText(Member m)
        {
            if (m.LevelUpPending) return LevelUp;
            var items = new List<string>();
            if (m.Classes != null)
                foreach (ClassEntry c in m.Classes)
                {
                    var sb = new StringBuilder(Combatprint.Clean(c.Name)).Append('=').Append(N(c.Level));
                    if (c.Archetypes != null)
                    {
                        var arch = new List<string>();
                        foreach (string a in c.Archetypes) arch.Add(Combatprint.Clean(a));
                        arch.Sort(StringComparer.Ordinal);
                        foreach (string a in arch) sb.Append('/').Append(a);
                    }
                    items.Add(sb.ToString());
                }
            items.Sort(StringComparer.Ordinal);
            return Combatprint.Clean(m.Race) + ";" + (items.Count == 0 ? "none" : string.Join(",", items.ToArray()));
        }

        public static string StatsText(Member m)
        {
            if (m.LevelUpPending) return LevelUp;
            if (m.Stats == null) return "?";
            var parts = new List<string>();
            for (int i = 0; i < StatNames.Length; i++)
                parts.Add(StatNames[i] + "=" + (i < m.Stats.Length ? N(m.Stats[i]) : "?"));
            return string.Join(",", parts.ToArray());
        }

        public static string SkillsText(Member m)
        {
            if (m.LevelUpPending) return LevelUp;
            var items = new List<string>();
            if (m.Skills != null)
                foreach (KeyValuePair<string, int> kv in m.Skills)
                    if (kv.Value > 0) items.Add(Combatprint.Clean(kv.Key) + "=" + N(kv.Value));
            if (items.Count == 0) return None;
            items.Sort(StringComparer.Ordinal);
            return string.Join(",", items.ToArray());
        }

        public static string FeatsText(Member m)
        {
            if (m.LevelUpPending) return LevelUp;
            var items = new List<string>();
            if (m.Feats != null)
                foreach (FeatEntry f in m.Feats)
                    items.Add(Combatprint.Clean(f.Name) + (f.Rank > 1 ? "*" + N(f.Rank) : ""));
            return Combatprint.List(items);
        }

        public static string TempHpText(Member m) { return N(Math.Max(0, m.TempHp)); }
        public static string NonLethalText(Member m) { return N(Math.Max(0, m.NonLethal)); }

        public static string CondText(Member m)
        {
            if (m.IsDead) return Dead;
            var items = new List<string>();
            if (m.Conditions != null) foreach (string c in m.Conditions) items.Add(Combatprint.Clean(c));
            return Combatprint.List(items);
        }

        public static string CarryText(Member m)
        {
            double w = double.IsNaN(m.CarryWeight) || double.IsInfinity(m.CarryWeight) ? 0 : Math.Max(0, m.CarryWeight);
            return w.ToString("0.0", CultureInfo.InvariantCulture) + " " + Combatprint.Clean(string.IsNullOrEmpty(m.Encumbrance) ? "?" : m.Encumbrance);
        }

        /// <summary>Weariness stacks and the whole hours of fatigue (whole hours: the two clocks differ by moments, not hours).</summary>
        public static string WearyText(Member m)
        {
            double h = double.IsNaN(m.FatigueHours) || double.IsInfinity(m.FatigueHours) ? 0 : Math.Max(0, m.FatigueHours);
            return N(Math.Max(0, m.WearyStacks)) + " " + ((long)Math.Floor(h)).ToString(CultureInfo.InvariantCulture) + "h";
        }

        /// <summary>Adds every per-member key of one member under info.party.&lt;who&gt;.</summary>
        public static void Keys(Dictionary<string, string> d, string who, Member m)
        {
            if (d == null || m == null) return;
            string key = Combatprint.PartyPrefix + who + ".";
            d[key + Cls] = ClassText(m);
            d[key + Stats] = StatsText(m);
            d[key + Skills] = SkillsText(m);
            d[key + Feats] = FeatsText(m);
            d[key + TempHp] = TempHpText(m);
            d[key + NonLethal] = NonLethalText(m);
            d[key + Cond] = CondText(m);
            d[key + Carry] = CarryText(m);
            d[key + Weary] = WearyText(m);
        }

        /// <summary>info.camp: where the camp takes rations from, what it cooks, and the party's load.</summary>
        public static string Camp(bool rationsFromStash, string recipe, string partyLoad)
        {
            return "stash=" + (rationsFromStash ? "on" : "off") + " recipe=" + (string.IsNullOrEmpty(recipe) ? "none" : Combatprint.Clean(recipe))
                + " load=" + Combatprint.Clean(string.IsNullOrEmpty(partyLoad) ? "?" : partyLoad);
        }

        /// <summary>The kind of a key this file makes ("build", "temphp", "nonlethal", "cond", "carry", "weary", "camp"), or null.</summary>
        public static string Kind(string key)
        {
            if (key == null) return null;
            if (key == CampKey) return "camp";
            if (!key.StartsWith(Combatprint.PartyPrefix, StringComparison.Ordinal)) return null;
            foreach (string end in new[] { Cls, Stats, Skills, Feats })
                if (key.EndsWith("." + end, StringComparison.Ordinal)) return "build";
            foreach (string end in new[] { TempHp, NonLethal, Cond, Carry, Weary })
                if (key.EndsWith("." + end, StringComparison.Ordinal)) return end;
            return null;
        }

        /// <summary>A short order-free fingerprint of a text (8 hex digits), for one-word bot lines.</summary>
        public static string Fp(string text)
        {
            uint h = 2166136261;
            foreach (char c in text ?? "") { h ^= c; h *= 16777619; }
            return h.ToString("x8", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// The bot's line for one member: one word per value, so "expect-same &lt;word&gt;" compares it:
        /// "cls &lt;fp&gt; stats &lt;fp&gt; skills &lt;fp&gt; feats &lt;fp&gt; temphp &lt;n&gt; nonlethal &lt;n&gt; cond &lt;fp&gt; carry &lt;fp&gt; weary &lt;fp&gt; | &lt;cls text&gt; | &lt;stats text&gt;".
        /// </summary>
        public static string Line(Member m)
        {
            if (m == null) return "no member";
            return "cls " + Fp(ClassText(m)) + " stats " + Fp(StatsText(m)) + " skills " + Fp(SkillsText(m)) + " feats " + Fp(FeatsText(m))
                + " temphp " + TempHpText(m) + " nonlethal " + NonLethalText(m) + " cond " + Fp(CondText(m)) + " carry " + Fp(CarryText(m))
                + " weary " + Fp(WearyText(m)) + " | " + ClassText(m) + " | " + StatsText(m) + " | cond " + CondText(m) + " | carry " + CarryText(m);
        }
    }
}

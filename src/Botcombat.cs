using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Game-free rules of the test bot's "botcombat" part (issue #354 section E; the game part is
    /// src/Game/GameBridge.BotCombat.cs): the scenarios for the opt-in host decisions (prone, confusion, pits, mirror
    /// images, stealth) bring their own enemy and spell from the early save, named by blueprint guid, never by a
    /// guessed name.
    ///
    /// Blueprint guids the scenarios use. The cloud machine has only the game's libraries, not its blueprint data, so
    /// none of these was read from the game itself; each is one that two other Kingmaker mods load by that guid with a
    /// strict lookup (library.Get / a lookup that throws when missing) and name in a comment or constant:
    /// Call of the Wild (CotW) and a gunslinger mod. A run in the game prints the blueprint's name next to it.
    /// </summary>
    public static class Botcombat
    {
        /// <summary>Feature "tripping bite" (CotW Wildshape.cs; the gunslinger mod puts it into BlueprintUnit.AddFacts as "printed trip on the bite").</summary>
        public const string TrippingBite = "f957b4444b6fb404e84ae2a5765797bb";
        /// <summary>Unit "dire wolf" (CotW Wildshape.cs library.Get&lt;BlueprintUnit&gt;; its polymorph form gives the tripping bite).</summary>
        public const string DireWolf = "87b83e0e06432a44eb50fb03c71bc8f5";
        /// <summary>Spell Mirror Image (BlueprintAbility; CotW, many spell lists, "//mirror image").</summary>
        public const string MirrorImage = "3e4ab69ada402d145a5e0ad3ad4b8564";
        /// <summary>Spell Create Pit (BlueprintAbility; CotW FixFlying.cs "//create pit").</summary>
        public const string CreatePit = "29ccc62632178d344ad0be0865fd3113";
        /// <summary>Spell Web (BlueprintAbility; CotW Rebalance.cs library.Get "var web", spell lists "//web"). Grease is
        /// 95851f6e85fe87d4190675db0419d112 (CotW "grease_spell"). Neither read from the game's own data.</summary>
        public const string Web = "134cb6d492269aa4f8662700ef57449f";
        /// <summary>Spell Confusion (BlueprintAbility; CotW, many spell lists, "//confusion").</summary>
        public const string Confusion = "cf6c901fb7acc904e85c63b342e9c949";
        /// <summary>The confusion buff (BlueprintBuff; CotW confusion_buff, the gunslinger mod's "ConfusionSpell" exclusion).</summary>
        public const string ConfusionBuff = "886c7407dc629dc499b9f1465ff382df";

        /// <summary>32 hex digits: a blueprint guid as the game writes it.</summary>
        public static bool IsGuid(string word)
        {
            if (word == null || word.Length != 32) return false;
            foreach (char c in word) if (!Uri.IsHexDigit(c)) return false;
            return true;
        }

        /// <summary>One unit blueprint offered to spawn-fact.</summary>
        public sealed class Unit
        {
            public string Name, Guid;
            public int CR;
            /// <summary>Null: nothing known against it as a test unit; else why (Spawnwatch.Unsuitable).</summary>
            public string Poor;
        }

        /// <summary>
        /// The unit blueprint spawn-fact takes among those that carry the fact (already filtered by the game part):
        /// suitable ones first (Poor == null), then those whose name contains <paramref name="prefer"/> (case
        /// ignored; "" prefers none), then the lowest CR, then by ordinal name and guid: the same on every run and
        /// copy. -1 when there is none.
        /// </summary>
        public static int Choose(IList<Unit> units, string prefer)
        {
            int best = -1;
            for (int i = 0; i < units.Count; i++)
            {
                Unit u = units[i];
                if (u == null || u.Name == null || u.Guid == null) continue;
                if (best < 0 || Compare(u, units[best], prefer ?? "") < 0) best = i;
            }
            return best;
        }

        static int Compare(Unit a, Unit b, string prefer)
        {
            int c = (a.Poor == null ? 0 : 1).CompareTo(b.Poor == null ? 0 : 1);
            if (c != 0) return c;
            if (prefer != "")
            {
                c = (Has(a.Name, prefer) ? 0 : 1).CompareTo(Has(b.Name, prefer) ? 0 : 1);
                if (c != 0) return c;
            }
            c = a.CR.CompareTo(b.CR);
            if (c != 0) return c;
            c = string.CompareOrdinal(a.Name, b.Name);
            return c != 0 ? c : string.CompareOrdinal(a.Guid, b.Guid);
        }

        static bool Has(string name, string part) { return name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0; }

        /// <summary>How ability-use aims: at the unit itself ("unit"), at the ground where it stands ("point"), or not at all (null).</summary>
        public static string Aim(bool self, bool enemy, bool canSelf, bool canEnemies, bool canFriends, bool canPoint)
        {
            bool unitOk = self ? canSelf : enemy ? canEnemies : canFriends;
            if (unitOk) return "unit";
            if (canPoint) return "point";
            return null;
        }

        /// <summary>A count check: "at least n" (n = 0 means "none at all").</summary>
        public static bool CountOk(int have, int want)
        {
            return want == 0 ? have == 0 : have >= want;
        }
    }
}

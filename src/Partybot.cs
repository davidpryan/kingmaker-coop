using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #354 section A (test bot only): which companion the bot's "recruit" shortcut takes, and the texts of the
    /// party and level lines it prints. Game-free, so the choice can be tested without the game; the game part is
    /// src/Game/GameBridge.BotParty.cs, which fills in one <see cref="Candidate"/> per companion it can see.
    /// </summary>
    public static class Partybot
    {
        /// <summary>Kinds a "recruit" line can ask for. "any": any companion; the others look at the spellbooks.</summary>
        public static readonly string[] Kinds = { "any", "prepared", "spontaneous", "scribe" };

        /// <summary>Where a companion is now: in the party, in the reserve (remote), lost (ex-companion) or not made yet.</summary>
        public const string InParty = "party", InReserve = "reserve", Lost = "lost", NotMade = "none";

        /// <summary>One companion the game part can see: from the companion stories, the party, the reserve or the lost list.</summary>
        public sealed class Candidate
        {
            public string Name = "";        // the character's name as the party shows it
            public string Blueprint = "";   // the unit blueprint's name
            public bool Prepared;           // a spellbook that prepares spells (wizard, cleric, druid, magus, ...)
            public bool Spontaneous;        // a spellbook that casts without preparing (bard, sorcerer, ...)
            public bool Scribe;             // a spellbook that copies scrolls (wizard, magus, ...)
            public string Where = NotMade;
            public bool Main;               // the main character: never recruited or dismissed

            public override string ToString()
            {
                var books = new List<string>();
                if (Prepared) books.Add("prepared");
                if (Spontaneous) books.Add("spontaneous");
                if (Scribe) books.Add("scribe");
                return Name + "/" + Blueprint + " " + Where + (books.Count > 0 ? " " + string.Join("+", books.ToArray()) : " no-spells") + (Main ? " main" : "");
            }
        }

        /// <summary>Null when the word is one of <see cref="Kinds"/>, otherwise why not.</summary>
        public static string KindWhy(string kind)
        {
            return Kinds.Contains(kind) ? null : "kind '" + kind + "' is not one of " + string.Join(", ", Kinds);
        }

        public static bool Fits(Candidate c, string kind)
        {
            if (c == null || c.Main) return false;
            switch (kind)
            {
                case "any": return true;
                case "prepared": return c.Prepared;
                case "spontaneous": return c.Spontaneous;
                case "scribe": return c.Scribe;
                default: return false;
            }
        }

        static bool Named(Candidate c, string word, bool exact)
        {
            if (word == "any") return true;
            Func<string, bool> like = s => !string.IsNullOrEmpty(s) && (exact ? string.Equals(s, word, StringComparison.OrdinalIgnoreCase) : s.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0);
            return like(c.Name) || like(c.Blueprint);
        }

        /// <summary>
        /// The companion "recruit &lt;names&gt; [kind]" takes: the alternatives (separated by '|') are tried in order; for
        /// each, an exact name (character or blueprint) first, then a name that contains it. A companion already in the
        /// party counts first (nothing to do), then one in the reserve, the lost list, and one not made yet. Only
        /// candidates that fit <paramref name="kind"/> count. Returns the index into <paramref name="list"/>, or -1 and why.
        /// The scenario's "pick" line names the same alternatives in the same order, so both land on the same character.
        /// </summary>
        public static int Choose(IList<Candidate> list, string wanted, string kind, out string why)
        {
            why = KindWhy(kind);
            if (why != null) return -1;
            if (list == null || string.IsNullOrEmpty(wanted)) { why = "no names given"; return -1; }
            var order = new[] { InParty, InReserve, Lost, NotMade };
            foreach (string alt in wanted.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                foreach (bool exact in new[] { true, false })
                    foreach (string where in order)
                        for (int i = 0; i < list.Count; i++)
                            if (list[i] != null && list[i].Where == where && Named(list[i], alt, exact) && Fits(list[i], kind)) return i;
            var near = list.Where(c => c != null && wanted.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Any(a => Named(c, a, false))).Select(c => c.ToString()).Take(6).ToArray();
            why = "no companion like '" + wanted + "' that fits '" + kind + "'" + (near.Length > 0 ? " (named like it: " + string.Join("; ", near) + ")" : " (none named like it among " + list.Count + ")");
            return -1;
        }

        /// <summary>"party a,b,c reserve d,e": the party and the reserve by name, each sorted, for "expect-same party 3".</summary>
        public static string PartyLine(IEnumerable<string> party, IEnumerable<string> reserve)
        {
            Func<IEnumerable<string>, string> join = names =>
            {
                var l = (names ?? Enumerable.Empty<string>()).Where(n => !string.IsNullOrEmpty(n)).Select(n => n.Replace(' ', '_').Replace(',', '_')).ToList();
                l.Sort(StringComparer.Ordinal);
                return l.Count == 0 ? "-" : string.Join(",", l.ToArray());
            };
            return "party " + join(party) + " reserve " + join(reserve);
        }

        /// <summary>"level 3 xp 3000": for "expect-same level 3" after a level-up.</summary>
        public static string LevelLine(int level, int xp)
        {
            return "level " + level.ToString(System.Globalization.CultureInfo.InvariantCulture) + " xp " + xp.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// #312 trace: one line about a mercenary's cost on this copy: what Player.GetCustomCompanionCost() asks
        /// (its IL reads BlueprintRoot.CustomCompanionBaseCost and Player.PartyLevel twice) against the party's money.
        /// </summary>
        public static string MercenaryLine(long cost, long money, int partyCount, string blueprint)
        {
            return "mercenary cost " + cost + " of " + money + " gold (" + (money >= cost ? "enough" : "not enough") + "), party " + partyCount
                + " of 6" + (partyCount >= 6 ? " (full: a new one goes to the reserve or opens the party screen)" : "") + ", blueprint " + (string.IsNullOrEmpty(blueprint) ? "(none)" : blueprint);
        }
    }
}

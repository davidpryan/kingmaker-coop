using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The timeline-history lookup of src/Game/GameBridge.Kingdomdeep.cs belongs to the switch "kingdomdeep" (see OwnerPart).</summary>
        static readonly OwnerPart KingdomdeepOwners = new OwnerPart(FeatureSwitches.KingdomDeep, "src/Kingdomdeep.cs").Files("GameBridge.Kingdomdeep.cs");
    }

    /// <summary>
    /// The whole kingdom compared across copies (switch "kingdomdeep", thread "kingdom across copies", 2026-12-08), free
    /// of game types. The game parts are src/Game/GameBridge.Kingdomdeep.cs (the state, the fingerprint part) and
    /// src/Game/GameBridge.BotKingdomFull.cs (the bot words).
    ///
    /// Why: a joined copy does not run the kingdom's day; when only plain values differ (turn, build points, unrest,
    /// name) it copies them in place (KingdomPatch) and loads no save. The story.kingdom fingerprint never held the
    /// state a kingdom day changes on the host besides those: kingdom buffs that run out (the day's own
    /// RemoveFact when EndsOnDay is reached, read in UpdateTimelineOneDay's IL), the event decks (RollRandomEvents),
    /// the timeline's history (StoreTimelineHistory), the event history (story conditions read it: HasEventTriggered,
    /// KingdomProjectIsDone, BlueprintAreaPreset), artisans (their tiers, production days and gifts, Artisan.Update),
    /// the kingdom's alignment, the advisors on offer and free buildings. So after a patched day a joined copy kept
    /// an expired buff, an old deck and a shorter history until the host's next save, and nothing showed it.
    ///
    /// With the switch on, those lists go into the fingerprint as one more part, "deep", that the in-place patch never
    /// copies: a difference there brings the host's save, as an event's start or end already does. The lists change at
    /// the same moments as the parts already compared (an event starts or ends, a buff ends on its day, the month's deck
    /// is drawn), so few new loads come of it. Volatile UI flags (an entry's IsShow, IsUserClick) are left out.
    ///
    /// The bot word "kingdom-full" reports every part (the fingerprint's and the rest: stats, seats, tasks, unrest log,
    /// resources) as one word each, "&lt;count&gt;#&lt;hash&gt;", so "expect-same &lt;part&gt;" compares one part on
    /// every copy of a table, and "kingdom-full &lt;part&gt;" lists that part's entries to see what differs.
    /// </summary>
    public static class Kingdomdeep
    {
        /// <summary>The fingerprint's part name. Not in KingdomPatch.PlainParts: a difference loads the host's save.</summary>
        public const string PartName = "deep";

        /// <summary>The parts behind "deep", in this order. Each is a list of entries made by the game part.</summary>
        public static readonly string[] DeepParts = { "buffs", "history", "decks", "timeline", "artisans", "align", "npcs", "free" };

        /// <summary>Every part "kingdom-full" reports, in its order (the deep ones are among them).</summary>
        public static readonly string[] AllParts =
        {
            "day", "econ", "stats", "seats", "events", "tasks", "finished", "regions", "resources", "unrestlog",
            "buffs", "history", "decks", "timeline", "artisans", "align", "npcs", "free",
        };

        /// <summary>Parts whose order is part of the state (a deck is drawn from its front; a history is in time order).</summary>
        static readonly string[] Ordered = { "decks", "timeline", "history", "unrestlog" };

        public static bool IsOrdered(string part) { return Array.IndexOf(Ordered, part) >= 0; }

        /// <summary>FNV-1a over the entries (sorted first unless the part keeps its order), 8 hex digits.</summary>
        public static string Hash(IEnumerable<string> entries, bool ordered)
        {
            var list = (entries ?? new string[0]).Select(e => e ?? "").ToList();
            if (!ordered) list.Sort(StringComparer.Ordinal);
            unchecked
            {
                uint h = 2166136261;
                foreach (string e in list) { foreach (char c in e) { h ^= c; h *= 16777619; } h ^= 31; h *= 16777619; }
                return h.ToString("x8", CultureInfo.InvariantCulture);
            }
        }

        /// <summary>One part as one word: "&lt;count&gt;#&lt;hash&gt;".</summary>
        public static string Token(string part, IList<string> entries)
        {
            int n = entries == null ? 0 : entries.Count;
            return n.ToString(CultureInfo.InvariantCulture) + "#" + Hash(entries, IsOrdered(part));
        }

        /// <summary>
        /// The fingerprint's "deep" value: a hash over the deep parts' tokens. A part the game part could not read is
        /// given as null and counts as "?" (the same on every copy of one build, so it never loads a save by itself).
        /// </summary>
        public static string Print(IDictionary<string, IList<string>> parts)
        {
            var tokens = new List<string>();
            foreach (string p in DeepParts)
            {
                IList<string> e;
                tokens.Add(p + ":" + (parts != null && parts.TryGetValue(p, out e) && e != null ? Token(p, e) : "?"));
            }
            return Hash(tokens, true);
        }

        /// <summary>
        /// The bot line: "kfull &lt;hash of all&gt; day &lt;tok&gt; econ &lt;tok&gt; ...". A part missing from
        /// <paramref name="parts"/> reads "?".
        /// </summary>
        public static string Line(IDictionary<string, IList<string>> parts)
        {
            var words = new List<string>();
            var all = new List<string>();
            foreach (string p in AllParts)
            {
                IList<string> e;
                string tok = parts != null && parts.TryGetValue(p, out e) && e != null ? Token(p, e) : "?";
                words.Add(p + " " + tok);
                all.Add(p + ":" + tok);
            }
            return "kfull " + Hash(all, true) + " " + string.Join(" ", words.ToArray());
        }

        /// <summary>The parts whose words differ between two bot lines (in AllParts order); an empty list when none.</summary>
        public static List<string> Differing(string lineA, string lineB)
        {
            var d = new List<string>();
            foreach (string p in AllParts)
                if (TestBot.WordsAfter(lineA, p, 1) != TestBot.WordsAfter(lineB, p, 1)) d.Add(p);
            return d;
        }

        /// <summary>Part names a "kingdom-full &lt;part&gt;" may ask for; null when the word is none of them.</summary>
        public static string PartFor(string word)
        {
            if (string.IsNullOrEmpty(word)) return null;
            foreach (string p in AllParts) if (string.Equals(p, word, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        /// <summary>
        /// "kingdom-full &lt;part&gt;": the part's entries as one line, at most <paramref name="max"/> shown (sorted unless
        /// ordered), each made one word ("_" for spaces), then "+N more" when cut.
        /// </summary>
        public static string List(string part, IList<string> entries, int max = 40)
        {
            if (entries == null) return part + " ? (not readable on this copy)";
            var list = entries.Select(e => (e ?? "").Replace(' ', '_')).ToList();
            if (!IsOrdered(part)) list.Sort(StringComparer.Ordinal);
            string shown = string.Join(",", list.Take(Math.Max(0, max)).ToArray());
            return part + " " + Token(part, entries) + " " + (list.Count == 0 ? "-" : shown) + (list.Count > max ? " +" + (list.Count - max) + " more" : "");
        }
    }
}

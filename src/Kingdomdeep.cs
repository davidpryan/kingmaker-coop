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
    /// With the switch on, those lists go into the fingerprint. What a plain kingdom day changes is copied in place with
    /// the numbers, so a day still loads no save: buffs that ran out are removed here as the host's day removed them, the
    /// decks are replaced, the timeline history is extended (parts kbuffs, kdecks, ktimeline). The rest (event history,
    /// artisans, alignment, advisors on offer, free buildings: part "deep") changes when an event is resolved or a story
    /// action runs, which the host's save already brings (an event's end changes the events part too); a difference
    /// there that the copy cannot make loads the host's save for that copy only, at most once per ResyncCooldownSeconds
    /// (the host's per-player cooldown). Volatile UI flags (an entry's IsShow, IsUserClick) are left out.
    ///
    /// The bot word "kingdom-full" reports every part (the fingerprint's and the rest: stats, seats, tasks, unrest log,
    /// resources) as one word each, "&lt;count&gt;#&lt;hash&gt;", so "expect-same &lt;part&gt;" compares one part on
    /// every copy of a table, and "kingdom-full &lt;part&gt;" lists that part's entries to see what differs.
    /// </summary>
    public static class Kingdomdeep
    {
        /// <summary>The fingerprint's part for the lists only the host's save repairs. Not in KingdomPatch.PlainParts.</summary>
        public const string PartName = "deep";

        /// <summary>
        /// Parts the in-place correction copies from the host's detail (src/Game/GameBridge.Kingdom.cs) instead of loading
        /// a save, each with its own fingerprint part: buffs (only buffs that ran out on the host's day are removed here,
        /// as the day does), decks (plain lists of event and deck blueprints, replaced), timeline (an append-only list of
        /// plain entries, extended). These are what a plain kingdom day changes, so a day still needs no save.
        /// PR 749 game run (2026-12-08): the day, the build-point figures, the stats and the unrest log were copied by
        /// the in-place correction but were not in the fingerprint, so a change of only those (a stat set on the host,
        /// a day's BPPerTurn) never started one: kingdom-full showed "stats" and "econ" differing on every joined copy
        /// for the rest of the run. Now they are parts kday, kecon, kstats, kunrestlog: the correction copies the
        /// numbers and replaces the unrest log (plain records the kingdom screen lists; the setter adds none).
        /// </summary>
        public static readonly string[] CopiedParts = { "buffs", "decks", "timeline", "day", "econ", "stats", "unrestlog" };

        /// <summary>The fingerprint part name of a copied part ("kbuffs", ...).</summary>
        public static string PrintName(string part) { return "k" + part; }

        /// <summary>True for the fingerprint parts KingdomPatch may leave to the in-place copy (kbuffs, kdecks, ktimeline, kday, kecon, kstats, kunrestlog).</summary>
        public static bool IsCopiedPrintPart(string printPart)
        {
            foreach (string p in CopiedParts) if (PrintName(p) == printPart) return true;
            return false;
        }

        /// <summary>
        /// One artisan in the "artisans" part. Third review pass: the host's daily Artisan.Update moves the production
        /// fields (when the current item started and ends, how many are made, the turns without a masterpiece) and a
        /// joined copy runs no kingdom day, so in the compared print they made every production cycle ask each joined
        /// copy for a save. Only what story actions change is compared; <paramref name="full"/> (the bot's kingdom-full)
        /// shows the production fields too.
        /// </summary>
        public static string ArtisanLine(string name, string region, bool building, string tiers, bool masterpieceUnlocked, bool masterpieceMade,
            int turnsWithoutMasterpiece, int startedOn, int endsOn, int made, bool full)
        {
            var inv = CultureInfo.InvariantCulture;
            string line = name + "@" + region + ":" + (building ? "b" : "-") + ":t" + tiers + ":" + (masterpieceUnlocked ? "m" : "-") + (masterpieceMade ? "M" : "-");
            if (full) line += turnsWithoutMasterpiece.ToString(inv) + ":p" + startedOn.ToString(inv) + "-" + endsOn.ToString(inv) + ":n" + made.ToString(inv);
            return line;
        }

        /// <summary>The parts behind "deep" (only the host's save repairs them: events' results, artisans' actions).</summary>
        public static readonly string[] DeepParts = { "history", "artisans", "align", "npcs", "free" };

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
        /// The fingerprint's parts from these lists: "kbuffs=&lt;tok&gt;", "kdecks=...", "ktimeline=...", then
        /// "deep=&lt;hash over the deep parts&gt;". A part the game part could not read is given as null and counts as
        /// "?" (the same on every copy of one build, so it never loads a save by itself).
        /// </summary>
        public static List<string> PrintParts(IDictionary<string, IList<string>> parts)
        {
            var r = new List<string>();
            foreach (string p in CopiedParts) r.Add(PrintName(p) + "=" + TokenOrUnknown(parts, p));
            var tokens = new List<string>();
            foreach (string p in DeepParts) tokens.Add(p + ":" + TokenOrUnknown(parts, p));
            r.Add(PartName + "=" + Hash(tokens, true));
            return r;
        }

        static string TokenOrUnknown(IDictionary<string, IList<string>> parts, string p)
        {
            IList<string> e;
            return parts != null && parts.TryGetValue(p, out e) && e != null ? Token(p, e) : "?";
        }

        /// <summary>
        /// Buffs: the places in <paramref name="here"/> to remove (highest first) so it equals <paramref name="host"/>,
        /// or null when that is not only buffs that ran out by the host's kingdom day. Entries are
        /// "&lt;buff&gt;@&lt;region&gt;:&lt;ends on day&gt;" (-1: never ends), in the collection's order.
        /// </summary>
        public static List<int> BuffRemovals(IList<string> here, IList<string> host, int hostDay)
        {
            List<int> rm = KingdomPatch.RemovalsToMatch(here, host);
            if (rm == null) return null;
            foreach (int i in rm)
            {
                string e = here[i] ?? "";
                int cut = e.LastIndexOf(':');
                int ends;
                if (cut < 0 || !int.TryParse(e.Substring(cut + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out ends) || ends < 0 || ends > hostDay) return null;
            }
            return rm;
        }

        /// <summary>Timeline history: the host's entries to add at the end here, or null when here is not the start of the host's list.</summary>
        public static List<string> Appended(IList<string> here, IList<string> host)
        {
            if (here == null || host == null || here.Count > host.Count) return null;
            for (int i = 0; i < here.Count; i++) if (here[i] != host[i]) return null;
            var add = new List<string>();
            for (int i = here.Count; i < host.Count; i++) add.Add(host[i]);
            return add;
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

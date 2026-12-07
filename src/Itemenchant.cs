using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #546 (switch "itemenchant"), free of game types. The item-state sync (switch "itemstate") copied charges,
    /// identified and non-removable from the host to a joined copy but only listed enchantments that are not the
    /// blueprint's own (digest key info.items.enchants), so an item could stay enchanted on the host only. The
    /// enchantments now travel as one more part of the item's state text, "en=guid+guid" (guids sorted, so equal
    /// sets give equal text and the existing group matching needs no change). This file is the rule: the format, and
    /// what a joined copy has to add. Removal is only reported: an enchantment the host lacks may belong to a buff on
    /// this copy, which the buff sync owns.
    /// </summary>
    public static class Itemenchant
    {
        /// <summary>The part's prefix inside a state text ("c=1;id=1;en=a+b").</summary>
        public const string Prefix = "en=";
        /// <summary>At most this many enchantments of one item are listed or added (a cap against a runaway list).</summary>
        public const int MaxPerItem = 8;

        /// <summary>A guid is safe to put in a state text: hex digits and dashes only, so it can never break the ';' '+' '/' '|' separators.</summary>
        public static bool IsGuid(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 64) return false;
            foreach (char c in s) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F') || c == '-')) return false;
            return true;
        }

        /// <summary>The state part for these enchantment guids: "" for none, else "en=a+b" (sorted, unsafe guids left out, capped).</summary>
        public static string Part(IEnumerable<string> guids)
        {
            if (guids == null) return "";
            var list = guids.Where(IsGuid).OrderBy(g => g, StringComparer.Ordinal).Take(MaxPerItem).ToList();
            return list.Count == 0 ? "" : Prefix + string.Join("+", list.ToArray());
        }

        /// <summary>The state text with the enchantment part added (or the state itself when there is none).</summary>
        public static string Append(string state, IEnumerable<string> guids)
        {
            string part = Part(guids);
            if (part == "") return state ?? "";
            return string.IsNullOrEmpty(state) ? part : state + ";" + part;
        }

        /// <summary>The enchantment guids a state text carries (empty when it has no "en=" part).</summary>
        public static List<string> Parse(string state)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(state)) return result;
            foreach (string part in state.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                if (part.StartsWith(Prefix, StringComparison.Ordinal))
                    foreach (string g in part.Substring(Prefix.Length).Split(new[] { '+' }, StringSplitOptions.RemoveEmptyEntries))
                        if (IsGuid(g) && result.Count < MaxPerItem) result.Add(g);
            result.Sort(StringComparer.Ordinal);
            return result;
        }

        /// <summary>The state text without its enchantment part.</summary>
        public static string Strip(string state)
        {
            if (string.IsNullOrEmpty(state)) return "";
            return string.Join(";", state.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Where(p => !p.StartsWith(Prefix, StringComparison.Ordinal)).ToArray());
        }

        /// <summary>
        /// What this copy has to do to match the host's enchantments of one item (multisets of guids): <paramref name="add"/>
        /// the host has and this copy lacks, <paramref name="extra"/> this copy has and the host lacks (reported, never removed).
        /// </summary>
        public static void Plan(IEnumerable<string> have, IEnumerable<string> want, out List<string> add, out List<string> extra)
        {
            var left = (have ?? new string[0]).ToList();
            add = new List<string>();
            foreach (string g in (want ?? new string[0]).OrderBy(x => x, StringComparer.Ordinal))
            {
                int i = left.IndexOf(g);
                if (i >= 0) left.RemoveAt(i); else add.Add(g);
            }
            extra = left.OrderBy(x => x, StringComparer.Ordinal).ToList();
        }

        /// <summary>The log line for a copy that matched one item (one line per item and kind).</summary>
        public static string Say(string itemName, IList<string> added, IList<string> extra, IList<string> failed)
        {
            var bits = new List<string>();
            if (added.Count > 0) bits.Add(added.Count + " enchantment(s) added");
            if (failed.Count > 0) bits.Add(failed.Count + " could not be added");
            if (extra.Count > 0) bits.Add(extra.Count + " not on the host (left, may be a buff's)");
            return "Co-op: " + itemName + " matched to the host's enchantments (#546): " + string.Join(", ", bits.ToArray());
        }
    }
}

using System;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "itemuse" (issue #146): a joined player's "use" in the inventory window is carried out by the host. This
    /// is the game-free part: what the host answers when it does not use the item, and what a joined copy says when
    /// the click was for another player's character. Wording and decisions only.
    /// </summary>
    public static class ItemUseAnswers
    {
        /// <summary>The "kind" detail of the host's refusal.</summary>
        public const string Kind = "item use";
        /// <summary>Longest item or character name put into a line (a name comes from the other copy).</summary>
        public const int MaxName = 60;

        /// <summary>A name from the other copy, made safe for one line: trimmed, no line breaks, capped; "" when unusable.</summary>
        public static string Clean(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            var sb = new System.Text.StringBuilder(Math.Min(name.Length, MaxName));
            foreach (char c in name)
            {
                if (sb.Length >= MaxName) break;
                sb.Append(char.IsControl(c) ? ' ' : c);
            }
            return sb.ToString().Trim();
        }

        static string Item(string itemName) { string n = Clean(itemName); return n == "" ? "that item" : n; }
        static string Unit(string unitName) { string n = Clean(unitName); return n == "" ? "that character" : n; }

        /// <summary>
        /// Host: the reason for the asking player, or null when the item was used. The checks are in the host's order:
        /// the user is known, is the asker's, a usable copy exists (never in combat), the game used it.
        /// </summary>
        public static string HostRefusal(bool userKnown, bool userIsAskers, string userName, string ownerName, bool itemFound, bool hostInCombat, bool gameUsedIt, string itemName)
        {
            if (!userKnown) return "the host's game does not know that character: " + Item(itemName) + " was not used";
#if COOP_MUT
            if (!Mut.On("itemuse_owner_skipped"))
#endif
            if (!userIsAskers)
            {
                string owner = Clean(ownerName);
                return Unit(userName) + " is not your character: ask " + (owner == "" ? "its player" : owner) + " to use " + Item(itemName);
            }
            if (!itemFound)
                return hostInCombat ? "the host's party is in combat: " + Item(itemName) + " cannot be used from the inventory window now (use the belt)"
                    : "the host's party has no usable " + Item(itemName) + " left";
            if (!gameUsedIt) return "the host's game refused to use " + Item(itemName) + " now";
            return null;
        }

        /// <summary>Joined copy: the click was for a character of another player (nothing is sent).</summary>
        public static string NotYoursLine(string userName, string ownerName)
        {
            string owner = Clean(ownerName);
            return Unit(userName) + " is " + (owner == "" ? "another player" : owner) + "'s character: only they can use an item for them (it stays in the shared inventory)";
        }

        /// <summary>The key of the local line: one per character, so a click for another one is explained too.</summary>
        public static string NotYoursKey(string unitId) { return "itemuse-" + (unitId ?? ""); }
    }
}

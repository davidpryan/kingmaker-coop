using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "gearowner" (issue #147): a character's equipment is its owner's; every other copy puts back what the
    /// owner reported, once a second. This is the game-free part: telling "this copy undoes a change made here" from
    /// "this copy applies the owner's change", how often that is said per character, and the wording. Display only.
    /// </summary>
    public sealed class GearOwner
    {
        /// <summary>The same character is explained again after this long (repeated tries do not spam).</summary>
        public const double Seconds = 20;
        /// <summary>The game layer shows the line only when the player used the mouse at most this long before.</summary>
        public const double InputSeconds = 2.5;
        /// <summary>The game layer drops a line it could not show (screen busy) after this long.</summary>
        public const double HoldSeconds = 4;

        // What the owner wanted the last time this copy's character matched it: a difference from THAT list was made here.
        readonly Dictionary<string, string> _settled = new Dictionary<string, string>();
        readonly Dictionary<string, double> _saidAt = new Dictionary<string, double>();

        /// <summary>Changes made on this copy to another player's character that were put back.</summary>
        public int Undone { get; private set; }

        static string Key(IList<string> slots) { return string.Join("|", new List<string>(slots).ToArray()); }

        /// <summary>
        /// Before the owner's list is applied to a character of another player. True when the character had matched
        /// this very list before and differs now: the difference was made on this copy and is about to be undone.
        /// False when the owner's list is new (the owner changed something), when the character never matched it yet
        /// (an item still missing here), or when the slot layouts differ (left to the next save).
        /// </summary>
        public bool Undoes(string unitId, IList<string> wanted, IList<string> here)
        {
            if (string.IsNullOrEmpty(unitId) || wanted == null || here == null || wanted.Count != here.Count) return false;
            string want = Key(wanted);
            if (Key(here) == want) { _settled[unitId] = want; return false; }
            string settled;
#if COOP_MUT
            if (Mut.On("gearowner_new_list_undone") && _settled.ContainsKey(unitId)) { Undone++; return true; }
#endif
            if (!_settled.TryGetValue(unitId, out settled) || settled != want) return false;
            Undone++;
            return true;
        }

        /// <summary>True when a line for this character is due at <paramref name="now"/> (at most one in Seconds).</summary>
        public bool Due(string unitId, double now)
        {
            double at;
#if COOP_MUT
            if (!Mut.On("gearowner_due_always"))
#endif
            if (_saidAt.TryGetValue(unitId ?? "", out at) && now - at < Seconds) return false;
            _saidAt[unitId ?? ""] = now;
            return true;
        }

        /// <summary>A new session, or the character changed hands: nothing is known about it any more.</summary>
        public void Forget(string unitId = null)
        {
            if (unitId == null) { _settled.Clear(); _saidAt.Clear(); }
            else _settled.Remove(unitId);
        }

        /// <summary>The line for the screen.</summary>
        public static string Line(string unitName, string ownerName)
        {
            string who = string.IsNullOrEmpty(unitName) ? "That character" : unitName;
            string owner = string.IsNullOrEmpty(ownerName) ? "another player" : ownerName;
            return who + " is " + owner + "'s character: only they can change its equipment (the item is back in the shared inventory for them to put on)";
        }

        /// <summary>Game layer: was the difference the player's own doing (a mouse button released shortly before)?</summary>
        public static bool PlayerDidIt(double now, double inputAt) { return now - inputAt <= InputSeconds && now >= inputAt; }
    }
}

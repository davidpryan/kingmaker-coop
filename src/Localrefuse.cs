using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "localrefuse" (issue #38): refusals made on a joined player's own copy (own load, party screen, respec,
    /// dismiss, drop, stealth, kingdom, orders for another player's characters, a refused level-up) are shown on
    /// screen. This class is the game-free part: which line is due (one per key per some seconds), one line held
    /// back while the screen's warning line is busy, and the wording for a cancelled order. Display only.
    /// </summary>
    public sealed class LocalRefusals
    {
        /// <summary>The same kind of refusal is shown again after this long (repeated clicks do not spam).</summary>
        public const float DefaultSeconds = 20f;
        /// <summary>An order for one character of another player is explained once in this long.</summary>
        public const float OrderSeconds = 30f;
        /// <summary>A line held back because the screen was busy is dropped when it could not be shown within this.</summary>
        public const float HoldSeconds = 4f;
        /// <summary>What Session.OnLocalCommand puts in LastVerdict for an order for another player's character.</summary>
        public const string BelongsVerdict = "cancelled here: belongs to ";

        readonly Dictionary<string, double> _shownAt = new Dictionary<string, double>();
        string _held = "";
        double _heldAt;
        bool _heldUrgent;

        /// <summary>Lines handed to the screen.</summary>
        public int Shown { get; private set; }
        /// <summary>Lines left out: the same key again too soon, or held too long, or pushed out by a newer held line.</summary>
        public int Skipped { get; private set; }
        /// <summary>The newest line handed to the screen ("" before the first).</summary>
        public string Last { get; private set; }

        public LocalRefusals() { Last = ""; }

        /// <summary>
        /// A refusal happened at <paramref name="now"/> (seconds). Returns the text to show now, or null: the key was
        /// shown less than <paramref name="seconds"/> ago, or the screen is busy and the text is held for Tick.
        /// An urgent line (a loading screen follows) is never pushed out of the hold by a line that is not.
        /// </summary>
        public string Offer(string key, string text, double now, float seconds, bool screenBusy, bool urgent = false)
        {
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(text)) return null;
            double at;
            if (_shownAt.TryGetValue(key, out at) && now - at < seconds) { Skipped++; return null; }
            _shownAt[key] = now;
            if (!screenBusy) { Shown++; Last = text; return text; }
            if (_held != "")
            {
                Skipped++;
                if (_heldUrgent && !urgent && now - _heldAt <= HoldSeconds) return null;   // the held one matters more
            }
            _held = text; _heldAt = now; _heldUrgent = urgent;
            return null;
        }

        /// <summary>Every frame: the held line once the screen is free, or null. A line held too long is dropped.</summary>
        public string Tick(double now, bool screenBusy)
        {
            if (_held == "") return null;
            if (now - _heldAt > HoldSeconds) { _held = ""; Skipped++; return null; }
            if (screenBusy) return null;
            string text = _held;
            _held = "";
            Shown++; Last = text;
            return text;
        }

        /// <summary>A new session: every key may be shown again; the counters stay (they are for the whole run).</summary>
        public void Forget() { _shownAt.Clear(); _held = ""; }

        /// <summary>The other player's name from a "belongs to" verdict, or null when the verdict is another one.</summary>
        public static string OwnerFromVerdict(string verdict)
        {
            if (verdict == null || !verdict.StartsWith(BelongsVerdict, StringComparison.Ordinal)) return null;
            string name = verdict.Substring(BelongsVerdict.Length).Trim();
            return name == "" ? "another player" : name;
        }

        /// <summary>The line for an order this player gave to another player's character, or null for other verdicts.</summary>
        public static string OrderLine(string unitName, string verdict)
        {
            string owner = OwnerFromVerdict(verdict);
            if (owner == null) return null;
            return (string.IsNullOrEmpty(unitName) ? "That character" : unitName) + " is " + owner + "'s character: only they can give orders";
        }

        /// <summary>The line for a level-up the host refused, applied with choices left out, or did not answer.</summary>
        public static string LevelUpLine(string unitName, string why, int skipped, bool noAnswer)
        {
            string who = string.IsNullOrEmpty(unitName) ? "a character" : unitName;
            if (noAnswer) return "the host did not answer " + who + "'s level-up; the host's save will follow";
            if (skipped > 0) return "the host applied " + who + "'s level-up without " + skipped + " of your choices; loading the host's save";
            return "the host could not apply " + who + "'s level-up" + (string.IsNullOrEmpty(why) ? "" : " (" + why + ")") + "; loading the host's save - your choices here are lost";
        }

        /// <summary>The line for a roll this copy leaves to the host ("Lockpicking is rolled on the host; the result follows").</summary>
        public static string RollLine(string roll)
        {
            string what = string.IsNullOrEmpty(roll) ? "This check" : char.ToUpperInvariant(roll[0]) + roll.Substring(1);
            return what + " is rolled on the host; the result follows";
        }
    }
}

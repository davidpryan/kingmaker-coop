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

    /// <summary>
    /// The one short line on screen (the game's warning line) that every part of the mod shares: refusals from the
    /// host, lines about refusals made on this copy, who paused, the host's window notice. Game-free rule (issue #160):
    /// one line every <see cref="GapSeconds"/>, the same text not again within <see cref="RepeatSeconds"/>, and a line
    /// that finds the screen busy waits for it (up to <see cref="HoldSeconds"/>) instead of being lost. Of the lines
    /// waiting, the one that matters most goes first: a host refusal before a line made on this copy.
    /// </summary>
    public sealed class ScreenLines
    {
        public const float GapSeconds = 1.5f, RepeatSeconds = 5f, HoldSeconds = 4f;
        /// <summary>At most this many lines wait; one more pushes out the least important (the oldest of those).</summary>
        public const int MaxHeld = 3;
        /// <summary>Ranks: a line made on this copy, a notice from the host, a refusal from the host, a line before a loading screen.</summary>
        public const int Local = 0, Notice = 1, HostRefusal = 2, Urgent = 3;

        sealed class Held { public string Text; public double At; public int Rank; }
        readonly List<Held> _held = new List<Held>();
        double _shownAt = -100;
        string _shownText = "";

        /// <summary>Lines handed to the screen.</summary>
        public int Shown { get; private set; }
        /// <summary>Lines never shown: a repeat, waited too long, or pushed out by more important ones.</summary>
        public int Dropped { get; private set; }
        /// <summary>Lines waiting for the screen now.</summary>
        public int Waiting { get { return _held.Count; } }

        public bool Busy(double now) { return now - _shownAt < GapSeconds; }

        /// <summary>A line wants the screen at <paramref name="now"/> (seconds). Returns it when it can be shown at once, else null (held for Tick, or a repeat).</summary>
        public string Offer(string text, double now, int rank)
        {
            if (string.IsNullOrEmpty(text)) return null;
            if (text == _shownText && now - _shownAt < RepeatSeconds) { Dropped++; return null; }
            foreach (Held h in _held)
                if (h.Text == text) { if (rank > h.Rank) h.Rank = rank; Dropped++; return null; }
            Expire(now);
            if (Busy(now)) { Dropped++; return null; }   // the rule as it was in FeedbackShow
            if (!Busy(now) && _held.Count == 0) return Show(text, now);
            _held.Add(new Held { Text = text, At = now, Rank = rank });
            if (_held.Count > MaxHeld)
            {
                Held least = _held[0];
                foreach (Held h in _held) if (h.Rank < least.Rank) least = h;   // the first of the lowest rank is the oldest of them
                _held.Remove(least);
                Dropped++;
            }
            return null;
        }

        /// <summary>Every frame: the waiting line that is due now, or null.</summary>
        public string Tick(double now)
        {
            if (_held.Count == 0) return null;
            Expire(now);
            if (_held.Count == 0 || Busy(now)) return null;
            Held best = _held[0];
            foreach (Held h in _held) if (h.Rank > best.Rank) best = h;   // the first of the highest rank is the oldest of them
            _held.Remove(best);
            return Show(best.Text, now);
        }

        /// <summary>A new session: nothing waits any more; the counters stay.</summary>
        public void Forget() { _held.Clear(); }

        string Show(string text, double now) { _shownAt = now; _shownText = text; Shown++; return text; }

        void Expire(double now)
        {
            for (int i = _held.Count - 1; i >= 0; i--)
                if (now - _held[i].At > HoldSeconds) { _held.RemoveAt(i); Dropped++; }
        }
    }
}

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
        readonly Dictionary<string, string> _textOf = new Dictionary<string, string>();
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
            _shownAt[key] = now; _textOf[key] = text;
            if (!screenBusy) { Shown++; Last = text; return text; }
            if (_held != "")
            {
                Skipped++;
#if COOP_MUT
                if (!Mut.On("localrefuse_urgent_replaced"))
#endif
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
        public void Forget() { _shownAt.Clear(); _textOf.Clear(); _held = ""; }

        /// <summary>
        /// Issue #225: a text this class handed out never reached the screen (the shared line queue dropped it). Its
        /// key may be shown again at the next click, and it no longer counts as shown. True when the text was one of these.
        /// </summary>
        public bool NotShown(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            List<string> keys = null;
            foreach (var kv in _textOf) if (kv.Value == text) (keys ?? (keys = new List<string>())).Add(kv.Key);
            if (keys == null) return false;
            foreach (string k in keys) { _textOf.Remove(k); _shownAt.Remove(k); }
            if (Shown > 0) Shown--;
            Skipped++;
            if (Last == text) Last = "";
            return true;
        }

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

        /// <summary>#309, host: why a level-up that player <paramref name="fromPlayer"/> sent for a character owned by
        /// <paramref name="owner"/> is refused, or null when the character is the sender's. Only a character's owner
        /// levels it up; the host's own level-up of another player's character is not checked here (the host decides).</summary>
        public static string LevelUpOwnerWhy(int owner, int fromPlayer, string ownerName)
        {
#if COOP_MUT
            if (Mut.On("levelup_owner_ignored")) return null;
#endif
            if (owner == fromPlayer) return null;
            return "it belongs to " + (string.IsNullOrEmpty(ownerName) ? "another player" : ownerName) + "; only they can level it up";
        }

        /// <summary>#309, a joined player: the host levelled up one of this player's characters itself.</summary>
        public static string HostLevelledLine(string unitName, int level)
        {
            return "the host levelled up " + (string.IsNullOrEmpty(unitName) ? "one of your characters" : unitName) + (level > 0 ? " to level " + level : "") + "; the host's choices are applied here";
        }

        /// <summary>#269: said once when a joined player opens the kingdom screen on their own copy.</summary>
        public const string KingdomViewLine = "view only: this is your copy of the kingdom as of the host's last save; only the host can change it";
        /// <summary>#269: the view-only line is said again after this long at most.</summary>
        public const float KingdomViewSeconds = 120f;

        /// <summary>The line for a roll this copy leaves to the host ("Lockpicking is rolled on the host; the result follows").</summary>
        public static string RollLine(string roll)
        {
            string what = string.IsNullOrEmpty(roll) ? "This check" : char.ToUpperInvariant(roll[0]) + roll.Substring(1);
            return what + " is rolled on the host; the result follows";
        }

        /// <summary>
        /// #308, host: why an order from another player is not run while a cutscene plays on the host, or null to run it.
        /// <paramref name="heldByScene"/>: a cutscene controls that very character (any order is refused, the scene may
        /// wait for its own command to finish). <paramref name="controlsLocked"/>: a cutscene has locked the controls
        /// (Game.CutsceneLock); a player's orders are refused, orders the rules make a unit do (attack of opportunity,
        /// run away, self-harm, do nothing) still run, as the game runs them during the lock.
        /// </summary>
        public static string SceneHoldWhy(string unitName, bool heldByScene, bool controlsLocked, KingmakerCoop.Net.CommandKind kind)
        {
            if (heldByScene) return (string.IsNullOrEmpty(unitName) ? "that character" : unitName) + " is in a scripted scene on the host; try again when it ends";
#if COOP_MUT
            if (Mut.On("scenehold_any_kind") && controlsLocked) return "a scripted scene is playing on the host; try again when it ends";
#endif
            if (controlsLocked && (int)kind < (int)KingmakerCoop.Net.CommandKind.AttackOfOpportunity) return "a scripted scene is playing on the host; try again when it ends";
            return null;
        }

        /// <summary>
        /// Full suite 2026-12-09 (companion-away), host: why an order from another player is not run for a character the
        /// host's rules hold out of anyone's control (a quest scene's hold on PreventDirectControl, the game's "can't be
        /// controlled for now"), or null to run it. UnitCommands.Run does not check the hold, so the host ran the order.
        /// Orders the rules make the unit do (attack of opportunity, run away, self-harm, do nothing) still run.
        /// </summary>
        public static string ControlHoldWhy(string unitName, bool controlHeld, KingmakerCoop.Net.CommandKind kind)
        {
            if (!controlHeld || (int)kind >= (int)KingmakerCoop.Net.CommandKind.AttackOfOpportunity) return null;
            return (string.IsNullOrEmpty(unitName) ? "that character" : unitName) + " cannot be controlled for now on the host (a scene or the story holds them); try again when it ends";
        }
    }

    /// <summary>
    /// The one short line on screen (the game's warning line) that every part of the mod shares: refusals from the
    /// host, lines about refusals made on this copy, who paused, the host's window notice. Game-free rule (issue #160):
    /// one line every <see cref="GapSeconds"/>, the same text not again within <see cref="RepeatSeconds"/>, and a line
    /// that finds the screen busy waits for it instead of being lost. Of the lines waiting, the one that matters most
    /// goes first: a host refusal before a line made on this copy.
    /// Issue #225: a notice or a refusal from the host (rank <see cref="Notice"/> and up) is never dropped for having
    /// waited; a line made on this copy is dropped only when it could not be shown within <see cref="HoldSeconds"/>
    /// of becoming the next in turn, or when too many wait. Every text dropped that way is reported by
    /// <see cref="TakeDropped"/>, so its maker does not count it as shown.
    /// </summary>
    public sealed class ScreenLines
    {
        public const float GapSeconds = 1.5f, RepeatSeconds = 5f, HoldSeconds = 4f;
        /// <summary>At most this many lines wait while one of them was made on this copy; one more pushes out the oldest of those.</summary>
        public const int MaxHeld = 3;
        /// <summary>At most this many notices and host refusals wait (12 s of lines); one more pushes out the oldest least important.</summary>
        public const int MaxImportant = 8;
        /// <summary>Ranks: a line made on this copy, a notice from the host, a refusal from the host, a line before a loading screen.</summary>
        public const int Local = 0, Notice = 1, HostRefusal = 2, Urgent = 3;

        sealed class Held { public string Text; public double At, NextAt; public int Rank; public string Slot; }
        readonly List<Held> _held = new List<Held>();
        readonly List<string> _droppedTexts = new List<string>();
        Held _next;
        double _shownAt = -100;
        string _shownText = "";

        /// <summary>Lines handed to the screen.</summary>
        public int Shown { get; private set; }
        /// <summary>Lines never shown: a repeat, replaced by a newer line of its slot, waited too long, or pushed out by more important ones.</summary>
        public int Dropped { get; private set; }
        /// <summary>Lines waiting for the screen now.</summary>
        public int Waiting { get { return _held.Count; } }

        public bool Busy(double now) { return now - _shownAt < GapSeconds; }

        /// <summary>
        /// A line wants the screen at <paramref name="now"/> (seconds). Returns it when it can be shown at once, else
        /// null (held for Tick, or a repeat). A line with a <paramref name="slot"/> states something that can change
        /// while it waits ("Paused by ..."): a newer line of the same slot takes the waiting one's place in the queue.
        /// </summary>
        public string Offer(string text, double now, int rank, string slot = null)
        {
            if (string.IsNullOrEmpty(text)) return null;
            int place = -1;
            if (!string.IsNullOrEmpty(slot))
                for (int i = 0; i < _held.Count; i++)
                    if (_held[i].Slot == slot)
                    {
                        if (_held[i].Text == text) { if (rank > _held[i].Rank) _held[i].Rank = rank; Dropped++; return null; }
                        if (_held[i].Rank > rank) rank = _held[i].Rank;
                        _held.RemoveAt(i); Dropped++; place = i;   // old news: not reported, the newer line says what is true now
                        break;
                    }
            if (text == _shownText && now - _shownAt < RepeatSeconds) { Dropped++; Renew(now); return null; }
            foreach (Held h in _held)
                if (h.Text == text) { if (rank > h.Rank) h.Rank = rank; Dropped++; Renew(now); return null; }
            Expire(now);
            if (!Busy(now) && _held.Count == 0) return Show(text, now);
            var line = new Held { Text = text, At = now, Rank = rank, Slot = slot };
            if (place >= 0 && place <= _held.Count) _held.Insert(place, line); else _held.Add(line);
            if (_held.Count > MaxHeld)
            {
                Held least = null;
                foreach (Held h in _held) if (h.Rank == Local) { least = h; break; }   // the oldest line made on this copy
                if (least == null && _held.Count > MaxImportant)
                {
                    least = _held[0];
                    foreach (Held h in _held) if (h.Rank < least.Rank) least = h;   // the first of the lowest rank is the oldest of them
                }
                if (least != null) Drop(least);
            }
            Renew(now);
            return null;
        }

        /// <summary>Every frame: the waiting line that is due now, or null.</summary>
        public string Tick(double now)
        {
            if (_held.Count == 0) return null;
            Expire(now);
            if (_held.Count == 0 || Busy(now)) return null;
            Held best = Next();
            _held.Remove(best);
            string text = Show(best.Text, now);
            Renew(now);
            return text;
        }

        /// <summary>
        /// The texts dropped since the last call without having been shown (waited too long, or pushed out), or null.
        /// Not among them: a repeat of a line that is on screen or waiting, and a line replaced by a newer one of its slot.
        /// </summary>
        public List<string> TakeDropped()
        {
            if (_droppedTexts.Count == 0) return null;
            var list = new List<string>(_droppedTexts);
            _droppedTexts.Clear();
            return list;
        }

        /// <summary>A new session: nothing waits any more; the counters stay.</summary>
        public void Forget() { _held.Clear(); _droppedTexts.Clear(); _next = null; }

        string Show(string text, double now) { _shownAt = now; _shownText = text; Shown++; return text; }

        /// <summary>The line that is next in turn: the oldest of the highest rank.</summary>
        Held Next()
        {
            if (_held.Count == 0) return null;
            Held best = _held[0];
            foreach (Held h in _held) if (h.Rank > best.Rank) best = h;
            return best;
        }

        /// <summary>Notes since when the line next in turn has been that.</summary>
        void Renew(double now)
        {
            Held best = Next();
            if (best != _next) { _next = best; if (best != null) best.NextAt = now; }
        }

        void Drop(Held h)
        {
            _held.Remove(h);
            Dropped++;
            if (_droppedTexts.Count < 32) _droppedTexts.Add(h.Text);
        }

        /// <summary>
        /// Only a line made on this copy grows old, and only once it is next in turn (a screen that stayed busy, or no
        /// frame for seconds): its click is old news then. While more important lines go first it keeps its place.
        /// </summary>
        void Expire(double now)
        {
            Renew(now);
            while (_next != null && _next.Rank == Local && now - _next.NextAt > HoldSeconds)
            {
                Drop(_next);
                Renew(now);
            }
        }
    }
}

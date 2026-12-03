using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The fizzle hooks and lookup (src/Game/GameBridge.Fizzle.cs) belong to the switch "fizzlehost".</summary>
        static readonly OwnerPart FizzleOwners = new OwnerPart(FeatureSwitches.FizzleHost, "src/Fizzle.cs")
            .Patches("FizzleCheckPrefix", "FizzleDifficultPrefix").Files("GameBridge.Fizzle.cs");
    }

    /// <summary>
    /// Thread "fizzle" (issue #324 item 3, switch "fizzlehost", opt-in, both copies), free of game types.
    ///
    /// A spell is lost when its caster fails a concentration check while casting: the game's UnitUseAbility makes the
    /// check (MakeConcentrationCheck for damage taken while casting, MakeConcentrationCheckIfCastingIsDifficult when the
    /// caster is grappled, entangled and the like), sets ConcentrationCheckFailed, and on its next tick or at the cast
    /// point (FailIfConcentrationCheckFailed) shows the interrupt effect, ends the order as failed and spends the spell.
    /// Today a joined copy rolls its own check for a difficult cast, and none for damage (its damage rules are skipped),
    /// so a spell the host lost still goes off on player 2's screen, and player 2 is not told.
    ///
    /// With the switch on, the host decides: it sends <see cref="Topic"/> {u, s} for every failed check (u: the caster's
    /// host id, s: the spell's blueprint guid), and puts a concentration line into the joined players' combat log (the
    /// "clog" batch, kind <see cref="Clog.Concentration"/>). A joined copy skips both of its own checks, and sets the
    /// failed mark on the caster's running cast of that spell when the host's message comes, or on the next cast of it
    /// that starts within <see cref="KeepSeconds"/> (the order of a unit the host runs can reach this copy a little after
    /// it started there). A message that finds no such cast is counted as late: the spell went off here, the host's
    /// state (it lost the spell, nothing landed) comes with the corrections as before.
    /// This is one host decision per cast, not a state; it does not use the host-decision channel (#433) because a
    /// joined copy never rolls its own and never waits: no message means the cast went through on the host.
    /// </summary>
    public sealed class Fizzle
    {
        public const string Topic = "cast.fizzle";
        /// <summary>How long a host's message waits for the cast to start here.</summary>
        public const double KeepSeconds = 2;
        /// <summary>Messages waiting at most; the oldest is dropped (and counted late) beyond this.</summary>
        public const int Cap = 32;

        sealed class Entry { public string Unit, Spell; public double At; }
        readonly List<Entry> _waiting = new List<Entry>();

        /// <summary>Joined copy: messages received, marks set, messages that found no cast in time.</summary>
        public int Received, Applied, Late;

        public static Dictionary<string, string> Encode(string unit, string spell)
        {
            return new Dictionary<string, string> { { "u", unit ?? "" }, { "s", spell ?? "" } };
        }

        public static bool Decode(Dictionary<string, string> v, out string unit, out string spell)
        {
            unit = null; spell = null;
            if (v == null || !v.TryGetValue("u", out unit) || !v.TryGetValue("s", out spell)) return false;
            return !string.IsNullOrEmpty(unit) && !string.IsNullOrEmpty(spell);
        }

        /// <summary>Joined copy: whether its own concentration checks are skipped (the host's result is used).</summary>
        public static bool SkipOwnCheck(bool switchOn, bool hostDecidesOutcomes) { return switchOn && hostDecidesOutcomes; }

        /// <summary>Host: whether a failed check is sent (somebody is joined, the switch is on, not in a cutscene's cast).</summary>
        public static bool HostSends(bool switchOn, bool isHost, int players, bool success) { return switchOn && isHost && players > 1 && !success; }

        /// <summary>Joined copy: a host message came. The caller first tries the running cast (<see cref="Applied"/> via
        /// <see cref="NoteApplied"/>); when there is none it keeps the message with this.</summary>
        public void Keep(string unit, string spell, double now)
        {
            Expire(now);
            if (_waiting.Count >= Cap) { _waiting.RemoveAt(0); Late++; }
            _waiting.Add(new Entry { Unit = unit, Spell = spell, At = now });
        }

        /// <summary>Joined copy: one message came and was put on the running cast at once.</summary>
        public void NoteApplied() { Applied++; }

        /// <summary>A waiting message for this caster and spell is used (true) and forgotten; false when there is none.</summary>
        public bool Take(string unit, string spell, double now)
        {
            Expire(now);
            for (int i = 0; i < _waiting.Count; i++)
            {
                if (_waiting[i].Unit != unit || _waiting[i].Spell != spell) continue;
                _waiting.RemoveAt(i);
                Applied++;
                return true;
            }
            return false;
        }

        /// <summary>The casters with a waiting message (the game part looks only at these).</summary>
        public List<string> WaitingUnits(double now)
        {
            Expire(now);
            var list = new List<string>();
            foreach (Entry e in _waiting) if (!list.Contains(e.Unit)) list.Add(e.Unit);
            return list;
        }

        public int Waiting { get { return _waiting.Count; } }

        void Expire(double now)
        {
            for (int i = _waiting.Count - 1; i >= 0; i--)
                if (now - _waiting[i].At > KeepSeconds || now < _waiting[i].At) { _waiting.RemoveAt(i); Late++; }
        }

        public void Clear() { _waiting.Clear(); }

        /// <summary>The bot's and the log's summary.</summary>
        public string Summary(int sent, int skipped)
        {
            var inv = CultureInfo.InvariantCulture;
            return "sent " + sent.ToString(inv) + ", received " + Received.ToString(inv) + ", applied " + Applied.ToString(inv) + ", late " + Late.ToString(inv)
                + ", waiting " + _waiting.Count.ToString(inv) + ", own checks skipped " + skipped.ToString(inv);
        }
    }
}

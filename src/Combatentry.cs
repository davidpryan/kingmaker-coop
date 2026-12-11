using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "combatentry" (switch <see cref="FeatureSwitches.CombatEntry"/>, joined copies only): whether a joined copy
    /// puts a unit into or out of combat to match the host's snapshot. Game-free; the game side is MatchCombat in
    /// src/Game/GameBridge.cs. Row 1 of docs/research/unhooked-drift.md.
    ///
    /// The old rule (still the rule with the switch off): join at once when the host has the unit in combat; leave when the
    /// host has it out on two corrections in a row (one late message must not pull a unit out of a fight).
    ///
    /// The gap [IL, Assembly-CSharp 2.1.7b; guess for its effect]: `UnitCombatJoinController.TickUnit` is not hooked, so a
    /// joined copy starts a fight by its own sight of the enemies. A character this copy's player owns walks here first
    /// and on the host one trip later, so the copy can see the enemy, and start the fight, before the host does; the
    /// host's "in combat" then needs the host's next snapshot and one more trip. Under the old rule, when that takes more
    /// than two corrections (0.25-0.5 s at four snapshots a second), the copy pulls every unit of the fight out again
    /// (LeaveCombat) and the game's next TickUnit puts them back in: the party's fight ends and starts again on this copy,
    /// every half second until the host's "in combat" arrives. [guess] Each of those is a party combat start for the
    /// game (turn-based set-up, surprise round, initiative, auto-pause on combat start).
    ///
    /// The rule: a unit this copy put into combat while the host still had it out ("own start": the host has not had it in
    /// combat since this copy last saw it out) keeps its fight for <c>grace</c> seconds (the caller passes a network
    /// allowance) before the normal two-corrections leave applies. A unit the host had in combat and has now taken out
    /// leaves as before. A fight the host never starts is ended here after the grace, so it cannot last.
    /// </summary>
    public sealed class CombatEntry
    {
        public enum Act { None, Join, Leave }

        /// <summary>The shortest grace; the caller adds the network's share (Session.HostWait).</summary>
        public const double BaseGrace = 1.5;
        /// <summary>The longest grace whatever the network.</summary>
        public const double MaxGrace = 4.0;
        public const int Cap = 2048;

        sealed class Seen
        {
            public bool HostHadIn;       // the host has had this unit in combat since this copy last had it out
            public double OwnSince = double.NaN;   // this copy has it in combat on its own (host out) since then
            public bool OutOnce;         // one correction already said "out" (the old two-in-a-row rule)
        }

        readonly Dictionary<string, Seen> _units = new Dictionary<string, Seen>(StringComparer.Ordinal);

        /// <summary>Own starts kept past one correction (each a flap the old rule would have made).</summary>
        public int Held { get; private set; }
        /// <summary>Own starts ended after the grace (a fight the host did not start in time).</summary>
        public int EndedAfterGrace { get; private set; }

        /// <summary>
        /// One correction of one unit. <paramref name="on"/>: the switch; off is the old rule exactly.
        /// </summary>
        public Act Decide(string unitId, bool hostIn, bool hereIn, double now, double grace, bool on)
        {
            if (string.IsNullOrEmpty(unitId)) return Act.None;
            Seen s;
            if (!_units.TryGetValue(unitId, out s))
            {
                if (_units.Count >= Cap) _units.Clear();
                s = new Seen();
                _units[unitId] = s;
            }

            if (hostIn)
            {
                s.HostHadIn = true; s.OwnSince = double.NaN; s.OutOnce = false;
                return hereIn ? Act.None : Act.Join;
            }
            if (!hereIn)
            {
                s.HostHadIn = false; s.OwnSince = double.NaN; s.OutOnce = false;
                return Act.None;
            }

            // Host out, here in.
            bool own = !s.HostHadIn;
#if COOP_MUT
            if (Mut.On("combatentry_no_grace")) own = false;
#endif
            if (on && own)
            {
                if (double.IsNaN(s.OwnSince)) s.OwnSince = now;
                double g = Math.Max(BaseGrace, Math.Min(MaxGrace, grace));
                if (now - s.OwnSince < g)
                {
                    if (s.OutOnce) Held++;
                    s.OutOnce = true;
                    return Act.None;
                }
                s.OwnSince = double.NaN; s.OutOnce = false;
                EndedAfterGrace++;
                return Act.Leave;
            }
            if (!s.OutOnce) { s.OutOnce = true; return Act.None; }
            s.OutOnce = false; s.HostHadIn = false;
            return Act.Leave;
        }

        /// <summary>A new area or a load: nothing carried over.</summary>
        public void Clear() { _units.Clear(); }
    }
}

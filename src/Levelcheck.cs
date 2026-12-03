using System;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// #430 step 3 (the owner's choice, option c): a joined player's level-up still applies at once on their copy and
    /// the host confirms it. What is new is a check before the level-up window opens on the joined copy: every case the
    /// host would refuse (GameBridge.OnLevelUpAsked) is refused here first, with one line, before any choice is made. A
    /// refused level-up after the confirm costs a whole save (Saveasks counts it as levelup-refused); this makes it rare.
    /// Game-free: the game part fills Facts from this copy's game, the host's state summary and the host's experience
    /// lines (party.xp, #432). An unknown host figure is never a reason to refuse.
    /// </summary>
    public static class Levelcheck
    {
        public sealed class Facts
        {
            public string Name = "";
            public int Owner, LocalId;
            public string OwnerName = "";
            public bool CombatHere, DeadHere;
            public int LevelHere;
            /// <summary>The host's state summary for this character: party.&lt;who&gt;.level and .dead (null: not in it).</summary>
            public string HostLevel, HostDead;
            /// <summary>The host's units.inCombat (-1: unknown).</summary>
            public int HostInCombat = -1;
            /// <summary>The host's experience for this character from party.xp (-1: none heard).</summary>
            public int HostXp = -1;
            /// <summary>Experience the next level needs (the game's XP table at LevelHere + 1; -1: unknown or none).</summary>
            public int XpNeeded = -1;
        }

        /// <summary>Why the host would refuse a level-up of this character now, or null when it would not (as far as known).</summary>
        public static string Why(Facts f)
        {
            if (f == null) return null;
            if (f.Owner != f.LocalId) return LocalRefusals.LevelUpOwnerWhy(f.Owner, f.LocalId, f.OwnerName);
            if (f.CombatHere) return "not during a fight";
#if COOP_MUT
            if (!Mut.On("levelcheck_host_fight_ignored"))
#endif
            if (f.HostInCombat > 0) return "the host is in a fight";
            if (f.DeadHere || string.Equals(f.HostDead, "True", StringComparison.OrdinalIgnoreCase)) return "it is dead" + (f.DeadHere ? "" : " on the host");
            int hostLevel;
#if COOP_MUT
            if (Mut.On("levelcheck_level_ignored")) f.HostLevel = null;
#endif
            if (f.HostLevel != null && int.TryParse(f.HostLevel, NumberStyles.Integer, CultureInfo.InvariantCulture, out hostLevel) && hostLevel != f.LevelHere)
                return "it is level " + hostLevel + " on the host and " + f.LevelHere + " here";
#if COOP_MUT
            if (Mut.On("levelcheck_unknown_xp_refuses") && f.HostXp < 0 && f.XpNeeded > 0) return "no experience heard";
#endif
            if (f.HostXp >= 0 && f.XpNeeded > 0 && f.HostXp < f.XpNeeded)
                return "the host has " + f.HostXp.ToString(CultureInfo.InvariantCulture) + " experience for it; level " + (f.LevelHere + 1) + " needs " + f.XpNeeded.ToString(CultureInfo.InvariantCulture);
            return null;
        }

        /// <summary>The line shown on the joined copy (Localrefuse) when the window is not opened.</summary>
        public static string Line(string name, string why)
        {
            return "you cannot level up " + (string.IsNullOrEmpty(name) ? "this character" : name) + " now: " + why + " (the host would not take it); the window was not opened";
        }
    }
}

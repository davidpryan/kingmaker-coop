using System;
using System.Collections.Generic;
using System.Globalization;
using KingmakerCoop.Net;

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
            /// <summary>Whether the host has this character in combat, from its unit snapshots (1 yes, 0 no, -1: unknown).
            /// Only this character and the party count: a fight elsewhere in the area on the host is no reason.</summary>
            public int HostUnitInCombat = -1;
            /// <summary>Whether the host has any party member in combat, from its unit snapshots (1 yes, 0 no, -1: unknown).</summary>
            public int HostPartyInCombat = -1;
            /// <summary>The host's experience for this character from party.xp (-1: none heard).</summary>
            public int HostXp = -1;
            /// <summary>Experience the next level needs (the game's XP table at LevelHere + 1; -1: unknown or none).</summary>
            public int XpNeeded = -1;
        }

        /// <summary>
        /// Why a respec (the retrain option's whole-character rebuild, CharBuildMode.Respec) of this character is refused on this copy, or null.
        /// Only the owner rule: a respec is a level-up with no level change, so its experience, level and fight checks do not apply, but
        /// a character belongs to one player and only that player rebuilds it.
        /// </summary>
        public static string RespecWhy(Facts f)
        {
            if (f == null) return null;
            if (f.Owner != f.LocalId) return LocalRefusals.LevelUpOwnerWhy(f.Owner, f.LocalId, f.OwnerName);
            return null;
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
            {
                if (f.HostUnitInCombat > 0) return "it is in a fight on the host";
                if (f.HostPartyInCombat > 0) return "the party is in a fight on the host";
            }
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

        /// <summary>
        /// The host's combat state for one character and for the party, from the host's latest unit snapshot (each unit
        /// carries InCombat). unitInCombat: 1/0 when the host listed that unit, else -1. partyInCombat: 1 when any listed
        /// party member is in combat, 0 when the snapshot is known and none is, -1 when there is no snapshot. Units that
        /// are not in the party (enemies, neutrals, a fight elsewhere in the area) never count.
        /// </summary>
        public static void HostCombat(IList<UnitSnapshot> hostUnits, string unitId, ICollection<string> partyIds, out int unitInCombat, out int partyInCombat)
        {
            unitInCombat = -1; partyInCombat = -1;
            if (hostUnits == null) return;
            partyInCombat = 0;
            foreach (UnitSnapshot s in hostUnits)
            {
                if (s == null) continue;
                if (unitId != null && s.UnitId == unitId) unitInCombat = s.InCombat ? 1 : 0;
                if (s.InCombat && ((partyIds != null && partyIds.Contains(s.UnitId)) || (unitId != null && s.UnitId == unitId))) partyInCombat = 1;
            }
        }

        /// <summary>The line shown on the joined copy (Localrefuse) when the window is not opened.</summary>
        public static string Line(string name, string why)
        {
            return "you cannot level up " + (string.IsNullOrEmpty(name) ? "this character" : name) + " now: " + why + " (the host would not take it); the window was not opened";
        }
    }
}

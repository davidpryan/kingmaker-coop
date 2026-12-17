using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The character-list guard (src/Game/GameBridge.Charlistguard.cs) belongs to the switch "charlistguard" (see OwnerPart).</summary>
        static readonly OwnerPart CharlistguardOwners = new OwnerPart(FeatureSwitches.CharListGuard, "src/Charlistguard.cs")
            .Patches("CharlistRebuildPrefix", "CharlistRebuildPostfix", "CharlistAddPrefix", "CharlistLootUpdatePrefix")
            .Files("GameBridge.Charlistguard.cs");
    }

    /// <summary>
    /// Thread "charlistguard" (switch "charlistguard"), free of game types. The game's own NullReferenceException in
    /// Player.UpdateCharacterLists and Player.AddCharacterToLists (soak of 2026-12-17: 28 on the three joined copies, each
    /// about 1.5 s into loading the host's save; no frame of the mod in the stack; also in the 1 h soak of 0.9.6). 2.1.7b IL:
    /// <code>void UpdateCharacterLists()   // private, 188 bytes; run on a read of Party, AllCharacters, ... after an invalidation
    ///   if (m_CharacterListsValid) return;
    ///   m_Party.Clear(); m_ActiveCompanions.Clear(); m_ControllableCharacters.Clear(); m_AllCharacters.Clear();   // initonly
    ///   foreach (UnitReference r in PartyCharacters) AddCharacterToLists(r.Value);   // throws when PartyCharacters is null
    ///   foreach (EntityDataBase e in CrossSceneState.AllEntityData)                   // throws when CrossSceneState is null
    ///     if (e is UnitEntityData u) AddCharacterToLists(u);
    ///   m_CharacterListsValid = true;
    /// void AddCharacterToLists(UnitEntityData unit)   // private, 226 bytes
    ///   if (unit == null) { UberDebug.LogError("Unit is null! (maybe you load old save)"); return; }
    ///   if (m_AllCharacters.Contains(unit)) return;
    ///   if (unit.Descriptor.IsPet) ...                                                  // throws when Descriptor is null</code>
    /// A unit whose descriptor is gone is one a load already took down (the same teardown as "obstacleguard"); a player
    /// whose party list or cross-scene state is missing is one being taken down or not yet made. The game's throw leaves
    /// the lists half built and m_CharacterListsValid false, so the next read builds them again, and cuts short whatever
    /// read them. The guard keeps that outcome without the throw: a unit without a descriptor is left out of the lists and
    /// the lists stay invalid (the next read builds them again, as after the game's throw); a player without its party list
    /// or cross-scene state gets its four lists emptied (the game empties them first, too) and stays invalid. A whole
    /// player with whole units is never touched, so play is not affected.
    /// </summary>
    public static class Charlistguard
    {
        /// <summary>Whether a rebuild is skipped: only when it would run (lists invalid) and the game would throw.</summary>
        public static bool SkipRebuild(bool listsValid, bool hasPartyList, bool hasCrossSceneState)
        {
            bool skip = !listsValid && (!hasPartyList || !hasCrossSceneState);
#if COOP_MUT
            if (Mut.On("charlistguard_skips_whole")) skip = skip || !listsValid;
#endif
            return skip;
        }

        /// <summary>Whether one unit is left out: only a unit that is there but has no descriptor (a null unit the game handles itself).</summary>
        public static bool SkipUnit(bool hasUnit, bool hasDescriptor) { return hasUnit && !hasDescriptor; }

        /// <summary>
        /// Soak 2026-12-17 (load probe, e88d931b): the throw went on inside AddCharacterToLists for units WITH a descriptor.
        /// IL_0033..IL_0052: a pet stands for its master (Descriptor.Master.Value), and the master's IsDetached is read with no
        /// check: a pet whose master is not there (a load took the master down first) throws. The three player lists it reads
        /// (PartyCharacters, ExCompanions, DetachedPartyCharacters) throw too when missing. Such a unit is left out like one
        /// without a descriptor; a whole unit, and a pet whose master is there, never are.
        /// </summary>
        public static bool SkipUnit(bool hasUnit, bool hasDescriptor, bool isPet, bool hasMaster, bool playerListsThere)
        {
            if (!hasUnit) return false;
            if (!hasDescriptor) return true;
            return (isPet && !hasMaster) || !playerListsThere;
        }

        /// <summary>
        /// Whether the loot window's own Update is skipped: only while a load runs. The same soak's other game error,
        /// EncumbranceHelper.GetPartyCarryingCapacity &lt;- LootWindowController.Update, comes from a loot window left open
        /// across a load: its Update (2.1.7b IL) reads the party's carrying capacity and Player.Party (the rebuild above)
        /// every frame while the area's units are being taken down. Nothing the window shows is right during a load, and it
        /// is read again on the first frame after.
        /// </summary>
        public static bool SkipLootUpdate(bool loading) { return loading; }

        /// <summary>Whether the lists must stay invalid after a rebuild that left <paramref name="unitsLeftOut"/> units out.</summary>
        public static bool KeepInvalid(int unitsLeftOut) { return unitsLeftOut > 0; }

        /// <summary>Counts what was skipped; says the first of a session in the log and then once per <see cref="SayEvery"/>.</summary>
        public sealed class Guard
        {
            public const int SayEvery = 100;
            public int Rebuilds, Units;
            /// <summary>Frames of an open loot window's Update skipped while a load ran (counted, never said).</summary>
            public int LootFramesSkipped;
            /// <summary>Units left out by the rebuild running now (the postfix keeps the lists invalid when not zero).</summary>
            public int UnitsThisRebuild;

            int Total { get { return Rebuilds + Units; } }

            /// <summary>A rebuild skipped (no party list or cross-scene state); the line to log or null.</summary>
            public string NoteRebuild(bool hasPartyList, bool hasCrossSceneState, Func<string> caller)
            {
                Rebuilds++;
                return Say(!hasPartyList ? "a player without its party list" : "a player without its cross-scene state", caller);
            }

            /// <summary>A unit left out (no descriptor); the line to log or null.</summary>
            public string NoteUnit(Func<string> caller)
            {
                Units++; UnitsThisRebuild++;
                return Say("a unit without a descriptor", caller);
            }

            string Say(string what, Func<string> caller)
            {
                int n = Total;
                if (n != 1 && n % SayEvery != 0) return null;
                string from = null;
                if (n == 1 && caller != null) { try { from = caller(); } catch (Exception) { from = null; } }
                return Line(Rebuilds, Units, what, from);
            }

            /// <summary>The soak counters (cumulative; the soak report takes the rise).</summary>
            public void Metrics(Dictionary<string, double> m)
            {
                if (m == null) return;
                m["guard.charlists"] = Total;
                m["guard.charlists.rebuilds"] = Rebuilds;
                m["guard.charlists.units"] = Units;
                m["guard.charlists.lootframes"] = LootFramesSkipped;
            }
        }

        /// <summary>
        /// The log line. It names the game's error in words, not as "...Exception": the soak counts every log line with
        /// that word as an exception of the mod (soak 2026-12-17 flagged the obstacle guard's own line that way).
        /// </summary>
        public static string Line(int rebuilds, int units, string what, string caller)
        {
            return "Co-op: charlistguard: the game's party-list rebuild (Player.UpdateCharacterLists) met " + (what ?? "?") + " (rebuilds skipped " + rebuilds
                + ", units left out " + units + "), where the game would throw a null-reference error (it happens while a load takes the old area down or"
                + " makes the new player); the lists are built again on the next read, units in play are not affected"
                + (string.IsNullOrEmpty(caller) ? "" : "; read by " + caller);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;

namespace KingmakerCoop
{
    // Thread "charlistguard" (switch "charlistguard"), the game part; the rule is src/Charlistguard.cs.
    // Read in the IL of 2.1.7b (ikdasm of Assembly-CSharp, 2026-12-17; not yet seen running with this guard):
    // - private void Player.UpdateCharacterLists() (188 bytes): returns when m_CharacterListsValid; clears the initonly lists
    //   m_Party, m_ActiveCompanions, m_ControllableCharacters, m_AllCharacters; AddCharacterToLists for each of
    //   PartyCharacters (public auto-property, List<UnitReference>), then for each UnitEntityData of
    //   CrossSceneState.AllEntityData (public field CrossSceneState); then m_CharacterListsValid = true.
    // - private void Player.AddCharacterToLists(UnitEntityData) (226 bytes): null unit -> UberDebug.LogError and return;
    //   already in m_AllCharacters -> return; then unit.Descriptor.IsPet with no check of Descriptor.
    // - The soak's stacks start "Player.UpdateCharacterLists () <- Player.get_Party ()" and "Player.AddCharacterToLists
    //   <- Player.UpdateCharacterLists"; the full stack of the reader was cut off in the bring-back, so the first skip
    //   names the reader (the managed frames above the hook) in its log line.
    public partial class GameBridge
    {
        internal static readonly Charlistguard.Guard CharlistguardGuard = new Charlistguard.Guard();
        static System.Reflection.FieldInfo _charlistValidField;
        static System.Reflection.FieldInfo[] _charlistLists;
        const System.Reflection.BindingFlags CharlistFlags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;

        static bool CharlistValid(Player p)
        {
            if (_charlistValidField == null) _charlistValidField = typeof(Player).GetField("m_CharacterListsValid", CharlistFlags);
            return _charlistValidField == null || (bool)_charlistValidField.GetValue(p);   // field not found: treat as valid (the guard does nothing)
        }

        static void CharlistInvalidate(Player p)
        {
            if (_charlistValidField != null) _charlistValidField.SetValue(p, false);
        }

        /// <summary>As the game's rebuild does first: the four lists emptied (they are initonly, never null after the constructor).</summary>
        static void CharlistClear(Player p)
        {
            if (_charlistLists == null)
                _charlistLists = new[] { "m_Party", "m_ActiveCompanions", "m_ControllableCharacters", "m_AllCharacters" }
                    .Select(n => typeof(Player).GetField(n, CharlistFlags)).Where(f => f != null).ToArray();
            foreach (var f in _charlistLists)
            {
                var list = f.GetValue(p) as List<UnitEntityData>;
                if (list != null) list.Clear();
            }
        }

        /// <summary>The managed frames that read the lists, innermost first ("Type.Method"), without the hook's own frames.</summary>
        static string CharlistCaller()
        {
            var frames = new System.Diagnostics.StackTrace(false).GetFrames();
            if (frames == null) return null;
            var names = new List<string>();
            foreach (var f in frames)
            {
                var m = f.GetMethod();
                if (m == null || m.DeclaringType == null) continue;
                string type = m.DeclaringType.FullName ?? m.DeclaringType.Name;
                if (type.StartsWith("KingmakerCoop.GameBridge", StringComparison.Ordinal) || type.StartsWith("KingmakerCoop.Main", StringComparison.Ordinal)
                    || type.StartsWith("KingmakerCoop.Charlistguard", StringComparison.Ordinal) || type.StartsWith("System.", StringComparison.Ordinal)) continue;
                names.Add(m.DeclaringType.Name + "." + m.Name);
                if (names.Count == 8) break;
            }
            return names.Count == 0 ? null : string.Join(" <- ", names.ToArray());
        }

        static void CharlistSay(string line)
        {
            if (line == null) return;
            GameBridge bridge = Main.Bridge;
            if (bridge != null) bridge.Log(line);
        }

        /// <summary>Hook, before Player.UpdateCharacterLists: false (skip) only when the rebuild would throw on a missing party list or cross-scene state.</summary>
        public static bool CharlistRebuildBefore(Player player)
        {
            CharlistguardGuard.UnitsThisRebuild = 0;
            if (player == null || !FeatureSwitches.On(FeatureSwitches.CharListGuard)) return true;
            bool valid = CharlistValid(player);
            if (valid) return true;
            bool party = player.PartyCharacters != null, cross = player.CrossSceneState != null;
            if (!Charlistguard.SkipRebuild(valid, party, cross)) return true;
            CharlistClear(player);   // m_CharacterListsValid stays false: the next read builds them again
            CharlistSay(CharlistguardGuard.NoteRebuild(party, cross, CharlistCaller));
            return false;
        }

        /// <summary>Hook, after Player.UpdateCharacterLists: the lists stay invalid when a unit was left out (as after the game's throw).</summary>
        public static void CharlistRebuildAfter(Player player)
        {
            int left = CharlistguardGuard.UnitsThisRebuild;
            CharlistguardGuard.UnitsThisRebuild = 0;
            if (player != null && Charlistguard.KeepInvalid(left)) CharlistInvalidate(player);
        }

        /// <summary>Hook, before Player.AddCharacterToLists: false (leave the unit out) only for a unit without a descriptor.</summary>
        public static bool CharlistAddBefore(UnitEntityData unit)
        {
            if (!FeatureSwitches.On(FeatureSwitches.CharListGuard)) return true;
            if (ReferenceEquals(unit, null)) return true;   // the game logs "Unit is null!" and returns by itself
            var d = unit.Descriptor;
            bool pet = !ReferenceEquals(d, null) && d.IsPet;
            bool master = pet && !ReferenceEquals(d.Master.Value, null);
            Player player = Game.Instance == null ? null : Game.Instance.Player;
            bool lists = player == null || (player.PartyCharacters != null && player.ExCompanions != null && player.DetachedPartyCharacters != null);
            if (!Charlistguard.SkipUnit(true, !ReferenceEquals(d, null), pet, master, lists)) return true;
            CharlistSay(CharlistguardGuard.NoteUnit(CharlistCaller));
            return false;
        }

        /// <summary>Hook, before LootWindowController.Update: false (skip this frame) only while a load runs.</summary>
        public static bool CharlistLootUpdateBefore()
        {
            if (!FeatureSwitches.On(FeatureSwitches.CharListGuard)) return true;
            var lp = Kingmaker.EntitySystem.Persistence.LoadingProcess.Instance;
            if (!Charlistguard.SkipLootUpdate(lp != null && lp.IsLoadingInProcess)) return true;
            CharlistguardGuard.LootFramesSkipped++;
            return false;
        }

        /// <summary>For Metrics (the bot and the soak).</summary>
        static void CharlistguardMetrics(Dictionary<string, double> m) { CharlistguardGuard.Metrics(m); }
    }
}

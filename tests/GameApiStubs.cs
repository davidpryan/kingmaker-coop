// Type-check stand-ins for the game, Unity, Harmony and Unity Mod Manager APIs the mod uses.
// Since 2026-11-27 the mod also compiles against the real game libraries (see NOTES.md); these stand-ins remain so the
// code can be type-checked on a machine without the game.
// NOT part of the mod. They only record what the mod assumes those APIs look like.
using System;
using System.Collections.Generic;
namespace UnityEngine {
    public struct Vector3 { public float x, y, z; public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y + z * z); } }
        public static float Distance(Vector3 a, Vector3 b) { return (a - b).magnitude; }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); } }
    public class Object { public string name; public static T FindObjectOfType<T>() where T : Object { return null; } public static T[] FindObjectsOfType<T>() where T : Object { return new T[0]; } public static implicit operator bool(Object o) { return o != null; } }
    public class Transform { public Vector3 position; }
    public class MonoBehaviour : Object { public Transform transform; public bool isActiveAndEnabled; }
    public class GUILayoutOption { }
    public static class GUILayout {
        public static void Label(string t, params GUILayoutOption[] o) { }
        public static bool Button(string t, params GUILayoutOption[] o) { return false; }
        public static string TextField(string t, int max, params GUILayoutOption[] o) { return t; }
        public static void BeginHorizontal(params GUILayoutOption[] o) { } public static void EndHorizontal() { }
        public static GUILayoutOption Width(float w) { return null; }
        public static bool Toggle(bool v, string t, params GUILayoutOption[] o) { return v; } }
    public static class Application { public static string persistentDataPath; public static string version; public static string unityVersion; public static bool runInBackground; }
    public static class SystemInfo { public static string operatingSystem; }
    public static class GUIUtility { public static string systemCopyBuffer; }
    public static class Time { public static float unscaledDeltaTime; public static float realtimeSinceStartup; }
}
namespace UnityModManagerNet {
    [AttributeUsage(AttributeTargets.Class)] public class EnableReloadingAttribute : Attribute { }
    public class UnityModManager { public class ModInfo { public string Id; public string Version; }
        public static List<ModEntry> modEntries; public static Version version;
        public class ModEntry { public string Path; public bool Active; public ModInfo Info; public ModLogger Logger; public Func<ModEntry, bool, bool> OnToggle; public Action<ModEntry, float> OnUpdate; public Func<ModEntry, bool> OnUnload; public Action<ModEntry> OnGUI;
            public class ModLogger { public void Log(string s) { } } } }
}
namespace Harmony12 {
    public class HarmonyInstance { public static HarmonyInstance Create(string id) { return new HarmonyInstance(); } public void PatchAll(System.Reflection.Assembly a) { } public void UnpatchAll(string id = null) { }
        public void Patch(System.Reflection.MethodBase original, HarmonyMethod prefix = null, HarmonyMethod postfix = null, HarmonyMethod transpiler = null) { } }
    public class HarmonyMethod { public HarmonyMethod(System.Reflection.MethodInfo m) { } }
    public static class AccessTools { public static System.Reflection.MethodInfo Method(Type t, string name, Type[] args = null, Type[] generics = null) { return null; } }
    [AttributeUsage(AttributeTargets.Class)] public class HarmonyPatch : Attribute { public HarmonyPatch(Type t, string m, params Type[] args) { } }
}
namespace Kingmaker {
    using Kingmaker.EntitySystem.Entities; using Kingmaker.GameModes;
    public class MainMenu : UnityEngine.MonoBehaviour { public void LoadGame(Kingmaker.EntitySystem.Persistence.SaveInfo s) { } }
    public static class GameVersion { public static string GetVersion() { return ""; } }
    public class Game { public static Game Instance; public Player Player; public Blueprints.Area.BlueprintArea CurrentlyLoadedArea; public bool IsPaused { get; set; } public GameModeType CurrentMode; public GameState State; public TimeController TimeController; public Kingmaker.EntitySystem.Persistence.SaveManager SaveManager;
        public void SaveGame(Kingmaker.EntitySystem.Persistence.SaveInfo s, Action done) { } public void LoadGame(Kingmaker.EntitySystem.Persistence.SaveInfo s) { } }
    public class TimeController { public TimeSpan GameTime; }
    public class GameState { public IEnumerable<UnitEntityData> Units; }
    public class UnitReference { public UnitEntityData Value; }
    public class Player { public List<UnitEntityData> AllCharacters; public int Chapter; public Kingmaker.AreaLogic.QuestSystem.QuestBook QuestBook; public Kingmaker.AreaLogic.QuestSystem.UnlockableFlagsManager UnlockableFlags; public Kingmaker.Items.ItemsCollection SharedStash; public IEnumerable<UnitEntityData> ControllableCharacters; public long Money; public UnitReference MainCharacter; public Kingmaker.Items.ItemsCollection Inventory; public bool IsInCombat;
        public void GainMoney(long n) { } public void GainPartyExperience(int n) { } }
}
namespace Kingmaker.Blueprints { public class BlueprintUnlockableFlag : BlueprintScriptableObject { } public class BlueprintScriptableObject : UnityEngine.Object { public string AssetGuid; }
    public class BlueprintFaction : BlueprintScriptableObject { }
    public static class ResourcesLibrary { public static T TryGetBlueprint<T>(string guid) where T : BlueprintScriptableObject { return null; } } }
namespace Kingmaker.RuleSystem { public class RulebookEventContext { } }
namespace Kingmaker.RuleSystem.Rules { public class RuleHealDamage { } }
namespace Kingmaker.RuleSystem.Rules.Damage { public class RuleDealDamage { } }
namespace Kingmaker.UnitLogic.Buffs.Blueprints { public class BlueprintBuff : Kingmaker.Blueprints.BlueprintScriptableObject { } }
namespace Kingmaker.UnitLogic.Buffs { using Kingmaker.UnitLogic.Buffs.Blueprints; using Kingmaker.EntitySystem.Entities;
    public class Buff { public BlueprintBuff Blueprint; public TimeSpan EndTime; public void Remove() { } }
    public class BuffCollection { public IEnumerable<Buff> Enumerable; public Buff AddBuff(BlueprintBuff b, UnitEntityData caster, TimeSpan? duration, object abilityParams = null) { return null; } } }
namespace Kingmaker.Blueprints.Area { public class BlueprintArea : BlueprintScriptableObject { } }
namespace Kingmaker.View.MapObjects { public class InteractionComponent : UnityEngine.MonoBehaviour { } public class LootComponent : InteractionComponent { public Kingmaker.Items.ItemsCollection Loot; } }
namespace Kingmaker.EntitySystem.Persistence { public class SaveInfo { } public class LoadingProcess { public static LoadingProcess Instance; public bool IsLoadingInProcess; }
    public class SaveManager { public void DeleteSave(SaveInfo s) { } public string SavePath; public bool IsSaveAllowed() { return true; } public bool CommitInProgress; public SaveInfo CreateNewSave(string name) { return null; } public SaveInfo LoadZipSave(string path) { return null; } } }
namespace Kingmaker.Blueprints.Items { public class BlueprintItem : Kingmaker.Blueprints.BlueprintScriptableObject { } }
namespace Kingmaker.Blueprints.Root { using Kingmaker.Blueprints.Items; public class SystemMechanicsRoot { public BlueprintItem GoldCoin; } public class BlueprintRoot { public static BlueprintRoot Instance; public BlueprintItem CoinItem; public SystemMechanicsRoot SystemMechanics; } }
namespace Kingmaker.Items { using Kingmaker.Blueprints.Items;
    public class ItemEntity { public BlueprintItem Blueprint; public int Count; public Kingmaker.Items.Slots.ItemSlot HoldingSlot; }
    public class ItemsCollection { public ItemEntity Transfer(ItemEntity item, ItemsCollection to) { return item; } public ItemEntity Remove(ItemEntity item) { return item; } public ItemEntity Transfer(ItemEntity item, int count, ItemsCollection to) { return item; } public List<ItemEntity> Items; public void Add(BlueprintItem b, int n) { } public void Remove(BlueprintItem b, int n) { } } }
namespace Kingmaker.Items.Slots { public class ItemSlot { public Kingmaker.Items.ItemEntity MaybeItem; public bool RemoveItem() { return true; } public void InsertItem(Kingmaker.Items.ItemEntity i) { } }
    public class UnitBody { public IEnumerable<ItemSlot> AllSlots; } }
namespace Kingmaker.AreaLogic.QuestSystem { using Kingmaker.Blueprints;
    public class QuestObjective { public BlueprintScriptableObject Blueprint; public int State; } public class Quest { public BlueprintScriptableObject Blueprint; public int State; public IEnumerable<QuestObjective> Objectives; }
    public class QuestBook { public IEnumerable<Quest> Quests; } public class UnlockableFlagsManager { public Dictionary<BlueprintUnlockableFlag, int> UnlockedFlags; public void Lock(BlueprintUnlockableFlag f) { } public void Unlock(BlueprintUnlockableFlag f) { } public void SetFlagValue(BlueprintUnlockableFlag f, int v) { } public int GetFlagValue(BlueprintUnlockableFlag f) { return 0; } } }
namespace Kingmaker.GameModes { public enum GameModeType { None, Default, Pause, Dialog, Cutscene } }
namespace Kingmaker.Utility {
    using Kingmaker.EntitySystem.Entities;
    public class TargetWrapper { public UnitEntityData Unit; public UnityEngine.Vector3 Point; public TargetWrapper(UnitEntityData u) { } public TargetWrapper(UnityEngine.Vector3 p, float? orientation = null) { } }
}
namespace Kingmaker.EntitySystem.Entities {
    using Kingmaker.UnitLogic; using Kingmaker.UnitLogic.Commands;
    public class UnitCombatState { public bool PreventAttacksOfOpporunityNextFrame; }
    public class UnitEntityData { public bool IsEnemy(UnitEntityData other) { return false; } public void JoinCombat() { } public void LeaveCombat() { } public UnitCombatState CombatState; public Kingmaker.Items.Slots.UnitBody Body; public string UniqueId; public string CharacterName; public UnitCommands Commands; public UnitDescriptor Descriptor; public UnityEngine.Vector3 Position { get; set; } public float Orientation; public int Damage { get; set; } public bool IsInGame; public bool IsInCombat; public int HPLeft; public bool IsPlayerFaction; public Kingmaker.Blueprints.BlueprintScriptableObject Blueprint; }
}
namespace Kingmaker.UnitLogic {
    using Kingmaker.UnitLogic.Abilities; using Kingmaker.Blueprints;
    public class UnitState { public bool IsDead; }
    public class AbilityCollection { public IEnumerable<Ability> Enumerable; }
    public class UnitProgressionData { public int Experience; public int CharacterLevel; }
    public class UnitDescriptor { public Kingmaker.Blueprints.BlueprintFaction Faction; public void SwitchFactions(Kingmaker.Blueprints.BlueprintFaction f, bool reset) { } public Kingmaker.UnitLogic.ActivatableAbilities.ActivatableAbilityCollection ActivatableAbilities; public UnitProgressionData Progression; public Kingmaker.Items.ItemsCollection Inventory; public void Resurrect(float hp, bool restore) { } public Kingmaker.UnitLogic.Buffs.BuffCollection Buffs; public UnitState State; public AbilityCollection Abilities; public IEnumerable<Spellbook> Spellbooks; }
    public class Spellbook { public BlueprintScriptableObject Blueprint; public IEnumerable<AbilityData> GetKnownSpells(int level) { return null; } }
}
namespace Kingmaker.UnitLogic.ActivatableAbilities { public class ActivatableAbility { public Kingmaker.Blueprints.BlueprintScriptableObject Blueprint; } public class ActivatableAbilityCollection { public IEnumerable<ActivatableAbility> Enumerable; } }
namespace Kingmaker.UnitLogic.Abilities {
    using Kingmaker.Blueprints;
    public class BlueprintAbility : BlueprintScriptableObject { }
    public class Ability { public BlueprintAbility Blueprint; public AbilityData Data; }
    public class AbilityData { public BlueprintAbility Blueprint; public Kingmaker.UnitLogic.Spellbook Spellbook; public AbilityData(BlueprintAbility b, Kingmaker.UnitLogic.Spellbook s) { } }
}
namespace Kingmaker.UnitLogic.Commands.Base {
    using Kingmaker.EntitySystem.Entities; using Kingmaker.Utility;
    public class UnitCommand { public TargetWrapper Target; public UnitEntityData TargetUnit; public float ApproachRadius; }
}
namespace Kingmaker.UnitLogic.Commands {
    using Kingmaker.UnitLogic.Commands.Base; using Kingmaker.EntitySystem.Entities; using Kingmaker.UnitLogic.Abilities; using Kingmaker.Utility;
    public class UnitCommands { public void Run(UnitCommand c) { } }
    public class UnitMoveTo : UnitCommand { public UnitMoveTo(UnityEngine.Vector3 p, float r) { } }
    public class UnitAttack : UnitCommand { public UnitAttack(UnitEntityData t) { } }
    public class UnitInteractWithObject : UnitCommand { public Kingmaker.View.MapObjects.InteractionComponent Interaction; public UnitInteractWithObject(Kingmaker.View.MapObjects.InteractionComponent c) { } }
    public class UnitLootUnit : UnitCommand { public new UnitEntityData Target; public UnitLootUnit(UnitEntityData t) { } }
    public class UnitAttackOfOpportunity : UnitCommand { public new UnitEntityData Target; public UnitAttackOfOpportunity(UnitEntityData t) { } }
    public class UnitRunAway : UnitCommand { public new UnityEngine.Vector3 Target; public UnitRunAway(UnityEngine.Vector3 p) { } }
    public class UnitSelfHarm : UnitCommand { } public class UnitDoNothing : UnitCommand { }
    public class UnitSwitchHandEquipmentSet : UnitCommand { public int HandEquipmentSetIndex; public UnitSwitchHandEquipmentSet(int i) { } }
    public class UnitActivateAbility : UnitCommand { public Kingmaker.UnitLogic.ActivatableAbilities.ActivatableAbility Ability; public UnitActivateAbility(Kingmaker.UnitLogic.ActivatableAbilities.ActivatableAbility a) { } }
    public class UnitUseAbility : UnitCommand { public AbilityData Spell; public UnitUseAbility(AbilityData a, TargetWrapper t) { } }
}

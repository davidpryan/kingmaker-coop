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
    public static class Application { public static string persistentDataPath; public static string version; public static string unityVersion; public static bool runInBackground; public static int targetFrameRate; public static string consoleLogPath; public static string companyName; public static string productName; public static event Action quitting; static void NoWarn() { quitting(); } }
    public enum ShadowQuality { Disable, HardOnly, All }
    public static class QualitySettings { public static int vSyncCount; public static ShadowQuality shadows; public static int GetQualityLevel() { return 0; } public static void SetQualityLevel(int index, bool applyExpensiveChanges) { } public static string[] names = new string[0]; }
    public static class AudioListener { public static float volume; }
    public static class SystemInfo { public static string operatingSystem; public static int systemMemorySize; }
    public static class GUIUtility { public static string systemCopyBuffer; }
    public static class Time { public static float unscaledDeltaTime; public static float realtimeSinceStartup; public static int frameCount; }
}
namespace UnityEngine.Profiling {
    // #424: as in UnityEngine.CoreModule.dll of 2.1.7b (checked by reflection); what they return in a release player is a guess.
    public static class Profiler {
        public static long GetTotalAllocatedMemoryLong() { return 0; } public static long GetTotalReservedMemoryLong() { return 0; }
        public static long GetMonoHeapSizeLong() { return 0; } public static long GetMonoUsedSizeLong() { return 0; } }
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
    public class MainMenu : UnityEngine.MonoBehaviour { public void LoadGame(Kingmaker.EntitySystem.Persistence.SaveInfo s) { } public void FastStartNewGame() { } public void EnterGame(System.Action action) { } }
    public static class GameVersion { public static string GetVersion() { return ""; } }
    public class Game { public Kingmaker.Items.VendorLogic Vendor; public Kingmaker.Controllers.Dialog.DialogController DialogController; public static Game Instance; public Player Player; public Blueprints.Area.BlueprintArea CurrentlyLoadedArea; public bool IsPaused { get; set; } public bool IsModeActive(GameModeType gameModeType) { return false; } public GameModeType CurrentMode; public GameState State; public TimeController TimeController; public Kingmaker.EntitySystem.Persistence.SaveManager SaveManager;
        public void SaveGame(Kingmaker.EntitySystem.Persistence.SaveInfo s, Action done) { } public void LoadGame(Kingmaker.EntitySystem.Persistence.SaveInfo s) { } }
    public class TimeController { public TimeSpan GameTime; }
    public class GameState { public IEnumerable<UnitEntityData> Units; }
    public class UnitReference { public UnitEntityData Value; }
    public class Player { public bool SpendMoney(long amount) { return true; } public List<UnitReference> ExCompanions { get { return null; } } public List<UnitEntityData> AllCharacters; public List<UnitEntityData> Party; public int Chapter; public Kingmaker.AreaLogic.QuestSystem.QuestBook QuestBook; public Kingmaker.AreaLogic.QuestSystem.UnlockableFlagsManager UnlockableFlags; public Kingmaker.Items.ItemsCollection SharedStash; public IEnumerable<UnitEntityData> ControllableCharacters; public long Money; public UnitReference MainCharacter; public Kingmaker.Items.ItemsCollection Inventory; public bool IsInCombat;
        public void GainMoney(long n) { } public void GainPartyExperience(int n) { } }
}
namespace Kingmaker.Blueprints { public class BlueprintUnlockableFlag : BlueprintScriptableObject { } public class BlueprintScriptableObject : UnityEngine.Object { public string AssetGuid; }
    public class BlueprintFaction : BlueprintScriptableObject { }
    public class BlueprintUnit : BlueprintScriptableObject { public IEnumerable<BlueprintFaction> AttackFactions { get { return null; } } public BlueprintFaction Faction; }
    public static class ResourcesLibrary { public static T TryGetBlueprint<T>(string guid) where T : BlueprintScriptableObject { return null; } } }
namespace Kingmaker.RuleSystem { public class RulebookEventContext { } }
namespace Kingmaker.RuleSystem.Rules { public class RuleHealDamage { } public class RuleSkillCheck { public bool? EnsureSuccess { get; set; } public bool IsPassed; public Kingmaker.EntitySystem.Stats.StatType StatType; } }
namespace Kingmaker.EntitySystem.Stats { public enum StatType { Unknown } }
namespace Kingmaker.UnitLogic.Parts { public interface IUnitInteractionStub { void Interact(Kingmaker.EntitySystem.Entities.UnitEntityData a, Kingmaker.EntitySystem.Entities.UnitEntityData b); } public class UnitPartInteractions { public IUnitInteractionStub SelectClickInteraction(Kingmaker.EntitySystem.Entities.UnitEntityData u) { return null; } } }
namespace Kingmaker.Localization { public class LocalizedString { } }
namespace Kingmaker.Controllers.Combat { public class GameOverController { public void Tick() { } } }
namespace Kingmaker.Designers { public static class GameHelper { public static void KillUnit(Kingmaker.EntitySystem.Entities.UnitEntityData unit, Kingmaker.EntitySystem.Entities.UnitEntityData killer, bool byCrit) { } } }
namespace Kingmaker.Utility { public static class ApplicationPaths { public static string persistentDataPath; } }
namespace Kingmaker.Controllers.Rest { public class RestController { public static void ApplyRest(Kingmaker.UnitLogic.UnitDescriptor unit) { } } }
namespace Kingmaker.DialogSystem.Blueprints { using Kingmaker.Blueprints; public class BlueprintDialog : BlueprintScriptableObject { } public class BlueprintAnswer : BlueprintScriptableObject { } public class BlueprintCue : BlueprintScriptableObject { } }
namespace Kingmaker.Controllers.Dialog { using Kingmaker.DialogSystem.Blueprints; using Kingmaker.EntitySystem.Entities; using Kingmaker.View.MapObjects; using Kingmaker.Localization;
    public class DialogController { public UnitEntityData Initiator, FirstSpeaker; public MapObjectView MapObject; public BlueprintDialog Dialog; public BlueprintCue CurrentCue; public IEnumerable<BlueprintAnswer> Answers; public void SelectAnswer(BlueprintAnswer answer, UnitEntityData manualUnitSelection) { } public void StopDialog() { }
        public static bool IgnoreRequiredSpeakers { get; private set; } public static IDisposable MakeSpeakersNotRequired() { return null; }   // 2.1.7b IL
        public void StartDialogWithMapObject(BlueprintDialog dialog, MapObjectView mapObject, LocalizedString speakerName, UnitEntityData initiator) { } public void StartDialogWithoutTarget(BlueprintDialog dialog, LocalizedString speakerName, UnitEntityData initiator) { }
        void StartDialog(BlueprintDialog dialog, UnitEntityData initiator, UnitEntityData unit, MapObjectView mapObject, LocalizedString customSpeakerName) { } } }
namespace Kingmaker.Blueprints.Root { using Kingmaker.DialogSystem.Blueprints; public class DialogRoot { public BlueprintAnswer ExitAnswer, ContinueAnswer, InterchapterExitAnswer, InterchapterContinueAnswer; } }
namespace Kingmaker.RuleSystem.Rules.Damage { public class RuleDealDamage { } }
namespace Kingmaker.UnitLogic.Buffs.Blueprints { public class BlueprintBuff : Kingmaker.Blueprints.BlueprintScriptableObject { } }
namespace Kingmaker.UnitLogic.Buffs { using Kingmaker.UnitLogic.Buffs.Blueprints; using Kingmaker.EntitySystem.Entities;
    public class Buff { public BlueprintBuff Blueprint; public TimeSpan EndTime; public TimeSpan TimeLeft { get { return TimeSpan.Zero; } } public bool IsPermanent { get { return false; } } public void RemoveAfterDelay(TimeSpan delay) { } public void Remove() { } public void MakePermanent() { } }
    public class BuffCollection { public IEnumerable<Buff> Enumerable; public Buff AddBuff(BlueprintBuff b, UnitEntityData caster, TimeSpan? duration, object abilityParams = null) { return null; } } }
namespace Kingmaker.Blueprints.Area { public class BlueprintArea : BlueprintScriptableObject { } }
namespace Kingmaker.View.MapObjects { public class MapObjectView : UnityEngine.MonoBehaviour { } public class InteractionComponent : UnityEngine.MonoBehaviour { } public class LootComponent : InteractionComponent { public Kingmaker.Items.ItemsCollection Loot; } }
namespace Kingmaker.EntitySystem.Persistence { public class SaveInfo { public string FolderName; public string Name; public string GameId; public System.DateTime SystemSaveTime; public SaveType Type; public enum SaveType { Manual = 0, Quick = 1, Auto = 2, Remote = 3, Bugreport = 4, IronMan = 5, ForImport = 6 } } public class LoadingProcess { public static LoadingProcess Instance; public bool IsLoadingInProcess; public LoadingProcessTag CurrentProcessTag; } public enum LoadingProcessTag { None = 0, Save = 1, ReloadMechanics = 2, ReloadLight = 3, Camping = 4, TeleportParty = 5, ShowCityBuilder = 6 }
    public class SaveManager : IEnumerable<SaveInfo> { public static string SaveFolderName; public IEnumerator<SaveInfo> GetEnumerator() { return null; } System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() { return null; } string m_SavePath; public void UpdateSaveListIfNeeded(bool force) { } public void DeleteSave(SaveInfo s) { } public string SavePath; public bool IsSaveAllowed() { return true; } public bool CommitInProgress; public SaveInfo CreateNewSave(string name) { return null; } public SaveInfo LoadZipSave(string path) { return null; } } }
namespace Kingmaker.Blueprints.Items { public class BlueprintItem : Kingmaker.Blueprints.BlueprintScriptableObject { } }
namespace Kingmaker.Blueprints.Root { using Kingmaker.Blueprints.Items; public class SystemMechanicsRoot { public BlueprintItem GoldCoin; } public class BlueprintRoot { public DialogRoot Dialog; public static BlueprintRoot Instance; public BlueprintItem CoinItem; public SystemMechanicsRoot SystemMechanics; } }
namespace Kingmaker.Items { using Kingmaker.Blueprints.Items;
    public class VendorLogic { public bool IsTrading; public bool IsDealPossible; public ItemsCollection ItemsForBuy, ItemsForSell; public Kingmaker.EntitySystem.Entities.UnitEntityData VendorUnit; public long GetItemBuyPrice(ItemEntity i) { return 0; } public long GetItemSellPrice(ItemEntity i) { return 0; } public void Deal() { } }
    public class ItemEntity { public Kingmaker.UnitLogic.UnitDescriptor Wielder; public BlueprintItem Blueprint; public int Count; public Kingmaker.Items.Slots.ItemSlot HoldingSlot; }
    public class ItemsCollection : IEnumerable<ItemEntity> { public IEnumerator<ItemEntity> GetEnumerator() { return null; } System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() { return null; } public ItemEntity Remove(ItemEntity item, int count) { return item; } public ItemEntity Transfer(ItemEntity item, ItemsCollection to) { return item; } public ItemEntity Remove(ItemEntity item) { return item; } public ItemEntity Transfer(ItemEntity item, int count, ItemsCollection to) { return item; } public List<ItemEntity> Items; public void Add(BlueprintItem b, int n) { } public void Remove(BlueprintItem b, int n) { } } }
namespace Kingmaker.Items.Slots { public class ItemSlot { public Kingmaker.Items.ItemEntity MaybeItem; public bool RemoveItem() { return true; } public void InsertItem(Kingmaker.Items.ItemEntity i) { } }
    public class UnitBody { public IEnumerable<ItemSlot> AllSlots; } }
namespace Kingmaker.AreaLogic.QuestSystem { using Kingmaker.Blueprints;
    public class QuestObjective { public BlueprintScriptableObject Blueprint; public int State; } public class Quest { public BlueprintScriptableObject Blueprint; public int State; public IEnumerable<QuestObjective> Objectives; }
    public class QuestBook { public IEnumerable<Quest> Quests; } public class UnlockableFlagsManager { public Dictionary<BlueprintUnlockableFlag, int> UnlockedFlags; public void Lock(BlueprintUnlockableFlag f) { } public void Unlock(BlueprintUnlockableFlag f) { } public void SetFlagValue(BlueprintUnlockableFlag f, int v) { } public int GetFlagValue(BlueprintUnlockableFlag f) { return 0; } } }
namespace Kingmaker.GameModes { public enum GameModeType { None = 0, Default = 1, GlobalMap = 2, Dialog = 3, Pause = 4, FullScreenUi = 5, EscMode = 6, Cutscene = 7, Rest = 8, Kingdom = 9, GameOver = 10, BugReport = 11, KingdomSettlement = 12, CutsceneGlobalMap = 13 } }   // the real values (2.1.7b)
namespace Kingmaker.Utility {
    using Kingmaker.EntitySystem.Entities;
    public class TargetWrapper { public UnitEntityData Unit; public UnityEngine.Vector3 Point; public TargetWrapper(UnitEntityData u) { } public TargetWrapper(UnityEngine.Vector3 p, float? orientation = null) { } }
}
namespace Kingmaker.EntitySystem.Entities {
    using Kingmaker.UnitLogic; using Kingmaker.UnitLogic.Commands;
    public class UnitCombatState { public bool PreventAttacksOfOpporunityNextFrame; }
    public class UnitEntityData { public bool GiveExperienceOnDeath; public T Get<T>() where T : class { return null; } public Kingmaker.Items.ItemsCollection VendorInventory; public bool IsEnemy(UnitEntityData other) { return false; } public void JoinCombat() { } public void LeaveCombat() { } public UnitCombatState CombatState; public Kingmaker.Items.Slots.UnitBody Body; public string UniqueId; public string CharacterName; public UnitCommands Commands; public UnitDescriptor Descriptor; public UnityEngine.Vector3 Position { get; set; } public float Orientation; public int Damage { get; set; } public bool IsInGame; public bool IsInCombat; public bool IsSleeping; public float AwakeTimer { get; set; } public int HPLeft; public int MaxHP; public bool IsPlayerFaction; public Kingmaker.Blueprints.BlueprintUnit Blueprint; }
}
namespace Kingmaker.UnitLogic {
    using Kingmaker.UnitLogic.Abilities; using Kingmaker.Blueprints;
    public enum UnitLifeState { Conscious, Unconscious, Dead }
    public class UnitState { public bool IsDead, IsFinallyDead, MarkedForDeath, ForceKill; public UnitLifeState LifeState; }
    public class AbilityCollection { public IEnumerable<Ability> Enumerable; }
    public class UnitProgressionData { public int Experience { get; private set; } public int CharacterLevel; }
    public class UnitAttackFactions : IEnumerable<Kingmaker.Blueprints.BlueprintFaction>
    {
        public bool IsPlayerEnemy { get; private set; }
        public void Add(Kingmaker.Blueprints.BlueprintFaction f) { } public void Remove(Kingmaker.Blueprints.BlueprintFaction f) { }
        public void Match(IEnumerable<Kingmaker.Blueprints.BlueprintFaction> f) { } public bool Contains(Kingmaker.Blueprints.BlueprintFaction f) { return false; }
        public IEnumerator<Kingmaker.Blueprints.BlueprintFaction> GetEnumerator() { yield break; }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() { return GetEnumerator(); }
    }
    public class UnitDescriptor { public UnitAttackFactions AttackFactions; public bool IsPet; public UnitReference Master; public Kingmaker.EntitySystem.Entities.UnitEntityData Unit; public Kingmaker.Blueprints.BlueprintFaction Faction; public void SwitchFactions(Kingmaker.Blueprints.BlueprintFaction f, bool reset) { } public Kingmaker.UnitLogic.ActivatableAbilities.ActivatableAbilityCollection ActivatableAbilities; public UnitProgressionData Progression; public Kingmaker.Items.ItemsCollection Inventory; public void Resurrect(float hp, bool restore) { } public Kingmaker.UnitLogic.Buffs.BuffCollection Buffs; public UnitState State; public AbilityCollection Abilities; public IEnumerable<Spellbook> Spellbooks; }
    public class Spellbook { public BlueprintScriptableObject Blueprint; public IEnumerable<AbilityData> GetKnownSpells(int level) { return null; } }
}
namespace Kingmaker.UnitLogic.ActivatableAbilities { public class ActivatableAbility { public Kingmaker.Blueprints.BlueprintScriptableObject Blueprint; } public class ActivatableAbilityCollection { public IEnumerable<ActivatableAbility> Enumerable; } }
namespace Kingmaker.UnitLogic.Abilities {
    using Kingmaker.Blueprints;
    public class BlueprintAbility : BlueprintScriptableObject { public bool CanTargetEnemies, CanTargetSelf; }
    public class Ability { public BlueprintAbility Blueprint; public AbilityData Data; }
    public class AbilityData { public bool IsAvailableForCast; public BlueprintAbility Blueprint; public Kingmaker.UnitLogic.Spellbook Spellbook; public AbilityData(BlueprintAbility b, Kingmaker.UnitLogic.Spellbook s) { } }
}
namespace Kingmaker.UnitLogic.Commands.Base {
    using Kingmaker.EntitySystem.Entities; using Kingmaker.Utility;
    public class UnitCommand { public TargetWrapper Target; public UnitEntityData TargetUnit; public float ApproachRadius; public bool IsStarted { get; set; } public bool IsFinished { get; set; } }   // IsStarted/IsFinished: read from the 2.1.7b library (#472)
}
namespace Kingmaker.UnitLogic.Commands {
    using Kingmaker.UnitLogic.Commands.Base; using Kingmaker.EntitySystem.Entities; using Kingmaker.UnitLogic.Abilities; using Kingmaker.Utility;
    public class UnitCommands { public void Run(UnitCommand c) { } }
    public class UnitMoveTo : UnitCommand { public UnitMoveTo(UnityEngine.Vector3 p, float r) { } }
    public class UnitAttack : UnitCommand { public UnitAttack(UnitEntityData t) { } }
    public class UnitInteractWithUnit : UnitCommand { public new Kingmaker.EntitySystem.Entities.UnitEntityData Target; public UnitInteractWithUnit(Kingmaker.EntitySystem.Entities.UnitEntityData u) { } }
    public class UnitInteractWithObject : UnitCommand { public Kingmaker.View.MapObjects.InteractionComponent Interaction; public UnitInteractWithObject(Kingmaker.View.MapObjects.InteractionComponent c) { } }
    public class UnitLootUnit : UnitCommand { public new UnitEntityData Target; public UnitLootUnit(UnitEntityData t) { } }
    public class UnitAttackOfOpportunity : UnitCommand { public new UnitEntityData Target; public UnitAttackOfOpportunity(UnitEntityData t) { } }
    public class UnitRunAway : UnitCommand { public new UnityEngine.Vector3 Target; public UnitRunAway(UnityEngine.Vector3 p) { } }
    public class UnitSelfHarm : UnitCommand { } public class UnitDoNothing : UnitCommand { }
    public class UnitSwitchHandEquipmentSet : UnitCommand { public int HandEquipmentSetIndex; public UnitSwitchHandEquipmentSet(int i) { } }
    public class UnitActivateAbility : UnitCommand { public Kingmaker.UnitLogic.ActivatableAbilities.ActivatableAbility Ability; public UnitActivateAbility(Kingmaker.UnitLogic.ActivatableAbilities.ActivatableAbility a) { } }
    public class UnitUseAbility : UnitCommand { public AbilityData Spell; public UnitUseAbility(AbilityData a, TargetWrapper t) { } }
}

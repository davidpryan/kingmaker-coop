using System;
using Kingmaker;
using Kingmaker.EntitySystem.Persistence;

namespace KingmakerCoop
{
    // Part of GameBridge: a joined copy's own saves (#381, #373). The hold of the host's messages during this copy's
    // own save is in the session (src/Session.cs, ClientHoldsNow / ClientHeldTick; rule ClientHold in src/Ownsave.cs);
    // it sees the save through IGame.SaveInProgress, which counts the game's own saves since #361. This part only
    // skips the game's autosaves on a joined copy (opt-in switch "skipautosave"; rule AutosaveSkip in src/Ownsave.cs).
    //
    // Where the game autosaves (2.1.7b IL, callers of SaveManager.GetNextAutoslot and Game.SaveGame):
    //   - Game.SaveGame(SaveInfo saveInfo, Action callback) with an Auto slot: the story's MakeAutoSave action
    //     (MakeAutoSave.RunAction, unless SaveForImport), LevelUpAutoSaveController.HandleLevelUpComplete,
    //     RestController.StopRestProcess, KingdomTimelineManager.UpdateTimelineOneDay - all with a null callback.
    //     SaveGame itself returns at once, without the callback, for a save of type Auto when the game's own
    //     autosave setting is off (SettingsRoot.AutosaveEnabled); the prefix does the same.
    //   - private Game.LoadArea(BlueprintArea area, BlueprintAreaEnterPoint enterPoint, AutoSaveMode autoSaveMode,
    //     bool forceUnload, SaveInfo saveInfo): BeforeExit queues SaveManager.SaveRoutine(GetNextAutoslot(), false)
    //     before the old area unloads, AfterEntry after the new one is in. autoSaveMode is read only there and for
    //     UnloadAreaCoroutine(justDidAutoSave: autoSaveMode == BeforeExit, ...); None makes it an area change without
    //     an autosave, which the game does for most of its own calls.
    //   Left alone: the quit-to-menu save in the "only one save" mode (EscMenuWindow, SaveRoutine with forceAuto), the
    //   SaveForImport slot of MakeAutoSave and Player.GameOver (type ForImport), quicksaves and manual saves.
#if !COOP_STUBS
    public partial class GameBridge
    {
        bool _ownsaveSaidSave, _ownsaveSaidArea;
        int _ownsaveSkipped;   // autosaves skipped on this copy (bot: autosave-skipped)

        bool OwnsaveJoined
        {
            get { Session s = Session; return s != null && s.Mode == SessionMode.Client && s.Welcomed; }
        }

        /// <summary>Prefix on Game.SaveGame: false skips the game's own autosave on a joined copy (switch "skipautosave").</summary>
        public bool OwnsaveAllowSave(SaveInfo saveInfo)
        {
            if (saveInfo == null) return true;
            // kingdom-weeks run (2026-12-08): the host fell to the menu inside SaveRoutine (Game.Player null after the
            // threaded save, IL 0x6c9) and no line said which save had started; one line per save says it now
            try { Log("Co-op: a save starts: " + saveInfo.Type + " '" + saveInfo.Name + "' (mode " + Kingmaker.Game.Instance.CurrentMode + ", area " + (Kingmaker.Game.Instance.CurrentlyLoadedArea == null ? "-" : Kingmaker.Game.Instance.CurrentlyLoadedArea.name) + ")"); } catch (Exception) { }
            if (!AutosaveSkip.SkipsSave(FeatureSwitches.On(FeatureSwitches.SkipAutosave), OwnsaveJoined, _saving, (int)saveInfo.Type)) return true;
            _ownsaveSkipped++;
            if (!_ownsaveSaidSave)
            {
                _ownsaveSaidSave = true;
                Log("Co-op: the game's autosave is skipped on a joined copy (switch skipautosave); the host's saves are the ones that count. Said once.");
            }
            return false;
        }

        /// <summary>Prefix on the private Game.LoadArea: an area change on a joined copy makes no autosave (switch "skipautosave").</summary>
        public void OwnsaveAreaMode(ref AutoSaveMode autoSaveMode)
        {
            int mode = AutosaveSkip.AreaMode(FeatureSwitches.On(FeatureSwitches.SkipAutosave), OwnsaveJoined, (int)autoSaveMode);
            if (mode == (int)autoSaveMode) return;
            _ownsaveSkipped++;
            if (!_ownsaveSaidArea)
            {
                _ownsaveSaidArea = true;
                Log("Co-op: the game's autosave on an area change (" + autoSaveMode + ") is skipped on a joined copy (switch skipautosave). Said once.");
            }
            autoSaveMode = (AutoSaveMode)mode;
        }
    }
#endif
}

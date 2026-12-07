using System;
using System.Collections.Generic;
using System.IO;
using Kingmaker;
using Kingmaker.EntitySystem.Persistence;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the solo backup save (switch "solobackup", rule in src/Solobackup.cs). Same calls as BeginSave
    // (SaveManager.CreateNewSave, Game.SaveGame with a callback), but the save is named "Coop solo backup", which
    // CoopSaveRules.IsOwnName does not match, so the "Coop sync" tidy-up never removes it. Its own tidy-up (the newest
    // Solobackup.Keep) runs when the next backup starts, for saves in the game's usual folder that this mod noted in
    // solo-backups-made.txt. Never run in the game (compiled only on the Mac).
    public partial class GameBridge : IBackupGame
    {
        SaveInfo _backupSave;
        string _backupNoted;

        static string SoloBackupLedger { get { return LeaveModFolder == null ? null : Path.Combine(LeaveModFolder, "solo-backups-made.txt"); } }

        public bool BeginBackupSave()
        {
            if (_saving || !QuietMoment || Game.Instance.SaveManager.CommitInProgress) return false;
            TidySoloBackups();
            SaveInfo made = Game.Instance.SaveManager.CreateNewSave(Solobackup.SaveName);
            _backupSave = made; _backupNoted = null;
            _saving = true;
            _savingSince = Time.realtimeSinceStartup;
            try { Game.Instance.SaveGame(made, () => { _saving = false; }); }
            catch { _saving = false; _backupSave = null; throw; }
            return true;
        }

        /// <summary>The file the last backup was written to (looked for by name, as DlcsaveWrittenPath does), noted as the mod's own once found.</summary>
        public string LastBackupSavePath
        {
            get
            {
                try
                {
                    if (_backupSave == null) return null;
                    string path = DlcsaveWrittenPath(_backupSave);
                    if (path == null) return null;
                    path = Path.GetFullPath(path);
                    string ledger = SoloBackupLedger;
                    if (ledger != null && SaveFolderOverride == null && _backupNoted != path) { Solobackup.NoteMade(ledger, path); _backupNoted = path; }
                    return path;
                }
                catch (Exception) { return null; }
            }
        }

        void TidySoloBackups()
        {
            try
            {
                string ledger = SoloBackupLedger;
                if (ledger == null || SaveFolderOverride != null) return;
                var manager = Game.Instance.SaveManager;
                manager.UpdateSaveListIfNeeded(false);
                string usual = Path.GetFullPath(Path.Combine(Kingmaker.Utility.ApplicationPaths.persistentDataPath, SaveManager.SaveFolderName));
                var entries = new List<CoopSaveRules.Entry>();
                var byPath = new Dictionary<string, SaveInfo>(StringComparer.OrdinalIgnoreCase);
                foreach (SaveInfo save in manager)
                {
                    if (save == null || string.IsNullOrEmpty(save.FolderName)) continue;
                    string full;
                    try { full = Path.GetFullPath(save.FolderName); } catch (Exception) { continue; }
                    if (byPath.ContainsKey(full)) continue;
                    byPath[full] = save;
                    entries.Add(new CoopSaveRules.Entry { Path = full, Name = save.Name ?? "", Manual = save.Type == SaveInfo.SaveType.Manual, Time = save.SystemSaveTime });
                }
                foreach (CoopSaveRules.Entry old in Solobackup.ToRemove(entries, Solobackup.Keep, usual, CoopSaveRules.ReadMade(ledger), LoadedSavePath))
                {
                    if (!File.Exists(old.Path)) continue;
                    Log("Co-op: removing old solo backup '" + old.Name + "' (" + Path.GetFileName(old.Path) + ", " + old.Time.ToString("yyyy-MM-dd HH:mm") + "); keeping the newest " + Solobackup.Keep);
                    manager.DeleteSave(byPath[old.Path]);
                }
            }
            catch (Exception ex) { Log("Co-op: could not tidy old solo backups: " + ex.Message); }
        }
    }
}

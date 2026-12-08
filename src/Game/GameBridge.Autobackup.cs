using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.Kingdom;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the host's automatic backups (switch "autobackup", rules in src/Autobackup.cs, session part in
    // src/Autobackupsession.cs). The save itself is made as the solo backup's is (SaveManager.CreateNewSave, Game.SaveGame with a
    // callback), under a name CoopSaveRules.IsOwnName does not match, so the "Coop sync" tidy-up never removes it. The backups
    // are manual saves in the folder the game uses now (the usual one, or a test pair's own folder: SaveFolderOverride), noted
    // in autobackups-made.txt in the mod's folder; only noted files of the exact name and file pattern are ever removed.
    // Pinned ones (the newest backup when a conversation began) are in autobackup-pins.txt and left alone, up to
    // Autobackup.KeepPins. Never run in the game (compiled only on the Mac).
    public partial class GameBridge : IAutobackupGame
    {
        SaveInfo _autoBackupSave;
        string _autoBackupNoted;

        static string AutoBackupLedger { get { return LeaveModFolder == null ? null : Path.Combine(LeaveModFolder, "autobackups-made.txt"); } }
        static string AutoBackupPinFile { get { return LeaveModFolder == null ? null : Path.Combine(LeaveModFolder, "autobackup-pins.txt"); } }
        static string AutoBackupAreaFile { get { return LeaveModFolder == null ? null : Path.Combine(LeaveModFolder, "autobackup-areas.txt"); } }

        string AutoBackupFolder()
        {
            string folder = SaveFolderOverride ?? Path.Combine(Kingmaker.Utility.ApplicationPaths.persistentDataPath, SaveManager.SaveFolderName);
            return Path.GetFullPath(folder);
        }

        public bool QuietForBackup { get { return !_saving && QuietMoment && !Game.Instance.SaveManager.CommitInProgress; } }

        public bool BeginAutoBackup(string saveName)
        {
            if (_saving || !QuietMoment || Game.Instance.SaveManager.CommitInProgress) return false;
            SaveInfo made = Game.Instance.SaveManager.CreateNewSave(saveName);
            _autoBackupSave = made; _autoBackupNoted = null;
            _saving = true;
            _savingSince = Time.realtimeSinceStartup;
            try { Game.Instance.SaveGame(made, () => { _saving = false; }); }
            catch { _saving = false; _autoBackupSave = null; throw; }
            return true;
        }

        /// <summary>The file the last backup was written to (looked for by name, as the solo backup does), noted as the mod's own once found.</summary>
        public string LastAutoBackupPath
        {
            get
            {
                try
                {
                    if (_autoBackupSave == null) return null;
                    string path = DlcsaveWrittenPath(_autoBackupSave);
                    if (path == null) return null;
                    path = Path.GetFullPath(path);
                    string ledger = AutoBackupLedger;
                    if (ledger != null && _autoBackupNoted != path) { Autobackup.NoteMade(ledger, path); _autoBackupNoted = path; }
                    return path;
                }
                catch (Exception) { return null; }
            }
        }

        public int Chapter
        {
            get
            {
                try { return Game.Instance.Player != null ? Game.Instance.Player.Chapter : 0; }
                catch (Exception) { return 0; }
            }
        }

        public int KingdomDay
        {
            get
            {
                try { return KingdomState.Founded ? KingdomState.Instance.CurrentDay : -1; }
                catch (Exception) { return -1; }
            }
        }

        public IList<string> ExtraBossAreas { get { return Autobackup.ReadAreaFile(AutoBackupAreaFile); } }

        /// <summary>The backups on disk: manual saves of the exact name and file pattern in the folder used now, from the game's own list.</summary>
        public List<CoopSaveRules.Entry> AutoBackups()
        {
            var entries = new List<CoopSaveRules.Entry>();
            var manager = Game.Instance.SaveManager;
            manager.UpdateSaveListIfNeeded(false);
            string folder = AutoBackupFolder();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // Second review pass (2026-12-08): the game keeps every campaign's saves in one folder, so only this campaign's
            // backups count (SaveInfo.GameId against Player.GameId, both read in the 2.1.7b assembly). Otherwise restore can
            // load another campaign's newest backup for everyone, and tidying deletes another campaign's backups.
            string campaign = CampaignIdOrNull();
            foreach (SaveInfo save in manager)
            {
                if (save == null || string.IsNullOrEmpty(save.FolderName)) continue;
                if (!string.IsNullOrEmpty(campaign) && !string.Equals(save.GameId, campaign, StringComparison.Ordinal)) continue;
                string full;
                try { full = Path.GetFullPath(save.FolderName); } catch (Exception) { continue; }
                if (!seen.Add(full)) continue;
                if (!Autobackup.IsBackupName(save.Name)) continue;
                if (!string.Equals(Path.GetDirectoryName(full), folder, StringComparison.OrdinalIgnoreCase)) continue;
                entries.Add(new CoopSaveRules.Entry { Path = full, Name = save.Name ?? "", Manual = save.Type == SaveInfo.SaveType.Manual, Time = save.SystemSaveTime });
            }
            return entries;
        }

        public int TidyAutoBackups()
        {
            string ledger = AutoBackupLedger;
            if (ledger == null) return 0;
            var manager = Game.Instance.SaveManager;
            var byPath = new Dictionary<string, SaveInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (SaveInfo save in manager)
            {
                if (save == null || string.IsNullOrEmpty(save.FolderName)) continue;
                try { byPath[Path.GetFullPath(save.FolderName)] = save; } catch (Exception) { }
            }
            int removed = 0;
            var gone = new List<string>();
            foreach (CoopSaveRules.Entry old in Autobackup.ToRemove(AutoBackups(), AutoBackupFolder(), CoopSaveRules.ReadMade(ledger), LoadedSavePath, ReadPins()))
            {
                SaveInfo save;
                if (!File.Exists(old.Path) || !byPath.TryGetValue(old.Path, out save)) continue;
                Log("Co-op: removing old backup '" + old.Name + "' (" + Path.GetFileName(old.Path) + ", " + old.Time.ToString("yyyy-MM-dd HH:mm") + ")");
                manager.DeleteSave(save);
                gone.Add(old.Path);
                removed++;
            }
            // Runs after the new backup's file was seen on disk (Autobackupsession), so a missing file is one that is gone.
            try { Autobackup.PruneLedger(ledger, gone, File.Exists); } catch (Exception ex) { Once("ab-prune", "Co-op: could not prune the backup list (first time this session): " + ex.Message); }
            return removed;
        }

        static List<string> ReadPins() { return AutoBackupPinFile == null ? new List<string>() : CoopSaveRules.ReadMade(AutoBackupPinFile); }

        public string PinNewestAutoBackup(double maxAgeSeconds)
        {
            string file = AutoBackupPinFile;
            if (file == null) return null;
            CoopSaveRules.Entry newest = Autobackup.Newest(AutoBackups().Where(e => File.Exists(e.Path)), AutoBackupFolder());
            if (newest == null || (DateTime.Now - newest.Time).TotalSeconds > maxAgeSeconds) return null;
            List<string> pins = ReadPins();
            string full = Path.GetFullPath(newest.Path);
            if (pins.Contains(full, StringComparer.OrdinalIgnoreCase)) return null;
            pins.Add(full);
            foreach (string release in Autobackup.PinsToRelease(pins)) pins.Remove(release);
            SafeFile.Write(file, string.Join("\n", pins.ToArray()) + "\n");
            return Path.GetFileName(full);
        }

        /// <summary>Bot actions: "backup-now [rolling|chapter|boss|kingdom]" (host), "backup-restore" (host), "backup-list" (any copy). Null when not one of them.</summary>
        string BotAutobackupAction(string[] w, Session session)
        {
            if (w[0] == "backup-now") return session.BackupNow(w.Length > 1 ? w[1] : "rolling");
            if (w[0] == "backup-restore") return session.RestoreLastBackup();
            if (w[0] == "backup-list")
            {
                var mine = AutoBackups().Where(e => File.Exists(e.Path)).OrderByDescending(e => e.Time).ToList();
                foreach (CoopSaveRules.Entry e in mine) Log("Co-op: test bot: backup-list: " + Autobackup.Describe(e, DateTime.Now));
                string line = "backups " + mine.Count + " rolling " + mine.Count(e => Autobackup.KindOf(e.Name) == Autobackup.Kind.Rolling) + " pinned " + ReadPins().Count + " made " + session.BackupsMade + " restored " + session.RestoresDone + (mine.Count > 0 ? " newest " + Path.GetFileName(mine[0].Path) : "");
                string why = Autobackup.ListWhy(w.Skip(1).ToArray(), mine);
                return why == null ? "ok: " + line : "fail: " + why + " (" + line + ")";
            }
            return null;
        }
    }
}

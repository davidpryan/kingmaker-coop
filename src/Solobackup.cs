using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace KingmakerCoop
{
    /// <summary>Optional, next to IGame: a save that is not a "Coop sync" save, so the sync tidy-up (CoopSaveRules) never removes it.
    /// Implemented by GameBridge; a game without it gets an ordinary BeginSave.</summary>
    public interface IBackupGame
    {
        /// <summary>Start a save named <see cref="Solobackup.SaveName"/>. False when the game cannot save now.</summary>
        bool BeginBackupSave();
        /// <summary>Full path of the save the last BeginBackupSave started, or null.</summary>
        string LastBackupSavePath { get; }
    }

    /// <summary>
    /// Follow-up to #24 (switch "solobackup"), free of game types. After the host drops, this copy plays on alone; when it
    /// rejoins, the host's save replaces whatever it did alone. The session makes a co-op save of the solo progress just
    /// before it loads the host's save, and the mod window says where that backup is. The session part is in
    /// src/Session.cs (SoloBackup*); no host migration.
    /// </summary>
    public static class Solobackup
    {
        /// <summary>Less than this many seconds in a game alone is not worth a backup.</summary>
        public const double MinSoloSeconds = 20;
        /// <summary>The backup waits at most this long for a moment the game can save in; then the host's save is loaded without one.</summary>
        public const double WaitSeconds = 20;
        /// <summary>Back with the host this long and no save came: the solo play was not replaced, nothing is kept in mind.</summary>
        public const double GraceSeconds = 120;
        /// <summary>The name the game shows in its save list. Not matched by CoopSaveRules.IsOwnName: the sync tidy-up leaves these alone.</summary>
        public const string SaveName = "Coop solo backup";
        /// <summary>How many of these are kept (the newest); older ones are removed when the next backup starts.</summary>
        public const int Keep = 3;

        static readonly Regex NamePattern = new Regex(@"^Coop solo backup( [0-9]{1,5})?$");
        static readonly Regex FilePattern = new Regex(@"^Manual_[0-9]{1,6}_Coop_solo_backup(_[0-9]{1,5})?\.zks$");
        public static bool IsBackupName(string name) { return name != null && NamePattern.IsMatch(name); }
        public static bool IsBackupFileName(string file) { return file != null && FilePattern.IsMatch(file); }

        /// <summary>
        /// The older backups to remove, called when a new one is about to be made, so that with it at most <paramref name="keep"/>
        /// remain. Only manual saves of this exact name and file pattern, in <paramref name="folder"/>, that the mod noted as its own
        /// (<paramref name="madeByMod"/>), and never the save in play (<paramref name="loaded"/>, may be null).
        /// </summary>
        public static List<CoopSaveRules.Entry> ToRemove(IEnumerable<CoopSaveRules.Entry> saves, int keep, string folder, ICollection<string> madeByMod, string loaded)
        {
            var none = new List<CoopSaveRules.Entry>();
            if (saves == null || madeByMod == null || string.IsNullOrEmpty(folder)) return none;
            keep = Math.Max(1, Math.Min(keep, 1000));
            string dir = Full(folder), current = Full(loaded);
            var ours = new HashSet<string>(madeByMod.Select(Full).Where(p => p != null), StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var candidates = new List<CoopSaveRules.Entry>();
            foreach (CoopSaveRules.Entry e in saves)
            {
                string path = e == null ? null : Full(e.Path);
                if (path == null || !seen.Add(path)) continue;
                if (!e.Manual || !IsBackupName(e.Name) || !IsBackupFileName(Path.GetFileName(path))) continue;
                if (!string.Equals(Full(Path.GetDirectoryName(path)), dir, StringComparison.OrdinalIgnoreCase)) continue;
                if (!ours.Contains(path)) continue;
                if (current != null && string.Equals(path, current, StringComparison.OrdinalIgnoreCase)) continue;
                candidates.Add(e);
            }
            return candidates.OrderByDescending(e => e.Time).Skip(keep - 1).ToList();
        }

        /// <summary>Note a backup file as made by this mod (its own list; the file may not be complete yet, so it is not required to exist).</summary>
        public static void NoteMade(string ledger, string savePath)
        {
            List<string> lines = CoopSaveRules.ReadMade(ledger);
            string full = Full(savePath);
            if (full != null && !lines.Contains(full, StringComparer.OrdinalIgnoreCase)) lines.Add(full);
            SafeFile.Write(ledger, string.Join("\n", lines.ToArray()) + "\n");
        }

        static string Full(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try { return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
            catch (Exception) { return null; }
        }

        /// <summary>Is a backup due before the host's save is loaded? Only once per loss, only when this copy can save (IRecoverGame) and played alone long enough.</summary>
        public static bool Due(bool switchOn, bool canSave, bool tracking, bool alreadyBackedUp, double soloSeconds, double minSeconds)
        {
#if COOP_MUT
            if (Mut.On("solobackup_never")) return false;   // twin: the host's save replaces the solo progress with no backup
#endif
            return switchOn && canSave && tracking && !alreadyBackedUp && soloSeconds >= minSeconds;
        }

        /// <summary>Why <see cref="Due"/> says no ("" when it says yes), for one log line. Run D: solo-backup made none and the log could not say why.</summary>
        public static string WhyNot(bool switchOn, bool canSave, bool tracking, bool alreadyBackedUp, double soloSeconds, double minSeconds)
        {
            if (!switchOn) return "the switch solobackup is off";
            if (!canSave) return "this copy cannot save";
            if (!tracking) return "no host loss is being tracked (none since this copy was last in step, or the host's save already came back)";
            if (alreadyBackedUp) return "a backup was already made for this loss";
            if (soloSeconds < minSeconds) return "this copy played on alone only " + (int)soloSeconds + " s in a game (a backup needs " + (int)minSeconds + " s)";
            return "";
        }

        /// <summary>The line for the mod window and the log.</summary>
        public static string Notice(string file, bool made)
        {
            if (!made) return "You played on alone after the host dropped, and the host's save replaced that progress; no backup could be made in time.";
            return "You played on alone after the host dropped. Before the host's save replaced that progress your copy saved it"
                + (string.IsNullOrEmpty(file) ? "" : " as " + file) + " (named '"+SaveName+"' in the game's save list, Load Game; the newest "+Keep+" are kept); load it to continue from there.";
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
#if !COOP_STUBS
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UnitLogic.Class.LevelUp;
#endif
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Kingmaker.View.MapObjects;
using KingmakerCoop.Net;
using UnityEngine;
using UnityModManagerNet;
#if !COOP_STUBS
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.Controllers.Rest;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "leave" part (see the region comments). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
        #region leave
        // ---------------------------------------------------------------- leave: co-op saves in the real saves folder; "Save my logs"

        /// <summary>How many of this mod's own co-op saves stay in the real saves folder (when no save-folder override is set).</summary>
        public static int KeepCoopSaves = 5;
        /// <summary>The mod's own folder (Mods/KingmakerCoop): the list of saves the mod made, and the log bundles.</summary>
        public static string LeaveModFolder;
        /// <summary>Full path of the save the game last started to load (hook on Game.LoadGame); null until one is loaded.</summary>
        public static string LoadedSavePath;

        SaveInfo _tidyAfterCommit;
        readonly CoopSaveWait _tidyWait = new CoopSaveWait();

        /// <summary>
        /// The save's callback. The game writes a fresh copy of the SaveInfo it was given (SaveManager.SaveRoutine), so
        /// the one BeginSave holds has no file name; the file is looked for once the game has finished writing
        /// (CoopSaveWait: bounded, see DlcsaveWrittenPath). Seen in the first two-computer session: checking the given
        /// SaveInfo's file at once never found it, and no old co-op save was ever removed.
        /// </summary>
        void LeaveCoopSaveFinished(SaveInfo made)
        {
            if (SaveFolderOverride != null || made == null) return;
            _tidyAfterCommit = made;
            _tidyWait.Begin(Time.realtimeSinceStartup);
        }

        /// <summary>Every frame (from Tick): run the tidy-up once the game has finished writing the new co-op save and its file is there.</summary>
        void LeaveTick()
        {
            if (_tidyAfterCommit == null) return;
            var game = Game.Instance;
            bool writing = _saving || game == null || game.SaveManager == null || game.SaveManager.CommitInProgress;
            SaveInfo made = _tidyAfterCommit;
            string path = null;
            CoopSaveWait.Step step = _tidyWait.Poll(Time.realtimeSinceStartup, writing, () => (path = DlcsaveWrittenPath(made)) != null);
            if (step == CoopSaveWait.Step.Wait) return;
            _tidyAfterCommit = null;
            if (step != CoopSaveWait.Step.Ready) { Log("Co-op: " + (_tidyWait.Reason == "" ? "the co-op save was not followed" : _tidyWait.Reason) + "; no old co-op save removed this time (tried again after the next co-op save)"); return; }
            AfterCoopSaveDone(made, path);
        }

        static string CoopSaveLedger { get { return LeaveModFolder == null ? null : Path.Combine(LeaveModFolder, "coop-saves-made.txt"); } }

        /// <summary>Hook, prefix on Game.LoadGame(SaveInfo saveInfo): remember which save is in play, so it is never tidied away.</summary>
        public static void OnLoadGame(SaveInfo saveInfo)
        {
            if (saveInfo == null || string.IsNullOrEmpty(saveInfo.FolderName)) return;
            if (LoadBlockedHere(saveInfo)) { BlockedLoadNotRecorded("save in play"); return; }   // #19: the load does not happen
            try { LoadedSavePath = Path.GetFullPath(saveInfo.FolderName); } catch (Exception) { LoadedSavePath = null; }
            SavecompatNoteLoad(saveInfo.FolderName);   // thread "savecompat"
        }

        /// <summary>
        /// Called after a co-op save made by BeginSave has finished, in real play only (no save-folder override): note the
        /// file as the mod's own, then keep the newest KeepCoopSaves of the mod's own co-op saves and remove older ones.
        /// See CoopSaveRules for what may be removed; a manual or automatic save of the player's is never a candidate.
        /// </summary>
        void AfterCoopSaveDone(SaveInfo made, string path)
        {
            if (made != null) SavecompatStamp(path);   // thread "savecompat": which build made it (test copies too)
            if (SaveFolderOverride != null || made == null) return;
            try
            {
                if (path == null || !File.Exists(path) || new FileInfo(path).Length == 0) { Log("Co-op: the new co-op save is not on disk; no old co-op save removed"); return; }
                string ledger = CoopSaveLedger;
                if (ledger == null) return;
                CoopSaveRules.NoteMade(ledger, path);
                string cut = FeatureSwitches.On(FeatureSwitches.DiskRoom) ? Saveroom.Incomplete(path) : null;
                if (cut != null) { Log("Co-op: the new co-op save was not written completely (" + cut + "; a full disk?); no old co-op save removed"); return; }   // #398
                if (!CoopSaveRules.IsOwnName(made.Name) || !CoopSaveRules.IsOwnFileName(Path.GetFileName(path)))
                {
                    Once("leave.pattern", "Co-op: the new co-op save is named '" + made.Name + "' (" + Path.GetFileName(path) + "), not the expected pattern; no old co-op save removed");
                    return;
                }
                string folder = Path.GetDirectoryName(path);
                string usual = Path.GetFullPath(Path.Combine(Kingmaker.Utility.ApplicationPaths.persistentDataPath, SaveManager.SaveFolderName));
                if (!string.Equals(usual.TrimEnd('/', '\\'), folder.TrimEnd('/', '\\'), StringComparison.OrdinalIgnoreCase))
                {
                    Once("leave.folder", "Co-op: the new co-op save is not in the usual saves folder (" + folder + "); no old co-op save removed");
                    return;
                }
                if (LoadedSavePath == null)
                {
                    Once("leave.loaded", "Co-op: old co-op saves are kept for now: the save in play is not known (the mod was reloaded after it was loaded)");
                    return;
                }
                var manager = Game.Instance.SaveManager;
                manager.UpdateSaveListIfNeeded(false);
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
                foreach (CoopSaveRules.Entry old in CoopSaveRules.ToRemove(entries, KeepCoopSaves, folder, CoopSaveRules.ReadMade(ledger), path, LoadedSavePath))
                {
                    if (!File.Exists(old.Path)) continue;
                    Log("Co-op: removing old co-op save '" + old.Name + "' (" + Path.GetFileName(old.Path) + ", " + old.Time.ToString("yyyy-MM-dd HH:mm") + "); keeping the newest " + KeepCoopSaves);
                    manager.DeleteSave(byPath[old.Path]);
                }
            }
            catch (Exception ex) { Log("Co-op: could not tidy old co-op saves: " + ex.Message); }
        }

        volatile string _logBundle = "";
        volatile bool _logBundleBusy;
        /// <summary>Where the last "Save my logs" went, or what went wrong ("" before the first).</summary>
        public string LogBundleResult { get { return _logBundleBusy ? "Saving the logs..." : _logBundle; } }

        /// <summary>
        /// "Save my logs": the game's Unity log (Player.log, or output_log.txt on older setups), the game's own logs if any,
        /// Unity Mod Manager's log and this mod's logs, copied into Mods/KingmakerCoop/logs/coop-logs-&lt;date-time&gt;.zip.
        /// Only .log, .txt and .bbx (session recording) files are taken (never saves). Paths are found here; the copying runs on a worker thread.
        /// </summary>
        public void SaveLogs(string about)
        {
            if (_logBundleBusy) return;
            try { SaveLogsStart(about); }
            catch (Exception ex) { _logBundleBusy = false; _logBundle = "Could not save the logs: " + ex.Message; }   // #393: never in the player's way
        }

        /// <summary>
        /// The files of "Save my logs" (name in the zip -> file), game logs first: the game's Unity log and own logs, Unity
        /// Mod Manager's log, this mod's logs of the last three days, difference and other reports, then recordings.
        /// Main thread (paths only; nothing is read). Also the playtest report's bundle (GameBridge.Playreport.cs).
        /// </summary>
        /// <summary>
        /// Where the logs are, read on the main thread (Unity's Application values may not be read from a worker).
        /// LogSourcesAt then lists the files from these on any thread (soak 2026-12-16: a problem report's file listing on the
        /// main thread held a frame for 80-400 ms on every copy at each drop).
        /// </summary>
        internal sealed class LogPlaces
        {
            public string Console, Company = "Owlcat Games", Product = "Pathfinder Kingmaker", Persistent, GamePersistent, UmmLog, UmmFolder;
        }

        LogPlaces ReadLogPlaces()
        {
            var p = new LogPlaces();
            try { p.Console = UnityEngine.Application.consoleLogPath; } catch (Exception) { }
            try { p.Company = UnityEngine.Application.companyName; p.Product = UnityEngine.Application.productName; } catch (Exception) { }
            try { p.Persistent = UnityEngine.Application.persistentDataPath; } catch (Exception) { }
            try { p.GamePersistent = Kingmaker.Utility.ApplicationPaths.persistentDataPath; } catch (Exception) { }
            try
            {
                Type logger = typeof(UnityModManager).GetNestedType("Logger", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                System.Reflection.FieldInfo field = logger == null ? null : logger.GetField("filepath", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                p.UmmLog = field == null ? null : field.GetValue(null) as string;
                p.UmmFolder = Path.GetDirectoryName(typeof(UnityModManager).Assembly.Location);
            }
            catch (Exception) { }
            return p;
        }

        /// <summary>Main thread: the places, the autonomy file brought up to date, then the listing.</summary>
        List<KeyValuePair<string, string>> LogSources(string logs, out string recordingNotes)
        {
            LogPlaces places = ReadLogPlaces();
            AutonomyWriteForLogs();
            return LogSourcesAt(logs, places, out recordingNotes, Log);
        }

        /// <summary>Any thread: no game or Unity calls; `log` may be null (a worker must not log).</summary>
        List<KeyValuePair<string, string>> LogSourcesAt(string logs, LogPlaces places, out string recordingNotes, Action<string> log)
        {
            var sources = new List<KeyValuePair<string, string>>();   // name in the zip -> file
            Action<string, string> add = (prefix, file) =>
            {
                try
                {
                    if (string.IsNullOrEmpty(file)) return;
                    string full = Path.GetFullPath(file);
                    string ext = Path.GetExtension(full).ToLowerInvariant();
                    if ((ext != ".log" && ext != ".txt" && ext != ".bbx") || !File.Exists(full)) return;   // .bbx: session recordings (thread "blackbox")
                    if (sources.Any(s => string.Equals(s.Value, full, StringComparison.OrdinalIgnoreCase))) return;
                    string name = prefix + "/" + Path.GetFileName(full);
                    for (int n = 2; sources.Any(s => s.Key == name); n++) name = prefix + "/" + n + "-" + Path.GetFileName(full);
                    sources.Add(new KeyValuePair<string, string>(name, full));
                }
                catch (Exception) { }
            };
            string[] gameLogs = { "Player.log", "Player-prev.log", "output_log.txt", "GameLog.txt", "GameLogFull.txt", "GameLogPrev.txt" };
            Action<string> addFolder = dir => { try { if (!string.IsNullOrEmpty(dir)) foreach (string f in gameLogs) add("game", Path.Combine(dir, f)); } catch (Exception) { } };
            string console = places.Console;
            add("game", console);
            if (!string.IsNullOrEmpty(console)) addFolder(Path.GetDirectoryName(console));
            string company = places.Company, product = places.Product;
            string home = Environment.GetEnvironmentVariable("HOME") ?? Environment.GetEnvironmentVariable("USERPROFILE") ?? "";
            if (home != "")
            {
                addFolder(Path.Combine(Path.Combine(home, "Library/Logs"), Path.Combine(company, product)));   // macOS, Unity 2018.4
                addFolder(Path.Combine(home, "Library/Logs/Unity"));                                            // macOS, older Unity
                addFolder(Path.Combine(Path.Combine(home, "AppData/LocalLow"), Path.Combine(company, product))); // Windows
                addFolder(Path.Combine(Path.Combine(home, ".config/unity3d"), Path.Combine(company, product)));  // Linux
            }
            addFolder(places.Persistent);
            addFolder(places.GamePersistent);
            // Unity Mod Manager's log: its Logger.filepath, else Log.txt next to its own assembly.
            add("unitymodmanager", places.UmmLog);
            if (places.UmmFolder != null) add("unitymodmanager", Path.Combine(places.UmmFolder, "Log.txt"));
            // This mod's own logs from the last three days (both copies when two run on one machine), newest first.
            try
            {
                foreach (FileInfo f in new DirectoryInfo(logs).GetFiles("coop-*.log").Where(f => f.LastWriteTime > DateTime.Now.AddDays(-3)).OrderByDescending(f => f.LastWriteTimeUtc).Take(12))
                    add("mod", f.FullName);
            }
            catch (Exception) { }
            RecoverAddDiffReports(logs, add);
            AutonomyAddReports(logs, add);
            PrecheckAddReports(logs, add);
            recordingNotes = BlackboxAddReports(logs, add, log);
            return sources;
        }

        void SaveLogsStart(string about)
        {
            string logs = LeaveModFolder != null ? Path.Combine(LeaveModFolder, "logs") : LogFolder;
            if (logs == null) { _logBundle = "Could not save the logs: the mod's folder is not known"; return; }
            string recordingNotes;
            List<KeyValuePair<string, string>> sources = LogSources(logs, out recordingNotes);

            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string target = Path.Combine(logs, "coop-logs-" + stamp + ".zip");
            about = (about ?? "") + Guard.Book.ReportText() + recordingNotes + LogScrub.AboutNote();
            _logBundleBusy = true;
            Log("Co-op: saving logs (" + sources.Count + " files) to " + target);
            LogfileFlush();   // #153: the log is buffered now; the zip must get every line written so far
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try { _logBundle = WriteLogBundle(logs, target, stamp, sources, about); }
                catch (Exception ex) { _logBundle = "Could not save the logs: " + ex.Message; }
                finally { _logBundleBusy = false; }
            });
        }

        /// <summary>
        /// Worker thread: no game or Unity calls here. #393: streamed into the zip a piece at a time, with limits per file
        /// and in all (LogBundle in src/Session.cs); never throws. #79/#277: every text copy and about.txt through LogScrub.Clean.
        /// </summary>
        static string WriteLogBundle(string logs, string target, string stamp, List<KeyValuePair<string, string>> sources, string about)
        {
            return LogBundle.Write(logs, target, stamp, sources, about, LogScrub.Clean);
        }
        #endregion
    }
}

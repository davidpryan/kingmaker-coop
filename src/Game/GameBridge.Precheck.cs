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
    // Part of GameBridge: the "precheck" part, "Check before playing". The rules and the exchange between the copies
    // are game-free (PrecheckRules, PrecheckExchange in Session.cs); this part collects this copy's facts from the
    // game, Unity Mod Manager and the mod folder, writes each result to logs/precheck-<time>.txt (taken along by
    // "Save my logs"), and gives the test bot "precheck", "precheck-result" and "precheck-expect <ready|words>".
    public partial class GameBridge
    {
        #region precheck
        /// <summary>From Main: hooks installed and wanted.</summary>
        public static Func<int[]> PrecheckHooks;
        /// <summary>From Main: Steam's state, "ready", "waiting" or "unavailable: why".</summary>
        public static Func<string> PrecheckSteam;
        /// <summary>From Main: the mod's folder (Mods/KingmakerCoop).</summary>
        public static string PrecheckModFolder;

        PrecheckExchange _precheck;
        PrecheckAuto _precheckAuto;   // switch "precheckauto" (src/Precheckauto.cs)
        RulesWatch _rulesWatch;   // switch "ruleswatch" (src/Ruleswatch.cs)
        bool _precheckAutoBot;
        Session _precheckSession;
        string _precheckBuild;
        string _precheckFile = "";

        /// <summary>The exchange for the current session object (the window reads its result).</summary>
        public PrecheckExchange PrecheckNow
        {
            get
            {
                if (Session == null) return null;
                if (_precheck == null || _precheckSession != Session)
                {
                    _precheckSession = Session;
                    _precheck = new PrecheckExchange(Session, () => Time.realtimeSinceStartup) { LocalFacts = PrecheckFacts, Finished = PrecheckFinished };
                    PrecheckExchange made = _precheck;
                    _precheckAuto = new PrecheckAuto(Session, () => made, () => Time.realtimeSinceStartup)
                    {
                        Allowed = () => _precheckAutoBot || !BotspawnBotIsRunning(),   // a test bot run: only when its script asks (precheck-auto on)
                        Log = line => Log(line)
                    };
                    _rulesWatch = new RulesWatch(Session, () => made, () => Time.realtimeSinceStartup, () => RuleswatchRules.Print(RulesFacts()))
                    {
                        Allowed = () => _precheckAutoBot || !BotspawnBotIsRunning(),   // as precheckauto: a bot run only when its script asks
                        Log = line => Log(line)
                    };
                }
                return _precheck;
            }
        }

        /// <summary>The window's button (and the bot). False when a check is already running.</summary>
        public bool PrecheckStart(bool botRun)
        {
            PrecheckExchange x = PrecheckNow;
            return x != null && x.Start(botRun);
        }

        /// <summary>Where the newest result was written ("" before the first).</summary>
        public string PrecheckFile { get { return _precheckFile; } }

        /// <summary>From OnGameMessage: true for the "precheck." topics.</summary>
        bool PrecheckMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic == null || !topic.StartsWith("precheck.", StringComparison.Ordinal)) return false;
            PrecheckExchange x = PrecheckNow;
            if (x != null) x.OnMessage(topic, v, fromPlayer);
            return true;
        }

        /// <summary>From Tick: ends a run whose answers are late.</summary>
        void PrecheckTick()
        {
            if (_precheck != null && _precheck.Running) _precheck.Tick();
            if (Session != null && Session.Mode == SessionMode.Host) { PrecheckExchange x = PrecheckNow; if (x != null && _precheckAuto != null) _precheckAuto.Tick(); }
            if (Session != null && Session.Mode != SessionMode.Offline && InGame) { PrecheckExchange x = PrecheckNow; if (x != null && _rulesWatch != null) _rulesWatch.Tick(); }   // switch "ruleswatch"
        }

        /// <summary>
        /// For the merger: problems other threads know about that should stop "Ready" (features switched off by the
        /// "switches" thread, guard trips from the "guard" thread), one short line each. Empty on this branch.
        /// </summary>
        List<string> PrecheckSwitchAndGuardProblems()
        {
            var problems = new List<string>();
            // Switched-off parts are not an error, but both players should know (and normally have the same set).
            var off = FeatureSwitches.UserOffNames();   // the ones off for this run are the game build check's line (hookcheck)
            if (off.Count > 0) problems.Add("features switched off here: " + string.Join(", ", off.ToArray()) + " (Features section; 'All on' to restore)");
            foreach (string trip in PrecheckGuardTrips()) problems.Add(trip);
            return problems;
        }

        /// <summary>The guard's currently paused kinds of automatic action, one line each.</summary>
        List<string> PrecheckGuardTrips()
        {
            var l = new List<string>();
            try { if (Guard.Book != null) foreach (string line in Guard.Book.WindowLines()) if (line.StartsWith("Guard: paused") || line.StartsWith("Guard: off")) l.Add(line); } catch (Exception) { }
            return l;
        }

        /// <summary>
        /// Weak-spot item 9 (switch "ruleswatch"): only the rules settings of PrecheckFacts, cheap enough to read every
        /// few seconds (no build hash, content or disk): language, turn-based, auto end of turn, difficulty, auto-pause.
        /// </summary>
        Dictionary<string, string> RulesFacts()
        {
            var v = new Dictionary<string, string>();
            v["lang"] = PrecheckLanguage();
            bool? tb, autoend;
            PrecheckTurnSettings(out tb, out autoend);
            v["tb"] = tb == null ? "" : tb.Value ? "on" : "off";
            v["autoend"] = autoend == null ? "" : autoend.Value ? "on" : "off";
            PrecheckDifficulty(v);
            PrecheckAutopause(v);
            return v;
        }

        /// <summary>The state summary's info.rules key (src/Ruleswatch.cs). Nothing when the switch is off.</summary>
        void RuleswatchDigestKeys(Dictionary<string, string> d)
        {
            if (!FeatureSwitches.On(FeatureSwitches.RulesWatch)) return;
            var v = new Dictionary<string, string>();
            PrecheckDifficulty(v);
            d[RuleswatchRules.RulesKey] = RuleswatchRules.StateValue(v);
        }

        /// <summary>
        /// Test bot (switch "ruleswatch"): "rules-set encumbrance toggle|on|off" changes this copy's "weight slows the
        /// party" option as the game's options screen does (SettingsEntityBool.CurrentValue: it also writes this
        /// copy's settings file, so a scenario toggles it back); "rules-watch" reports the watch's counts,
        /// "rules-watch expect &lt;n&gt;" passes once this copy started at least n runs for a change. Null for other words.
        /// </summary>
        string RuleswatchBotAction(string[] w, Session session)
        {
            if (w == null || w.Length == 0) return null;
            if (w[0] == "rules-set")
            {
                if (w.Length < 3 || w[1] != "encumbrance" || (w[2] != "toggle" && w[2] != "on" && w[2] != "off")) return "fail: rules-set encumbrance toggle|on|off";
                var root = PrecheckSettingsRoot();
                if (root == null || root.EncumbranceSlowdown == null) return "fail: the game's settings are not readable here";
                bool was = root.EncumbranceSlowdown.CurrentValue;
                bool now = w[2] == "toggle" ? !was : w[2] == "on";
                root.EncumbranceSlowdown.CurrentValue = now;
                return "ok: weight slows the party " + (was ? "on" : "off") + " -> " + (root.EncumbranceSlowdown.CurrentValue ? "on" : "off");
            }
            if (w[0] != "rules-watch") return null;
            if (PrecheckNow == null || _rulesWatch == null) return "fail: no session object";
            RulesWatch rw = _rulesWatch;
            string state = "change runs " + rw.ChangeRuns + ", rechecks " + rw.Rechecks + ", last change " + (rw.LastChange == "" ? "(none)" : rw.LastChange);
            if (w.Length > 1 && w[1] == "expect")
            {
                int want;
                if (w.Length < 3 || !int.TryParse(w[2], out want)) return "fail: rules-watch expect <change runs at least>";
                return rw.ChangeRuns >= want ? "ok: " + state : "fail: " + state;
            }
            return "ok: " + state;
        }

        Dictionary<string, string> PrecheckFacts()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var v = new Dictionary<string, string>();
            v["mod"] = ModVersionText ?? "";
            v["build"] = PrecheckBuildHash();
            v["protocol"] = Protocol.Version.ToString(inv);
            try { v["umm"] = UnityModManager.version != null ? UnityModManager.version.ToString() : ""; } catch (Exception) { v["umm"] = ""; }
            v["lang"] = PrecheckLanguage();
            bool? tb, autoend;
            PrecheckTurnSettings(out tb, out autoend);
            v["tb"] = tb == null ? "" : tb.Value ? "on" : "off";
            v["autoend"] = autoend == null ? "" : autoend.Value ? "on" : "off";
            PrecheckDifficulty(v);   // issue #150
            PrecheckAutopause(v);   // issue #217 step 3 (GameBridge.Autopause.cs)
            try { v["dlc"] = string.Join(",", DlcsaveDlcs().ToArray()); v["dlcwhy"] = string.Join("\n", DlcsaveReasons().ToArray()); }
            catch (Exception) { v["dlc"] = ""; v["dlcwhy"] = ""; }
            PrecheckContent(v);   // issue #43
            try
            {
                int[] hooks = PrecheckHooks != null ? PrecheckHooks() : null;
                if (hooks != null && hooks.Length == 2) { v["hooks.installed"] = hooks[0].ToString(inv); v["hooks.wanted"] = hooks[1].ToString(inv); }
            }
            catch (Exception) { }
            string steam = "";
            try { steam = PrecheckSteam != null ? PrecheckSteam() ?? "" : ""; } catch (Exception) { }
            v["steamok"] = steam == "ready" ? "1" : "0";
            v["steam"] = steam == "ready" ? "signed in" : steam == "waiting" ? "waiting for the game to start Steam" : steam == "" ? "state unknown" : steam;
            string folder = PrecheckModFolder ?? LeaveModFolder ?? "";
            string auto = folder == "" ? "" : Path.Combine(folder, "autotest");
            v["botfile"] = auto != "" && File.Exists(Path.Combine(auto, "enable.txt")) ? "1" : "";
            v["lag"] = "";
            try
            {
                string lag = auto == "" ? "" : Path.Combine(auto, "lag.txt");
                if (lag != "" && File.Exists(lag))
                {
                    string text = (File.ReadAllText(lag) ?? "").Trim().Replace("\r", " ").Replace("\n", " ");
                    v["lag"] = text == "" ? "(empty file)" : text.Length > 40 ? text.Substring(0, 40) : text;
                }
            }
            catch (Exception ex) { v["lag"] = "(unreadable: " + ex.Message + ")"; }
            v["savefolder"] = SaveFolderOverride ?? "";
            v["diskmb"] = PrecheckFreeMb(PrecheckSavePath() ?? folder).ToString(inv);
            v["os"] = OsWord();
            try { v["game"] = GameVersion ?? ""; } catch (Exception) { v["game"] = ""; }   // #471: compared in Check before playing
            HookcheckFacts(v);   // thread "hookcheck"
            ForeignFacts(v);   // issue #44
            try { v["extra"] = string.Join("\n", PrecheckSwitchAndGuardProblems().Where(p => !string.IsNullOrEmpty(p)).ToArray()); } catch (Exception) { v["extra"] = ""; }
            return v;
        }

        /// <summary>
        /// A short fingerprint of this build: the first 8 hex digits of the SHA-256 of the loaded KingmakerCoop.dll
        /// (its file; the copy in the mod folder when the mod manager loaded it from memory). "" when neither is readable.
        /// </summary>
        public string BuildFingerprint() { return PrecheckBuildHash(); }

        string PrecheckBuildHash()
        {
            if (_precheckBuild != null) return _precheckBuild;
            string hash = "";
            try
            {
                System.Reflection.Assembly me = typeof(GameBridge).Assembly;
                string file = "";
                try { file = me.Location; } catch (Exception) { }
                if (string.IsNullOrEmpty(file) || !File.Exists(file))
                {
                    string folder = PrecheckModFolder ?? LeaveModFolder ?? "";
                    // Under Unity Mod Manager the assembly is loaded from a copy and, after a reload, renamed: use the
                    // file in the mod folder (seen in the game: the fingerprint "could not be read").
                    file = folder == "" ? "" : Path.Combine(folder, "KingmakerCoop.dll");
                }
                if (file != "" && File.Exists(file))
                    using (var sha = System.Security.Cryptography.SHA256.Create())
                    {
                        byte[] h = sha.ComputeHash(File.ReadAllBytes(file));
                        hash = BitConverter.ToString(h, 0, 4).Replace("-", "").ToLowerInvariant();
                    }
            }
            catch (Exception ex) { Once("precheck-hash", "Co-op: could not read this build's fingerprint: " + ex.Message); }
            _precheckBuild = hash;
            return hash;
        }

        string _precheckBp = "";
        int _precheckBpCount = -1;
        int _precheckBpFake;

        /// <summary>
        /// Issue #43: this copy's other mods and a fingerprint of the game's blueprint library (the ids in
        /// ResourcesLibrary.LibraryObject.BlueprintsByAssetId). Computed again only when the number of blueprints
        /// changes; the time it took is logged. Report only.
        /// </summary>
        void PrecheckContent(Dictionary<string, string> v)
        {
            v["mods"] = ""; v["modsn"] = ""; v["bp"] = "";
            try { List<string> mods = OtherMods; v["mods"] = string.Join("\n", mods.ToArray()); v["modsn"] = mods.Count.ToString(System.Globalization.CultureInfo.InvariantCulture); }
            catch (Exception ex) { Once("precheck-mods", "Co-op: could not list the other mods for the check: " + ex.Message); }
            try
            {
                ICollection<string> ids = PrecheckBlueprintIds();
                if (ids != null && ids.Count > 0)
                {
                    if (ids.Count != _precheckBpCount)
                    {
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        _precheckBp = ContentRules.Fingerprint(ids);
                        _precheckBpCount = ids.Count;
                        Log("Co-op: game content fingerprint " + _precheckBp + " (" + sw.ElapsedMilliseconds + " ms)");
                    }
                    v["bp"] = ContentRules.Faked(_precheckBp, _precheckBpFake);
                }
            }
            catch (Exception ex) { Once("precheck-bp", "Co-op: could not fingerprint the game's content for the check: " + ex.Message); }
        }

#if !COOP_STUBS
        static ICollection<string> PrecheckBlueprintIds()
        {
            LibraryScriptableObject library = ResourcesLibrary.LibraryObject;
            Dictionary<string, BlueprintScriptableObject> all = library != null ? library.BlueprintsByAssetId : null;
            return all != null ? all.Keys : null;
        }
#else
        static ICollection<string> PrecheckBlueprintIds() { return null; }
#endif

        static string PrecheckSavePath()
        {
            if (SaveFolderOverride != null) return SaveFolderOverride;
            try { return Game.Instance != null && Game.Instance.SaveManager != null ? Game.Instance.SaveManager.SavePath : null; }
            catch (Exception) { return null; }
        }

        /// <summary>#398: the same, for the session's checks before a save is made, sent or stored.</summary>
        public static long FreeMbOf(string folder) { return PrecheckFreeMb(folder); }

        /// <summary>Free megabytes on the drive holding this folder (the drive with the longest matching root), -1 unknown.</summary>
        static long PrecheckFreeMb(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return -1;
            try
            {
                string full = Path.GetFullPath(folder);
                DriveInfo best = null;
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    string root;
                    // macOS lists volumes (/, /System/Volumes/Data...) that report 0 free; seen in the game as "0 MB free"
                    // on a Mac with 24 GB free. Volumes reporting nothing free are not used.
                    try { if (!d.IsReady || d.AvailableFreeSpace <= 0) continue; root = d.RootDirectory.FullName; } catch (Exception) { continue; }
                    if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                    if (best == null || root.Length > best.RootDirectory.FullName.Length) best = d;
                }
                return best == null ? -1 : best.AvailableFreeSpace / (1024L * 1024L);
            }
            catch (Exception) { return -1; }
        }

#if !COOP_STUBS
        static string PrecheckLanguage()
        {
            try { return Kingmaker.Localization.LocalizationManager.CurrentLocale.ToString(); }
            catch (Exception) { return ""; }
        }

        static void PrecheckTurnSettings(out bool? turnBased, out bool? autoEndTurn)
        {
            turnBased = TurnBasedSetting();
            autoEndTurn = AutoEndTurnSetting();
        }

        /// <summary>
        /// Issue #150: the difficulty options as this computer's settings have them now (GameDifficulty.ExtractFromSettings,
        /// the same entries the game's own getters read), and whether the loaded campaign's difficulty is custom
        /// (then loading a save does not set them). Report only: nothing is changed.
        /// </summary>
        void PrecheckDifficulty(Dictionary<string, string> v)
        {
            v[DifficultyRules.ValuesKey] = ""; v[DifficultyRules.ModeKey] = "";
            try
            {
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                Kingmaker.Blueprints.GameDifficulties.GameDifficultySettings d = GameDifficulty.ExtractFromSettings();
                if (d != null)
                    v[DifficultyRules.ValuesKey] = DifficultyRules.Format(
                        "enemy", d.EnemyDifficulty.ToString(), "stats", d.StatsAdjustmentsType.ToString(), "damage", d.DamageToParty.ToString("0.##", inv),
                        "crits", d.CritsOnParty.ToString(), "deathdoor", d.DeathDoorCondition ? "on" : "off", "truedeath", d.TrueDeath ? "on" : "off",
                        "restheal", d.RemoveNegativeEffectsOnRest ? "on" : "off", "encumbrance", d.EncumbranceSlowdown ? "on" : "off", "autolevel", d.AutoLevelup.ToString());
            }
            catch (Exception ex) { Once("precheck-difficulty", "Co-op: could not read the difficulty options for the check: " + ex.Message); }
            // #270: the kingdom options (SettingsRoot.Instance: KingdomManagementMode and KingdomDifficulty are
            // SettingsEntityDropdownEnumKingdomDifficulty, CurrentValue a Kingmaker.UI.SettingsUI.KingdomDifficulty:
            // Auto, Easy, Normal, Hard, Story; EternalKingdom a SettingsEntityBool). Each in its own try.
            var kingdom = new List<string>();
            var root = PrecheckSettingsRoot();
            if (root != null)
            {
                try { if (root.KingdomManagementMode != null) { kingdom.Add(DifficultyRules.KingdomMode); kingdom.Add(root.KingdomManagementMode.CurrentValue.ToString()); } } catch (Exception) { }
                try { if (root.KingdomDifficulty != null) { kingdom.Add(DifficultyRules.KingdomDiff); kingdom.Add(root.KingdomDifficulty.CurrentValue.ToString()); } } catch (Exception) { }
                try { if (root.EternalKingdom != null) { kingdom.Add(DifficultyRules.Eternal); kingdom.Add(root.EternalKingdom.CurrentValue ? "on" : "off"); } } catch (Exception) { }
            }
            if (kingdom.Count > 0)
            {
                string k = DifficultyRules.Format(kingdom.ToArray());
                v[DifficultyRules.ValuesKey] = v[DifficultyRules.ValuesKey] == "" ? k : v[DifficultyRules.ValuesKey] + ";" + k;
            }
            try
            {
                Player player = Game.Instance != null ? Game.Instance.Player : null;
                Kingmaker.Blueprints.GameDifficulties.BlueprintGameDifficulty bp = player != null && player.Difficulty != null ? player.Difficulty.Blueprint : null;
                if (bp != null) v[DifficultyRules.ModeKey] = bp.IsCustomMode ? DifficultyRules.Custom : (DifficultyRules.NamedPrefix + " " + (bp.name ?? "")).Trim();
            }
            catch (Exception) { }
        }

        static Kingmaker.UI.SettingsUI.SettingsRoot.SettingsListScreen PrecheckSettingsRoot()
        {
            try { return Kingmaker.UI.SettingsUI.SettingsRoot.Instance; } catch (Exception) { return null; }
        }
#else
        void PrecheckDifficulty(Dictionary<string, string> v) { }
        static string PrecheckLanguage() { return ""; }
        static void PrecheckTurnSettings(out bool? turnBased, out bool? autoEndTurn) { turnBased = null; autoEndTurn = null; }
#endif

        void PrecheckFinished(PrecheckExchange x)
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string header = "Check before playing, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " (" + Logfile.ZoneText(DateTimeOffset.Now) + ")" + " - " + (Session == null ? "" : Session.Mode.ToString())
                + (x.BotRun ? " (asked by the test bot)" : "") + Environment.NewLine + "OK = fine, -- = for information, !! = to fix";
            string text = LogScrub.Clean(x.Text(header));   // #79
            string where = "";
            try
            {
                string logs = LeaveModFolder != null ? Path.Combine(LeaveModFolder, "logs") : LogFolder;
                if (!string.IsNullOrEmpty(logs))
                {
                    Directory.CreateDirectory(logs);
                    string file = Path.Combine(logs, "precheck-" + stamp + ".txt");
                    File.WriteAllText(file, text);
                    where = "logs/" + Path.GetFileName(file);
                    _precheckFile = where;
                }
            }
            catch (Exception ex) { Once("precheck-write", "Co-op: could not write the check's result: " + ex.Message); }
            Log("Co-op: check before playing: " + x.Summary + (where == "" ? "" : " (" + where + ")"));
            if (_precheckAuto != null && x == _precheck) _precheckAuto.OnFinished(x);   // switch "precheckauto": an automatic run's problems go to the window
            if (_rulesWatch != null && x == _precheck) _rulesWatch.OnFinished(x);   // switch "ruleswatch": the others saw these settings now
        }

        /// <summary>From SaveLogs: the newest results of "Check before playing" go into the zip.</summary>
        static void PrecheckAddReports(string logs, Action<string, string> add)
        {
            try
            {
                foreach (FileInfo f in new DirectoryInfo(logs).GetFiles("precheck-*.txt").Where(f => f.LastWriteTime > DateTime.Now.AddDays(-3)).OrderByDescending(f => f.LastWriteTimeUtc).Take(10))
                    add("precheck", f.FullName);
            }
            catch (Exception) { }
        }

        /// <summary>
        /// "precheck-bp-fake n" makes this copy report other game content (issue #43; "precheck-bp-fake 0" undoes it).
        /// Bot actions, on either copy and outside a game too: "precheck" starts a check (on both copies once joined)
        /// and returns the summary when it ends at once; "precheck-result" gives the newest summary; "precheck-expect
        /// ready" passes when the newest finished result is Ready, "precheck-expect ready-or-slow" also when its only
        /// problems are slow-connection lines (two copies on one machine), "precheck-expect <words>" when it contains them.
        /// "precheck-line <words>" passes when any line of the newest result (information lines too) contains the words.
        /// Null for any other action.
        /// </summary>
        string BotPrecheck(string[] w, Session session)
        {
            if (w == null || w.Length == 0 || !w[0].StartsWith("precheck", StringComparison.Ordinal)) return null;
            if (w[0] == "precheck-bp-fake")
            {
                // Issue #43, test bot only: this copy reports n more blueprints and another fingerprint from the next
                // check on (0 or nothing: the real one again). Nothing in the game changes.
                int n = 0;
                if (w.Length > 1 && !int.TryParse(w[1], out n)) return "fail: precheck-bp-fake <number>";
                _precheckBpFake = n;
                return "ok: this copy's reported game content is " + (n == 0 ? "the real one" : "faked (" + n + " more blueprints) until 'precheck-bp-fake 0'");
            }
            PrecheckExchange x = PrecheckNow;
            if (x == null) return "fail: no session object";
            if (w[0] == "precheck-auto")
            {
                // Switch "precheckauto": "on" lets the host run the check by itself during a bot run (off by default
                // there), "off" stops it again; "precheck-auto" alone or "precheck-auto expect <n>" reports the counts.
                string a = w.Length > 1 ? w[1] : "";
                if (a == "on" || a == "off") { _precheckAutoBot = a == "on"; return "ok: automatic check during bot runs " + a; }
                PrecheckAuto pa = _precheckAuto;
                int runs = pa == null ? 0 : pa.Runs, results = pa == null ? 0 : pa.Results;
                string state = "runs " + runs + ", results " + results + ", last notice: " + (pa == null || pa.LastNotice == "" ? "(none)" : pa.LastNotice);
                if (a == "expect")
                {
                    int want;
                    if (w.Length < 3 || !int.TryParse(w[2], out want)) return "fail: precheck-auto expect <results at least>";
                    if (x.Running) return "fail: a check is still running (" + state + ")";
                    return results >= want ? "ok: " + state : "fail: " + state;
                }
                return "ok: " + state;
            }
            if (w[0] == "precheck")
            {
                if (!x.Start(true)) return "fail: a check is already running";
                return x.Running ? "ok: check started (precheck-expect after a few seconds)" : "ok: " + x.Summary;
            }
            if (w[0] == "precheck-line")
            {
                // #217 step 3: information lines (auto-pause options) are not in the summary; this finds any line.
                string want = string.Join(" ", w.Skip(1).ToArray()).Trim();
                if (want == "") return "fail: precheck-line <words>";
                if (x.Running) return "fail: the check is still running";
                if (x.Runs == 0) return "fail: no check has finished yet";
                PrecheckLine hit = x.Lines.FirstOrDefault(l => l.Text != null && l.Text.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0);
                return hit != null ? "ok: " + hit.Text : "fail: no line of the newest check contains '" + want + "'";
            }
            if (w[0] == "precheck-result") return x.Runs == 0 ? "fail: no check has finished yet" : "ok: " + x.Summary + (x.Running ? " (another check is running)" : "");
            if (w[0] == "precheck-expect")
            {
                if (x.Running) return "fail: the check is still running";
                if (x.Runs == 0) return "fail: no check has finished yet";
                string want = string.Join(" ", w.Skip(1).ToArray()).Trim();
                bool ok = want == "" || string.Equals(want, "ready", StringComparison.OrdinalIgnoreCase) ? x.Summary == "Ready"
                    : string.Equals(want, "ready-or-slow", StringComparison.OrdinalIgnoreCase) ? PrecheckRules.ReadyOrSlow(x.Summary)
                    : x.Summary.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0;
                return (ok ? "ok: " : "fail: expected " + (want == "" ? "ready" : want) + "; got ") + x.Summary;
            }
            return null;
        }
        #endregion

        /// <summary>#471: this computer's system as one word: "mac", "windows", "linux", or "" when Unity does not say.</summary>
        internal static string OsWord()
        {
            string os = "";
            try { os = (SystemInfo.operatingSystem ?? "").ToLowerInvariant(); } catch (Exception) { }
            return os.Contains("mac") ? "mac" : os.Contains("windows") ? "windows" : os == "" ? "" : "linux";
        }
    }
}

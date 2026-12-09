using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KingmakerCoop
{
    // Part of GameBridge: the test bot's save paths (#354 F, #331 items 1 and 3). Game-facing code lives in src/Game/
    // and src/Main.cs; the rules are in src/Savepaths.cs (game-free, with tests).
    //
    // Bot actions (scenarios save-game-quick, save-game-auto, save-load-cross, save-rescue):
    //   game-save quick|auto [delay s]      start the game's own quicksave (what F5 calls) or autosave (what the
    //   game-save quick|auto when-loading   MakeAutoSave game action calls) after the delay, or as soon as a player is
    //                                       loading (host); answers at once, the save starts from the frame tick
    //   game-save-report [nogap] [held] [norefused] [tagged]
    //                                       how long this copy was out of the game during that save, how much of it
    //                                       the session counted as saving (orders held, #23) and how much not (orders
    //                                       refused as "the host was loading", #344); "fail:" while it runs (use retry)
    //   save-burst <unit> <toggle> [start s] [seconds] [every s]
    //                                       player 2: moves, toggle switches and pauses in turn from the frame tick,
    //                                       ending back at the start point, the toggle on and unpaused
    //   save-burst-report                   "fail:" while the burst runs, then how many requests failed here
    //   later <s> <action> [args]           run one bot action on this copy after s seconds, from the frame tick (the
    //   later-report                        other copy's bot holds its steps while its game saves); then its answer
    //   when host-busy|player-busy <max s> <action> [args]
    //                                       run one bot action on the first frame the condition holds: host-busy (joined
    //                                       copy: the host's keep-alive says it is saving or loading), player-busy (host:
    //                                       a player is loading or saving); after max s it is dropped; later-report answers
    //                                       (skip: when the condition never came). Shares later's one slot.
    //   refuse-players <text>               host: a refusal with this text to every joined player (Session.Refuse, what the
    //                                       host sends when it does not do what a player asked), to test its way through
    //   ownsave-mark / ownsave-report [refusals=<n>]
    //                                       joined copy: since the mark, host's saves whose load waited for this copy's own
    //                                       save ("waited"), host messages held during its own save and handed on
    //                                       ("held-replayed") or dropped ("held-dropped"), refusals counted ("refusals");
    //                                       refusals=<n> fails unless exactly n were counted (soak 2026-12-08, PR 738)
    //   rescue-mark / rescue-report         client: a rescue save (#24) made since the mark, and its file there
    //   rescue-share                        client: copy that save into the shared autotest folder (rescue-save.zks)
    //   rescue-load                         host, test copy only: load the shared rescue save (players follow)
    //   solo-gap <seconds>                  client: the next lost host counts as unreachable this long (no reconnect, the
    //                                       rejoin hold runs out as after a crash), so a "C soak-drop" leaves this copy alone
    //   solo-mark / solo-report             client: the backup save made before the host's save replaced solo play (switch
    //                                       "solobackup"), and its file there
    //
    // Game members used (2.1.7b member lists and IL; nothing here has run in the game):
    //   Game.MakeQuickSave() (public; bound to the "QuickSave" key in Game.Initialize: UpdateSaveListIfNeeded(false),
    //   then SaveGame(SaveManager.GetNextQuickslot(), null)); Game.SaveGame(SaveInfo, Action) with
    //   SaveManager.GetNextAutoslot() (public), exactly what MakeAutoSave.RunAction does; SaveGame returns without a
    //   save for an Auto slot when SettingsRoot.Instance.AutosaveEnabled.CurrentValue is false (SettingsRoot.Instance is
    //   a SettingsListScreen; AutosaveEnabled a public SettingsEntityBool field), and with the "only one save" option on;
    //   LoadingProcess.Instance.CurrentProcessTag (LoadingProcessTag.Save = 1: SaveGame starts SaveRoutine as a loading
    //   process with that tag). Read in the IL of SaveManager.<SaveRoutine>d__46.MoveNext: the routine never sets
    //   m_CommitInProgress (it only waits for an earlier commit); SerializeAndSaveThread sets it only around the
    //   commit at the end. So during the game's own save InGame was false while SaveInProgress was false for most of
    //   it (the "gap" this part measures; predicted, not seen). Since #361 SaveInProgress also counts a loading process
    //   tagged Save (HostSave.Writing), so "game-save-report nogap" should pass. No hook, no reflection lookup.
    public partial class GameBridge
    {
        readonly SaveWatch _bsWatch = new SaveWatch();
        readonly SaveBurst _bsBurst = new SaveBurst();
        readonly BotLater _bsLater = new BotLater();
        int _bsRescueMark = -1, _bsSoloMark = -1;
        int[] _bsOwnsaveMark;   // ownsave-mark: waited, held replayed, held dropped, refusals received

        const string BotsavesShared = "rescue-save.zks";
        const string BotsavesLocal = "bot-rescue-test.zks";

        /// <summary>Every frame from Tick: the armed game save and player 2's burst. Nothing unless the bot asked.</summary>
        void BotsavesTick(Session session, float dt)
        {
            if (_bsWatch.State != SaveWatch.Phase.Idle && _bsWatch.State != SaveWatch.Phase.Done && _bsWatch.State != SaveWatch.Phase.Failed)
            {
                SaveWatch.Phase before = _bsWatch.State;
                if (_bsWatch.Frame(dt, BotsavesFrame(session))) _bsWatch.Started(BotsavesStartGameSave(_bsWatch.Kind), BotsavesCounts(session));
                if (_bsWatch.State != before && (_bsWatch.State == SaveWatch.Phase.Done || _bsWatch.State == SaveWatch.Phase.Failed))
                    Log("Co-op: test bot: the game's " + _bsWatch.Kind + " save " + (_bsWatch.State == SaveWatch.Phase.Done ? "finished: " + _bsWatch.Report(BotsavesCounts(session), null) : "failed: " + _bsWatch.Why));
            }
            if (_bsBurst.Running)
            {
                string[] words = _bsBurst.Frame(dt);
                if (words != null)
                {
                    string result;
                    try { result = BotAction(words, session); }
                    catch (Exception ex) { result = "fail: " + ex.GetType().Name + ": " + ex.Message; }
                    _bsBurst.Answer(result);
                    if (result == null || !result.StartsWith("ok", StringComparison.Ordinal)) Log("Co-op: test bot: burst request '" + string.Join(" ", words) + "' -> " + result);
                }
            }
            if (_bsLater.Pending)
            {
                string cond = _bsLater.WaitsFor;
                bool now = cond == "host-busy" ? session != null && session.HostLoading
                    : cond == "player-busy" && session != null && session.AnyPlayerBusyLoading;
                string[] words = _bsLater.Frame(dt, now);
                if (words != null)
                {
                    string result;
                    try { result = BotAction(words, session); }
                    catch (Exception ex) { result = "fail: " + ex.GetType().Name + ": " + ex.Message; }
                    _bsLater.Answer(result);
                    Log("Co-op: test bot: later '" + string.Join(" ", words) + "' -> " + result);
                }
            }
        }

        static int[] BotsavesOwnsave(Session s)
        {
            return new[] { s.LoadsWaitedForOwnSave, s.ClientHeldReplayed, s.ClientHeldDropped, s.RefusalsReceived };
        }

        int[] BotsavesCounts(Session s)
        {
            if (s == null) return null;
            return new[] { s.HeldReplayed, s.HeldDropped, s.OrdersWhileHostLoading, s.PausesAppliedLate, s.RefusalsSent };
        }

        /// <summary>Bot actions of this part; null: not one of them.</summary>
        string BotsavesAction(string[] w, Session session)
        {
            if (w == null || w.Length == 0) return null;
            switch (w[0])
            {
                case "game-save": return BotsavesArm(w, session);
                case "game-save-report": return _bsWatch.Report(BotsavesCounts(session), w.Skip(1).ToList());
                case "save-burst":
                {
                    if (session.Mode != SessionMode.Client) return "fail: save-burst is player 2's (C save-burst ...)";
                    if (w.Length < 3) return "fail: save-burst <unit> <toggle name part> [start s] [seconds] [every s]";
                    if (!InGame) return "fail: not in a game";
                    string first = BotAction(new[] { "toggle-is", w[1], w[2], "on" }, session);   // the toggle must exist (on or off)
                    if (first != null && first.StartsWith("fail: no party member", StringComparison.Ordinal)) return first;
                    if (first != null && first.Contains(" has no toggle like ")) return "skip: " + first.Substring(6);
                    string why = _bsBurst.Start(w[1], w[2], BotsavesNumber(w, 3, 0), BotsavesNumber(w, 4, 8), BotsavesNumber(w, 5, 0.4));
                    return why != null ? "fail: " + why : "ok: " + _bsBurst.Planned + " requests from " + BotsavesNumber(w, 3, 0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s on";
                }
                case "save-burst-report": return _bsBurst.Report();
                case "later":
                {
                    double secs;
                    if (w.Length < 3 || !double.TryParse(w[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out secs)) return "fail: later <seconds> <action> [args]";
                    string why = _bsLater.Arm(secs, w.Skip(2).ToArray());
                    return why != null ? "fail: " + why : "ok: '" + string.Join(" ", w.Skip(2).ToArray()) + "' runs in " + w[1] + " s (later-report for its answer)";
                }
                case "later-report": return _bsLater.Report();
                case "when":
                {
                    double secs;
                    if (w.Length < 4 || !double.TryParse(w[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out secs)) return "fail: when host-busy|player-busy <max s> <action> [args]";
                    if (w[1] == "host-busy" && (session == null || session.Mode != SessionMode.Client)) return "fail: host-busy is for a joined copy (C when ...)";
                    if (w[1] == "player-busy" && (session == null || session.Mode != SessionMode.Host)) return "fail: player-busy is for the host (H when ...)";
                    string why = _bsLater.ArmWhen(w[1], secs, w.Skip(3).ToArray());
                    return why != null ? "fail: " + why : "ok: '" + string.Join(" ", w.Skip(3).ToArray()) + "' runs when " + w[1] + " (at most " + w[2] + " s; later-report for its answer)";
                }
                case "refuse-players":
                {
                    if (session == null || session.Mode != SessionMode.Host) return "fail: refuse-players is the host's";
                    if (w.Length < 2) return "fail: refuse-players <text>";
                    string text = "test: " + string.Join(" ", w.Skip(1).ToArray());
                    int sent = 0, players = 0;
                    foreach (Net.PlayerInfo p in session.Players) { if (p.Id == Session.HostId) continue; players++; if (session.Refuse(p.Id, text)) sent++; }
                    return players == 0 ? "fail: nobody joined" : (sent == players ? "ok: " : "fail: ") + "refusal sent to " + sent + " of " + players + " player(s): " + text;
                }
                case "ownsave-mark":
                    if (session == null || session.Mode != SessionMode.Client) return "fail: ownsave-mark is a joined copy's";
                    _bsOwnsaveMark = BotsavesOwnsave(session);
                    return "ok: waited " + _bsOwnsaveMark[0] + " held-replayed " + _bsOwnsaveMark[1] + " held-dropped " + _bsOwnsaveMark[2] + " refusals " + _bsOwnsaveMark[3] + " so far";
                case "ownsave-report":
                {
                    if (_bsOwnsaveMark == null) return "fail: ownsave-mark first";
                    int[] now = BotsavesOwnsave(session), d = new int[4];
                    for (int i = 0; i < 4; i++) d[i] = now[i] - _bsOwnsaveMark[i];
                    string said = "waited " + d[0] + " held-replayed " + d[1] + " held-dropped " + d[2] + " refusals " + d[3] + " since ownsave-mark";
                    foreach (string arg in w.Skip(1))
                    {
                        int want;
                        if (!arg.StartsWith("refusals=", StringComparison.Ordinal) || !int.TryParse(arg.Substring(9), out want)) return "fail: ownsave-report [refusals=<n>]";
                        if (d[3] != want) return "fail: wanted refusals " + want + "; " + said;
                    }
                    return "ok: " + said;
                }
                case "rescue-mark":
                    if (session.Mode != SessionMode.Client) return "fail: only a client makes rescue saves";
                    _bsRescueMark = session.RescueSavesMade;
                    return "ok: rescue saves so far " + _bsRescueMark + (FeatureSwitches.On(FeatureSwitches.Rescue) ? "" : " (switch 'rescue' is OFF: none will be made)");
                case "rescue-report":
                {
                    if (_bsRescueMark < 0) return "fail: rescue-mark first";
                    string file = session.RescueSaveFile;
                    bool there = !string.IsNullOrEmpty(file) && File.Exists(Path.Combine(SaveFolder, file));
                    return RescueCheck.Verdict(_bsRescueMark, session.RescueSavesMade, session.RescueBusy, file, there, session.HostLostInStep, session.HostLostAt);
                }
                case "solo-gap":
                {
                    double gap;
                    if (w.Length < 2 || !double.TryParse(w[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out gap) || gap < 1 || gap > 120) return "fail: solo-gap <seconds 1..120>";
                    // full suite 2026-12-09: RejoinFirstSeconds was overridden by the rejoin hold's quick tries (0.5 s) and stayed set for later scenarios
                    session.RejoinBlockSeconds = gap;
                    return "ok: the next lost host counts as unreachable for " + w[1] + " s (no reconnect before; a rejoin hold of " + (int)session.RejoinHoldSeconds + " s runs out as after a crash)";
                }
                case "solo-mark":
                    if (session.Mode != SessionMode.Client) return "fail: only a client makes solo backups";
                    _bsSoloMark = session.SoloBackupsMade;
                    return "ok: solo backups so far " + _bsSoloMark + (FeatureSwitches.On(FeatureSwitches.SoloBackup) ? "" : " (switch 'solobackup' is OFF: none will be made)");
                case "solo-report":
                {
                    if (_bsSoloMark < 0) return "fail: solo-mark first";
                    if (session.SoloBackupBusy) return "fail: the backup is still being made (retry)";
                    if (session.SoloBackupsMade <= _bsSoloMark) return "fail: no solo backup was made since the mark (notice: '" + session.SoloBackupNotice + "'); " + session.SoloDiag;
                    string file = session.SoloBackupFile;
                    bool there = !string.IsNullOrEmpty(file) && File.Exists(Path.Combine(SaveFolder, file));
                    return there ? "ok: solo backup made before the host's save: " + file + " (" + session.SoloBackupNotice + ")" : "fail: a solo backup was counted but its file '" + file + "' is not in " + SaveFolder;
                }
                case "rescue-share": return BotsavesShare(session);
                case "rescue-load": return BotsavesLoadShared(session);
            }
            return null;
        }

        static double BotsavesNumber(string[] w, int i, double fallback)
        {
            double v;
            return w.Length > i && double.TryParse(w[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : fallback;
        }

        string BotsavesArm(string[] w, Session session)
        {
            if (w.Length < 2) return "fail: game-save quick|auto [delay s | when-loading]";
            bool whenLoading = w.Length > 2 && w[2] == "when-loading";
            if (whenLoading && session.Mode != SessionMode.Host) return "fail: when-loading is for the host (it sees the players load)";
            string skip = BotsavesCannotSave(w[1]);
            if (skip != null) return skip;
            string why = _bsWatch.Arm(w[1], whenLoading ? 0 : BotsavesNumber(w, 2, 0), whenLoading, whenLoading ? 240 : 60);
            if (why != null) return "fail: " + why;
            return "ok: the game's " + w[1] + " save starts " + (whenLoading ? "when a player is loading" : "in " + BotsavesNumber(w, 2, 0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s") + " (game-save-report for what happened)";
        }

        string BotsavesShare(Session session)
        {
            if (session.Mode == SessionMode.Host) return "fail: rescue saves are a client's";
            string file = session.RescueSaveFile;
            if (string.IsNullOrEmpty(file)) return "fail: no rescue save made on this copy in this run";
            string from = Path.Combine(SaveFolder, file), shared = BotsavesSharedPath();
            if (!File.Exists(from)) return "fail: the rescue save's file is not in this copy's save folder any more";
            if (shared == null) return "fail: the mod folder is not known";
            File.Copy(from, shared, true);
            return "ok: the rescue save is in the shared autotest folder as " + BotsavesShared + " (" + (new FileInfo(shared).Length / 1024) + " KB)";
        }

        static string BotsavesSharedPath()
        {
            string mod = LeaveModFolder ?? (LogFolder != null ? Path.GetDirectoryName(LogFolder) : null);
            return mod == null ? null : Path.Combine(Path.Combine(mod, "autotest"), BotsavesShared);
        }

#if !COOP_STUBS
        SaveFrame BotsavesFrame(Session session)
        {
            var f = new SaveFrame();
            var game = Kingmaker.Game.Instance;
            f.InGame = InGame;
            try { f.SaveInProgress = game != null && game.SaveManager != null && SaveInProgress; } catch (Exception) { }
            try
            {
                var lp = Kingmaker.EntitySystem.Persistence.LoadingProcess.Instance;
                f.SaveRunning = lp != null && HostSave.LoadingIsSave(lp.IsLoadingInProcess, (int)lp.CurrentProcessTag);
            }
            catch (Exception) { }
            f.PlayerLoading = session != null && session.AnyPlayerBusyLoading;
            f.HeldNow = session != null ? session.HeldWhileSavingCount : 0;
            try { f.CanStart = QuietMoment && !_saving && !game.SaveManager.CommitInProgress; } catch (Exception) { }
            return f;
        }

        /// <summary>Null when the game can be asked for this kind of save; else a skip or fail answer.</summary>
        string BotsavesCannotSave(string kind)
        {
            if (kind != "quick" && kind != "auto") return "fail: game-save quick|auto";
            if (!InGame) return "fail: not in a game";
            try
            {
                var settings = Kingmaker.UI.SettingsUI.SettingsRoot.Instance;
                if (kind == "auto" && settings != null && settings.AutosaveEnabled != null && !settings.AutosaveEnabled.CurrentValue)
                    return "skip: the autosave is switched off in this copy's game options";
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>Starts the game's own save the way the game does; null, or the error.</summary>
        string BotsavesStartGameSave(string kind)
        {
            try
            {
                var game = Kingmaker.Game.Instance;
                if (kind == "quick") game.MakeQuickSave();   // what the QuickSave key (F5) calls
                else game.SaveGame(game.SaveManager.GetNextAutoslot(), null);   // what the MakeAutoSave game action calls
                Log("Co-op: test bot: started the game's own " + kind + " save");
                return null;
            }
            catch (Exception ex) { return ex.GetType().Name + ": " + ex.Message; }
        }

        string BotsavesLoadShared(Session session)
        {
            if (session.Mode != SessionMode.Host) return "fail: only the host loads the rescue save (the others follow with its next co-op save)";
            if (SaveFolderOverride == null) return "fail: only on a test copy (savefolder.txt): this loads another copy's save";
            if (Kingmaker.EntitySystem.Persistence.LoadingProcess.Instance.IsLoadingInProcess || _saving) return "fail: still loading or saving (" + SaveBusyWhy() + ")";
            string shared = BotsavesSharedPath();
            if (shared == null || !File.Exists(shared)) return "fail: no " + BotsavesShared + " in the shared autotest folder (C rescue-share first)";
            string local = Path.Combine(SaveFolder, BotsavesLocal);
            File.Copy(shared, local, true);
            return LoadSave(local) ? "ok: loading the client's rescue save on the host; the other players get the host's next co-op save" : "fail: the game could not load the rescue save";
        }
#else
        SaveFrame BotsavesFrame(Session session) { return new SaveFrame(); }
        string BotsavesCannotSave(string kind) { return "fail: not in the game"; }
        string BotsavesStartGameSave(string kind) { return "not in the game"; }
        string BotsavesLoadShared(Session session) { return "fail: not in the game"; }
#endif
    }
}

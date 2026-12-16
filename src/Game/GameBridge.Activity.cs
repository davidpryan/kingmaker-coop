using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.GameModes;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "activity" part (issue #55, step 1). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // What the game does (2.1.7b, read from its code): StaticCanvas.HandleFullScreenUiChanged starts the game mode
    // FullScreenUi on a full-screen window's show (inventory, character sheet, spellbook, journal, local map, level-up,
    // save/load, vendor, rest camp, settings; raised through IFullScreenUIHandler) and stops it on hide; the Esc menu
    // starts EscMode. Neither mode runs the game clock or unit movement, and Game.IsPaused (the Pause mode only) stays
    // false, so the pause sync never saw it. Every frame this copy's state is read (the two modes; which window from
    // an IFullScreenUIHandler subscriber, no Harmony hook; Application.isFocused) and handed to the session, which
    // puts it on the keep-alive ("act"). A client shows the host's on its light and once on screen when it lasts over
    // 2 s. #251 (the owner's decision on step 3): the session pauses a client with a mod-owned pause while the host's
    // world is stopped (Session.MenuPauseTick, game-free); this part only shows its line and offers the bot's checks.
    public partial class GameBridge
    {
        string _actWindow = "";        // the full-screen window last shown (an Activity code), "" after its hide
        bool _actSubscribed;
        string _actNoticed = "";       // client: the host activity already shown on screen
        float _actNoticedAt = -100f;
        const float ActivityNoticeAfter = 2f, ActivityNoticeAgain = 30f;

#if !COOP_STUBS
        sealed class ActivityWatcher : Kingmaker.PubSubSystem.IFullScreenUIHandler
        {
            public GameBridge Bridge;
            public void HandleFullScreenUiChanged(bool state, Kingmaker.UI.FullScreenUITypes.FullScreenUIType fullScreenUIType)
            {
                string code = Activity.FromWindowKind(fullScreenUIType.ToString());
                if (state) Bridge._actWindow = code;
                else if (Bridge._actWindow == code) Bridge._actWindow = "";
            }
        }
        ActivityWatcher _actWatcher;

        /// <summary>This copy's activity code now: the Esc menu, a full-screen window, out of focus, or "".</summary>
        string ActivityNow()
        {
            if (!_actSubscribed)
            {
                _actSubscribed = true;
                try { _actWatcher = new ActivityWatcher { Bridge = this }; Kingmaker.PubSubSystem.EventBus.Subscribe(_actWatcher); }
                catch (Exception ex) { Once("activity-subscribe", "Co-op: cannot tell which full-screen window is open (" + ex.Message + "); it is shown as 'a full-screen window'"); }
            }
            Game game = Game.Instance;
            // q906b019: after the story's end (GameOver Won: the main menu, not a game-over screen) the code is "gameover-won"
            if (game == null || !InGame || _storyEnd != Showgameover.StoryEnd.None) return Showgameover.OutOfGameActivity(_storyEnd);
            // #215: the game-over screen (Player.GameOver starts this mode). The other copies' own game-over check is
            // switched off (AllowGameOverCheck), so this is the only word they get.
            if (game.CurrentMode == GameModeType.GameOver)
            {
                Kingmaker.Player.GameOverReasonType? why = game.Player.GameOverReason;
                return Activity.FromGameOverReason(why.HasValue ? why.Value.ToString() : "");
            }
            // #268: the kingdom and settlement screens (their own areas). Before the Esc menu and windows, so a menu opened
            // there does not hide that the host is in the kingdom screens.
            if (game.IsModeActive(GameModeType.Kingdom) || game.IsModeActive(GameModeType.KingdomSettlement)) return Activity.Kingdom;
            // q886: a full-screen tutorial (the first turn-based fight's, CombatController.HandleCombatStart) also starts EscMode;
            // it is named as what it is, so a joined player is not told the host is in the Esc menu.
            if (game.IsModeActive(GameModeType.EscMode)) return TutorialOpen() ? "tutorial" : Activity.Esc;
            if (game.IsModeActive(GameModeType.FullScreenUi)) return _actWindow != "" ? _actWindow : Activity.Window;
            if (!Application.isFocused) return Activity.Away;
            return Activity.None;
        }

        /// <summary>Bot: "activity" (this copy's and the host's codes, and the light), "expect-host-activity <code|none|none-or-away>",
        /// "fullscreen <kind|off [if-open]>" (if-open: nothing open is ok, for a closing step; raises the game's own full-screen event, as a window's show and hide do: StaticCanvas
        /// starts or stops the FullScreenUi mode; no window is drawn).</summary>
        string ActivityBotAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            if (w[0] == "activity")
                return session == null ? "fail: no session" : "ok: mode=" + (Game.Instance != null ? Game.Instance.CurrentMode.ToString() : "none") + " here=" + (ActivityNow() == "" ? "none" : ActivityNow()) + " host=" + (session.HostActivity == "" ? "none" : session.HostActivity)
                    + " for " + session.HostActivitySeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s; light: " + session.SyncLight.Text;
            if (w[0] == "menupause" || w[0] == "expect-menupause")
            {
                // #251: "menupause" (state), "expect-menupause on|off" (this copy's pause with the host's window is the mod's now, or not).
                if (session == null || session.Mode != SessionMode.Client) return "fail: not a joined client";
                string state = "menu pause " + (session.MenuPauseActive ? "on" : "off") + ", game paused " + (Game.Instance != null && Game.Instance.IsPaused ? "on" : "off")
                    + ", host " + (session.HostActivity == "" ? "none" : session.HostActivity) + ", taken " + session.MenuPausesTaken + ", line: '" + session.MenuPauseNotice + "'";
                if (w[0] == "menupause") return "ok: " + state;
                bool want = w.Length > 1 && w[1] == "on";
                return (session.MenuPauseActive == want ? "ok: " : "fail: expected menu pause " + (want ? "on" : "off") + "; ") + state;
            }
            if (w[0] == "expect-host-activity")
            {
                if (session == null || session.Mode != SessionMode.Client) return "fail: not a joined client";
                return Activity.ExpectHost(w.Length > 1 ? w[1] : "none", session.HostActivity);
            }
            if (w[0] == "party-wipe")
            {
                // #215, host only: every party member that still stands is marked for death (what death effects do), so the
                // game's own GameOverController ends the game on this copy. Needs the word "confirm": a save must be
                // loaded by hand afterwards.
                if (!InGame) return "fail: not in a game";
                if (session == null || session.Mode != SessionMode.Host) return "fail: party-wipe is for the host (a joined copy's own game-over check is switched off)";
                if (w.Length < 2 || w[1] != "confirm") return "fail: party-wipe confirm (it ends the host's game: load a save by hand afterwards)";
                // Run 906b q906b018: MarkedForDeath out of combat (no "true death" setting) is a death the game undoes at once
                // (each member stood up with 1 hit point and RecentlyDeadBuff), so no game over ever came. GameHelper.KillUnit
                // sets ForceKill, which UnitLifeController.OnUnitDeath turns into IsFinallyDead for a party member (IL 2.1.7b):
                // a death that stays, so GameOverController sees no one conscious and ends the game (PartyIsDefeated).
                int marked = 0;
                foreach (Kingmaker.EntitySystem.Entities.UnitEntityData unit in Game.Instance.Player.ControllableCharacters)
                {
                    if (unit == null || unit.Descriptor == null || unit.Descriptor.State.IsFinallyDead) continue;
                    Kingmaker.Designers.GameHelper.KillUnit(unit, null, false); marked++;   // awake: party members, never asleep in the fog of war
                }
                return "ok: " + marked + " party member(s) killed for good on the next tick (ForceKill); then `party-down` checks it and the game-over screen follows here" + (Game.Instance.IsPaused ? " (the game is paused: nothing happens until it is unpaused)" : "");
            }
            if (w[0] == "party-down")
            {
                // q906b018: the wipe's own check, so a death the game undoes fails here, naming who stands, and not three steps later
                if (!InGame) return "fail: not in a game";
                int total = 0, standing = 0, immortal = 0; string first = null;
                foreach (Kingmaker.EntitySystem.Entities.UnitEntityData unit in Game.Instance.Player.ControllableCharacters)
                {
                    if (unit == null || unit.Descriptor == null) continue;
                    total++;
                    if (unit.Descriptor.State.Immortality) immortal++;
                    if (unit.Descriptor.State.IsConscious) { standing++; if (first == null) first = unit.CharacterName; }
                }
                string mode = " (mode " + Game.Instance.CurrentMode + ")";
                // once the game is over the units are what the game-over screen shows; the check has done its job
                if (Game.Instance.CurrentMode == GameModeType.GameOver) return "ok: the game is over here" + mode;
                return Partywipe.DownCheck(total, standing, immortal, first) + mode;
            }
            if (w[0] == "mode-check")
            {
                // #279: "mode-check [Mode,Mode]": this copy is in one of those game modes (default Default; a pause is
                // always fine) with no window, menu, conversation or cutscene open underneath. The bot asks both copies
                // before each scenario named in run.txt, so a window left open by the last one is named at once.
                Game g = Game.Instance;
                if (!InGame || g == null) return "fail: not in a game";
                var all = new[] { GameModeType.Default, GameModeType.GlobalMap, GameModeType.Dialog, GameModeType.Pause, GameModeType.FullScreenUi, GameModeType.EscMode,
                    GameModeType.Cutscene, GameModeType.Rest, GameModeType.Kingdom, GameModeType.GameOver, GameModeType.BugReport, GameModeType.KingdomSettlement, GameModeType.CutsceneGlobalMap };
                var active = new List<string>();
                foreach (GameModeType m in all) if (g.IsModeActive(m)) active.Add(m.ToString());
                string current = g.CurrentMode.ToString();
                string why = TestBot.ModeVerdict(current, active, TestBot.ModeList(w.Length > 1 ? w[1] : ""));
                string act = ActivityNow();
                return (why == null ? "ok: " : "fail: " + why + "; ") + "mode " + current + " (active: " + string.Join(", ", active.ToArray()) + ")" + (act != "" ? ", " + Activity.Describe(act) : "");
            }
            if (w[0] == "fullscreen")
            {
                if (!InGame) return "fail: not in a game";
                string kind = w.Length > 1 ? w[1] : "Inventory";
                if (kind == "off")
                {
                    if (_botFullScreen == null) return w.Length > 2 && w[2] == "if-open" ? "ok: nothing was open (a scenario's closing step)" : "fail: nothing was opened with 'fullscreen'";
                    var shown = _botFullScreen.Value; _botFullScreen = null;
                    Kingmaker.PubSubSystem.EventBus.RaiseEvent<Kingmaker.PubSubSystem.IFullScreenUIHandler>(h => h.HandleFullScreenUiChanged(false, shown));
                    return "ok: full-screen " + shown + " closed; FullScreenUi mode " + (Game.Instance.IsModeActive(GameModeType.FullScreenUi) ? "still on" : "off");
                }
                Kingmaker.UI.FullScreenUITypes.FullScreenUIType type;
                try { type = (Kingmaker.UI.FullScreenUITypes.FullScreenUIType)Enum.Parse(typeof(Kingmaker.UI.FullScreenUITypes.FullScreenUIType), kind, true); }
                catch (Exception) { return "fail: no full-screen kind '" + kind + "' (Inventory, ChracterScreen, LevelUp, Vendor, ...)"; }
                if (_botFullScreen != null) return "fail: " + _botFullScreen.Value + " is open; 'fullscreen off' first";
                _botFullScreen = type;
                Kingmaker.PubSubSystem.EventBus.RaiseEvent<Kingmaker.PubSubSystem.IFullScreenUIHandler>(h => h.HandleFullScreenUiChanged(true, type));
                return "ok: full-screen " + type + " raised; FullScreenUi mode " + (Game.Instance.IsModeActive(GameModeType.FullScreenUi) ? "on" : "NOT on") + ", activity " + ActivityNow();
            }
            return null;
        }
        object _botFullScreenBox;   // typed object (a boxed FullScreenUIType or null): a feature-only game type stays out of GameBridge's own fields (#5, #93, tools/coretypes)
        Kingmaker.UI.FullScreenUITypes.FullScreenUIType? _botFullScreen
        {
            get { return _botFullScreenBox as Kingmaker.UI.FullScreenUITypes.FullScreenUIType?; }
            set { _botFullScreenBox = value.HasValue ? (object)value.Value : null; }
        }
#else
        string ActivityNow() { return Activity.None; }
        string ActivityBotAction(string[] w, Session session) { return null; }
#endif

        int _menuPauseShown;

        /// <summary>#251, client: each new line about the pause with the host's window, once on screen.</summary>
        void MenuPauseShow(Session session)
        {
            int serial = session.MenuPauseSerial;
            if (serial == _menuPauseShown) return;
            _menuPauseShown = serial;
            if (session.MenuPauseNotice != "") FeedbackShow("Co-op: " + session.MenuPauseNotice, ScreenLines.Notice, "pause");   // a newer pause line takes a waiting one's place (#225)
        }

        /// <summary>Every frame: this copy's activity to the session; a client shows the host's once on screen.</summary>
        void ActivityTick(Session session)
        {
            StoryEndTick();   // q906b019, before the activity is read (offline too: a load there clears it)
            if (session == null || session.Mode == SessionMode.Offline) { _actNoticed = ""; return; }
            session.LocalActivity = ActivityNow();
            ShowGameOverTick(session);   // #532
            if (session.Mode != SessionMode.Client) return;
            MenuPauseShow(session);   // #251
            string host = session.HostActivity;
            if (session.MenuPauseActive) { _actNoticed = host; return; }   // #251: the pause line already says why
            if (host == "" || !Activity.StopsWorld(host)) { if (host == "") _actNoticed = ""; return; }
            bool over = Activity.IsGameOver(host);   // #215: said at once, and never held back by an earlier window's line
            if ((!over && session.HostActivitySeconds < ActivityNoticeAfter) || host == _actNoticed) return;
            float now = Time.realtimeSinceStartup;
            if (!over && now - _actNoticedAt < ActivityNoticeAgain && _actNoticed != "") return;   // a host flicking between windows: one line per 30 s
            if (over) Log("Co-op: the host is " + Activity.Describe(host) + "; this copy " + (FeatureSwitches.On(FeatureSwitches.ShowGameOver) ? "ends its game with it" : "plays on") + " until the host loads a save");
            _actNoticed = host; _actNoticedAt = now;
            FeedbackShow(Activity.HostNotice(host, FeatureSwitches.On(FeatureSwitches.ShowGameOver)));
        }
    }
}

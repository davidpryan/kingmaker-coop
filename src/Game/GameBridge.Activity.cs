using System;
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
    // 2 s. Report only: nothing is paused (step 3 of the issue, a mod-owned pause, is left for the owner to decide).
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
            if (game == null || !InGame) return Activity.None;
            if (game.IsModeActive(GameModeType.EscMode)) return Activity.Esc;
            if (game.IsModeActive(GameModeType.FullScreenUi)) return _actWindow != "" ? _actWindow : Activity.Window;
            if (!Application.isFocused) return Activity.Away;
            return Activity.None;
        }

        /// <summary>Bot: "activity" (this copy's and the host's codes, and the light), "expect-host-activity <code|none>",
        /// "fullscreen <kind|off>" (raises the game's own full-screen event, as a window's show and hide do: StaticCanvas
        /// starts or stops the FullScreenUi mode; no window is drawn).</summary>
        string ActivityBotAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            if (w[0] == "activity")
                return session == null ? "fail: no session" : "ok: here=" + (ActivityNow() == "" ? "none" : ActivityNow()) + " host=" + (session.HostActivity == "" ? "none" : session.HostActivity)
                    + " for " + session.HostActivitySeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s; light: " + session.SyncLight.Text;
            if (w[0] == "expect-host-activity")
            {
                if (session == null || session.Mode != SessionMode.Client) return "fail: not a joined client";
                string want = w.Length > 1 && w[1] != "none" ? w[1] : "";
                return session.HostActivity == want ? "ok: the host is " + (want == "" ? "in the game" : Activity.Describe(want)) : "fail: the host's activity is '" + session.HostActivity + "', not '" + want + "'";
            }
            if (w[0] == "fullscreen")
            {
                if (!InGame) return "fail: not in a game";
                string kind = w.Length > 1 ? w[1] : "Inventory";
                if (kind == "off")
                {
                    if (_botFullScreen == null) return "fail: nothing was opened with 'fullscreen'";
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

        /// <summary>Every frame: this copy's activity to the session; a client shows the host's once on screen.</summary>
        void ActivityTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline) { _actNoticed = ""; return; }
            session.LocalActivity = ActivityNow();
            if (session.Mode != SessionMode.Client) return;
            string host = session.HostActivity;
            if (host == "" || !Activity.StopsWorld(host)) { if (host == "") _actNoticed = ""; return; }
            if (session.HostActivitySeconds < ActivityNoticeAfter || host == _actNoticed) return;
            float now = Time.realtimeSinceStartup;
            if (now - _actNoticedAt < ActivityNoticeAgain && _actNoticed != "") return;   // a host flicking between windows: one line per 30 s
            _actNoticed = host; _actNoticedAt = now;
            FeedbackShow(Activity.HostNotice(host));
        }
    }
}

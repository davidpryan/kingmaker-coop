using System;
using Kingmaker;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: the "showgameover" part (issue #532). Rules are game-free in src/Showgameover.cs.
    //
    // A welcomed joined copy that hears the host is on a game-over screen (Session.HostActivity, #215) calls
    // Player.GameOver(reason) itself, with the host's reason, once per game over; the game then starts its own
    // GameOver mode and screen. No hook: the game's own checks stay off there (AllowGameOverCheck, hostgameover).
    //
    // Game members used (2.1.7b): Player.GameOver(Player.GameOverReasonType) (public; starts GameModeType.GameOver, writes
    // the ForImport save), Player.GameOverReason (GameOverReasonType?). Not run in the game (#532).
    public partial class GameBridge
    {
#if !COOP_STUBS
        bool _gameOverShown;
        public int GameOversShown;

        /// <summary>Bot "game-over-shown" (joined copy): ok when this copy ended its game for the host's game over.</summary>
        string ShowgameoverBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "game-over-shown") return null;
            return (GameOversShown > 0 ? "ok: " : "fail: ") + "game over shown here " + GameOversShown + " time(s) for the host's; showgameover " + (FeatureSwitches.On(FeatureSwitches.ShowGameOver) ? "on" : "off");
        }

        /// <summary>Every frame (from ActivityTick), joined copy: ends this copy's game when the host's is over.</summary>
        void ShowGameOverTick(Session session)
        {
            if (session == null || session.Mode != SessionMode.Client) { _gameOverShown = false; return; }
            string host = session.HostActivity;
            if (Showgameover.Rearm(host)) _gameOverShown = false;
            Game game = Game.Instance;
            if (game == null || !InGame || game.Player == null) return;
            bool localOver = game.CurrentMode == Kingmaker.GameModes.GameModeType.GameOver || game.Player.GameOverReason.HasValue;
            string name = Showgameover.ReasonToShow(IsWelcomedClient, FeatureSwitches.On(FeatureSwitches.ShowGameOver), host, localOver, _gameOverShown);
            if (name == null) return;
            _gameOverShown = true;
            Kingmaker.Player.GameOverReasonType reason;
            try { reason = (Kingmaker.Player.GameOverReasonType)Enum.Parse(typeof(Kingmaker.Player.GameOverReasonType), name); }
            catch (Exception) { Log("Co-op: unknown game-over reason '" + name + "'; not shown here"); return; }
            GameOversShown++;
            Log(Showgameover.Line(name, Activity.Describe(host)));
            FeedbackShow(Activity.HostNotice(host, true));
            game.Player.GameOver(reason);
        }
#else
        void ShowGameOverTick(Session session) { }
#endif
    }
}

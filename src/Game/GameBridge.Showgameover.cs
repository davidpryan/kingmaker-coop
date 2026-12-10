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
        // Run 906b q906b019: GameOver(Won) goes to the main menu, not the GameOver mode (Player.GameOver IL, 2.1.7b). This copy
        // remembers that its story ended, so out of the game it reports "gameover-won" (the joined copies follow) and the
        // bot goes on with its steps at the menu (src/Showgameover.cs StoryEnd).
        Showgameover.StoryEnd _storyEnd = Showgameover.StoryEnd.None;

        /// <summary>For the bot: out of a game at the main menu because the story ended here.</summary>
        public bool StoryEndedAtMenu { get { return _storyEnd != Showgameover.StoryEnd.None && !InGame && AtMainMenu; } }

        /// <summary>GameOver(Won) is about to run on this copy (the story's own action allowed here, or the host's copied).</summary>
        void NoteStoryEnd(string how)
        {
            if (_storyEnd == Showgameover.StoryEnd.Ended) return;
            _storyEnd = Showgameover.StoryEnd.Ended;
            Log("Co-op: the story ends here (GameOver Won, " + how + "): the game goes to the main menu; the other players are told ('" + Activity.GameOverWon + "')");
        }

        /// <summary>Every frame, before this copy's activity is read.</summary>
        void StoryEndTick() { _storyEnd = Showgameover.StoryEndNext(_storyEnd, InGame); }

        /// <summary>Bot "game-over-shown" (joined copy): ok when this copy ended its game for the host's game over.</summary>
        string ShowgameoverBotAction(string[] w, Session session)
        {
            if (w.Length > 0 && w[0] == "story-end")
                return Showgameover.StoryEndAnswer(_storyEnd, !InGame && AtMainMenu, InGame, session == null ? "" : session.HostActivity, session != null && session.Mode == SessionMode.Client);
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
            if (reason == Kingmaker.Player.GameOverReasonType.Won) NoteStoryEnd("the host's story ended");
            Log(Showgameover.Line(name, Activity.Describe(host)));
            FeedbackShow(Activity.HostNotice(host, true));
            game.Player.GameOver(reason);
        }
#else
        void ShowGameOverTick(Session session) { }
        void StoryEndTick() { }
        public bool StoryEndedAtMenu { get { return false; } }
#endif
    }
}

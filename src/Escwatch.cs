namespace KingmakerCoop
{
    /// <summary>
    /// Test bot only: the game held in EscMode with nothing open that holds it. Run 906b (2026-12-09, turn-based combat on):
    /// after the bot closed the first turn-based fight's tutorial window (TutorialPageModal_tbm_1) the joined copy stayed in
    /// EscMode with no tutorial window and no Esc menu ("Pe.. is in the Esc menu" on the host; "[EscMode/combat/tb]" in its
    /// RNG lines) for the rest of the chunk. Nothing ticks units in EscMode, so the host's kill never applied there
    /// (tb-surprise-round q906b010: "units.dead host=1 here=0", "units.combatDamage here=42") and the next scenarios could
    /// not start ("the client's copy: the game is in mode EscMode"). [IL, 2.1.7b] DescriptionController.HandleOpenDescription
    /// starts EscMode BEFORE TutorialWindow.ShowWindow, which returns early on data without pages, and
    /// TutorialWindow.CloseWindow stops EscMode only when the window was opened to close by Esc; so a tutorial shown again
    /// (the joined copy re-locks TBMStarted when it copies the host's flags) can leave the mode with no window. Which of
    /// those happened is not known (GUESSED); this watch ends it whatever the cause: no person presses Esc on a test copy.
    /// <see cref="Tick"/> each half second while the bot runs: EscMode for <see cref="HoldSeconds"/> with no tutorial
    /// window shown and no window the bot opened itself ("fullscreen EscapeMenu") answers what to log, and the game part
    /// hides any Esc menu and stops the mode as "esc-close" does. Game-free (tests/EscwatchTest.cs); the game part is
    /// GameBridge.Bottutorial.cs.
    /// </summary>
    public sealed class Escwatch
    {
        public const float HoldSeconds = 2f;
        float _held;
        public int Stopped { get; private set; }

        /// <summary>Null: nothing to do. Else the reason to stop EscMode now (the caller logs it).</summary>
        public string Tick(float dt, bool escMode, bool tutorialShown, bool botOpened)
        {
            if (!escMode || tutorialShown || botOpened) { _held = 0f; return null; }
            _held += dt;
            if (_held < HoldSeconds) return null;
            _held = 0f;
            Stopped++;
            return "EscMode held " + HoldSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " s with no tutorial window and no window the bot opened (a test copy: nobody pressed Esc)";
        }
    }
}

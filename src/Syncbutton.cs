namespace KingmakerCoop
{
    /// <summary>
    /// Switch "syncbutton": the joined player's "Sync to Host" button. It is the old "Out of step?" button (issue #112)
    /// with a safety around it: the first press only arms it ("press again within <see cref="ConfirmSeconds"/> s"), the
    /// second press asks (RequestResync: a catch-up from the host's live state first, the host's save only if that is
    /// not enough), and after a sync was asked for the button waits <see cref="CooldownSeconds"/> s. Game-free: the
    /// session keeps one of these and reads the clock from its own updates. Not run in the game yet.
    /// </summary>
    public sealed class Syncbutton
    {
        public const double ConfirmSeconds = 8, CooldownSeconds = 30;

        /// <summary>NotNow: confirmed, but the session could send nothing (review 2026-12-08); no wait follows.</summary>
        public enum Result { Unavailable, Armed, Started, Cooling, NotNow }

        double _armedUntil = -1, _coolUntil = -1;
        public int Started { get; private set; }

        /// <summary>One press at time <paramref name="now"/>. <paramref name="available"/>: a welcomed joined copy.</summary>
        public Result Press(double now, bool available)
        {
            if (!available) { _armedUntil = -1; return Result.Unavailable; }
            if (now < _coolUntil) { _armedUntil = -1; return Result.Cooling; }
            if (now < _armedUntil)
            {
                _armedUntil = -1; _coolUntil = now + CooldownSeconds; Started++;
                return Result.Started;
            }
            _armedUntil = now + ConfirmSeconds;
            return Result.Armed;
        }

        public bool Armed(double now) { return now < _armedUntil; }
        public double CooldownLeft(double now) { return now < _coolUntil ? _coolUntil - now : 0; }
        public void Reset() { _armedUntil = -1; _coolUntil = -1; }

        /// <summary>The sync just started could not be asked for: the wait is taken back and it is not counted.</summary>
        public void NotStarted() { _coolUntil = -1; if (Started > 0) Started--; }

        /// <summary>The button's text for the window.</summary>
        public string Label(double now)
        {
            if (Armed(now)) return "Press again to sync to the host (" + (int)System.Math.Ceiling(_armedUntil - now) + " s)";
            double left = CooldownLeft(now);
            if (left > 0) return "Sync to Host (wait " + (int)System.Math.Ceiling(left) + " s)";
            return "Sync to Host";
        }

        /// <summary>The line under the button after a press.</summary>
        public static string Note(Result r, double waitSeconds)
        {
            switch (r)
            {
                case Result.Armed: return "Sync to Host: press the button again within " + (int)ConfirmSeconds + " s to fix this copy from the host (a short pause or a loading screen can follow).";
                case Result.Started: return "Sync to Host: asked. Your game catches up from the host's state; if that is not enough, the host's save is loaded.";
                case Result.NotNow: return "Sync to Host: nothing could be asked of the host just now; press again in a moment.";
                case Result.Cooling: return "Sync to Host: a sync was asked for just now; try again in " + (int)System.Math.Ceiling(waitSeconds) + " s.";
                default: return "Sync to Host works only while you are joined to a host.";
            }
        }
    }
}

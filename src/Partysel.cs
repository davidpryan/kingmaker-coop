using System.Collections.Generic;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The story party-selection hook (src/Game/GameBridge.Partysel.cs) belongs to the switch "partysel" (see OwnerPart).</summary>
        static readonly OwnerPart PartyselOwners = new OwnerPart(FeatureSwitches.PartySel, "src/Partysel.cs")
            .Patches("PartyselPrefix");
    }

    /// <summary>
    /// Risk S9 of the blueprint state scan (switch "partysel"), free of game types. A story's ShowPartySelection action
    /// (3 uses in 2.1.7b: GateOutside after TeleportParty, Well1_BAT twice) opens the party screen on whichever copy runs
    /// the action list (2.1.7b IL: RunAction raises IGroupChangerHandler.HandleCall(go, null, true); the list does not wait
    /// for the screen). Its confirm (GroupManager.Go) sets the party (SetGroup -> Player.ReInitPartyCharacters), closes
    /// the screen and runs the action's go callback, which brings every party member that is out of the game into play
    /// beside the main character. Closing the screen without a confirm changes nothing (no close callback).
    /// With the switch on, a welcomed joined copy does not open that screen at all: the host picks, and the host's party
    /// reaches every copy as players.party.done ("partyask"), marked <see cref="FinishField"/> when it came from a story
    /// screen, so the joined copy also runs the go callback's part (bring the party into play) after putting the host's
    /// party on. Without "partyask" the state check brings the host's party (repairparty or the save). Off: every copy
    /// opens its own screen as before and a joined copy's pick is a request to the host ("partyask").
    /// </summary>
    public sealed class Partysel
    {
        /// <summary>The field on players.party.done that says the host's party came from a story's party screen.</summary>
        public const string FinishField = "finish";
        /// <summary>How long a joined copy that skipped a story screen waits for the host's party (a person picks there).</summary>
        public const double WaitSeconds = 600;
        public const string ScreenKey = "party-select";
        public const string SkipLine = "the host picks the party for this scene; your party becomes the host's when the host confirms its party screen";

        /// <summary>Whether this copy skips a story's party screen: only a welcomed joined copy with the switch on.</summary>
        public static bool SkipHere(bool joinedAndWelcomed, bool switchOn) { return joinedAndWelcomed && switchOn; }

        bool _hostStoryOpen, _finishDue;
        double _waitUntil = -1;

        public int Skipped { get; private set; }
        public int Finished { get; private set; }
        public int Expired { get; private set; }
        public int HostStory { get; private set; }

        // ---------------------------------------------------------------- host

        /// <summary>Host: a story's ShowPartySelection is about to open the party screen here.</summary>
        public void HostStoryScreen() { _hostStoryOpen = true; HostStory++; }

        /// <summary>Any copy: the party screen closed (after a confirm or without one).</summary>
        public void ScreenClosed() { _hostStoryOpen = false; }

        /// <summary>Host: its party screen was confirmed (SetGroup runs before the screen closes); remembers whether the
        /// next players.party.done carries <see cref="FinishField"/>.</summary>
        public void HostConfirmed() { _finishDue = _hostStoryOpen; }

        /// <summary>Host: adds <see cref="FinishField"/> to a players.party.done: "1" when its confirm came from a story screen
        /// (once), and "0" otherwise when this host has the switch on, so a joined copy still waiting after a skipped
        /// screen (the host closed it without a confirm) does not take a later recruit or dismissal for the screen's
        /// finish. Without the switch here no field goes out (a joined copy then falls back to its wait).</summary>
        public Dictionary<string, string> MarkDone(Dictionary<string, string> done, bool switchOn = true)
        {
            if (done == null) done = new Dictionary<string, string>();
#if COOP_MUT
            if (Mut.On("partysel_finish_never")) _finishDue = false;
#endif
            if (_finishDue) done[FinishField] = "1";
            else if (switchOn) done[FinishField] = "0";
            _finishDue = false;
            return done;
        }

        // ---------------------------------------------------------------- joined copy

        /// <summary>Joined copy: a story's party screen was skipped here; the host's party is awaited.</summary>
        public void Skip(double now) { Skipped++; _waitUntil = now + WaitSeconds; }

        public bool Waiting(double now) { return _waitUntil >= 0 && now <= _waitUntil; }

        /// <summary>
        /// Joined copy, a players.party.done that was taken: true when this copy must also run the story screen's finish
        /// (bring the party into play), that is when it skipped a story screen and still waits, or the host says its
        /// party came from a story screen (an action list that ran on the host only). Ends the wait.
        /// </summary>
        public bool OnDone(Dictionary<string, string> done, double now)
        {
            string f = null;
            bool said = done != null && done.TryGetValue(FinishField, out f);
            bool finish = said ? f == "1" : Waiting(now);   // no field: an older host, or the switch off there
            _waitUntil = -1;
            if (finish) Finished++;
            return finish;
        }

        /// <summary>Joined copy, each tick: true once when the wait ran out (the host closed its screen without a pick, or
        /// "partyask" is off: the state check decides).</summary>
        public bool Expire(double now)
        {
            if (_waitUntil < 0 || now <= _waitUntil) return false;
            _waitUntil = -1; Expired++;
            return true;
        }

        /// <summary>The bot's report: counts, and "fail:" naming what is unmet among the wanted words (skipped, finished,
        /// host-story, waiting, not-waiting), each counted since <paramref name="mark"/>.</summary>
        public string Report(IList<string> wanted, int[] mark, double now, bool screenOpen)
        {
            int skipped = Skipped - (mark != null ? mark[0] : 0), finished = Finished - (mark != null ? mark[1] : 0), host = HostStory - (mark != null ? mark[2] : 0);
            string counts = "skipped " + skipped + ", finished " + finished + ", host story screens " + host + ", expired " + Expired
                + (Waiting(now) ? ", waiting for the host's party" : "") + ", party screen " + (screenOpen ? "open" : "closed") + " here";
            var unmet = new List<string>();
            foreach (string w in wanted ?? new string[0])
            {
                if (w == "skipped" && skipped < 1) unmet.Add("no story party screen skipped here");
                else if (w == "finished" && finished < 1) unmet.Add("no host party applied with the screen's finish");
                else if (w == "host-story" && host < 1) unmet.Add("no story party screen opened here as the host");
                else if (w == "waiting" && !Waiting(now)) unmet.Add("not waiting for the host's party");
                else if (w == "not-waiting" && Waiting(now)) unmet.Add("still waiting for the host's party");
                else if (w == "closed" && screenOpen) unmet.Add("the party screen is open here");
                else if (w == "open" && !screenOpen) unmet.Add("the party screen is not open here");
                else if (w != "skipped" && w != "finished" && w != "host-story" && w != "waiting" && w != "not-waiting" && w != "closed" && w != "open") unmet.Add("unknown word " + w);
            }
            return (unmet.Count == 0 ? "ok: " : "fail: " + string.Join("; ", unmet.ToArray()) + " (") + counts + (unmet.Count == 0 ? "" : ")");
        }

        public int[] Mark() { return new[] { Skipped, Finished, HostStory }; }
    }
}

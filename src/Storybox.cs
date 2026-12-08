using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #375, free of game types: story message boxes are answered by the host.
    ///
    /// Some story choices are a yes/no message box, not a conversation: the game actions ShowDialogBox (OnAccept /
    /// OnCancel), ShowMessageBox (OnClose) and, with kingdom management on Auto, EnterKingdomArea ("spend time in the
    /// kingdom?", whose answer runs a kingdom AI day). They sit in conversation answers, cutscenes and area triggers,
    /// so every copy shows its own box and each player's click decided on that copy alone. Here:
    /// - the host's click is sent (topic "box.answer": the box's key, the button) and its own box works as before;
    /// - switch "storybox" (opt-in, both copies): a welcomed joined copy shows no box of its own. It says the question
    ///   on screen and waits; when the host's answer comes (or had already come, kept HostAnswerKeep seconds) the
    ///   copy runs its own box's callback with the host's button, so the same branch runs, and says so. A question
    ///   the host's game never asks is dropped after PendingKeep seconds, with a line;
    /// - the Auto-kingdom box (KingdomKey) never runs its callback on a joined copy, switch or not: that would run a
    ///   kingdom day there alone. The kingdom's day is the host's; its result comes by the kingdom repair or its save.
    /// Boxes are matched by key (the action's type and its text's localization key, the same on every copy whatever
    /// the language), oldest first.
    /// </summary>
    public sealed class StoryBoxes
    {
        public const string Topic = "box.answer";
        /// <summary>The key of EnterKingdomArea's "spend time in the kingdom?" box (its text is a UI string).</summary>
        public const string KingdomKey = "EnterKingdomArea";
        /// <summary>A host answer no box here has asked for yet is kept this long (the host was quicker).</summary>
        public const double HostAnswerKeep = 60;
        /// <summary>A box here waits this long for the host's answer, then is dropped (the host's game did not ask).</summary>
        public const double PendingKeep = 120;
        /// <summary>At most this many host answers or waiting boxes are kept (the oldest goes).</summary>
        public const int MaxKept = 16;

        /// <summary>The box's key: the action's type, and the text's localization key when it has one.</summary>
        public static string Key(string actionType, string textKey)
        {
            string a = string.IsNullOrEmpty(actionType) ? "?" : actionType;
            return string.IsNullOrEmpty(textKey) ? a : a + ":" + textKey;
        }

        /// <summary>The kingdom's Auto box never runs its callback on a joined copy (a kingdom day on that copy alone).</summary>
        public static bool CallbackRunsOnClient(string key)
        {
#if COOP_MUT
            if (Mut.On("storybox_kingdom_day_on_client")) return true;
#endif
            return key != KingdomKey;
        }

        /// <summary>Short text for a line: at most 80 characters, on one line.</summary>
        public static string Short(string text)
        {
            string t = (text ?? "").Replace('\n', ' ').Replace('\r', ' ').Trim();
            if (t.Length > 80) t = t.Substring(0, 77) + "...";
            return t == "" ? "a story question" : "'" + t + "'";
        }

        public static Dictionary<string, string> Answer(string key, string button)
        {
            return new Dictionary<string, string> { { "key", key ?? "" }, { "button", button ?? "" } };
        }

        public static string WaitLine(string text) { return "Co-op: the host answers this story question for everyone: " + Short(text) + "; your copy follows the host's answer"; }
        public static string AnsweredLine(string text, string button, bool ran)
        {
            return "Co-op: the host answered " + Short(text) + " with '" + (string.IsNullOrEmpty(button) ? "?" : button) + "'"
                + (ran ? "; your copy did the same" : "; its result comes with the host's state");
        }
        public static string DroppedLine(string text) { return "Co-op: the host's game did not ask " + Short(text) + "; nothing was done here (your copy follows the host's save)"; }
        public static string KingdomLine() { return "Co-op: time in the kingdom is the host's; your answer here changes nothing (the kingdom follows the host's)"; }

        sealed class Held { public string Key, Button; public int Id; public double At; }
        readonly List<Held> _answers = new List<Held>();   // host answers no box here has used yet
        readonly List<Held> _waiting = new List<Held>();   // boxes here waiting for the host
        int _nextId;

        public int Waiting { get { return _waiting.Count; } }
        public int AnswersKept { get { return _answers.Count; } }

        /// <summary>
        /// Client: a box with this key opens here. Returns the host's button when its answer is already here (it is
        /// used up), else null and <paramref name="id"/> names the waiting box.
        /// </summary>
        public string Open(string key, double now, out int id)
        {
            Expire(now);
            id = 0;
            for (int i = 0; i < _answers.Count; i++)
                if (_answers[i].Key == key) { string b = _answers[i].Button; _answers.RemoveAt(i); return b; }
            id = ++_nextId;
            _waiting.Add(new Held { Key = key, Id = id, At = now });
            if (_waiting.Count > MaxKept) _waiting.RemoveAt(0);
            return null;
        }

        /// <summary>Client: the host's answer arrived. Returns the waiting box it answers (oldest with that key), or 0 when it is kept for later.</summary>
        public int HostAnswer(string key, string button, double now)
        {
            Expire(now);
#if COOP_MUT
            if (!Mut.On("storybox_answer_not_matched"))
#endif
            for (int i = 0; i < _waiting.Count; i++)
                if (_waiting[i].Key == key) { int id = _waiting[i].Id; _waiting.RemoveAt(i); return id; }
            _answers.Add(new Held { Key = key, Button = button, At = now });
            if (_answers.Count > MaxKept) _answers.RemoveAt(0);
            return 0;
        }

        /// <summary>Drops host answers kept too long and returns the boxes here that waited too long.</summary>
        public List<int> Expire(double now)
        {
#if COOP_MUT
            if (!Mut.On("storybox_old_answer_kept"))
#endif
            _answers.RemoveAll(h => now - h.At > HostAnswerKeep);
            var gone = new List<int>();
            for (int i = _waiting.Count - 1; i >= 0; i--)
                if (now - _waiting[i].At > PendingKeep) { gone.Insert(0, _waiting[i].Id); _waiting.RemoveAt(i); }
            return gone;
        }

        /// <summary>A load or the end of the session: everything goes. Returns the boxes that were waiting.</summary>
        public List<int> Clear()
        {
            var gone = new List<int>();
            foreach (Held h in _waiting) gone.Add(h.Id);
            _waiting.Clear(); _answers.Clear();
            return gone;
        }
    }
    /// <summary>
    /// Finding U5 (docs/risks/n-player-edge-cases.md, sweep F), switch "boxspeaker" (needs "storybox" and "dlgspeaker"):
    /// a story box that opens while a conversation runs belongs to the conversation's speaker, as its answers do
    /// (decision D1). Game-free; the game part is src/Game/GameBridge.Storybox.cs.
    /// - Host: when the box opens and the speaker is a joined player who is present, the host's own box is not shown;
    ///   it is held for that player (Hold). The speaker's copy shows its box, and its click comes as "box.ask" (key,
    ///   button). The host checks it (Ask): a box with that key is still held, and the asker is its owner. Then the host
    ///   runs its own callback with that button and sends "box.answer" as for its own click, so every copy, the
    ///   speaker's too, runs the host's branch.
    /// - The host takes the box back and shows it itself (Reclaim) when the owner leaves the session, is no longer the
    ///   speaker of a conversation still open (handed on, or taken over by the host), is away (Esc menu, kingdom
    ///   screens, loading, another area) for DialogSpeaker.AwaySeconds, or has not answered in OwnerKeep seconds (the
    ///   other copies drop a waiting box after StoryBoxes.PendingKeep).
    /// - The kingdom's "spend time" box is always the host's (it runs a kingdom day), and so is a box with no
    ///   conversation open, or whose speaker is the host or not present.
    /// - Joined copy: only the speaker's copy shows its box; the click does not run its branch there, it asks the host,
    ///   and the copy waits for "box.answer" like every other copy.
    /// </summary>
    public sealed class StoryBoxOwners
    {
        /// <summary>The speaker's copy to the host: its click on a box the host holds for it. Fields key, button.</summary>
        public const string AskTopic = "box.ask";
        /// <summary>The owner has this long to answer; then the host shows the box and answers it.</summary>
        public const double OwnerKeep = 45;

        /// <summary>Who answers a box that opens now on the host: the conversation's speaker when that is a joined player who is present, else the host.</summary>
        public static int OwnerFor(string key, bool conversationOpen, int speaker, int hostId, bool speakerPresent)
        {
#if COOP_MUT
            if (Mut.On("boxspeaker_always_host")) return hostId;
#endif
            if (key == StoryBoxes.KingdomKey || !conversationOpen || speaker < 0 || speaker == hostId || !speakerPresent) return hostId;
            return speaker;
        }

        /// <summary>Joined copy: does this copy show the box itself (it is the open conversation's speaker, as the host last said)?</summary>
        public static bool SpeakerShows(string key, int viewSpeaker, int me, int hostId)
        {
            return key != StoryBoxes.KingdomKey && viewSpeaker >= 0 && viewSpeaker != hostId && viewSpeaker == me;
        }

        /// <summary>A button the host accepts from a box.ask (the game's BoxButton names).</summary>
        public static bool ValidButton(string button) { return button == "Yes" || button == "No" || button == "Close"; }

        public static Dictionary<string, string> AskMessage(string key, string button) { return StoryBoxes.Answer(key, button); }

        public const string WhyNoBox = "the story question is no longer open (the host answered it or took it over)";
        public const string WhyNotOwner = "only the player who picks this conversation's answers confirms its story question";
        public const string WhyButton = "that is not a button of a story question";

        public static string HoldLine(string owner, string text) { return "Co-op: " + (string.IsNullOrEmpty(owner) ? "the speaker" : owner) + " answers the story question " + StoryBoxes.Short(text) + " (they picked the answer); your copy follows their answer"; }
        public static string AskLine(string text) { return "Co-op: you answer " + StoryBoxes.Short(text) + " for everyone; the host runs your answer and every copy follows it"; }
        public static string ReclaimLine(string owner, string text, string why) { return "Co-op: " + (string.IsNullOrEmpty(owner) ? "the speaker" : owner) + " did not answer " + StoryBoxes.Short(text) + " (" + why + "); the host answers it"; }

        public const string ReclaimGone = "left the session", ReclaimHanded = "the conversation is someone else's now", ReclaimAway = "away", ReclaimLate = "no answer in time", ReclaimEnd = "the session ended";

        sealed class Held { public int Id, Owner; public string Key; public double At, AwaySince = -1; }
        readonly List<Held> _held = new List<Held>();
        int _nextId;

        public int Count { get { return _held.Count; } }
        public int Asks { get; private set; }
        public int Refused { get; private set; }

        /// <summary>Host: a box with this key is held for its owner. Returns its id.</summary>
        public int Hold(string key, int owner, double now)
        {
            var h = new Held { Id = ++_nextId, Key = key ?? "", Owner = owner, At = now };
            _held.Add(h);
            return h.Id;
        }

        /// <summary>The owner of a held box, or -1.</summary>
        public int OwnerOf(int id) { foreach (Held h in _held) if (h.Id == id) return h.Owner; return -1; }

        /// <summary>
        /// Host: player "from" answered the box with this key. Returns the held box it answers (the oldest with that
        /// key owned by that player; it is no longer held), or 0 and why not.
        /// </summary>
        public int Ask(int from, string key, string button, out string why)
        {
            why = null;
            if (!ValidButton(button)) { Refused++; why = WhyButton; return 0; }
            bool anyWithKey = false;
            for (int i = 0; i < _held.Count; i++)
            {
                if (_held[i].Key != (key ?? "")) continue;
                anyWithKey = true;
#if COOP_MUT
                if (Mut.On("boxspeaker_anyone_answers")) { int m = _held[i].Id; _held.RemoveAt(i); Asks++; return m; }
#endif
                if (_held[i].Owner != from) continue;
                int id = _held[i].Id;
                _held.RemoveAt(i);
                Asks++;
                return id;
            }
            Refused++;
            why = anyWithKey ? WhyNotOwner : WhyNoBox;
            return 0;
        }

        /// <summary>
        /// Host, once a second: the boxes the host takes back (it shows and answers them itself), with why. connected:
        /// the player is in the session; present: not away; speaker: the open conversation's speaker, -1 when none is open
        /// (a box outlives its conversation: its owner keeps it).
        /// </summary>
        public List<KeyValuePair<int, string>> Reclaim(double now, Func<int, bool> connected, Func<int, bool> present, int speaker)
        {
            var back = new List<KeyValuePair<int, string>>();
            for (int i = 0; i < _held.Count; i++)
            {
                Held h = _held[i];
                string why = null;
                if (connected != null && !connected(h.Owner)) why = ReclaimGone;
                else if (speaker >= 0 && speaker != h.Owner) why = ReclaimHanded;
                else if (present != null && !present(h.Owner))
                {
                    if (h.AwaySince < 0 || now < h.AwaySince) h.AwaySince = now;
                    else if (now - h.AwaySince >= DialogSpeaker.AwaySeconds) why = ReclaimAway;
                }
                else h.AwaySince = -1;
                bool late = now - h.At >= OwnerKeep;
#if COOP_MUT
                if (Mut.On("boxspeaker_never_late")) late = false;
#endif
                if (why == null && late) why = ReclaimLate;
                if (why == null) continue;
                back.Add(new KeyValuePair<int, string>(h.Id, why));
                _held.RemoveAt(i); i--;
            }
            return back;
        }

        /// <summary>A load or the end of the session: every held box goes back to the host. Returns their ids.</summary>
        public List<int> Clear()
        {
            var ids = new List<int>();
            foreach (Held h in _held) ids.Add(h.Id);
            _held.Clear();
            return ids;
        }
    }
}

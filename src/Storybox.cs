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
}

using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The "conversation begins" hook's prefix only notes what was scheduled; the hook stays core (its postfix
        /// announces every conversation), so switching "dlgreplace" off never takes the hook away.</summary>
        static readonly OwnerPart DlgreplaceOwners = new OwnerPart(Core, "src/Dlgreplace.cs").Patches("DialogBeganPrefix");
    }

    public static partial class Topicdrift
    {
        static readonly TopicPart DlgreplaceTopics = new TopicPart("src/Dlgreplace.cs").Add(
            T(DialogReplace.Topic, TopicKind.Event).Checked("story.flags").Because("the replacement's own actions run on every copy as they arrive; what they changed is still compared by the story keys afterwards"));
    }

    /// <summary>
    /// Switch "dlgreplace" (owner's answer, 2026-12-15: "should a refused conversation's side effects reach the other players
    /// straight away?" - yes), free of game types.
    ///
    /// The game (2.1.7b IL, DialogController.StartScheduledDialogImmediately): it takes Player.Dialog.Scheduled; returns
    /// early with nothing run when nothing is scheduled, when the Dialog mode is already active ("Trying to start dialog
    /// twice") or when the game is over. Otherwise it checks the conversation's own Conditions, its first cue and whether
    /// the first speaker is held by a cutscene that forbids conversations. If any fails, it runs
    /// BlueprintDialog.ReplaceActions (inside ClickedUnitData(first speaker) and MapObjectData(map object)), Clear()s and
    /// raises the finish handlers: no conversation opens. Example: the House at the Edge of Time's mirrors, where a mirror
    /// in the wrong order runs a bark and sets MirrorOrder back to 0 (docs/progress/2026-12-14-house-mirrors-replaced.md).
    ///
    /// Before: only the host's game can run this (a joined copy's own conversation starts are cancelled and wait for the
    /// host's), and the mod's "conversation begins" postfix returned when no conversation was open, so nothing was sent.
    /// The joined copies kept the old flags until a state check's story key brought the host's values, seconds later.
    /// Now: the host tells everyone "dialog.replaced" with the conversation and its first speaker and map object, and
    /// each joined copy runs the same ReplaceActions, in the same context, in the order of the host's conversation steps
    /// (it is one of them). A cutscene on a joined copy that asked for that conversation is let go, as the host's
    /// finish handlers let its own go. The state check still compares the outcome. Each joined copy plays the message
    /// itself, so it holds for every joined player of a table of up to four.
    /// Not run in the game when written.
    /// </summary>
    public static class DialogReplace
    {
        public const string Topic = "dialog.replaced";

        /// <summary>
        /// Host, the prefix's view of StartScheduledDialogImmediately (taken before it runs). Null when this call cannot
        /// reach ReplaceActions at all (one of the early returns).
        /// </summary>
        public sealed class Before
        {
            public string Dialog = "", Name = "", Unit = "", MapObject = "";
            public bool HasReplaceActions;
            public Dictionary<string, string> Place;   // map object id and position, as dialog.start carries them
        }

        /// <summary>Whether the call reaches the conditions check: something scheduled, no Dialog mode yet, game not over.</summary>
        public static bool Reaches(bool scheduled, bool dialogModeActive, bool gameOver)
        {
            return scheduled && !dialogModeActive && !gameOver;
        }

        /// <summary>
        /// Host, after the call: whether the game ran the scheduled conversation's ReplaceActions instead of starting it.
        /// before: null when the prefix saw an early return. openAfter: a conversation is open now (DialogController.Dialog);
        /// dialogModeAfter: the Dialog mode is active now.
        /// </summary>
        public static bool Replaced(Before before, bool openAfter, bool dialogModeAfter)
        {
            if (before == null || string.IsNullOrEmpty(before.Dialog)) return false;
#if COOP_MUT
            if (Mut.On("dlgreplace_never")) return false;   // twin: a refused start is not told to anyone (the state check finds it later)
#endif
            return !openAfter && !dialogModeAfter;
        }

        /// <summary>Whether to send it: replaced, and the conversation has ReplaceActions (most have none: nothing to run).</summary>
        public static bool WorthSending(Before before, bool replaced)
        {
            return replaced && before != null && before.HasReplaceActions;
        }

        /// <summary>The host's message.</summary>
        public static Dictionary<string, string> Message(Before b)
        {
            var v = new Dictionary<string, string> { { "dialog", b.Dialog }, { "name", b.Name ?? "" } };
            if (!string.IsNullOrEmpty(b.Unit)) v["unit"] = b.Unit;
            if (b.Place != null) foreach (KeyValuePair<string, string> kv in b.Place) if (!v.ContainsKey(kv.Key)) v[kv.Key] = kv.Value;
            return v;
        }

        public enum Play { Run, Unknown, Off }

        /// <summary>
        /// Joined copy, when the step reaches the head of the host's conversation steps. The step never waits: the host has
        /// no conversation open after it, and anything before it in the queue (an end) has been played already.
        /// </summary>
        public static Play OnStep(bool switchOn, bool blueprintKnown)
        {
            if (!switchOn) return Play.Off;
            return blueprintKnown ? Play.Run : Play.Unknown;
        }

        public static string RunLine(string name) { return "Co-op: the host's game refused to start '" + name + "' and ran its replacement instead; running the same here"; }
        public static string UnknownLine(string name) { return "Co-op: the host's game refused to start '" + name + "' and ran its replacement; that conversation is unknown here, the state check will bring the outcome"; }
        public static string OffLine(string name) { return "Co-op: the host's game refused to start '" + name + "' and ran its replacement; switch dlgreplace is off here, the state check will bring the outcome"; }
        public static string HostLine(string name) { return "Co-op: the game refused to start '" + name + "' and ran its replacement; telling the others to run it too"; }
    }
}

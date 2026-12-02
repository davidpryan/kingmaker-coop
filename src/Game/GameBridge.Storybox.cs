using System;
using System.Collections.Generic;
using System.Globalization;
using Kingmaker;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "storybox" part (issue #375). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // Story questions asked in a message box were answered by each player on their own copy. The rules are game-free
    // in src/Storybox.cs (StoryBoxes). Here:
    // - prefix and postfix on ShowDialogBox.RunAction(), ShowMessageBox.RunAction() and EnterKingdomArea.RunAction()
    //   (Kingmaker.Designers.EventConditionActionSystem.Actions): the prefix notes which story action is running and
    //   its box's key, the postfix forgets it. Only a box opened while one of them runs is a story box;
    // - prefix on UIUtility.ShowMessageBox(string messageText, BoxType boxType, Action<BoxButton> onClose,
    //   Action<TMPro.TMP_LinkInfo> onLinkInvoke): for a story box,
    //     host: onClose is wrapped: the click is sent ("box.answer", switch "storybox") and then does what it did; the
    //       kingdom box also makes the next state check urgent (its answer ran a kingdom day here);
    //     welcomed joined copy, switch on: no box; a line says the host answers; the host's answer (now or later) runs
    //       this copy's own callback with the host's button (ShowDialogBox: OnAccept or OnCancel; ShowMessageBox:
    //       OnClose) - not for the kingdom box, whose result comes from the host;
    //     welcomed joined copy, switch off: the box as before, except the kingdom box, whose click only says that the
    //       kingdom's time is the host's (ClientWaitsForHostRolls, the rule that already skips the kingdom day here).
    //   A copy not in a session, or not yet welcomed, is left alone.
    //
    // Game members used (2.1.7b member lists and IL; nothing here has run in the game):
    //   ShowDialogBox (fields Text: LocalizedString, OnAccept, OnCancel: ActionList; RunAction() calls
    //   UIUtility.ShowMessageBox with the callback <RunAction>b__4_0(BoxButton), which runs OnAccept or OnCancel);
    //   ShowMessageBox (Text, OnClose; the same call); EnterKingdomArea (RunAction(): with the kingdom management
    //   setting on Auto, UIUtility.ShowMessageBox(UIStrings...KingdomSpendTimeDialogDesc, ..., <RunAction>b__3_0) whose
    //   callback writes KingdomState.LastRavenVisitDay/BPOnLastRavenVisit/UnrestOnLastRavenVisit and calls
    //   KingdomAIRunner.PlayOneDay() and SpendTime(); otherwise GameHelper.EnterKingdomArea(ReturnPoint), no box);
    //   UIUtility.ShowMessageBox(string messageText, BoxType boxType, Action<BoxButton> onClose, Action<TMP_LinkInfo>
    //   onLinkInvoke) (public static; raises IDialogMessageBoxUIHandler.HandleOpen); DialogMessageBoxBase.BoxButton
    //   (Close, Yes, No); LocalizedString.Key (m_Key), LocalizedString.Shared (SharedStringAsset, field String);
    //   ActionList.Actions (GameAction[]); GameAction.RunAction(), Element.GetCaption().
    //
    // Bot actions:
    //   script-box accept|cancel     runs a ShowDialogBox made in code whose OnAccept and OnCancel each hold one
    //                                counting action, and presses Yes (accept) or No (cancel) through the box's
    //                                callback, the way a click does (on a joined copy that follows the host, the box
    //                                is not shown and the press is counted as refused)
    //   box-count [reset | expect accept|cancel|none]
    //                                which of the counting action's lists ran here, and this part's counters
    public partial class GameBridge
    {
        readonly StoryBoxes _boxes = new StoryBoxes();
        readonly Dictionary<int, object> _boxCallbacks = new Dictionary<int, object>();   // waiting box id -> Action<BoxButton>
        readonly Dictionary<int, string> _boxTexts = new Dictionary<int, string>();
        string _boxKey;                 // the story action running now, and its box's key
        int _boxKeyFrame = -1;          // the frame it was noted in (a box in a later frame is not that action's)
        string _botBoxPress;            // bot: the button for the next story box ("Yes", "No", "Close")
        float _boxTickAt;
        public int BoxAnswersSent, BoxesFollowed, BoxClicksRefused, BoxesDropped, KingdomBoxesKept;
        public static int BoxBotAccepts, BoxBotCancels;

#if !COOP_STUBS
        /// <summary>Hook, prefix on a story action that may open a box: its key (type and text key).</summary>
        public void StoryBoxBegin(string actionType, Kingmaker.Localization.LocalizedString text)
        {
            string textKey = "";
            if (text != null)
            {
                textKey = text.Key ?? "";
                if (textKey == "" && text.Shared != null && text.Shared.String != null) textKey = text.Shared.String.Key ?? "";
            }
            _boxKey = StoryBoxes.Key(actionType, textKey);
            _boxKeyFrame = Time.frameCount;
        }

        /// <summary>Hook, postfix on the story actions (runs whether or not they ran).</summary>
        public void StoryBoxEnd() { _boxKey = null; }

        /// <summary>Hook, prefix on UIUtility.ShowMessageBox: false keeps the box from opening (this copy follows the host's answer).</summary>
        public bool StoryBoxShow(string text, ref Action<Kingmaker.UI.DialogMessageBoxBase.BoxButton> onClose)
        {
            string key = _boxKeyFrame == Time.frameCount ? _boxKey : null;   // an action that threw left no postfix behind
            _boxKey = null;   // one box per action run
            if (key == null || Session == null || Session.Mode == SessionMode.Offline || onClose == null) return BotPressBox(ref onClose, true);
            if (Session.Mode == SessionMode.Host)
            {
                onClose = new BoxHostWrap { Bridge = this, Key = key, Orig = onClose }.Call;
                return BotPressBox(ref onClose, true);
            }
            if (!IsWelcomedClient) return BotPressBox(ref onClose, true);
            if (!FeatureSwitches.On(FeatureSwitches.StoryBox))
            {
                if (key == StoryBoxes.KingdomKey && ClientWaitsForHostRolls) onClose = new BoxKingdomWrap { Bridge = this }.Call;
                return BotPressBox(ref onClose, true);
            }
            int id;
            string hostButton = _boxes.Open(key, Time.realtimeSinceStartup, out id);
            if (hostButton != null) { BoxFollow(onClose, key, text, hostButton); BotPressBox(ref onClose, false); return false; }
            _boxCallbacks[id] = onClose;
            _boxTexts[id] = text;
            Log("Co-op: story box '" + key + "' waits for the host's answer (box " + id + ")");
            FeedbackShow(StoryBoxes.WaitLine(text));
            BotPressBox(ref onClose, false);
            return false;
        }

        /// <summary>Bot: press the next story box (<paramref name="shown"/>: it opens here; else the press is refused, the host decides).</summary>
        bool BotPressBox(ref Action<Kingmaker.UI.DialogMessageBoxBase.BoxButton> onClose, bool shown)
        {
            string press = _botBoxPress;
            if (press == null) return shown;
            _botBoxPress = null;
            if (!shown) { BoxClicksRefused++; return false; }
            if (onClose == null) return shown;
            onClose((Kingmaker.UI.DialogMessageBoxBase.BoxButton)Enum.Parse(typeof(Kingmaker.UI.DialogMessageBoxBase.BoxButton), press));
            return false;   // pressed: no window
        }

        /// <summary>Client: run this copy's own box callback with the host's button (not for the kingdom box).</summary>
        void BoxFollow(Action<Kingmaker.UI.DialogMessageBoxBase.BoxButton> orig, string key, string text, string button)
        {
            bool run = StoryBoxes.CallbackRunsOnClient(key);
            Kingmaker.UI.DialogMessageBoxBase.BoxButton b;
            try { b = (Kingmaker.UI.DialogMessageBoxBase.BoxButton)Enum.Parse(typeof(Kingmaker.UI.DialogMessageBoxBase.BoxButton), button); }
            catch (Exception) { Log("Co-op: story box '" + key + "': the host's button '" + button + "' is unknown here; nothing done"); return; }
            if (run && orig != null)
            {
                ApplyingRemote = true;
                try { orig(b); }
                finally { ApplyingRemote = false; }
            }
            if (!run) KingdomBoxesKept++;
            BoxesFollowed++;
            Log("Co-op: story box '" + key + "': the host answered " + button + (run ? "; done the same here" : "; not run here (the host's result comes with its state)"));
            FeedbackShow(StoryBoxes.AnsweredLine(text, button, run));
        }

        sealed class BoxHostWrap
        {
            public GameBridge Bridge; public string Key; public Action<Kingmaker.UI.DialogMessageBoxBase.BoxButton> Orig;
            public void Call(Kingmaker.UI.DialogMessageBoxBase.BoxButton button)
            {
                try
                {
                    Session s = Bridge.Session;
                    if (s != null && s.Mode == SessionMode.Host && FeatureSwitches.On(FeatureSwitches.StoryBox))
                    {
                        s.SendGame("box.answer", StoryBoxes.Answer(Key, button.ToString()));
                        Bridge.BoxAnswersSent++;
                        Bridge.Log("Co-op: story box '" + Key + "' answered " + button + " here; sent to the others");
                    }
                }
                catch (Exception ex) { Bridge.Log("Co-op: story box answer not sent: " + ex.Message); }
                if (Orig != null) Orig(button);
                if (Key == StoryBoxes.KingdomKey && Bridge.Session != null && Bridge.Session.Mode == SessionMode.Host) Bridge.Session.MarkStoryChanged();
            }
        }

        sealed class BoxKingdomWrap
        {
            public GameBridge Bridge;
            public void Call(Kingmaker.UI.DialogMessageBoxBase.BoxButton button)
            {
                Bridge.KingdomBoxesKept++;
                Bridge.Log("Co-op: the kingdom's 'spend time' box was answered " + button + " here; no kingdom day is run on this copy");
                Bridge.FeedbackShow(StoryBoxes.KingdomLine());
            }
        }
#endif

        /// <summary>The game message of this part. True when the topic was it.</summary>
        bool StoryboxMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (!(topic == "box.answer")) return false;   // StoryBoxes.Topic, written out for the wiring check
#if !COOP_STUBS
            if (Session == null || Session.Mode != SessionMode.Client || !IsWelcomedClient || !FeatureSwitches.On(FeatureSwitches.StoryBox)) return true;
            string key = Value(v, "key"), button = Value(v, "button");
            int id = _boxes.HostAnswer(key, button, Time.realtimeSinceStartup);
            if (id == 0) { Log("Co-op: the host answered story box '" + key + "' with " + button + " before this copy asked; kept for " + StoryBoxes.HostAnswerKeep + " s"); return true; }
            object cb; string text;
            _boxCallbacks.TryGetValue(id, out cb); _boxTexts.TryGetValue(id, out text);
            _boxCallbacks.Remove(id); _boxTexts.Remove(id);
            BoxFollow(cb as Action<Kingmaker.UI.DialogMessageBoxBase.BoxButton>, key, text, button);
#endif
            return true;
        }

        /// <summary>Once a second: waiting boxes the host never answered are dropped; out of a session or a game, all of them.</summary>
        void StoryboxTick(Session session)
        {
            float now = Time.realtimeSinceStartup;
            if (now - _boxTickAt < 1f) return;
            _boxTickAt = now;
            bool keep = session != null && session.Mode == SessionMode.Client && InGame;
            List<int> gone = keep ? _boxes.Expire(now) : (_boxes.Waiting > 0 || _boxes.AnswersKept > 0 ? _boxes.Clear() : null);
            if (gone == null) return;
            foreach (int id in gone)
            {
                string text;
                _boxTexts.TryGetValue(id, out text);
                _boxCallbacks.Remove(id); _boxTexts.Remove(id);
                BoxesDropped++;
                Log("Co-op: story box " + id + " got no answer from the host; dropped");
                if (keep) FeedbackShow(StoryBoxes.DroppedLine(text));
            }
        }

#if !COOP_STUBS
        string StoryboxBotAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            if (w[0] == "box-count")
            {
                string state = "accept ran " + BoxBotAccepts + ", cancel ran " + BoxBotCancels + "; answers sent " + BoxAnswersSent + ", followed " + BoxesFollowed
                    + ", clicks refused " + BoxClicksRefused + ", dropped " + BoxesDropped + ", kingdom boxes kept " + KingdomBoxesKept + ", waiting " + _boxes.Waiting
                    + "; storybox " + (FeatureSwitches.On(FeatureSwitches.StoryBox) ? "on" : "off");
                if (w.Length > 1 && w[1] == "reset") { BoxBotAccepts = 0; BoxBotCancels = 0; return "ok: reset; " + state; }
                if (w.Length > 2 && w[1] == "expect")
                {
                    bool good = w[2] == "accept" ? BoxBotAccepts == 1 && BoxBotCancels == 0
                        : w[2] == "cancel" ? BoxBotCancels == 1 && BoxBotAccepts == 0
                        : w[2] == "none" ? BoxBotAccepts == 0 && BoxBotCancels == 0 : false;
                    return (good ? "ok: " : "fail: expected " + w[2] + " once; ") + state;
                }
                return "ok: " + state;
            }
            if (w[0] == "script-box")
            {
                if (!InGame) return "fail: not in a game";
                if (w.Length < 2 || (w[1] != "accept" && w[1] != "cancel")) return "fail: script-box accept|cancel";
                var box = ScriptableObject.CreateInstance<Kingmaker.Designers.EventConditionActionSystem.Actions.ShowDialogBox>();
                box.Text = new Kingmaker.Localization.LocalizedString();
                var yes = ScriptableObject.CreateInstance<BoxCountAction>(); yes.Accept = true;
                var no = ScriptableObject.CreateInstance<BoxCountAction>();
                box.OnAccept = new Kingmaker.ElementsSystem.ActionList { Actions = new Kingmaker.ElementsSystem.GameAction[] { yes } };
                box.OnCancel = new Kingmaker.ElementsSystem.ActionList { Actions = new Kingmaker.ElementsSystem.GameAction[] { no } };
                int a = BoxBotAccepts, c = BoxBotCancels, refused = BoxClicksRefused, followed = BoxesFollowed;
                _botBoxPress = w[1] == "accept" ? "Yes" : "No";
                try { box.RunAction(); }
                finally { _botBoxPress = null; }
                string ran = BoxBotAccepts > a ? "accept ran" : BoxBotCancels > c ? "cancel ran" : "nothing ran";
                return "ok: pressed " + w[1] + "; " + ran + " here" + (BoxClicksRefused > refused ? " (the press was refused: the host decides" + (BoxesFollowed > followed ? "; the host's answer was already here" : "; waiting for the host's answer") + ")" : "");
            }
            return null;
        }
#endif
    }

#if !COOP_STUBS
    /// <summary>Bot only (#375 "script-box"): counts which of a made-up story box's lists ran on this copy.</summary>
    public class BoxCountAction : Kingmaker.ElementsSystem.GameAction
    {
        public bool Accept;
        public override string GetCaption() { return "co-op bot: count a story box answer"; }
        public override void RunAction() { if (Accept) GameBridge.BoxBotAccepts++; else GameBridge.BoxBotCancels++; }
    }
#endif
}

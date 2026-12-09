using System;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "localrefuse" part (issue #38). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // Most refusals happen on a joined player's own copy, before anything is sent: a load of their own, the party
    // screen, dismissing, respec, dropping an item, the stealth button or an order for another player's character,
    // a kingdom action, a roll left to the host, a level-up the host refused. They only went to the mod's log. Now
    // each also goes through FeedbackShow (the game's own warning line and the combat log), once per kind in 20 s,
    // behind the same switch as the host's refusals ("Show refusals on screen"). Display only: no rule, order or
    // message changes, and the log lines stay as they were. The rules and the wording are in src/Localrefuse.cs.
    public partial class GameBridge
    {
        readonly LocalRefusals _localRefusals = new LocalRefusals();
        bool _localRefuseInSession;

        /// <summary>Lines about refusals made on this copy that went to the screen (bot: "refusals-shown").</summary>
        public int LocalRefusalsShown { get { return _localRefusals.Shown; } }

        // #160: the wait for a free screen is FeedbackShow's now (ScreenLines), shared with the host's lines; this
        // part only keeps "once per kind in some seconds" and never holds a line itself.
        const bool LocalRefuseScreenBusy = false;

        /// <summary>
        /// A joined player's own input was refused on this copy: say why on screen ("Co-op: " + text), at most once
        /// per key in <paramref name="seconds"/>. Urgent: a loading screen follows, so it is not pushed out by another line.
        /// </summary>
        void LocalRefuseShow(string key, string text, float seconds = LocalRefusals.DefaultSeconds, bool urgent = false)
        {
            try
            {
                Session session = Session;
                if (session == null || session.Mode != SessionMode.Client || !session.Welcomed) return;
                if (!FeatureSwitches.On(FeatureSwitches.Refusals)) return;   // off: only in the log, as before
                string show = _localRefusals.Offer(key, "Co-op: " + text, Time.realtimeSinceStartup, seconds, LocalRefuseScreenBusy, urgent);
                if (show != null) FeedbackShow(show, urgent ? ScreenLines.Urgent : ScreenLines.Local);
            }
            catch (Exception ex) { Once("localrefuse-show", "Co-op: could not show a refusal made here on screen: " + ex.Message); }
        }

        /// <summary>Every frame: a line held back while the screen's warning line was busy.</summary>
        void LocalRefuseTick(Session session)
        {
            bool joined = session != null && session.Mode == SessionMode.Client && session.Welcomed;
            if (joined != _localRefuseInSession) { _localRefuseInSession = joined; _localRefusals.Forget(); _feedbackLines.Forget(); }
            if (!joined) return;
            string show = _localRefusals.Tick(Time.realtimeSinceStartup, LocalRefuseScreenBusy);
            if (show != null) FeedbackShow(show, ScreenLines.Local);
        }

        /// <summary>From OnInteract: this player's own character used something whose roll is left to the host.</summary>
        void LocalRefuseRoll(string roll)
        {
            string what = roll == "lock" ? "lockpicking" : roll == "disarm" ? "disarming the trap" : roll == "search" ? "searching"
                : roll == "skill check" ? "this skill check" : null;
            if (what != null) LocalRefuseShow("roll-" + roll, LocalRefusals.RollLine(what));
        }

        /// <summary>
        /// From OnLocalRun: an order was cancelled here. Only "belongs to another player" is explained, and only when
        /// the player gave it: the character is selected and a mouse button or key went down or up in this frame (the
        /// game's own party AI also makes orders for those characters; they are cancelled the same way, silently).
        /// </summary>
        void LocalRefuseOrder(string unitId, string unitName, object unit, bool isParty, string verdict)
        {
            if (!isParty || verdict == null || !verdict.StartsWith(LocalRefusals.BelongsVerdict, StringComparison.Ordinal)) return;
#if !COOP_STUBS
            try
            {
                var selection = Kingmaker.UI.Selection.SelectionManager.Instance;   // not SelectionManagerBase.Instance: nothing assigns that one (2.1.7b IL), so the player-click guess never held
                var data = unit as Kingmaker.EntitySystem.Entities.UnitEntityData;
                if (selection == null || data == null || !selection.IsSelected(data)) return;
                bool input = Input.anyKeyDown || Input.GetMouseButtonUp(0) || Input.GetMouseButtonUp(1);
                if (!input) return;
            }
            catch (Exception ex) { Once("localrefuse-order", "Co-op: cannot tell whether a cancelled order was the player's own: " + ex.Message); return; }
            LocalRefuseShow("order-" + unitId, LocalRefusals.OrderLine(unitName, verdict), LocalRefusals.OrderSeconds);
#endif
        }

        /// <summary>Bot: "refusals-shown [at-least]" (lines about refusals made on this copy that went to the screen),
        /// "refuse-here &lt;key&gt; &lt;text&gt;" (shows one through the same path, to see the line in the game).</summary>
        string LocalRefuseBotAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            if (w[0] == "refusals-shown")
            {
                int least = 0;
                if (w.Length > 1 && !int.TryParse(w[1], out least)) return "fail: refusals-shown [at-least]";
                string said = "shown " + _localRefusals.Shown + " skipped " + _localRefusals.Skipped + (_localRefusals.Last != "" ? " last '" + _localRefusals.Last + "'" : "")
                    + "; all lines on screen " + _feedbackLines.Shown + " waiting " + _feedbackLines.Waiting + " dropped " + _feedbackLines.Dropped;
                return (_localRefusals.Shown >= least ? "ok: " : "fail: wanted at least " + least + ", ") + said;
            }
            if (w[0] == "refuse-here")
            {
                if (w.Length < 3) return "fail: refuse-here <key> <text>";
                if (session == null || session.Mode != SessionMode.Client || !session.Welcomed) return "fail: only on a joined copy";
                int before = _localRefusals.Shown + _localRefusals.Skipped;
                LocalRefuseShow(w[1], string.Join(" ", w, 2, w.Length - 2));
                return _localRefusals.Shown + _localRefusals.Skipped > before ? "ok: shown " + _localRefusals.Shown + " skipped " + _localRefusals.Skipped
                    : "ok: held or switched off (shown " + _localRefusals.Shown + ")";
            }
            return null;
        }
    }
}

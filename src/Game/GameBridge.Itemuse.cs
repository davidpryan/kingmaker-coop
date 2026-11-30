using System;
using System.Collections.Generic;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: the "itemuse" part (issue #146). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // A joined player's "use" in the inventory window is cancelled on their copy and asked of the host (item.use).
    // The host used to drop it with a log line only when the character was not the asker's, when it had no usable
    // copy of the item, or when its game refused. Now each of these is answered through Session.Refuse (shown on the
    // asker's screen, rate-limited there), and a joined copy explains a click for another player's character at once
    // and does not send it. Behind the switch "itemanswers"; off: as before. The wording is in src/Itemuse.cs.
    public partial class GameBridge
    {
        int _itemuseRefused, _itemuseNotSent;

        /// <summary>Host: item uses asked by players that were answered with a reason (bot: "itemuse-answers").</summary>
        public int ItemUseRefused { get { return _itemuseRefused; } }

        /// <summary>
        /// Joined copy, from OnUseFromInventory before anything is sent: true when the user belongs to another player.
        /// The reason goes on screen (once per character in 20 s) and the request is not sent.
        /// </summary>
        bool ItemuseNotYours(string unitId, string unitName)
        {
            try
            {
                Session session = Session;
                if (session == null || !FeatureSwitches.On(FeatureSwitches.ItemAnswers)) return false;
                int owner = session.OwnerOf(unitId);
                if (owner == session.LocalId) return false;
                _itemuseNotSent++;
                LocalRefuseShow(ItemUseAnswers.NotYoursKey(unitId), ItemUseAnswers.NotYoursLine(unitName, session.PlayerName(owner)));
                FeedbackSay("itemuse-notyours", "Co-op: an item use for " + unitName + " was not sent: the character is another player's");
                return true;
            }
            catch (Exception ex) { Once("itemuse-notyours-failed", "Co-op: could not check whose character an item use was for: " + ex.Message); return false; }
        }

        /// <summary>Host, from ApplyItemUse: tell the asking player why the item was not used (null: it was).</summary>
        void ItemuseAnswer(int fromPlayer, string reason)
        {
            if (reason == null) return;
            try
            {
                Session session = Session;
                if (session == null || !FeatureSwitches.On(FeatureSwitches.ItemAnswers)) return;
                _itemuseRefused++;
                session.Refuse(fromPlayer, reason, new Dictionary<string, string> { { "kind", ItemUseAnswers.Kind } });
            }
            catch (Exception ex) { Once("itemuse-answer-failed", "Co-op: could not tell a player why an item was not used: " + ex.Message); }
        }

        /// <summary>
        /// Bot: "itemuse-answers [at-least]" (host: item uses answered with a reason; joined copy: uses not sent),
        /// "itemuse-ask &lt;unit&gt; [item guid]" (joined copy: sends item.use as it is, without the check made here, for an
        /// item the host cannot have by default: the host must answer with a reason).
        /// </summary>
        string ItemuseBotAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            if (w[0] == "itemuse-answers")
            {
                int least = 0;
                if (w.Length > 1 && !int.TryParse(w[1], out least)) return "fail: itemuse-answers [at-least]";
                int n = session != null && session.Mode == SessionMode.Host ? _itemuseRefused : _itemuseNotSent;
                return (n >= least ? "ok: " : "fail: wanted at least " + least + ", ") + "answered on the host " + _itemuseRefused + ", not sent from here " + _itemuseNotSent;
            }
            if (w[0] == "itemuse-ask")
            {
                if (w.Length < 2) return "fail: itemuse-ask <unit> [item guid]";
                if (session == null || session.Mode != SessionMode.Client || !session.Welcomed) return "fail: only on a joined copy";
#if !COOP_STUBS
                var unit = BotUnit(w[1]);
                if (unit == null) return "fail: no party member '" + w[1] + "'";
                string guid = w.Length > 2 ? w[2] : "00000000000000000000000000000000";
                session.SendGame("item.use", new Dictionary<string, string> { { "item", guid }, { "user", HostId(unit) }, { "name", "the bot's test item" } });
                return "ok: asked the host to use " + guid + " for " + unit.CharacterName;
#else
                return "skip: not in the stand-in build";
#endif
            }
            return null;
        }
    }
}

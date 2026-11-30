using System;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "gearowner" part (issue #147). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // Equipment is its owner's: every other copy puts back what the owner reported, once a second, so an item a
    // player drags onto another player's character jumps off again. The session notices when that undoes a change
    // made on this copy (Session.GearNotice, game-free, src/Gearowner.cs); this part shows the line on screen
    // through FeedbackShow (the game's warning line and the combat log), and only when the player released a mouse
    // button shortly before, so a difference the game or the host's inventory made is not blamed on the player.
    // Display only, on the host's copy too. Switch "gearowner".
    public partial class GameBridge
    {
        int _gearShownSerial, _gearLines, _gearQuiet;
        float _gearInputAt = -100f, _gearPendingAt = -100f;
        string _gearPending = "";

        void GearownerTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline) { _gearShownSerial = 0; _gearPending = ""; return; }
            float now = Time.realtimeSinceStartup;
#if !COOP_STUBS
            if (Input.GetMouseButtonUp(0) || Input.GetMouseButtonUp(1)) _gearInputAt = now;
#endif
            int serial = session.GearSerial;
            if (serial < _gearShownSerial) _gearShownSerial = serial;   // a new session counts from 0 again
            if (serial > _gearShownSerial)
            {
                _gearShownSerial = serial;
                if (session.GearSeconds <= 2 && session.GearNotice != "")
                {
                    if (GearOwner.PlayerDidIt(now, _gearInputAt)) { _gearPending = "Co-op: " + session.GearNotice; _gearPendingAt = now; }
                    else { _gearQuiet++; FeedbackSay("gearowner-quiet", "Co-op: equipment put back without a line on screen: no mouse button was released in the " + GearOwner.InputSeconds.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " s before"); }
                }
            }
            if (_gearPending == "") return;
            if (now - _gearPendingAt > GearOwner.HoldSeconds) { _gearPending = ""; return; }
            if (LocalRefuseScreenBusy) return;   // FeedbackShow would drop it: try again next frame
            string text = _gearPending;
            _gearPending = "";
            _gearLines++;
            FeedbackShow(text);
        }

        /// <summary>
        /// Bot: "gear-take-off &lt;unit&gt;" (takes one worn item off a character of ANOTHER player on this copy, as a drag
        /// in the inventory window does; it counts as the player's mouse release, the bot uses no mouse),
        /// "gear-lines [at-least]" (whose-gear lines that went to the screen on this copy).
        /// </summary>
        string GearownerBotAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            if (w[0] == "gear-take-off")
            {
                if (w.Length < 2) return "fail: gear-take-off <unit>";
                if (session == null || session.Mode == SessionMode.Offline) return "fail: no session";
                var unit = BotUnit(w[1]);
                if (unit == null) return "fail: no party member '" + w[1] + "'";
                if (session.OwnerOf(HostId(unit)) == session.LocalId) return "skip: " + unit.CharacterName + " is this player's own character";
                foreach (var slot in unit.Body.AllSlots)
                {
                    var item = slot.MaybeItem;
                    if (item == null || item.Blueprint == null) continue;
                    slot.RemoveItem();
                    if (slot.MaybeItem != null) continue;   // the game would not let go of this one; try the next
                    _gearInputAt = Time.realtimeSinceStartup;
                    return "ok: took " + item.Blueprint.name + " off " + unit.CharacterName + " on this copy only (it should be put back within a second)";
                }
                return "skip: " + unit.CharacterName + " wears nothing that can be taken off";
            }
            if (w[0] == "gear-lines")
            {
                int least = 0;
                if (w.Length > 1 && !int.TryParse(w[1], out least)) return "fail: gear-lines [at-least]";
                if (session == null || session.Mode == SessionMode.Offline) return "fail: no session";
                string said = "shown " + _gearLines + ", not shown (no mouse) " + _gearQuiet + ", put back " + session.GearUndone + (session.GearNotice != "" ? ", newest '" + session.GearNotice + "'" : "");
                return (_gearLines >= least ? "ok: " : "fail: wanted at least " + least + ", ") + said;
            }
            return null;
        }
    }
}

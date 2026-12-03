using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: the "storyfix" part's test-bot actions. The repairs themselves are in GameBridge.Repair.cs
    // (switches repairparty, repairlevels, repairroster); the rules and counters in src/Storyfix.cs.
    //
    //   story-break party <member>   this copy only: the member goes to the reserve (Player.RemoveCompanion, as the
    //                                party screen does), nothing is sent: story.party differs until it is corrected
    //   story-break roster <member>  this copy only: the member leaves the story's way (the game's own Unrecruit
    //                                action, onto the lost list), nothing is sent: story.roster and story.party differ
    //   story-break levels           host: the next level-up made here is applied and kept for the repair but not sent
    //                                to the others (levelup.done), so story.levels differs on the joined copies
    //   storyfix-print               this copy: per story key, corrections in place tried/done/fell back to a save
    //   storyfix-done <key>          this copy: ok when the key (party, levels, roster, or story.<key>) was corrected in
    //                                place at least once and found in step afterwards (#483), and never ended in asking
    //                                for the host's save
    // Game members: Player.RemoveCompanion(unit, stayInGame), PartyCharacters, MainCharacter; the Unrecruit action as
    // the "dismiss ... lost" shortcut uses it (GameBridge.BotParty.cs). No hook, no reflection.
    public partial class GameBridge
    {
        bool _storyfixHoldLevelUp;   // host: the next level-up's levelup.done is not sent (story-break levels)

        string BotStoryfix(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            if (w[0] == "storyfix-print") return "ok: " + (session == null ? "no session" : session.StoryFixes.Line()) + " (tried/done/fell back)";
            if (w[0] == "storyfix-done")
            {
                if (w.Length < 2) return "fail: storyfix-done <party|levels|roster|story.key>";
                if (session == null) return "fail: not in a session";
                string key = w[1].StartsWith("story.", StringComparison.Ordinal) ? w[1] : "story." + w[1];
                // #483: done counts only corrections the state check found in step afterwards (Session.VerifyRepairs).
                int done = session.StoryFixes.DoneOf(key), back = session.StoryFixes.FellBackOf(key), tried = session.StoryFixes.TriedOf(key);
                string line = key + ": tried " + tried + ", applied " + session.StoryFixes.AppliedOf(key) + ", done (in step afterwards) " + done
                    + ", still differed " + session.StoryFixes.UnverifiedOf(key) + ", fell back to the host's save " + back;
                return (done > 0 && back == 0 ? "ok: " : "fail: ") + line;
            }
            if (w[0] != "story-break") return null;
#if !COOP_STUBS
            if (!InGame) return "fail: not in a game";
            if (w.Length < 2) return "fail: story-break party|roster <member> | story-break levels";
            Player player = Game.Instance.Player;
            if (w[1] == "levels")
            {
                if (session != null && session.Mode == SessionMode.Client) return "fail: story-break levels is a host action";
                _storyfixHoldLevelUp = true;
                return "ok: the next level-up made here is not sent to the others";
            }
            if (w[1] != "party" && w[1] != "roster") return "fail: story-break party|roster <member> | story-break levels";
            if (w.Length < 3) return "fail: story-break " + w[1] + " <member>";
            if (player.IsInCombat) return "fail: not during a fight";
            UnitEntityData unit = BotUnit(w[2]);
            if (unit == null) return "fail: no party member " + w[2];
            if (unit == player.MainCharacter.Value) return "fail: " + unit.CharacterName + " is the main character";
            ApplyingRemote = true;
            try
            {
                if (w[1] == "party") player.RemoveCompanion(unit, false);
                else { string why = BotPartyLib.Unrecruit(unit); if (why != null) return "fail: " + why; }
            }
            finally { ApplyingRemote = false; }
            bool gone = !player.PartyCharacters.Any(r => r.UniqueId == unit.UniqueId);
            if (!gone) return "fail: " + unit.CharacterName + " is still in the party here";
            return "ok: " + unit.CharacterName + (w[1] == "party" ? " went to the reserve" : " left the story's way (lost list)") + " on this copy only; nothing sent";
#else
            return "fail: not in this build";
#endif
        }
    }
}

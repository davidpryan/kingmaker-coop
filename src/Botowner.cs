using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// The test bot's own owner guard (src/Game/GameBridge.cs, the party-member actions): which actions a copy may take
    /// only with a party member its player controls, and which ones are cheats any copy's bot may use on anyone. Game-free;
    /// tools/scenariolint/lint.py (rule not-owner) holds the same lists, and tests/BotownerTest.cs checks the two agree.
    ///
    /// PC runs 2026-12-13/14 (q124bc8221001, qa31ee7f21016) dungeon-hub-rest: "H hurt 0 5 -> fail: Valerie does not belong to
    /// this player". The scenario gives the member to the joined player and then has the host hurt it so that the rest has
    /// something to heal. "hurt" sets the damage directly (no order, no roll): on the host it is a cheat like kill-enemy, and
    /// the joined copies take the hit points from the host's snapshots, so the host may hurt anyone. On a joined copy it stays
    /// guarded: a joined copy's own edit is overwritten by the host and would look like drift (scenario rule 7).
    /// </summary>
    public static class Botowner
    {
        /// <summary>The actions of the bot's party-member switch; each names the member as its second word.</summary>
        public static readonly string[] MemberActions =
        {
            "move", "talk", "cast", "stock", "travel", "kill-enemy", "down", "revive", "level-up", "hurt", "attack",
            "loot-body", "loot-chest", "unequip",
        };

        /// <summary>
        /// True when the bot refuses <paramref name="w"/> unless this copy's player controls the member it names.
        /// <paramref name="host"/>: the copy is the host. Offline copies are never asked (the game part checks the mode).
        /// </summary>
        public static bool NeedsOwner(string[] w, bool host)
        {
            if (w == null || w.Length == 0 || Array.IndexOf(MemberActions, w[0]) < 0) return false;
            if (w[0] == "stock") return false;   // looks only
            // level-up xp (the host hands out experience for anyone) and level-up window (a joined copy trying another
            // player's character, which the mod itself must refuse): seen in the game 2026-12-02.
            if (w[0] == "level-up" && w.Length > 2 && (w[2] == "xp" || w[2] == "window")) return false;
            // full suite 2026-12-09: the host's kill-enemy only uses the member as the place to look around; no order.
            if (host && w[0] == "kill-enemy") return false;
            // PC rerun 2026-12-14 dungeon-hub-rest: the host's hurt sets damage directly; the snapshots carry it.
            if (host && w[0] == "hurt") return false;
            return true;
        }
    }
}

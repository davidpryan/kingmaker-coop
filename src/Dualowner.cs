using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The twin switch hook (src/Game/GameBridge.Dualowner.cs) belongs to the switch "dualowner" (see OwnerPart).</summary>
        static readonly OwnerPart DualownerOwners = new OwnerPart(Dualowner.Switch, "src/Dualowner.cs")
            .Patches("DualownerSwitchOutPostfix");
    }

    /// <summary>
    /// Thread "dualowner" (Wildcards DLC risk items 12 and C10, risks-late/dlc-varnhold-wildcards.md), free of game types.
    /// Kalikke and Kanerah are two units of the game (Kalikke_Companion, Kanerah_Companion) linked as a pair: one is in
    /// the game and the party, the other waits out of the game. The switch (abilities SwitchTo_Kalikke_Ability and
    /// SwitchTo_Kanerah_Ability, game action SwitchDualCompanion; also the game's own switch when the active twin dies,
    /// UnitLifeController.SetLifeState, and a conversation that turns to the other twin, DialogController.TurnUnit) ends
    /// in UnitPartDualCompanion.SwitchOut(), which moves the waiting twin to the active one's place and calls
    /// Player.ReplaceCompanion(active, waiting) (2.1.7b IL). The waiting twin is another unit with another id, which the
    /// host's table had never given to anyone, so it fell to the host: the player who played Kalikke lost the character
    /// at the switch, and the host's player got Kanerah. Every copy runs the switch (the owner's order, or the death,
    /// reaches all of them), so the party itself agrees; only the owner was wrong.
    /// With the switch on, the host gives the twin that came in to the player whose twin went out (also a player who left
    /// and whose characters the host plays until they are back), so the body stays that player's whichever sister is in it.
    /// Off: the twin that came in is the host's unless the host hands it over again, as before.
    /// </summary>
    public static class Dualowner
    {
        public const string Switch = FeatureSwitches.DualOwner;

        public enum Act { None, Assign, AssignAway }

        /// <summary>
        /// Host: what to do after a twin switch. outHome: whose character the twin that went out is (HomeOf), inHome the
        /// same for the one that came in; homePresent: that player is connected now (else they left and the host plays
        /// their characters). Nothing unless the switch really happened (the one out is out of the party, the other in).
        /// </summary>
        public static Act Decide(bool host, bool on, string outUnit, string inUnit, bool outInParty, bool inInParty, int outHome, int inHome, bool homePresent)
        {
            if (!host || !on || string.IsNullOrEmpty(outUnit) || string.IsNullOrEmpty(inUnit) || outUnit == inUnit) return Act.None;
            if (outInParty || !inInParty) return Act.None;   // SwitchOut refused (inactive, already switching) or no party change
#if COOP_MUT
            if (Mut.On("dualowner_never_follows")) return Act.None;   // twin: the twin that came in stays the host's
#endif
            if (outHome == inHome) return Act.None;
            return homePresent ? Act.Assign : Act.AssignAway;
        }

        /// <summary>The game's party cap (Recruit.RunAction: more than 6 in PartyCharacters puts the newcomers in the reserve
        /// and opens the party screen, IL 2.1.7b).</summary>
        public const int PartyCap = 6;

        /// <summary>Bot "twins-link" (PC fixture job 2026-12-15, twins-taldor-leave: one member sent away was not enough and
        /// Kalikke ended in no party): how many members go to the reserve before Kalikke is recruited, so that the party has
        /// room for her: none when a twin is in the party already, else enough to leave <see cref="PartyCap"/> - 1.</summary>
        public static int MembersToReserve(int partyCount, bool twinInParty)
        {
            if (twinInParty) return 0;
#if COOP_MUT
            if (Mut.On("dualowner_room_one")) return partyCount >= PartyCap ? 1 : 0;
#endif
            return Math.Max(0, partyCount - (PartyCap - 1));
        }

        /// <summary>The log line on the host.</summary>
        public static string Line(string inName, string outName, string player)
        {
            return "Co-op: " + (string.IsNullOrEmpty(inName) ? "the other twin" : inName) + " took " + (string.IsNullOrEmpty(outName) ? "her sister" : outName)
                + "'s place and stays " + (string.IsNullOrEmpty(player) ? "the same player" : player) + "'s character";
        }
    }

    public partial class Session
    {
        /// <summary>Host: twin switches whose new twin went to the old one's player (thread "dualowner").</summary>
        public int DualSwitchesFollowed { get; private set; }

        /// <summary>
        /// Host, thread "dualowner": the twin outUnit left the party and inUnit took her place (UnitPartDualCompanion.SwitchOut).
        /// The one that came in becomes the character of the player whose twin went out. Returns what was done (for the log and the bot).
        /// </summary>
        public Dualowner.Act DualSwitched(string outUnit, string inUnit, bool outInParty, bool inInParty, string outName = null, string inName = null)
        {
            if (Mode != SessionMode.Host) return Dualowner.Act.None;
            int home = HomeOf(outUnit);
            bool present = home == HostId || Players.Any(p => p.Id == home);
            Dualowner.Act act = Dualowner.Decide(true, FeatureSwitches.On(Dualowner.Switch), outUnit, inUnit, outInParty, inInParty, home, HomeOf(inUnit), present);
            if (act == Dualowner.Act.None) return act;
            if (act == Dualowner.Act.Assign) Assign(inUnit, home);
            else
            {
                // the player left: the twin is theirs on the table and the host plays her until they are back, as for their other characters
                _entities.SetOwner(inUnit, home);
                if (FeatureSwitches.On(FeatureSwitches.Entitytable)) _entities.GrantTo(inUnit, HostId, "left");
                else _entities.SetOwner(inUnit, HostId);
                foreach (List<string> remembered in _departed.Values)
                    if (remembered.Contains(outUnit) && !remembered.Contains(inUnit)) remembered.Add(inUnit);
                _lobbyDirty = true;
            }
            DualSwitchesFollowed++;
            _game.Log(Dualowner.Line(inName, outName, PlayerName(home)) + (act == Dualowner.Act.AssignAway ? " (they are away: the host plays her until they are back)" : ""));
            return act;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.PubSubSystem;
using UnityEngine;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "partysel" part (risk S9 of the blueprint state scan, switch "partysel"). The rule is
    // game-free in src/Partysel.cs; the party messages are "partyask"'s (GameBridge.Players.cs).
    // Read in the 2.1.7b IL (Cecil, in the cloud; nothing here has run in the game):
    //   ShowPartySelection : GameAction, no fields; public override void RunAction() raises
    //   EventBus.RaiseEvent<IGroupChangerHandler>(h => h.HandleCall(go, null, true)) and returns at once (the action list
    //   goes on without waiting for the screen). go (a compiler-made lambda) goes over Player.PartyCharacters and, for a
    //   member with IsInGame false, sets IsInGame, places it beside the main character (FreePlaceSelector), switches it to
    //   the player's faction and the main character's group: what BringPartyIntoPlay (GameBridge.Repair.cs) does.
    //   GroupManager.HandleCall(Action go, Action close, bool isCapital) stores both and calls Show(true). Go(): with
    //   isCapital an overloaded party is refused; else SetGroup(PartyCharacter) (Player.ReInitPartyCharacters, the mod's
    //   party hook), Show(false), go(). Close(): Show(false), close() (null here): the party is unchanged.
    // Joined copy, switch on: the prefix returns false (no screen here), shows a line and waits; the host's
    // players.party.done puts the host's party on and runs go's part (Partysel.OnDone). Host: the prefix notes the
    // story screen, so the done after its confirm carries Partysel.FinishField.
    public partial class GameBridge
    {
        readonly Partysel _partysel = new Partysel();
        int[] _partyselMark;

        static bool PartyselOn { get { return FeatureSwitches.On(FeatureSwitches.PartySel); } }

#if !COOP_STUBS
        /// <summary>Hook, prefix on ShowPartySelection.RunAction(): false skips the story's party screen on a joined copy.</summary>
        public bool PartyselAllow()
        {
            if (!Mirroring || !InGame) return true;
            if (Session.Mode == SessionMode.Host) { if (PartyselOn) _partysel.HostStoryScreen(); return true; }
            if (!Partysel.SkipHere(IsWelcomedClient, PartyselOn)) return true;
            _partysel.Skip(Time.realtimeSinceStartup);
            Log("Co-op: the story opened the party screen; not here: the host picks the party and its party comes to this copy"
                + (FeatureSwitches.On(FeatureSwitches.PartyAsk) ? "" : " (\"partyask\" is off: by the state check)"));
            LocalRefuseShow(Partysel.ScreenKey, Partysel.SkipLine);
            return false;
        }

        /// <summary>Joined copy: a players.party.done was taken and applied; run the story screen's finish when due.</summary>
        void PartyselAfterDone(Dictionary<string, string> v)
        {
            if (!PartyselOn) return;
            if (!_partysel.OnDone(v, Time.realtimeSinceStartup)) return;
            string why = BringPartyIntoPlay(Game.Instance.Player);
            Log("Co-op: the host's party from a story party screen is on this copy" + (why != null ? "; not all of it in play: " + why : ""));
        }

        /// <summary>Joined copy, each tick: a wait for the host's party that ran out is logged once.</summary>
        void PartyselTick()
        {
            if (_partysel.Expire(Time.realtimeSinceStartup))
                Log("Co-op: the host confirmed no party from the story's party screen in " + (int)Partysel.WaitSeconds + " s; the state check decides");
        }

        /// <summary>Bot: partysel-mark / partysel-report [skipped] [finished] [host-story] [waiting] [not-waiting] [closed] [open].</summary>
        string BotPartyselAction(string[] w)
        {
            if (w.Length == 0) return null;
            if (w[0] == "partysel-mark") { _partyselMark = _partysel.Mark(); return "ok: " + _partysel.Report(null, _partyselMark, Time.realtimeSinceStartup, _groupScreenOpen).Substring(4); }
            if (w[0] == "partysel-report") return _partysel.Report(w.Skip(1).ToList(), _partyselMark, Time.realtimeSinceStartup, _groupScreenOpen);
            return null;
        }
#else
        string BotPartyselAction(string[] w) { return null; }
#endif
    }
}

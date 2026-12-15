using System;
using System.Collections.Generic;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Parts;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "dualowner" part (Wildcards twins Kalikke and Kanerah, switch "dualowner"). The rule is
    // game-free in src/Dualowner.cs (Dualowner.Decide, Session.DualSwitched). Read in the 2.1.7b IL in the cloud (nothing
    // here has run in the game):
    //   UnitPartDualCompanion (Kingmaker.UnitLogic.Parts): public bool IsActive; public UnitReference PairCompanion;
    //     public void SwitchOut(): returns early (logs) without a pair, when not IsActive or while a switch plays; else
    //     pair.Translocate(own position), Player.ReplaceCompanion(this unit, pair) when this unit is in PartyCharacters,
    //     then (in the game) the switch ability's visual, else IsInGame/IsActive swapped at once. Callers: the game action
    //     SwitchDualCompanion (abilities SwitchTo_Kalikke_Ability / SwitchTo_Kanerah_Ability), ContextActionSwitchDualCompanion,
    //     UnitLifeController.SetLifeState (the active twin dies), DialogController.TurnUnit (a cue spoken by the waiting twin).
    //     public static UnitEntityData GetPair(UnitEntityData).
    //   LinkDualCompanions.DoLink(UnitEntityData first, UnitEntityData second): public static; Ensure<UnitPartDualCompanion>
    //     on both and sets each one's PairCompanion.
    // Hook (src/Main.cs, owner "dualowner"): postfix on UnitPartDualCompanion.SwitchOut(). Host only: when the party
    // changed (the twin that went out is out of PartyCharacters, her pair in it), Session.DualSwitched gives the pair to
    // the player whose twin went out.
    public partial class GameBridge
    {
#if !COOP_STUBS
        /// <summary>Hook, postfix on UnitPartDualCompanion.SwitchOut: the host keeps the body with its player.</summary>
        public static void DualownerSwitchedOut(UnitPartDualCompanion part)
        {
            GameBridge bridge = Main.Bridge;
            if (bridge == null || part == null || part.Owner == null) return;
            Session session = bridge.Session;
            if (session == null || session.Mode != SessionMode.Host) return;
            UnitEntityData went = part.Owner.Unit, came = part.PairCompanion.Value;
            if (went == null || came == null) return;
            bool wentIn = false, cameIn = false;
            foreach (UnitEntityData u in Game.Instance.Player.PartyCharacters)
            {
                if (u == null) continue;
                if (u == went) wentIn = true;
                if (u == came) cameIn = true;
            }
            session.DualSwitched(bridge.HostId(went), bridge.HostId(came), wentIn, cameIn, went.CharacterName, came.CharacterName);
        }

        /// <summary>A twin by name part ("Kalikke", "Kanerah"): party first, then every character the player has, then the lost and ex lists.</summary>
        static UnitEntityData DualownerFind(string part)
        {
            Player player = Game.Instance.Player;
            foreach (UnitEntityData u in player.AllCharacters)
                if (u != null && u.Blueprint != null && u.Blueprint.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0 && u.Blueprint.name.EndsWith("_Companion", StringComparison.Ordinal)) return u;
            foreach (UnitReference r in player.RemoteCompanions)
            {
                UnitEntityData u = r.Value;
                if (u != null && u.Blueprint != null && u.Blueprint.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0 && u.Blueprint.name.EndsWith("_Companion", StringComparison.Ordinal)) return u;
            }
            foreach (UnitReference r in player.ExCompanions)
            {
                UnitEntityData u = r.Value;
                if (u != null && u.Blueprint != null && u.Blueprint.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0 && u.Blueprint.name.EndsWith("_Companion", StringComparison.Ordinal)) return u;
            }
            return null;
        }

        /// <summary>
        /// Bot words (test bot only):
        ///   twins-state [expect-active Kalikke|Kanerah]
        ///       this copy: "twins active &lt;name|none&gt; party &lt;names in the party&gt; linked yes|no" (for expect-same active,
        ///       party, linked) and each twin's owner; expect-active: fails unless that twin is the active one in the party
        ///   twins-link
        ///       host: recruits Kalikke_Companion into the party (the game's Recruit action) and Kanerah_Companion as the
        ///       waiting sister (the game's RecruitInactive, as the TaldorTower trigger does) when they are not characters of
        ///       the player yet, links them with the game's LinkDualCompanions.DoLink and asks for a save for
        ///       everyone (the link is saved state: the other copies get it with that save)
        ///   twins-follow
        ///       host: how many switches gave the twin that came in to the player whose twin went out
        /// </summary>
        string DualownerBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "twins-state" && w[0] != "twins-link" && w[0] != "twins-follow")) return null;
            if (!InGame) return "fail: not in a game";
            if (w[0] == "twins-follow")
                return session != null && session.Mode == SessionMode.Host ? "ok: twin switches followed " + session.DualSwitchesFollowed : "fail: twins-follow is for the host";
            UnitEntityData kalikke = DualownerFind("Kalikke"), kanerah = DualownerFind("Kanerah");
            if (w[0] == "twins-link")
            {
                if (session == null || session.Mode != SessionMode.Host) return "fail: only the host links the twins (the others get it with the host's save)";
                if (Game.Instance.Player.IsInCombat) return "fail: not during a fight";
                string how = "", made;
                var player = Game.Instance.Player;
                // PC run 2026-12-08: in a party of six the game put Kalikke in the reserve, so the switch changed no party
                // member and nothing followed. Make room first (as "recruit ... room"): the last member who is not the main
                // character goes to the reserve; the backup the scenario loads at the end brings them back.
                // PC fixture job 2026-12-15 (twins-taldor-leave, preset party): one member sent away was not enough, Kalikke
                // ended in no party. As many go as the party needs (Dualowner.MembersToReserve).
                int toReserve = Dualowner.MembersToReserve(player.PartyCharacters.Count, (kalikke != null && DualownerInParty(kalikke)) || (kanerah != null && DualownerInParty(kanerah)));
                for (int k = 0; k < toReserve; k++)
                {
                    UnitEntityData last = null;
                    foreach (UnitEntityData u in player.PartyCharacters) if (u != null && u != player.MainCharacter.Value && u != kanerah && u != kalikke) last = u;
                    if (last == null || !BotToReserve(player, last)) return "fail: the party is full and nobody could be sent to the reserve to make room for Kalikke (" + how + "party " + player.PartyCharacters.Count + ")";
                    how += "to make room " + last.CharacterName + " went to the reserve; ";
                }
                if (kalikke == null) { kalikke = BotPartyLib.Recruit("Kalikke_Companion", out made); how += "Kalikke: " + made + " (party then " + player.PartyCharacters.Count + "); "; }
                else if (!DualownerInParty(kalikke) && !DualownerInParty(kanerah))
                {
                    bool inReserve = false;
                    foreach (UnitEntityData u in player.RemoteCompanions) if (u == kalikke) inReserve = true;
                    if (inReserve) { player.AddCompanion(kalikke); how += "Kalikke: from the reserve into the party (Player.AddCompanion); "; }
                }
                if (kanerah == null)
                {
                    // as the TaldorTower trigger does for the waiting sister: the game's RecruitInactive (spawned out of the
                    // game, on the remote list), so Kalikke is the active one after the link
                    Kingmaker.Blueprints.BlueprintUnit bp = null;
                    foreach (Kingmaker.Blueprints.BlueprintUnit b in Kingmaker.Blueprints.ResourcesLibrary.GetBlueprints<Kingmaker.Blueprints.BlueprintUnit>())
                        if (b != null && b.name == "Kanerah_Companion") { bp = b; break; }
                    if (bp != null)
                    {
                        var inactive = UnityEngine.ScriptableObject.CreateInstance<Kingmaker.Designers.EventConditionActionSystem.Actions.RecruitInactive>();
                        inactive.CompanionBlueprint = bp;
                        inactive.OnRecruit = new Kingmaker.ElementsSystem.ActionList { Actions = new Kingmaker.ElementsSystem.GameAction[0] };
                        inactive.RunAction();
                        kanerah = DualownerFind("Kanerah");
                    }
                    how += "Kanerah: " + (kanerah != null ? "the game's RecruitInactive" : "no Kanerah_Companion made") + "; ";
                }
                if (kalikke == null || kanerah == null) return "skip: the twins could not be made here (" + how + "the Wildcards DLC may be missing: dlc-print)";
                try { Kingmaker.Designers.EventConditionActionSystem.Actions.LinkDualCompanions.DoLink(kalikke, kanerah); }
                catch (Exception ex) { return "fail: LinkDualCompanions.DoLink: " + ex.Message; }
                if (!DualownerInParty(kalikke) && !DualownerInParty(kanerah) && player.PartyCharacters.Count < Dualowner.PartyCap)
                {
                    // the game's Recruit put her in the reserve (party over the cap at that moment): into the party, as the party screen would
                    foreach (UnitEntityData u in player.RemoteCompanions)
                        if (u == kalikke) { player.AddCompanion(kalikke); how += "Kalikke: from the reserve into the party after the recruit (Player.AddCompanion); "; break; }
                }
                string notInPlay = BringPartyIntoPlay(player);
                if (notInPlay != null) how += notInPlay + "; ";
                if (!DualownerInParty(kalikke) && !DualownerInParty(kanerah)) return "fail: linked, but neither twin is in the party, so a switch changes nobody (" + how + DualownerState(session, kalikke, kanerah) + ")";
                session.RequestHandoff("the test bot linked the twins");
                return "ok: twins linked (" + how + DualownerState(session, kalikke, kanerah) + "); a save for the others follows";
            }
            string state = DualownerState(session, kalikke, kanerah);
            if (w.Length > 1)
            {
                if (w.Length != 3 || w[1] != "expect-active") return "fail: twins-state [expect-active Kalikke|Kanerah]";
                UnitEntityData want = w[2].IndexOf("Kalikke", StringComparison.OrdinalIgnoreCase) >= 0 ? kalikke : kanerah;
                if (want == null) return "skip: no " + w[2] + " on this copy (" + state + ")";
                UnitPartDualCompanion p = want.Get<UnitPartDualCompanion>();
                bool active = p != null && p.IsActive && want.IsInGame && DualownerInParty(want);
                return (active ? "ok: " : "fail: ") + state;
            }
            return "ok: " + state;
        }

        static bool DualownerInParty(UnitEntityData unit)
        {
            foreach (UnitEntityData u in Game.Instance.Player.PartyCharacters) if (u == unit) return true;
            return false;
        }

        string DualownerState(Session session, UnitEntityData kalikke, UnitEntityData kanerah)
        {
            var party = new List<string>();
            string active = "none";
            bool linked = false;
            var owners = new List<string>();
            foreach (UnitEntityData u in new[] { kalikke, kanerah })
            {
                if (u == null) continue;
                UnitPartDualCompanion p = u.Get<UnitPartDualCompanion>();
                if (p != null && p.PairCompanion.Value != null) linked = true;
                if (DualownerInParty(u)) party.Add(u.CharacterName);
                if (p != null && p.IsActive && u.IsInGame) active = u.CharacterName;
                if (session != null && session.Mode != SessionMode.Offline) owners.Add(u.CharacterName + "=" + session.PlayerName(session.OwnerOf(HostId(u))));
            }
            if (kalikke == null && kanerah == null) return "twins none (neither twin is a character of this game)";
            return "twins active " + active + " party " + (party.Count == 0 ? "none" : string.Join("+", party.ToArray())) + " linked " + (linked ? "yes" : "no")
                + (owners.Count > 0 ? " | owners " + string.Join(", ", owners.ToArray()) : "");
        }
#else
        string DualownerBotAction(string[] w, Session session) { return null; }
#endif
    }
}

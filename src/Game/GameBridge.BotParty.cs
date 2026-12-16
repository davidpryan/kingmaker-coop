using System;
#if !COOP_STUBS
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Root;
using Kingmaker.Designers;
using Kingmaker.Designers.EventConditionActionSystem.Actions;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Class.LevelUp;
using UnityEngine;
#endif
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: the "botparty" part (issue #354 section A: companions and party). Test bot only; nothing here
    // runs for players, sends a game message of its own or installs a hook. The rules (which companion, line texts)
    // are in src/Partybot.cs.
    //
    // The early test save (Oleg's trading post, three in the party) has no companion who prepares spells, no
    // companion to recruit and no party screen; these shortcuts bring them, with the game's own calls:
    //
    //   companions [name part]          every companion this copy can see (companion stories, party, reserve, lost):
    //                                   "name/blueprint where books"; a report, never fails
    //   recruit <names> [kind] [room]   host: the first companion of the alternatives (name|name|any, in order) that
    //                                   fits kind (any, prepared, spontaneous, scribe; default any) joins the party.
    //                                   Already in the party: nothing to do. Otherwise the game's own Recruit action
    //                                   runs (AddToParty, MatchPlayerXpExactly), as a conversation's recruit does. A
    //                                   companion the game has not made yet is first made the way Owlcat's own
    //                                   "recruit companion" cheat does (EntityCreator.SpawnUnit into
    //                                   Player.CrossSceneState) and put on the lost list (ExCompanions), the list the
    //                                   game's Recruit takes companions back from. A full party: the game itself puts
    //                                   the newcomer in the reserve and opens the party screen (#310's second case).
    //                                   Then a save for the others is asked for. Nobody fits: "skip: ...".
    //                                   "room": a full party first sends its last member (not the main character) to
    //                                   the reserve, so the newcomer joins the party itself; recruit-undo brings that
    //                                   member back (PC run 2026-12-08: a party of six left Nok-Nok in the reserve).
    //   recruit-undo                    host: every companion recruit brought in during this game session that is
    //                                   still in the party goes to the reserve (Player.RemoveCompanion), and members
    //                                   "room" sent to the reserve come back (Player.AddCompanion). For "always".
    //   dismiss <member> [lost]         host: the member goes to the reserve (Player.RemoveCompanion, as the party
    //                                   screen does) or, with "lost", leaves the story's way (the game's own Unrecruit
    //                                   action: ExCompanions). Not the main character. Then a save for the others.
    //                                   A member already in the reserve: nothing to do. (Player.RemoveCompanion adds to
    //                                   RemoteCompanions without checking that the unit left PartyCharacters, 2.1.7b IL:
    //                                   on a reserve member it lists them twice; PC run 2026-12-08, "reserve Nok-Nok,Nok-Nok".)
    //   party-add <member>              host: a member in the reserve (a hired character is made there, q930001 2026-12-10)
    //                                   joins the party (Player.AddCompanion); full party: fail. Then a save for the others.
    //   party-has <names>               this copy: ok when a party member is named like one of the alternatives (for
    //                                   "retry <s> C party-has ..." after a recruit), fail otherwise
    //   party-print                     this copy: "party a,b reserve c" (for "expect-same party 3")
    //   party-screen open|open-ui|close|go|toggle <member>|state
    //                                   this copy's party-select screen: open = the game's own ShowPartySelection action
    //                                   (what the story runs at Oleg's; a story action runs on every copy, #310; with
    //                                   "partysel" a joined copy skips it: see partysel-report); open-ui = the same screen
    //                                   by the UI call that action makes (IGroupChangerHandler.HandleCall), not skipped;
    //                                   toggle = the screen's own SwitchCharacter (in <-> reserve); go = its confirm
    //                                   (GroupManager.Go -> SetGroup, the mod's party hook); close = its Close();
    //                                   "close" when nothing is open answers ok (a scenario's closing step)
    //   give-xp <n>                     host: the party gains n experience (GameHelper.GainExperience, the call the
    //                                   game's own "gain experience" cheat makes); a save for the others follows
    //   level-print <member>            this copy: "level <n> xp <x>" (for "expect-same level 3")
    //   level-ready <member>            this copy: ok when the game would allow the member a level-up now
    //                                   (LevelUpController.CanLevelUp), fail otherwise (for "retry")
    //   refusals-mark / refusals-new [n|none]
    //                                   this copy: remember how many refusal lines went to the screen, then ok when at
    //                                   least n (default 1) more did since, or with "none" when not one did
    //                                   (refusals-shown counts the whole session)
    //   party-ask-mark / party-ask-report [host-took|host-refused|done-sent|answer-taken|answer-refused|done-applied
    //                                   [=N|>=N] ...] [save-asks=0] [why:<text, _ for spaces>]
    //                                   this copy: counts of what the "partyask" path did here since the mark (host: took,
    //                                   refused, done sent; joined: answer taken or refused, done applied; src/Partyasktally.cs);
    //                                   "fail:" names what is unmet, so "retry <s> C party-ask-report answer-taken" waits
    //   mercenary-trace [start [free]]  #312, first trace: cost against money, party size, the custom-companion
    //                                   blueprint and how many mercenaries exist. "start" runs the game's own
    //                                   CreateCustomCompanion action on this copy: on the host the game's
    //                                   character-creation window opens (a person finishes or closes it; the bot does
    //                                   not drive it); on a joined copy the mod refuses it (the "mercenary" refusal line).
    //
    // Level-ups themselves are the existing "level-up <member> [xp|window]" (GameBridge.cs): "xp" gives the party the
    // experience, "window" levels through LevelUpController.Commit(), the window's confirm, so it goes through the
    // mod's level-up relay and #309's owner check.
    //
    // Game members used (2.1.7b, read in the member lists and IL; nothing here has run in the game):
    //   Recruit (GameAction; public fields Recruited : RecruitData[], AddToParty, MatchPlayerXpExactly, OnRecruit,
    //   OnRecruitImmediate : ActionList; RunAction()); Recruit.RecruitData (CompanionBlueprint, NPCUnit, RecruitedCompanion).
    //   Read in RunAction/SwitchToCompanion: a unit of that blueprint on the lost list is taken back by
    //   GameHelper.RecruitNPC(null, bp) -> EntityCreationController.RecruitNPC (IsInGame, ExCompanions.Remove,
    //   PartyCharacters.Add, InvalidateCharacterLists); one in the reserve is added with Player.AddCompanion; a party
    //   over 6 removes the recruits again and raises IGroupChangerHandler (Recruit.ShowPartyInterface). Both ActionLists
    //   are run without a null check (ActionList.Run reads Actions.Length), so they get empty lists here.
    //   CheatsUnlock.RecruitCompanion (private, read only): CreateUnitVacuum + CrossSceneState + ExCompanions, or
    //   EntityCreator.SpawnUnit(bp, main character's position, identity, Player.CrossSceneState) + PartyCharacters.
    //   Unrecruit (CompanionBlueprint, OnUnrecruit; RunAction finds the unit among Player.AllCharacters by blueprint or
    //   prototype, RemoveCompanion(unit, true), RemoteCompanions.Remove, ExCompanions.Add). Player.RemoveCompanion(unit,
    //   stayInGame) (refuses the main character; PartyCharacters -> RemoteCompanions), PartyCharacters,
    //   RemoteCompanions, ExCompanions, AllCharacters, MainCharacter, CrossSceneState, Money (long),
    //   GetCustomCompanionCost() (int). BlueprintCompanionStory.Companion; AddClassLevels.CharacterClass;
    //   BlueprintCharacterClass.Spellbook; BlueprintSpellbook.Spontaneous / CanCopyScrolls; UnitDescriptor.Spellbooks.
    //   ShowPartySelection.RunAction() (raises IGroupChangerHandler.HandleCall(go, null, true)); GroupManager
    //   (MonoBehaviour) SwitchCharacter(UnitReference), Go(), Close() (public); UnitReference implements Equals.
    //   GameHelper.GainExperience(int, UnitEntityData); LevelUpController.CanLevelUp(UnitDescriptor);
    //   CreateCustomCompanion (GameAction; ForFree, MatchPlayerXpExactly, ImportableInDungeon, OnCreate; RunAction()
    //   -> Player.CreateCustomCompanion, hooked by the mod: refused on a joined copy); BlueprintRoot.CustomCompanion.
    //   ScriptableObject.CreateInstance<T>() for the game actions (GameAction derives from SerializedScriptableObject).
    // No new hook and no reflection lookup.
    public partial class GameBridge
    {
#if !COOP_STUBS
        readonly List<string> _botPartyRecruited = new List<string>();   // unit ids recruit brought in (strings: no game type in a field)
        readonly List<string> _botPartyMadeRoom = new List<string>();   // unit ids "recruit ... room" sent to the reserve

        /// <summary>
        /// Player.RemoveCompanion, only for a member that is in PartyCharacters: the game's RemoveCompanionInternal (2.1.7b IL)
        /// adds the unit to RemoteCompanions whether or not it was in the party, so a reserve member would be listed twice.
        /// False when the unit was not in the party (nothing done).
        /// </summary>
        static bool BotToReserve(Player player, UnitEntityData unit)
        {
            if (unit == null || !player.PartyCharacters.Any(r => r.UniqueId == unit.UniqueId)) return false;
            player.RemoveCompanion(unit, false);
            return true;
        }
        int _botPartyRefusalMark;

        /// <summary>Bot actions of this part; null when the words are not one of them.</summary>
        string BotPartyAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            switch (w[0])
            {
                case "companions": case "recruit": case "recruit-undo": case "dismiss": case "party-add": case "party-has": case "party-print":
                case "party-screen": case "give-xp": case "level-print": case "level-ready": case "mercenary-trace":
                case "refusals-mark": case "refusals-new": case "party-ask-mark": case "party-ask-report":
                    break;
                default: return null;
            }
            if (w[0] == "party-ask-mark") return _partyTally.Mark(session != null ? session.StoryResyncs : 0);
            if (w[0] == "party-ask-report") return _partyTally.Report(w.Skip(1).ToList(), session != null ? session.StoryResyncs : 0);
            if (w[0] == "refusals-mark") { _botPartyRefusalMark = LocalRefusalsShown; return "ok: refusal lines shown here so far: " + _botPartyRefusalMark; }
            if (w[0] == "refusals-new")
            {
                int added = LocalRefusalsShown - _botPartyRefusalMark;
                if (w.Length > 1 && w[1] == "none")   // "refusals-new none": ok only when no refusal line came since the mark
                    return (added == 0 ? "ok: " : "fail: wanted none, ") + added + " refusal line(s) shown here since refusals-mark";
                int least = 1;
                if (w.Length > 1 && !int.TryParse(w[1], out least)) return "fail: refusals-new [at-least|none]";
                return (added >= least ? "ok: " : "fail: wanted at least " + least + ", ") + added + " refusal line(s) shown here since refusals-mark (the texts are in this copy's log; they can name players)";
            }
            if (!InGame) return "fail: not in a game";
            bool host = session == null || session.Mode != SessionMode.Client;
            Player player = Game.Instance.Player;
            switch (w[0])
            {
                case "companions":
                {
                    List<Partybot.Candidate> list = BotPartyLib.Candidates();
                    string part = w.Length > 1 ? w[1] : "";
                    var shown = list.Where(c => part == "" || c.Name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0 || c.Blueprint.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0)
                        .Select(c => c.ToString()).Take(24).ToArray();
                    return "ok: " + list.Count + " companion(s) seen, " + shown.Length + " shown: " + string.Join("; ", shown);
                }
                case "recruit":
                {
                    if (!host) return "fail: only the host recruits (a client gets the companion with the host's save)";
                    if (w.Length < 2) return "fail: recruit <name|name|any> [any|prepared|spontaneous|scribe]";
                    if (player.IsInCombat) return "fail: not during a fight";
                    bool room = w[w.Length - 1] == "room";
                    if (room) w = w.Take(w.Length - 1).ToArray();
                    if (w.Length < 2) return "fail: recruit <name|name|any> [any|prepared|spontaneous|scribe] [room]";
                    string kind = w.Length > 2 ? w[2] : "any";
                    List<Partybot.Candidate> list = BotPartyLib.Candidates();
                    string why;
                    int at = Partybot.Choose(list, w[1], kind, out why);
                    if (at < 0) return Partybot.KindWhy(kind) != null ? "fail: " + why : "skip: " + why;
                    Partybot.Candidate c = list[at];
                    if (c.Where == Partybot.InParty) return "ok: " + c.Name + " is already in the party (" + c + "); nothing recruited";
                    string roomMade = "";
                    if (room && player.PartyCharacters.Count >= 6)
                    {
                        UnitEntityData last = player.PartyCharacters.Select(r => r.Value).LastOrDefault(u => u != null && u != player.MainCharacter.Value);
                        if (last == null || !BotToReserve(player, last)) return "fail: the party is full and nobody could be sent to the reserve to make room";
                        _botPartyMadeRoom.Remove(last.UniqueId); _botPartyMadeRoom.Add(last.UniqueId);
                        roomMade = "; to make room " + last.CharacterName + " went to the reserve (recruit-undo brings them back)";
                    }
                    string made;
                    UnitEntityData unit = BotPartyLib.Recruit(c.Blueprint, out made);
                    if (unit == null) return "fail: " + made;
                    _botPartyRecruited.Remove(unit.UniqueId); _botPartyRecruited.Add(unit.UniqueId);
                    bool inParty = player.PartyCharacters.Any(r => r.UniqueId == unit.UniqueId);
                    Session.RequestHandoff("the test bot recruited " + unit.CharacterName);
                    Log("Bot: recruited " + unit.CharacterName + " (" + unit.Blueprint.name + ", was " + c.Where + "; " + made + "); in the party: " + inParty);
                    return "ok: " + unit.CharacterName + " recruited (" + unit.Blueprint.name + ", was " + c.Where + "; " + made + ")"
                        + (inParty ? ", party now " + player.PartyCharacters.Count : "; the party was full: the game put them in the reserve and opened the party screen")
                        + roomMade + "; a save for the others follows";
                }
                case "recruit-undo":
                {
                    if (!host) return "fail: only the host changes the party";
                    var sent = new List<string>();
                    foreach (string id in _botPartyRecruited.ToList())
                    {
                        UnitEntityData unit = player.PartyCharacters.Select(r => r.Value).FirstOrDefault(u => u != null && u.UniqueId == id);
                        if (unit == null || unit == player.MainCharacter.Value) continue;
                        if (BotToReserve(player, unit)) sent.Add(unit.CharacterName);
                    }
                    _botPartyRecruited.Clear();
                    var back = new List<string>();
                    foreach (string id in _botPartyMadeRoom.ToList())
                    {
                        UnitEntityData unit = player.RemoteCompanions.Select(r => r.Value).FirstOrDefault(u => u != null && u.UniqueId == id);
                        if (unit == null || player.PartyCharacters.Count >= 6) continue;
                        player.AddCompanion(unit);
                        back.Add(unit.CharacterName);
                    }
                    _botPartyMadeRoom.Clear();
                    string notInPlay = back.Count > 0 ? BringPartyIntoPlay(player) : null;
                    if (sent.Count == 0 && back.Count == 0) return "ok: nothing recruited by the bot is in the party";
                    Session.RequestHandoff("the test bot sent recruits to the reserve");
                    return "ok: to the reserve: " + (sent.Count > 0 ? string.Join(", ", sent.ToArray()) : "nobody")
                        + (back.Count > 0 ? "; back in the party: " + string.Join(", ", back.ToArray()) + (notInPlay != null ? " (" + notInPlay + ")" : "") : "")
                        + "; party now " + player.PartyCharacters.Count + "; a save for the others follows";
                }
                case "party-add":
                {
                    if (!host) return "fail: only the host changes the party";
                    if (w.Length < 2) return "fail: party-add <member>";
                    if (player.PartyCharacters.Any(r => r.Value != null && string.Equals(r.Value.CharacterName, w[1], StringComparison.OrdinalIgnoreCase)))
                        return "ok: " + w[1] + " is already in the party; nothing changed";
                    UnitEntityData unit = player.RemoteCompanions.Select(r => r.Value).FirstOrDefault(u => u != null && string.Equals(u.CharacterName, w[1], StringComparison.OrdinalIgnoreCase));
                    if (unit == null) return "fail: nobody named " + w[1] + " in the reserve";
                    if (player.PartyCharacters.Count >= 6) return "fail: the party is full";
                    player.AddCompanion(unit);
                    string notInPlay = BringPartyIntoPlay(player);
                    if (!player.PartyCharacters.Any(r => r.UniqueId == unit.UniqueId)) return "fail: " + unit.CharacterName + " is still in the reserve";
                    Session.RequestHandoff("the test bot added " + unit.CharacterName + " to the party");
                    return "ok: " + unit.CharacterName + " joined the party from the reserve" + (notInPlay != null ? " (" + notInPlay + ")" : "") + "; party now " + player.PartyCharacters.Count + "; a save for the others follows";
                }
                case "dismiss":
                {
                    if (!host) return "fail: only the host changes the party (a client's dismiss is refused by the mod)";
                    if (w.Length < 2) return "fail: dismiss <member> [lost]";
                    UnitEntityData unit = BotUnit(w[1]);
                    if (unit == null) return "fail: no party member " + w[1];
                    if (unit == player.MainCharacter.Value) return "fail: " + unit.CharacterName + " is the main character";
                    bool lost = w.Length > 2 && w[2] == "lost";
                    bool inParty = player.PartyCharacters.Any(r => r.UniqueId == unit.UniqueId);
                    if (!lost && !inParty) return "ok: " + unit.CharacterName + " is already in the reserve; nothing changed";
                    if (lost)
                    {
                        string why = BotPartyLib.Unrecruit(unit);
                        if (why != null) return "fail: " + why;
                    }
                    else BotToReserve(player, unit);
                    bool gone = !player.PartyCharacters.Any(r => r.UniqueId == unit.UniqueId);
                    if (!gone) return "fail: " + unit.CharacterName + " is still in the party";
                    _botPartyRecruited.Remove(unit.UniqueId);
                    Session.RequestHandoff("the test bot dismissed " + unit.CharacterName);
                    return "ok: " + unit.CharacterName + (lost ? " left the story's way (lost list)" : " went to the reserve") + "; party now " + player.PartyCharacters.Count + "; a save for the others follows";
                }
                case "party-has":
                {
                    if (w.Length < 2) return "fail: party-has <name|name>";
                    var names = RealControllable(player).Select(u => u.CharacterName).ToList();
                    foreach (string alt in w[1].Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string hit = names.FirstOrDefault(n => n != null && n.IndexOf(alt, StringComparison.OrdinalIgnoreCase) >= 0);
                        if (hit != null) return "ok: " + hit + " is in the party here";
                    }
                    return "fail: nobody like '" + w[1] + "' in the party here (" + string.Join(", ", names.ToArray()) + ")";
                }
                case "party-print":
                    return "ok: " + Partybot.PartyLine(player.PartyCharacters.Select(r => r.Value).Where(u => u != null).Select(u => u.CharacterName),
                        player.RemoteCompanions.Select(r => r.Value).Where(u => u != null).Select(u => u.CharacterName));
                case "party-screen":
                    return BotPartyScreen(w);
                case "give-xp":
                {
                    if (!host) return "fail: only the host gives experience (the others get it with its save)";
                    int n;
                    if (w.Length < 2 || !int.TryParse(w[1], out n) || n < 1 || n > 1000000) return "fail: give-xp <1..1000000>";
                    UnitEntityData main = player.MainCharacter.Value;
                    int before = main != null ? main.Descriptor.Progression.Experience : 0;
                    GameHelper.GainExperience(n, null);
                    int after = main != null ? main.Descriptor.Progression.Experience : 0;
                    Session.RequestHandoff("the test bot gave experience");
                    return "ok: the party gained " + n + " experience (main character " + before + " -> " + after + "); a save for the others follows";
                }
                case "level-print":
                case "level-ready":
                {
                    if (w.Length < 2) return "fail: " + w[0] + " <member>";
                    UnitEntityData unit = BotUnit(w[1]);
                    if (unit == null) return "fail: no party member " + w[1];
                    UnitProgressionData progression = unit.Descriptor.Progression;
                    string line = Partybot.LevelLine(progression.CharacterLevel, progression.Experience);
                    if (w[0] == "level-print") return "ok: " + line + " (" + unit.CharacterName + ")";
                    bool can = LevelUpController.CanLevelUp(unit.Descriptor);
                    return (can ? "ok: " : "fail: ") + unit.CharacterName + (can ? " can level up here, " : " cannot level up here now, ") + line;
                }
                case "mercenary-trace":
                    return BotPartyMercenary(w, session);
            }
            return null;
        }

        string BotPartyScreen(string[] w)
        {
            string what = w.Length > 1 ? w[1] : "state";
            Kingmaker.UI.Group.GroupManager screen = UnityEngine.Object.FindObjectOfType<Kingmaker.UI.Group.GroupManager>();
            switch (what)
            {
                case "state":
                    return "ok: party screen " + (GroupScreenOpen ? "open" : "closed") + " here" + (screen == null ? " (no party screen object found)" : "");
                case "open":
                {
                    if (GroupScreenOpen) return "fail: the party screen is already open here";
                    var show = ScriptableObject.CreateInstance<ShowPartySelection>();
                    show.RunAction();
                    return "ok: the game's ShowPartySelection ran here; party screen " + (GroupScreenOpen ? "open" : "NOT open (yet)");
                }
                case "open-ui":
                {
                    // The screen without the story action (risk S9: "partysel" skips a story's screen on a joined copy):
                    // the same UI call ShowPartySelection makes, IGroupChangerHandler.HandleCall(go, null, true), with go =
                    // the action's own finish (BringPartyIntoPlay). The lambda captures locals (no cached delegate field).
                    if (GroupScreenOpen) return "fail: the party screen is already open here";
                    Player here = Game.Instance.Player;
                    Action go = () => BringPartyIntoPlay(here);
                    Kingmaker.PubSubSystem.EventBus.RaiseEvent<Kingmaker.PubSubSystem.IGroupChangerHandler>(h => h.HandleCall(go, null, true));
                    return "ok: the party screen's own call ran here (not the story action); party screen " + (GroupScreenOpen ? "open" : "NOT open (yet)");
                }
                case "close":
                {
                    if (!GroupScreenOpen) return "ok: the party screen was not open here (a scenario's closing step)";
                    if (screen == null)
                    {
                        // PC run 2026-12-08 (scene-reload-race:35): the screen object went away without Show(false).
                        _groupScreenCheckedAt = -100f;
                        if (!GroupScreenOpen) return "ok: the party screen was marked open here but its object was gone; now marked closed";
                        return "fail: the party screen is open but no screen object was found";
                    }
                    screen.Close();
                    return GroupScreenOpen ? "fail: the party screen is still open after Close()" : "ok: party screen closed here";
                }
                case "go":
                {
                    if (!GroupScreenOpen || screen == null) return "fail: no party screen open here";
                    screen.Go();
                    // Run A on 0.9.4 (#495): a refused confirm answered "ok" and the scenario failed later on a log line.
                    if (GroupScreenOpen)
                        return "fail: the game refused the party screen's confirm here (screen still open: overloaded, or a required companion left out?); party "
                            + Game.Instance.Player.PartyCharacters.Count;
                    return "ok: the party screen's confirm ran here; screen closed; party " + Game.Instance.Player.PartyCharacters.Count;
                }
                case "toggle":
                {
                    if (!GroupScreenOpen || screen == null) return "fail: no party screen open here";
                    if (w.Length < 3) return "fail: party-screen toggle <member>";
                    UnitEntityData unit = BotUnit(w[2]);
                    // Run B on 0.9.4: the game refused every confirm that took a member out of a party of three, so
                    // party-ask brings a reserve member in instead; BotUnit knows only the controllable characters.
                    if (unit == null)
                        foreach (var r in Game.Instance.Player.RemoteCompanions)
                            if (r.Value != null && string.Equals(r.Value.CharacterName, w[2], StringComparison.OrdinalIgnoreCase)) { unit = r.Value; break; }
                    if (unit == null) return "fail: no party or reserve member " + w[2];
                    { string way = Pickfollow.ToggleWay(unit.CharacterName, Game.Instance.Player.PartyCharacters.Any(r => r.UniqueId == unit.UniqueId), w.Length > 3 ? w[3] : null); if (way != null) return way; }   // PC rerun 2026-12-15 ch5-dream-party
                    screen.SwitchCharacter(unit);   // UnitReference from UnitEntityData (implicit)
                    return "ok: " + unit.CharacterName + " switched between party and reserve on this copy's screen (not confirmed yet: 'party-screen go')";
                }
            }
            return "fail: party-screen open|open-ui|close|go|toggle <member> [in|out]|state";
        }

        string BotPartyMercenary(string[] w, Session session)
        {
            Player player = Game.Instance.Player;
            BlueprintUnit bp = BlueprintRoot.Instance.CustomCompanion;
            int existing = player.AllCharacters.Count(u => u != null && bp != null && u.Blueprint == bp)
                + player.RemoteCompanions.Count(r => r.Value != null && bp != null && r.Value.Blueprint == bp);
            string line = Partybot.MercenaryLine(player.GetCustomCompanionCost(), player.Money, player.PartyCharacters.Count, bp != null ? bp.name : null)
                + ", mercenaries made so far " + existing;
            if (w.Length < 2) return "ok: " + line;
            if (w[1] != "start") return "fail: mercenary-trace [start [free]]";
            bool free = w.Length > 2 && w[2] == "free";
            if (!free && player.Money < player.GetCustomCompanionCost()) return "skip: " + line + " (say 'start free' to leave the cost out)";
            var create = ScriptableObject.CreateInstance<CreateCustomCompanion>();
            create.ForFree = free;
            create.MatchPlayerXpExactly = true;
            create.ImportableInDungeon = false;
            create.OnCreate = new ActionList { Actions = new GameAction[0] };
            int refusedBefore = LocalRefusalsShown;
            create.RunAction();
            bool joined = session != null && session.Mode == SessionMode.Client;
            Log("Bot: mercenary-trace start (" + (free ? "free" : "paid") + ") on the " + (joined ? "joined copy" : "host") + ": " + line);
            return "ok: the game's CreateCustomCompanion ran here (" + line + ")" + (joined
                ? "; on a joined copy the mod refuses it: refusal lines shown " + refusedBefore + " -> " + LocalRefusalsShown
                : "; the character-creation window should be open: a person finishes or closes it (the bot does not drive it), then 'mercenary-trace' again");
        }

        // In a nested class: lambdas and locals over feature-only game types stay out of GameBridge itself (tools/coretypes).
        static class BotPartyLib
        {
            internal static void Books(IEnumerable<Kingmaker.Blueprints.Classes.Spells.BlueprintSpellbook> books, Partybot.Candidate c)
            {
                foreach (var book in books)
                {
                    if (book == null) continue;
                    if (book.Spontaneous) c.Spontaneous = true; else c.Prepared = true;
                    if (book.CanCopyScrolls) c.Scribe = true;
                }
            }

            static Partybot.Candidate FromUnit(UnitEntityData u, string where)
            {
                var c = new Partybot.Candidate { Name = u.CharacterName ?? "", Blueprint = u.Blueprint != null ? u.Blueprint.name : "", Where = where };
                c.Main = u == Game.Instance.Player.MainCharacter.Value;
                Books(u.Descriptor.Spellbooks.Select(b => b != null ? b.Blueprint : null), c);
                return c;
            }

            /// <summary>Companions this copy can see: the party, the reserve, the lost list, then companion-story blueprints not made yet.</summary>
            internal static List<Partybot.Candidate> Candidates()
            {
                Player player = Game.Instance.Player;
                var list = new List<Partybot.Candidate>();
                var seen = new HashSet<BlueprintUnit>();
                Action<IEnumerable<UnitReference>, string> add = (refs, where) =>
                {
                    foreach (UnitReference r in refs)
                    {
                        UnitEntityData u = r.Value;
                        if (u == null || u.Descriptor.IsPet || (u.Blueprint != null && !seen.Add(u.Blueprint))) continue;
                        list.Add(FromUnit(u, where));
                    }
                };
                add(player.PartyCharacters, Partybot.InParty);
                add(player.RemoteCompanions, Partybot.InReserve);
                add(player.ExCompanions, Partybot.Lost);
                foreach (BlueprintCompanionStory story in ResourcesLibrary.GetBlueprints<BlueprintCompanionStory>())
                {
                    BlueprintUnit bp = story != null ? story.Companion : null;
                    if (bp == null || !seen.Add(bp)) continue;
                    if (player.AllCharacters.Any(u => u != null && u.Blueprint == bp)) continue;   // made, but in none of the lists above
                    var c = new Partybot.Candidate { Name = bp.CharacterName ?? "", Blueprint = bp.name, Where = Partybot.NotMade };
                    // PC job 2026-12-16 hollow68 (copy-scroll): a companion's class levels are not on its unit blueprint but on the
                    // feature list it adds (Octavia_Companion.AddFacts -> OctaviaFeatureList: AddClassLevels WizardClass, blueprint
                    // dump), so every companion not made yet read "no-spells". [IL 2.1.7b: BlueprintUnit.AddFacts is a public
                    // BlueprintUnitFact[]]
                    var levels = bp.ComponentsArray.OfType<AddClassLevels>().ToList();
                    if (bp.AddFacts != null)
                        foreach (var fact in bp.AddFacts)
                            if (fact != null) levels.AddRange(fact.ComponentsArray.OfType<AddClassLevels>());
                    Books(levels.Where(a => a.CharacterClass != null).Select(a => a.CharacterClass.Spellbook), c);
                    list.Add(c);
                }
                return list;
            }

            static BlueprintUnit ByName(string name)
            {
                return ResourcesLibrary.GetBlueprints<BlueprintUnit>().FirstOrDefault(b => b != null && b.name == name);
            }

            /// <summary>The game's own Recruit action for that blueprint; a companion not made yet is made first. Null and why on failure.</summary>
            internal static UnitEntityData Recruit(string blueprintName, out string how)
            {
                Player player = Game.Instance.Player;
                UnitEntityData found = player.AllCharacters.FirstOrDefault(u => u != null && u.Blueprint != null && u.Blueprint.name == blueprintName)
                    ?? player.RemoteCompanions.Concat(player.ExCompanions).Select(r => r.Value).FirstOrDefault(u => u != null && u.Blueprint != null && u.Blueprint.name == blueprintName);
                BlueprintUnit bp = found != null ? found.Blueprint : ByName(blueprintName);
                if (bp == null) { how = "no unit blueprint named " + blueprintName; return null; }
                how = "the game's Recruit action";
                if (found == null)
                {
                    // As Owlcat's own recruit-companion cheat makes a companion (SpawnUnit into the cross-scene state, at
                    // the main character), then onto the lost list, from which the game's Recruit takes it back.
                    UnitEntityData main = player.MainCharacter.Value;
                    Vector3 at = Kingmaker.View.ObstacleAnalyzer.GetDeepNavmeshPoint(main.Position + new Vector3(2f, 0f, 2f), 1.5f);
                    found = Game.Instance.EntityCreator.SpawnUnit(bp, at, Quaternion.identity, player.CrossSceneState);
                    if (found == null) { how = "the game made no unit from " + bp.name; return null; }
                    player.ExCompanions.Add(found);
                    how = "made as the recruit-companion cheat does, then the game's Recruit action";
                }
                var recruit = ScriptableObject.CreateInstance<Kingmaker.Designers.EventConditionActionSystem.Actions.Recruit>();
                recruit.Recruited = new[] { new Kingmaker.Designers.EventConditionActionSystem.Actions.Recruit.RecruitData { CompanionBlueprint = bp } };
                recruit.AddToParty = true;
                recruit.MatchPlayerXpExactly = true;
                recruit.OnRecruit = new ActionList { Actions = new GameAction[0] };
                recruit.OnRecruitImmediate = new ActionList { Actions = new GameAction[0] };
                recruit.RunAction();
                UnitEntityData now = recruit.Recruited[0].RecruitedCompanion;
                if (now == null) { how = "the game's Recruit action recruited nobody (see the game's log)"; return null; }
                return now;
            }

            /// <summary>The game's own Unrecruit action for the unit's blueprint; null when it left the party.</summary>
            internal static string Unrecruit(UnitEntityData unit)
            {
                var leave = ScriptableObject.CreateInstance<Kingmaker.Designers.EventConditionActionSystem.Actions.Unrecruit>();
                leave.CompanionBlueprint = unit.Blueprint;
                leave.OnUnrecruit = new ActionList { Actions = new GameAction[0] };
                leave.RunAction();
                return Game.Instance.Player.ExCompanions.Any(r => r.UniqueId == unit.UniqueId) ? null : "the game's Unrecruit action did not put " + unit.CharacterName + " on the lost list";
            }
        }
#else
        string BotPartyAction(string[] w, Session session) { return null; }
#endif
    }
}

using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using KingmakerCoop.Net;
using UnityEngine;
#if !COOP_STUBS
using Kingmaker.Controllers.Rest;
using Kingmaker.Controllers.Rest.State;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "campnote" part (issue #212). Game-facing code lives in src/Game/ and src/Main.cs; the
    // rules and the wording are game-free in src/Campnote.cs.
    //
    // Camping is the host's (section B in GameBridge.cs). A joined player was told nothing about it on screen: a
    // request got no answer, and while the host sat in its camp window and slept, the joined copy showed an ordinary
    // scene. Now, behind the switch "campnote":
    // - the host answers every "camp.ask" with "camp.answer" {result} to the asker, who sees it as a screen line;
    // - the host's player gets a screen line for a request the game does not carry out by itself;
    // - "camp.start" / "camp.end" / "camp.encounter" are screen lines on the joined copy, and the light says "the host
    //   is camping" in between; the host sends "camp.phase" (RestController.CurrentPhase) when it changes and every
    //   5 s, so the line names the phase and a copy that joined during the camp knows of it;
    // - while the host camps, an order for the player's own characters is refused here with a line instead of sent.
    //   A camp not heard of for 30 s is taken as over, so orders are never held for good.
    // Members read (2.1.7b, from the member lists; nothing of this part has run in the game): Game.RestController
    // (public field), RestController.CurrentPhase (public getter, RestPhase: Manage, Camp, Sleep, Finished, SkipTime),
    // BlueprintArea.CampingSettings.CampingAllowed (public fields), RestController.Stop() (public; bot only).
    public partial class GameBridge
    {
        readonly CampNotes _camp = new CampNotes();
        string _campAnswer = "";       // client: the host's newest answer to this copy's request
        int _campAnswers;

        static bool CampnoteOn { get { return FeatureSwitches.On(FeatureSwitches.CampNote); } }

        /// <summary>Every frame: the light's words, a camp no longer heard of, and on the host the camp's phase.</summary>
        void CampnoteTick(Session session)
        {
            if (session == null) return;
            double now = Time.realtimeSinceStartup;
            if (session.Mode == SessionMode.Client && session.Welcomed)
            {
                if (_camp.Tick(now)) Log("Co-op: " + CampNotes.StaleLine + " (orders are sent again)");
                session.SetHostDoing("camp", CampnoteOn ? _camp.LightNote : "");
            }
            else
            {
                if (_camp.Camping) _camp.Forget();
                session.SetHostDoing("camp", "");
            }
#if !COOP_STUBS
            if (session.Mode == SessionMode.Host && _campOpen && InGame && CampnoteOn)
            {
                RestController rest = Game.Instance.RestController;
                string phase = rest != null ? _camp.PhaseName((int)rest.CurrentPhase, v => ((RestPhase)v).ToString()) : "";   // #264: ToString only on a change
                if (_camp.PhaseDue(phase, now)) session.SendGame("camp.phase", new Dictionary<string, string> { { "phase", phase } });
                if (_camp.RolesDue(phase)) CampnoteSendRoles(session);   // #313: once, when the camp screen is confirmed
            }
            else if (session.Mode != SessionMode.Host || !_campOpen) _camp.PhaseReset();
#endif
        }

        /// <summary>From OnLocalRun on a joined copy: true when the order is not sent because the host is camping.</summary>
        bool CampnoteHoldOrder(Session session, string unitId, bool isParty)
        {
            if (session == null || session.Mode != SessionMode.Client || !session.Welcomed || !_camp.Camping) return false;
            if (!_camp.HoldOrder(CampnoteOn, isParty, session.OwnerOf(unitId) == session.LocalId)) return false;
            LocalRefuseShow("camp-hold", CampNotes.OrderLine);
            FeedbackSay("camp-hold", "Co-op: an order was not sent - " + CampNotes.OrderLine);
            return true;
        }

#if !COOP_STUBS
        /// <summary>Host: answer the player who asked to camp, and tell the host's player when the request needs them.</summary>
        void CampnoteAnswer(int toPlayer, string result)
        {
            if (string.IsNullOrEmpty(result) || !CampnoteOn) return;
            try
            {
                Session.SendGameTo(toPlayer, "camp.answer", new Dictionary<string, string> { { "result", result } });
                string line = CampNotes.HostLine(Session.PlayerName(toPlayer), result);
                if (line != "") FeedbackShow("Co-op: " + line);
            }
            catch (Exception ex) { Once("campnote-answer", "Co-op: could not answer a camp request: " + ex.Message); }
        }

        static System.Reflection.FieldInfo _campHunters, _campCookers, _campBuilders, _campSpecial, _campGuards;

        /// <summary>The UnitReference ids in one of CampingState's job lists (UniRx ReactiveCollection, read through
        /// IEnumerable because the mod does not reference UniRx.dll).</summary>
        static IEnumerable<string> CampnoteIds(object list)
        {
            var e = list as System.Collections.IEnumerable;
            if (e == null) yield break;
            foreach (object o in e) if (o is UnitReference) yield return ((UnitReference)o).UniqueId;
        }

        /// <summary>
        /// Host (#313): each joined player gets "camp.roles" {text}: the camp jobs of the party members they own, and
        /// whether the camp screen spends healers' spells. Read once when the camp leaves its screen. Members read
        /// (2.1.7b member lists): Player.Camping (CampingState); its public fields Hunters, Cookers, Builders, Special
        /// (ReactiveCollection of UnitReference) and Guards (List of them, one per watch); UseSpells, HasHealers
        /// (public getters); UnitReference.UniqueId. Guessed: that the jobs are final when the phase leaves Manage.
        /// </summary>
        void CampnoteSendRoles(Session session)
        {
            try
            {
                CampingState c = Game.Instance.Player.Camping;
                if (c == null) return;
                const System.Reflection.BindingFlags pub = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public;
                if (_campHunters == null) _campHunters = typeof(CampingState).GetField("Hunters", pub);
                if (_campCookers == null) _campCookers = typeof(CampingState).GetField("Cookers", pub);
                if (_campBuilders == null) _campBuilders = typeof(CampingState).GetField("Builders", pub);
                if (_campSpecial == null) _campSpecial = typeof(CampingState).GetField("Special", pub);
                if (_campGuards == null) _campGuards = typeof(CampingState).GetField("Guards", pub);
                var jobs = new Dictionary<string, CampNotes.Job>();
                var order = new List<string>();
                foreach (UnitEntityData u in Game.Instance.Player.Party)
                {
                    if (u == null || jobs.ContainsKey(u.UniqueId)) continue;
                    jobs[u.UniqueId] = new CampNotes.Job { Name = u.CharacterName };
                    order.Add(u.UniqueId);
                }
                CampNotes.Job j;
                if (_campHunters != null) foreach (string id in CampnoteIds(_campHunters.GetValue(c))) if (jobs.TryGetValue(id, out j)) { j.Hunter = true; jobs[id] = j; }
                if (_campCookers != null) foreach (string id in CampnoteIds(_campCookers.GetValue(c))) if (jobs.TryGetValue(id, out j)) { j.Cook = true; jobs[id] = j; }
                if (_campBuilders != null) foreach (string id in CampnoteIds(_campBuilders.GetValue(c))) if (jobs.TryGetValue(id, out j)) { j.Builder = true; jobs[id] = j; }
                if (_campSpecial != null) foreach (string id in CampnoteIds(_campSpecial.GetValue(c))) if (jobs.TryGetValue(id, out j)) { j.Special = true; jobs[id] = j; }
                var watches = _campGuards != null ? _campGuards.GetValue(c) as System.Collections.IList : null;
                if (watches != null)
                    for (int w = 0; w < watches.Count; w++)
                        foreach (string id in CampnoteIds(watches[w])) if (jobs.TryGetValue(id, out j) && j.Watch == 0) { j.Watch = w + 1; jobs[id] = j; }
                bool useSpells = c.UseSpells, healers = c.HasHealers;
                int sent = 0;
                foreach (PlayerInfo pi in session.Players)
                {
                    int player = pi.Id;
                    if (player == session.LocalId) continue;
                    var mine = new List<CampNotes.Job>();
                    foreach (string id in order) if (session.OwnerOf(id) == player) mine.Add(jobs[id]);
                    string text = CampNotes.RolesLine(mine, useSpells, healers);
                    if (text == "") continue;
                    session.SendGameTo(player, "camp.roles", new Dictionary<string, string> { { "text", text } });
                    sent++;
                }
                Log("Co-op: camp jobs sent to " + sent + " player(s) (healers' spells " + (useSpells && healers ? "used" : "not used") + ")");
            }
            catch (Exception ex) { Once("campnote-roles", "Co-op: could not read the camp jobs: " + ex.Message); }
        }

        /// <summary>Host: the game mode in which no camp fire can be placed for a player (a conversation, a cutscene, the
        /// world map, the kingdom, game over), or "". Off with the switch: as before, only combat refuses.</summary>
        static string CampnoteBlockingMode(Game game)
        {
            if (!CampnoteOn) return "";
            foreach (GameModeType mode in new[] { GameModeType.Dialog, GameModeType.Cutscene, GameModeType.CutsceneGlobalMap, GameModeType.GlobalMap,
                                                  GameModeType.Kingdom, GameModeType.KingdomSettlement, GameModeType.GameOver })
                if (game.IsModeActive(mode)) return mode.ToString();
            return "";
        }

        static bool CampnoteAreaForbids(Game game)
        {
            try { return game.CurrentlyLoadedArea != null && game.CurrentlyLoadedArea.CampingSettings != null && !game.CurrentlyLoadedArea.CampingSettings.CampingAllowed; }
            catch (Exception) { return false; }
        }

        /// <summary>Client: a camp message from the host. A rest this copy runs itself (a scripted rest from a
        /// conversation runs on every copy) needs no line and holds no order.</summary>
        void CampnoteHeard(string topic, Dictionary<string, string> v)
        {
            double now = Time.realtimeSinceStartup;
            if (topic == CampNotes.RolesTopic)
            {
                string said = _camp.OnRoles(Value(v, "text"));
                if (said == null) return;
                Log("Co-op: " + said);
                if (CampnoteOn) FeedbackShow("Co-op: " + said, ScreenLines.Notice);
                return;
            }
            if (topic == "camp.answer")
            {
                _campAnswer = Value(v, "result"); _campAnswers++;
                string said = CampNotes.AnswerLine(_campAnswer);
                if (said == "") return;
                Log("Co-op: " + said);
                if (CampnoteOn) FeedbackShow("Co-op: " + said, CampNotes.IsFailure(_campAnswer) ? ScreenLines.HostRefusal : ScreenLines.Notice);
                return;
            }
            bool restHere = false;
            try { restHere = InGame && Game.Instance.IsModeActive(GameModeType.Rest); } catch (Exception) { }
            string line = null; int rank = ScreenLines.Notice;
            if (topic == "camp.start") { if (!restHere) line = _camp.OnStart(now); }
            else if (topic == "camp.phase") { if (!restHere) line = _camp.OnPhase(Value(v, "phase"), now); }
            else if (topic == "camp.end") { line = _camp.OnEnd(now); rank = ScreenLines.Urgent; }
            else if (topic == "camp.encounter") line = _camp.OnEncounter(now);
            if (line != null && CampnoteOn) FeedbackShow("Co-op: " + line, rank);
        }
#endif

        /// <summary>Bot: "camp-note [expect &lt;text&gt;]" (what this copy knows of the host's camp, its newest line and the
        /// newest answer; with expect: that report contains the text), "camp-here" (joined copy: asks the host to camp
        /// next to the party's leader, as the camp marker does), "camp-stop" (host: ends its camp as the camp window's
        /// close does, BotCloseCamp in GameBridge.BotMap.cs; for scenarios only).</summary>
        string CampnoteBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "camp-note" && w[0] != "camp-here" && w[0] != "camp-stop")) return null;
            if (session == null || session.Mode == SessionMode.Offline) return "fail: no session";
            if (w[0] == "camp-note")
            {
                string state = "host camping " + (_camp.Camping ? "yes" : "no") + (_camp.Phase != "" ? " phase " + _camp.Phase : "") + ", orders held " + _camp.OrdersHeld
                    + ", answers " + _campAnswers + (_camp.Roles != "" ? ", jobs '" + _camp.Roles + "'" : "") + (_campAnswer != "" ? " newest '" + _campAnswer + "'" : "") + (_camp.Last != "" ? ", line '" + _camp.Last + "'" : "")
                    + ", light '" + session.SyncLight.Text + "'";
                if (w.Length < 3 || w[1] != "expect") return "ok: " + state;
                string want = string.Join(" ", w, 2, w.Length - 2);
                bool found = state.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0;
                return (found ? "ok: " : "fail: '" + want + "' is not in: ") + state;
            }
#if !COOP_STUBS
            if (!InGame) return "fail: not in a game";
            if (w[0] == "camp-here")
            {
                if (session.Mode != SessionMode.Client || !session.Welcomed) return "fail: only on a joined copy (the host camps with its own camp button)";
                UnitEntityData leader = Game.Instance.Player.MainCharacter.Value;
                if (leader == null) return "fail: no main character here";
                Vector3 p = leader.Position + new Vector3(1.5f, 0f, 0f);
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                session.SendGame("camp.ask", new Dictionary<string, string> { { "x", p.x.ToString("R", inv) }, { "y", p.y.ToString("R", inv) }, { "z", p.z.ToString("R", inv) } });
                return "ok: asked the host to camp at (" + p.x.ToString("0.0", inv) + ", " + p.y.ToString("0.0", inv) + ", " + p.z.ToString("0.0", inv) + "); the answer is in camp-note";
            }
            if (session.Mode != SessionMode.Host) return "fail: only the host can end its camp";
            if (!Game.Instance.IsModeActive(GameModeType.Rest)) return "skip: the host is not in a camp";
            RestController rest = Game.Instance.RestController;
            if (rest == null) return "fail: no rest controller";
            string was = rest.CurrentPhase.ToString();
            return "ok: " + BotCloseCamp() + " (phase was " + was + ")";   // not rest.Stop(): see BotCloseCamp
#else
            return "fail: not in the stand-in game";
#endif
        }
    }
}

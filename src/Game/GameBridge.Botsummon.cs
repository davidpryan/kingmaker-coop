using System;
#if !COOP_STUBS
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.Blueprints;
using Kingmaker.Designers;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.Utility;
using UnityEngine;
using Kingmaker.EntitySystem.Persistence;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botsummon" part (issue #445, scenario "summon-owner"). Test bot only; nothing here runs for
    // players. The made-up summons of "owners-summon" (GameBridge.Entities.cs) are ids in the table only; here the host
    // makes a real one, through the rule the game's summon spells use, so the scenario covers the whole chain: the host's
    // AfterSummonRule announces it, the joined copy makes it (OnHostSummon), the summoner's player orders it, and the order
    // is run or refused by the same OnLocalRun path as any party member's.
    //
    // Bot actions (member = a party member, name or index; the summon is the unit whose UnitPartSummonedMonster names it
    // as summoner and that the game lets a player control):
    //   summon-make <member> [<unit blueprint|enemy|guid>] [rounds <n>]   host: RuleSummonUnit from the member, IsDirectlyControllable
    //                                  set by the bot (the real spells' flag was not read), 4 m in front of them; default blueprint
    //                                  "enemy" (the game's own test unit, always there), default 100 rounds. "cleanup" kills it.
    //   summon-side <member>           run F: the summon takes its summoner's faction on this copy (the test enemy is a mob, and
    //                                  a mob is not directly controllable); run on both copies, retry on the joined one. Fails
    //                                  unless the mod links the summon to the member (src/Summonlink.cs) and it has the member's owner here
    //   summon-counts <member>          "party <n> levels <n> roster <n> print <hash>": what the state check (story.party, story.levels,
    //                                  story.roster) is made of on this copy, with summons left out (Realparty); for "expect-same party"
    //                                  and to see that the member's own owner is unchanged ("owner <player>")
    //   summon-kill <member>            host: kills the summon (as kill-enemy does)
    //   summon-lists <member>           "lists ctl<N>-all<M>" (sizes of Player.ControllableCharacters and AllCharacters here) and
    //                                  where the newest summon of the member is (living ones first; the game keeps dead summons in the lists on both copies); for "expect-same lists"
    //   summon-check <member> [mark] [owner mine|host|player] [moved <m>]   this copy has the summon (fails while it is missing);
    //                                  mark: remember where it stands now; owner: Session.OwnerOf and AuthorityOf answer that; with moved: it is at least <m> metres
    //                                  from where "mark" or the last summon-move found it
    //   summon-move <member> <dx> <dz>   gives the summon a move order on this copy, whoever it belongs to (the refusal is what
    //                                  summon-last-order reads); remembers where it stood
    //   summon-last-order <member> [expect <text>]   the summon's newest traced orders and verdicts on this copy (like last-order)
    //
    // Game members used: all of them already used elsewhere in the mod (RuleSummonUnit constructor and Rulebook.Trigger in
    // OnHostSummon, UnitMoveTo in "move", UnitPartSummonedMonster in Orderorigin). Not compiled or run in the game when written.
    public partial class GameBridge
    {
        #region botsummon
#if !COOP_STUBS
        Vector3 _botsummonFrom;
        bool _botsummonFromSet;

        string BotsummonAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "summon-make" && w[0] != "summon-side" && w[0] != "summon-kill" && w[0] != "summon-lists" && w[0] != "summon-counts" && w[0] != "summon-check" && w[0] != "summon-move" && w[0] != "summon-last-order")) return null;
            if (!InGame) return "fail: not in a game";
            if (session == null || session.Mode == SessionMode.Offline) return "fail: no session";
            if (w.Length < 2) return "fail: " + w[0] + " needs a party member";
            UnitEntityData member = BotUnit(w[1]);
            if (member == null) return "fail: no party member '" + w[1] + "'";
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (w[0] == "summon-make") return BotsummonMake(w, session, member);

            if (w[0] == "summon-side") return BotsummonSide(member);
            if (w[0] == "summon-lists") return BotsummonLists(member);
            if (w[0] == "summon-counts") return BotsummonCounts(member);
            if (w[0] == "summon-kill") return BotsummonKill(member);
            UnitEntityData summon = BotsummonFind(member);
            if (summon == null) return "fail: " + member.CharacterName + " has no controllable summon on this copy";
            string where = summon.CharacterName + " (" + summon.UniqueId + ") at " + summon.Position.x.ToString("0.0", inv) + "," + summon.Position.z.ToString("0.0", inv);

            if (w[0] == "summon-last-order")
            {
                if (w.Length > 2 && (w[2] != "expect" || w.Length < 4)) return "fail: summon-last-order <member> [expect <text>]";
                return _orderLog.Answer(summon.UniqueId, summon.CharacterName, w.Length > 3 ? string.Join(" ", w.Skip(3).ToArray()) : null, Time.realtimeSinceStartup);
            }
            if (w[0] == "summon-move")
            {
                float dx, dz;
                if (w.Length < 4 || !float.TryParse(w[2], System.Globalization.NumberStyles.Float, inv, out dx) || !float.TryParse(w[3], System.Globalization.NumberStyles.Float, inv, out dz)) return "fail: summon-move <member> <dx> <dz>";
                _botsummonFrom = summon.Position; _botsummonFromSet = true;
                Vector3 target = summon.Position + new Vector3(dx, 0, dz);
                summon.Commands.Run(new UnitMoveTo(target, 0.3f));
                return "ok: " + where + " ordered to " + target.x.ToString("0.0", inv) + "," + target.z.ToString("0.0", inv);
            }

            // summon-check
            string text = where + ", owner " + session.OwnerOf(HostId(summon)) + ", authority " + session.AuthorityOf(HostId(summon)) + ", this copy is " + session.LocalId;
            for (int i = 2; i < w.Length; i++)
            {
                if (w[i] == "mark") { _botsummonFrom = summon.Position; _botsummonFromSet = true; text += ", marked"; }
                else if (w[i] == "owner" && i + 1 < w.Length)
                {
                    string want = w[++i];
                    if (want != "mine" && want != "host" && want != "player") return "fail: owner is mine, host or player";
                    int owner = session.OwnerOf(HostId(summon)), authority = session.AuthorityOf(HostId(summon));
                    bool good = want == "player" ? owner != Session.HostId && authority == owner
                        : owner == (want == "mine" ? session.LocalId : Session.HostId) && authority == owner;
                    if (!good) return "fail: expected owner " + want + ": " + text;
                }
                else if (w[i] == "moved" && i + 1 < w.Length)
                {
                    float need;
                    if (!float.TryParse(w[++i], System.Globalization.NumberStyles.Float, inv, out need)) return "fail: moved <metres>";
                    if (!_botsummonFromSet) return "fail: no start to measure from on this copy yet (use mark first)";
                    float moved = (summon.Position - _botsummonFrom).magnitude;
                    if (moved < need) return "fail: moved " + moved.ToString("0.0", inv) + " m, wanted at least " + need.ToString("0.0", inv) + ": " + text;
                    text += ", moved " + moved.ToString("0.0", inv) + " m";
                }
                else return "fail: summon-check <member> [mark] [owner mine|host|player] [moved <m>]";
            }
            return "ok: " + text;
        }

        string BotsummonMake(string[] w, Session session, UnitEntityData member)
        {
            if (session.Mode != SessionMode.Host) return "fail: only the host makes the summon (the joined copy makes the host's)";
            if (LoadingProcess.Instance.IsLoadingInProcess) return "fail: still loading";
            if (Game.Instance.CurrentMode != GameModeType.Default && Game.Instance.CurrentMode != GameModeType.Pause) return "fail: cannot summon in mode " + Game.Instance.CurrentMode;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string name = "enemy"; int rounds = 100;
            for (int i = 2; i < w.Length; i++)
            {
                if (w[i] == "rounds" && i + 1 < w.Length) { if (!int.TryParse(w[++i], System.Globalization.NumberStyles.Integer, inv, out rounds) || rounds < 1) return "fail: rounds must be 1 or more"; }
                else name = w[i];
            }
            string why;
            BlueprintUnit bp = BotspawnLib.Blueprint(name, out why);
            if (bp == null) return why;
            Vector3 facing = member.OrientationDirection; facing.y = 0;
            if (facing.sqrMagnitude < 0.01f) facing = Vector3.forward;
            Vector3 pos = Kingmaker.View.ObstacleAnalyzer.GetDeepNavmeshPoint(member.Position + facing.normalized * 4f, 1.5f);
            var rule = new Kingmaker.RuleSystem.Rules.RuleSummonUnit(member, bp, pos, new Rounds(rounds), 1);
            rule.IsDirectlyControllable = true;
            try { Kingmaker.RuleSystem.Rulebook.Trigger(rule); }
            catch (Exception ex) { return "fail: the game could not make the summon " + bp.name + ": " + ex.Message; }
            UnitEntityData made = rule.SummonedUnit;
            if (made == null) return "fail: the game made no unit for the summon " + bp.name;
            if (made.Descriptor.Faction != member.Descriptor.Faction) made.Descriptor.SwitchFactions(member.Descriptor.Faction, true);   // run F: see BotsummonSide
            BotcleanupSpawned(made);   // #427: "cleanup" kills it if still alive
            Log("Co-op: test bot: " + member.CharacterName + " summoned " + bp.name + " as " + made.UniqueId + " (controllable " + (made.IsDirectlyControllable ? "yes" : "NO") + ")");
            return "ok: " + member.CharacterName + " summoned " + bp.name + " id " + made.UniqueId + ", controllable " + (made.IsDirectlyControllable ? "yes" : "no")
                + ", summoner seen by the mod " + (OrderoriginSummonerOfUnit(made) == member ? "yes" : "NO") + "; the joined copy makes it from the host's message"
                + (Game.Instance.IsPaused ? " (the game is paused: the unit enters when it is unpaused)" : "");
        }

        /// <summary>
        /// Run F: the test enemy stays in the mobs' faction, and IsDirectlyControllable is false for a unit of a faction the
        /// player does not control, so the bot's summon was "controllable no" whatever the rule was told. A real summon
        /// blueprint is made on the player's side. Here the summon takes its summoner's faction, on this copy.
        /// </summary>
        string BotsummonSide(UnitEntityData member)
        {
            UnitEntityData summon = BotsummonFindAny(member);
            if (summon == null) return "fail: " + member.CharacterName + " has no summon on this copy yet";
            if (summon.Descriptor.Faction != member.Descriptor.Faction) summon.Descriptor.SwitchFactions(member.Descriptor.Faction, true);
            // 2026-12-09 (src/Summonlink.cs): the game's own summon spells make summons its AI runs ("controllable no" is the
            // game's answer, not a fault); what must hold on every copy is that the mod links it to its summoner and that it
            // belongs to the summoner's player. On a joined copy the link comes with the host's table (it may take a moment: retry).
            Session session = Session;
            string sid = HostId(summon), mid = HostId(member);
            bool seen = SummonlinkOfUnit(summon) == member;
            bool linked = session != null && session.SummonerOf(sid) == mid;
            int owner = session != null ? session.OwnerOf(sid) : -1, memberOwner = session != null ? session.OwnerOf(mid) : -2;
            bool good = seen && linked && owner == memberOwner;
            return (good ? "ok: " : "fail: ") + summon.CharacterName + " (" + summon.UniqueId + ") is on " + member.CharacterName + "'s side, controllable " + (summon.IsDirectlyControllable ? "yes" : "no")
                + ", summoner seen by the mod " + (seen ? "yes" : "no") + ", linked here " + (linked ? "yes" : "no") + ", owner " + owner + " (summoner's " + memberOwner + ")"
                + BotsummonWhy(session, summon, member, sid);
        }

        /// <summary>
        /// PC 2026-12-09 (tables of 3 and 4, joined copy "linked here no"): the facts that tell the causes apart. The host id
        /// next to the id here (a summon not paired with the host's), how many living summons of the member this copy has
        /// (a second, local one), and on a joined copy whether the host's table as last received has the link and its version.
        /// </summary>
        string BotsummonWhy(Session session, UnitEntityData summon, UnitEntityData member, string sid)
        {
            int living = 0;
            foreach (UnitEntityData u in Game.Instance.State.Units)
            {
                if (u == null || !u.IsInGame || u.Descriptor.State.IsDead) continue;
                var part = u.Get<Kingmaker.UnitLogic.Parts.UnitPartSummonedMonster>();
                if (part != null && part.Summoner == member) living++;
            }
            string text = " [host id " + sid + (sid == summon.UniqueId ? " (same)" : " (differs)") + ", living summons of " + member.CharacterName + " here " + living;
            if (session != null && session.Mode == SessionMode.Client)
            {
                string hp = session.HostTableParentOf(sid);
                text += ", host's table v" + session.HostTableVersion + " " + (hp == null ? "has no link" : hp == HostId(member) ? "links it" : "links it to " + hp);
                UnitEntityData paired;
                text += ", pair " + (_aliasToHost.ContainsKey(summon.UniqueId) ? "kept" : "none") + (sid != summon.UniqueId && _aliasToLocal.TryGetValue(sid, out paired) && paired == summon ? "" : sid != summon.UniqueId ? " (host id not paired back)" : "")
                    + ", in units " + (Game.Instance.State.Units.Contains(summon) ? "yes" : "no") + ", waiting to enter " + (ConfirmWaitingToEnter(summon) ? "yes" : "no");
            }
            return text + "]";
        }

        /// <summary>
        /// Run F, dialog-check-decide: the host kept a dead summon in Player.ControllableCharacters and AllCharacters (so
        /// story.party/roster/levels differed) while the joined copy had dropped it. Prints the sizes of both lists and where
        /// the summon is, for "expect-same lists": ok when it only reports; the scenario's expect-same decides.
        /// </summary>
        string BotsummonLists(UnitEntityData member)
        {
            Player player = Game.Instance.Player;
            UnitEntityData summon = BotsummonFindAny(member, true);
            string where = summon == null ? "gone" : (player.ControllableCharacters.Contains(summon) ? "in-ctl" : "not-in-ctl") + "," + (player.AllCharacters.Contains(summon) ? "in-all" : "not-in-all") + "," + (summon.Descriptor.State.IsDead ? "dead" : "alive");
            // one word for expect-same: both copies must have the same list sizes (the host's dead summon was one more)
            return "ok: lists ctl" + player.ControllableCharacters.Count() + "-all" + player.AllCharacters.Count() + " summon " + where;
        }

        /// <summary>
        /// Scenario summon-party: what the state check counts on this copy (RealControllable / RealAll, as story.party,
        /// story.levels and story.roster are made), the same words on both copies when they agree, and the raw sizes of
        /// the game's lists after them for the reader. The owner of the summoner is told so a changed table shows.
        /// </summary>
        string BotsummonCounts(UnitEntityData member)
        {
            Player player = Game.Instance.Player;
            List<UnitEntityData> party = RealControllable(player), roster = RealAll(player);
            string print = Fingerprint(party.Select(u => u.UniqueId).OrderBy(x => x, StringComparer.Ordinal));
            return "ok: party " + party.Count + " levels " + PartyLevelSum + " roster " + roster.Count + " print " + print
                + " (the game's lists here: ctl" + player.ControllableCharacters.Count() + "-all" + player.AllCharacters.Count() + ")";
        }

        /// <summary>Kills the summon the way "kill-enemy" kills (GameHelper.KillUnit, the summoner as killer). Host.</summary>
        string BotsummonKill(UnitEntityData member)
        {
            UnitEntityData summon = BotsummonFindAny(member, false);
            if (summon == null) return "fail: " + member.CharacterName + " has no living summon on this copy";
            GameHelper.KillUnit(summon, member, false);
            BotWakeForDeath(summon);   // src/Killwake.cs: a summon that wandered out of sight would sleep with its mark
            return "ok: " + summon.CharacterName + " (" + summon.UniqueId + ") marked to die on the next tick" + (Game.Instance.IsPaused ? " (game is paused: nothing happens until it is unpaused)" : "");
        }

        /// <summary>The unit this party member summoned, controllable or not, or null.</summary>
        UnitEntityData BotsummonFindAny(UnitEntityData member, bool includeDead = false)
        {
            // Run G: the game keeps dead summons in the character lists on both copies, so earlier scenarios' summons are still
            // here; the answer is a living one if there is one, else the last one in the area's unit list (the newest).
            UnitEntityData best = null;
            foreach (UnitEntityData u in Game.Instance.State.Units)
            {
                if (u == null) continue;
                bool dead = u.Descriptor.State.IsDead;
                if (!includeDead && (!u.IsInGame || dead)) continue;
                var part = u.Get<Kingmaker.UnitLogic.Parts.UnitPartSummonedMonster>();
                if (part == null || part.Summoner != member) continue;
                if (best == null || dead == best.Descriptor.State.IsDead || !dead) best = u;
            }
            return best;
        }

        /// <summary>The unit this party member summoned and a player can control, or null.</summary>
        UnitEntityData BotsummonFind(UnitEntityData member)
        {
            foreach (UnitEntityData u in Game.Instance.State.Units)
                if (u != null && u.IsInGame && !u.Descriptor.State.IsDead && OrderoriginSummonerOfUnit(u) == member) return u;
            return null;
        }
#else
        string BotsummonAction(string[] w, Session session) { return null; }
#endif
        #endregion
    }
}

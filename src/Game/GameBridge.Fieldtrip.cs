using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Area;
using Kingmaker.Blueprints.Root;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using KingmakerCoop.Net;
using UnityEngine;
using CultureInfo = System.Globalization.CultureInfo;

namespace KingmakerCoop
{
    // Part of GameBridge: the test bot's "field trips" (issue #140). Bot actions only: no hooks, no reflection
    // lookups, no messages, nothing that runs outside a bot script. Which enter point a name means is decided by the
    // game-free src/Fieldtrip.cs.
    //
    //   goto-area list <part[|part...]>           the enter points (and their areas) a name part matches
    //   goto-area <name[|name...]> [first] [try] [force]
    //                                             host: load that area. Several matches: "fail:" with up to 10 names,
    //                                             unless "first" (see Fieldtrip.Pick). "try": nothing matched answers
    //                                             "skip:" (the rest of the scenario is then not run). "force": also
    //                                             when the party is in combat.
    //   goto-area home [force]                    host: back to the area the first trip started from ("skip:" when no
    //                                             trip was made); then "trip-spot" puts the party where it stood.
    //   trip-spot                                 host: after "goto-area home" has loaded: every member back to the
    //                                             spot it had before the trip; the trip is over.
    //   protect <member|all> [off]                host: the game's own invulnerability cheat buff on party members
    //   need <trip|enemy|talker|trap> [member]    "ok:" when that is here, otherwise "skip: ..." (a scenario's guard)
    //   need controllable <member>                (any copy) "ok:" when the member takes direct orders here, else "skip: ..."
    //                                             (in a capital area only the main character does, run 906b)
    //   clear-enemies [metres]                    host: kills every living enemy that is fighting or within the
    //                                             distance (default 40) of a party member, so the party can leave
    //
    // Game members used (2.1.7b, read from the member lists and IL; none of this has run in the game):
    //   ResourcesLibrary.GetBlueprints<BlueprintAreaEnterPoint>(), BlueprintAreaEnterPoint.Area, Game.LoadArea(enter
    //   point, AutoSaveMode) and Game.CurrentlyLoadedArea (all used by the old goto-area, seen in the game 2026-11-28);
    //   BlueprintRoot.Instance.Cheats (CheatRoot, public field) and its public field Iddqd (BlueprintBuff): what the
    //   game's own Iddqd cheat puts on the selected units (CheatsCombat.Iddqd -> CheatsCombat.Buff);
    //   BuffCollection.AddBuff(BlueprintBuff, UnitEntityData caster, TimeSpan? duration, AbilityParams) (the call the
    //   buff copy in GameBridge.cs makes), BuffCollection.GetBuff(BlueprintBuff), Buff.Remove();
    //   GameHelper.KillUnit(unit, killer, false) (the bot's kill-enemy).
    public partial class GameBridge
    {
#if !COOP_STUBS
        static string _tripArea;       // the area the last goto-area asked for (its blueprint name)
        static string _tripHomeArea;   // the area the first trip started from
        static readonly Dictionary<string, Vector3> _tripHomeSpots = new Dictionary<string, Vector3>();   // unit id -> where it stood there

        string BotFieldtrip(string[] w, Session session)
        {
            if (w[0] == "goto-area") return FieldtripGoto(w, session);
            if (w[0] == "trip-spot") return FieldtripSpot(session);
            if (w[0] == "protect") return FieldtripProtect(w, session);
            if (w[0] == "need") return FieldtripNeed(w);
            if (w[0] == "clear-enemies") return FieldtripClear(w, session);
            return null;
        }

        string FieldtripGoto(string[] w, Session session)
        {
            Game game = Game.Instance;
            var blueprints = new List<BlueprintAreaEnterPoint>();
            var points = new List<KeyValuePair<string, string>>();   // (enter point, its area), same order; no lambda over the blueprint type (coretypes, #93)
            foreach (BlueprintAreaEnterPoint point in ResourcesLibrary.GetBlueprints<BlueprintAreaEnterPoint>())
            {
                if (point == null || point.Area == null) continue;
                blueprints.Add(point);
                points.Add(new KeyValuePair<string, string>(point.name, point.Area.name));
            }
            string here = game.CurrentlyLoadedArea != null ? game.CurrentlyLoadedArea.name : "(no area)";

            if (w.Length > 1 && w[1] == "list")
            {
                if (w.Length < 3) return "fail: goto-area list needs a part of an enter point's or an area's name";
                string list = Fieldtrip.List(points, w[2]);
                Log("Bot: goto-area list " + w[2] + ": " + list);
                return "ok: " + list + " (now in " + here + ")";
            }

            // Straight to Game.LoadArea, the call every exit ends in. No walking, no restrictions, no
            // "party leaves area" event. Host only: a client that loads another area on its own just ends
            // up out of step until the host's save arrives.
            if (session.Mode == SessionMode.Client) return "fail: only the host (or a solo game) may change area";
            if (w.Length < 2) return "fail: goto-area needs the name of an area enter point (or: list <part>, home)";
            bool first = false, lenient = false, force = false;
            for (int i = 2; i < w.Length; i++)
            {
                if (w[i] == "first") first = true;
                else if (w[i] == "try") lenient = true;
                else if (w[i] == "force") force = true;
                else return "fail: goto-area does not know the word '" + w[i] + "' (first, try, force; a name is one word, alternatives joined with |)";
            }
            bool home = w[1] == "home";
            if (home && _tripHomeArea == null) return "skip: no trip was made from here, so there is nothing to go back to (now in " + here + ")";
            if (home && here == _tripHomeArea) return "ok: already in " + here + " (trip-spot puts the party where it stood)";
            if (game.Player.IsInCombat && !force) return "fail: the party is in combat";

            BlueprintAreaEnterPoint wanted;
            if (home)
            {
                // Any enter point of the area the trip started from; trip-spot then moves the party to where it stood.
                List<int> back = Enumerable.Range(0, points.Count).Where(i => points[i].Value == _tripHomeArea)
                    .OrderBy(i => points[i].Key, StringComparer.Ordinal).ToList();
                if (back.Count == 0) return "fail: no enter point of " + _tripHomeArea + " found";
                wanted = blueprints[back[0]];
            }
            else
            {
                bool ambiguous; string why;
                int index = Fieldtrip.Pick(points, w[1], first, out ambiguous, out why);
                if (index < 0)
                {
                    Log("Bot: goto-area " + w[1] + ": " + why);
                    return (lenient && !ambiguous ? "skip: " : "fail: ") + why;
                }
                wanted = blueprints[index];
                if (first) Log("Bot: goto-area " + w[1] + " first: " + Fieldtrip.List(points, w[1]) + "; using " + wanted.name + " (" + wanted.Area.name + ")");
            }

            if (!home && wanted.Area.name != here && (_tripHomeArea == null || here != _tripArea))
            {
                // A trip starts here: remember the place, for "goto-area home" and "trip-spot".
                _tripHomeArea = here;
                _tripHomeSpots.Clear();
                foreach (UnitEntityData member in RealControllable(game.Player))
                    if (member != null && member.UniqueId != null) _tripHomeSpots[member.UniqueId] = member.Position;
            }
            _tripArea = wanted.Area.name;
            game.LoadArea(wanted, AutoSaveMode.None);   // same area => the game only teleports the party to that enter point
            return "ok: loading " + wanted.Area.name + " at " + wanted.name + " (guid " + wanted.AssetGuid + ") from " + here
                + (home ? " (home again; trip-spot next)" : _tripHomeArea != null && _tripHomeArea != wanted.Area.name ? " (goto-area home goes back to " + _tripHomeArea + ")" : "");
        }

        string FieldtripSpot(Session session)
        {
            if (session.Mode == SessionMode.Client) return "fail: only the host moves the party this way";
            Game game = Game.Instance;
            string here = game.CurrentlyLoadedArea != null ? game.CurrentlyLoadedArea.name : "(no area)";
            if (_tripHomeArea == null) return "skip: no trip was made from here (now in " + here + ")";
            if (here != _tripHomeArea) return "fail: the party is in " + here + ", not back in " + _tripHomeArea + " (goto-area home first, and wait for the load)";
            int moved = 0;
            foreach (UnitEntityData member in RealControllable(game.Player))
            {
                Vector3 spot;
                if (member == null || member.UniqueId == null || !_tripHomeSpots.TryGetValue(member.UniqueId, out spot)) continue;
                // As the bot's go-near does it (a teleport effect's way); the host's corrections move the other copies.
                member.CombatState.PreventAttacksOfOpporunityNextFrame = true;
                member.Position = spot;
                moved++;
            }
            _tripHomeArea = null; _tripArea = null; _tripHomeSpots.Clear();
            return "ok: " + moved + " party member(s) back where they stood in " + here + "; the trip is over";
        }

        string FieldtripProtect(string[] w, Session session)
        {
            if (session.Mode == SessionMode.Client) return "fail: only the host protects the party (its buffs are copied to the others)";
            if (w.Length < 2) return "fail: protect <party member|all> [off]";
            Game game = Game.Instance;
            BlueprintRoot root = BlueprintRoot.Instance;
            BlueprintBuff buff = root != null && root.Cheats != null ? root.Cheats.Iddqd : null;
            if (buff == null) return "skip: the game's data has no invulnerability cheat buff (BlueprintRoot.Cheats.Iddqd is empty)";
            bool off = w.Length > 2 && w[2] == "off";
            List<UnitEntityData> members;
            var deadSkipped = new List<string>();
            if (w[1] == "all")
            {
                // Run G (Windows): "put on 1 of 8; protected 7" - the eighth was a dead summon still in ControllableCharacters
                // (summon-lists: in-ctl,in-all,dead), which cannot carry a buff. A dead unit is named and left out, not counted as a failure.
                members = new List<UnitEntityData>();
                foreach (UnitEntityData u in RealControllable(game.Player))
                {
                    if (u == null) continue;
                    bool dead = false;
                    try { dead = u.Descriptor.State.IsDead; } catch (Exception) { }
                    if (dead && !off) deadSkipped.Add(u.CharacterName + " (" + u.UniqueId + ")"); else members.Add(u);
                }
            }
            else
            {
                UnitEntityData one = BotUnit(w[1]);
                if (one == null) return "fail: no party member '" + w[1] + "'";
                members = new List<UnitEntityData> { one };
            }
            int changed = 0;
            var problems = new List<string>();
            foreach (UnitEntityData member in members)
            {
                try
                {
                    Buff has = member.Descriptor.Buffs.GetBuff(buff);
                    if (off) { if (has != null) { has.Remove(); changed++; } }
                    else if (has == null) { member.Descriptor.Buffs.AddBuff(buff, member, (TimeSpan?)null); changed++; }
                }
                catch (Exception ex) { problems.Add(member.CharacterName + ": " + ex.GetType().Name + " " + ex.Message); }
            }
            // Checked afterwards, not assumed: who carries the buff now.
            var with = members.Where(m => { try { return m.Descriptor.Buffs.GetBuff(buff) != null; } catch (Exception) { return false; } }).Select(m => m.CharacterName).ToList();
            var without = members.Where(m => !with.Contains(m.CharacterName)).Select(m => m.CharacterName + " (" + m.UniqueId + (m.Descriptor.State.IsDead ? ", dead" : "") + ")").ToList();
            bool asWanted = problems.Count == 0 && (off ? with.Count == 0 : with.Count == members.Count);
            return (asWanted ? "ok: " : "fail: ") + buff.name + (off ? " taken from " : " put on ") + changed + " of " + members.Count + " party member(s); protected " + with.Count
                + (with.Count > 0 ? " (" + string.Join(", ", with.ToArray()) + ")" : "") + (problems.Count > 0 ? "; problems: " + string.Join("; ", problems.ToArray()) : "")
                + (!off && without.Count > 0 ? "; NOT protected: " + string.Join(", ", without.ToArray()) : "")
                + (deadSkipped.Count > 0 ? "; left out, dead but still in the controllable list: " + string.Join(", ", deadSkipped.ToArray()) : "");
        }

        string FieldtripNeed(string[] w)
        {
            if (w.Length < 2) return "fail: need <trip|enemy|talker|trap|controllable> [party member]";
            Game game = Game.Instance;
            string here = game.CurrentlyLoadedArea != null ? game.CurrentlyLoadedArea.name : "(no area)";
            if (w[1] == "trip")
            {
                if (_tripHomeArea == null || _tripArea == null) return "skip: not on a field trip (no goto-area got anywhere; the party is in " + here + ")";
                if (here != _tripArea) return "skip: not on a field trip (the party is in " + here + ", the trip was to " + _tripArea + ")";
                return "ok: on a field trip in " + here + " (home is " + _tripHomeArea + ")";
            }
            UnitEntityData unit = w.Length > 2 ? BotUnit(w[2]) : game.Player.MainCharacter.Value;
            if (unit == null) return "fail: no party member '" + (w.Length > 2 ? w[2] : "(main character)") + "'";
            var inv = CultureInfo.InvariantCulture;
            if (w[1] == "enemy")
            {
                UnitEntityData enemy = Nearest(unit, u => !u.Descriptor.State.IsDead && unit.IsEnemy(u), 120f);
                if (enemy == null) return "skip: no living enemy within 120 m of " + unit.CharacterName + " in " + here;
                int count = game.State.Units.Count(u => u != null && u.IsInGame && !u.Descriptor.State.IsDead && unit.IsEnemy(u) && (u.Position - unit.Position).magnitude <= 120f);
                return "ok: " + count + " living enemies within 120 m of " + unit.CharacterName + ", the nearest " + enemy.CharacterName + " at " + (enemy.Position - unit.Position).magnitude.ToString("0", inv) + " m";
            }
            if (w[1] == "talker")
            {
                // The same test as the bot's "talk": a living stranger, not an enemy, whose click starts a conversation.
                var party = new HashSet<UnitEntityData>(game.Player.ControllableCharacters);
                UnitEntityData someone = Nearest(unit, u =>
                {
                    if (u.Descriptor.State.IsDead || party.Contains(u) || unit.IsEnemy(u)) return false;
                    var part = u.Get<Kingmaker.UnitLogic.Parts.UnitPartInteractions>();
                    var click = part == null ? null : part.SelectClickInteraction(unit);
                    return click != null && click.GetType().Name.Contains("Dialog");
                }, 200f);
                if (someone == null) return "skip: nobody within 200 m of " + unit.CharacterName + " in " + here + " has a conversation to offer";
                return "ok: " + someone.CharacterName + " at " + (someone.Position - unit.Position).magnitude.ToString("0", inv) + " m has a conversation to offer";
            }
            if (w[1] == "trap")
            {
                var trap = BotNearestTrap(unit, null, false);
                if (trap == null) return "skip: no trap within 40 m of " + unit.CharacterName + " in " + here;
                return "ok: trap " + trap.name + " at " + (trap.transform.position - unit.Position).magnitude.ToString("0", inv) + " m";
            }
            if (w[1] == "controllable")
            {
                // Run 906b (ch7-curse-aura on the ch6-cursed-king fixture, CapitalSquare): [IL, 2.1.7b]
                // UnitEntityData.IsDirectlyControllable is true in a capital area (BlueprintArea.IsCapital) only for the main
                // character and its pets, so a joined player's order for any other member is the game AI's ("control lost")
                // and the host decides it: "C attack {mine}" was cancelled on the joined copy.
                bool capital = game.CurrentlyLoadedArea != null && game.CurrentlyLoadedArea.IsCapital;
                if (unit.IsDirectlyControllable) return "ok: " + unit.CharacterName + " takes orders here (" + here + ")";
                return "skip: " + unit.CharacterName + " takes no direct orders in " + here
                    + (capital ? " (a capital area: the game lets only the main character take orders there)" : " (not directly controllable now: a condition or a script holds it)");
            }
            return "fail: need does not know '" + w[1] + "' (trip, enemy, talker, trap, controllable)";
        }

        string FieldtripClear(string[] w, Session session)
        {
            if (session.Mode == SessionMode.Client) return "fail: only the host kills enemies (its rules decide)";
            Game game = Game.Instance;
            float within = 40f;
            if (w.Length > 1) float.TryParse(w[1], System.Globalization.NumberStyles.Float, CultureInfo.InvariantCulture, out within);
            UnitEntityData main = game.Player.MainCharacter.Value;
            if (main == null) return "fail: no main character";
            List<UnitEntityData> party = game.Player.ControllableCharacters.Where(u => u != null).ToList();
            var names = new List<string>();
            foreach (UnitEntityData enemy in game.State.Units.ToList())
            {
                if (enemy == null || !enemy.IsInGame || enemy.Descriptor.State.IsDead || party.Contains(enemy) || !main.IsEnemy(enemy)) continue;
                if (!enemy.IsInCombat && !party.Any(p => (p.Position - enemy.Position).magnitude <= within)) continue;
                GameHelper.KillUnit(enemy, main, false);   // the game's own kill (see kill-enemy): dies on the next tick
                BotWakeForDeath(enemy);   // full suite 2026-12-09: a unit out of sight fell asleep and never died
                names.Add(enemy.CharacterName);
            }
            return "ok: " + names.Count + " enemies marked to die" + (names.Count > 0 ? " (" + string.Join(", ", names.Take(12).ToArray()) + (names.Count > 12 ? ", ..." : "") + ")" : "")
                + "; the party is " + (game.Player.IsInCombat ? "in combat" : "not in combat") + (game.IsPaused ? " (game is paused: nothing happens until it is unpaused)" : "");
        }
#endif
    }
}

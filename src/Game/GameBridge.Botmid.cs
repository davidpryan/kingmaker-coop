using System;
#if !COOP_STUBS
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Root;
using Kingmaker.Designers.EventConditionActionSystem.Evaluators;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.PubSubSystem;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.View.MapObjects.SriptZones;
using UnityEngine;
using CultureInfo = System.Globalization.CultureInfo;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: bot actions for the middle-chapter risk scenarios of docs/risks/COVERAGE.md (held-switch,
    // boss-phase, boss-leaves, crowd-allies, random-pick-name, duel-lock, npc-brawl, proximity-buff, arena-teleport and
    // companions). Bot only; nothing here runs for players. Compiled (tools/build-mcs.sh) but NOT RUN in the game yet.
    //
    //   mid-hp <n|half>          host: the game's own RuleDealDamage on the unit last spawned, n hit points or half of what it
    //                            has left (a boss crossing a threshold); answers hit points left
    //   mid-heal <n|full>        host: the game's own RuleHealDamage(initiator, target, int) on the unit last spawned, n hit
    //                            points or all it lacks (chapter 5: Engelidis heals Irovetti after his first defeat and the
    //                            fight restarts); answers hit points left. The joined copy must take the host's hit points.
    //   mid-side <enemy|neutral|player>  host: the unit last spawned changes side mid-fight the way a script's SwitchFaction does
    //                            (UnitDescriptor.SwitchFactions, as faction-set does for a party member): chapter 5's bards
    //                            defecting at Littletown, Gaetane's wardens leaving. A joined copy follows the host's script,
    //                            not one of its own; switch "npccheck" reports a side that differs.
    //   mid-vanish [show]        host: the unit last spawned leaves the game as the HideUnit script action does (IsInGame
    //                            false); "show" puts it back. The joined copy must follow the host, not its own script.
    //   mid-state [all]          this copy: every living unit that is not in the party (hostile and friendly): count, then
    //                            "fp <hash>" over id, hit points, position to 0.5 m, side and buff count, then "fpi <hash>"
    //                            over id, hit points and side only (positions and transient buffs move between the two
    //                            copies' looks in a running fight: pause, then compare fpi; full suite 2026-12-09).
    //                            Compare with "expect-same fp" / "expect-same fpi"; "all" also lists each unit
    //   mid-arena <dx> <dz>      host: the whole party moved by that offset the way a script teleport inside the area does
    //   mid-pick-name <n>        this copy: the game's RandomPartyUnit evaluator n times ("a random party member blurts a
    //                            name"); answers "names A,B,..." (the joined copy must give the host's picks)
    //   mid-zones                this copy: the area's script zones (the stand-on plates and trigger zones) with how many
    //                            units each holds now
    //   mid-zone-go <member> [n] this copy: that member walks (a script move) to the middle of script zone n (default 0, as
    //                            listed by mid-zones) and stays there; n "active": the first zone that is active here
    //                            (an inactive zone never counts anyone; skip when there is none)
    //   mid-zone-in <n> <count>  this copy: ok when zone n ("active": as above) holds that many party units now
    //   mid-near <metres>        host: the unit last spawned and every party member's distance, checked against the gap
    //                            (proximity-buff: units at 3.0 m and 3.1 m from a host unit)
    //
    // Game members used (2.1.7b, from the member lists and this repository's other parts): ScriptZone.ContainsUnit /
    // .ContainsPosition / .m_Bounds, RandomPartyUnit.GetValue, UnitEntityData.IsInGame / HPLeft / Position /
    // Descriptor.Buffs, RuleDealDamage(initiator, target, DamageBundle), UnitMoveTo; RuleHealDamage(initiator, target, int) [IL
    // 2026-12-08], UnitEntityData.MaxHP, UnitDescriptor.SwitchFactions, SystemMechanics.FactionMobs / FactionNeutrals, PlayerFaction.
    public partial class GameBridge
    {
#if !COOP_STUBS
        string BotmidAction(string[] w, Session session)
        {
            if (w.Length == 0 || !w[0].StartsWith("mid-", StringComparison.Ordinal)) return null;
            if (!InGame) return "fail: not in a game";
            switch (w[0])
            {
                case "mid-hp": return BotmidHp(w, session);
                case "mid-vanish": return BotmidVanish(w, session);
                case "mid-heal": return BotmidHeal(w, session);
                case "mid-side": return BotmidSide(w, session);
                case "mid-state": return BotmidState(w);
                case "mid-arena": return BotmidArena(w, session);
                case "mid-pick-name": return BotmidPickName(w);
                case "mid-zones": return BotmidZones();
                case "mid-zone-go": return BotmidZoneGo(w);
                case "mid-zone-in": return BotmidZoneIn(w);
                case "mid-near": return BotmidNear(w);
            }
            return "fail: unknown mid- action '" + w[0] + "' (mid-hp, mid-heal, mid-side, mid-vanish, mid-state, mid-arena, mid-pick-name, mid-zones, mid-zone-go, mid-zone-in, mid-near)";
        }

        UnitEntityData BotmidLast()
        {
            if (_botspawnLastId == "") return null;
            UnitEntityData unit = FindUnit(_botspawnLastId);
            if (unit == null) unit = Game.Instance.State.Units.All.FirstOrDefault(IsBotmidLast);
            return unit;
        }

        bool IsBotmidLast(UnitEntityData u) { return u != null && u.UniqueId == _botspawnLastId; }

        static string BotmidNum(float v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }

        string BotmidHp(string[] w, Session session)
        {
            if (session == null || session.Mode == SessionMode.Client) return "fail: mid-hp is for the host (a joined copy deals no damage of its own)";
            UnitEntityData unit = BotmidLast();
            if (unit == null) return "skip: nothing was spawned on this copy (spawn enemy hp <n> first)";
            int amount;
            if (w.Length < 2 || w[1] == "half") amount = Math.Max(1, unit.HPLeft / 2);
            else if (!int.TryParse(w[1], out amount) || amount < 1 || amount > 100000) return "fail: mid-hp <n|half>";
            var description = new DamageDescription { TypeDescription = new DamageTypeDescription { Type = DamageType.Direct }, Dice = new DiceFormula(0, DiceType.Zero), Bonus = amount };
            Rulebook.Trigger(new RuleDealDamage(unit, unit, new DamageBundle(description.CreateDamage())));
            return "ok: " + amount + " damage to " + unit.CharacterName + "; hit points left " + unit.HPLeft;
        }

        string BotmidHeal(string[] w, Session session)
        {
            if (session == null || session.Mode == SessionMode.Client) return "fail: mid-heal is for the host (a joined copy heals nothing of its own)";
            UnitEntityData unit = BotmidLast();
            if (unit == null) return "skip: nothing was spawned on this copy (spawn enemy hp <n> first)";
            if (unit.Descriptor.State.IsDead) return "fail: " + unit.CharacterName + " is dead; a heal does not raise (the boss must be brought low, not killed)";
            int amount;
            if (w.Length < 2 || w[1] == "full") amount = Math.Max(0, unit.MaxHP - unit.HPLeft);
            else if (!int.TryParse(w[1], out amount) || amount < 1 || amount > 100000) return "fail: mid-heal <n|full>";
            if (amount == 0) return "ok: " + unit.CharacterName + " lacks nothing; hit points left " + unit.HPLeft;
            Rulebook.Trigger(new RuleHealDamage(unit, unit, amount));
            return "ok: " + amount + " healed on " + unit.CharacterName + "; hit points left " + unit.HPLeft + " of " + unit.MaxHP;
        }

        string BotmidSide(string[] w, Session session)
        {
            if (session == null || session.Mode == SessionMode.Client) return "fail: mid-side is for the host (the joined copy follows)";
            if (w.Length != 2 || (w[1] != "enemy" && w[1] != "neutral" && w[1] != "player")) return "fail: mid-side <enemy|neutral|player>";
            UnitEntityData unit = BotmidLast();
            if (unit == null) return "skip: nothing was spawned on this copy";
            BlueprintFaction f = w[1] == "enemy" ? BlueprintRoot.Instance.SystemMechanics.FactionMobs : w[1] == "neutral" ? BlueprintRoot.Instance.SystemMechanics.FactionNeutrals : BlueprintRoot.Instance.PlayerFaction;
            if (f == null) return "skip: the game names no " + w[1] + " faction";
            string was = unit.Descriptor.Faction == null ? "none" : unit.Descriptor.Faction.name;
            unit.Descriptor.SwitchFactions(f, true);
            UnitEntityData me = Game.Instance.Player.MainCharacter.Value;
            return "ok: " + unit.CharacterName + " faction " + was + " -> " + f.name + " (enemy of the party " + (me != null && me.IsEnemy(unit) ? "yes" : "no") + ")";
        }

        string BotmidVanish(string[] w, Session session)
        {
            if (session == null || session.Mode == SessionMode.Client) return "fail: mid-vanish is for the host (the joined copy follows)";
            UnitEntityData unit = BotmidLast();
            if (unit == null) return "skip: nothing was spawned on this copy";
            bool show = w.Length > 1 && w[1] == "show";
            unit.IsInGame = show;
            return "ok: " + unit.CharacterName + " is " + (show ? "back in the game" : "out of the game, as a HideUnit action leaves it");
        }

        string BotmidState(string[] w)
        {
            var party = new HashSet<UnitEntityData>(Game.Instance.Player.AllCharacters);
            List<UnitEntityData> units = Game.Instance.State.Units.Where(u => u != null && u.IsInGame && !party.Contains(u) && u.Descriptor != null && !u.Descriptor.State.IsDead).OrderBy(u => u.UniqueId, StringComparer.Ordinal).ToList();
            UnitEntityData me = Game.Instance.Player.MainCharacter.Value;
            long hash = 17, still = 17;
            var lines = new List<string>();
            int hostile = 0;
            foreach (UnitEntityData u in units)
            {
                int buffs = u.Descriptor.Buffs.Enumerable.Count();
                bool enemy = me != null && me.IsEnemy(u);
                if (enemy) hostile++;
                string side = u.Descriptor.Faction == null ? "none" : u.Descriptor.Faction.name;
                string line = u.UniqueId + " hp" + u.HPLeft + " @" + Math.Round(u.Position.x * 2) / 2 + "," + Math.Round(u.Position.z * 2) / 2 + " " + side + " b" + buffs;
                foreach (char c in line) hash = (hash * 31 + c) & 0x7fffffffL;
                foreach (char c in u.UniqueId + " hp" + u.HPLeft + " " + side) still = (still * 31 + c) & 0x7fffffffL;
                lines.Add(u.CharacterName + " " + line);
            }
            return "ok: n " + units.Count + " hostile " + hostile + " fp " + hash + " fpi " + still + (w.Length > 1 && w[1] == "all" ? " | " + string.Join("; ", lines.ToArray()) : "");
        }

        string BotmidArena(string[] w, Session session)
        {
            if (session == null || session.Mode == SessionMode.Client) return "fail: mid-arena is for the host";
            float dx, dz;
            if (w.Length != 3 || !float.TryParse(w[1], System.Globalization.NumberStyles.Float, CultureInfo.InvariantCulture, out dx) || !float.TryParse(w[2], System.Globalization.NumberStyles.Float, CultureInfo.InvariantCulture, out dz)) return "fail: mid-arena <dx> <dz>";
            int n = 0;
            foreach (UnitEntityData member in Game.Instance.Player.ControllableCharacters)
            {
                member.CombatState.PreventAttacksOfOpporunityNextFrame = true;
                member.Position = Kingmaker.View.ObstacleAnalyzer.GetDeepNavmeshPoint(member.Position + new Vector3(dx, 0, dz), 1.5f);
                n++;
            }
            return "ok: " + n + " party member(s) moved by " + BotmidNum(dx) + "," + BotmidNum(dz);
        }

        string BotmidPickName(string[] w)
        {
            int n = 1;
            if (w.Length > 1 && (!int.TryParse(w[1], out n) || n < 1 || n > 50)) return "fail: mid-pick-name [n 1-50]";
            var pick = ScriptableObject.CreateInstance<RandomPartyUnit>();
            pick.name = "coopbot-name";
            // 2.1.7b IL: GetValue runs Enumerable.Contains(ForbiddenBlueprints, ...), which throws "Value cannot be null" on a
            // null array; a serialized evaluator always has one, a fresh instance does not (full suite 2026-12-09).
            pick.ForbiddenBlueprints = new Kingmaker.Blueprints.BlueprintUnit[0];
            var names = new List<string>();
            for (int i = 0; i < n; i++)
            {
                UnitEntityData u = pick.GetValue();
                names.Add(u == null ? "none" : u.CharacterName);
            }
            return "ok: names " + string.Join(",", names.ToArray());
        }

        List<ScriptZone> BotmidZoneList()
        {
            return BotmidLib.Zones();
        }

        // In a nested class: its lambdas over ScriptZone must not become delegate caches of GameBridge itself (tools/coretypes).
        static class BotmidLib
        {
            internal static List<ScriptZone> Zones()
            {
                return UnityEngine.Object.FindObjectsOfType<ScriptZone>().OrderBy(z => z.name, StringComparer.Ordinal).ThenBy(z => z.transform.position.x).ToList();
            }
        }

        string BotmidZones()
        {
            List<ScriptZone> zones = BotmidZoneList();
            if (zones.Count == 0) return "skip: this area has no script zone";
            var party = Game.Instance.Player.ControllableCharacters.ToList();
            var parts = new List<string>();
            for (int i = 0; i < zones.Count && i < 30; i++)
            {
                ScriptZone z = zones[i];
                int inside = 0;
                foreach (UnitEntityData u in party) if (z.ContainsUnit(u)) inside++;
                parts.Add(i + ":" + z.name + (z.IsActive ? "" : " inactive") + " in " + inside + " at " + BotmidNum(z.transform.position.x) + "," + BotmidNum(z.transform.position.z));
            }
            return "ok: " + zones.Count + " zone(s): " + string.Join("; ", parts.ToArray());
        }

        /// <summary>A zone number, or "active": the first zone that is active here (-2 when there is none).</summary>
        static bool BotmidZoneIndex(string arg, List<ScriptZone> zones, out int n)
        {
            n = -1;
            if (arg == "active")
            {
                // A loop, not FindIndex with a lambda: a cached lambda would put ScriptZone on GameBridge (coretypes).
                n = -2;
                for (int i = 0; i < zones.Count; i++) if (zones[i] != null && zones[i].IsActive) { n = i; break; }
                return true;
            }
            return int.TryParse(arg, out n);
        }

        string BotmidZoneGo(string[] w)
        {
            int n = 0;
            List<ScriptZone> zones = BotmidZoneList();
            if (w.Length < 2 || (w.Length > 2 && !BotmidZoneIndex(w[2], zones, out n))) return "fail: mid-zone-go <member> [zone n|active]";
            if (zones.Count == 0) return "skip: this area has no script zone";
            if (n == -2) return "skip: no script zone here is active";
            if (n < 0 || n >= zones.Count) return "fail: zone " + n + " of " + zones.Count;
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            Vector3 target = zones[n].transform.position;
            unit.Commands.Run(new Kingmaker.UnitLogic.Commands.UnitMoveTo(target, 0.3f));
            return "ok: " + unit.CharacterName + " walks to zone " + n + " (" + zones[n].name + ") at " + BotmidNum(target.x) + "," + BotmidNum(target.z);
        }

        string BotmidZoneIn(string[] w)
        {
            int n, want;
            List<ScriptZone> zones = BotmidZoneList();
            if (w.Length != 3 || !BotmidZoneIndex(w[1], zones, out n) || !int.TryParse(w[2], out want)) return "fail: mid-zone-in <zone n|active> <count>";
            if (n == -2) return "skip: no script zone here is active";
            if (n < 0 || n >= zones.Count) return "skip: no zone " + n + " here (" + zones.Count + " zones)";
            int inside = 0;
            foreach (UnitEntityData u in Game.Instance.Player.ControllableCharacters) if (zones[n].ContainsUnit(u)) inside++;
            return (inside == want ? "ok: " : "fail: wanted " + want + ", ") + inside + " party unit(s) in zone " + n + " (" + zones[n].name + ") on this copy";
        }

        string BotmidNear(string[] w)
        {
            UnitEntityData unit = BotmidLast();
            if (unit == null) return "skip: nothing was spawned on this copy";
            var parts = new List<string>();
            foreach (UnitEntityData m in Game.Instance.Player.ControllableCharacters) parts.Add(m.CharacterName + " " + BotmidNum((m.Position - unit.Position).magnitude) + " m");
            return "ok: " + unit.CharacterName + " is " + string.Join(", ", parts.ToArray()) + "; buffs on it " + unit.Descriptor.Buffs.Enumerable.Count();
        }
#else
        string BotmidAction(string[] w, Session session) { return null; }
#endif
    }
}

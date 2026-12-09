#if !COOP_STUBS
using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.GameModes;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using KingmakerCoop.Net;
using UnityEngine;
using CultureInfo = System.Globalization.CultureInfo;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botcrowd" part, a crowd stress test for the test copies. Test bot only; nothing here
    // runs for players or installs a hook; the only reflection is crowd-count's walk over an ability's blueprint (BotcrowdBuffsOf). Rules (positions, wave timer, words, the report)
    // in src/Crowd.cs, game-free, with tests/CrowdTest.cs. Scenarios: crowd-40, crowd-100 (with waves), crowd-aoe.
    //
    // Bot actions:
    //   crowd-spawn <n> [bp <blueprint|guid|enemy>] [rings|cluster] [near <member>] [dist <m>] [gap <m>] [hp <n>]
    //               [enemy|neutral|asis]                                                                     (host)
    //       n units (1-200) of one blueprint (default the game's test enemy, as "spawn enemy") in rings around the
    //       member (first ring at dist, rings gap apart), or packed in a cluster dist metres ahead of the member (for an
    //       area spell). Each unit is made by the spawn part's own call (BotspawnMake) and announced with the spawn
    //       part's game message "botspawn", so a client whose bot runs makes it under the host's id as for "spawn";
    //       the last one is watched (spawn-check). The first crowd-spawn of a scenario also marks the report's start.
    //   crowd-waves <waves> <size> every <s> [the words of crowd-spawn]                                         (host)
    //       reinforcement waves: <size> units each, the first after <s> seconds, then one every <s> seconds, each wave
    //       in a ring 3 m farther out than the one before. The timer is checked whenever a crowd-* action runs, so a
    //       scenario polls with `retry <seconds> H crowd-wave-tick`.
    //   crowd-wave-tick    brings a wave that is due; ok once all are out, else fail with how many are left (for retry)
    //   crowd-count [at-least <n>] [hurt-at-least <n>] [from <ability guid|name>]                         (either copy)
    //       living, hurt and dead units hostile to the party in this area on this copy ("living N hurt N dead N", for
    //       a script's expect-same); from: how many living ones carry a buff that came from that ability (a lingering
    //       area spell; "with-buff N"); at-least: fail below n living; hurt-at-least: fail below n hurt or dead.
    //   crowd-mark         starts the report's window now (the counters below are read as they stand)
    //   crowd-report [strict]
    //       what changed since crowd-mark on this copy (src/Crowd.cs Report): snapshot bytes/s per player (host) or
    //       received (client), the newest and largest snapshot and its bytes per unit against Crowd.BytesPerUnitBudget,
    //       the frame-cost meter's frames/avg/over 4 and 16 ms/worst and the snapshot build (host) or apply (client)
    //       cost, state checks and differences, catch-ups, save repairs (in place, story saves, saves loaded,
    //       one-sided saves). Also logged. strict: fails on a snapshot over budget per unit or over the wire limit.
    //   crowd-stop         ends the waves (the units stay; clear-enemies removes them)
    //
    // Game members used (2.1.7b; every one is already used by the spawn and botcombat parts, see there): Game.State.Units,
    // UnitEntityData.IsInGame/IsPlayersEnemy/Damage/Descriptor.State.IsDead/Position/OrientationDirection/UniqueId,
    // UnitDescriptor.Buffs.Enumerable, Buff.Context.SourceAbility, ObstacleAnalyzer.GetDeepNavmeshPoint(Vector3, float),
    // LoadingProcess.Instance.IsLoadingInProcess, Game.CurrentMode. Nothing here has run in the game.
    public partial class GameBridge
    {
#if !COOP_STUBS
        Crowd.Sample _crowdMark;
        readonly Crowd.Waves _crowdWaves = new Crowd.Waves();
        Crowd.Options _crowdWaveOptions;
        int _crowdMade;

        /// <summary>Bot actions of this part; null when the words are not one of them.</summary>
        string BotcrowdAction(string[] w, Session session)
        {
            if (w.Length == 0 || !w[0].StartsWith("crowd-", StringComparison.Ordinal)) return null;
            if (w[0] == "crowd-mark") { _crowdMark = Crowd.Sample.Take(session, Time.realtimeSinceStartup); return "ok: crowd report window starts now"; }
            if (w[0] == "crowd-report") return BotcrowdReport(w, session);
            if (w[0] == "crowd-stop") { string was = _crowdWaves.Describe(Time.realtimeSinceStartup); _crowdWaves.Stop(); return "ok: waves stopped (" + was + ")"; }
            if (!InGame) return "fail: not in a game";
            string waveNote = BotcrowdTick(session);
            if (w[0] == "crowd-spawn") return BotcrowdSpawn(w, session) + waveNote;
            if (w[0] == "crowd-waves") return BotcrowdWaves(w, session) + waveNote;
            if (w[0] == "crowd-wave-tick")
            {
                if (_crowdWaves.Total == 0) return "fail: no waves were started (crowd-waves first)";
                float now = Time.realtimeSinceStartup;
                return (_crowdWaves.Active ? "fail: " : "ok: ") + _crowdWaves.Describe(now) + waveNote;
            }
            if (w[0] == "crowd-count") return BotcrowdCount(w) + waveNote;
            return "fail: unknown crowd action '" + w[0] + "' (crowd-spawn, crowd-waves, crowd-wave-tick, crowd-count, crowd-mark, crowd-report, crowd-stop)";
        }

        /// <summary>Brings a wave that is due (host); "" when none, else "; wave k: ..." for the answer.</summary>
        string BotcrowdTick(Session session)
        {
            if (!_crowdWaves.Active || _crowdWaveOptions == null || session.Mode == SessionMode.Client) return "";
            float now = Time.realtimeSinceStartup;
            if (!_crowdWaves.Due(now)) return "";
            Crowd.Options o = _crowdWaveOptions;
            var wave = new Crowd.Options { Blueprint = o.Blueprint, Near = o.Near, Side = o.Side, Cluster = o.Cluster, Gap = o.Gap, Hp = o.Hp, Dist = Math.Min(40f, o.Dist + 3f * _crowdWaves.Out) };
            string answer = BotcrowdMake(_crowdWaves.Size, wave, session);
            Log("Co-op: test bot: crowd wave " + _crowdWaves.Out + " of " + _crowdWaves.Total + ": " + answer);
            return "; wave " + _crowdWaves.Out + " of " + _crowdWaves.Total + ": " + answer;
        }

        string BotcrowdSpawn(string[] w, Session session)
        {
            const string usage = "fail: crowd-spawn <n 1-200> [bp <blueprint|guid|enemy>] [rings|cluster] [near <member>] [dist <m>] [gap <m>] [hp <n>] [enemy|neutral|asis|friend]";
            int n = w.Length > 1 ? Crowd.Count(w[1]) : -1;
            if (n < 0) return usage;
            var o = new Crowd.Options();
            string bad = Crowd.Parse(w, 2, o);
            if (bad != null) return bad;
            return BotcrowdMake(n, o, session);
        }

        string BotcrowdWaves(string[] w, Session session)
        {
            const string usage = "fail: crowd-waves <waves 1-20> <size 1-200> every <seconds 5-300> [the words of crowd-spawn]";
            int waves, size = w.Length > 2 ? Crowd.Count(w[2]) : -1;
            float every;
            if (w.Length < 5 || !int.TryParse(w[1], out waves) || waves < 1 || waves > 20 || size < 0 || w[3] != "every"
                || !float.TryParse(w[4], System.Globalization.NumberStyles.Float, CultureInfo.InvariantCulture, out every) || every < 5 || every > 300) return usage;
            if (session.Mode == SessionMode.Client) return "fail: only the host spawns (clients make the host's units under its ids)";
            var o = new Crowd.Options();
            string bad = Crowd.Parse(w, 5, o);
            if (bad != null) return bad;
            string why;
            if (BotspawnLib.Blueprint(o.Blueprint, out why) == null) return why;
            if (BotUnit(o.Near) == null) return "fail: no party member '" + o.Near + "'";
            if (_crowdMark == null) _crowdMark = Crowd.Sample.Take(session, Time.realtimeSinceStartup);
            _crowdWaveOptions = o;
            _crowdWaves.Start(Time.realtimeSinceStartup, waves, size, every);
            return "ok: " + waves + " wave(s) of " + size + " every " + every.ToString("0", CultureInfo.InvariantCulture) + " s: " + o.Describe();
        }

        /// <summary>Makes n units on the host where Crowd.Ring/Cluster puts them and tells the clients, as "spawn" does for one.</summary>
        string BotcrowdMake(int n, Crowd.Options o, Session session)
        {
            if (session.Mode == SessionMode.Client) return "fail: only the host spawns (clients make the host's units under its ids)";
            Game game = Game.Instance;
            if (LoadingProcess.Instance.IsLoadingInProcess) return "fail: still loading";
            if (game.CurrentMode != GameModeType.Default && game.CurrentMode != GameModeType.Pause) return "fail: cannot spawn in mode " + game.CurrentMode;
            UnitEntityData member = BotUnit(o.Near);
            if (member == null) return "fail: no party member '" + o.Near + "'";
            string why;
            BlueprintUnit bp = BotspawnLib.Blueprint(o.Blueprint, out why);
            if (bp == null) return why;
            string side = o.SideOrDefault;
            if (_crowdMark == null) _crowdMark = Crowd.Sample.Take(session, Time.realtimeSinceStartup);

            Vector3 facing = member.OrientationDirection; facing.y = 0;
            if (facing.sqrMagnitude < 0.01f) facing = Vector3.forward;
            facing.Normalize();
            Vector3 centre = o.Cluster ? member.Position + facing * o.Dist : member.Position;
            List<float[]> offsets = o.Cluster ? Crowd.Cluster(n, o.Gap) : Crowd.Ring(n, o.Dist, o.Gap);

            var inv = CultureInfo.InvariantCulture;
            int made = 0, failed = 0;
            string firstError = null;
            UnitEntityData last = null;
            float started = Time.realtimeSinceStartup;
            foreach (float[] off in offsets)
            {
                Vector3 pos = Kingmaker.View.ObstacleAnalyzer.GetDeepNavmeshPoint(centre + new Vector3(off[0], 0, off[1]), 1.5f);
                UnitEntityData unit = null;
                try { unit = BotspawnMake(bp, pos, side); }
                catch (Exception ex) { if (firstError == null) firstError = ex.Message; }
                if (unit == null) { failed++; continue; }
                if (o.Hp > 0 && unit.MaxHP > o.Hp) unit.Damage = unit.MaxHP - o.Hp;
                made++; _crowdMade++; last = unit;
                BotcleanupSpawned(unit);   // #427: "cleanup" kills it if still alive
                if (session.Mode == SessionMode.Host)
                {
                    var spawned = new Dictionary<string, string>
                    {
                        { "id", unit.UniqueId }, { "bp", bp.AssetGuid }, { "side", side }, { "area", AreaId },
                        { "x", pos.x.ToString("R", inv) }, { "y", pos.y.ToString("R", inv) }, { "z", pos.z.ToString("R", inv) }
                    };
                    Session.SendGame("botspawn", spawned);
                    RejoinunitsNote(unit, "botspawn", spawned);   // switch "rejoinunits"
                }
            }
            float took = Time.realtimeSinceStartup - started;
            if (last != null) { _botspawnPrevId = _botspawnLastId; _botspawnLastId = last.UniqueId; _botspawnMade++; BotspawnWatch(last, last.UniqueId); }
            string text = made + " of " + n + " " + bp.name + " (" + bp.AssetGuid + ") as a " + o.Describe() + ", within "
                + Crowd.Extent(offsets).ToString("0.0", inv) + " m of " + (o.Cluster ? "a point " + o.Dist.ToString("0.#", inv) + " m ahead of " : "") + member.CharacterName
                + "; " + (took * 1000).ToString("0", inv) + " ms; " + _crowdMade + " made by crowd actions in all"
                + (session.Mode == SessionMode.Host ? "; clients were told" : "")
                + (failed > 0 ? "; " + failed + " not made" + (firstError != null ? " (" + firstError + ")" : "") : "")
                + (last != null && ConfirmWaitingToEnter(last) ? (ConfirmPaused ? " (NOT in the area yet: the game is paused; they enter when unpaused)" : " (the game adds them on its next unpaused tick)") : "");
            Log("Co-op: test bot: crowd: " + text);
            return (made == 0 ? "fail: " : "ok: ") + text;
        }

        string BotcrowdCount(string[] w)
        {
            const string usage = "fail: crowd-count [at-least <n>] [at-most <n>] [hurt-at-least <n>] [from <ability guid|name>]";
            int atLeast = -1, atMost = -1, hurtAtLeast = -1;
            BlueprintAbility from = null;
            for (int i = 1; i < w.Length; i++)
            {
                bool more = i + 1 < w.Length;
                if (w[i] == "at-least" && more && int.TryParse(w[i + 1], out atLeast) && atLeast >= 0) i++;
                else if (w[i] == "at-most" && more && int.TryParse(w[i + 1], out atMost) && atMost >= 0) i++;   // run A: a scenario starts with no enemy left
                else if (w[i] == "hurt-at-least" && more && int.TryParse(w[i + 1], out hurtAtLeast) && hurtAtLeast >= 0) i++;
                else if (w[i] == "from" && more)
                {
                    string why;
                    from = BotgiveLib.Spell(w[++i], out why);
                    if (from == null) return why;
                }
                else return usage;
            }
            int living = 0, hurt = 0, dead = 0, marked = 0;
            foreach (UnitEntityData u in Game.Instance.State.Units)
            {
                if (u == null || !u.IsInGame || !u.IsPlayersEnemy) continue;
                if (u.Descriptor.State.IsDead) { dead++; continue; }
                living++;
                if (u.Damage > 0) hurt++;
                if (from != null && BotcrowdHasBuffFrom(u, from, BotcrowdBuffsOf(from))) marked++;
            }
            // "living N hurt N dead N with-buff N": words a script's "expect-same living 1" / "expect-same with-buff 1" compare
            string text = "living " + living + " hurt " + hurt + " dead " + dead + (from != null ? " with-buff " + marked + " (from " + from.name + "; buffs " + BotcrowdBuffNames(from) + ")" : "")
                + " hostile unit(s) in this area on the " + (Session != null ? Session.Mode.ToString().ToLowerInvariant() : "offline") + " copy";
            if (atLeast >= 0 && living < atLeast) return "fail: wanted at least " + atLeast + " living; " + text;
            if (atMost >= 0 && living > atMost) return "fail: wanted at most " + atMost + " living; " + text;
            if (hurtAtLeast >= 0 && hurt + dead < hurtAtLeast) return "fail: wanted at least " + hurtAtLeast + " hurt or dead; " + text;
            return "ok: " + text;
        }

        /// <summary>
        /// A buff the ability put on the unit: its context names the ability, or (PC soak, 2026-12-08) its blueprint is one
        /// the ability applies. A buff a joined copy got from the host's corrections (GameBridge.Buffparams.cs) has a new
        /// context without a source ability, so "with-buff" said 0 on a joined copy that had the buffs.
        /// </summary>
        static bool BotcrowdHasBuffFrom(UnitEntityData u, BlueprintAbility from, HashSet<BlueprintBuff> applied)
        {
            foreach (Buff buff in u.Descriptor.Buffs.Enumerable)
            {
                if (buff == null) continue;
                if (buff.Context != null && buff.Context.SourceAbility == from) return true;
                if (applied != null && buff.Blueprint != null && applied.Contains(buff.Blueprint)) return true;
            }
            return false;
        }

        /// <summary>The cache in a nested class: a field of GameBridge itself may not name BlueprintAbility (tools/coretypes).</summary>
        static class CrowdApplied { public static readonly Dictionary<BlueprintAbility, HashSet<BlueprintBuff>> Map = new Dictionary<BlueprintAbility, HashSet<BlueprintBuff>>(); }

        /// <summary>
        /// The buffs an ability applies, read from its blueprint: every BlueprintBuff referenced from its components and
        /// their actions, also through an area effect it spawns (whose components and actions are read too), never
        /// through another kind of blueprint. Test bot only (crowd-count from); reflection over fields, cached per ability.
        /// </summary>
        static HashSet<BlueprintBuff> BotcrowdBuffsOf(BlueprintAbility ability)
        {
            HashSet<BlueprintBuff> set;
            if (ability == null) return null;
            if (CrowdApplied.Map.TryGetValue(ability, out set)) return set;
            set = new HashSet<BlueprintBuff>();
            var seen = new HashSet<object>();
            try { BotcrowdWalk(ability.ComponentsArray, set, seen, 0); } catch (Exception) { }
            CrowdApplied.Map[ability] = set;
            return set;
        }

        static void BotcrowdWalk(object o, HashSet<BlueprintBuff> found, HashSet<object> seen, int depth)
        {
            if (o == null || depth > 14 || seen.Count > 5000) return;
            Type t = o.GetType();
            if (t.IsPrimitive || o is string || t.IsEnum) return;
            if (o is UnityEngine.Object && (UnityEngine.Object)o == null) return;
            if (!t.IsValueType && !seen.Add(o)) return;
            var buff = o as BlueprintBuff;
            if (buff != null) { found.Add(buff); return; }
            var area = o as BlueprintAbilityAreaEffect;
            if (area != null) { BotcrowdWalk(area.ComponentsArray, found, seen, depth + 1); return; }
            if (o is BlueprintScriptableObject) return;   // other blueprints (the caster's, a unit's): not followed
            var list = o as System.Collections.IEnumerable;
            if (list != null) { foreach (object e in list) BotcrowdWalk(e, found, seen, depth + 1); return; }
            string ns = t.Namespace ?? "";
            if (!ns.StartsWith("Kingmaker", StringComparison.Ordinal)) return;
            for (Type k = t; k != null && k != typeof(object) && k != typeof(UnityEngine.Object); k = k.BaseType)
                foreach (System.Reflection.FieldInfo f in k.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
                {
                    Type ft = f.FieldType;
                    if (ft.IsPrimitive || ft == typeof(string) || ft.IsEnum) continue;
                    object v;
                    try { v = f.GetValue(o); } catch (Exception) { continue; }
                    BotcrowdWalk(v, found, seen, depth + 1);
                }
        }

        static string BotcrowdBuffNames(BlueprintAbility ability)
        {
            HashSet<BlueprintBuff> set = BotcrowdBuffsOf(ability);
            if (set == null || set.Count == 0) return "none found";
            return string.Join(",", set.Select(b => b.name).OrderBy(n => n, StringComparer.Ordinal).Take(6).ToArray()) + (set.Count > 6 ? ",+" + (set.Count - 6) : "");
        }

        string BotcrowdReport(string[] w, Session session)
        {
            bool strict = w.Length > 1 && w[1] == "strict";
            if (w.Length > 2 || (w.Length == 2 && !strict)) return "fail: crowd-report [strict]";
            float now = Time.realtimeSinceStartup;
            if (_crowdMark == null) return "fail: no crowd report window (crowd-mark or crowd-spawn first)";
            Crowd.Sample here = Crowd.Sample.Take(session, now);
            int units = 0;
            if (InGame) foreach (UnitEntityData u in Game.Instance.State.Units) if (u != null && u.IsInGame) units++;
            string line = Crowd.Report(_crowdMark, here, units) + "; waves: " + _crowdWaves.Describe(now);
            Log("Co-op: test bot: " + line);
            string verdict = strict ? Crowd.Verdict(here) : null;
            return verdict != null ? verdict + "; " + line : "ok: " + line;
        }
#else
        string BotcrowdAction(string[] w, Session session) { return null; }
#endif
    }
}

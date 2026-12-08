using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.View.MapObjects.SriptZones;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botambush" part (docs/risks/COVERAGE.md item 16, "Trigger zones, provoked spawns and
    // ambush waves"). Test bot only, READ-ONLY. Written 2026-12-08 in a cloud container; NEVER RUN IN THE GAME.
    //
    //   ambush-state [mark]   THIS copy: one line of single words for `expect-same`:
    //        "ok: zones <n> active <n> once <n> occupied <name:inside,...> units <living hostile> inzone <n> new <n> newnames <a,b>"
    //        - zones: script zones of the loaded area (src/Game/GameBridge.Zonesync.cs's ZonesHere), active, once-only;
    //          occupied: zones with a unit inside (the game's own inside set, name:count);
    //        - units: living hostile units in the game; inzone: how many of them stand inside some zone's bounds
    //          (ScriptZone.ContainsPosition); new / newnames: units outside the party (hostile or not) present now that were not at the last
    //          `ambush-state mark`, by blueprint name sorted, so a wave a zone spawned shows up and both copies can be
    //          compared (host-made units arrive on the joined copy under the host's ids).
    //        `needzones [namepart]` (alone, then the same line) answers "skip: zones 0 in that area" when the area has no script
    //          zone, or "skip: no zone named like <namepart> in that area" when none has the part in its name (case-blind);
    //          otherwise it prints the line, so a scenario can leave a step that tests no real zone as an honest skip.
    //        `mark` (alone) keeps the present units' ids as the baseline and says so.
    //
    // Game members used: ScriptZone.IsActive/OnceOnly/ContainsPosition/Blueprint, Game.State.MapObjects (through
    // ZonesHere), Game.State.Units, UnitEntityData.IsInGame/IsPlayersEnemy/Position/UniqueId/Blueprint.name,
    // Descriptor.State.IsDead. GUESSED: that a zone's spawns are ordinary hostile units that appear while the party
    // stands in or near the zone (their spawn action is not read here).
    public partial class GameBridge
    {
#if !COOP_STUBS
        HashSet<string> _ambushMark;

        string BotAmbushAction(string[] w)
        {
            if (w.Length == 0 || w[0] != "ambush-state") return null;
            try
            {
                if (!InGame) return "skip: not in a game";
                var present = new Dictionary<string, string>(StringComparer.Ordinal);   // id -> blueprint name, living hostile units
                var living = new Dictionary<string, string>(StringComparer.Ordinal);    // id -> blueprint name, every living unit outside the player's faction
                var positions = new List<UnityEngine.Vector3>();
                foreach (UnitEntityData u in Game.Instance.State.Units)
                {
                    if (u == null || !u.IsInGame || u.IsPlayerFaction || u.Descriptor.State.IsDead) continue;
                    string bpName = u.Blueprint != null ? u.Blueprint.name.Replace(' ', '_') : "?";
                    living[u.UniqueId] = bpName;
                    if (!u.IsPlayersEnemy) continue;
                    present[u.UniqueId] = bpName;
                    positions.Add(u.Position);
                }
                if (w.Length > 1 && w[1] == "mark")
                {
                    _ambushMark = new HashSet<string>(living.Keys, StringComparer.Ordinal);
                    return "ok: ambush baseline kept: " + present.Count + " hostile unit(s) now";
                }
                bool needZones = w.Length > 1 && w[1] == "needzones";
                string namePart = needZones && w.Length > 2 ? w[2] : null;
                bool named = namePart == null;
                int zones = 0, active = 0, once = 0, inzone = 0;
                var occupied = new List<string>();
                foreach (ScriptZone z in ZonesHere().Values)
                {
                    zones++;
                    if (namePart != null && (z.Blueprint != null ? z.Blueprint.name : z.name).IndexOf(namePart, StringComparison.OrdinalIgnoreCase) >= 0) named = true;
                    if (z.IsActive) active++;
                    if (z.OnceOnly) once++;
                    HashSet<UnitEntityData> s = ZoneInsideSet(z);
                    if (s != null && s.Count > 0) occupied.Add((z.Blueprint != null ? z.Blueprint.name : z.name).Replace(' ', '_') + ":" + s.Count);
                    foreach (UnityEngine.Vector3 p in positions) if (z.ContainsPosition(p)) inzone++;
                }
                if (needZones && zones == 0) return "skip: zones 0 in that area";
                if (needZones && !named) return "skip: no zone named like " + namePart + " in that area (" + zones + " zones)";
                occupied.Sort(StringComparer.Ordinal);
                var added = new List<string>();
                // Audit 2026-12-08: "new" counts every unit outside the party that came since the mark, hostile or not:
                // the scenario's stand-in wave is spawned neutral (no fight), and counting hostile units only left it 0 = 0.
                foreach (var kv in living) if (_ambushMark != null && !_ambushMark.Contains(kv.Key)) added.Add(kv.Value);
                added.Sort(StringComparer.Ordinal);
                return "ok: zones " + zones + " active " + active + " once " + once + " occupied " + (occupied.Count == 0 ? "none" : string.Join(",", occupied.Take(20).ToArray()))
                    + " units " + present.Count + " inzone " + inzone + " new " + (_ambushMark == null ? "nomark" : added.Count.ToString(CultureInfo.InvariantCulture))
                    + " newnames " + (added.Count == 0 ? "none" : string.Join(",", added.Take(30).ToArray()));
            }
            catch (Exception ex)
            {
                Log("Co-op: test bot: ambush-state threw " + ex);
                return "fail: ambush-state threw " + ex.GetType().Name + ": " + ex.Message;
            }
        }
#else
        string BotAmbushAction(string[] w) { return null; }
#endif
    }
}

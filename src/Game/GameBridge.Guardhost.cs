using System;
using System.Collections.Generic;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Parts;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "guardhost" part (scene scan row 4, switch "guardhost", joined copy skips; host names).
    // The rule is game-free in src/Guardhost.cs. Checked in the 2.1.7b IL (nothing here has run in the game):
    // - UnitGuardSettings.OnSpawn(unit): unit.Ensure<UnitPartGuard>().Init(Range, OnDetect).
    // - protected override void UnitGuardController.TickOnUnit(UnitEntityData unit): returns unless the unit has a
    //   UnitPartGuard; for each unit of Game.State.Units that IsPlayerFaction, within Range and seen by the guard's group
    //   (Memory.ContainsVisible): if not in the part's public HashSet<UnitEntityData> DetectedUnits, add it and run
    //   OnDetect.Actions under the guard's HoldingState and an InteractingUnitData of that unit; units no longer seen
    //   are removed from the set.
    // Joined copy, switch on, host deciding: the prefix returns false for a guard (any other unit costs one Get).
    // Host with someone joined: the prefix notes the set's size, the postfix sends OnDetect's action types on the
    // host-lists channel when it grew (GameBridge.Hostlist.cs; a joined copy asks for the host's save for a summon or a
    // cutscene; a conversation and a fight already follow the host).
    public partial class GameBridge
    {
        int _guardSkipped, _guardDetected;
        string _guardLast = "none";

        static bool GuardhostOn { get { return FeatureSwitches.On(FeatureSwitches.GuardHost); } }

#if !COOP_STUBS
        /// <summary>Host: the guard set's size before the tick (one tick at a time, main thread); -1 when not watched.</summary>
        static int _guardBefore = -1;

        /// <summary>Hook, prefix on UnitGuardController.TickOnUnit: false on a joined copy for a guard.</summary>
        public static bool GuardhostBefore(UnitEntityData unit)
        {
            _guardBefore = -1;
            if (unit == null || !GuardhostOn) return true;
            UnitPartGuard guard = unit.Get<UnitPartGuard>();
            if (guard == null) return true;
            GameBridge bridge = Main.Bridge;
            if (bridge == null || bridge.Session == null) return true;
            if (Guardhost.SkipHere(Main.HostDecidesOutcomes, true))
            {
                bridge._guardSkipped++;
                bridge.Once("guardhost-skip|" + unit.UniqueId, "Co-op: guard '" + unit.CharacterName + "' spots the party on the host only; not here");
                return false;
            }
            if (bridge.Session.Mode == SessionMode.Host && bridge.Session.PlayerCount > 1 && guard.DetectedUnits != null) _guardBefore = guard.DetectedUnits.Count;
            return true;
        }

        /// <summary>Hook, postfix on UnitGuardController.TickOnUnit (host).</summary>
        public static void GuardhostAfter(UnitEntityData unit)
        {
            int before = _guardBefore;
            _guardBefore = -1;
            if (before < 0 || unit == null) return;
            UnitPartGuard guard = unit.Get<UnitPartGuard>();
            GameBridge bridge = Main.Bridge;
            if (guard == null || guard.DetectedUnits == null || bridge == null || !Guardhost.Detected(before, guard.DetectedUnits.Count)) return;
            string who = null;
            foreach (UnitEntityData u in guard.DetectedUnits) { if (u != null) who = u.CharacterName; }
            bridge._guardDetected++;
            bridge._guardLast = unit.CharacterName + " detected " + who;
            var types = new HashSet<string>();
            if (guard.OnDetect != null) HostlistTypes(guard.OnDetect.Actions, types, 0);
            if (types.Count == 0) return;
            bridge.Session.SendGame("local.hostlist", Hostlist.Encode(bridge.HostId(unit) ?? unit.UniqueId, Guardhost.What(unit.CharacterName, who), types));
            if (bridge._guardDetected <= 20) bridge.Log("Co-op: guard '" + unit.CharacterName + "' detected " + who + " on the host and ran " + string.Join(", ", Hostlist.Clean(types).ToArray()) + "; told the others");
        }

        /// <summary>Test bot: "guard-state" (this copy's guards: range, how many they detected, and the part's counters);
        /// "guard-near &lt;metres&gt;" host: the party that far from the nearest guard (default 25: outside most ranges).</summary>
        string GuardhostBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "guard-state" && w[0] != "guard-near")) return null;
            if (!InGame) return "fail: not in a game";
            Game game = Game.Instance;
            UnitEntityData main = game.Player.MainCharacter.Value;
            UnitEntityData nearest = null; float best = float.MaxValue;
            int guards = 0, detected = 0;
            foreach (UnitEntityData u in game.State.Units)
            {
                UnitPartGuard g = u != null && u.IsInGame ? u.Get<UnitPartGuard>() : null;
                if (g == null) continue;
                guards++;
                if (g.DetectedUnits != null) detected += g.DetectedUnits.Count;
                float d = UnityEngine.Vector3.Distance(u.Position, main.Position);
                if (d < best) { best = d; nearest = u; }
            }
            if (w[0] == "guard-state")
                return "ok: switch " + (GuardhostOn ? "on" : "off") + ", guards " + guards + ", detected " + detected + ", skipped-here " + _guardSkipped + ", host-detections " + _guardDetected
                    + (nearest != null ? ", nearest " + nearest.CharacterName + " " + best.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " m" : "") + "; last: " + _guardLast;
            if (session.Mode == SessionMode.Client) return "fail: only the host moves the party this way";
            if (nearest == null) return "skip: no guard in this area";
            float gap = 25f;
            if (w.Length > 1) float.TryParse(w[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out gap);
            UnityEngine.Vector3 away = main.Position - nearest.Position; away.y = 0;
            away = away.sqrMagnitude < 0.01f ? new UnityEngine.Vector3(1, 0, 0) : away.normalized;
            int n = 0;
            foreach (UnitEntityData member in RealControllable(game.Player))
            {
                UnityEngine.Vector3 side = new UnityEngine.Vector3(-away.z, 0, away.x) * (n - 1) * 1.5f;
                member.CombatState.PreventAttacksOfOpporunityNextFrame = true;
                member.Position = Kingmaker.View.ObstacleAnalyzer.GetDeepNavmeshPoint(nearest.Position + away * gap + side, 1.5f);
                n++;
            }
            return "ok: party moved " + gap.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " m from guard " + nearest.CharacterName + " (" + nearest.Blueprint.name + ")";
        }
#else
        string GuardhostBotAction(string[] w, Session session) { return null; }
#endif
    }
}

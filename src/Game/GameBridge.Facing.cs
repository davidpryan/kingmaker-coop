using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "facing" part (#324 item 5). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // Host (switch "facing" on, somebody joined): at the end of Snapshot(), each living unit that stands (no velocity
    // measured, no running move order) gets its Orientation as one byte (Facing.Quant). The wire block, the delta field
    // and the joined copy's rule are game-free in src/Facing.cs.
    //
    // Joined copy (switch "facing" on): from ApplySnapshot, after the position correction, Facing.Follower says when a
    // unit should turn to the host's facing; this part then sets UnitEntityData.DesiredOrientation (the field the game
    // turns a unit towards; the motion part sets it the same way to face an engaged target). Never this player's own
    // characters, never a unit with a running order here (MotionOtherCommand) or one the motion part follows, never
    // while paused, outside the normal mode, in turn-based combat, or for a unit that cannot move.
    //
    // Bot action: facing [reset] (counters since the last reset).
    //
    // Game members used (2.1.7b; nothing here has run in the game): UnitEntityData.Orientation (degrees, read as the
    // motion and bot parts read it), .DesiredOrientation (set as the motion part sets it), .Descriptor.State.CanMove,
    // and MotionOtherCommand's members. No hook, no reflection lookup.
    public partial class GameBridge
    {
        readonly Facing.Follower _facing = new Facing.Follower();
        int _facingTurnedAtReset, _facingSentAtReset;

        /// <summary>Host, at the end of Snapshot() (after the velocities): the facing of each standing living unit.</summary>
        void FacingAdd(List<UnitSnapshot> units)
        {
#if !COOP_STUBS
            if (!FeatureSwitches.On(FeatureSwitches.FacingHost) || Session == null || Session.Mode != SessionMode.Host || units == null) return;
            try
            {
                var byId = new Dictionary<string, UnitSnapshot>(units.Count);
                foreach (UnitSnapshot s in units) byId[s.UnitId] = s;
                int listed = 0;
                foreach (UnitEntityData unit in Game.Instance.State.Units)
                {
                    UnitSnapshot s;
                    if (!unit.IsInGame || !byId.TryGetValue(unit.UniqueId, out s)) continue;
                    bool moving = s.HasVelocity || MotionOtherCommand(unit) is Kingmaker.UnitLogic.Commands.UnitMoveTo;
                    if (!Facing.Send(true, s.Dead, moving)) continue;
                    s.HasFacing = true; s.Facing = Facing.Quant(unit.Orientation);
                    listed++;
                }
                if (listed > 0) { _facing.Count.Sent++; _facing.Count.SentUnits += listed; }
            }
            catch (Exception ex) { _facing.Count.Failed++; Once("facing-host", "Co-op: facings not sent (" + ex.Message + "); each copy keeps its own"); }
#endif
        }

        /// <summary>Client, from ApplySnapshot for each living unit, after the position correction.</summary>
        void FacingApply(UnitEntityData unit, UnitSnapshot s)
        {
#if !COOP_STUBS
            if (!s.HasFacing && _facing.Watched == 0) return;
            try
            {
                if (!FeatureSwitches.On(FeatureSwitches.FacingHost) || Session == null || Session.Mode != SessionMode.Client) return;
                bool free = Session.OwnerOf(s.UnitId) != Session.LocalId
                    && Game.Instance.CurrentMode == GameModeType.Default && !Paused && !InTurnBasedCombat()
                    && unit.View != null && unit.Descriptor.State.CanMove && !unit.Descriptor.State.IsDead
                    && !MotionFollowing(s.UnitId) && MotionOtherCommand(unit) == null;
                byte? host = s.HasFacing ? s.Facing : (byte?)null;
                if (!_facing.Due(s.UnitId, host, unit.Orientation, free, Time.realtimeSinceStartup)) return;
                unit.DesiredOrientation = Facing.Degrees(s.Facing);
                if (_facing.Count.Turned == 1) Log("Co-op: standing units now face the host's way (first: " + unit.CharacterName + ")");
            }
            catch (Exception ex) { _facing.Count.Failed++; Once("facing-client", "Co-op: turning a unit to the host's facing failed (" + ex.Message + "); it keeps its own"); }
#endif
        }

        /// <summary>
        /// Bot action: facing [reset | need N | turn DEGREES]. need: client, at least N turns since the reset. turn: host,
        /// turns every living unit outside the party within 30 m of the main character by DEGREES on this copy only
        /// (DesiredOrientation; nothing is sent but the facings in the next snapshots), so the copies differ.
        /// </summary>
        string BotFacing(string[] w)
        {
            if (w.Length == 0 || w[0] != "facing") return null;
            string sw = "switch facing " + (FeatureSwitches.On(FeatureSwitches.FacingHost) ? "on" : "off");
            if (w.Length > 1 && w[1] == "reset")
            {
                _facingTurnedAtReset = _facing.Count.Turned; _facingSentAtReset = _facing.Count.Sent;
                return "ok: facing counters reset (" + sw + ")";
            }
            int turned = _facing.Count.Turned - _facingTurnedAtReset;
            string text = _facing.Count + "; since reset: sent " + (_facing.Count.Sent - _facingSentAtReset) + ", turned " + turned + "; " + sw;
            if (w.Length > 2 && w[1] == "need")
            {
                int need;
                if (!int.TryParse(w[2], out need)) return "fail: need a number";
                return (turned >= need ? "ok: " : "fail: fewer turns than " + need + "; ") + text;
            }
            if (w.Length > 2 && w[1] == "turn")
            {
#if !COOP_STUBS
                float by;
                if (!float.TryParse(w[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out by)) return "fail: need degrees";
                UnitEntityData main = Game.Instance.Player.MainCharacter.Value;
                if (main == null) return "fail: no main character";
                var party = new HashSet<UnitEntityData>(Game.Instance.Player.ControllableCharacters);
                int n = 0;
                foreach (UnitEntityData unit in Game.Instance.State.Units)
                {
                    if (!unit.IsInGame || party.Contains(unit) || unit.Descriptor.State.IsDead || (unit.Position - main.Position).magnitude > 30f) continue;
                    unit.DesiredOrientation = unit.Orientation + by;
                    n++;
                }
                return n == 0 ? "skip: no unit outside the party within 30 m" : "ok: turned " + n + " unit(s) by " + w[2] + " degrees here";
#endif
            }
            return "ok: " + text;
        }
    }
}

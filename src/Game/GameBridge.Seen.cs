using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
#if !COOP_STUBS
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UnitLogic.Class.LevelUp;
#endif
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Kingmaker.View.MapObjects;
using KingmakerCoop.Net;
using UnityEngine;
using UnityModManagerNet;
#if !COOP_STUBS
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.Controllers.Rest;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "seen" part (see the region comments). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
#if !COOP_STUBS
        #region seen
        // ---------------------------------------------------------------- fixes from the first two-computer session
        // 2026-11-29, owner's session on two Macs:
        // - Player 1 opened a chest; the relayed order opened the loot window on player 2's copy too, and it did not
        //   update when player 1 took everything, so player 2 could "collect all" a second time from a stale window.
        //   Now a loot window opens only on the copy of the player who controls the character that opened it.
        // - The host moved to another part of the map; player 2's characters were carried along by the corrections,
        //   but player 2's camera stayed behind, looking at darkness. Now, when this player's own characters are moved
        //   far by a correction, the camera follows them.
        int _lootWindowsSkipped;
        Vector3 _cameraFollowTo;
        bool _cameraFollowDue;
        const float CameraFollowMetres = 15f;

        /// <summary>Hook: a loot window is about to open for this unit. False on copies of players who don't control it.</summary>
        public bool LootWindowAllowed(UnitEntityData unit, Action closeCallback)
        {
            if (unit == null || Session == null || Session.Mode == SessionMode.Offline || !Mirroring) return true;
            if (OwnedHere(unit)) return true;
            _lootWindowsSkipped++;
            Once("loot-window-other", "Co-op: a loot window for " + unit.CharacterName + " (" + Session.PlayerName(Session.OwnerOf(HostId(unit))) + "'s character) was not opened here; that player loots");
            // the callback is LootComponent.OnLootClosed: with "loottrig" on it runs when the owner closes (src/Loottrig.cs RefusedWindowRunsClose)
            try { if (closeCallback != null && Loottrig.RefusedWindowRunsClose(FeatureSwitches.On(FeatureSwitches.LootTrig))) closeCallback(); } catch (Exception) { }
            return false;
        }

        /// <summary>Called when a correction moved one of this player's own characters: remember where the camera should go.</summary>
        void SeenNoteOwnMoved(UnitEntityData unit, Vector3 from, Vector3 to)
        {
            if (Session == null || Session.Mode != SessionMode.Client || !OwnedHere(unit)) return;
            if ((to - from).magnitude < CameraFollowMetres) return;
            _cameraFollowTo = to; _cameraFollowDue = true;
        }

        /// <summary>After a snapshot: if this player's characters were carried far, move the camera to them.</summary>
        void SeenAfterSnapshot()
        {
            if (!_cameraFollowDue) return;
            _cameraFollowDue = false;
            try
            {
                var rig = Game.Instance.UI.GetCameraRig();
                if (rig == null) return;
                Vector3 cam = rig.transform.position; cam.y = _cameraFollowTo.y;
                if ((cam - _cameraFollowTo).magnitude < CameraFollowMetres) return;
                rig.ScrollTo(_cameraFollowTo);
                Once("camera-follow", "Co-op: this player's characters were moved far by the host; the camera follows them");
            }
            catch (Exception ex) { Once("camera-follow-fail", "Co-op: could not move the camera: " + ex.Message); }
        }

        string BotSeen(string[] w)
        {
            if (w.Length == 0 || w[0] != "seen-stats") return null;
            return "ok: loot windows not opened here=" + _lootWindowsSkipped;
        }
        #endregion
#else
        public bool LootWindowAllowed(UnitEntityData unit, Action closeCallback) { return true; }
        void SeenNoteOwnMoved(UnitEntityData unit, Vector3 from, Vector3 to) { }
        void SeenAfterSnapshot() { }
        string BotSeen(string[] w) { return null; }
#endif
    }
}

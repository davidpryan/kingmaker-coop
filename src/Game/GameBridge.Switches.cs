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
    // Part of GameBridge: the "switches" part. Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
        #region switches
        // ================================================================ switches: each newer part can be switched off while playing
        //
        // The switches themselves (names, file, safe mode) are game-free: FeatureSwitches in Session.cs. Each part reads
        // FeatureSwitches.On(name) at its own entry points (one guard line there, marked "switches") and falls back to
        // what the mod did before that part existed. This part:
        // - at start (Main.Load): reads Mods/KingmakerCoop/switches.txt, logs the result, and copies the switches into
        //   the flags that already existed (FollowHostTurns, ClientShowsTrapEffects, AutonomyLog);
        // - on every change: copies them again and lets the part drop what it held (glides under way, a loot window
        //   waiting for the host) or ask the host again when it is switched back on (loot lists and bags, item states,
        //   portraits, area part, the open vendor's goods), so on-again mid-session starts from the host's state;
        // - draws the mod window's "Features" section.

        bool _switchesListening;
        static bool _switchesOpen;
        static string _switchesNote = "";

        /// <summary>Main.Load, after the session exists: read the switches and start listening for changes.</summary>
        public void SwitchesStart(string path)
        {
            string line = FeatureSwitches.Load(path);
            Log(line);
            SwitchesBind();
            if (!_switchesListening) { _switchesListening = true; FeatureSwitches.Changed += SwitchesChanged; }
        }

        /// <summary>The flags that existed before the switches follow them.</summary>
        static void SwitchesBind()
        {
            AutonomyLog = FeatureSwitches.On(FeatureSwitches.Autonomy);
#if !COOP_STUBS
            FollowHostTurns = FeatureSwitches.On(FeatureSwitches.Turns);
            ClientShowsTrapEffects = FeatureSwitches.On(FeatureSwitches.Traps);
#endif
        }

        void SwitchesChanged(string name, bool on)
        {
            try { SwitchesBind(); SwitchesReset(name, on); }
            catch (Exception ex) { Log("Co-op: feature " + name + " switched " + (on ? "on" : "off") + ", but tidying up after it failed: " + ex.Message); }
        }

        /// <summary>A part was switched: drop what it held, or ask the host again (see the region comment).</summary>
        void SwitchesReset(string name, bool on)
        {
            switch (name)
            {
                case FeatureSwitches.Glide:
                    _glidesDropped += _glides.Count; _glides.Clear(); _glideFails.Clear();
                    return;
                case FeatureSwitches.MotionFollow:
                    MotionStopAll();   // #452: this copy's own move orders for host-run units end; glides as before
                    return;
                case FeatureSwitches.Clock:
                    _clockFollowing = false; _clockSeenValid = false;
                    return;
                case FeatureSwitches.Stash:
                    if (!on) { _stashLatest.Clear(); _stashPending.Clear(); }
                    return;
            }
#if !COOP_STUBS
            bool client = Session != null && Session.Mode == SessionMode.Client && Session.Welcomed && InGame;
            switch (name)
            {
                case FeatureSwitches.LootWait:
                    if (!on && _lootOpen != null) LootRelease("at once: the wait for the host's list was switched off");
                    break;
                case FeatureSwitches.LootLists:
                    _lootAllHeld.Clear();
                    if (on)
                    {
                        // Ask again for the area's containers and bags (what changed while off is matched then).
                        _lootAllDone = false; _lootAllAsks = 0; _lootAllTimer = 0f;
                        _lootwinListed = false; _lootwinAsks = 0; _lootwinAskTimer = 0f;
                        if (client) Log("Co-op: area loot lists on again: asking the host for this area's containers and bags in a few seconds");
                    }
                    break;
                case FeatureSwitches.ItemState:
                    _itemstateHost = null; _itemstateHold.Clear(); _itemstateDue = false;
                    if (on) _itemstateAskedAt = -100f;   // the next tick asks the host for its list
                    break;
                case FeatureSwitches.Portraits:
                    PortraitsReset();   // on: announced again at the next check
                    break;
                case FeatureSwitches.Floors:
                    _partHostDigestSeen = null; _partDiffSince = -1f; _partAskedAt = -1f; _partResyncAsked = false; _partTried.Clear();
                    if (!on && !_partFollowing) _partFollow = null;
                    break;
                case FeatureSwitches.VendorStock:
                    _vendorPending.Clear(); _vendorIncoming.Clear();
                    if (on && client)
                    {
                        VendorLogic trade = Game.Instance.Vendor;
                        if (trade != null && trade.IsTrading && trade.VendorUnit != null)
                        {
                            Session.SendGame("vendor.ask", new Dictionary<string, string> { { "vendor", HostId(trade.VendorUnit) } });
                            Log("Co-op: vendor goods from the host on again: asking the host for " + trade.VendorUnit.CharacterName + "'s goods");
                        }
                    }
                    break;
            }
#endif
        }

        /// <summary>Mod window: the collapsible "Features" section (one toggle per switch, safe mode, all on).</summary>
        public static void SwitchesGUI(Session session)
        {
            if (session == null) return;
            int off = FeatureSwitches.OffCount;
            if (GUILayout.Button((_switchesOpen ? "Hide features" : "Features") + " (" + (off == 0 ? "all on" : off + " switched off") + ")", GUILayout.Width(260))) _switchesOpen = !_switchesOpen;
            if (!_switchesOpen) return;
            GUILayout.Label("Each newer part of the mod can be switched off here while playing; off falls back to what the mod did before it. This computer only (saved in switches.txt).");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Safe mode (only the core that played well in the first session)", GUILayout.Width(420)))
                _switchesNote = session.SetAllFeatures(false, "mod window");
            if (GUILayout.Button("All on", GUILayout.Width(100)))
                _switchesNote = session.SetAllFeatures(true, "mod window");
            GUILayout.EndHorizontal();
            GUILayout.Label("Safe mode keeps orders, position corrections (jumps), inventory, flags, conversations, saves and handoff, rejoin and leave.");
            foreach (FeatureInfo f in FeatureSwitches.All)
            {
                bool shown = f.On && f.Blocked == null;   // hookcheck: a blocked part shows off, with its reason
                bool now = GUILayout.Toggle(shown, " " + f.Label + " [" + f.Name + ", " + f.SideText + "]: " + f.Description + (f.Blocked != null ? "  -- OFF FOR THIS RUN: " + f.Blocked : ""));
                if (now != shown) _switchesNote = session.SetFeature(f.Name, now, "mod window");
            }
            GUILayout.Label("Diagnostics (off unless switched on here; 'All on' leaves them, safe mode turns them off):");
            foreach (FeatureInfo f in FeatureSwitches.OptIn)
            {
                bool now = GUILayout.Toggle(f.On, " " + f.Label + " [" + f.Name + ", " + f.SideText + "]: " + f.Description);
                if (now != f.On) _switchesNote = session.SetFeature(f.Name, now, "mod window");
            }
            if (FeatureSwitches.FileProblem != "") GUILayout.Label("Switches file: " + FeatureSwitches.FileProblem);
            if (_switchesNote != "") GUILayout.Label(_switchesNote);
        }
        #endregion
    }
}

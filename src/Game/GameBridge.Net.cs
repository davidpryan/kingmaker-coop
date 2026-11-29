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
    // Part of GameBridge: the "net" part (see the region comments). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
        #region net
        // ---------------------------------------------------------------- real networks: fingerprint, lag allowances

        /// <summary>This mod's version from its Info.json; set by Main when the mod loads.</summary>
        public static string ModVersionText = "";
        public string ModVersion { get { return ModVersionText ?? ""; } }

        List<string> _dlcs;

        /// <summary>
        /// DLC enabled in this copy, by name (DlcType names, plus "BloodOnCharacter"), sorted. DlcRoot.DlcData.Enabled is
        /// the game's own check and asks whichever store the game came from (Steam, GOG...), so no Steam call is needed.
        /// </summary>
        public List<string> Dlcs
        {
            get
            {
                if (_dlcs != null) return new List<string>(_dlcs);
                var list = new List<string>();
#if !COOP_STUBS
                try
                {
                    DlcRoot root = BlueprintRoot.Instance != null ? BlueprintRoot.Instance.DlcSettings : null;
                    if (root == null) return list;   // blueprints not loaded yet: ask again next time
                    foreach (DlcType type in Enum.GetValues(typeof(DlcType)))
                    {
                        if (type == DlcType.None) continue;
                        DlcRoot.DlcData data = root.Get(type);
                        if (data != null && data != DlcRoot.DlcData.None && data.Enabled) list.Add(type.ToString());
                    }
                    if (root.BloodOnCharacterDLC != null && root.BloodOnCharacterDLC.Enabled) list.Add("BloodOnCharacter");
                }
                catch (Exception ex) { Once("net-dlc", "Co-op: could not list this game's DLC (" + ex.Message + "); DLC will not be compared"); return list; }
#endif
                list.Sort(StringComparer.Ordinal);
                _dlcs = list;
                Log("Co-op: DLC enabled here: " + (list.Count == 0 ? "none" : string.Join(", ", list.ToArray())));
                return new List<string>(list);
            }
        }

        // A client's own characters run ahead of the host's copy of them by the round trip: the order reaches the host
        // late, and the host's position comes back late. At 300 ms and running speed that is a few metres, close to
        // PositionTolerance, and the character was pulled back while it walked. While one of this player's own
        // characters is really moving, allow for OwnMovingLeadSeconds of its speed on top (at most OwnMovingCap).
        const float OwnMovingLeadSeconds = 1f, OwnMovingCap = 10f;
#if !COOP_STUBS
        int _ownMovingAllowed;
#endif

        float PositionToleranceFor(UnitEntityData unit, string hostUnitId)
        {
#if !COOP_STUBS
            try
            {
                if (Session == null || Session.Mode != SessionMode.Client) return PositionTolerance;
                if (Session.OwnerOf(hostUnitId) == Session.LocalId && TurnsOwnTurnNow(unit)) return OwnMovingCap;   // turn-based: this player's own turn here leads the host's
                Kingmaker.View.UnitMovementAgent agent = unit.View != null ? unit.View.AgentASP : null;
                if (agent == null || !agent.IsReallyMoving) return PositionTolerance;
                if (Session.OwnerOf(hostUnitId) != Session.LocalId) return MovingTolerance(unit, false);   // [time] the host's position is late by the network
                if (_ownMovingAllowed++ == 0) Log("Co-op: this player's own moving characters get a wider position allowance (network delay), first: " + unit.CharacterName);
                return MovingTolerance(unit, true);
            }
            catch (Exception) { }
#endif
            return PositionTolerance;
        }

        // Conversations over a real network: the host's skill-check results follow its "dialog.answer" message, and a
        // lost packet can hold them back for longer than DialogStepDelay. The host now says when an answer has been
        // run ("dialog.answered", after the game's SelectAnswer), and a client plays the answer only once that marker
        // is in, so the checks it leads to are always there first. AnsweredPatience bounds the wait.
        const float AnsweredPatience = 3f;
        int _answeredWaits;

        /// <summary>Hook, postfix on DialogController.SelectAnswer: the host has run an answer.</summary>
        public void AfterDialogAnswer(Kingmaker.DialogSystem.Blueprints.BlueprintAnswer answer)
        {
            if (ApplyingRemote || !Mirroring || Session.Mode != SessionMode.Host || answer == null) return;
            Session.SendGame("dialog.answered", new Dictionary<string, string> { { "answer", answer.AssetGuid } });
        }

        /// <summary>Client: true while this answer step should wait for the host's "dialog.answered" marker.</summary>
        bool WaitForAnswered(DialogStep step)
        {
            if (Value(step.Values, "answered") != "1") return false;   // an older host: no marker comes
            string guid = Value(step.Values, "answer");
            if (_dialogSteps.Any(x => x.Kind == "dialog.answered" && Value(x.Values, "answer") == guid)) return false;
            if (_dialogClock - step.Since <= AnsweredPatienceNow) return true;
            if (_answeredWaits++ < 5) Log("Co-op: the host's answer '" + Value(step.Values, "name") + "' was not confirmed within " + AnsweredPatienceNow.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " s; playing it anyway");
            return false;
        }
        #endregion

    }
}

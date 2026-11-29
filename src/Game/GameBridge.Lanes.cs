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
    // Part of GameBridge: the "lanes" part (see the region comments). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
        #region lanes
        /// <summary>For Session.InCombat: whether the party is in combat now (the loading pause has an option for each case).</summary>
        public bool LanesInCombat()
        {
            Game game = Game.Instance;
            return game != null && game.Player != null && game.Player.IsInCombat;
        }

        /// <summary>
        /// Bot actions of thread "lanes" (null when the words are not one of them):
        ///   lanes-state                      paused or not, loading pauses taken, who is loading, the latest line
        ///   lanes-expect-paused on|off       fails unless the game's pause is as given
        ///   lanes-expect-loadpauses N        host: fails unless at least N loading pauses were taken in this session
        /// </summary>
        string LanesBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || !w[0].StartsWith("lanes-")) return null;
            Game game = Game.Instance;
            string state = "paused " + (game.IsPaused ? "on" : "off") + ", loading pauses taken " + session.LoadPausesTaken
                + (session.Mode == SessionMode.Host ? ", loading now: " + (session.LoadingPlayers().Count == 0 ? "nobody" : string.Join(", ", session.LoadingPlayers().ToArray())) : "")
                + ", line: '" + session.LoadPauseNotice + "'";
            if (w[0] == "lanes-state") return "ok: " + state;
            if (w[0] == "lanes-expect-paused" && w.Length > 1)
            {
                bool want = w[1] == "on";
                return (game.IsPaused == want ? "ok: " : "fail: expected paused " + w[1] + "; ") + state;
            }
            if (w[0] == "lanes-expect-loadpauses" && w.Length > 1)
            {
                int want;
                if (!int.TryParse(w[1], out want)) return "fail: lanes-expect-loadpauses needs a number";
                return (session.LoadPausesTaken >= want ? "ok: " : "fail: expected at least " + want + " loading pauses; ") + state;
            }
            return "fail: unknown action '" + w[0] + "'";
        }
        #endregion

    }
}

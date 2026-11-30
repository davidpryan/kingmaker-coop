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
    // Issue #45 ("dlgmenu"): the host leaving its game for the main menu (or loading a save) does not stop an open
    // conversation (DialogController.OnAreaBeginUnloading leaves it alone), so the StopDialog hook never sent
    // "dialog.end" and the players in that conversation stayed in it, their answers dropped. Host only:
    //   - at the main menu (no load running) with a conversation announced: send "dialog.end" once;
    //   - after a loading screen: if the conversation the others were told about is not open any more, send it then.
    // The client's existing dialog.end step closes its copy (after 4 s, unless its own exit answer already did).
    // Answers that reach the host while it is not in a game are refused with a reason (OnGameMessage, dialog.ask).
    public partial class GameBridge
    {
        bool _dlgmenuAfterLoad;     // host: a conversation was announced when this copy left the game for a loading screen
        float _dlgmenuCheckAt;

        void DlgmenuTick(Session session, bool inGame)
        {
            if (session == null || session.Mode != SessionMode.Host || _announcedDialog == null) { _dlgmenuAfterLoad = false; return; }
            if (!inGame)
            {
                _dlgmenuAfterLoad = true;
                if (Time.realtimeSinceStartup < _dlgmenuCheckAt) return;
                _dlgmenuCheckAt = Time.realtimeSinceStartup + 1f;   // AtMainMenu searches the scene: once a second at most
                if (AtMainMenu) DlgmenuEnd(session, "the host went to the main menu");
                return;
            }
            if (!_dlgmenuAfterLoad) return;
            _dlgmenuAfterLoad = false;
            if (Dialogs.Dialog != _announcedDialog) DlgmenuEnd(session, "the host's conversation did not last through its loading screen");
        }

        void DlgmenuEnd(Session session, string why)
        {
            string name = _announcedDialog != null ? _announcedDialog.name : "?";
            _announcedDialog = null;
            _dlgmenuAfterLoad = false;
            Log("Co-op: " + why + " during conversation '" + name + "'; telling the others it is over");
            session.SendGame("dialog.end", new Dictionary<string, string> { { "why", "host-left-game" } });
        }

        /// <summary>Host: the reason given to a player whose answer arrived while this copy is not in a game.</summary>
        string DlgmenuNotInGameReason()
        {
            bool loading = false;
            try { loading = LoadingProcess.Instance != null && LoadingProcess.Instance.IsLoadingInProcess; } catch (Exception) { }
            return loading ? "the host is loading; the conversation goes on once it is back (or ends if it does not)"
                           : "the host is not in a game right now (main menu); the conversation is over";
        }
    }
}

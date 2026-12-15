using System;
using System.Collections.Generic;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Designers.EventConditionActionSystem.ContextData;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.View.MapObjects;
using UnityEngine;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: switch "dlgreplace" (rule and reasons in src/Dlgreplace.cs). Game members used (2.1.7b, read in the
    // cloud from the project's Assembly-CSharp.dll with monodis on 2026-12-15; nothing here has run in the game):
    // Player.Dialog.Scheduled (StartDialogData: public fields Dialog, Unit (UnitReference), MapObject (EntityReference)),
    // Player.GameOverReason, Game.IsModeActive(GameModeType.Dialog), BlueprintDialog.ReplaceActions (ActionList: Actions,
    // HasActions, Run()), ClickedUnitData(UnitEntityData) and MapObjectData(MapObjectEntityData) (ElementsContextData,
    // IDisposable), the same two contexts StartScheduledDialogImmediately runs ReplaceActions in.
    public partial class GameBridge
    {
        // The prefix's views, innermost last: ReplaceActions may start another conversation, which may run this method again
        // inside the first call. Every prefix pushes (null when nothing can be replaced) and every postfix pops.
        readonly List<DialogReplace.Before> _dlgReplaceStack = new List<DialogReplace.Before>();
        public int DlgReplaceSent, DlgReplacePlayed;

#if !COOP_STUBS
        /// <summary>Hook, before DialogController.StartScheduledDialogImmediately (every copy): note what is scheduled.</summary>
        public void BeforeDialogBegin()
        {
            if (_dlgReplaceStack.Count > 8) _dlgReplaceStack.Clear();   // a postfix that never ran (the method threw): start again
            _dlgReplaceStack.Add(DlgReplaceView());
        }

        DialogReplace.Before DlgReplaceView()
        {
            if (ApplyingRemote || !Mirroring || Session.Mode != SessionMode.Host || !FeatureSwitches.On(FeatureSwitches.DlgReplace)) return null;
            Game game = Game.Instance;
            var data = game != null && game.Player != null && game.Player.Dialog != null ? game.Player.Dialog.Scheduled : null;
            if (!DialogReplace.Reaches(data != null && data.Dialog != null, game.IsModeActive(GameModeType.Dialog), game.Player.GameOverReason.HasValue)) return null;
            var b = new DialogReplace.Before
            {
                Dialog = data.Dialog.AssetGuid, Name = data.Dialog.name,
                HasReplaceActions = data.Dialog.ReplaceActions != null && data.Dialog.ReplaceActions.HasActions,
            };
            if (!b.HasReplaceActions) return b;   // nothing to send in any case: no ids looked up
            UnitEntityData unit = data.Unit;
            if (unit != null) b.Unit = HostId(unit);
            MapObjectView mo = data.MapObject != null ? data.MapObject.FindView() as MapObjectView : null;
            if (mo != null)
            {
                var invariant = System.Globalization.CultureInfo.InvariantCulture;
                var place = new Dictionary<string, string>();
                Vector3 p = mo.transform.position;
                place["x"] = p.x.ToString("R", invariant); place["y"] = p.y.ToString("R", invariant); place["z"] = p.z.ToString("R", invariant);
                IdsAddDialogObject(place, mo);
                b.Place = place;
            }
            return b;
        }

        /// <summary>Hook, after StartScheduledDialogImmediately (every copy): the host tells the others a refused start's replacement.</summary>
        public void AfterDialogBeginReplace()
        {
            if (_dlgReplaceStack.Count == 0) return;
            DialogReplace.Before b = _dlgReplaceStack[_dlgReplaceStack.Count - 1];
            _dlgReplaceStack.RemoveAt(_dlgReplaceStack.Count - 1);
            if (b == null || Session == null || Session.Mode != SessionMode.Host) return;
            bool replaced = DialogReplace.Replaced(b, Dialogs.Dialog != null, Game.Instance.IsModeActive(GameModeType.Dialog));
            if (!DialogReplace.WorthSending(b, replaced)) return;
            DlgReplaceSent++;
            Log(DialogReplace.HostLine(b.Name));
            Session.SendGame("dialog.replaced", DialogReplace.Message(b));   // DialogReplace.Topic
        }

        /// <summary>
        /// Joined copy, DialogTick: the host's "dialog.replaced" at the head of the steps. Runs the conversation's
        /// ReplaceActions here, in the contexts the game gives them. Not under ApplyingRemote: this copy's own guards stay
        /// on for what the actions do (a conversation they start waits for the host's start, a spawn for the host's unit),
        /// as for any script that runs on a joined copy.
        /// </summary>
        void DlgReplacePlay(Dictionary<string, string> v)
        {
            string name = Value(v, "name");
            var dialog = ResourcesLibrary.TryGetBlueprint<Kingmaker.DialogSystem.Blueprints.BlueprintDialog>(Value(v, "dialog"));
            switch (DialogReplace.OnStep(FeatureSwitches.On(FeatureSwitches.DlgReplace), dialog != null))
            {
                case DialogReplace.Play.Off: Log(DialogReplace.OffLine(name)); return;
                case DialogReplace.Play.Unknown: Log(DialogReplace.UnknownLine(name)); return;
            }
            if (dialog.ReplaceActions == null || !dialog.ReplaceActions.HasActions) return;
            UnitEntityData unit = v.ContainsKey("unit") ? FindUnit(v["unit"]) : null;
            MapObjectView mo = IdsFindDialogObject(v);
            if (mo == null && v.ContainsKey("x"))
            {
                var invariant = System.Globalization.CultureInfo.InvariantCulture;
                var at = new Vector3(float.Parse(v["x"], invariant), float.Parse(v["y"], invariant), float.Parse(v["z"], invariant));
                float best = 2f;
                foreach (MapObjectView candidate in UnityEngine.Object.FindObjectsOfType<MapObjectView>())
                {
                    float d = Vector3.Distance(candidate.transform.position, at);
                    if (d <= best) { best = d; mo = candidate; }
                }
            }
            Log(DialogReplace.RunLine(dialog.name));
            DlgReplacePlayed++;
            try
            {
                using (unit != null ? new ClickedUnitData(unit) : null)
                using (mo != null && mo.Data != null ? new MapObjectData(mo.Data) : null)
                    dialog.ReplaceActions.Run();
            }
            catch (Exception ex) { Log("Co-op: running the replacement of '" + dialog.name + "' here failed: " + ex.Message); }
        }
#else
        public void BeforeDialogBegin() { }
        public void AfterDialogBeginReplace() { }
        void DlgReplacePlay(Dictionary<string, string> v) { }
#endif
    }
}

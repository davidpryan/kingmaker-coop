using System;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: switch "flagecho", joined copy only (src/Flagecho.cs has the rule and the q886 case).
    // Read in the 2.1.7b IL on 2026-12-10 (ikdasm over Assembly-CSharp.dll; nothing here has run in the game):
    // - Kingmaker.Designers.EventConditionActionSystem.Actions.IncrementFlagValue : GameAction, fields
    //   BlueprintUnlockableFlag Flag, IntEvaluator Value. RunAction(): if (!Flag.IsUnlocked) Flag.Unlock();
    //   Flag.Value = Flag.Value + Value.GetValue().
    // - Evaluators.IntConstant : IntEvaluator, field int Value (what the area scripts use, e.g. VarnholdStockade's AlarmFlag +1).
    // Only a constant increment is ever skipped: any other evaluator is left to the game (it may read state the rule cannot see).
    public partial class GameBridge
    {
        readonly Flagecho _flagecho = new Flagecho();

        /// <summary>From ApplyFlags: the host's flag copy set this flag from <paramref name="from"/> to <paramref name="to"/> here.</summary>
        void FlagechoNoteCopy(string guid, int from, int to)
        {
            if (Session == null || Session.Mode != SessionMode.Client) return;
            _flagecho.NoteHostCopy(guid, from, to, Time.realtimeSinceStartup);
        }

#if !COOP_STUBS
        /// <summary>Prefix of IncrementFlagValue.RunAction: false when this copy's increment is the echo of a raise the host's copy brought.</summary>
        public bool FlagechoBefore(Kingmaker.Designers.EventConditionActionSystem.Actions.IncrementFlagValue action)
        {
            if (action == null || action.Flag == null || ApplyingRemote || !IsWelcomedClient || !FeatureSwitches.On(FeatureSwitches.FlagEcho)) return true;
            var constant = action.Value as Kingmaker.Designers.EventConditionActionSystem.Evaluators.IntConstant;
            if (constant == null) return true;
            if (!_flagecho.TakeLocal(action.Flag.AssetGuid, constant.Value, Time.realtimeSinceStartup)) return true;
            Log(Flagecho.Line(action.Flag.name, constant.Value, action.Flag.Value));
            return false;
        }
#endif
    }
}

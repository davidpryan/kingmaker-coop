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
    // Part of GameBridge: the "ids" part. The same ids on every copy, where the game allows it.
    //
    // (a) Units the client makes for the host (summons, OnHostSummon). EntityCreationController.SpawnUnit(unit, prefab,
    //     position, rotation, state) writes Guid.NewGuid().ToString() into prefab.UniqueId, instantiates the prefab
    //     (the public field is copied to the new view), sets the view's blueprint and calls SpawnEntityWithView(view,
    //     state) -> view.CreateEntityData(false) -> new UnitEntityData(view, null) -> EntityDataBase(EntityViewBase),
    //     which copies view.UniqueId into the entity (IL read 2026-11-29). A prefix on SpawnEntityWithView puts the
    //     host's id into the new view while OnHostSummon makes that unit, so the unit has the host's id here too.
    //     The alias tables stay: an identity pair is still recorded (the unit may wait in the creation queue, outside
    //     State.Units, while paused), and real aliases are still needed for units made before this (old saves), units
    //     whose id could not be set, and units a client made itself (PairSummons).
    // (b) Map objects: interact orders, a conversation's map object and exits are found by the map object's
    //     UniqueId (the same scene id on every copy); the position match stays only as a fallback, with a log line.
    public partial class GameBridge
    {
        #region ids
        int _idsSameId, _idsAliasMade, _idsGuessPaired;
        int _idsSameMark;   // bot: _idsSameId at the last ids-mark (ids-expect-same counts from there)
        int _idsInteractById, _idsInteractByPos, _idsDialogById, _idsDialogByPos, _idsExitById, _idsExitByPos;
        readonly Dictionary<string, float> _idsNoteAt = new Dictionary<string, float>();

        /// <summary>Set by OnHostSummon around the rule: the next unit view of this blueprint gets this id.</summary>
        static string _idsSpawnId, _idsSpawnBlueprint;

        void IdsNote(string key, string text, float seconds = 10f)
        {
            float now = Time.realtimeSinceStartup, at;
            if (_idsNoteAt.TryGetValue(key, out at) && now - at < seconds) return;
            _idsNoteAt[key] = now;
            Log(text);
        }

        /// <summary>OnHostSummon, before the rule: the unit about to be made should carry the host's id.</summary>
        static void IdsSpawnAs(string hostId, string blueprintGuid) { _idsSpawnId = hostId; _idsSpawnBlueprint = blueprintGuid; }

        /// <summary>OnHostSummon, after the rule (finally): nothing more gets the host's id.</summary>
        static void IdsSpawnDone() { _idsSpawnId = null; _idsSpawnBlueprint = null; }

        /// <summary>
        /// OnHostSummon, after the rule made the unit: false when an alias is still needed (and logs why). The caller
        /// records the pair either way (an identity pair when the ids match, see the part comment).
        /// </summary>
        bool IdsMadeWithHostId(UnitEntityData made, string hostId, string name)
        {
            if (made != null && made.UniqueId == hostId) { _idsSameId++; return true; }
            _idsAliasMade++;
            IdsNote("alias-made", "Co-op: the host's summon " + name + " got its own id here (" + (made != null ? made.UniqueId : "?") + ", host " + hostId + "); an alias is still needed");
            return false;
        }

        /// <summary>PairSummons: a host unit was paired with a local one by blueprint and distance (guesswork).</summary>
        void IdsNoteGuessPaired(string hostId, UnitEntityData local)
        {
            _idsGuessPaired++;
            IdsNote("alias-guess", "Co-op: host unit " + hostId + " has no unit with its id here; paired with " + local.CharacterName + " by kind and distance (an alias is still needed; units from before this version or made by this copy itself)");
        }

        /// <summary>Pairs in use whose two ids differ (identity pairs from OnHostSummon are not counted).</summary>
        int IdsAliasesInUse()
        {
            int n = 0;
            foreach (KeyValuePair<string, UnitEntityData> kv in _aliasToLocal)
                if (kv.Value != null && kv.Value.UniqueId != kv.Key) n++;
            return n;
        }

        /// <summary>A position match was used for a map object (no id sent, or the id is not on this copy).</summary>
        void IdsUsedPosition(string kind, string id, string found, float distance)
        {
            if (kind == "interact") _idsInteractByPos++;
            else if (kind == "dialog") _idsDialogByPos++;
            else _idsExitByPos++;
            IdsNote("pos-" + kind, "Co-op: " + kind + ": " + (string.IsNullOrEmpty(id) ? "no map-object id was sent" : "map object " + id + " is not here")
                + "; matched '" + found + "' by position (" + distance.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m)");
        }

        /// <summary>
        /// Bot actions of thread "ids" (null when the words are not one of them):
        ///   ids-stats                  aliases in use, summons made with the host's id or their own, position fallbacks
        ///   ids-mark                   ids-expect-same counts from here (fourth review pass: the count is never reset,
        ///                              so after the first summon of a session every later "ids-expect-same 1" passed)
        ///   ids-expect-same N          fails unless at least N host summons were made here with the host's id (since the last ids-mark)
        ///   ids-expect-no-fallback     fails if a map object was matched by position, or a summon needed an alias
        /// </summary>
        string IdsBotAction(string[] w)
        {
            if (w.Length == 0 || !w[0].StartsWith("ids-")) return null;
            if (w[0] == "ids-expect-same" && w.Length > 1)
            {
                int want;
                if (!int.TryParse(w[1], out want)) return "fail: ids-expect-same needs a number";
                int since = _idsSameId - _idsSameMark;
                return (since >= want ? "ok: " : "fail: ") + since + " host summon(s) made with the host's id" + (_idsSameMark > 0 ? " since the mark" : "") + ", " + _idsAliasMade + " with their own (wanted at least " + want + ")";
            }
            if (w[0] == "ids-mark")
            {
                _idsSameMark = _idsSameId;
                return "ok: ids-expect-same counts from here (" + _idsSameId + " so far)";
            }
            if (w[0] == "ids-expect-no-fallback")
            {
                int pos = _idsInteractByPos + _idsDialogByPos + _idsExitByPos;
                return (pos == 0 && _idsAliasMade == 0 ? "ok: " : "fail: ") + pos + " position fallback(s), " + _idsAliasMade + " summon(s) with their own id";
            }
            if (w[0] != "ids-stats") return "fail: unknown ids action '" + w[0] + "' (ids-stats, ids-mark, ids-expect-same N, ids-expect-no-fallback)";
            return "ok: aliases in use " + IdsAliasesInUse() + " (of " + _aliasToLocal.Count + " pairs); host summons made with the host's id "
                + _idsSameId + ", with their own id " + _idsAliasMade + "; paired by guess " + _idsGuessPaired
                + "; by id: interact " + _idsInteractById + ", dialog " + _idsDialogById + ", exit " + _idsExitById
                + "; position fallbacks: interact " + _idsInteractByPos + ", dialog " + _idsDialogByPos + ", exit " + _idsExitByPos;
        }

#if !COOP_STUBS
        /// <summary>Prefix on EntityCreationController.SpawnEntityWithView(EntityViewBase view, SceneEntitiesState state).</summary>
        public static void IdsBeforeSpawnView(Kingmaker.View.EntityViewBase view)
        {
            if (_idsSpawnId == null || !GameBridge.SpawningForHost || !FeatureSwitches.On(FeatureSwitches.SummonIds)) return;   // switches: off = own id and an alias, as before
            var unitView = view as Kingmaker.View.UnitEntityView;
            if (unitView == null || unitView.Blueprint == null || unitView.Blueprint.AssetGuid != _idsSpawnBlueprint) return;
            view.UniqueId = _idsSpawnId;
            _idsSpawnId = null;   // one unit only
        }

        /// <summary>Execute: the interaction an order names, by its tag, else on the same map object (by id).</summary>
        InteractionComponent IdsFindInteraction(string tag)
        {
            InteractionComponent exact = FindTaggedInteraction(tag);
            if (exact != null) { _idsInteractById++; return exact; }
            if (string.IsNullOrEmpty(tag) || !tag.StartsWith(TagPrefix)) return null;
            string rest = tag.Substring(TagPrefix.Length);
            int typeAt = rest.LastIndexOf('#');
            int indexAt = typeAt <= 0 ? -1 : rest.LastIndexOf('#', typeAt - 1);
            if (indexAt <= 0) return null;
            string type = rest.Substring(typeAt + 1);
            MapObjectEntityData data = FindMapObject(rest.Substring(0, indexAt));
            InteractionComponent[] list = data == null || data.View == null ? null : data.View.Interactions;
            if (list == null) return null;
            InteractionComponent found = list.FirstOrDefault(c => c != null && c.isActiveAndEnabled && c.GetType().Name == type)
                                         ?? list.FirstOrDefault(c => c != null && c.isActiveAndEnabled);
            if (found == null) return null;
            _idsInteractById++;
            IdsNote("interact-other-part", "Co-op: interact: part " + tag + " is not on this copy's map object; used its " + found.GetType().Name + " instead");
            return found;
        }

        /// <summary>Host, AfterDialogBegan: name the conversation's map object by id.</summary>
        static void IdsAddDialogObject(Dictionary<string, string> v, MapObjectView mapObject)
        {
            if (mapObject != null && !string.IsNullOrEmpty(mapObject.UniqueId)) v["mo"] = mapObject.UniqueId;
        }

        /// <summary>Client, dialog.start: the host's map object by id, or null.</summary>
        MapObjectView IdsFindDialogObject(Dictionary<string, string> v)
        {
            string id;
            if (!v.TryGetValue("mo", out id) || string.IsNullOrEmpty(id)) return null;
            MapObjectEntityData data = FindMapObject(id);
            MapObjectView found = data != null ? data.View : null;
            if (found == null)
                foreach (MapObjectView candidate in UnityEngine.Object.FindObjectsOfType<MapObjectView>())
                    if (candidate != null && candidate.UniqueId == id) { found = candidate; break; }
            if (found != null) _idsDialogById++;
            return found;
        }

        /// <summary>Host, ApplyExitRequest: the usable exit whose map object has this id, or null.</summary>
        AreaTransition IdsFindExit(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (AreaTransition exit in UnityEngine.Object.FindObjectsOfType<AreaTransition>())
            {
                if (exit == null || !exit.isActiveAndEnabled || exit.MapObject == null || !exit.MapObject.IsInGame) continue;
                if (exit.MapObject.UniqueId == id) { _idsExitById++; return exit; }
            }
            return null;
        }
#else
        static void IdsAddDialogObject(Dictionary<string, string> v, MapObjectView mapObject) { }
        MapObjectView IdsFindDialogObject(Dictionary<string, string> v) { return null; }
#endif
        #endregion
    }
}

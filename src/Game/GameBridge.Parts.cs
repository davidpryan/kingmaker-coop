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
    // Part of GameBridge: the "parts" part (area part changes inside one area). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
#if !COOP_STUBS
        #region parts
        // ---------------------------------------------------------------- area parts (stairs inside one area)
        // 2026-11-29, owner's two-computer session: the stairs in Oleg's Trading Post ran on the host only. Player 2's
        // characters were carried up by the corrections, but player 2's copy stayed on the old floor: darkness.
        //
        // How the game does it (read from its code, 2.1.7b):
        // - An exit whose enter point lies in the current area ends in Game.LoadArea(enterPoint, mode), which then
        //   calls Game.Teleport(areaEnterPoint) instead of loading: LoadingProcess runs TeleportParty
        //   (Player.MoveCharacters -> AreaEnterPoint.PositionCharacters, camera rotation of the new part,
        //   CameraRig.ScrollToImmediately on the main character, familiars, ITeleportHandler) and then
        //   Game.MatchTimeOfDay -> SceneLoader.MatchLightAndAudioScenesCoroutine, which picks "the current area part"
        //   as the LocalMapArea whose CameraBounds hold the camera (else the closest one, else the area) and loads
        //   that part's light and audio scenes. Scripted teleports (TeleportParty action, skill-check exits) call
        //   Game.Teleport too. There is no "current area part" field: the part is wherever the camera was when the
        //   lights were last matched.
        // - So on a client nothing relit: its camera stayed behind and the new floor's lights were never loaded.
        //
        // What this part does:
        // - Every copy remembers the part its lights were last matched for ("lit part": the camera's part each time
        //   the loader finishes) and puts it in the state check as "areapart" (not a story key: never a save).
        // - Host: after Game.Teleport, sends "parts.enter" (area, enter point guid, its part).
        // - Client: on "parts.enter" for its own area (queued while a conversation or cutscene runs), calls the
        //   same Game.Teleport for that enter point, then checks the lit part. If "areapart" differs for a while
        //   without a message, asks the host ("parts.ask") which enter point it used. If the switch cannot be done
        //   or does not take, asks for the host's save once.
        string _partLit;                 // name of the part this copy's lights were last matched for
        string _partLitArea = "";
        bool _partWasInGame;
        bool _partRecheck;
        string _partEnterGuid = "";      // the last enter point this copy teleported to, in _partEnterArea
        string _partEnterArea = "";

        class PartFollow { public string Area, Enter, Name, Part, Why; public bool Started; public float StartedAt; }
        PartFollow _partFollow;
        bool _partFollowing;             // our own Game.Teleport is running
        readonly HashSet<string> _partTried = new HashSet<string>();
        Dictionary<string, string> _partHostDigestSeen;
        float _partDiffSince = -1f, _partAskedAt = -1f;
        bool _partResyncAsked;
        int _partFollows, _partFollowsDone, _partFollowFails, _partResyncs, _partSent;
        readonly Dictionary<string, float> _partSaidAt = new Dictionary<string, float>();
        const float PartDiffPatience = 6f, PartAnswerPatience = 12f, PartFollowTimeout = 20f, PartCameraMetres = 15f;

        void PartsSay(string key, string text, float seconds = 30f)
        {
            float now = Time.realtimeSinceStartup, last;
            if (_partSaidAt.TryGetValue(key, out last) && now - last < seconds) return;
            _partSaidAt[key] = now;
            Log(text);
        }

        /// <summary>The part the game's light matching would pick for this point (SceneLoader.MatchLightAndAudioScenesCoroutine).</summary>
        static Kingmaker.Blueprints.Area.BlueprintAreaPart PartAt(Vector3 p)
        {
            Kingmaker.Visual.LocalMap.LocalMapArea closest = null;
            float best = float.MaxValue;
            var all = Kingmaker.Visual.LocalMap.LocalMapArea.All;
            if (all != null)
            {
                foreach (var a in all)
                {
                    if (a == null) continue;
                    Bounds b = a.CameraBounds;
                    if (a.AreaPart != null && p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z) return a.AreaPart;
                }
                foreach (var a in all)
                {
                    if (a == null) continue;
                    Vector3 d = p - a.CameraBounds.ClosestPoint(p);
                    float sq = d.x * d.x + d.z * d.z;
                    if (sq < best) { best = sq; closest = a; }
                }
            }
            if (closest != null && closest.AreaPart != null) return closest.AreaPart;
            return Game.Instance.CurrentlyLoadedArea;
        }

        static string PartName(Kingmaker.Blueprints.Area.BlueprintAreaPart part) { return part == null ? "" : part.name; }

        static string CameraPartName()
        {
            var rig = Game.Instance.UI.GetCameraRig();
            return rig == null ? PartName(Game.Instance.CurrentlyLoadedArea) : PartName(PartAt(rig.GetPosition()));
        }

        static Kingmaker.Blueprints.Area.BlueprintAreaPart PartOfEnter(Kingmaker.Blueprints.Area.BlueprintAreaEnterPoint point)
        {
            var view = Kingmaker.View.AreaEnterPoint.FindAreaEnterPointOnScene(point);
            return view == null ? null : PartAt(view.transform.position);
        }

        /// <summary>State check: the part this copy's lights are for. Not a story key: a difference is followed, never a save.</summary>
        void PartsDigestKeys(Dictionary<string, string> d)
        {
            if (_partLit == null || _partLitArea != AreaId) { _partLit = CameraPartName(); _partLitArea = AreaId; }
            d["areapart"] = _partLit;
        }

        /// <summary>Hook (postfix of Game.Teleport): the party was put at an enter point of the current area.</summary>
        public void PartsAfterTeleport(Kingmaker.Blueprints.Area.BlueprintAreaEnterPoint areaEnterPoint)
        {
            if (areaEnterPoint == null || Game.Instance.CurrentlyLoadedArea == null) return;
            _partRecheck = true;
            _partEnterGuid = areaEnterPoint.AssetGuid; _partEnterArea = AreaId;
            if (Session == null || Session.Mode == SessionMode.Offline) return;
            string part = PartName(PartOfEnter(areaEnterPoint));
            if (Session.Mode == SessionMode.Client)
            {
                if (!_partFollowing) PartsSay("own-teleport", "Co-op: this copy put the party at '" + areaEnterPoint.name + "' (part '" + part + "') by itself (a scripted move); the host's state check decides", 10f);
                return;
            }
            _partSent++;
            Session.SendGame("parts.enter", new Dictionary<string, string> { { "area", AreaId }, { "enter", areaEnterPoint.AssetGuid }, { "name", areaEnterPoint.name }, { "part", part } });
            PartsSay("sent", "Co-op: the party moved to area part '" + part + "' (enter point '" + areaEnterPoint.name + "'); the other players' copies follow", 2f);
        }

        bool OnPartsMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (!topic.StartsWith("parts.", StringComparison.Ordinal)) return false;
            if (topic == "parts.ask")
            {
                if (Session.Mode != SessionMode.Host || !InGame) return true;
                // Which enter point brought the party to the part the host's lights are for. "" when not known (the
                // part came with a loaded save, or the party walked): the client then loads the host's save.
                string enter = "", name = "";
                if (_partEnterArea == AreaId && _partEnterGuid != "")
                {
                    var point = ResourcesLibrary.TryGetBlueprint<Kingmaker.Blueprints.Area.BlueprintAreaEnterPoint>(_partEnterGuid);
                    if (point != null && PartName(PartOfEnter(point)) == _partLit) { enter = point.AssetGuid; name = point.name; }
                }
                PartsSay("asked", "Co-op: " + Session.PlayerName(fromPlayer) + " is on area part '" + Value(v, "part") + "', the host on '" + _partLit + "'; "
                    + (enter != "" ? "sending enter point '" + name + "'" : "no enter point known for it (they will load the host's save)"), 10f);
                Session.SendGameTo(fromPlayer, "parts.enter", new Dictionary<string, string> { { "area", AreaId }, { "enter", enter }, { "name", name }, { "part", _partLit ?? "" }, { "asked", "1" } });   // only the asker: the others are in step
                return true;
            }
            if (topic == "parts.enter")
            {
                if (Session.Mode != SessionMode.Client || !FeatureSwitches.On(FeatureSwitches.Floors)) return true;
                if (InGame && Value(v, "area") != AreaId) { PartsSay("other-area", "Co-op: the host changed area part in '" + Value(v, "area") + "' while this copy is in '" + AreaId + "'; left to the area change", 10f); return true; }
                if (_partFollow != null && _partFollow.Started) { PartsSay("busy", "Co-op: the host changed area part again while this copy is still following; will check afterwards", 5f); }
                _partFollow = new PartFollow { Area = Value(v, "area"), Enter = Value(v, "enter"), Name = Value(v, "name"), Part = Value(v, "part"), Why = Value(v, "asked") == "1" ? "asked" : "moved" };
                return true;
            }
            return true;
        }

        /// <summary>Every frame: notes the lit part when the loader finishes; client: follows the host's part.</summary>
        void PartsTick(Session session)
        {
            bool inGame = InGame;
            if (inGame && (!_partWasInGame || _partRecheck || _partLitArea != AreaId))
            {
                _partRecheck = false;
                if (_partLitArea != AreaId) { _partTried.Clear(); _partResyncAsked = false; _partDiffSince = -1f; _partAskedAt = -1f; }
                if (_partEnterArea != AreaId) { _partEnterGuid = ""; _partEnterArea = AreaId; }
                _partLit = CameraPartName(); _partLitArea = AreaId;
                PartsLit(session);
            }
            _partWasInGame = inGame;
            if (session.Mode != SessionMode.Client) { _partFollow = null; _partFollowing = false; return; }
            if (!inGame) return;
            if (!FeatureSwitches.On(FeatureSwitches.Floors)) { if (!_partFollowing) _partFollow = null; _partDiffSince = -1f; _partAskedAt = -1f; return; }   // switches: off = not followed
            PartsWatchDigest(session);
            PartsRunFollow(session);
        }

        /// <summary>The loader finished: if this copy was following the host, did it take?</summary>
        void PartsLit(Session session)
        {
            PartFollow f = _partFollow;
            if (!_partFollowing || f == null || !f.Started) return;
            _partFollowing = false;
            _partFollow = null;
            if (f.Part == "" || _partLit == f.Part)
            {
                _partFollowsDone++;
                _partTried.Clear();
                Log("Co-op: followed the host to area part '" + _partLit + "' (enter point '" + f.Name + "')");
                PartsCameraOnParty();
                return;
            }
            _partFollowFails++;
            PartsFallback(session, "after the move to '" + f.Name + "' this copy's lights are for '" + _partLit + "', the host's for '" + f.Part + "'");
        }

        void PartsCameraOnParty()
        {
            try
            {
                UnitEntityData main = Game.Instance.Player.MainCharacter.Value;
                var rig = Game.Instance.UI.GetCameraRig();
                if (main == null || rig == null) return;
                Vector3 cam = rig.GetPosition(); cam.y = main.Position.y;
                if ((cam - main.Position).magnitude < PartCameraMetres) return;
                rig.ScrollTo(main.Position);
                PartsSay("camera", "Co-op: the camera was moved to the party after the area part change", 30f);
            }
            catch (Exception ex) { PartsSay("camera-fail", "Co-op: could not move the camera to the party: " + ex.Message, 60f); }
        }

        /// <summary>Client: the host's "areapart" differs and no message came: ask which enter point it used.</summary>
        void PartsWatchDigest(Session session)
        {
            Dictionary<string, string> host = session.LastHostDigest;
            if (host == null || ReferenceEquals(host, _partHostDigestSeen)) return;
            _partHostDigestSeen = host;
            string hostPart = Value(host, "areapart");
            float now = Time.realtimeSinceStartup;
            if (Value(host, "area") != AreaId || hostPart == "" || hostPart == _partLit)
            {
                // In step (or the host is elsewhere, or an older build without the key): start afresh next time.
                if (hostPart == _partLit && _partDiffSince >= 0) Log("Co-op: on the same area part as the host again ('" + hostPart + "')");
                _partDiffSince = -1f; _partAskedAt = -1f; _partResyncAsked = false; _partTried.Clear();
                return;
            }
            if (_partFollow != null || _partFollowing || StoryBusy) return;
            if (_partDiffSince < 0) { _partDiffSince = now; return; }
            if (now - _partDiffSince < PartDiffPatience) return;
            if (_partAskedAt < 0)
            {
                _partAskedAt = now;
                Log("Co-op: this copy's area part is '" + _partLit + "', the host's '" + hostPart + "'; asking the host how it got there");
                Session.SendGame("parts.ask", new Dictionary<string, string> { { "area", AreaId }, { "part", _partLit ?? "" }, { "host", hostPart } });
                return;
            }
            if (now - _partAskedAt >= PartAnswerPatience) PartsFallback(session, "the host did not say which enter point leads to '" + hostPart + "'");
        }

        /// <summary>Client: do the host's part change here, the game's own way, when this copy is free to.</summary>
        void PartsRunFollow(Session session)
        {
            PartFollow f = _partFollow;
            if (f == null) return;
            float now = Time.realtimeSinceStartup;
            if (f.Started)
            {
                if (now - f.StartedAt > PartFollowTimeout)
                {
                    _partFollow = null; _partFollowing = false; _partFollowFails++;
                    PartsFallback(session, "the move to '" + f.Name + "' did not finish within " + PartFollowTimeout.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " s");
                }
                return;
            }
            if (f.Area != AreaId) { _partFollow = null; PartsSay("dropped-area", "Co-op: the host's area part change in '" + f.Area + "' no longer applies (this copy is in '" + AreaId + "')", 10f); return; }
            if (f.Part != "" && f.Part == _partLit) { _partFollow = null; return; }   // already there (a scripted move ran here too)
            if (StoryBusy || Dialogs.Dialog != null)
            {
                PartsSay("queued", "Co-op: the host moved to area part '" + f.Part + "'; this copy follows when its conversation or cutscene ends", 30f);
                return;
            }
            if (f.Enter == "") { _partFollow = null; PartsFallback(session, "the host knows no enter point for '" + f.Part + "'"); return; }
            var point = ResourcesLibrary.TryGetBlueprint<Kingmaker.Blueprints.Area.BlueprintAreaEnterPoint>(f.Enter);
            if (point == null || point.Area != Game.Instance.CurrentlyLoadedArea || Kingmaker.View.AreaEnterPoint.FindAreaEnterPointOnScene(point) == null)
            {
                _partFollow = null; _partFollowFails++;
                PartsFallback(session, "enter point '" + f.Name + "' is not in this copy's area");
                return;
            }
            if (!_partTried.Add(f.Enter) && f.Why == "asked")
            {
                // Already moved there once in this episode and the host's part still differs: moving again will not help.
                _partFollow = null; _partFollowFails++;
                PartsFallback(session, "moving to '" + f.Name + "' again would not change this copy's part");
                return;
            }
            if (!Guard.Allow("part.follow")) { _partFollow = null; return; }   // guard: not followed; the state check decides
            f.Started = true; f.StartedAt = now; _partFollowing = true; _partFollows++;
            Log("Co-op: the host moved to area part '" + f.Part + "' (enter point '" + point.name + "'); doing the same move here");
            try { Game.Instance.Teleport(point); }   // same path as Game.LoadArea for an enter point of the current area
            catch (Exception ex)
            {
                _partFollow = null; _partFollowing = false; _partFollowFails++;
                PartsFallback(session, "the move failed: " + ex.Message);
            }
        }

        /// <summary>Client: the part could not be followed in place. Load the host's save, once per episode.</summary>
        void PartsFallback(Session session, string why)
        {
            if (_partResyncAsked) { PartsSay("fallback-again", "Co-op: still not on the host's area part (" + why + "); the host's save was already asked for once, not again", 60f); return; }
            _partResyncAsked = true; _partResyncs++;
            Log("Co-op: could not follow the host's area part change (" + why + "); asking for the host's save");
            try { session.SendResync(false, false, "area-part"); } catch (Exception ex) { Log("Co-op: could not ask for the host's save: " + ex.Message); }
        }

        string BotParts(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "part-state" && w[0] != "part-go")) return null;
            Game game = Game.Instance;
            var area = game.CurrentlyLoadedArea;
            var points = Kingmaker.View.AreaEnterPoint.Instances.Where(p => p != null && p.Blueprint != null && p.Blueprint.Area == area).ToList();
            if (w[0] == "part-state")
            {
                var parts = new List<string> { area.name };
                var list = area.GetParts();
                if (list != null) parts.AddRange(list.Where(new Func<Kingmaker.Blueprints.Area.BlueprintAreaPart, bool>(CtPartNotNull)).Select(new Func<Kingmaker.Blueprints.Area.BlueprintAreaPart, string>(CtPartName)));
                UnitEntityData main = game.Player.MainCharacter.Value;
                string party = main == null ? "" : PartName(game.Player.FindAreaPartFromPoint(main.Position));
                PartFollow f = _partFollow;
                return "ok: area " + area.name + ", part " + _partLit + " (lights), camera part " + CameraPartName() + ", party part " + party
                    + ", parts [" + string.Join(", ", parts.ToArray()) + "], enter points [" + string.Join(", ", points.Select(new Func<Kingmaker.View.AreaEnterPoint, string>(CtEnterPointPrint)).ToArray()) + "]"
                    + ", last enter " + (_partEnterGuid == "" ? "(none)" : _partEnterGuid)
                    + ", following " + (f == null ? "no" : f.Name + " -> " + f.Part + (f.Started ? " (running)" : " (waiting)"))
                    + ", sent=" + _partSent + " follows=" + _partFollows + " done=" + _partFollowsDone + " failed=" + _partFollowFails + " saves asked=" + _partResyncs;
            }
            // part-go <enter point name part>: host (or solo) only; the game's own same-area path, no walking.
            if (session.Mode == SessionMode.Client) return "fail: only the host (or a solo game) may change area part; a client follows the host";
            if (w.Length < 2) return "fail: part-go needs part of an enter point's name (see part-state)";
            if (game.Player.IsInCombat) return "fail: the party is in combat";
            Kingmaker.View.AreaEnterPoint pick = points.FirstOrDefault(p => string.Equals(p.Blueprint.name, w[1], StringComparison.OrdinalIgnoreCase))
                ?? points.FirstOrDefault(p => p.Blueprint.name.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0);
            if (pick == null) return "fail: no enter point of " + area.name + " named like '" + w[1] + "' (" + points.Count + " in this area)";
            string from = _partLit;
            game.LoadArea(pick.Blueprint, AutoSaveMode.None);   // same area => Game.Teleport (hooked: parts.enter goes out)
            return "ok: moving the party to " + pick.Blueprint.name + " (part " + PartName(PartAt(pick.transform.position)) + ") from part " + from;
        }
        #endregion
#else
        string BotParts(string[] w, Session session) { return null; }
#endif
    }
}

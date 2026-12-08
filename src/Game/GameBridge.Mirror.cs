using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "mirror" part (issue #267, switch "mirrorhost", opt-in until a game run). The rule is
    // MirrorWire in src/Mirrorwire.cs (game-free).
    //
    // Mirror Image keeps its images in UnitPartMirrorImage (image numbers 1..n in MechanicsImages and VisualImages),
    // which the host's corrections never carried: each copy rolled its own n when the buff started and popped an image
    // of its own choice on every attack (RuleAttackRoll.OnTrigger -> TryAbsorbHit, then SpendReservedImage). With the
    // switch on on both sides:
    //   host:   topic "mirror.state" (u = "hostid=1.3.4;...", the image numbers each unit with the part still has,
    //           area) at once on a change, a join or an area change, otherwise every 5 s;
    //   client: once the host's first list has arrived, MirrorAbsorbPrefix (src/Main.cs) makes TryAbsorbHit return 0
    //           ("no image hit"), so this copy never pops one itself; images the host no longer has are removed here
    //           (MechanicsImages.Remove, SpendReservedImage for the shown ones), never the last shown one (that would end
    //           the buff here; the host's end of the buff comes through MatchBuffs). Images the host has and this copy
    //           never had (a lower start roll) cannot be added (UnitPartMirrorImage.Init returns at once while Source is
    //           set, and the effect objects belong to MirrorImageFX); they are counted and logged once per unit.
    //
    // Bot actions: mirror-give <member> [off]   host: gives (or takes) the Mirror Image buff (the first BlueprintBuff
    //                                           with an AddMirrorImage component) to a party member
    //              mirror-state [expect-host]   units with images here (shown/counted); expect-host (client) fails
    //                                           unless each unit the host lists shows the host's images here (a unit
    //                                           whose roll here was lower passes when it shows a subset)
    //
    // Game members used (2.1.7b member lists and IL; none of this has run in the game): UnitPartMirrorImage (namespace
    // Kingmaker.UnitLogic.Parts): TryAbsorbHit(bool force) returns 0 for "no image" (RuleAttackRoll.OnTrigger sets
    // HitMirrorImageIndex from it and tests "> 0"; ConsumeMirrorImageIfNecessary does nothing for 0), public fields
    // MechanicsImages and VisualImages (List<int>), SpendReservedImage(int imageIndex) (destroys the image's effect,
    // removes it from VisualImages, removes the buff when none is left), Source (Buff). UnitEntityData.Get<TPart>().
    // Callers of TryAbsorbHit: RuleAttackRoll.OnTrigger only; of SpendReservedImage: ConsumeMirrorImageIfNecessary only.
    // AddMirrorImage (Kingmaker.UnitLogic.Buffs.Components, a BuffLogic) OnFactActivate rolls Count and calls Init;
    // OnFactDeactivate removes the part. BlueprintScriptableObject.ComponentsArray; ResourcesLibrary.GetBlueprints<T>().
    // GUESSED: that removing images through SpendReservedImage between attacks looks right (it is what an attack does).
    public partial class GameBridge
    {
        readonly MirrorWire _mirror = new MirrorWire();
        static bool _mirrorHostSends;   // client: the host's list has arrived in this session (read by the prefix)
        float _mirrorAt = -100f;
        int _mirrorRemoved, _mirrorFewer;
        readonly HashSet<string> _mirrorFewerSaid = new HashSet<string>(StringComparer.Ordinal);
        public static int MirrorSkipped;

        /// <summary>Client: this copy leaves the choice of image to the host (MirrorAbsorbPrefix).</summary>
        public static bool MirrorLeftToHost()
        {
            return _mirrorHostSends && Main.HostDecidesOutcomes && FeatureSwitches.On(FeatureSwitches.MirrorHost);
        }

        void MirrorTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline || !FeatureSwitches.On(FeatureSwitches.MirrorHost))
            {
                if (_mirror.Known || _mirror.Sent > 0) { _mirror.Reset(); _mirrorFewerSaid.Clear(); }
                _mirrorHostSends = false;
                return;
            }
            if (session.Mode == SessionMode.Client && !session.HostDecidesOutcomes) _mirrorHostSends = false;
            float now = Time.realtimeSinceStartup;
            if (now - _mirrorAt < 0.25f) return;
            _mirrorAt = now;
#if !COOP_STUBS
            if (!InGame) return;
            if (session.Mode == SessionMode.Host)
            {
                var units = new Dictionary<string, IList<int>>(StringComparer.Ordinal);
                foreach (UnitEntityData u in Game.Instance.State.Units)
                {
                    if (!u.IsInGame) continue;
                    var part = u.Get<Kingmaker.UnitLogic.Parts.UnitPartMirrorImage>();
                    if (part == null || part.Source == null) continue;
                    units[HostId(u)] = part.MechanicsImages.ToList();
                }
                Dictionary<string, string> msg = _mirror.HostTick(now, units, AreaId, session.PlayerCount, session.Arrivals);
                if (msg != null) session.SendGame("mirror.state", msg);
                return;
            }
            if (!session.HostDecidesOutcomes || !_mirror.Usable(now, AreaId)) return;
            foreach (UnitEntityData u in Game.Instance.State.Units)
            {
                if (!u.IsInGame) continue;
                var part = u.Get<Kingmaker.UnitLogic.Parts.UnitPartMirrorImage>();
                if (part == null || part.Source == null) continue;
                List<int> host;
                string id = HostId(u);
                if (!_mirror.Host.TryGetValue(id, out host)) continue;
                bool fewer;
                List<int> remove = MirrorWire.ToRemove(host, part.VisualImages, part.MechanicsImages, out fewer);
                foreach (int image in remove)
                {
                    part.MechanicsImages.Remove(image);
                    if (part.VisualImages.Contains(image)) part.SpendReservedImage(image);
                    _mirrorRemoved++;
                }
                if (remove.Count > 0) Log("Co-op: " + u.CharacterName + " has " + host.Count + " mirror image(s) on the host; removed " + remove.Count + " here");
                if (!fewer) _mirrorFewerSaid.Remove(id);
                else if (_mirrorFewerSaid.Add(id))
                {
                    _mirrorFewer++;
                    Log("Co-op: " + u.CharacterName + " has mirror images on the host that this copy never had (its own roll was lower); they cannot be added here");
                }
            }
#endif
        }

        bool MirrorMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "mirror.state") return false;   // MirrorWire.Topic (a literal for the wiring check)
            if (Session == null || Session.Mode != SessionMode.Client || !FeatureSwitches.On(FeatureSwitches.MirrorHost)) return true;
            if (!_mirror.OnMessage(v, Time.realtimeSinceStartup)) { Once("mirror-bad", "Co-op: the host's mirror image list could not be read; ignored"); return true; }
            if (!_mirrorHostSends) Log("Co-op: the host decides which mirror images are hit; this copy pops none of its own from now on");
            _mirrorHostSends = true;
            return true;
        }

        string MirrorBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "mirror-state" && w[0] != "mirror-give")) return null;
#if COOP_STUBS
            return "skip: no game";
#else
            if (!InGame) return "fail: not in the game";
            if (w[0] == "mirror-give") return MirrorGive(w);
            var here = new List<string>();
            var shown = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            foreach (UnitEntityData u in Game.Instance.State.Units)
            {
                if (!u.IsInGame) continue;
                var part = u.Get<Kingmaker.UnitLogic.Parts.UnitPartMirrorImage>();
                if (part == null || part.Source == null) continue;
                shown[HostId(u)] = part.VisualImages.OrderBy(i => i).ToList();
                here.Add(u.CharacterName + " " + part.VisualImages.Count + "/" + part.MechanicsImages.Count);
            }
            string text = "mirror images here (shown/counted): " + (here.Count == 0 ? "none" : string.Join(", ", here.ToArray())) + "; switch " + (FeatureSwitches.On(FeatureSwitches.MirrorHost) ? "on" : "off")
                + (session != null && session.Mode == SessionMode.Host ? "; sent " + _mirror.Sent + " list(s)" : "")
                + (session != null && session.Mode == SessionMode.Client ? "; host's list " + (_mirror.Known ? _mirror.Host.Count + " unit(s), " + _mirror.Received + " received" : "not received") + "; removed " + _mirrorRemoved + ", lower rolls " + _mirrorFewer + ", own pops skipped " + MirrorSkipped : "");
            if (w.Length > 1 && w[1] == "expect-host")
            {
                if (session == null || session.Mode != SessionMode.Client) return "fail: expect-host is for a joined copy; " + text;
                if (!_mirror.Known) return "fail: no list from the host yet; " + text;
                var wrong = new List<string>();
                foreach (var kv in _mirror.Host)
                {
                    List<int> mine;
                    if (!shown.TryGetValue(kv.Key, out mine)) { wrong.Add(kv.Key + " has no images here"); continue; }
                    bool fewer;
                    if (MirrorWire.ToRemove(kv.Value, mine, mine, out fewer).Count > 0 || (!fewer && mine.Count != kv.Value.Count))
                        wrong.Add(kv.Key + " " + string.Join(".", mine.Select(i => i.ToString()).ToArray()) + " here, " + string.Join(".", kv.Value.Select(i => i.ToString()).ToArray()) + " on the host");
                }
                return (wrong.Count == 0 ? "ok: " : "fail: " + string.Join("; ", wrong.ToArray()) + "; ") + text;
            }
            return "ok: " + text;
#endif
        }

#if !COOP_STUBS
        static string _mirrorBuffId;   // the asset id, not the blueprint: no field of GameBridge names a feature-only game type (coretypes)

        string MirrorGive(string[] w)
        {
            if (w.Length < 2) return "fail: mirror-give <party member> [off]";
            UnitEntityData member = BotUnit(w[1]);
            if (member == null) return "fail: no party member '" + w[1] + "'";
            Kingmaker.UnitLogic.Buffs.Blueprints.BlueprintBuff buff = _mirrorBuffId == null ? null : Kingmaker.Blueprints.ResourcesLibrary.TryGetBlueprint<Kingmaker.UnitLogic.Buffs.Blueprints.BlueprintBuff>(_mirrorBuffId);
            if (buff == null)
                foreach (var bp in Kingmaker.Blueprints.ResourcesLibrary.GetBlueprints<Kingmaker.UnitLogic.Buffs.Blueprints.BlueprintBuff>())
                {
                    if (bp == null || bp.ComponentsArray == null) continue;
                    foreach (var c in bp.ComponentsArray) if (c is Kingmaker.UnitLogic.Buffs.Components.AddMirrorImage) { buff = bp; break; }
                    if (buff != null) { _mirrorBuffId = bp.AssetGuid; break; }
                }
            if (buff == null) return "fail: no buff with mirror images found";
            var has = member.Descriptor.Buffs.GetBuff(buff);
            if (w.Length > 2 && w[2] == "off") { if (has != null) has.Remove(); return "ok: " + buff.name + " taken from " + member.CharacterName; }
            if (has == null) member.Descriptor.Buffs.AddBuff(buff, member, (TimeSpan?)null);
            var part = member.Get<Kingmaker.UnitLogic.Parts.UnitPartMirrorImage>();
            return "ok: " + buff.name + " on " + member.CharacterName + (has != null ? " (already)" : "") + "; images " + (part == null ? "none" : part.VisualImages.Count + "/" + part.MechanicsImages.Count);
        }
#endif
    }
}

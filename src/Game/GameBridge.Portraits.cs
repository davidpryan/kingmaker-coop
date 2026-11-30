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
    // Part of GameBridge: the "portraits" part (see the region comments). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
        #region portraits
#if !COOP_STUBS
        // ================================================================ portraits: custom portraits copied to the other computers
        //
        // Traced in the game's code (Kingmaker 2.1.7b), not run in the game yet:
        // - A unit's portrait is UnitDescriptor.UISettings (UnitUISettings): m_CustomPortrait (CustomPortraitRaw) is a
        //   PortraitData; PortraitData.IsCustom == a non-empty m_CustomPortraitId (CustomId).
        // - The images are files: CustomPortraitsManager.PortraitsRootFolderPath (= Application.persistentDataPath +
        //   BlueprintRoot.Instance.CharGen.PortraitFolderName), then <id>/, then CharGen.PortraitSmallName,
        //   PortraitMediumName, PortraitBigName, each + CharGen.PortraitsFormat. The names are blueprint data, read at runtime.
        // - Ids are numbers the game picks itself (CreateNew: the lowest free "D4", "0001"...), so the same id on two
        //   computers is often a different picture: folders are compared by content, never by name.
        // - Showing a custom portrait whose files are missing (PortraitData.EnsureImage -> EnsureCustomPortraits(id, true))
        //   CREATES the folder and writes the game's blank base images (CharGen.BasePortrait*) into it. So "the folder
        //   exists" does not mean "this copy has the picture": a folder whose three files are the base images counts as missing.
        // - The sprites are cached in the PortraitData (m_PortraitImage...) and in CustomPortraitsManager.m_LoadedPortraits by
        //   path. A new PortraitData(id) set with UnitUISettings.SetPortrait(PortraitData) starts with empty sprites; the party
        //   bar redraws on IUnitPortraitChangedHandler.HandlePortraitChanged (GroupCharacter re-runs Initialize), which is
        //   what the game's own SetPortrait action raises.
        //
        // Flow: every copy lists, every few seconds, the custom portraits of Player.AllCharacters with the content hash of
        // its own files ("portraits.have"; host -> everyone, client -> host). A copy whose picture differs asks
        // ("portraits.need", id + wanted hash); a copy whose files have that hash answers with "portraits.file" chunks.
        // A client follows the host's picture. The host only takes a client's picture when it has none of its own for
        // that id (missing, or the game's blank images). Received files go into a folder that does not exist yet: the same
        // id if free, else "coop-<hash>"; the unit is then pointed at that folder on this copy only. Nothing is overwritten.

        const float PortraitsCheckSeconds = 5f, PortraitsResendSeconds = 120f, PortraitsAskAgainSeconds = 45f, PortraitsAnswerAgainSeconds = 30f;
        const int PortraitsMaxAsks = 3, PortraitsBulkPerFrame = 2, PortraitsMaxOutbox = 1500;
        /// <summary>PortraitState: no usable picture here (no folder, a missing file, or only the game's blank images).</summary>
        const string PortraitLacking = "";
        /// <summary>PortraitState: a picture of this copy's own that is not sent (too large, not PNG/JPEG, unsafe id).</summary>
        const string PortraitOwnOnly = "x";

        class PortraitWant { public string Id; public string Hash; public readonly HashSet<string> Units = new HashSet<string>(); public float AskedAt = -1000f; public int Asks; public int From; }
        class PortraitFile { public long Length; public DateTime Time; public string Hash; public bool Image; }

        readonly Dictionary<string, float> _portraitsSaidAt = new Dictionary<string, float>();
        readonly Dictionary<string, PortraitWant> _portraitWants = new Dictionary<string, PortraitWant>();   // by set hash
        readonly PortraitRules.Assembler _portraitParts = new PortraitRules.Assembler();
        readonly Queue<KeyValuePair<string, Dictionary<string, string>>> _portraitOutbox = new Queue<KeyValuePair<string, Dictionary<string, string>>>();
        readonly Dictionary<string, float> _portraitAnsweredAt = new Dictionary<string, float>();
        readonly Dictionary<string, PortraitFile> _portraitFiles = new Dictionary<string, PortraitFile>();
        string _portraitsLastHave;
        float _portraitsHaveAt = -1000f, _portraitsCheckAt = -1000f;
        SessionMode _portraitsMode = SessionMode.Offline;
        string[] _portraitNames, _portraitBlankHashes;
        bool _portraitsSetUp, _portraitsUsable;

        void PortraitsSay(string key, string text)
        {
            float now = Time.realtimeSinceStartup, at;
            if (_portraitsSaidAt.TryGetValue(key, out at) && now - at < 10f) return;
            _portraitsSaidAt[key] = now;
            Log("Co-op: " + text);
        }

        void PortraitsReset()
        {
            _portraitWants.Clear(); _portraitParts.Clear(); _portraitOutbox.Clear(); _portraitAnsweredAt.Clear();
            _portraitsLastHave = null; _portraitsHaveAt = -1000f; _portraitsCheckAt = -1000f;
        }

        /// <summary>
        /// The game's file names (validated) and the hashes of its blank base images. Without both the copying stays off:
        /// a blank folder taken for a real picture would replace a good portrait with a blank one.
        /// </summary>
        bool PortraitsUsable()
        {
            if (_portraitsSetUp) return _portraitsUsable;
            _portraitsSetUp = true;
            try
            {
                CharGenRoot gen = BlueprintRoot.Instance.CharGen;
                string format = gen.PortraitsFormat ?? "";
                var names = new[] { gen.PortraitSmallName + format, gen.PortraitMediumName + format, gen.PortraitBigName + format };
                if (names.Any(n => !PortraitRules.IsSafeFileName(n)) || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != 3)
                {
                    Log("Co-op: custom portraits are not copied: unexpected portrait file names " + string.Join(", ", names));
                    return false;
                }
                var blanks = new[] { gen.BasePortraitSmall, gen.BasePortraitMedium, gen.BasePortraitBig }
                    .Select(s => PortraitRules.Sha1(ImageConversion.EncodeToPNG(s.texture))).ToArray();
                _portraitNames = names; _portraitBlankHashes = blanks; _portraitsUsable = true;
                Log("Co-op: custom portraits are compared with the others (" + string.Join(", ", names) + " in " + CustomPortraitsManager.PortraitsRootFolderPath + ")");
            }
            catch (Exception ex) { Log("Co-op: custom portraits are not copied: " + ex.Message); }
            return _portraitsUsable;
        }

        static string PortraitRoot { get { return CustomPortraitsManager.PortraitsRootFolderPath; } }

        static string CustomPortraitId(UnitEntityData unit)
        {
            PortraitData p = unit == null || unit.Descriptor == null || unit.Descriptor.UISettings == null ? null : unit.Descriptor.UISettings.CustomPortraitRaw;
            return p != null && p.IsCustom ? p.CustomId : null;
        }

        bool PortraitFolderExists(string id)
        {
            string folder = PortraitRules.FolderFor(PortraitRoot, id);
            return folder == null || Directory.Exists(folder) || File.Exists(folder);   // an unsafe id counts as taken
        }

        PortraitFile PortraitFileInfo(string path)
        {
            var info = new FileInfo(path);
            if (!info.Exists) return null;
            PortraitFile known;
            if (_portraitFiles.TryGetValue(path, out known) && known.Length == info.Length && known.Time == info.LastWriteTimeUtc) return known;
            var f = new PortraitFile { Length = info.Length, Time = info.LastWriteTimeUtc };
            if (info.Length > 0 && info.Length <= PortraitRules.MaxFileBytes)
            {
                byte[] data = File.ReadAllBytes(path);
                f.Image = PortraitRules.LooksLikeImage(data);
                f.Hash = PortraitRules.Sha1(data);
            }
            if (_portraitFiles.Count > 200) _portraitFiles.Clear();
            _portraitFiles[path] = f;
            return f;
        }

        /// <summary>The content hash of portrait folder id here, or PortraitLacking, or PortraitOwnOnly.</summary>
        string PortraitState(string id)
        {
            string folder = PortraitRules.FolderFor(PortraitRoot, id);
            if (folder == null) return PortraitOwnOnly;
            if (!Directory.Exists(folder)) return PortraitLacking;
            var hashes = new List<string>();
            bool own = false;
            for (int k = 0; k < 3; k++)
            {
                PortraitFile f;
                try { f = PortraitFileInfo(Path.Combine(folder, _portraitNames[k])); }
                catch (Exception) { return PortraitOwnOnly; }
                if (f == null) return PortraitLacking;   // the game fills a missing file with its blank image
                if (!f.Image) own = true;
                hashes.Add(f.Hash);
            }
            if (own) return PortraitOwnOnly;
            if (hashes.SequenceEqual(_portraitBlankHashes)) return PortraitLacking;
            return PortraitRules.SetHash(hashes) ?? PortraitOwnOnly;
        }

        UnitEntityData PortraitUnit(string hostId)
        {
            foreach (UnitEntityData u in Game.Instance.Player.AllCharacters)
                if (u != null && HostId(u) == hostId) return u;
            return null;
        }

        /// <summary>Point the unit at portrait folder id on this copy (fresh sprites) and redraw its portrait.</summary>
        void PointPortraitAt(UnitEntityData unit, string id, string why)
        {
            string before = CustomPortraitId(unit);
            unit.Descriptor.UISettings.SetPortrait(new PortraitData(id));
            Kingmaker.PubSubSystem.EventBus.RaiseEvent<Kingmaker.PubSubSystem.IUnitPortraitChangedHandler>(h => h.HandlePortraitChanged(unit));
            PortraitsSay("point-" + unit.UniqueId, unit.CharacterName + "'s portrait on this copy: " + (before ?? "none") + " -> " + id + " (" + why + ")");
        }

        // SendBulk is shared by every part (defined once, in the vendor region).

        void PortraitsTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline || session.Mode != _portraitsMode)
            {
                if (_portraitsMode != SessionMode.Offline || _portraitWants.Count > 0) PortraitsReset();
                _portraitsMode = session == null ? SessionMode.Offline : session.Mode;
                if (_portraitsMode == SessionMode.Offline) return;
            }
            if (!FeatureSwitches.On(FeatureSwitches.Portraits)) { if (_portraitWants.Count > 0 || _portraitOutbox.Count > 0 || _portraitsLastHave != null) PortraitsReset(); return; }   // switches
            for (int i = 0; i < PortraitsBulkPerFrame && _portraitOutbox.Count > 0; i++)
            {
                var m = _portraitOutbox.Dequeue();
                SendBulk(m.Key, m.Value);
            }
            if (!InGame || (session.Mode == SessionMode.Client && !session.Welcomed)) return;
            float now = Time.realtimeSinceStartup;
            if (now - _portraitsCheckAt < PortraitsCheckSeconds) return;
            _portraitsCheckAt = now;
            if (!PortraitsUsable()) return;

            var v = new Dictionary<string, string>();
            int n = 0;
            foreach (UnitEntityData u in Game.Instance.Player.AllCharacters)
            {
                string id = CustomPortraitId(u);
                if (id == null || !PortraitRules.IsSafeId(id)) continue;
                string ni = n.ToString(CultureInfo.InvariantCulture);
                v["u" + ni] = HostId(u); v["p" + ni] = id; v["h" + ni] = PortraitState(id);
                if (++n >= 64) break;
            }
            v["n"] = n.ToString(CultureInfo.InvariantCulture);
            string sig = string.Join(";", v.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value).ToArray());
            if (sig != _portraitsLastHave || now - _portraitsHaveAt > PortraitsResendSeconds)
            {
                _portraitsLastHave = sig; _portraitsHaveAt = now;
                Session.SendGame("portraits.have", v);
            }
            PortraitsAsk(now);
        }

        void PortraitsAsk(float now)
        {
            var v = new Dictionary<string, string>();
            int n = 0;
            foreach (PortraitWant want in _portraitWants.Values.ToList())
            {
                if (now - want.AskedAt < PortraitsAskAgainSeconds) continue;
                if (want.Asks >= PortraitsMaxAsks)
                {
                    PortraitsSay("gave-up-" + want.Hash, "portrait '" + want.Id + "' did not arrive after " + want.Asks + " requests; this copy keeps showing its own");
                    _portraitWants.Remove(want.Hash); _portraitParts.Drop(want.Hash);
                    continue;
                }
                if (!_portraitParts.Expect(want.Hash)) continue;   // too many at once: the next round
                want.AskedAt = now; want.Asks++;
                string ni = n.ToString(CultureInfo.InvariantCulture);
                v["p" + ni] = want.Id; v["h" + ni] = want.Hash;
                if (++n >= 8) break;
            }
            if (n == 0 || !Guard.Allow("portrait.ask")) return;
            v["n"] = n.ToString(CultureInfo.InvariantCulture);
            Session.SendGame("portraits.need", v);
        }

        bool OnPortraitsMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (!topic.StartsWith("portraits.", StringComparison.Ordinal)) return false;
            if (!InGame || !Mirroring || !FeatureSwitches.On(FeatureSwitches.Portraits) || !PortraitsUsable()) return true;
            try
            {
                switch (topic)
                {
                    case "portraits.have": OnPortraitsHave(v, fromPlayer); break;
                    case "portraits.need": OnPortraitsNeed(v, fromPlayer); break;
                    case "portraits.file": OnPortraitsFile(v, fromPlayer); break;
                }
            }
            catch (Exception ex) { PortraitsSay("failed-" + topic, "portrait message '" + topic + "' failed: " + ex.Message); }
            return true;
        }

        static int PortraitInt(Dictionary<string, string> v, string key)
        {
            int x;
            return int.TryParse(Value(v, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out x) ? x : -1;
        }

        void OnPortraitsHave(Dictionary<string, string> v, int fromPlayer)
        {
            bool host = Session.Mode == SessionMode.Host;
            if (host) _portraitsHaveAt = -1000f;   // a client listed its portraits: answer with the host's at the next check
            int n = Math.Min(PortraitInt(v, "n"), 64);
            for (int i = 0; i < n; i++)
            {
                string ni = i.ToString(CultureInfo.InvariantCulture);
                string unitId = Value(v, "u" + ni), id = Value(v, "p" + ni), hash = Value(v, "h" + ni);
                if (!PortraitRules.IsSafeId(id) || !PortraitRules.IsHash(hash)) continue;   // the sender has nothing to send for it
                UnitEntityData unit = PortraitUnit(unitId);
                if (unit == null) continue;
                string localId = CustomPortraitId(unit);
                string local = localId == null ? PortraitLacking : PortraitState(localId);
                if (local == hash) continue;
                // The host's copy is the truth: a client follows the host's picture. The host takes a client's picture
                // only for a custom portrait of its own that it has no files for.
                if (host && (localId == null || local != PortraitLacking)) continue;
                bool write;
                string target = PortraitRules.ChooseFolder(id, hash, PortraitFolderExists, PortraitState, out write);
                if (target != null && !write)
                {
                    if (localId != target) PointPortraitAt(unit, target, "the same picture as on " + Session.PlayerName(fromPlayer) + "'s copy is already here");
                    continue;
                }
                PortraitWant want;
                if (!_portraitWants.TryGetValue(hash, out want))
                {
                    if (_portraitWants.Count >= 16) { PortraitsSay("too-many", "too many custom portraits to fetch at once; the rest follow later"); continue; }
                    _portraitWants[hash] = want = new PortraitWant { Id = id, Hash = hash, From = fromPlayer };
                    PortraitsSay("want-" + hash, unit.CharacterName + "'s portrait '" + id + "' differs from " + Session.PlayerName(fromPlayer) + "'s copy (" + (local == PortraitLacking ? "no picture here" : "another picture here") + "); asking for it");
                }
                want.Units.Add(unitId);
            }
        }

        void OnPortraitsNeed(Dictionary<string, string> v, int fromPlayer)
        {
            float now = Time.realtimeSinceStartup;
            int n = Math.Min(PortraitInt(v, "n"), 8);
            var used = new HashSet<string>(Game.Instance.Player.AllCharacters.Select(u => CustomPortraitId(u)).Where(PortraitRules.IsSafeId));
            for (int i = 0; i < n; i++)
            {
                string ni = i.ToString(CultureInfo.InvariantCulture);
                string id = Value(v, "p" + ni), hash = Value(v, "h" + ni);
                if (!PortraitRules.IsSafeId(id) || !PortraitRules.IsHash(hash)) continue;
                // Only portraits this copy's characters use (or a copy stored by this mod) are ever sent; never other files.
                string source = used.Concat(new[] { PortraitRules.CoopId(hash) }).FirstOrDefault(x => PortraitState(x) == hash);
                if (source == null) continue;   // not here, or a different picture: another copy may answer
                float at;
                if (_portraitAnsweredAt.TryGetValue(hash, out at) && now - at < PortraitsAnswerAgainSeconds) continue;
                string folder = PortraitRules.FolderFor(PortraitRoot, source);
                var files = new List<byte[]>();
                for (int k = 0; k < 3; k++) files.Add(File.ReadAllBytes(Path.Combine(folder, _portraitNames[k])));
                if (PortraitRules.SetHash(files.Select(PortraitRules.Sha1).ToList()) != hash || files.Any(f => !PortraitRules.LooksLikeImage(f))) continue;   // changed meanwhile
                int messages = files.Sum(f => PortraitRules.PartsFor(f.Length));
                if (_portraitOutbox.Count + messages > PortraitsMaxOutbox) { PortraitsSay("outbox", "portrait sending is busy; '" + id + "' is sent on a later request"); continue; }
                _portraitAnsweredAt[hash] = now;
                for (int k = 0; k < 3; k++)
                {
                    List<string> parts = PortraitRules.Split(files[k]);
                    string fileHash = PortraitRules.Sha1(files[k]);
                    for (int p = 0; p < parts.Count; p++)
                        _portraitOutbox.Enqueue(new KeyValuePair<string, Dictionary<string, string>>("portraits.file", new Dictionary<string, string> {
                            { "p", id }, { "h", hash }, { "kind", PortraitRules.Kinds[k] },
                            { "part", p.ToString(CultureInfo.InvariantCulture) }, { "parts", parts.Count.ToString(CultureInfo.InvariantCulture) },
                            { "size", files[k].Length.ToString(CultureInfo.InvariantCulture) }, { "fh", fileHash }, { "data", parts[p] } }));
                }
                PortraitsSay("send-" + hash, "sending portrait '" + source + "' (" + (files.Sum(f => (long)f.Length) / 1024) + " KB, " + messages + " messages) for " + Session.PlayerName(fromPlayer));
            }
        }

        void OnPortraitsFile(Dictionary<string, string> v, int fromPlayer)
        {
            string hash = Value(v, "h");
            PortraitWant want;
            if (!_portraitWants.TryGetValue(hash, out want) || !_portraitParts.Expects(hash)) return;   // not asked for here (another copy's answer)
            string refused = _portraitParts.Add(hash, Value(v, "kind"), PortraitInt(v, "part"), PortraitInt(v, "parts"), PortraitInt(v, "size"), Value(v, "fh"), Value(v, "data"));
            if (refused != null) { PortraitsSay("refused-" + hash, "portrait '" + want.Id + "' from " + Session.PlayerName(fromPlayer) + " refused: " + refused); return; }
            byte[][] files = _portraitParts.Take(hash);
            if (files == null) return;
            _portraitWants.Remove(hash);
            bool write;
            string target = PortraitRules.ChooseFolder(want.Id, hash, PortraitFolderExists, PortraitState, out write);
            if (target == null) { PortraitsSay("no-folder-" + hash, "portrait '" + want.Id + "' from " + Session.PlayerName(fromPlayer) + " not stored: its id and " + PortraitRules.CoopId(hash) + " are both taken here by other pictures"); return; }
            if (write)
            {
                string failed = PortraitRules.WriteSet(PortraitRoot, target, _portraitNames, files);
                if (failed != null) { PortraitsSay("write-" + hash, "portrait '" + want.Id + "' from " + Session.PlayerName(fromPlayer) + " not stored: " + failed); return; }
                Log("Co-op: stored portrait '" + want.Id + "' from " + Session.PlayerName(fromPlayer) + " in " + PortraitRules.FolderFor(PortraitRoot, target) + " (" + (files.Sum(f => (long)f.Length) / 1024) + " KB)");
            }
            foreach (string unitId in want.Units)
            {
                UnitEntityData unit = PortraitUnit(unitId);
                if (unit != null) PointPortraitAt(unit, target, "picture from " + Session.PlayerName(fromPlayer) + "'s copy");
            }
            _portraitsCheckAt = -1000f;   // list again soon
        }

        string BotPortraits(string[] w)
        {
            if (w[0] != "portraits") return null;
            if (!PortraitsUsable()) return "fail: custom portraits are not compared (see the log)";
            if (w.Length > 1 && w[1] == "check") { _portraitsCheckAt = -1000f; _portraitsHaveAt = -1000f; foreach (PortraitWant want in _portraitWants.Values) want.AskedAt = -1000f; }
            var lines = new List<string>();
            foreach (UnitEntityData u in Game.Instance.Player.AllCharacters)
            {
                string id = CustomPortraitId(u);
                if (id == null) { lines.Add(u.CharacterName + "=game portrait"); continue; }
                string state = PortraitState(id);
                lines.Add(u.CharacterName + "=" + id + (state == PortraitLacking ? " (no files here)" : state == PortraitOwnOnly ? " (files here, not sendable)" : " (files " + state.Substring(0, 8) + ")"));
            }
            return "ok: " + string.Join("; ", lines.ToArray()) + "; fetching " + _portraitWants.Count + ", to send " + _portraitOutbox.Count;
        }
#endif
        #endregion
    }
}

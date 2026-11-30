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
        //
        // Issue #157 (when the hashes are made, not what is compared or sent): portrait files are read and hashed on one
        // background worker (PortraitHashQueue in src/PortraitHash.cs; it sees paths and bytes only). Until a file's hash
        // is in, PortraitState answers PortraitPending: the character is left out of "portraits.have" for that round, a
        // "portraits.have" from another copy that needs the answer is kept and looked at again when the hashes are in
        // (so is a received picture whose target folder is still being read), and the list goes out as soon as they
        // are. The game's three blank images are encoded one per frame (EncodeToPNG must stay on the main thread) and
        // hashed on the worker; until then the part is not usable and a "portraits.have" is kept the same way. A round
        // in which no file and no portrait id changed builds no message and no signature text.

        const float PortraitsCheckSeconds = 5f, PortraitsResendSeconds = 120f, PortraitsAskAgainSeconds = 45f, PortraitsAnswerAgainSeconds = 30f;
        const int PortraitsMaxAsks = 3, PortraitsBulkPerFrame = 2, PortraitsMaxOutbox = 1500;
        /// <summary>PortraitState: no usable picture here (no folder, a missing file, or only the game's blank images).</summary>
        const string PortraitLacking = "";
        /// <summary>PortraitState: a picture of this copy's own that is not sent (too large, not PNG/JPEG, unsafe id).</summary>
        const string PortraitOwnOnly = "x";
        /// <summary>PortraitState: a file of this folder is still being read in the background (#157); ask again soon. Never sent.</summary>
        const string PortraitPending = "?";

        class PortraitWant { public string Id; public string Hash; public readonly HashSet<string> Units = new HashSet<string>(); public float AskedAt = -1000f; public int Asks; public int From; }
        /// <summary>One portrait folder as last looked at: the three files' sizes and times, and the state they gave (null: work it out again).</summary>
        class PortraitFolderState { public string Folder; public readonly string[] Paths = new string[3]; public readonly long[] Lengths = new long[3]; public readonly DateTime[] Times = new DateTime[3]; public string State; public int Version; }
        /// <summary>A complete picture that arrived while its target folder here was still being read.</summary>
        class PortraitArrived { public PortraitWant Want; public string Hash; public byte[][] Files; public int From; }

        readonly Dictionary<string, float> _portraitsSaidAt = new Dictionary<string, float>();
        readonly Dictionary<string, PortraitWant> _portraitWants = new Dictionary<string, PortraitWant>();   // by set hash
        readonly PortraitRules.Assembler _portraitParts = new PortraitRules.Assembler();
        readonly Queue<KeyValuePair<string, Dictionary<string, string>>> _portraitOutbox = new Queue<KeyValuePair<string, Dictionary<string, string>>>();
        readonly Dictionary<string, float> _portraitAnsweredAt = new Dictionary<string, float>();
        readonly PortraitHashQueue _portraitHash = new PortraitHashQueue();
        readonly Dictionary<string, PortraitFolderState> _portraitStates = new Dictionary<string, PortraitFolderState>();
        readonly Dictionary<int, Dictionary<string, string>> _portraitsHeld = new Dictionary<int, Dictionary<string, string>>();   // by sender: a "portraits.have" to look at again
        readonly List<PortraitArrived> _portraitsArrived = new List<PortraitArrived>();
        readonly List<string> _portraitRows = new List<string>();   // unit, id, state for each listed character (reused every round)
        bool _portraitSawPending, _portraitsPrintValid;
        ulong _portraitsPrint;
        int _portraitsSetupStep, _portraitsSkippedRounds;
        float _portraitsSetupAt;
        string[] _portraitNamesFound;
        byte[][] _portraitBlankPng;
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
            _portraitsHeld.Clear(); _portraitsArrived.Clear(); _portraitsPrintValid = false;
        }

        /// <summary>
        /// The game's file names (validated) and the hashes of its blank base images are known. Without both the copying
        /// stays off: a blank folder taken for a real picture would replace a good portrait with a blank one.
        /// PortraitsSetupTick finds them, over a few frames (#157).
        /// </summary>
        bool PortraitsUsable() { return _portraitsUsable; }

        /// <summary>
        /// One step per call until the set-up is over: the file names and the first blank image, then one blank image
        /// per call (the PNG encoding is the expensive part and must run here), then wait for the worker's three hashes.
        /// sync (the bot, outside a session): hash here instead of waiting.
        /// </summary>
        void PortraitsSetupTick(bool sync)
        {
            if (_portraitsSetUp) return;
            try
            {
                CharGenRoot gen = BlueprintRoot.Instance.CharGen;
                float now = Time.realtimeSinceStartup;
                if (_portraitsSetupStep == 0)
                {
                    string format = gen.PortraitsFormat ?? "";
                    var names = new[] { gen.PortraitSmallName + format, gen.PortraitMediumName + format, gen.PortraitBigName + format };
                    if (names.Any(n => !PortraitRules.IsSafeFileName(n)) || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != 3)
                    {
                        _portraitsSetUp = true;
                        Log("Co-op: custom portraits are not copied: unexpected portrait file names " + string.Join(", ", names));
                        return;
                    }
                    _portraitNamesFound = names; _portraitBlankPng = new byte[3][]; _portraitsSetupStep = 1; _portraitsSetupAt = now;
                }
                if (_portraitsSetupStep <= 3)
                {
                    int k = _portraitsSetupStep - 1;
                    Sprite blank = k == 0 ? gen.BasePortraitSmall : k == 1 ? gen.BasePortraitMedium : gen.BasePortraitBig;
                    _portraitBlankPng[k] = ImageConversion.EncodeToPNG(blank.texture);
                    if (!sync) _portraitHash.RequestBytes("blank" + k, _portraitBlankPng[k]);
                    _portraitsSetupStep++; _portraitsSetupAt = now;
                    return;
                }
                // The worker's hashes; after five seconds without them (or when one failed) they are made here, as before #157.
                bool late = sync || now - _portraitsSetupAt > 5f;
                var blanks = new string[3];
                for (int k = 0; k < 3; k++)
                {
                    string h;
                    bool there = _portraitHash.TryBytes("blank" + k, out h);
                    if (there && h != null) blanks[k] = h;
                    else if (there || late) blanks[k] = PortraitRules.Sha1(_portraitBlankPng[k]);
                    else return;
                }
                _portraitNames = _portraitNamesFound; _portraitBlankHashes = blanks; _portraitBlankPng = null;
                _portraitsUsable = true; _portraitsSetUp = true; _portraitsCheckAt = -1000f;
                Log("Co-op: custom portraits are compared with the others (" + string.Join(", ", _portraitNames) + " in " + CustomPortraitsManager.PortraitsRootFolderPath + ")");
            }
            catch (Exception ex) { _portraitsSetUp = true; _portraitBlankPng = null; Log("Co-op: custom portraits are not copied: " + ex.Message); }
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

        /// <summary>
        /// The content hash of portrait folder id here, or PortraitLacking, or PortraitOwnOnly, or PortraitPending while
        /// a file is read in the background (then _portraitSawPending is set too). The three files are looked at every
        /// time (size and time); the hashes come from the worker, and an unchanged folder's answer is kept.
        /// </summary>
        string PortraitState(string id)
        {
            PortraitFolderState c;
            if (!_portraitStates.TryGetValue(id, out c))
            {
                if (_portraitStates.Count > 200) _portraitStates.Clear();
                c = new PortraitFolderState { Folder = PortraitRules.FolderFor(PortraitRoot, id) };
                if (c.Folder != null) for (int k = 0; k < 3; k++) c.Paths[k] = Path.Combine(c.Folder, _portraitNames[k]);
                _portraitStates[id] = c;
            }
            if (c.Folder == null) return PortraitOwnOnly;
            if (!Directory.Exists(c.Folder)) { c.State = null; return PortraitLacking; }
            bool same = c.State != null;
            for (int k = 0; k < 3; k++)
            {
                long length; DateTime time;
                try
                {
                    var info = new FileInfo(c.Paths[k]);
                    if (!info.Exists) { c.State = null; return PortraitLacking; }   // the game fills a missing file with its blank image
                    length = info.Length; time = info.LastWriteTimeUtc;
                }
                catch (Exception) { c.State = null; return PortraitOwnOnly; }
                if (length != c.Lengths[k] || time != c.Times[k]) { same = false; c.Lengths[k] = length; c.Times[k] = time; }
            }
            if (same && c.Version == _portraitHash.Version) return c.State;
            var hashes = new List<string>(3);
            bool own = false, pending = false, again = false;
            for (int k = 0; k < 3; k++)
            {
                PortraitFileHash f = _portraitHash.Look(c.Paths[k], c.Lengths[k], c.Times[k]);
                if (f == null) { pending = true; continue; }
                if (f.Error != "") again = true;   // unreadable just now: not kept, so the queue's retry is reached
                if (!f.Image) own = true;
                hashes.Add(f.Hash);
            }
            string state = pending ? PortraitPending : own ? PortraitOwnOnly : hashes.SequenceEqual(_portraitBlankHashes) ? PortraitLacking : (PortraitRules.SetHash(hashes) ?? PortraitOwnOnly);
            if (pending) _portraitSawPending = true;
            c.State = pending || again ? null : state;
            c.Version = _portraitHash.Version;
            return state;
        }

        static ulong PortraitPrint(ulong print, string text)
        {
            if (text != null) for (int i = 0; i < text.Length; i++) { print ^= text[i]; print *= 1099511628211UL; }
            print ^= 0xFFFF; print *= 1099511628211UL;   // a separator, so "ab","c" and "a","bc" differ
            return print;
        }

        /// <summary>
        /// The background hashes are in: first the pictures that arrived meanwhile, then the lists from other copies
        /// that could not be answered. Either may be kept once more if another folder turns out to need reading.
        /// </summary>
        void PortraitsReplay()
        {
            if (_portraitsArrived.Count > 0)
            {
                List<PortraitArrived> arrived = _portraitsArrived.ToList();
                _portraitsArrived.Clear();
                foreach (PortraitArrived a in arrived)
                {
                    try { PortraitsStore(a); }
                    catch (Exception ex) { PortraitsSay("failed-store", "a received portrait was not stored: " + ex.Message); }
                }
            }
            if (_portraitsHeld.Count > 0)
            {
                List<KeyValuePair<int, Dictionary<string, string>>> held = _portraitsHeld.ToList();
                _portraitsHeld.Clear();
                foreach (KeyValuePair<int, Dictionary<string, string>> h in held)
                {
                    try { OnPortraitsHave(h.Value, h.Key); }
                    catch (Exception ex) { PortraitsSay("failed-portraits.have", "portrait message 'portraits.have' failed: " + ex.Message); }
                }
            }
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
            if (_portraitHash.Drain() > 0) _portraitsCheckAt = -1000f;   // #157: hashes came in from the worker: list again now
            if (!InGame || (session.Mode == SessionMode.Client && !session.Welcomed)) return;
            if (!_portraitsSetUp) { PortraitsSetupTick(false); return; }   // #157: one step a frame
            if (!_portraitsUsable) return;
            if ((_portraitsHeld.Count > 0 || _portraitsArrived.Count > 0) && _portraitHash.Pending == 0) PortraitsReplay();
            float now = Time.realtimeSinceStartup;
            if (now - _portraitsCheckAt < PortraitsCheckSeconds) return;
            _portraitsCheckAt = now;

            // Who has which picture, as (unit, id, state) rows and one number over them. A character whose files are
            // still being read is left out this round; the round after the hashes are in follows at once (above).
            _portraitRows.Clear();
            ulong print = 14695981039346656037UL;
            int n = 0;
            foreach (UnitEntityData u in Game.Instance.Player.AllCharacters)
            {
                string id = CustomPortraitId(u);
                if (id == null || !PortraitRules.IsSafeId(id)) continue;
                string state = PortraitState(id);
                if (state == PortraitPending) continue;
                string unitId = HostId(u);
                _portraitRows.Add(unitId); _portraitRows.Add(id); _portraitRows.Add(state);
                print = PortraitPrint(PortraitPrint(PortraitPrint(print, unitId), id), state);
                if (++n >= 64) break;
            }
            if (!_portraitsPrintValid || print != _portraitsPrint || now - _portraitsHaveAt > PortraitsResendSeconds)
            {
                var v = new Dictionary<string, string>();
                for (int i = 0; i < n; i++)
                {
                    string ni = i.ToString(CultureInfo.InvariantCulture);
                    v["u" + ni] = _portraitRows[3 * i]; v["p" + ni] = _portraitRows[3 * i + 1]; v["h" + ni] = _portraitRows[3 * i + 2];
                }
                v["n"] = n.ToString(CultureInfo.InvariantCulture);
                _portraitsPrint = print; _portraitsPrintValid = true; _portraitsLastHave = "sent"; _portraitsHaveAt = now;
                Session.SendGame("portraits.have", v);
            }
            else _portraitsSkippedRounds++;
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
            if (!InGame || !Mirroring || !FeatureSwitches.On(FeatureSwitches.Portraits)) return true;
            if (!PortraitsUsable())
            {
                // #157: the set-up takes a few frames now. A list that comes in before it is over is looked at when it is.
                if (!_portraitsSetUp && topic == "portraits.have") _portraitsHeld[fromPlayer] = v;
                return true;
            }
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
            _portraitsHeld.Remove(fromPlayer);   // a newer list replaces one that was kept
            bool hold = false;
            int n = Math.Min(PortraitInt(v, "n"), 64);
            for (int i = 0; i < n; i++)
            {
                string ni = i.ToString(CultureInfo.InvariantCulture);
                string unitId = Value(v, "u" + ni), id = Value(v, "p" + ni), hash = Value(v, "h" + ni);
                if (!PortraitRules.IsSafeId(id) || !PortraitRules.IsHash(hash)) continue;   // the sender has nothing to send for it
                UnitEntityData unit = PortraitUnit(unitId);
                if (unit == null) continue;
                string localId = CustomPortraitId(unit);
                _portraitSawPending = false;
                string local = localId == null ? PortraitLacking : PortraitState(localId);
                if (local == PortraitPending) { hold = true; continue; }   // #157: this copy's own files are still being read
                if (local == hash) continue;
                // The host's copy is the truth: a client follows the host's picture. The host takes a client's picture
                // only for a custom portrait of its own that it has no files for.
                if (host && (localId == null || local != PortraitLacking)) continue;
                bool write;
                string target = PortraitRules.ChooseFolder(id, hash, PortraitFolderExists, PortraitState, out write);
                if (_portraitSawPending) { hold = true; continue; }   // #157: a folder it might already be in is still being read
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
            if (hold) _portraitsHeld[fromPlayer] = v;   // looked at again when the hashes are in (PortraitsReplay)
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
                List<string> fileHashes = files.Select(PortraitRules.Sha1).ToList();   // once per file (#157; it was twice)
                if (PortraitRules.SetHash(fileHashes) != hash || files.Any(f => !PortraitRules.LooksLikeImage(f))) continue;   // changed meanwhile
                int messages = files.Sum(f => PortraitRules.PartsFor(f.Length));
                if (_portraitOutbox.Count + messages > PortraitsMaxOutbox) { PortraitsSay("outbox", "portrait sending is busy; '" + id + "' is sent on a later request"); continue; }
                _portraitAnsweredAt[hash] = now;
                for (int k = 0; k < 3; k++)
                {
                    List<string> parts = PortraitRules.Split(files[k]);
                    string fileHash = fileHashes[k];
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
            PortraitsStore(new PortraitArrived { Want = want, Hash = hash, Files = files, From = fromPlayer });
        }

        /// <summary>A complete picture: choose its folder, write it if it is not here yet, point its characters at it.</summary>
        void PortraitsStore(PortraitArrived a)
        {
            PortraitWant want = a.Want; string hash = a.Hash; byte[][] files = a.Files; int fromPlayer = a.From;
            bool write;
            _portraitSawPending = false;
            string target = PortraitRules.ChooseFolder(want.Id, hash, PortraitFolderExists, PortraitState, out write);
            if (_portraitSawPending)
            {
                // #157: a folder it might already be in is still being read; decide when the hashes are in (PortraitsReplay).
                if (_portraitsArrived.Count < 8) _portraitsArrived.Add(a);
                else PortraitsSay("arrived-full", "portrait '" + want.Id + "' from " + Session.PlayerName(fromPlayer) + " not stored: too many pictures wait for this copy's files to be read; it is asked for again");
                return;
            }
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
            for (int i = 0; i < 6 && !_portraitsSetUp; i++) PortraitsSetupTick(true);   // the bot does not wait for the frames and the worker (#157)
            if (!PortraitsUsable()) return "fail: custom portraits are not compared (see the log)";
            _portraitHash.Drain();
            if (w.Length > 1 && w[1] == "check") { _portraitsCheckAt = -1000f; _portraitsHaveAt = -1000f; foreach (PortraitWant want in _portraitWants.Values) want.AskedAt = -1000f; }
            var lines = new List<string>();
            foreach (UnitEntityData u in Game.Instance.Player.AllCharacters)
            {
                string id = CustomPortraitId(u);
                if (id == null) { lines.Add(u.CharacterName + "=game portrait"); continue; }
                string state = PortraitState(id);
                lines.Add(u.CharacterName + "=" + id + (state == PortraitLacking ? " (no files here)" : state == PortraitOwnOnly ? " (files here, not sendable)" : state == PortraitPending ? " (files here, still being read)" : " (files " + state.Substring(0, 8) + ")"));
            }
            return "ok: " + string.Join("; ", lines.ToArray()) + "; fetching " + _portraitWants.Count + ", to send " + _portraitOutbox.Count
                + "; " + _portraitHash.Describe() + ", " + _portraitsSkippedRounds + " round(s) without a change, " + _portraitsHeld.Count + " list(s) and " + _portraitsArrived.Count + " picture(s) kept for later";
        }
#endif
        #endregion
    }
}

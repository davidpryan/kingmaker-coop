using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.Items;
using KingmakerCoop.Net;
using UnityEngine;
#if !COOP_STUBS
using Kingmaker.Blueprints.Items.Components;
using Kingmaker.Stores;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "dlcsave" part. Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // 1. DLC. What the game itself does (2.1.7b, read from its code): DlcRoot.DlcData.Enabled caches the answer of
    //    AddPremiumReward.IsDlcEnabled(steam, gog, discord, epic ids). That asks only the store the copy was detected
    //    as (StoreManager.Store; Steam unless GOG/Epic/Discord marker files are found), and for Steam it is
    //    SteamManager.Initialized && SteamApps.BIsDlcInstalled(app): owned AND installed (a DLC unticked under the
    //    game's Properties > DLC in Steam reads as off). Nothing on disk is checked. The game drops the cache when a
    //    store signs in after the main menu has subscribed (MainMenu.Initialize), and an earlier read stays cached.
    //    This copy's list is now read when asked (no permanent cache before the store is ready), checked against Steam
    //    directly, the game's cache is reset when it disagrees, and how each DLC was decided is logged and exchanged
    //    ("dlcsave.dlc"), so the warning in the mod window says why a DLC is off and what that changes.
    //    What a DLC difference changes, from the game's own checks: DLC campaigns (SaveInfo.CampaignDLC: Varnhold's
    //    Lot, Beneath the Stolen Lands) cannot be loaded without the DLC (the Load menu refuses; the mod now refuses
    //    too); character creation and level-up hide DLC races, classes, portraits and spells; camp roles and kingdom
    //    buildings can be DLC-locked; and an item with ItemDlcRestriction is made as its stand-in (ChangeTo) when
    //    created on a copy without the DLC - so a client copying the host's DLC item got the stand-in, every
    //    belongings tick added one more and removed it again, and the state check never matched. A client now adds the
    //    host's item as it is (as loading the host's save would give it).
    // 2. Blueprints this game does not have (a mod only the host has): skipped with one line each, remembered so the
    //    game is not asked again, and counted as matching in this client's state check (items, story flags), so a
    //    difference nothing can fix does not lead to catch-ups or reloads for ever.
    // 3. Co-op saves: the game writes a fresh copy of the SaveInfo it was asked to save (SaveRoutine: new SaveInfo,
    //    PrepareSave on the copy), so the one the mod holds never gets a file name. The copy is followed (hook after
    //    PrepareSave), and the tidy-up looks for the file by that copy, by name in the save list, for a bounded time.
    public partial class GameBridge
    {
        #region dlcsave
        // ---------------------------------------------------------------- 1. which DLC this copy has, and why

        List<string> _dlcsaveList;
        bool _dlcsaveSettled;
        float _dlcsaveReadAt = -999f;
        string _dlcsaveSaid = "", _dlcsaveStore = "";
        readonly SortedDictionary<string, string> _dlcsaveWhy = new SortedDictionary<string, string>(StringComparer.Ordinal);
        const float DlcsaveRereadSeconds = 5f;

        /// <summary>This copy's DLC list (see Dlcs). Read again every few seconds until the store is ready.</summary>
        int _dlcsaveVersion;   // rises with every DlcsaveRead

        List<string> DlcsaveDlcs()
        {
            if (_dlcsaveList == null || (!_dlcsaveSettled && Time.realtimeSinceStartup - _dlcsaveReadAt >= DlcsaveRereadSeconds)) DlcsaveRead();
            return _dlcsaveList == null ? new List<string>() : new List<string>(_dlcsaveList);
        }

        /// <summary>Why each DLC is on or off here, one "Name: reason" per entry.</summary>
        List<string> DlcsaveReasons() { return _dlcsaveWhy.Select(kv => kv.Key + ": " + kv.Value).ToList(); }

#if !COOP_STUBS
        static readonly System.Reflection.FieldInfo DlcsaveEnabledField = typeof(DlcRoot.DlcData).GetField("m_Enabled", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        static readonly System.Reflection.FieldInfo DlcsaveSteamInstance = typeof(SteamManager).GetField("s_instance", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);

        /// <summary>
        /// True once the game's SteamManager exists and SteamAPI.Init succeeded. SteamManager.Instance would create
        /// one if none exists (and so start Steam a second time later), so the private s_instance is looked at first.
        /// </summary>
        static bool DlcsaveSteamReady()
        {
            try
            {
                if (DlcsaveSteamInstance == null || DlcsaveSteamInstance.GetValue(null) as UnityEngine.Object == null) return false;
                return SteamManager.Initialized;
            }
            catch (Exception) { return false; }
        }

        static IEnumerable<KeyValuePair<string, DlcRoot.DlcData>> DlcsaveEntries(DlcRoot root)
        {
            foreach (DlcType type in Enum.GetValues(typeof(DlcType)))
            {
                if (type == DlcType.None) continue;
                DlcRoot.DlcData data = null;
                try { data = root.Get(type); } catch (Exception) { }
                if (data != null && data != DlcRoot.DlcData.None) yield return new KeyValuePair<string, DlcRoot.DlcData>(type.ToString(), data);
            }
            if (root.BloodOnCharacterDLC != null) yield return new KeyValuePair<string, DlcRoot.DlcData>("BloodOnCharacter", root.BloodOnCharacterDLC);
        }
#endif

        void DlcsaveRead()
        {
            var list = new List<string>();
            _dlcsaveWhy.Clear();
            bool ready = true;
#if !COOP_STUBS
            try
            {
                DlcRoot root = BlueprintRoot.Instance != null ? BlueprintRoot.Instance.DlcSettings : null;
                if (root == null) { _dlcsaveReadAt = Time.realtimeSinceStartup; return; }   // blueprints not loaded yet: ask again later
                StoreType store = StoreManager.Store;
                bool steam = store == StoreType.Steam, steamReady = steam && DlcsaveSteamReady();
                ready = !steam || steamReady;
                _dlcsaveStore = store + (steam ? (steamReady ? " (signed in)" : " (not ready yet)") : "");
                foreach (var kv in DlcsaveEntries(root))
                {
                    DlcRoot.DlcData data = kv.Value;
                    bool on = data.Enabled;
                    string why;
                    if (steam && data.SteamDLC != 0)
                    {
                        if (!steamReady) why = (on ? "on" : "off") + " for now: Steam is not ready yet, asked again later";
                        else
                        {
                            var app = new Steamworks.AppId_t(data.SteamDLC);
                            bool owned = Steamworks.SteamApps.BIsSubscribedApp(app), installed = Steamworks.SteamApps.BIsDlcInstalled(app);
                            string reset = "";
                            if (installed != on)
                            {
                                // The game's answer was cached before Steam had signed in (or the DLC changed since): ask it again.
                                data.ResetCache();
                                bool again = data.Enabled;
                                reset = "; the game's earlier answer (" + (on ? "on" : "off") + ") was out of date, asked again: " + (again ? "on" : "off");
                                on = again;
                            }
                            string id = "Steam DLC " + data.SteamDLC.ToString(System.Globalization.CultureInfo.InvariantCulture);
                            why = on ? "on (" + id + " owned and installed" + reset + ")"
                                : owned ? "off: " + id + " is owned by this Steam account but not installed (Steam > Library > Pathfinder: Kingmaker > Properties > DLC: tick it" + reset + ")"
                                : "off: " + id + " is not owned by this Steam account" + reset;
                        }
                    }
                    else why = (on ? "on" : "off") + " (the game's answer for store " + store + (steam ? ", no Steam id" : "") + ")";
                    if (on) list.Add(kv.Key);
                    _dlcsaveWhy[kv.Key] = why;
                }
            }
            catch (Exception ex)
            {
                Once("net-dlc", "Co-op: could not list this game's DLC (" + ex.Message + "); DLC will not be compared");
                ready = true;
            }
#endif
            list.Sort(StringComparer.Ordinal);
            _dlcsaveList = list;
            _dlcsaveSettled = ready;
            _dlcsaveVersion++;   // #152: the only place that changes the list, the reasons or "settled"
            _dlcsaveReadAt = Time.realtimeSinceStartup;
            string said = "Co-op: DLC enabled here: " + (list.Count == 0 ? "none" : string.Join(", ", list.ToArray()))
                + (_dlcsaveStore == "" ? "" : " [store " + _dlcsaveStore + "]") + (_dlcsaveWhy.Count == 0 ? "" : " - " + string.Join("; ", DlcsaveReasons().ToArray()));
            if (said != _dlcsaveSaid) { _dlcsaveSaid = said; Log(said); }
        }

#if !COOP_STUBS
        // ---- the exchange: a client sends its list and reasons once joined (and again when they change); the host
        // answers with its own. Each side words the warning for the side that lacks something.
        const string DlcsaveTopic = "dlcsave.dlc";
        string _dlcsaveSentKey;
        int _dlcsaveSentVersion = -1;
        List<string> _dlcsaveHostList;

        void DlcsaveTick(Session session)
        {
            if (session == null) return;
            if (session.Mode != SessionMode.Client || !session.Welcomed) { _dlcsaveSentKey = null; if (session.Mode == SessionMode.Offline) _dlcsaveHostList = null; return; }
            // #152: this runs every frame on a joined client. The list is read again as DlcsaveDlcs does (every few
            // seconds until the store is ready), but the key's strings (two joins, one text per DLC, about 3 KB a
            // frame) are only built when a read happened since the last one sent.
            if (_dlcsaveList == null || (!_dlcsaveSettled && Time.realtimeSinceStartup - _dlcsaveReadAt >= DlcsaveRereadSeconds)) DlcsaveRead();
            if (_dlcsaveSentKey != null && _dlcsaveSentVersion == _dlcsaveVersion) return;
            List<string> mine = DlcsaveDlcs();
            _dlcsaveSentVersion = _dlcsaveVersion;
            string key = string.Join(",", mine.ToArray()) + "|" + _dlcsaveSettled + "|" + string.Join("\n", DlcsaveReasons().ToArray());
            if (key == _dlcsaveSentKey) return;
            _dlcsaveSentKey = key;
            session.SendGame(DlcsaveTopic, DlcsaveValues(mine));
            if (_dlcsaveHostList != null) DlcsaveWarn(session, "this copy", _dlcsaveHostList, mine, DlcsaveReasons(), false);
        }

        Dictionary<string, string> DlcsaveValues(List<string> list)
        {
            return new Dictionary<string, string>
            {
                { "list", string.Join(",", list.ToArray()) },
                { "why", string.Join("\n", DlcsaveReasons().ToArray()) },
                { "store", _dlcsaveStore },
                { "settled", _dlcsaveSettled ? "1" : "0" },
            };
        }

        static List<string> DlcsaveSplit(string list)
        {
            return (list ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        }

        bool OnDlcsaveMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != DlcsaveTopic) return false;
            List<string> theirs = DlcsaveSplit(Value(v, "list"));
            List<string> why = (Value(v, "why") ?? "").Split('\n').Where(x => x.Trim().Length > 0).ToList();
            if (Session.Mode == SessionMode.Host)
            {
                string who = Session.PlayerName(fromPlayer);
                Log("Co-op: " + who + "'s DLC as its game reads them: " + (theirs.Count == 0 ? "none" : string.Join(", ", theirs.ToArray()))
                    + " [store " + Value(v, "store") + (Value(v, "settled") == "1" ? "" : ", not settled yet") + "]" + (why.Count == 0 ? "" : " - " + string.Join("; ", why.ToArray())));
                ScenesetsPlayerDlc(fromPlayer, theirs);   // thread "scenesets": DLC scenes only from the DLC every copy has
                List<string> mine = DlcsaveDlcs();
                DlcsaveWarn(Session, who, mine, theirs, why, true);
                Session.SendGame(DlcsaveTopic, DlcsaveValues(mine));   // every client gets it; each compares with its own
            }
            else if (Session.Mode == SessionMode.Client && fromPlayer == Session.HostId)
            {
                _dlcsaveHostList = theirs;
                DlcsaveWarn(Session, "this copy", theirs, DlcsaveDlcs(), DlcsaveReasons(), false);
            }
            return true;
        }

        /// <summary>
        /// One warning line per player (replaced when it changes) saying which DLC the host and that player do not
        /// share, why the player's game says so, and what differs. hostSide: written on the host about player `who`.
        /// </summary>
        void DlcsaveWarn(Session session, string who, List<string> hostList, List<string> theirList, List<string> theirWhy, bool hostSide)
        {
            List<string> warnings = session.Warnings;
            if (warnings == null) return;
            string tag = "DLC (" + who + "): ";
            var onlyHost = hostList.Where(x => !theirList.Contains(x)).ToList();
            var onlyThem = theirList.Where(x => !hostList.Contains(x)).ToList();
            bool had = warnings.RemoveAll(x => x != null && x.StartsWith(tag, StringComparison.Ordinal)) > 0;
            string them = hostSide ? who + "'s copy" : "this copy";
            if (onlyHost.Count == 0 && onlyThem.Count == 0)
            {
                bool earlier = had || warnings.Any(x => x != null && x.Contains("DLC only") && (hostSide ? x.StartsWith(who + " differs", StringComparison.Ordinal) : true));
                if (earlier)
                {
                    string same = tag + "read again, " + them + " has the same DLC as the host after all (" + (hostList.Count == 0 ? "none" : string.Join(", ", hostList.ToArray())) + "); the earlier DLC warning no longer applies.";
                    if (warnings.Count < 20) warnings.Add(same);
                    DlcsaveSay("same-" + who, "Co-op: " + same);
                }
                return;
            }
            var parts = new List<string>();
            if (onlyHost.Count > 0)
            {
                var reasons = theirWhy.Where(r => onlyHost.Any(d => r.StartsWith(d + ":", StringComparison.Ordinal))).ToList();
                parts.Add(them + " lacks " + string.Join(", ", onlyHost.ToArray()) + (reasons.Count > 0 ? " (" + (hostSide ? "its" : "this") + " game says: " + string.Join("; ", reasons.ToArray()) + ")" : "")
                    + ". There: " + DlcRules.Differs(onlyHost));
            }
            if (onlyThem.Count > 0)
                parts.Add(them + " has " + string.Join(", ", onlyThem.ToArray()) + " that the host lacks. On the host: " + DlcRules.Differs(onlyThem));
            string text = tag + string.Join(". ", parts.ToArray()) + ".";
            if (warnings.Count < 20) warnings.Add(text);
            DlcsaveSay("differs-" + who + "|" + text, "Co-op: WARNING " + text);
        }
#endif

        // ---- rate-limited lines: each distinct text once, and at most 40 of this part's lines in all
        readonly HashSet<string> _dlcsaveSaidKeys = new HashSet<string>(StringComparer.Ordinal);
        void DlcsaveSay(string key, string text)
        {
            if (!_dlcsaveSaidKeys.Add(key)) return;
            if (_dlcsaveSaidKeys.Count <= 40) Log(text);
            else if (_dlcsaveSaidKeys.Count == 41) Log("Co-op: more DLC and missing-blueprint notes are not logged");
        }

        // ---------------------------------------------------------------- 2. blueprints this game does not have

        readonly HashSet<string> _dlcsaveMissing = new HashSet<string>(StringComparer.Ordinal);
        readonly Dictionary<string, int> _dlcsaveMissingItems = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, string> _dlcsaveMissingFlags = new Dictionary<string, string>(StringComparer.Ordinal);
        const string DlcsaveMissingHint = "a mod or game version the host has and this copy does not";

        /// <summary>
        /// The blueprint of this guid if this game has one of type T; else null, said once per guid and remembered (the
        /// game's own lookup logs "Cannot find blueprint" each time, and its generic form throws on a wrong type).
        /// </summary>
        T DlcsaveBlueprint<T>(string guid, string what) where T : BlueprintScriptableObject
        {
            if (string.IsNullOrEmpty(guid) || _dlcsaveMissing.Contains(guid)) return null;
#if !COOP_STUBS
            BlueprintScriptableObject found;
            try { found = ResourcesLibrary.TryGetBlueprint(guid); }
            catch (Exception ex) { Once("dlcsave-lib", "Co-op: blueprints cannot be looked up right now (" + ex.Message + ")"); return null; }   // library not loaded: not remembered
            T typed = found as T;
            if (typed != null) return typed;
            _dlcsaveMissing.Add(guid);
            DlcsaveSay("missing-" + guid, "Co-op: the host's " + what + " " + guid + (found == null ? " does not exist in this game" : " is a " + found.GetType().Name + " here") + "; skipped (" + DlcsaveMissingHint + ")");
            return null;
#else
            return ResourcesLibrary.TryGetBlueprint<T>(guid);
#endif
        }

        BlueprintItem DlcsaveItem(string guid, string what) { return DlcsaveBlueprint<BlueprintItem>(guid, what); }

        /// <summary>Client, start of ApplyInventory: the host items missing here are noted afresh each time.</summary>
        void DlcsaveBeginInventory() { _dlcsaveMissingItems.Clear(); }
        void DlcsaveMissingItem(string guid, int hostCount) { if (Session != null && Session.Mode == SessionMode.Client) _dlcsaveMissingItems[guid] = hostCount; }

        /// <summary>Client, state check: the host's count for each item this game has no blueprint for.</summary>
        void DlcsaveDigestItems(Dictionary<string, int> items)
        {
            if (items == null || Session == null || Session.Mode != SessionMode.Client) return;
            foreach (var kv in _dlcsaveMissingItems) if (!items.ContainsKey(kv.Key)) items[kv.Key] = kv.Value;
        }

        void DlcsaveBeginFlags() { _dlcsaveMissingFlags.Clear(); }

        BlueprintUnlockableFlag DlcsaveFlag(string guid, string hostValue)
        {
            var flag = DlcsaveBlueprint<BlueprintUnlockableFlag>(guid, "story flag");
            if (flag == null && Session != null && Session.Mode == SessionMode.Client && !string.IsNullOrEmpty(guid)) _dlcsaveMissingFlags[guid] = hostValue ?? "";
            return flag;
        }

        /// <summary>Client, GetFlags: host flags missing here count as set to the host's value (nothing could set them).</summary>
        void DlcsaveFlagsHere(Dictionary<string, string> flags)
        {
            if (flags == null || Session == null || Session.Mode != SessionMode.Client) return;
            foreach (var kv in _dlcsaveMissingFlags) if (!flags.ContainsKey(kv.Key)) flags[kv.Key] = kv.Value;
        }

        /// <summary>Client, state check: the same for story.flags (entries "guid=value", kept sorted).</summary>
        void DlcsaveDigestFlags(List<string> flags)
        {
            if (flags == null || _dlcsaveMissingFlags.Count == 0 || Session == null || Session.Mode != SessionMode.Client) return;
            foreach (var kv in _dlcsaveMissingFlags)
                if (!flags.Any(x => x.StartsWith(kv.Key + "=", StringComparison.Ordinal))) flags.Add(kv.Key + "=" + kv.Value);
            flags.Sort(StringComparer.Ordinal);
        }

        /// <summary>
        /// Add copies of the host's item. On a client without the item's DLC the game would make its stand-in instead
        /// (ItemsEntityFactory.CreateEntity checks ItemDlcRestriction.ChangeTo/IsRestricted); the host's item is wanted,
        /// so the DLC's answer reads "on" while these copies are made, and goes back to what it was right after.
        /// </summary>
        void DlcsaveAdd(ItemsCollection collection, BlueprintItem blueprint, int count)
        {
#if !COOP_STUBS
            if (Session != null && Session.Mode == SessionMode.Client && DlcsaveEnabledField != null && FeatureSwitches.On(FeatureSwitches.DlcItems))
            {
                ItemDlcRestriction restriction = null;
                try { restriction = blueprint.GetComponent<ItemDlcRestriction>(); } catch (Exception) { }
                if (restriction != null && restriction.ChangeTo != null && restriction.IsRestricted)
                {
                    DlcRoot.DlcData data = BlueprintRoot.Instance.DlcSettings.Get(restriction.Dlc);
                    if (data != null && data != DlcRoot.DlcData.None)
                    {
                        object before = DlcsaveEnabledField.GetValue(data);
                        DlcsaveEnabledField.SetValue(data, (bool?)true);
                        try { collection.Add(blueprint, count); }
                        finally { DlcsaveEnabledField.SetValue(data, before); }
                        DlcsaveSay("item-" + blueprint.AssetGuid, "Co-op: " + blueprint.name + " is " + restriction.Dlc + " DLC content, which this copy does not have; kept as the host's item (the game would have made "
                            + restriction.ChangeTo.name + " here, and the copies would never have matched)");
                        return;
                    }
                }
            }
#endif
            collection.Add(blueprint, count);
        }

        /// <summary>
        /// Client, before loading the host's save: a save of a DLC campaign this copy does not have is not loaded (the
        /// game's Load menu refuses it too). A main-campaign save that merely lists DLC is loaded, with one line.
        /// </summary>
        bool DlcsaveMayLoad(SaveInfo save)
        {
#if !COOP_STUBS
            try
            {
                DlcRoot root = BlueprintRoot.Instance != null ? BlueprintRoot.Instance.DlcSettings : null;
                if (save == null || root == null) return true;
                DlcType campaign = save.CampaignDLC;
                if (campaign != DlcType.None)
                {
                    DlcRoot.DlcData data = root.Get(campaign);
                    if (data != null && data != DlcRoot.DlcData.None && !data.Enabled)
                    {
                        string text = "DLC (this copy): the host plays the " + DlcsaveCampaignName(campaign) + " campaign, which needs DLC this copy does not have (" + campaign
                            + "). Its save is not loaded; the game's own Load menu refuses such saves too. " + (_dlcsaveWhy.ContainsKey(campaign.ToString()) ? "This game says: " + campaign + ": " + _dlcsaveWhy[campaign.ToString()] : "");
                        DlcsaveSay("campaign-" + campaign, "Co-op: " + text);
                        if (Session != null && Session.Warnings != null && !Session.Warnings.Contains(text) && Session.Warnings.Count < 20) Session.Warnings.Add(text);
                        return false;
                    }
                }
                if (save.DLC != null)
                {
                    var missing = save.DLC.Where(d => { var x = root.Get(d); return x != null && x != DlcRoot.DlcData.None && !x.Enabled; }).Select(new Func<DlcType, string>(CtDlcName)).ToList();
                    if (missing.Count > 0) DlcsaveSay("lists-" + string.Join(",", missing.ToArray()), "Co-op: the host's save lists DLC this copy does not have (" + string.Join(", ", missing.ToArray()) + "); it is a " + (campaign == DlcType.None ? "main-campaign" : campaign.ToString()) + " save, loading it");
                }
            }
            catch (Exception ex) { Once("dlcsave-mayload", "Co-op: could not check the host's save for DLC (" + ex.Message + "); loading it"); }
#endif
            return true;
        }

#if !COOP_STUBS
        static string DlcsaveCampaignName(DlcType type)
        {
            switch (type)
            {
                case DlcType.Varnhold: return "Varnhold's Lot";
                case DlcType.Endless: return "Beneath the Stolen Lands";
                default: return type.ToString();
            }
        }
#endif

        // ---------------------------------------------------------------- 3. following the co-op save the game really writes

        SaveInfo _dlcsavePrepared;

        /// <summary>
        /// Hook, after SaveManager.PrepareSave (Main.NewSaveFix, after MoveNewSave). SaveRoutine prepares a fresh
        /// SaveInfo (same name and type) instead of the one passed to Game.SaveGame; while a co-op save is being made,
        /// the fresh one becomes the co-op save this copy follows (file name for the tidy-up and for the save kept ready).
        /// </summary>
        public void DlcsaveNoteNewSave(SaveInfo save)
        {
            if (save == null || !_saving || _syncSave == null || ReferenceEquals(save, _syncSave) || save.Name != _syncSave.Name) return;
            _dlcsavePrepared = save;
            _syncSave = save;
            if (!string.IsNullOrEmpty(save.FolderName)) DlcsaveSay("prepared", "Co-op: the game writes the co-op save through a fresh copy of it; following that copy (first: " + Path.GetFileName(save.FolderName) + ")");
        }

        /// <summary>Full path of the file the game wrote for this co-op save, or null while it is not (yet) on disk.</summary>
        string DlcsaveWrittenPath(SaveInfo made)
        {
            if (made == null) return null;
            var candidates = new List<string>();
            if (_dlcsavePrepared != null && _dlcsavePrepared.Name == made.Name) candidates.Add(_dlcsavePrepared.FolderName);
            candidates.Add(made.FolderName);
            try
            {
                var manager = Game.Instance != null ? Game.Instance.SaveManager : null;
                if (manager != null)
                    foreach (SaveInfo s in manager.Where(x => x != null && x.Type == SaveInfo.SaveType.Manual && x.Name == made.Name && !string.IsNullOrEmpty(x.FolderName)).OrderByDescending(x => x.SystemSaveTime))
                        candidates.Add(s.FolderName);
            }
            catch (Exception) { }
            foreach (string c in candidates)
            {
                if (string.IsNullOrEmpty(c)) continue;
                try
                {
                    string full = Path.GetFullPath(c);
                    if (File.Exists(full) && new FileInfo(full).Length > 0) return full;
                }
                catch (Exception) { }
            }
            return null;
        }
        #endregion
    }
}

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
    // Part of GameBridge: the "statehash" part (report only). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
#if !COOP_STUBS
        #region statehash
        // ---------------------------------------------------------------- the game's own save data, hashed and compared
        // Behind the opt-in switch "statehash" (off by default). Nothing here changes the game.
        //
        // The game writes a save by serializing live objects with Newtonsoft and its own settings
        // (JsonSerializer.Create(DefaultJsonSettings.DefaultSettings)): Game.Instance.Player -> player.json (with
        // Player.CrossSceneState nulled for the duration), Player.CrossSceneState -> party.json, each area's
        // AreaPersistentState / SceneEntitiesState -> <area guid>[_<scene>].json (SaveManager.SerializeAndSaveThread and
        // AreaDataStash.SaveJsonForArea, IL read 2026-11-29). This part does the same into a string, one object at a time
        // on the main thread, without PreSave/TurnOff and without touching any file:
        //   section "player": quests, flags, kingdom, global map, shared stash, inventory, camping, companion stories,
        //                     random encounters, shared vendor tables (one item each);
        //   section "party":  every entity of Player.CrossSceneState (one item per unit; party.json's content);
        //   section "area":   every entity of the loaded area's loaded scenes (one item per entity).
        // StateHash (game-free) normalizes the text and hashes it. Round trip, host-driven:
        //   host   -> all  statehash.begin {round, section, area}       every IntervalSeconds (300 s since run C; was 60), one section in turn
        //   both: serialize the section's items, at most BudgetMs per frame (one item at least)
        //   host   -> all  statehash.sums  {round, section, sums}       (bulk lane) "item=hash" lines
        //   client: compares with its own sums, logs the result, and for up to RecheckItems differing items:
        //   client -> host statehash.want  {round, section, items}
        //   host   -> him  statehash.json  {round, section, item, part, parts, hash, text}   (bulk lane, in parts)
        //   client: serializes its own item again now; same hash: "agrees now" (it was moving); otherwise the differing
        //           JSON paths are logged (first lines) and written to logs/statehash-*.txt.
        //   client -> host statehash.request {}   (bot "statehash-now" on a client) the host runs every section now.
        // Two tiers (docs/design/efficiency.md stage 2, src/Statetier.cs): most rounds are quick (a few fields per item read
        // directly, no JSON); the recheck above serializes only the items whose quick sums differ. Every
        // StateTier.DeepEvery-th round of a section (per area for "area") and forced rounds are deep (JSON for every item, items
        // over StateTier.CapChars left out unless forced; statehash.begin carries "deep" and the host's "skip" list).
        // Report only: no repair. A section is only started on the host when nothing is moving much (not in combat,
        // no conversation or cutscene, not loading); a running one stops when that changes.
        const string ShPrefix = "statehash.";
        bool _shDeepWaited;
        const float ShIntervalSeconds = 300f;   // was 60 s: run C (every opt-in on) measured 4-17 ms/frame and 1-4 s single-frame stalls; an area round is 9 MB of JSON, about 10 s of CPU
        const double ShBudgetMs = 4.0;
        const int ShRecheckItems = 3, ShRecheckItemsForced = 8, ShPartChars = 200000, ShMaxFiles = 30, ShLogLines = 8, ShFileLines = 200;
        static readonly string[] ShSections = { "player", "party", "area" };

        sealed class ShItem { public string Key, Name; public object Obj; public Dictionary<object, string> Ext; }

        /// <summary>
        /// The other items of a section (and what they share), written as a reference by id when an item points at them,
        /// instead of in full. Without this every party unit's JSON held the whole party: a unit's descriptor points at the
        /// shared party inventory, whose items point at their wielders (savemodel, 2026-12-10: 525 KB per unit, and one
        /// unit's experience made 6 of 7 units differ). Labels are "ext:unit:<id>", "ext:desc:<id>", "ext:entity:<id>",
        /// "ext:inventory"; StateHash maps the id part to the host's (IdMap) like any other unit id.
        /// </summary>
        sealed class ShRefs : Newtonsoft.Json.Serialization.IReferenceResolver
        {
            readonly Dictionary<object, string> _ext;
            readonly object _root;
            readonly Dictionary<object, string> _ids = new Dictionary<object, string>(ShSame.Instance);
            readonly Dictionary<string, object> _back = new Dictionary<string, object>(StringComparer.Ordinal);
            int _next;
            readonly string _rootId;   // the item's own unit id: its descriptor is part of it, not a reference
            public ShRefs(Dictionary<object, string> ext, object root)
            {
                _ext = ext; _root = root;
                string label;
                if (ext != null && root != null && ext.TryGetValue(root, out label)) _rootId = label.Substring(label.LastIndexOf(':') + 1);
            }
            string Ext(object value)
            {
                string label;
                if (_ext == null || value == null || ReferenceEquals(value, _root) || !_ext.TryGetValue(value, out label)) return null;
                return _rootId != null && label.EndsWith(":" + _rootId, StringComparison.Ordinal) ? null : label;
            }
            public bool IsReferenced(object context, object value) { return Ext(value) != null || (value != null && _ids.ContainsKey(value)); }
            public string GetReference(object context, object value)
            {
                string id = Ext(value);
                if (id != null) return id;
                if (!_ids.TryGetValue(value, out id)) { id = (++_next).ToString(CultureInfo.InvariantCulture); _ids[value] = id; _back[id] = value; }
                return id;
            }
            public void AddReference(object context, string reference, object value) { _ids[value] = reference; _back[reference] = value; }
            public object ResolveReference(object context, string reference) { object o; return _back.TryGetValue(reference, out o) ? o : null; }
        }

        sealed class ShSame : IEqualityComparer<object>
        {
            public static readonly ShSame Instance = new ShSame();
            public new bool Equals(object a, object b) { return ReferenceEquals(a, b); }
            public int GetHashCode(object o) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o); }
        }

        static void ShAddExt(Dictionary<object, string> ext, Kingmaker.EntitySystem.EntityDataBase e)
        {
            if (e == null || string.IsNullOrEmpty(e.UniqueId)) return;
            var unit = e as UnitEntityData;
            ext[e] = (unit != null ? "ext:unit:" : "ext:entity:") + e.UniqueId;
            if (unit != null && unit.Descriptor != null) ext[unit.Descriptor] = "ext:desc:" + e.UniqueId;
        }

        /// <summary>Player state that sits on Player itself, not in one of its parts (gold, chapter, party members).
        /// Values as text; party members by the host's ids (a client's aliases mapped here), sorted.</summary>
        SortedDictionary<string, string> ShCore(Player p)
        {
            Func<IEnumerable<UnitReference>, string> ids = l => l == null ? "" : string.Join(",", l.Select(u =>
            {
                string id = u.UniqueId ?? "", host;
                return _aliasToHost != null && _aliasToHost.TryGetValue(id, out host) ? host : id;
            }).OrderBy(x => x, StringComparer.Ordinal).ToArray());
            var inv = CultureInfo.InvariantCulture;
            return new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                { "Money", p.Money.ToString(inv) },
                { "Chapter", p.Chapter.ToString(inv) },
                { "RespecsUsed", p.RespecsUsed.ToString(inv) },
                { "ExperienceRatePercent", p.ExperienceRatePercent.ToString(inv) },
                { "PartyCharacters", ids(p.PartyCharacters) },
                { "DetachedPartyCharacters", ids(p.DetachedPartyCharacters) },
                { "RemoteCompanions", ids(p.RemoteCompanions) },
            };
        }
        sealed class ShJob
        {
            public int Round; public string Section, Area; public bool Force, Deep;
            public HashSet<string> Skip;
            public int Skipped;
            public List<ShItem> Items; public int Next;
            public readonly Dictionary<string, string> Sums = new Dictionary<string, string>(StringComparer.Ordinal);
            public long Bytes; public double SerMs, NormMs, MaxItemMs; public string MaxItem = ""; public int Frames, Failed; public string FirstFail;
            public float StartedAt;
        }
        sealed class ShResult
        {
            public int Round; public string Section; public StateHashComparison Cmp; public float At;
            public readonly HashSet<string> Pending = new HashSet<string>(StringComparer.Ordinal);
            public int Agreed, Persist, Missing; public readonly List<string> Lines = new List<string>();
            public string Text()
            {
                return "round " + Round + " " + Section + ": " + Cmp.Summary(3)
                    + (Agreed + Persist + Missing + Pending.Count > 0 ? " [rechecked: " + Agreed + " agree now, " + Persist + " still differ" + (Missing > 0 ? ", " + Missing + " gone" : "") + (Pending.Count > 0 ? ", " + Pending.Count + " waiting" : "") + "]" : "");
            }
        }

        ShJob _shJob;
        readonly Shbegins _shBegins = new Shbegins();   // client: rounds that began while one was still being hashed here (run 906b)
        readonly StateTier _shTier = new StateTier();
        readonly Queue<string> _shQueue = new Queue<string>();
        int _shRound, _shNextSection, _shFiles, _shRoundsCompared;
        float _shTimer;
        bool _shForceNext;
        string _shLastCost = "";
        readonly Dictionary<int, KeyValuePair<string, Dictionary<string, string>>> _shHostSums = new Dictionary<int, KeyValuePair<string, Dictionary<string, string>>>();
        readonly Dictionary<int, ShJob> _shMine = new Dictionary<int, ShJob>();
        readonly Dictionary<string, ShResult> _shResults = new Dictionary<string, ShResult>(StringComparer.Ordinal);
        readonly StateHashChunks _shParts = new StateHashChunks();
        readonly Dictionary<string, float> _shSaidAt = new Dictionary<string, float>();

        void ShSay(string key, string text, float seconds = 30f)
        {
            float now = Time.realtimeSinceStartup, at;
            if (_shSaidAt.TryGetValue(key, out at) && now - at < seconds) return;
            _shSaidAt[key] = now;
            Log(text);
        }

        bool ShOn { get { return FeatureSwitches.On(FeatureSwitches.StateHash); } }

        /// <summary>Nothing moving much: in a game, no conversation or cutscene, no combat.</summary>
        bool ShQuiet { get { return InGame && !StoryBusy && !LanesInCombat(); } }

        void ShReset()
        {
            _shJob = null; _shBegins.Clear(); _shQueue.Clear(); _shHostSums.Clear(); _shMine.Clear(); _shParts.Clear(); _shTimer = 0f; _shForceNext = false;
        }

        /// <summary>The rules for this copy: the defaults, plus (on a client) its own unit ids turned into the host's.</summary>
        StateHashRules ShRules()
        {
            StateHashRules r = StateHashRules.Default();
            if (Session != null && Session.Mode == SessionMode.Client)
                foreach (KeyValuePair<string, string> kv in _aliasToHost) if (kv.Key != kv.Value) r.IdMap[kv.Key] = kv.Value;
            return r;
        }

        string ShAreaGuid()
        {
            var area = Game.Instance.CurrentlyLoadedArea;
            return area != null ? area.AssetGuid : "";
        }

        /// <summary>The items of a section on this copy, in a fixed order (by key).</summary>
        List<ShItem> ShItems(string section)
        {
            var items = new List<ShItem>();
            Player p = Game.Instance.Player;
            Action<string, string, object> add = (key, name, obj) =>
            {
                if (obj == null || string.IsNullOrEmpty(key)) return;
                key = key.Replace("=", "_").Replace("\n", "_");
                string k = key; int n = 2;
                while (items.Any(x => x.Key == k)) k = key + "#" + (n++);
                items.Add(new ShItem { Key = k, Name = name, Obj = obj });
            };
            var ext = new Dictionary<object, string>(ShSame.Instance);
            if (section == "player")
            {
                add("core", "gold, chapter and party", ShCore(p));
                add("quests", "quest book", p.QuestBook);
                add("flags", "story flags", p.UnlockableFlags);
                add("kingdom", "kingdom", p.Kingdom);
                add("globalmap", "world map", p.GlobalMap);
                add("stash", "shared stash", p.SharedStash);
                add("inventory", "party inventory", p.Inventory);
                add("camping", "camping", p.Camping);
                add("companions", "companion stories", p.CompanionStories);
                add("encounters", "random encounters", p.REManager);
                add("vendortables", "shared vendor tables", p.SharedVendorTables);
            }
            else if (section == "party")
            {
                if (p.CrossSceneState != null)
                    foreach (Kingmaker.EntitySystem.EntityDataBase e in p.CrossSceneState.AllEntityData) add(ShEntityKey(e), ShEntityName(e), e);
            }
            else if (section == "area")
            {
                var state = Game.Instance.State.LoadedAreaState;
                if (state != null)
                    foreach (Kingmaker.EntitySystem.SceneEntitiesState scene in state.GetAllSceneStates())
                    {
                        if (scene == null || !scene.IsSceneLoaded) continue;
                        foreach (Kingmaker.EntitySystem.EntityDataBase e in scene.AllEntityData) add(ShEntityKey(e), ShEntityName(e), e);
                    }
            }
            // What an item may point at without holding it: the party (every section), the shared party inventory, and in
            // the area section the area's other entities. Each item is still written in full itself (ShRefs skips the root).
            if (p.CrossSceneState != null)
                foreach (Kingmaker.EntitySystem.EntityDataBase e in p.CrossSceneState.AllEntityData) ShAddExt(ext, e);
            if (p.Inventory != null) ext[p.Inventory] = "ext:inventory";
            if (section == "area")
                foreach (ShItem it in items) ShAddExt(ext, it.Obj as Kingmaker.EntitySystem.EntityDataBase);
            foreach (ShItem it in items) it.Ext = ext;
            return items.OrderBy(x => x.Key, StringComparer.Ordinal).ToList();
        }

        string ShEntityKey(Kingmaker.EntitySystem.EntityDataBase e)
        {
            if (e == null) return null;
            var unit = e as UnitEntityData;
            return unit != null ? HostId(unit) : e.UniqueId;
        }

        static string ShEntityName(Kingmaker.EntitySystem.EntityDataBase e)
        {
            var unit = e as UnitEntityData;
            return unit != null ? unit.CharacterName : e.GetType().Name;
        }

        /// <summary>The game's own serializer and settings, into a string (as SaveManager does into player.json).</summary>
        static string ShSerialize(object o, Dictionary<object, string> ext = null)
        {
            var serializer = Newtonsoft.Json.JsonSerializer.Create(Kingmaker.EntitySystem.Persistence.JsonUtility.DefaultJsonSettings.DefaultSettings);
            if (ext != null) serializer.ReferenceResolver = new ShRefs(ext, o);
            var sw = new StringWriter(CultureInfo.InvariantCulture);
            serializer.Serialize(sw, o);
            return sw.ToString();
        }

        /// <summary>One item: serialized, normalized and timed. Null when the game could not serialize it (logged once).</summary>
        string ShCanonical(ShItem item, StateHashRules rules, ShJob job)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            string raw;
            try { raw = ShSerialize(item.Obj, item.Ext); }
            catch (Exception ex)
            {
                if (job != null) { job.Failed++; if (job.FirstFail == null) job.FirstFail = item.Name + ": " + ex.GetType().Name + " " + ex.Message; }
                ShSay("ser-" + item.Key, "Co-op: state hash: the game could not serialize " + item.Name + " (" + item.Key + "): " + ex.Message, 300f);
                return null;
            }
            double ser = sw.Elapsed.TotalMilliseconds;
            string canonical;
            try { canonical = StateHash.NormalizeText(raw, rules); }
            catch (Exception ex)
            {
                if (job != null) { job.Failed++; if (job.FirstFail == null) job.FirstFail = item.Name + ": " + ex.Message; }
                ShSay("norm-" + item.Key, "Co-op: state hash: could not read the game's JSON for " + item.Name + ": " + ex.Message, 300f);
                return null;
            }
            double total = sw.Elapsed.TotalMilliseconds;
            if (job != null && Session != null && Session.Mode == SessionMode.Host) _shTier.NoteSize(item.Key, raw.Length);
            if (job != null)
            {
                job.SerMs += ser; job.NormMs += total - ser; job.Bytes += raw.Length;
                if (total > job.MaxItemMs) { job.MaxItemMs = total; job.MaxItem = item.Name; }
            }
            return canonical;
        }

        ShJob ShStartJob(int round, string section, string area, bool force, bool deep, HashSet<string> skip)
        {
            List<ShItem> items;
            try { items = ShItems(section); }
            catch (Exception ex) { items = new List<ShItem>(); ShSay("items-" + section, "Co-op: state hash: could not list the " + section + " section's items: " + ex.Message, 300f); }
            return new ShJob { Round = round, Section = section, Area = area, Force = force, Deep = deep, Skip = skip, Items = items, StartedAt = Time.realtimeSinceStartup };
        }

        /// <summary>Tier 1: an item's quick sum from a few fields read directly (StateTier). Units: blueprint, damage,
        /// dead, level, experience, in game, buffs. Quests, story flags, inventory and stash: their content by blueprint
        /// guid. Anything else: its type only (deep rounds compare the rest).</summary>
        string ShQuick(ShItem item)
        {
            object o = item.Obj;
            var unit = o as UnitEntityData;
            if (unit != null)
            {
                Sigsum us = StateTier.Unit(unit.Blueprint != null ? unit.Blueprint.AssetGuid : "", unit.Damage, unit.Descriptor.State.IsDead,
                    unit.Descriptor.Progression.CharacterLevel, unit.Descriptor.Progression.Experience, unit.IsInGame);
                foreach (Buff buff in unit.Descriptor.Buffs.Enumerable)
                    if (buff != null && buff.Blueprint != null && !SkipBuff(buff.Blueprint)) StateTier.AddBuff(ref us, buff.Blueprint.AssetGuid);
                return StateTier.Quick(us);
            }
            var sum = new Sigsum();
            StateTier.AddText(ref sum, 0, o.GetType().Name);
            var book = o as Kingmaker.AreaLogic.QuestSystem.QuestBook;
            if (book != null)
                foreach (var quest in book.Quests)
                {
                    StateTier.AddNumber(ref sum, Flagsig.Text(quest.Blueprint.AssetGuid), (int)quest.State);
                    foreach (var objective in quest.Objectives) StateTier.AddNumber(ref sum, Flagsig.Text(objective.Blueprint.AssetGuid) ^ 1, (int)objective.State);
                }
            if (ReferenceEquals(o, Game.Instance.Player.UnlockableFlags))
                foreach (var kv in Game.Instance.Player.UnlockableFlags.UnlockedFlags)
                    if (kv.Key != null) StateTier.AddNumber(ref sum, Flagsig.Text(kv.Key.AssetGuid), kv.Value);
            var core = o as SortedDictionary<string, string>;
            if (core != null)
                foreach (KeyValuePair<string, string> kv in core) StateTier.AddText(ref sum, Flagsig.Text(kv.Key), kv.Value);
            var items = o as ItemsCollection;
            if (items != null)
                foreach (ItemEntity it in items.Items)
                    if (it != null && it.Blueprint != null) StateTier.AddText(ref sum, Flagsig.Text(it.Blueprint.AssetGuid), ItemstateIsDefault(it) ? "" : ItemstateOf(it));
            return StateTier.Quick(sum);
        }

        /// <summary>Serialize items until the frame's budget is spent. True when the job is finished.</summary>
        bool ShStep(ShJob job)
        {
            job.Frames++;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            StateHashRules rules = job.Deep ? ShRules() : null;
            while (job.Next < job.Items.Count)
            {
                ShItem item = job.Items[job.Next++];
                if (!job.Deep)
                {
                    try { job.Sums[item.Key] = ShQuick(item); }
                    catch (Exception ex) { job.Failed++; if (job.FirstFail == null) job.FirstFail = item.Name + ": " + ex.GetType().Name + " " + ex.Message; }
                }
                else if (job.Skip != null && job.Skip.Contains(item.Key)) { job.Sums[item.Key] = StateTier.Skipped; job.Skipped++; }
                else
                {
                    string canonical = ShCanonical(item, rules, job);
                    if (canonical != null) job.Sums[item.Key] = StateHash.Hash(canonical);
                }
                if (sw.Elapsed.TotalMilliseconds >= ShBudgetMs) break;
            }
            return job.Next >= job.Items.Count;
        }

        string ShCost(ShJob job)
        {
            var inv = CultureInfo.InvariantCulture;
            if (!job.Deep)
                return job.Items.Count + " items, quick (no JSON) over " + job.Frames + " frames (" + (Time.realtimeSinceStartup - job.StartedAt).ToString("0.0", inv) + " s)"
                    + (job.Failed > 0 ? ", " + job.Failed + " not readable (first: " + job.FirstFail + ")" : "");
            return job.Items.Count + " items, deep, " + (job.Skipped > 0 ? job.Skipped + " over " + StateTier.CapChars / 1000 + " K characters left out, " : "") + (job.Bytes / 1024).ToString(inv) + " KB of JSON, serialize " + job.SerMs.ToString("0", inv) + " ms + normalize " + job.NormMs.ToString("0", inv)
                + " ms over " + job.Frames + " frames (" + (Time.realtimeSinceStartup - job.StartedAt).ToString("0.0", inv) + " s), longest item " + job.MaxItem + " " + job.MaxItemMs.ToString("0", inv) + " ms"
                + (job.Failed > 0 ? ", " + job.Failed + " not serializable (first: " + job.FirstFail + ")" : "");
        }

        /// <summary>Every frame (Tick): start, run and finish this copy's part of a check.</summary>
        void StatehashTick(float dt, Session session)
        {
            if (!ShOn || session == null || session.Mode == SessionMode.Offline || (session.Mode == SessionMode.Client && !session.Welcomed))
            {
                if (_shJob != null || _shQueue.Count > 0 || _shHostSums.Count > 0) { ShReset(); _shTier.Clear(); }
                return;
            }
            float now = Time.realtimeSinceStartup;
            if (_shHostSums.Count > 0) foreach (int old in _shHostSums.Keys.Where(r => r < _shRound - 10).ToList()) _shHostSums.Remove(old);   // stage 3: no lists per frame when empty
            if (_shMine.Count > 0) foreach (int old in _shMine.Keys.Where(r => r < _shRound - 10).ToList()) _shMine.Remove(old);
            if (_shParts.Expire(now, 120) > 0) ShSay("parts-expired", "Co-op: state hash: a section text from the host did not arrive in full; dropped");

            if (_shJob != null)
            {
                bool stop = session.Mode == SessionMode.Host ? !ShQuiet : !InGame;
                if (stop)
                {
                    Log("Co-op: state hash round " + _shJob.Round + " (" + _shJob.Section + ") stopped here: " + (InGame ? "combat, a conversation or a cutscene started" : "not in a game any more"));
                    if (session.Mode == SessionMode.Host) session.SendGame(ShPrefix + "cancel", new Dictionary<string, string> { { "round", _shJob.Round.ToString(CultureInfo.InvariantCulture) } });
                    _shJob = null;
                    _shBegins.Clear();
                    return;
                }
                if (_shJob.Deep && session.Cadence.HoldsWork(ref _shDeepWaited)) return;   // design stage 4: a deep (JSON) step waits one short frame for one without the snapshot step (never for good: 0-3 fps, 2026-12-11)
                if (!ShStep(_shJob)) return;
                ShJob done = _shJob; _shJob = null;
                _shLastCost = done.Section + ": " + ShCost(done);
                if (session.Mode == SessionMode.Host)
                {
                    var v = new Dictionary<string, string>
                    {
                        { "round", done.Round.ToString(CultureInfo.InvariantCulture) }, { "section", done.Section }, { "area", done.Area },
                        { "sums", StateHash.FormatSums(done.Sums) }, { "force", done.Force ? "1" : "0" },
                    };
                    SendBulk(ShPrefix + "sums", v);
                    Log("Co-op: state hash round " + done.Round + " (" + done.Section + ") hashed on the host: " + ShCost(done) + "; sums sent");
                }
                else
                {
                    _shMine[done.Round] = done;
                    ShTryCompare(done.Round, session);
                    ShBeginNext();
                }
                return;
            }

            if (session.Mode != SessionMode.Host || session.PlayerCount < 2) return;
            _shTimer += dt;
            if (_shQueue.Count == 0 && _shTimer < ShIntervalSeconds) return;
            if (!ShQuiet) return;
            _shTimer = 0f;
            string section;
            bool force = _shQueue.Count > 0 || _shForceNext;
            if (_shQueue.Count > 0) section = _shQueue.Dequeue();
            else { section = ShSections[_shNextSection % ShSections.Length]; _shNextSection++; }
            if (_shQueue.Count == 0) _shForceNext = false;
            int round = ++_shRound;
            string areaGuid = ShAreaGuid();
            bool deep = _shTier.NextIsDeep(section + "|" + (section == "area" ? areaGuid : ""), force);
            _shJob = ShStartJob(round, section, areaGuid, force, deep, null);
            if (deep) _shJob.Skip = new HashSet<string>(_shTier.SkipList(_shJob.Items.Select(x => x.Key), force), StringComparer.Ordinal);
            session.SendGame(ShPrefix + "begin", new Dictionary<string, string>
            {
                { "round", round.ToString(CultureInfo.InvariantCulture) }, { "section", section }, { "area", areaGuid }, { "force", force ? "1" : "0" },
                { "deep", deep ? "1" : "0" }, { "skip", _shJob.Skip == null ? "" : StateTier.FormatKeys(_shJob.Skip.OrderBy(k => k, StringComparer.Ordinal).ToList()) },
            });
        }

        /// <summary>Client: both halves of a round are here; compare, log, and ask for the host's text of what differs.</summary>
        void ShTryCompare(int round, Session session)
        {
            ShJob mine;
            KeyValuePair<string, Dictionary<string, string>> host;
            if (!_shMine.TryGetValue(round, out mine) || !_shHostSums.TryGetValue(round, out host)) return;
            _shMine.Remove(round); _shHostSums.Remove(round);
            if (mine.Section != host.Key) return;
            var result = new ShResult { Round = round, Section = mine.Section, Cmp = StateHash.Compare(host.Value, mine.Sums), At = Time.realtimeSinceStartup };
            _shResults[mine.Section] = result;
            _shRoundsCompared++;
            int ask = Math.Min(result.Cmp.Differ.Count, mine.Force ? ShRecheckItemsForced : ShRecheckItems);
            List<string> want = result.Cmp.Differ.Take(ask).ToList();
            foreach (string k in want) result.Pending.Add(k);
            Log("Co-op: state hash round " + round + " (" + mine.Section + "): " + result.Cmp.Summary(5) + " (here: " + ShCost(mine) + ")"
                + (want.Count > 0 ? "; asking the host for its data of " + want.Count + " to see where" : ""));
            if (want.Count == 0) return;
            session.SendGame(ShPrefix + "want", new Dictionary<string, string>
            {
                { "round", round.ToString(CultureInfo.InvariantCulture) }, { "section", mine.Section }, { "area", mine.Area }, { "items", string.Join("\n", want.ToArray()) },
            });
        }

        bool OnStatehashMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (!topic.StartsWith(ShPrefix, StringComparison.Ordinal)) return false;
            try { return ShHandle(topic, v, fromPlayer); }
            catch (Exception ex) { ShSay("msg-" + topic, "Co-op: state hash: handling '" + topic + "' failed (report only, nothing changed): " + ex.Message, 60f); return true; }
        }

        bool ShHandle(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (!topic.StartsWith(ShPrefix, StringComparison.Ordinal)) return false;
            Session session = Session;
            if (session == null) return true;
            if (!ShOn)
            {
                ShSay("off-" + topic, "Co-op: state hash message '" + topic + "' from " + session.PlayerName(fromPlayer) + " ignored: the switch 'State hash (report only)' is off here", 120f);
                return true;
            }
            int round;
            int.TryParse(Value(v, "round"), NumberStyles.Integer, CultureInfo.InvariantCulture, out round);
            string section = Value(v, "section");
            switch (topic)
            {
                case ShPrefix + "request":
                    if (session.Mode != SessionMode.Host) return true;
                    if (_shQueue.Count == 0) { foreach (string s in ShSections) _shQueue.Enqueue(s); _shForceNext = true; }
                    Log("Co-op: state hash: " + session.PlayerName(fromPlayer) + " asked for a full check; every section runs now" + (ShQuiet ? "" : " (once nothing is moving: combat, a conversation or loading holds it)"));
                    return true;
                case ShPrefix + "begin":
                    if (session.Mode != SessionMode.Client || !InGame) return true;
                    if (section == "area" && Value(v, "area") != ShAreaGuid()) { ShSay("other-area", "Co-op: state hash: the host checks its area, and this copy is in another one; skipped"); return true; }
                    if (Array.IndexOf(ShSections, section) < 0) return true;
                    // Run 906b (reports): a round that began while this copy still hashed the one before replaced it, so that
                    // section never had a result. It waits now and starts when the running one is done (src/Shbegins.cs).
                    int droppedBefore = _shBegins.Dropped;
                    if (!_shBegins.Offer(v, _shJob != null))
                    {
                        ShSay("begin-waits", "Co-op: state hash round " + round + " (" + section + ") began on the host while round " + _shJob.Round + " (" + _shJob.Section + ") is still being hashed here; it waits and starts next (" + _shBegins.Count + " waiting)", 60f);
                        if (_shBegins.Dropped > droppedBefore) Log("Co-op: state hash: more than " + Shbegins.Max + " rounds waiting here (this copy hashes slower than the host); the oldest waiting one was dropped (" + _shBegins.Dropped + " so far)");
                        return true;
                    }
                    ShBeginHere(v);
                    return true;
                case ShPrefix + "cancel":
                    if (session.Mode == SessionMode.Client && _shBegins.Cancel(round)) Log("Co-op: state hash round " + round + ": the host stopped it (something started moving) before it began here");
                    if (session.Mode == SessionMode.Client && _shJob != null && _shJob.Round == round) { _shJob = null; Log("Co-op: state hash round " + round + ": the host stopped it (something started moving)"); ShBeginNext(); }
                    return true;
                case ShPrefix + "sums":
                    if (session.Mode != SessionMode.Client) return true;
                    _shHostSums[round] = new KeyValuePair<string, Dictionary<string, string>>(section, StateHash.ParseSums(Value(v, "sums")));
                    ShTryCompare(round, session);
                    return true;
                case ShPrefix + "want":
                    if (session.Mode == SessionMode.Host) ShAnswerWant(round, section, Value(v, "area"), Value(v, "items"), fromPlayer, session);
                    return true;
                case ShPrefix + "json":
                    if (session.Mode == SessionMode.Client) ShOnHostText(round, section, v, session);
                    return true;
            }
            return true;
        }

        /// <summary>Client: start this copy's part of the round a "begin" message names (now, or when the one before is done).</summary>
        void ShBeginHere(Dictionary<string, string> v)
        {
            int round;
            int.TryParse(Value(v, "round"), NumberStyles.Integer, CultureInfo.InvariantCulture, out round);
            string section = Value(v, "section");
            if (section == "area" && Value(v, "area") != ShAreaGuid()) { ShSay("other-area", "Co-op: state hash: the host checks its area, and this copy is in another one; skipped"); return; }
            _shRound = Math.Max(_shRound, round);
            bool deep = Value(v, "deep") == "1";
            _shJob = ShStartJob(round, section, Value(v, "area"), Value(v, "force") == "1", deep, deep ? StateTier.ParseKeys(Value(v, "skip")) : null);
        }

        /// <summary>Client: the running round is done or stopped; start the next one that waits, if any.</summary>
        void ShBeginNext()
        {
            if (!InGame) { _shBegins.Clear(); return; }
            while (_shJob == null)
            {
                Dictionary<string, string> next = _shBegins.Next();
                if (next == null) break;
                ShBeginHere(next);   // one for another area is skipped there, and the next is tried
            }
        }

        /// <summary>Host: its current normalized text of each asked item, in parts, to the player who asked.</summary>
        void ShAnswerWant(int round, string section, string area, string itemsText, int toPlayer, Session session)
        {
            if (!InGame || Array.IndexOf(ShSections, section) < 0) return;
            if (section == "area" && area != ShAreaGuid()) return;
            var asked = (itemsText ?? "").Split('\n').Where(s => s.Length > 0).Distinct().Take(ShRecheckItemsForced).ToList();
            Dictionary<string, ShItem> byKey = ShItems(section).ToDictionary(x => x.Key, StringComparer.Ordinal);
            StateHashRules rules = ShRules();
            var inv = CultureInfo.InvariantCulture;
            foreach (string key in asked)
            {
                ShItem item;
                string canonical = byKey.TryGetValue(key, out item) ? ShCanonical(item, rules, null) : null;
                List<string> parts = StateHash.Chunk(canonical ?? "", ShPartChars);
                for (int i = 0; i < parts.Count; i++)
                {
                    var v = new Dictionary<string, string>
                    {
                        { "round", round.ToString(inv) }, { "section", section }, { "item", key }, { "part", i.ToString(inv) }, { "parts", parts.Count.ToString(inv) },
                        { "missing", canonical == null ? "1" : "0" }, { "hash", canonical == null ? "" : StateHash.Hash(canonical) }, { "text", parts[i] },
                    };
                    if (!session.SendGameBulk(ShPrefix + "json", v, toPlayer)) session.SendGameTo(toPlayer, ShPrefix + "json", v);   // SendBulk, to one player
                }
            }
            Log("Co-op: state hash round " + round + " (" + section + "): sent this copy's data of " + asked.Count + " item(s) to " + session.PlayerName(toPlayer));
        }

        /// <summary>Client: the host's text of one item is complete: compare with this copy's, now.</summary>
        void ShOnHostText(int round, string section, Dictionary<string, string> v, Session session)
        {
            int part, parts;
            int.TryParse(Value(v, "part"), NumberStyles.Integer, CultureInfo.InvariantCulture, out part);
            int.TryParse(Value(v, "parts"), NumberStyles.Integer, CultureInfo.InvariantCulture, out parts);
            string key = Value(v, "item");
            string hostText = _shParts.Add(round + "|" + section + "|" + key, part, parts, Value(v, "text"), Time.realtimeSinceStartup);
            if (hostText == null) return;
            ShResult result;
            if (!_shResults.TryGetValue(section, out result) || result.Round != round) result = null;
            if (result != null) result.Pending.Remove(key);
            if (Value(v, "missing") == "1")
            {
                if (result != null) result.Missing++;
                Log("Co-op: state hash round " + round + " (" + section + "): " + key + " is gone on the host now");
                return;
            }
            ShItem mine = InGame ? ShItems(section).FirstOrDefault(x => x.Key == key) : null;
            string here = mine != null ? ShCanonical(mine, ShRules(), null) : null;
            if (here == null)
            {
                if (result != null) result.Missing++;
                Log("Co-op: state hash round " + round + " (" + section + "): " + key + " is not on this copy now (or could not be read)");
                return;
            }
            if (StateHash.Hash(here) == Value(v, "hash"))
            {
                if (result != null) result.Agreed++;
                Log("Co-op: state hash round " + round + " (" + section + "): " + mine.Name + " (" + key + ") agrees with the host now (it was changing during the round)");
                return;
            }
            List<string> lines;
            try { lines = StateHash.DiffText(hostText, here, ShFileLines); }
            catch (Exception ex) { lines = new List<string> { "could not compare: " + ex.Message }; }
            if (result != null) { result.Persist++; result.Lines.AddRange(lines.Take(ShLogLines).Select(l => mine.Name + ": " + l)); }
            Log("Co-op: state hash round " + round + " (" + section + "): " + mine.Name + " (" + key + ") differs from the host at " + lines.Count + " place(s): "
                + string.Join(" | ", lines.Take(ShLogLines).ToArray()) + (lines.Count > ShLogLines ? " | ..." : ""));
            ShWriteFile(round, section, mine.Name, key, lines);
        }

        void ShWriteFile(int round, string section, string name, string key, List<string> lines)
        {
            if (string.IsNullOrEmpty(LogFolder) || _shFiles >= ShMaxFiles) return;
            try
            {
                Directory.CreateDirectory(LogFolder);
                string path = Path.Combine(LogFolder, "statehash-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-r" + round + "-" + section + ".txt");
                var t = new System.Text.StringBuilder();
                t.Append("State hash, round ").Append(round).Append(", section ").Append(section).Append(", ").Append(name).Append(" (").Append(key).Append(")").Append(Environment.NewLine);
                t.Append("host = the host's value, here = this copy's; both normalized (see docs/research/statehash.md)").Append(Environment.NewLine);
                foreach (string l in lines) t.Append(l).Append(Environment.NewLine);
                t.Append(Environment.NewLine);
                File.AppendAllText(path, LogScrub.Clean(t.ToString()));   // #79: the first line names the player
                _shFiles++;
            }
            catch (Exception ex) { ShSay("file", "Co-op: state hash: could not write the difference file: " + ex.Message, 300f); }
        }

        /// <summary>
        /// Bot actions of thread "statehash" (null when the words are not one of them):
        ///   statehash-now                     host: every section now; client: asks the host for that
        ///   statehash-state                   the latest result of each section and this copy's cost
        ///   statehash-expect-same [section]   client: fails unless the latest round of each (or the given) section
        ///                                     is in step, or every differing item agreed when rechecked
        /// </summary>
        string BotStatehash(string[] w, Session session)
        {
            if (w.Length == 0 || !w[0].StartsWith("statehash-", StringComparison.Ordinal)) return null;
            if (!ShOn) return "fail: the switch statehash is off here (feature statehash on)";
            if (w[0] == "statehash-now")
            {
                if (session.Mode == SessionMode.Host)
                {
                    if (_shQueue.Count == 0) foreach (string s in ShSections) _shQueue.Enqueue(s);
                    _shForceNext = true;
                    return "ok: every section queued (" + (ShQuiet ? "starting now" : "waiting until nothing is moving") + ")";
                }
                if (session.Mode == SessionMode.Client) { session.SendGame(ShPrefix + "request", new Dictionary<string, string>()); return "ok: asked the host for a full check"; }
                return "fail: not in a session";
            }
            string state = "rounds compared " + _shRoundsCompared + (_shJob != null ? ", running: " + _shJob.Section + " " + _shJob.Next + "/" + _shJob.Items.Count : "") + (_shQueue.Count > 0 ? ", queued " + _shQueue.Count : "") + (_shBegins.Count > 0 ? ", waiting here " + _shBegins.Count : "") + (_shBegins.Dropped > 0 ? ", dropped here " + _shBegins.Dropped : "")
                + "; " + (_shResults.Count == 0 ? "no result yet" : string.Join("; ", ShSections.Where(s => _shResults.ContainsKey(s)).Select(s => _shResults[s].Text()).ToArray()))
                + "; cost here: " + (_shLastCost == "" ? "none yet" : _shLastCost);
            if (w[0] == "statehash-state") return "ok: " + state;
            if (w[0] == "statehash-expect-same")
            {
                if (session.Mode != SessionMode.Client) return "ok: the host does not compare (the joined player's copy does); " + state;
                var sections = w.Length > 1 ? w.Skip(1).ToList() : ShSections.ToList();
                var bad = new List<string>();
                foreach (string s in sections)
                {
                    ShResult r;
                    if (!_shResults.TryGetValue(s, out r)) { bad.Add(s + ": no result yet"); continue; }
                    if (r.Pending.Count > 0) { bad.Add(s + ": rechecks still waiting"); continue; }
                    int unexplained = r.Cmp.Differ.Count - r.Agreed;
                    if (unexplained > 0 || r.Cmp.OnlyHost.Count > 0 || r.Cmp.OnlyHere.Count > 0)
                        bad.Add(s + ": " + r.Text() + (r.Lines.Count > 0 ? " first: " + r.Lines[0] : ""));
                }
                return (bad.Count == 0 ? "ok: " : "fail: " + string.Join("; ", bad.ToArray()) + "; ") + state;
            }
            return "fail: unknown action '" + w[0] + "' (statehash-now, statehash-state, statehash-expect-same)";
        }

        const int StatedumpKeep = 20;

        /// <summary>
        /// Bot action "state-dump [tag]" (any copy; thread "savemodel"): this copy's state as save files, written with
        /// the game's serializer and settings like statehash does, without PreSave and without the save routine:
        /// logs/state/&lt;tag&gt;-&lt;role&gt;-&lt;pid&gt;/ holds player.json (with CrossSceneState), party.json, the loaded area's
        /// &lt;guid&gt;.json, one &lt;guid&gt;&lt;scene&gt;.json per loaded scene, area.txt (the guid) and on a joined copy aliases.txt
        /// (its own unit ids = the host's). A joined copy cannot make a
        /// save, so this is how two copies' states reach tools/savemodel ("digest"), which runs the statehash code on both
        /// in the cloud. TestBot asks every copy for one at the end of a scenario that failed. Takes one frame (about a
        /// second in a large area); keeps the newest StatedumpKeep folders.
        /// </summary>
        string BotStatedump(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "state-dump") return null;
            if (!InGame || Game.Instance.Player == null) return "skip: not in a game";
            string tag = w.Length > 1 ? new string(w[1].Where(ch => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_').ToArray()) : "";
            if (tag == "") tag = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string role = session == null ? "solo" : session.Mode.ToString().ToLowerInvariant();
            string root = Path.Combine(LogFolder ?? ".", "state");
            string dir = Path.Combine(root, tag + "-" + role + "-" + System.Diagnostics.Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture));
            var sw = System.Diagnostics.Stopwatch.StartNew();
            long bytes = 0;
            int files = 0;
            Action<string, object> write = (name, o) =>
            {
                if (o == null) return;
                string text = ShSerialize(o);
                File.WriteAllText(Path.Combine(dir, name), text);
                bytes += text.Length; files++;
            };
            try
            {
                Directory.CreateDirectory(dir);
                Player p = Game.Instance.Player;
                if (_aliasToHost.Count > 0)
                    File.WriteAllLines(Path.Combine(dir, "aliases.txt"), _aliasToHost.Where(kv => kv.Key != kv.Value).Select(kv => kv.Key + "=" + kv.Value).OrderBy(x => x, StringComparer.Ordinal).ToArray());
                write("player.json", p);
                write("party.json", p.CrossSceneState);
                var area = Game.Instance.State.LoadedAreaState;
                string guid = area != null ? area.AreaGuid : null;
                if (area != null && !string.IsNullOrEmpty(guid))
                {
                    File.WriteAllText(Path.Combine(dir, "area.txt"), guid);
                    write(guid + ".json", area);
                    foreach (Kingmaker.EntitySystem.SceneEntitiesState scene in area.GetAdditionalSceneStates())
                        if (scene != null && scene.IsSceneLoaded && !string.IsNullOrEmpty(scene.SceneName))
                            write(guid + scene.SceneName.ToLowerInvariant() + ".json", scene);
                }
                foreach (DirectoryInfo old in new DirectoryInfo(root).GetDirectories().OrderByDescending(d => d.CreationTimeUtc).Skip(StatedumpKeep))
                    try { old.Delete(true); } catch (Exception) { }
            }
            catch (Exception ex) { Log("Co-op: state-dump failed: " + ex); return "fail: state-dump: " + ex.GetType().Name + ": " + ex.Message; }
            return "ok: state written to logs/state/" + Path.GetFileName(dir) + " (" + files + " files, " + (bytes / 1024).ToString(CultureInfo.InvariantCulture) + " KB, " + sw.ElapsedMilliseconds + " ms)";
        }
        #endregion
#else
        void StatehashTick(float dt, Session session) { }
        bool OnStatehashMessage(string topic, Dictionary<string, string> v, int fromPlayer) { return false; }
        string BotStatehash(string[] w, Session session) { return null; }
        string BotStatedump(string[] w, Session session) { return null; }
#endif
    }
}

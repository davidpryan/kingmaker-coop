using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    /// <summary>Everything the co-op logic needs from the running game. Implemented by GameBridge.</summary>
    public interface IGame
    {
        bool InGame { get; }
        string AreaId { get; }
        /// <summary>Folder holding the game's save files (*.zks).</summary>
        string SaveFolder { get; }
        bool Paused { get; set; }
        List<PartySlot> GetParty();
        void Execute(CommandMsg cmd);
        List<UnitSnapshot> Snapshot();
        void ApplySnapshot(List<UnitSnapshot> units);

        // ---- shared belongings
        /// <summary>Party inventory totals, gold and the main character's experience. Null when unavailable.</summary>
        InventoryState GetInventory();
        /// <summary>Client: make the local inventory match the host's. Surplus of the ids in keepSurplus is left alone for now.</summary>
        void ApplyInventory(InventoryState host, ICollection<string> keepSurplus, bool keepGoldSurplus);
        /// <summary>Host: move up to count of an item from loot lying in the area into the party inventory, for this player's pick-up (n-edge E9: the containers that player named come first). Returns how many moved.</summary>
        int TakeLoot(int player, string itemGuid, int count);
        /// <summary>Host: move up to amount of coins from loot lying in the area into the party's gold, for this player's pick-up (n-edge E8: from the containers that player named). Returns how much moved.</summary>
        long TakeGold(int player, long amount);
        /// <summary>One blueprint id per equipment slot of a party member ("" for empty); null if the unit is unknown.</summary>
        List<string> GetEquipment(string unitId);
        /// <summary>Make a party member's equipment match. Safe to call repeatedly; does what it can each time.</summary>
        void ApplyEquipment(string unitId, List<string> slots);

        // ---- save handoff
        /// <summary>A number that changes when the party levels up.</summary>
        int PartyLevelSum { get; }
        /// <summary>In-game clock in hours (jumps when the party rests).</summary>
        double GameHours { get; }
        /// <summary>Host: start writing a save. Returns false if the game cannot save right now.</summary>
        bool BeginSave();
        /// <summary>True while a save started by BeginSave is still being written.</summary>
        bool SaveInProgress { get; }
        /// <summary>Client: load the save file at this path. Returns false if that could not be started.</summary>
        bool LoadSave(string path);
        /// <summary>True while a conversation or cutscene is running. What it changes in the story only happens on the host.</summary>
        bool StoryBusy { get; }

        // ---- keeping players in step
        /// <summary>The game's own version string, compared between players.</summary>
        string GameVersion { get; }
        /// <summary>Other enabled mods as "id version", compared between players.</summary>
        List<string> OtherMods { get; }
        /// <summary>This mod's own version (from its Info.json), compared between players.</summary>
        string ModVersion { get; }
        /// <summary>Downloadable content enabled in this copy of the game, by name, sorted; compared between players.</summary>
        List<string> Dlcs { get; }
        /// <summary>Keep the game running while its window is not focused, so an alt-tabbed player does not stall the session.</summary>
        void KeepRunningInBackground(bool on);

        // ---- diagnostics
        /// <summary>A summary of this game's state as named values (party hit points, equipment, gold, unit counts...).
        /// The host sends its own every few seconds and clients log where theirs differs.</summary>
        Dictionary<string, string> GetDigest();
        /// <summary>Story flags that are set, by blueprint id, with their values.</summary>
        Dictionary<string, string> GetFlags();
        /// <summary>#155: a value that changes whenever GetFlags would return something else, cheap and without
        /// allocation; 0 when not known (the session then reads the flags every time, as before).</summary>
        long FlagsSignature { get; }
        /// <summary>Make the local story flags equal to the given set. Returns how many were changed.</summary>
        int ApplyFlags(Dictionary<string, string> flags);
        /// <summary>A message from the game layer on another machine (conversations, trades). fromPlayer is 0 for the host.</summary>
        void OnGameMessage(string topic, Dictionary<string, string> values, int fromPlayer);
        void Log(string text);
    }

    /// <summary>
    /// Optional, next to IGame: story state that can be corrected in place, without loading the host's save.
    /// Implemented by GameBridge; a game that does not implement it keeps the old behaviour (every story
    /// difference is settled by loading the host's save).
    /// </summary>
    public interface IStoryRepair
    {
        /// <summary>The state-check keys (for example "story.quests") this copy may be able to correct in place.</summary>
        ICollection<string> PatchableStoryKeys { get; }
        /// <summary>Host: the detail behind these keys, as named values. Keys it cannot describe are left out.</summary>
        Dictionary<string, string> GetStoryDetail(ICollection<string> keys);
        /// <summary>Client: make this copy match the host's detail for these keys. Returns the keys it refused or could
        /// not correct (empty when it applied all of them). Must log its own reasons.</summary>
        ICollection<string> ApplyStoryDetail(ICollection<string> keys, Dictionary<string, string> detail);
    }

    /// <summary>
    /// Thread "kingdom": which parts of the story.kingdom fingerprint ("founded=..;turn=..;bp=..;unrest=..;name#..;
    /// resources=..;finished=..;events=n:h;regions=n:h;leaders=n:h") a client may copy from the host in place.
    /// Game-free, so the rules can be tested without the game. Plain values (turn, build points, unrest, name) may be
    /// copied; the finished-events history only when the host's list is this copy's with entries removed (the host
    /// trims it each day; new entries come from resolving events, which this copy does not do); everything else
    /// (founding, claimed resources, events and projects, regions and buildings, advisors) only with the host's save.
    /// </summary>
    public static class KingdomPatch
    {
        public static readonly string[] PlainParts = { "turn", "bp", "unrest", "name" };
        public const string FinishedPart = "finished";

        /// <summary>The fingerprint's parts by name ("bp", "events", ...). The name part is "name#hash".</summary>
        public static Dictionary<string, string> Parts(string print)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(print)) return d;
            foreach (string p in print.Split(';'))
            {
                if (p.Length == 0) continue;
                int cut = p.IndexOfAny(new[] { '=', '#' });
                string name = cut < 0 ? p : p.Substring(0, cut);
                d[name] = cut < 0 ? "" : p.Substring(cut + 1);
            }
            return d;
        }

        /// <summary>Names of the parts that differ, in the host's order, then parts only this copy has.</summary>
        public static List<string> Differing(string hostPrint, string herePrint)
        {
            var host = Parts(hostPrint); var here = Parts(herePrint);
            var names = new List<string>();
            foreach (var kv in host) { string h; if (!here.TryGetValue(kv.Key, out h) || h != kv.Value) names.Add(kv.Key); }
            foreach (var kv in here) if (!host.ContainsKey(kv.Key)) names.Add(kv.Key);
            return names;
        }

        /// <summary>
        /// The places in <paramref name="here"/> to remove so that it equals <paramref name="host"/> (both in order),
        /// highest first; null when the host's list is not this copy's with entries removed.
        /// </summary>
        public static List<int> RemovalsToMatch(IList<string> here, IList<string> host)
        {
            if (here == null || host == null || host.Count > here.Count) return null;
            var keep = new List<int>();
            int j = 0;
            for (int i = 0; i < here.Count && j < host.Count; i++) if (here[i] == host[j]) { keep.Add(i); j++; }
            if (j < host.Count) return null;
            var remove = new List<int>();
            int at = keep.Count - 1;
            for (int i = here.Count - 1; i >= 0; i--) { if (at >= 0 && keep[at] == i) { at--; continue; } remove.Add(i); }
            return remove;
        }

        /// <summary>
        /// Decide whether this copy's kingdom can be brought to the host's by copying values. Null when it can (then
        /// <paramref name="removeFinished"/> lists the finished-history entries to drop, highest first), else why not.
        /// The host's finished list may be null (not sent), which is fine only when that part already matches.
        /// </summary>
        public static string Plan(string hostPrint, string herePrint, IList<string> hostFinished, IList<string> hereFinished, out List<int> removeFinished)
        {
            removeFinished = new List<int>();
            if (string.IsNullOrEmpty(hostPrint) || string.IsNullOrEmpty(herePrint)) return "no kingdom fingerprint";
            if (hostPrint == "none" || herePrint == "none") return hostPrint == herePrint ? null : "the kingdom exists on only one copy";
            List<string> differ = Differing(hostPrint, herePrint);
            var unsafeParts = differ.Where(p => Array.IndexOf(PlainParts, p) < 0 && p != FinishedPart && !Kingdomdeep.IsCopiedPrintPart(p)).ToList();   // kbuffs/kdecks/ktimeline/kday/kecon/kstats/kunrestlog: copied by the game part, which refuses what it cannot copy
            if (unsafeParts.Count > 0) return "differs in " + string.Join(", ", unsafeParts.ToArray()) + " (only the host's save carries those)";
            if (differ.Contains(FinishedPart))
            {
                if (hostFinished == null || hereFinished == null) return "the finished-events history differs and the host did not send it";
                removeFinished = RemovalsToMatch(hereFinished, hostFinished);
                if (removeFinished == null) { removeFinished = new List<int>(); return "the host's finished-events history has entries this copy lacks (an event was resolved there)"; }
            }
            return null;
        }
    }

    /// <summary>
    /// Optional, next to IGame (thread "recover"): catching up from the host's live state without loading a save,
    /// difference reports, and a co-op save kept ready on the host. Implemented by GameBridge; a game without it keeps
    /// the old behaviour (the button asks for a save at once, no reports, no save kept ready).
    /// </summary>
    public interface IRecoverGame
    {
        /// <summary>Host: everything a client needs to catch up, as named values: units (positions, damage, life
        /// state, buffs, sides), party inventory, gold, equipment, story flags, and the story detail behind the given
        /// story keys. Null when it cannot be collected now (loading, conversation, cutscene).</summary>
        Dictionary<string, string> GetCatchUp(ICollection<string> storyKeys);
        /// <summary>Client: apply a package from GetCatchUp in one go through the usual corrections. False when it was
        /// refused here (busy, another area). The summary says what was done or why not.</summary>
        bool ApplyCatchUp(Dictionary<string, string> package, out string summary);
        /// <summary>Host: a moment for a background co-op save: no fight, conversation, cutscene, loading or world-map travel.</summary>
        bool QuietForReadySave { get; }
        /// <summary>Host: full path of the co-op save the last BeginSave wrote, or null when not known or gone.</summary>
        string LastCoopSavePath { get; }
        /// <summary>Host (#22): full path of the save this game was loaded from (the same campaign by definition), or null.</summary>
        string LoadedSavePath { get; }
        /// <summary>Write a difference report into the mod's logs folder. Returns the file's path, or null.</summary>
        string WriteDiffReport(string fileName, string text);
        /// <summary>The newest lines of this copy's co-op log (corrections and notes), oldest first.</summary>
        List<string> RecentLog(int max);
        /// <summary>Client: no automatic catch-up now (the party is fighting: values come and go by the second).</summary>
        bool BusyForAutoCatchUp { get; }
    }

    /// <summary>
    /// Optional, next to IGame (thread "travelsave", issue #187): what the session needs when the host travels into a
    /// place where the game will not save (a fight, a conversation or a cutscene on arrival). Implemented by
    /// GameBridge; a game without it keeps the old behaviour (the save is made after arrival, however long that takes).
    /// </summary>
    public interface ITravelGame
    {
        /// <summary>Host: full path of the save the game layer made in the loading screen of the area change that
        /// brought the host into the area it is in now (written, on disk), or null when there is none.</summary>
        string ArrivalSavePath { get; }
        /// <summary>Host: what another copy needs to make the same area change by itself (the game's id of the point
        /// the host entered its area by), or null when not known or not something to follow (a loaded save, the world map).</summary>
        string ArrivalPoint { get; }
        /// <summary>Client: change area by that point, as the host did. False (and why) when this copy cannot.</summary>
        bool FollowHost(string point, out string why);
    }

    /// <summary>
    /// Optional, next to IGame (#268): which areas are the kingdom's own screens (the kingdom map and the settlements'
    /// build areas). The host's visits there are not followed by the others. Implemented by GameBridge.
    /// </summary>
    public interface IKingdomScreenGame
    {
        /// <summary>True when the area (as IGame.AreaId names it) is the kingdom screen or a settlement screen.</summary>
        bool IsKingdomScreenArea(string area);
    }

    public enum SessionMode { Offline, Host, Client }

    /// <summary>
    /// Shared-party co-op: every player runs the game on the same save. The host owns the session,
    /// decides who controls which party member, relays orders, and sends periodic corrections.
    /// Runs entirely on the game thread; call Update once per frame.
    /// </summary>
    public partial class Session
    {
        public const int HostId = 0;
        const float LobbyInterval = 1f;
        const float SnapshotInterval = 0.25f;
        public const string ReceivedSaveFile = "Coop sync from host.zks";

        readonly IGame _game;
        ITransport _net;

        public SessionMode Mode { get; private set; }
        public int LocalId { get; private set; }
        public string Status { get; private set; }
        public string HostArea { get; private set; }
        public List<PlayerInfo> Players { get; private set; }
        public List<PartySlot> Party { get; private set; }
        /// <summary>Latest message about sending or receiving a save file.</summary>
        public string SaveNotice { get; private set; }

        /// <summary>Host: save and send automatically when a player joins and after area changes, rests and level-ups.</summary>
        public bool AutoSendSaves = true;
        /// <summary>Client: load the host's save as soon as it arrives.</summary>
        public bool AutoLoadSaves = true;
        /// <summary>Mirror the host's inventory, gold, experience and each owner's equipment.</summary>
        public bool SyncBelongings = true;

        /// <summary>Differences between players that commonly cause trouble (game version, other mods). Shown in the mod window.</summary>
        public List<string> Warnings { get; private set; }
        readonly Dictionary<int, double> _lastResync = new Dictionary<int, double>();
        const double ResyncCooldownSeconds = 10;

        // ---- story sync without needless reloads
        // The host no longer pushes a save after every conversation, level-up, rest or party change. It sends its
        // state summary at once instead, and a client asks for a save only if its own story state really differs.
        const string StoryPrefix = "story.";
        const double ClientSettleSeconds = 12;      // after arriving in the game, before a client may ask again
        const double MinHandoffGapSeconds = 20;     // host: between two saves sent
        const double AwaitReadySeconds = 120;       // host: how long to wait for clients still loading the last one
        double _arrivedAt = -1000, _lastHandoffAt = -1000;
        readonly Dictionary<int, double> _awaitingSinceFor = new Dictionary<int, double>();   // host: player id -> when the save they are loading was sent (#397, per player)
        bool _settleDone = true;   // false from an arrival until the settle time has passed once (DeriveClientPhase)
        int _storyDiffStreak, _fruitlessReloads;
        /// <summary>The story values (key -> the host's value) the last automatic save ask was for: when this copy has
        /// them all afterwards, that reload worked, even if the host's story moved on meanwhile (soak 2026-12-08).</summary>
        Dictionary<string, string> _askedStory;
        // Rearm (fourth review pass): every story key automatic reloads stopped for since the last clean check. After a
        // re-arm, a difference made only of these keys stops again at once instead of costing three more reloads.
        HashSet<string> _stuckStory;
        double _resyncAnswerDue;
        const double ResyncAnswerSeconds = 90;

        /// <summary>Host: a save for the others is being made, sent, or still being loaded by someone.</summary>
        public bool HandoffPending { get { return _handoff != Handoff.Idle || _saveQueue.Count > 0 || _awaitingReady.Count > 0; } }
        const int MaxFruitlessReloads = 3;
        bool _digestUrgent;
        readonly HashSet<int> _awaitingReady = new HashSet<int>();   // host: players still loading the last save
        /// <summary>How many saves this session has asked for or sent because story state differed (for the log and tests).</summary>
        public int StoryResyncs { get; private set; }
        /// <summary>Client, switch "rearm": times automatic reloads started again for a new story difference after they had stopped.</summary>
        public int Rearms { get; private set; }
        /// <summary>#430 step 0: this copy's asks for the host's whole save, counted by cause (report only, switch "saveasks").</summary>
        public readonly Saveasks SaveAsks = new Saveasks();
        /// <summary>Client: per story key, corrections in place tried, done, and asks for the host's save it ended in (src/Storyfix.cs).</summary>
        public readonly Storyfix.Counts StoryFixes = new Storyfix.Counts();
        string _catchUpCause;   // the cause of the RequestResync that started the catch-up, for its fallback save ask

        /// <summary>#430 step 0: count one whole-save ask by its cause and log it with the last request sent before it.</summary>
        void NoteSaveAsk(string cause)
        {
            if (!FeatureSwitches.On(FeatureSwitches.SaveAsks)) return;
            _game.Log(SaveAsks.Record(cause, _now));
        }

        // ---- story repair in place ("patch first, reload last")
        // A story key that differs is first corrected in place from the host's detail (game messages repair.ask and
        // repair.data, answered by the host's IStoryRepair). Only if that is refused, or the key still differs after
        // MaxRepairTries or RepairGiveUpSeconds, does the client ask for the host's save as before.
        public const string RepairAskTopic = "repair.ask", RepairDataTopic = "repair.data";
        /// <summary>Client: try to correct story differences in place before asking for the host's save.</summary>
        public bool RepairInPlace = true;
        const int MaxRepairTries = 2;
        const double RepairAnswerSeconds = 10;     // an ask without an answer by then counts as a spent try
        const double RepairGiveUpSeconds = 30;     // from the first try: after this, load the save
        const double RepairAnswerGapSeconds = 3;   // host: between two answers to the same player
        const int MaxRepairValues = 4500;          // below the 5000 values Protocol accepts in one game message
        readonly Dictionary<string, int> _repairTries = new Dictionary<string, int>();
        readonly HashSet<string> _repairRefused = new HashSet<string>();
        double _repairAskDue, _repairFirstAt = -1;
        string _repairLastSaid = "";
        // #483 follow-up: a correction counts as done only when the state check finds the key in step afterwards (at
        // once, against the host's last summary, or at the next check: a change the game makes a frame later).
        Dictionary<string, string> _repairHostDigest;                           // the host's summary the last check compared with
        readonly HashSet<string> _repairVerify = new HashSet<string>();         // keys applied in place, not yet confirmed
        readonly Dictionary<int, double> _repairAnsweredAt = new Dictionary<int, double>();   // host: player -> time
        /// <summary>How many repair answers this client has applied, and how many it asked for (for the log and tests).</summary>
        public int StoryRepairsApplied { get; private set; }
        public int StoryRepairsAsked { get; private set; }

        // ---- test bot plumbing
        /// <summary>A bot message arrived: sender's player id (0 = host) and text.</summary>
        public Action<int, string> BotMessage;
        /// <summary>Client: called after every comparison with the host's summary, with the report text.</summary>
        public Action<string> StateChecked;
        /// <summary>Thread "playreport": a difference report was written (reason; the player it is for, -1 for this copy's own).</summary>
        public event Action<string, int> DiffReported;
        /// <summary>Thread "playreport", host: a player left the session (id, name, how; lost: without saying goodbye).</summary>
        public event Action<int, string, string, bool> PlayerDropped;
        public string LastStateCheck { get; private set; }
        /// <summary>Client: state checks made, and how many found a difference (for the test bot's metrics).</summary>
        public int StateChecksDone { get; private set; }
        public int StateChecksDiffering { get; private set; }
        /// <summary>Client: saves of the host's this copy started loading by itself (for the test bot's metrics).</summary>
        public int SavesLoaded { get; private set; }

        // ---- diagnostics
        const float DigestInterval = 5f;
        float _digestTimer;
        string _lastDigestReport = "";
        /// <summary>Why the most recent OnLocalCommand answered as it did (for the log).</summary>
        public string LastVerdict { get; private set; }
        /// <summary>Audit 2026-12-08: orders OnLocalCommand cancelled on this copy, ever, and the newest one's verdict. The
        /// test bot compares the count before and after an action that gives an order, so "ok: ... ordered to ..."
        /// for an order that never ran here fails instead of passing.</summary>
        public int LocalCancels { get; private set; }
        public string LastCancel { get; private set; }
        bool CancelHere(string verdict) { LastVerdict = verdict; LastCancel = verdict; LocalCancels++; return false; }

        /// <summary>
        /// True on a joined client: the host decides damage, healing and what non-party units do,
        /// so this machine must not apply its own results.
        /// </summary>
        public bool HostDecidesOutcomes { get { return Mode == SessionMode.Client && PhaseRules.IsJoined(_phase.Current); } }

        string _localName = "Player";
        /// <summary>Who owns, made and controls which unit (src/Entities.cs, step S1 of docs/research/players-architecture.md).</summary>
        readonly EntityTable _entities = new EntityTable(MaxSummoners);
        readonly Dictionary<int, PlayerInfo> _connToPlayer = new Dictionary<int, PlayerInfo>(); // host only
        int _hostConn = -1;        // client only
        bool _welcomed;            // client only
        int _nextPlayerId = 1;
        readonly Dictionary<string, int> _seatOf = new Dictionary<string, int>();   // host, switch "seats": a person's (identity's) player id this session
        readonly HashSet<int> _seatsGiven = new HashSet<int>();   // host, switch "seats": every id handed out this session, a second live copy's too
        readonly Dictionary<int, string> _seatKeyOf = new Dictionary<int, string>();   // host, switch "seats": whose (memory key) each id handed out was
        bool _lobbyDirty;
        string _lastPartyKey = "";
        float _lobbyTimer;
        // Design docs/design/efficiency.md stage 1 (src/Cadence.cs): the snapshot step (heavy) and the belongings step
        // (deferrable) share one planner, so in a short frame they no longer both run.
        readonly Cadence _cadence = new Cadence();
        Cadence.Lane _snapLane, _belongingsLane;
        /// <summary>The planner of the session's periodic steps (tests and the frame-cost report read its counts).</summary>
        public Cadence Cadence { get { return _cadence; } }
        bool _lastPaused;
        bool _hostPaused;   // client: the latest pause state heard from the host, applied on arriving in the game
        bool _wasInGame;
        FileStream _incomingSave;   // client only: the open .part file the pieces are written to (#154)
        long _incomingBytes;          // client only: bytes written to it so far
        int _incomingPercent;
        bool _incomingAuto;
        Message _latestSnapshot;      // client only
        long _incomingSize;
        // Host only: what is left of the save being handed out, paced so no transport is flooded. #154: only the small
        // SaveBegin and SaveEnd messages wait here; the pieces between them are read from _saveSource one at a time
        // when the lane has room, so _saveQueue.Count > 0 still means "a save is being sent".
        readonly Queue<byte[]> _saveQueue = new Queue<byte[]>();
        Stream _saveSource;           // host only: the save file being sent, open for reading (#25: or the parts built from it, in memory)
        long _saveSourceBase;         // where the save starts in _saveSource
        // n-edge C2: each recipient's own place in the save (SaveBegin due, bytes sent, SaveEnd sent); the queue keeps
        // SaveBegin and SaveEnd until every recipient has had both, and each piece is read at that recipient's offset.
        readonly Savecursors _saveCursors = new Savecursors(Protocol.SaveChunkBytes);
        string _saveSourcePath; DateTime _saveSourceStamp;
        float _saveTimer;
        const float SaveChunkInterval = 0.05f;   // only for a transport without a bulk lane (ISendLanes)
        /// <summary>Host: save pieces are handed to the bulk lane only while it stays within this for every player.</summary>
        public const long MaxBulkQueuedBytes = 512 * 1024;

        // ---- belongings
        const float BelongingsInterval = 1f;
        const float InventoryResendInterval = 5f;
        const float LootGraceSeconds = 4f;
        const long MaxGoldPerReport = 1000000;
        float _sinceInventorySent;
        double _now;
        InventoryState _hostInventory;      // client: latest from host; host: last sent
        InventoryState _prevLocal;          // client: local totals after the last apply
        readonly Dictionary<string, double> _lootGrace = new Dictionary<string, double>();
        double _goldGraceUntil;
        /// <summary>Client, thread "reward": what action lists added here since the last belongings tick, and its counters.</summary>
        public readonly RewardBook Rewards = new RewardBook();
        // Client, after a deal made here: until the host's inventory shows the deal (or TradeHoldSeconds pass), its
        // gold and the traded items are not taken from the host, whose last figures may still be from before the deal.
        const double TradeHoldSeconds = 2 * InventoryResendInterval;
        double _tradeHoldUntil;
        // n-edge E2: client. Deals noted here and not yet confirmed by the host ("vendor.done"), and the number of the
        // host inventory message that was the newest when the last one was confirmed (-1: none confirmed). Any inventory
        // message after that was sent after the host made every deal, so it shows them whatever else changed the gold
        // (another player's deal in the same second, which made the old equality wait run to its time limit).
        int _tradesUnconfirmed, _hostInventorySeq;
        int _tradeConfirmedAt = -1;
        readonly HashSet<string> _tradeItems = new HashSet<string>();
        readonly Dictionary<string, string> _sentEquip = new Dictionary<string, string>();        // unit -> joined slots we last sent
        readonly Dictionary<string, List<string>> _wantedEquip = new Dictionary<string, List<string>>(); // unit -> slots its owner reported

        // ---- automatic save handoff (host)
        const float HandoffSettleSeconds = 3f;
        const float HandoffSaveTimeout = 60f;
        const double RestJumpHours = 4;
        enum Handoff { Idle, Settling, Saving }
        Handoff _handoff;
        float _handoffTimer;
        string _handoffReason = "";
        string _watchArea;
        int _watchLevels = -1;
        double _watchHours = -1;
        bool _watchStoryBusy;

        // ---- phases (thread "phases"): see the "phases" part near the end of this class
        readonly PhaseLogGate _phaseGate = new PhaseLogGate();
        PhaseMachine _phase;
        readonly Dictionary<int, PhaseMachine> _playerPhases = new Dictionary<int, PhaseMachine>();   // host: player id -> the host's view
        readonly Dictionary<int, SessionPhase> _reportedPhase = new Dictionary<int, SessionPhase>();  // host: player id -> what they last reported
        readonly HashSet<int> _joining = new HashSet<int>();   // host: players who joined from elsewhere and have not been sent a save yet
        readonly HashSet<int> _saveDelivered = new HashSet<int>();   // host: players the last save has been handed over to in full
        bool _loadingHostSave, _loadSeenOut;                    // client: the host's save was handed to the game to load
        double _loadStartedAt;
        string _phaseSent = "";

        /// <summary>Thread "guard": counts automatic actions per minute in session time and pauses one that loops (see GuardBook).</summary>
        public readonly GuardBook Guards;

        public Session(IGame game)
        {
            _game = game;
            DecideReset();   // #433
            Guards = new GuardBook(() => _now, text => _game.Log(text));
            _phase = new PhaseMachine("", false, PhaseLog, _phaseGate, 0);
            Players = new List<PlayerInfo>();
            Party = new List<PartySlot>();
            Warnings = new List<string>();
            Status = "Offline";
            HostArea = "";
            SaveNotice = "";
            LeaveNotice = "";
            RejoinTarget = "";
            LoadPauseNotice = "";
        }

        public bool AreaMismatch
        {
            get { return Mode == SessionMode.Client && _welcomed && _game.InGame && HostArea != "" && HostArea != _game.AreaId; }
        }

        // ---------------------------------------------------------------- start / stop

        public void StartHost(int port, string name)
        {
            Stop();
            Transport tcp = null;
            try
            {
                tcp = new Transport();
                tcp.Listen(port);
            }
            catch (Exception ex)
            {
                if (tcp != null) tcp.Dispose();
                Status = "Could not host: " + ex.Message;
                return;
            }
            StartHost(tcp, name, "Hosting on port " + port);
        }

        /// <summary>Host over any transport that is already listening (TCP or a Steam lobby).</summary>
        public void StartHost(ITransport listening, string name, string status)
        {
            Stop();
            DecideReset();   // #433
            CancelRejoin(); _rejoinFactory = null; RejoinTarget = ""; LeaveNotice = ""; TurnNotice = "";   // #396
            _localName = Clean(name);
            LogScrub.Learn(_localName, true);   // #79: about.txt names this copy's own alias
            _net = Blackbox.Wrap(Wrapped(listening), "host", _game, () => _now, BlackboxPlayer);   // thread "blackbox": session recording
            _game.KeepRunningInBackground(true);
            Mode = SessionMode.Host;
            IncomingConnections = 0;
            LastProblem = "";
            LocalId = HostId;
            Players.Add(new PlayerInfo { Id = HostId, Name = _localName });
            _lastPaused = _game.Paused;
            _lobbyDirty = true;
            Status = status;
            _game.Log("Hosting as " + _localName + " (" + status + ")");
            _wasInGame = _game.InGame;   // the host's phase (Hosting or HostLoading) from the start; only clients use it to notice arriving
            RefreshPhase();
        }

        /// <summary>Why the last attempt to join (or the last session) ended, kept after the window falls back to "Offline".</summary>
        public string LastProblem { get; private set; } = "";
        /// <summary>Host: connections that reached this machine since hosting started (0 = nothing got through).</summary>
        public int IncomingConnections { get; private set; }

        void NoteProblem(string text)
        {
            LastProblem = text;
            _game.Log("Co-op: " + text);
        }

        public void Join(string host, int port, string name)
        {
            Func<ITransport> connect = () => { var t = new Transport(); t.Connect(host, port); return t; };
            Join(connect(), name, "Connecting to " + host + ":" + port + "...", connect, host + ":" + port);
        }

        /// <summary>Join over any transport that is already connecting (TCP or a Steam lobby). No automatic rejoin.</summary>
        public void Join(ITransport connecting, string name, string status)
        {
            Join(connecting, name, status, null, "");
        }

        /// <summary>
        /// Join over a transport that is already connecting. reconnect, if given, makes a fresh transport to the same
        /// host; it is used to rejoin automatically after the connection is lost, and by the Rejoin button.
        /// </summary>
        public void Join(ITransport connecting, string name, string status, Func<ITransport> reconnect, string target)
        {
            CancelRejoin();
            DecideReset();   // #433: a first join; a reconnect keeps the store (its counts go on)
            _rejoinOfId = 0;   // a join the player started is a first join
            _rejoinFactory = reconnect;
            RejoinTarget = target ?? "";
            LeaveNotice = ""; TurnNotice = "";   // #396
            BeginJoin(connecting, name, status);
        }

        void BeginJoin(ITransport connecting, string name, string status)
        {
            StopFor("joining again");
            _localName = Clean(name);
            LogScrub.Learn(_localName, true);   // #79
            _net = Blackbox.Wrap(Wrapped(connecting), "client", _game, () => _now, BlackboxPlayer, Rejoining);   // thread "blackbox": session recording
            _game.KeepRunningInBackground(true);
            Mode = SessionMode.Client;
            CarryLoad();   // savecarry: the host saves kept from an earlier session
            LocalId = -1;
            Status = status;
            LastProblem = "";
            _attemptStartedAt = _now;
            _hostAskedUntil = 0;   // #49
            RefreshPhase();
        }

        /// <summary>
        /// Optional: wraps every transport a session starts on (hosting or joining, TCP or Steam). Main uses it to put a
        /// simulated slow network in between when autotest/lag.txt exists. Null = the transport is used as it is.
        /// </summary>
        public Func<ITransport, ITransport> WrapTransport;

        ITransport Wrapped(ITransport transport)
        {
            if (WrapTransport == null || transport == null) return transport;
            try { return WrapTransport(transport) ?? transport; }
            catch (Exception ex) { _game.Log("Co-op: could not wrap the network connection (" + ex.Message + "); using it as it is"); return transport; }
        }

        /// <summary>The transport in use, so the mod window can offer transport-specific buttons.</summary>
        public ITransport Net { get { return Blackbox.Inner(_net); } }
        /// <summary>Thread "blackbox": the session recorder, or null when this session is not recorded.</summary>
        public BlackboxRecorder Recorder { get { return Blackbox.Of(_net); } }
        int BlackboxPlayer(int conn) { PlayerInfo p; return Mode == SessionMode.Host ? (_connToPlayer.TryGetValue(conn, out p) ? p.Id : -1) : (conn == _hostConn ? HostId : -1); }

        /// <summary>Stop the session on purpose (the Leave button, the mod switched off in the mod manager, a reload):
        /// automatic reconnect attempts end too, or they would start again once the copy runs (#328 item 4).
        /// Internal restarts (BeginJoin) use StopFor and keep them.</summary>
        public void Stop() { CancelRejoin(); StopFor("stopped"); }

        /// <summary>
        /// Test aid (thread "soak"): closes this copy's connections at the network, the way a failure would (no
        /// goodbye). A client that joined by address then reconnects by itself (Rejoining); the host drops the players.
        /// False when there is nothing to close.
        /// </summary>
        public bool DropConnectionForTest()
        {
            if (_net == null || Mode == SessionMode.Offline) return false;
            if (Mode == SessionMode.Client)
            {
                if (_hostConn < 0) return false;
                _game.Log("Co-op: test: dropping the connection to the host without a goodbye");
                _net.Disconnect(_hostConn);
                return true;
            }
            List<int> conns = _connToPlayer.Keys.ToList();
            if (conns.Count > 0) _game.Log("Co-op: test: dropping " + conns.Count + " player connection(s) without a goodbye");
            foreach (int conn in conns) _net.Disconnect(conn);
            return conns.Count > 0;
        }

        /// <summary>Stop the session; why goes into the phase log ("phase: InStep -> Leaving (why)").</summary>
        void StopFor(string why)
        {
            if (Mode != SessionMode.Offline) MoveOwnPhase(SessionPhase.Leaving, why);
            foreach (KeyValuePair<int, PhaseMachine> kv in _playerPhases.ToList()) MovePlayerPhase(kv.Key, kv.Value, SessionPhase.Leaving, "the session stopped");
            _playerPhases.Clear(); _reportedPhase.Clear(); _joining.Clear(); _saveDelivered.Clear();
            DropHostSwitches();   // audit A1
            _loadingHostSave = false; _phaseSent = ""; _loadTimingDue = false; _sendWatch.Clear(); _sendSentAt.Clear(); _sendStartFor.Clear();
            _savePartsHave.Clear(); _savePartsSending = null; LastSaveParts = "";   // #25
            PartsReset();   // #25 step 2: what each player keeps is forgotten; this copy's kept save is removed
            LoadMem.Cancel(); Deferred.Quiet = false; Deferred.Flush();   // #424
            ReleaseDropPause();   // switch "rejoinhold"
            _panelTracker.Clear();   // switch "syncpanel" (review L5): the next session's panel starts with nobody gone
            ReleaseLoadPause();
            ReleaseMenuPause("the session ended");   // #251: never left paused for a host that is gone
            if (_net != null) { SayBye(); _net.Dispose(); _game.KeepRunningInBackground(false); }
            _byeReason = "";
            TurnReset();   // #396 (TurnNotice stays: it is the line after the session)
            _heardFrom.Clear(); _connLoading.Clear(); _connWasInGame.Clear(); _playerKeys.Clear(); _departed.Clear(); _sharedIdentities.Clear(); _rejoinedFrom.Clear(); _memoryCampaign = null; _memoryText = null; _memoryCheckAt = 0; _helloAt.Clear(); _strangers.Clear(); _closedConns.Clear();
            ResetJoinAsks();   // #49
            _bothTheirs.Clear(); _bothSent = null; _bothCheckAt = 0;   // #394
            _hostLoading = false; _hostAwaySince = -1; _quietShown = false; _aliveTimer = 0; _sentAliveInGame = null; _backInGameAt = -1000;
            _unechoedSince = -1; _aliveUnechoed = 0;   // switch "rejoinhold": one-way link watch
            Loads.ForgetPeer(); _ownOutSince = -1; _ownWasIn = false;   // #397
            ResetActivity();   // thread "activity"
            _unknownTopics.Clear(); MixedVersions = false; HostModVersion = "";   // issue #50
            _net = null;
            Warnings.Clear(); _lastResync.Clear(); _syncButton.Reset(); SyncButtonNote = "";
            Mode = SessionMode.Offline;
            LocalId = HostId;
            Players.Clear();
            Party.Clear();
            _entities.ClearOwners(); _entities.ClearGrants();
            _standins.Clear(); _standinTickAt = -1000; StandinNotice = "";   // thread "standin" (the client's own choice is kept for the next session)
            _hostTable.ClearOwners(); _hostTable.ClearParents(); _hostTable.ClearGrants(); _hostTableVersion = -1; _entitySentVersion = -1; _entitySentAt = -1000;
            _recHost.Clear(); _recReplica.Clear(); _recTableVersion = -1; _recSentAt = -1000;   // step S4
            _connToPlayer.Clear();
            _hostConn = -1;
            _welcomed = false;
            ResetRefusals();
            _playerArea.Clear(); _sentAliveArea = null; _orderNotSentLoggedAt = -1000; _otherAreaLoggedAt.Clear();
            _snapSentAt.Clear(); _snapHeld.Clear(); SnapshotsHeld.Clear(); _snapHeldSaidAt = -1000;   // #258
            ResetSnapshotCounters();   // crowd-report
            ResetTravel(); ArrivalSavesSent = TravelFollowsAsked = TravelFollowsDone = OrdersKeptFromOtherArea = 0; _ordersKeptSaidAt = -1000;   // #187
            _heldWhileSaving.Clear(); _heldEpisode.Clear(); _heldNames.Clear();
            _clientHeld.Clear(); _clientHeldEpisode = 0; _clientHeldOtherLoading = false;   // #381
            SaveStoreProblem = null; _saveFailedSaidAt.Clear();
            _handlerFailureTimes.Clear(); _handlerFailureLoggedAt.Clear(); _handlerFailureQuiet.Clear(); _handlerFailureStackShown.Clear();
            _nextPlayerId = 1; _seatOf.Clear(); _seatsGiven.Clear(); _seatKeyOf.Clear();
            _lastPartyKey = "";
            if (_incomingSave != null || (SaveNotice ?? "").StartsWith("Receiving the host's save")) SaveNotice = Rejoinnote.TransferCut;   // a percentage must not outlive the transfer
            DropIncomingSave(); _loadWaitTarget = null;
            DropOutgoingSave(); _saveFor = null; _needSave.Clear();
            SavePrepSweep(); _saveWorker.Stop();   // design stage 5: the worker ends after the jobs it has; a dropped job's file is closed when it is done, or by the collector
            _newcomerWaiting = false; _blockedFor = 0; _awaitingReady.Clear(); _storyDiffStreak = 0; _fruitlessReloads = 0; _askedStory = null; _stuckStory = null; _resyncAnswerDue = 0; _digestUrgent = false; _arrivedAt = -1000; _settleDone = true; _lastHandoffAt = -1000; StoryResyncs = 0; Rearms = 0; SaveAsks.Clear(); StoryFixes.Clear(); _catchUpCause = null; ResetRepair(); _repairAnsweredAt.Clear(); StoryRepairsApplied = 0; StoryRepairsAsked = 0;
            _hostInventory = null; _prevLocal = null; _sentFlags = null; _hostFlags = null; _flagsSig = 0; _flagsSigFor = null; FlagsCopied = 0; _heldDigest = null;
            _lootGrace.Clear(); _sentEquip.Clear(); _wantedEquip.Clear(); _tradeHoldUntil = 0; _tradeItems.Clear(); _tradesUnconfirmed = 0; _tradeConfirmedAt = -1;
            _notesLogged.Clear(); _notesBefore.Clear(); LastStateNotes = "";
            _handoff = Handoff.Idle; _watchArea = null; _watchLevels = -1; _watchHours = -1;
            ResetKingdomScreens();   // #268
            _pauseEchoes = 0; _pauseWhileOut = false; PausesAppliedLate = 0;
            ResetRecover();
            ResetLoadPause();
            PauseByNotice = ""; _pauseByAt = -1000;   // thread "whopaused"
            _hold.Clear(); _holdSent = false; _holdSentAt = -1000;   // #380
            GearNotice = ""; _gearAt = -1000; _gear.Forget();   // thread "gearowner"
            _wearerSeen.Clear(); _wearerAcceptedAt.Clear();   // #382
            ResetTime();
            HostArea = "";
            Status = "Offline";
            RefreshPhase();
        }

        // ---------------------------------------------------------------- ownership

        public int OwnerOf(string unitId)
        {
            // Design #436 step 7 (#445, switch "summonowner"): a summon a party member made follows that member's owner
            // (and a summon's summon follows the chain up, src/Entities.cs).
            // Step S2 (switch "entitytable"): who controls it now. A player who left keeps their characters on the host's
            // table with the host granted control, so this answers the host for them, as before; HomeOf answers whose they are.
            return ControlOf(unitId);
        }

        /// <summary>
        /// Who controls the unit: this copy's table; on a joined copy, a summon this copy never noted is looked up in the
        /// host's table as last sent (step S2), each summoner up the host's chain then answered by this copy's table.
        /// </summary>
        int ControlOf(string unitId)
        {
            bool follow = FeatureSwitches.On(FeatureSwitches.SummonOwner);
            int a = _entities.AuthorityOf(unitId, HostId, follow);
            if (a != HostId || !follow || unitId == null || Mode != SessionMode.Client || _hostTableVersion < 0 || _entities.ParentOf(unitId) != null) return a;
            string at = unitId;
            for (int i = 0; i < EntityTable.MaxDepth; i++)
            {
                at = _hostTable.ParentOf(at);
                if (at == null || at == unitId) break;
                int up = _entities.AuthorityOf(at, HostId, true);
                if (up != HostId) return up;
            }
            return a;
        }

        /// <summary>
        /// Whose character the unit is, also while someone else controls it (step S2, switch "entitytable"): on the host
        /// its own table, on a joined copy the host's table as last sent (else this copy's own). Equal to OwnerOf unless
        /// a player left and the host plays their characters until they are back.
        /// </summary>
        public int HomeOf(string unitId)
        {
            bool follow = FeatureSwitches.On(FeatureSwitches.SummonOwner);
            if (Mode == SessionMode.Client && _hostTableVersion >= 0) return _hostTable.Resolve(unitId, HostId, follow);
            return _entities.Resolve(unitId, HostId, follow);
        }

        /// <summary>Why someone other than the owner controls the unit ("left": the host plays a player's character until they are back), or null.</summary>
        public string GrantReasonOf(string unitId)
        {
            return Mode == SessionMode.Client && _hostTableVersion >= 0 ? _hostTable.GrantReason(unitId) : _entities.GrantReason(unitId);
        }

        // ---------------------------------------------------------------- one check for every request (step S3)

        /// <summary>Host: requests about a character refused by the gate (switch "verbgate"), per topic; and those only counted (their handler answers).</summary>
        public readonly Dictionary<string, int> VerbsRefused = new Dictionary<string, int>(), VerbsCounted = new Dictionary<string, int>();
        readonly Dictionary<string, double> _verbLoggedAt = new Dictionary<string, double>();

        /// <summary>
        /// Host, step S3 (src/Verbs.cs, switch "verbgate"): true when the request was refused here and must not reach the
        /// game layer. The character it names must be under the asker's control now (AuthorityOf).
        /// </summary>
        bool VerbGate(PlayerInfo player, string topic, Dictionary<string, string> values)
        {
            if (Mode != SessionMode.Host || player == null || !FeatureSwitches.On(FeatureSwitches.VerbGate)) return false;
            Verbs.Verb verb = Verbs.Find(topic);
            string unit = Verbs.UnitIn(verb, values);
            int authority = unit != null ? AuthorityOf(unit) : HostId;
            Verbs.Gate gate = Verbs.Decide(verb, unit, player.Id, authority);
            if (gate == Verbs.Gate.Pass) return false;
            var slot = Party.FirstOrDefault(p => p.UnitId == unit);
            string why = Verbs.Why(verb, slot != null ? slot.Name : null, PlayerName(authority), GrantReasonOf(unit) == "left");
            Dictionary<string, int> counts = gate == Verbs.Gate.Refuse ? VerbsRefused : VerbsCounted;
            int n; counts.TryGetValue(topic, out n); counts[topic] = n + 1;
            string logKey = topic + "|" + unit;
            double at;
            if (!_verbLoggedAt.TryGetValue(logKey, out at) || _now - at >= 10)
            {
                _verbLoggedAt[logKey] = _now;
                if (_verbLoggedAt.Count > 200) _verbLoggedAt.Clear();
                _game.Log("Co-op: " + topic + " from " + player.Name + ": " + why + (gate == Verbs.Gate.CountOnly ? " (its own answer follows)" : ""));
            }
            if (gate == Verbs.Gate.CountOnly) return false;
            if (!verb.Quiet) Refuse(player.Id, why, new Dictionary<string, string> { { "kind", "verb" }, { "topic", topic } });
            if (values != null && values.ContainsKey(Hostask.KeyField) && values.ContainsKey(Hostask.ReqField))
            {
                var ack = Hostask.MakeAnswer(values, why);   // the asker stops waiting now (Hostask: refused)
                ack[Partyask.ForField] = player.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                SendGameTo(player.Id, Hostask.AckTopic, ack);
            }
            return true;
        }

        /// <summary>Host: the unit is the player's, and nobody else controls it.</summary>
        void Own(string unitId, int playerId)
        {
            _entities.SetOwner(unitId, playerId);
            _entities.Revoke(unitId);
        }

        // ---------------------------------------------------------------- the host's table on every copy (step S2)

        public const string EntityTableTopic = "entity.table";
        /// <summary>Host: the table is sent when it changed (at most this often) and again every EntityTableRefreshSeconds.</summary>
        public const double EntityTableMinSeconds = 0.5, EntityTableRefreshSeconds = 10;
        readonly EntityTable _hostTable = new EntityTable(MaxSummoners);   // client: the host's table as last sent
        int _hostTableVersion = -1;
        int _entitySentVersion = -1;
        double _entitySentAt = -1000;
        /// <summary>Host: tables sent. Client: tables taken in.</summary>
        public int EntityTablesSent { get; private set; }
        public int EntityTablesTaken { get; private set; }

        void EntityTableTick()
        {
            if (Mode != SessionMode.Host || !FeatureSwitches.On(FeatureSwitches.Entitytable) || Players.Count < 2) return;
            if (FeatureSwitches.On(FeatureSwitches.RecStream)) { RecordsTick(); return; }   // step S4: the table goes as records
            bool changed = _entities.Version != _entitySentVersion;
            if (changed ? _now - _entitySentAt < EntityTableMinSeconds : _now - _entitySentAt < EntityTableRefreshSeconds) return;
            SendGame(EntityTableTopic, _entities.Encode());
            _entitySentVersion = _entities.Version; _entitySentAt = _now;
            EntityTablesSent++;
        }

        // ---------------------------------------------------------------- stand-ins (thread "standin", src/Standin.cs)
        // A joined player names another joined player who plays their characters while they are away or gone (design
        // N-PLAYER section 2.3, D3). The host grants control in the entity table and takes it back when the owner is
        // present; the party list (OwnerId = who controls) carries it to every copy. Needs "entitytable".

        readonly StandinBook _standins = new StandinBook();
        double _standinTickAt = -1000;
        int _standinWanted = -1;   // client: the stand-in this player named (-1: the host), sent again in each session once that player is in it
        int _standinSentTo = -1;   // client: the id last sent to the host this session (-1: none yet); sent again when the name finds another id (risk B4)
        // Third review pass: ids restart each session and change on a rejoin, so the stand-in is also kept by name and
        // found again by it (one present player of that name, the host's " 2" suffix left out; none or two: not sent, the
        // host stands in). The host also moves the choice to a stand-in's new id by identity (risk B4, StandinRejoined).
        string _standinWantedName;
        /// <summary>Host: grants made and taken back by the stand-in rule.</summary>
        public int StandinGrants { get; private set; }
        public int StandinReturns { get; private set; }
        /// <summary>Every copy: the newest stand-in line ("" none), for the mod window.</summary>
        public string StandinNotice { get; private set; } = "";
        /// <summary>Client: the stand-in this player named (-1: the host).</summary>
        public int StandinWanted { get { return _standinWanted; } }
        /// <summary>Host: the stand-ins named, "owner->stand-in" (bot, logs).</summary>
        public string StandinSummary() { return _standins.Summary(); }
        /// <summary>Host: the stand-in a player named, -1 for none.</summary>
        public int StandinOf(int owner) { return _standins.NamedFor(owner); }

        bool StandinOn { get { return FeatureSwitches.On(FeatureSwitches.Standin) && FeatureSwitches.On(FeatureSwitches.Entitytable); } }

        /// <summary>
        /// This player names their stand-in (-1: the host). Client: sent to the host (again after each Welcome). Host: for
        /// the test bot, "player" names for another player. Returns null when taken or sent, else why not.
        /// </summary>
        public string NameStandin(int to, int player = -1)
        {
            if (Mode == SessionMode.Client)
            {
                if (to == LocalId) return "you cannot stand in for yourself";
                _standinWanted = to;
                _standinWantedName = to >= 0 ? Players.Where(p => p.Id == to).Select(p => p.Name).FirstOrDefault() : null;
                if (_standinWantedName != null && Players.Count(p => p.Id != LocalId && Standin.BaseName(p.Name) == Standin.BaseName(_standinWantedName)) > 1)
                    _standinWantedName = null;   // risk B3: two players of that name now; it cannot find the right one again, so it is not named again
                _standinSentTo = _welcomed ? to : -1;
                if (_welcomed) SendGame(Standin.Topic, Standin.Ask(to));
                return null;
            }
            if (Mode != SessionMode.Host) return "not in a session";
            return OnStandinAsk(player, to);
        }

        /// <summary>Client: the named stand-in is in this session; <see cref="_standinWanted"/> is set to their id here
        /// (found by name when one was known: an id from another session, or from before their rejoin, can be someone else).</summary>
        bool StandinFound()
        {
            if (_standinWantedName == null) return false;   // risk B3: an id alone may be someone else after a rehost or rejoin
            string wanted = Standin.BaseName(_standinWantedName);   // risk B3: "Bo" and "Bo 2" swap with the join order
            var same = Players.Where(p => p.Id != LocalId && Standin.BaseName(p.Name) == wanted).ToList();
            if (same.Count != 1) return false;
            _standinWanted = same[0].Id;
            return true;
        }

        string OnStandinAsk(int owner, int to)
        {
            if (!StandinOn) return "the stand-in switch (standin, needs entitytable) is off on the host";
            string why = _standins.Name(owner, to, HostId, id => Players.Any(p => p.Id == id), StandinKey(to));
            _game.Log("Co-op: " + PlayerName(owner) + " named " + (to < 0 || to == HostId ? "the host" : PlayerName(to)) + " to play their characters while they are away" + (why != null ? "; refused: " + why : ""));
            if (why != null) Refuse(owner, "stand-in not set: " + why);
            _standinTickAt = -1000;   // apply at once
            return why;
        }

        /// <summary>Host (risk B4): the identity a stand-in is kept by, so a rejoin on a new id finds them; null when none tells
        /// them apart (no key known, or a key-less name two players held this session, #390/M10).</summary>
        string StandinKey(int player)
        {
            string identity;
            if (!_playerKeys.TryGetValue(player, out identity)) return null;
            string key = MemoryKey(identity);
            return string.IsNullOrEmpty(key) || _sharedIdentities.Contains(key) ? null : key;
        }

        /// <summary>Host (risk B4): a player is in, maybe on a new id: whoever named this person as stand-in names the new id.</summary>
        void StandinRejoined(PlayerInfo player)
        {
            int moved = _standins.Rejoined(StandinKey(player.Id), player.Id);
            if (moved == 0) return;
            _standinTickAt = -1000;
            _game.Log("Co-op: " + player.Name + " is back as player " + player.Id + "; still the stand-in for " + moved + " player(s)");
        }

        /// <summary>Host: grant or return control of each player's characters by the stand-in rule.</summary>
        void StandinTick()
        {
            if (Mode != SessionMode.Host || _now - _standinTickAt < 0.5) return;
            _standinTickAt = _now;
            if (!StandinOn) { StandinReturnAll(); return; }
            var owners = _entities.Owners().Select(kv => kv.Value).Where(o => o != HostId).Distinct().ToList();
            foreach (int owner in owners)
            {
                bool connected = Players.Any(p => p.Id == owner);
                bool away = connected && _standins.AwayLongEnough(owner, Standin.Away(PlayerActivity(owner)), _now);
                if (!connected) _standins.Back(owner);
                int named = _standins.NamedFor(owner);
                bool namedPresent = named >= 0 && Players.Any(p => p.Id == named) && !_standins.AwayLongEnough(named, Standin.Away(PlayerActivity(named)), _now);   // the same 5 s grace: no flapping when the stand-in opens the menu briefly
                int who = Standin.Who(owner, connected && !away, named, namedPresent, HostId);
                StandinApply(owner, connected, who);
            }
        }

        void StandinApply(int owner, bool connected, int who)
        {
            int changed = 0;
            bool back = false;
            foreach (string u in _entities.UnitsOwnedBy(owner))
            {
                string reason = _entities.GrantReason(u);
                int now = _entities.AuthorityOf(u, HostId, false);
                if (!connected)
                {
                    // gone: DropPlayer granted them to the host ("left"); a present stand-in takes them, and gives them back
                    // to the host when it goes away itself. The reason stays "left", so a rejoin gives them back as before.
                    if (reason == Standin.LeftReason && now != who) { _entities.GrantTo(u, who, Standin.LeftReason); changed++; }
                    continue;
                }
                if (who == owner || who == HostId)
                {
                    // present, or away with nobody but the host: the host's own rule ("owneraway") covers an away owner
                    if (reason == Standin.AwayReason) { _entities.Revoke(u); changed++; back = who == owner; StandinReturns++; }
                    continue;
                }
                if (reason == null || reason == Standin.AwayReason) { if (now != who) { _entities.GrantTo(u, who, Standin.AwayReason); changed++; StandinGrants++; } }
            }
            if (changed == 0) return;
            _lobbyDirty = true;
            string line = Standin.Line(PlayerName(owner), PlayerName(who), back, who == HostId);
            if (!connected) line = PlayerName(owner) + " is gone; " + (who == HostId ? "the host" : PlayerName(who)) + " plays their characters until they are back.";
            StandinNotice = line;
            _game.Log("Co-op: " + line);
            SendGame(Standin.NoteTopic, new Dictionary<string, string> { { "text", line } });
        }

        void StandinReturnAll()
        {
            foreach (var kv in _entities.Owners())
                if (_entities.GrantReason(kv.Key) == Standin.AwayReason) { _entities.Revoke(kv.Key); _lobbyDirty = true; StandinReturns++; }
                else if (_entities.GrantReason(kv.Key) == Standin.LeftReason && _entities.AuthorityOf(kv.Key, HostId, false) != HostId) { _entities.GrantTo(kv.Key, HostId, Standin.LeftReason); _lobbyDirty = true; }
            _standins.Clear();
        }

        // ---------------------------------------------------------------- the record stream (step S4, src/Recordstream.cs)

        readonly RecordHost _recHost = new RecordHost();
        readonly RecordReplica _recReplica = new RecordReplica();
        int _recTableVersion = -1;
        double _recSentAt = -1000;
        /// <summary>Host: how often the record stream is offered to each player.</summary>
        public const double RecordsEverySeconds = 0.25;
        /// <summary>Host: the stream (counters for reports and tests). Client: the host's records as rebuilt here.</summary>
        public RecordHost RecordStream { get { return _recHost; } }
        public RecordReplica RecordReplica { get { return _recReplica; } }
        public int RecordMessagesSent { get; private set; }
        public int RecordMessagesTaken { get; private set; }

        /// <summary>
        /// Host: sets the records of one type that every joined copy gets (the record stream, switch "recstream"). Any
        /// game-free or game part can register its state here instead of a message of its own. Rows whose key or
        /// payload holds a separator are left out.
        /// </summary>
        public void PutRecords(string type, IEnumerable<KeyValuePair<string, string>> rows)
        {
            if (Mode == SessionMode.Host) _recHost.SetType(type, rows);
        }

        /// <summary>Client: the host's records of one type as last rebuilt here (key -> payload).</summary>
        public Dictionary<string, string> RecordsOf(string type) { return _recReplica.OfType(type); }

        void RecordsTick()
        {
            if (_now - _recSentAt < RecordsEverySeconds) return;
            _recSentAt = _now;
            if (_entities.Version != _recTableVersion)
            {
                _recHost.SetType(EntityTable.OwnerRows, _entities.Rows(EntityTable.OwnerRows));
                _recHost.SetType(EntityTable.ParentRows, _entities.Rows(EntityTable.ParentRows));
                _recHost.SetType(EntityTable.GrantRows, _entities.Rows(EntityTable.GrantRows));
                _recTableVersion = _entities.Version;
            }
            // U4: every joined player's activity code goes to all joined copies (a change makes a new frame; none: no rows).
            _recHost.SetType(Activity.RecordType, FeatureSwitches.On(FeatureSwitches.HostWindows) ? Activity.Rows(_playerAct) : new List<KeyValuePair<string, string>>());
            foreach (PlayerInfo p in Players.ToList())
            {
                if (p.Id == HostId) continue;
                Dictionary<string, string> msg = _recHost.MakeFor(p.Id, _now);
                if (msg == null) continue;
                if (SendGameTo(p.Id, Records.DeltaTopic, msg)) RecordMessagesSent++;
            }
        }

        void OnRecords(Dictionary<string, string> v)
        {
            if (!FeatureSwitches.On(FeatureSwitches.RecStream)) return;
            RecordReplica.Result r = _recReplica.Apply(v);
            if (r == RecordReplica.Result.NeedKey) { SendGame(Records.KeyTopic, new Dictionary<string, string>()); return; }
            if (r != RecordReplica.Result.Applied) return;
            RecordMessagesTaken++;
            SendGame(Records.AckTopic, new Dictionary<string, string> { { Records.SeqField, _recReplica.Seq.ToString(System.Globalization.CultureInfo.InvariantCulture) } });
            if (!FeatureSwitches.On(FeatureSwitches.Entitytable)) return;
            _hostTable.ReplaceFromRows(_recReplica.OfType(EntityTable.OwnerRows), _recReplica.OfType(EntityTable.ParentRows), _recReplica.OfType(EntityTable.GrantRows));
            _hostTableVersion = _recReplica.Seq;
            EntityTablesTaken++;
        }

        void OnEntityTable(Dictionary<string, string> v)
        {
            if (!FeatureSwitches.On(FeatureSwitches.Entitytable)) return;
            int version = EntityTable.VersionIn(v);
            if (version < 0 || version == _hostTableVersion) return;
            _hostTable.ReplaceFrom(v);
            _hostTableVersion = version;
            EntityTablesTaken++;
            // The host's summon links stay in the replica (merging them would push out the summons this copy noted itself):
            // OwnerOf and SummonerOf look there for a summon this copy never noted.
        }

        /// <summary>
        /// Who decides the unit's orders now (src/Entities.cs): a grant if the table has one, else the owner. Nothing sets
        /// a grant yet (step S1), so this answers what OwnerOf answers; the order and equipment checks ask it.
        /// </summary>
        public int AuthorityOf(string unitId)
        {
            return ControlOf(unitId);
        }

        /// <summary>The entity table's counts and digest (test bot "owners", logs).</summary>
        public string EntitySummary() { return _entities.Summary(); }
        /// <summary>Who owns and controls each party member, as one fingerprint: the same on copies that agree (test bot "owners").</summary>
        public string EntityDigest()
        {
            // whose (HomeOf: the host's table on a joined copy once sent) and who controls (OwnerOf) each party member
            return EntityTable.HashLines(Party.Select(s => s.UnitId).Where(u => !string.IsNullOrEmpty(u)).Distinct()
                .Select(u => u + "=" + HomeOf(u).ToString(System.Globalization.CultureInfo.InvariantCulture) + "/" + OwnerOf(u).ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList());
        }
        /// <summary>One unit's row: owner, authority, summoner, epoch (test bot "owners").</summary>
        public string EntityRow(string unitId) { return _entities.Row(unitId, HostId, FeatureSwitches.On(FeatureSwitches.SummonOwner)); }

        /// <summary>At most this many summons are remembered (the oldest is forgotten when it is full; it is noted again on its next order).</summary>
        public const int MaxSummoners = 256;

        /// <summary>
        /// Step 7 (#445): the game layer says that summonId (host id) is a directly controllable summon of the party
        /// member summonerId (host id). Only with switch "summonowner" on; the host notes it when its summon rule
        /// runs and every copy when the summon is given an order.
        /// </summary>
        public void NoteSummoner(string summonId, string summonerId)
        {
            if (string.IsNullOrEmpty(summonId) || string.IsNullOrEmpty(summonerId) || summonId == summonerId || !FeatureSwitches.On(FeatureSwitches.SummonOwner)) return;
            _entities.NoteParent(summonId, summonerId);
        }

        /// <summary>
        /// Step 7 (#445), host: the game layer's answer to "whose summon is this unit?" (the summoner's host id when the
        /// unit is a directly controllable summon of a party member, else null). Asked only when a player's order for a
        /// unit that is not theirs comes in and the unit was never noted: a summon the host did not see being made (one
        /// in a loaded save, or one forgotten when the list was full) would otherwise refuse that player's first order.
        /// </summary>
        public Func<string, string> SummonerLookup;
        /// <summary>Summons noted from SummonerLookup at the host's order check (#445).</summary>
        public int SummonersLookedUp;

        /// <summary>Host: note the unit's summoner from the game when it is not noted yet (switch "summonowner" on).</summary>
        void NoteSummonerFromGame(string unitId)
        {
            if (string.IsNullOrEmpty(unitId) || SummonerLookup == null || !FeatureSwitches.On(FeatureSwitches.SummonOwner) || _entities.ParentOf(unitId) != null) return;
            string summoner = null;
            try { summoner = SummonerLookup(unitId); } catch (Exception) { summoner = null; }
            if (string.IsNullOrEmpty(summoner) || summoner == unitId) return;
            NoteSummoner(unitId, summoner);
            if (SummonersLookedUp++ == 0) _game.Log("Co-op: a player's order for a summon nobody had noted here; its summoner was read from the game (" + unitId + ", summoner " + summoner + ")");
        }

        /// <summary>The party member a summon belongs to (host id), or null.</summary>
        public string SummonerOf(string unitId)
        {
            string own = _entities.ParentOf(unitId);
            if (own != null || Mode != SessionMode.Client || _hostTableVersion < 0 || !FeatureSwitches.On(FeatureSwitches.Entitytable)) return own;
            return _hostTable.ParentOf(unitId);   // step S2: the host's link, as last sent
        }

        public string PlayerName(int id)
        {
            var p = Players.FirstOrDefault(x => x.Id == id);
            return p != null ? p.Name : "Player " + id;
        }

        /// <summary>Host only: hand a party member to a player.</summary>
        public void Assign(string unitId, int playerId)
        {
            if (Mode != SessionMode.Host) return;
            if (Players.All(p => p.Id != playerId)) playerId = HostId;
            Own(unitId, playerId);
            Blackbox.Note(_net, "assign", new Dictionary<string, string> { { "unit", unitId ?? "" }, { "player", playerId.ToString(System.Globalization.CultureInfo.InvariantCulture) } });   // thread "blackbox"
            foreach (List<string> remembered in _departed.Values) remembered.Remove(unitId);   // the host chose: do not undo it on a rejoin
            _sentEquip.Remove(unitId);
            _lobbyDirty = true;
        }

        // ---------------------------------------------------------------- local orders

        /// <summary>
        /// Called when this machine is about to start an order for a unit.
        /// cmd is null when the order is a kind the mod cannot send yet.
        /// Party members obey only their owner. Everything else (enemies, NPCs) obeys only the host,
        /// whose orders are replayed on the clients.
        /// Returns true if the order may run here.
        /// </summary>
        public bool OnLocalCommand(string unitId, CommandMsg cmd, bool isPartyMember = true)
        {
            LastVerdict = "no session";
            if (_holdActive) { LastVerdict = "held: reconnecting to the host"; HoldRefused(); return false; }   // switch "rejoinhold": nothing played alone during a short drop
            if (Mode == SessionMode.Offline) return true;
            if (Mode == SessionMode.Client && PhaseRules.IsJoining(_phase.Current)) return true;   // still joining: nothing to relay to yet
            // Enemies and NPCs, and anything the rules force on a unit (attacks of opportunity, fleeing...),
            // are decided by the host alone, whoever owns the unit.
            if (!isPartyMember || (cmd != null && cmd.HostDecided))
            {
#if COOP_MUT
                if (!Mut.On("local_hostdecided_client_runs"))   // twin: a client runs enemy orders and forced actions itself
#endif
                if (Mode == SessionMode.Client) return CancelHere("cancelled here: the host decides this");
                if (cmd != null && _connToPlayer.Count > 0) { byte[] decided = Protocol.Encode(new Message { Type = MsgType.Command, Command = cmd }); Blackbox.Input(_net, decided); ToPlayersInHostArea(decided); }
                LastVerdict = cmd != null ? "host decides: run and sent" : "host decides: run, not a kind that is sent";
                return true;
            }
            // Kinds the mod cannot send (talking to someone, area exits, camping...) run on the host only, and there
            // for every party member, so a host action that moves the whole party is not held up by others' characters.
            if (cmd == null)
            {
                LastVerdict = Mode == SessionMode.Host ? "run on host only: not a kind that is sent" : "cancelled here: not a kind that is sent, host only";
#if COOP_MUT
                if (Mut.On("local_unsynced_client_runs")) return true;   // twin: a client runs unsynced order kinds itself
#endif
                return Mode == SessionMode.Host || CancelHere(LastVerdict);
            }
#if COOP_MUT
            if (!Mut.On("local_order_owner"))   // twin: any copy runs and sends orders for characters it does not control
#endif
            if (AuthorityOf(unitId) != LocalId) return CancelHere("cancelled here: belongs to " + PlayerName(AuthorityOf(unitId)));
            if (Mode == SessionMode.Client && AreaMismatch) { NoteOrderNotSent(); return true; }   // #36: not into the host's other area
            if (Mode == SessionMode.Client) SendAreaIfChanged();   // #36: the host learns this copy's area before its order
            LastVerdict = "run and sent";
            var data = Protocol.Encode(new Message { Type = MsgType.Command, Command = cmd });
            Blackbox.Input(_net, data);   // thread "blackbox"
            if (Mode == SessionMode.Host) ToPlayers(data);
            else NetSend(_hostConn, data);
            return true;
        }

        // ---------------------------------------------------------------- frame update

        public void Update(float dt)
        {
            if (!_loadsRead && LoadTimesFile != null) { _loadsRead = true; ReadLoadTimes(); }   // #397: the load times kept from earlier sessions
            try { SleepTick(dt); } catch (Exception) { }   // #391: first, so a loss found in this frame knows the copy was away
            try { SoloBackupTick(dt); } catch (Exception ex) { _soloLoadTarget = null; _soloSaving = false; _game.Log("Co-op: solo backup step failed: " + ex.Message); }
            try { AutobackupTick(dt); } catch (Exception ex) { AutobackupFailed(ex); }
            try { RescueTick(dt); } catch (Exception ex) { _rescuePending = false; _rescueSaving = false; _game.Log("Co-op: rescue save step failed: " + ex.Message); }   // #24: offline too
            try { HoldTick(); } catch (Exception ex) { _game.Log("Co-op: rejoin hold step failed: " + ex.Message); HoldEnd(false, null); }   // switch "rejoinhold": offline too
            if (_storePrep != null) StoreFinish();   // design stage 5: the host's save stored on the worker
            if (Mode == SessionMode.Offline || _net == null)
            {
                if (Mode == SessionMode.Offline) { _now += dt; try { RejoinTick(); } catch (Exception ex) { _game.Log("Co-op: rejoin attempt failed: " + ex.Message); } }
                RefreshPhase();
                return;
            }

            RefreshPhase();   // what changed between frames (a resync asked for by the game layer, a Stop)
            LoadQuietTick();   // #424: memory peak while loading; work held back during a load runs after it
            GameTrackTick(dt);   // #56: before this frame's messages, so each is recorded after the state it met
            _net.Poll();

            // After a stall (loading screen, alt-tab) many corrections can be waiting. Only the newest matters.
            _latestSnapshot = null;

            NetEvent e;
            long fcMessages = Framecost.Begin();   // thread "framecost"
            // #435: after a stall, at most MessageBudgetMs of this frame goes to the waiting messages (at least one is
            // handled); the rest stay queued in the transport, in order, for the next frame.
            bool budget = FeatureSwitches.On(FeatureSwitches.MsgBudget);
            long batchStart = MsgNow(), oneStart = batchStart;
            int handled = 0;
            while (_net != null && (handled == 0 || !budget || !OverMessageBudget(batchStart, handled)) && _net.TryDequeue(out e))
            {
                _handledType = 0; _handledTopic = null;
                int fcPart = e.Kind != NetEventKind.Data || e.Data == null || e.Data.Length == 0 ? -1 : e.Data[0] == (byte)MsgType.Game ? FcGameMessages : e.Data[0] == (byte)MsgType.Command ? FcCommandMessages : e.Data[0] == (byte)MsgType.Snapshot || e.Data[0] == (byte)MsgType.SnapDelta ? FcSnapshotMessages : -1;
                if (DropWhileLoading(e)) { handled++; oneStart = MsgNow(); continue; }   // #424: not decoded during a load
                long fcGame = fcPart >= 0 ? Framecost.Begin() : Framecost.Off;
                try { Handle(e); }
                catch (Exception ex)
                {
                    string bad = _badEventLog.Line("Bad network event from connection " + e.ConnId, ex, _now);   // audit R3: a joined copy can get one per message
                    if (bad != null) _game.Log(bad);
                    if (Mode == SessionMode.Host) _net.Disconnect(e.ConnId);
                }
                if (fcGame != Framecost.Off) Framecost.End(fcPart, fcGame);
                RefreshPhase();   // after every message, so a save that starts, ends and loads in one frame still passes each phase
                handled++;
                long now = MsgNow();
                NoteMessageTime(now - oneStart);
                oneStart = now;
            }
            NoteBatch(handled);
            Framecost.End(Framecost.Handle, fcMessages);
            if (Mode == SessionMode.Offline || _net == null) return;
            try { HeldWhileSavingTick(); } catch (Exception ex) { _game.Log("Co-op: replaying orders held during a save failed: " + ex.Message); _heldWhileSaving.Clear(); }
            try { ClientHeldTick(); } catch (Exception ex) { _game.Log("Co-op: handing on the host's messages held during this copy's save failed: " + ex.Message); _clientHeld.Clear(); }   // #381
            try { LoadWaitTick(); } catch (Exception ex) { _game.Log("Co-op: loading the host's save after this copy's own save failed: " + ex.Message); _loadWaitTarget = null; }

#if COOP_MUT
            if (Mut.On("snap_other_area") && _latestSnapshot != null) _latestSnapshot.Area = _game.AreaId;   // twin: another area's snapshot is applied here
#endif
            if (_latestSnapshot != null && _welcomed && _game.InGame && _latestSnapshot.Area == _game.AreaId)
            {
                long fc = Framecost.Begin();
                AppliedGameHours = _latestSnapshot.HasClock ? _latestSnapshot.HostGameHours : double.NaN;   // for Snapdelta.LeftAt
                _game.ApplySnapshot(_latestSnapshot.Units);
                Framecost.End(Framecost.Apply, fc);
                _latestSnapshot = null;
            }

            try { TravelFollowTick(); } catch (Exception ex) { _followPoint = null; _game.Log("Co-op: following the host's area change failed: " + ex.Message); }   // #187
            PauseWhileOutTick();   // #109: before the two below, which compare the game's pause with what they last saw
            DropPauseTick();   // switch "rejoinhold": before LoadPauseTick, which may take the pause over from it
            LoadPauseTick();
            MenuPauseTick();   // #251: before SyncPause, so the mod's own pause and its end are not sent as a player's
            SyncPause();
            try { LoadMeasureTick(); } catch (Exception) { _ownOutSince = -1; }   // #397: after SyncPause, which times the host's save (#259)

            _now += dt;
            LeaveTick(dt);
            if (Mode == SessionMode.Offline || _net == null) return;
            if (_turnStopDue) { TurnStop(); return; }   // #396
            try { DecideTick(); } catch (Exception ex) { _game.Log("Co-op: host decisions step failed: " + ex.Message); }   // #433
            try { RecoverTick(); } catch (Exception ex) { _game.Log("Co-op: catch-up or ready-save step failed: " + ex.Message); }
            BothSwitchesTick();   // #394
            try { StandinTick(); } catch (Exception ex) { _game.Log("Co-op: the stand-in rule failed: " + ex.Message); }   // thread "standin" (before the table goes out)
            try { EntityTableTick(); } catch (Exception ex) { _game.Log("Co-op: sending the entity table failed: " + ex.Message); }   // step S2
            if (_snapLane == null)
            {
                _snapLane = _cadence.Add("snapshot", SnapshotInterval, heavy: true, gate: () => _connToPlayer.Count > 0 && _game.InGame);
                _belongingsLane = _cadence.Add("belongings", BelongingsInterval, deferrable: true);
            }
            _snapLane.Active = Mode == SessionMode.Host;
            _cadence.Frame(dt);
            if (_cadence.Due(_belongingsLane))
            {
                long fcBelongings = Framecost.Begin();
                try { SyncBelongingsTick(); }
                catch (Exception ex) { _game.Log("Belongings sync failed: " + ex); }
                try { SyncFlags(); }
                catch (Exception ex) { _game.Log("Story flag sync failed: " + ex); }
                Framecost.End(Framecost.Belongings, fcBelongings);
                if (_heldDigest != null && Mode == SessionMode.Client && _game.InGame && !_game.StoryBusy && !ReceivingSave && ++_heldQuiet >= 3)
                {
                    Message held = _heldDigest; _heldDigest = null;
                    if (!AreaMismatch) CompareDigest(held.Values, held.Urgent, held);
                }

                _digestTimer += BelongingsInterval;
                Dictionary<string, string> sample = null;
                long fcDigest = Framecost.Begin();
                if ((_digestTimer >= DigestInterval || _digestUrgent) && _savePrep == null)   // design stage 5: no summary of the state after a save may overtake its SaveBegin
                {
                    _digestTimer = 0;
                    try
                    {
                        if (Mode == SessionMode.Host && _connToPlayer.Count > 0 && _game.InGame && !_game.StoryBusy)
                        {
                            sample = SampleDigest();
                            ToPlayers(Protocol.Encode(new Message { Type = MsgType.Digest, Values = sample, Urgent = _digestUrgent, HasClock = true, HostTime = _now, HostGameHours = SafeGameHours(), Ages = RecentAges() }));
                            _digestUrgent = false;
                        }
                    }
                    catch (Exception ex) { _game.Log("Digest failed: " + ex); }
                }
                if (sample == null) try { SampleTick(); } catch (Exception ex) { TimeSay("sample", "Co-op: state sampling failed: " + ex.Message); }
                Framecost.End(Framecost.Digest, fcDigest);
            }

            if (Mode == SessionMode.Host)
            {
                PumpSave(dt);

                try { HandoffTick(dt); }
                catch (Exception ex) { _handoff = Handoff.Idle; _game.Log("Automatic save failed: " + ex); }

                _lobbyTimer += dt;
                if (_lobbyTimer >= LobbyInterval) { _lobbyTimer = 0; RefreshParty(); }
                if (_lobbyDirty) BroadcastLobby();

                if (_cadence.Due(_snapLane) && _connToPlayer.Count > 0 && _game.InGame)   // the lane's gate asked the same at the frame's start
                {
                    long fc = Framecost.Begin();
                    SendSnapshots();   // #258: not to a player who is loading, elsewhere, behind, or getting a save
                    Framecost.End(Framecost.Snapshot, fc);
                }
            }
            if (Mode == SessionMode.Offline || _net == null) return;
            PhaseFrameEnd();
        }

        // ---------------------------------------------------------------- #424: memory around a load, and a quiet load
        //
        // 2026-12-02: the joined copy crashed twice while loading the host's save, once in Mono's collector, with the
        // machine at 14 of 16 GB and 11 GB of swap. Each load is now measured on every copy: before (the joined copy:
        // just before the game is given the host's save; the host: the first frame out of its game), the highest figure
        // the frames saw during it, and after; added to "the host's save loaded in" on a joined copy and logged as
        // "back in the game after a load" on the host. Logging is always on. With the opt-in switch "loadquiet", while
        // this copy loads (LoadQuiet.Applies) the host's snapshots are dropped undecoded and the game layer's
        // non-essential work given to Deferred waits for the end of the load.

        const string LoadMemHostSave = "the host's save", LoadMemOwn = "a load";
        /// <summary>Reads this copy's memory; full adds the costly figures (process size) for the before and after readings. Null: .NET figures only.</summary>
        public Func<bool, MemReading> MemReader;
        /// <summary>The current load's readings, and the last load's line.</summary>
        public readonly LoadMemWatch LoadMem = new LoadMemWatch();
        /// <summary>The game layer's work that may wait while this copy loads (switch "loadquiet").</summary>
        public readonly LoadDefer Deferred = new LoadDefer();
        /// <summary>Snapshots from the host dropped undecoded because this copy was loading (switch "loadquiet").</summary>
        public int SnapshotsDroppedLoading { get; private set; }

        /// <summary>True while this copy loads a save and the "loadquiet" switch is on.</summary>
        public bool LoadQuietNow
        {
            get { return Mode != SessionMode.Offline && LoadQuiet.Applies(_phase.Current) && FeatureSwitches.On(FeatureSwitches.LoadQuietSwitch); }
        }

        MemReading ReadMem(bool full)
        {
            Func<bool, MemReading> f = MemReader;
            try { if (f != null) { MemReading r = f(full); if (r != null) return r; } } catch (Exception) { }
            return MemReading.Basic();
        }

        /// <summary>This copy's memory now, and the last load's line (the bot's "mem").</summary>
        public string MemText()
        {
            string text = "memory now: " + ReadMem(true).Text();
            if (LoadMem.Active) text += "; a load is under way (" + LoadMem.What + ")";
            if (LoadMem.Loads > 0) text += "; last load (" + LoadMem.Loads + " measured): " + LoadMem.LastSummary;
            if (Probe.Loads > 0) text += "; " + Probe.Describe();
            if (SnapshotsDroppedLoading > 0 || Deferred.Held > 0) text += "; during loads: " + SnapshotsDroppedLoading + " snapshot(s) dropped undecoded, work: " + Deferred.Describe();
            return text;
        }

        void LoadMemPhase(SessionPhase from, SessionPhase to)
        {
            bool was = LoadQuiet.Applies(from), now = LoadQuiet.Applies(to);
            if (now && !LoadMem.Active) LoadMem.Begin(ReadMem(true), TransferWall(), to == SessionPhase.HostLoading ? LoadMemOwn : LoadMemHostSave);
            else if (was && !now && LoadMem.Active && LoadMem.What == LoadMemOwn)
            {
                double started = _loadMemOwnStart;
                string line = LoadMem.End(ReadMem(true), TransferWall());
                _game.Log(to == SessionPhase.Leaving ? "Co-op: the session ended out of the game (a load or the menu); " + line
                    : "Co-op: back in the game after a load or the menu (" + Secs(TransferWall() - started) + " s); " + line);
            }
            if (now && !was) _loadMemOwnStart = TransferWall();
            if (to == SessionPhase.Leaving && LoadMem.Active && LoadMem.What == LoadMemHostSave)
                _game.Log("Co-op: the session ended during a load; " + LoadMem.End(ReadMem(true), TransferWall()));
        }
        double _loadMemOwnStart;

        /// <summary>Switch "loadprobe": the settled heap before and after each load.</summary>
        public readonly HeapProbe Probe = new HeapProbe();
        bool _probeSeen;

        void LoadProbeTick()
        {
            if (!FeatureSwitches.On(FeatureSwitches.LoadProbe)) { if (_probeSeen || Probe.Busy) { _probeSeen = false; Probe.Cancel(); } return; }
            double wall = TransferWall();
            bool active = LoadMem.Active;
            string line = null;
            if (active && !_probeSeen) line = Probe.Begin();
            else if (!active && _probeSeen) Probe.Ended(wall);
            _probeSeen = active;
            string due = Probe.Tick(wall);
            if (line != null) _game.Log("Co-op: " + line);
            if (due != null) _game.Log("Co-op: " + due);
        }

        void LoadQuietTick()
        {
            try { LoadProbeTick(); } catch (Exception) { }
            if (LoadMem.Active) LoadMem.Sample(ReadMem(false));
            Deferred.Quiet = LoadQuietNow;
            Deferred.Tick();
        }

        /// <summary>Switch "loadquiet": a snapshot that arrives while this copy loads is counted and dropped before decoding.</summary>
        bool DropWhileLoading(NetEvent e)
        {
            if (Mode != SessionMode.Client || e.Kind != NetEventKind.Data || !LoadQuiet.Droppable(e.Data) || !LoadQuietNow) return false;
            SnapshotsDroppedLoading++;
            _latestSnapshot = null;
            _clock.Reset();   // as NoteHostClock does out of the game: the load changes this copy's clock
            return true;
        }

        // ---------------------------------------------------------------- #435: the cost of the waiting messages
        //
        // In the 2026-12-02 crowd runs the joined copy's "session.messages" held one 6.9 s frame in play: the host's test
        // bot announces each unit of a crowd as its own game message, and the joined copy made all sixty in the frame
        // they arrived. The game layer now makes such units a few per frame (switch "spawnpace"); here a frame stops
        // handling messages once MessageBudgetMs have gone (switch "msgbudget"), so a backlog after a stall is spread
        // over frames in its order, and a single message slower than SlowMessageMs is named in the log.

        /// <summary>A frame stops taking waiting messages after this much time (at least one is always handled).</summary>
        public const double MessageBudgetMs = 50;
        /// <summary>One message that took this long is named in the log (type and game topic; once a minute per kind).</summary>
        public const double SlowMessageMs = 50;
        // Inside session.messages (so also counted there): the game layer's handlers, the orders the host relays (on a
        // joined copy: every enemy's AI order, run by the game here), and the snapshots (decoding; applied later).
        static readonly int FcGameMessages = Framecost.Register("session.messages.game");
        static readonly int FcCommandMessages = Framecost.Register("session.messages.orders");
        static readonly int FcSnapshotMessages = Framecost.Register("session.messages.snapshots");
        byte _handledType; string _handledTopic;   // set by Handle for the slow-message line (no text made per message)
        /// <summary>Frames that left messages waiting for the next frame; messages handled in the largest batch; the slowest one (ms) and what it was.</summary>
        public int MessageFramesCapped { get; private set; }
        public int MessageBatchMost { get; private set; }
        public double SlowestMessageMs { get; private set; }
        public string SlowestMessage { get; private set; }
        /// <summary>Tests: the clock the message budget reads (null: Stopwatch).</summary>
        public Func<long> MessageClock;

        long MsgNow() { return MessageClock != null ? MessageClock() : System.Diagnostics.Stopwatch.GetTimestamp(); }
        static double TicksToMs(long ticks) { return ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency; }

        bool OverMessageBudget(long batchStart, int handled)
        {
            long now = MsgNow();
            if (TicksToMs(now - batchStart) < MessageBudgetMs) return false;
            MessageFramesCapped++;
            TimeSay("msg-budget", "Co-op: " + handled + " message(s) took " + TicksToMs(now - batchStart).ToString("0", System.Globalization.CultureInfo.InvariantCulture)
                + " ms in one frame; the rest wait for the next frame, in order (said once a minute)");
            return true;
        }

        void NoteMessageTime(long ticks)
        {
            double ms = TicksToMs(ticks);
            if (ms < SlowMessageMs && ms <= SlowestMessageMs) return;
            string what = _handledType == 0 ? "a connection event" : ((MsgType)_handledType).ToString() + (_handledTopic != null ? " '" + _handledTopic + "'" : "");
            if (ms > SlowestMessageMs) { SlowestMessageMs = ms; SlowestMessage = what; }
            if (ms >= SlowMessageMs)
                TimeSay("slow-msg|" + what, "Co-op: handling " + what + " took " + ms.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " ms (said once a minute per kind)");
        }

        void NoteBatch(int handled) { if (handled > MessageBatchMost) MessageBatchMost = handled; }

        /// <summary>
        /// Host: hand the queued save to the players. Over a transport with a bulk lane, only as fast as that lane
        /// drains (at most MaxBulkQueuedBytes waiting for the slowest player), so orders, pauses and conversation
        /// steps never queue behind seconds of save; otherwise one piece every SaveChunkInterval, as before.
        /// </summary>
        void PumpSave(float dt)
        {
            _saveTimer += dt;
            var lanes = _net as ISendLanes;
            if (_saveQueue.Count > 0 && !AnySaveRecipient()) DropOutgoingSave();   // #154: everyone it was for has gone
            if (_savePrepDropped.Count > 0) SavePrepSweep();
            if (_savePrep != null && !SavePrepFinish()) return;   // design stage 5: the parts are still being made; nothing goes out yet
            if (_saveQueue.Count > 0)
            {
                // n-edge C2 (and C1): each recipient moves through the save at its own lane's pace, so a slow link
                // holds only its own player; nobody else's lane paces it.
                bool tick = lanes == null && _saveTimer >= SaveChunkInterval;
                if (tick) _saveTimer = 0;
                foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer.ToList())
                {
                    int id = kv.Value.Id;
                    if (lanes != null)
                    {
                        for (int n = 0; n < 8 && SaveGoingTo(id); n++)
                        {
                            long waiting = lanes.BulkBytesWaiting(kv.Key);
                            if (waiting > 0 && waiting + NextSavePieceBytes(id) > MaxBulkQueuedBytes) break;
                            byte[] piece = NextSavePiece(id);
                            if (piece == null) break;
                            SendBulkTo(kv.Key, piece);
                        }
                    }
                    else if (tick && SaveGoingTo(id))
                    {
                        byte[] piece = NextSavePiece(id);
                        if (piece != null) NetSend(kv.Key, piece);
                    }
                }
                if (_saveQueue.Count > 0 && _saveCursors.SourceDone) CloseSaveSource();
                if (_saveQueue.Count > 0 && !_connToPlayer.Values.Any(p => SaveGoingTo(p.Id))) { _saveQueue.Clear(); _saveCursors.Clear(); CloseSaveSource(); }   // every recipient here has had SaveEnd
            }
            if (_saveQueue.Count == 0 && SaveNotice.StartsWith("Sending") && SaveLeftForAll(lanes)) SaveNotice = SaveNotice.Replace("Sending", "Sent");
            if (_sendWatch.Count > 0) NoteSaveSent(lanes);   // #259; n-edge C2: per player, as each one's last piece leaves
            if (_saveQueue.Count == 0 && _partsResend.Count > 0) PartsResendTick();   // #25 step 2
        }

        // ---------------------------------------------------------------- how long a save handoff takes (#259)
        //
        // One line each, on both copies, so a long wait in a real session can be put down to the connection, the size
        // of the save or the game's own loading. Timed with a stopwatch, not the session clock: the session clock
        // counts at most one second per frame, and a loading screen is one long frame.
        // Host:   "Sending save ..." (as before); "Co-op: save sent to player <id>: <KB> KB in <s> s (<KB/s>)" once the
        //         last piece has left this copy for that player; "<name> is back in the game after loading (<s> s after
        //         the save was sent, <s> s in all)".
        // Client: "Co-op: receiving the host's save (<KB> KB)"; "Host's save received: <n> bytes in <s> s (<KB/s>), ...";
        //         "Co-op: the host's save loaded in <s> s (<s> s from its first piece to back in the game)".
        // No player names are added (#79): the host names the player by id.

        /// <summary>Tests: the wall clock in seconds that times save handoffs and tells a copy that slept (#391) (null: a stopwatch,
        /// real time like the transports' own timers).</summary>
        public Func<double> TransferClock;
        static readonly System.Diagnostics.Stopwatch _transferWatch = System.Diagnostics.Stopwatch.StartNew();
        double TransferWall() { Func<double> c = TransferClock; try { if (c != null) return c(); } catch (Exception) { } return _transferWatch.Elapsed.TotalSeconds; }
        double _sendStartedAt; long _sendBytes;                                    // host: the save being sent
        readonly HashSet<int> _sendWatch = new HashSet<int>();                      // host: players whose "sent" line is still due
        readonly Dictionary<int, double> _sendSentAt = new Dictionary<int, double>();   // host: player id -> when the last piece left for them
        readonly Dictionary<int, double> _sendStartFor = new Dictionary<int, double>(); // host: player id -> when the save they wait for began to go
        double _recvStartedAt, _recvEndedAt; long _recvBytes; bool _loadTimingDue;   // client

        /// <summary>"1234 KB/s" for so many bytes in so many seconds; "at once" when no time could be measured.</summary>
        public static string TransferRate(long bytes, double seconds)
        {
            if (seconds < 0.0005) return "at once";
            return (bytes / 1024.0 / seconds).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " KB/s";
        }

        /// <summary>Seconds with one decimal, the same on every machine.</summary>
        public static string Secs(double seconds) { return Math.Max(0, seconds).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); }

        static string Kb(long bytes) { return (bytes / 1024).ToString(System.Globalization.CultureInfo.InvariantCulture); }

        /// <summary>Host: every save piece is out of the queue; a player whose lane is empty now has the whole save.</summary>
        void NoteSaveSent(ISendLanes lanes)
        {
            double now = TransferWall();
            foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer)
            {
                int id = kv.Value.Id;
                if (!_sendWatch.Contains(id) || SaveGoingTo(id) || !SaveLeftFor(lanes, kv.Key, id)) continue;
                _sendWatch.Remove(id);
                _sendSentAt[id] = now;
                if (_savePartsSending != null) _savePartsHave[id] = _savePartsSending;   // #25: what this player has now
                double took = now - _sendStartedAt;
                if (_sendBytes >= Savepack.MinRateBytes && took >= 0.05) _linkKBps[id] = _sendBytes / 1024.0 / took;   // savepack: the link's speed for the next decision
                _game.Log("Co-op: save sent to player " + id + ": " + Kb(_sendBytes) + " KB in " + Secs(took) + " s (" + TransferRate(_sendBytes, took) + ")");
            }
        }

        /// <summary>
        /// #332: bulk bytes for this connection that have not left this copy. Over Steam, BulkBytesWaiting counts all of
        /// Steam's queue for the peer, snapshots and orders too, and a busy link may never show it empty; IBulkUnsent
        /// counts only the bulk pieces. Use BulkBytesWaiting (BulkQueued) for pacing, this for "has it been sent".
        /// </summary>
        static long BulkUnsent(ISendLanes lanes, int conn)
        {
            if (lanes == null) return 0;
            var unsent = lanes as IBulkUnsent;
            return unsent != null ? unsent.BulkBytesUnsent(conn) : lanes.BulkBytesWaiting(conn);
        }

        /// <summary>#332: the last save has left this copy for this player: nothing of the bulk lane is unsent, or they said they have it whole.</summary>
        bool SaveLeftFor(ISendLanes lanes, int conn, int playerId)
        {
            return _saveDelivered.Contains(playerId) || BulkUnsent(lanes, conn) == 0;
        }

        bool SaveLeftForAll(ISendLanes lanes)
        {
            foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer)
                if (IsSaveRecipient(kv.Value.Id) && !SaveLeftFor(lanes, kv.Key, kv.Value.Id)) return false;   // n-edge C8: only the save's recipients
            return true;
        }

        /// <summary>Client -> host (#332): the host's save was received whole and stored ("bytes" = its size).</summary>
        public const string SaveGotTopic = "save.got";

        /// <summary>
        /// Host (#332): a player has the save whole, so every piece has left this copy, whatever the network library's
        /// queue still shows. Only for the save being sent (same size, no piece still queued here).
        /// </summary>
        void NoteSaveGot(PlayerInfo player, Dictionary<string, string> values)
        {
            string text; long bytes;
            if (values == null || !values.TryGetValue("bytes", out text) || !long.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out bytes)) return;
            if (SaveGoingTo(player.Id) || bytes != _sendBytes || !_awaitingReady.Contains(player.Id)) return;
            _saveDelivered.Add(player.Id);
        }

        /// <summary>Host: the timing part of "... is back in the game after loading" (empty when the save was not timed).</summary>
        string ReadyTiming(int playerId)
        {
            double sentAt;
            if (!_sendSentAt.TryGetValue(playerId, out sentAt)) return "";
            double began;
            if (!_sendStartFor.TryGetValue(playerId, out began)) began = sentAt;
            _sendSentAt.Remove(playerId); _sendStartFor.Remove(playerId);
            double now = TransferWall();
            Loads.NotePeer(now - sentAt, playerId);   // #397: what the host saw of this player's load
            return " (" + Secs(now - sentAt) + " s after the save was sent, " + Secs(now - began) + " s in all)";
        }

        // ---------------------------------------------------------------- what each save handoff is made of (#25 step 1)
        //
        // Measuring only. For each save sent, the host reads the file's zip directory (not its contents) and compares
        // it, entry by entry (name, CRC-32, sizes), with the save last handed over in full to each recipient in this
        // session. One line per group of recipients with the same earlier save:
        //   "Co-op: save parts for player 2: save 3612 KB, 47 entries; unchanged since the last save sent: ... ; player
        //    410 KB changed, party ..., history ..., statistic ..., header ...; areas 40, 2900 KB (2800 KB same);
        //    changed areas: ..."
        // so a real session shows whether sending only the changed entries (step 2) would pay. Players by id (#79).

        /// <summary>Host: the zip directory of the save last handed over in full to each player (player id -&gt; entries).</summary>
        readonly Dictionary<int, List<ZipEntryInfo>> _savePartsHave = new Dictionary<int, List<ZipEntryInfo>>();
        /// <summary>Host: the zip directory of the save being sent (null: not read).</summary>
        List<ZipEntryInfo> _savePartsSending;
        /// <summary>Host: the last handoff's breakdown with every area, for the bot's "save-parts" ("" before the first).</summary>
        public string LastSaveParts { get; private set; } = "";

        void NoteSaveParts(string path, long size, List<int> to)
        {
            try
            {
                List<ZipEntryInfo> now = SaveDelta.ReadCentralDirectory(path);
                _savePartsSending = now;
                var details = new List<string>();
                List<ZipEntryInfo> none = null;
                foreach (IGrouping<List<ZipEntryInfo>, int> g in to.GroupBy(id => { List<ZipEntryInfo> had; return _savePartsHave.TryGetValue(id, out had) ? had : none; }))
                {
                    SaveDelta.Breakdown b = SaveDelta.Compare(size, now, g.Key);
                    string who = (g.Count() == 1 ? "player " : "players ") + string.Join(", ", g.OrderBy(id => id).Select(id => id.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray());
                    _game.Log("Co-op: save parts for " + who + ": " + SaveDelta.Text(b, false));
                    details.Add(who + ": " + SaveDelta.Text(b, true));
                }
                LastSaveParts = string.Join(" || ", details.ToArray());
            }
            catch (Exception ex) { _savePartsSending = null; _game.Log("Co-op: save parts could not be measured (" + HidePaths(ex.Message ?? ex.GetType().Name) + ")"); }
        }

        // ---------------------------------------------------------------- only the changed parts of a save (#25 step 2)
        //
        // Opt-in switch "savedelta". A joined copy with it on keeps a copy of the last host's save it stored (whole or
        // rebuilt) in SaveBaseFolder and tells the host its SHA-256 ("savedelta.have"). The host remembers the zip
        // directory of each save it sends to each player; when every player a save goes to has confirmed the same
        // earlier save, it sends a payload of the new save's changed parts instead (SaveDelta.BuildParts), on the same
        // SaveBegin/SaveChunk/SaveEnd messages. The joined copy rebuilds the file from the payload and its kept copy and
        // uses it only when its length and SHA-256 are the host's; otherwise it says so ("savedelta.miss") and the host
        // sends that save whole. The whole save goes whenever a player has no confirmed copy: new, back after a
        // reconnect (the host forgets a player who leaves; a joined copy removes its kept copy when its session ends or
        // it joins again), different copies among the recipients, a save that is not a readable zip, or parts that would
        // save less than a tenth. Players are named by id only (#79).
        // U2 (sweep F): a joined copy keeps its last Savebases.Keep saves and names them all; the host builds the parts
        // against the newest save every recipient keeps, so a save sent to one player alone does not cost the next
        // hand-over to all its parts (src/Savebases.cs).

        public const string PartsHaveTopic = "savedelta.have", PartsMissTopic = "savedelta.miss";
        /// <summary>Joined copy: the folder for the kept copy of the host's last save (the game layer sets it to the mod's
        /// "session" folder; null: no copy is kept and the host sends whole saves).</summary>
        public string SaveBaseFolder;
        public const string SaveBaseFile = "kept-host-save.bin";

        sealed class PartsKnown { public byte[] Sha; public List<ZipEntryInfo> Dir; public long Seq; }   // Seq: the order the host sent them (U2)
        /// <summary>Host: the save last sent to each player, whole or in parts (player id -&gt; hash and directory).</summary>
        readonly Dictionary<int, PartsKnown> _partsSentTo = new Dictionary<int, PartsKnown>();
        /// <summary>Host: the saves each player confirmed it keeps (U2: up to Savebases.Keep, any of those sent to it).</summary>
        readonly Dictionary<int, List<PartsKnown>> _partsBaseOf = new Dictionary<int, List<PartsKnown>>();
        /// <summary>Host (U2): the saves last sent to each player with a known hash, oldest first; a "have" is checked against them.</summary>
        readonly Dictionary<int, List<PartsKnown>> _partsSentHist = new Dictionary<int, List<PartsKnown>>();
        long _partsSeq;
        /// <summary>Host: players whose rebuild failed while another save was still going out; sent the whole save after it.</summary>
        readonly HashSet<int> _partsResend = new HashSet<int>();
        string _partsLastPath;
        bool _partsHaveSent;

        /// <summary>Host: handoffs sent as parts, and handoffs sent whole with the switch on (fallbacks).</summary>
        public int PartsSends { get; private set; }
        public int PartsFallbacks { get; private set; }
        /// <summary>Host: a joined copy could not rebuild a save from its parts.</summary>
        public int PartsMisses { get; private set; }
        /// <summary>Host, with the switch on: save bytes sent (one count per recipient), and bytes not sent thanks to parts.</summary>
        public long PartsBytesSent { get; private set; }
        public long PartsBytesSaved { get; private set; }
        /// <summary>Host: how the last save went with the switch on ("" before one).</summary>
        public string LastPartsNote { get; private set; } = "";
        /// <summary>Joined copy: saves rebuilt from parts, and parts that could not be used.</summary>
        public int PartsRebuilt { get; private set; }
        public int PartsRebuildMisses { get; private set; }
        /// <summary>Joined copy: the last save stored came as parts.</summary>
        public bool LastReceivedAsParts { get; private set; }

        string PartsBasePath { get { return string.IsNullOrEmpty(SaveBaseFolder) ? null : Path.Combine(SaveBaseFolder, SaveBaseFile); } }
        /// <summary>Joined copy: a kept copy is on disk.</summary>
        public bool HasPartsBase { get { string p = PartsBasePath; return p != null && File.Exists(p); } }

        void PartsReset()
        {
            StoreDrop();   // design stage 5: a save still being stored is let go before the kept copy is removed
            _partsSentTo.Clear(); _partsBaseOf.Clear(); _partsSentHist.Clear(); _partsResend.Clear(); _partsLastPath = null; _partsHaveSent = false;
            PartsSends = PartsFallbacks = PartsMisses = PartsRebuilt = PartsRebuildMisses = 0; PartsBytesSent = PartsBytesSaved = 0;
            PackSends = PacksUnpacked = 0; LastReceivedPacked = false; _packCan.Clear(); _packRefused.Clear(); _linkKBps.Clear(); _packSecondsPerMB = 0;   // savepack
            _carriedKnown.Clear(); _sentDirs = null;   // savecarry: read again from the file
            LastPartsNote = ""; LastReceivedAsParts = false;
            if (CarryOn && SaveBaseFolder != null)   // savecarry: kept for the next session
            {
                try { Savecarry.Carry(SaveBaseFolder, SaveBaseFile, _partsBaseShas); _partsBaseShas = new List<byte[]>(); }
                catch (Exception ex) { _game.Log("Co-op: save carry: the kept saves could not be kept for later (" + HidePaths(ex.Message ?? ex.GetType().Name) + ")"); DeletePartsBase(); }
            }
            else DeletePartsBase();
        }

        // ---------------------------------------------------------------- savecarry
        static bool CarryOn { get { return FeatureSwitches.On(FeatureSwitches.SaveCarry) && FeatureSwitches.On(FeatureSwitches.SaveParts); } }
        /// <summary>Host: where the directories of the saves it sent are kept between sessions (null: not kept).</summary>
        public string SentDirsFile;
        SentDirs _sentDirs;
        SentDirs SentStore { get { if (_sentDirs == null) _sentDirs = SentDirs.Load(SentDirsFile); return _sentDirs; } }
        /// <summary>Host: one PartsKnown per carried hash, so every player names the same base.</summary>
        readonly Dictionary<string, PartsKnown> _carriedKnown = new Dictionary<string, PartsKnown>();
        /// <summary>Joined copy: saves carried in from an earlier session at the last join.</summary>
        public int CarriedIn { get; private set; }

        /// <summary>Joined copy, joining: the kept saves of an earlier session, named in the Hello.</summary>
        void CarryLoad()
        {
            CarriedIn = 0;
            if (!CarryOn || SaveBaseFolder == null) return;
            try { _partsBaseShas = Savecarry.Load(SaveBaseFolder, SaveBaseFile); CarriedIn = _partsBaseShas.Count; }
            catch (Exception ex) { _game.Log("Co-op: save carry: the kept saves could not be read (" + HidePaths(ex.Message ?? ex.GetType().Name) + ")"); DeletePartsBase(); }
            if (CarriedIn > 0) _game.Log("Co-op: save carry: " + CarriedIn + " host save(s) kept from before are offered to the host");
        }

        string CarryFact() { return CarryOn && SaveBaseFolder != null ? Savecarry.KeptFact(_partsBaseShas) : ""; }

        /// <summary>Host: the Hello names saves the copy kept from before: those this host sent count as bases.</summary>
        void CarryNoteHello(PlayerInfo player, Message hello)
        {
            string kept;
            if (!CarryOn || !JoinCheck.Decode(hello.JoinFacts).TryGetValue(Savecarry.KeptFactKey, out kept) || string.IsNullOrEmpty(kept)) return;
            NotePartsHave(player, new Dictionary<string, string> { { Savebases.ShasKey, kept } });
            List<PartsKnown> b;
            _game.Log("Co-op: save carry: player " + player.Id + " keeps " + kept.Split(',').Length + " earlier save(s), " + (_partsBaseOf.TryGetValue(player.Id, out b) ? b.Count : 0) + " of them sent by this host; " + (_partsBaseOf.ContainsKey(player.Id) ? "the next save goes as parts" : "the next save goes whole"));
        }

        /// <summary>Host: a save this host sent before (this session or an earlier one, by its hash), or null.</summary>
        PartsKnown CarriedKnown(string hex)
        {
            if (!CarryOn) return null;
            PartsKnown k;
            if (_carriedKnown.TryGetValue(hex, out k)) return k;
            int age;
            List<ZipEntryInfo> dir = SentStore.Find(hex, out age);
            if (dir == null) return null;
            k = new PartsKnown { Sha = Savecarry.FromHex(hex), Dir = dir, Seq = -1 - age };   // older than any save of this session
            _carriedKnown[hex] = k;
            return k;
        }

        void CarryRemember(PartsKnown known)
        {
            if (!CarryOn || known == null || known.Dir == null || SentDirsFile == null) return;
            try { SentStore.Add(known.Sha, known.Dir); SentStore.Save(SentDirsFile); }
            catch (Exception ex) { _game.Log("Co-op: save carry: could not note the save sent (" + HidePaths(ex.Message ?? ex.GetType().Name) + ")"); }
        }

        // joined copy: SHA-256 of each kept copy as it was stored (not read again before a rebuild), newest first (U2:
        // up to Savebases.Keep; the newest is PartsBasePath, older ones are named by their hash)
        List<byte[]> _partsBaseShas = new List<byte[]>();
        /// <summary>Joined copy (U2): how many earlier host saves are kept for parts.</summary>
        public int PartsBasesKept { get { return _partsBaseShas.Count; } }

        /// <summary>Joined copy: the kept save a parts file was built against (by the hash at its head), or the newest
        /// one when none matches (the rebuild then says why it cannot be used).</summary>
        string PartsBaseFor(string partsFile, out byte[] sha)
        {
            string p = Savebases.Find(SaveBaseFolder, SaveBaseFile, _partsBaseShas, Savebases.PartsBaseOfFile(partsFile), out sha);
            if (p != null) return p;
            sha = _partsBaseShas.Count > 0 ? _partsBaseShas[0] : null;
            return PartsBasePath;
        }

        void DeletePartsBase()
        {
            _partsBaseShas = new List<byte[]>();
            if (PartsBasePath == null) return;
            foreach (string f in Savebases.AllFiles(SaveBaseFolder, SaveBaseFile))
            {
                try { if (File.Exists(f)) File.Delete(f); }
                catch (Exception ex) { _game.Log("Co-op: save parts: the kept copy could not be removed (" + HidePaths(ex.Message ?? ex.GetType().Name) + ")"); }
            }
        }

        /// <summary>
        /// Host: what to send for this save: the payload of its changed parts, or the file as read (in memory, so its
        /// hash is that of the bytes sent), or the open file itself when it is too large or could not be read whole.
        /// Design stage 5: the same three steps run on the save worker when "saveworker" is on (PartsChoose and
        /// PartsApply on the main thread, PartsCompute on the worker); here all three run now.
        /// </summary>
        Stream PartsPlan(FileStream source, long size, string path, List<int> to, out long sendSize, out string line)
        {
            sendSize = size; line = null;
            _partsLastPath = path;
            if (size > SaveDelta.MaxDeltaFileBytes)
            {
                foreach (int id in to) { _partsSentTo.Remove(id); PartsSentNote(id, null); }
                return PartsWhole(source, size, to, "the save is larger than " + (SaveDelta.MaxDeltaFileBytes >> 20) + " MB", out line);
            }
            PartsJob j = PartsChoose(source, size, path, to);
            PartsCompute(j);
            return PartsApply(j, out sendSize, out line);
        }

        /// <summary>Host: one save's parts plan: what the main thread decided before (Choose), what the worker made of the
        /// bytes (Compute), applied on the main thread again (Apply).</summary>
        sealed class PartsJob
        {
            public Stream Source; public long Size; public string Path; public List<int> To;
            public PartsKnown Basis; public string Why;            // Choose: the earlier save all recipients keep, or why none
            public byte[] Bytes; public Exception ReadError;       // Compute: the file as read, or why it could not be
            public PartsKnown Known; public byte[] Payload; public SaveDelta.PartsStats Stats;
            public ISaveCodec Pack; public Savepack.PackStats PackStats; public bool Packed; public string PackWhy;   // savepack
            public bool Applied;
        }

        /// <summary>Host, main thread: which earlier save the parts would be built against (reads _partsBaseOf).</summary>
        PartsJob PartsChoose(Stream source, long size, string path, List<int> to)
        {
            _partsLastPath = path;
            var j = new PartsJob { Source = source, Size = size, Path = path, To = new List<int>(to) };
            var sets = new List<List<PartsKnown>>();
            foreach (int id in to)
            {
                List<PartsKnown> b;
                if (!_partsBaseOf.TryGetValue(id, out b) || b.Count == 0) { j.Why = "player " + id + " keeps no earlier save the host knows of (new, back after a reconnect, or not confirmed)"; return j; }
                sets.Add(b);
            }
            // U2: the newest earlier save every recipient keeps (each keeps up to Savebases.Keep), not only the last one
            j.Basis = Savebases.NewestCommon(sets, k => SaveDelta.Hex(k.Sha), k => k.Seq);
            if (j.Basis == null) j.Why = "the players keep different earlier saves";
            return j;
        }

        /// <summary>Host, any thread: read the file whole, hash it, read its directory and build the parts. Touches
        /// nothing but the job (the stream is the job's until this returns).</summary>
        static PartsJob PartsCompute(PartsJob j)
        {
            long size = j.Size;
            byte[] bytes = new byte[size];
            try
            {
                j.Source.Position = 0;
                int got = 0;
                while (got < size) { int r = j.Source.Read(bytes, got, (int)(size - got)); if (r <= 0) break; got += r; }
                if (got != size) throw new IOException("read " + got + " of " + size + " bytes");
            }
            catch (Exception ex) { j.ReadError = ex; return j; }
            j.Bytes = bytes;
            j.Known = new PartsKnown { Sha = SaveDelta.Sha256(bytes), Dir = SaveDelta.ReadCentralDirectory(bytes) };
            if (j.Why == null && j.Known.Dir == null) j.Why = "its zip directory could not be read";
            if (j.Why == null && j.Basis.Dir == null) j.Why = "the earlier save's zip directory is not known";
            if (j.Why == null)
            {
                SaveDelta.PartsStats st;
                j.Payload = SaveDelta.BuildParts(bytes, j.Known.Sha, j.Basis.Sha, j.Basis.Dir, out st);   // Known.Sha: hashed once, above
                j.Stats = st;
                if (j.Payload == null) j.Why = "the parts could not be built";
                else if (!SaveDelta.Worth(j.Payload.Length, size)) { j.Why = "the changed parts are " + Kb(j.Payload.Length) + " KB of " + Kb(size) + " KB"; j.Payload = null; }
            }
            if (j.Pack != null) PackCompute(j);
            return j;
        }

        /// <summary>Host, any thread (savepack): the packed payload, against the base the parts used (or none), when it is
        /// smaller than what would go otherwise and worth sending.</summary>
        static void PackCompute(PartsJob j)
        {
            try
            {
                bool useBase = j.Payload != null && j.Basis != null;   // parts were worth it: pack against the same kept save
                Savepack.PackStats ps;
                byte[] packed = Savepack.Build(j.Bytes, j.Known.Sha, useBase ? j.Basis.Sha : null, useBase ? j.Basis.Dir : null, j.Pack, out ps);
                j.PackStats = ps;
                long otherwise = j.Payload != null ? j.Payload.Length : j.Size;
                if (packed == null) { j.PackWhy = "the save could not be packed"; return; }
                if (!SaveDelta.Worth(packed.Length, otherwise)) { j.PackWhy = "packed it is " + Kb(packed.Length) + " KB of " + Kb(otherwise) + " KB"; return; }
                j.Payload = packed; j.Packed = true;
            }
            catch (Exception ex) { j.PackWhy = "packing failed (" + ex.GetType().Name + ")"; }
        }

        /// <summary>Host, main thread: what Compute made of the save becomes the stream to send, the counters and the log line.</summary>
        Stream PartsApply(PartsJob j, out long sendSize, out string line)
        {
            j.Applied = true;
            sendSize = j.Size; line = null;
            List<int> to = j.To;
            if (j.ReadError != null)
            {
                foreach (int id in to) { _partsSentTo.Remove(id); PartsSentNote(id, null); }
                try { j.Source.Position = 0; } catch (Exception) { }
                return PartsWhole(j.Source, j.Size, to, "the file could not be read whole (" + HidePaths(j.ReadError.Message ?? j.ReadError.GetType().Name) + ")", out line);
            }
            j.Source.Dispose();
            j.Known.Seq = ++_partsSeq;
            CarryRemember(j.Known);   // savecarry
            foreach (int id in to) { _partsSentTo[id] = j.Known; PartsSentNote(id, j.Known); }
            if (j.Payload == null) return PartsWhole(new MemoryStream(j.Bytes, false), j.Size, to, j.Why, out line);
            long size = j.Size; byte[] payload = j.Payload; SaveDelta.PartsStats st = j.Stats;
            if (j.Packed) return PackApply(j, to, out sendSize, out line);
            if (j.PackWhy != null) _game.Log("Co-op: save pack: not packed (" + j.PackWhy + ")");
            PartsSends++;
            PartsBytesSent += (long)payload.Length * to.Count;
            PartsBytesSaved += (size - payload.Length) * to.Count;
            sendSize = payload.Length;
            LastPartsNote = "parts: " + Kb(payload.Length) + " KB of " + Kb(size) + " KB, " + st.Copies + " entries (" + Kb(st.CopiedBytes) + " KB) from the kept copy";
            line = "Co-op: save parts: sending only the changed parts: " + Kb(payload.Length) + " KB instead of " + Kb(size) + " KB; " + st.Copies + " unchanged entries (" + Kb(st.CopiedBytes) + " KB) come from the copy each player keeps";
            return new MemoryStream(payload, false);
        }

        /// <summary>Host (savepack): the packed payload goes; it counts as parts when it copies from a kept save, else as whole.</summary>
        Stream PackApply(PartsJob j, List<int> to, out long sendSize, out string line)
        {
            byte[] payload = j.Payload; long size = j.Size;
            bool asParts = j.PackStats.Copies > 0;
            if (size > 0 && j.PackStats.Ms > 0) _packSecondsPerMB = j.PackStats.Ms / 1000.0 / (size / 1048576.0);
            if (asParts) PartsSends++; else PartsFallbacks++;
            PackSends++;
            PartsBytesSent += (long)payload.Length * to.Count;
            PartsBytesSaved += (size - payload.Length) * to.Count;
            sendSize = payload.Length;
            string what = Savepack.Text(j.PackStats);
            LastPartsNote = (asParts ? "parts: packed, " : "whole: packed (" + (j.Why ?? "") + "), ") + what;
            line = "Co-op: save pack: sending " + Kb(payload.Length) + " KB instead of " + Kb(size) + " KB (" + what + ")" + (asParts ? "" : "; no earlier save used: " + (j.Why ?? "parts not worth it"));
            return new MemoryStream(payload, false);
        }

        // ---------------------------------------------------------------- savepack: who can unpack (host)
        /// <summary>Host: players whose Hello said they can unpack, and those whose unpacking failed this session.</summary>
        readonly HashSet<int> _packCan = new HashSet<int>(), _packRefused = new HashSet<int>();
        /// <summary>Host: each player's link speed on the last save sent (KB/s), and this copy's last packing time per MB.</summary>
        readonly Dictionary<int, double> _linkKBps = new Dictionary<int, double>();
        double _packSecondsPerMB;
        /// <summary>Tests: pack whatever the link's speed.</summary>
        public bool PackAlways;
        /// <summary>Host: saves sent packed (whole or parts).</summary>
        public int PackSends { get; private set; }
        public const string PackFactKey = "pack";

        /// <summary>Joined copy: ";pack=&lt;codec&gt;" for the Hello when this copy can unpack (switch on, codec found), else "".</summary>
        string PackFact()
        {
            ISaveCodec c = Savepack.Codec;
            // Fourth review pass: and the save worker, or the whole unpack (about 0.2 s per MB) would run in one frame here.
            return c != null && FeatureSwitches.On(FeatureSwitches.SavePack) && FeatureSwitches.On(FeatureSwitches.SaveParts) && FeatureSwitches.On(FeatureSwitches.SaveWorkerSwitch) ? ";" + PackFactKey + "=" + c.Name : "";
        }

        void PackNoteHello(int id, Message hello)
        {
            _packRefused.Remove(id);
            string v;
            ISaveCodec c = Savepack.Codec;
            if (c != null && JoinCheck.Decode(hello.JoinFacts).TryGetValue(PackFactKey, out v) && v == c.Name) _packCan.Add(id); else _packCan.Remove(id);
        }

        /// <summary>Host, main thread: pack this save when the switch is on here and every recipient can unpack.</summary>
        void PackChoose(PartsJob j)
        {
            if (Savepack.Codec == null || !FeatureSwitches.On(FeatureSwitches.SavePack)) return;
            List<int> cannots = j.To.Where(id => !_packCan.Contains(id) || _packRefused.Contains(id)).ToList();
            if (cannots.Count > 0) { int cannot = cannots[0]; _game.Log("Co-op: save pack: not packed (player " + cannot + (_packRefused.Contains(cannot) ? " could not unpack an earlier one" : "'s copy did not say it can unpack") + ")"); return; }
            double slowest = j.To.Select(id => { double r; return _linkKBps.TryGetValue(id, out r) ? r : 0; }).DefaultIfEmpty(0).Min();
            if (j.To.Any(id => !_linkKBps.ContainsKey(id))) slowest = 0;   // one not measured yet: pack (the first save after a join)
            string why;
            if (!PackAlways && !Savepack.Pays(j.Size, slowest, _packSecondsPerMB, out why)) { _game.Log("Co-op: save pack: not packed, it does not pay (" + why + ")"); return; }
            j.Pack = Savepack.Codec;
        }

        Stream PartsWhole(Stream send, long size, List<int> to, string why, out string line)
        {
            PartsFallbacks++;
            PartsBytesSent += size * to.Count;
            LastPartsNote = "whole: " + why;
            line = "Co-op: save parts: sending the whole save (" + why + ")";
            return send;
        }

        /// <summary>Host: a joined copy says which save it keeps (its SHA-256; "" none).</summary>
        void NotePartsHave(PlayerInfo player, Dictionary<string, string> v)
        {
#if COOP_MUT
            PartsKnown sent;
            if (Mut.On("savedelta_have_unchecked") && v != null && v.ContainsKey("sha") && _partsSentTo.TryGetValue(player.Id, out sent)) { _partsBaseOf[player.Id] = new List<PartsKnown> { sent }; return; }   // twin: any answer counts as the save sent
#endif
            // U2: "shas" names every save the joined copy keeps, newest first; an older build says only "sha" (its one copy).
            // Only saves this host sent to this player count; "" (or none known) takes the player's bases back.
            List<PartsKnown> hist;
            var kept = new List<PartsKnown>();
            _partsSentHist.TryGetValue(player.Id, out hist);
            foreach (string h in Savebases.ParseHave(v))
            {
                PartsKnown k = hist != null ? hist.LastOrDefault(x => SaveDelta.Hex(x.Sha) == h) : null;
                if (k == null) k = CarriedKnown(h);   // savecarry: a save this host sent before, to anyone
                if (k != null && !kept.Any(x => SaveDelta.Hex(x.Sha) == h)) kept.Add(k);
            }
            if (kept.Count == 0) { _partsBaseOf.Remove(player.Id); return; }
            _partsBaseOf[player.Id] = kept;
        }

        /// <summary>Host (U2): a save goes to this player (null: one whose hash is not known). It is remembered for the
        /// player's next "have", and the player's oldest kept save stops counting, as the joined copy drops it to make room.</summary>
        void PartsSentNote(int id, PartsKnown known)
        {
            List<PartsKnown> b;
            if (_partsBaseOf.TryGetValue(id, out b)) _partsBaseOf[id] = Savebases.BeforePush(b, k => k.Seq);
            if (known == null) return;
            List<PartsKnown> hist;
            if (!_partsSentHist.TryGetValue(id, out hist)) _partsSentHist[id] = hist = new List<PartsKnown>();
            hist.Add(known);
            if (hist.Count > Savebases.MaxReported) hist.RemoveAt(0);
        }

        /// <summary>Host: a joined copy could not rebuild the save from its parts: it gets that save whole.</summary>
        void NotePartsMiss(PlayerInfo player, Dictionary<string, string> v)
        {
            string why;
            if (v == null || !v.TryGetValue("why", out why) || string.IsNullOrEmpty(why)) why = "no reason given";
            if (why.Length > 200) why = why.Substring(0, 200);
            PartsMisses++;
            _partsBaseOf.Remove(player.Id);
            if (v != null && v.ContainsKey("packed")) { _packRefused.Add(player.Id); _game.Log("Co-op: save pack: player " + player.Id + " could not unpack; saves go to them unpacked for the rest of the session"); }
            _game.Log("Co-op: save parts: player " + player.Id + " could not rebuild the save from its parts (" + why + "); it gets the whole save");
            _partsResend.Add(player.Id);
            PartsResendTick();
        }

        void PartsResendTick()
        {
            if (_partsResend.Count == 0 || _saveQueue.Count > 0) return;
            var only = new HashSet<int>(_partsResend.Where(id => _connToPlayer.Values.Any(p => p.Id == id)));
            _partsResend.Clear();
            if (only.Count == 0) return;
            if (_partsLastPath != null && File.Exists(_partsLastPath)) { SendSaveFile(new FileInfo(_partsLastPath), only, true); return; }
            foreach (int id in only) _needSave.Add(id);
            _newcomerWaiting = true;
            RequestHandoff("a player could not rebuild the save from its parts and the file is gone");
        }

        /// <summary>Joined copy: the host's save from the payload in <paramref name="partsFile"/> and the kept copy; null and why when it cannot be.</summary>
        byte[] RebuildFromParts(string partsFile, out string why, out byte[] fullSha)
        {
            fullSha = null;
            byte[] baseSha = null;
            bool noBase = Savepack.NeedsNoBase(Savepack.HeadOfFile(partsFile));   // savepack: the first save after a join needs no kept copy
            string basePath = noBase ? null : PartsBaseFor(partsFile, out baseSha);   // U2: one of the saves kept here
            if (noBase) baseSha = null;
            if (!noBase && (basePath == null || !File.Exists(basePath))) { why = "no copy of the last save is kept here"; return null; }
            byte[] payload, kept = null;
            try { payload = File.ReadAllBytes(partsFile); if (!noBase) kept = File.ReadAllBytes(basePath); }
            catch (Exception ex) { why = "could not read the parts or the kept copy (" + HidePaths(ex.Message ?? ex.GetType().Name) + ")"; return null; }
            return SaveDelta.Rebuild(payload, kept, baseSha, Protocol.MaxSaveBytes, out why, out fullSha);   // the kept copy's hash is the one remembered when it was stored
        }

        /// <summary>Joined copy: the parts could not be used. Nothing is stored or loaded; the host is asked for the whole save.</summary>
        void PartsMissed(string partsFile, string why)
        {
            bool packed = Savepack.IsPacked(Savepack.HeadOfFile(partsFile)) && Savepack.UnpackFault(why);   // a kept-save miss is not the unpacking's fault
            try { if (File.Exists(partsFile)) File.Delete(partsFile); } catch (Exception) { }
            DeletePartsBase();
            _partsHaveSent = false;
            PartsRebuildMisses++;
            SaveNotice = "The host's save came as changed parts that could not be used here; the whole save is on its way.";
            _game.Log("Co-op: save parts: the host's save came as changed parts but could not be rebuilt here (" + why + "); asking the host for the whole save");
            DecideStore.CancelLoad();   // #433: this save is not loaded; the whole one comes with its own epoch
            var mv = new Dictionary<string, string> { { "why", why } };
            if (packed) mv["packed"] = "1";   // savepack: the host stops packing for this copy
            NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Game, Text = PartsMissTopic, Values = mv }));
        }

        /// <summary>Joined copy: keep a copy of the save just stored and tell the host its hash (switch on), or drop it.</summary>
        void KeepPartsBase(string stored, byte[] known = null, byte[] knownSha = null)
        {
            string basePath = PartsBasePath;
            string sha = "";
            if (basePath != null && FeatureSwitches.On(FeatureSwitches.SaveParts))
            {
                try
                {
                    byte[] bytes = known ?? File.ReadAllBytes(stored);   // a save rebuilt from parts is in memory already
                    byte[] shaBytes = knownSha != null && knownSha.Length == SaveDelta.HashBytes ? knownSha : SaveDelta.Sha256(bytes);
                    _partsBaseShas = Savebases.Push(SaveBaseFolder, SaveBaseFile, bytes, shaBytes, _partsBaseShas);   // U2: the earlier ones stay too
                    sha = "kept";
                }
                catch (Exception ex) { sha = ""; DeletePartsBase(); _game.Log("Co-op: save parts: no copy of the host's save could be kept here (" + HidePaths(ex.Message ?? ex.GetType().Name) + "); the next save comes whole"); }
            }
            else DeletePartsBase();
            PartsHaveSay(sha == "" ? new List<byte[]>() : _partsBaseShas);
        }

        /// <summary>Joined copy: the worker kept the copy (or could not): remember its hash and tell the host, as KeepPartsBase does.</summary>
        void KeptAnnounce(bool kept, List<byte[]> keptShas, Exception error)
        {
            if (!kept) DeletePartsBase();
            else if (error != null || keptShas == null || keptShas.Count == 0) { DeletePartsBase(); _game.Log("Co-op: save parts: no copy of the host's save could be kept here (" + HidePaths(error != null ? error.Message ?? error.GetType().Name : "no hash") + "); the next save comes whole"); }
            else _partsBaseShas = keptShas;
            PartsHaveSay(_partsBaseShas);
        }

        /// <summary>Joined copy: tell the host which saves are kept here (U2: all of them, newest first; none takes it back).</summary>
        void PartsHaveSay(List<byte[]> kept)
        {
            Dictionary<string, string> v = Savebases.HaveValues(kept);
            string sha = v[Savebases.ShaKey];
            if (sha == "" && !_partsHaveSent) return;   // nothing was said before: nothing to take back
            _partsHaveSent = sha != "";
            NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Game, Text = PartsHaveTopic, Values = v }));
        }

        /// <summary>Bot "save-delta": the counters on either copy.</summary>
        public string PartsReport()
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            if (Mode == SessionMode.Host)
                return "host: " + PartsSends.ToString(ci) + " sent as parts, " + PartsFallbacks.ToString(ci) + " whole (fallbacks), " + PartsMisses.ToString(ci) + " rebuild misses; "
                    + PackSends.ToString(ci) + " packed; " + Kb(PartsBytesSent) + " KB sent, " + Kb(PartsBytesSaved) + " KB saved" + (LastPartsNote != "" ? "; last " + LastPartsNote : "");
            return "joined: " + PartsRebuilt.ToString(ci) + " rebuilt from parts, " + PacksUnpacked.ToString(ci) + " unpacked, " + PartsRebuildMisses.ToString(ci) + " misses; last save " + (LastReceivedAsParts ? "came as parts" : "came whole")
                + (LastReceivedPacked ? " (packed)" : "") + "; kept copy " + (HasPartsBase ? "yes" : "no");
        }

        // ---------------------------------------------------------------- the save is streamed, not buffered (#154)
        //
        // The host used to read the whole save, cut it into pieces and encode every piece in the frame the save was
        // ready (about four times the save's size at once), and the client collected the pieces in memory and wrote
        // the file in one frame (about five times). Now the host keeps the file open and reads one piece when the
        // lane has room for it, and the client writes each piece to the .part file as it arrives. The messages on the
        // wire are the same.

        // ---------------------------------------------------------------- saves off the main thread (design stage 5)
        //
        // With "saveworker" on, the host's parts plan (read the save whole, SHA-256, zip directory, build the parts)
        // runs on the save worker. SendSaveFileAs queues a mark in SaveBegin's place, so _saveQueue.Count > 0 still
        // means "a save is being sent" for every caller; PumpSave sends nothing until the job is done, then puts the
        // real SaveBegin (its size is the payload's) in place of the mark and the pieces follow as before.

        readonly SaveWorker _saveWorker = new SaveWorker();
        /// <summary>The session's save worker (tests: Inline, WaitIdle).</summary>
        public SaveWorker SaveWorker { get { return _saveWorker; } }
        static readonly byte[] SavePrepMark = new byte[0];
        /// <summary>A smaller save is planned in the frame as before: reading and hashing it takes a few milliseconds.</summary>
        public const long SaveWorkerMinBytes = 2 * 1024 * 1024;
        SaveWorker.Job _savePrep;
        PartsJob _savePrepParts;
        string _savePrepName; bool _savePrepAuto;
        readonly List<KeyValuePair<SaveWorker.Job, PartsJob>> _savePrepDropped = new List<KeyValuePair<SaveWorker.Job, PartsJob>>();
        /// <summary>Host: saves whose parts were made on the worker, and the longest wait for one (ms on the worker).</summary>
        public int SavePrepsDone { get; private set; }

        /// <summary>Host: the worker has made the parts: SaveBegin with the size to send replaces the mark. False while it works.</summary>
        bool SavePrepFinish()
        {
            if (!_saveWorker.IsDone(_savePrep)) return false;
            SaveWorker.Job job = _savePrep; PartsJob pj = _savePrepParts;
            _savePrep = null; _savePrepParts = null;
            if (job.Error != null) { pj.Bytes = null; pj.Payload = null; pj.ReadError = job.Error; }   // not a read error as such, but the file still goes whole
            long sendSize; string line;
            Stream send = PartsApply(pj, out sendSize, out line);
            _saveSource = send; _saveSourceBase = SourceStart(send); _saveCursors.SetSize(sendSize);
            _saveSourcePath = send is FileStream ? pj.Path : null;
            if (sendSize == 0) CloseSaveSource();
            byte[][] rest = _saveQueue.ToArray();
            _saveQueue.Clear();
            _saveQueue.Enqueue(Protocol.Encode(new Message { Type = MsgType.SaveBegin, Text = _savePrepName, Size = sendSize, AutoLoad = _savePrepAuto }));
            for (int i = 0; i < rest.Length; i++) if (!ReferenceEquals(rest[i], SavePrepMark)) _saveQueue.Enqueue(rest[i]);
            _sendBytes = sendSize;
            _sendStartedAt = TransferWall();   // #259: the transfer is timed from SaveBegin, as without the worker
            foreach (int id in _sendWatch) _sendStartFor[id] = _sendStartedAt;
            SavePrepsDone++;
            if (line != null) _game.Log(line + " (prepared in " + ((long)job.Ms).ToString(System.Globalization.CultureInfo.InvariantCulture) + " ms off the main thread)");
            return true;
        }

        /// <summary>Host: close the files of dropped jobs once the worker is done with them.</summary>
        void SavePrepSweep()
        {
            for (int i = _savePrepDropped.Count - 1; i >= 0; i--)
            {
                if (!_savePrepDropped[i].Key.Done) continue;
                try { _savePrepDropped[i].Value.Source.Dispose(); } catch (Exception) { }
                _savePrepDropped.RemoveAt(i);
            }
        }

        bool AnySaveRecipient()
        {
            foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer)
                if (IsSaveRecipient(kv.Value.Id)) return true;
            return false;
        }

        /// <summary>Host (n-edge C2): something of the save being sent is still due to this player here (others may be done).</summary>
        bool SaveGoingTo(int id) { return _saveQueue.Count > 0 && _saveCursors.Going(id); }

        static long SourceStart(Stream s) { try { return s != null ? s.Position : 0; } catch (Exception) { return 0; } }

        /// <summary>Host: the encoded size of the piece NextSavePiece would return to this player (for their lane's budget), without reading it.</summary>
        long NextSavePieceBytes(int id)
        {
            if (_saveQueue.Count == 0 || _savePrep != null) return 0;
            long offset; int count;
            switch (_saveCursors.Next(id, out offset, out count))
            {
                case Savecursors.Step.Begin: return _saveQueue.Peek().Length;
                case Savecursors.Step.Piece: return count + Protocol.SaveChunkHeaderBytes;
                case Savecursors.Step.End: return _saveQueue.Last().Length;
                default: return 0;
            }
        }

        /// <summary>Host: the next message of the save for this player: SaveBegin, then one piece read from the source at
        /// their own offset per call, then SaveEnd; null when nothing more is due to them.</summary>
        byte[] NextSavePiece(int id)
        {
            if (_saveQueue.Count == 0 || _savePrep != null) return null;
            long offset; int count;
            Savecursors.Step step = _saveCursors.Next(id, out offset, out count);
            if (step == Savecursors.Step.Begin) { _saveCursors.Sent(id, step, 0); return _saveQueue.Peek(); }
            if (step == Savecursors.Step.End) { _saveCursors.Sent(id, step, 0); return _saveQueue.Last(); }
            if (step != Savecursors.Step.Piece) return null;
            try
            {
                if (_saveSource == null) throw new IOException("the save is no longer open");
                // The file is not locked against the game (a lock could make the game's own save fail), so a save
                // written over while it is being sent is noticed here instead.
                if (_saveSourcePath != null && File.GetLastWriteTimeUtc(_saveSourcePath) != _saveSourceStamp) throw new IOException("the file changed while it was being sent");
                _saveSource.Seek(_saveSourceBase + offset, SeekOrigin.Begin);
                byte[] piece = Protocol.EncodeSaveChunk(_saveSource, count);
                _saveCursors.Sent(id, step, count);
                return piece;
            }
            catch (Exception ex)
            {
                // Nothing more of this save is read. SaveEnd still goes out to everyone: the client's size check then
                // rejects the short file, removes its partial copy and says so, instead of waiting for pieces that never come.
                CloseSaveSource();
                _saveCursors.Cut = true;
                _sendWatch.Clear();   // #259: an incomplete save is not timed
                SaveNotice = "Could not send save: " + HidePaths(ex.Message ?? ex.GetType().Name) + ". Send it again.";
                _game.Log("Co-op: the save could not be read to the end while sending (" + HidePaths(ex.Message ?? ex.GetType().Name) + "); the players are told it is incomplete");
                _saveCursors.Sent(id, Savecursors.Step.End, 0);
                return _saveQueue.Last();
            }
        }

        void CloseSaveSource()
        {
            Stream source = _saveSource;
            _saveSource = null; _saveSourceBase = 0; _saveSourcePath = null;
            if (source != null) { try { source.Dispose(); } catch { } }
        }

        /// <summary>Host: forget the save being sent (the session stopped, or nobody is left to receive it) and close its file.</summary>
        void DropOutgoingSave()
        {
            if (_savePrep != null) { _savePrep.Dropped = true; _savePrepDropped.Add(new KeyValuePair<SaveWorker.Job, PartsJob>(_savePrep, _savePrepParts)); _savePrep = null; _savePrepParts = null; }
            CloseSaveSource();
            _saveQueue.Clear(); _saveCursors.Clear();
            _sendWatch.Clear();
        }

        /// <summary>Client: forget the save being received, close its partial file and remove it.</summary>
        void DropIncomingSave()
        {
            FileStream incoming = _incomingSave;
            _incomingSave = null; _incomingBytes = 0;
            if (incoming == null) return;
            string part = incoming.Name;
            try { incoming.Dispose(); } catch { }
            try { if (File.Exists(part)) File.Delete(part); } catch { }
        }

        void SyncPause()
        {
            bool inGame = _game.InGame;
            bool arrived = inGame && !_wasInGame;
            _wasInGame = inGame;
            if (!inGame) { if (_loadingHostSave) _loadSeenOut = true; return; }
            if (Mode == SessionMode.Client && !_welcomed) return;
            if (arrived && Mode == SessionMode.Client)
            {
                _arrivedAt = _now; _settleDone = false; _resyncAnswerDue = 0; _loadingHostSave = false;
                if (_loadTimingDue)
                {
                    _loadTimingDue = false;   // #259
                    double now = TransferWall();
                    _game.Log("Co-op: the host's save loaded in " + Secs(now - _recvEndedAt) + " s (" + Secs(now - _recvStartedAt) + " s from its first piece to back in the game)");
                    if (_ownOutSince < 0) NoteOwnLoad(now - _recvEndedAt);   // #397: a load LoadMeasureTick did not see begin (a join from the menu)
                    string mem = LoadMem.Active ? "; " + LoadMem.End(ReadMem(true), now) : "";   // #424
                    _game.Log("Co-op: the host's save loaded in " + Secs(now - _recvEndedAt) + " s (" + Secs(now - _recvStartedAt) + " s from its first piece to back in the game)" + mem);
                }
                _storyDiffStreak = 0;
                NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Ready }));
                // Just finished loading: take the host's pause state instead of pushing this game's own onto everyone.
                _lastPaused = _hostPaused;
#if COOP_MUT
                if (!Mut.On("pause_arrival_pushes"))   // twin: a client arriving from loading pushes its own pause on everyone
#endif
                if (_game.Paused != _hostPaused) _game.Paused = _hostPaused;
                return;
            }
            bool paused = _game.Paused;
            if (paused == _lastPaused) return;
            SendOwnPause(paused);
        }

        /// <summary>This copy's own pause change: sent to everyone (host) or to the host (client, which then waits for its echo).</summary>
        void SendOwnPause(bool paused)
        {
            _lastPaused = paused;
            _autoPauseSent = false;   // #217 step 2: the next auto-pause of this copy is told again
            var data = Protocol.Encode(new Message { Type = MsgType.Pause, Paused = paused, PlayerId = LocalId });
            if (Mode == SessionMode.Host) ToPlayers(data);
            else { NetSend(_hostConn, data); _pauseEchoes++; _pauseSentAt = _now; }
        }

        // Client: the player pressed pause (or unpause) after this copy's last SyncPause, and a Pause message is taken
        // in the next frame before SyncPause has read that press. Applying the message first would overwrite the press,
        // which is then never sent: the player's last pause is lost on every copy (seen as the echo of the player's own
        // unpause, or another player's pause change, arriving in the frame the player pauses). The press came first on
        // this copy, so it is sent first; the message then counts as one that crossed it (see _pauseEchoes), and the
        // host's order of events decides as for any crossing. Not on the frame of arrival from loading (SyncPause takes
        // the host's pause then), nor for an unpause of the mod's pause with the host's window (#251, never sent).
        bool OwnPauseUnsent()
        {
            return Mode == SessionMode.Client && _welcomed && _game.InGame && _wasInGame && !_menuPauseOwned && _game.Paused != _lastPaused;
        }

        // Client: pause changes sent to the host whose echo has not come back yet. Over a slow network the host's own
        // pause change can cross ours on the way ("host unpauses" while "client pauses"): each side would take the
        // other's, and the two games would stay split until the next press. The host's order of events decides
        // instead: it echoes every client's pause back, and until the echo of our latest one arrives, a pause state
        // the host sent before it had heard ours is out of date and is skipped (ours, and the echo, follow it).
        int _pauseEchoes;
        double _pauseSentAt;
        const double PauseEchoSeconds = 5;

        // Host: a player's pause or unpause that arrives while the host is not in its game (it is writing a save, or in
        // a loading screen) is relayed to every player and applied there, but cannot be applied on the host (#109).
        // The latest one is remembered and, in the first frame the host is back in its game, applied there and sent to
        // everyone again as the host's state, so every copy agrees. Off with the "savehold" switch (the old behaviour).
        bool _pauseWhileOut, _pauseWhileOutValue;
        int _pauseWhileOutBy;
        /// <summary>Host: pause changes by players that were applied late, after the host came back from a save or loading screen.</summary>
        public int PausesAppliedLate { get; private set; }

        void NotePauseWhileOut(int playerId, bool paused)
        {
            if (Mode != SessionMode.Host || _game.InGame || !FeatureSwitches.On(FeatureSwitches.SaveHold)) return;
            _pauseWhileOut = true; _pauseWhileOutValue = paused; _pauseWhileOutBy = playerId;
        }

        void PauseWhileOutTick()
        {
            if (!_pauseWhileOut) return;
            if (Mode != SessionMode.Host) { _pauseWhileOut = false; return; }
            if (!_game.InGame) return;
            _pauseWhileOut = false;
            bool paused = _pauseWhileOutValue;
            PausesAppliedLate++;
            _game.Log("Co-op: " + PlayerName(_pauseWhileOutBy) + (paused ? " paused" : " unpaused") + " while the host was saving or loading; "
                + (_game.Paused != paused ? "applied on the host now" : "the host's game already agrees"));
            NotePauseBy(_pauseWhileOutBy, paused);   // "Paused by Alice" on the host, if it changes the host's game
            _hostPaused = paused;
            _lastPaused = paused;   // SyncPause: not the host's own change
            if (_game.Paused != paused) _game.Paused = paused;
            ToPlayers(Protocol.Encode(new Message { Type = MsgType.Pause, Paused = paused, PlayerId = HostId }));   // a copy that heard something else meanwhile (a joiner) agrees again
        }

        void ApplyPause(bool paused)
        {
            _hostPaused = paused;
            if (!_game.InGame) return;
#if COOP_MUT
            if (Mut.On("menu_pause_others_unpause") && _menuPauseOwned && !paused) _menuPauseOwned = false;   // twin: an unpause from the others ends the menu pause
#endif
            if (_menuPauseOwned)
            {
                // #251: a pause from the others makes this copy's pause theirs (the host's window closing leaves it on);
                // an unpause from them leaves the window's pause in place until the host closes it.
                if (paused) { _menuPauseOwned = false; MenuPauseLog("Co-op: a player paused while this copy waited for the host's window; the pause is theirs now"); }
                else if (_game.Paused) { _lastPaused = true; return; }
            }
            _lastPaused = paused;
            if (_game.Paused != paused) _game.Paused = paused;
        }

        // ---------------------------------------------------------------- network events

        void Handle(NetEvent e)
        {
            switch (e.Kind)
            {
                case NetEventKind.Error:
                    _game.Log(e.Text);
                    if (Mode == SessionMode.Client && e.Final && !_welcomed)
                    {
                        // #228: a refusal read from the lobby (another mod version) is the host's refusal said earlier:
                        // trying again cannot change it, so the automatic reconnect ends and the reason stays on screen.
                        bool wasRejoining = Rejoining;
                        CancelRejoin();
                        StopFor("refused at the lobby");
                        Status = e.Text;
                        NoteProblem(e.Text);
                        Warnings.Add(Status);
                        if (wasRejoining) { LeaveNotice = "Stopped trying to reconnect: " + e.Text; _game.Log("Co-op: the automatic reconnect ends here: trying again cannot change that refusal"); }
                    }
                    else if (Mode == SessionMode.Client && PhaseRules.IsJoining(_phase.Current)) { StopFor("network error before being let in"); Status = e.Text; NoteProblem(e.Text); }
                    else if (Mode == SessionMode.Host && _net.ConnectionCount == 0 && _connToPlayer.Count == 0 && e.Text.StartsWith("Steam could not")) { StopFor("Steam error while hosting"); Status = e.Text; }
                    break;

                case NetEventKind.Info:
                    Status = e.Text;
                    break;

                case NetEventKind.Note:   // #258: a transport's line for the log
                    _game.Log(e.Text);
                    break;

                case NetEventKind.Connected:
                    if (Mode == SessionMode.Host)
                    {
                        IncomingConnections++;
                        _game.Log("Incoming connection" + (string.IsNullOrEmpty(e.Text) ? "" : " from " + e.Text) + " (connection " + e.ConnId + ")");
                        _closedConns.Remove(e.ConnId); NoteStranger(e.ConnId, e.Text);
                        if (!string.IsNullOrEmpty(e.PeerKey)) _connPeerKey[e.ConnId] = e.PeerKey; else _connPeerKey.Remove(e.ConnId);   // #49
                    }
                    if (Mode == SessionMode.Client)
                    {
                        _hostConn = e.ConnId;
                        Status = "Connected, joining...";
                        NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = _localName, GameVersion = _game.GameVersion, Mods = _game.OtherMods, Area = HelloArea(), ModVersion = _game.ModVersion ?? "", Dlcs = _game.Dlcs ?? new List<string>(), HasFingerprint = true, PlayerKey = PlayerKey ?? "", RejoinOf = Rejoining ? _rejoinOfId : 0, JoinFacts = JoinCheck.Encode(LocalOs, BothSwitchesNow(), LocalBuild) + PackFact() + CarryFact() }));
                    }
                    break;

                case NetEventKind.Disconnected:
                    if (Mode == SessionMode.Client)
                    {
                        if (_welcomed) LoseHost(false, "the connection closed");
                        else
                        {
                            StopFor("the host closed the connection before letting this player in");
                            Status = "Disconnected from host";
                            NoteProblem("The host closed the connection before you were let in (it may be running another mod version, or hosting stopped).");
                        }
                    }
                    else { _strangers.Remove(e.ConnId); AskerLeft(e.ConnId); DropPlayer(e.ConnId, "the connection closed", true); _connPeerKey.Remove(e.ConnId); }
                    break;

                case NetEventKind.Data:
                    if (Mode == SessionMode.Host && _asking.ContainsKey(e.ConnId)) break;   // #49: waiting for the host's answer: nothing it sends is read
                    if (Mode == SessionMode.Host && !_connToPlayer.ContainsKey(e.ConnId) && !StrangerMaySend(e)) break;   // #48: not decoded
                    if (Mode == SessionMode.Host) _heardFrom[e.ConnId] = _now;
                    else _lastHeardHost = _now;
                    Framecost.Received(e.Data);   // thread "framecost": bytes per message type
                    bool snapMsg = Mode == SessionMode.Client && e.Data.Length > 0 && (e.Data[0] == (byte)MsgType.Snapshot || e.Data[0] == (byte)MsgType.SnapDelta);
                    long decodeAt = snapMsg ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                    var m = e.Data.Length > 0 && e.Data[0] == (byte)MsgType.SaveChunk ? Protocol.DecodeSaveChunkView(e.Data) : Protocol.Decode(e.Data);   // malformed bytes still end the connection (the catch in Update); a save piece is not copied
                    if (snapMsg) SnapshotDecodeTicks += System.Diagnostics.Stopwatch.GetTimestamp() - decodeAt;   // #26: the joined copy's cost per snapshot
                    _handledType = (byte)m.Type; _handledTopic = m.Type == MsgType.Game || m.Type == MsgType.Bot ? m.Text : null;   // #435
                    if ((m.Type == MsgType.Snapshot || m.Type == MsgType.SnapDelta) && Mode == SessionMode.Client) NoteSnapshotReceived(e.Data.Length, m);   // crowd-report (a delta's unit count is set once it is rebuilt)
                    if (m.Type == MsgType.Hello) { if (Mode == SessionMode.Host) HostReceive(e.ConnId, m); else ClientReceive(m); break; }
                    try
                    {
                        if (Mode == SessionMode.Host) HostReceive(e.ConnId, m);
                        else ClientReceive(m);
                    }
                    catch (Exception ex) { NoteHandlerFailure(e.ConnId, m, ex); }
                    break;
            }
        }

        // ---------------------------------------------------------------- a well-formed message the game failed on (#47)
        //
        // A message that decoded fine but that this copy failed to carry out (an order that throws inside the game's
        // command code, a loot take, a pause) used to end the sender's connection like malformed bytes. Now it is
        // logged (rate-limited per message type, the full stack the first time), counted, and on the host an order is
        // refused back to its sender so their copy stops it too. Only a connection that keeps failing
        // (HandlerFailureLimit in HandlerFailureWindowSeconds) is still closed.

        readonly FailLog _badEventLog = new FailLog(10);

        public const int HandlerFailureLimit = 50;
        public const double HandlerFailureWindowSeconds = 60;
        public const double HandlerFailureLogSeconds = 10;
        /// <summary>Messages that decoded but could not be carried out here, since the session started.</summary>
        public int HandlerFailures { get; private set; }
        readonly Dictionary<int, List<double>> _handlerFailureTimes = new Dictionary<int, List<double>>();
        // Audit R8: keyed by message type and, for a game message, its topic, so a second failing topic is named and
        // gets its own stack.
        readonly Dictionary<string, double> _handlerFailureLoggedAt = new Dictionary<string, double>();
        readonly Dictionary<string, int> _handlerFailureQuiet = new Dictionary<string, int>();
        readonly HashSet<string> _handlerFailureStackShown = new HashSet<string>();

        static string HandlerFailureKey(Message m) { return m.Type == MsgType.Game ? "Game '" + (m.Text ?? "") + "'" : m.Type.ToString(); }

        /// <summary>Audit R8/R3: true when a failure under key may be logged now (once per HandlerFailureLogSeconds);
        /// stack says whether it is the first for that key (log the whole stack), quiet how many were not logged since.</summary>
        bool HandlerFailureDue(string key, out bool stack, out int quiet)
        {
            double at; stack = false; quiet = 0;
            if (_handlerFailureLoggedAt.TryGetValue(key, out at) && _now - at < HandlerFailureLogSeconds)
            {
                int q; _handlerFailureQuiet.TryGetValue(key, out q); _handlerFailureQuiet[key] = q + 1;
                return false;
            }
            _handlerFailureLoggedAt[key] = _now;
            _handlerFailureQuiet.TryGetValue(key, out quiet); _handlerFailureQuiet[key] = 0;
            stack = _handlerFailureStackShown.Add(key);
            return true;
        }

        /// <summary>A game message's handler threw: the whole stack the first time per topic, then one short line at most
        /// every HandlerFailureLogSeconds per topic with the count left out (it used to log the whole stack every time).</summary>
        void LogGameHandlerFailure(string topic, string from, Exception ex)
        {
            bool stack; int quiet;
            if (!HandlerFailureDue("Game '" + (topic ?? "") + "'", out stack, out quiet)) return;
            _game.Log("Game message '" + topic + "'" + (from != null ? " from " + from : "") + " failed: " + (stack ? ex.ToString() : ex.GetType().Name + ": " + ex.Message)
                + (quiet > 0 ? " (" + quiet + " more not logged)" : ""));
        }

        void NoteHandlerFailure(int conn, Message m, Exception ex)
        {
            HandlerFailures++;
            PlayerInfo player = null;
            bool host = Mode == SessionMode.Host;
            if (host) _connToPlayer.TryGetValue(conn, out player);
            string from = host ? (player != null ? player.Name : "connection " + conn) : "the host";
            bool first; int quiet;
            if (HandlerFailureDue(HandlerFailureKey(m), out first, out quiet))
                _game.Log("Co-op: could not carry out " + HandlerFailureKey(m) + " from " + from + ": " + (first ? ex.ToString() : ex.GetType().Name + ": " + ex.Message)
                    + " (the connection stays open; " + HandlerFailures + " such failure(s) so far)");
            if (!host || _net == null) return;
            if (player != null && m.Type == MsgType.Command && m.Command != null)
                Refuse(player.Id, "the host could not carry out that order", new Dictionary<string, string> { { "unit", m.Command.UnitId ?? "" }, { "kind", m.Command.Kind.ToString() }, { "target", m.Command.TargetUnitId ?? "" } });
            List<double> times;
            if (!_handlerFailureTimes.TryGetValue(conn, out times)) _handlerFailureTimes[conn] = times = new List<double>();
            times.RemoveAll(t => _now - t >= HandlerFailureWindowSeconds);
            times.Add(_now);
            if (times.Count > HandlerFailureLimit)
            {
                _game.Log("Co-op: closing the connection of " + from + ": " + times.Count + " of their messages could not be carried out in " + (int)HandlerFailureWindowSeconds + " s");
                _handlerFailureTimes.Remove(conn);
                _net.Disconnect(conn);
            }
        }

        void HostReceive(int conn, Message m)
        {
            PlayerInfo player;
            bool known = _connToPlayer.TryGetValue(conn, out player);

            if (m.Type == MsgType.Hello)
            {
                if (known) return;
                if (m.ProtocolVersion != Protocol.Version)
                {
                    // Issue #121: an old client cannot be changed, so the words it shows come from here; and the host
                    // is told too (before, nobody arrived and nothing said why).
                    string protoRefusal = Protocol.ProtocolRefusalText((_game.ModVersion ?? "").Trim(), Protocol.Version, "", m.ProtocolVersion);
                    NetSend(conn, Protocol.Encode(new Message { Type = MsgType.Reject, Text = protoRefusal }));
                    string protoLine = "Refused a player: " + protoRefusal.Replace("your copy", "their copy");
                    if (Warnings.Count < 20 && !Warnings.Contains(protoLine)) Warnings.Add(protoLine);   // once, however often that copy retries
                    RefusalLog("refused connection " + conn + ": " + protoRefusal.Replace("your copy", "their copy"));
                    return;
                }
                List<string> mustChange = JoinChanges(m);   // #471: everything player 2 must change, listed in one go
                string refusal = GameVersionRefusal(Clean(m.Text), m.GameVersion);
                if (refusal != null)
                {
                    NetSend(conn, Protocol.Encode(new Message { Type = MsgType.Reject, Text = RefusalWithChanges(refusal, mustChange) }));
                    if (Warnings.Count < 20) Warnings.Add("Refused " + Clean(m.Text) + ": " + refusal);
                    TellJoinChanges(Clean(m.Text), m, mustChange);
                    _game.Log("Co-op: refused " + Clean(m.Text) + ": " + refusal);
                    return;
                }
                string modRefusal = ModVersionRefusal(m);
                if (modRefusal != null)
                {
                    NetSend(conn, Protocol.Encode(new Message { Type = MsgType.Reject, Text = RefusalWithChanges(modRefusal, mustChange) }));
                    if (Warnings.Count < 20) Warnings.Add("Refused " + Clean(m.Text) + ": " + modRefusal);
                    TellJoinChanges(Clean(m.Text), m, mustChange);
                    RefusalLog("refused " + Clean(m.Text) + " (connection " + conn + "): " + modRefusal);
                    return;
                }
                string buildRefusal = BuildRefusal(m);
                if (buildRefusal != null)
                {
                    NetSend(conn, Protocol.Encode(new Message { Type = MsgType.Reject, Text = RefusalWithChanges(buildRefusal, mustChange) }));
                    if (Warnings.Count < 20) Warnings.Add("Refused " + Clean(m.Text) + ": " + buildRefusal);
                    TellJoinChanges(Clean(m.Text), m, mustChange);
                    RefusalLog("refused " + Clean(m.Text) + " (connection " + conn + "): " + buildRefusal);
                    return;
                }
                string identity = IdentityOf(conn, m);
                if (MustAskHost(identity)) { AskHost(conn, m, identity); return; }   // #49: a public lobby: the host decides first
                bool keptLiveCopy = DropStaleCopyOf(identity, conn, m.RejoinOf);
                // Fuzz soak, 3-4 players: a player whose link was cut as they left (the goodbye lost) and who pressed
                // Rejoin within StaleCopySeconds found their own old connection still counted, and was refused as full
                // for good. When the only way in is a seat this same person holds, the older connection gives it up.
                // The same for a seat held twice by someone else (an old connection of theirs not yet seen as gone): a
                // newcomer is not refused for good while one person counts twice.
                if (MaxPlayers > 0 && _connToPlayer.Count >= MaxPlayers && ReplaceOwnCopyWhenFull(identity, conn)) keptLiveCopy = false;
                else if (MaxPlayers > 0 && _connToPlayer.Count >= MaxPlayers) ReplaceDoubleCopyWhenFull(conn);
                if (MaxPlayers > 0 && _connToPlayer.Count >= MaxPlayers)
                {
                    string full = "The session is full (" + MaxPlayers + " players besides the host; co-op is made for " + (MaxPlayers + 1) + " in all): press Join again once someone has left";
                    NetSend(conn, Protocol.Encode(new Message { Type = MsgType.Reject, Text = full }));
                    RefusalLog("refused " + Clean(m.Text) + " (connection " + conn + "): " + full);
                    // Weak-spot sweep (playtester UX 7): the other refusals reach the host's window; this one was a log line only.
                    Notices.Add("join", Clean(m.Text) + " tried to join, but the session is full (" + (MaxPlayers + 1) + " players in all)", _now);
                    return;
                }
                _strangers.Remove(conn);
                player = new PlayerInfo { Id = SeatFor(identity, m.RejoinOf), Name = Clean(m.Text) };
                // Two players with the same name make the party list unreadable ("este=Player, Linzi=Player").
                for (int n = 2; Players.Any(p => p.Name == player.Name); n++) player.Name = Clean(m.Text) + " " + n;
                _connToPlayer[conn] = player;
                Players.Add(player);
                Arrivals++;
                _playerKeys[player.Id] = identity;
                PackNoteHello(player.Id, m);   // savepack: can this copy unpack?
                try { _copyFacts[player.Id] = JoinerFacts(m); } catch (Exception) { }   // weak-spot sweep item 13: the report's README
                CarryNoteHello(player, m);   // savecarry: host saves this copy kept from before
                if (m.RejoinOf > 0 && m.RejoinOf != player.Id) _rejoinedFrom[player.Id] = m.RejoinOf;   // a drop wait kept by id (DropWaitKey)
                NoteSharedIdentity(player, identity);   // #390
                _letInIdentities.Add(identity);   // #49: comes back without asking again this session
                if (!string.IsNullOrEmpty(m.Area)) _playerArea[player.Id] = m.Area; else _playerArea.Remove(player.Id);   // #36
                _heardFrom[conn] = _now;
                if (keptLiveCopy) _helloAt[player.Id] = _now;   // #107: may yet turn out to be that copy reconnecting
                GiveBackCharacters(player, identity);
                StandinRejoined(player);   // risk B4
                string differences = Compare(player.Name, m);
                string toChange = TellJoinChanges(player.Name, m, mustChange);   // #471
                if (toChange != "") differences = (differences == "" ? "" : differences + " ") + toChange;
                NetSend(conn, Protocol.Encode(new Message { Type = MsgType.Welcome, PlayerId = player.Id, Text = differences }));
                TellMixedVersions(conn, player, m);   // issue #50: another mod version let in on purpose
                SendBothSwitches(conn);   // #394
                SendDecideEpoch(conn, DecideHost.EpochMessage(""), true);   // #433
                NetSend(conn, Protocol.Encode(new Message { Type = MsgType.Pause, Paused = _lastPaused, PlayerId = HostId }));
                if (_localAct != "") _aliveTimer = AliveSeconds;   // drophold: the host's open window ("act") goes out on the next frame, not up to 2 s later (#251's pause)
                _lobbyDirty = true;
                _hostInventory = null;   // resend belongings to the newcomer
                _sentFlags = null;
                _sentEquip.Clear();
                // #162: while the host writes a save its game is briefly "not in a game", but it is still in the area it
                // was in (#42); a player who rejoins from that area in that moment needs no save either.
                bool hostSaving = !_game.InGame && _game.SaveInProgress;
                if (!string.IsNullOrEmpty(m.Area) && (_game.InGame ? m.Area == _game.AreaId : hostSaving && m.Area == _lastInGameArea))
                {
                    // Already in the same place (a rejoin, or both loaded the same save): no save, no loading screen.
                    // The state check that follows makes the newcomer ask for one if its story differs after all.
                    _digestUrgent = true;
                    _game.Log(player.Name + " joined, already in this area" + (hostSaving ? " (the host is writing a save)" : "") + ": comparing state instead of sending a save");
                }
                else if (TrySendReadySave(player.Name, player.Id, "joined from " + (string.IsNullOrEmpty(m.Area) ? "the main menu" : "another area")))
                {
                    // #22: the save kept ready is current (same area, story and dead as now): no fresh save, no hitch
                    // on the host, and only the newcomer loads it (#37).
                    _game.Log(player.Name + " joined");
                }
                else
                {
                    RequestHandoff(player.Name + " joined", player.Id);
                    _newcomerWaiting = true;
                    _joining.Add(player.Id);
                    _game.Log(player.Name + " joined");
                }
                return;
            }

            if (!known) return; // must say Hello first

            switch (m.Type)
            {
                case MsgType.Command:
                    if (m.Command != null && !m.Command.HostDecided && OwnerOf(m.Command.UnitId) != player.Id) NoteSummonerFromGame(m.Command.UnitId);   // #445: a summon not noted yet
#if COOP_MUT
                    if (!(Mut.On("host_order_owner") && m.Command != null && !m.Command.HostDecided))   // twin: the owner is not checked
#endif
#if COOP_MUT
                    if (!(Mut.On("host_order_hostdecided") && m.Command != null && OwnerOf(m.Command.UnitId) == player.Id))   // twin: a client may send a host-decided order
#endif
                    if (m.Command == null || m.Command.HostDecided || AuthorityOf(m.Command.UnitId) != player.Id)
                    {
                        _game.Log("Ignored order from " + player.Name + " for a character they do not control");
                        if (m.Command != null) RefuseNotYours(player.Id, m.Command);
                        return;
                    }
                    if (OrderFromOtherArea(player)) return;   // #36: neither run nor relayed
                    if (HoldWhileSaving(conn, player, m)) return;   // #23: replayed (and relayed) once the save is written
#if COOP_MUT
                    if (Mut.On("host_order_echo")) { if (_game.InGame) _game.Execute(m.Command); ToPlayers(Protocol.Encode(m)); break; }   // twin: the sender gets its own order back
#endif
                    if (!_game.InGame)
                    {
                        // #344: the host is in a loading screen (an area change or a load), not saving: the order cannot be
                        // run here, so it is not relayed either (every copy that runs an order has had it run on the host
                        // first) and the player is told. Holding does not fit: after the loading screen the host is in
                        // another area or another world, where held orders are refused anyway (see HeldWhileSavingTick).
                        OrdersWhileHostLoading++;
                        RefuseHeld(player.Id, m, LoadingRefusal);
                        return;
                    }
                    _game.Execute(m.Command);
                    ToPlayers(Protocol.Encode(m), conn);
                    break;

                case MsgType.Pause:
                    // A player's own pause: from now on it is theirs, and the end of a loading pause leaves it alone.
                    if (m.Paused && _loadPauseOwned) { _loadPauseOwned = false; LoadPauseSay("Co-op: " + player.Name + " paused during the loading pause; the game stays paused until someone unpauses it"); }
                    if (m.Paused && _dropPauseOwned) { _dropPauseOwned = false; _dropOverruled = true; LoadPauseSay("Co-op: " + player.Name + " paused while waiting for " + Rejoinhold.Names(DropPauseWaitingFor) + "; the game stays paused until someone unpauses it"); }   // review L 668
                    NotePauseBy(player.Id, m.Paused);   // thread "whopaused" (#35): before ApplyPause, which changes the game
#if COOP_MUT
                    if (!Mut.On("pause_while_out_lost"))   // twin: a pause while the host saves is never applied on the host (#109)
#endif
                    NotePauseWhileOut(player.Id, m.Paused);   // #109: applied on the host once it is back in the game
                    ApplyPause(m.Paused);
                    m.PlayerId = player.Id;
                    ToPlayers(Protocol.Encode(m));   // the sender too: its echo tells it the host's order of events (see _pauseEchoes)
                    break;

                case MsgType.LootTake:
                    // A client picked something up. The host takes the same things out of its own copy of
                    // the loot, so nothing is created from thin air; the next inventory message confirms it.
                    if (SyncBelongings && m.Inventory != null && HoldWhileSaving(conn, player, m)) break;   // #23
                    if (SyncBelongings && m.Inventory != null && !_game.InGame) { RefuseHeld(player.Id, m, LoadingRefusal); break; }   // #344: not taken on the host; the player is told
                    if (!SyncBelongings || !_game.InGame || m.Inventory == null) break;
                    int missing = 0; long goldMissing = 0;
                    foreach (var kv in m.Inventory.Items)
                        if (kv.Value > 0 && kv.Value <= 10000)
                        {
                            int found = _game.TakeLoot(player.Id, kv.Key, kv.Value);
                            if (found < kv.Value) missing += kv.Value - found;
                            _game.Log("Loot from " + player.Name + ": " + kv.Value + " x " + kv.Key + " -> found " + found + " in the host's loot");
                        }
                    if (m.Inventory.Gold > 0 && m.Inventory.Gold <= MaxGoldPerReport)
                    {
                        long found = _game.TakeGold(player.Id, m.Inventory.Gold);
                        if (found < m.Inventory.Gold) goldMissing = m.Inventory.Gold - found;
                        _game.Log("Gold from " + player.Name + ": " + m.Inventory.Gold + " -> found " + found);
                    }
                    // n-edge A7: two players took the same thing; the one whose pick-up came second hears why it leaves their
                    // inventory with the next totals, instead of seeing it vanish without a word.
                    if (missing > 0 || goldMissing > 0)
                        Refuse(player.Id, "pick-up not done: " + (missing > 0 ? missing + " item(s)" : "") + (missing > 0 && goldMissing > 0 ? " and " : "") + (goldMissing > 0 ? goldMissing + " gold" : "")
                            + " already gone on the host (another player may have taken " + (missing + (goldMissing > 0 ? 1 : 0) == 1 ? "it" : "them") + " first); this goes back with the next inventory update");
                    _hostInventory = null;   // send fresh totals on the next tick
                    break;

                case MsgType.Bye:
                    DropPlayer(conn, "said goodbye" + (string.IsNullOrEmpty(m.Text) ? "" : ": " + m.Text));
                    _net.Disconnect(conn);
                    break;

                case MsgType.Game:
                    if (m.Text == RepairAskTopic) { AnswerRepair(conn, player, m.Values); break; }
                    if (m.Text == RepairDataTopic) break;
                    if (m.Text.StartsWith(RecoverPrefix, StringComparison.Ordinal)) { OnRecoverMessage(m.Text, m.Values, player.Id, conn); break; }
                    if (m.Text == SaveFailedTopic) { TurnAnswered(player, null); NoteSaveFailed(player, m.Values); break; }
                    if (m.Text == SaveGotTopic) { NoteSaveGot(player, m.Values); break; }   // #332
                    if (m.Text == Hostturns.KeptTopic) { string kept; TurnAnswered(player, m.Values != null && m.Values.TryGetValue("file", out kept) ? kept ?? "" : ""); break; }   // #396
                    if (m.Text == PartsHaveTopic) { NotePartsHave(player, m.Values); break; }   // #25 step 2
                    if (m.Text == PartsMissTopic) { NotePartsMiss(player, m.Values); break; }   // #25 step 2
                    if (m.Text == SwitchesTopic) { OnBothSwitches(player.Id, player.Name, m.Values); break; }   // #394
                    if (m.Text == MarkTopic) { OnMarkMessage(m.Values, player.Id, conn); break; }   // #260
                    if (m.Text == ClockTopic) { OnClockMessage(m.Values, player.Id, conn); break; }
                    if (m.Text == AutoPauseTopic) { RelayAutoPause(conn, player.Id, AutoPauseNotes.Who(m.Values)); break; }
                    if (m.Text == Standin.Topic) { OnStandinAsk(player.Id, DialogSpeaker.Id(m.Values, "to")); break; }   // thread "standin"
                    if (m.Text == HoldTopic) { RelayHold(conn, player.Id, HoldSlow.Held(m.Values)); break; }   // #380: the sender's id, not the one it wrote   // #217 step 2: the sender's id, not the one it wrote
                    if (m.Text == SnapAckTopic) { int seq; string v; if (m.Values.TryGetValue("s", out v) && int.TryParse(v, out seq)) SnapHost.Ack(conn, seq, _now); break; }   // #26
                    if (m.Text == SnapKeyTopic) { SnapHost.AskedKey(conn); break; }   // #26
                    if (m.Text == AliveTopic) { NotePlayerArea(player.Id, m.Values); string here; bool wasLoading; _connLoading.TryGetValue(conn, out wasLoading); _connLoading[conn] = m.Values.TryGetValue("ingame", out here) && here == "0"; if (!_connLoading[conn]) _connWasInGame.Add(conn); if (wasLoading && !_connLoading[conn]) SnapHost.ForceKey(conn); NoteAlive(PeerOf(conn), m.Values, player.Id); NoteReportedPhase(player.Id, m.Values, "ph"); NotePlayerActivity(player, m.Values); break; }
                    if (m.Text == Records.AckTopic) { _recHost.Ack(player.Id, Records.Int(m.Values, Records.SeqField, -1)); break; }   // step S4
                    if (m.Text == Records.KeyTopic) { _recHost.ForceKey(player.Id); break; }
                    if (VerbGate(player, m.Text, m.Values)) break;   // step S3: a request about a character the asker does not control
                    if (HeldGameTopics.ContainsKey(m.Text) && HoldWhileSaving(conn, player, m)) break;   // #106: a request, replayed once the save is written
                    string handlerFailed = null;
                    try { _game.OnGameMessage(m.Text, m.Values, player.Id); } catch (Exception ex) { handlerFailed = HandlerFailedWhy; LogGameHandlerFailure(m.Text, player.Name, ex); }
                    AckRequest(player.Id, m.Values, handlerFailed);   // #430 step 4; audit R1: a handler that threw is answered as refused, not done
                    break;

                case MsgType.Ready:
                    if (_awaitingReady.Remove(player.Id)) { _game.Log(player.Name + " is back in the game after loading" + ReadyTiming(player.Id)); LoadedArrivals++; }
                    break;

                case MsgType.Bot:
                    if (BotMessage != null) BotMessage(player.Id, m.Text);
                    break;

                case MsgType.Resync:
                {
                    // A client thinks it has drifted too far: send everyone a fresh save, but not too often.
                    double last;
#if COOP_MUT
                    if (!Mut.On("save_resync_no_cooldown"))   // twin: every resync ask makes a save
#endif
                    if (_lastResync.TryGetValue(player.Id, out last) && _now - last < ResyncCooldownSeconds) break;
                    _game.Log(player.Name + " asked for a fresh save");
                    _lastResync[player.Id] = _now;
                    StoryResyncs++;
                    // #284: a save asked for because of something that is not story (a unit only one copy has) must
                    // be made now: the one kept ready is reused while the story is unchanged and predates that unit.
#if COOP_MUT
                    if (Mut.On("save_fresh_uses_ready") && TrySendReadySave(player.Name, player.Id, "asked for a save")) break;   // twin: a fresh save is answered with the ready one (#284)
#endif
                    bool readyAgain = m.Text != FreshSaveAsk && _readyPath != null && FeatureSwitches.On(FeatureSwitches.ReadyOnce) && ReadyBook.AlreadySent(player.Id, ReadyIdentity());
#if COOP_MUT
                    if (Mut.On("ready_sent_again")) readyAgain = false;   // twin: the same kept save goes to the same player again
#endif
                    if (readyAgain) _game.Log("Co-op: " + player.Name + " asked again after loading the save kept ready (made " + Math.Round((_now - _readyAt) / 60, 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + " min ago): it did not bring them in step, so a fresh save is made");
                    else if (m.Text != FreshSaveAsk && TrySendReadySave(player.Name, player.Id, "asked for a save")) break;
                    if (m.Text == FreshSaveAsk) _game.Log("Co-op: " + player.Name + " asked for a freshly made save (not the one kept ready)");
                    RequestHandoff(player.Name + " asked to resync", player.Id);
                    if (m.Urgent) { _newcomerWaiting = true; _needSave.Add(player.Id); }   // cannot play on: an existing save of this session beats waiting for a fight to end
                    break;
                }

                case MsgType.Equip:
                    if (!SyncBelongings || AuthorityOf(m.UnitId) != player.Id) { _game.Log("Ignored equipment for " + m.UnitId + " from " + player.Name); break; }
                    _game.Log("Equipment from " + player.Name + " for " + m.UnitId + ": " + m.Slots.Count(x => x != "") + " items worn");
                    m.Slots = WearerRefuse(player, m.UnitId, m.Slots);   // #382: an item the host already gives to another character
                    _wantedEquip[m.UnitId] = m.Slots;
                    _wearerAcceptedAt[m.UnitId] = _now;
                    ToPlayers(Protocol.Encode(m), conn);
                    break;
            }
        }

        void ClientReceive(Message m)
        {
            switch (m.Type)
            {
                case MsgType.Welcome:
                    LocalId = m.PlayerId;
                    _welcomed = true; WelcomeCount++;
                    _standinSentTo = -1;   // thread "standin": named again once the lobby lists that player
                    SnapClient.Clear();   // #26: a new session's numbers
                    MixedVersions = false; HostModVersion = "";   // the host says so after each Welcome (issue #50)
                    Warnings.Clear();
                    if (!string.IsNullOrEmpty(m.Text)) Warnings.Add(m.Text);
                    _lastPaused = _game.Paused;
                    _lastHeardHost = _now;
                    _lastSnapshotHostTime = double.MinValue; _clock.Reset();
                    if (Rejoining)
                    {
                        Rejoining = false;
                        _rejoinOfId = 0;
                        // #107: no promise here; the host decides, and the party list that follows shows it.
                        LeaveNotice = "Back in the session (reconnected after " + RejoinAttempts + " attempt" + (RejoinAttempts == 1 ? "" : "s") + "). The host gives your characters back if it still holds them; the party list shows who controls whom.";
                        if (_holdActive) { LeaveNotice = Rejoinhold.ResumedNotice(_now - _holdStart, RejoinAttempts); HoldEnd(true, null); }   // switch "rejoinhold": the host's Pause that follows replaces the hold's own
                        _game.Log("Co-op: " + LeaveNotice);
                    }
                    Status = "Joined";
                    _game.Log("Joined as player " + LocalId + (string.IsNullOrEmpty(m.Text) ? "" : " - " + m.Text));
                    SendClockAsk();   // #260: both logs get the difference between the two UTC clocks
                    SendBothSwitches(_hostConn);   // #394
                    break;

                case MsgType.Reject:
#if COOP_MUT
                    if (Mut.On("reject_keeps_rejoining")) { StopFor("the host refused this player"); Status = "Host refused: " + m.Text; Warnings.Add(Status); break; }   // twin: the automatic reconnect is not ended
#endif
                    _game.Log("Co-op: the host refused this player: " + m.Text);
                    CancelRejoin();
                    StopFor("the host refused this player");
                    Status = "Host refused: " + m.Text;
                    NoteProblem("The host refused: " + m.Text);
                    Warnings.Add(Status);
                    break;

                case MsgType.Bye:
                    LoseHost(true, m.Text);
                    break;

                case MsgType.Lobby:
                    HostArea = m.Area;
                    Players = m.Players;
                    foreach (PlayerInfo p in m.Players) LogScrub.Learn(p.Name);   // #79: before the party line below names them
                    // An empty party means the host is not in a game (saving, loading, menu): ownership has not changed,
                    // so keep it. Clearing it made a player's own characters count as the host's for every save (#42).
                    if (m.Party.Count > 0) { Party = m.Party; _entities.ClearOwners(); }
                    foreach (var s in m.Party) _entities.SetOwner(s.UnitId, s.OwnerId);
                    if (_standinWanted >= 0 && StandinFound() && _standinWanted != _standinSentTo) { _standinSentTo = _standinWanted; SendGame(Standin.Topic, Standin.Ask(_standinWanted)); }   // thread "standin"; again when the stand-in is back on a new id (risk B4)
                    _game.Log("Party: " + string.Join(", ", m.Party.Select(s => s.Name + "=" + PlayerName(s.OwnerId)).ToArray()));
                    break;

                case MsgType.Command:
                    if (_welcomed && m.Command != null && ClientHoldsNow(m)) break;   // #381: this copy is writing its own save
                    if (_welcomed && _game.InGame && m.Command != null && !AreaMismatch) _game.Execute(m.Command);   // #36: not in another area
                    break;

                case MsgType.Pause:
                    if (!_welcomed) break;
#if COOP_MUT
                    if (!Mut.On("pause_unsent_overwritten"))   // twin: a pause pressed just before a Pause message arrives is overwritten and never sent
#endif
                    if (OwnPauseUnsent()) SendOwnPause(_game.Paused);   // the player's press since the last frame goes first (see OwnPauseUnsent)
#if COOP_MUT
                    if (Mut.On("pause_echo_ignored")) _pauseEchoes = 0;   // twin: a crossing pause from the host is applied (#35 order of events)
#endif
                    if (_pauseEchoes > 0 && _now - _pauseSentAt > LagAllowance(PauseEchoSeconds, 2, 10)) _pauseEchoes = 0;   // a host that does not echo
                    if (_pauseEchoes > 0)
                    {
                        if (m.PlayerId == LocalId) _pauseEchoes--;
                        if (_pauseEchoes > 0 || m.PlayerId != LocalId)
                        {
                            if (m.PlayerId != LocalId) PauseNote("Co-op: a pause change from " + (m.PlayerId == HostId ? "the host" : PlayerName(m.PlayerId)) + " crossed this player's own on the way; following the host's order of events");   // n-edge A10: name who it came from
                            break;
                        }
                    }
                    if (m.PlayerId != LocalId) NotePauseBy(m.PlayerId, m.Paused);   // thread "whopaused" (#35)
                    ApplyPause(m.Paused);
                    break;

                case MsgType.Snapshot:
                    if (m.Seq > 0 && SnapClient.OnKey(m)) SnapAck(m.Seq);   // #26: a numbered snapshot is a base for deltas
                    if (!SnapshotInOrder(m)) break;
                    _latestSnapshot = m;   // applied once per frame, newest only
                    NoteHostClock(m);
                    break;

                case MsgType.SnapDelta:
                {
                    // #26: rebuild the whole list from the acknowledged base, then on as a whole snapshot
                    bool askKey;
                    long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                    SnapFrame f = SnapClient.OnDelta(m, out askKey);
                    SnapshotDecodeTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
                    if (f == null)
                    {
                        if (askKey && _welcomed && _now - _snapKeyAskedAt >= 1) { _snapKeyAskedAt = _now; NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Game, Text = SnapKeyTopic })); }
                        break;
                    }
                    SnapAck(f.Seq);
                    Message whole = Snapdelta.AsSnapshot(f);
                    NoteSnapshotMade(LastSnapshotBytes, f.Units.Count);
                    if (!SnapshotInOrder(whole)) break;
                    _latestSnapshot = whole;
                    NoteHostClock(whole);
                    break;
                }

                case MsgType.Inventory:
                    if (_welcomed && m.Inventory != null)
                    {
                        if (_hostInventory == null) _game.Log("First inventory from host: " + m.Inventory.Items.Count + " kinds of item, " + m.Inventory.Gold + " gold");
                        _hostInventory = m.Inventory;
                        _hostInventorySeq++;
                    }
                    break;

                case MsgType.Equip:
                    if (_welcomed && OwnerOf(m.UnitId) != LocalId) _wantedEquip[m.UnitId] = m.Slots;
                    break;

                case MsgType.Digest:
                    if (!_welcomed || !_game.InGame || AreaMismatch) break;
                    // The host sends its story flags just before this summary, and they are copied on the next tick.
                    // Copy them now, or an urgent summary finds "story.flags" different and asks for a needless save.
                    try { SyncFlags(); } catch (Exception ex) { _game.Log("Story flag sync failed: " + ex); }
                    // In a conversation this copy is a few lines behind the host by design; judge the state afterwards.
#if COOP_MUT
                    if (Mut.On("digest_while_story_busy") && !ReceivingSave && _heldDigest == null) { CompareDigest(m.Values, m.Urgent, m); break; }   // twin: judged in a conversation
#endif
                    if (_game.StoryBusy) { _heldDigest = m; _heldQuiet = 0; }
                    // While the host's save is still arriving, its summary already describes the state after that save
                    // (the save travels in the bulk lane and is overtaken by small messages): judge after loading.
                    else if (ReceivingSave) { _heldDigest = m; _heldQuiet = 0; }
                    else if (_heldDigest == null) CompareDigest(m.Values, m.Urgent, m);
                    else _heldDigest = m;
                    break;

                case MsgType.Flags:
                    _hostFlags = m.Values;   // applied on the next tick, and again after every load
                    break;

                case MsgType.Game:
                    if (m.Text == RepairDataTopic) { if (_welcomed) OnRepairData(m.Values); break; }
                    if (m.Text == RepairAskTopic) break;
                    if (m.Text.StartsWith(RecoverPrefix, StringComparison.Ordinal)) { if (_welcomed) OnRecoverMessage(m.Text, m.Values, HostId, _hostConn); break; }
                    if (m.Text == AliveTopic) { string here; _hostLoading = m.Values.TryGetValue("ingame", out here) && here == "0"; if (!_hostLoading) _hostAwaySince = -1; else if (_hostAwaySince < 0) _hostAwaySince = _now; NoteEcho(m.Values); NoteAlive(_hostPeer, m.Values, HostId); NoteHostActivity(m.Values); break; }
                    // soak 2026-12-08: a refusal is noted when it arrives, also while this copy saves (the hold may be dropped by a
                    // load, and the player must still be told); handed on after the save it goes to the game layer, not noted again
                    if (m.Text == RefusedTopic) { if (!_welcomed || (!_clientReplaying && !NoteRefusal(m.Values))) break; }
                    if (m.Text == WearerTopic) { if (_welcomed) OnWearerRefused(m.Values); break; }   // #382
                    if (m.Text == LoadPauseTopic) { OnLoadPauseNote(m.Values); break; }
                    if (m.Text == AutoPauseTopic) { if (_welcomed) OnAutoPauseNote(AutoPauseNotes.By(m.Values), AutoPauseNotes.Who(m.Values)); break; }   // #217 step 2
                    if (m.Text == HoldTopic) { if (_welcomed) NoteHold(HoldSlow.By(m.Values), HoldSlow.Held(m.Values)); break; }   // #380
                    if (m.Text == TravelTopic) { OnTravelNote(m.Values); break; }   // #187
                    if (m.Text == MixedVersionsTopic) { OnMixedVersions(m.Values); break; }
                    if (m.Text == JoinAskTopic) { OnJoinAsked(m.Values); break; }   // #49
                    if (m.Text == Hostturns.EndTopic) { if (_welcomed) OnTurnEnd(m.Values); break; }   // #396
                    if (m.Text == SaveNotSentTopic) { OnSaveNotSent(m.Values); break; }   // #398
                    if (m.Text == SwitchesTopic) { if (_welcomed) OnBothSwitches(HostId, "the host", m.Values); break; }   // #394
                    if (m.Text == EntityTableTopic) { if (_welcomed) OnEntityTable(m.Values); break; }   // step S2
                    if (m.Text == Standin.NoteTopic) { string said; if (_welcomed && m.Values.TryGetValue("text", out said)) { StandinNotice = said ?? ""; _game.Log("Co-op: " + StandinNotice); } break; }   // thread "standin"
                    if (m.Text == Records.DeltaTopic) { if (_welcomed) OnRecords(m.Values); break; }   // step S4
                    if (m.Text == MarkTopic) { if (_welcomed) OnMarkMessage(m.Values, HostId, _hostConn); break; }   // #260
                    if (m.Text == ClockTopic) { if (_welcomed) OnClockMessage(m.Values, HostId, _hostConn); break; }
                    if (m.Text == Decisions.Topic || m.Text == Decisions.EpochTopic) { if (_welcomed) OnDecideMessage(m); break; }   // #433: game-free data, taken in also while this copy saves
                    if (_welcomed && ClientHoldsNow(m)) break;   // #381, #373: this copy is writing its own save
                    if (_welcomed) { try { _game.OnGameMessage(m.Text, m.Values, HostId); } catch (Exception ex) { LogGameHandlerFailure(m.Text, null, ex); } }
                    break;

                case MsgType.Bot:
                    if (BotMessage != null) BotMessage(HostId, m.Text);
                    break;

                case MsgType.SaveBegin:
                    if (_storePrep != null) StoreFlush();   // design stage 5: the save before this one is stored (and loaded) first, as without the worker
                    if (!_welcomed) break;
                    _incomingAuto = m.AutoLoad;
                    _soloSaw = "a host save began (auto-load " + (m.AutoLoad ? "asked" : "not asked") + ", switch " + (AutoLoadSaves ? "on" : "off") + ")";
                    if (_soloLoadTarget != null && !_soloSaving) { _soloLoadTarget = null; _game.Log("Co-op: a newer save from the host came while the solo backup waited; the older one is not loaded"); }
                    DropIncomingSave(); _loadWaitTarget = null;   // a newer save replaces one still arriving (or one waiting for this copy's own save)
                    if (m.Size <= 0 || m.Size > Protocol.MaxSaveBytes) { SaveNotice = "Host offered a save of an invalid size; ignored."; break; }
                    if (FeatureSwitches.On(FeatureSwitches.DiskRoom))   // #398: no room: say so before writing a part of it
                    {
                        long free = FreeMb();
#if COOP_MUT
                        if (Mut.On("save_no_room_written")) free = -1;   // twin: the room is not looked at
#endif
                        _lastSaveBytes = m.Size;
                        if (Saveroom.TooLittle(free, m.Size)) { SaveStoreFailed(new IOException("not enough disk space: " + free + " MB free where saves go, the host's save needs about " + Saveroom.NeedMb(m.Size) + " MB")); break; }
                    }
                    try
                    {
                        // Always the same fixed file name inside the game's own save folder. #154: the pieces go
                        // straight into the .part file instead of into memory.
                        Directory.CreateDirectory(_game.SaveFolder);
                        _incomingSave = new FileStream(Path.Combine(_game.SaveFolder, ReceivedSaveFile) + ".part", FileMode.Create, FileAccess.Write, FileShare.None, 4096);
                    }
                    catch (Exception ex) { SaveStoreFailed(ex); break; }
                    _incomingSize = m.Size; _incomingBytes = 0; _incomingPercent = 0;
                    SaveNotice = "Receiving the host's save...";
                    _recvStartedAt = TransferWall(); _recvBytes = m.Size; _loadTimingDue = false;   // #259
                    _game.Log("Co-op: receiving the host's save (" + Kb(m.Size) + " KB)");
                    break;

                case MsgType.SaveChunk:
                    if (_incomingSave == null || m.Bytes == null) break;
                    int piece = m.PieceLength;
                    if (_incomingBytes + piece > _incomingSize) { DropIncomingSave(); SaveNotice = "Save transfer was corrupt; ask the host to send it again."; break; }
                    try { _incomingSave.Write(m.Bytes, m.BytesCount >= 0 ? m.BytesOffset : 0, piece); }
                    catch (Exception ex) { SaveStoreFailed(ex); break; }
                    _incomingBytes += piece;
                    int percent = (int)(_incomingBytes * 100 / _incomingSize);
                    if (percent != _incomingPercent) { _incomingPercent = percent; SaveNotice = "Receiving the host's save... " + percent + "%"; }
                    break;

                case MsgType.SaveEnd:
                    if (_incomingSave == null) break;
#if COOP_MUT
                    if (!Mut.On("save_incomplete_loaded"))   // twin: a save with missing pieces is stored and loaded
#endif
                    if (_incomingBytes != _incomingSize) { DropIncomingSave(); SaveNotice = "Save transfer was incomplete; ask the host to send it again."; break; }
                    try
                    {
                        long stored = _incomingBytes;
                        string temp = _incomingSave.Name;
                        string target = Path.Combine(_game.SaveFolder, ReceivedSaveFile);
                        FileStream written = _incomingSave;
                        _incomingSave = null; _incomingBytes = 0;
                        try { written.Flush(); if (written.Length != stored) throw new IOException("the stored file has " + written.Length + " of " + stored + " bytes"); }
                        finally { written.Dispose(); }
                        bool asParts = SaveDelta.IsPartsFile(temp);   // #25 step 2: only the changed parts came; the rest is in the kept copy
                        if (StoreLater(stored, temp, target, asParts)) break;   // design stage 5: the byte work goes to the save worker
                        string rebuiltLine = null; byte[] rebuiltBytes = null, rebuiltSha = null;
                        if (asParts)
                        {
                            string why;
                            byte[] fullSha;
                            byte[] headIn = Savepack.HeadOfFile(temp);
                            bool packedIn = Savepack.IsPacked(headIn), noBaseIn = Savepack.NeedsNoBase(headIn);
                            byte[] full = RebuildFromParts(temp, out why, out fullSha);
                            if (full == null) { PartsMissed(temp, why); break; }
                            File.WriteAllBytes(temp, full);
                            rebuiltBytes = full; rebuiltSha = fullSha;   // verified against the host's hash: KeepPartsBase need not read and hash it again
                            rebuiltLine = RebuiltLine(full.Length, stored, packedIn, noBaseIn);
                        }
                        SaveStored(stored, temp, target, rebuiltLine, () => KeepPartsBase(target, rebuiltBytes, rebuiltSha));
                    }
                    catch (Exception ex) { SaveStoreFailed(ex); }
                    break;
            }
        }

        string RebuiltLine(long full, long stored, bool packed = false, bool noBase = false)
        {
            LastReceivedPacked = packed;
            if (packed) PacksUnpacked++;
            if (packed && noBase) { LastReceivedAsParts = false; return "Co-op: save pack: the host's save (" + Kb(full) + " KB) unpacked from " + Kb(stored) + " KB; its SHA-256 is the host's"; }
            PartsRebuilt++; LastReceivedAsParts = true;
            return "Co-op: save parts: the host's save (" + Kb(full) + " KB) rebuilt from " + Kb(stored) + " KB of " + (packed ? "packed " : "") + "changed parts and the copy kept here; its SHA-256 is the host's";
        }

        /// <summary>Joined copy (savepack): the last save stored came packed; saves unpacked this session.</summary>
        public bool LastReceivedPacked { get; private set; }
        public int PacksUnpacked { get; private set; }

        /// <summary>Client: the host's save is whole in <paramref name="temp"/>: it becomes the received save, the host is
        /// told, and it is loaded. <paramref name="keep"/> keeps the copy for the next save's parts (or says it was kept).</summary>
        void SaveStored(long stored, string temp, string target, string rebuiltLine, Action keep)
        {
            if (rebuiltLine == null) { LastReceivedAsParts = false; LastReceivedPacked = false; }
            if (File.Exists(target)) File.Delete(target);
            File.Move(temp, target);
            if (_turnOffer != null && !_incomingAuto) KeepTurnSave(target);   // #396: the hand-over save, not loaded
            SaveStoreProblem = null; _saveProblemIsLoad = false; _saveProblemSaid = false;   // #51: stored again, automatic asks may resume
            DiskNotice = "";   // #398
            _prevLocal = null; _lootGrace.Clear(); _wantedEquip.Clear(); _tradeHoldUntil = 0; _tradeItems.Clear(); _tradesUnconfirmed = 0; _tradeConfirmedAt = -1;
            _recvEndedAt = TransferWall();
            _game.Log("Host's save received: " + stored + " bytes in " + Secs(_recvEndedAt - _recvStartedAt) + " s (" + TransferRate(stored, _recvEndedAt - _recvStartedAt) + "), automatic load " + (_incomingAuto && AutoLoadSaves ? "on" : "off"));
            if (rebuiltLine != null) _game.Log(rebuiltLine);
            keep();   // #25 step 2: the base for the next save's parts, and the host is told which it is
            NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Game, Text = SaveGotTopic, Values = new Dictionary<string, string> { { "bytes", stored.ToString(System.Globalization.CultureInfo.InvariantCulture) } } }));   // #332
            _soloSaw = "a host save arrived (auto-load " + (_incomingAuto && AutoLoadSaves ? "on" : "off") + "): " + (SoloBackupDue() ? "a backup was due" : "no backup due: " + Solobackup.WhyNot(FeatureSwitches.On(FeatureSwitches.SoloBackup), _game is IRecoverGame, _soloTracking, _soloBackedUp, _soloSeconds, SoloMinSeconds));
            if (_incomingAuto && AutoLoadSaves && (_soloTracking || _soloSeconds > 0) && !SoloBackupDue())
                _game.Log("Co-op: no solo backup before the host's save is loaded: " + Solobackup.WhyNot(FeatureSwitches.On(FeatureSwitches.SoloBackup), _game is IRecoverGame, _soloTracking, _soloBackedUp, _soloSeconds, SoloMinSeconds));
            if (_incomingAuto && AutoLoadSaves && SoloBackupDue()) SoloBackupBegin(target);   // follow-up to #24: keep this copy's solo progress first; the load follows the backup
            else LoadHostSaveNow(target);
        }

        // ---------------------------------------------------------------- storing the host's save off the main thread (design stage 5, part 2)
        //
        // With "saveworker" and "savedelta" on, the joined copy's byte work after SaveEnd (rebuilding the save from its
        // parts and the kept copy, writing it, writing the kept copy and hashing it) runs on the save worker. The file
        // is first renamed to its own name, so a new SaveBegin can open the .part file again. Until the job is done the
        // copy counts as receiving the save (ReceivingSave: summaries are held, no catch-up, no story correction); the
        // rest (the received save's name, the host told, the load) happens in the Update that sees it done. A new
        // SaveBegin, or the session ending, waits for the job first (StoreFlush), so saves are stored in order.

        sealed class StoreJob
        {
            public long Stored; public string File, Target; public bool Parts, Keep, Packed, NoBase;   // savepack: packed, and needing no kept save
            public string BasePath; public byte[] BaseSha; public long Max;
            public string Folder; public List<byte[]> Had;            // U2: the kept saves before this one
            public byte[] Full, FullSha; public string Why;           // parts: the rebuilt save, or why not
            public List<byte[]> KeptShas; public Exception KeepError; // the kept copies' hashes, newest first, or why it could not be kept
        }
        SaveWorker.Job _storePrep;
        StoreJob _storeJob;
        /// <summary>Joined copy: the host's save is arriving, or is being stored on the worker, or is stored and waits for
        /// this copy's own save to be written before it is loaded (LoadWaitTick).</summary>
        public bool ReceivingSave { get { return _incomingSave != null || _storePrep != null || _loadWaitTarget != null; } }
        /// <summary>Joined copy: saves stored on the worker.</summary>
        public int StoresDone { get; private set; }

        bool StoreLater(long stored, string temp, string target, bool asParts)
        {
            byte[] baseSha = null;
            byte[] head = asParts ? Savepack.HeadOfFile(temp) : null;
            bool packed = Savepack.IsPacked(head), noBase = Savepack.NeedsNoBase(head);   // savepack
            string basePath = asParts ? (noBase ? null : PartsBaseFor(temp, out baseSha)) : PartsBasePath;   // U2: the kept save the parts were made against
            bool keep = PartsBasePath != null && FeatureSwitches.On(FeatureSwitches.SaveParts);
            if (!FeatureSwitches.On(FeatureSwitches.SaveWorkerSwitch) || !(asParts || keep)) return false;
            long big = stored;
            if (asParts) { try { big = basePath != null && File.Exists(basePath) ? new FileInfo(basePath).Length : 0; } catch (Exception) { big = 0; } }
            if (packed) big = Math.Max(big, Savepack.FullLength(head));   // savepack: the save it unpacks to
            if (big < SaveWorkerMinBytes) return false;   // small: a few milliseconds in the frame, as before
            string work = temp + ".store";
            if (File.Exists(work)) File.Delete(work);
            File.Move(temp, work);
            var sj = new StoreJob { Stored = stored, File = work, Target = target, Parts = asParts, Keep = keep, Packed = packed, NoBase = noBase, BasePath = basePath, BaseSha = baseSha, Max = Protocol.MaxSaveBytes, Folder = SaveBaseFolder, Had = new List<byte[]>(_partsBaseShas) };
            _storeJob = sj;
            _storePrep = _saveWorker.Start("store", () => StoreCompute(sj));
            SaveNotice = "Storing the host's save...";
            return true;
        }

        /// <summary>Any thread: rebuild (parts), write, keep a copy and hash it. Touches nothing but the job and its files.</summary>
        static StoreJob StoreCompute(StoreJob j)
        {
            byte[] bytes = null;
            if (j.Parts)
            {
                if (!j.NoBase && (j.BasePath == null || !File.Exists(j.BasePath))) { j.Why = "no copy of the last save is kept here"; return j; }
                byte[] payload, kept = null;
                try { payload = File.ReadAllBytes(j.File); if (!j.NoBase) kept = File.ReadAllBytes(j.BasePath); }
                catch (Exception ex) { j.Why = "could not read the parts or the kept copy (" + HidePaths(ex.Message ?? ex.GetType().Name) + ")"; return j; }
                string why; byte[] fullSha;
                byte[] full = SaveDelta.Rebuild(payload, kept, j.BaseSha, j.Max, out why, out fullSha);
                if (full == null) { j.Why = why; return j; }
                File.WriteAllBytes(j.File, full);
                j.Full = full; j.FullSha = fullSha; bytes = full;
            }
            if (j.Keep)
            {
                try
                {
                    if (bytes == null) bytes = File.ReadAllBytes(j.File);
                    byte[] sha = j.FullSha != null && j.FullSha.Length == SaveDelta.HashBytes ? j.FullSha : SaveDelta.Sha256(bytes);
                    j.KeptShas = Savebases.Push(j.Folder, SaveBaseFile, bytes, sha, j.Had);   // U2: the earlier ones stay too
                }
                catch (Exception ex) { j.KeepError = ex; }
            }
            return j;
        }

        /// <summary>Client, every Update: the worker has stored the save: finish as SaveEnd did.</summary>
        void StoreFinish()
        {
            if (!_saveWorker.IsDone(_storePrep)) return;
            SaveWorker.Job job = _storePrep; StoreJob j = _storeJob;
            _storePrep = null; _storeJob = null;
            StoresDone++;
            try
            {
                if (job.Error != null) { try { if (File.Exists(j.File)) File.Delete(j.File); } catch (Exception) { } SaveStoreFailed(job.Error); return; }
                if (j.Parts && j.Full == null) { PartsMissed(j.File, j.Why); return; }
                string rebuiltLine = j.Parts ? RebuiltLine(j.Full.Length, j.Stored, j.Packed, j.NoBase) : null;
                if (rebuiltLine != null) rebuiltLine += " (stored in " + ((long)job.Ms).ToString(System.Globalization.CultureInfo.InvariantCulture) + " ms off the main thread)";
                SaveStored(j.Stored, j.File, j.Target, rebuiltLine, () => KeptAnnounce(j.Keep, j.KeptShas, j.KeepError));
            }
            catch (Exception ex) { SaveStoreFailed(ex); }
        }

        /// <summary>The session ends or starts again: wait for a save still being stored and throw it away (not loaded).</summary>
        void StoreDrop()
        {
            if (_storePrep == null) return;
            _saveWorker.WaitIdle(120000);
            string f = _storeJob != null ? _storeJob.File : null;
            _storePrep = null; _storeJob = null;
            try { if (f != null && File.Exists(f)) File.Delete(f); } catch (Exception) { }
        }

        /// <summary>Client: a save is still being stored: wait for the worker and finish it now (a new save, or the end of the session).</summary>
        void StoreFlush()
        {
            if (_storePrep == null) return;
            _saveWorker.WaitIdle(120000);
            StoreFinish();
        }

        /// <summary>Client (soak 2026-12-08, fuzz seed 12002008): a host's save that arrived while this copy was writing a
        /// save of its own (the backup made when the host was lost, a quicksave) waits for that save, up to
        /// LoadWaitForOwnSaveSeconds, instead of being handed to a game that loads nothing while it saves; that refusal
        /// used to count as "could not be loaded here" and stop the automatic asks, leaving the player out of step.</summary>
        string _loadWaitTarget; double _loadWaitUntil;
        public const double LoadWaitForOwnSaveSeconds = 30;
        /// <summary>Client: host's saves whose load waited for this copy's own save (tests, the log).</summary>
        public int LoadsWaitedForOwnSave { get; private set; }

        /// <summary>Test bot ("menu-hold on|off", src/Botswitches.cs), joined copy: the host's saves are not loaded while
        /// on (the newest one waits, no Ready is sent), so a copy sent to the main menu stays there and looks like a long
        /// loader to the host (the load pause cap, C5/C6). Off loads the save that waited, if any.</summary>
        public bool BotHoldLoad
        {
            get { return _botHoldLoad; }
            set
            {
                _botHoldLoad = value;
                if (value || _botHeldTarget == null) return;
                string target = _botHeldTarget; _botHeldTarget = null;
                if (Mode == SessionMode.Client && _welcomed) { _game.Log("Co-op: menu-hold off; loading the host's save that waited"); LoadHostSaveNow(target, false); }
            }
        }
        bool _botHoldLoad;
        string _botHeldTarget;
        /// <summary>Client: a host's save that waits for "menu-hold off" (null: none).</summary>
        public string BotHeldSave { get { return _botHeldTarget; } }

        void LoadWaitTick()
        {
            if (_loadWaitTarget == null) return;
            if (Mode != SessionMode.Client || !_welcomed) { _loadWaitTarget = null; return; }
            bool saving = false;
            try { saving = _game.SaveInProgress; } catch (Exception) { }
            if (saving && _now < _loadWaitUntil) return;
            string target = _loadWaitTarget; _loadWaitTarget = null;
            _game.Log("Co-op: " + (saving ? "this copy's own save is still running after " + LoadWaitForOwnSaveSeconds + " s; " : "this copy's own save is done; ") + "loading the host's save now");
            LoadHostSaveNow(target, false);
        }

        /// <summary>Start the game on the host's stored save (when automatic loading is on), or say where it is to be loaded by hand.</summary>
        void LoadHostSaveNow(string target, bool mayWait = true)
        {
            bool ownSave = false;
            if (mayWait && _incomingAuto && AutoLoadSaves) { try { ownSave = _game.SaveInProgress; } catch (Exception) { } }
#if COOP_MUT
            if (Mut.On("load_no_wait_own_save")) ownSave = false;   // twin: the host's save is handed to a copy that is still saving
#endif
            if (_botHoldLoad && _incomingAuto && AutoLoadSaves)
            {
                _botHeldTarget = target;
                _game.Log("Co-op: the host's save waits: menu-hold is on (test bot)");
                return;
            }
            if (ownSave)
            {
                _loadWaitTarget = target; _loadWaitUntil = _now + LoadWaitForOwnSaveSeconds; LoadsWaitedForOwnSave++;
                _game.Log("Co-op: the host's save waits until this copy's own save is written");
                return;
            }
            if (_incomingAuto && AutoLoadSaves) LoadMem.Begin(ReadMem(true), TransferWall(), LoadMemHostSave);   // #424: before the game starts on it
            if (_incomingAuto && AutoLoadSaves && _game.LoadSave(target))
            {
                DecideStore.Loaded();   // #433: the host's table for this save
                _repairVerify.Clear();   // #483: a correction in place is not judged by the state the host's save brought
                _loadTimingDue = true;   // #259
                SaveNotice = "Loading the host's save..."; SavesLoaded++;
                _loadingHostSave = true; _loadSeenOut = false; _loadStartedAt = _now;
                OneSidedSaveLoaded();   // #284
            }
            else
            {
                SaveNotice = "Received the host's save. Open Load Game and load the newest save (file '" + ReceivedSaveFile + "').";
                DecideStore.CancelLoad();   // #433: not loaded now: results of its epoch are not held back
                if (LoadMem.What == LoadMemHostSave) LoadMem.Cancel();   // #424
                // Not loading it now, so the host must not wait for this player before the next save.
                NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Ready }));
                if (_incomingAuto && AutoLoadSaves) SaveLoadFailed();   // #105: the game refused to load it
            }
        }

        // ---------------------------------------------------------------- room on the disk for saves (#398)
        /// <summary>Free MB on the drive holding a folder, -1 when not known (the game layer sets it; null: never known).</summary>
        public Func<string, long> FreeMbOf;
        public const string SaveNotSentTopic = "save.notsent";
        /// <summary>The last disk line said (host: before a save; both: when a save was not sent or stored), "" none.</summary>
        public string DiskNotice { get; private set; } = "";
        long _lastSaveBytes;
        double _diskLowSaidAt = -1e9;
        const double DiskLowRepeatSeconds = 600;

        long FreeMb()
        {
            Func<string, long> f = FreeMbOf;
            if (f == null) return -1;
            try { return f(_game.SaveFolder); } catch (Exception) { return -1; }
        }

        /// <summary>Host, before a save is made: under max(1 GB, three saves) one line in the log and the window, at most every 10 min.</summary>
        void DiskLowSay()
        {
            if (!FeatureSwitches.On(FeatureSwitches.DiskRoom)) return;
            long free = FreeMb();
            if (!Saveroom.Low(free, _lastSaveBytes)) { if (DiskNotice.StartsWith("Only ")) DiskNotice = ""; return; }
            DiskNotice = "Only " + free + " MB free for saves on the host's computer: co-op saves need room (the last one was " + Saveroom.Mb(_lastSaveBytes) + " MB). Free some disk space.";
            if (_now - _diskLowSaidAt < DiskLowRepeatSeconds) return;
            _diskLowSaidAt = _now;
            _game.Log("Co-op: " + DiskNotice);
        }

        /// <summary>Host: the save file is not whole; it is not sent, the host is told why, and so are the players it was for.</summary>
        void SaveNotSent(string file, string cut, List<int> to)
        {
            long free = FreeMb();
            bool full = Saveroom.Low(free, _lastSaveBytes);
            string why = "the host's save '" + file + "' was not written completely (" + cut + ")" + (full ? "; only " + free + " MB are free on the host's computer, the disk is probably full" : "; a full disk is the usual cause");
            DiskNotice = "Not sent: " + why + ". Free some disk space, then save again.";
            SaveNotice = DiskNotice;
            _game.Log("Co-op: " + DiskNotice);
            byte[] note = Protocol.Encode(new Message { Type = MsgType.Game, Text = SaveNotSentTopic, Values = new Dictionary<string, string> { { "why", why } } });
            foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer.ToList()) if (to.Contains(kv.Value.Id)) NetSend(kv.Key, note);
        }

        /// <summary>Client: the host did not send a save because its file was cut short.</summary>
        void OnSaveNotSent(Dictionary<string, string> v)
        {
            string why; if (v == null || !v.TryGetValue("why", out why)) why = "the host's save was not written completely";
            if (why.Length > 300) why = why.Substring(0, 300);
            DiskNotice = "The host could not send a save: " + why + ". Your copy goes on without it; the host frees disk space and saves again.";
            SaveNotice = DiskNotice;
            _game.Log("Co-op: " + DiskNotice);
        }

        // ---------------------------------------------------------------- a client that cannot store the host's save (#51)
        //
        // A full disk, a read-only or missing save folder, or a file a cloud-sync tool holds open used to leave only a
        // short notice here. The host kept waiting for this player, the story difference stayed, and the automatic check
        // asked for a save again - which the host sends to everyone, so the whole party reloaded up to three times for
        // nothing. Now this copy removes its partial file, tells the host it is not loading (Ready) and why
        // (save.failed), and stops asking automatically until a save is stored or the player asks by hand.

        public const string SaveFailedTopic = "save.failed";
        /// <summary>Host: the same player's failure is logged and listed at most once in this many seconds.</summary>
        public const double SaveFailedRepeatSeconds = 60;
        /// <summary>Client: why the host's last save could not be stored here; null when the last one was stored.</summary>
        public string SaveStoreProblem { get; private set; }
        readonly Dictionary<int, double> _saveFailedSaidAt = new Dictionary<int, double>();

        void SaveStoreFailed(Exception ex)
        {
            string why = HidePaths(ex.Message ?? ex.GetType().Name);
            if (why.Length > 200) why = why.Substring(0, 200);
            if (ex is IOException && !why.StartsWith("not enough disk space") && FeatureSwitches.On(FeatureSwitches.DiskRoom))
            {
                // #398: a write that failed on a nearly full disk is put down to the disk, in so many words
                long free = FreeMb();
                if (Saveroom.TooLittle(free, Math.Max(0, _incomingSize - _incomingBytes))) why = "the disk is full (" + free + " MB free where saves go): " + why;
            }
            DropIncomingSave();   // #154: closes the partial file before removing it
            try { string part = Path.Combine(_game.SaveFolder, ReceivedSaveFile) + ".part"; if (File.Exists(part)) File.Delete(part); } catch { }
            SaveStoreProblem = why; _saveProblemIsLoad = false; _saveProblemSaid = false;
            SaveNotice = "Could not store the host's save (" + why + "). Free some disk space or check the save folder, then press 'Sync to Host'.";
            _game.Log("Co-op: could not store the host's save: " + why + "; not asking for it again automatically");
            NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Ready }));   // not loading it: the host must not wait for this player
            NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Game, Text = SaveFailedTopic, Values = new Dictionary<string, string> { { "why", why } } }));
        }

        // #105: the save was stored but this copy's game would not load it by itself (unreadable, or a campaign this copy
        // does not have). Asking again would only make the host save and everyone else reload for nothing, so this is
        // handled like a save that could not be stored: the host is told, and the automatic asks stop until a save
        // loads, the player presses the button, or this copy is in step again (a save loaded by hand).
        bool _saveProblemIsLoad, _saveProblemSaid;

        void SaveLoadFailed()
        {
            const string why = "the save could not be loaded on this copy (see the log)";
            SaveStoreProblem = why; _saveProblemIsLoad = true; _saveProblemSaid = false;
            _game.Log("Co-op: the host's save was stored but could not be loaded here; not asking for it again automatically. Open Load Game and load '" + ReceivedSaveFile + "', or press 'Sync to Host' to try again.");
            NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Game, Text = SaveFailedTopic, Values = new Dictionary<string, string> { { "why", why }, { "what", "load" } } }));
            SaveNotice = Rejoinnote.LoadFailed(Warnings);   // the player sees the likely cause, not only the log line
            LastProblem = SaveNotice;
        }

        /// <summary>
        /// Client (#112): true when a request for the host's save must not go out because the last one could not be
        /// stored or loaded here and the player did not ask by hand. Says so once per problem.
        /// </summary>
        bool SaveAskStopped(bool byHand)
        {
            if (byHand) { SaveStoreProblem = null; _saveProblemIsLoad = false; _saveProblemSaid = false; return false; }   // #51: asked by hand, automatic asks may resume
            if (SaveStoreProblem == null) return false;
            if (!_saveProblemSaid)
            {
                _saveProblemSaid = true;
                _game.Log("Co-op: not asking for the host's save: it could not be " + (_saveProblemIsLoad ? "loaded" : "stored") + " here last time (" + SaveStoreProblem + "); press 'Sync to Host' to try again");
            }
            return true;
        }

        /// <summary>An exception text without folder names (they can hold the player's user name): only the last part of each path.</summary>
        public static string HidePaths(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            // quoted paths first (the usual form in .NET messages; they may hold spaces), then bare ones
            text = System.Text.RegularExpressions.Regex.Replace(text, @"(['""])[^'""]*[\\/]([^'""\\/]*)\1", "$1$2$1");
            return System.Text.RegularExpressions.Regex.Replace(text, @"(?:[A-Za-z]:)?[\\/][^'""\s]*[\\/]([^\\/'""\s]*)", "$1");
        }

        /// <summary>Host: a player said it could not store the save.</summary>
        void NoteSaveFailed(PlayerInfo player, Dictionary<string, string> v)
        {
            string why, what;
            if (v == null || !v.TryGetValue("why", out why) || string.IsNullOrEmpty(why)) why = "no reason given";
            if (why.Length > 200) why = why.Substring(0, 200);
            string verb = v != null && v.TryGetValue("what", out what) && what == "load" ? "load" : "store";   // #105
            double at;
            if (_saveFailedSaidAt.TryGetValue(player.Id, out at) && _now - at < SaveFailedRepeatSeconds) return;
            _saveFailedSaidAt[player.Id] = _now;
            _game.Log("Co-op: " + player.Name + " could not " + verb + " the save: " + why);
            if (Warnings.Count < 20) Warnings.Add(player.Name + " could not " + verb + " the host's save: " + why);
        }

        /// <summary>Host only: send the most recently written save file to every joined player.</summary>
        /// <summary>Host (n-edge B1): who the save that ends a hand-over is for. When it was asked only for players
        /// joining from elsewhere (the menu, another area, a rejoin after a crash): those players plus anyone else still
        /// waiting for a save (joining, an urgent ask), so the players who are in step do not load it. Otherwise null
        /// (everyone), as before.</summary>
        HashSet<int> HandoffRecipients()
        {
            if (_handoffForAll || _handoffFor.Count == 0) return null;
            // Only when every player it was asked for is joining from elsewhere. A state check's ask (a story change)
            // keeps going to everyone: the others are usually out of step too, and a copy that opted out of automatic
            // loading still gets the save to load by hand.
            if (!_handoffFor.All(id => _joining.Contains(id))) return null;
            var to = new HashSet<int>();
            foreach (PlayerInfo p in _connToPlayer.Values)
                if (_handoffFor.Contains(p.Id) || _joining.Contains(p.Id) || _needSave.Contains(p.Id)) to.Add(p.Id);
            return to.Count == 0 ? null : to;
        }

        /// <summary>Host (n-edge C4): nobody the next hand-over save is for is still loading the last one. A save only
        /// for newcomers (HandoffRecipients) does not wait for an unrelated player's load: a newcomer at the menu would
        /// otherwise sit there for the whole of that wait, and the 10 s newcomer fallback could not fire.</summary>
        bool HandoffLoadersClear()
        {
            if (_awaitingReady.Count == 0) return true;
            if (_handoff != Handoff.Settling) return false;
            HashSet<int> only = HandoffRecipients();
            return only != null && !_awaitingReady.Overlaps(only);
        }

        public void SendLatestSave() { SendLatestSave(null); }
        /// <summary>Tests (U2): send the newest save to these players only, as a resync or a join save does.</summary>
        public void SendLatestSaveToForTest(IEnumerable<int> only) { SendLatestSave(new HashSet<int>(only)); }

        void SendLatestSave(HashSet<int> only)
        {
            if (Mode != SessionMode.Host) return;
            if (_connToPlayer.Count == 0) { SaveNotice = "Nobody has joined yet."; return; }
            if (_saveQueue.Count > 0) { SaveNotice = "Still sending the previous save..."; return; }
            try
            {
                var dir = new DirectoryInfo(_game.SaveFolder);
                FileInfo newest = dir.Exists
                    ? dir.GetFiles("*.zks").Where(f => f.Name != ReceivedSaveFile).OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()
                    : null;
                if (newest == null) { SaveNotice = "No save files found in " + _game.SaveFolder; return; }
                SendSaveFile(newest, only);
            }
            catch (Exception ex) { SaveNotice = "Could not send save: " + ex.Message; }
        }

        /// <summary>Host: players who cannot play on until a save reaches them (an urgent ask), besides those in _joining.</summary>
        readonly HashSet<int> _needSave = new HashSet<int>();
        /// <summary>Host (#37): the players the save being sent goes to, fixed when it starts (n-edge B8: never "whoever is
        /// connected now", so a player who joins mid-transfer gets none of it); null only before the first save.</summary>
        HashSet<int> _saveFor;

        /// <summary>Host (n-edge B8): this player is one the save being sent (or last sent) was started for.</summary>
        bool IsSaveRecipient(int id) { return _saveFor != null && _saveFor.Contains(id); }

        /// <summary>
        /// Host (#22): the save to send when the game will not save now (a fight, a conversation) and someone cannot
        /// play on without one. Only saves known to belong to this session's campaign come before "the newest file in
        /// the folder": the save kept ready if it is of this area, the last co-op save, the save the host loaded.
        /// </summary>
        string FallbackSavePath(out string why)
        {
            var skipped = new List<string>();
            var rg = _game as IRecoverGame;
            if (_readyPath != null && File.Exists(_readyPath))
            {
                string was = null, now = null;
                if (_readyStory != null) _readyStory.TryGetValue("area", out was);
                Dictionary<string, string> digest = SafeDigest();
                if (digest != null) digest.TryGetValue("area", out now);
                if (!string.IsNullOrEmpty(was) && was == now) { why = "the save kept ready (same area; made " + (int)(_now - _readyAt) + " s ago)"; return _readyPath; }
                skipped.Add("the save kept ready is of another area");
            }
            else skipped.Add("no save kept ready");
            string path = null;
            try { path = rg != null ? rg.LastCoopSavePath : null; } catch (Exception) { }
            if (!string.IsNullOrEmpty(path) && File.Exists(path)) { why = "the last co-op save of this session (" + string.Join("; ", skipped.ToArray()) + ")"; return path; }
            skipped.Add("no co-op save made in this session");
            path = null;
            try { path = rg != null ? rg.LoadedSavePath : null; } catch (Exception) { }
            if (!string.IsNullOrEmpty(path) && File.Exists(path)) { why = "the save the host loaded (" + string.Join("; ", skipped.ToArray()) + ")"; return path; }
            skipped.Add("the save the host loaded is not known");
            var dir = new DirectoryInfo(_game.SaveFolder);
            FileInfo newest = dir.Exists
                ? dir.GetFiles("*.zks").Where(f => f.Name != ReceivedSaveFile).OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault()
                : null;
            why = "the newest save in the folder, not known to be this campaign's (" + string.Join("; ", skipped.ToArray()) + ")";
            return newest != null ? newest.FullName : null;
        }

        /// <summary>Host: the game will not save now; send the best existing save to the players who cannot play on without one (#22, #37).</summary>
        void SendFallbackSave()
        {
            var only = new HashSet<int>(_joining.Concat(_needSave).Where(id => _connToPlayer.Values.Any(p => p.Id == id)));
            _needSave.Clear();
            if (only.Count == 0) { _game.Log("Co-op: nobody is waiting for a save any more; none sent"); return; }
            try
            {
                string why;
                string path = FallbackSavePath(out why);
                if (path == null) { SaveNotice = "No save files found in " + _game.SaveFolder; _game.Log("Co-op: " + SaveNotice); return; }
                _game.Log("Co-op: sending " + why + ": " + Path.GetFileName(path) + ", only to " + string.Join(", ", only.Select(PlayerName).ToArray()));
                SendSaveFile(new FileInfo(path), only, true);   // an older save: it goes with its own decision table, or none
            }
            catch (Exception ex) { SaveNotice = "Could not send save: " + ex.Message; }
        }

        /// <summary>Host only: send this save file to every joined player (or, #37, only to these), who load it automatically.
        /// <paramref name="older"/>: the save was not made just now (a fallback, the save kept ready, the arrival save, a
        /// resend); the host-decision epoch goes with the table kept when it was made, or says the table is unknown.</summary>
        void SendSaveFile(FileInfo newest, HashSet<int> only = null, bool older = false) { SendSaveFileAs(newest, only, true, older); }

        /// <summary>Host: SendSaveFile, with the players' automatic load on or off (#396: the hand-over save is kept, not loaded).</summary>
        void SendSaveFileAs(FileInfo newest, HashSet<int> only, bool autoLoad, bool older = false)
        {
            try
            {
                List<int> to = _connToPlayer.Values.Select(p => p.Id).Where(id => only == null || only.Contains(id)).ToList();
                if (to.Count == 0) return;
                if (newest.Length > Protocol.MaxSaveBytes) { SaveNotice = "Newest save is too large to send."; return; }
                // #154: only SaveBegin and SaveEnd are queued now; PumpSave reads the pieces between them from the open
                // file, one at a time, when the lane has room. Not locked against the game (see NextSavePiece).
                if (_saveQueue.Count > 0)
                {
                    // No caller starts a save while another is being sent, but if one ever does: the first one's
                    // recipients get its SaveEnd now, so they drop their partial copy instead of waiting for the rest.
                    if (_savePrep == null)
                    {
                        byte[] end = _saveQueue.Last();
                        foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer.ToList())
                            if (_saveCursors.Begun(kv.Value.Id) && _saveCursors.Going(kv.Value.Id)) { if (_net is ISendLanes) SendBulkTo(kv.Key, end); else NetSend(kv.Key, end); }
                    }
                    _game.Log("Co-op: a newer save replaces the one still being sent");
                    DropOutgoingSave();
                }
                var source = new FileStream(newest.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096);
                long size;
                try { size = source.Length; if (size > Protocol.MaxSaveBytes) { source.Dispose(); SaveNotice = "Newest save is too large to send."; return; } }
                catch { source.Dispose(); throw; }
                if (FeatureSwitches.On(FeatureSwitches.DiskRoom))
                {
                    string cut = null;
                    try { cut = Saveroom.Incomplete(source); } catch (Exception) { }
#if COOP_MUT
                    if (Mut.On("save_cut_sent")) cut = null;   // twin: a save cut short is sent
#endif
                    if (cut != null) { source.Dispose(); SaveNotSent(newest.Name, cut, to); return; }   // #398: never a short save
                    _lastSaveBytes = size;
                    if (DiskNotice.StartsWith("Not sent")) DiskNotice = "";
                }
                DateTime stamp = File.GetLastWriteTimeUtc(newest.FullName);
                // #25 step 2: with "savedelta" on, the file is read once into memory and either sent from there whole
                // or replaced by the payload of its changed parts; the messages around it are the same.
                Stream send = source; long sendSize = size; string partsLine = null;
                bool later = false;   // design stage 5: the parts are made on the save worker; SaveBegin waits for them
                if (FeatureSwitches.On(FeatureSwitches.SaveParts) && size > 0)
                {
                    if (size >= SaveWorkerMinBytes && size <= SaveDelta.MaxDeltaFileBytes && FeatureSwitches.On(FeatureSwitches.SaveWorkerSwitch))
                    {
                        PartsJob pj = PartsChoose(source, size, newest.FullName, to);
                        PackChoose(pj);   // savepack: only here, off the main thread
                        _savePrepParts = pj;
                        _savePrep = _saveWorker.Start("save parts", () => PartsCompute(pj));
                        later = true; send = null; sendSize = 0;
                    }
                    else send = PartsPlan(source, size, newest.FullName, to, out sendSize, out partsLine);
                }
                else { _partsLastPath = null; foreach (int id in to) _partsSentTo.Remove(id); }
                _saveSource = send; _saveSourceBase = SourceStart(send); _saveCursors.Start(to, sendSize);
                _saveSourcePath = send is FileStream ? newest.FullName : null; _saveSourceStamp = stamp;
                if (sendSize == 0) CloseSaveSource();
                DecideEpochForSave(to, DecideTableFor(newest.FullName, stamp, older));   // #433: before the save, on the game lane
                _savePrepName = newest.Name; _savePrepAuto = autoLoad;
                _saveQueue.Enqueue(later ? SavePrepMark : Protocol.Encode(new Message { Type = MsgType.SaveBegin, Text = newest.Name, Size = sendSize, AutoLoad = autoLoad }));
                _saveQueue.Enqueue(Protocol.Encode(new Message { Type = MsgType.SaveEnd }));
                _game.Log("Sending save '" + newest.Name + "' (" + size + " bytes) to " + to.Count + " player(s)" + (to.Count < _connToPlayer.Count ? " of " + _connToPlayer.Count : ""));
                string sentAs = Rearm.ReadyBook.Identity(newest.FullName, stamp);
                foreach (int id in to) ReadyBook.Sent(id, sentAs);   // switch "readyonce": which save each player has now
                if (partsLine != null) _game.Log(partsLine);
                _sendStartedAt = TransferWall(); _sendBytes = sendSize; _sendWatch.Clear();   // #259
                NoteSaveParts(newest.FullName, size, to);   // #25
                foreach (int id in to) { _sendWatch.Add(id); _sendSentAt.Remove(id); _sendStartFor[id] = _sendStartedAt; }
                _lastHandoffAt = _now;
                foreach (int id in to) _awaitingSinceFor[id] = _now;   // per player: a later save to others does not restart this player's clock
                bool everyone = to.Count >= _connToPlayer.Count;
                _saveFor = new HashSet<int>(to);   // n-edge B8: the set, even for everyone; a later newcomer is not in it
                // Everyone: nobody is still waiting for their first save. Some (#37): the others keep playing and are not waited for.
                if (everyone) { _awaitingReady.Clear(); _joining.Clear(); _saveDelivered.Clear(); _needSave.Clear(); }
                foreach (int id in to) { _awaitingReady.Add(id); _joining.Remove(id); _saveDelivered.Remove(id); _needSave.Remove(id); }
                SaveNotice = "Sending '" + newest.Name + "' (" + (size / 1024) + " KB, saved " + newest.LastWriteTime.ToString("HH:mm:ss") + ") to " + to.Count + " player(s).";
            }
            catch (Exception ex) { SaveNotice = "Could not send save: " + ex.Message; }
        }

        // ---------------------------------------------------------------- host lobby

        void RefreshParty()
        {
            // While the host writes a save its game is briefly "not in a game"; the party and area have not changed (#42).
            if (!_game.InGame && _game.SaveInProgress) return;
            var current = _game.InGame ? _game.GetParty() : new List<PartySlot>();
            string key = (_game.InGame ? _game.AreaId : "") + "|" + string.Join(",", current.Select(s => s.UnitId + ":" + s.Name).ToArray());
            if (key == _lastPartyKey) return;
            if (_lastPartyKey != "" && _game.InGame) _digestUrgent = true;
            _lastPartyKey = key;
            Party = current;
            _lobbyDirty = true;
        }

        void BroadcastLobby()
        {
            _lobbyDirty = false;
            if (_game.InGame) HostArea = _game.AreaId; else if (!_game.SaveInProgress) HostArea = "";   // saving: still in that area (#42)
            foreach (var s in Party) s.OwnerId = OwnerOf(s.UnitId);
            ToPlayers(Protocol.Encode(new Message { Type = MsgType.Lobby, Area = HostArea, Players = Players, Party = Party }));
        }

        // ---------------------------------------------------------------- keeping players in step

        // ---- issue #50: different versions of this mod on the same protocol number
        //
        // Releases add state-check values and game-message topics without changing Protocol.Version (that number is
        // the wire format). Two different releases therefore connect, then drift: a value only one side knows counts
        // as a difference for ever, and a message the other side does not know is dropped. So the host refuses a
        // joiner whose mod version is not its own, unless the host allowed it (AllowOtherModVersions). When it is
        // allowed, the host tells that joiner (MixedVersionsTopic, a game-layer message: an older build ignores it),
        // and the joiner's state check then treats values known to one side only as report-only.
        // The option is read at each Hello only (#162): un-ticking it during a session leaves a mixed-version player in,
        // and refuses them at their next join or reconnect. The mod window sets it while it is drawn (Main.cs); it is
        // not stored, so it starts unticked with each start of the game.

        /// <summary>Host: let a joiner with another version of this mod in (off: refused with both versions named).</summary>
        public bool AllowOtherModVersions;
        public const string MixedVersionsTopic = "session.mixedversions";
        /// <summary>Client: the host runs another version of this mod and let this copy in anyway.</summary>
        public bool MixedVersions { get; private set; }
        /// <summary>Client: the host's mod version, when the host said it differs ("" otherwise).</summary>
        public string HostModVersion { get; private set; } = "";
        /// <summary>This copy's own mod version (from its Info.json when the mod loaded), trimmed; for the test bot's version line (#427).</summary>
        public string LocalModVersion { get { return (_game.ModVersion ?? "").Trim(); } }

        static string ShownVersion(string v) { return string.IsNullOrEmpty(v) ? "(unknown)" : v; }
        static string ModVersionOf(Message hello) { return hello.HasFingerprint ? (hello.ModVersion ?? "").Trim() : ""; }

        /// <summary>
        /// Host: why a joiner with this mod version may not join, or null. An empty version (a build too old to send
        /// one) counts as different. A host that does not know its own version refuses nobody.
        /// </summary>
        string ModVersionRefusal(Message hello)
        {
            string mine = (_game.ModVersion ?? "").Trim(), theirs = ModVersionOf(hello);
            if (mine == "" || theirs == mine || AllowOtherModVersions) return null;
            return Protocol.ModVersionRefusalText(mine, theirs);   // the same words a Steam joiner reads from the lobby (issue #121)
        }

        /// <summary>
        /// Host: same mod version but another build of the dll (a playtest build against an older zip), or null. Both
        /// builds must report a fingerprint; an older build that sends none is not refused for it.
        /// </summary>
        string BuildRefusal(Message hello)
        {
            string mine = (LocalBuild ?? "").Trim(), theirs = JoinerFacts(hello).Build ?? "";
            if (mine == "" || theirs == "" || theirs == mine || AllowOtherModVersions) return null;
            return Protocol.BuildRefusalText((_game.ModVersion ?? "").Trim(), mine, theirs);
        }

        // ---------------------------------------------------------------- #471: everything player 2 must change, at join
        /// <summary>This computer's system ("mac", "windows", "linux" or ""), set by the game layer; told to the host in the Hello.</summary>
        public string LocalOs = "";
        /// <summary>This copy's build fingerprint (first 8 hex digits of the mod dll's SHA-256), set by the game layer; "" when unknown. Told to the host at join: same version but another build is refused.</summary>
        public string LocalBuild { get { try { return LocalBuildSource != null ? (LocalBuildSource() ?? "") : ""; } catch (Exception) { return ""; } } }
        /// <summary>Where LocalBuild comes from (the game layer reads the dll lazily, after the mod folder is known); tests set it.</summary>
        public Func<string> LocalBuildSource;

        /// <summary>Host: what a joiner must change to play with this copy (JoinCheck.MustChange), from its Hello.</summary>
        List<string> JoinChanges(Message hello)
        {
            try { return JoinCheck.MustChange(HostJoinFacts(), JoinerFacts(hello), Clean(hello.Text), AllowOtherModVersions); }
            catch (Exception ex) { _game.Log("Co-op: the join check failed: " + ex.Message); return new List<string>(); }
        }

        readonly Dictionary<int, JoinFacts> _copyFacts = new Dictionary<int, JoinFacts>();   // host: what each player's Hello said (mod, build, OS)

        /// <summary>
        /// Weak-spot sweep item 13: one line for the report README about a copy: mod version, build, OS, game version and
        /// how its must-match switches stand against the host's. "" when nothing is known. A joined copy knows only its own.
        /// </summary>
        public string CopyFactsLine(int playerId)
        {
            try
            {
                JoinFacts f = null;
                bool me = Mode == SessionMode.Client ? playerId == LocalId : playerId == HostId;
                if (me) f = HostJoinFacts(); else if (!_copyFacts.TryGetValue(playerId, out f)) f = null;
                if (f == null) return "";
                string sw = "";
                if (Mode == SessionMode.Host && !me)
                {
                    string theirs;
                    if (!_bothTheirs.TryGetValue(playerId, out theirs)) sw = "; must-match switches: not reported";
                    else
                    {
                        List<KeyValuePair<string, bool>> d = FeatureSwitches.BothCopiesDiffer(BothSwitchesNow(), theirs);
                        sw = d == null || d.Count == 0 ? "; must-match switches: same as the host's"
                            : "; must-match switches differ from the host's: " + string.Join(", ", d.Select(x => FeatureSwitches.Shown(x.Key) + (x.Value ? " (host on)" : " (host off)")).ToArray());
                    }
                }
                string os = JoinCheck.OsName(f.Os);
                return "mod " + (string.IsNullOrEmpty(f.Mod) ? "unknown" : f.Mod) + ", build " + (string.IsNullOrEmpty(f.Build) ? "unknown" : f.Build)
                    + ", " + (string.IsNullOrEmpty(os) ? "OS unknown" : os) + (string.IsNullOrEmpty(f.Game) ? "" : ", game " + f.Game) + sw;
            }
            catch (Exception) { return ""; }
        }

        /// <summary>
        /// Weak-spot sweep item 10: a wait that outlived its own limit (the rejoin hold, the host-save load wait, the
        /// host's loading pause), as words, with how long it has lasted. "" when none. The playtest report makes a
        /// "stall" report of it.
        /// </summary>
        public string StallNow(out double seconds)
        {
            seconds = 0;
            try
            {
                if (_holdActive && _now - _holdStart > RejoinHoldSeconds + Playreport_StallSlack) { seconds = _now - _holdStart; return "rejoin hold"; }
                if (_loadWaitTarget != null && _now - (_loadWaitUntil - LoadWaitForOwnSaveSeconds) > LoadWaitForOwnSaveSeconds + Playreport_StallSlack)
                { seconds = _now - (_loadWaitUntil - LoadWaitForOwnSaveSeconds); return "waiting for this copy's own save before loading the host's"; }
                if (Mode == SessionMode.Host && _loadPauseOwned && _loadEpisodeStart >= 0)
                {
                    double max = Loadpause.MaxSeconds(MaxLoadPauseSeconds, Loads.Scale(MaxLoadPauseSeconds), JoinedInGame());
                    if (_now - _loadEpisodeStart > max + Playreport_StallSlack) { seconds = _now - _loadEpisodeStart; return "loading pause"; }
                }
            }
            catch (Exception) { }
            return "";
        }
        const double Playreport_StallSlack = 60;

        JoinFacts HostJoinFacts()
        {
            return new JoinFacts { Game = _game.GameVersion ?? "", Mod = (_game.ModVersion ?? "").Trim(), Os = LocalOs ?? "", Build = LocalBuild ?? "", Dlcs = _game.Dlcs ?? new List<string>(), Switches = BothSwitchesNow() };
        }

        static JoinFacts JoinerFacts(Message hello)
        {
            Dictionary<string, string> f = JoinCheck.Decode(hello.JoinFacts);
            string os, sw;
            f.TryGetValue(JoinCheck.OsKey, out os);
            f.TryGetValue(JoinCheck.SwitchesKey, out sw);
            string bd;
            f.TryGetValue(JoinCheck.BuildKey, out bd);
            return new JoinFacts { Game = hello.GameVersion ?? "", Mod = ModVersionOf(hello), Os = os ?? "", Build = bd ?? "", Dlcs = hello.HasFingerprint ? hello.Dlcs : null, Switches = string.IsNullOrEmpty(sw) ? null : sw };
        }

        /// <summary>The refusal, and when there is more to change than its own reason, the whole list.</summary>
        static string RefusalWithChanges(string refusal, List<string> items)
        {
            return items == null || items.Count < 2 ? refusal : refusal + " " + JoinCheck.JoinerLine(items, false);
        }

        /// <summary>Host: puts the list (and a note when the two systems differ) in the window and the log; returns the joiner's line.</summary>
        string TellJoinChanges(string who, Message hello, List<string> items)
        {
            string systems = JoinCheck.SystemsNote(HostJoinFacts(), JoinerFacts(hello), who);
            if (systems != "") _game.Log("Co-op: " + systems);
            string line = JoinCheck.HostLine(who, items);
            if (line == "") return "";
            if (systems != "") line += " (" + systems + ")";
            if (Warnings.Count < 20 && !Warnings.Contains(line)) Warnings.Add(line);
            _game.Log("Co-op: " + line);
            return JoinCheck.JoinerLine(items, true);
        }

        void TellMixedVersions(int conn, PlayerInfo player, Message hello)
        {
            string mine = (_game.ModVersion ?? "").Trim(), theirs = ModVersionOf(hello);
            if (mine == "" || theirs == mine) return;
            NetSend(conn, Protocol.Encode(new Message { Type = MsgType.Game, Text = MixedVersionsTopic, Values = new Dictionary<string, string> { { "host", mine }, { "yours", theirs } } }));
            _game.Log("Co-op: " + player.Name + " runs co-op mod " + ShownVersion(theirs) + ", this host " + mine + " (let in because other versions are allowed): values and messages only one version knows are reported, not corrected");
        }

        // ---------------------------------------------------------------- #394: switches that need both copies
        // Each copy keeps its switches in its own switches.txt. The opt-ins in FeatureSwitches.BothCopies work only when
        // they are the same on the host and the joined copy, so each side sends which of them are on (after Welcome, and
        // again when one changes) and warns when the other's differ. Report only: nothing is switched for the player.

        public const string SwitchesTopic = "session.switches";
        /// <summary>Audit 2026-12-08 A2: the longest both-copies list read (was 400, half of it already used by 20 names; a longer list was dropped without a word).</summary>
        public const int BothSwitchesMaxLength = 4000;
        /// <summary>#394: this copy's both-copies switches that are on (FeatureSwitches.BothCopiesState; tests give each session its own).</summary>
        public Func<string> BothSwitchesState = FeatureSwitches.BothCopiesState;
        /// <summary>#394: the newest line about a difference ("" when none now), and a counter the game layer shows each new one by.</summary>
        public string SwitchNotice { get { return _switchNotice; } private set { _switchNotice = value ?? ""; Notices.Add("switches", value, _now); } }
        string _switchNotice = "";
        public int SwitchNoticeSerial { get; private set; }
        /// <summary>#394: players (host) or the host (client) whose both-copies switches differ from this copy's now.</summary>
        public int SwitchesDiffering { get { string mine = BothSwitchesNow(); return _bothTheirs.Values.Count(t => { var d = FeatureSwitches.BothCopiesDiffer(mine, t); return d != null && d.Count > 0; }); } }
        const string BothSwitchesWarning = "Switches that need both copies differ";
        readonly Dictionary<int, string> _bothTheirs = new Dictionary<int, string>();   // host: player id -> their state; client: HostId -> the host's
        string _bothSent;
        double _bothCheckAt;

        /// <summary>#330 item 8: { this copy's "bp" fact, the host's "bp" fact } from the newest Check before playing; null or "" parts when none ran. Set by PrecheckExchange.</summary>
        public Func<string[]> ContentFacts;

        string BothSwitchesNow() { string s = null; try { s = BothSwitchesState != null ? BothSwitchesState() : null; } catch (Exception) { } return string.IsNullOrEmpty(s) ? "-" : s; }

        void SendBothSwitches(int conn)
        {
            _bothSent = BothSwitchesNow();
            NetSend(conn, Protocol.Encode(new Message { Type = MsgType.Game, Text = SwitchesTopic, Values = new Dictionary<string, string> { { "on", _bothSent } } }));
        }

        /// <summary>Once a second: a switch changed here, so the others are told and the comparisons are made again.</summary>
        void BothSwitchesTick()
        {
            if (_now < _bothCheckAt || (Mode == SessionMode.Client && !_welcomed)) return;
            _bothCheckAt = _now + 1;
            string mine = BothSwitchesNow();
            if (_bothSent == null || mine == _bothSent) return;
            _bothSent = mine;
            string hostState;   // audit A1: a switch changed here during the session: the host's value is taken again
            if (Mode == SessionMode.Client && _bothTheirs.TryGetValue(HostId, out hostState)) { TakeHostSwitches(hostState); mine = BothSwitchesNow(); _bothSent = mine; }
            SendGame(SwitchesTopic, new Dictionary<string, string> { { "on", mine } });
            foreach (KeyValuePair<int, string> kv in _bothTheirs.ToList()) BothSwitchesWarn(kv.Key == HostId && Mode == SessionMode.Client ? "the host" : PlayerName(kv.Key), kv.Value);
        }

        void OnBothSwitches(int from, string who, Dictionary<string, string> v)
        {
            string theirs;
            if (v == null || !v.TryGetValue("on", out theirs) || string.IsNullOrEmpty(theirs) || theirs.Length > BothSwitchesMaxLength) return;
            _bothTheirs[from] = theirs;
            if (Mode == SessionMode.Client && from == HostId) TakeHostSwitches(theirs);
            BothSwitchesWarn(who, theirs);
        }

        /// <summary>Audit 2026-12-08 A1: sets the host's values on this copy (FeatureSwitches.SetHostValues; tests give each
        /// session its own). Null clears them.</summary>
        public Func<Dictionary<string, bool?>, List<string>> ApplyHostSwitches = FeatureSwitches.SetHostValues;
        /// <summary>Audit A1: the must-match switches the host's values changed on this copy this session (name -> host's value).</summary>
        readonly Dictionary<string, bool> _hostSwitchesTaken = new Dictionary<string, bool>(StringComparer.Ordinal);
        public string HostSwitchesTaken { get { return string.Join(",", _hostSwitchesTaken.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + (kv.Value ? "on" : "off")).ToArray()); } }
        const string HostSwitchesWarning = "The host's switches are used for this session:";

        /// <summary>Joined copy, audit A1 (coordinator's call for the owner, 2026-12-08): a must-match switch that differs from the
        /// host's is set to the host's value for this session, in memory only (switches.txt is not changed), and said loudly
        /// in the log and the mod window. A switch blocked on this copy stays off; the difference warning then stays.</summary>
        void TakeHostSwitches(string theirs)
        {
            if (!FeatureSwitches.On(FeatureSwitches.HostSwitches) || ApplyHostSwitches == null) return;
            List<KeyValuePair<string, bool>> differ = FeatureSwitches.BothCopiesDiffer(BothSwitchesNow(), theirs);
            if (differ == null || differ.Count == 0) return;
            var values = differ.ToDictionary(d => d.Key, d => (bool?)!d.Value);   // d.Value: on here, so the host has it off
#if COOP_MUT
            if (Mut.On("host_switches_ignored")) return;   // twin: a must-match switch that differs stays as this copy has it
#endif
            List<string> changed;
            try { changed = ApplyHostSwitches(values) ?? new List<string>(); } catch (Exception ex) { _game.Log("Co-op: could not take the host's switches: " + ex.Message); return; }
            foreach (KeyValuePair<string, bool?> kv in values) _hostSwitchesTaken[kv.Key] = kv.Value == true;   // all, so a blocked one's value is lifted too at the end
            if (changed.Count == 0) return;
            string text = HostSwitchesWarning + " " + string.Join("; ", changed.Select(n => FeatureSwitches.Shown(n) + " " + (values[n] == true ? "on" : "off")).ToArray())
                + " (they differed from this copy's; switches.txt is not changed, and they go back when the session ends).";
            Warnings.RemoveAll(w => w != null && w.StartsWith(HostSwitchesWarning, StringComparison.Ordinal));
            if (Warnings.Count < 20) Warnings.Add(HostSwitchesWarning + " " + HostSwitchesTaken + ".");
            _game.Log("Co-op: WARNING " + text);
            SwitchNotice = text;
            SwitchNoticeSerial++;
            _bothCheckAt = 0;   // tell the host the new state at the next tick
        }

        void DropHostSwitches()
        {
            if (_hostSwitchesTaken.Count == 0) return;
            try { if (ApplyHostSwitches != null) ApplyHostSwitches(_hostSwitchesTaken.Keys.ToDictionary(n => n, n => (bool?)null)); } catch (Exception) { }
            _game.Log("Co-op: this copy's own switches are back (" + HostSwitchesTaken + " were the host's)");
            _hostSwitchesTaken.Clear();
            Warnings.RemoveAll(w => w != null && w.StartsWith(HostSwitchesWarning, StringComparison.Ordinal));
        }

        /// <summary>Puts the warning for one other copy in Warnings (the mod window), the log and SwitchNotice, or takes it out (theirs null or the same).</summary>
        void BothSwitchesWarn(string who, string theirs)
        {
            string tag = BothSwitchesWarning + " from " + who + ":";
            bool had = Warnings.RemoveAll(w => w != null && w.StartsWith(tag, StringComparison.Ordinal)) > 0;
            List<KeyValuePair<string, bool>> differ = theirs == null ? null : FeatureSwitches.BothCopiesDiffer(BothSwitchesNow(), theirs);
            if (differ == null || differ.Count == 0)
            {
                if (had && differ != null) _game.Log("Co-op: the switches that need both copies are the same here and for " + who + " now");
                if (had && SwitchNotice.StartsWith(tag, StringComparison.Ordinal)) SwitchNotice = "";
                return;
            }
            string text = tag + " " + string.Join("; ", differ.Select(d => FeatureSwitches.Shown(d.Key) + " is " + (d.Value ? "on here, off for " + who : "off here, on for " + who)).ToArray())
                + ". Each works only when it is the same on both copies: switch it the same on both (mod window > feature switches).";
            if (Warnings.Count < 20) Warnings.Add(text);
            _game.Log("Co-op: WARNING " + text);
            SwitchNotice = text;
            SwitchNoticeSerial++;
        }

        void OnMixedVersions(Dictionary<string, string> v)
        {
            string host;
            HostModVersion = v != null && v.TryGetValue("host", out host) ? host ?? "" : "";
            MixedVersions = true;
            _game.Log("Co-op: the host runs co-op mod " + ShownVersion(HostModVersion) + ", this copy " + ShownVersion(_game.ModVersion) + " (the host allowed it): state-check values only one version knows are reported, not corrected; messages this version does not know are ignored");
        }

        const int MaxUnknownTopics = 200;
        readonly HashSet<string> _unknownTopics = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Game-message topics no handler of this copy took, this session.</summary>
        public int UnknownTopics { get { return _unknownTopics.Count; } }

        /// <summary>
        /// Called by the game side for a game message none of its handlers took (issue #50). Logs one line per topic
        /// per session, so a message that is dropped because the two copies run different versions leaves a trace.
        /// True when the line was written.
        /// </summary>
        public bool NoteUnknownTopic(string topic, int fromPlayer)
        {
            topic = topic ?? "";
            if (_unknownTopics.Count >= MaxUnknownTopics || !_unknownTopics.Add(topic)) return false;
            _game.Log("Co-op: message '" + (topic.Length > 60 ? topic.Substring(0, 60) + "..." : topic) + "' from " + PlayerName(fromPlayer) + " was not handled by this copy (co-op mod " + ShownVersion(_game.ModVersion) + "): the other copy may run another version; ignored"
                + (_unknownTopics.Count == MaxUnknownTopics ? " (no more of these lines this session)" : ""));
            return true;
        }

        /// <summary>Host: note how a joining player's game differs from this one. Returns the text sent back to them.</summary>
        string Compare(string playerName, Message hello)
        {
            string theirVersion = hello.GameVersion;
            List<string> theirMods = hello.Mods;
            var notes = new List<string>();
            string mine = _game.GameVersion ?? "";
            if (!string.IsNullOrEmpty(theirVersion) && theirVersion != mine)
                notes.Add("game version " + theirVersion + " vs host " + mine + (ReleaseOf(theirVersion) != "" && ReleaseOf(theirVersion) == ReleaseOf(mine) ? " (the same release " + ReleaseOf(mine) + ", e.g. a Mac and a Windows build)" : ""));   // #471
            if (hello.HasFingerprint)
            {
                // Older builds do not send these; then nothing is said about them.
                string myMod = _game.ModVersion ?? "";
                if (hello.ModVersion != myMod) notes.Add("co-op mod " + (hello.ModVersion == "" ? "(unknown)" : hello.ModVersion) + " vs host " + (myMod == "" ? "(unknown)" : myMod));
                var hostDlcs = new HashSet<string>(_game.Dlcs ?? new List<string>());
                var joinDlcs = new HashSet<string>(hello.Dlcs);
                var dlcOnlyHost = hostDlcs.Where(x => !joinDlcs.Contains(x)).OrderBy(x => x, StringComparer.Ordinal).ToList();
                var dlcOnlyJoin = joinDlcs.Where(x => !hostDlcs.Contains(x)).OrderBy(x => x, StringComparer.Ordinal).ToList();
                if (dlcOnlyHost.Count > 0) notes.Add("DLC only the host has: " + string.Join(", ", dlcOnlyHost.ToArray()) + " (on " + playerName + "'s copy: " + DlcRules.Differs(dlcOnlyHost) + ")");
                if (dlcOnlyJoin.Count > 0) notes.Add("DLC only " + playerName + " has: " + string.Join(", ", dlcOnlyJoin.ToArray()) + " (on the host's copy: " + DlcRules.Differs(dlcOnlyJoin) + ")");
            }

            // Issue #43: other mods are matched by id, so one mod at two versions is one note, not two.
            List<string> modNotes = ContentRules.JoinNotes(_game.OtherMods, theirMods, playerName);
            notes.AddRange(modNotes);

            if (notes.Count == 0) return "";
            string text = playerName + " differs from the host - " + string.Join("; ", notes.ToArray()) + ". Expect things to drift apart until these match."
                + (modNotes.Count > 0 ? " 'Check before playing' says whether the two games' content differs." : "");
            if (Warnings.Count < 20) Warnings.Add(text);
            _game.Log("Co-op: " + text);
            return text;
        }

        /// <summary>
        /// Host: why a joiner with this game version may not join, or null. Only the release number counts ("2.1.7b"
        /// in "2.1.7b (build 1234)"): builds of one release for different systems may carry different suffixes, and
        /// those only earn a warning. An unknown version (an older build of the mod sends none) is let in.
        /// </summary>
        string GameVersionRefusal(string playerName, string theirVersion)
        {
            string theirs = ReleaseOf(theirVersion), mine = ReleaseOf(_game.GameVersion);
            if (theirs == "" || mine == "" || theirs == mine) return null;
            return "game version differs (" + playerName + " has " + theirVersion + ", the host has " + _game.GameVersion + "). Saves of one version do not load the same in another: update both games to the same version, then join again.";
        }

        /// <summary>The leading release number of a version string: letters, digits and dots up to the first other character.</summary>
        public static string ReleaseOf(string version)
        {
            if (string.IsNullOrEmpty(version)) return "";
            version = version.Trim();
            int n = 0;
            while (n < version.Length && (char.IsLetterOrDigit(version[n]) || version[n] == '.')) n++;
            return version.Substring(0, n).TrimEnd('.');
        }

        // ---- who paused (thread "whopaused", issue #35, the naming part)
        //
        // Any copy's pause pauses every copy. When a pause change made by another player arrives and changes this
        // copy's game, PauseByNotice says who ("Paused by Host", "Unpaused by P2") and PauseBySerial counts up, so the
        // game layer shows it once on screen. Not said for the host's own loading pause or its end (its note, sent just
        // before, already says why), nor while this copy is out of the game. Why the other copy paused (a key, the game's
        // auto-pause, focus loss) is not in the Pause message; the game's own auto-pause is told separately (#217, below).

        /// <summary>"Paused by Host" / "Unpaused by P2" ("" until a pause change by someone else arrived).</summary>
        public string PauseByNotice { get { return _pauseByNotice; } private set { _pauseByNotice = value ?? ""; Notices.Add("pause", value, _now); } }
        string _pauseByNotice = "";
        /// <summary>Counts each new PauseByNotice (the game layer shows each once).</summary>
        public int PauseBySerial { get; private set; }
        double _pauseByAt = -1000, _loadNoteAt = -1000;

        void NotePauseBy(int playerId, bool paused)
        {
            if (!FeatureSwitches.On(FeatureSwitches.WhoPaused) || !_game.InGame || _game.Paused == paused) return;
            if (_menuPauseOwned && !paused) return;   // #251: this copy stays paused with the host's window; nothing changes here
            if (_now - _loadNoteAt < 3 && !string.IsNullOrEmpty(LoadPauseNotice)) return;   // the host's loading pause or its end: its note says why
            string who = playerId == HostId && Mode == SessionMode.Client ? HostName() : PlayerName(playerId);
            string unit = "";
            bool auto = paused && _autoPauses.Take(playerId, _now, out unit);   // #217 step 2: that copy's game paused itself just before
            PauseByNotice = AutoPauseNotes.Line(paused, who, auto, unit);
            PauseBySerial++;
            _pauseByAt = _now;
            _pauseByPlayer = paused && !auto ? playerId : 0;
            _game.Log("Co-op: " + PauseByNotice);
        }

        // ---- whose auto-pause (#217 step 2)
        //
        // The game's own auto-pause (each copy's settings: engagement, end of round, focus loss ...) pauses every copy
        // through the pause relay, and was then named like a key press. A copy whose game paused itself (GameBridge's
        // postfix on AutoPauseController.Pause) sends AutoPauseTopic just before the Pause message of that change, on
        // the same connection; the host relays it to the other players before it relays the Pause. Either order is
        // taken within AutoPauseNotes.Seconds: the note first makes NotePauseBy say "Paused by Bob's auto-pause"; a note
        // that comes after its pause rewrites that pause's line once.

        /// <summary>A copy's game paused itself (by = player id, who = the character it paused for, may be empty).</summary>
        public const string AutoPauseTopic = "pause.auto";
        readonly AutoPauseNotes _autoPauses = new AutoPauseNotes();
        bool _autoPauseSent;
        int _pauseByPlayer;   // the player the newest "Paused by" line names, while it is not an auto-pause line; 0 otherwise

        /// <summary>From the game layer: this copy's game paused itself (the game's auto-pause). <paramref name="who"/>: the
        /// character it paused for, or "". Sent once per pause change of this copy, and only when that change will be sent.</summary>
        public void NoteOwnAutoPause(string who)
        {
            if (Mode == SessionMode.Offline || _autoPauseSent || _lastPaused || !_game.InGame) return;   // already paused: no Pause message follows
            if (Mode == SessionMode.Client && !_welcomed) return;
            _autoPauseSent = true;
            var v = AutoPauseNotes.Values(LocalId, who);
            if (Mode == SessionMode.Host) ToPlayers(Protocol.Encode(new Message { Type = MsgType.Game, Text = AutoPauseTopic, Values = v }));
            else NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Game, Text = AutoPauseTopic, Values = v }));
            _game.Log("Co-op: this copy's auto-pause paused the game" + (string.IsNullOrEmpty(who) ? "" : " (" + who + ")") + "; the others are told");
        }

        /// <summary>Host: a player's auto-pause note. Noted here and passed on to the other players, named by the sender's id.</summary>
        void RelayAutoPause(int conn, int playerId, string who)
        {
            OnAutoPauseNote(playerId, who);
            ToPlayers(Protocol.Encode(new Message { Type = MsgType.Game, Text = AutoPauseTopic, Values = AutoPauseNotes.Values(playerId, who) }), conn);
        }

        internal void OnAutoPauseNote(int playerId, string who)   // internal: the tests feed the reverse order
        {
            if (playerId < 0 || playerId == LocalId) return;
            // the Pause came first (it should not: same connection, sent after): rewrite its line once
            if (_pauseByPlayer == playerId && _now - _pauseByAt <= AutoPauseNotes.Seconds && FeatureSwitches.On(FeatureSwitches.WhoPaused))
            {
                string name = playerId == HostId && Mode == SessionMode.Client ? HostName() : PlayerName(playerId);
                PauseByNotice = AutoPauseNotes.Line(true, name, true, who);
                PauseBySerial++;
                _pauseByPlayer = 0;
                _game.Log("Co-op: " + PauseByNotice);
                return;
            }
            _autoPauses.Note(playerId, who, _now);
        }

        // ---- hold-to-play speed (#380)
        //
        // The game's "play while held" key (Game.InvertPauseButtonPressed) makes UnpauseController.Tick unpause the
        // game and set TimeController.PlayerTimeScale to 0.6 (1 again on release), every tick. The pause change reaches
        // the others through the pause relay, the speed did not: the holder's copy ran at 60 % and the others at full
        // speed. The game layer now reports this copy's key every frame (NoteOwnHold); the state goes to the others
        // (HoldTopic, through the host, named by the sender's id; repeated every HoldSlow.RefreshSeconds while held and
        // forgotten HoldSlow.ExpireSeconds after the last word), and while another player holds the key HoldScale tells
        // the game layer to run this copy at the same slowed speed. Opt-in switch "holdslow".

        public const string HoldTopic = "pause.hold";
        readonly HoldSlow _hold = new HoldSlow();
        bool _holdSent;
        double _holdSentAt = -1000;

        /// <summary>From the game layer, every frame: whether this copy's player holds the hold-to-play key now.</summary>
        public void NoteOwnHold(bool held)
        {
            if (Mode == SessionMode.Offline || (Mode == SessionMode.Client && !_welcomed)) { _holdSent = false; return; }
            if (!FeatureSwitches.On(FeatureSwitches.HoldSlow)) held = false;   // switched off: a hold already told is ended
            if (held == _holdSent && (!held || _now - _holdSentAt < HoldSlow.RefreshSeconds)) return;
            if (held != _holdSent) _game.Log("Co-op: this player " + (held ? "holds" : "let go of") + " the hold-to-play key; the others are told");
            _holdSent = held;
            _holdSentAt = _now;
            byte[] data = Protocol.Encode(new Message { Type = MsgType.Game, Text = HoldTopic, Values = HoldSlow.Values(LocalId, held) });
            if (Mode == SessionMode.Host) ToPlayers(data);
            else NetSend(_hostConn, data);
        }

        /// <summary>Host: a player's hold note. Noted here and passed on to the other players, named by the sender's id.</summary>
        void RelayHold(int conn, int playerId, bool held)
        {
            NoteHold(playerId, held);
            ToPlayers(Protocol.Encode(new Message { Type = MsgType.Game, Text = HoldTopic, Values = HoldSlow.Values(playerId, held) }), conn);
        }

        void NoteHold(int playerId, bool held)
        {
            if (playerId < 0 || playerId == LocalId) return;
            if (_hold.Note(playerId, held, _now)) _game.Log("Co-op: " + PlayerName(playerId) + (held ? " holds the hold-to-play key: this copy plays at " + HoldSlow.Percent + " speed while they do" : " let go of the hold-to-play key"));
        }

        /// <summary>
        /// For the game layer, after the game's own UnpauseController.Tick: the time scale to set while another player
        /// holds the hold-to-play key (HoldSlow.Scale), or 0 to leave the game's own value.
        /// </summary>
        public float HoldScale
        {
            get { return Mode != SessionMode.Offline && FeatureSwitches.On(FeatureSwitches.HoldSlow) && _hold.AnyOther(LocalId, _now) ? HoldSlow.Scale : 0f; }
        }

        /// <summary>Other players holding the key now (for the bot and the mod window).</summary>
        public int HoldersNow { get { return _hold.Count(LocalId, _now); } }

        // ---- whose gear (thread "gearowner", issue #147)
        //
        // Every copy puts back, once a second, what the owner of a character reported as worn. When that undoes a
        // change made on this copy (the character had matched the owner's list and differs now), GearNotice says whose
        // character it is and GearSerial counts up, at most once per character in GearOwner.Seconds; the game layer
        // shows it when the player had just used the mouse. Display only: what is applied does not change.

        readonly GearOwner _gear = new GearOwner();
        /// <summary>"Valerie is Host's character: only they can change its equipment ..." ("" before the first).</summary>
        public string GearNotice { get; private set; } = "";
        /// <summary>Counts each new GearNotice (the game layer shows each once).</summary>
        public int GearSerial { get; private set; }
        /// <summary>Changes made here to other players' characters that were put back (also when nothing was said).</summary>
        public int GearUndone { get { return _gear.Undone; } }
        double _gearAt = -1000;
        /// <summary>Seconds since the last GearNotice (large when none).</summary>
        public double GearSeconds { get { return _now - _gearAt; } }

        void NoteGearUndo(PartySlot slot, List<string> wanted)
        {
            try
            {
                List<string> here = _game.GetEquipment(slot.UnitId);
                if (here == null || !_gear.Undoes(slot.UnitId, wanted, here)) return;
                if (!FeatureSwitches.On(FeatureSwitches.GearOwner) || !_gear.Due(slot.UnitId, _now)) return;
                int owner = OwnerOf(slot.UnitId);
                GearNotice = GearOwner.Line(slot.Name, owner == HostId && Mode == SessionMode.Client ? HostName() : PlayerName(owner));
                GearSerial++;
                _gearAt = _now;
                _game.Log("Co-op: " + GearNotice);
            }
            catch (Exception ex) { _game.Log("Co-op: could not tell whose equipment was put back: " + ex.Message); }
        }

        string HostName()
        {
            var p = Players == null ? null : Players.FirstOrDefault(x => x.Id == HostId);
            return p != null && !string.IsNullOrEmpty(p.Name) ? p.Name : "the host";
        }

        /// <summary>Seconds since the last PauseByNotice (large when none).</summary>
        public double PauseBySeconds { get { return _now - _pauseByAt; } }

        double _pauseNoteAt = -1000;
        void PauseNote(string text)
        {
            if (_now - _pauseNoteAt < 10) return;
            _pauseNoteAt = _now;
            _game.Log(text);
        }

        /// <summary>Client: log where this game's state differs from the host's summary. Says so again only when the picture changes.</summary>
        void CompareDigest(Dictionary<string, string> host, bool urgent, Message from = null)
        {
            Dictionary<string, string> mine = SampleDigest();
            var unsettled = UnsettledKeys(host, mine, from);
            var differences = new List<string>();
            var storyKeys = new List<string>();
            bool storyDiffers = false;
            var notes = new List<string>();
            int checkedValues = 0;
            foreach (var kv in host)
            {
                string here;
#if COOP_MUT
                if (!Mut.On("digest_report_only_counted"))   // twin: report-only values count as differences
#endif
                if (IsReportOnly(kv.Key))
                {
                    // Report-only: shown with both values, never a difference, never a reload.
                    if (!mine.TryGetValue(kv.Key, out here)) here = "(none)";
                    if (here != kv.Value) notes.Add(kv.Key + ": host=" + kv.Value + " here=" + here);
                    continue;
                }
#if COOP_MUT
                if (!Mut.On("digest_menu_pause_judged"))   // twin: the menu pause counts as a paused difference
#endif
                if (kv.Key == "paused" && _menuPauseOwned)
                {
                    // #251: this copy paused itself because the host's world stands still in a full-screen window (the rest
                    // camp, the inventory, ...), which the host's game does not count as paused. Not a difference: on the
                    // PC (2026-12-08, camp-ask) it failed the state check, asked for catch-ups and wrote difference reports.
                    if (!mine.TryGetValue(kv.Key, out here)) here = "(none)";
                    if (here != kv.Value) notes.Add(kv.Key + ": host=" + kv.Value + " here=" + here + " (paused with the host's window)");
                    continue;
                }
#if COOP_MUT
                if (!Mut.On("digest_unsettled_judged"))   // twin: a value that just changed is judged at once
#endif
                if (unsettled.Contains(kv.Key)) continue;   // changed too recently on one side to judge (see UnsettledKeys)
                if (MixedVersions && !mine.ContainsKey(kv.Key))
                {
                    // Issue #50: another mod version was let in. A value only the host's version knows cannot be made
                    // equal here, so it is shown and never counted (no catch-up, no save asked for).
                    notes.Add(kv.Key + ": host=" + kv.Value + " here=(none)");
                    continue;
                }
                checkedValues++;
#if COOP_MUT
                if (Mut.On("digest_missing_key_ignored") && !mine.ContainsKey(kv.Key)) continue;   // twin: a value missing here is not a difference
#endif
                if (!mine.TryGetValue(kv.Key, out here)) differences.Add(kv.Key + ": host=" + kv.Value + " here=(none)");
                else if (here != kv.Value && !CloseEnough(kv.Key, kv.Value, here)) differences.Add(kv.Key + ": host=" + kv.Value + " here=" + here);
                else continue;
                if (kv.Key.StartsWith(StoryPrefix)) { storyDiffers = true; storyKeys.Add(kv.Key); }
            }
            _repairHostDigest = host;
            VerifyRepairs(host, mine, unsettled, storyKeys);   // #483: corrections in place count only when they took

            // Story state (quests, flags, who is in the party, levels, the calendar) cannot be patched piece by
            // piece, so a difference there is settled by loading the host's save - but only when it is real, has
            // lasted (unless the host says something just happened), and this game is not fresh from a loading screen.
            _storyDiffStreak = storyDiffers ? _storyDiffStreak + 1 : 0;
            // soak 2026-12-08 (fuzz seed 12001552, 4 players): a reload that brought every story value it was asked for
            // was not fruitless, even when the host's story moved on while this copy loaded (a busy host, other players'
            // orders during the load). Only reloads that leave the asked difference in place count towards the cap;
            // before, three such reloads in a row with no clean check between them stopped automatic reloads for good.
            if (storyDiffers && _askedStory != null && _fruitlessReloads > 0 && _fruitlessReloads <= MaxFruitlessReloads
#if COOP_MUT
                && !Mut.On("digest_progress_fruitless")   // twin: a reload that brought what was asked still counts as fruitless
#endif
                && _askedStory.All(kv => { string now; return mine.TryGetValue(kv.Key, out now) && now == kv.Value; }))
            { _fruitlessReloads = 0; _askedStory = null; }
            if (!storyDiffers) { _fruitlessReloads = 0; _askedStory = null; _stuckStory = null; ResetRepair(); if (_saveProblemIsLoad) { SaveStoreProblem = null; _saveProblemIsLoad = false; _saveProblemSaid = false; } }   // #105: in step again (loaded by hand)
            // Thread "catch up after time skips" (switch "rearm", src/Rearm.cs): a story key that differs now and was not
            // among the stopped asks is a new difference (a time skip, a kingdom day): fresh tries, in place first.
            if (storyDiffers && _fruitlessReloads > MaxFruitlessReloads && _askedStory != null && FeatureSwitches.On(FeatureSwitches.Rearm)
#if COOP_MUT
                && !Mut.On("rearm_never")   // twin: automatic reloads stay stopped whatever differs later
#endif
                )
            {
                var stuck = new HashSet<string>(_askedStory.Keys, StringComparer.Ordinal);
                if (_stuckStory != null) stuck.UnionWith(_stuckStory);
                List<string> fresh = Rearm.NewKeys(stuck, storyKeys);
                if (fresh.Count > 0)
                {
                    string line = Rearm.Line(fresh, stuck);
                    _stuckStory = stuck;
                    _game.Log(line);
                    SaveNotice = "A new difference from the host's game: trying to catch up again.";
                    Guards.Record("save.ask", "story", "automatic reloads started again for a new difference (" + string.Join(", ", fresh.ToArray()) + ")");
                    _fruitlessReloads = 0; _askedStory = null; ResetRepair();
                    Rearms++;
                }
            }
#if COOP_MUT
            if (Mut.On("digest_story_no_streak") && storyDiffers) _storyDiffStreak = 2;   // twin: one story difference asks for a save at once
#endif
            // Fourth review pass: after a re-arm, once only the keys reloads already could not cure still differ, stop
            // again at once. Before, every new host story change after the first stop cost three more reloads (and with
            // "readyonce" three fresh host saves) because the count started from zero.
            if (storyDiffers && _stuckStory != null && _fruitlessReloads <= MaxFruitlessReloads && storyKeys.All(_stuckStory.Contains)
#if COOP_MUT
                && !Mut.On("rearm_restarts_count")   // twin: a re-armed copy gets three fresh tries for the old difference too
#endif
                )
            {
                _fruitlessReloads = MaxFruitlessReloads + 1;
                _askedStory = storyKeys.Where(host.ContainsKey).ToDictionary(k => k, k => host[k]);
                _game.Log("Co-op: the new story difference is caught up; only " + string.Join(", ", storyKeys.ToArray()) + " still differ" + (storyKeys.Count == 1 ? "s" : "") + ", which reloads did not cure before; automatic reloads stop again");
            }
            bool kingdomHeld = KingdomHold(storyDiffers, storyKeys);   // #268
            if (storyDiffers && !kingdomHeld && AutoLoadSaves && (urgent || _storyDiffStreak >= 2) && _now - _arrivedAt >= ClientSettle && !ReceivingSave && _now >= _resyncAnswerDue && SaveStoreProblem == null
                && !TryRepair(storyKeys) && Guards.Allow("save.ask"))
            {
                _storyDiffStreak = 0;
                _resyncAnswerDue = _now + ResyncAnswerSeconds;   // one request at a time: give the host's save time to be made and arrive
                _arrivedAt = _now;   // do not ask again until this one has had time to arrive and load
#if COOP_MUT
                if (Mut.On("digest_no_fruitless_cap")) _fruitlessReloads = 0;   // twin: reloads that change nothing go on for ever
#endif
                if (_fruitlessReloads >= MaxFruitlessReloads)
                {
                    // Loading the host's save has not removed the difference. Asking again would only loop.
                    if (_fruitlessReloads == MaxFruitlessReloads)
                    {
                        _fruitlessReloads++;
                        SaveNotice = "Still out of step with the host after " + MaxFruitlessReloads + " reloads. Not reloading again automatically; use the button if needed.";
                        _game.Log(SaveNotice);
                        Guards.Record("save.ask", "story", "still out of step after " + MaxFruitlessReloads + " reloads of the host's save; automatic reloads stopped (MaxFruitlessReloads)");
                    }
                }
                else
                {
                    _fruitlessReloads++;
                    StoryResyncs++;
                    _askedStory = storyKeys.Where(host.ContainsKey).ToDictionary(k => k, k => host[k]);
                    StoryFixes.FellBack(storyKeys);
                    _repairVerify.Clear();   // #483: the host's save decides now, not the correction in place
                    // PR 749 game run: the save settles the differences refused in place; a later difference of the same
                    // key is tried in place again (before, a refusal held until a fully clean check: 13 saves in a row)
                    _repairRefused.Clear(); _repairFirstAt = -1;   // tries are kept: a key that stays different after its corrections still goes to the save
                    _game.Log("Story state differs from the host's; asking for its save (" + _fruitlessReloads + " of " + MaxFruitlessReloads + " before giving up)");
                    RecoverReport("a save was asked for: story state differs (" + string.Join(", ", storyKeys.ToArray()) + ")", host, mine);
                    NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Resync }));
                    NoteSaveAsk(Saveasks.StoryCause(storyKeys));   // #430 step 0
                }
            }
            foreach (var kv in mine)
                if (!host.ContainsKey(kv.Key))
                {
                    if (IsReportOnly(kv.Key)) { if (kv.Value != "0" && kv.Value != "") notes.Add(kv.Key + ": host=(none) here=" + kv.Value); }   // client-only counts: worth a note only when not zero
                    else if (MixedVersions) { if (!unsettled.Contains(kv.Key)) notes.Add(kv.Key + ": host=(none) here=" + kv.Value); }   // issue #50: only this version knows it
                    else if (!unsettled.Contains(kv.Key)) differences.Add(kv.Key + ": host=(none) here=" + kv.Value);
                }
            NoteReportOnly(notes);

            string report = differences.Count == 0
                ? "State check: in step with the host (" + checkedValues + " values" + (unsettled.Count > 0 ? ", " + unsettled.Count + " still settling" : "") + ")"
                : "State check: " + differences.Count + " of " + checkedValues + " values differ" + (unsettled.Count > 0 ? " (" + unsettled.Count + " still settling)" : "") + " in " + Digestbuckets.Summary(differences) + " - " + string.Join("; ", differences.Take(25).ToArray()) + (differences.Count > 25 ? "; ..." : "");
            LastStateCheck = report;
            Blackbox.Note(_net, "statecheck", report);   // thread "blackbox"
            StateChecksDone++; if (differences.Count > 0) StateChecksDiffering++;
            RecoverAfterCheck(host, mine, differences);
            if (StateChecked != null) StateChecked(report);
            if (report == _lastDigestReport) return;
            _lastDigestReport = report;
            _game.Log(report);
        }

        // ---- report-only state values
        // A digest key that starts with "info." is shown, with both values, but is never counted as a difference,
        // never fails a state check and never asks for a save: it is for values no live correction can make equal
        // (units that exist on one copy only, a buff the game refuses here, the kingdom day while clocks differ).
        public const string ReportOnlyPrefix = "info.";
        const double NoteRepeatSeconds = 60;
        readonly Dictionary<string, KeyValuePair<string, double>> _notesLogged = new Dictionary<string, KeyValuePair<string, double>>();
        /// <summary>Client: the report-only values that differed in the latest state check ("" when none).</summary>
        public string LastStateNotes { get; private set; } = "";

        public static bool IsReportOnly(string key) { return key.StartsWith(ReportOnlyPrefix, StringComparison.Ordinal) || FeatureSwitches.KeyOff(key); }   // switches: keys of a part switched off

        /// <summary>
        /// Logs each report-only difference once it has been the same in two checks in a row (a value caught in
        /// passing is not worth a line), again only when its values change, and at most once a minute per key.
        /// </summary>
        void NoteReportOnly(List<string> notes)
        {
            LastStateNotes = string.Join("; ", notes.ToArray());
            var seen = new HashSet<string>(notes);
            foreach (string note in notes)
            {
                if (!_notesBefore.Contains(note)) continue;
                string key = note.Substring(0, note.IndexOf(':'));
                KeyValuePair<string, double> last;
                if (_notesLogged.TryGetValue(key, out last) && (last.Key == note || _now - last.Value < NoteRepeatSeconds)) continue;
                _notesLogged[key] = new KeyValuePair<string, double>(note, _now);
                _game.Log("State check note (report only, never reloads): " + note);
            }
            _notesBefore = seen;
        }
        HashSet<string> _notesBefore = new HashSet<string>();

        // ---------------------------------------------------------------- story repair in place

        void ResetRepair()
        {
            _repairTries.Clear(); _repairRefused.Clear(); _repairAskDue = 0; _repairFirstAt = -1; _repairLastSaid = "";
            _repairVerify.Clear();
        }

        /// <summary>
        /// Client, at each state check: the keys corrected in place since the last check are judged now. In step: done
        /// (counted). Still different: the correction did not take (counted as such, said with both values); the usual
        /// tries and the fallback to the host's save go on as before. A key not compared this time waits.
        /// </summary>
        void VerifyRepairs(Dictionary<string, string> host, Dictionary<string, string> mine, HashSet<string> unsettled, List<string> storyKeys)
        {
            if (_repairVerify.Count == 0) return;
            foreach (string key in _repairVerify.ToList())
            {
                if (unsettled.Contains(key)) continue;   // not judged this time (a request on its way)
                _repairVerify.Remove(key);
                string hv, mv;
                if (!host.TryGetValue(key, out hv)) continue;   // the host no longer sends it: nothing to judge
                if (!storyKeys.Contains(key)) { StoryFixes.Done(new[] { key }); _game.Log("Co-op: " + key + " is in step after the correction in place"); continue; }
                mine.TryGetValue(key, out mv);
                StoryFixes.Unverified(new[] { key });
                _game.Log("Co-op: " + key + " was corrected in place but still differs (host=" + hv + " here=" + (mv ?? "(none)") + ")");
            }
        }

        /// <summary>Client: say a repair line once per distinct text, so a check every five seconds does not flood the log.</summary>
        void RepairSay(string text) { if (text == _repairLastSaid) return; _repairLastSaid = text; _game.Log(text); }

        /// <summary>
        /// Client, when story keys differ and a save would otherwise be asked for: ask the host for the detail behind
        /// them instead. True while an in-place repair is being tried (no save is asked for this time); false to fall
        /// back to loading the host's save. Never delays a "stuck" request (RequestResync), which does not come here.
        /// </summary>
        bool TryRepair(List<string> keys)
        {
            var repair = _game as IStoryRepair;
            if (!RepairInPlace || !FeatureSwitches.On(FeatureSwitches.Repair) || repair == null || keys.Count == 0 || Mode != SessionMode.Client || !_welcomed) return false;
            ICollection<string> patchable;
            try { patchable = repair.PatchableStoryKeys; } catch (Exception ex) { _game.Log("Co-op: story repair unavailable: " + ex.Message); return false; }
            keys.Sort(StringComparer.Ordinal);
            string joined = string.Join(",", keys.ToArray());
            var cannot = keys.Where(k => patchable == null || !patchable.Contains(k) || _repairRefused.Contains(k)).ToList();
#if COOP_MUT
            if (Mut.On("repair_refused_retried")) cannot = keys.Where(k => patchable == null || !patchable.Contains(k)).ToList();   // twin: a key refused before is tried in place again
#endif
            if (cannot.Count > 0)
            {
                RepairSay("Co-op: " + string.Join(", ", cannot.ToArray()) + " cannot be corrected in place; loading the host's save instead");
                _repairAskDue = 0;   // a late answer is not applied on top of the save
                return false;
            }
            var spent = keys.Where(k => { int n; return _repairTries.TryGetValue(k, out n) && n >= MaxRepairTries; }).ToList();
            if (spent.Count > 0 || (_repairFirstAt >= 0 && _now - _repairFirstAt >= RepairGiveUpSeconds))
            {
                RepairSay("Co-op: " + string.Join(", ", (spent.Count > 0 ? spent : keys).ToArray()) + " still differs after " + MaxRepairTries + " corrections in place; loading the host's save instead");
                _repairAskDue = 0;
                return false;
            }
            if (_now < _repairAskDue) return true;   // one request at a time: the last ask may still be answered
            if (!Guards.Allow("repair.ask")) return false;   // guard: paused, the host's save as before
            foreach (string k in keys) { int n; _repairTries.TryGetValue(k, out n); _repairTries[k] = n + 1; }
            if (_repairFirstAt < 0) _repairFirstAt = _now;
            _repairAskDue = _now + LagAllowance(RepairAnswerSeconds, 2, 16);
            StoryRepairsAsked++;
            StoryFixes.Tried(keys);
            int attempt = keys.Max(k => _repairTries[k]);
            _game.Log("Co-op: story state differs (" + joined + "); asking the host for the detail to correct it in place (try " + attempt + " of " + MaxRepairTries + ")");
            _repairLastSaid = "";
            NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Game, Text = RepairAskTopic, Values = new Dictionary<string, string> { { "keys", joined } } }));
            return true;
        }

        static List<string> RepairKeys(Dictionary<string, string> v)
        {
            string text; if (v == null || !v.TryGetValue("keys", out text) || string.IsNullOrEmpty(text)) return new List<string>();
            return text.Split(',').Where(k => k.StartsWith(StoryPrefix)).Distinct().ToList();
        }

        /// <summary>Host: answer one client's repair.ask with the detail behind the keys it names, to that client only.</summary>
        void AnswerRepair(int conn, PlayerInfo player, Dictionary<string, string> v)
        {
            List<string> keys = RepairKeys(v);
            double last;
            if (keys.Count == 0 || (_repairAnsweredAt.TryGetValue(player.Id, out last) && _now - last < RepairAnswerGapSeconds)) return;
            _repairAnsweredAt[player.Id] = _now;
            var answer = new Dictionary<string, string>();
            var repair = _game as IStoryRepair;
            if (repair == null) answer["none"] = "1";
            else if (!_game.InGame || _game.StoryBusy) answer["busy"] = "1";
            else
            {
                // One key at a time, so that a key too big for one game message (Protocol reads at most 5000 values)
                // is left out and named, instead of making the whole message unreadable.
                var tooBig = new List<string>();
                foreach (string key in keys)
                {
                    Dictionary<string, string> part;
                    try { part = repair.GetStoryDetail(new List<string> { key }) ?? new Dictionary<string, string>(); }
                    catch (Exception ex) { _game.Log("Co-op: could not collect story detail (" + key + ") for " + player.Name + ": " + ex.Message); tooBig.Add(key); continue; }
                    if (answer.Count + part.Count > MaxRepairValues) { tooBig.Add(key); continue; }
                    foreach (var kv in part) answer[kv.Key] = kv.Value;
                }
                if (tooBig.Count > 0) answer["refuse"] = string.Join(",", tooBig.ToArray());
            }
            answer["keys"] = string.Join(",", keys.ToArray());
            _game.Log("Co-op: " + player.Name + " asked for story detail (" + answer["keys"] + "); " + (answer.ContainsKey("none") ? "none to give" : answer.ContainsKey("busy") ? "busy, try again later" : "sent " + (answer.Count - 1) + " values"));
            NetSend(conn, Protocol.Encode(new Message { Type = MsgType.Game, Text = RepairDataTopic, Values = answer }));
        }

        /// <summary>Client: the host's detail arrived. Apply it in place; keys refused here go straight to a save next time.</summary>
        void OnRepairData(Dictionary<string, string> v)
        {
#if COOP_MUT
            if (!Mut.On("repair_late_answer_applied"))   // twin: an answer nobody waits for is applied
#endif
            if (_repairAskDue == 0) return;   // not asked for (or already given up): ignore
            _repairAskDue = 0;                // answered: the next check may ask again or fall back
            List<string> keys = RepairKeys(v);
            var repair = _game as IStoryRepair;
            if (keys.Count == 0 || repair == null) return;
            if (v.ContainsKey("none"))
            {
                foreach (string k in keys) _repairRefused.Add(k);
                _game.Log("Co-op: the host cannot describe " + string.Join(", ", keys.ToArray()) + "; loading its save instead at the next check");
                return;
            }
            string hostRefused;
            if (v.TryGetValue("refuse", out hostRefused) && !string.IsNullOrEmpty(hostRefused))
                foreach (string k in hostRefused.Split(',')) if (keys.Contains(k)) { _repairRefused.Add(k); _game.Log("Co-op: the host could not send the detail for " + k + "; loading its save instead at the next check"); }
            keys = keys.Where(k => !_repairRefused.Contains(k)).ToList();
            if (keys.Count == 0) return;
            if (v.ContainsKey("busy")) { _game.Log("Co-op: the host is busy (conversation or loading); story correction postponed"); return; }
            if (!_game.InGame || _game.StoryBusy || AreaMismatch || ReceivingSave) { _game.Log("Co-op: story correction skipped (this copy is busy, in another area or receiving a save)"); return; }
            ICollection<string> refused;
            try { refused = repair.ApplyStoryDetail(keys, v) ?? new List<string>(); }
            catch (Exception ex) { _game.Log("Co-op: story correction failed: " + ex); refused = keys; }
            foreach (string k in refused) _repairRefused.Add(k);
            StoryRepairsApplied++;
            var applied = keys.Where(k => !refused.Contains(k)).ToArray();
            StoryFixes.Applied(applied);
            // #483: "applied" is the game layer's word; done is what the state check sees. Compare at once with the host's
            // last summary; what still differs is judged again at the next check (VerifyRepairs).
            var inStep = new List<string>(); var notYet = new List<string>();
            Dictionary<string, string> now = null;
            if (applied.Length > 0)
                try { now = _game.GetDigest(); } catch (Exception ex) { _game.Log("Co-op: could not check the correction in place: " + ex.Message); }
            foreach (string k in applied)
            {
                string hv, mv;
                if (now != null && _repairHostDigest != null && _repairHostDigest.TryGetValue(k, out hv) && now.TryGetValue(k, out mv) && (mv == hv || CloseEnough(k, hv, mv))) { inStep.Add(k); _repairVerify.Remove(k); _repairTries.Remove(k); }   // a correction that took: the key is not stubborn (PR 749: a kingdom corrected every day spent its tries without a clean check)
                else { notYet.Add(k); _repairVerify.Add(k); }
            }
            if (inStep.Count > 0 && notYet.Count == 0 && _repairVerify.Count == 0) _repairFirstAt = -1;   // all took: the 30 s give-up starts again with the next difference
            StoryFixes.Done(inStep);
            _game.Log("Co-op: story corrected in place from the host's detail: " + (inStep.Count == 0 ? "nothing" : string.Join(", ", inStep.ToArray()))
                + (notYet.Count == 0 ? "" : "; applied but not yet in step: " + string.Join(", ", notYet.Select(k => k + " (host=" + Val(_repairHostDigest, k) + " here=" + Val(now, k) + ")").ToArray()) + ", looked at again at the next check")
                + (refused.Count == 0 ? "" : "; refused here, so the host's save will be loaded: " + string.Join(", ", refused.ToArray())));
        }

        static string Val(Dictionary<string, string> d, string key) { string v; return d != null && d.TryGetValue(key, out v) ? v : "(none)"; }

        /// <summary>Positions are never identical on two machines; anything within three metres counts as the same place.</summary>
        static bool CloseEnough(string key, string a, string b)
        {
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            if (key == Mapkey.Key) return Mapkey.Same(a, b);   // #214: off the map or travelling is not comparable
            if (Restdrift.IsStoryKey(key)) return Restdrift.Same(key, a, b);   // thread "restdrift": encounter times within an hour
            if (key.EndsWith(".hours"))
            {
                // Each machine runs its own clock; within an hour is the same time of day.
                double ha, hb;
                return double.TryParse(a, System.Globalization.NumberStyles.Float, invariant, out ha) && double.TryParse(b, System.Globalization.NumberStyles.Float, invariant, out hb) && Math.Abs(ha - hb) <= 1.0;
            }
            if (!key.EndsWith(".pos")) return false;
            string[] pa = a.Split(','), pb = b.Split(',');
            float ax, az, bx, bz;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (pa.Length != 2 || pb.Length != 2 ||
                !float.TryParse(pa[0], System.Globalization.NumberStyles.Float, inv, out ax) || !float.TryParse(pa[1], System.Globalization.NumberStyles.Float, inv, out az) ||
                !float.TryParse(pb[0], System.Globalization.NumberStyles.Float, inv, out bx) || !float.TryParse(pb[1], System.Globalization.NumberStyles.Float, inv, out bz)) return false;
            // A little over the 4 m the host's corrections allow before moving a unit, or a unit resting 3-4 m off would
            // be reported as different for ever without ever being corrected (seen in a long fight).
            return (ax - bx) * (ax - bx) + (az - bz) * (az - bz) <= 4.5f * 4.5f;
        }

        // ---------------------------------------------------------------- test bot plumbing

        /// <summary>Send a bot message: from a client to the host, or from the host to every client.</summary>
        public void SendBot(string text)
        {
            if (Mode == SessionMode.Offline || _net == null) return;
            var data = Protocol.Encode(new Message { Type = MsgType.Bot, Text = text });
            Blackbox.Input(_net, data);   // thread "blackbox"
            if (Mode == SessionMode.Host) ToPlayers(data);
            else if (_welcomed) NetSend(_hostConn, data);
        }

        /// <summary>Host: send the state summary now, without waiting for the five-second tick.</summary>
        /// <summary>The game layer saw a story change on the host: send the next state check as urgent.</summary>
        public void MarkStoryChanged() { if (Mode == SessionMode.Host && _kingdomFrom == null) _digestUrgent = true; }   // #268: a kingdom click in the kingdom screens is said once, on the way back
        public void SendDigestNow() { _digestUrgent = false; _digestTimer = DigestInterval; }

        public bool Welcomed { get { return _welcomed; } }
        /// <summary>How many Welcomes this copy has had since it started: a rejoin counts one more, even when seats give it its old id back.</summary>
        public int WelcomeCount { get; private set; }
        public int PlayerCount { get { return Players.Count; } }
        /// <summary>Host: players let in this session, counted up and never down. Senders that send everything again to
        /// a newcomer compare it, not PlayerCount: with 3+ players one can leave and another join between two ticks.</summary>
        public int Arrivals { get; private set; }
        /// <summary>Host: players back in the game after loading a save this host sent, counted up and never down.</summary>
        public int LoadedArrivals { get; private set; }
        /// <summary>
        /// Host: the count a full resend "on arrival" compares (lesson 8 backstops). Fourth review pass: Arrivals goes up
        /// at the Hello, before the newcomer has loaded the host's save, so a resend made then reached a copy still in the
        /// loading screen, which drops it (toggles, weapon sets), and the player waited for the periodic resend. This
        /// moves again when that player is in the game after the load, and after every later load of a joined copy.
        /// </summary>
        public int ResendPoint { get { return Arrivals + LoadedArrivals; } }
        /// <summary>#156: entries in all of this session's own tables (the soak's mod.table_entries).</summary>
        public int TableEntries() { return ModTables.Entries(this); }

        // ---------------------------------------------------------------- markers and clocks across copies (#260)
        //
        // Two computers' logs must line up after a session. A marker pressed on any copy is written into every copy's
        // log under one name, "<player id>-<number>" (the presser's id; the host is 0), with the presser's UTC time and
        // this copy's, so the same moment can be found in both logs and the clock difference read off. Offline, or
        // before this copy is let in, the marker is the plain number and stays here. After joining, the client and the
        // host swap one clock reading each (log.clock) and log the difference between their UTC clocks. The text log
        // itself says its UTC offset at the top of each part (Logfile.ZoneLine). No player names (#79): ids only.

        public const string MarkTopic = "log.mark", ClockTopic = "log.clock";
        /// <summary>Tests: the UTC wall clock for markers and the clock exchange (null: DateTime.UtcNow).</summary>
        public Func<DateTime> UtcClock;
        /// <summary>The name of the marker written last here (pressed here or on another copy), e.g. "2-3"; null before any.</summary>
        public string LastMarker { get; private set; }
        int _markers;
        static readonly long EpochTicks = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks;

        long UtcMs()
        {
            DateTime now;
            Func<DateTime> c = UtcClock;
            try { now = c != null ? c() : DateTime.UtcNow; } catch (Exception) { now = DateTime.UtcNow; }
            return (now.ToUniversalTime().Ticks - EpochTicks) / TimeSpan.TicksPerMillisecond;
        }

        /// <summary>"23:40:12.345Z" for milliseconds since 1970 (UTC).</summary>
        public static string UtcText(long ms)
        {
            try { return new DateTime(EpochTicks + ms * TimeSpan.TicksPerMillisecond, DateTimeKind.Utc).ToString("HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture) + "Z"; }
            catch (ArgumentOutOfRangeException) { return "?"; }
        }

        /// <summary>A marker's name in every log: "<player id>-<number>", or the plain number for one that stays on this copy.</summary>
        public static string MarkerName(int playerId, int number)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return playerId < 0 ? number.ToString(inv) : playerId.ToString(inv) + "-" + number.ToString(inv);
        }

        /// <summary>"+0.123 s" / "-1.500 s": signed seconds, the same on every machine.</summary>
        public static string SignedSecs(double seconds) { return seconds.ToString("+0.000;-0.000;0.000", System.Globalization.CultureInfo.InvariantCulture) + " s"; }

        static long ValueLong(Dictionary<string, string> v, string key, long fallback)
        {
            string text; long n;
            if (v == null || !v.TryGetValue(key, out text) || !long.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n)) return fallback;
            return n;
        }

        /// <summary>Write a marker to the log, so the person testing can say "after marker 2-3 I looted the chest". In a
        /// session it is sent to the other copies too and lands in every log with the same name (#260).</summary>
        public int AddMarker()
        {
            _markers++;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            bool shared = _net != null && (Mode == SessionMode.Host || (Mode == SessionMode.Client && _welcomed && LocalId >= 0));
            int by = shared ? LocalId : -1;
            long ms = UtcMs();
            LastMarker = MarkerName(by, _markers);
            _game.Log("=== MARKER " + LastMarker + " === (pressed here at " + UtcText(ms) + "; " + Mode + ", " + Status + ")");
            if (shared)
            {
                var v = new Dictionary<string, string> { { "by", by.ToString(inv) }, { "n", _markers.ToString(inv) }, { "utc", ms.ToString(inv) } };
                byte[] data = Protocol.Encode(new Message { Type = MsgType.Game, Text = MarkTopic, Values = v });
                if (Mode == SessionMode.Host) ToPlayers(data);
                else NetSend(_hostConn, data);
            }
            return _markers;
        }

        /// <summary>A marker pressed on another copy. Host: from a player (named by the connection, not by what it says),
        /// written here and passed on to the other players. Client: from the host, for the host or another player.</summary>
        void OnMarkMessage(Dictionary<string, string> v, int fromPlayer, int fromConn)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            int by = Mode == SessionMode.Host ? fromPlayer : (int)Math.Max(-1, Math.Min(int.MaxValue, ValueLong(v, "by", -1)));
            long n = ValueLong(v, "n", -1), at = ValueLong(v, "utc", long.MinValue);
            if (by < 0 || n < 1 || n > int.MaxValue) return;
            long here = UtcMs();
            LastMarker = MarkerName(by, (int)n);
            _game.Log("=== MARKER " + LastMarker + " === (pressed by player " + by.ToString(inv) + (at == long.MinValue ? "" : " at " + UtcText(at) + " on its clock") + ", " + UtcText(here) + " here"
                + (RoundTripSeconds >= 0 ? "; round trip " + Math.Round(RoundTripSeconds * 1000).ToString(inv) + " ms" : "") + ")");
            if (Mode == SessionMode.Host)
            {
                var relay = new Dictionary<string, string> { { "by", by.ToString(inv) }, { "n", n.ToString(inv) } };
                if (at != long.MinValue) relay["utc"] = at.ToString(inv);
                ToPlayers(Protocol.Encode(new Message { Type = MsgType.Game, Text = MarkTopic, Values = relay }), fromConn);
            }
        }

        /// <summary>Client, once let in: ask for the host's clock reading.</summary>
        void SendClockAsk()
        {
            var v = new Dictionary<string, string> { { "t0", UtcMs().ToString(System.Globalization.CultureInfo.InvariantCulture) } };
            NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Game, Text = ClockTopic, Values = v }));
        }

        /// <summary>Host: a player's clock reading; answered with the host's. Logged with the one-way difference
        /// (which includes the delay on the way). Client: the answer; the offset is worked out as NTP does it.</summary>
        void OnClockMessage(Dictionary<string, string> v, int fromPlayer, int fromConn)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            long t0 = ValueLong(v, "t0", long.MinValue), t1 = ValueLong(v, "t1", long.MinValue), now = UtcMs();
            if (t0 == long.MinValue) return;
            if (Mode == SessionMode.Host)
            {
                _game.Log("Co-op: clocks: player " + fromPlayer.ToString(inv) + "'s UTC clock read " + UtcText(t0) + " when it asked, " + UtcText(now) + " here on arrival (" + SignedSecs((now - t0) / 1000.0) + ", the delay on the way included)");
                var answer = new Dictionary<string, string> { { "t0", t0.ToString(inv) }, { "t1", now.ToString(inv) } };
                NetSend(fromConn, Protocol.Encode(new Message { Type = MsgType.Game, Text = ClockTopic, Values = answer }));
                return;
            }
            if (t1 == long.MinValue) return;
            double offset, rtt;
            ClockOffset(t0, t1, now, out offset, out rtt);
            _game.Log("Co-op: clocks: the host's UTC clock is " + SignedSecs(offset) + " from this copy's (measured over a " + Math.Round(rtt * 1000).ToString(inv) + " ms round trip); host log time = this log's time " + SignedSecs(offset) + " + the difference in UTC offsets");
        }

        /// <summary>NTP's rule for one exchange: asked at t0 (here), answered at t1 (there), answer back at t2 (here), all in
        /// ms. Offset in seconds is "there minus here"; the round trip is t2 - t0 (seconds, never negative).</summary>
        public static void ClockOffset(long t0, long t1, long t2, out double offset, out double roundTrip)
        {
            offset = (t1 - (t0 + t2) / 2.0) / 1000.0;
            roundTrip = Math.Max(0, t2 - t0) / 1000.0;
        }

        /// <summary>Client: ask the host for a fresh save because this game has drifted.</summary>
        /// <param name="stuck">This copy cannot play on at all (for example its own game-over screen): the host may send
        /// the newest existing save if it cannot make a fresh one now.</param>
        /// <param name="byHand">The player pressed the button (#112). Only then is a request sent after the last save could
        /// not be stored or loaded here; the game layer's own requests (game over, level-up, cutscene) are not.</param>
        /// <param name="cause">#430 step 0: why, for the save-ask count ("levelup-refused", "load-blocked", ...); null: from stuck/byHand.</param>
        /// <summary>True when a catch-up or a save ask went out (review 2026-12-08: the Sync to Host button waits only then).</summary>
        public bool RequestResync(bool stuck = false, bool byHand = false, string cause = null)
        {
            cause = cause ?? (stuck ? "stuck" : byHand ? "button" : "other");
            if (Mode != SessionMode.Client || !_welcomed) return false;
            if (SaveAskStopped(byHand)) return false;
            RecoverReport(stuck ? "a save was asked for: this copy cannot play on" : "the player asked to resync", null, null);
            // Catch up from the host's live state first; the save only if that does not put this copy in step.
            if (!stuck && _catchUp == CatchUpPhase.Idle && StartCatchUp("asked by the player", true)) { _catchUpCause = cause; return true; }
            return SendResync(stuck, byHand, false, cause);
        }

        /// <summary>Client: ask the host for its save now, without trying a catch-up first.</summary>
        public void SendResync(bool stuck = false, bool byHand = false, string cause = null) { SendResync(stuck, byHand, false, cause ?? (stuck ? "stuck" : byHand ? "button" : "other")); }

        /// <summary>Resync message text (#284): the host makes a fresh save instead of sending the one kept ready.</summary>
        public const string FreshSaveAsk = "fresh";

        bool SendResync(bool stuck, bool byHand, bool fresh, string cause)
        {
            if (Mode != SessionMode.Client || !_welcomed) return false;
            if (SaveAskStopped(byHand)) return false;
            if (!stuck && !Guards.Allow("save.ask")) { SaveNotice = "Not asking for the host's save again yet: it was asked for too often (guard)."; return false; }
            if (_catchUp != CatchUpPhase.Idle) { _catchUp = CatchUpPhase.Idle; _game.Log("Co-op: catch-up abandoned; asking for the host's save instead"); }
            NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Resync, Urgent = stuck, Text = fresh ? FreshSaveAsk : "" }));
            SaveNotice = "Asked the host for a fresh save...";
            NoteSaveAsk(cause);   // #430 step 0
            // Fix (thread "phases"): the automatic story check did not know about this request and could ask for a
            // second save while the first was still being made ("one save asked for twice"). Now both wait the same.
            _resyncAnswerDue = _now + ResyncAnswerSeconds;
            RefreshPhase();
            return true;
        }

        // ---------------------------------------------------------------- belongings

        Message _heldDigest;
        int _heldQuiet;

        // ---------------------------------------------------------------- host decisions (#433)
        //
        // Design docs/design/host-decisions.md, step 2: the host numbers its epochs and sends its occurrence table on
        // Welcome and just before each save it sends for loading; a joined copy keeps the store, takes the table over
        // when it loads that save, and takes "host.decide" in even while it writes its own save (the store is game-free
        // data). No feature sends decisions yet: the only output is the log, the state check's report-only keys and the
        // bot action "decisions [domain]".

        /// <summary>Host: its side of the decision channel.</summary>
        public DecisionHost DecideHost { get; private set; }
        /// <summary>Joined copy: the host's results and this copy's counts.</summary>
        public DecisionStore DecideStore { get; private set; }
        /// <summary>Host: bytes of decisions sent in one frame at most (the rest waits; what waits too long goes as a skip).</summary>
        public int DecideFrameBytes = Decisions.DefaultFrameBytes;
        /// <summary>Joined copy: a summary line at most this often, when something that matters grew.</summary>
        public const double DecideSummarySeconds = 60;
        double _decideSummaryAt;
        readonly Dictionary<string, int> _decideSummaryLast = new Dictionary<string, int>();

        void DecideReset()
        {
            DecideHost = new DecisionHost();
            DecideStore = new DecisionStore { Log = line => _game.Log(line) };
            DecideStore.SetDrift(Attackroll.Domain, AttackWait.DriftRun, true);   // review M5: a swing the host never ran (src/Attackwait.cs)
            _decideSummaryLast.Clear(); _decideSummaryAt = _now;
        }

        void SendDecideEpoch(int conn, Dictionary<string, string> v, bool welcome)
        {
            if (welcome) v["w"] = "1";
            NetSend(conn, Protocol.Encode(new Message { Type = MsgType.Game, Text = Decisions.EpochTopic, Values = v }));
        }

        static string DecideSaveKey(string path, DateTime stamp)
        {
            string full = path ?? "";
            try { if (full != "") full = Path.GetFullPath(full); } catch (Exception) { }
            return full + "|" + stamp.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Host: the decision table that belongs to a save being sent. The table kept when that save was made (a co-op save,
        /// the arrival save, an earlier send of the same file) wins; else a save made just now goes with the count now, and
        /// an older one (<paramref name="older"/>) with none (null: unknown, so the joined copy does not drift on it).
        /// </summary>
        Dictionary<string, long> DecideTableFor(string path, DateTime stamp, bool older)
        {
            string key = DecideSaveKey(path, stamp);
            Dictionary<string, long> t = DecideHost.SavedTable(key);
            if (t == null && !older) { t = DecideHost.Table(); DecideHost.NoteSave(key, t); }
            return t;
        }

        /// <summary>Host: note the decision table of a save file that was just written (or is about to be sent).</summary>
        void DecideNoteSave(string path, Dictionary<string, long> table)
        {
            if (table == null || string.IsNullOrEmpty(path)) return;
            try { if (File.Exists(path)) DecideHost.NoteSave(DecideSaveKey(path, File.GetLastWriteTimeUtc(path)), table); }
            catch (Exception) { }
        }

        /// <summary>Host: a save goes out for loading: a new epoch, announced to each player who loads it, with that save's
        /// own table (null: not known, said as such).</summary>
        void DecideEpochForSave(List<int> to, Dictionary<string, long> table)
        {
            Dictionary<string, string> ep = DecideHost.NewEpochFor(table, "");
            foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer.ToList())
            {
                if (!to.Contains(kv.Value.Id)) continue;
                var v = new Dictionary<string, string>(ep);
                v["for"] = kv.Value.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                SendDecideEpoch(kv.Key, v, false);
            }
            _game.Log("Co-op: host decisions: epoch " + DecideHost.Epoch + " goes with this save (" + to.Count + " player(s) load it)" + (table == null ? "; its table is not known (an older save), so the joined copy rolls its own until the next save with one" : ""));
        }

        void OnDecideMessage(Message m)
        {
            if (m.Text == Decisions.Topic)
            {
                long epoch; List<DecisionItem> items;
                if (!Decisions.Decode(m.Values, out epoch, out items)) { DecideStore.Counters("").Refused++; return; }
                DecideStore.Arrive(epoch, items);
                return;
            }
            long e, next; string loads; Dictionary<string, long> table; bool cut;
            if (!Decisions.DecodeEpoch(m.Values, out e, out next, out loads, out table, out cut)) { DecideStore.Counters("").Refused++; return; }
            bool welcome = m.Values.ContainsKey("w");
            bool willLoad = loads == "all" || loads == LocalId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            DecideStore.Announce(e, next, table, cut, willLoad, welcome, Decisions.EpochUnknown(m.Values));
            if (willLoad || welcome) _game.Log("Co-op: host decisions: the host's epoch " + e + (willLoad ? " comes with the save this copy is about to load" : " (joined; this copy is in " + DecideStore.Epoch + ")"));
        }

        void DecideTick()
        {
            if (Mode == SessionMode.Host)
            {
                if (DecideHost.Pending == 0) return;
                foreach (Dictionary<string, string> v in DecideHost.Flush(_now, DecideFrameBytes)) SendGame(Decisions.Topic, v);
                return;
            }
            if (Mode != SessionMode.Client || _now - _decideSummaryAt < DecideSummarySeconds) return;
            _decideSummaryAt = _now;
            string line = DecideStore.Summary(_decideSummaryLast);
            if (line != null) _game.Log(line);
        }

        /// <summary>The state check: one report-only key per domain (late results that differed on a joined copy; the host's sent count).</summary>
        void DecideDigest(Dictionary<string, string> d)
        {
            if (d == null) return;
            if (Mode == SessionMode.Host) { foreach (string dom in DecideHost.Domains) d[ReportOnlyPrefix + "decide." + dom + ".differs"] = "host"; return; }
            if (Mode != SessionMode.Client) return;
            foreach (string dom in DecideStore.Domains)
                if (dom != "") d[ReportOnlyPrefix + "decide." + dom + ".differs"] = DecideStore.Counters(dom).LateDiffers.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>The bot's "decisions [domain]": every counter of each domain (or of one).</summary>
        public string DecisionsReport(string domain)
        {
            var parts = new List<string>();
            if (Mode == SessionMode.Host)
            {
                parts.Add("host epoch " + DecideHost.Epoch + ", next seq " + DecideHost.NextSeq + ", pending " + DecideHost.Pending);
                foreach (string dom in DecideHost.Domains.OrderBy(x => x, StringComparer.Ordinal)) if (domain == null || dom == domain) parts.Add(dom + ": " + DecideHost.Counters(dom).Report());
            }
            else
            {
                parts.Add("joined epoch " + DecideStore.Epoch + (DecideStore.PendingEpoch >= 0 ? " (loading " + DecideStore.PendingEpoch + ")" : "") + (DecideStore.Unsynced ? " (no table: rolls own)" : "") + ", waiting " + DecideStore.Waiting(null));
                foreach (string dom in DecideStore.Domains.OrderBy(x => x, StringComparer.Ordinal)) if (domain == null || dom == domain) parts.Add((dom == "" ? "link" : dom) + ": " + DecideStore.Counters(dom).Report());
            }
            if (domain != null && parts.Count == 1) parts.Add(domain + ": " + new DecisionCounters().Report());
            return string.Join("; ", parts.ToArray());
        }

        /// <summary>Game layer to game layer: from the host to every player, or from a client to the host.</summary>
        public void SendGame(string topic, Dictionary<string, string> values)
        {
            byte[] data = Protocol.Encode(new Message { Type = MsgType.Game, Text = topic, Values = values ?? new Dictionary<string, string>() });
            Blackbox.Input(_net, data);   // thread "blackbox": a local input, replayed as such
            if (Mode == SessionMode.Host) ToPlayers(data);
            else if (Mode == SessionMode.Client && _welcomed) { NetSend(_hostConn, data); SaveAsks.NoteRequest(topic, _now); }   // #430 step 0
        }

        // ---------------------------------------------------------------- orders across areas (#36)
        //
        // Orders carry no area. While the host is in one area and a player's copy is still in another (the host has
        // travelled and the save has not reached the player yet), each side used to run the other's orders on the
        // wrong map: a move to a point of the old area, a cast at it, with the host's characters in the new one.
        // Now: the client does not send its orders while it knows the host is elsewhere (they still run on its own
        // copy, which will load the host's save anyway) and does not run the host's; the host does not run or relay
        // an order from a player whose last reported area (Hello, then each keep-alive, sent at once when it changes
        // and before an order) is not the host's. A player that never reported an area (an older build) is not checked.

        /// <summary>Client and host: one log line for these per this many seconds.</summary>
        public const double OtherAreaLogSeconds = 10;
        readonly Dictionary<int, string> _playerArea = new Dictionary<int, string>();   // host: player id -> the area they last reported
        readonly Dictionary<int, double> _otherAreaLoggedAt = new Dictionary<int, double>();
        string _sentAliveArea;
        double _orderNotSentLoggedAt = -1000;
        /// <summary>Client: orders kept on this copy because the host was in another area. Host: orders from another area refused.</summary>
        public int OrdersAcrossAreas { get; private set; }
        /// <summary>Host (#344): orders that arrived while the host was in a loading screen (not saving); refused, not relayed.</summary>
        public int OrdersWhileHostLoading { get; private set; }
        /// <summary>Host (#344): why such an order was not done (the refusal says "order not done: " and this).</summary>
        public const string LoadingRefusal = "the host was loading";

        void NoteOrderNotSent()
        {
            OrdersAcrossAreas++;
            LastVerdict = "run here only: the host is in another area";
            if (_now - _orderNotSentLoggedAt < OtherAreaLogSeconds) return;
            _orderNotSentLoggedAt = _now;
            _game.Log("Co-op: order not sent: you are in " + _game.AreaId + ", the host is in " + HostArea + " (it runs here only until the host's save arrives)");
        }

        /// <summary>Client: a keep-alive now if this copy's area changed since the last one, so it reaches the host before the next order.</summary>
        void SendAreaIfChanged()
        {
            if (!_welcomed || _net == null) return;
            string area = _game.InGame ? (_game.AreaId ?? "") : "";
            if (_sentAliveArea != null && area != _sentAliveArea) SendAlive(_game.InGame);
        }

        /// <summary>Host: the area this player last reported (Hello, then each keep-alive), or null if none yet.</summary>
        public string PlayerArea(int playerId) { string area; return _playerArea.TryGetValue(playerId, out area) ? area : null; }
        /// <summary>Host: false only when the player reported an area and it is not the host's (as the order check reads it).</summary>
        public bool PlayerInHostArea(int playerId) { string area; return !_game.InGame || !_playerArea.TryGetValue(playerId, out area) || area == (_game.AreaId ?? ""); }

        void NotePlayerArea(int playerId, Dictionary<string, string> v)
        {
            string area;
            if (v != null && v.TryGetValue("ar", out area) && !string.IsNullOrEmpty(area) && area.Length <= 200) _playerArea[playerId] = area;
        }

        /// <summary>Host: true (and the player told) if this player's last reported area is not the host's.</summary>
        bool OrderFromOtherArea(PlayerInfo player)
        {
            string theirs;
            if (!_game.InGame || !_playerArea.TryGetValue(player.Id, out theirs) || theirs == (_game.AreaId ?? "")) return false;
            OrdersAcrossAreas++;
            double at;
            if (!_otherAreaLoggedAt.TryGetValue(player.Id, out at) || _now - at >= OtherAreaLogSeconds)
            {
                _otherAreaLoggedAt[player.Id] = _now;
                _game.Log("Co-op: order from " + player.Name + " not run: they are in " + theirs + ", the host is in " + _game.AreaId);
            }
            Refuse(player.Id, "not done on the host: you are still in another area than the host");   // no unit: their own copy keeps it
            return true;
        }

        // ---------------------------------------------------------------- orders that arrive while the host saves (#23)
        //
        // While the host writes a save its game is "not in a game" for a few seconds. Orders and loot takes that a
        // player sent in that time used to be dropped on the host (the order was relayed to the others but not run;
        // the loot stayed in the host's chest), while the player's own copy had already done them. The host now holds
        // them and replays them through the normal path once it is back in the game, in the same area, within
        // HoldWhileSavingSeconds; the relay to the other players happens at replay time, so every copy sees one order
        // of events. Otherwise they are dropped and the player is told. A message from a player who still has held
        // messages waiting is held behind them (#104), whatever the host's state, so each player's order is kept.

        /// <summary>Host: a held order older than this is dropped (and the player told) instead of replayed.</summary>
        public const double HoldWhileSavingSeconds = 15;
        /// <summary>Host: at most this many held messages; more are dropped (and the player told).</summary>
        public const int HoldWhileSavingMax = 32;

        sealed class HeldWhileSaving { public int Conn; public int PlayerId; public Message Msg; public double At; public string Area; public string Identity; }
        readonly List<HeldWhileSaving> _heldWhileSaving = new List<HeldWhileSaving>();
        // per player in the current hold episode: [held, replayed, dropped]
        readonly Dictionary<int, int[]> _heldEpisode = new Dictionary<int, int[]>();
        readonly Dictionary<int, string> _heldNames = new Dictionary<int, string>();   // dropasks: the name for the episode line, kept after the player left
        string _lastInGameArea = "";
        bool _replayingHeld;
        /// <summary>Host: messages held right now while the host saves.</summary>
        public int HeldWhileSavingCount { get { return _heldWhileSaving.Count; } }
        /// <summary>Host: held messages replayed / dropped since the session started (for tests and the mod window).</summary>
        public int HeldReplayed { get; private set; }
        public int HeldDropped { get; private set; }

        // #106, #110: game-layer requests of a player that are held the same way (they used to reach the game layer
        // while it was not in a game, where most were dropped without a word). The value says whether the request is
        // bound to the area it was made in (a vendor, an exit, a container); the others (a toggle, a level-up) are
        // replayed wherever the host is afterwards. A request that cannot be replayed in time is still handed to the
        // game layer, which answers it with its own refusal (so the asking copy undoes what it showed).
        static readonly Dictionary<string, bool> HeldGameTopics = new Dictionary<string, bool>
            { { "toggles.set", false }, { "levelup", false }, { "trade", true }, { "exit", true }, { "stash.put", true }, { "item.copy", false }, { "spellprep.book", false },
              // #224: an item use from the inventory window (the party inventory is the same in every area; the host
              // checks the user again at replay), a camp request and the use of a door or lever (both name a place)
              { "item.use", false }, { "camp.ask", true }, { "local.interact", true },
              // #446: a party-screen pick names its area; held like the others instead of reaching a host that is saving
              { "players.party", true },
              // #312: a joined player's finished mercenary (not tied to an area: the reserve is the same everywhere)
              { "merc.ask", false } };
        /// <summary>Of these held requests only the newest per player and per these values is kept (on, off, on = on; a prepared
        /// table of a spellbook is the whole table, #199).</summary>
        static readonly Dictionary<string, string[]> HeldLatest = new Dictionary<string, string[]>
            { { "toggles.set", new[] { "unit", "guid" } }, { "spellprep.book", new[] { "unit", "book" } } };

        static bool SameHeldRequest(Message a, Message b)
        {
            string[] keys;
            if (a.Type != MsgType.Game || b.Type != MsgType.Game || a.Text != b.Text || a.Text == null || !HeldLatest.TryGetValue(a.Text, out keys) || a.Values == null || b.Values == null) return false;
            foreach (string k in keys)
            {
                string x, y;
                a.Values.TryGetValue(k, out x); b.Values.TryGetValue(k, out y);
                if ((x ?? "") != (y ?? "")) return false;
            }
            return true;
        }

        /// <summary>Host: true if this Command, LootTake or game-layer request was held (or dropped with a refusal) because the host is saving.</summary>
        bool HoldWhileSaving(int conn, PlayerInfo player, Message m)
        {
            if (_replayingHeld || !FeatureSwitches.On(FeatureSwitches.SaveHold)) return false;
#if COOP_MUT
            if (Mut.On("held_never")) return false;   // twin: orders during a save are carried out at once (lost by the game)
#endif
            // #104: a message that arrives while older ones from the same player are still held (the frame in which the
            // host is back from the save, before HeldWhileSavingTick has replayed them) is held behind them, so the
            // host and the other players carry out a player's orders in the order that player gave them.
            bool saving = !_game.InGame && _game.SaveInProgress;
#if COOP_MUT
            if (Mut.On("held_order_behind") && !saving) return false;   // twin: a new order overtakes the held ones (#104)
#endif
            if (!saving && !_heldWhileSaving.Any(h => h.PlayerId == player.Id)) return false;
            int[] ep;
            if (!_heldEpisode.TryGetValue(player.Id, out ep)) _heldEpisode[player.Id] = ep = new int[3];
            // #110: the same toggle switched again during the save: the newest state takes the place of the older one
#if COOP_MUT
            if (!Mut.On("held_no_replace"))   // twin: on, off, on of one toggle are all replayed
#endif
            ep[0] -= _heldWhileSaving.RemoveAll(h => h.PlayerId == player.Id && SameHeldRequest(h.Msg, m));   // #325: each one replaced, not just one
#if COOP_MUT
            if (!Mut.On("held_no_cap"))   // twin: no limit on held orders
#endif
            if (_heldWhileSaving.Count(h => h.PlayerId == player.Id) >= HoldWhileSavingMax)   // n-edge A2: per player, so one busy player cannot crowd out the others
            {
                ep[2]++; HeldDropped++;
                RefuseHeld(player.Id, m, "too many orders while the host was saving");
                return true;
            }
            ep[0]++;
            _heldNames[player.Id] = player.Name;
            string identity;
            _playerKeys.TryGetValue(player.Id, out identity);
            _heldWhileSaving.Add(new HeldWhileSaving { Conn = conn, PlayerId = player.Id, Msg = m, At = _now, Area = _lastInGameArea, Identity = identity });
            HeldNotice(player.Id, m.Values);   // run D: a tracked request is not answered until the save is written; the asker is told to keep waiting
            return true;
        }

        void RefuseHeld(int playerId, Message m, string why)
        {
#if COOP_MUT
            if (Mut.On("refusal_held_silent")) return;   // twin: an order dropped after a save is dropped without a word
#endif
            if (m.Type == MsgType.Command && m.Command != null)
                Refuse(playerId, "order not done: " + why, new Dictionary<string, string> { { "unit", m.Command.UnitId ?? "" }, { "kind", m.Command.Kind.ToString() }, { "target", m.Command.TargetUnitId ?? "" } });
            else if (m.Type == MsgType.Game)
            {
                Refuse(playerId, HeldRequestName(m.Text) + " not done: " + why, new Dictionary<string, string> { { "kind", m.Text ?? "" } });
                AckRequest(playerId, m.Values);   // #430 step 4: refused here, so no "no answer" line follows
            }
            else
                Refuse(playerId, "pick-up not done: " + why);
        }

        static string HeldRequestName(string topic)
        {
            return topic == "toggles.set" ? "toggle" : topic == "trade" ? "deal with the vendor" : topic == "exit" ? "exit"
                : topic == "levelup" ? "level-up" : topic == "stash.put" ? "putting the item away" : topic == "item.copy" ? "copying the scroll" : topic == "spellprep.book" ? "spell preparation"
                : topic == "item.use" ? "item use" : topic == "camp.ask" ? "camping" : topic == "local.interact" ? "using that object" : topic == "players.party" ? "party change" : topic == "merc.ask" ? "mercenary" : "request";
        }

        /// <summary>
        /// #224: what the host's game layer answers when a held request reaches it while the host is not in a game
        /// (the hold ran out, or the switch savehold is off), so no request is dropped without a word.
        /// </summary>
        public static string NotInGameAnswer(string topic)
        {
            return HeldRequestName(topic) + " not done: the host was saving or loading; try again";
        }

        // ---------------------------------------------------------------- #381, #373: this joined copy's own save

        /// <summary>Client: the host's orders and game messages that reached this copy while it wrote a save of its own
        /// (the QuickSave key, the save screen, a scripted autosave); handed on in order once it is back (ClientHold).</summary>
        readonly List<Message> _clientHeld = new List<Message>();
        string _clientHeldArea = "";
        int _clientHeldEpisode;
        bool _clientHeldOtherLoading, _clientReplaying;
        /// <summary>Client: host messages held right now while this copy saves.</summary>
        public int ClientHeldCount { get { return _clientHeld.Count; } }
        /// <summary>Client: held host messages handed on / dropped since the session started (tests, the mod window).</summary>
        public int ClientHeldReplayed { get; private set; }
        public int ClientHeldDropped { get; private set; }

        bool ClientHoldsNow(Message m)
        {
            if (_clientReplaying || !FeatureSwitches.On(FeatureSwitches.OwnSaveHold)) return false;
            // SaveInProgress first: no save and nothing held is the common case, decided without reading InGame
            bool saving = false;
            try { saving = _game.SaveInProgress; } catch (Exception) { }
            if (!saving && _clientHeld.Count == 0) return false;
            bool inGame = _game.InGame;
            if (!ClientHold.Holds(true, false, inGame, saving, _clientHeld.Count)) return false;
            if (_clientHeld.Count >= ClientHold.Max) { ClientHeldDropped++; _clientHeldEpisode++; return true; }   // dropped, as before the hold
            if (_clientHeld.Count == 0) { _clientHeldArea = _game.AreaId ?? ""; _clientHeldOtherLoading = false; }   // a save keeps the area
            _clientHeld.Add(m);
            _clientHeldEpisode++;
            return true;
        }

        void ClientHeldTick()
        {
            if (_clientHeld.Count == 0) return;
            if (Mode != SessionMode.Client) { _clientHeld.Clear(); return; }
            bool inGame = _game.InGame;
            bool saving = false;
            if (!inGame) { try { saving = _game.SaveInProgress; } catch (Exception) { } }
            if (ClientHold.OtherLoading(inGame, saving)) _clientHeldOtherLoading = true;
            ClientHold.Step step = ClientHold.Next(inGame, saving, _clientHeldOtherLoading, _clientHeldArea, _game.AreaId);
            if (step == ClientHold.Step.Wait) return;
            var list = _clientHeld.ToList();
            _clientHeld.Clear();
            int replayed = 0, dropped = 0;
            if (step == ClientHold.Step.Replay)
            {
                _clientReplaying = true;
                try
                {
                    foreach (Message h in list)
                    {
                        try { ClientReceive(h); replayed++; }
                        catch (Exception ex) { dropped++; _game.Log("Co-op: a held host message (" + h.Type + (h.Type == MsgType.Game ? " '" + h.Text + "'" : "") + ") failed: " + ex.Message); }
                    }
                }
                finally { _clientReplaying = false; }
            }
            else dropped = list.Count;
            ClientHeldReplayed += replayed; ClientHeldDropped += dropped;
            int over = _clientHeldEpisode - list.Count;
            _game.Log("Co-op: held " + _clientHeldEpisode + " message(s) from the host while this copy saved; "
                + (step == ClientHold.Step.Replay ? "handed on " + replayed + (dropped > 0 ? ", " + dropped + " failed" : "")
                    : "dropped " + dropped + " (" + (_clientHeldOtherLoading ? "a load or an area change came first" : "another area now") + ")")
                + (over > 0 ? "; " + over + " more dropped (more than " + ClientHold.Max + ")" : ""));
            _clientHeldEpisode = 0; _clientHeldOtherLoading = false;
        }

        void HeldWhileSavingTick()
        {
            if (Mode != SessionMode.Host) { _heldWhileSaving.Clear(); return; }
            if (_game.InGame) _lastInGameArea = _game.AreaId ?? "";
            if (_heldWhileSaving.Count > 0)
            {
                bool back = _game.InGame;
                var keep = new List<HeldWhileSaving>();
                var list = _heldWhileSaving.ToList();
                _heldWhileSaving.Clear();
                foreach (var h in list)
                {
                    PlayerInfo p;
                    bool still = _connToPlayer.TryGetValue(h.Conn, out p) && p.Id == h.PlayerId;
#if COOP_MUT
                    if (!Mut.On("held_reconnect_lost"))   // twin: held orders of a player who reconnected during the save are dropped (#162)
#endif
                    if (!still && HeldForReconnected(h)) still = true;   // #162: the same player, back on a new connection during the save
                    int[] ep;
                    if (!_heldEpisode.TryGetValue(h.PlayerId, out ep)) _heldEpisode[h.PlayerId] = ep = new int[3];
                    if (!still) { ep[2]++; HeldDropped++; continue; }   // the player left: nobody to replay for
                    bool stale = _now - h.At > HoldWhileSavingSeconds;
                    if (!back && !stale) { keep.Add(h); continue; }
                    bool request = h.Msg.Type == MsgType.Game, areaBound;
                    bool anyArea = request && HeldGameTopics.TryGetValue(h.Msg.Text ?? "", out areaBound) && !areaBound;
#if COOP_MUT
                    if (!(Mut.On("held_area_ignored") && !stale))   // twin: an area-bound request is replayed in the new area
#endif
                    if (anyArea ? !back : stale || h.Area == "" || h.Area != (_game.AreaId ?? ""))
                    {
                        ep[2]++; HeldDropped++;
                        if (request && !back) HeldRequestToGame(h);   // #106: the game layer answers it with its own refusal
                        else RefuseHeld(h.PlayerId, h.Msg, stale ? "the host was saving for too long" : "the host changed area while saving");
                        continue;
                    }
                    _replayingHeld = true;
#if COOP_MUT
                    if (Mut.On("held_replay_twice")) { try { HostReceive(h.Conn, h.Msg); } catch (Exception) { } }   // twin: a held order is carried out twice
#endif
                    try { HostReceive(h.Conn, h.Msg); ep[1]++; HeldReplayed++; }
                    catch (Exception ex) { ep[2]++; HeldDropped++; NoteHandlerFailure(h.Conn, h.Msg, ex); }   // #47: like a live message, the player stays
                    finally { _replayingHeld = false; }
                }
                _heldWhileSaving.AddRange(keep);
            }
            if (_heldWhileSaving.Count == 0 && _heldEpisode.Count > 0)
            {
                foreach (var kv in _heldEpisode)
                    _game.Log("Co-op: held " + kv.Value[0] + " order(s) from " + (Players.Any(p => p.Id == kv.Key) || !_heldNames.ContainsKey(kv.Key) ? PlayerName(kv.Key) : _heldNames[kv.Key] + " (left)") + " while the host saved; replayed " + kv.Value[1]
                        + (kv.Value[2] > 0 ? ", dropped " + kv.Value[2] : ""));
                _heldEpisode.Clear(); _heldNames.Clear();
            }
        }

        /// <summary>Host (#162): the connection a held message came on is gone, but exactly one player with the same identity
        /// is in on another connection (a quick reconnect while the host saved, #107). The message is theirs: it is
        /// replayed or refused under their new id instead of being dropped without a word.</summary>
        bool HeldForReconnected(HeldWhileSaving h)
        {
            if (string.IsNullOrEmpty(h.Identity)) return false;
            int conn = -1; PlayerInfo found = null;
            foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer)
            {
                string key;
                if (!_playerKeys.TryGetValue(kv.Value.Id, out key) || key != h.Identity) continue;
                if (found != null) return false;   // two copies with this identity: not clear whose it was
                found = kv.Value; conn = kv.Key;
            }
            if (found == null) return false;
            int[] old;
            if (_heldEpisode.TryGetValue(h.PlayerId, out old) && h.PlayerId != found.Id)
            {
                int[] ep;
                if (!_heldEpisode.TryGetValue(found.Id, out ep)) _heldEpisode[found.Id] = ep = new int[3];
                if (old[0] > 0) { old[0]--; ep[0]++; }
                if (old[0] <= 0 && old[1] == 0 && old[2] == 0) _heldEpisode.Remove(h.PlayerId);
            }
            h.Conn = conn; h.PlayerId = found.Id;
            return true;
        }

        /// <summary>Host, still not in a game after the hold time: the request goes to the game layer, whose handler refuses it.</summary>
        void HeldRequestToGame(HeldWhileSaving h)
        {
            string handlerFailed = null;
            try { _game.OnGameMessage(h.Msg.Text, h.Msg.Values, h.PlayerId); }
            catch (Exception ex) { handlerFailed = HandlerFailedWhy; LogGameHandlerFailure(h.Msg.Text, PlayerName(h.PlayerId), ex); }
            AckRequest(h.PlayerId, h.Msg.Values, handlerFailed);   // #430 step 4; audit R1
        }

        /// <summary>
        /// #430 step 4, host: a request a joined copy sent with Hostask's fields (key, req, ep) has been handed to the game
        /// layer, which has answered it its own way (or refused it); tell the asker it was handled, so its pending entry
        /// ends without the "no answer" line. Sent after the handler, so its own answer arrives first. A request without
        /// the fields (an older copy, a topic not tracked) gets nothing, as before.
        /// </summary>
        void HeldNotice(int playerId, Dictionary<string, string> values)
        {
            if (Mode != SessionMode.Host || values == null || !values.ContainsKey(Hostask.KeyField) || !values.ContainsKey(Hostask.ReqField)) return;
            var note = Hostask.MakeAnswer(values, null);
            note[Partyask.ForField] = playerId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            SendGameTo(playerId, Hostask.HeldTopic, note);
        }

        /// <summary>Audit 2026-12-08 R1: the reason a tracked request is answered with when the host's handler threw, so the
        /// asker sees "refused" instead of the request silently counting as done.</summary>
        public const string HandlerFailedWhy = "failed on the host (see the host's log)";

        void AckRequest(int playerId, Dictionary<string, string> values, string why = null)
        {
            if (Mode != SessionMode.Host || values == null || !values.ContainsKey(Hostask.KeyField) || !values.ContainsKey(Hostask.ReqField)) return;
            if (BotMuteAcks) return;   // test bot: a host that never answers
            var ack = Hostask.MakeAnswer(values, why);
            ack[Partyask.ForField] = playerId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            SendGameTo(playerId, Hostask.AckTopic, ack);
        }

        // ---------------------------------------------------------------- feedback: refusals back to the asking player
        //
        // A click that no longer makes sense on the host (the target died, the loot is gone, the conversation moved on)
        // used to fail with a line in the host's log only, and the player who clicked saw nothing happen. The host now
        // answers that player alone with a short plain reason ("feedback.refused": reason, and when it was an order,
        // unit, kind and target). The client keeps the newest one for the mod window (LastRefusal) and passes it on to
        // the game layer, which shows it on screen and stops its own copy of the refused order.

        public const string RefusedTopic = "feedback.refused";
        /// <summary>Host: the same reason to the same player at most once in this many seconds.</summary>
        public const double RefusalRepeatSeconds = 3;
        /// <summary>Host: at most RefusalsPerWindow refusals per player in this many seconds.</summary>
        public const double RefusalWindowSeconds = 10;
        public const int RefusalsPerWindow = 5;
        /// <summary>Client: how long the mod window shows the newest refusal.</summary>
        public const double RefusalShowSeconds = 20;

        readonly Dictionary<string, double> _refusalSaidAt = new Dictionary<string, double>();
        readonly Dictionary<int, List<double>> _refusalTimes = new Dictionary<int, List<double>>();
        double _lastRefusalAt = -1000;
        public int RefusalsSent { get; private set; }
        public int RefusalsReceived { get; private set; }
        /// <summary>Client: the host's newest refusal, in plain words ("" before the first).</summary>
        public string LastRefusal { get; private set; } = "";
        /// <summary>Client: true while LastRefusal is recent enough to show.</summary>
        public bool RefusalRecent { get { return LastRefusal != "" && _now - _lastRefusalAt < RefusalShowSeconds; } }

        void ResetRefusals()
        {
            _refusalSaidAt.Clear(); _refusalTimes.Clear(); _lastRefusalAt = -1000; LastRefusal = "";
        }

        /// <summary>Host: a game-layer message to one player only. False if that player is not connected.</summary>
        public bool SendGameTo(int playerId, string topic, Dictionary<string, string> values)
        {
            if (Mode != SessionMode.Host || _net == null) return false;
            foreach (var kv in _connToPlayer)
                if (kv.Value.Id == playerId)
                {
                    NetSend(kv.Key, Protocol.Encode(new Message { Type = MsgType.Game, Text = topic, Values = values ?? new Dictionary<string, string>() }));
                    return true;
                }
            return false;
        }

        /// <summary>
        /// Host: tell one player that what they asked for was not done, and why (plain words, no ids). detail may carry
        /// "unit", "kind" and "target" so the client can stop its own copy of a refused order. Rate-limited per player:
        /// the same reason once per RefusalRepeatSeconds, at most RefusalsPerWindow per RefusalWindowSeconds.
        /// Returns true if it was sent.
        /// </summary>
        public bool Refuse(int playerId, string reason, Dictionary<string, string> detail = null)
        {
            if (Mode != SessionMode.Host || playerId == HostId || string.IsNullOrEmpty(reason)) return false;
            reason = reason.Length > 200 ? reason.Substring(0, 200) : reason;
            string key = playerId + "|" + reason;
            double at;
#if COOP_MUT
            if (!Mut.On("refusal_no_repeat_limit"))   // twin: the same refusal is sent again at once
#endif
            if (_refusalSaidAt.TryGetValue(key, out at) && _now - at < RefusalRepeatSeconds) return false;
            List<double> times;
            if (!_refusalTimes.TryGetValue(playerId, out times)) _refusalTimes[playerId] = times = new List<double>();
            times.RemoveAll(t => _now - t >= RefusalWindowSeconds);
#if COOP_MUT
            if (!Mut.On("refusal_no_window_limit"))   // twin: no cap on refusals per window
#endif
            if (times.Count >= RefusalsPerWindow) return false;
            if (!Guards.Allow("refusal", PlayerName(playerId))) return false;
            var v = detail != null ? new Dictionary<string, string>(detail) : new Dictionary<string, string>();
#if COOP_MUT
            if (Mut.On("refusal_no_detail")) v.Clear();   // twin: the refusal does not name the order, so the client cannot stop its copy
#endif
            v["reason"] = reason;
            if (!SendGameTo(playerId, RefusedTopic, v)) return false;
            _refusalSaidAt[key] = _now; times.Add(_now);
            RefusalsSent++;
            _game.Log("Co-op: told " + PlayerName(playerId) + " that the host did not do what they asked: " + reason);
            return true;
        }

        void RefuseNotYours(int playerId, CommandMsg cmd)
        {
            var slot = Party.FirstOrDefault(p => p.UnitId == cmd.UnitId);
            string who = slot != null && !string.IsNullOrEmpty(slot.Name) ? slot.Name : "that character";
            string reason = cmd.HostDecided ? "the host decides that for " + who
                : "not your character: " + who + " is controlled by " + PlayerName(OwnerOf(cmd.UnitId));
#if COOP_MUT
            if (!Mut.On("refusal_not_yours_silent"))   // twin: an order for someone else's character is ignored without a word
#endif
            Refuse(playerId, reason, new Dictionary<string, string> { { "unit", cmd.UnitId ?? "" }, { "kind", cmd.Kind.ToString() }, { "target", cmd.TargetUnitId ?? "" } });
        }

        /// <summary>Client: a refusal from the host arrived. False if it is not usable (no reason).</summary>
        bool NoteRefusal(Dictionary<string, string> v)
        {
            string reason;
            if (v == null || !v.TryGetValue("reason", out reason) || string.IsNullOrEmpty(reason)) return false;
#if COOP_MUT
            if (Mut.On("refusal_client_ignored")) return true;   // twin: the client passes the refusal on but does not keep or count it
#endif
            bool repeat = reason == LastRefusal && _now - _lastRefusalAt < RefusalRepeatSeconds;
            LastRefusal = reason; _lastRefusalAt = _now; RefusalsReceived++;
            if (!repeat) _game.Log("Co-op: the host did not do what you asked: " + reason);
            return true;
        }

        /// <summary>
        /// Game layer to game layer like SendGame, but in the low-priority bulk lane: for big payloads (pictures, full
        /// state dumps) that must not hold up orders, pauses or conversation steps. Host: to every player, or only to
        /// toPlayer; client: to the host. Bulk messages keep their order among themselves, but a SendGame sent later
        /// may arrive before them. One message must stay below Protocol.MaxMessageBytes (1 MB) encoded; returns false
        /// (and sends nothing) if it is larger or there is nobody to send to. Over a transport without a bulk lane it
        /// goes as an ordinary message. Use BulkQueued to pace a long series.
        /// </summary>
        public bool SendGameBulk(string topic, Dictionary<string, string> values, int toPlayer = -1)
        {
            byte[] data = Protocol.Encode(new Message { Type = MsgType.Game, Text = topic, Values = values ?? new Dictionary<string, string>() });
            if (data.Length > Protocol.MaxMessageBytes)
            {
                _game.Log("Co-op: bulk message '" + topic + "' is too large to send (" + data.Length + " bytes, limit " + Protocol.MaxMessageBytes + ")");
                return false;
            }
            bool any = false;
            if (Mode == SessionMode.Host)
            {
                foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer)
                    if (toPlayer < 0 || kv.Value.Id == toPlayer) { SendBulkTo(kv.Key, data); any = true; }
            }
            else if (Mode == SessionMode.Client && _welcomed && (toPlayer < 0 || toPlayer == HostId)) { SendBulkTo(_hostConn, data); any = true; }
            return any;
        }

        /// <summary>
        /// Bulk bytes still waiting to go out: to one player (host), to the host (client), or the most for any one
        /// player (toPlayer -1). 0 over a transport without a bulk lane.
        /// </summary>
        public long BulkQueued(int toPlayer = -1)
        {
            var lanes = _net as ISendLanes;
            if (lanes == null) return 0;
            if (Mode == SessionMode.Client) return _hostConn >= 0 ? lanes.BulkBytesWaiting(_hostConn) : 0;
            long most = 0;
            foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer)
                if (toPlayer < 0 || kv.Value.Id == toPlayer) most = Math.Max(most, lanes.BulkBytesWaiting(kv.Key));
            return most;
        }

        void SendBulkTo(int conn, byte[] data)
        {
            var lanes = _net as ISendLanes;
            if (!FitsOnWire(data, "bulk")) return;
            Framecost.Sent(data);   // thread "framecost"
            if (lanes != null) lanes.SendBulk(conn, data);
            else _net.Send(conn, data);
        }

        /// <summary>
        /// Client, thread "reward" (switch "rewardhost"): an action list (a conversation's reward, a level script) just added
        /// these to the party's belongings here. The next belongings tick leaves them out of its pick-up report (the host
        /// gets the same reward from its own run, so asking it to take them from its loot would count them twice), and
        /// they are kept for the usual few seconds until the host's totals show them.
        /// </summary>
        public void NoteScriptedGain(InventoryState gained)
        {
            if (Mode != SessionMode.Client || gained == null || !FeatureSwitches.On(FeatureSwitches.RewardHost)) return;
            Rewards.Note(gained, _now);
            foreach (string guid in gained.Items.Keys) _lootGrace[guid] = _now + LootGrace;
            if (gained.Gold > 0) _goldGraceUntil = _now + LootGrace;
        }

        /// <summary>
        /// Client: these items and the gold just changed here through a trade that the host has been told about.
        /// Do not report them as loot, and leave them alone for a few seconds while the host catches up.
        /// </summary>
        public void NoteLocalTrade(IEnumerable<string> itemGuids)
        {
            if (_tradeHoldUntil <= _now) _tradeItems.Clear();
            foreach (string guid in itemGuids) { _lootGrace[guid] = _now + LootGrace; _tradeItems.Add(guid); }
            _goldGraceUntil = _now + LootGrace;
            _prevLocal = null;
            // The grace above only keeps a surplus. After a purchase the client has LESS gold than the host's last
            // figure (sent before the host made the same deal), and ApplyInventory always fills a shortfall: the
            // gold went back up, and the grace then kept that surplus when the host's new figure came. Seen in the
            // game as "gold: host=597 here=622" four seconds after a purchase. So hold gold and the traded items
            // until the host's figures match this copy's again; the time limit lets a refused deal settle to the host.
            _tradeHoldUntil = _now + TradeHold;
            _tradesUnconfirmed++; _tradeConfirmedAt = -1;
        }

        /// <summary>
        /// Client (n-edge E2): the host made one of the deals noted with NoteLocalTrade ("vendor.done"). Once every noted
        /// deal is confirmed, the next copy of the host's belongings ends the hold, even if its gold differs from this
        /// copy's because another player traded at the same time. A host without this message leaves the old rule
        /// (figures equal, or the time limit).
        /// </summary>
        public void ConfirmLocalTrade()
        {
            if (Mode != SessionMode.Client || _tradeHoldUntil <= 0 || _tradesUnconfirmed <= 0) return;
            if (--_tradesUnconfirmed == 0) _tradeConfirmedAt = _hostInventorySeq;
        }

        /// <summary>
        /// Client: the host refused the deal last noted with NoteLocalTrade. Stop holding gold and the traded items,
        /// so the next copy of the host's belongings undoes the deal here at once instead of after the time limit.
        /// </summary>
        public void DropLocalTrade()
        {
            if (Mode != SessionMode.Client) return;
            foreach (string guid in _tradeItems) _lootGrace.Remove(guid);
            _tradeItems.Clear();
            _tradeHoldUntil = 0;
            _tradesUnconfirmed = 0; _tradeConfirmedAt = -1;
            _goldGraceUntil = 0;
            _prevLocal = null;   // what goes back is the host's, not a pick-up here
            _game.Log("The host refused the deal made here; taking the host's gold and items");
        }

        Dictionary<string, string> _sentFlags, _hostFlags;
        public int FlagsCopied { get; private set; }

        /// <summary>
        /// Story flags are plain name-value pairs, so they are copied from the host as they change. Without
        /// this, one flag set on one side only (opening a container did it in a test) costs a full load.
        /// </summary>
        void SyncFlags()
        {
            if (!SyncBelongings || !_game.InGame) return;
            // #155: the game's flags are read in full only when their signature changed since the last compare (or
            // what they are compared with did): once a second this used to build a dictionary of every flag on both copies.
            if (Mode == SessionMode.Host)
            {
                if (_connToPlayer.Count == 0 || _game.StoryBusy) return;
                long sig = FlagsSignatureNow();
                if (sig != 0 && sig == _flagsSig && _sentFlags != null && ReferenceEquals(_flagsSigFor, _sentFlags)) { FlagReadsSkipped++; return; }
                Dictionary<string, string> flags = _game.GetFlags();
                if (_sentFlags != null && SameValues(flags, _sentFlags)) { _flagsSig = sig; _flagsSigFor = _sentFlags; return; }
                _sentFlags = flags; _flagsSig = sig; _flagsSigFor = flags;
                ToPlayers(Protocol.Encode(new Message { Type = MsgType.Flags, Values = flags }));
            }
            else if (Mode == SessionMode.Client && _welcomed && !AreaMismatch && _hostFlags != null && !ReceivingSave)
            {
                long sig = FlagsSignatureNow();
                if (sig != 0 && sig == _flagsSig && ReferenceEquals(_flagsSigFor, _hostFlags)) { FlagReadsSkipped++; return; }
                if (SameValues(_game.GetFlags(), _hostFlags)) { _flagsSig = sig; _flagsSigFor = _hostFlags; return; }
                _flagsSig = 0; _flagsSigFor = null;   // compared in full again after the copy
                int changed = _game.ApplyFlags(_hostFlags);
                FlagsCopied += changed;
            }
        }

        long _flagsSig;                              // the game's flag signature at the last full compare that found nothing to do
        Dictionary<string, string> _flagsSigFor;     // what that compare was against (host: the set last sent; client: the host's set)
        /// <summary>#155: flag syncs that needed no read of the game's flags because nothing had changed.</summary>
        public int FlagReadsSkipped { get; private set; }

        long FlagsSignatureNow()
        {
            try { return _game.FlagsSignature; } catch (Exception) { return 0; }
        }

        static bool SameValues(Dictionary<string, string> a, Dictionary<string, string> b)
        {
            if (a.Count != b.Count) return false;
            foreach (var kv in a) { string other; if (!b.TryGetValue(kv.Key, out other) || other != kv.Value) return false; }
            return true;
        }

        void SyncBelongingsTick()
        {
            if (!SyncBelongings || !_game.InGame) return;
            if (Mode == SessionMode.Client && !_welcomed) return;
            // n-edge E1: what this copy picks up in another area than the host's is not a pick-up from the host's area.
            // Forget the totals, so coming back without a save (the follow path, a quiet return) reports nothing.
            if (Mode == SessionMode.Client && AreaMismatch) { _prevLocal = null; return; }

            SyncEquipment();

            if (Mode == SessionMode.Host)
            {
                if (_connToPlayer.Count == 0) return;
                _sinceInventorySent += BelongingsInterval;
                InventoryState mine = _game.GetInventory();
                if (mine == null) return;
                if (_hostInventory != null && mine.SameAs(_hostInventory) && _sinceInventorySent < InventoryResendInterval) return;
                _hostInventory = mine;
                _sinceInventorySent = 0;
                ToPlayers(Protocol.Encode(new Message { Type = MsgType.Inventory, Inventory = mine }));
                return;
            }

            // Client.
            if (_hostInventory == null) return;
            InventoryState local = _game.GetInventory();
            if (local == null) return;

            InventoryState scripted = Rewards.Take(_now);   // thread "reward": gains from action lists since the last look
            // Anything that appeared here since the last look was picked up on this machine: ask the host
            // to take it too, and leave it in place for a few seconds while the host answers.
            if (_prevLocal != null)
            {
                var picked = new InventoryState();
                foreach (var kv in local.Items)
                {
                    int before;
                    _prevLocal.Items.TryGetValue(kv.Key, out before);
                    if (kv.Value > before) { picked.Items[kv.Key] = kv.Value - before; _lootGrace[kv.Key] = _now + LootGrace; }
                }
                if (local.Gold > _prevLocal.Gold) { picked.Gold = local.Gold - _prevLocal.Gold; _goldGraceUntil = _now + LootGrace; }
                if (scripted != null)
                {
                    int keptItems; long keptGold;
                    Rewardhost.Discount(picked, scripted, out keptItems, out keptGold);
                    Rewards.Kept(keptItems, keptGold);
                    if (keptItems > 0 || keptGold > 0) _game.Log("Co-op: gained here from a conversation or script, not asked of the host's loot (the host has its own): " + Rewardhost.Describe(scripted));
                }
                if (picked.Items.Count > 0 || picked.Gold > 0)
                {
                    _game.Log("Picked up here, asking the host: " + string.Join(", ", picked.Items.Select(kv => kv.Value + " x " + kv.Key).ToArray()) + (picked.Gold > 0 ? " gold " + picked.Gold : ""));
                    NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.LootTake, Inventory = picked }));
                }
            }

            foreach (string expired in _lootGrace.Where(kv => kv.Value <= _now).Select(kv => kv.Key).ToList()) _lootGrace.Remove(expired);
            _game.ApplyInventory(TradeHeld(local), _lootGrace.Keys, _goldGraceUntil > _now);
            _prevLocal = _game.GetInventory();
        }

        /// <summary>Client: the host's inventory to apply, with gold and traded items left as they are here while a
        /// local deal waits for the host's figures to show it (see NoteLocalTrade).</summary>
        InventoryState TradeHeld(InventoryState local)
        {
            if (_tradeHoldUntil <= 0) return _hostInventory;
            bool confirmed = _tradeConfirmedAt >= 0 && _hostInventorySeq > _tradeConfirmedAt;   // n-edge E2
            bool shown = confirmed || (_hostInventory.Gold == local.Gold && _tradeItems.All(g => Count(_hostInventory, g) == Count(local, g)));
            if (shown || _tradeHoldUntil <= _now)
            {
                _game.Log(confirmed ? "Host's inventory after it confirmed the deal made here" : shown ? "Host's inventory shows the deal made here" : "Host's inventory still does not show the deal made here after " + TradeHold.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " s; taking the host's figures");
                if (confirmed) { foreach (string g in _tradeItems) _lootGrace.Remove(g); _goldGraceUntil = 0; }   // the host's figures hold every deal: no surplus to keep
                _tradeHoldUntil = 0; _tradeItems.Clear(); _tradesUnconfirmed = 0; _tradeConfirmedAt = -1;
                return _hostInventory;
            }
            var held = new InventoryState { Gold = local.Gold, Xp = _hostInventory.Xp, Items = new Dictionary<string, int>(_hostInventory.Items) };
            foreach (string g in _tradeItems) { int n = Count(local, g); if (n > 0) held.Items[g] = n; else held.Items.Remove(g); }
            return held;
        }

        static int Count(InventoryState inv, string guid) { int n; inv.Items.TryGetValue(guid, out n); return n; }

        void SyncEquipment()
        {
            foreach (PartySlot slot in Party)
            {
                if (OwnerOf(slot.UnitId) == LocalId)
                {
                    // My character: tell the others when what it wears changes.
                    _wantedEquip.Remove(slot.UnitId);
                    _gear.Forget(slot.UnitId);   // thread "gearowner": mine now; nothing is put back
                    List<string> worn = _game.GetEquipment(slot.UnitId);
                    if (worn == null) continue;
                    string key = string.Join("|", worn.ToArray());
                    string sent;
                    if (_sentEquip.TryGetValue(slot.UnitId, out sent) && sent == key) continue;
                    _sentEquip[slot.UnitId] = key;
                    _game.Log("Sending equipment of " + slot.Name + ": " + string.Join(" ", worn.Select((g, i) => g == "" ? null : i + "=" + (g.Length > 8 ? g.Substring(0, 8) : g)).Where(x => x != null).ToArray()));
                    var data = Protocol.Encode(new Message { Type = MsgType.Equip, UnitId = slot.UnitId, Slots = worn });
                    if (Mode == SessionMode.Host) ToPlayers(data);
                    else NetSend(_hostConn, data);
                }
                else
                {
                    // Someone else's character: keep nudging it towards what its owner reported.
                    List<string> wanted;
                    if (_wantedEquip.TryGetValue(slot.UnitId, out wanted))
                    {
                        NoteGearUndo(slot, wanted);   // thread "gearowner" (#147): before ApplyEquipment, which puts it back
                        _game.ApplyEquipment(slot.UnitId, wanted);
                    }
                }
            }
            WearerCheck();   // #382
        }

        // ---------------------------------------------------------------- one copy, one wearer (#382)
        //
        // Two players can put the same single item on two characters at the same moment (the inventory is shared).
        // The host decides: an owner's list that names an item all of whose copies the host already gives to another
        // character is accepted with those slots empty, the owner's copy is told to take the item off (WearerTopic) and
        // the player gets a line. Every copy also looks for the split each second (Wearer.Yield): this player's own
        // character wearing an item that another character's list needs and cannot get here. The host's own character
        // then gives it up at once (it was put on after the host had given the item away); a joined copy waits
        // Wearer.ClientGraceSeconds for the host's refusal or corrected list first. Switch "wearer".

        public const string WearerTopic = "equip.wearer";
        readonly Dictionary<string, double> _wearerSeen = new Dictionary<string, double>();
        readonly Dictionary<string, double> _wearerAcceptedAt = new Dictionary<string, double>();   // host: when an owner's list was accepted
        /// <summary>Owners' lists the host accepted with slots emptied because another character already had the item.</summary>
        public int WearerRefusals { get; private set; }
        /// <summary>Times a character of this copy's player took an item off for another character's list (refused on the host, or a split seen here).</summary>
        public int WearerYields { get; private set; }
        /// <summary>Splits seen here: an item one of this player's characters wears that another character's list needs ("" for none now).</summary>
        public string WearerSplit { get; private set; } = "";

        string PartyName(string unitId)
        {
            var slot = Party.FirstOrDefault(p => p.UnitId == unitId);
            return slot != null && !string.IsNullOrEmpty(slot.Name) ? slot.Name : null;
        }

        /// <summary>Host: the owner's list with the slots it cannot give emptied; the owner is told.</summary>
        List<string> WearerRefuse(PlayerInfo player, string unitId, List<string> wanted)
        {
            if (!FeatureSwitches.On(FeatureSwitches.Wearer) || wanted == null) return wanted;
            try
            {
                InventoryState inv = _game.GetInventory();
                if (inv == null) return wanted;
                var others = new Dictionary<string, List<string>>();
                foreach (PartySlot slot in Party)
                {
                    if (slot.UnitId == unitId) continue;
                    List<string> list;
                    if (OwnerOf(slot.UnitId) == LocalId || !_wantedEquip.TryGetValue(slot.UnitId, out list)) list = _game.GetEquipment(slot.UnitId);
                    if (list != null) others[slot.UnitId] = list;
                }
                List<Wearer.Pick> refused = Wearer.Contested(unitId, wanted, others, inv.Items);
                if (refused.Count == 0) return wanted;
                WearerRefusals++;
                string items = string.Join(",", refused.Select(p => p.Slot + "=" + p.Item).ToArray());
                _game.Log("Co-op: " + player.Name + "'s equipment for " + unitId + " names an item the host already gives to another character (" + string.Join(", ", refused.Select(p => p.Item + " on " + p.Other).ToArray()) + "): those slots refused");
                foreach (var kv in _connToPlayer)
                    if (kv.Value.Id == player.Id)
                        NetSend(kv.Key, Protocol.Encode(new Message { Type = MsgType.Game, Text = WearerTopic, Values = new Dictionary<string, string> { { "unit", unitId }, { "slots", items }, { "other", PartyName(refused[0].Other) ?? "" } } }));
                Refuse(player.Id, Wearer.RefusedLine(PartyName(unitId), PartyName(refused[0].Other)), new Dictionary<string, string> { { "unit", unitId }, { "kind", "equip" } });
                return Wearer.Without(wanted, refused);
            }
            catch (Exception ex) { _game.Log("Co-op: could not check who wears what: " + ex.Message); return wanted; }
        }

        /// <summary>Owner: the host refused these slots of this character's list; take those items off here.</summary>
        void OnWearerRefused(Dictionary<string, string> v)
        {
            string unit, slots, other;
            if (v == null || !v.TryGetValue("unit", out unit) || !v.TryGetValue("slots", out slots) || OwnerOf(unit) != LocalId) return;
            v.TryGetValue("other", out other);
            var picks = new List<Wearer.Pick>();
            foreach (string part in (slots ?? "").Split(','))
            {
                int cut = part.IndexOf('='), i;
                if (cut > 0 && int.TryParse(part.Substring(0, cut), out i)) picks.Add(new Wearer.Pick { UnitId = unit, Slot = i, Item = part.Substring(cut + 1), Other = other });
            }
            WearerTakeOff(unit, picks, other, false);
        }

        /// <summary>Takes the picks off this player's own character; false when nothing was still there.</summary>
        bool WearerTakeOff(string unitId, List<Wearer.Pick> picks, string otherName, bool sayHere)
        {
            List<string> here = _game.GetEquipment(unitId);
            if (here == null || picks.Count == 0) return false;
            List<string> target = Wearer.Without(here, picks);
            if (target.SequenceEqual(here)) return false;
            string name = PartyName(unitId);
            _game.ApplyEquipment(unitId, target);
            _sentEquip.Remove(unitId);   // what it wears now goes to the others on the next tick
            WearerYields++;
            string line = Wearer.YieldLine(name, otherName);
            _game.Log("Co-op: " + line);
            if (!sayHere) return true;   // a refusal from the host carries its own line
            if (Mode == SessionMode.Client)
            {
                var v = new Dictionary<string, string> { { "reason", line }, { "unit", unitId }, { "kind", "equip" } };
                if (NoteRefusal(v)) { try { _game.OnGameMessage(RefusedTopic, v, HostId); } catch (Exception ex) { _game.Log("Co-op: could not show the line: " + ex.Message); } }
            }
            else { GearNotice = line; GearSerial++; _gearAt = _now; }   // the host's own drag: shown like a gear-owner line
            return true;
        }

        /// <summary>Every copy, once a second: an item this player's character wears that another character's list needs.</summary>
        void WearerCheck()
        {
            if (!FeatureSwitches.On(FeatureSwitches.Wearer) || _wantedEquip.Count == 0) { _wearerSeen.Clear(); WearerSplit = ""; return; }
            try
            {
                InventoryState inv = _game.GetInventory();
                if (inv == null) return;
                var mine = new HashSet<string>();
                var worn = new Dictionary<string, List<string>>();
                foreach (PartySlot slot in Party)
                {
                    List<string> list = _game.GetEquipment(slot.UnitId);
                    if (list == null) continue;
                    worn[slot.UnitId] = list;
                    if (OwnerOf(slot.UnitId) == LocalId) mine.Add(slot.UnitId);
                }
                List<Wearer.Pick> picks = Wearer.Yield(mine, worn, _wantedEquip, inv.Items);
                var keys = new HashSet<string>(picks.Select(p => p.ToString()));
                foreach (string k in _wearerSeen.Keys.Where(k => !keys.Contains(k)).ToList()) _wearerSeen.Remove(k);
                WearerSplit = string.Join("; ", picks.Select(p => p.Item + " on " + (PartyName(p.UnitId) ?? p.UnitId) + " here, wanted by " + (PartyName(p.Other) ?? p.Other)).ToArray());
                double grace = Mode == SessionMode.Host ? 0 : Wearer.ClientGraceSeconds;
                var due = new List<Wearer.Pick>();
                foreach (Wearer.Pick p in picks)
                {
                    double since, accepted;
                    // Host: its own character gives an item up only for a list accepted moments ago (put on in the
                    // second before that list was applied here); an older split (after a load, say) is only logged.
                    bool recent = Mode != SessionMode.Host || (_wearerAcceptedAt.TryGetValue(p.Other ?? "", out accepted) && _now - accepted <= Wearer.HostWindowSeconds);
                    string k = p.ToString();
                    if (!_wearerSeen.TryGetValue(k, out since)) { _wearerSeen[k] = since = _now; _game.Log("Co-op: wearer differs: " + p.Item + " is on " + (PartyName(p.UnitId) ?? p.UnitId) + " here, and " + (PartyName(p.Other) ?? p.Other) + "'s list from the host names it (no unworn copy here)"); }
                    if (recent && _now - since >= grace) due.Add(p);
                }
                foreach (var g in due.GroupBy(p => p.UnitId))
                {
                    var list = g.ToList();
                    if (WearerTakeOff(g.Key, list, PartyName(list[0].Other), true)) foreach (Wearer.Pick p in list) _wearerSeen.Remove(p.ToString());
                }
            }
            catch (Exception ex) { _game.Log("Co-op: could not check who wears what: " + ex.Message); }
        }

        // ---------------------------------------------------------------- automatic save handoff (host)

        /// <summary>Host: save soon and send the result to everyone, who load it automatically.</summary>
        /// <summary>Host, #397 per player: a player still loading the last save past the wait is no longer waited for;
        /// the others keep their own clocks (one slow player no longer clears or restarts everyone's wait).</summary>
        void ExpireAwaitingReady()
        {
            if (_awaitingReady.Count == 0) return;
            foreach (int id in _awaitingReady.ToList())
            {
                double limit = Loads.ScaleFor(AwaitReadySeconds, id), since;   // that player's own loads (C5)
                if (!_awaitingSinceFor.TryGetValue(id, out since)) since = _lastHandoffAt;
                if (_now - since <= limit) continue;
                _awaitingReady.Remove(id); _awaitingSinceFor.Remove(id);
                _game.Log("Co-op: not waiting any longer for " + PlayerName(id) + " to finish loading the last save (" + Secs(_now - since) + " s)");
            }
        }

        bool _newcomerWaiting, _blockLogged;
        float _blockedFor;
        const float NewcomerWaitSeconds = 10f;
        float HandoffRetryStep(float dt) { return Math.Max(dt, 0.01f); }

        /// <summary>
        /// Host (#233): for how many seconds of real time a save for the others has been due while the game refuses to
        /// save (a fight, a conversation, a cutscene); 0 when no save is due, one is being made, sent or loaded. Such a
        /// wait can last a whole fight: nothing is on its way to anyone, so the test bot must not hold its steps for it.
        /// </summary>
        public double HandoffRefusedSeconds
        {
            get { return _handoff == Handoff.Settling && _handoffRefusedSince >= 0 && _saveQueue.Count == 0 && _awaitingReady.Count == 0 ? _now - _handoffRefusedSince : 0; }
        }
        double _handoffRefusedSince = -1;

        /// <summary>Host: who a save that is due but not yet started is for. A player id is added when only that player's
        /// join or resync asked for it; any other request (travel, a story change, ...) sets _handoffForAll. When the
        /// last player named leaves before the save starts and nothing else asked for it, the request is cancelled
        /// (DropPlayer): the others are in step and would otherwise load a save made for nobody.</summary>
        readonly HashSet<int> _handoffFor = new HashSet<int>();
        bool _handoffForAll;

        public void RequestHandoff(string reason, int forPlayer = 0)
        {
            _blockLogged = false;
            if (Mode != SessionMode.Host || !AutoSendSaves || _connToPlayer.Count == 0) return;
            if (_turnEnd != TurnEndStep.Idle) return;   // #396: the hand-over save is the last one
            _handoffReason = reason;
            // n-edge B1 (with audit F1, PR 717): an asker who arrives while the save is being written is a recipient of
            // that save. Before B1 the save went to everyone anyway; now a save made only for joiners would miss them.
            if (_handoff == Handoff.Saving) { if (forPlayer > 0) _handoffFor.Add(forPlayer); else _handoffForAll = true; return; }
            if (_handoff == Handoff.Idle) { _handoffRefusedSince = -1; _handoffFor.Clear(); _handoffForAll = false; }   // #233: a fresh request, not yet refused
            if (forPlayer > 0) _handoffFor.Add(forPlayer); else _handoffForAll = true;
            _handoff = Handoff.Settling;
            _handoffTimer = 0;
        }

        void HandoffTick(float dt)
        {
            if (!_game.InGame) return;

            // Watch for the things only the host's game knows happened.
            string area = _game.AreaId;
            int levels = _game.PartyLevelSum;
            double hours = _game.GameHours;
            if (_watchArea != null)
            {
                // A new area is a loading screen for everyone anyway, so that save is sent straight away.
                // For the rest, clients are told at once and ask for a save only if they really differ.
                if (area != _watchArea) { if (!KingdomScreenTravel(_watchArea, area)) { RequestHandoff("the party travelled"); TravelSeen(); } }
                else if (_kingdomFrom == null && (levels != _watchLevels || hours - _watchHours >= RestJumpHours)) _digestUrgent = true;   // #268: in the kingdom screens, said on the way back
            }
            // Conversations and cutscenes run on the host only, and what they change (who is hostile, who joined,
            // quests) reaches the others through a save once they are over.
            bool storyBusy = _game.StoryBusy;
            if (_watchStoryBusy && !storyBusy) _digestUrgent = true;
            _watchStoryBusy = storyBusy;
            _watchArea = area; _watchLevels = levels; _watchHours = hours;

            _handoffTimer += dt;
            // Never stack saves: wait for players still loading the last one, and leave a gap between two.
            ExpireAwaitingReady();   // #397, per player (docs/design/N-PLAYER.md section 6)
#if COOP_MUT
            if (Mut.On("save_handoff_no_wait_ready")) _awaitingReady.Clear();   // twin: a new save is sent while players still load the last
#endif
            bool clear = HandoffLoadersClear() && _now - _lastHandoffAt >= MinHandoffGapSeconds;
            if (_handoff == Handoff.Settling && _handoffTimer >= HandoffSettleSeconds && _saveQueue.Count == 0 && !clear)
            {
                SaveNotice = "A save for the others is due (" + _handoffReason + "); waiting for them to finish loading the last one.";
                // n-edge C3: the host travelled while someone still loads: the others hear why and, after the same
                // wait as for a refused save, follow by their own area change instead of sitting in the old area.
                if (_awaitingReady.Count > 0) TravelBlocked(HandoffRetryStep(dt), true);
            }
            if (_handoff == Handoff.Settling && _handoffTimer >= HandoffSettleSeconds && _saveQueue.Count == 0 && clear)
            {
                if (_connToPlayer.Count == 0) { _handoff = Handoff.Idle; TravelOver(); return; }
                // #187: the save made in the loading screen of the area change, while it is fresh, instead of a new one
                // (which the game refuses when the party arrived in a fight, a conversation or a cutscene).
                if (TrySendArrivalSave(false)) return;
                if (_travelDue && _game.SaveInProgress) { SaveNotice = "The save made on arrival is still being written..."; return; }
                DiskLowSay();   // #398: a line only; the save is still made (the check after it decides whether it is sent)
                if (_game.BeginSave())
                {
                    _game.Log("Saving for the others: " + _handoffReason);
                    RecoverSaveStarted();
                    _handoff = Handoff.Saving;
                    _handoffTimer = 0;
                    _blockedFor = 0; _newcomerWaiting = false;
                    _handoffRefusedSince = -1;
                    SaveNotice = "Saving for the others (" + _handoffReason + ")...";
                    TravelOver();
                }
                else if (TrySendArrivalSave(true)) return;   // #187: an older arrival save still beats waiting out a fight
                else if (_newcomerWaiting && (_blockedFor += HandoffRetryStep(dt)) >= NewcomerWaitSeconds)
                {
                    TravelBlocked(HandoffRetryStep(dt));
                    TravelKeepFollowers();
                    // Someone is sitting at the menu while the host is in a fight or a conversation, where the game
                    // refuses to save. Send the newest save there is instead of making them wait it out: it gets
                    // them into the area, live corrections do the rest, and if the story has moved on since that
                    // save their state check will ask for a fresh one once saving is possible. Once per newcomer.
                    _newcomerWaiting = false; _blockedFor = 0;
                    _handoff = Handoff.Idle;
                    _handoffRefusedSince = -1;
                    _game.Log("Cannot save now (" + _handoffReason + "); sending an existing save so the newcomer need not wait");
                    SendFallbackSave();
                    if (_travelDue || _handoffForAll) { _handoff = Handoff.Settling; _handoffTimer = 0; }   // #187: the travel save is still owed to the others; n-edge B2: so is any save for everyone (camp, hire, a loaded save)
                    _digestUrgent = true;
                }
                else
                {
                    if (_handoffRefusedSince < 0) _handoffRefusedSince = _now;   // #233
                    if (!_blockLogged) { _blockLogged = true; _game.Log("A save for the others is due (" + _handoffReason + ") but the game will not save now (combat, conversation or cutscene); waiting"); }
                    // Not a quiet moment (combat, dialogue, cutscene, loading). Keep waiting for as long as it takes:
                    // a save taken now may not load to the same state on the other machines.
                    SaveNotice = "Waiting for a quiet moment to save for the others (" + _handoffReason + "): not in combat or dialogue.";
                    TravelBlocked(HandoffRetryStep(dt));
                }
            }
            else if (_handoff == Handoff.Saving)
            {
                if (!_game.SaveInProgress)
                {
                    _handoff = Handoff.Idle;
                    RecoverSaveFinished();
                    SendLatestSave(HandoffRecipients());   // n-edge B1: a save made for a newcomer goes to them, not to everyone
                }
                else if (_handoffTimer > HandoffSaveTimeout)
                {
                    _handoff = Handoff.Idle;
                    SaveNotice = "The automatic save did not finish. Save and press the send button.";
                }
            }
        }

        // ---------------------------------------------------------------- the host in the kingdom screens (#268)
        //
        // The kingdom screen and each settlement screen are areas of their own (GameHelper.EnterKingdomArea and the
        // settlement window load them with Game.LoadArea), so every screen change of a host's kingdom visit used to be
        // "the party travelled": a save loaded on every other copy, and each kingdom click asked for one more. Only the
        // host manages the kingdom (player 2 may look at their own copy; every change there is refused), so now:
        // - Host: going into a kingdom-screen area, and between them, is not travel: no save is sent and the kingdom
        //   clicks there make nothing urgent. Coming back to the area it left from makes one urgent state check (plain
        //   kingdom values are corrected in place, anything else loads the host's save once). Coming back somewhere
        //   else, or while a player is in another area (one that followed the host into the kingdom through a
        //   throne-room conversation), is travel as before.
        // - Client: while the host is in the kingdom screens (its activity code "kingdom", or its area a kingdom-screen
        //   area), a state check whose story differences are only story.kingdom and story.hours ("skip a day" moves the
        //   clock) asks for no save. Others (quests, flags, ...) still do.
        // Off with the switch "kingdomhold".

        /// <summary>Host: the area the host left for the kingdom screens (null while it is not in them).</summary>
        string _kingdomFrom;
        bool _kingdomHolding;
        /// <summary>Host: visits to the kingdom screens; returns to the area left from that sent no save.</summary>
        public int KingdomVisits { get; private set; }
        public int KingdomQuietReturns { get; private set; }
        /// <summary>Client: times a kingdom-only difference was held while the host was in the kingdom screens (one per stretch).</summary>
        public int KingdomHolds { get; private set; }
        /// <summary>Host: true while the host is in the kingdom screens (entered from another area while players were joined).</summary>
        public bool InKingdomScreens { get { return Mode == SessionMode.Host && _kingdomFrom != null; } }
        /// <summary>Host: the area left for the kingdom screens (null while not in them); a return there needs no save in its loading screen.</summary>
        public string KingdomLeftFrom { get { return Mode == SessionMode.Host ? _kingdomFrom : null; } }

        void ResetKingdomScreens() { _kingdomFrom = null; _kingdomHolding = false; KingdomVisits = 0; KingdomQuietReturns = 0; KingdomHolds = 0; }

        bool IsKingdomScreenArea(string area)
        {
            var k = _game as IKingdomScreenGame;
            if (k == null || string.IsNullOrEmpty(area)) return false;
            try { return k.IsKingdomScreenArea(area); }
            catch (Exception ex) { _game.Log("Co-op: could not tell whether " + area + " is a kingdom screen: " + ex.Message); return false; }
        }

        /// <summary>Host, HandoffTick: the host's area changed. True when it is a kingdom-screen change that sends no save.</summary>
        bool KingdomScreenTravel(string from, string to)
        {
            bool on = FeatureSwitches.On(FeatureSwitches.KingdomHold);
            if (on && IsKingdomScreenArea(to))
            {
                if (_kingdomFrom == null)
                {
                    _kingdomFrom = from; KingdomVisits++;
                    _game.Log("Co-op: the host is in the kingdom screens (" + to + "); no save is sent for them, the others take the kingdom's changes when the host is back in " + from);
                }
                return true;
            }
            string left = _kingdomFrom;
            _kingdomFrom = null;
            if (left == null || !on) return false;
            if (to != left)
            {
                _game.Log("Co-op: the host left the kingdom screens for " + to + ", not the area it came from (" + left + "): a save for the others as for any travel");
                return false;
            }
            List<PlayerInfo> elsewhere = PlayersElsewhere();
            if (elsewhere.Count > 0)
            {
                _game.Log("Co-op: the host is back in " + to + " from the kingdom screens, and " + string.Join(", ", elsewhere.Select(p => p.Name).ToArray()) + " in another area: a save for the others as for any travel");
                return false;
            }
            KingdomQuietReturns++;
            _digestUrgent = true;
            _game.Log("Co-op: the host is back in " + to + " from the kingdom screens; no save sent, the state check now brings the kingdom's changes (in place, or one save)");
            return true;
        }

        /// <summary>Client, CompareDigest: true when this check asks for no save because the only story differences are
        /// the kingdom's (and the clock's) while the host is in the kingdom screens.</summary>
        bool KingdomHold(bool storyDiffers, List<string> storyKeys)
        {
            bool held = storyDiffers && Mode == SessionMode.Client && FeatureSwitches.On(FeatureSwitches.KingdomHold)
                && storyKeys.All(k => k == "story.kingdom" || k == "story.hours") && HostInKingdomScreens;
            if (held && !_kingdomHolding)
            {
                KingdomHolds++;
                _game.Log("Co-op: the kingdom differs from the host's (" + string.Join(", ", storyKeys.ToArray()) + ") while the host is in the kingdom screens; no save now, it comes in step when the host is back");
            }
            _kingdomHolding = held;
            return held;
        }

        /// <summary>Client: the host is in the kingdom or a settlement screen, by its activity code or its area.</summary>
        public bool HostInKingdomScreens
        {
            get { return Mode == SessionMode.Client && _welcomed && (_hostAct == Activity.Kingdom || IsKingdomScreenArea(HostArea)); }
        }

        // ---------------------------------------------------------------- travel into a fight or a cutscene (thread "travelsave", issue #187)
        //
        // The save for the others used to be made after the host arrived in a new area. When the party arrives in a
        // fight, a conversation or a cutscene the game refuses to save, and the others stayed in the old area for as
        // long as that took (seen in the game: more than five minutes). Now, in this order:
        // 1. The game layer makes the save in the loading screen of the area change, where the game makes its own
        //    "after entry" autosave (ITravelGame.ArrivalSavePath). It loads into the new area as it was before play
        //    resumed. Sent as soon as the host is in the area; no second save is made.
        // 2. No such save (switched off, refused by the game, not written) and the game refuses to save: both sides
        //    get a line on screen at once, and after TravelWaitSeconds the players still in another area are told the
        //    point the host entered by (TravelTopic) and change area by themselves (ITravelGame.FollowHost); the live
        //    corrections, the state check and catch-up then work as for anyone in the host's area.
        // 3. The save stays due: it is made and sent to everyone when the game allows it again (the fight is over).

        /// <summary>Game-message topic of the host's lines about a travel save that cannot be made, and of the point to follow by. Handled here.</summary>
        public const string TravelTopic = "travel.note";
        /// <summary>Host: how long the game may refuse the travel save before the players left behind are told to follow by themselves.</summary>
        public double TravelWaitSeconds = 8;
        /// <summary>Host: a save made on arrival is sent without trying a fresh one for this long after the host was seen in the new area.</summary>
        public double ArrivalSaveFreshSeconds = 30;
        /// <summary>Client: how long a point to follow by stays good while this copy cannot change area (loading, a conversation).</summary>
        public double FollowKeepSeconds = 60;
        /// <summary>The newest line about a travel save that cannot be made yet ("" when there is nothing to say), on the host and on clients.</summary>
        public string TravelNotice { get { return _travelNotice; } private set { _travelNotice = value ?? ""; Notices.Add("travel", value, _now); } }
        string _travelNotice = "";
        /// <summary>Counts each new TravelNotice (the game layer shows each once on screen).</summary>
        public int TravelSerial { get; private set; }
        /// <summary>Host: saves made on arrival that were sent. Host: times players were told to follow. Client: area changes made to follow the host.</summary>
        public int ArrivalSavesSent { get; private set; }
        public int TravelFollowsAsked { get; private set; }
        public int TravelFollowsDone { get; private set; }
        /// <summary>Host: host-decided orders (non-party units) not sent to a player because that player is in another area.</summary>
        public int OrdersKeptFromOtherArea { get; private set; }

        bool _travelDue, _travelSaid;
        // Design N-PLAYER F7, per player: who has had the "you stay here" line and who the point to follow by, for this
        // arrival. A player who is elsewhere only later (joined or rejoined during the wait) is told too, instead of
        // the two one-shot lines going only to those elsewhere at the first moment.
        readonly HashSet<int> _travelTold = new HashSet<int>(), _travelPointed = new HashSet<int>();
        double _travelBlocked, _travelSeenAt = -1000;
        Dictionary<string, long> _arrivalTable;
        string _followPoint, _followArea;
        int _followStage = -1;   // the host's dungeon stage from the travel note (switch "dungeonkeep"), -1 when none came
        double _followUntil;

        void ResetTravel()
        {
            _travelDue = _travelSaid = false; _travelTold.Clear(); _travelPointed.Clear(); _travelBlocked = 0; _travelSeenAt = -1000;
            _followPoint = _followArea = null; TravelNotice = "";
        }

        /// <summary>Host: the game is in another area than a moment ago; a save for the others is due because of it.</summary>
        void TravelSeen()
        {
            if (_handoff == Handoff.Idle) return;   // no save is due (nobody joined, or automatic saves are off: RequestHandoff did nothing)
            if (_travelSaid) TravelSay("", null, null);   // a line about the previous arrival
            _travelDue = true; _travelSaid = false; _travelTold.Clear(); _travelPointed.Clear(); _travelBlocked = 0; _travelSeenAt = _now;
            _arrivalTable = DecideHost != null ? DecideHost.Table() : null;   // the arrival save's decision table (made in the loading screen)
        }

        /// <summary>Host: the travel save is under way or sent (or nobody is left to send it to): nothing more to wait for.</summary>
        void TravelOver()
        {
            if (!_travelDue) return;
            _travelDue = false; _travelBlocked = 0;
            if (_travelSaid) TravelSay("", null, null);
            _travelSaid = false; _travelTold.Clear(); _travelPointed.Clear();
        }

        /// <summary>Host: the players whose last reported area is not the host's (one that never reported an area counts as elsewhere).</summary>
        List<PlayerInfo> PlayersElsewhere()
        {
            string here = _game.AreaId ?? "";
            var list = new List<PlayerInfo>();
            foreach (PlayerInfo p in _connToPlayer.Values.OrderBy(x => x.Id))
            {
                string theirs;
                if (!_playerArea.TryGetValue(p.Id, out theirs) || theirs != here) list.Add(p);
            }
            return list;
        }

        /// <summary>Host: send the save made in the loading screen of this area change, if there is one. A fresh one
        /// (younger than ArrivalSaveFreshSeconds) is sent first thing; an older one only when the game refuses a new save.</summary>
        bool TrySendArrivalSave(bool evenIfOld)
        {
            if (!_travelDue || !FeatureSwitches.On(FeatureSwitches.TravelSave)) return false;
            var tg = _game as ITravelGame;
            if (tg == null || _game.SaveInProgress) return false;
            if (!evenIfOld && _now - _travelSeenAt > ArrivalSaveFreshSeconds) return false;
            string path = null;
            try { path = tg.ArrivalSavePath; } catch (Exception ex) { _game.Log("Co-op: the save made on arrival could not be looked up: " + ex.Message); }
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            if (_arrivalTable != null) { DecideNoteSave(path, _arrivalTable); _arrivalTable = null; }   // made in the loading screen
            SendSaveFile(new FileInfo(path), null, true);
            if (_saveQueue.Count == 0) return false;   // could not be read: a fresh one as before
            _game.Log("Co-op: the party travelled; sending the save made in the loading screen on arrival (" + Path.GetFileName(path) + ", " + (int)(_now - _travelSeenAt) + " s after arriving)"
                + (evenIfOld ? ": the game will not save now (combat, conversation or cutscene)" : ", no second save needed"));
            ArrivalSavesSent++;
            _handoff = Handoff.Idle; _handoffTimer = 0;
            _blockedFor = 0; _newcomerWaiting = false; _blockLogged = false;
            _digestUrgent = true;
            // The save kept ready (#1, #22): this one, if the game is still as quiet as it was in the loading screen.
            try
            {
                var rg = _game as IRecoverGame;
                if (rg != null && rg.QuietForReadySave && !_game.StoryBusy)
                {
                    Dictionary<string, string> story = StoryPart(SafeDigest());
                    if (story != null) { _readyPath = path; _readyStory = story; _readyAt = _now; _readySkipSaid = false; if (ReadySaveMinutes > 0) _readyDueAt = _now + ReadySaveMinutes * 60; }
                }
            }
            catch (Exception) { }
            TravelOver();
            return true;
        }

        /// <summary>Host, each frame the game refuses the travel save: say so on both sides (once per player), and after
        /// TravelWaitSeconds tell the players still elsewhere the point to follow by (once per player and arrival; a
        /// player who is elsewhere only later, such as one who joined or rejoined during the wait, gets both too).</summary>
        void TravelBlocked(float step, bool loaders = false)
        {
            if (!_travelDue) return;
            _travelBlocked += step;
            string area = _game.AreaId ?? "";
            List<PlayerInfo> behind = PlayersElsewhere();
            if (behind.Count == 0) return;
            List<PlayerInfo> fresh = behind.Where(p => !_travelTold.Contains(p.Id)).ToList();
            if (fresh.Count > 0)
            {
                foreach (PlayerInfo p in fresh) _travelTold.Add(p.Id);
                _travelSaid = true;
                string names = string.Join(", ", behind.Select(p => p.Name).ToArray());
                TravelSay(names + (behind.Count == 1 ? " is" : " are") + " still in the previous area: " + (loaders ? "the save waits for a player who is still loading" : "the game cannot save here yet (a fight, conversation or cutscene on arrival)"),
                    "The host is in " + area + (loaders ? "; its save waits for a player who is still loading" : " and its game cannot save there yet (a fight, conversation or cutscene on arrival)") + "; you stay here for a moment", area, null, fresh);
            }
            if (_travelBlocked < TravelWaitSeconds) return;
            List<PlayerInfo> still = behind.Where(p => !_travelPointed.Contains(p.Id)).ToList();
            if (still.Count == 0) return;
            foreach (PlayerInfo p in still) _travelPointed.Add(p.Id);
            string who = string.Join(", ", still.Select(p => p.Name).ToArray());
            string point = null;
            var tg = _game as ITravelGame;
            try { point = tg != null ? tg.ArrivalPoint : null; } catch (Exception) { }
            if (string.IsNullOrEmpty(point))
            {
                TravelSay(who + (still.Count == 1 ? " stays" : " stay") + " in the previous area until " + (loaders ? "the loading player is in" : "the game lets the host save") + " (how the host got here is not known, so they cannot follow by themselves)",
                    "You stay in this area until " + (loaders ? "the host's save can go (it is in " + area + ", waiting for a player who is still loading)" : "the host's game can save (it is in " + area + ", in a fight, conversation or cutscene)"), area, null, still);
                return;
            }
            TravelFollowsAsked++;
            TravelSay(who + (still.Count == 1 ? " follows" : " follow") + " into " + area + " without a save (" + (loaders ? "the save has waited for a loading player for " : "the game has refused to save for ") + (int)_travelBlocked + " s); the save comes when " + (loaders ? "they have loaded" : "the game allows it"),
                "Following the host into " + area + " by this copy's own area change (its game cannot save there yet); the host's save comes when it can", area, point, still);
        }

        /// <summary>Host (#22 meets #187): an urgent ask from a player who is in the host's area while the travel save
        /// is still due is not answered with an older save, which would load them back into the area the party left.</summary>
        void TravelKeepFollowers()
        {
            if (!_travelDue || _needSave.Count == 0 || !_game.InGame) return;
            string here = _game.AreaId ?? "";
            var followers = _needSave.Where(id => { string a; return _playerArea.TryGetValue(id, out a) && a == here; }).ToList();
            if (followers.Count == 0) return;
            foreach (int id in followers) _needSave.Remove(id);
            _game.Log("Co-op: " + string.Join(", ", followers.Select(PlayerName).ToArray()) + " asked for a save but is in the host's area; no older save is sent (it would load the area the party left), the save comes when the game allows it");
        }

        /// <summary>Host: one line here and one for the players ("" takes the line away), with the area and, to make them
        /// follow, the point. <paramref name="to"/>: only these players (null: every joined player; a "" line always goes to all).</summary>
        void TravelSay(string hostText, string clientText, string area, string point = null, List<PlayerInfo> to = null)
        {
            TravelNotice = hostText ?? "";
            if (TravelNotice != "") { TravelSerial++; _game.Log("Co-op: " + TravelNotice); }
            var values = new Dictionary<string, string> { { "text", clientText ?? "" } };
            if (!string.IsNullOrEmpty(area)) values["area"] = area;
            if (!string.IsNullOrEmpty(point)) values["point"] = point;
            var dungeon = _game as Dungeonkeep.IDungeonStageGame;   // switch "dungeonkeep": the host's stage, for a stage area used twice
            if (!string.IsNullOrEmpty(point) && dungeon != null && dungeon.DungeonStage >= 0) values["stage"] = dungeon.DungeonStage.ToString(System.Globalization.CultureInfo.InvariantCulture);
            byte[] data = Protocol.Encode(new Message { Type = MsgType.Game, Text = TravelTopic, Values = values });
            if (to == null) { ToPlayers(data); return; }
            var ids = new HashSet<int>(to.Select(p => p.Id));
            foreach (KeyValuePair<int, PlayerInfo> c in _connToPlayer.ToList())
                if (ids.Contains(c.Value.Id)) NetSend(c.Key, data);
        }

        /// <summary>Client: the host's line about a travel save that cannot be made, and perhaps the point to follow by.</summary>
        void OnTravelNote(Dictionary<string, string> values)
        {
            string text, area, point;
            if (!_welcomed || values == null || !values.TryGetValue("text", out text)) return;
            text = text ?? "";
            if (text.Length > 300) text = text.Substring(0, 300);
            if (text == "") { TravelNotice = ""; _followPoint = null; return; }
            if (!values.TryGetValue("area", out area) || string.IsNullOrEmpty(area) || area.Length > 200) return;
            if (_game.InGame && _game.AreaId == area) return;   // this copy is with the host already: nothing to say or do
            TravelNotice = text; TravelSerial++;
            _game.Log("Co-op (host): " + text);
            if (values.TryGetValue("point", out point) && !string.IsNullOrEmpty(point) && point.Length <= 100)
            {
                _followPoint = point; _followArea = area; _followUntil = _now + FollowKeepSeconds;
                string stage; _followStage = values.TryGetValue("stage", out stage) ? Dungeonkeep.ParseStage(stage) : -1;
            }
        }

        /// <summary>Client, every frame: make the area change the host asked for once this copy can; drop the line when it is with the host again.</summary>
        void TravelFollowTick()
        {
            if (Mode != SessionMode.Client) return;
            if (!_welcomed) { _followPoint = null; TravelNotice = ""; return; }
            if (TravelNotice != "" && _followPoint == null && _game.InGame && HostArea != "" && !AreaMismatch) TravelNotice = "";
            if (_followPoint == null) return;
            if (ReceivingSave || _loadingHostSave) { _followPoint = null; return; }   // the host's save came after all
            if (_now > _followUntil) { _followPoint = null; _game.Log("Co-op: did not follow the host into " + _followArea + ": this copy could not change area for " + (int)FollowKeepSeconds + " s; waiting for the host's save"); return; }
            if (!_game.InGame || _game.StoryBusy) return;
            if (_game.AreaId == _followArea || (HostArea != "" && HostArea != _followArea)) { _followPoint = null; return; }   // there already, or the host has moved on
            string point = _followPoint, area = _followArea;
            _followPoint = null;
            if (!FeatureSwitches.On(FeatureSwitches.TravelFollow))
            {
                TravelNotice = "The host is in " + area + " and cannot save there yet; following by yourself is switched off, so you stay here until its save comes";
                TravelSerial++; _game.Log("Co-op: " + TravelNotice);
                return;
            }
            var tg = _game as ITravelGame;
            string why = "this game cannot";
            bool ok = false;
            var dungeon = _game as Dungeonkeep.IDungeonStageGame;
            if (dungeon != null) dungeon.HostDungeonStage = _followStage;
            try { ok = tg != null && tg.FollowHost(point, out why); } catch (Exception ex) { why = ex.Message; }
            if (ok)
            {
                TravelFollowsDone++;
                _game.Log("Co-op: following the host into " + area + " by this copy's own area change (no save could be made there); the state check and the host's save, when it can save, bring this copy in step");
            }
            else
            {
                TravelNotice = "Could not follow the host into " + area + " (" + why + "); you stay here until the host's save comes";
                TravelSerial++; _game.Log("Co-op: " + TravelNotice);
            }
        }

        /// <summary>Host: a host-decided order (a non-party unit's) to every player whose copy is in the host's area.
        /// A copy in another area has no such unit; it used to log "unknown unit" for each (#187). One line per 10 s.</summary>
        void ToPlayersInHostArea(byte[] data)
        {
            string here = _game.InGame ? (_game.AreaId ?? "") : null;
            int kept = 0;
            foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer.ToList())
            {
                string theirs;
                if (here != null && _playerArea.TryGetValue(kv.Value.Id, out theirs) && theirs != here) { kept++; continue; }
                NetSend(kv.Key, data);
            }
            if (kept == 0) return;
            OrdersKeptFromOtherArea += kept;
            if (_now - _ordersKeptSaidAt < OtherAreaLogSeconds) return;
            _ordersKeptSaidAt = _now;
            _game.Log("Co-op: orders of units that are not party members are not sent to players in another area (" + OrdersKeptFromOtherArea + " kept back so far)");
        }
        double _ordersKeptSaidAt = -1000;

        // ---------------------------------------------------------------- snapshots only where they can be used (#258)
        //
        // The host used to queue a full snapshot (20-37 KB in a fight) for every player four times a second, whatever
        // the link still held. On a link slower than that stream every order, pause and keep-alive waited behind more
        // and more stale snapshots, and a save sent meanwhile crawled (or, with the priority lane always busy, never
        // left). A snapshot replaces the one before it, so one that cannot leave in time is worth nothing. Now a
        // player gets none while their copy says it is loading or is in another area (the client would throw it away),
        // none while more than one snapshot's worth is still waiting in the priority lane to them, and at most one
        // every SnapshotDuringSaveSeconds (with nothing else waiting) while a save handed out to them is on its way, so
        // the save gets the link. One log line per OtherAreaLogSeconds says what was held back.

        /// <summary>Host: while a save handed out to a player is on its way to them, at most one snapshot this often.</summary>
        public const double SnapshotDuringSaveSeconds = 2;
        /// <summary>Host: snapshots held back since the session began, by reason (loading, elsewhere, behind, save).</summary>
        public readonly Dictionary<string, int> SnapshotsHeld = new Dictionary<string, int>();
        /// <summary>Host: snapshots held back in all since the session began.</summary>
        public int SnapshotsHeldTotal { get { int n = 0; foreach (int v in SnapshotsHeld.Values) n += v; return n; } }
        readonly Dictionary<int, double> _snapSentAt = new Dictionary<int, double>();   // host: connection -> when it last got a snapshot
        /// <summary>#26: the host's per-player baselines and the joined copy's rebuilt frames (switch "snapdelta").</summary>
        public readonly SnapdeltaHost SnapHost = new SnapdeltaHost();
        /// <summary>Host, audit P6: what each player was sent in snapshots since the last call (the five-minute log line),
        /// then the counts start again; "" when nothing was sent.</summary>
        public string SnapshotWindowLine()
        {
            return SnapHost.WindowLine(conn => { PlayerInfo p; return _connToPlayer.TryGetValue(conn, out p) ? "player " + p.Id : null; });
        }
        public readonly SnapdeltaClient SnapClient = new SnapdeltaClient();
        public const string SnapAckTopic = "snap.ack", SnapKeyTopic = "snap.key";
        double _snapKeyAskedAt = -1000;
        /// <summary>Client (#26): time spent decoding and rebuilding snapshot messages, in ticks of Stopwatch, and how many.</summary>
        public long SnapshotDecodeTicks { get; private set; }
        readonly Dictionary<int, int> _snapHeld = new Dictionary<int, int>();           // host: connection -> held back since the last log line
        double _snapHeldSaidAt = -1000;

        // ---- snapshot traffic counters (crowd stress test): game-free, read by the bot's crowd-report (src/Crowd.cs)
        /// <summary>Host: snapshot bytes and snapshots sent to each player (player id) since the session began.</summary>
        public readonly Dictionary<int, long> SnapshotBytesTo = new Dictionary<int, long>();
        public readonly Dictionary<int, int> SnapshotsSentTo = new Dictionary<int, int>();
        /// <summary>Client: snapshot bytes and snapshots received from the host since the session began.</summary>
        public long SnapshotBytesReceived { get; private set; }
        public int SnapshotsReceived { get; private set; }
        /// <summary>The newest snapshot this copy made (host) or received (client): its encoded bytes and units; and the largest so far.</summary>
        /// <summary>Host: snapshots encoded whole (every one with "snapdelta" off; with it on only keyframes and when a link has a backlog).</summary>
        public int SnapshotsEncodedWhole { get; private set; }
        public int LastSnapshotBytes { get; private set; }
        public int LastSnapshotUnits { get; private set; }
        public int MaxSnapshotBytes { get; private set; }
        public int MaxSnapshotUnits { get; private set; }

        void NoteSnapshotMade(int bytes, int units)
        {
            LastSnapshotBytes = bytes; LastSnapshotUnits = units;
            if (bytes > MaxSnapshotBytes) MaxSnapshotBytes = bytes;
            if (units > MaxSnapshotUnits) MaxSnapshotUnits = units;
        }

        void NoteSnapshotTo(int playerId, int bytes)
        {
            long b; SnapshotBytesTo.TryGetValue(playerId, out b); SnapshotBytesTo[playerId] = b + bytes;
            int n; SnapshotsSentTo.TryGetValue(playerId, out n); SnapshotsSentTo[playerId] = n + 1;
        }

        void NoteSnapshotReceived(int bytes, Message m)
        {
            SnapshotBytesReceived += bytes; SnapshotsReceived++;
            NoteSnapshotMade(bytes, m.Units == null ? 0 : m.Units.Count);
        }

        /// <summary>Client (#26): confirm a frame to the host, so its next delta can build on it (only with "snapdelta" on here).</summary>
        void SnapAck(int seq)
        {
            if (!_welcomed || !FeatureSwitches.On(FeatureSwitches.SnapDelta)) return;
            var v = new Dictionary<string, string>(); v["s"] = seq.ToString(System.Globalization.CultureInfo.InvariantCulture);
            NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Game, Text = SnapAckTopic, Values = v }));
        }

        void ResetSnapshotCounters()
        {
            SnapshotBytesTo.Clear(); SnapshotsSentTo.Clear(); SnapshotBytesReceived = 0; SnapshotsReceived = 0;
            LastSnapshotBytes = 0; LastSnapshotUnits = 0; MaxSnapshotBytes = 0; MaxSnapshotUnits = 0;
            SnapHost.Clear(); SnapClient.Clear(); SnapshotDecodeTicks = 0;   // #26
        }

        /// <summary>Host: why the next snapshot is not sent to this player (null: send it). waiting: priority bytes still queued, -1 unknown.</summary>
        string SnapshotHold(int conn, PlayerInfo player, long size, IPriorityBacklog backlog, ISendLanes lanes, out long waiting)
        {
            waiting = -1;
            bool loading;
            if (_connLoading.TryGetValue(conn, out loading) && loading) return "loading";
            string theirs;
#if COOP_MUT
            if (!Mut.On("snap_hold_elsewhere"))   // twin: snapshots go to a player in another area
#endif
            if (_playerArea.TryGetValue(player.Id, out theirs) && theirs != (_game.AreaId ?? "")) return "elsewhere";
            if (size < 0) return null;   // the first pass, before the snapshot is made
            if (backlog != null) waiting = backlog.PriorityBytesWaiting(conn);
            // A save handed out to them and not yet through, as DerivePlayerPhase judges it (SendingSave): pieces still
            // queued here, or (#332) bulk bytes not yet sent on by the network library; it is only asked during a handoff.
            bool saving = _awaitingReady.Contains(player.Id) && !_saveDelivered.Contains(player.Id)
                && (SaveGoingTo(player.Id) || BulkUnsent(lanes, conn) > 0);   // n-edge C2: their own part of the save
#if COOP_MUT
            if (!Mut.On("snap_hold_save"))   // twin: snapshots compete with a save on its way
#endif
            if (saving)
            {
                double last;
                if (waiting > 0 || (_snapSentAt.TryGetValue(conn, out last) && _now - last < SnapshotDuringSaveSeconds)) return "save";
            }
#if COOP_MUT
            if (!Mut.On("snap_hold_behind"))   // twin: snapshots pile up behind a slow link (#295)
#endif
            if (waiting > size) return "behind";
            return null;
        }

        /// <summary>Host: the snapshot to every player who can use it now; the game's snapshot is made only if someone gets it.</summary>
        /// <summary>The host's game hours of the snapshot being applied (NaN: none): a joined copy's frame keeps each
        /// unit's buff times as measured (UnitSnapshot.BuffHours), so ApplySnapshot reads them with Snapdelta.LeftAt.</summary>
        public double AppliedGameHours { get; private set; }

        void SendSnapshots()
        {
            var net = Blackbox.Inner(_net);
            var backlog = net as IPriorityBacklog;
            var lanes = _net as ISendLanes;
            byte[] data = null;
            SnapFrame frame = null;
            List<UnitSnapshot> units = null;
            bool made = false, noted = false;
            // The whole snapshot as bytes. With "snapdelta" on it is needed only for a keyframe (a join, a load, every 10 s)
            // or when a link has a backlog to compare it with, so it is encoded then and not on every snapshot (frame cost).
            Func<byte[]> whole = () =>
            {
                if (data == null)
                {
                    SnapshotsEncodedWhole++;
                    data = Protocol.Encode(frame != null ? Snapdelta.AsSnapshot(frame) : new Message { Type = MsgType.Snapshot, Area = _game.AreaId, Units = units, HasClock = true, HostTime = _now, HostGameHours = SafeGameHours() });
                    if (frame == null) { NoteSnapshotMade(data.Length, units == null ? 0 : units.Count); noted = true; }
                }
                return data;
            };
            foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer)
            {
                long waiting;
                string why = SnapshotHold(kv.Key, kv.Value, -1, null, null, out waiting);
                if (why == null)
                {
                    if (!made)
                    {
                        made = true;
                        units = _game.Snapshot();
                        // #26: with "snapdelta" on, each snapshot is numbered; a player whose copy confirms them gets deltas
                        if (FeatureSwitches.On(FeatureSwitches.SnapDelta)) frame = new SnapFrame { Seq = SnapHost.NextSeq(), Area = _game.AreaId ?? "", HostTime = _now, GameHours = SafeGameHours(), Units = units ?? new List<UnitSnapshot>() };
                        else whole();
                    }
                    // the size matters only against a backlog on the link: with none, a delta never needs the whole snapshot's size
                    long size = frame != null && (backlog == null || backlog.PriorityBytesWaiting(kv.Key) <= 0) ? 0 : whole().Length;
                    why = SnapshotHold(kv.Key, kv.Value, size, backlog, lanes, out waiting);
                }
                if (why == null)
                {
                    bool isKey;
                    byte[] mine = frame != null ? SnapHost.For(kv.Key, frame, whole, _now, out isKey) : data;
                    if (!noted) { NoteSnapshotMade(mine.Length, units == null ? 0 : units.Count); noted = true; }   // with deltas: what the first player got
                    NetSend(kv.Key, mine); _snapSentAt[kv.Key] = _now; NoteSnapshotTo(kv.Value.Id, mine.Length); continue;
                }
                int n; SnapshotsHeld.TryGetValue(why, out n); SnapshotsHeld[why] = n + 1;
                _snapHeld.TryGetValue(kv.Key, out n); _snapHeld[kv.Key] = n + 1;
            }
            if (_snapHeld.Count == 0 || _now - _snapHeldSaidAt < OtherAreaLogSeconds) return;
            _snapHeldSaidAt = _now;
            var parts = new List<string>();
            foreach (KeyValuePair<int, int> kv in _snapHeld.OrderBy(x => x.Key))
            {
                PlayerInfo p;
                if (!_connToPlayer.TryGetValue(kv.Key, out p)) continue;
                long w = backlog != null ? backlog.PriorityBytesWaiting(kv.Key) : -1;
                parts.Add("player " + p.Id + ": " + kv.Value + " held back" + (w >= 0 ? ", " + (w / 1024) + " KB waiting on the link" : ""));
            }
            _snapHeld.Clear();
            if (parts.Count == 0) return;
            string reasons = string.Join(", ", SnapshotsHeld.OrderBy(x => x.Key).Select(x => x.Key + " " + x.Value).ToArray());
            _game.Log("Co-op: snapshots not sent in the last " + (int)OtherAreaLogSeconds + " s (" + string.Join("; ", parts.ToArray()) + "); since the start by reason: " + reasons);
        }

        // ---------------------------------------------------------------- size check on every send (issue #67)
        //
        // The receiving transports (TCP and Steam) close the connection on a message over Protocol.MaxMessageBytes, so
        // one oversized message used to end that player's session with no cause in either log (and a rejoin that got
        // the same message again was dropped again). Every send in this class goes through NetSend or SendBulkTo:
        // a message over the limit is not sent, counted, and named in the log (once per topic every 30 s).

        /// <summary>Messages not sent because they were over Protocol.MaxMessageBytes (since the session began).</summary>
        public int TooLargeRefused { get; private set; }
        readonly Dictionary<string, double> _tooLargeSaidAt = new Dictionary<string, double>();

        bool FitsOnWire(byte[] data, string lane)
        {
            int count, limit;
            bool tooMany = Protocol.TooManyValues(data, out count, out limit);   // audit R11: the decoder's value cap
            if (!tooMany && (data == null || data.Length <= Protocol.MaxMessageBytes)) return true;
            TooLargeRefused++;
            string what;
            if (data[0] == (byte)MsgType.Game) what = "game message '" + Protocol.GameTopic(data) + "'";
            else what = (MsgType)data[0] + " message";
            double said;
            if (!_tooLargeSaidAt.TryGetValue(what, out said) || _now - said >= 30)
            {
                _tooLargeSaidAt[what] = _now;
                if (tooMany) _game.Log("Co-op: " + what + " has too many values to send (" + count + ", limit " + limit + ", " + lane + " lane); not sent, the connection stays up");
                else _game.Log("Co-op: " + what + " is too large to send (" + data.Length + " bytes, limit " + Protocol.MaxMessageBytes + ", " + lane + " lane); not sent, the connection stays up");
            }
            return false;
        }

        /// <summary>Audit P2: end of frame (Main.OnUpdate): what was sent this frame leaves now on a transport that would
        /// otherwise hold it until the next frame's Poll (Steam). Never throws.</summary>
        public void FlushSends()
        {
            var f = Blackbox.Inner(_net) as IFlushSends;   // the recorder notes messages at Send, so going past it is fine
            if (f == null) return;
            try { f.FlushPriority(); } catch (Exception) { }
        }

        void NetSend(int conn, byte[] data)
        {
            if (FitsOnWire(data, "priority")) { Framecost.Sent(data); _net.Send(conn, data); }
        }

        /// <summary>Host only: send to every connection that has completed the join handshake.</summary>
        void ToPlayers(byte[] data, int exceptConn = -1)
        {
            foreach (int conn in _connToPlayer.Keys)
                if (conn != exceptConn) NetSend(conn, data);
        }

        /// <summary>Host only: the same in the bulk lane.</summary>
        void ToPlayersBulk(byte[] data)
        {
            foreach (int conn in _connToPlayer.Keys) SendBulkTo(conn, data);
        }

        // ---------------------------------------------------------------- pausing while someone loads (thread "lanes")
        //
        // Host: while a joined player is in a loading screen (a save handed out, a resync, a newcomer, an area change:
        // their keep-alive says "loading"), the game is paused for everyone through the ordinary pause path, and
        // unpaused when they are all back - but only if the pause is still the mod's own. A player who unpauses
        // during it wins for the rest of that loading (no second pause); a player who pauses keeps their pause.
        // Not started during a conversation or cutscene, and given up after MaxLoadPauseSeconds.

        /// <summary>Host: pause while a player loads, in combat and out of combat.</summary>
        public bool PauseForLoadingInCombat = true, PauseForLoadingOutOfCombat = true;
        /// <summary>Host: whether the party is in combat (set by the game layer; null = never).</summary>
        public Func<bool> InCombat;
        /// <summary>Host: a loading pause is let go after this long, and the game runs on.</summary>
        public double MaxLoadPauseSeconds = 240;
        /// <summary>The latest line about a loading pause ("Paused while X is loading"), on the host and on clients.</summary>
        public string LoadPauseNotice { get; private set; }
        /// <summary>Host: how many times this session has paused the game because a player was loading (for the bot and the log).</summary>
        public int LoadPausesTaken { get; private set; }
        /// <summary>Host: the game is paused now because someone is loading, and that pause is still the mod's.</summary>
        public bool LoadPauseActive { get { return _loadPauseOwned; } }
        /// <summary>Game-message topic of the notice sent to the clients. Handled here, never passed to the game layer.</summary>
        public const string LoadPauseTopic = "lanes.loadpause";

        bool _loadPauseOwned, _loadPauseOverruled, _loadLastPaused, _loadHostWasOut;
        string _loadSaidLine = "";
        double _loadSaidAt = -1000;
        double _loadEpisodeStart = -1;
        string _loadNames = "";

        /// <summary>Host: names of the joined players whose last keep-alive said they are loading.</summary>
        public List<string> LoadingPlayers()
        {
            var names = new List<string>();
            foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer.OrderBy(x => x.Value.Id))
            {
                if (PausesForLoad(kv.Key, kv.Value.Id)) names.Add(kv.Value.Name);
            }
            return names;
        }

        /// <summary>Host (C6): this player's keep-alive says "not in a game", and they were sent a save or have been in the
        /// game on this connection; a newcomer sitting at the main menu with no save sent yet is not loading.</summary>
        bool PausesForLoad(int conn, int playerId)
        {
            bool loading;
            _connLoading.TryGetValue(conn, out loading);
            return Loadpause.CountsAsLoading(loading, _awaitingReady.Contains(playerId), _connWasInGame.Contains(conn));
        }

        /// <summary>Host (C6): joined players whose last keep-alive said they are in a game.</summary>
        int JoinedInGame()
        {
            int n = 0;
            foreach (int conn in _connToPlayer.Keys) { bool loading; if (_connLoading.TryGetValue(conn, out loading) && !loading) n++; }
            return n;
        }

        static readonly List<string> NobodyLoading = new List<string>();

        bool AnyoneLoading()
        {
            foreach (KeyValuePair<int, bool> kv in _connLoading)
            {
                PlayerInfo p;
                if (kv.Value && _connToPlayer.TryGetValue(kv.Key, out p) && PausesForLoad(kv.Key, p.Id)) return true;
            }
            return false;
        }

        void LoadPauseTick()
        {
            if (Mode != SessionMode.Host) return;
            if (!_game.InGame) { _loadHostWasOut = true; return; }   // the host's own loading screen: nothing to pause
            bool paused = _game.Paused;
            if (_loadHostWasOut)
            {
                // Back from the host's own loading screen, which may have reset the pause: not a player's unpause.
                _loadHostWasOut = false;
                _loadLastPaused = paused;
                if (_loadPauseOwned && !paused) _loadPauseOwned = false;
            }
            // Nobody loading (the usual frame): no list, no sort (#152). NobodyLoading is only ever read.
            List<string> loading = AnyoneLoading() ? LoadingPlayers() : NobodyLoading;
            bool combat = false;
            if (InCombat != null) { try { combat = InCombat(); } catch (Exception) { combat = false; } }
            bool wanted = FeatureSwitches.On(FeatureSwitches.PauseLoad) && (combat ? PauseForLoadingInCombat : PauseForLoadingOutOfCombat);
            if (loading.Count == 0 || !wanted)
            {
                if (_loadEpisodeStart >= 0)
                {
                    if (_loadPauseOwned && paused && loading.Count == 0 && DropWaitTakesLoadPause(combat))
                    {
                        // Drophold: the loader was lost in a fight; the drop wait keeps the pause (no unpaused frame between them).
                    }
                    else if (_loadPauseOwned && paused)
                    {
                        _game.Paused = false;
                        LoadPauseSay(loading.Count == 0 ? "Co-op: " + LoadersBackOrLeft() + "; unpaused" : "Co-op: pausing while players load is off; unpaused");
                    }
                    else if (loading.Count == 0) LoadPauseNotice = "";
                }
                _loadEpisodeStart = -1; _loadPauseOwned = false; _loadPauseOverruled = false; _loadNames = "";
                _loadLastPaused = _game.Paused;
                return;
            }
            string names = string.Join(", ", loading.ToArray());
            if (_loadEpisodeStart < 0) { _loadEpisodeStart = _now; _loadPauseOverruled = false; _loadLastPaused = paused; }
            if (_loadLastPaused && !paused && !_loadPauseOverruled)
            {
                // Someone unpaused (here or on another machine) while a player is still loading: their choice stands.
                _loadPauseOverruled = true;
                _loadPauseOwned = false;
                LoadPauseSay("Co-op: unpaused by a player while " + names + (loading.Count > 1 ? " are" : " is") + " loading; not pausing again until they are back");
            }
            double maxLoadPause = Loadpause.MaxSeconds(MaxLoadPauseSeconds, Loads.Scale(MaxLoadPauseSeconds), JoinedInGame());   // #397, C6
            if (!_loadPauseOverruled && _now - _loadEpisodeStart > maxLoadPause)
            {
                _loadPauseOverruled = true;
                if (_loadPauseOwned && paused) { _game.Paused = false; paused = false; }
                _loadPauseOwned = false;
                LoadPauseSay("Co-op: " + names + (loading.Count > 1 ? " are" : " is") + " still loading after " + (int)maxLoadPause + " s; unpaused, playing on");
            }
            if (!_loadPauseOverruled && !_loadPauseOwned && !paused && !_game.StoryBusy)
            {
                _game.Paused = true;
                paused = true;
                _loadPauseOwned = true;
                LoadPausesTaken++;
                _loadNames = names;
                LoadPauseSay("Co-op: Paused while " + names + (loading.Count > 1 ? " are" : " is") + " loading");
            }
            else if (_loadPauseOwned && names != _loadNames)
            {
                _loadNames = names;
                LoadPauseSay("Co-op: Paused while " + names + (loading.Count > 1 ? " are" : " is") + " loading");
            }
            _loadLastPaused = paused;
        }

        /// <summary>Host (drophold): the loading pause ends because its loader is gone; a drop wait that wants the pause in a
        /// fight takes it over as it is, instead of an unpause now and a pause on the next frame (which every copy saw).</summary>
        bool DropWaitTakesLoadPause(bool combat)
        {
            if (_dropWait.Count == 0 || _dropPauseOwned || _dropOverruled) return false;
            bool story = false;
            try { story = _game.StoryBusy; } catch (Exception) { }
            if (!Rejoinhold.PauseWanted(FeatureSwitches.On(FeatureSwitches.RejoinHold), combat, DropPauseOutOfCombat, true, false, story)) return false;
            _dropPauseOwned = true; _dropLastPaused = true;
            DropPausesTaken++;
            LoadPauseSay("Co-op: " + Rejoinhold.PauseNotice(DropPauseWaitingFor, _dropWait.Values.Max() - _now));
            return true;
        }

        /// <summary>Host (drophold): the end-of-loading line, "X is back" only for loaders still in the session.</summary>
        string LoadersBackOrLeft()
        {
            var back = new List<string>(); var left = new List<string>();
            foreach (string n in _loadNames.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries))
                (_connToPlayer.Values.Any(p => p.Name == n) ? back : left).Add(n);
            string s = back.Count > 0 ? Rejoinhold.Names(back) + (back.Count > 1 ? " are" : " is") + " back" : "";
            if (left.Count > 0) s += (s != "" ? "; " : "") + Rejoinhold.Names(left) + " left the session";
            return s != "" ? s : _loadNames + " is back";
        }

        /// <summary>Host, stopping: a loading pause that is still the mod's own is undone.</summary>
        void ReleaseLoadPause()
        {
            if (Mode == SessionMode.Host && _loadPauseOwned && _game.InGame && _game.Paused) _game.Paused = false;
            _loadPauseOwned = false;
        }

        void ResetLoadPause()
        {
            _loadPauseOwned = false; _loadPauseOverruled = false; _loadLastPaused = false; _loadHostWasOut = false; _loadEpisodeStart = -1; _loadNames = "";
            LoadPauseNotice = ""; LoadPausesTaken = 0;
        }

        void LoadPauseSay(string line)
        {
            LoadPauseNotice = line.StartsWith("Co-op: ") ? line.Substring(7) : line;
            if (line != _loadSaidLine || _now - _loadSaidAt >= 10) _game.Log(line);
            _loadSaidLine = line; _loadSaidAt = _now;
            if (Mode == SessionMode.Host && _connToPlayer.Count > 0)
                ToPlayers(Protocol.Encode(new Message { Type = MsgType.Game, Text = LoadPauseTopic, Values = new Dictionary<string, string> { { "text", LoadPauseNotice } } }));
        }

        /// <summary>Client: the host's line about a loading pause, for the mod window and the log.</summary>
        void OnLoadPauseNote(Dictionary<string, string> values)
        {
            string text;
            if (!_welcomed || values == null || !values.TryGetValue("text", out text)) return;
            text = text ?? "";
            if (text.Length > 200) text = text.Substring(0, 200);
            LoadPauseNotice = text;
            _loadNoteAt = _now;   // thread "whopaused": the pause that follows is the host's loading pause, already explained
            if (text != "") _game.Log("Co-op (host): " + text);
        }

        // ---------------------------------------------------------------- leaving and rejoining
        //
        // A host or a player can leave on purpose (a goodbye message), crash (the transport notices the connection
        // closing, or Steam drops them from the lobby), or drop off the network (nothing arrives any more). The last
        // is noticed by silence: both sides send a keep-alive every few seconds that also says whether the sender
        // is in the game or loading, and loading gets a much longer allowance. A client that loses its host goes
        // back to playing on its own at once (no corrections, every character its own), and if the connection was
        // lost rather than closed by the host it tries to get back for a while. A host that loses a player takes
        // their characters back and remembers them, so the same player rejoining gets the same characters.

        /// <summary>Game-message topic of the keep-alive. Handled here, never passed to the game layer.</summary>
        public const string AliveTopic = "leave.alive";
        public float AliveSeconds = 2f;
        /// <summary>Client: after this much silence from the host the window says so (nothing else changes yet).</summary>
        public double HostQuietSeconds = 8;
        /// <summary>Client: silence after which the host counts as gone, when it last said it was in the game.</summary>
        public double HostLostSeconds = 30;
        /// <summary>Client: the same when the host last said it was loading (a loading screen sends nothing for a while).</summary>
        public double HostLostLoadingSeconds = 240;
        /// <summary>Host: silence after which a player counts as gone, and the same while they load.</summary>
        public double PlayerLostSeconds = 45, PlayerLostLoadingSeconds = 300;
        /// <summary>Client, after losing the host: first try after, time between tries, for how long, and how long one try may take.</summary>
        public double RejoinFirstSeconds = 2, RejoinEverySeconds = 10, RejoinForSeconds = 180, RejoinAttemptSeconds = 40;
        /// <summary>Client (#31): after RejoinForSeconds, keep trying every RejoinSlowEverySeconds until RejoinSlowForSeconds
        /// after the first try (a host restarting its game and loading a save takes longer than 3 minutes). 0 = no slow tries.</summary>
        public double RejoinSlowEverySeconds = 30, RejoinSlowForSeconds = 900;
        /// <summary>Client (#71): a host whose keep-alives have said "not in a game" (main menu, or a load) for this long
        /// counts as gone: this copy plays on alone (Rejoin stays offered). 0 = never.</summary>
        public double HostAwaySeconds = 600;
        double _hostAwaySince = -1, _rejoinSlowUntil;
        /// <summary>Host: a known player's old connection that has been quiet this long is replaced by their new one.</summary>
        const double StaleCopySeconds = 6;
        const int MaxRemembered = 32;

        /// <summary>Who this player is across reconnects (the Steam id, or "" without Steam). Sent in Hello; set before joining.</summary>
        public string PlayerKey = "";
        /// <summary>The latest news about people leaving, losing the connection and coming back. Shown in the mod window.</summary>
        public string LeaveNotice { get { return _leaveNotice; } private set { _leaveNotice = value; Notices.Add("leave", value, _now); } }
        string _leaveNotice;
        /// <summary>Sets LeaveNotice to a line whose numbers tick (seconds, attempts): it updates its own line in the
        /// notice list instead of adding one per frame (Noticelog.Counter).</summary>
        void LeaveCounting(string text) { _leaveNotice = text; Notices.Counter("leave", text, _now); }
        /// <summary>Design N-PLAYER F6: the last few notice lines of every kind (leave, pause, travel, switches), so a
        /// newer line does not hide an older one nobody read yet. The mod window shows them.</summary>
        public readonly Noticelog Notices = new Noticelog();
        /// <summary>Session seconds now, for Notices.Recent.</summary>
        public double Now { get { return _now; } }
        /// <summary>Client: automatic reconnecting is under way.</summary>
        public bool Rejoining { get; private set; }
        public int RejoinAttempts { get; private set; }
        /// <summary>Client: a readable name for the host last joined ("127.0.0.1:7777", "Steam lobby ..."), or "".</summary>
        public string RejoinTarget { get; private set; }
        /// <summary>Offline, and the last host joined can be tried again.</summary>
        public bool CanRejoin { get { return Mode == SessionMode.Offline && _rejoinFactory != null; } }

        Func<ITransport> _rejoinFactory;
        double _nextRejoinAt, _rejoinUntil, _attemptStartedAt, _lastHeardHost;
        /// <summary>Client: reconnecting is past its first RejoinForSeconds and tries at the slower rate now (#31).</summary>
        public bool RejoiningSlowly { get { return Rejoining && _now >= _rejoinUntil; } }
        double _backInGameAt;   // when this copy last came out of a loading screen (host or client)
        bool _hostLoading, _quietShown;
        /// <summary>Joined copy: the host's last keep-alive said it is not in a game (loading).</summary>
        public bool HostLoading { get { return Mode == SessionMode.Client && _hostLoading; } }
        bool? _sentAliveInGame;
        float _aliveTimer;
        string _byeReason = "";
        readonly Dictionary<int, double> _heardFrom = new Dictionary<int, double>();            // host: connection -> last message
        readonly Dictionary<int, bool> _connLoading = new Dictionary<int, bool>();              // host: connection -> said it is loading
        readonly HashSet<int> _connWasInGame = new HashSet<int>();                               // host (C6): connections whose keep-alive once said "in a game"
        readonly Dictionary<int, string> _playerKeys = new Dictionary<int, string>();           // host: player id -> identity
        readonly Dictionary<string, List<string>> _departed = new Dictionary<string, List<string>>(); // host: identity -> characters they had
        /// <summary>Host (#107): players let in while an older connection with the same identity still counted as alive -> when.</summary>
        readonly Dictionary<int, double> _helloAt = new Dictionary<int, double>();
        int _rejoinOfId;   // client: the player id held when the connection was lost (sent in the reconnect's Hello), or 0

        /// <summary>Leave on purpose: the others are told (goodbye), and no automatic rejoin follows.</summary>
        public void Leave(string reason)
        {
            SessionMode was = Mode;
            CancelRejoin();
            _byeReason = reason ?? "";
            StopFor("left on purpose" + (string.IsNullOrEmpty(reason) ? "" : ": " + reason));
            if (was == SessionMode.Host) LeaveNotice = "You stopped hosting; the others were told.";
            else if (was == SessionMode.Client) LeaveNotice = "You left the session." + (CanRejoin ? " Press Rejoin to go back." : "");
        }

        /// <summary>Client, offline: try the last host again now, and keep trying for a while.</summary>
        public void Rejoin()
        {
            if (!CanRejoin) return;
            Rejoining = true;
            RejoinAttempts = 0;
            _rejoinUntil = _now + RejoinForSeconds; _rejoinSlowUntil = _now + Math.Max(RejoinForSeconds, RejoinSlowForSeconds);
            _nextRejoinAt = _now;
            LeaveNotice = "Rejoining " + RejoinTarget + "...";
            RejoinTick();
            RefreshPhase();
        }

        /// <summary>Client: give up the automatic reconnecting (and an attempt still under way).</summary>
        public void StopRejoining()
        {
            if (!Rejoining) return;
            CancelRejoin();
            if (Mode == SessionMode.Client && !_welcomed) StopFor("stopped trying to reconnect");
            RefreshPhase();
            LeaveNotice = "Stopped trying to reconnect. Press Rejoin to try again.";
        }

        void CancelRejoin() { Rejoining = false; if (_holdActive) HoldEnd(false, null); }

        void SayBye()
        {
            try
            {
                byte[] data = Protocol.Encode(new Message { Type = MsgType.Bye, Text = _byeReason ?? "" });
                if (Mode == SessionMode.Host && _connToPlayer.Count > 0) ToPlayers(data);
                else if (Mode == SessionMode.Client && _welcomed && _hostConn >= 0) NetSend(_hostConn, data);
                else return;
                ITransport under = Blackbox.Inner(_net);
                for (var lag = under as LagTransport; lag != null; lag = under as LagTransport) { lag.FlushAll(); under = lag.Inner; }   // simulated lag would hold the goodbye past Dispose (#65)
                _net.Poll();   // a Steam transport hands its queue to Steam here, before its own goodbye
                var tcp = under as Transport;
                if (tcp != null) tcp.Flush(300);
            }
            catch (Exception ex) { _game.Log("Co-op: could not say goodbye: " + ex.Message); }
        }

        /// <summary>Client (#71): the host has said "not in a game" (main menu, or loading) for HostAwaySeconds. It is still
        /// there, so this is not a lost connection: say goodbye and play on alone, no automatic reconnecting (it would join a
        /// host at the menu again); Rejoin stays offered.</summary>
        void HostAway()
        {
            int secs = (int)(_now - _hostAwaySince);
            string span = secs >= 120 ? (secs / 60) + " min" : secs + " s";
            LoseHost(true, "", "the host was out of the game for " + span);
            LeaveNotice = "The host has been at the main menu (or loading) for " + span + ", so you play on alone. Your characters are under your control again; you can keep playing. " + Rejoinnote.SoloReplaced(FeatureSwitches.On(FeatureSwitches.SoloBackup))
                + (_rejoinFactory != null ? " Press Rejoin when the host is back in the game." : "");
            Status = "The host is at the main menu";
            LastProblem = LeaveNotice;
            _game.Log("Co-op: " + LeaveNotice);
        }

        /// <summary>Client: the host is gone. Play on alone at once; after a lost (not closed) connection, try to get back.</summary>
        void LoseHost(bool clean, string why, string bye = null)
        {
            if (Mode != SessionMode.Client) return;
            bool retry = !clean && _rejoinFactory != null;
            bool wasJoined = _welcomed;
            // #107: the reconnect's Hello names the player this copy was, so the host replaces that connection even when it
            // has not noticed the drop yet. A clean end (a goodbye either way) leaves nothing to replace.
            _rejoinOfId = retry && _welcomed && LocalId > 0 ? LocalId : 0;
            if (clean) CancelRejoin();   // a host that says goodbye is not chased; Rejoin stays offered
            NoteHostLost(clean);   // #24: before StopFor forgets the last state check
            _byeReason = bye ?? (clean ? "" : "lost the connection");
            if (wasJoined) { _soloTracking = true; _soloSeconds = 0; _soloBackedUp = false; _soloWelcomedFor = 0; _soloSaw = ""; }   // follow-up to #24: what this copy plays from now on is its own until the host's save replaces it
            StopFor(clean ? "the host left the session" : "lost the host: " + why);   // no more corrections; every order runs here again; the goodbye tells a host that is still there
            LeaveNotice = (clean
                    ? "The host left the session" + (string.IsNullOrEmpty(why) ? "" : " (" + why + ")")
                    : HostLostAfterSleep   // #391: the host is most likely fine; this copy was away
                    ? "This computer was asleep or stalled for " + AwaySpan(SleptForSeconds) + " and lost the connection to the host meanwhile — " + (retry ? "reconnecting" : "cannot reconnect automatically; press Rejoin")
                    : "Lost connection to the host — " + (retry ? "trying to reconnect" : "cannot reconnect automatically") + " (" + why + ")")
                + ". Your characters are under your control again; you can keep playing. " + Rejoinnote.SoloReplaced(FeatureSwitches.On(FeatureSwitches.SoloBackup))
                + (clean && _rejoinFactory != null ? " Press Rejoin when the host is back." : "");
            Status = clean ? "The host left the session" : "Lost connection to the host";
            if (bye == null) _game.Log("Co-op: " + LeaveNotice);   // a caller with its own goodbye logs its own line
            LastProblem = LeaveNotice;
            if (!retry) return;
            Rejoining = true;
            RejoinAttempts = 0;
            _rejoinUntil = _now + RejoinForSeconds; _rejoinSlowUntil = _now + Math.Max(RejoinForSeconds, RejoinSlowForSeconds);
            _nextRejoinAt = _now + RejoinFirstSeconds;
            if (Rejoinhold.HoldWanted(FeatureSwitches.On(FeatureSwitches.RejoinHold), clean, wasJoined, _rejoinFactory != null, RejoinHoldSeconds)) HoldBegin();
            RefreshPhase();
        }

        // ---------------------------------------------------------------- switch "rejoinhold": a short drop costs no reload
        // Rules and lines in src/Rejoinhold.cs. Joined copy: a lost connection starts a hold (paused, orders and answers
        // refused, quick reconnects) so nothing is played alone and the rejoin needs no save. Host: a player lost in a fight
        // pauses it until they are back, someone unpauses, or DropPauseSeconds pass. Each joined player holds on its own,
        // and the host waits for each dropped player by identity, so any of N players can drop and come back.

        /// <summary>Joined copy: how long a hold lasts (0 = no hold, the switch's off behaviour).</summary>
        public double RejoinHoldSeconds = Rejoinhold.HoldSeconds;
        /// <summary>Joined copy: during a hold, one reconnect attempt that has no answer after this long is given up and tried anew.</summary>
        public double HoldAttemptSeconds = 6;
        /// <summary>Host: the longest pause for players who dropped in a fight, and whether to pause out of combat too.</summary>
        public double DropPauseSeconds = Rejoinhold.HostPauseSeconds;
        public bool DropPauseOutOfCombat = false;
        /// <summary>Host (review M7): in a fight, a player silent this long (plus 2 round trips, at most 12 s) starts the
        /// drop wait without being dropped: over Steam a silent drop is seen only after HostLostSeconds/PlayerLostSeconds.</summary>
        public double DropSilenceSeconds = Rejoinhold.SilenceSeconds;
        /// <summary>Joined copy: a hold is under way (paused, orders held, reconnecting).</summary>
        public bool RejoinHolding { get { return _holdActive; } }
        public int RejoinHoldsTaken { get; private set; }
        public int RejoinHoldsResumed { get; private set; }
        /// <summary>Joined copy: orders and answers refused during holds (for the log and the bot).</summary>
        public int RejoinHoldRefusals { get; private set; }
        /// <summary>Host: pauses taken for dropped players, and whether one is the mod's own now.</summary>
        public int DropPausesTaken { get; private set; }
        public bool DropPauseActive { get { return _dropPauseOwned; } }
        /// <summary>Host: the players the drop pause waits for, by name.</summary>
        public List<string> DropPauseWaitingFor { get { return _dropWait.Keys.Select(k => _dropNames.ContainsKey(k) ? _dropNames[k] : "?").OrderBy(n => n, StringComparer.Ordinal).ToList(); } }
        /// <summary>Test bot "stall": how a stall is made (null: the main thread sleeps).</summary>
        public Action<double> StallForTest;

        bool _holdActive, _holdPaused, _holdWasOut;
        double _holdStart = -1000, _holdUntil, _holdSaidAt = -1000;
        readonly Dictionary<string, double> _dropWait = new Dictionary<string, double>();     // host: identity -> until when the pause waits for it
        readonly Dictionary<string, string> _dropNames = new Dictionary<string, string>();    // host: identity -> name, for the lines
        bool _dropPauseOwned, _dropOverruled, _dropLastPaused, _dropWasOut;
        readonly HashSet<int> _dropSilent = new HashSet<int>();   // host: connections whose silence already started a drop wait (M7)
        double DropSilence { get { return LagAllowance(DropSilenceSeconds, 2, 12); } }
        int _markHolds, _markResumed, _markLoads, _markPauses;

        /// <summary>Joined copy: the connection was lost; hold instead of playing alone.</summary>
        void HoldBegin()
        {
            _holdActive = true; _holdPaused = false; _holdWasOut = false;
            _holdStart = _now; _holdUntil = _now + RejoinHoldSeconds; _holdSaidAt = -1000;
            _nextRejoinAt = _now + Rejoinhold.TryAt(1);
            RejoinHoldsTaken++;
            HoldPauseIfCan();
            _game.Log("Co-op: rejoin hold: the connection was lost; " + (_holdPaused ? "paused" : "will pause when it can") + ", orders held, reconnecting for up to " + (int)RejoinHoldSeconds + " s");
            HoldSay();
        }

        /// <summary>Pause the game for the hold when it is in a game outside a cutscene or conversation.</summary>
        void HoldPauseIfCan()
        {
            bool inGame = false, story = false;
            try { inGame = _game.InGame; } catch (Exception) { }
            if (!inGame) { _holdWasOut = true; return; }
            try { story = _game.StoryBusy; } catch (Exception) { }
            bool paused = _game.Paused;
            if (_holdWasOut)
            {
                _holdWasOut = false;   // just out of a loading screen, which may have reset the pause: not the player's unpause
                if (_holdPaused && !paused && !story) { _game.Paused = true; return; }
            }
            if (paused) { _holdPaused = true; return; }   // already paused (by anyone): the hold keeps it as its own
            if (story) return;
            _game.Paused = true;
            _holdPaused = true;
        }

        void HoldTick()
        {
            if (!_holdActive) return;
            if (Mode == SessionMode.Client && _welcomed) { HoldEnd(true, null); return; }   // the Welcome normally ends it first
            if (_now >= _holdUntil)
            {
                bool still = false;
                try { still = _game.InGame && _game.Paused; } catch (Exception) { }
                HoldEnd(false, Rejoinhold.EndedNotice("no answer from the host within " + (int)RejoinHoldSeconds + " s", still && _holdPaused));
                return;
            }
            bool inGame = false;
            try { inGame = _game.InGame; } catch (Exception) { }
            if (!inGame) { _holdWasOut = true; }
            else if (_holdPaused && !_holdWasOut && !_game.Paused)
            {
                bool story = false;
                try { story = _game.StoryBusy; } catch (Exception) { }
                if (!story) { HoldEnd(false, Rejoinhold.EndedNotice("you unpaused", false)); return; }   // the player's choice: play on alone
                _holdPaused = false;   // a cutscene took the pause away: pause again after it
            }
            else HoldPauseIfCan();
            if (_now - _holdSaidAt >= 1) HoldSay();
        }

        void HoldSay()
        {
            _holdSaidAt = _now;
            bool story = false;
            try { story = _game.StoryBusy; } catch (Exception) { }
            LeaveCounting(Rejoinhold.HoldNotice(_holdUntil - _now, RejoinAttempts, _holdPaused, story));
            Status = "Reconnecting to the host";
        }

        /// <summary>The hold ends: back in (resumed), or it ran out or was given up. notice null leaves the window line alone.
        /// The game is not unpaused here: back in, the host's pause state follows; otherwise the player unpauses.</summary>
        void HoldEnd(bool resumed, string notice)
        {
            if (!_holdActive) return;
            _holdActive = false;
            double held = _now - _holdStart;
            if (resumed)
            {
                RejoinHoldsResumed++;
                if (_soloSeconds <= 0) { _soloTracking = false; _soloBackedUp = false; }   // nothing was played alone: nothing to back up or replace
                _game.Log("Co-op: rejoin hold: back with the host after " + held.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s (" + RejoinAttempts + " attempt(s)); the host's pause state and corrections follow");
            }
            else
            {
                _game.Log("Co-op: rejoin hold ended after " + held.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s without the host" + (notice != null ? ": " + notice : "; reconnecting stopped"));
                if (Rejoining && _nextRejoinAt > _now + RejoinEverySeconds) _nextRejoinAt = _now + RejoinEverySeconds;
            }
            if (notice != null) { LeaveNotice = notice; LastProblem = notice; Status = "Lost connection to the host"; }
            _holdPaused = false; _holdWasOut = false;
        }

        void HoldRefused()
        {
            RejoinHoldRefusals++;
            if (RejoinHoldRefusals <= 3 || RejoinHoldRefusals % 20 == 0) _game.Log("Co-op: rejoin hold: an order was held back while reconnecting (" + RejoinHoldRefusals + " so far)");
        }

        /// <summary>Game layer (conversation answer hook): true when this copy is holding and must not run the answer itself.</summary>
        public bool HoldRefusesAnswer()
        {
            if (!_holdActive) return false;
            HoldRefused();
            return true;
        }

        /// <summary>Host: a player was lost (not a goodbye): a fight waits for them for up to DropPauseSeconds.</summary>
        void DropPauseNote(string identity, string name)
        {
            if (!FeatureSwitches.On(FeatureSwitches.RejoinHold) || DropPauseSeconds <= 0 || string.IsNullOrEmpty(identity)) return;
            if (!_dropWait.ContainsKey(identity)) _dropOverruled = false;   // review L 668: an unpause during an earlier player's wait does not cover a new drop
            _dropWait[identity] = _now + DropPauseSeconds;
            _dropNames[identity] = name ?? "a player";
        }

        /// <summary>Host (review M7): a player silent for DropSilence in a fight starts the drop wait without being dropped;
        /// a word from them again ends it (DropIdentityBack counts the connection again).</summary>
        void DropSilenceCheck(int conn, PlayerInfo p, double silent, bool loading)
        {
            if (_dropSilent.Contains(conn))
            {
                if (silent < DropSilence) { _dropSilent.Remove(conn); _game.Log("Co-op: rejoin hold: word from " + p.Name + " again"); }
                return;
            }
            // DropSilenceSeconds first: it is never above DropSilence, and DropSilence walks every peer (an allocation),
            // which this per-frame, per-player check must not do while everyone is heard from (Quietalloc).
            if (loading || silent < DropSilenceSeconds || _joining.Contains(p.Id) || _awaitingReady.Contains(p.Id)) return;
            if (silent < DropSilence) return;
            if (!FeatureSwitches.On(FeatureSwitches.RejoinHold) || DropPauseSeconds <= 0) return;
            bool combat = false;
            if (InCombat != null) { try { combat = InCombat(); } catch (Exception) { combat = false; } }
            if (!combat && !DropPauseOutOfCombat) return;
            string identity;
            if (!_playerKeys.TryGetValue(p.Id, out identity)) return;
            string kept = MemoryKey(identity);
            _dropSilent.Add(conn);
            _game.Log("Co-op: rejoin hold: no word from " + p.Name + " for " + (int)silent + " s in a fight; waiting for them without dropping them");
            DropPauseNote(DropWaitKey(p.Id, kept), p.Name);
        }

        /// <summary>
        /// Host: what a drop wait is kept under. Normally the player's memory key, so a reconnect on a new connection (a new
        /// player id) is the same player. For a key-less name two players share (#390), the name cannot tell them apart:
        /// the other one, still in, would end the wait at once. Then the wait is kept under the player id, and only a
        /// reconnect that names that id (RejoinOf) ends it (second review pass, 2026-12-08, L3 of #668).
        /// </summary>
        string DropWaitKey(int playerId, string kept)
        {
            return _sharedIdentities.Contains(kept) ? DropWaitIdPrefix + playerId.ToString(System.Globalization.CultureInfo.InvariantCulture) : kept;
        }

        const string DropWaitIdPrefix = "pid:";

        /// <summary>Host: player id -> the player id it reconnected as the same copy of (Hello's RejoinOf), for drop waits kept by id.</summary>
        readonly Dictionary<int, int> _rejoinedFrom = new Dictionary<int, int>();

        /// <summary>Whether this player is, or reconnected (perhaps more than once) from, the player id <paramref name="id"/>.</summary>
        bool SameCopyAs(int playerId, int id)
        {
            for (int hops = 0; hops < 16; hops++)
            {
                if (playerId == id) return true;
                if (!_rejoinedFrom.TryGetValue(playerId, out playerId)) return false;
            }
            return false;
        }

        /// <summary>Host: the player with this identity (or, for a wait kept by id, that player's copy) is connected again,
        /// in the game and not loading or joining.</summary>
        bool DropIdentityBack(string identity, out bool loading)
        {
            loading = false;
            int waitId = -1;
            if (identity.StartsWith(DropWaitIdPrefix, StringComparison.Ordinal)) int.TryParse(identity.Substring(DropWaitIdPrefix.Length), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out waitId);
            foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer)
            {
                string key;
                if (waitId >= 0) { if (!SameCopyAs(kv.Value.Id, waitId)) continue; }
                else if (!_playerKeys.TryGetValue(kv.Value.Id, out key) || MemoryKey(key) != identity) continue;
                if (_dropSilent.Contains(kv.Key)) continue;   // M7: the silent connection itself is not back
                bool l;
                _connLoading.TryGetValue(kv.Key, out l);
                if (l || _joining.Contains(kv.Value.Id) || _awaitingReady.Contains(kv.Value.Id)) { loading = true; continue; }
                return true;
            }
            return false;
        }

        void DropPauseTick()
        {
            if (Mode != SessionMode.Host || _dropWait.Count == 0) return;
            if (!_game.InGame) { _dropWasOut = true; return; }   // the host's own loading screen
            bool paused = _game.Paused;
            if (_dropWasOut) { _dropWasOut = false; _dropLastPaused = paused; if (_dropPauseOwned && !paused) _dropPauseOwned = false; }
            var back = new List<string>(); var late = new List<string>();
            foreach (KeyValuePair<string, double> kv in _dropWait)
            {
                bool loading;
                if (DropIdentityBack(kv.Key, out loading)) back.Add(kv.Key);
                else if (_now >= kv.Value) late.Add(kv.Key);
            }
            if (_dropPauseOwned && _dropLastPaused && !paused)
            {
                // Someone unpaused (here or on another copy): their choice stands for the rest of this wait.
                _dropPauseOwned = false; _dropOverruled = true;
                LoadPauseSay("Co-op: unpaused by a player while waiting for " + Rejoinhold.Names(DropPauseWaitingFor) + " to reconnect; playing on");
            }
            foreach (string k in back) { _game.Log("Co-op: rejoin hold: " + _dropNames[k] + " is back in the game"); _dropWait.Remove(k); }
            foreach (string k in late) { _game.Log("Co-op: rejoin hold: " + _dropNames[k] + " did not come back within " + (int)DropPauseSeconds + " s"); _dropWait.Remove(k); }
            if (_dropWait.Count == 0)
            {
                if (_dropPauseOwned && paused)
                {
                    string who = Rejoinhold.Names((back.Count > 0 ? back : late).Select(k => _dropNames[k]).ToList());
                    if (AnyoneLoading() && FeatureSwitches.On(FeatureSwitches.PauseLoad))
                    {
                        // Back, but into a loading screen: the loading pause keeps the game paused and ends it as usual.
                        _loadPauseOwned = true; _loadPauseOverruled = false; _loadLastPaused = true;
                        if (_loadEpisodeStart < 0) _loadEpisodeStart = _now;
                        _game.Log("Co-op: rejoin hold: " + who + " came back into a loading screen; the loading pause takes over");
                    }
                    else
                    {
                        _game.Paused = false;
                        LoadPauseSay(late.Count > 0 && back.Count == 0 ? "Co-op: " + who + " did not reconnect within " + (int)DropPauseSeconds + " s; unpaused, playing on" : "Co-op: " + who + (back.Count > 1 ? " are" : " is") + " back; unpaused");
                    }
                }
                _dropPauseOwned = false; _dropOverruled = false; _dropNames.Clear();
                _dropLastPaused = _game.Paused;
                return;
            }
            bool combat = false;
            if (InCombat != null) { try { combat = InCombat(); } catch (Exception) { combat = false; } }
            bool story = false;
            try { story = _game.StoryBusy; } catch (Exception) { }
            if (!_dropPauseOwned && !_dropOverruled && Rejoinhold.PauseWanted(FeatureSwitches.On(FeatureSwitches.RejoinHold), combat, DropPauseOutOfCombat, true, paused, story))
            {
                _game.Paused = true; paused = true;
                _dropPauseOwned = true;
                DropPausesTaken++;
                LoadPauseSay("Co-op: " + Rejoinhold.PauseNotice(DropPauseWaitingFor, _dropWait.Values.Max() - _now));
            }
            _dropLastPaused = paused;
        }

        /// <summary>Host, stopping: a drop pause that is still the mod's own is undone.</summary>
        void ReleaseDropPause()
        {
            if (Mode == SessionMode.Host && _dropPauseOwned && _game.InGame && _game.Paused) _game.Paused = false;
            _dropPauseOwned = false; _dropOverruled = false; _dropWait.Clear(); _dropNames.Clear(); _dropWasOut = false; _dropSilent.Clear();
        }

        // One-way link (PC run 2026-12-07, Old Sycamore): the host's messages kept arriving while nothing this copy sent
        // reached the host, so the host dropped it after 119 s and nothing here noticed. The host echoes this copy's
        // keep-alive clock ("et") in its next keep-alive; when the host's keep-alives keep coming and none has echoed
        // anything for OneWaySeconds, the link only works one way: drop it and reconnect (with the hold: no reload).
        /// <summary>Joined copy: no echo of this copy's keep-alives for this long, over at least OneWayAlives host keep-alives, counts as a one-way link (0 = never).</summary>
        public double OneWaySeconds = 20;
        public const int OneWayAlives = 5;
        /// <summary>Joined copy: one-way links found and dropped this run.</summary>
        public int OneWayDrops { get; private set; }
        double _unechoedSince = -1; int _aliveUnechoed;

        void NoteEcho(Dictionary<string, string> v)
        {
            if (v != null && v.ContainsKey("et")) { _unechoedSince = -1; _aliveUnechoed = 0; return; }
            if (_unechoedSince >= 0 && _now - _unechoedSince > 1) _aliveUnechoed++;   // sent after our keep-alive had time to arrive, and still no echo
        }

        bool OneWayDead()
        {
            if (!FeatureSwitches.On(FeatureSwitches.RejoinHold) || OneWaySeconds <= 0 || _unechoedSince < 0) return false;
            return _now - _unechoedSince > OneWaySeconds && _aliveUnechoed >= OneWayAlives;
        }

        void OneWayLost()
        {
            OneWayDrops++;
            string why = "the host has not heard this copy for " + (int)(_now - _unechoedSince) + " s although its messages arrive here (" + _aliveUnechoed + " keep-alives with no echo)";
            _game.Log("Co-op: one-way link: " + why + "; dropping the connection to reconnect");
            LoseHost(false, why);
        }

        /// <summary>Test bot: counts from here for rejoinhold-expect.</summary>
        public void RejoinHoldMark() { _markHolds = RejoinHoldsTaken; _markResumed = RejoinHoldsResumed; _markLoads = SavesLoaded; _markPauses = DropPausesTaken; }
        public int RejoinHoldsSinceMark { get { return RejoinHoldsTaken - _markHolds; } }
        public int RejoinHoldsResumedSinceMark { get { return RejoinHoldsResumed - _markResumed; } }
        public int SavesLoadedSinceMark { get { return SavesLoaded - _markLoads; } }
        public int DropPausesSinceMark { get { return DropPausesTaken - _markPauses; } }

        /// <summary>One line for the bot and the log.</summary>
        public string RejoinHoldReport
        {
            get
            {
                return "switch " + (FeatureSwitches.On(FeatureSwitches.RejoinHold) ? "on" : "off") + ", holding " + (_holdActive ? "yes" : "no")
                    + ", holds " + RejoinHoldsTaken + " (since mark " + RejoinHoldsSinceMark + "), back within the hold " + RejoinHoldsResumed + " (" + RejoinHoldsResumedSinceMark + ")"
                    + ", held orders " + RejoinHoldRefusals + ", saves loaded since mark " + SavesLoadedSinceMark
                    + ", host drop pauses " + DropPausesTaken + " (" + DropPausesSinceMark + ")" + (_dropPauseOwned ? ", paused for " + Rejoinhold.Names(DropPauseWaitingFor) : "")
                    + ", mode " + Mode + (Mode == SessionMode.Client ? (_welcomed ? " joined" : " joining") : "");
            }
        }

        /// <summary>Test bot "stall": this copy's frame does nothing for that long (the host's own short stall).</summary>
        public void BotStall(double seconds)
        {
            _game.Log("Co-op: test: stalling this copy for " + seconds.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " s");
            if (StallForTest != null) StallForTest(seconds);
            else System.Threading.Thread.Sleep((int)(seconds * 1000));
        }

        // ---------------------------------------------------------------- #56: the recording's game-state track
        // A recording holds every message but not what the game was doing around them. While a recording is open, the
        // session notes (in a game, area, saving, conversation, paused) whenever one changes, and the frame times every
        // FrameNoteSeconds, so a replay can play the game's state back and `replay info` can count what arrived while
        // this copy was not in a game. Nothing is sent; with no recording open this costs one null test a frame.
        public const double FrameNoteSeconds = 10;
        BlackboxRecorder _trackRecorder;
        string _trackKey;
        bool _trackInGame, _trackSaving, _trackStory, _trackPaused; string _trackArea;   // audit P12: the last values read
        int _trackFrames, _trackCapped;
        double _trackSum, _trackMax, _trackSince;

        void GameTrackTick(float dt)
        {
            BlackboxRecorder rec = Blackbox.GameTrackOn ? Blackbox.Of(_net) : null;
            if (rec == null || !rec.Active) { _trackRecorder = null; return; }
            if (!ReferenceEquals(rec, _trackRecorder)) { _trackRecorder = rec; _trackKey = null; _trackFrames = _trackCapped = 0; _trackSum = _trackMax = _trackSince = 0; }
            // audit P12: read the five values into locals; the state and its key are made only when one changed
            bool inGame = false, saving = false, story = false, paused = false; string area = "";
            try { inGame = _game.InGame; } catch (Exception) { inGame = false; }
            try { if (inGame) area = _game.AreaId ?? ""; } catch (Exception) { }   // the getter can throw at the menu
            try { saving = _game.SaveInProgress; } catch (Exception) { }
            try { story = _game.StoryBusy; } catch (Exception) { }
            try { paused = _game.Paused; } catch (Exception) { }
            if (_trackKey == null || inGame != _trackInGame || saving != _trackSaving || story != _trackStory || paused != _trackPaused || area != _trackArea)
            {
                _trackInGame = inGame; _trackSaving = saving; _trackStory = story; _trackPaused = paused; _trackArea = area;
                var g = new GameState { SessionTime = _now, InGame = inGame, Area = area, Saving = saving, Story = story, Paused = paused };
                string key = g.Key;
                if (key != _trackKey) { _trackKey = key; Blackbox.Note(_net, GameTrack.Topic, g.ToValues()); }
            }

            _trackFrames++; _trackSum += dt; _trackSince += dt;
            if (dt > _trackMax) _trackMax = dt;
            if (dt >= 1f) _trackCapped++;   // Main caps a frame at 1 s: a frame of exactly that was longer
            if (_trackSince < FrameNoteSeconds) return;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            Blackbox.Note(_net, GameTrack.FramesTopic, new Dictionary<string, string> {
                { "n", _trackFrames.ToString(inv) }, { "mean", (_trackSum / _trackFrames).ToString("0.#####", inv) }, { "max", _trackMax.ToString("0.####", inv) }, { "capped", _trackCapped.ToString(inv) } });
            _trackFrames = _trackCapped = 0; _trackSum = _trackMax = _trackSince = 0;
        }

        // ---------------------------------------------------------------- follow-up to #24: the solo backup before the host's save replaces it
        // The host dropped and this copy played on alone. On rejoin the host's save (its last one, older than what
        // this copy did alone) is loaded and the solo progress is gone, silently. So: when the host's save is about to be
        // loaded and this copy played on alone for SoloMinSeconds or more, it makes a co-op save first (the file name is
        // shown in the mod window and logged) and loads the host's save once that is written. No quiet moment within
        // SoloWaitSeconds: the host's save is loaded anyway and the window says no backup was made. No host migration.
        public double SoloMinSeconds = Solobackup.MinSoloSeconds, SoloWaitSeconds = Solobackup.WaitSeconds;
        /// <summary>Client: the window line about the backup ("" none), the newest backup's file name, and how many were made this run.</summary>
        public string SoloBackupNotice { get; private set; } = "";
        public string SoloBackupFile { get; private set; } = "";
        public int SoloBackupsMade { get; private set; }
        /// <summary>True while a host save waits for the backup, or the backup is being written.</summary>
        public bool SoloBackupBusy { get { return _soloLoadTarget != null; } }
        bool _soloTracking, _soloBackedUp, _soloSaving;
        string _soloSaw = "";
        /// <summary>Run E: what the solo-backup rule saw (for the bot's failure text; the log excerpts of runs D and E held no such line).</summary>
        public string SoloDiag { get { return "tracking " + _soloTracking + ", " + (int)_soloSeconds + " s alone in a game, backed up " + _soloBackedUp + ", welcomed " + _welcomed + ", switch " + (FeatureSwitches.On(FeatureSwitches.SoloBackup) ? "on" : "off") + "; " + (_soloSaw == "" ? "no host save began since this copy lost the host" : _soloSaw); } }
        double _soloSeconds, _soloWelcomedFor, _soloWaited, _soloRetryAt;
        string _soloLoadTarget;

        bool SoloBackupDue()
        {
            return Solobackup.Due(FeatureSwitches.On(FeatureSwitches.SoloBackup), _game is IRecoverGame, _soloTracking, _soloBackedUp, _soloSeconds, SoloMinSeconds);
        }

        void SoloBackupBegin(string target)
        {
            _soloLoadTarget = target; _soloSaving = false; _soloWaited = 0; _soloRetryAt = 0; _soloBackedUp = true;
            SaveNotice = "Saving your solo progress before loading the host's save...";
            _game.Log("Co-op: this copy played " + (int)_soloSeconds + " s on alone after losing the host; making a backup save before the host's save replaces it");
        }

        void SoloBackupTick(float dt)
        {
            if (_soloTracking && !_welcomed)
            {
                bool inGame = false;
                try { inGame = _game.InGame; } catch (Exception) { }
                if (inGame && !_holdActive) _soloSeconds += dt;   // switch "rejoinhold": a held copy plays nothing alone
            }
            else if (_soloTracking && _soloLoadTarget == null && !ReceivingSave && !_loadingHostSave)
            {
                _soloWelcomedFor += dt;   // back with the host and no save came for this long: nothing of the solo play was replaced
                if (_soloWelcomedFor > Solobackup.GraceSeconds) _soloTracking = false;
            }
            if (_soloLoadTarget == null) return;
            string target = _soloLoadTarget;
            if (Mode != SessionMode.Client || !_welcomed) { _soloLoadTarget = null; _soloSaving = false; _game.Log("Co-op: the host was lost again while the solo backup was made; the host's save is not loaded now"); return; }
            if (_soloSaving)
            {
                if (_game.SaveInProgress) return;
                _soloSaving = false; _soloLoadTarget = null;
                string path = null;
                try { var bg = _game as IBackupGame; var rg = _game as IRecoverGame; path = bg != null ? bg.LastBackupSavePath : rg != null ? rg.LastCoopSavePath : null; } catch (Exception) { }
                SoloBackupFile = string.IsNullOrEmpty(path) ? "" : Path.GetFileName(path);
                SoloBackupsMade++;
                SoloBackupNotice = Solobackup.Notice(SoloBackupFile, true);
                _game.Log("Co-op: " + SoloBackupNotice);
                _soloTracking = false;
                LoadHostSaveNow(target);
                return;
            }
            _soloWaited += dt;
            if (_soloWaited > SoloWaitSeconds)
            {
                _soloLoadTarget = null; _soloTracking = false;
                SoloBackupNotice = Solobackup.Notice("", false);
                _game.Log("Co-op: " + SoloBackupNotice);
                LoadHostSaveNow(target);
                return;
            }
            if (_soloWaited < _soloRetryAt) return;
            bool ready = false;
            try { ready = _game.InGame && !_game.StoryBusy && !_game.SaveInProgress; } catch (Exception) { }
            if (!ready) return;
            bool started;
            try { var bg = _game as IBackupGame; started = bg != null ? bg.BeginBackupSave() : _game.BeginSave(); }
            catch (Exception ex) { _game.Log("Co-op: could not make the solo backup: " + ex.Message); started = false; }
            if (!started) { _soloRetryAt = _soloWaited + 2; return; }
            _soloSaving = true;
        }

        // ---------------------------------------------------------------- #24: the client's rescue save after losing the host
        // The host's game is the truth, but when it crashes everything since its last save is gone, while this copy
        // was in step up to that moment. So: once, at the first quiet moment after an unclean loss, this copy makes a
        // normal co-op save. Client-only; nothing is sent. Game-free: IGame.BeginSave and IRecoverGame's quiet test.
        /// <summary>Client: session time when the host was last lost without a goodbye (-1: never).</summary>
        public double HostLostAt { get; private set; } = -1;
        /// <summary>Client: at that moment the last state check was recent and found this copy in step (nothing, or
        /// only values that differed in that one check), and no host save was arriving or loading.</summary>
        public bool HostLostInStep { get; private set; }
        /// <summary>The state check must be at most this old for "in step"; the save is made within RescueWithinSeconds or not at all.</summary>
        public double RescueCheckMaxAgeSeconds = 60, RescueWithinSeconds = 120;
        /// <summary>Client: rescue saves written this run, the newest one's file name ("" when not known), and the line for the mod window.</summary>
        public int RescueSavesMade { get; private set; }
        public string RescueSaveFile { get; private set; } = "";
        public string RescueNotice { get; private set; } = "";
        /// <summary>True while a rescue save is waiting for a quiet moment or being written.</summary>
        public bool RescueBusy { get { return _rescuePending || _rescueSaving; } }
        double _lastCheckAt = -1000, _rescueElapsed, _rescueStartedAfter, _rescueRetryAt;
        double _lastCheckWall = -1e9;   // #391: real time of the last state check

        // ---------------------------------------------------------------- #391: a copy that slept is not a host that crashed
        /// <summary>A frame whose real time exceeds its (capped) dt by more than this counts as "this copy was away".</summary>
        public double SleptGapSeconds = 30;
        /// <summary>A host loss seen within this many real seconds after such a frame is put down to the sleep.</summary>
        public double SleptGraceSeconds = 60;
        /// <summary>Real seconds of the newest gap (0: none seen), and whether the last host loss came just after one.</summary>
        public double SleptForSeconds { get; private set; }
        public bool HostLostAfterSleep { get; private set; }
        double _lastUpdateWall = -1, _wokeAtWall = -1e9;

        static string AwaySpan(double secs) { int s = (int)Math.Round(secs); return s >= 120 ? (s / 60) + " min" : s + " s"; }

        /// <summary>Every frame: compare the frame's dt with the real time since the last frame (#391). Main caps dt at one
        /// second, so a laptop that slept for ten minutes sees one frame of one second; the transports time out in real time.</summary>
        void SleepTick(float dt)
        {
            double wall = TransferWall();
            double last = _lastUpdateWall;
            _lastUpdateWall = wall;
            if (last < 0) return;
            double gap = wall - last;
            if (gap - dt <= SleptGapSeconds) return;
#if COOP_MUT
            if (Mut.On("slept_copy_not_noticed")) return;
#endif
            SleptForSeconds = gap; _wokeAtWall = wall;
            _game.Log("Co-op: this copy was away for " + AwaySpan(gap) + " (the computer slept or the game stalled); session timers missed that time");
        }
        bool _rescuePending, _rescueSaving;

        void NoteHostLost(bool clean)
        {
            HostLostAfterSleep = false;
            if (clean || !_welcomed) return;   // a goodbye is not a crash; a copy that was never let in has nothing in step
            HostLostAt = _now;
            // #391: the check's age in session time and in real time, whichever is longer (the session clock counts at most
            // one second a frame; tests run it faster than real time). A copy that was just away (asleep, stalled) lost the
            // host because it slept, not because the host crashed, and its state is stale: never in step.
            double wall = TransferWall();
            double checkAge = Math.Max(_now - _lastCheckAt, wall - _lastCheckWall);
#if COOP_MUT
            if (Mut.On("rescue_check_age_session_only")) checkAge = _now - _lastCheckAt;
#endif
            HostLostAfterSleep = SleptForSeconds > 0 && wall - _wokeAtWall <= SleptGraceSeconds;
            HostLostInStep = !HostLostAfterSleep && _lastDiffCount >= 0 && checkAge <= RescueCheckMaxAgeSeconds && (_lastDiffCount == 0 || _lastPersistent == 0)
                && !ReceivingSave && !_loadingHostSave && !AreaMismatch;
            if (_rescueSaving) return;   // one is being written already
            _rescuePending = false; RescueNotice = "";
            if (HostLostAfterSleep) { _game.Log("Co-op: the host was lost just after this copy was away for " + AwaySpan(SleptForSeconds) + " (asleep or stalled); this copy's state is stale, so no rescue save is made"); return; }
            if (!FeatureSwitches.On(FeatureSwitches.Rescue) || !(_game is IRecoverGame)) return;
            if (!HostLostInStep) { _game.Log("Co-op: the host was lost while this copy was not known to be in step; no rescue save is made"); return; }
            _rescuePending = true; _rescueElapsed = 0; _rescueRetryAt = 0;
        }

        /// <summary>Client: the area to name in a Hello ("" = not in a game: the host sends a save). While this copy writes
        /// its rescue save (#24) its game is briefly "not in a game" but still in the area the save was started in; a
        /// quick reconnect (#107) in that moment must not look like a join from the menu (#162).</summary>
        string HelloArea()
        {
            if (_game.InGame) return _game.AreaId ?? "";
            return _rescueSaving && _game.SaveInProgress ? _rescueArea ?? "" : "";
        }
        string _rescueArea;

        /// <summary>Every frame, in a session or not: make the one rescue save at the first quiet moment, then say where it is.</summary>
        void RescueTick(float dt)
        {
            if (!_rescuePending && !_rescueSaving) return;
            if (_holdActive && !_rescueSaving) return;   // switch "rejoinhold": a short drop is not a lost host yet; the clock starts after the hold
            _rescueElapsed += dt;
            if (_rescueSaving)
            {
                if (_game.SaveInProgress) return;
                _rescueSaving = false;
                string path = null;
                try { var rg = _game as IRecoverGame; if (rg != null) path = rg.LastCoopSavePath; } catch (Exception) { }
                RescueSaveFile = string.IsNullOrEmpty(path) ? "" : Path.GetFileName(path);
                RescueSavesMade++;
                string made = RescueSaveFile == "" ? "" : " as " + RescueSaveFile;
                RescueNotice = "The host's game was lost; this copy saved its in-step state" + made + ". If the host's own last save is older, host from this save and let the other player join.";
                _game.Log("Co-op: the host's game was lost; this copy saved its in-step state" + made + " (made " + (int)Math.Round(_rescueStartedAfter) + " s after the loss)");
                return;
            }
            if (Mode == SessionMode.Client && _welcomed)
            {
                _rescuePending = false;
                _game.Log("Co-op: back with the host before a quiet moment came; no rescue save is made");
                return;
            }
            if (!FeatureSwitches.On(FeatureSwitches.Rescue)) { _rescuePending = false; return; }
            if (_rescueElapsed > RescueWithinSeconds)
            {
                _rescuePending = false;
                _game.Log("Co-op: no quiet moment within " + (int)RescueWithinSeconds + " s of losing the host (a fight, conversation or loading screen); no rescue save is made");
                return;
            }
            if (_rescueElapsed < _rescueRetryAt) return;
            bool quiet = false;
            try { var rg = _game as IRecoverGame; quiet = rg != null && _game.InGame && !_game.StoryBusy && !_game.SaveInProgress && rg.QuietForReadySave; } catch (Exception) { }
            if (!quiet) return;
            bool started;
            try { _rescueArea = _game.AreaId; } catch (Exception) { _rescueArea = null; }
            try { started = _game.BeginSave(); }
            catch (Exception ex) { _rescuePending = false; _game.Log("Co-op: could not make the rescue save after losing the host: " + ex.Message); return; }
            if (!started) { _rescueRetryAt = _rescueElapsed + 5; return; }
            _rescuePending = false; _rescueSaving = true; _rescueStartedAfter = _rescueElapsed;
        }

        // ---------------------------------------------------------------- #48: connections that have not said Hello
        /// <summary>Host: at most this many players besides the host. 0 = no cap. Co-op is made for four in all
        /// (docs/design/N-PLAYER.md, D2), so three; the Steam lobby holds Net.P2PTransport.MaxPlayers members, the host included.</summary>
        public int MaxPlayers = 3;
        /// <summary>Host: a connection that has not been let in (no Hello welcomed) is closed after this much session time.</summary>
        public double HelloDeadlineSeconds = 15;
        /// <summary>Host: at most this many such connections at once (the oldest goes), and the biggest first message taken from one.</summary>
        public int MaxStrangers = 8, MaxHelloBytes = 16 * 1024;
        readonly Dictionary<int, double> _strangers = new Dictionary<int, double>();   // connection -> when it came
        readonly HashSet<int> _closedConns = new HashSet<int>();   // closed here: what still comes from them is dropped quietly
        double _refusalLogAt = -1000; int _refusalsUnlogged;

        void NoteStranger(int conn, string from)
        {
            if (_connToPlayer.ContainsKey(conn) || _strangers.ContainsKey(conn)) return;
            _strangers[conn] = _now;
            while (MaxStrangers > 0 && _strangers.Count > MaxStrangers)
            {
                int oldest = _strangers.OrderBy(kv => kv.Value).ThenBy(kv => kv.Key).First().Key;
                DropStranger(oldest, "too many connections waiting to be let in");
            }
        }

        /// <summary>Host: a message from a connection that is not a player yet. Only a Hello of a sensible size is decoded.</summary>
        bool StrangerMaySend(NetEvent e)
        {
            if (_closedConns.Contains(e.ConnId)) return false;
            if (!_strangers.ContainsKey(e.ConnId)) NoteStranger(e.ConnId, "");   // a transport without a Connected event
            if (!_strangers.ContainsKey(e.ConnId)) return false;
            if (e.Data == null || e.Data.Length == 0 || e.Data[0] != (byte)MsgType.Hello) { DropStranger(e.ConnId, "its first message was not a Hello"); return false; }
            if (MaxHelloBytes > 0 && e.Data.Length > MaxHelloBytes) { DropStranger(e.ConnId, "its Hello was too big (" + e.Data.Length + " bytes)"); return false; }
            return true;
        }

        void StrangersTick()
        {
            if (_strangers.Count == 0 || HelloDeadlineSeconds <= 0) return;
            foreach (KeyValuePair<int, double> kv in _strangers.ToList())
                if (_now - kv.Value > HelloDeadlineSeconds) DropStranger(kv.Key, "no Hello in " + (int)HelloDeadlineSeconds + " s");
        }

        void DropStranger(int conn, string why)
        {
            _strangers.Remove(conn);
            _heardFrom.Remove(conn);
            _closedConns.Add(conn);
            RefusalLog("dropped connection " + conn + ": " + why);
            try { _net.Disconnect(conn); } catch (Exception ex) { _game.Log("Co-op: could not close connection " + conn + ": " + ex.Message); }
        }

        /// <summary>One line per refusal, at most one every 5 s (the rest are counted into the next line).</summary>
        void RefusalLog(string text)
        {
            if (_now - _refusalLogAt < 5) { _refusalsUnlogged++; return; }
            _game.Log("Co-op: " + text + (_refusalsUnlogged > 0 ? " (and " + _refusalsUnlogged + " more refusals before this one)" : ""));
            _refusalLogAt = _now; _refusalsUnlogged = 0;
        }

        // ---------------------------------------------------------------- #49: the host lets each joiner of a public lobby in
        //
        // A public Steam lobby ("anyone with the join code") is returned by any Steam lobby search for the game, so the
        // code is no secret. With AskBeforeLettingIn on (the mod window sets it for a public lobby only), a valid Hello
        // from someone the host has not let in yet is parked: the host's window names them (the name they gave) with
        // "Let in" and "Refuse"; the joiner is told it waits. Nothing a parked connection sends is read (no pause, no
        // resync, no answers), exactly like before its Hello. A refusal, or no answer in JoinAskSeconds, is a Reject:
        // the joined copy's Reject path ends its automatic reconnect (no loop) and keeps the reason on screen.
        // Not asked again: a player let in during this session, one the host remembers from this campaign (party
        // memory, #21/#158), and a copy of a player who is still connected. In a Steam lobby the identity is built from
        // the Steam account the transport reports (NetEvent.PeerKey), not from the key the joiner claims.
        // The log names connections, never the joiner's name (#79).

        /// <summary>Host: ask before letting a new player in (set by the mod window for a public Steam lobby).</summary>
        public bool AskBeforeLettingIn;
        /// <summary>Host: a joiner nobody answered is refused after this long.</summary>
        public double JoinAskSeconds = 120;
        /// <summary>Host: a player the host refused is refused again without asking for this long (an asker cannot pester the host).
        /// Kept by Steam account when there is one (#306: a new name does not make a new asker).</summary>
        public double JoinRefusedRememberSeconds = 600;
        public const string JoinAskTopic = "session.joinask";
        public const string JoinRefusedText = "The host did not let you in.";

        public class JoinAsk
        {
            public int Conn;
            public string Name;
            public string Identity;
            /// <summary>#306: the Steam account the ask came from (the full identity when none is known, as on TCP).</summary>
            public string Account;
            public double Since;
            public Message Hello;
        }

        readonly Dictionary<int, JoinAsk> _asking = new Dictionary<int, JoinAsk>();
        readonly HashSet<string> _letInIdentities = new HashSet<string>();
        readonly Dictionary<string, double> _joinRefused = new Dictionary<string, double>();
        readonly Dictionary<int, string> _connPeerKey = new Dictionary<int, string>();
        double _hostAskedUntil;   // client: the host is asking its player about us until then; the reconnect attempt waits

        /// <summary>Host: the newest line about someone asking to join ("" when none), and a counter the game layer shows each new one by.</summary>
        public string JoinAskNotice { get; private set; } = "";
        public int JoinAskSerial { get; private set; }
        /// <summary>Host: how many joiners were let in by the host, refused by the host, and refused for no answer this session.</summary>
        public int JoinsLetIn { get; private set; }
        public int JoinsRefused { get; private set; }
        public int JoinsUnanswered { get; private set; }
        /// <summary>Host: joiners refused without asking the host, because the host refused that account in the last JoinRefusedRememberSeconds (#306; the test bot counts them).</summary>
        public int JoinsRefusedRemembered { get; private set; }

        /// <summary>Host: forget every refusal now (the test bot's way to end a refusal test without waiting ten minutes). Returns how many were forgotten.</summary>
        public int ForgetJoinRefusals()
        {
            int n = _joinRefused.Count;
            _joinRefused.Clear();
            if (n > 0) _game.Log("Co-op: the host forgot " + n + " refused " + (n == 1 ? "player" : "players") + " (test bot)");
            return n;
        }

        /// <summary>Host: who waits for an answer now, oldest first (a copy: the window may act on it).</summary>
        public List<JoinAsk> JoinAsks { get { return _asking.Values.OrderBy(a => a.Since).ThenBy(a => a.Conn).ToList(); } }

        /// <summary>Host: seconds left before an asker is refused for want of an answer.</summary>
        public int JoinAskSecondsLeft(JoinAsk a) { return a == null ? 0 : Math.Max(0, (int)Math.Ceiling(a.Since + JoinAskSeconds - _now)); }

        string IdentityOf(int conn, Message m)
        {
            string verified;
#if COOP_MUT
            if (Mut.On("ident_claimed_key")) return Identity(m.PlayerKey, m.Text);   // twin: the key a joiner claims counts, not the Steam account
#endif
            if (!_connPeerKey.TryGetValue(conn, out verified) || string.IsNullOrEmpty(verified)) return Identity(m.PlayerKey, m.Text);
            if (!string.IsNullOrEmpty(m.PlayerKey) && m.PlayerKey.Trim() != verified)
                _game.Log("Co-op: connection " + conn + " claims another player key than the Steam account it comes from; the account counts");
            return Identity(verified, m.Text);
        }

        /// <summary>#306: what the refusal memory and the one-ask-per-player rule go by: the Steam account the transport
        /// reports when there is one (a joiner can type any name), else the full identity (TCP: no verified account).</summary>
        string AccountOf(int conn, string identity)
        {
            string verified;
#if COOP_MUT
            if (Mut.On("lobby_refusal_by_name")) return identity;   // twin: the refusal memory goes by name and key, not the Steam account (#306)
#endif
            return _connPeerKey.TryGetValue(conn, out verified) && !string.IsNullOrEmpty(verified) ? "account:" + verified : identity;
        }

        bool MustAskHost(string identity)
        {
#if COOP_MUT
            if (Mut.On("lobby_never_ask")) return false;   // twin: a public lobby lets everyone in
#endif
            if (!AskBeforeLettingIn) return false;
            if (MaxPlayers > 0 && _connToPlayer.Count >= MaxPlayers) return false;   // refused as full, nothing to ask
            return !_letInIdentities.Contains(identity) && !_departed.ContainsKey(identity) && !_playerKeys.ContainsValue(identity);
        }

        void AskHost(int conn, Message m, string identity)
        {
            string account = AccountOf(conn, identity);
            double refusedAt;
#if COOP_MUT
            if (!Mut.On("lobby_refusal_forgotten"))   // twin: a refused player can ask again at once
#endif
            if (_joinRefused.TryGetValue(account, out refusedAt) && _now - refusedAt < JoinRefusedRememberSeconds)
            {
                JoinsRefusedRemembered++;
                RejectAsker(conn, JoinRefusedText);
                RefusalLog("refused connection " + conn + " without asking again: the host refused that player " + (int)(_now - refusedAt) + " s ago");
                return;
            }
            foreach (JoinAsk older in _asking.Values.Where(a => a.Account == account && a.Conn != conn).ToList())
            {
                _asking.Remove(older.Conn);   // the same player asking again on a new connection: the newer one waits instead
                _strangers[older.Conn] = _now;   // closed after HelloDeadlineSeconds if it does not go by itself
            }
            JoinAsk ask;
            if (!_asking.TryGetValue(conn, out ask))
            {
                if (MaxStrangers > 0 && _asking.Count >= MaxStrangers)
                {
                    RejectAsker(conn, "Too many players are waiting for the host's answer; try again later.");
                    RefusalLog("refused connection " + conn + ": " + _asking.Count + " players already wait for the host's answer");
                    return;
                }
                ask = new JoinAsk { Conn = conn, Since = _now };
                _asking[conn] = ask;
            }
            ask.Name = Clean(m.Text); ask.Identity = identity; ask.Account = account; ask.Hello = m;
            _strangers.Remove(conn);   // no Hello deadline while the host is asked; JoinAskSeconds instead
            NetSend(conn, Protocol.Encode(new Message { Type = MsgType.Game, Text = JoinAskTopic, Values = new Dictionary<string, string> { { "seconds", ((int)JoinAskSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture) } } }));
            JoinAskNotice = JoinAskLine();
            JoinAskSerial++;
            _game.Log("Co-op: connection " + conn + " asks to join; waiting up to " + (int)JoinAskSeconds + " s for the host's answer");
        }

        /// <summary>Host: let a waiting joiner in (the mod window's "Let in"). False when they are no longer waiting.</summary>
        public bool LetIn(int conn)
        {
            JoinAsk ask;
            if (Mode != SessionMode.Host || !_asking.TryGetValue(conn, out ask)) return false;
            _asking.Remove(conn);
#if COOP_MUT
            if (!Mut.On("lobby_letin_forgotten"))   // twin: a let-in joiner is parked and asked about again
#endif
            _letInIdentities.Add(ask.Identity);
            _joinRefused.Remove(ask.Account);
            JoinsLetIn++;
            JoinAskNotice = JoinAskLine();   // another joiner may still wait
            _game.Log("Co-op: the host let connection " + conn + " in");
            HostReceive(conn, ask.Hello);   // the same Hello again; this time it is welcomed (or refused as full)
            return true;
        }

        /// <summary>Host: refuse a waiting joiner (the mod window's "Refuse"). False when they are no longer waiting.</summary>
        public bool RefuseJoin(int conn)
        {
            JoinAsk ask;
            if (Mode != SessionMode.Host || !_asking.TryGetValue(conn, out ask)) return false;
            _asking.Remove(conn);
            _joinRefused[ask.Account] = _now;
            JoinsRefused++;
            JoinAskNotice = JoinAskLine();
            RejectAsker(conn, JoinRefusedText);
            _game.Log("Co-op: the host refused connection " + conn);
            return true;
        }

        void RejectAsker(int conn, string text)
        {
            NetSend(conn, Protocol.Encode(new Message { Type = MsgType.Reject, Text = text }));
            _strangers[conn] = _now;   // the refused copy leaves by itself; if not, it is closed after HelloDeadlineSeconds
        }

        void AskerLeft(int conn)
        {
            if (!_asking.Remove(conn)) return;
            _game.Log("Co-op: connection " + conn + " went away while the host was being asked");
            JoinAskNotice = JoinAskLine();
        }

        void JoinAskTick()
        {
#if COOP_MUT
            if (Mut.On("lobby_no_timeout")) return;   // twin: an unanswered joiner waits for ever
#endif
            if (_asking.Count == 0) return;
            foreach (JoinAsk ask in _asking.Values.Where(a => _now - a.Since >= JoinAskSeconds).ToList())
            {
                _asking.Remove(ask.Conn);
                JoinsUnanswered++;
                RejectAsker(ask.Conn, "The host did not answer your request to join within " + (int)JoinAskSeconds + " s. Ask them to open the co-op mod window, then join again.");
                _game.Log("Co-op: connection " + ask.Conn + " was refused: the host did not answer in " + (int)JoinAskSeconds + " s");
                JoinAskNotice = JoinAskLine();
            }
        }

        /// <summary>Host: one line naming every joiner still waiting for the host's answer, oldest first ("" when none).
        /// With two or three strangers asking at once, the newest asker's line no longer hides the others, and letting
        /// one in keeps the line for the rest (sync lesson 8).</summary>
        string JoinAskLine()
        {
            var names = _asking.Values.OrderBy(a => a.Since).ThenBy(a => a.Conn).Select(a => a.Name ?? "").Where(n => n != "").ToList();
            if (names.Count == 0) return "";
            string who = names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1).ToArray()) + " and " + names[names.Count - 1];
            return who + (names.Count == 1 ? " asks" : " ask") + " to join. Open the co-op mod window to let " + (names.Count == 1 ? "them" : "each") + " in or refuse (" + (int)JoinAskSeconds + " s).";
        }

        void ResetJoinAsks()
        {
            _asking.Clear(); _letInIdentities.Clear(); _joinRefused.Clear(); _connPeerKey.Clear();
            _hostAskedUntil = 0;
            JoinAskNotice = ""; JoinAskSerial = 0;
            JoinsLetIn = JoinsRefused = JoinsUnanswered = JoinsRefusedRemembered = 0;
        }

        /// <summary>Client: the host is being asked to let this player in.</summary>
        void OnJoinAsked(Dictionary<string, string> values)
        {
            if (_welcomed) return;
            string text; int seconds;
            if (values == null || !values.TryGetValue("seconds", out text) || !int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out seconds) || seconds <= 0 || seconds > 3600) seconds = 120;
            _hostAskedUntil = _now + seconds + 20;   // the host's own deadline ends it with a Reject; this is only for a host that went silent
            Status = "The host is asked to let you in; waiting for their answer (up to " + seconds + " s)...";
            _game.Log("Co-op: the host is asked to let this player in (up to " + seconds + " s)");
        }

        /// <summary>Host: a player is gone. Their characters come back to the host at once and are remembered for their return.</summary>
        void DropPlayer(int conn, string how, bool lost = false)
        {
            PlayerInfo gone;
            if (!_connToPlayer.TryGetValue(conn, out gone)) return;
            _connToPlayer.Remove(conn);
            _closedConns.Add(conn);
            _connLoading.Remove(conn); _connWasInGame.Remove(conn);
            _snapSentAt.Remove(conn); _snapHeld.Remove(conn);   // #258
            SnapHost.Drop(conn);   // #26
            _peers.Remove(conn);
            double lastHeard;
            bool everHeard = _heardFrom.TryGetValue(conn, out lastHeard);
            _heardFrom.Remove(conn);
            _dropSilent.Remove(conn);   // switch "rejoinhold" (M7)
            _helloAt.Remove(gone.Id);
            Loads.ForgetPeer(gone.Id);   // a slow player who left no longer stretches the others' waits
            _awaitingSinceFor.Remove(gone.Id);
            Players.RemoveAll(p => p.Id == gone.Id);
            Action<int, string, string, bool> dropped = PlayerDropped;   // thread "playreport"
            if (dropped != null) try { dropped(gone.Id, gone.Name, how, lost); } catch (Exception ex) { _game.Log("Co-op: report after a player left failed: " + ex.Message); }
            _recHost.Drop(gone.Id);   // step S4
            List<string> units = _entities.UnitsOwnedBy(gone.Id);
            foreach (string key in units)
            {
                if (FeatureSwitches.On(FeatureSwitches.Entitytable)) _entities.GrantTo(key, HostId, "left");   // step S2: still theirs; the host plays them until they are back
                else _entities.SetOwner(key, HostId);   // their characters return to the host
                _sentEquip.Remove(key); _wantedEquip.Remove(key);
            }
            string identity;
            bool told = true;   // #390: false when their characters are not kept for them (a name two key-less players share)
            if (_playerKeys.TryGetValue(gone.Id, out identity))
            {
                _playerKeys.Remove(gone.Id);
                List<string> before;
                string kept = MemoryKey(identity);   // #390
                if (_departed.TryGetValue(kept, out before)) units = units.Union(before).ToList();   // #21: those remembered but not in the party now
                if (_sharedIdentities.Contains(kept)) told = false;
                else if (_departed.ContainsKey(kept) || _departed.Count < MaxRemembered) _departed[kept] = units;
                if (lost) DropPauseNote(DropWaitKey(gone.Id, kept), gone.Name);   // switch "rejoinhold": a fight waits a moment for them
                if (BotForgetOnLeave) { BotForgetOnLeave = false; ForgetSessionMemory(); }   // test bot (partymemory): only the file remembers them now
            }
            PlayerInfo heir = identity != null && everHeard ? SameCopyBackAlready(identity, lastHeard) : null;
            _awaitingReady.Remove(gone.Id);   // do not hold the next save for someone who is not there
            if (_handoff == Handoff.Settling && !_handoffForAll && !_travelDue && _handoffFor.Remove(gone.Id) && _handoffFor.Count == 0 && _saveQueue.Count == 0)
            {
                // the save was due only for this player's join or resync and has not started: nobody is waiting for it
                _handoff = Handoff.Idle; _newcomerWaiting = false; _blockedFor = 0; _handoffRefusedSince = -1; _blockLogged = false;
                _game.Log("Co-op: " + gone.Name + " left before the save due for them was made; no save is made");
            }
            _needSave.Remove(gone.Id);
            _joining.Remove(gone.Id); _reportedPhase.Remove(gone.Id); _playerArea.Remove(gone.Id); _saveDelivered.Remove(gone.Id);
            _sendWatch.Remove(gone.Id); _sendSentAt.Remove(gone.Id); _sendStartFor.Remove(gone.Id); _saveCursors.Forget(gone.Id);
            _savePartsHave.Remove(gone.Id);   // #25
            _partsSentTo.Remove(gone.Id); _partsBaseOf.Remove(gone.Id); _partsSentHist.Remove(gone.Id); _packCan.Remove(gone.Id); _packRefused.Remove(gone.Id); _linkKBps.Remove(gone.Id);   // #25 step 2: a player back after this gets the whole save
            PhaseMachine gonePhase;
            if (_playerPhases.TryGetValue(gone.Id, out gonePhase)) { MovePlayerPhase(gone.Id, gonePhase, SessionPhase.Leaving, "left: " + how); _playerPhases.Remove(gone.Id); }
            _lastResync.Remove(gone.Id);
            if (_bothTheirs.Remove(gone.Id)) BothSwitchesWarn(gone.Name, null);   // #394
            _lobbyDirty = true;
            LeaveNotice = gone.Name + " left the session (" + how + "). "
                + (units.Count > 0 ? UnitNames(units) + (units.Count == 1 ? " is" : " are") + " under your control again" + (told ? "; if " + gone.Name + " rejoins, they get " + (units.Count == 1 ? "it" : "them") + " back." : " (another player has the same name, so they are not kept for them).") : "They had no characters.");
            _game.Log(gone.Name + " left - " + LeaveNotice);
            if (heir != null) AdoptOldCopy(heir, gone, identity, how);
        }

        /// <summary>Host (#107): the connection being dropped never spoke again after a player with the same identity was
        /// let in beside it. Then that newer player is the same copy, back before the host noticed the drop (an older build,
        /// which does not say so in its Hello). A real second copy keeps talking, so it is never taken for this.</summary>
        PlayerInfo SameCopyBackAlready(string identity, double oldLastHeard)
        {
            PlayerInfo found = null;
            foreach (PlayerInfo p in Players)
            {
                string key; double at;
                if (!_playerKeys.TryGetValue(p.Id, out key) || key != identity || !_helloAt.TryGetValue(p.Id, out at) || at < oldLastHeard) continue;
                if (found != null) return null;   // two candidates: not clear whose they are, the host hands them out
                found = p;
            }
            return found;
        }

        /// <summary>Host (#107): what GiveBackCharacters does on a Hello, for a player who is in already, plus the old name.</summary>
        void AdoptOldCopy(PlayerInfo heir, PlayerInfo gone, string identity, string how)
        {
            _helloAt.Remove(heir.Id);
            string was = heir.Name;
            if (heir.Name != gone.Name && !Players.Any(p => p.Name == gone.Name)) heir.Name = gone.Name;
            GiveBackCharacters(heir, identity);
            _departed.Remove(MemoryKey(identity));   // #390
            _lobbyDirty = true;
            if (LeaveNotice == null || !LeaveNotice.StartsWith(heir.Name + " is back: ", StringComparison.Ordinal))   // another player's "is back" line must not hide this one
                LeaveNotice = heir.Name + "'s old connection was closed (" + how + "); they are in on the new one.";
            _game.Log("Co-op: " + was + " is the same player as " + gone.Name + " on a new connection (the old one never spoke again: " + how + ")"
                + (was != heir.Name ? "; listed as " + heir.Name + " again" : ""));
        }

        /// <summary>Host, the session full: the connection of this identity heard from longest ago is dropped so its new
        /// connection can come in. False when there is none.</summary>
        bool ReplaceOwnCopyWhenFull(string identity, int newConn)
        {
            int oldest = -1; double oldestHeard = double.MaxValue;
            foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer)
            {
                string other; double heard;
                if (kv.Key == newConn || !_playerKeys.TryGetValue(kv.Value.Id, out other) || other != identity) continue;
                if (!_heardFrom.TryGetValue(kv.Key, out heard)) heard = double.MinValue;
                if (heard < oldestHeard) { oldestHeard = heard; oldest = kv.Key; }
            }
            if (oldest < 0) return false;
            DropPlayer(oldest, "came back on a new connection while the session was full");
            _net.Disconnect(oldest);
            return true;
        }

        /// <summary>Host, the session full: when one identity holds two or more connections, the one of them heard from
        /// longest ago is dropped. False when nobody counts twice.</summary>
        bool ReplaceDoubleCopyWhenFull(int newConn)
        {
            foreach (IGrouping<string, KeyValuePair<int, PlayerInfo>> g in _connToPlayer.Where(kv => kv.Key != newConn)
                .GroupBy(kv => { string k; return _playerKeys.TryGetValue(kv.Value.Id, out k) ? k : ""; }))
                if (g.Key != "" && g.Count() > 1) return ReplaceOwnCopyWhenFull(g.Key, newConn);
            return false;
        }

        /// <summary>Host: the same player on a new connection while the old one has gone quiet: the old one is dropped first.</summary>
        /// rejoinOf (#107): the player id the newcomer says it had before its connection dropped (0 = a first join); that
        /// connection is replaced even when the host heard from it a moment ago, since only the client noticed the drop.
        /// True when a connection with this identity was kept as alive (another copy, or an older build's quick reconnect).
        bool DropStaleCopyOf(string identity, int newConn, int rejoinOf)
        {
            bool kept = false;
            foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer.ToList())
            {
                string other;
                if (kv.Key == newConn || !_playerKeys.TryGetValue(kv.Value.Id, out other) || other != identity) continue;
                double heard;
                bool named = rejoinOf > 0 && kv.Value.Id == rejoinOf;
#if COOP_MUT
                if (Mut.On("rejoin_named_ignored")) named = false;   // twin: a reconnect that names its old player id is not trusted (#107)
#endif
                bool wasHeard = _heardFrom.TryGetValue(kv.Key, out heard);
                if (!named && wasHeard && _now - heard < StaleCopySeconds) { kept = true; continue; }   // alive: another copy with the same name
                // Review M7: the old connection had gone silent (the host had not noticed the drop yet): the player was
                // away from the fight, so the drop wait runs until they are in again. A wait the silence already started
                // is kept as it is.
                bool silentDrop = named && (!wasHeard || _now - Math.Max(heard, _backInGameAt) >= DropSilence) && !_dropSilent.Contains(kv.Key);
                DropPlayer(kv.Key, named ? "reconnected: their copy lost this connection" : "came back on a new connection", silentDrop);
                _net.Disconnect(kv.Key);
            }
            return kept;
        }

        /// <summary>
        /// Host: the player id for a person who says Hello (docs/design/N-PLAYER.md section 2.2, switch "seats"). A person
        /// who was here before in this session gets the id they had (their seat), unless a live copy uses it; a new person
        /// gets the lowest id no one has had this session. So ids stay 1-3 with four players and a rejoin keeps its id
        /// (the bot's letters, logs and per-player counters keep naming the same person). Off: a new id on every Hello.
        /// </summary>
        int SeatFor(string identity, int rejoinOf = 0)
        {
            if (!FeatureSwitches.On(FeatureSwitches.Seats)) return _nextPlayerId++;
            string key = MemoryKey(identity) ?? "";
            int id;
            // Third review pass (seats + rejoinhold): a key-less name two players hold does not say which of them this is;
            // seating by it gave one the other's id, and that ended the other's drop wait. Such a copy gets back the id it
            // names (when that id was handed to this name and is free), else a fresh one.
            if (key != "" && _sharedIdentities.Contains(key))
            {
                string had;
                if (rejoinOf > 0 && rejoinOf != HostId && Players.All(p => p.Id != rejoinOf) && _seatKeyOf.TryGetValue(rejoinOf, out had) && had == key)
                {
                    ForgetSeatState(rejoinOf);
                    return rejoinOf;
                }
                key = "";
            }
            else if (key != "" && _seatOf.TryGetValue(key, out id) && Players.All(p => p.Id != id))
            {
                ForgetSeatState(id);
                return id;
            }
            // Every id handed out this session is taken, not only the ones in _seatOf: an id a second live copy of one
            // person had is never given to a new person, who would otherwise inherit what was left keyed by it.
            var taken = new HashSet<int>(_seatOf.Values);
            taken.UnionWith(_seatsGiven);
            foreach (PlayerInfo p in Players) taken.Add(p.Id);
            id = 1;
            while (id == HostId || taken.Contains(id)) id++;
            if (key != "" && !_seatOf.ContainsKey(key)) _seatOf[key] = id;   // a second live copy of one person gets a fresh id and keeps none
            _seatsGiven.Add(id);
            string named = MemoryKey(identity) ?? "";
            if (named != "") _seatKeyOf[id] = named;
            if (id >= _nextPlayerId) _nextPlayerId = id + 1;
            return id;
        }

        /// <summary>Host: what an earlier connection of this seat left keyed by its id, so a returning person starts clean.</summary>
        void ForgetSeatState(int id)
        {
            _awaitingReady.Remove(id); _saveDelivered.Remove(id); _needSave.Remove(id); _joining.Remove(id);
            _sendWatch.Remove(id); _sendSentAt.Remove(id); _sendStartFor.Remove(id); _helloAt.Remove(id); _saveCursors.Forget(id);
            _lastResync.Remove(id); _repairAnsweredAt.Remove(id); _checkAnsweredFor.Remove(id); _awaitingSinceFor.Remove(id);
            if (_saveFor != null) _saveFor.Remove(id);
            _playerAct.Remove(id); _playerLight.Remove(id); _catchUpAnsweredAt.Remove(id); _partsResend.Remove(id);
            Loads.ForgetPeer(id);
        }

        /// <summary>Host: a player who left earlier is back: the characters they had, and the host has not handed elsewhere, are theirs again.</summary>
        void GiveBackCharacters(PlayerInfo player, string identity)
        {
            List<string> units;
#if COOP_MUT
            if (Mut.On("rejoin_no_giveback")) return;   // twin: a player who comes back gets none of their characters
#endif
            identity = MemoryKey(identity);   // #390: by the account, whatever the name
            if (!_departed.TryGetValue(identity, out units)) return;
            _departed.Remove(identity);
            // #21: a character that is not in the party now (a companion left at the capital) is not handed out; it
            // stays remembered for this player. With no party known yet (the host is loading) nothing is held back.
            List<string> away = Party.Count == 0 ? new List<string>() : units.Where(u => Party.All(s => s.UnitId != u)).ToList();
            if (away.Count > 0)
            {
                _departed[identity] = away;
                _game.Log("Co-op: " + away.Count + " character(s) " + player.Name + " had before are not in the party now; still remembered for them");
            }
            List<string> back = units.Where(u => !away.Contains(u) && (OwnerOf(u) == HostId || _entities.GrantReason(u) == Standin.LeftReason)).ToList();   // "standin": a stand-in may hold them
            foreach (string u in back) { Own(u, player.Id); _sentEquip.Remove(u); }
            if (back.Count == 0) return;
            _lobbyDirty = true;
            LeaveNotice = player.Name + " is back: " + UnitNames(back) + (back.Count == 1 ? " is" : " are") + " theirs again.";
            _game.Log("Co-op: " + LeaveNotice);
        }

        // ---------------------------------------------------------------- #396: taking turns at hosting
        // The host's "End session and hand over" (switch "hostturns"): one more save, sent to everyone joined with
        // who-controls-whom and the campaign id (topic hostturns.end), not loaded there; each joined copy answers hostturns.kept
        // with what it did with it; then the host stops as "Stop hosting" does. Rules and lines: src/Hostturns.cs.
        /// <summary>The line about the last hand-over (both sides): where the save went and how to host next time; "" none.</summary>
        public string TurnNotice { get; private set; } = "";
        /// <summary>Client: full path of the last kept hand-over save ("" none), and whether who-controls-whom came with it.</summary>
        public string TurnKeptPath { get; private set; } = "";
        public bool TurnMemoryStored { get; private set; }
        /// <summary>Host: the save file name the last hand-over sent ("" none).</summary>
        public string TurnSaveName { get; private set; } = "";

        enum TurnEndStep { Idle, Waiting, Saving, Sending }
        TurnEndStep _turnEnd;
        double _turnStepAt;
        readonly Dictionary<int, string> _turnAnswers = new Dictionary<int, string>();   // player id -> kept file, "" not kept, "!" failed
        readonly Dictionary<int, string> _turnNames = new Dictionary<int, string>();     // player id -> name, for the line after the end
        Dictionary<string, string> _turnOffer;   // client: the turns.end values until the save is stored
        string _turnHost = "";

        /// <summary>Host: the hand-over can be offered (switch on, someone joined, not already under way).</summary>
        public bool CanHandOver { get { return Mode == SessionMode.Host && FeatureSwitches.On(FeatureSwitches.HostTurns) && _connToPlayer.Count > 0 && _turnEnd == TurnEndStep.Idle; } }
        /// <summary>Host: a hand-over is under way; the session stops when it is done.</summary>
        public bool HandingOver { get { return _turnEnd != TurnEndStep.Idle; } }

        /// <summary>Host: end the session the turn-taking way. Without the switch or anyone joined it is "Stop hosting".</summary>
        public void EndAndHandOver()
        {
            if (Mode != SessionMode.Host || _turnEnd != TurnEndStep.Idle) return;
            if (!FeatureSwitches.On(FeatureSwitches.HostTurns) || _connToPlayer.Count == 0) { Leave("stopped hosting"); return; }
            _turnEnd = TurnEndStep.Waiting; _turnStepAt = _now;
            _turnAnswers.Clear(); _turnNames.Clear(); TurnSaveName = "";
            if (_handoff == Handoff.Settling) _handoff = Handoff.Idle;   // the hand-over save replaces a save still due
            TurnNotice = "Ending the session: saving once more for the others...";
            _game.Log("Co-op: ending the session with a hand-over to " + _connToPlayer.Count + " player(s) (#396)");
        }

        void TurnEndTick()
        {
            if (_turnEnd == TurnEndStep.Idle || _turnStopDue) return;
            if (_connToPlayer.Count == 0) { TurnFinish(); return; }
            double waited = _now - _turnStepAt;
            double saveLimit = Loads.Scale(Hostturns.SaveSeconds);
            switch (_turnEnd)
            {
                case TurnEndStep.Waiting:
                    if (_handoff == Handoff.Saving || _saveQueue.Count > 0 || _game.SaveInProgress)
                    {
                        if (waited < saveLimit) return;   // a save already being made or sent: after it
                        TurnSend(null, "a save under way did not finish in time");
                        return;
                    }
                    if (_game.InGame && _game.BeginSave())
                    {
                        RecoverSaveStarted();
                        _turnEnd = TurnEndStep.Saving; _turnStepAt = _now;
                        _game.Log("Saving for the others: the session ends (hand-over)");
                        return;
                    }
                    TurnSend(null, "the game will not save now (a fight, a conversation, a cutscene or a loading screen)");
                    return;
                case TurnEndStep.Saving:
                    if (_game.SaveInProgress) { if (waited < saveLimit) return; TurnSend(null, "the save did not finish in time"); return; }
                    RecoverSaveFinished();
                    string path = null;
                    var rg = _game as IRecoverGame;
                    try { path = rg != null ? rg.LastCoopSavePath : null; } catch (Exception) { }
                    if (string.IsNullOrEmpty(path) || !File.Exists(path)) path = NewestSaveFile();
                    TurnSend(path, null);
                    return;
                case TurnEndStep.Sending:
                    bool all = _turnNames.Keys.All(id => _turnAnswers.ContainsKey(id) || !_connToPlayer.Values.Any(p => p.Id == id));
#if COOP_MUT
                    if (Mut.On("turns_no_wait")) all = true;   // twin: the session stops before the players have the save
#endif
                    if (all || waited > Loads.Scale(Hostturns.WaitSeconds)) TurnFinish();
                    return;
            }
        }

        string NewestSaveFile()
        {
            var dir = new DirectoryInfo(_game.SaveFolder);
            FileInfo newest = dir.Exists ? dir.GetFiles("*.zks").Where(f => f.Name != ReceivedSaveFile && !Hostturns.IsKeptFileName(f.Name)).OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault() : null;
            return newest != null ? newest.FullName : null;
        }

        /// <summary>Host: who controls whom to hand over: the memory lines, plus the host's own line (what it controls now).</summary>
        public string TurnMemoryText()
        {
            IEnumerable<string> mine = Party.Where(sl => !string.IsNullOrEmpty(sl.UnitId) && OwnerOf(sl.UnitId) == HostId).Select(sl => sl.UnitId);
            return PartyMemory.Format(Hostturns.WithHost(MemoryMap(), OwnMemoryKey(), mine));
        }

        void TurnSend(string path, string why)
        {
            if (path == null)
            {
                string fallback = null;
                try { path = FallbackSavePath(out fallback); } catch (Exception) { path = null; }
                if (path != null) _game.Log("Co-op: hand-over: " + why + "; sending " + fallback + " instead");
            }
            if (path == null || !File.Exists(path))
            {
                TurnNotice = "Could not hand over a save (" + (why ?? "no save file found") + "). The session was ended; send your newest save to the others yourself if one of them hosts next.";
                _game.Log("Co-op: " + TurnNotice);
                TurnFinish();
                return;
            }
            string campaign = null;
            try { campaign = CampaignId != null ? CampaignId() : null; } catch (Exception) { }
            Dictionary<string, string> values = Hostturns.EndValues(campaign, TurnMemoryText(), _localName, Path.GetFileName(path));
            foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer.ToList())
            {
                _turnNames[kv.Value.Id] = kv.Value.Name;
                NetSend(kv.Key, Protocol.Encode(new Message { Type = MsgType.Game, Text = Hostturns.EndTopic, Values = values }));
            }
            SendSaveFileAs(new FileInfo(path), null, false);
            if (_saveQueue.Count == 0)
            {
                TurnNotice = "Could not hand over the save: " + (SaveNotice ?? "it was not sent") + ". The session was ended.";
                _game.Log("Co-op: " + TurnNotice);
                TurnFinish();
                return;
            }
            TurnSaveName = Path.GetFileName(path);
            _turnEnd = TurnEndStep.Sending; _turnStepAt = _now;
            TurnNotice = "Handing over the last save to " + string.Join(", ", _turnNames.Values.ToArray()) + "; the session ends when they have it...";
            if (PartyMemory.FileName(campaign) == null) _game.Log("Co-op: hand-over: the campaign is not known; who controls whom is not handed over");
        }

        /// <summary>Host: a player answered the hand-over (null: their copy could not store the save).</summary>
        void TurnAnswered(PlayerInfo player, string keptFile)
        {
            if (_turnEnd != TurnEndStep.Sending || player == null) return;
            _turnAnswers[player.Id] = keptFile == null ? "!" : keptFile;
        }

        bool _turnStopDue;

        /// <summary>Host: the hand-over is over; the session stops at the start of the next frame (not inside a tick).</summary>
        void TurnFinish() { _turnStopDue = true; }

        void TurnStop()
        {
            _turnStopDue = false;
            bool sent = TurnSaveName != "";
            var answers = _turnNames.Select(kv => { string f; return new KeyValuePair<string, string>(kv.Value, _turnAnswers.TryGetValue(kv.Key, out f) ? f : null); }).ToList();
            _turnEnd = TurnEndStep.Idle;
            string line = sent ? Hostturns.HostDoneLine(TurnSaveName, answers) : TurnNotice;
            Leave("ended the session and handed over the save");
            TurnNotice = line;
            if (sent) _game.Log("Co-op: " + line);
        }

        /// <summary>StopFor: a hand-over under way is dropped (the notice stays).</summary>
        void TurnReset()
        {
            _turnEnd = TurnEndStep.Idle; _turnOffer = null; _turnStopDue = false;
            _turnAnswers.Clear(); _turnNames.Clear();
        }

        /// <summary>Client: the host ends the session; the next save is the hand-over. Who controls whom is stored now.</summary>
        void OnTurnEnd(Dictionary<string, string> values)
        {
            _turnOffer = values ?? new Dictionary<string, string>();
            TurnKeptPath = ""; TurnMemoryStored = false;
            string campaign, memory, host;
            bool known = Hostturns.ReadEnd(values, out campaign, out memory, out host);
            _turnHost = Clean(host);
            TurnNotice = (_turnHost == "" ? "The host" : _turnHost) + " is ending the session and sending you the last save...";
            if (!FeatureSwitches.On(FeatureSwitches.HostTurns))
            {
                _game.Log("Co-op: the host is ending the session with a hand-over; 'Taking turns at hosting' is off here, so nothing is kept beyond the received save");
                return;
            }
            if (!known || PartyMemoryFolder == null) { _game.Log("Co-op: hand-over: no campaign id or no folder for who controls whom; not stored"); return; }
            try
            {
                Dictionary<string, List<string>> map = PartyMemory.Parse(memory);
                SafeFile.Write(Path.Combine(PartyMemoryFolder, PartyMemory.FileName(campaign)), PartyMemory.Format(map));   // #395
                TurnMemoryStored = true;
                _game.Log("Co-op: hand-over: who controls whom stored for this campaign (" + map.Count + " player(s)), for hosting it later");
            }
            catch (Exception ex) { _game.Log("Co-op: hand-over: could not store who controls whom: " + ex.Message); }
        }

        /// <summary>Test bot (#396): the newest kept hand-over save in this copy's saves folder (null none).</summary>
        public string NewestKeptSave()
        {
            var dir = new DirectoryInfo(_game.SaveFolder);
            FileInfo f = dir.Exists ? dir.GetFiles(Hostturns.FilePrefix + "*.zks").Where(x => Hostturns.IsKeptFileName(x.Name)).OrderByDescending(x => x.LastWriteTimeUtc).FirstOrDefault() : null;
            return f != null ? f.FullName : null;
        }

        Dictionary<string, List<string>> StoredMemory(out string campaign)
        {
            campaign = null;
            try { campaign = CampaignId != null ? CampaignId() : null; } catch (Exception) { }
            string name = PartyMemory.FileName(campaign);
            if (name == null || PartyMemoryFolder == null) return null;
            string text = SafeFile.Read(Path.Combine(PartyMemoryFolder, name));
            return text == null ? null : PartyMemory.Parse(text);
        }

        /// <summary>Test bot "turn-check" (#396), either copy: a kept hand-over save and who controls whom for this campaign are here.</summary>
        public string TurnCheckReport()
        {
            string shared = SharedAccountWith();
            if (shared != null) return "skip: " + SharedAccountWhy(shared);
            string kept = NewestKeptSave();
            string campaign;
            Dictionary<string, List<string>> mem = StoredMemory(out campaign);
            string memText = mem == null ? "no who-controls-whom file for this campaign" : "who controls whom for " + mem.Count + " player(s) (" + string.Join(", ", mem.Select(kv => kv.Value.Count + (kv.Key == OwnMemoryKey() ? " for this copy" : "")).ToArray()) + ")";
            if (kept == null) return "fail: no kept hand-over save in the saves folder; " + memText;
            return (mem != null && mem.Count > 0 ? "ok: " : "fail: ") + "kept save '" + Path.GetFileName(kept) + "' (" + new FileInfo(kept).Length / 1024 + " KB); " + memText;
        }

        /// <summary>Test bot "turn-load" (#396), host: load the newest kept hand-over save (the turn's new host starts from it).</summary>
        public string TurnLoadKept()
        {
            if (Mode != SessionMode.Host) return "skip: only the host loads the kept save";
            string kept = NewestKeptSave();
            if (kept == null) return "fail: no kept hand-over save in the saves folder";
            return _game.LoadSave(kept) ? "ok: loading '" + Path.GetFileName(kept) + "'" : "fail: the game would not load '" + Path.GetFileName(kept) + "'";
        }

        /// <summary>Test bot "turn-owners" (#396), host: every joined player controls the party members their stored line names.</summary>
        public string TurnOwnersCheck()
        {
            if (Mode != SessionMode.Host) return "skip: the host checks who controls whom";
            string shared = SharedAccountWith();
            if (shared != null) return "skip: " + SharedAccountWhy(shared);
            string campaign;
            Dictionary<string, List<string>> mem = StoredMemory(out campaign);
            if (mem == null) return "fail: no who-controls-whom file for this campaign";
            var parts = new List<string>();
            bool ok = true; int matched = 0;
            foreach (PlayerInfo p in Players.Where(x => x.Id != HostId))
            {
                string identity; List<string> units;
                if (!_playerKeys.TryGetValue(p.Id, out identity) || !mem.TryGetValue(MemoryKey(identity), out units)) { parts.Add(p.Name + ": no stored line"); continue; }
                List<string> inParty = units.Where(u => Party.Any(sl => sl.UnitId == u)).ToList();
                int theirs = inParty.Count(u => OwnerOf(u) == p.Id);
                matched++;
                if (theirs != inParty.Count) ok = false;
                parts.Add(p.Name + ": " + theirs + "/" + inParty.Count + " as stored (" + UnitNames(inParty) + ")");
            }
            if (matched == 0) return "fail: no joined player has a stored line; " + string.Join("; ", parts.ToArray());
            return (ok ? "ok: " : "fail: ") + string.Join("; ", parts.ToArray());
        }

        /// <summary>Client: the hand-over save is stored as the received save; keep a copy of its own (switch on) and answer.</summary>
        void KeepTurnSave(string received)
        {
            _turnOffer = null;
            string kept = "", why = null;
            if (!FeatureSwitches.On(FeatureSwitches.HostTurns)) why = Hostturns.SwitchOffWhy;
            else
            {
                try
                {
                    string folder = Path.GetDirectoryName(received);
                    string name = Hostturns.KeptFileName(DateTime.Now, n => File.Exists(Path.Combine(folder, n)) || File.Exists(SafeFile.TempPath(Path.Combine(folder, n))));
                    long size = new FileInfo(received).Length;
                    if (FeatureSwitches.On(FeatureSwitches.DiskRoom) && Saveroom.TooLittle(FreeMb(), size)) why = "not enough disk space for a copy of your own";
                    else
                    {
                        string path = Path.Combine(folder, name);
                        SafeFile.Copy(received, path);
                        kept = name; TurnKeptPath = path;
                    }
                }
                catch (Exception ex) { why = "could not copy it: " + ex.Message; }
            }
            TurnNotice = kept != "" ? Hostturns.ClientKeptLine(kept, _turnHost, TurnMemoryStored) : Hostturns.ClientNotKeptLine(ReceivedSaveFile, _turnHost, why);
            _game.Log("Co-op: " + TurnNotice);
            NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Game, Text = Hostturns.KeptTopic, Values = new Dictionary<string, string> { { "file", kept } } }));
        }

        // ---------------------------------------------------------------- #21: who controls whom, remembered per campaign
        /// <summary>Host: the folder for party-&lt;campaign&gt;.txt (the mod's own folder), or null: nothing is remembered across sessions.</summary>
        public string PartyMemoryFolder;
        /// <summary>Host: the id of the campaign being played (the game's own, the same in every save of one playthrough), or null while not in a game.</summary>
        public Func<string> CampaignId;
        string _memoryCampaign, _memoryText;
        double _memoryCheckAt;
        const double PartyMemorySeconds = 2;

        /// <summary>Host: reads the campaign's file once per session and campaign (remembered players get their characters
        /// back the way a rejoining player does), then writes it whenever who-controls-whom has changed, at most every 2 s.</summary>
        void PartyMemoryTick()
        {
            if (PartyMemoryFolder == null || CampaignId == null || _now < _memoryCheckAt) return;
            _memoryCheckAt = _now + PartyMemorySeconds;
            if (!FeatureSwitches.On(FeatureSwitches.PartyMemory)) { _memoryCampaign = null; return; }
            try
            {
                if (!_game.InGame || Party.Count == 0) return;   // a load or a save under way: neither read nor written
                string id = CampaignId();
                string name = PartyMemory.FileName(id);
                if (name == null) return;
                string path = Path.Combine(PartyMemoryFolder, name);
                if (id != _memoryCampaign)
                {
                    bool switched = _memoryCampaign != null;   // #158: the host loaded a save of another campaign without stopping hosting
                    if (switched) ForgetOtherCampaign();
                    _memoryCampaign = id;
                    _memoryText = SafeFile.Read(path) ?? "";   // #395: the backup when a swap stopped half-way
                    Dictionary<string, List<string>> stored = PartyMemory.Parse(_memoryText);
                    stored.Remove(OwnMemoryKey());   // #396: a handed-over file has a line for this player, who hosts now: theirs anyway
                    foreach (KeyValuePair<string, List<string>> kv in stored)
                        if (!_departed.ContainsKey(kv.Key) && _departed.Count < MaxRemembered && !_sharedIdentities.Contains(kv.Key)) _departed[kv.Key] = kv.Value;
                    if (stored.Count > 0) _game.Log("Co-op: remembered characters for " + stored.Count + " player(s) of this campaign");
                    // Players who were let in before the campaign was known (the host loaded its save afterwards).
                    foreach (PlayerInfo p in Players.ToList())
                    {
                        string identity;
                        if (p.Id == HostId || !_playerKeys.TryGetValue(p.Id, out identity) || !stored.ContainsKey(MemoryKey(identity))) continue;
                        if (switched)
                        {
                            // #158: what this campaign's file says comes before what the player held in the other campaign.
                            foreach (string u in _entities.UnitsOwnedBy(p.Id)) { Own(u, HostId); _sentEquip.Remove(u); _wantedEquip.Remove(u); }
                            _lobbyDirty = true;
                        }
                        if (!_entities.AnyOwnedBy(p.Id)) GiveBackCharacters(p, identity);
                    }
                }
                string text = PartyMemory.Format(MemoryMap());
                if (text == _memoryText) return;
                SafeFile.Write(path, text);   // #395: never emptied by a crash or a full disk mid-write
                _memoryText = text;
            }
            catch (Exception ex)
            {
                _memoryCheckAt = _now + 60;
                _game.Log("Co-op: could not read or write who controls whom for this campaign: " + ex.Message);
            }
        }

        /// <summary>Host: who controls whom as party memory keeps it: joined players by their memory key, and the players
        /// who left this session or an earlier one (#21). The host itself has no line here (see TurnMemory, #396).</summary>
        Dictionary<string, List<string>> MemoryMap()
        {
            var map = new Dictionary<string, List<string>>();
            foreach (KeyValuePair<int, string> kv in _playerKeys)
            {
                string kept = MemoryKey(kv.Value);   // #390
                if (_sharedIdentities.Contains(kept)) continue;
                List<string> units = _entities.UnitsOwnedBy(kv.Key);
                List<string> away, other;
                if (_departed.TryGetValue(kept, out away)) units = units.Union(away).ToList();
                if (map.TryGetValue(kept, out other)) units = other.Union(units).ToList();   // one account on two copies
                if (units.Count > 0) map[kept] = units;
            }
            foreach (KeyValuePair<string, List<string>> kv in _departed)
                if (!map.ContainsKey(kv.Key) && kv.Value.Count > 0 && !_sharedIdentities.Contains(kv.Key)) map[kv.Key] = kv.Value;
            return map;
        }

        /// <summary>#396: this copy's own memory key, as a host that this copy joins would know it (the Steam id, or the name).</summary>
        string OwnMemoryKey() { return MemoryKey(Identity(PlayerKey, _localName)); }

        bool _sharedAccountLogged;

        /// <summary>
        /// Host, #396: the joined player whose memory key is this copy's own (one Steam account on both copies, as the
        /// bot's two copies on one Mac), or null. Who controls whom is kept per account, so the host's line and theirs
        /// are one line and cannot be handed over apart. Run A on 0.9.4: host-turns-swap failed on that, unexplained.
        /// </summary>
        public string SharedAccountWith()
        {
            if (Mode != SessionMode.Host) return null;
            string own = OwnMemoryKey();
            foreach (PlayerInfo p in Players.Where(x => x.Id != HostId))
            {
                string identity;
                if (!_playerKeys.TryGetValue(p.Id, out identity) || MemoryKey(identity) != own) continue;
                if (!_sharedAccountLogged)
                {
                    _sharedAccountLogged = true;
                    _game.Log("Co-op: " + SharedAccountWhy(p.Name));
                }
                return p.Name;
            }
            return null;
        }

        public static string SharedAccountWhy(string player)
        {
            return "the host and " + player + " share one account; who controls whom cannot be handed over apart";
        }

        /// <summary>Host (#158): the campaign changed inside one hosting session. What was remembered belongs to the other
        /// campaign's file (which already holds it) and must not reach this one's: players who left are forgotten here, and
        /// a joined player keeps only characters that are in the party now.</summary>
        /// <summary>Host (#390): a player without a key whose name (and so identity) another player in the session has too.
        /// From then on that identity is left out of party memory for the session, and its old line is dropped.</summary>
        void NoteSharedIdentity(PlayerInfo player, string identity)
        {
            if (!identity.StartsWith("|", StringComparison.Ordinal) || _sharedIdentities.Contains(identity)) return;
            string other;
            if (!Players.Any(p => p.Id != player.Id && p.Id != HostId && _playerKeys.TryGetValue(p.Id, out other) && other == identity)) return;
#if COOP_MUT
            if (Mut.On("pm_shared_identity_kept")) return;   // twin: two key-less players of one name share one line again (#390)
#endif
            _sharedIdentities.Add(identity);
            _departed.Remove(identity);
            _game.Log("Co-op: two players without a Steam account have the same name (" + player.Name + "); who controls whom is not remembered for them (give one another name)");
        }

        /// <summary>
        /// Test bot "memory-reset" (host, switch "partymemory"): what stopping hosting and hosting again does to the
        /// session's memory of who controls whom: the in-session list of players who left is forgotten and the campaign's
        /// file is read again at the next tick, so a player who comes back is given their characters back from the file alone.
        /// </summary>
        public string BotMemoryReset()
        {
            if (Mode != SessionMode.Host) return "skip: only the host keeps who controls whom";
            if (!FeatureSwitches.On(FeatureSwitches.PartyMemory)) return "fail: switch partymemory is off on this copy";
            if (PartyMemoryFolder == null || CampaignId == null) return "skip: this copy has no folder for who controls whom";
            int forgotten = _departed.Count;
            ForgetSessionMemory();
            return "ok: forgot " + forgotten + " remembered player(s) held in this session; the campaign's file is read again within " + PartyMemorySeconds + " s";
        }

        void ForgetSessionMemory() { _departed.Clear(); _memoryCampaign = null; _memoryText = null; _memoryCheckAt = 0; }

        /// <summary>Test bot "memory-reset-on-leave" (host): the next player to leave is forgotten by the session at once, so their characters can only come back from the campaign's file.</summary>
        public bool BotForgetOnLeave;

        /// <summary>Test bot "memory-file [n]" (host): the campaign's who-controls-whom file names at least n (default 1) characters for joined players.</summary>
        public string BotMemoryFile(int least)
        {
            if (Mode != SessionMode.Host) return "skip: only the host keeps who controls whom";
            string campaign;
            Dictionary<string, List<string>> mem = StoredMemory(out campaign);
            if (mem == null) return "fail: no who-controls-whom file for this campaign yet (switch partymemory " + (FeatureSwitches.On(FeatureSwitches.PartyMemory) ? "on" : "off") + ")";
            int units = mem.Where(kv => kv.Key != OwnMemoryKey()).Sum(kv => kv.Value.Count);
            return (units >= least ? "ok: " : "fail: wanted at least " + least + ", ") + "the file names " + units + " character(s) for " + mem.Count(kv => kv.Key != OwnMemoryKey()) + " joined player(s)";
        }

        /// <summary>Test bot "owner-is &lt;unit&gt; H|C": whether the party member is controlled by the host (H) or by a joined player (C).</summary>
        public string BotOwnerIs(PartySlot slot, string who)
        {
            if (slot == null) return "fail: no such party member";
            int owner = OwnerOf(slot.UnitId);
            bool host = owner == HostId;
            return (who == "H" ? host : !host) ? "ok: " + slot.Name + " is controlled by " + PlayerName(owner) : "fail: " + slot.Name + " is controlled by " + PlayerName(owner) + ", not " + (who == "H" ? "the host" : "a joined player");
        }

        /// <summary>Test bot "ack-mute on|off" (host): the host does not send req.ack ("handled") for the requests it takes, as a host that never answers.</summary>
        public bool BotMuteAcks;

        void ForgetOtherCampaign()
        {
            int forgotten = _departed.Count;
            _departed.Clear();
            _memoryText = null;
            int returned = 0;
            foreach (string u in _entities.Owners().Where(o => o.Value != HostId && Party.All(s => s.UnitId != o.Key)).Select(o => o.Key).ToList())
            {
                _entities.RemoveOwner(u); _entities.Revoke(u); _sentEquip.Remove(u); _wantedEquip.Remove(u);
                returned++;
            }
            if (returned > 0) _lobbyDirty = true;
            _game.Log("Co-op: another campaign was loaded; who controlled whom in the previous one stays in its own file (" + forgotten + " remembered player(s) and " + returned + " assignment(s) set aside)");
        }

        static string Identity(string key, string name) { return (key ?? "").Trim() + "|" + Clean(name); }

        /// <summary>#390: whose characters are kept for whom (the departed list, giving back, party memory): with a key (the
        /// Steam account, or the key a joiner sends when the transport vouches for none) the key alone, "&lt;key&gt;|", so a
        /// new display name is the same player; without a key the identity itself, "|&lt;name&gt;". Who is asked about in
        /// a public lobby still goes by the full identity (#49, #306: a new name is asked about once, a refusal is kept
        /// by account).</summary>
        static string MemoryKey(string identity)
        {
#if COOP_MUT
            if (Mut.On("ident_with_name")) return identity;   // twin: a new display name makes a stranger again (#390)
#endif
            return PartyMemory.Current(identity);
        }

        /// <summary>#390: key-less identities ("|Player") that two players held at once this hosting session: a bare name
        /// does not tell them apart, so party memory writes no line for them and gives nothing back by them.</summary>
        readonly HashSet<string> _sharedIdentities = new HashSet<string>();

        string UnitNames(IEnumerable<string> units)
        {
            return string.Join(", ", units.Select(u => { PartySlot s = Party.FirstOrDefault(x => x.UnitId == u); return s != null && s.Name != "" ? s.Name : u; }).ToArray());
        }

        /// <summary>Every frame while connected: keep-alives, and noticing silence.</summary>
        readonly List<int> _leaveSilent = new List<int>(), _leaveUnheard = new List<int>();   // LeaveTick's reused lists (#152)

        void LeaveTick(float dt)
        {
            _aliveTimer += dt;
            bool inGame = _game.InGame;
            if (Mode == SessionMode.Host)
            {
                if (inGame && _sentAliveInGame == false) _backInGameAt = _now;   // just out of a loading screen: count silence from here
                if (_connToPlayer.Count > 0 && (_aliveTimer >= AliveSeconds || _sentAliveInGame != inGame || ActivityDue())) SendAlive(inGame);
                StrangersTick();
                JoinAskTick();   // #49
                // No copy of the table per frame (#152): the silent ones (rare) are collected in a reused list and
                // dropped after the loop, because dropping changes the table.
                _leaveSilent.Clear();
                foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer)
                {
                    double heard;
                    if (!_heardFrom.TryGetValue(kv.Key, out heard)) { _leaveUnheard.Add(kv.Key); continue; }
                    bool loading;
                    _connLoading.TryGetValue(kv.Key, out loading);
                    // While the host itself is loading, the others usually are too (an area change, a save handed out).
                    double limit = loading || !inGame || _awaitingReady.Contains(kv.Value.Id) ? Loads.ScaleFor(PlayerLostLoadingSeconds, kv.Value.Id) : PlayerLostSeconds;   // #397, that player's own loads (C5)
                    DropSilenceCheck(kv.Key, kv.Value, _now - Math.Max(heard, _backInGameAt), loading || !inGame);   // switch "rejoinhold" (M7)
                    if (_now - Math.Max(heard, _backInGameAt) <= limit) continue;
                    _leaveSilent.Add(kv.Key);
                }
                if (_leaveUnheard.Count > 0) { foreach (int conn in _leaveUnheard) _heardFrom[conn] = _now; _leaveUnheard.Clear(); }
                foreach (int conn in _leaveSilent)
                {
                    double heard;
                    if (!_connToPlayer.ContainsKey(conn) || !_heardFrom.TryGetValue(conn, out heard)) continue;   // went with an earlier drop
                    DropPlayer(conn, "no word from them for " + (int)(_now - heard) + " s", !_dropSilent.Contains(conn));   // M7: a wait the silence started is not started again
                    _net.Disconnect(conn);
                }
                _leaveSilent.Clear();
                return;
            }
            if (Mode != SessionMode.Client) return;
            if (!_welcomed)
            {
                if (Rejoining && _now - _attemptStartedAt > (_holdActive ? Math.Min(RejoinAttemptSeconds, HoldAttemptSeconds) : RejoinAttemptSeconds) && _now > _hostAskedUntil)   // #49: not while the host is being asked
                {
                    StopFor("reconnect attempt " + RejoinAttempts + " got no answer");
                    Status = "Reconnect attempt " + RejoinAttempts + " got no answer";
                    _game.Log("Co-op: " + Status);
                }
                return;
            }
            if (inGame && _sentAliveInGame == false) _backInGameAt = _now;   // this copy just finished loading: count from here
            if (_aliveTimer >= AliveSeconds || _sentAliveInGame != inGame || ActivityDue()) { SendAlive(inGame); if (_unechoedSince < 0 && inGame) { _unechoedSince = _now; _aliveUnechoed = 0; } }
            if (!inGame) { _unechoedSince = -1; _aliveUnechoed = 0; }   // this copy's own loading screen sends nothing: the watch starts again in the game
            if (OneWayDead()) { OneWayLost(); return; }
            double silent = _now - Math.Max(_lastHeardHost, _backInGameAt);
            double lost = _hostLoading || !inGame ? Loads.Scale(HostLostLoadingSeconds) : HostLostSeconds;   // #397
            if (silent > lost) { LoseHost(false, "no word from the host for " + (int)silent + " s"); return; }
            if (HostAwaySeconds > 0 && _hostAwaySince >= 0 && _now - _hostAwaySince > HostAwaySeconds) { HostAway(); return; }
            if (silent > HostQuietSeconds)
            {
                _quietShown = true;
                LeaveCounting("No word from the host for " + (int)silent + " s" + (_hostLoading ? " (it said it is loading)" : "") + "; waiting up to " + (int)lost + " s before playing on alone" + LoadsSaid(lost, HostLostLoadingSeconds) + ".");
            }
            else if (_quietShown) { _quietShown = false; LeaveNotice = ""; }
        }

        // ---------------------------------------------------------------- loading limits follow measured loads (#397)

        /// <summary>#397: the loads measured on this copy and the other side's longest; the loading limits scale with them
        /// (see src/Loadlimit.cs).</summary>
        public readonly Loadlimit Loads = new Loadlimit { Enabled = () => FeatureSwitches.On(FeatureSwitches.LoadScale) };
        /// <summary>#397: file that keeps this copy's last few load times between sessions (null: not kept).</summary>
        public string LoadTimesFile;
        double _ownOutSince = -1; bool _ownWasIn, _loadsRead;

        /// <summary>A copy that was in the game during a session and is now out of it is loading (an area change, a save
        /// loaded): timed on the wall clock, since a loading screen is one long frame for the session clock.</summary>
        void LoadMeasureTick()
        {
            bool inGame = _game.InGame;
            if (inGame)
            {
                if (_ownOutSince >= 0) NoteOwnLoad(TransferWall() - _ownOutSince);
                _ownOutSince = -1; _ownWasIn = true;
            }
            else if (_ownWasIn && _ownOutSince < 0) _ownOutSince = TransferWall();
            Net.P2PTransport p2p = _net as Net.P2PTransport;   // the Steam transport's own silence limit follows too
            if (p2p != null) p2p.SilentPeerSeconds = Loads.Scale(SilentPeerFloorSeconds);
        }
        /// <summary>#397: the Steam transport's silent-peer limit before scaling (its old fixed value).</summary>
        public const double SilentPeerFloorSeconds = 300;

        void NoteOwnLoad(double seconds)
        {
            if (!Loads.NoteOwn(seconds)) return;
            _game.Log("Co-op: this copy's load took " + Secs(seconds) + " s; loading limits now " + (int)Loads.Scale(PlayerLostLoadingSeconds) + " s for a loading player, " + (int)Loads.Scale(HostLostLoadingSeconds) + " s for a loading host (longest recent load on either copy " + Secs(Loads.Longest) + " s)");
            if (LoadTimesFile == null) return;
            try { SafeFile.Write(LoadTimesFile, Loads.Write()); } catch (Exception ex) { _game.Log("Co-op: could not keep the load times: " + ex.Message); }
        }

        void ReadLoadTimes()
        {
            if (LoadTimesFile == null) return;
            try { Loads.Read(SafeFile.Read(LoadTimesFile)); } catch (Exception ex) { _game.Log("Co-op: could not read the kept load times: " + ex.Message); }
        }

        /// <summary>" (loads take about 3 min)" when a limit was raised by the measured loads, else "".</summary>
        string LoadsSaid(double limit, double floor)
        {
            return limit > floor ? " (loads take " + Loadlimit.Say(Loads.Longest) + ")" : "";
        }

        void SendAlive(bool inGame)
        {
            _aliveTimer = 0;
            _sentAliveInGame = inGame;
            // Each keep-alive also carries this copy's clock and echoes the other side's (AliveStamp), for the round trip.
            if (Mode == SessionMode.Host)
                foreach (int conn in _connToPlayer.Keys.ToList())
                    NetSend(conn, Protocol.Encode(new Message { Type = MsgType.Game, Text = AliveTopic, Values = AliveStamp(inGame, PeerOf(conn)) }));
            else NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Game, Text = AliveTopic, Values = AliveStamp(inGame, _hostPeer) }));
        }

        /// <summary>Offline, after losing the host: the next reconnect attempt when it is due, until the time runs out.</summary>
        void RejoinTick()
        {
            if (!Rejoining || _rejoinFactory == null) return;
            bool slow = _now >= _rejoinUntil;
            if (slow && (RejoinSlowEverySeconds <= 0 || _now >= _rejoinSlowUntil))
            {
                Rejoining = false;
                LeaveNotice = "Could not reach the host again (" + RejoinAttempts + " attempt" + (RejoinAttempts == 1 ? "" : "s") + "). You are playing on your own; press Rejoin to try again.";
                _game.Log("Co-op: " + LeaveNotice);
                return;
            }
            if (_now < _nextRejoinAt) return;
            _nextRejoinAt = _now + (slow ? RejoinSlowEverySeconds : RejoinEverySeconds);
            RejoinAttempts++;
            if (_holdActive) _nextRejoinAt = Math.Max(_now + 0.25, _holdStart + Rejoinhold.TryAt(RejoinAttempts + 1));   // switch "rejoinhold": quick tries while holding
            _game.Log("Co-op: reconnecting to " + RejoinTarget + " (attempt " + RejoinAttempts + ")");
            ITransport attempt = _rejoinFactory();
            BeginJoin(attempt, _localName, "Reconnecting to the host (attempt " + RejoinAttempts + ")...");
            if (_holdActive) { HoldSay(); return; }
            LeaveCounting(slow
                ? "Waiting for the host to come back: trying every " + (int)RejoinSlowEverySeconds + " s for up to " + (int)Math.Ceiling((_rejoinSlowUntil - _now) / 60) + " more min (attempt " + RejoinAttempts + "). Meanwhile your characters are yours to control; \"Stop trying to reconnect\" ends it."
                : "Lost connection to the host — trying to reconnect (attempt " + RejoinAttempts + "). Meanwhile your characters are yours to control.");
        }

        static string Clean(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) name = "Player";
            if (name.Length > 24) name = name.Substring(0, 24);
            LogScrub.Learn(name);   // #79: from now on written as its alias in the mod's text logs
            return name;
        }

        // ---------------------------------------------------------------- recover: sync light, catch-up, difference reports, a save kept ready
        //
        // Thread "recover": getting out of step made visible and, where possible, mended without a loading screen.
        // - SyncLight: one short line and a colour for a corner of the screen (Main draws it).
        // - Catch-up: the "Out of step?" button, and a non-story value that keeps differing, first ask the host for a
        //   full state package (recover.ask, answered with recover.pack) that IRecoverGame.ApplyCatchUp applies in one
        //   go through the usual corrections; the next state checks decide (recover.check asks for one at once). Only
        //   the button falls back to the host's save when that did not help: the automatic path never loads by itself.
        // - Difference reports: when a non-story value differs in two checks in a row, or a save is asked for, both
        //   copies write logs/diff-<time>.txt (the client sends its digest to the host with recover.report).
        // - A save kept ready: while someone is joined the host makes a co-op save in a quiet moment every
        //   ReadySaveMinutes, and answers a resync with it at once while the story is still what it was then.

        public const string RecoverPrefix = "recover.";
        const string CatchUpAskTopic = "recover.ask", CatchUpPackTopic = "recover.pack", CatchUpCheckTopic = "recover.check", ReportTopic = "recover.report", LightTopic = "recover.light";

        /// <summary>Client: the button tries a catch-up from the host's live state before asking for its save.</summary>
        public bool CatchUpFirst = true;
        /// <summary>Client: ask for a catch-up by itself when a non-story value differs in AutoCatchUpChecks checks in a row.</summary>
        public bool AutoCatchUp = true;
        public int AutoCatchUpChecks = 3;
        public double AutoCatchUpGapSeconds = 120;
        /// <summary>Client: how long to wait for the host's package (it can take several messages on a slow network).</summary>
        public double CatchUpAnswerSeconds = 20;
        const double CatchUpVerifyDelay = 1.5;     // after applying, let the game settle before judging
        const double CatchUpVerifySeconds = 20;    // no verdict by then: not fixed
        const double CatchUpAnswerGapSeconds = 5;  // host: between two packages for the same player
        /// <summary>Host: minutes between two co-op saves kept ready for a quick resync (0 = off).</summary>
        public double ReadySaveMinutes = 10;
        /// <summary>Host (issue #1): a save kept ready whose story part still matches the game is not replaced until it is
        /// this many minutes old (0 = a fresh one every ReadySaveMinutes, as before). Saves made for other reasons count.</summary>
        public double ReadySaveKeepMinutes = 20;
        /// <summary>Host (issue #1): the next ready save comes no sooner than this many times what the last one took (a
        /// 4 s save: 10 min), so a slow save costs no larger share of the play time; at most 3 x ReadySaveMinutes.</summary>
        public double ReadySaveCostFactor = 150;
        /// <summary>Tests: the wall clock in seconds that times a ready save (null: a stopwatch).</summary>
        public Func<double> ReadySaveClock;
        const double ReadySaveRecheckSeconds = 30;   // while the kept save is still current: look again this often
        /// <summary>Write difference reports into the logs folder.</summary>
        public bool WriteDiffReports = true;
        const double ReportGapSeconds = 20, ReportAutoGapSeconds = 180;
        const int MaxReportsPerSession = 30;
        const int BulkPartBytes = 50000, BulkPartValues = 4000;


        public int CatchUpsAsked { get; private set; }
        public int CatchUpsApplied { get; private set; }
        public int CatchUpsFixed { get; private set; }
        public int CatchUpFallbacks { get; private set; }
        public int ReadySavesMade { get; private set; }
        public int ReadySavesSent { get; private set; }
        /// <summary>Host: how many times a due ready save was not made because the one kept was still current.</summary>
        public int ReadySavesSkipped { get; private set; }
        /// <summary>Host: how long the last ready save took, in wall-clock seconds (-1 before the first).</summary>
        public double LastReadySaveSeconds { get; private set; } = -1;
        public int DiffReportsWritten { get; private set; }
        /// <summary>Path of the newest difference report this copy wrote ("" before the first).</summary>
        public string LastDiffReport { get; private set; } = "";
        /// <summary>What the last catch-up did, in words ("" before the first).</summary>
        public string LastCatchUp { get; private set; } = "";

        // ---- "Sync to Host" button (switch "syncbutton")
        readonly Syncbutton _syncButton = new Syncbutton();
        /// <summary>The line under the button ("" before the first press).</summary>
        public string SyncButtonNote { get; private set; } = "";
        public int SyncButtonStarts { get { return _syncButton.Started; } }
        public string SyncButtonLabel { get { return FeatureSwitches.On(FeatureSwitches.SyncButton) ? _syncButton.Label(_now) : "Sync to Host"; } }
        /// <summary>The button: with the switch off, the old one-press ask. On: confirm, then ask, then wait (see Syncbutton).</summary>
        public Syncbutton.Result PressSyncToHost()
        {
            bool available = Mode == SessionMode.Client && _welcomed;
            if (!FeatureSwitches.On(FeatureSwitches.SyncButton))
            {
                if (available) RequestResync(false, true);
                return available ? Syncbutton.Result.Started : Syncbutton.Result.Unavailable;
            }
            Syncbutton.Result r = _syncButton.Press(_now, available);
            SyncButtonNote = Syncbutton.Note(r, _syncButton.CooldownLeft(_now));
            if (r == Syncbutton.Result.Started)
            {
                _game.Log("Co-op: Sync to Host pressed by the player (" + CatchUpState + ")");
                if (!RequestResync(false, true))
                {
                    // Nothing went out (the save ask's guard, for one): no wait for a sync that did not start.
                    _syncButton.NotStarted();
                    r = Syncbutton.Result.NotNow;
                    SyncButtonNote = Syncbutton.Note(r, 0) + (SaveNotice != "" ? " (" + SaveNotice + ")" : "");
                    _game.Log("Co-op: Sync to Host: nothing could be asked now" + (SaveNotice != "" ? " (" + SaveNotice + ")" : "") + "; the button is free again");
                }
            }
            return r;
        }

        /// <summary>"idle", "asked" or "verifying" (for the window and the test bot).</summary>
        public string CatchUpState { get { return _catchUp.ToString().ToLowerInvariant(); } }
        /// <summary>Host: when the save kept ready was made, in session seconds (-1 when there is none).</summary>
        public double ReadySaveAt { get { return _readyPath == null ? -1 : _readyAt; } }

        enum CatchUpPhase { Idle, Asked, Verifying }
        CatchUpPhase _catchUp;
        double _catchUpSince, _lastAutoCatchUp = -1000, _checkAskedAt = -1000;
        readonly Dictionary<int, double> _checkAnsweredFor = new Dictionary<int, double>();   // host: player id -> when their last state-check ask was taken
        bool _catchUpFromButton;
        string _catchUpId = "";
        int _catchUpSerial, _bulkSerial;
        HashSet<string> _catchUpFirstDiffs;   // null until the first check after applying
        readonly Dictionary<string, int> _keyStreak = new Dictionary<string, int>();   // client: key -> checks in a row it differed
        int _lastDiffCount = -1, _lastPersistent;
        Dictionary<string, string> _lastHostDigest, _lastMyDigest;
        /// <summary>Client: the host's latest state summary as compared (null before the first check). Read-only use.</summary>
        public Dictionary<string, string> LastHostDigest { get { return _lastHostDigest; } }
        double _lastReportAt = -1000, _lastAutoReportAt = -1000;
        readonly Dictionary<int, double> _catchUpAnsweredAt = new Dictionary<int, double>();   // host: player -> time
        readonly Dictionary<int, double> _reportWrittenAt = new Dictionary<int, double>();     // host: player -> time
        readonly Dictionary<int, string> _playerLight = new Dictionary<int, string>();         // host: player -> their light code
        string _lightSent = ""; double _lightSentAt = -1000;
        readonly Bulk.Assembler _bulkIn = new Bulk.Assembler();
        // host: the save kept ready
        bool _readySaving, _readyAsked, _readySkipSaid;
        double _readyStartedWall;
        static readonly System.Diagnostics.Stopwatch _readyWatch = System.Diagnostics.Stopwatch.StartNew();
        double ReadyWall() { Func<double> c = ReadySaveClock; try { if (c != null) return c(); } catch (Exception) { } return _readyWatch.Elapsed.TotalSeconds; }

        /// <summary>Seconds until the next ready save after one that took `took` seconds: the interval, or longer after a
        /// slow save (ReadySaveCostFactor), at most three intervals. Game-free (issue #1).</summary>
        public static double ReadySaveGap(double intervalSeconds, double took, double costFactor)
        {
            if (intervalSeconds <= 0) return 0;
            double byCost = took > 0 && costFactor > 0 ? took * costFactor : 0;
            return Math.Min(Math.Max(intervalSeconds, byCost), 3 * intervalSeconds);
        }
        double _readyDueAt = -1, _readyAt = -1;
        string _readyPath;
        Dictionary<string, string> _readyStory, _savingStory;
        /// <summary>Host, switch "readyonce" (src/Rearm.cs): which save kept ready each player was last sent; Refused counts the fresh saves made instead of a repeat.</summary>
        public readonly Rearm.ReadyBook ReadyBook = new Rearm.ReadyBook();

        /// <summary>Host: the save kept ready as ReadyBook names it ("" when there is none or it is gone).</summary>
        string ReadyIdentity()
        {
            try { return _readyPath != null && File.Exists(_readyPath) ? Rearm.ReadyBook.Identity(Path.GetFullPath(_readyPath), File.GetLastWriteTimeUtc(_readyPath)) : ""; }
            catch (Exception) { return ""; }
        }

        /// <summary>Host: the story values that changed since the save kept ready was made (keys). Switch "readyonce": a
        /// world-map value that could not be judged when the save was made ("" in a loading screen, "travelling") and differs now counts.</summary>
        List<string> ReadyChanged(Dictionary<string, string> atSave, Dictionary<string, string> now)
        {
            var changed = DigestDifferences(atSave, now).Select(KeyOf).ToList();
            if (atSave == null || now == null || !FeatureSwitches.On(FeatureSwitches.ReadyOnce) || changed.Contains(Mapkey.Key)) return changed;
#if COOP_MUT
            if (Mut.On("ready_map_unjudged")) return changed;   // twin: a save kept ready from a loading screen counts as current on the world map
#endif
            string a, b;
            atSave.TryGetValue(Mapkey.Key, out a); now.TryGetValue(Mapkey.Key, out b);
            if ((a != null || b != null) && Mapkey.ReadyStale(a, b)) changed.Add(Mapkey.Key);
            return changed;
        }

        void ResetRecover()
        {
            _catchUp = CatchUpPhase.Idle; _catchUpFirstDiffs = null; _lastAutoCatchUp = -1000; _checkAskedAt = -1000; _checkAnsweredFor.Clear();
            _keyStreak.Clear(); _lastDiffCount = -1; _lastPersistent = 0; _lastHostDigest = null; _lastMyDigest = null;
            _lastReportAt = -1000; _lastAutoReportAt = -1000; _catchUpAnsweredAt.Clear(); _reportWrittenAt.Clear(); _playerLight.Clear();
            _lightSent = ""; _lightSentAt = -1000; _bulkIn.Clear();
            _readySaving = false; _readyAsked = false; _readySkipSaid = false; _readyDueAt = -1; _readyAt = -1; _readyPath = null; _readyStory = null; _savingStory = null; _quietCasting.Clear();
            ReadyBook.Clear();   // switch "readyonce"
            CatchUpsAsked = CatchUpsApplied = CatchUpsFixed = CatchUpFallbacks = ReadySavesMade = ReadySavesSent = DiffReportsWritten = 0;
            OneSidedSaves = 0; _oneSidedSaveAt = -100000; _oneSidedStopSaid = false;   // #194
            _oneSidedAskedFor = null; _oneSidedNotFixed.Clear(); _oneSidedNotFixedSaid.Clear();   // #284
        }

        // ---- what the other copies are doing (thread "activity", issue #55 step 1)
        //
        // The game layer sets LocalActivity every frame (an Activity code: a full-screen window, the Esc menu, "away"
        // for out of focus, "" for none). A change goes out on the next frame's keep-alive (at most every
        // ActivityMinGap s; the regular keep-alive always carries the newest), as "act". Report only.

        const double ActivityMinGap = 0.5;
        string _localAct = "", _sentAct = "", _hostAct = "";
        double _actSentAt = -1000, _hostActSince = -1000;
        readonly Dictionary<int, string> _playerAct = new Dictionary<int, string>();

        /// <summary>This copy's activity code (set by the game layer every frame; "" when none).</summary>
        public string LocalActivity
        {
            get { return _localAct; }
            set { _localAct = FeatureSwitches.On(FeatureSwitches.HostWindows) ? Activity.Clean(BotActivity != "" ? BotActivity : value) : ""; }
        }

        /// <summary>Test bot ("activity &lt;code&gt;|off", src/Botswitches.cs): when not "", this copy reports this activity
        /// code instead of the game layer's, so a scenario can hold an exit with a level-up the bot cannot keep open.</summary>
        public string BotActivity
        {
            get { return _botAct; }
            set { _botAct = Activity.Clean(value ?? ""); LocalActivity = _localAct; }
        }
        string _botAct = "";

        /// <summary>Client: the host's activity code ("" none or unknown); HostActivitySeconds: for how long.</summary>
        public string HostActivity { get { return Mode == SessionMode.Client && FeatureSwitches.On(FeatureSwitches.HostWindows) ? _hostAct : ""; } }
        public double HostActivitySeconds { get { return HostActivity == "" ? 0 : _now - _hostActSince; } }

        /// <summary>A player's activity code ("" none or unknown). Host: from that player's keep-alive. U4, joined copy: its
        /// own, the host's, and a third player's as the host relays it (record type Activity.RecordType, switch "recstream").</summary>
        public string PlayerActivity(int playerId)
        {
            if (Mode == SessionMode.Offline || !FeatureSwitches.On(FeatureSwitches.HostWindows)) return "";
            bool isHost = Mode == SessionMode.Host;
            return Activity.Known(isHost, playerId, LocalId, HostId, _localAct, _hostAct, isHost || playerId == LocalId || playerId == HostId ? null : _recReplica.OfType(Activity.RecordType), _playerAct);
        }

        bool ActivityDue() { return _localAct != _sentAct && _now - _actSentAt >= ActivityMinGap; }

        void StampActivity(Dictionary<string, string> v)
        {
            if (_localAct != _sentAct) _actSentAt = _now;
            _sentAct = _localAct;
            if (_localAct != "") v["act"] = _localAct;   // absent: nothing (what older builds send, too)
        }

        void NoteHostActivity(Dictionary<string, string> v)
        {
            string a;
            string now = v.TryGetValue("act", out a) ? Activity.Clean(a) : "";
            if (now == _hostAct) return;
            if (now != "" || _hostAct != "") _game.Log("Co-op: the host " + (now == "" ? "is back in the game (was " + Activity.Describe(_hostAct) + ")" : "is " + Activity.Describe(now)));
            _hostAct = now;
            _hostActSince = _now;
        }

        void NotePlayerActivity(PlayerInfo player, Dictionary<string, string> v)
        {
            string a, old;
            string now = v.TryGetValue("act", out a) ? Activity.Clean(a) : "";
            if (!_playerAct.TryGetValue(player.Id, out old)) old = "";
            if (now == old) return;
            _game.Log("Co-op: " + player.Name + (now == "" ? " is back in the game (was " + Activity.Describe(old) + ")" : " is " + Activity.Describe(now)));
            if (now == "") _playerAct.Remove(player.Id); else _playerAct[player.Id] = now;
        }

        void ResetActivity() { _sentAct = ""; _hostAct = ""; _actSentAt = -1000; _hostActSince = -1000; _playerAct.Clear(); _menuPauseOwned = false; _menuPauseOverruled = false; _menuPauseCode = ""; MenuPausesTaken = 0; }

        // ---- player 2 pauses with the host's window (#251, the owner's decision on #55)
        //
        // The host's world stops in a full-screen window or the Esc menu, so a joined copy pauses too, with a pause the
        // mod owns (as the host's loading pause is): it is not sent to the others (SyncPause's _lastPaused is set with
        // it), and the mod takes it off only while it is still the mod's. Anyone's pause during it makes it theirs, and
        // the host closing its window leaves it on. A player who unpauses here plays on, and this copy is not paused
        // again until the host has closed the window. It is let go at once when the host is back, goes out of focus
        // only, loads, shows the game-over screen, goes quiet, leaves or is lost, or the switch goes off; a copy that
        // goes into a loading screen forgets it (it takes the host's pause on arrival, as always). Client only.
        // Needs the host's activity codes ("hostwindows" on both copies); off with "menupause".

        /// <summary>#251, client: this copy is paused now because the host is in a window, and that pause is still the mod's.</summary>
        public bool MenuPauseActive { get { return _menuPauseOwned; } }
        /// <summary>#251: the newest line about the pause with the host's window ("" before the first).</summary>
        public string MenuPauseNotice { get; private set; } = "";
        /// <summary>#251: counts each new MenuPauseNotice meant for the screen (the game layer shows each once).</summary>
        public int MenuPauseSerial { get; private set; }
        /// <summary>#251: how many times this session paused with the host's window.</summary>
        public int MenuPausesTaken { get; private set; }
        /// <summary>#251: the host's window must have been open this long (as this copy heard it) before this copy pauses.</summary>
        public const double MenuPauseAfter = 0.5;
        /// <summary>#251: a pause taken is kept this long while the host is out of its game (a save written from its window).</summary>
        public double MenuPauseLoadHold = 15;

        bool _menuPauseOwned, _menuPauseOverruled;
        string _menuPauseCode = "";

        void MenuPauseTick()
        {
            if (Mode != SessionMode.Client) { _menuPauseOwned = false; _menuPauseOverruled = false; return; }
            string act = HostActivity;
            string stop = null;   // why this copy must not be paused with the host's window now
            if (!_welcomed || !PhaseRules.IsJoined(_phase.Current)) stop = "not joined";
            else if (!FeatureSwitches.On(FeatureSwitches.MenuPause) || !FeatureSwitches.On(FeatureSwitches.HostWindows)) stop = "pausing with the host's windows was switched off";
            else if (_now - _lastHeardHost > HostQuietSeconds) stop = "no word from the host";
            else if (_hostLoading)
            {
                // The host writes a save from its window (a few seconds out of its game) or loads one. A pause already
                // taken is kept for a short save; nothing new is taken; a longer absence (a load, the main menu) lets go.
                if (_menuPauseOwned && _game.InGame && _wasInGame && _game.Paused && _hostAwaySince >= 0 && _now - _hostAwaySince <= MenuPauseLoadHold) return;
                stop = "the host is loading or at the main menu";
            }
            else if (act == "") stop = "the host is back in the game";
            else if (Activity.IsGameOver(act)) stop = "the host is " + Activity.Describe(act);
            else if (!Activity.PausesClient(act)) stop = "the host is back in the game (" + Activity.Describe(act) + ")";
            if (stop != null)
            {
                _menuPauseOverruled = false;
                ReleaseMenuPause(stop);
                return;
            }
            if (!_game.InGame || !_wasInGame)
            {
                // A loading screen here (or the frame of arrival, before SyncPause takes the host's pause): forgotten.
                if (_menuPauseOwned) { _menuPauseOwned = false; MenuPauseLog("Co-op: this copy is loading; its pause with the host's window is forgotten (it takes the host's pause on arrival)"); }
                return;
            }
            bool paused = _game.Paused;
            if (_menuPauseOwned)
            {
                if (!paused)
                {
                    // The player unpaused here: they play on. Nothing is sent (the others were never paused by this).
                    _menuPauseOwned = false; _menuPauseOverruled = true; _lastPaused = false;
#if COOP_MUT
                    if (Mut.On("menu_pause_overrule_ignored")) _menuPauseOverruled = false;   // twin: a player who unpaused is paused again at once
#endif
                    MenuPauseSay("Co-op: Unpaused here while the host is " + Activity.Describe(act) + "; not pausing again until they close it");
                }
                else if (act != _menuPauseCode) { _menuPauseCode = act; MenuPauseLog("Co-op: still paused: the host is " + Activity.Describe(act)); }
                return;
            }
#if COOP_MUT
            if (Mut.On("menu_pause_never")) return;   // twin: player 2 is not paused while the host is in a menu (#251)
#endif
            if (_menuPauseOverruled || paused || _game.StoryBusy || HostActivitySeconds < MenuPauseAfter) return;
            _game.Paused = true;
#if COOP_MUT
            if (!Mut.On("menu_pause_sent"))   // twin: the menu pause is sent to everyone as a player's pause
#endif
            _lastPaused = true;   // SyncPause: not this player's pause, not sent
            _menuPauseOwned = true; _menuPauseCode = act; MenuPausesTaken++;
            MenuPauseSay("Co-op: " + Activity.MenuPauseLine(act));
        }

        /// <summary>#251: the pause with the host's window is let go; the game is unpaused if it is still the mod's pause.</summary>
        void ReleaseMenuPause(string why)
        {
#if COOP_MUT
            if (Mut.On("menu_pause_not_released")) return;   // twin: the pause taken for the host's menu is never let go
#endif
            if (!_menuPauseOwned) return;
            _menuPauseOwned = false;
            bool undone = false;
            try
            {
                if (_game.InGame && _game.Paused && !_hostPaused) { _game.Paused = false; undone = true; }
            }
            catch (Exception ex) { _game.Log("Co-op: could not unpause after the host's window: " + ex.Message); }
            if (undone) _lastPaused = false;
            MenuPauseSay("Co-op: " + (undone ? "Unpaused" : "No longer paused for the host's window") + ": " + why);
        }

        void MenuPauseSay(string line)
        {
            MenuPauseNotice = line.StartsWith("Co-op: ") ? line.Substring(7) : line;
            MenuPauseSerial++;
            _game.Log(line);
        }

        void MenuPauseLog(string line) { _game.Log(line); }

        /// <summary>Client: the host's window on the light (at least yellow while its world is stopped).</summary>
        SyncLightInfo ActivityTint(SyncLightInfo light)
        {
            if (light.Level == 0 || Mode != SessionMode.Client) return light;
            string act = HostActivity;
            if (act == "" || _hostLoading || !PhaseRules.IsJoined(_phase.Current)) return light;
            return Light(Activity.StopsWorld(act) ? Math.Max(2, light.Level) : light.Level, light.Text + " | " + Activity.HostLine(act) + (_menuPauseOwned ? "; your game is paused with it" : ""));
        }

        // ---- the sync light

        /// <summary>What the corner light shows: Level 0 = nothing to show, 1 green, 2 yellow, 3 red.</summary>
        public struct SyncLightInfo { public int Level; public string Text; }

        public SyncLightInfo SyncLight { get { return GuardTint(HostDoingTint(ActivityTint(SyncLightCore))); } }

        readonly SortedDictionary<string, string> _hostDoing = new SortedDictionary<string, string>(StringComparer.Ordinal);

        /// <summary>Client: something the host is doing that this copy does not show (its camp), for the light; "" takes it off.</summary>
        public void SetHostDoing(string key, string text)
        {
            if (string.IsNullOrEmpty(text)) { if (_hostDoing.Count > 0 && _hostDoing.Remove(key)) _hostDoingVersion++; return; }
            string old;
            if (_hostDoing.TryGetValue(key, out old) && string.Equals(old, text)) return;   // #264: called every frame with the same words
            _hostDoing[key] = text;
            _hostDoingVersion++;
        }

        int _hostDoingVersion, _tintVersion = -1;
        string _tintIn, _tintOut;

        /// <summary>Client: what the host is doing turns a green light yellow and is named on it. The light is read every
        /// frame; its words are joined again only when they or the host's doings changed (#264).</summary>
        SyncLightInfo HostDoingTint(SyncLightInfo light)
        {
            if (light.Level == 0 || Mode != SessionMode.Client || _hostDoing.Count == 0 || _hostLoading || !PhaseRules.IsJoined(_phase.Current)) return light;
            if (_tintVersion != _hostDoingVersion || !string.Equals(_tintIn, light.Text))
            {
                _tintVersion = _hostDoingVersion; _tintIn = light.Text;
                _tintOut = light.Text + " | " + string.Join(" | ", _hostDoing.Values);
            }
            return Light(Math.Max(2, light.Level), _tintOut);
        }

        /// <summary>Thread "guard": a paused automatic action turns a green light yellow and is named on it.</summary>
        SyncLightInfo GuardTint(SyncLightInfo light)
        {
            string note = light.Level > 0 ? Guards.LightNote() : "";
            return note == "" ? light : Light(Math.Max(2, light.Level), light.Text + " | " + note);
        }

        SyncLightInfo SyncLightCore
        {
            get
            {
                if (Mode == SessionMode.Offline)
                    return Rejoining ? Light(3, "Co-op: reconnecting to the host...") : Light(0, "");
                string delay = RoundTripSeconds >= 0 ? " | " + Math.Round(RoundTripSeconds * 1000).ToString(System.Globalization.CultureInfo.InvariantCulture) + " ms" : "";
                if (Mode == SessionMode.Client)
                {
                    SessionPhase phase = _phase.Current;   // thread "phases": the light reads this copy's phase
                    if (!PhaseRules.IsJoined(phase)) return Light(2, "Co-op: joining...");
                    string head = "Co-op client" + delay + " | ";
                    if (_hostLoading) return Light(2, head + "the host is loading");
                    if (_now - _lastHeardHost > HostQuietSeconds) return Light(3, head + "no word from the host");
                    if (PhaseRules.IsLoading(phase)) return Light(2, head + "loading");
                    if (phase == SessionPhase.OtherArea) return Light(3, head + "the host is in another area");
                    if (phase == SessionPhase.CatchingUp) return Light(2, head + "catching up");
                    if (phase == SessionPhase.Repairing) return Light(2, head + "correcting the story");
                    if (phase == SessionPhase.Resyncing || SaveNotice.StartsWith("Asked the host for a fresh save")) return Light(2, head + "waiting for the host's save");
                    if (_lastDiffCount < 0) return Light(2, head + "no state check yet");
                    if (_lastDiffCount == 0) return Light(1, head + "in step");
                    string n = _lastDiffCount + (_lastDiffCount == 1 ? " difference" : " differences");
                    return _lastPersistent > 0 || _fruitlessReloads > MaxFruitlessReloads ? Light(3, head + n) : Light(2, head + n);
                }
                // Host: the worst of what the players report.
                if (_connToPlayer.Count == 0) return Light(1, "Co-op host | nobody joined yet");
                int level = 1;
                var said = new List<string>();
                foreach (var kv in _connToPlayer)
                {
                    string code;
                    if (PhaseRules.IsPlayerBusyLoading(PlayerPhase(kv.Value.Id))) code = "load";   // joining, a save on its way, loading
                    else if (!_playerLight.TryGetValue(kv.Value.Id, out code)) code = "none";
                    int l; string words = LightWords(code, out l);
                    if (l > 1) said.Add(kv.Value.Name + " " + words);
                    string act = PlayerActivity(kv.Value.Id);   // thread "activity": shown, the colour is unchanged
                    if (act != "") said.Add(kv.Value.Name + " " + Activity.Describe(act));
                    level = Math.Max(level, l);
                }
                if (HandoffPending) { level = Math.Max(level, 2); said.Insert(0, "sending a save"); }
                string players = _connToPlayer.Count + " joined";
                return Light(level, "Co-op host" + delay + " | " + players + " | " + (said.Count == 0 ? "in step" : string.Join(", ", said.Take(2).ToArray()) + (said.Count > 2 ? "..." : "")));
            }
        }

        static SyncLightInfo Light(int level, string text) { return new SyncLightInfo { Level = level, Text = text }; }

        // ---- the sync panel (switch "syncpanel")
        readonly Syncpanel.Tracker _panelTracker = new Syncpanel.Tracker();
        SessionMode _panelMode = SessionMode.Offline;   // review L5 (669): a new mode starts a fresh list

        /// <summary>One row per player for the on-screen panel and the bot: this copy first, then the host (on a joined copy),
        /// then every other player, with whoever dropped within the last two minutes shown as disconnected. Empty when the
        /// switch is off or nothing is going on.</summary>
        public List<Syncpanel.Row> SyncRows()
        {
            var rows = new List<Syncpanel.Row>();
            if (!FeatureSwitches.On(FeatureSwitches.SyncPanel)) return rows;
            if (Mode != _panelMode) { _panelTracker.Clear(); _panelMode = Mode; }
            if (Mode == SessionMode.Offline)
            {
                if (!Rejoining) { _panelTracker.Clear(); return rows; }
                rows.Add(new Syncpanel.Row { Id = LocalId, Name = _localName, IsLocal = true, Conn = Syncpanel.Conn.Reconnecting, PingMs = -1 });
                rows.Add(new Syncpanel.Row { Id = HostId, Name = "Host", IsHost = true, Conn = Syncpanel.Conn.Reconnecting, PingMs = -1 });
                return rows;
            }
            if (Mode == SessionMode.Client)
            {
                int diffs = 0; bool persistent = false;
                bool joined = _welcomed && PhaseRules.IsJoined(_phase.Current);
                Syncpanel.Sync st = joined ? Syncpanel.FromCode(LightCode(), out diffs, out persistent) : Syncpanel.Sync.Loading;
                bool quiet = _welcomed && _now - _lastHeardHost > HostQuietSeconds;
                rows.Add(new Syncpanel.Row { Id = LocalId, Name = _localName, IsLocal = true, Conn = quiet ? Syncpanel.Conn.Disconnected : Syncpanel.Conn.Connected, Sync = st, Diffs = diffs, Persistent = persistent || _fruitlessReloads > MaxFruitlessReloads, SyncShown = true, PingMs = -1 });
                string hostName = "Host";
                foreach (PlayerInfo p in Players) if (p.Id == HostId) hostName = p.Name;
                rows.Add(new Syncpanel.Row { Id = HostId, Name = hostName, IsHost = true, Conn = quiet ? Syncpanel.Conn.Disconnected : Syncpanel.Conn.Connected, PingMs = Syncpanel.PingMs(RoundTripFor(HostId)), Act = PlayerActivity(HostId) });
                AddOtherPlayerRows(rows, false);
                return rows;
            }
            // Host: this copy, then every player by id.
            rows.Add(new Syncpanel.Row { Id = HostId, Name = _localName, IsLocal = true, IsHost = true, Conn = Syncpanel.Conn.Connected, Sync = Syncpanel.Sync.InStep, SyncShown = true, PingMs = -1 });
            AddOtherPlayerRows(rows, true);
            return rows;
        }

        void AddOtherPlayerRows(List<Syncpanel.Row> rows, bool asHost)
        {
            var connected = new List<KeyValuePair<int, string>>();
            var seen = new List<Syncpanel.Seen>();   // review M11: who each one is across rejoins (the host's identity; the name on a joined copy)
            foreach (PlayerInfo p in Players) if (p.Id != HostId && p.Id != LocalId) { connected.Add(new KeyValuePair<int, string>(p.Id, p.Name)); seen.Add(new Syncpanel.Seen(p.Id, "name:" + p.Name, p.Name)); }
            if (asHost)
            {
                connected.Clear(); seen.Clear();
                foreach (var kv in _connToPlayer)
                {
                    connected.Add(new KeyValuePair<int, string>(kv.Value.Id, kv.Value.Name));
                    string identity; string key = null;
                    if (_playerKeys.TryGetValue(kv.Value.Id, out identity) && !_sharedIdentities.Contains(MemoryKey(identity))) key = "id:" + MemoryKey(identity);
                    seen.Add(new Syncpanel.Seen(kv.Value.Id, key, kv.Value.Name));
                }
            }
            connected.Sort((a, b) => a.Key.CompareTo(b.Key));
            foreach (var c in connected)
            {
                var row = new Syncpanel.Row { Id = c.Key, Name = c.Value, Conn = Syncpanel.Conn.Connected, PingMs = -1, Act = PlayerActivity(c.Key) };   // U4: a joined copy knows it from the host's records
                if (asHost)
                {
                    string code;
                    if (PhaseRules.IsPlayerBusyLoading(PlayerPhase(c.Key))) code = "load";
                    else if (!_playerLight.TryGetValue(c.Key, out code)) code = "none";
                    int diffs; bool persistent;
                    row.Sync = Syncpanel.FromCode(code, out diffs, out persistent); row.Diffs = diffs; row.Persistent = persistent; row.SyncShown = true;
                    row.PingMs = Syncpanel.PingMs(RoundTripFor(c.Key));
                }
                rows.Add(row);
            }
            foreach (var g in _panelTracker.Gone(seen, _now))
                rows.Add(new Syncpanel.Row { Id = g.Key, Name = g.Value, Conn = Syncpanel.Conn.Disconnected, PingMs = -1 });
        }

        /// <summary>The panel as one line of words (for the bot and the log).</summary>
        public string SyncPanelText() { return Syncpanel.Describe(SyncRows(), Mode == SessionMode.Host); }

        /// <summary>A client's light code (sent to the host) in words, with its colour.</summary>
        static string LightWords(string code, out int level)
        {
            level = 2;
            if (code == "ok") { level = 1; return "in step"; }
            if (code == "load") return "loading";
            if (code == "fix") return "correcting";
            if (code == "none") return "no check yet";
            int colon = code.IndexOf(':');
            if (colon > 0)
            {
                if (code.StartsWith("red")) level = 3;
                return code.Substring(colon + 1) + " differ";
            }
            return code;
        }

        /// <summary>Client: this copy's light in a few letters, for the host's light.</summary>
        string LightCode()
        {
            SessionPhase phase = _phase.Current;
            if (PhaseRules.IsLoading(phase)) return "load";
            if (phase == SessionPhase.CatchingUp || phase == SessionPhase.Repairing || phase == SessionPhase.Resyncing) return "fix";
            if (_lastDiffCount < 0) return "none";
            if (_lastDiffCount == 0) return "ok";
            return (_lastPersistent > 0 ? "red:" : "diff:") + _lastDiffCount;
        }

        // ---- every frame

        SessionPhase _phaseNameOf; string _phaseName;

        void RecoverTick()
        {
            if (Mode == SessionMode.Host) { HostReadySaveTick(); PartyMemoryTick(); TurnEndTick(); return; }
            if (Mode != SessionMode.Client || !_welcomed) return;
            if (!_game.InGame)
            {
                // A loading screen: what was counted before it no longer says anything.
                _keyStreak.Clear(); _lastDiffCount = -1; _lastPersistent = 0;
                if (_catchUp != CatchUpPhase.Idle) { _catchUp = CatchUpPhase.Idle; _game.Log("Co-op: catch-up dropped: this copy is loading"); }
            }
            else if (_catchUp == CatchUpPhase.Asked && _now - _catchUpSince > CatchUpAnswerSeconds)
                CatchUpFailed("no answer from the host in " + CatchUpAnswerSeconds + " s");
            else if (_catchUp == CatchUpPhase.Verifying && _now - _catchUpSince > CatchUpVerifySeconds)
                CatchUpFailed("no state check confirmed it within " + CatchUpVerifySeconds + " s");
            else if (_catchUp == CatchUpPhase.Verifying && _now - _checkAskedAt > 6) AskCheck();

            string light = LightCode();
            // The phase's name is made when the phase changes, not every frame (#152).
            if (_phaseNameOf != _phase.Current || _phaseName == null) { _phaseNameOf = _phase.Current; _phaseName = _phaseNameOf.ToString(); }
            string phaseName = _phaseName;
            if ((light != _lightSent || phaseName != _phaseSent) && _now - _lightSentAt >= 2)
            {
                _lightSent = light; _lightSentAt = _now; _phaseSent = phaseName;
                // "phase" (thread "phases") lets the host show where this player stands; older hosts ignore it.
                NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Game, Text = LightTopic, Values = new Dictionary<string, string> { { "state", light }, { "phase", phaseName } } }));
            }
        }

        void AskCheck()
        {
            _checkAskedAt = _now;
            NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Game, Text = CatchUpCheckTopic, Values = new Dictionary<string, string>() }));
        }

        // ---- messages (both sides)

        void OnRecoverMessage(string topic, Dictionary<string, string> v, int fromPlayer, int conn)
        {
            v = _bulkIn.Add(fromPlayer.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + topic, v, _now);
            if (v == null) return;   // more parts to come
            if (Mode == SessionMode.Host)
            {
                PlayerInfo player = Players.FirstOrDefault(p => p.Id == fromPlayer);
                if (player == null) return;
                switch (topic)
                {
                    case CatchUpAskTopic: AnswerCatchUp(conn, player, v); break;
                    case CatchUpCheckTopic: { double at; if (!_checkAnsweredFor.TryGetValue(player.Id, out at) || _now - at >= 1) { _checkAnsweredFor[player.Id] = _now; _digestUrgent = true; } break; }   // one a second per player
                    case ReportTopic: WritePlayerReport(player, v); break;
                    case LightTopic: { string s; if (v.TryGetValue("state", out s) && s.Length <= 16) _playerLight[player.Id] = s; NoteReportedPhase(player.Id, v, "phase"); break; }
                }
            }
            else if (topic == CatchUpPackTopic) OnCatchUpPack(v);
        }

        /// <summary>
        /// The one place this thread's big payloads go out: in parts of at most about 50 KB, as ordinary game messages.
        /// Thread "lanes" adds a low-priority lane for bulk data; the merger switches this method to it.
        /// </summary>
        void SendBulk(int conn, string topic, Dictionary<string, string> values)
        {
            string id = (++_bulkSerial).ToString(System.Globalization.CultureInfo.InvariantCulture);
            foreach (Dictionary<string, string> part in Bulk.Split(values, id, BulkPartBytes, BulkPartValues))
                SendBulkTo(conn, Protocol.Encode(new Message { Type = MsgType.Game, Text = topic, Values = part }));   // low-priority lane
        }

        // ---- catch-up, client

        /// <summary>Client: ask the host for its full current state now (test bot and window). False if not possible.</summary>
        public bool CatchUpNow() { return _catchUp == CatchUpPhase.Idle && StartCatchUp("asked for directly", false); }

        bool StartCatchUp(string reason, bool fromButton)
        {
            if (fromButton && !CatchUpFirst) return false;
            if (!(_game is IRecoverGame) || Mode != SessionMode.Client || !_welcomed || !_game.InGame || AreaMismatch || ReceivingSave) return false;
            _catchUpId = LocalId + "-" + (++_catchUpSerial);
            _catchUp = CatchUpPhase.Asked; _catchUpSince = _now; _catchUpFromButton = fromButton; _catchUpFirstDiffs = null;
            CatchUpsAsked++;
            var story = new List<string>();
            if (_lastHostDigest != null && _lastMyDigest != null)
                foreach (string line in DigestDifferences(_lastHostDigest, _lastMyDigest)) { string k = KeyOf(line); if (k.StartsWith(StoryPrefix)) story.Add(k); }
            _game.Log("Co-op: asking the host for its full current state, to catch up without a reload (" + reason + ")");
            SaveNotice = "Catching up with the host's current state" + (fromButton ? " (its save only if that is not enough)..." : "...");
            NetSend(_hostConn, Protocol.Encode(new Message { Type = MsgType.Game, Text = CatchUpAskTopic, Values = new Dictionary<string, string> { { "id", _catchUpId }, { "story", string.Join(",", story.ToArray()) } } }));
            return true;
        }

        void OnCatchUpPack(Dictionary<string, string> v)
        {
            string id; v.TryGetValue("id", out id);
            if (_catchUp != CatchUpPhase.Asked || id != _catchUpId) { _game.Log("Co-op: a catch-up package arrived that is no longer waited for; ignored"); return; }
            string refuse;
            if (v.TryGetValue("refuse", out refuse)) { CatchUpFailed("the host could not collect its state now (" + refuse + ")"); return; }
            if (!_game.InGame || AreaMismatch || ReceivingSave || _game.StoryBusy) { CatchUpFailed("this copy is loading, in a conversation or in another area"); return; }
            // What the players chose not to share is not shared here either.
            if (!SyncBelongings)
                foreach (string k in v.Keys.Where(k => k == "inv" || k == "flags" || k.StartsWith("eq:", StringComparison.Ordinal) || k.StartsWith("f:", StringComparison.Ordinal) || k.StartsWith(Partyxp.CatchUpPrefix, StringComparison.Ordinal)).ToList()) v.Remove(k);
            // Leave alone what this copy is still waiting for the host to confirm (a pickup, a deal).
            if (_tradeHoldUntil > _now) v.Remove("inv");
            v["keep"] = string.Join(",", _lootGrace.Where(kv => kv.Value > _now).Select(kv => kv.Key).ToArray());
            if (_goldGraceUntil > _now) v["keepgold"] = "1";
            bool ok; string summary;
            try { ok = ((IRecoverGame)_game).ApplyCatchUp(v, out summary); }
            catch (Exception ex) { ok = false; summary = "failed: " + ex.Message; }
            _prevLocal = null;   // what the package changed was not picked up here
            if (!ok) { CatchUpFailed("refused here: " + summary); return; }
            CatchUpsApplied++;
            LastCatchUp = summary ?? "";
            _game.Log("Co-op: caught up from the host's current state: " + LastCatchUp + "; checking whether that was enough");
            _catchUp = CatchUpPhase.Verifying; _catchUpSince = _now; _catchUpFirstDiffs = null;
            AskCheck();
        }

        void CatchUpFailed(string why)
        {
            bool fromButton = _catchUpFromButton;
            _catchUp = CatchUpPhase.Idle;
            LastCatchUp = "not enough: " + why;
            if (fromButton)
            {
                CatchUpFallbacks++;
                _game.Log("Co-op: catching up did not put this copy in step (" + why + "); asking for the host's save");
                SendResync(false, false, false, (_catchUpCause ?? "button") + "+catchup-failed");
            }
            else if (OneSidedLastResort(why)) { }
            else
            {
                _game.Log("Co-op: catching up did not put this copy in step (" + why + "); not reloading by itself - press 'Sync to Host' if it matters");
                SaveNotice = "Still out of step after catching up (" + why + "). Press 'Sync to Host' to load the host's save.";
            }
        }

        /// <summary>Client, after every state check: the catch-up's verdict, difference reports, the automatic catch-up.</summary>
        void RecoverAfterCheck(Dictionary<string, string> host, Dictionary<string, string> mine, List<string> differences)
        {
            _lastHostDigest = host; _lastMyDigest = mine;
            var keys = differences.Select(KeyOf).Distinct().ToList();
            _lastDiffCount = keys.Count;
            _lastCheckAt = _now;   // #24
            _lastCheckWall = TransferWall();   // #391
            foreach (string k in _keyStreak.Keys.ToList()) if (!keys.Contains(k)) _keyStreak.Remove(k);
            foreach (string k in keys) { int n; _keyStreak.TryGetValue(k, out n); _keyStreak[k] = n + 1; }
            _lastPersistent = keys.Count(k => _keyStreak[k] >= 2);
            var nonStory = keys.Where(k => !k.StartsWith(StoryPrefix)).ToList();

            if (_catchUp == CatchUpPhase.Verifying && _now - _catchUpSince >= CatchUpVerifyDelay)
            {
                // Two checks: a difference still there in both is real; one that came and went was a passing value.
                var still = _catchUpFirstDiffs == null ? keys : keys.Where(_catchUpFirstDiffs.Contains).ToList();
                if (still.Count == 0)
                {
                    _catchUp = CatchUpPhase.Idle;
                    CatchUpsFixed++;
                    _game.Log("Co-op: in step with the host again after catching up; no reload needed");
                    SaveNotice = "Caught up with the host without a reload.";
                }
                else if (_catchUpFirstDiffs == null) { _catchUpFirstDiffs = new HashSet<string>(keys); AskCheck(); }
                else
                {
                    _catchUpStill = still;
                    try { CatchUpFailed(still.Count + " value(s) still differ: " + string.Join(", ", still.Take(8).ToArray())); }
                    finally { _catchUpStill = null; }
                }
            }

            if (nonStory.Any(k => _keyStreak[k] >= 2) && _now - _lastAutoReportAt >= ReportAutoGapSeconds)
            {
                _lastAutoReportAt = _now;
                RecoverReport("a state check failed twice in a row (" + string.Join(", ", nonStory.Where(k => _keyStreak[k] >= 2).Take(8).ToArray()) + ")", host, mine);
            }

            if (AutoCatchUp && FeatureSwitches.On(FeatureSwitches.CatchUp) && _catchUp == CatchUpPhase.Idle && !_game.StoryBusy && !ReceivingSave && _now >= _resyncAnswerDue && !AutoCatchUpBusy()
                && _now - _arrivedAt >= ClientSettleSeconds && _now - _lastAutoCatchUp >= AutoCatchUpGapSeconds)
            {
                var lasting = nonStory.Where(k => _keyStreak[k] >= AutoCatchUpChecks).ToList();
                if (lasting.Count > 0 && Guards.Allow("catchup.auto"))
                {
                    _lastAutoCatchUp = _now;
                    StartCatchUp(lasting.Count + " value(s) differed in " + AutoCatchUpChecks + " checks in a row: " + string.Join(", ", lasting.Take(6).ToArray()), false);
                }
            }
        }

        // ---- thread "onesided" (#194): the last resort for a unit only one copy has
        /// <summary>The state check's counted key for living units that only one copy has (value: Onesided.Value).</summary>
        public const string OneSidedKey = "units.oneSided";
        /// <summary>Client: at most this many saves a session are asked for because of one-sided units.</summary>
        public int MaxOneSidedSaves = 2;
        /// <summary>Client: and at least this far apart.</summary>
        public double OneSidedSaveGapSeconds = 600;
        /// <summary>Client: saves asked for because a catch-up left a one-sided unit.</summary>
        public int OneSidedSaves { get; private set; }
        double _oneSidedSaveAt = -100000;
        bool _oneSidedStopSaid;
        List<string> _catchUpStill;

        /// <summary>
        /// Client, when an automatic catch-up was applied and two checks later values still differ: if a unit that
        /// only one copy has is among them, nothing live can mend it (the catch-up has just tried to pair it), so
        /// the host's save is asked for - the one case where the automatic path reloads. Capped, and never with
        /// the switch off or automatic save loading off.
        /// </summary>
        bool OneSidedLastResort(string why)
        {
            if (_catchUpStill == null || !_catchUpStill.Contains(OneSidedKey) || !FeatureSwitches.On(FeatureSwitches.Onesided) || !AutoLoadSaves) return false;
            string value; if (_lastMyDigest == null || !_lastMyDigest.TryGetValue(OneSidedKey, out value)) value = "?";
            // #284: a unit that a load of the host's save has already left one-sided is not worth another load: said
            // once, then left alone (the game layer excuses it from then on, so the state check stops counting it).
            List<string> ids = OneSidedIds(_lastMyDigest);
            if (ids.Count > 0 && ids.All(_oneSidedNotFixed.Contains))
            {
                string set = string.Join(",", ids.ToArray());
                if (_oneSidedNotFixedSaid.Add(set))
                    _game.Log("Co-op: a unit only one copy has (" + value + ") was still there after loading the host's save for it; a save cannot mend it, so none is asked for again (press 'Sync to Host' if it matters)");
                return true;
            }
            if (!Onesided.MaySave(OneSidedSaves, MaxOneSidedSaves, _now, _oneSidedSaveAt, OneSidedSaveGapSeconds) || SaveStoreProblem != null || ReceivingSave)
            {
                if (!_oneSidedStopSaid && OneSidedSaves >= MaxOneSidedSaves)
                {
                    _oneSidedStopSaid = true;
                    _game.Log("Co-op: a unit only one copy has is still there after " + OneSidedSaves + " loads of the host's save for it; not loading again by itself for this (press 'Sync to Host' if it matters)");
                }
                return false;
            }
            // A freshly made save (#284): the one kept ready predates the unit when only non-story values changed since.
            if (!SendResync(false, false, true, "onesided")) return false;
            OneSidedSaves++; _oneSidedSaveAt = _now;
            _oneSidedAskedFor = ids;
            _game.Log("Co-op: a unit that only one copy has is still there after catching up (" + value + "); asking for the host's save (" + OneSidedSaves + " of " + MaxOneSidedSaves + " for this reason)");
            RecoverReport("a save was asked for: a unit only one copy has outlasted a catch-up (" + value + ")", _lastHostDigest, _lastMyDigest);
            return true;
        }

        /// <summary>Report-only digest key (#284): the keys ("host:id" / "here:id") of the one-sided units that count now, comma-separated.</summary>
        public const string OneSidedIdsKey = "info.units.oneSidedIds";
        List<string> _oneSidedAskedFor;
        readonly HashSet<string> _oneSidedNotFixed = new HashSet<string>();
        readonly HashSet<string> _oneSidedNotFixedSaid = new HashSet<string>();

        /// <summary>
        /// Client (#284): the units ("host:id" / "here:id") a load of the host's save was made for. If one of them
        /// is one-sided again afterwards, a save cannot mend it: the game layer excuses it, and no save is asked for it.
        /// </summary>
        public ICollection<string> OneSidedNotFixedBySave { get { return _oneSidedNotFixed; } }

        static List<string> OneSidedIds(Dictionary<string, string> digest)
        {
            string ids;
            if (digest == null || !digest.TryGetValue(OneSidedIdsKey, out ids) || string.IsNullOrEmpty(ids)) return new List<string>();
            return ids.Split(',').Where(x => x != "").Distinct().ToList();
        }

        /// <summary>The host's save is being loaded: the units it was asked for are now the ones a load was tried for.</summary>
        void OneSidedSaveLoaded()
        {
            if (_oneSidedAskedFor == null) return;
            foreach (string id in _oneSidedAskedFor) _oneSidedNotFixed.Add(id);
            _oneSidedAskedFor = null;
        }

        bool AutoCatchUpBusy()
        {
            try { var rg = _game as IRecoverGame; return rg == null || rg.BusyForAutoCatchUp; } catch (Exception) { return true; }
        }

        static string KeyOf(string differenceLine) { int i = differenceLine.IndexOf(": ", StringComparison.Ordinal); return i < 0 ? differenceLine : differenceLine.Substring(0, i); }

        // ---- catch-up, host

        void AnswerCatchUp(int conn, PlayerInfo player, Dictionary<string, string> v)
        {
            string id; v.TryGetValue("id", out id);
            var answer = new Dictionary<string, string>();
            double last;
            var rg = _game as IRecoverGame;
            if (_catchUpAnsweredAt.TryGetValue(player.Id, out last) && _now - last < CatchUpAnswerGapSeconds) answer["refuse"] = "asked again too soon";
            else if (rg == null) answer["refuse"] = "not supported";
            else if (!_game.InGame || _game.StoryBusy) answer["refuse"] = "the host is loading or in a conversation";
            else
            {
                _catchUpAnsweredAt[player.Id] = _now;
                string story; v.TryGetValue("story", out story);
                var storyKeys = string.IsNullOrEmpty(story) ? new List<string>() : story.Split(',').Where(k => k.StartsWith(StoryPrefix)).Distinct().ToList();
                Dictionary<string, string> package = null;
                try { package = rg.GetCatchUp(storyKeys); }
                catch (Exception ex) { _game.Log("Co-op: could not collect the state for " + player.Name + "'s catch-up: " + ex.Message); }
                if (package == null) answer["refuse"] = "its state could not be collected now";
                else answer = package;
            }
            answer["id"] = id ?? "";
            string refused; answer.TryGetValue("refuse", out refused);
            _game.Log("Co-op: " + player.Name + " asked for the full current state to catch up; " + (refused != null ? "refused: " + refused : "sending " + answer.Count + " values"));
            SendBulk(conn, CatchUpPackTopic, answer);
        }

        // ---- difference reports

        /// <summary>Write a difference report now, whatever the timers say (window button, test bot). Returns the path or "".</summary>
        public string WriteDiffReportNow(string why)
        {
            _lastReportAt = -1000;
            string before = LastDiffReport;
            RecoverReport(why, null, null);
            return LastDiffReport == before ? "" : LastDiffReport;
        }

        void RecoverReport(string reason, Dictionary<string, string> host, Dictionary<string, string> mine)
        {
            var rg = _game as IRecoverGame;
            if (rg == null || !WriteDiffReports || Mode == SessionMode.Offline || DiffReportsWritten >= MaxReportsPerSession || _now - _lastReportAt < ReportGapSeconds) return;
            _lastReportAt = _now;
            if (mine == null) mine = _game.InGame ? SafeDigest() : _lastMyDigest;
            if (Mode == SessionMode.Host)
            {
                WriteReport(rg, "the host (" + _localName + ")", reason, mine, null, "host", "-", "", -1);
                return;
            }
            if (host == null) host = _lastHostDigest;
            WriteReport(rg, _localName + " (player " + LocalId + ")", reason, host, mine, "host, as last received", "this copy", "");
            if (!_welcomed || mine == null) return;
            // The host writes its own, with its digest of now next to this one.
            var v = new Dictionary<string, string> { { "reason", reason } };
            foreach (var kv in mine) v["d:" + kv.Key] = kv.Value;
            if (host != null) v["diffs"] = string.Join("\n", DigestDifferences(host, mine).ToArray());
            SendBulk(_hostConn, ReportTopic, v);
        }

        void WritePlayerReport(PlayerInfo player, Dictionary<string, string> v)
        {
            var rg = _game as IRecoverGame;
            double last;
            if (rg == null || !WriteDiffReports || DiffReportsWritten >= MaxReportsPerSession) return;
            if (_reportWrittenAt.TryGetValue(player.Id, out last) && _now - last < ReportGapSeconds) return;
            _reportWrittenAt[player.Id] = _now;
            var theirs = new Dictionary<string, string>();
            foreach (var kv in v) if (kv.Key.StartsWith("d:", StringComparison.Ordinal)) theirs[kv.Key.Substring(2)] = kv.Value;
            string reason, diffs;
            v.TryGetValue("reason", out reason); v.TryGetValue("diffs", out diffs);
            WriteReport(rg, "the host (" + _localName + ") for " + player.Name, player.Name + " reported: " + (reason ?? ""), _game.InGame ? SafeDigest() : null, theirs, "host, now", player.Name + ", as sent",
                string.IsNullOrEmpty(diffs) ? "" : "What " + player.Name + "'s copy found different at its last check:" + Environment.NewLine + "  " + diffs.Replace("\n", Environment.NewLine + "  ") + Environment.NewLine, player.Id);
        }

        void WriteReport(IRecoverGame rg, string by, string reason, Dictionary<string, string> host, Dictionary<string, string> other, string hostLabel, string otherLabel, string extra, int player = -1)
        {
            try
            {
                string text = DiffReportText(by, reason, host, other, hostLabel, otherLabel, RoundTripSeconds, LastStateCheck ?? "", rg.RecentLog(80), extra + Guards.ReportText());
                string name = "diff-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + "-" + (Mode == SessionMode.Host ? "host" : "p" + LocalId) + ".txt";
                string path = rg.WriteDiffReport(name, text);
                if (string.IsNullOrEmpty(path)) return;
                DiffReportsWritten++;
                LastDiffReport = path;
                _game.Log("Co-op: difference report written (" + reason + "): " + path);
                Action<string, int> told = DiffReported;   // thread "playreport"
                if (told != null) try { told(reason, player); } catch (Exception ex) { _game.Log("Co-op: report after a difference failed: " + ex.Message); }
            }
            catch (Exception ex) { _game.Log("Co-op: could not write a difference report: " + ex.Message); }
        }

        Dictionary<string, string> SafeDigest()
        {
            try { Dictionary<string, string> d = _game.GetDigest(); NoteQuietCasting(d); DecideDigest(d); return d; } catch (Exception ex) { _game.Log("Co-op: could not read this copy's state summary: " + ex.Message); return null; }
        }

        /// <summary>The values that differ between two state summaries, as "key: host=.. here=..", the way the state check counts them.</summary>
        public static List<string> DigestDifferences(Dictionary<string, string> host, Dictionary<string, string> mine)
        {
            var list = new List<string>();
            if (host == null || mine == null) return list;
            foreach (var kv in host.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                if (IsReportOnly(kv.Key)) continue;
                string here;
                if (!mine.TryGetValue(kv.Key, out here)) list.Add(kv.Key + ": host=" + kv.Value + " here=(none)");
                else if (here != kv.Value && !CloseEnough(kv.Key, kv.Value, here)) list.Add(kv.Key + ": host=" + kv.Value + " here=" + here);
            }
            foreach (var kv in mine.OrderBy(x => x.Key, StringComparer.Ordinal))
                if (!IsReportOnly(kv.Key) && !host.ContainsKey(kv.Key)) list.Add(kv.Key + ": host=(none) here=" + kv.Value);
            return list;
        }

        /// <summary>The text of a difference report. Game-free, so it can be tested.</summary>
        public static string DiffReportText(string by, string reason, Dictionary<string, string> host, Dictionary<string, string> other, string hostLabel, string otherLabel,
            double roundTripSeconds, string lastCheck, IEnumerable<string> recent, string extra)
        {
            var nl = Environment.NewLine;
            var t = new System.Text.StringBuilder();
            t.Append("Kingmaker Co-op difference report").Append(nl);
            t.Append("Written ").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)).Append(" by ").Append(by).Append(nl);
            t.Append("Reason: ").Append(reason).Append(nl);
            t.Append("Round trip: ").Append(roundTripSeconds >= 0 ? Math.Round(roundTripSeconds * 1000).ToString(System.Globalization.CultureInfo.InvariantCulture) + " ms" : "not measured").Append(nl);
            t.Append("Last state check here: ").Append(string.IsNullOrEmpty(lastCheck) ? "(none)" : lastCheck).Append(nl);
            t.Append("Feature switches here: ").Append(FeatureSwitches.Summary()).Append(nl).Append(nl);
            if (host != null && other != null)
            {
                List<string> diffs = DigestDifferences(host, other);
                t.Append("Values that differ (").Append(diffs.Count).Append("), ").Append(hostLabel).Append(" vs ").Append(otherLabel).Append(":").Append(nl);
                foreach (string d in diffs) t.Append("  ").Append(d).Append(nl);
                var notes = host.Where(kv => IsReportOnly(kv.Key)).Select(kv => { string o; return other.TryGetValue(kv.Key, out o) && o == kv.Value ? null : kv.Key + ": host=" + kv.Value + " here=" + (o ?? "(none)"); }).Where(x => x != null).ToList();
                if (notes.Count > 0) { t.Append("Report-only values that differ:").Append(nl); foreach (string n in notes) t.Append("  ").Append(n).Append(nl); }
                t.Append(nl);
            }
            if (!string.IsNullOrEmpty(extra)) t.Append(extra).Append(nl);
            Action<string, Dictionary<string, string>> dump = (label, d) =>
            {
                if (d == null) { t.Append("State summary, ").Append(label).Append(": (not available)").Append(nl).Append(nl); return; }
                t.Append("State summary, ").Append(label).Append(" (").Append(d.Count).Append(" values):").Append(nl);
                foreach (var kv in d.OrderBy(x => x.Key, StringComparer.Ordinal)) t.Append("  ").Append(kv.Key).Append(" = ").Append(kv.Value).Append(nl);
                t.Append(nl);
            };
            dump(hostLabel, host);
            if (other != null) dump(otherLabel, other);
            t.Append("Recent log here (corrections and notes, oldest first):").Append(nl);
            if (recent != null) foreach (string line in recent) t.Append("  ").Append(line).Append(nl);
            return t.ToString();
        }

        // ---- a save kept ready (host)

        /// <summary>Host (test bot, window): make the save kept ready at the next quiet moment.</summary>
        public bool MakeReadySaveNow()
        {
            if (Mode != SessionMode.Host || !(_game is IRecoverGame) || !FeatureSwitches.On(FeatureSwitches.ReadySave)) return false;
            _readyDueAt = _now;
            _readyAsked = true;   // asked for: made even when the one kept is still current
            return true;
        }

        void HostReadySaveTick()
        {
            double interval = ReadySaveMinutes * 60;
            if (_readySaving)
            {
                if (_game.SaveInProgress) return;
                _readySaving = false;
                double took = Math.Max(0, ReadyWall() - _readyStartedWall);
                LastReadySaveSeconds = took;
                RecoverSaveFinished();
                double gap = ReadySaveGap(interval, took, ReadySaveCostFactor);
                if (interval > 0) _readyDueAt = _now + gap;
                string tookText = took.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s";
                if (_readyPath != null) { ReadySavesMade++; _game.Log("Co-op: a co-op save is kept ready for a quick resync (" + Path.GetFileName(_readyPath) + "); saving took " + tookText + (gap > interval ? ", so the next one is due in " + Math.Round(gap / 60, 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + " min instead of " + ReadySaveMinutes : "")); }
                else _game.Log("Co-op: the save to keep ready took " + tookText + " but its file was not found; none is kept");
                return;
            }
            if (!FeatureSwitches.On(FeatureSwitches.ReadySave)) { _readyDueAt = -1; return; }   // switched off: none made (the next comes one interval after it is on again)
            if (_readyDueAt < 0 && interval > 0) _readyDueAt = _now + interval;
            if (_connToPlayer.Count == 0) { if (interval > 0) _readyDueAt = Math.Max(_readyDueAt, _now + interval); return; }
            if (_readyDueAt < 0 || _now < _readyDueAt) return;
            if (_handoff != Handoff.Idle || _saveQueue.Count > 0 || _awaitingReady.Count > 0 || _connLoading.Values.Any(x => x) || !_game.InGame || _game.StoryBusy) return;
            var rg = _game as IRecoverGame;
            if (rg == null || !rg.QuietForReadySave) return;
            // Issue #1: the save kept ready (whoever made it: a ready save, a travel or join save) is still good while the
            // story part of the game is what it was then; a fresh one would only cost the hitch. It is replaced when the
            // story moves on, or when it is ReadySaveKeepMinutes old.
            if (!_readyAsked && ReadySaveKeepMinutes > 0 && _readyPath != null && _readyStory != null && _now - _readyAt < ReadySaveKeepMinutes * 60)
            {
                Dictionary<string, string> story = null;
                try { if (File.Exists(_readyPath)) story = StoryPart(SafeDigest()); } catch (Exception) { }
                CastingAsBeforeFight(story, _quietCasting, _readyStory);   // #229
                if (story != null && ReadyChanged(_readyStory, story).Count == 0)
                {
                    ReadySavesSkipped++;
                    _readyDueAt = _now + ReadySaveRecheckSeconds;
                    if (!_readySkipSaid) { _readySkipSaid = true; _game.Log("Co-op: the save kept ready is still current (story, spell slots and ability uses unchanged since); no new one until one of them changes or it is " + ReadySaveKeepMinutes + " min old"); }
                    return;
                }
            }
            bool started;
            try { started = _game.BeginSave(); }
            catch (Exception ex) { _game.Log("Co-op: could not make the save kept ready: " + ex.Message); _readyDueAt = _now + 60; return; }
            if (!started) { _readyDueAt = _now + 30; return; }
            _readySaving = true; _readyAsked = false;
            _readyStartedWall = ReadyWall();
            RecoverSaveStarted();
            _game.Log("Co-op: making a co-op save to keep ready (a quiet moment; every " + ReadySaveMinutes + " min while someone is joined)");
        }

        /// <summary>Host: a co-op save was just started; note the story as it is in it.</summary>
        void RecoverSaveStarted()
        {
            _savingStory = _game is IRecoverGame ? StoryPart(SafeDigest()) : null;
            _savingTable = DecideHost != null ? DecideHost.Table() : null;   // the decision table as it is in this save
        }
        Dictionary<string, long> _savingTable;

        /// <summary>Host: a co-op save has been written; it is the one kept ready from now on.</summary>
        void RecoverSaveFinished()
        {
            var rg = _game as IRecoverGame;
            Dictionary<string, string> story = _savingStory;
            Dictionary<string, long> table = _savingTable;
            _savingStory = null; _savingTable = null;
            if (ReadySaveMinutes > 0) _readyDueAt = _now + ReadySaveMinutes * 60;
            if (rg == null) return;
            string path = null;
            try { path = rg.LastCoopSavePath; } catch (Exception) { }
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            DecideNoteSave(path, table);
            if (story == null) return;
            _readyPath = path; _readyStory = story; _readyAt = _now; _readySkipSaid = false;
        }

        /// <summary>The values a save kept ready must still share with the game for it to be sent: area, story, dead units,
        /// and (#161) each party member's ability uses, spell slots and known spells as the casting check reports them.</summary>
        /// Nothing corrects those live, so a save from before a cast would hand a joining player slots the host has spent.
        /// They are "info." keys in the state check (notes, never differences); here they are kept under "casting." so
        /// that a change counts. With the casting check switched off there are no such keys and the rule is as before.
        public static Dictionary<string, string> StoryPart(Dictionary<string, string> digest)
        {
            if (digest == null) return null;
            var part = new Dictionary<string, string>();
            foreach (KeyValuePair<string, string> kv in digest)
            {
                if (kv.Key == "area" || kv.Key == "units.dead" || kv.Key.StartsWith(StoryPrefix, StringComparison.Ordinal)) part[kv.Key] = kv.Value;
                else if (IsCastingKey(kv.Key)) part[ReadyCastingPrefix + kv.Key.Substring(ReportOnlyPrefix.Length)] = kv.Value;
            }
            return part;
        }

        /// <summary>
        /// #229: while the party fights, the casting check (GameBridge.Castcheck.cs) writes <see cref="Castprint.Combat"/>
        /// into every one of its keys. In <paramref name="story"/> (a StoryPart) each such value is replaced by the
        /// last one read outside a fight (<paramref name="quiet"/>, keyed as in the state summary), or, when none was
        /// read since, by the kept save's own value (<paramref name="kept"/>): a fight alone does not make the kept
        /// save out of date, a cast seen before the fight still does. Returns how many values were replaced. Casts
        /// during the fight cannot be seen by this comparison.
        /// </summary>
        public static int CastingAsBeforeFight(Dictionary<string, string> story, Dictionary<string, string> quiet, Dictionary<string, string> kept)
        {
            if (story == null) return 0;
            List<string> keys = null;
            foreach (KeyValuePair<string, string> kv in story)
                if (kv.Value == Castprint.Combat && kv.Key.StartsWith(ReadyCastingPrefix, StringComparison.Ordinal)) (keys ?? (keys = new List<string>())).Add(kv.Key);
            if (keys == null) return 0;
            int replaced = 0;
            foreach (string key in keys)
            {
                string was;
                if ((quiet != null && quiet.TryGetValue(ReportOnlyPrefix + key.Substring(ReadyCastingPrefix.Length), out was))
                    || (kept != null && kept.TryGetValue(key, out was) && was != Castprint.Combat))
                { story[key] = was; replaced++; }
            }
            return replaced;
        }

        /// <summary>Host (#229): the casting check's values as last read outside a fight, by their state summary keys.</summary>
        readonly Dictionary<string, string> _quietCasting = new Dictionary<string, string>();

        void NoteQuietCasting(Dictionary<string, string> digest)
        {
            if (Mode != SessionMode.Host || digest == null) return;
            foreach (KeyValuePair<string, string> kv in digest)
                if (kv.Value != Castprint.Combat && IsCastingKey(kv.Key)) _quietCasting[kv.Key] = kv.Value;
        }

        /// <summary>The prefix StoryPart gives the casting check's keys ("info.party.x.res" becomes "casting.party.x.res").</summary>
        public const string ReadyCastingPrefix = "casting.";

        /// <summary>A key of the casting check (GameBridge.Castcheck.cs): info.party.&lt;who&gt;.res, .slots.&lt;book&gt; or .known.&lt;book&gt;.</summary>
        public static bool IsCastingKey(string key)
        {
            if (key == null || !key.StartsWith(ReportOnlyPrefix + "party.", StringComparison.Ordinal)) return false;
            return key.EndsWith(".res", StringComparison.Ordinal) || key.IndexOf(".slots.", StringComparison.Ordinal) > 0 || key.IndexOf(".known.", StringComparison.Ordinal) > 0;
        }

        /// <summary>Host, when a player asks for a save: send the one kept ready at once if nothing in the story has changed since.</summary>
        /// Only that player (and anyone still waiting for a first save) is sent it: the others are in step already (#37).
        bool TrySendReadySave(string playerName, int playerId, string what)
        {
            if (_readyPath == null || ReadySaveMinutes <= 0 || !FeatureSwitches.On(FeatureSwitches.ReadySave) || _handoff != Handoff.Idle || _saveQueue.Count > 0 || _readySaving || !_game.InGame || _game.StoryBusy) return false;
            if (!File.Exists(_readyPath)) { _readyPath = null; return false; }
            Dictionary<string, string> now = StoryPart(SafeDigest());
            if (now == null) return false;
            // #229: in a fight the casting check reports the word "combat" for every value; that is "not known now",
            // not a change. Such a value is compared as it last was outside a fight.
            int inFight = CastingAsBeforeFight(now, _quietCasting, _readyStory);
            var changed = ReadyChanged(_readyStory, now);
#if COOP_MUT
            if (Mut.On("save_ready_stale_sent")) changed.Clear();   // twin: an out-of-date ready save is sent
#endif
            if (changed.Count > 0)
            {
                _game.Log("Co-op: the save kept ready is out of date (" + string.Join(", ", changed.Take(6).ToArray()) + " changed since); making a fresh one");
                // Kept all the same (#22): if the game will not save now, a save of this area beats any other existing file.
                return false;
            }
            _game.Log("Co-op: " + playerName + " " + what + "; sending the one kept ready (made " + Math.Round((_now - _readyAt) / 60, 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + " min ago, story unchanged since"
                + (inFight > 0 ? "; in a fight: spell slots and ability uses compared as they were before it" : "") + ") instead of making a new one");
            var only = new HashSet<int>(_joining) { playerId };
#if COOP_MUT
            if (Mut.On("save_ready_to_all")) only = null;   // twin: everyone loads the ready save, not only the newcomer (#37)
#endif
            SendSaveFile(new FileInfo(_readyPath), only, true);   // made minutes ago: its own decision table
            if (_saveQueue.Count == 0) return false;   // could not be read: make a fresh one as before
            ReadySavesSent++;
            _digestUrgent = true;
            return true;
        }

        // ---------------------------------------------------------------- time: round trip, host clock, settling (thread "time")
        //
        // Over a real network the host's corrections are half a round trip old when they arrive, and a state check
        // compares the host's value from then with this copy's value now. Measured here, game-free:
        // - the round trip, per connection, from the keep-alives: each carries the sender's session clock ("t") and
        //   echoes the last one it got from the other side ("et") with how long it held it ("eh");
        // - the host's session and game clock, stamped on every snapshot and digest (optional trailing fields);
        // - per state-check key, when its value last changed, on both sides (sampled once a second). A key that changed
        //   within SettleWindow on either side is not judged in that check ("still settling"), at most
        //   MaxUnsettledChecks checks in a row. Story keys keep their own two-checks-in-a-row rule and are never skipped.

        /// <summary>Extra seconds on top of the round trip before a changed value is judged by the state check.</summary>
        public double SettleMarginSeconds = 1;
        /// <summary>Skip values that changed too recently on either side in the state check. Off = the old behaviour.</summary>
        public bool SettleChecks = true;
        bool SettleOn { get { return SettleChecks && FeatureSwitches.On(FeatureSwitches.Settle); } }
        const int MaxUnsettledChecks = 3;          // a value that never settles is judged anyway every fourth check
        const double MaxSettleSeconds = 6, MaxAgeSent = 30;

        class Peer { public readonly RttMeter Rtt = new RttMeter(); public double TheirT = double.NaN, GotAt; }
        readonly Dictionary<int, Peer> _peers = new Dictionary<int, Peer>();   // host: connection -> its clock
        Peer _hostPeer = new Peer();                                            // client: the host's
        readonly GameClockEstimator _clock = new GameClockEstimator();
        double _lastSnapshotHostTime = double.MinValue;
        Dictionary<string, string> _lastSample;
        bool _sampleCopies;
        readonly Dictionary<string, double> _keyChangedAt = new Dictionary<string, double>();
        readonly Dictionary<string, int> _unsettledStreak = new Dictionary<string, int>();
        readonly Dictionary<string, double> _timeSaid = new Dictionary<string, double>();
        double _rttLogged = -1, _rttLoggedAt = -1000;

        /// <summary>Client: values the latest state check left out because they had just changed on one side.</summary>
        public int LastUnsettledSkipped { get; private set; }
        public int UnsettledSkippedTotal { get; private set; }
        /// <summary>Client: snapshots dropped because an older one overtook a newer one on the way.</summary>
        public int SnapshotsOutOfOrder { get; private set; }

        void ResetTime()
        {
            _peers.Clear(); _hostPeer = new Peer(); _clock.Reset(); _lastSnapshotHostTime = double.MinValue;
            _lastSample = null; _sampledAt = -1000; _sampleMovedAt = -1000; _keyChangedAt.Clear(); _unsettledStreak.Clear();
            LastUnsettledSkipped = 0; UnsettledSkippedTotal = 0; SnapshotsOutOfOrder = 0; _rttLogged = -1;
        }

        static string Num(double v) { return v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture); }
        static bool TryNum(Dictionary<string, string> v, string key, out double n)
        {
            string text; n = 0;
            return v != null && v.TryGetValue(key, out text) && double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out n) && !double.IsNaN(n) && !double.IsInfinity(n);
        }

        Peer PeerOf(int conn) { Peer p; if (!_peers.TryGetValue(conn, out p)) _peers[conn] = p = new Peer(); return p; }

        Dictionary<string, string> AliveStamp(bool inGame, Peer peer)
        {
            var v = new Dictionary<string, string> { { "ingame", inGame ? "1" : "0" }, { "t", Num(_now) } };
            if (Mode == SessionMode.Client) v["ph"] = _phase.Current.ToString();   // thread "phases": this player's phase for the host
            if (Mode == SessionMode.Client) { _sentAliveArea = _game.InGame ? (_game.AreaId ?? "") : ""; v["ar"] = _sentAliveArea; }   // #36: this copy's area
            StampActivity(v);   // thread "activity": "act", this copy's window or menu
            if (Loads.OwnLongest > 0) v["ld"] = Num(Loads.OwnLongest);   // #397: this copy's longest recent load
            if (!double.IsNaN(peer.TheirT)) { v["et"] = Num(peer.TheirT); v["eh"] = Num(_now - peer.GotAt); peer.TheirT = double.NaN; }   // each echoed once
            return v;
        }

        void NoteAlive(Peer peer, Dictionary<string, string> v, int who)
        {
            double t, et, eh;
            if (TryNum(v, "t", out t)) { peer.TheirT = t; peer.GotAt = _now; }
            if (TryNum(v, "et", out et) && TryNum(v, "eh", out eh)) peer.Rtt.Add(_now - et - eh);
            double ld; if (TryNum(v, "ld", out ld)) Loads.NotePeer(ld, who);   // #397, per player
            double rtt = RoundTripSeconds;
            if (peer.Rtt.Samples > 0 && (_rttLogged < 0 || (Math.Abs(rtt - _rttLogged) > Math.Max(0.05, _rttLogged * 0.5) && _now - _rttLoggedAt > 60)))
            {
                _rttLogged = rtt; _rttLoggedAt = _now;
                _game.Log("Co-op: round trip " + (Mode == SessionMode.Host ? "to the slowest player" : "to the host") + " about " + (int)(rtt * 1000) + " ms (+/- " + (int)(RoundTripJitterSeconds * 1000) + " ms); allowances and the state check follow it");
            }
        }

        IEnumerable<Peer> PlayerPeers() { foreach (int conn in _connToPlayer.Keys) { Peer p; if (_peers.TryGetValue(conn, out p) && p.Rtt.Samples > 0) yield return p; } }

        /// <summary>Smoothed round trip in seconds (0 until measured): a client's to the host; the host's to its slowest player.</summary>
        public double RoundTripSeconds
        {
            get
            {
                if (Mode == SessionMode.Client) return _hostPeer.Rtt.Smoothed;
                if (Mode != SessionMode.Host) return 0;
                double worst = 0; foreach (Peer p in PlayerPeers()) worst = Math.Max(worst, p.Rtt.Smoothed); return worst;
            }
        }

        /// <summary>How much the round trip varies (mean deviation, seconds), matching RoundTripSeconds.</summary>
        public double RoundTripJitterSeconds
        {
            get
            {
                if (Mode == SessionMode.Client) return _hostPeer.Rtt.Jitter;
                if (Mode != SessionMode.Host) return 0;
                double worst = 0; foreach (Peer p in PlayerPeers()) worst = Math.Max(worst, p.Rtt.Jitter); return worst;
            }
        }

        /// <summary>Host: the round trip to one player (-1 when not measured yet). Client: the round trip to the host for HostId.</summary>
        public double RoundTripFor(int playerId)
        {
            if (Mode == SessionMode.Client) return playerId == HostId && _hostPeer.Rtt.Samples > 0 ? _hostPeer.Rtt.Smoothed : -1;
            foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer)
            {
                Peer p;
                if (kv.Value.Id == playerId && _peers.TryGetValue(kv.Key, out p) && p.Rtt.Samples > 0) return p.Rtt.Smoothed;
            }
            return -1;
        }

        /// <summary>A wait or allowance that grows with the network: base + perRoundTrip x round trip, at most max (never below base).</summary>
        public double LagAllowance(double baseValue, double perRoundTrip, double max)
        {
            return Math.Max(baseValue, Math.Min(max, baseValue + perRoundTrip * RoundTripSeconds));
        }

        double LootGrace { get { return LagAllowance(LootGraceSeconds, 2, 8); } }
        double TradeHold { get { return LagAllowance(TradeHoldSeconds, 2, 16); } }
        double ClientSettle { get { return LagAllowance(ClientSettleSeconds, 2, 18); } }

        /// <summary>How long a changed value must have stood still on both sides before the state check judges it.</summary>
        public double SettleWindow { get { return Math.Max(1, Math.Min(MaxSettleSeconds, RoundTripSeconds + 2 * RoundTripJitterSeconds + SettleMarginSeconds)); } }

        double SafeGameHours() { try { return _game.GameHours; } catch (Exception) { return 0; } }

        void TimeSay(string key, string text)
        {
            double last;
            if (_timeSaid.TryGetValue(key, out last) && _now - last < 60) return;
            _timeSaid[key] = _now;
            _game.Log(text);
        }

        /// <summary>Client: false for a snapshot made before one already taken (it was overtaken on the way).</summary>
        bool SnapshotInOrder(Message m)
        {
#if COOP_MUT
            if (Mut.On("snap_out_of_order")) return true;   // twin: an older snapshot is applied after a newer one
#endif
            if (!m.HasClock) return true;
            if (m.HostTime < _lastSnapshotHostTime && m.HostTime > _lastSnapshotHostTime - 5)
            {
                SnapshotsOutOfOrder++;
                TimeSay("snap-order", "Co-op: an older correction from the host arrived after a newer one; dropped it");
                return false;
            }
            _lastSnapshotHostTime = m.HostTime;   // also after a host that started again (its clock went far back)
            return true;
        }

        /// <summary>Client: one reading of the host's game clock from a snapshot, against this copy's at the same moment.</summary>
        void NoteHostClock(Message m)
        {
            if (!m.HasClock) return;
            if (!_welcomed || !_game.InGame || m.Area != _game.AreaId) { _clock.Reset(); return; }
            _clock.Add(m.HostTime, m.HostGameHours * 3600, _now, SafeGameHours() * 3600, RoundTripSeconds / 2);
        }

        /// <summary>Client: this copy's game clock is known relative to the host's (GameClockOffsetSeconds).</summary>
        public bool GameClockKnown { get { return Mode == SessionMode.Client && _welcomed && _clock.Known; } }
        /// <summary>Client: this copy's game clock minus the host's, in seconds (positive: this copy is ahead).</summary>
        public double GameClockOffsetSeconds { get { return _clock.Offset; } }
        /// <summary>Client: the game layer moved this copy's game clock by this many seconds (keeps the estimate current).</summary>
        public void NoteGameClockStep(double seconds) { _clock.Shift(seconds); }

        Dictionary<string, string> SampleDigest()
        {
            Dictionary<string, string> d = _game.GetDigest();
            // #155: the game hands out a new dictionary each time and nobody changes it afterwards, so the recorder and
            // _lastSample keep that same one instead of a copy each. A game that hands out the same one twice is copied.
            if (_sampleCopies || ReferenceEquals(d, _lastSample))
            {
                if (!_sampleCopies) { _sampleCopies = true; _game.Log("Co-op: the state summary came back as the same object twice; copying it from now on"); }
                d = new Dictionary<string, string>(d);
            }
            Blackbox.Digest(_net, d);   // thread "blackbox"
            NoteQuietCasting(d);        // #229
            bool moved = _lastSample == null;
            if (_lastSample != null)
            {
                foreach (var kv in d)
                {
                    string old;
                    if (!_lastSample.TryGetValue(kv.Key, out old) || old != kv.Value) { _keyChangedAt[kv.Key] = _now; moved = true; }
                }
                foreach (string key in _lastSample.Keys) if (!d.ContainsKey(key)) { _keyChangedAt[key] = _now; moved = true; }
                if (_keyChangedAt.Count > 2000)
                    foreach (string old in _keyChangedAt.Where(kv => _now - kv.Value > 120).Select(kv => kv.Key).ToList()) _keyChangedAt.Remove(old);
            }
            _lastSample = d;
            if (moved) _sampleMovedAt = _now;
            _sampledAt = _now;
            return d;
        }

        /// <summary>Once a second while connected: read the state summary, to know when each value last changed.</summary>
        void SampleTick()
        {
            if (!SettleOn || !_game.InGame || _game.StoryBusy) return;
            if (!(Mode == SessionMode.Host ? _connToPlayer.Count > 0 : Mode == SessionMode.Client && _welcomed && !AreaMismatch)) return;
            // #155: the once-a-second reading only dates changes. While the last reading found none and no check,
            // repair or catch-up is under way, one reading per DigestInterval is enough (the host's send and the
            // client's compare read anyway); the first change found brings the one-second rate back until no
            // reading has shown a change for SampleBusySeconds. A change after a quiet stretch is then dated up to DigestInterval
            // late, i.e. as newer than it is: a real difference in it is judged one check later, never earlier.
            if (QuietSampling && FeatureSwitches.On(FeatureSwitches.QuietSample) && !SamplingBusy() && _now - _sampledAt < DigestInterval - BelongingsInterval / 2) { SamplesSkipped++; return; }
            SampleDigest();
        }

        /// <summary>#155: read the state summary less often while nothing in it changes (see SampleTick). Off: every second, as before.</summary>
        public bool QuietSampling = true;
        /// <summary>#155: once-a-second readings of the state summary left out because the last one showed no change.</summary>
        public int SamplesSkipped { get; private set; }
        double _sampledAt = -1000, _sampleMovedAt = -1000;
        /// <summary>#155: after a reading that showed a change, the one-second rate is kept for this long.</summary>
        const double SampleBusySeconds = 2.5;

        bool SamplingBusy()
        {
            return _now - _sampleMovedAt < SampleBusySeconds || _digestUrgent || _heldDigest != null || _unsettledStreak.Count > 0 || _catchUp != CatchUpPhase.Idle || _repairAskDue != 0 || _resyncAnswerDue != 0;
        }

        /// <summary>Host: keys (not story, not report-only) that changed within MaxAgeSent, with how long ago.</summary>
        Dictionary<string, float> RecentAges()
        {
            var ages = new Dictionary<string, float>();
            if (!SettleOn) return ages;
            foreach (var kv in _keyChangedAt)
            {
                double age = _now - kv.Value;
                if (age < MaxAgeSent && !IsReportOnly(kv.Key) && !kv.Key.StartsWith(StoryPrefix)) ages[kv.Key] = (float)age;
            }
            return ages;
        }

        /// <summary>
        /// Client: keys that differ but changed within SettleWindow on the host (before its digest was made) or here, so
        /// the difference may only be the network's delay. Each is skipped at most MaxUnsettledChecks checks in a row.
        /// </summary>
        HashSet<string> UnsettledKeys(Dictionary<string, string> host, Dictionary<string, string> mine, Message from)
        {
            var set = new HashSet<string>();
            LastUnsettledSkipped = 0;
            PendingSkip(host, mine, set);   // #430: before the settle switch, which is about timing, not requests
            if (!SettleOn) { LastUnsettledSkipped = set.Count; UnsettledSkippedTotal += set.Count; return set; }
            double window = SettleWindow;
            foreach (string key in host.Keys.Concat(mine.Keys).Distinct().ToList())
            {
                if (set.Contains(key)) continue;
                if (IsReportOnly(key) || key.StartsWith(StoryPrefix)) continue;
                float hostAge; double at;
                bool recent = (from != null && from.Ages != null && from.Ages.TryGetValue(key, out hostAge) && hostAge < window)
                              || (_keyChangedAt.TryGetValue(key, out at) && _now - at < window);
                string hv, mv;
                host.TryGetValue(key, out hv); mine.TryGetValue(key, out mv);
                bool same = hv == mv || (hv != null && mv != null && CloseEnough(key, hv, mv));
                if (!recent || same) { _unsettledStreak.Remove(key); continue; }
                int n;
                _unsettledStreak.TryGetValue(key, out n);
                if (n >= MaxUnsettledChecks) { _unsettledStreak.Remove(key); continue; }   // never settles: judge it this time
                _unsettledStreak[key] = n + 1;
                set.Add(key);
            }
            LastUnsettledSkipped = set.Count;
            UnsettledSkippedTotal += set.Count;
            return set;
        }

        /// <summary>
        /// #430 (design 3.4): the game layer's answer to "will a request still waiting for the host change this state-check
        /// key?" (Hostask.Touches; null: none). Such a key is not compared while the request waits, story keys included,
        /// so the state check does not ask for the host's save while the answer is on its way. Bounded: a request is
        /// dropped by its own deadline (at most 30 s).
        /// </summary>
        public Func<string, bool> PendingRequestTouches;
        /// <summary>Client: differing keys skipped because a request touches them, since the session started.</summary>
        public int PendingSkipped { get; private set; }

        void PendingSkip(Dictionary<string, string> host, Dictionary<string, string> mine, HashSet<string> set)
        {
            Func<string, bool> touches = PendingRequestTouches;
            if (touches == null) return;
            foreach (string key in host.Keys.Concat(mine.Keys).Distinct())
            {
                string hv, mv;
                host.TryGetValue(key, out hv); mine.TryGetValue(key, out mv);
                if (hv == mv) continue;
                bool pending;
                try { pending = touches(key); } catch (Exception) { pending = false; }
                if (!pending) continue;
                set.Add(key); PendingSkipped++;
            }
        }

        // ---------------------------------------------------------------- feature switches (thread "switches")

        /// <summary>
        /// Switch one feature on or off on this copy (mod window, bot). Logs "Co-op: feature X switched off/on", writes
        /// switches.txt. Returns "ok: ..." or "fail: ...".
        /// </summary>
        public string SetFeature(string name, bool on, string why)
        {
            FeatureInfo f = FeatureSwitches.Find(name);
            if (f == null) return "fail: no feature '" + name + "' (" + string.Join(", ", FeatureSwitches.All.Select(x => x.Name).ToArray()) + ")";
            if (on && f.Blocked != null) return "fail: feature " + f.Name + " is off for this run: " + f.Blocked;   // thread "hookcheck"
            if (f.On == on) return "ok: feature " + f.Name + " was already " + (on ? "on" : "off");
            FeatureSwitches.Set(f.Name, on);
            _game.Log("Co-op: feature " + f.Name + " (" + f.Label + ") switched " + (on ? "on" : "off") + (string.IsNullOrEmpty(why) ? "" : " (" + why + ")")
                + (f.Side == "client" && Mode == SessionMode.Host ? "; it only acts on a joined player's copy" : f.Side == "host" && Mode == SessionMode.Client ? "; it only acts on the host" : ""));
            if (FeatureSwitches.FileProblem != "") _game.Log("Co-op: feature switches: " + FeatureSwitches.FileProblem);
            return "ok: feature " + f.Name + " switched " + (on ? "on" : "off");
        }

        /// <summary>Safe mode (all off) or all on, with one log line.</summary>
        public string SetAllFeatures(bool on, string why)
        {
            List<string> changed = FeatureSwitches.SetAll(on);
            string text = on ? "all features switched on" : "safe mode: all newer features switched off (orders, corrections, inventory, flags, conversations, saves, rejoin and leave stay)";
            _game.Log("Co-op: " + text + (string.IsNullOrEmpty(why) ? "" : " (" + why + ")") + ": " + (changed.Count == 0 ? "nothing changed" : changed.Count + " changed: " + string.Join(", ", changed.ToArray())));
            if (FeatureSwitches.FileProblem != "") _game.Log("Co-op: feature switches: " + FeatureSwitches.FileProblem);
            return "ok: " + text + " (" + changed.Count + " changed)";
        }

        // ---------------------------------------------------------------- phases (thread "phases")
        //
        // Where this copy stands, and on the host where each player stands, as one explicit phase each (SessionPhase).
        // The phase is worked out in one place (DeriveOwnPhase, DerivePlayerPhase) from the session's own state, and is
        // refreshed at the start of every frame, after every network message, at the end of every frame and whenever
        // the session starts or stops. Every change goes through PhaseMachine.Move: one log line "phase: A -> B (why)"
        // (rate-limited), a short history, and a warning plus a count for a change the table (PhaseRules.Allowed)
        // calls impossible. Each frame also checks that the fields behind the phase agree with each other
        // (CheckPhaseInvariants): a disagreement is logged as a phase warning and counted. The sync light, the test
        // bot and the mod window read the phases; the older fields stay where removing them would be risky.

        /// <summary>This copy's phase.</summary>
        public SessionPhase Phase { get { return _phase.Current; } }
        /// <summary>Seconds this copy has been in its phase.</summary>
        public double PhaseSeconds { get { return _now - _phase.Since; } }
        /// <summary>Why this copy entered its phase.</summary>
        public string PhaseWhy { get { return _phase.Why; } }
        /// <summary>This copy's newest phase changes, oldest first ("!" marks an impossible one).</summary>
        public List<string> PhaseHistory { get { return new List<string>(_phase.History); } }
        /// <summary>Phase changes, impossible changes (this copy and the host's view of its players) and phase warnings in this session.</summary>
        public int PhaseChanges { get; private set; }
        public int ImpossiblePhaseChanges { get; private set; }
        public int PhaseWarnings { get; private set; }
        /// <summary>Called on every change: player id (-1 for this copy), from, to, why.</summary>
        public Action<int, SessionPhase, SessionPhase, string> PhaseChanged;

        /// <summary>
        /// A player's phase. Host: the host's view of a player (HostId: the host's own phase). Client: its own id gives its
        /// own phase, HostId the host's as last heard (Hosting or HostLoading). Offline for anyone unknown.
        /// </summary>
        public SessionPhase PlayerPhase(int playerId)
        {
            if (Mode == SessionMode.Host)
            {
                if (playerId == HostId) return _phase.Current;
                PhaseMachine pm;
                return _playerPhases.TryGetValue(playerId, out pm) ? pm.Current : SessionPhase.Offline;
            }
            if (Mode == SessionMode.Client && PhaseRules.IsJoined(_phase.Current))
            {
                if (playerId == LocalId) return _phase.Current;
                if (playerId == HostId) return _hostLoading ? SessionPhase.HostLoading : SessionPhase.Hosting;
            }
            return SessionPhase.Offline;
        }

        /// <summary>Host: every joined player's phase as the host sees it, by player id.</summary>
        public Dictionary<int, SessionPhase> PlayerPhases
        {
            get { var d = new Dictionary<int, SessionPhase>(); foreach (var kv in _playerPhases) d[kv.Key] = kv.Value.Current; return d; }
        }

        /// <summary>Host: some player has no save yet, has one on its way, or is loading (the test bot waits then).</summary>
        public bool AnyPlayerBusyLoading { get { return Mode == SessionMode.Host && _playerPhases.Values.Any(pm => PhaseRules.IsPlayerBusyLoading(pm.Current)); } }

        /// <summary>One line for the bot, the log and the window: this copy's phase and, on the host, each player's.</summary>
        public string PhaseSummary()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string text = "phase=" + _phase.Current + " for " + ((int)PhaseSeconds).ToString(inv) + " s";
            if (Mode == SessionMode.Host)
                text += "; players: " + (_connToPlayer.Count == 0 ? "none" : string.Join(", ", _connToPlayer.Values.OrderBy(p => p.Id).Select(p =>
                {
                    PhaseMachine pm;
                    return _playerPhases.TryGetValue(p.Id, out pm) ? p.Name + "=" + pm.Current + " (" + ((int)(_now - pm.Since)).ToString(inv) + " s)" : p.Name + "=?";
                }).ToArray()));
            else if (Mode == SessionMode.Client && PhaseRules.IsJoined(_phase.Current)) text += "; host=" + PlayerPhase(HostId);
            return text + "; changes=" + PhaseChanges + " impossible=" + ImpossiblePhaseChanges + " warnings=" + PhaseWarnings;
        }

        void PhaseLog(string line) { _game.Log(line); }

        void MoveOwnPhase(SessionPhase to, string why)
        {
            SessionPhase from = _phase.Current;
            int before = _phase.Impossible;
            if (!_phase.Move(to, why, _now)) return;
            PhaseChanges++;
            if (_phase.Impossible != before) ImpossiblePhaseChanges++;
            try { LoadMemPhase(from, to); } catch (Exception) { }   // #424
            if (PhaseChanged != null) { try { PhaseChanged(-1, from, to, why); } catch (Exception ex) { _game.Log("Co-op: phase listener failed: " + ex.Message); } }
        }

        void MovePlayerPhase(int playerId, PhaseMachine pm, SessionPhase to, string why)
        {
            SessionPhase from = pm.Current;
            int before = pm.Impossible;
            if (!pm.Move(to, why, _now)) return;
            PhaseChanges++;
            if (pm.Impossible != before) ImpossiblePhaseChanges++;
            if (PhaseChanged != null) { try { PhaseChanged(playerId, from, to, why); } catch (Exception ex) { _game.Log("Co-op: phase listener failed: " + ex.Message); } }
        }

        /// <summary>Bring this copy's phase, and on the host each player's, up to date with the session's state.</summary>
        void RefreshPhase()
        {
            string why;
            SessionPhase to = DeriveOwnPhase(out why);
            if (to != _phase.Current) MoveOwnPhase(to, why);
            if (Mode != SessionMode.Host) return;
            foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer)
            {
                PhaseMachine pm;
                if (!_playerPhases.TryGetValue(kv.Value.Id, out pm)) _playerPhases[kv.Value.Id] = pm = new PhaseMachine(kv.Value.Name, true, PhaseLog, _phaseGate, _now);
                SessionPhase theirs = DerivePlayerPhase(kv.Key, kv.Value, out why);
                if (theirs != pm.Current) MovePlayerPhase(kv.Value.Id, pm, theirs, why);
            }
        }

        /// <summary>
        /// This copy's phase from the session's state. "In a game" is the value the pause sync read this frame
        /// (_wasInGame), so working out the phase never asks the game itself more often than before.
        /// </summary>
        SessionPhase DeriveOwnPhase(out string why)
        {
            if (Mode == SessionMode.Offline)
            {
                if (Rejoining) { why = "trying to reconnect to " + (RejoinTarget == "" ? "the host" : RejoinTarget); return SessionPhase.Reconnecting; }
                why = "no session"; return SessionPhase.Offline;
            }
            if (Mode == SessionMode.Host)
            {
                if (_wasInGame) { why = "hosting, in the game"; return SessionPhase.Hosting; }
                why = "hosting, not in a game (menu or loading screen)"; return SessionPhase.HostLoading;
            }
            if (!_welcomed)
            {
                if (Rejoining) { why = "reconnect attempt " + RejoinAttempts + " under way"; return SessionPhase.Reconnecting; }
                if (_hostConn < 0) { why = "connecting"; return SessionPhase.Connecting; }
                why = "connected; the host has not let this player in yet"; return SessionPhase.AwaitingWelcome;
            }
            if (ReceivingSave) { why = "the host's save is arriving"; return SessionPhase.ReceivingSave; }
            if (_loadingHostSave) { why = "the host's save was handed to the game to load"; return SessionPhase.LoadingHostSave; }
            if (!_wasInGame) { why = "not in a game (main menu or loading screen); waiting for the host's save"; return SessionPhase.AtMenuWaitingForSave; }
            if (HostArea != "")
            {
                string area = "";
                try { area = _game.AreaId ?? ""; } catch (Exception) { }
                if (HostArea != area) { why = "in " + (area == "" ? "an unknown area" : area) + ", the host is in " + HostArea; return SessionPhase.OtherArea; }
            }
            if (_catchUp != CatchUpPhase.Idle) { why = _catchUp == CatchUpPhase.Asked ? "asked the host for its full current state" : "checking whether the catch-up was enough"; return SessionPhase.CatchingUp; }
            if (_repairAskDue > _now) { why = "asked the host for story detail to correct in place"; return SessionPhase.Repairing; }
            if (_resyncAnswerDue > _now) { why = "asked the host for a fresh save; waiting for it"; return SessionPhase.Resyncing; }
            bool storyBusy = false;
            try { storyBusy = _game.StoryBusy; } catch (Exception) { }
            if (storyBusy) { why = "a conversation or cutscene is running"; return SessionPhase.StoryBusy; }
            // Settling ends once per arrival. ClientSettle grows with the measured round trip, so without the latch a delay
            // that rises after settling would send an in-step copy back to Settling (seen as "InStep -> Settling" in tests).
            if (!_settleDone)
            {
                if (_now - _arrivedAt < ClientSettle) { why = "just arrived in the game; settling"; return SessionPhase.Settling; }
                _settleDone = true;
            }
            why = "in the game with the host";
            return SessionPhase.InStep;
        }

        static readonly string[] _theyReport = new string[64];
        static string TheyReport(SessionPhase reported)
        {
            int i = (int)reported;
            if (i < 0 || i >= _theyReport.Length) return "they report " + reported;
            return _theyReport[i] ?? (_theyReport[i] = "they report " + reported);
        }

        /// <summary>Host: a player's phase as the host sees it: its own part first (a save due, sent, being loaded), then what the player reported.</summary>
        SessionPhase DerivePlayerPhase(int conn, PlayerInfo player, out string why)
        {
            if (_joining.Contains(player.Id)) { why = "joined from the menu or another area; a save is due for them"; return SessionPhase.Joining; }
            if (_awaitingReady.Contains(player.Id))
            {
                var lanes = _net as ISendLanes;
                // Once handed over in full it stays sent (a lagging transport's count of waiting bytes can go up and down).
                if (!_saveDelivered.Contains(player.Id) && (SaveGoingTo(player.Id) || BulkUnsent(lanes, conn) > 0)) { why = "the save is on its way to them"; return SessionPhase.SendingSave; }
                _saveDelivered.Add(player.Id);
                why = "the save was sent; waiting for them to load it"; return SessionPhase.PlayerLoading;
            }
            bool loading;
            if (_connLoading.TryGetValue(conn, out loading) && loading) { why = "their keep-alive says they are loading"; return SessionPhase.PlayerLoading; }
            SessionPhase reported;
            if (_reportedPhase.TryGetValue(player.Id, out reported))
            {
                // The text is the same every time for a phase: made once (#152; this runs twice a frame per player).
                why = TheyReport(reported);
                return PhaseRules.IsLoading(reported) ? SessionPhase.PlayerLoading : reported;
            }
            why = "in the game (they have not reported a phase)";
            return SessionPhase.InStep;
        }

        /// <summary>Host: a player's own phase, from their light message or keep-alive. Only a client's phase is taken.</summary>
        void NoteReportedPhase(int playerId, Dictionary<string, string> v, string key)
        {
            string text; SessionPhase p;
            if (v == null || !v.TryGetValue(key, out text) || !PhaseRules.TryParse(text, out p) || !PhaseRules.IsJoined(p)) return;
            _reportedPhase[playerId] = p;
            // Playing in the host's area already (they loaded the same save themselves): not waiting for a first save.
            if (PhaseRules.IsPlaying(p) && _joining.Remove(playerId)) _game.Log("Co-op: " + PlayerName(playerId) + " is playing in the host's area; no longer counted as joining");
        }

        /// <summary>End of every frame: a load that never started, the consistency checks, and the phases.</summary>
        void PhaseFrameEnd()
        {
            if (_loadingHostSave && ((!_loadSeenOut && _now - _loadStartedAt > 30) || _now - _loadStartedAt > 600))
            {
                _loadingHostSave = false;
                _game.Log("Co-op: the host's save was handed to the game " + (int)(_now - _loadStartedAt) + " s ago and this copy is not back in a game from it" + (_loadSeenOut ? "" : " (no loading screen was seen)") + "; no longer counted as loading it");
                string why = ContentRules.LoadTimeoutNote(ContentFacts);   // #330 item 8
                if (why != "") { if (Warnings.Count < 20) Warnings.Add(why); _game.Log("Co-op: " + why); }
            }
            CheckPhaseInvariants();
            RefreshPhase();
        }

        /// <summary>The fields behind the phases must agree with each other; a disagreement is a phase warning.</summary>
        void CheckPhaseInvariants()
        {
            if (Mode == SessionMode.Client)
            {
                if (_connToPlayer.Count > 0 || _saveQueue.Count > 0 || _awaitingReady.Count > 0 || _joining.Count > 0 || _handoff != Handoff.Idle || _loadPauseOwned)
                    PhaseWarn("client-host", "a client holds host-only state (players " + _connToPlayer.Count + ", save pieces " + _saveQueue.Count + ", awaited " + _awaitingReady.Count + ", handoff " + _handoff + ")");
                if (!_welcomed && (ReceivingSave || _catchUp != CatchUpPhase.Idle || _loadingHostSave || _repairAskDue != 0 || _resyncAnswerDue != 0))
                    PhaseWarn("unwelcomed", "a client that has not been let in is receiving, loading, catching up, repairing or waiting for a save");
                if (_welcomed && _hostConn < 0) PhaseWarn("noconn", "a client was let in without a connection to the host");
            }
            else if (Mode == SessionMode.Host)
            {
                if (_welcomed || ReceivingSave || _catchUp != CatchUpPhase.Idle || _loadingHostSave || _hostConn >= 0)
                    PhaseWarn("host-client", "the host holds client-only state");
                // Plain loops (#152): this runs every frame, and a set plus three closures a frame was most of the
                // host's quiet-frame garbage. At most eight players, so the nested loop is cheaper than a set.
                bool strangers = false, both = false;
                foreach (int id in _awaitingReady) if (!IsJoinedId(id)) { strangers = true; break; }
                if (!strangers) foreach (int id in _joining) if (!IsJoinedId(id)) { strangers = true; break; }
                if (!strangers) foreach (KeyValuePair<int, PhaseMachine> kv in _playerPhases) if (!IsJoinedId(kv.Key)) { strangers = true; break; }
                if (strangers) PhaseWarn("strangers", "the host waits for, or tracks, a player who is not joined");
                foreach (int id in _joining) if (_awaitingReady.Contains(id)) { both = true; break; }
                if (both) PhaseWarn("joining-awaited", "a player counts as joining and as loading the last save at once");
            }
        }

        bool IsJoinedId(int id)
        {
            foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer) if (kv.Value.Id == id) return true;
            return false;
        }

        void PhaseWarn(string key, string text)
        {
            PhaseWarnings++; PhaseMachine.TotalWarnings++;
            PhaseMachine.NoteProblem("warning " + text);
            int held;
            if (_phaseGate.Allow("warn|" + key, _now, out held)) _game.Log("Co-op: phase warning: " + text + " (phase " + _phase.Current + ")");
        }

        /// <summary>One line for the test bot and the log: round trip, jitter, game clock offset, values left out as settling.</summary>
        public string NetStats()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string text = "rtt=" + (int)(RoundTripSeconds * 1000) + "ms jitter=" + (int)(RoundTripJitterSeconds * 1000) + "ms";
            if (Mode == SessionMode.Host)
                text += " players=[" + string.Join(", ", _connToPlayer.Values.Select(p => { double r = RoundTripFor(p.Id); return p.Name + " " + (r < 0 ? "?" : (int)(r * 1000) + "ms"); }).ToArray()) + "]";
            text += " settle-window=" + SettleWindow.ToString("0.0", inv) + "s";
            if (Mode == SessionMode.Client)
                text += " clock-offset=" + (GameClockKnown ? GameClockOffsetSeconds.ToString("+0.00;-0.00;0.00", inv) + "s" : "unknown")
                      + " unsettled-last=" + LastUnsettledSkipped + " unsettled-total=" + UnsettledSkippedTotal + " snapshots-out-of-order=" + SnapshotsOutOfOrder;
            Clickfeel clicks = Clickfeel.Current;   // #472: click-to-start delay of this copy's own orders
            if (clicks != null && clicks.Orders > 0) text += " click-delay=[" + clicks.DelayText(20) + "; " + clicks.Counters() + "]";
            return text;
        }
    }
}

namespace KingmakerCoop
{
    /// <summary>
    /// The parts of one many-part message that are kept until they can be applied (#34: the host's "loot.all" parts
    /// that arrive while a loot window is open). Each part number is kept once (a part sent again replaces the older
    /// copy), and they come out in part order. Game-free.
    /// </summary>
    public sealed class HeldParts
    {
        public const int Max = 64;   // far more than an area's loot list needs; beyond it a part is refused and counted
        readonly SortedDictionary<int, Dictionary<string, string>> _parts = new SortedDictionary<int, Dictionary<string, string>>();
        public int Count { get { return _parts.Count; } }
        public int Replaced, Refused;

        /// <summary>Keep this part (its number is the "part" value; one without a number counts as part 0). False: full, not kept.</summary>
        public bool Hold(Dictionary<string, string> part)
        {
            if (part == null) return false;
            string text; int n;
            if (!part.TryGetValue("part", out text) || !int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n)) n = 0;
            if (_parts.ContainsKey(n)) Replaced++;
            else if (_parts.Count >= Max) { Refused++; return false; }
            _parts[n] = part;
            return true;
        }

        /// <summary>Every kept part, lowest part number first; nothing is kept afterwards.</summary>
        public List<Dictionary<string, string>> Release()
        {
            var all = new List<Dictionary<string, string>>(_parts.Values);
            _parts.Clear();
            return all;
        }

        public void Clear() { _parts.Clear(); }
    }

    /// <summary>Smoothed round trip and its variation, as TCP does it (RFC 6298 weights). Game-free (thread "time").</summary>
    public class RttMeter
    {
        public int Samples { get; private set; }
        public double Smoothed { get; private set; }
        public double Jitter { get; private set; }
        public double Last { get; private set; }

        public void Add(double sample)
        {
            if (double.IsNaN(sample) || double.IsInfinity(sample) || sample < -0.05 || sample > 30) return;   // clocks read a frame apart, or nonsense
            sample = Math.Max(0, sample);
            Last = sample;
            if (Samples == 0) { Smoothed = sample; Jitter = sample / 2; }
            else { Jitter = 0.75 * Jitter + 0.25 * Math.Abs(Smoothed - sample); Smoothed = 0.875 * Smoothed + 0.125 * sample; }
            Samples++;
        }
    }

    /// <summary>
    /// Client: this copy's game clock against the host's, from the host's stamps on its snapshots. A reading counts
    /// only when both clocks ran at about the same rate since the last one (not while one side is paused, loading or
    /// in another mode); the offset is the median of the latest Window readings. Game-free (thread "time").
    /// </summary>
    public class GameClockEstimator
    {
        public int Window = 9, MinSamples = 5;
        readonly List<double> _samples = new List<double>();
        double _hostT = double.NaN, _hostG, _localT, _localG;

        public void Reset() { _samples.Clear(); _hostT = double.NaN; }
        public bool Known { get { return _samples.Count >= MinSamples; } }
        public int Count { get { return _samples.Count; } }

        public double Offset
        {
            get
            {
                if (_samples.Count == 0) return 0;
                var sorted = _samples.OrderBy(x => x).ToList();
                int n = sorted.Count;
                return n % 2 == 1 ? sorted[n / 2] : (sorted[n / 2 - 1] + sorted[n / 2]) / 2;
            }
        }

        /// <param name="hostT">Host's session clock when it made the snapshot (s).</param>
        /// <param name="hostG">Host's game clock then (s).</param>
        /// <param name="localT">This copy's session clock on arrival (s).</param>
        /// <param name="localG">This copy's game clock on arrival (s).</param>
        /// <param name="oneWay">How old the snapshot is on arrival (half the round trip).</param>
        public void Add(double hostT, double hostG, double localT, double localG, double oneWay)
        {
            bool first = double.IsNaN(_hostT);
            double dtH = hostT - _hostT, dtL = localT - _localT, rateH = 0, rateL = 0;
            if (!first) { rateH = (hostG - _hostG) / dtH; rateL = (localG - _localG) / dtL; }
            bool ordered = first || (dtH > 0 && dtL > 0);
            if (ordered) { _hostT = hostT; _hostG = hostG; _localT = localT; _localG = localG; }
            if (first || !ordered) return;
            if (rateH < -0.01 || rateL < -0.01 || rateH > 5 || rateL > 5) { _samples.Clear(); return; }   // a jump (rest, load, travel): start again
            if (Math.Abs(rateH - rateL) > 0.35) return;   // one side paused, loading or in a conversation just now: not a fair reading
            double offset = localG - (hostG + rateH * Math.Max(0, oneWay));
            if (_samples.Count >= MinSamples && Math.Abs(offset - Offset) > 30) _samples.Clear();
            _samples.Add(offset);
            while (_samples.Count > Window) _samples.RemoveAt(0);
        }

        /// <summary>This copy's game clock was moved by this many seconds.</summary>
        public void Shift(double seconds)
        {
            for (int i = 0; i < _samples.Count; i++) _samples[i] += seconds;
            _localG += seconds;
        }
    }

    /// <summary>
    /// Client: how much to move this copy's game clock in one frame so it follows the host's. Only while the clocks
    /// are within MaxSeconds (further behind, up to an hour, ClockJump sets it in one step, #426; beyond that the state check's story.hours repair or the host's save); starts at
    /// StartSeconds apart and stops at StopSeconds. Never backwards: when ahead it only holds back up to AheadRate of
    /// what the clock advanced this frame (it runs at 90% for a while); when behind it adds up to BehindRate.
    /// Game-free (thread "time"), so the tests run the same rule.
    /// </summary>
    public static class ClockFollow
    {
        public const double MaxSeconds = 60, StartSeconds = 0.5, StopSeconds = 0.1, AheadRate = 0.1, BehindRate = 0.2, MaxFrameSeconds = 1;

        /// <param name="offset">This copy minus the host, seconds.</param>
        /// <param name="advanced">How far this copy's game clock moved by itself since the last call, seconds.</param>
        /// <returns>Seconds to add to this copy's game clock now (negative holds it back; never more than AheadRate x advanced).</returns>
        public static double Step(double offset, double advanced, ref bool following)
        {
            if (double.IsNaN(offset) || advanced <= 0 || advanced > MaxFrameSeconds || Math.Abs(offset) > MaxSeconds) { following = false; return 0; }
            double size = Math.Abs(offset);
            if (!following && size < StartSeconds) return 0;
            if (size < StopSeconds) { following = false; return 0; }
            following = true;
            double step = Math.Min(size, advanced * (offset > 0 ? AheadRate : BehindRate));
            return offset > 0 ? -step : step;
        }
    }
}

namespace KingmakerCoop
{
    /// <summary>
    /// What a DLC difference changes for co-op (thread "dlcsave"), as plain text for warnings. Read from the game's code
    /// (2.1.7b): a DLC is switched on per store account (DlcData holds only store ids; that every copy also holds the
    /// DLC's blueprints is likely, not verified); the game locks DLC content where it
    /// checks DlcRoot.DlcData.Enabled: new games of a DLC campaign and the Load menu (SaveInfo.CampaignDLC, DlcRequired),
    /// character creation (races, classes, portraits), spell lists, camp roles, kingdom buildings, and new items
    /// (ItemDlcRestriction swaps a locked item for a stand-in when one is made).
    /// </summary>
    public static class DlcRules
    {
        public static string Effect(string dlc)
        {
            switch (dlc)
            {
                case "Varnhold": return "Varnhold's Lot campaign saves are not loaded";
                case "Endless": return "Beneath the Stolen Lands saves are not loaded";
                case "Tieflings": return "no tiefling race in character creation";
                case "BloodOnCharacter": return "no blood on characters (looks only)";
                default: return "what the game calls DLC '" + dlc + "' is locked";
            }
        }

        /// <summary>One sentence: what differs on the copy that lacks these DLC.</summary>
        public static string Differs(IEnumerable<string> missing)
        {
            var parts = (missing ?? new string[0]).Where(x => !string.IsNullOrEmpty(x)).Distinct().OrderBy(x => x, StringComparer.Ordinal).Select(Effect).ToList();
            if (parts.Count == 0) return "";
            if (parts.All(x => x.EndsWith("(looks only)", StringComparison.Ordinal))) return string.Join("; ", parts.ToArray());
            return string.Join("; ", parts.ToArray()) + "; that DLC's spells, portraits, camp roles and kingdom buildings are locked there, "
                + "and DLC items the host has are copied as they are";
        }
    }

    /// <summary>
    /// Waiting for a co-op save file before old ones are tidied (thread "dlcsave"). The game reports a save as finished
    /// before every part of it is known here (and writes it through a fresh copy of the save asked for), so the file
    /// is looked for after the game has stopped writing: at most once per PollGap seconds, for at most FileLimit
    /// seconds, and the whole wait gives up after WriteLimit seconds of writing. Nothing is ever removed on a give-up.
    /// </summary>
    public class CoopSaveWait
    {
        public enum Step { Idle, Wait, Ready, GiveUp }
        public double WriteLimit = 120, FileLimit = 30, PollGap = 1;
        double _since = -1, _writtenAt = -1, _nextLook;
        public int Looks { get; private set; }
        public string Reason { get; private set; }
        public bool Active { get { return _since >= 0; } }

        public CoopSaveWait() { Reason = ""; }

        public void Begin(double now) { _since = now; _writtenAt = -1; _nextLook = now; Looks = 0; Reason = ""; }
        public void Cancel() { _since = -1; }

        /// <summary>Every frame. writing: the game still writes; look: true once the new file is there (called at most once per PollGap).</summary>
        public Step Poll(double now, bool writing, Func<bool> look)
        {
            if (_since < 0) return Step.Idle;
            if (writing)
            {
                if (now - _since < WriteLimit) return Step.Wait;
                _since = -1;
                Reason = "the game was still writing the co-op save after " + WriteLimit.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " s";
                return Step.GiveUp;
            }
            if (_writtenAt < 0) { _writtenAt = now; _nextLook = now; }
            if (now < _nextLook) return Step.Wait;
            Looks++;
            _nextLook = now + PollGap;
            bool there = false;
            try { there = look != null && look(); } catch (Exception) { there = false; }
            if (there) { _since = -1; return Step.Ready; }
            if (now - _writtenAt < FileLimit) return Step.Wait;
            _since = -1;
            Reason = "the new co-op save was not on disk " + FileLimit.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " s after the game finished writing it (" + Looks + " looks)";
            return Step.GiveUp;
        }
    }

    /// <summary>
    /// Which of this mod's own co-op saves in a player's real saves folder may be removed (thread "leave").
    /// Game-free, so the rules can be tested. Very strict on purpose: an earlier version deleted the mod's saves from
    /// the real folder by mistake. A save is only a candidate if ALL of these hold: it is a manual save; its name is
    /// exactly "Coop sync" or "Coop sync N" (the game's MakeNameUnique adds " N"); its file name is exactly
    /// "Manual_&lt;n&gt;_Coop_sync[_N].zks" (what PrepareSave makes of that name); it lies directly in the given folder; this
    /// mod wrote it down as made by itself; it is neither the save just made nor the save currently loaded.
    /// Nothing is removed unless the save just made and the currently loaded save are both known.
    /// </summary>
    public static class CoopSaveRules
    {
        public const string SaveName = "Coop sync";
        public class Entry { public string Path = ""; public string Name = ""; public bool Manual; public DateTime Time; }

        static readonly System.Text.RegularExpressions.Regex NamePattern = new System.Text.RegularExpressions.Regex(@"^Coop sync( [0-9]{1,5})?$");
        static readonly System.Text.RegularExpressions.Regex FilePattern = new System.Text.RegularExpressions.Regex(@"^Manual_[0-9]{1,6}_Coop_sync(_[0-9]{1,5})?\.zks$");

        public static bool IsOwnName(string name) { return name != null && NamePattern.IsMatch(name); }
        public static bool IsOwnFileName(string fileName) { return fileName != null && FilePattern.IsMatch(fileName); }

        /// <summary>The saves to remove so that, with the one just made, at most keep of the mod's own remain (the loaded one aside).</summary>
        public static List<Entry> ToRemove(IEnumerable<Entry> saves, int keep, string folder, ICollection<string> madeByMod, string justMade, string loaded)
        {
            var none = new List<Entry>();
            string dir = Full(folder), made = Full(justMade), current = Full(loaded);
            if (saves == null || madeByMod == null || dir == null || made == null || current == null) return none;
            keep = Math.Max(1, Math.Min(keep, 1000));
            var ours = new HashSet<string>(madeByMod.Select(Full).Where(p => p != null), StringComparer.OrdinalIgnoreCase);
            if (!ours.Contains(made)) return none;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var candidates = new List<Entry>();
            foreach (Entry e in saves)
            {
                string path = e == null ? null : Full(e.Path);
                if (path == null || !seen.Add(path)) continue;
                if (!e.Manual || !IsOwnName(e.Name) || !IsOwnFileName(Path.GetFileName(path))) continue;
                if (!string.Equals(Full(Path.GetDirectoryName(path)), dir, StringComparison.OrdinalIgnoreCase)) continue;
                if (!ours.Contains(path)) continue;
                if (string.Equals(path, made, StringComparison.OrdinalIgnoreCase) || string.Equals(path, current, StringComparison.OrdinalIgnoreCase)) continue;
                candidates.Add(e);
            }
            return candidates.OrderByDescending(e => e.Time).Skip(keep - 1).ToList();
        }

        /// <summary>The save files this mod has noted as made by itself (one full path per line).</summary>
        public static List<string> ReadMade(string ledger)
        {
            try { string text = SafeFile.Read(ledger); return text == null ? new List<string>() : text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList(); }   // #395
            catch (Exception) { return new List<string>(); }
        }

        /// <summary>Note a save file as made by this mod; entries whose file is gone are dropped from the list.</summary>
        public static void NoteMade(string ledger, string savePath)
        {
            List<string> lines = ReadMade(ledger).Where(File.Exists).ToList();
            string full = Full(savePath);
            if (full != null && !lines.Contains(full, StringComparer.OrdinalIgnoreCase)) lines.Add(full);
            SafeFile.Write(ledger, string.Join("\n", lines.ToArray()) + "\n");   // #395: a failed write keeps the previous list
        }

        static string Full(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try { return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
            catch (Exception) { return null; }
        }
    }

    /// <summary>
    /// Writes a plain zip file without compression ("stored"), so log files can be bundled without
    /// System.IO.Compression, which the game's Mono does not ship. Entries must stay under 4 GB in all.
    /// </summary>
    public static class StoredZip
    {
        static uint[] _table;

        public static uint Crc32(byte[] data)
        {
            if (_table == null)
            {
                var t = new uint[256];
                for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; t[n] = c; }
                _table = t;
            }
            uint crc = 0xFFFFFFFFu;
            foreach (byte b in data) crc = _table[(crc ^ b) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }

        /// <summary>#393: the checksum carried over pieces. Start with 0; the result is the same as Crc32 of all pieces joined.</summary>
        public static uint Crc32(uint crc, byte[] data, int offset, int count)
        {
            if (_table == null) Crc32(new byte[0]);
            uint[] t = _table;
            crc ^= 0xFFFFFFFFu;
            for (int i = offset; i < offset + count; i++) crc = t[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }

        public static void Write(string path, IList<KeyValuePair<string, byte[]>> entries)
        {
            DateTime now = DateTime.Now;
            ushort time = (ushort)((now.Hour << 11) | (now.Minute << 5) | (now.Second / 2));
            ushort date = (ushort)(((Math.Max(now.Year, 1980) - 1980) << 9) | (now.Month << 5) | now.Day);
            var central = new MemoryStream();
            var cw = new BinaryWriter(central);
            string temp = path + ".part";
            using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write))
            using (var w = new BinaryWriter(file))
            {
                foreach (KeyValuePair<string, byte[]> entry in entries)
                {
                    byte[] name = System.Text.Encoding.UTF8.GetBytes(entry.Key.Replace('\\', '/'));
                    byte[] data = entry.Value ?? new byte[0];
                    uint crc = Crc32(data);
                    uint offset = (uint)file.Position;
                    w.Write(0x04034b50u); w.Write((ushort)20); w.Write((ushort)0x0800); w.Write((ushort)0); w.Write(time); w.Write(date);
                    w.Write(crc); w.Write((uint)data.Length); w.Write((uint)data.Length); w.Write((ushort)name.Length); w.Write((ushort)0);
                    w.Write(name); w.Write(data);
                    cw.Write(0x02014b50u); cw.Write((ushort)20); cw.Write((ushort)20); cw.Write((ushort)0x0800); cw.Write((ushort)0); cw.Write(time); cw.Write(date);
                    cw.Write(crc); cw.Write((uint)data.Length); cw.Write((uint)data.Length); cw.Write((ushort)name.Length); cw.Write((ushort)0); cw.Write((ushort)0);
                    cw.Write((ushort)0); cw.Write((ushort)0); cw.Write(0u); cw.Write(offset); cw.Write(name);
                }
                cw.Flush();
                uint centralAt = (uint)file.Position;
                w.Write(central.ToArray());
                w.Write(0x06054b50u); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)entries.Count); w.Write((ushort)entries.Count);
                w.Write((uint)central.Length); w.Write(centralAt); w.Write((ushort)0);
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
        }
    }

    /// <summary>
    /// #393: a stored zip written entry by entry, so no file has to be held in memory: each entry's bytes are written
    /// through the stream Begin returns, and End goes back to put its checksum and size into the local header. Written
    /// to "&lt;path&gt;.part" and moved to the path by Finish; Dispose without Finish deletes the part. Under 4 GB in all.
    /// </summary>
    public sealed class StoredZipWriter : IDisposable
    {
        readonly string _path, _temp;
        readonly FileStream _file;
        readonly MemoryStream _central = new MemoryStream();
        readonly BinaryWriter _cw;
        readonly ushort _time, _date;
        int _count;
        bool _finished;
        Entry _open;

        /// <summary>A write to the file failed: the zip cannot be finished.</summary>
        public bool Broken { get; private set; }
        public bool InEntry { get { return _open != null; } }

        public StoredZipWriter(string path)
        {
            _path = path; _temp = path + ".part";
            DateTime now = DateTime.Now;
            _time = (ushort)((now.Hour << 11) | (now.Minute << 5) | (now.Second / 2));
            _date = (ushort)(((Math.Max(now.Year, 1980) - 1980) << 9) | (now.Month << 5) | now.Day);
            _cw = new BinaryWriter(_central);
            _file = new FileStream(_temp, FileMode.Create, FileAccess.Write);
        }

        sealed class Entry : Stream
        {
            readonly StoredZipWriter _zip;
            public readonly byte[] Name;
            public readonly long Offset;
            public uint Crc;
            public long Written;
            public Entry(StoredZipWriter zip, byte[] name, long offset) { _zip = zip; Name = name; Offset = offset; }
            public override void Write(byte[] buffer, int offset, int count)
            {
                if (_zip._open != this) throw new InvalidOperationException("this zip entry is closed");
                if (Written + count > uint.MaxValue - 1 || _zip._file.Position + count > uint.MaxValue - 1) throw new IOException("the zip would pass 4 GB");
                try { _zip._file.Write(buffer, offset, count); }
                catch (Exception) { _zip.Broken = true; throw; }
                Crc = StoredZip.Crc32(Crc, buffer, offset, count);
                Written += count;
            }
            public override bool CanRead { get { return false; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return true; } }
            public override long Length { get { return Written; } }
            public override long Position { get { return Written; } set { throw new NotSupportedException(); } }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
            public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
            public override void SetLength(long value) { throw new NotSupportedException(); }
        }

        void Put(byte[] b) { try { _file.Write(b, 0, b.Length); } catch (Exception) { Broken = true; throw; } }

        /// <summary>Starts an entry; its bytes go through the stream returned. End it with End before the next.</summary>
        public Stream Begin(string name)
        {
            if (_open != null) End();
            if (Broken || _finished) throw new IOException("the zip cannot take more entries");
            byte[] n = System.Text.Encoding.UTF8.GetBytes((name ?? "").Replace('\\', '/'));
            var e = new Entry(this, n, _file.Position);
            var h = new MemoryStream(30 + n.Length);
            var w = new BinaryWriter(h);
            w.Write(0x04034b50u); w.Write((ushort)20); w.Write((ushort)0x0800); w.Write((ushort)0); w.Write(_time); w.Write(_date);
            w.Write(0u); w.Write(0u); w.Write(0u); w.Write((ushort)n.Length); w.Write((ushort)0); w.Write(n);
            w.Flush();
            Put(h.ToArray());
            _open = e;
            return e;
        }

        /// <summary>Closes the open entry: its checksum and size go into its local header and the central directory.</summary>
        public void End()
        {
            Entry e = _open;
            if (e == null) return;
            _open = null;
            long back = _file.Position;
            var b = new byte[12];
            BitConverter.GetBytes(e.Crc).CopyTo(b, 0); BitConverter.GetBytes((uint)e.Written).CopyTo(b, 4); BitConverter.GetBytes((uint)e.Written).CopyTo(b, 8);
            try { _file.Position = e.Offset + 14; _file.Write(b, 0, 12); _file.Position = back; }
            catch (Exception) { Broken = true; throw; }
            _cw.Write(0x02014b50u); _cw.Write((ushort)20); _cw.Write((ushort)20); _cw.Write((ushort)0x0800); _cw.Write((ushort)0); _cw.Write(_time); _cw.Write(_date);
            _cw.Write(e.Crc); _cw.Write((uint)e.Written); _cw.Write((uint)e.Written); _cw.Write((ushort)e.Name.Length); _cw.Write((ushort)0); _cw.Write((ushort)0);
            _cw.Write((ushort)0); _cw.Write((ushort)0); _cw.Write(0u); _cw.Write((uint)e.Offset); _cw.Write(e.Name);
            _count++;
        }

        /// <summary>Writes the central directory and moves the zip into place.</summary>
        public void Finish()
        {
            End();
            if (Broken) throw new IOException("the zip is broken");
            _cw.Flush();
            uint centralAt = (uint)_file.Position;
            Put(_central.ToArray());
            var t = new MemoryStream(22);
            var w = new BinaryWriter(t);
            w.Write(0x06054b50u); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)_count); w.Write((ushort)_count);
            w.Write((uint)_central.Length); w.Write(centralAt); w.Write((ushort)0);
            w.Flush();
            Put(t.ToArray());
            _file.Dispose();
            _finished = true;
            if (File.Exists(_path)) File.Delete(_path);
            File.Move(_temp, _path);
        }

        public void Dispose()
        {
            try { _file.Dispose(); } catch (Exception) { }
            if (!_finished) try { File.Delete(_temp); } catch (Exception) { }
        }
    }

    /// <summary>
    /// #393: "Save my logs" without holding the files in memory. Each file is copied into the zip in pieces of
    /// <see cref="PieceBytes"/> cut at line ends, so at most about one piece (and its cleaned copy) is in memory at a
    /// time, whatever the files' sizes. Limits: <see cref="MaxFileBytes"/> per file (a longer .log or .txt keeps its
    /// end, from a line start, with a line saying how much was left out; a longer recording is skipped) and
    /// <see cref="MaxTotalBytes"/> in all (files that no longer fit are cut or skipped the same way). Text files and
    /// about.txt go through `clean` (#79, #277: LogScrub.Clean, so no copy keeps player names, the home folder or Steam
    /// IDs); recordings (.bbx) are copied as they are (the recorder hides names itself). When the zip cannot be
    /// written, the same copies go into a folder. Never throws: a failure comes back as the result text.
    /// Game-free (tests/LoopbackTest.cs, LogBundleTest).
    /// </summary>
    public static class LogBundle
    {
        public const long MaxFileBytes = 64L * 1024 * 1024;
        public const long MaxTotalBytes = 512L * 1024 * 1024;
        public const int PieceBytes = 256 * 1024;
        /// <summary>Less room than this left in the total: the file is skipped rather than cut to a stub.</summary>
        public const long MinPartBytes = 64L * 1024;

        public static string Write(string logs, string target, string stamp, IList<KeyValuePair<string, string>> sources, string about, Func<string, string> clean)
        {
            return Write(logs, target, stamp, sources, about, clean, MaxFileBytes, MaxTotalBytes);
        }

        public static string Write(string logs, string target, string stamp, IList<KeyValuePair<string, string>> sources, string about, Func<string, string> clean, long maxFile, long maxTotal)
        {
            try
            {
                Directory.CreateDirectory(logs);
                string zipFailed;
                try
                {
                    using (var zip = new StoredZipWriter(target))
                    {
                        string notes = CopyAll(sources, about, clean, maxFile, maxTotal, name => zip.Begin(name), s => zip.End(), () => zip.Broken);
                        Stream a = zip.Begin("about.txt");
                        byte[] text = System.Text.Encoding.UTF8.GetBytes(Clean(clean, notes));
                        a.Write(text, 0, text.Length);
                        zip.Finish();
                    }
                    long zipBytes = 0;
                    try { zipBytes = new FileInfo(target).Length; } catch (Exception) { }
                    return target + " (" + SizeText(zipBytes) + ")";
                }
                catch (Exception ex) { zipFailed = ex.Message; }
                // No zip: a folder of plain copies instead, under the same limits.
                string folder = Path.Combine(logs, "coop-logs-" + stamp);
                Directory.CreateDirectory(folder);
                Func<string, Stream> open = name => new FileStream(Path.Combine(folder, name.Replace('/', '_')), FileMode.Create, FileAccess.Write);
                string fnotes = CopyAll(sources, about, clean, maxFile, maxTotal, open, s => s.Dispose(), () => false);
                File.WriteAllText(Path.Combine(folder, "about.txt"), Clean(clean, fnotes));
                return folder + " (a folder: the zip failed - " + zipFailed + ")";
            }
            catch (Exception ex) { return "Could not save the logs: " + ex.Message; }
        }

        static string Clean(Func<string, string> clean, string text) { return clean == null ? text : clean(text); }

        static string CopyAll(IList<KeyValuePair<string, string>> sources, string about, Func<string, string> clean, long maxFile, long maxTotal,
            Func<string, Stream> begin, Action<Stream> end, Func<bool> broken)
        {
            var notes = new System.Text.StringBuilder(about ?? "");
            notes.AppendLine().AppendLine("Files:");
            long total = 0;
            foreach (KeyValuePair<string, string> s in sources ?? new List<KeyValuePair<string, string>>())
            {
                Stream into = null;
                try
                {
                    long size = new FileInfo(s.Value).Length;
                    string ext = Path.GetExtension(s.Key ?? "").ToLowerInvariant();
                    bool text = ext == ".log" || ext == ".txt";
                    long room = Math.Min(maxFile, maxTotal - total);
                    if (size > room && (!text || room < Math.Min(MinPartBytes, size)))
                    {
                        notes.AppendLine("  " + s.Key + " <- " + s.Value + ": skipped, " + size + " bytes is too large" + (room < maxFile ? " (the bundle's limit of " + maxTotal + " bytes is reached)" : ""));
                        continue;
                    }
                    into = begin(s.Key);
                    long dropped;
                    long written = CopyOne(s.Value, into, size, room, text ? clean : null, text, out dropped);
                    end(into); into = null;
                    total += written;
                    notes.AppendLine("  " + s.Key + " <- " + s.Value + " (" + written + " bytes" + (dropped > 0 ? "; the first " + dropped + " bytes left out, the end kept" : "") + ")");
                }
                catch (Exception ex)
                {
                    if (broken()) throw;
                    if (into != null) try { end(into); } catch (Exception) { if (broken()) throw; }
                    notes.AppendLine("  " + s.Key + " <- " + s.Value + ": could not be read (" + ex.Message + ")");
                }
            }
            return notes.ToString();
        }

        /// <summary>Copies at most `room` bytes of the file's first `size` (its end when it is longer), cleaning text piece by piece. Returns the bytes written.</summary>
        static long CopyOne(string path, Stream into, long size, long room, Func<string, string> clean, bool text, out long dropped)
        {
            var utf8 = new System.Text.UTF8Encoding(false);
            long written = 0;
            dropped = 0;
            using (var from = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096))
            {
                long start = size > room ? size - room : 0;
                long remaining = size - start;
                if (start > 0)
                {
                    from.Position = start;
                    dropped = start;
                }
                var buf = new byte[PieceBytes];
                int have = 0;
                bool first = true;
                while (true)
                {
                    int n = 1;
                    while (have < buf.Length && remaining > 0 && (n = from.Read(buf, have, (int)Math.Min(buf.Length - have, remaining))) > 0) { have += n; remaining -= n; }
                    bool last = remaining <= 0 || n <= 0;
                    if (have == 0) break;
                    int cut = have;
                    if (!last && text) { int nl = Array.LastIndexOf(buf, (byte)'\n', have - 1, have); if (nl >= 0) cut = nl + 1; }
                    int skip = 0;
                    if (first && start > 0 && text)
                    {
                        int nl0 = Array.IndexOf(buf, (byte)'\n', 0, cut);
                        if (nl0 >= 0 && nl0 + 1 < cut) { skip = nl0 + 1; dropped += skip; }
                        byte[] head = utf8.GetBytes("(the first " + dropped + " bytes of this " + size + "-byte file were left out by Save my logs; the end is kept)\n");
                        into.Write(head, 0, head.Length); written += head.Length;
                    }
                    first = false;
                    if (clean != null)
                    {
                        string piece = utf8.GetString(buf, skip, cut - skip);
                        string cleaned = clean(piece);
                        if (ReferenceEquals(cleaned, piece) || cleaned == piece) { into.Write(buf, skip, cut - skip); written += cut - skip; }
                        else { byte[] b = utf8.GetBytes(cleaned ?? ""); into.Write(b, 0, b.Length); written += b.Length; }
                    }
                    else { into.Write(buf, skip, cut - skip); written += cut - skip; }
                    Buffer.BlockCopy(buf, cut, buf, 0, have - cut);
                    have -= cut;
                    if (last && have == 0) break;
                }
            }
            return written;
        }

        /// <summary>"3.4 MB", "820 KB": the zip's size for the mod window (issue #3).</summary>
        public static string SizeText(long bytes)
        {
            if (bytes >= 1024L * 1024) return (bytes / (1024.0 * 1024)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB";
            return Math.Max(1L, (bytes + 1023) / 1024) + " KB";
        }
    }

    /// <summary>
    /// Rules for copying custom portraits (thread "portraits"): a player-made portrait is a folder of three images
    /// under the game's Portraits folder, named by a short id ("0001", "0002": the game numbers them itself, so the
    /// same id on two computers is often a different picture). The folders are compared by content (SHA-1), sent in
    /// base64 chunks, and written on the other computer only into a folder that does not exist yet; nothing that is
    /// already there is ever overwritten. No game types here, so the tests can check the rules.
    /// </summary>
    public static class PortraitRules
    {
        public const int MaxFileBytes = 5 * 1024 * 1024;
        /// <summary>Base64 characters per message: with the other values a message stays under ~60 KB.</summary>
        public const int ChunkChars = 48000;
        public const int MaxParts = (((MaxFileBytes + 2) / 3) * 4 + ChunkChars - 1) / ChunkChars;
        /// <summary>The three images of a portrait, in this order. Each copy maps them to its own game's file names.</summary>
        public static readonly string[] Kinds = { "small", "medium", "big" };
        /// <summary>Folder name prefix for a portrait stored under a new id because its own id was taken here.</summary>
        public const string CoopPrefix = "coop-";

        static readonly System.Text.RegularExpressions.Regex IdPattern = new System.Text.RegularExpressions.Regex(@"^[A-Za-z0-9][A-Za-z0-9_-]{0,63}$");
        static readonly System.Text.RegularExpressions.Regex FilePattern = new System.Text.RegularExpressions.Regex(@"^[A-Za-z0-9_][A-Za-z0-9_ -]{0,39}\.(png|jpg|jpeg)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        static readonly System.Text.RegularExpressions.Regex HashPattern = new System.Text.RegularExpressions.Regex(@"^[0-9a-f]{40}$");

        /// <summary>A portrait id that is safe as one folder name: letters, digits, '-' and '_' only, 1 to 64 characters.</summary>
        public static bool IsSafeId(string id) { return id != null && IdPattern.IsMatch(id); }
        /// <summary>The game's own image file names (from its settings) must look like "Small.png".</summary>
        public static bool IsSafeFileName(string name) { return name != null && FilePattern.IsMatch(name); }
        public static bool IsHash(string h) { return h != null && HashPattern.IsMatch(h); }
        public static int KindIndex(string kind) { return Array.IndexOf(Kinds, kind); }

        /// <summary>PNG or JPEG by its first bytes, and not larger than MaxFileBytes.</summary>
        public static bool LooksLikeImage(byte[] data)
        {
            if (data == null || data.Length < 8 || data.Length > MaxFileBytes) return false;
            bool png = data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47 && data[4] == 0x0D && data[5] == 0x0A && data[6] == 0x1A && data[7] == 0x0A;
            bool jpg = data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF;
            return png || jpg;
        }

        public static string Sha1(byte[] data)
        {
            using (var sha = System.Security.Cryptography.SHA1.Create())
                return string.Concat(sha.ComputeHash(data ?? new byte[0]).Select(b => b.ToString("x2")).ToArray());
        }

        /// <summary>The hash of a whole portrait from the hashes of its three files, in the order of Kinds.</summary>
        public static string SetHash(IList<string> fileHashes)
        {
            if (fileHashes == null || fileHashes.Count != Kinds.Length || fileHashes.Any(h => !IsHash(h))) return null;
            return Sha1(System.Text.Encoding.ASCII.GetBytes(string.Join("|", fileHashes.ToArray())));
        }

        /// <summary>The id a portrait is stored under when its own id is taken here by a different picture.</summary>
        public static string CoopId(string setHash) { return IsHash(setHash) ? CoopPrefix + setHash.Substring(0, 12) : null; }

        /// <summary>The base64 chunks of one file.</summary>
        public static List<string> Split(byte[] data)
        {
            string all = Convert.ToBase64String(data ?? new byte[0]);
            var parts = new List<string>();
            for (int i = 0; i < all.Length; i += ChunkChars) parts.Add(all.Substring(i, Math.Min(ChunkChars, all.Length - i)));
            if (parts.Count == 0) parts.Add("");
            return parts;
        }

        /// <summary>How many chunks a file of this size takes.</summary>
        public static int PartsFor(int size) { return size <= 0 ? 1 : (((size + 2) / 3) * 4 + ChunkChars - 1) / ChunkChars; }

        /// <summary>The full path of a portrait's folder directly under root, or null if the id is unsafe or the path leaves root.</summary>
        public static string FolderFor(string root, string id)
        {
            if (string.IsNullOrEmpty(root) || !IsSafeId(id)) return null;
            try
            {
                string full = Path.GetFullPath(Path.Combine(root, id));
                string parent = Path.GetDirectoryName(full);
                string top = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                return parent != null && string.Equals(parent.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), top, StringComparison.Ordinal) && Path.GetFileName(full) == id ? full : null;
            }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// Where a received portrait goes. Its own id when no folder of that name exists here, or one exists with the same
        /// picture (write = false); otherwise the coop-&lt;hash&gt; id, likewise. Null when even that is taken by a different
        /// picture. hashOf gives the content hash of an existing folder here (null if it is not a complete portrait).
        /// </summary>
        public static string ChooseFolder(string wantedId, string setHash, Func<string, bool> exists, Func<string, string> hashOf, out bool write)
        {
            write = false;
            if (!IsHash(setHash)) return null;
            foreach (string id in new[] { IsSafeId(wantedId) ? wantedId : null, CoopId(setHash) })
            {
                if (id == null) continue;
                if (!exists(id)) { write = true; return id; }
                if (hashOf(id) == setHash) return id;
            }
            return null;
        }

        /// <summary>
        /// Writes the three images into a new folder root/id. Refuses when the folder already exists; files are created
        /// with CreateNew (never replacing one); on any failure the files written here are removed again. Null when done,
        /// else why not.
        /// </summary>
        public static string WriteSet(string root, string id, IList<string> fileNames, IList<byte[]> files)
        {
            string folder = FolderFor(root, id);
            if (folder == null) return "unsafe portrait id '" + id + "'";
            if (fileNames == null || files == null || fileNames.Count != Kinds.Length || files.Count != Kinds.Length) return "three images are needed";
            for (int i = 0; i < Kinds.Length; i++)
            {
                if (!IsSafeFileName(fileNames[i])) return "unexpected file name '" + fileNames[i] + "'";
                if (!LooksLikeImage(files[i])) return "the " + Kinds[i] + " image is not a PNG or JPEG of at most " + (MaxFileBytes >> 20) + " MB";
            }
            if (fileNames.Distinct(StringComparer.OrdinalIgnoreCase).Count() != Kinds.Length) return "the file names repeat";
            if (Directory.Exists(folder) || File.Exists(folder)) return "a folder '" + id + "' already exists";
            var written = new List<string>();
            try
            {
                Directory.CreateDirectory(Path.GetFullPath(root));
                Directory.CreateDirectory(folder);
                for (int i = 0; i < Kinds.Length; i++)
                {
                    string file = Path.Combine(folder, fileNames[i]);
                    using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        written.Add(file);
                        stream.Write(files[i], 0, files[i].Length);
                    }
                }
                return null;
            }
            catch (Exception ex)
            {
                foreach (string file in written) { try { File.Delete(file); } catch (Exception) { } }
                try { if (Directory.Exists(folder) && !Directory.GetFileSystemEntries(folder).Any()) Directory.Delete(folder, false); } catch (Exception) { }
                return "could not write: " + ex.Message;
            }
        }

        /// <summary>
        /// Collects the chunks of portraits this copy asked for. Only sets added with Expect are taken; each file is
        /// checked against its declared size and hash, and the set against its hash, before Take hands it out.
        /// </summary>
        public class Assembler
        {
            public const int MaxSets = 8;
            class Part { public int Size = -1; public string Hash; public string[] Chunks; public byte[] Data; }
            readonly Dictionary<string, Part[]> _sets = new Dictionary<string, Part[]>();

            public int Count { get { return _sets.Count; } }
            public bool Expects(string setHash) { return setHash != null && _sets.ContainsKey(setHash); }

            public bool Expect(string setHash)
            {
                if (!IsHash(setHash)) return false;
                if (_sets.ContainsKey(setHash)) return true;
                if (_sets.Count >= MaxSets) return false;
                _sets[setHash] = new Part[Kinds.Length];
                return true;
            }

            public void Drop(string setHash) { if (setHash != null) _sets.Remove(setHash); }
            public void Clear() { _sets.Clear(); }

            /// <summary>Adds one chunk. Returns null when taken (or a harmless repeat), else why it was refused.</summary>
            public string Add(string setHash, string kind, int part, int parts, int size, string fileHash, string chunk)
            {
                Part[] set;
                if (setHash == null || !_sets.TryGetValue(setHash, out set)) return "not asked for";
                int k = KindIndex(kind);
                if (k < 0) return "unknown image kind";
                if (size <= 0 || size > MaxFileBytes) return "size out of range";
                if (parts != PartsFor(size) || parts > MaxParts || part < 0 || part >= parts) return "bad chunk numbers";
                if (!IsHash(fileHash)) return "bad file hash";
                if (chunk == null || chunk.Length > ChunkChars) return "chunk too long";
                Part p = set[k];
                if (p == null) set[k] = p = new Part { Size = size, Hash = fileHash, Chunks = new string[parts] };
                if (p.Data != null) return null;
                if (p.Size != size || p.Hash != fileHash || p.Chunks.Length != parts) return "does not match earlier chunks";
                if (p.Chunks[part] != null) return null;
                p.Chunks[part] = chunk;
                if (p.Chunks.Any(c => c == null)) return null;
                byte[] data;
                try { data = Convert.FromBase64String(string.Concat(p.Chunks)); }
                catch (FormatException) { set[k] = null; return "not base64"; }
                if (data.Length != size || Sha1(data) != fileHash || !LooksLikeImage(data)) { set[k] = null; return "the image does not match its size or hash, or is not a PNG or JPEG"; }
                p.Data = data; p.Chunks = null;
                return null;
            }

            /// <summary>The three images once all are in and the set matches its hash (the set is then forgotten); else null.</summary>
            public byte[][] Take(string setHash)
            {
                Part[] set;
                if (setHash == null || !_sets.TryGetValue(setHash, out set) || set.Any(p => p == null || p.Data == null)) return null;
                if (SetHash(set.Select(p => p.Hash).ToList()) != setHash) { _sets[setHash] = new Part[Kinds.Length]; return null; }
                _sets.Remove(setHash);
                return set.Select(p => p.Data).ToArray();
            }
        }
    }
}

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "recover": a large set of named values cut into game messages of a bounded size, and put together again
    /// on the other side. A value too long for one message is cut into pieces too. Game-free, so it can be tested.
    /// Reserved keys: "bulk.id", "bulk.part", "bulk.of", and any key holding the character U+0001.
    /// </summary>
    public static class Bulk
    {
        const char Cut = '\u0001';

        static int Bytes(string s) { return System.Text.Encoding.UTF8.GetByteCount(s ?? "") + 5; }

        public static List<Dictionary<string, string>> Split(Dictionary<string, string> values, string id, int maxBytes, int maxValues)
        {
            int pieceChars = Math.Max(16, maxBytes / 4);   // a character is at most 3 bytes in UTF-8 (4 for a pair, cut never splits one)
            var items = new List<KeyValuePair<string, string>>();
            foreach (var kv in values)
            {
                string v = kv.Value ?? "";
                if (Bytes(kv.Key) + Bytes(v) <= maxBytes / 2) { items.Add(new KeyValuePair<string, string>(kv.Key, v)); continue; }
                int n = 0;
                for (int at = 0; at < v.Length; n++)
                {
                    int len = Math.Min(pieceChars, v.Length - at);
                    if (at + len < v.Length && char.IsHighSurrogate(v[at + len - 1])) len--;
                    items.Add(new KeyValuePair<string, string>(kv.Key + Cut + n.ToString(System.Globalization.CultureInfo.InvariantCulture), v.Substring(at, len)));
                    at += len;
                }
                items.Add(new KeyValuePair<string, string>(kv.Key + Cut + "n", n.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            }
            var parts = new List<Dictionary<string, string>>();
            var part = new Dictionary<string, string>();
            int size = 0;
            foreach (var kv in items)
            {
                int b = Bytes(kv.Key) + Bytes(kv.Value);
                if (part.Count > 0 && (size + b > maxBytes || part.Count >= maxValues - 3)) { parts.Add(part); part = new Dictionary<string, string>(); size = 0; }
                part[kv.Key] = kv.Value; size += b;
            }
            parts.Add(part);
            for (int i = 0; i < parts.Count; i++)
            {
                parts[i]["bulk.id"] = id;
                parts[i]["bulk.part"] = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                parts[i]["bulk.of"] = parts.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            return parts;
        }

        /// <summary>Collects parts per sender. A set that never completes is dropped after two minutes.</summary>
        public class Assembler
        {
            class Pending { public double Started; public int Of; public long Size; public readonly Dictionary<int, Dictionary<string, string>> Parts = new Dictionary<int, Dictionary<string, string>>(); }
            readonly Dictionary<string, Pending> _pending = new Dictionary<string, Pending>();
            const double KeepSeconds = 120;
            const long MaxBytes = 64L * 1024 * 1024;

            public void Clear() { _pending.Clear(); }

            /// <summary>One message in; the whole set when it is complete (a message that is not a part comes straight back), else null.</summary>
            public Dictionary<string, string> Add(string from, Dictionary<string, string> part, double now)
            {
                string id, ps, ofs;
                if (part == null || !part.TryGetValue("bulk.id", out id)) return part;
                int index, of;
                if (!part.TryGetValue("bulk.part", out ps) || !part.TryGetValue("bulk.of", out ofs)
                    || !int.TryParse(ps, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out index)
                    || !int.TryParse(ofs, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out of)
                    || of < 1 || of > 20000 || index < 0 || index >= of) return null;
                foreach (string stale in _pending.Where(kv => now - kv.Value.Started > KeepSeconds).Select(kv => kv.Key).ToList()) _pending.Remove(stale);
                string key = from + "|" + id;
                Pending p;
                if (!_pending.TryGetValue(key, out p) || p.Of != of) { p = new Pending { Started = now, Of = of }; _pending[key] = p; }
                foreach (var kv in part) p.Size += (kv.Key.Length + (kv.Value ?? "").Length) * 2;
                if (_pending.Values.Sum(x => x.Size) > MaxBytes) { _pending.Clear(); return null; }
                p.Parts[index] = part;
                if (p.Parts.Count < of) return null;
                _pending.Remove(key);

                var merged = new Dictionary<string, string>();
                var pieces = new Dictionary<string, SortedDictionary<int, string>>();
                var counts = new Dictionary<string, int>();
                for (int i = 0; i < of; i++)
                    foreach (var kv in p.Parts[i])
                    {
                        if (kv.Key == "bulk.id" || kv.Key == "bulk.part" || kv.Key == "bulk.of") continue;
                        int cut = kv.Key.LastIndexOf(Cut);
                        if (cut < 0) { merged[kv.Key] = kv.Value; continue; }
                        string name = kv.Key.Substring(0, cut), tail = kv.Key.Substring(cut + 1);
                        int n;
                        if (tail == "n") { if (int.TryParse(kv.Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n)) counts[name] = n; continue; }
                        if (!int.TryParse(tail, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n)) continue;
                        SortedDictionary<int, string> list;
                        if (!pieces.TryGetValue(name, out list)) pieces[name] = list = new SortedDictionary<int, string>();
                        list[n] = kv.Value;
                    }
                foreach (var kv in pieces)
                {
                    int want;
                    if (!counts.TryGetValue(kv.Key, out want) || kv.Value.Count != want) continue;   // incomplete value: left out
                    merged[kv.Key] = string.Concat(kv.Value.Values.ToArray());
                }
                return merged;
            }
        }
    }
}

namespace KingmakerCoop
{
    /// <summary>
    /// Where one peer of a session stands (thread "phases"). A client has one phase for itself; the host has its own
    /// (Hosting, HostLoading) and one for each player as the host sees them (Joining, SendingSave, PlayerLoading, or
    /// what the player last reported). Game-free.
    /// </summary>
    public enum SessionPhase
    {
        /// <summary>No session.</summary>
        Offline,
        /// <summary>Client: the connection is being made.</summary>
        Connecting,
        /// <summary>Client: connected, the host has not let this player in yet (orders still run here; nothing is sent).</summary>
        AwaitingWelcome,
        /// <summary>Client: let in, but not in a game (the main menu or a loading screen): waiting for the host's save.</summary>
        AtMenuWaitingForSave,
        /// <summary>Client: the host's save is arriving.</summary>
        ReceivingSave,
        /// <summary>Client: the host's save was handed to the game to load; not back in the game yet.</summary>
        LoadingHostSave,
        /// <summary>Client: in a game, but not in the host's area: corrections wait for the host's save.</summary>
        OtherArea,
        /// <summary>Client: just arrived in the game; no story request for a few seconds.</summary>
        Settling,
        /// <summary>Client: playing along with the host (whether every value matches is the state check's business).</summary>
        InStep,
        /// <summary>Client: a conversation or cutscene is running; the host drives it.</summary>
        StoryBusy,
        /// <summary>Client: asked the host for the detail to correct a story difference in place.</summary>
        Repairing,
        /// <summary>Client: asked the host for its full current state (catch-up) or is checking whether that was enough.</summary>
        CatchingUp,
        /// <summary>Client: asked the host for a fresh save; waiting for it.</summary>
        Resyncing,
        /// <summary>Client: lost the host and trying to get back (between attempts, or an attempt not answered yet).</summary>
        Reconnecting,
        /// <summary>The session is being stopped (passes into Offline or Reconnecting at once).</summary>
        Leaving,
        /// <summary>Host: hosting, in the game.</summary>
        Hosting,
        /// <summary>Host: hosting, not in a game (main menu or a loading screen).</summary>
        HostLoading,
        /// <summary>Host's view of a player: joined from the menu or another area; a save is due for them.</summary>
        Joining,
        /// <summary>Host's view of a player: a save is on its way to them.</summary>
        SendingSave,
        /// <summary>Host's view of a player: loading (the save sent, or their keep-alive says so), or at the menu.</summary>
        PlayerLoading
    }

    /// <summary>The transition table and the groups of phases the session and the bot ask about (thread "phases").</summary>
    public static class PhaseRules
    {
        /// <summary>Client phases after the host let the player in.</summary>
        public static bool IsJoined(SessionPhase p)
        {
            switch (p)
            {
                case SessionPhase.AtMenuWaitingForSave: case SessionPhase.ReceivingSave: case SessionPhase.LoadingHostSave: case SessionPhase.OtherArea:
                case SessionPhase.Settling: case SessionPhase.InStep: case SessionPhase.StoryBusy: case SessionPhase.Repairing:
                case SessionPhase.CatchingUp: case SessionPhase.Resyncing:
                    return true;
                default: return false;
            }
        }

        /// <summary>Client phases before the host let the player in: orders run here, nothing goes to the host.</summary>
        public static bool IsJoining(SessionPhase p) { return p == SessionPhase.Connecting || p == SessionPhase.AwaitingWelcome || p == SessionPhase.Reconnecting; }

        /// <summary>Client phases that wait for the host's save to load (the light says "loading").</summary>
        public static bool IsLoading(SessionPhase p) { return p == SessionPhase.ReceivingSave || p == SessionPhase.LoadingHostSave || p == SessionPhase.AtMenuWaitingForSave; }

        /// <summary>Client phases inside a game in the host's area.</summary>
        public static bool IsPlaying(SessionPhase p)
        {
            return p == SessionPhase.Settling || p == SessionPhase.InStep || p == SessionPhase.StoryBusy || p == SessionPhase.Repairing || p == SessionPhase.CatchingUp || p == SessionPhase.Resyncing;
        }

        /// <summary>Host's view of a player who cannot take part in a test step now (no save yet, a save on its way, loading).</summary>
        public static bool IsPlayerBusyLoading(SessionPhase p) { return p == SessionPhase.Joining || p == SessionPhase.SendingSave || p == SessionPhase.PlayerLoading; }

        /// <summary>
        /// Whether a change of phase can happen when the session works as designed. hostView: the host's view of a player.
        /// An impossible change is logged as a warning and counted; the phase still follows what the session does.
        /// </summary>
        public static bool Allowed(SessionPhase from, SessionPhase to, bool hostView)
        {
            if (from == to) return true;
            if (hostView)
            {
                if (from == SessionPhase.Leaving) return false;                      // a player who left is gone
                if (to == SessionPhase.Joining) return from == SessionPhase.Offline;  // joining only happens once per connection
                if (to == SessionPhase.Offline) return false;                         // players go through Leaving
                if (from == SessionPhase.Joining)                                     // joining ends with a save, or with the player playing in the host's area
                    return to == SessionPhase.SendingSave || to == SessionPhase.Leaving || IsPlaying(to);
                return to == SessionPhase.Leaving || to == SessionPhase.SendingSave || to == SessionPhase.PlayerLoading || to == SessionPhase.OtherArea || IsPlaying(to);
            }
            switch (from)
            {
                case SessionPhase.Offline:
                    return to == SessionPhase.Connecting || to == SessionPhase.Reconnecting || to == SessionPhase.Hosting || to == SessionPhase.HostLoading;
                case SessionPhase.Connecting:
                    return to == SessionPhase.AwaitingWelcome || to == SessionPhase.Leaving;
                case SessionPhase.AwaitingWelcome:   // let in: wherever this copy is; nothing is asked or received before
                    return to == SessionPhase.Leaving || to == SessionPhase.AtMenuWaitingForSave || to == SessionPhase.OtherArea || to == SessionPhase.InStep || to == SessionPhase.StoryBusy;
                case SessionPhase.Reconnecting:
                    return to == SessionPhase.Offline || to == SessionPhase.Connecting || to == SessionPhase.Leaving || to == SessionPhase.Hosting || to == SessionPhase.HostLoading
                        || to == SessionPhase.AtMenuWaitingForSave || to == SessionPhase.OtherArea || to == SessionPhase.InStep || to == SessionPhase.StoryBusy;
                case SessionPhase.Leaving:
                    return to == SessionPhase.Offline || to == SessionPhase.Reconnecting;
                case SessionPhase.Hosting:
                case SessionPhase.HostLoading:
                    return to == SessionPhase.Hosting || to == SessionPhase.HostLoading || to == SessionPhase.Leaving;
            }
            if (!IsJoined(from)) return false;                  // Joining, SendingSave, PlayerLoading are the host's view only
            if (to == SessionPhase.Leaving) return true;
            if (!IsJoined(to)) return false;                    // back to joining only through Leaving
            if (to == SessionPhase.LoadingHostSave) return from == SessionPhase.ReceivingSave;   // a load always follows a received save
            if (to == SessionPhase.Settling) return from != SessionPhase.InStep;                // settling only after coming into the game
            if (to == SessionPhase.InStep) return from != SessionPhase.AtMenuWaitingForSave;    // arriving always settles first
            return true;
        }

        /// <summary>A phase by name, any letter case. False for an unknown name.</summary>
        public static bool TryParse(string name, out SessionPhase phase)
        {
            phase = SessionPhase.Offline;
            if (string.IsNullOrEmpty(name)) return false;
            foreach (SessionPhase p in Enum.GetValues(typeof(SessionPhase)))
                if (string.Equals(p.ToString(), name.Trim(), StringComparison.OrdinalIgnoreCase)) { phase = p; return true; }
            return false;
        }
    }

    /// <summary>Keeps the phase log readable: each kind of line at most once per GapSeconds, at most Budget lines per GapSeconds in all.</summary>
    public class PhaseLogGate
    {
        public double GapSeconds = 10;
        public int Budget = 20;
        readonly Dictionary<string, double> _last = new Dictionary<string, double>();
        readonly Dictionary<string, int> _held = new Dictionary<string, int>();
        readonly List<double> _recent = new List<double>();
        int _heldAll;

        /// <summary>True if a line of this kind may be written now; held says how many like it were not written since the last one.</summary>
        public bool Allow(string key, double now, out int held)
        {
            held = 0;
            double at;
            _recent.RemoveAll(t => now - t >= GapSeconds || t > now);
            bool kindOk = !_last.TryGetValue(key, out at) || now - at >= GapSeconds || now < at;
            if (!kindOk || _recent.Count >= Budget)
            {
                int n; _held.TryGetValue(key, out n); _held[key] = n + 1;
                if (kindOk) _heldAll++;
                return false;
            }
            _last[key] = now; _recent.Add(now);
            _held.TryGetValue(key, out held); _held.Remove(key);
            held += _heldAll; _heldAll = 0;
            if (_last.Count > 400) _last.Clear();
            return true;
        }
    }

    /// <summary>
    /// One peer's phase (thread "phases"). Every change goes through Move, which logs "phase: A -> B (why)"
    /// (rate-limited through a PhaseLogGate), keeps a short history, and logs and counts a change the transition
    /// table calls impossible. Game-free.
    /// </summary>
    public class PhaseMachine
    {
        /// <summary>Impossible changes and phase warnings in this process, over all sessions (for the tests).</summary>
        public static int TotalImpossible, TotalWarnings;
        public static readonly List<string> FirstProblems = new List<string>();
        /// <summary>How often each change ("host view: " for a player) happened in this process (bounded by the number of phase pairs).</summary>
        public static readonly Dictionary<string, int> SeenChanges = new Dictionary<string, int>();
        public const int HistoryLength = 30;

        public readonly string Who;        // "" for this copy; a player's name for the host's view of them
        public readonly bool HostView;
        public SessionPhase Current { get; private set; }
        public double Since { get; private set; }
        public string Why { get; private set; }
        public int Changes { get; private set; }
        public int Impossible { get; private set; }
        /// <summary>The newest changes, oldest first: "12.5 InStep -> StoryBusy (why)", with "!" in front of an impossible one.</summary>
        public readonly List<string> History = new List<string>();

        readonly Action<string> _log;
        readonly PhaseLogGate _gate;

        public PhaseMachine(string who, bool hostView, Action<string> log, PhaseLogGate gate, double now)
        {
            Who = who ?? ""; HostView = hostView; _log = log; _gate = gate ?? new PhaseLogGate();
            Current = SessionPhase.Offline; Since = now; Why = "";
        }

        public static void NoteProblem(string line)
        {
            if (FirstProblems.Count < 20) FirstProblems.Add(line);
        }

        /// <summary>Change to this phase. False when it already was the phase. Impossible changes are made too, and counted.</summary>
        public bool Move(SessionPhase to, string why, double now)
        {
            if (to == Current) return false;
            SessionPhase from = Current;
            bool ok = PhaseRules.Allowed(from, to, HostView);
            why = string.IsNullOrEmpty(why) ? "no reason given" : why;
            Current = to; Since = now; Why = why; Changes++;
            string pair = (HostView ? "host view: " : "") + from + " -> " + to;
            int seen; SeenChanges.TryGetValue(pair, out seen); SeenChanges[pair] = seen + 1;
            string name = Who == "" ? "phase" : "phase of " + Who;
            string line = name + ": " + from + " -> " + to + " (" + why + ")";
            History.Add((ok ? "" : "!") + now.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " " + from + " -> " + to + " (" + why + ")");
            while (History.Count > HistoryLength) History.RemoveAt(0);
            int held;
            if (!ok)
            {
                Impossible++; TotalImpossible++;
                NoteProblem("impossible " + line);
                if (_gate.Allow("!" + Who + "|" + from + "|" + to, now, out held) && _log != null)
                    _log("Co-op: phase warning: impossible change, " + line + (held > 0 ? " [" + held + " more phase lines not shown]" : ""));
                return true;
            }
            if (_gate.Allow(Who + "|" + from + "|" + to, now, out held) && _log != null)
                _log("Co-op: " + line + (held > 0 ? " [" + held + " more phase lines not shown]" : ""));
            return true;
        }
    }

    // ================================================================ switches: an on/off switch per newer system (thread "switches")
    //
    // Each newer part of the mod can be switched off in the mod window while playing, without a new build, and each
    // part falls back to what the mod did before that part existed. The switches are this copy's own (the host and
    // each player keep theirs); some only do anything on a joined player's copy, some only on the host. They are kept
    // in Mods/KingmakerCoop/switches.txt as "name=on" / "name=off" lines, read at start and written on every change.
    // Game-free: the game layer reads FeatureSwitches.On(name) at each part's entry points and listens to Changed.

    /// <summary>One switch: its name in switches.txt and the bot action, the mod window's text, and which copy it acts on.</summary>
    public sealed class FeatureInfo
    {
        public string Name, Label, Description;
        /// <summary>"client" (only a joined player's copy uses it), "host" (only the host's) or "both".</summary>
        public string Side;
        public bool On = true;
        /// <summary>The value a copy starts with when switches.txt does not name it (FeatureSwitches.Load).</summary>
        public bool Default = true;
        /// <summary>Thread "hookcheck": why this part is off for this run whatever On says (the game changed under it); null when it is not.</summary>
        public string Blocked;
        /// <summary>Audit 2026-12-08 A1: on a joined copy, the host's value of a must-match switch for this session (in memory
        /// only, never written to switches.txt); null when the host has not overridden it. Wins over On; Blocked still wins.</summary>
        public bool? HostSays;
        /// <summary>Off by default and outside "all on" (FeatureSwitches.OptIn).</summary>
        public bool OptIn;
        /// <summary>#394: the host and every joined copy must have it the same (FeatureSwitches.BothCopies); set with MustMatch().</summary>
        public bool MustMatchOnAll;
        /// <summary>Marks the entry as one that must be the same on every copy (FeatureSwitches.BothCopies).</summary>
        public FeatureInfo MustMatch() { MustMatchOnAll = true; return this; }
        public string SideText { get { return Side == "client" ? "joined player's copy only" : Side == "host" ? "host only" : "host and players"; } }
    }

    /// <summary>
    /// #380 (game-free): who holds the game's hold-to-play key. In 2.1.7b UnpauseController.Tick sets
    /// TimeController.PlayerTimeScale to 0.6 while Game.InvertPauseButtonPressed is set and to 1 otherwise (float
    /// constants in its IL). A hold is forgotten <see cref="ExpireSeconds"/> after its last note (a lost release, a
    /// player gone without a word); the holder repeats it every <see cref="RefreshSeconds"/>.
    /// </summary>
    public sealed class HoldSlow
    {
        /// <summary>The game's own speed while the key is held (UnpauseController.Tick, 2.1.7b).</summary>
        public const float Scale = 0.6f;
        public const string Percent = "60%";
        public const double RefreshSeconds = 2, ExpireSeconds = 5;
        readonly Dictionary<int, double> _since = new Dictionary<int, double>();

        /// <summary>A player's note. True when it changed whether that player holds the key.</summary>
        public bool Note(int player, bool held, double now)
        {
            double at;
            bool was = _since.TryGetValue(player, out at) && now - at <= ExpireSeconds && now >= at;
#if COOP_MUT
            if (Mut.On("holdslow_release_ignored") && !held) return false;   // twin: a release is never taken; the hold lasts until it expires
#endif
            if (held) _since[player] = now; else _since.Remove(player);
            return was != held;
        }

        /// <summary>Players other than <paramref name="local"/> whose hold is still fresh.</summary>
        public int Count(int local, double now)
        {
            int n = 0;
            foreach (var kv in _since)
#if COOP_MUT
                if (Mut.On("holdslow_never_expires") ? kv.Key != local : (kv.Key != local && now - kv.Value <= ExpireSeconds && now >= kv.Value)) n++;
#else
                if (kv.Key != local && now - kv.Value <= ExpireSeconds && now >= kv.Value) n++;
#endif
            return n;
        }

        public bool AnyOther(int local, double now) { return Count(local, now) > 0; }
        public void Forget(int player) { _since.Remove(player); }
        public void Clear() { _since.Clear(); }

        public static Dictionary<string, string> Values(int by, bool held)
        {
            return new Dictionary<string, string> { { "by", by.ToString(System.Globalization.CultureInfo.InvariantCulture) }, { "held", held ? "1" : "0" } };
        }

        public static int By(Dictionary<string, string> v) { return AutoPauseNotes.By(v); }

        public static bool Held(Dictionary<string, string> v) { string s; return v != null && v.TryGetValue("held", out s) && s == "1"; }
    }

    /// <summary>#217 step 2 (game-free): auto-pause notes per player, kept for <see cref="Seconds"/>, and the line's wording.</summary>
    public sealed class AutoPauseNotes
    {
        /// <summary>How long a note waits for its pause (and a pause for its note).</summary>
        public const double Seconds = 1;
        /// <summary>Longest character name carried (#226: keep lines short).</summary>
        public const int MaxWho = 40;
        readonly Dictionary<int, KeyValuePair<double, string>> _notes = new Dictionary<int, KeyValuePair<double, string>>();

        public void Note(int player, string who, double now) { _notes[player] = new KeyValuePair<double, string>(now, Clean(who)); }

        /// <summary>True (and forgets it) when <paramref name="player"/> sent a note within <see cref="Seconds"/> before <paramref name="now"/>.</summary>
        public bool Take(int player, double now, out string who)
        {
            who = "";
            KeyValuePair<double, string> n;
            if (!_notes.TryGetValue(player, out n)) return false;
            _notes.Remove(player);
            if (now - n.Key > Seconds || now < n.Key) return false;
            who = n.Value;
            return true;
        }

        /// <summary>
        /// The test bot's "expect-paused-by &lt;name|none&gt; [auto]" against the newest line (<paramref name="newest"/>, "" for
        /// none). #427: "none" means nobody else's pause holds the game, so an "Unpaused by X" line counts as none (seen: the
        /// client's attack unpaused the game and the step failed on that line).
        /// </summary>
        public static string Expect(string newest, string want, bool auto)
        {
            string now = newest ?? "";
            if (want == "none")
            {
#if COOP_MUT
                if (Mut.On("whopaused_unpause_not_none")) return now == "" ? "ok: nobody else paused" : "fail: " + now;
#endif
                return now == "" ? "ok: nobody else paused" : now.StartsWith("Unpaused by ", StringComparison.Ordinal) ? "ok: nobody else's pause holds the game (newest: " + now + ")" : "fail: " + now;
            }
            bool isAuto = now.StartsWith("Paused by " + want + "'s auto-pause", StringComparison.Ordinal);
            if (auto) return isAuto ? "ok: " + now : "fail: newest is '" + now + "', not " + want + "'s auto-pause";
            return now.EndsWith(" by " + want, StringComparison.Ordinal) || isAuto ? "ok: " + now : "fail: newest is '" + now + "'";
        }

        /// <summary>"Paused by Bob", "Paused by Bob's auto-pause", "Paused by Bob's auto-pause (Valerie)", "Unpaused by Bob".</summary>
        public static string Line(bool paused, string name, bool auto, string who)
        {
            if (!paused || !auto) return (paused ? "Paused by " : "Unpaused by ") + name;
            who = Clean(who);
            return "Paused by " + name + "'s auto-pause" + (who == "" ? "" : " (" + who + ")");
        }

        public static Dictionary<string, string> Values(int by, string who)
        {
            return new Dictionary<string, string> { { "by", by.ToString(System.Globalization.CultureInfo.InvariantCulture) }, { "who", Clean(who) } };
        }

        public static int By(Dictionary<string, string> v)
        {
            string s; int n;
            return v != null && v.TryGetValue("by", out s) && int.TryParse(s, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n) ? n : -1;
        }

        public static string Who(Dictionary<string, string> v)
        {
            string s;
            return Clean(v != null && v.TryGetValue("who", out s) ? s : "");
        }

        static string Clean(string who)
        {
            if (string.IsNullOrEmpty(who)) return "";
            var b = new System.Text.StringBuilder();
            foreach (char c in who) if (!char.IsControl(c)) b.Append(c);
            string t = b.ToString().Trim();
            return t.Length > MaxWho ? t.Substring(0, MaxWho) : t;
        }
    }

    public static class FeatureSwitches
    {
        public const string QuietSample = "quietsample";   // #155
        public const string Glide = "glide", Refusals = "refusals", Clock = "clock", Settle = "settle", CatchUp = "catchup", ReadySave = "readysave",
            PauseLoad = "pauseload", LootWait = "lootwait", LootLists = "lootlists", LootRefresh = "lootrefresh", ItemState = "itemstate",
            Stash = "stash", Portraits = "portraits", Traps = "traps", Floors = "floors", Turns = "turns", VendorStock = "vendorstock",
            VendorPrice = "vendorprice", DlcItems = "dlcitems", Repair = "repair", Kingdom = "kingdom", Autonomy = "autonomy", SummonIds = "summonids", Recording = "recording",
            Toggles = "toggles", SaveHold = "savehold";
        /// <summary>#377: the Stop and Hold keys and buttons go through the owner check and the host like other orders.</summary>
        public const string StopHold = "stophold";
        /// <summary>#381, #373: a joined copy holds the host's orders and messages while it writes a save of its own.</summary>
        public const string OwnSaveHold = "ownsavehold";
        /// <summary>#425: a party the host did not take is put back to the host's party on the joined copy at once.</summary>
        public const string PartyUndo = "partyundo";
        /// <summary>Issue #432: each character's experience is the host's figure (not the main character's difference spread over the party).</summary>
        public const string PartyXp = "partyxp";
        /// <summary>Thread "reward" (#538): a joined copy leaves what a conversation or a script gave the party out of its pick-up reports, so the host does not take it again from its own loot.</summary>
        public const string RewardHost = "rewardhost";
        /// <summary>Thread "clickhost" (game-data scan row 3): a joined player's click on a Direct map object that does not roll is run by the host (src/Clickhost.cs).</summary>
        public const string ClickHost = "clickhost";
        /// <summary>Issue #379: a joined copy uses the host's turn-based setting; its own button and key are refused there.</summary>
        public const string TbHost = "tbhost";
        /// <summary>#430 step 0: count a joined copy's asks for the host's whole save by cause (report only).</summary>
        public const string SaveAsks = "saveasks";
        /// <summary>#430 step 2: the party screen on a joined copy is a request; the host's party reaches every copy as players.party.done. Opt-in.</summary>
        public const string PartyAsk = "partyask";
        /// <summary>Risk S9 (src/Partysel.cs): a story's party screen (ShowPartySelection) opens on the host only; joined copies take the host's party.</summary>
        public const string PartySel = "partysel";
        /// <summary>#312: a joined player makes a mercenary on their own copy; the host pays, makes it from the plan and hands it over. Opt-in, both copies.</summary>
        public const string MercAsk = "mercask";
        /// <summary>#397: the loading limits (player lost, host lost, loading pause, waiting for Ready) scale with measured loads.</summary>
        public const string LoadScale = "loadscale";
        /// <summary>Story keys corrected in place from the host's detail (src/Storyfix.cs): the party list, character levels
        /// from the host's level plans, recruits by the game's own Recruit action. Each opt-in, client side.</summary>
        public const string RepairParty = "repairparty", RepairLevels = "repairlevels", RepairRoster = "repairroster";
        /// <summary>#25 step 2: a save handed to a joined player is sent as its changed parts when that player keeps the save before it. Opt-in.</summary>
        public const string SaveParts = "savedelta";
        /// <summary>Design stage 5 (docs/design/efficiency.md, E): the save's byte work runs on a background thread, not in one frame.</summary>
        public const string SaveWorkerSwitch = "saveworker";
        /// <summary>Thread "savepack" (src/Savepack.cs): a save of 2 MB or more goes with its entries uncompressed and the
        /// whole bzip2-packed; the joined copy deflates them again with the game's zip library. Needs savedelta and saveworker.</summary>
        public const string SavePack = "savepack";
        /// <summary>Thread "savecarry" (src/Savecarry.cs): kept host saves outlive the session; the host remembers the
        /// directories of the saves it sent. A reconnect or the next evening's join gets parts, not the whole save.</summary>
        public const string SaveCarry = "savecarry";
        /// <summary>#430 step 3: a joined copy does not open the level-up window for a level-up the host would refuse.</summary>
        public const string LevelCheck = "levelcheck";
        /// <summary>#430 step 4: a joined copy tracks the requests it sends the host and says when one is not answered.</summary>
        public const string RequestWait = "requestwait";
        /// <summary>#373: a joined copy skips the game's own autosaves (story, area change, level-up, rest, kingdom day). Opt-in.</summary>
        public const string SkipAutosave = "skipautosave";
        /// <summary>#435: a frame spends at most Session.MessageBudgetMs on waiting messages; the rest wait for the next frame.</summary>
        public const string MsgBudget = "msgbudget";
        /// <summary>#472: after this player's own orders a joined copy corrects them only where the host disagrees, and gently. Opt-in.</summary>
        public const string ClickFeel = "clickfeel";
        /// <summary>#435: units the host made by itself (camp attackers, the test bot's crowds) are made on a joined copy a few per frame.</summary>
        public const string SpawnPace = "spawnpace";
        /// <summary>#424: while this copy loads a save, the host's snapshots are dropped undecoded and the mod's non-essential work waits. Opt-in.</summary>
        public const string LoadQuietSwitch = "loadquiet";
        /// <summary>Run D follow-up: a settled heap reading (forced collection) before and after each load, and the difference. Off unless asked for.</summary>
        public const string LoadProbe = "loadprobe";
        /// <summary>#452: host-run units walk on a joined copy by local move orders from the host's intent (both copies). Opt-in.</summary>
        public const string MotionFollow = "motion";
        /// <summary>#26: snapshots as changes since the last one the player acknowledged. Opt-in until a game run.</summary>
        public const string SnapDelta = "snapdelta";
        /// <summary>Thread "framecost" (#28): the frame-cost meter.</summary>
        public const string FrameCost = "framecost";
        /// <summary>Thread "activity" (#55): tell the other copies about this copy's windows and menus.</summary>
        public const string HostWindows = "hostwindows";
        /// <summary>#251 (the owner's decision on #55): a joined copy pauses while the host is in a window or the Esc menu.</summary>
        public const string MenuPause = "menupause";
        /// <summary>Thread "copyitem" (#90, step 1 of #17): a scroll or recipe a joined player copies is copied by the host's game.</summary>
        public const string CopyItem = "copyitem";
        /// <summary>Thread "whopaused" (#35): name who paused or unpaused, on screen.</summary>
        public const string WhoPaused = "whopaused";
        /// <summary>#268: the host's kingdom and settlement screens are not followed; kingdom-only differences wait until it is back.</summary>
        public const string KingdomHold = "kingdomhold";
        /// <summary>Thread "partymemory" (#21): who controls which character is remembered per campaign across host restarts.</summary>
        public const string PartyMemory = "partymemory";
        /// <summary>#396: taking turns at hosting: the host hands over its last save and who controls whom at the end.</summary>
        public const string HostTurns = "hostturns";
        /// <summary>Thread "castcheck" (#89, step 1 of #18): compare spell slots, ability uses and known spells (report only).</summary>
        public const string CastCheck = "castcheck";
        /// <summary>Thread "combatcheck" (step 1 of #368, #324, #216): compare area effects, party buffs' ends and casters, and stealth (report only).</summary>
        public const string CombatCheck = "combatcheck";
        /// <summary>Issue #324 item 1: a buff both the host and a joined copy have ends when the host's does. Opt-in until a game run.</summary>
        public const string BuffEnds = "buffends";
        public const string BuffStacks = "buffstacks";
        /// <summary>Thread "castfix" (#208, step 2 of #18): the host's ability uses and spell slots win on a joined copy. An opt-in switch: off by default.</summary>
        public const string CastFix = "castfix";
        /// <summary>Thread "clog" (#91): the host's attack, damage, healing, save and skill-check results in the joined players' combat log.</summary>
        public const string Clog = "clog";
        /// <summary>Steps 2-3 of #41: a joined copy holds back its own attack line and floating attack/save texts (its dice, which the host ignores) while the host's results arrive.</summary>
        public const string ClogQuiet = "clogquiet";
        /// <summary>Thread "spellcast" (#163, step 2 of #16): relayed spell casts name their metamagic, and the replaying copy casts its own matching spell.</summary>
        public const string SpellCast = "spellcast";
        /// <summary>Thread "spellprep" (#198, step 1 of #15): a joined player's prepared spells are sent to the host and compared there (report only).</summary>
        public const string SpellPrep = "spellprep";
        /// <summary>Thread "spellprep" (#199, step 2 of #15): the host makes its copy match the table a player sent for an own character; joined copies follow the host's.</summary>
        public const string SpellPrepFix = "spellprepfix";
        /// <summary>Thread "itemuse" (#146): a refused item use from the inventory window is answered and explained.</summary>
        public const string ItemAnswers = "itemanswers";
        /// <summary>Thread "gearowner" (#147): say whose character it is when gear put on it here is taken off again.</summary>
        public const string GearOwner = "gearowner";
        /// <summary>#382: one copy of an item has one wearer; the host decides when two players equip it at once.</summary>
        public const string Wearer = "wearer";
        /// <summary>#380: while another player holds the hold-to-play key, this copy runs at the game's slowed speed too. An opt-in switch: off by default.</summary>
        public const string HoldSlow = "holdslow";
        /// <summary>Thread "abil" (#219): ability score damage and drain are the host's (a joined copy rolls none of its own).</summary>
        public const string StatDamage = "statdamage";
        /// <summary>Thread "door" (#220): the death's door mark of a party member is the host's.</summary>
        public const string DeathDoor = "deathdoor";
        /// <summary>Thread "confuse" (#218 step 2): a confused character's rounds are rolled by the host's game alone. An opt-in switch: off by default.</summary>
        public const string ConfusionHost = "confusionhost";
        /// <summary>Thread "pit" (#262): the Reflex save and the climb of a pit spell's creatures are rolled by the host's game alone. An opt-in switch: off by default.</summary>
        public const string PitHost = "pithost";
        /// <summary>Issue #351: the game's Steam Cloud copy of saves (SteamSavesReplicator) skips the mod's own "Coop sync" saves, so they never push real cloud saves out.</summary>
        public const string CloudSkip = "cloudskip";
        /// <summary>Issue #546: enchantments an item has beyond its blueprint's travel in its item state ("en=") and the joined copy adds the ones it lacks. Opt-in.</summary>
        public const string ItemEnchant = "itemenchant";
        /// <summary>Issue #547: an open journal is redrawn after the joined copy corrected quests in place. Opt-in.</summary>
        public const string JournalRefresh = "journalrefresh";
        /// <summary>Issue #548: companion influence is listed in the state check (report only) so a game run shows whether the copies drift. Opt-in.</summary>
        public const string InfluenceCheck = "influencecheck";
        /// <summary>Risk #26: romance counters (exact-value flags) are listed by name in the state check, report only, so a one-point difference is named. Opt-in.</summary>
        public const string RomanceCheck = "romancecheck";
        /// <summary>Issue #327: a reconnect that cannot read the host's presence searches public lobbies for the host's id (lobby data "hostid"), so a joiner who is not the host's Steam friend finds the re-created lobby.</summary>
        public const string LobbySearch = "lobbysearch";
        /// <summary>Issue #374: a joined copy opens no DLC import window of its own and makes no import; the host decides imports.</summary>
        public const string DlcImportHost = "dlcimporthost";
        /// <summary>Issue #366: a buff copied from the host carries the host's caster level, DC and spell level.</summary>
        public const string BuffParams = "buffparams";
        /// <summary>Issue #386: the host's health and damage triggers (boss phases, breakable walls) run on a joined copy too. Opt-in.</summary>
        public const string HealthTrig = "healthtrig";
        public const string ZoneHost = "zonehost";
        /// <summary>Blueprint scan S1, S2, S11: an area's extra scenes are the host's pick; DLC scenes only from the DLC every copy has.</summary>
        public const string SceneSets = "scenesets";
        /// <summary>Thread "hostlist" (#388): map objects a script hid follow the host; a host-only list that made units or a cutscene asks for the host's save. Opt-in.</summary>
        public const string HostLists = "hostlists";
        /// <summary>Scene scan row 4 (src/Guardhost.cs): level guards detect the party on the host only.</summary>
        public const string GuardHost = "guardhost";
        /// <summary>Scene scan row 2 (src/Hostlist.cs FollowedTypes): a host list's TeleportParty no longer asks for the host's save.</summary>
        public const string ListTeleport = "listteleport";
        /// <summary>Thread "scriptroll" (#376, #387, #370): scripted skill checks and random picks outside conversations are the host's. An opt-in switch: off by default.</summary>
        public const string ScriptRolls = "scriptrolls";
        /// <summary>Scene scan row 3 (src/Spawnpick.cs): scripted rolls in a spawner's own actions are paired per spawner.</summary>
        public const string SpawnPicks = "spawnpicks";
        /// <summary>Thread "scenestep" (game-data scan row 2): a joined copy's cutscenes step at the host's pace and take its random waits and track picks.</summary>
        public const string SceneSteps = "scenesteps";
        /// <summary>#24: the client makes one co-op save at the first quiet moment after losing the host without a goodbye.</summary>
        public const string Rescue = "rescue";
        /// <summary>#24 follow-up: a joined copy that played on alone after losing the host keeps a backup save of that solo progress before it loads the host's save on rejoin.</summary>
        public const string SoloBackup = "solobackup";
        /// <summary>A joined copy whose connection drops pauses and holds its orders while it reconnects (no solo play, no reload);
        /// the host pauses a fight for a player who dropped (src/Rejoinhold.cs).</summary>
        public const string RejoinHold = "rejoinhold";
        /// <summary>The host's own backup saves before risky moments (chapter change, boss area, kingdom game-over day, conversation, every ten minutes) and the one-step restore for every player (src/Autobackup.cs).</summary>
        public const string AutoBackup = "autobackup";
        /// <summary>#398: free disk space is looked at before a save is made, sent or stored, and a cut-short save is never sent.</summary>
        public const string DiskRoom = "diskroom";
        /// <summary>Thread "savekeep" (src/Savekeep.cs): a game save whose thread failed does not leave the party's state gone (which dropped the game to the main menu).</summary>
        public const string SaveKeep = "savekeep";
        /// <summary>Thread "dlgcross" (#148): crossed or repeated conversation clicks are not answered with a warning.</summary>
        public const string DlgCross = "dlgcross";
        /// <summary>Thread "dlgspeaker" (N-PLAYER D1): the player who started a conversation picks its answers; the others suggest.</summary>
        public const string DlgSpeaker = "dlgspeaker";
        /// <summary>Thread "standin" (N-PLAYER D3): a player names who plays their characters while they are away.</summary>
        public const string Standin = "standin";
        /// <summary>Thread "enternow" (#235): a unit made for the host (a summon) enters the area at once on a paused joined copy.</summary>
        public const string EnterNow = "enternow";
        /// <summary>Thread "travelsave" (#187): the host makes the save for the others in the loading screen of an area change.</summary>
        public const string TravelSave = "travelsave";
        /// <summary>Thread "travelsave" (#187): a player left behind follows the host by an area change of its own when the host's game cannot save.</summary>
        public const string TravelFollow = "travelfollow";
        /// <summary>COVERAGE row R9 (src/Dungeonkeep.cs): a joined copy does not follow the host by its own area change into a
        /// Beneath the Stolen Lands stage it has not made yet (it would make a different one); it waits for the host's save.</summary>
        public const string DungeonKeep = "dungeonkeep";
        /// <summary>Beneath the Stolen Lands (src/Packdeath.cs): a dungeon pack's death (its loot, rest icon, portal, vendor
        /// slots) runs on the host only; the host's save brings what it made to every joined copy.</summary>
        public const string PackDeath = "packdeath";
        /// <summary>Thread "onesided" (#194): a living unit that only one copy has counts in the state check once it has lasted.</summary>
        public const string Onesided = "onesided";
        /// <summary>Thread "campnote" (#212): camp requests are answered, the host's camp is said on screen, orders wait meanwhile.</summary>
        public const string CampNote = "campnote";
        /// <summary>Issue #311: the host's player is told of a newcomer in the party, and a player whose party members all left is told so.</summary>
        public const string PartyNote = "partynote";
        /// <summary>Issue #383: a joined copy keeps its own action bar order, helmet/backpack visibility and formation across the host's saves.</summary>
        public const string OwnLayout = "ownlayout";
        /// <summary>Thread "maptravel" (#149): the host's world-map journey is said on the joined copies; a click that would turn it round is refused.</summary>
        public const string MapTravel = "maptravel";
        /// <summary>Thread "maptravel" (#149): a joined copy's world-map marker is put where the host's is while the host travels (display only).</summary>
        public const string MapPawn = "mappawn";
        /// <summary>Thread "campunits" (#211): the attackers of a night ambush at the host's camp are made on a joined player's copy under the host's ids.</summary>
        public const string CampUnits = "campunits";
        /// <summary>Thread "encounter" (#210): a joined player's copy rebuilds the host's world-map random encounter and enters it by itself.</summary>
        public const string EncounterFollow = "encounterfollow";
        /// <summary>Thread "weather" (#213): a joined copy's weather is the host's.</summary>
        public const string Weather = "weather";
        /// <summary>Thread "mapkey" (#214): the world map (party position, revealed locations) is part of the state check.</summary>
        public const string MapCheck = "mapcheck";
        /// <summary>Thread "catch up after time skips" (src/Mapkey.cs): story.map also off the world map, closed locations, and the places corrected in place.</summary>
        public const string MapCatch = "mapcatch";
        /// <summary>Thread "catch up after time skips" (src/Rearm.cs): a new story difference after automatic reloads stopped gets fresh tries.</summary>
        public const string Rearm = "rearm";
        /// <summary>Thread "catch up after time skips" (src/Rearm.cs): the save kept ready goes to the same player once; a second ask gets a fresh save.</summary>
        public const string ReadyOnce = "readyonce";
        /// <summary>Thread "restdrift" (src/Restdrift.cs): random encounter timers, camp state and companion stories compared and corrected in place.</summary>
        public const string RestDrift = "restdrift";
        /// <summary>Part "prone" (#266): the host decides who is knocked prone. Opt-in until a game run.</summary>
        public const string ProneHost = "pronehost";
        /// <summary>Thread "stealth" (#216): who is hidden is the host's; a joined copy rolls no stealth of its own. Opt-in.</summary>
        public const string StealthHost = "stealthhost";
        /// <summary>Issue #368 step 2: a lingering area spell's spell resistance roll per unit is the host's (decision channel, domain areasr). Opt-in.</summary>
        public const string AreaHost = "areahost";
        /// <summary>Thread "srhost": a single-target spell's spell resistance roll is the host's (decision channel, domain sr).</summary>
        public const string SrHost = "srhost";
        /// <summary>Thread "srhost", part 2: a joined copy's spell effect on a target with spell resistance waits (at most 1.5 s) for the host's result, so it never rolls its own first. Needs "srhost" on every copy.</summary>
        public const string SrWait = "srwait";
        /// <summary>Thread "dialogcue": a conversation's random cue (CueSelection, strategy Random) is the host's (decision channel, domain dcue).</summary>
        public const string DialogCue = "dialogcue";
        /// <summary>Thread "dispelhost": whether a dispel magic check succeeds is the host's (decision channel, domain dispel).</summary>
        public const string DispelHost = "dispelhost";
        /// <summary>Issue #368 step 2, rest: who is inside each lingering area is the host's; strays ended, missing ones shown. Opt-in.</summary>
        public const string AreaFollow = "areafollow";
        /// <summary>Issue #267: the host decides which Mirror Image images are left. Opt-in until a game run.</summary>
        public const string MirrorHost = "mirrorhost";
        /// <summary>Issue #369: attack rolls (hit, critical, concealment) are the host's, through the decision channel. Opt-in until a game run.</summary>
        public const string AttackHost = "attackhost";
        /// <summary>Blueprint scan 2026-12-08: the chance draw of ModifyD20 (Lantern King's curse) is the host's. An opt-in switch kind (O): on by default like the others.</summary>
        public const string D20Chance = "d20chance";
        /// <summary>A joined copy holds a death or buff it rolled itself until the host's correction confirms it. Opt-in until a game run.</summary>
        public const string VisibleHold = "visiblehold";
        /// <summary>A joined copy's swing waits (at most 1.5 s) for the host's dice before it acts, so it never rolls its own first. Needs "attackhost" on both copies.</summary>
        public const string AttackWait = "attackwait";
        /// <summary>Thread "scriptunits" (#389): units made by level scripts get the host's ids on a joined copy. Opt-in until a game run.</summary>
        public const string ScriptUnits = "scriptunits";
        /// <summary>Thread "scripttravel" (#371): a joined copy leaves a story script's area change to the host's save. Opt-in until a game run.</summary>
        public const string ScriptTravel = "scripttravel";
        /// <summary>Game data scan row 4 (src/Pairing.cs): units of one kind made on each copy are paired closest pairs first.</summary>
        public const string PairClosest = "pairclosest";
        /// <summary>Game data scan row 11 (src/Itemtrig.cs): a level's item triggers run on a joined copy when the host's do.</summary>
        public const string ItemTrig = "itemtrig";
        /// <summary>Scene scan High risk (src/Loottrig.cs): loot containers' own item-taken and window-closed actions run once, on the host.</summary>
        public const string LootTrig = "loottrig";
        /// <summary>Game data scan row 5 (src/Npccheck.cs): other units' hidden state and sides in the state check, report only.</summary>
        public const string NpcCheck = "npccheck";
        /// <summary>Blueprint scan S4 (src/Zonecheck.cs): script zones switched on or off in the state check, report only.</summary>
        public const string ZoneCheck = "zonecheck";
        /// <summary>Blueprint scan S5 (src/Dialoghist.cs): the dialog history (cues seen, answers chosen) in the state check, report only.</summary>
        public const string DialogHist = "dialoghist";
        /// <summary>Weak spots 6, 7 and 14 (src/Buildcheck.cs): party builds, hit-point buffers, conditions, load and camp settings in the state check, report only.</summary>
        public const string BuildCheck = "buildcheck";
        /// <summary>Thread "kingdom across copies" (src/Kingdomdeep.cs): kingdom buffs, decks, histories, artisans in story.kingdom; a difference loads the host's save.</summary>
        public const string KingdomDeep = "kingdomdeep";
        /// <summary>Game data scan row 4 (src/Poolsync.cs): units made for the host join the host's summon pools.</summary>
        public const string PoolSync = "poolsync";
        /// <summary>Game run 2026-12-08 (scenario align-shift, src/Alignsync.cs): a joined copy's main character has the host's alignment vector.</summary>
        public const string AlignSync = "alignsync";
        /// <summary>#433 step 4: skill checks in conversations go on the host decision channel, paired by conversation, cue and stat. Opt-in at first.</summary>
        public const string DialogDecide = "dlgdecide";
        /// <summary>Risk walkthrough-middle 7 (src/Dlgactor.cs): a conversation answer whose speaker is a random party member takes the host's draw.</summary>
        public const string DialogActor = "dlgactor";
        /// <summary>Issue #365: a joined copy leaves per-round saves of conditions and save-or-die buffs to the host. Opt-in until a game run.</summary>
        public const string RoundsaveHost = "roundsavehost";
        /// <summary>Issue #372: the story's GameOver action ends a joined copy's game only when the host's game is over.</summary>
        public const string HostGameOver = "hostgameover";
        /// <summary>Gap 2 (2026-12-07): a welcomed joined copy's own party-defeated check waits for the host's game; off: the game's own check runs there as before the hook.</summary>
        public const string PartyWipe = "partywipe";
        /// <summary>The joined player's "Sync to Host" button: confirm, then catch-up or the host's save, with a cooldown. Off: the old "Out of step?" button.</summary>
        public const string SyncButton = "syncbutton";
        public const string Playreport = "playreport";
        /// <summary>Weak-spot sweep 2026-12-08 (src/Precheckauto.cs): "Check before playing" runs by itself after a player joins.</summary>
        public const string PrecheckAuto = "precheckauto";
        /// <summary>Weak-spot list 2026-12-08 item 9 (src/Ruleswatch.cs): a rules setting changed mid-session runs the check by itself.</summary>
        public const string RulesWatch = "ruleswatch";
        /// <summary>Weak-spot list 2026-12-08 item 8 (src/Objcheck.cs): broken or hidden map objects, object states and containers in the state check, report only.</summary>
        public const string ObjCheck = "objcheck";
        /// <summary>The on-screen list under the sync light: one row per player with connection, sync state and ping (src/Syncpanel.cs).</summary>
        public const string SyncPanel = "syncpanel";
        /// <summary>Issue #532: a joined copy shows the game-over screen when the host's game is over (the host decides).</summary>
        public const string ShowGameOver = "showgameover";
        /// <summary>Issue #372: a joined copy runs no quest deadlines of its own; the host's quest states and save decide. Opt-in.</summary>
        public const string QuestClock = "questclock";
        /// <summary>Wildcards twins (src/Dualowner.cs): the sister who comes in at a switch stays the player's whose sister went out.</summary>
        public const string DualOwner = "dualowner";
        /// <summary>Issue #426: a joined copy's game clock a minute to an hour behind the host's is set to the host's in one step.</summary>
        public const string ClockJump = "clockjump";
        /// <summary>Blueprint scan S3: a joined copy a minute to an hour ahead of the host's clock is set back to it in one step (ClockJump with back).</summary>
        public const string ClockBack = "clockback";
        /// <summary>Issue #450 item 3, #217 step 4: a joined copy leaves the game's auto-pauses (focus loss aside) to the host.</summary>
        public const string AutopauseHost = "autopausehost";
        /// <summary>Issue #450: a joined copy sets a unit the host killed dead at once while the game is paused.</summary>
        public const string PauseDeath = "pausedeath";
        /// <summary>2026-12-08 PC run (book-chain-checks): a joined copy wakes a sleeping unit the host killed, and sets it dead at once.</summary>
        public const string SleepDeath = "sleepdeath";
        /// <summary>Design #436 step 1: each party member's order is classified by where it came from (player, game AI, script, reaction) and the origin is named in the log. Log only.</summary>
        public const string OrderOrigin = "orderorigin";
        /// <summary>Design #436 step 7 (#445, the owner's decision): a summon follows its summoner's owner. Opt-in, both copies.</summary>
        public const string SummonOwner = "summonowner";
        public const string Entitytable = "entitytable";
        /// <summary>docs/design/N-PLAYER.md section 2.2: a person keeps their player id (seat) for the session. Host only.</summary>
        public const string Seats = "seats";
        public const string VerbGate = "verbgate";
        public const string RecStream = "recstream";
        /// <summary>Thread "fizzle" (#324 item 3): a spell lost to a failed concentration check on the host is lost on every copy. Opt-in, both copies.</summary>
        public const string FizzleHost = "fizzlehost";
        /// <summary>Sync lessons gap "cast.fizzle" (src/Castwait.cs): a joined player's own cast's effects wait for the host's verdict.</summary>
        public const string CastWait = "castwait";
        public const string FacingHost = "facing";
        /// <summary>Design #436 step 6 (#378, the owner's decision): the host fights with a player's characters while that player is in a window, the menu or alt-tabbed.</summary>
        public const string OwnerAway = "owneraway";
        /// <summary>Design #436 steps 3-5: orders the game gives a party member it took over (confusion, charm, fear) and script or cutscene orders are the host's. Opt-in, both copies.</summary>
        public const string OrderHost = "orderhost";
        /// <summary>Issue #375: story yes/no message boxes are answered by the host; a joined copy follows. Opt-in.</summary>
        public const string StoryBox = "storybox";
        /// <summary>Finding U5 (n-player sweep F): under "dlgspeaker", a story box in a conversation is answered by its speaker, the host checks and runs it (src/Storybox.cs StoryBoxOwners). Opt-in, both copies.</summary>
        public const string BoxSpeaker = "boxspeaker";
        /// <summary>Audit 2026-12-08 A1: a joined copy takes the host's must-match switches for the session (in memory only).</summary>
        public const string HostSwitches = "hostswitches";
        /// <summary>Issue #384: knowledge checks on monsters are the host's; a joined copy rolls none of its own and takes the host's values.</summary>
        public const string InspectHost = "inspecthost";
        /// <summary>Issue #367: a joined copy leaves save-or-die kills (ContextActionKillTarget) to the host.</summary>
        public const string KillHost = "killhost";
        /// <summary>Issue #366: a joined copy leaves buffs that its own saving throw would decide to the host. Opt-in until a game run.</summary>
        public const string SaveBuffHost = "savebuffhost";
        /// <summary>Thread "rng": RNG diagnostics (report only). An opt-in switch: off by default (see OptIn).</summary>
        public const string Rng = "rng", StateHash = "statehash";

        static readonly List<FeatureInfo> _all = new List<FeatureInfo>
        {
            F(HostSwitches, "Take the host's must-match switches", "client", "a switch that must be the same on every copy and differs from the host's is set to the host's value for this session (in memory; switches.txt is not changed) and the mod window and log say so; off: the difference is only warned about, as before"),
            F(Glide, "Glide small corrections", "client", "small position differences glide over half a second; off: they jump (teleport) as before"),
            F(Refusals, "Show refusals on screen", "client", "the host's 'not done' reasons appear on screen and stop your own refused order; off: only in this window"),
            F(Clock, "Game clock follows the host", "client", "your game clock eases towards the host's; off: left alone (the state check still compares it)"),
            F(PauseDeath, "Deaths reach you while paused", "client", "a creature the host's game killed while the game is paused (a script, or the host's auto-pause came first) is dead on your copy at once and out of the fight; off: it stands and fights on here until someone unpauses"),
            F(SleepDeath, "Deaths reach sleeping creatures", "client", "a creature the host's game killed that is asleep on your copy (out of sight in the fog of war, out of combat; the game does not run deaths for such units) is woken for a moment and set dead at once, so it lies dead as on the host; off: it stands here until it wakes by itself (the state check differs in units.dead)"),
            F(AutopauseHost, "Auto-pause from the host's game", "client", "your copy's game no longer pauses everyone by itself on fight events (combat start, enemy spotted, spell cast or ended, ally down, low health, end of round and the rest): those events are copies of the host's, and the host's game pauses for them with the host's auto-pause options; pausing when your window loses focus stays yours; off: your copy's auto-pause options pause everyone too, from your copy's own timing"),
            F(ClockJump, "Game clock catches up after a slow load", "client", "when your game clock is a minute to an hour behind the host's (after a slow load, the host played on), it is set to the host's in one step, outside fights; off: it stays behind until the host's next save"),
            F(Settle, "Skip values still settling", "both", "the state check skips values that changed in the last second or two; off: every value is judged at once"),
            F(QuietSample, "Read the state summary less often while nothing changes", "both", "the once-a-second reading that dates changes drops to once per check while the last one showed no change; off: every second (a difference that appears after a quiet stretch is then judged one check sooner)"),
            F(CatchUp, "Automatic catch-up", "client", "a value that keeps differing is fetched from the host's state by itself; off: only the button does it"),
            F(ReadySave, "Keep a co-op save ready", "host", "the host makes a save at quiet moments to answer a resync at once; off: a fresh save each time"),
            F(PauseLoad, "Pause while someone loads", "host", "the host pauses while a player loads a save (the options above say when); off: no pause"),
            F(LoadScale, "Loading limits follow measured loads", "both", "how long a copy waits for a player or host that is loading (before dropping them, playing on alone, ending the loading pause or sending the next save) is twice the longest of the last few loads measured on either computer, never less than before and at most 30 min; off: the fixed limits (4-5 min)"),
            F(LootWait, "Loot window waits for the host", "client", "a loot window opens after the host's list of the contents came (1 s at most); off: opens at once with your copy's"),
            F(LootLists, "Area loot lists and bags", "client", "on arrival, every container, body and dropped bag of the area is matched to the host's; off: your copy's own"),
            F(LootRefresh, "Open loot window follows the host", "client", "an open loot window is refreshed when the host takes from it; off: updated after you close it"),
            F(ItemState, "Item charges and identification", "client", "charges, identified and non-removable are copied per item; off: not copied (and not compared)"),
            F(Stash, "Shared stash and container puts", "client", "items you put into the stash or a chest are repeated on the host; off: not relayed (the item may come back)"),
            F(Portraits, "Custom portraits", "both", "custom portrait pictures are copied between computers; off: each copy shows its own"),
            F(Traps, "Trap effects", "client", "the host's traps going off are shown and heard here; off: nothing shown (damage still comes from the host)"),
            F(Floors, "Follow stairs between floors", "client", "when the host takes stairs inside an area, your copy follows; off: not followed (and not compared)"),
            F(Turns, "Follow the host's turns", "client", "in turn-based combat your copy runs the host's turn order; off: each copy runs its own turns"),
            F(VendorStock, "Vendor goods from the host", "client", "a vendor's goods are the host's list when you trade; off: your copy's own goods"),
            F(VendorPrice, "Host checks deal prices", "host", "the host works out a player's deal price itself; off: the player's price is used"),
            F(DlcItems, "Keep host's DLC items", "client", "a DLC item you lack is kept as the host's item; off: the game makes its stand-in"),
            F(Repair, "Story repair in place", "client", "small story differences (flags, quests, chapter, hours) are corrected without a reload; off: the host's save is loaded"),
            F(Kingdom, "Kingdom repair in place", "client", "plain kingdom values are corrected without a reload; off: a kingdom difference loads the host's save"),
            F(KingdomHold, "Kingdom screens without loads", "both", "while the host is in the kingdom and settlement screens your copy stays where it is and loads nothing; the kingdom's changes reach you when the host is back (in place, or one save); off: every kingdom screen change and most kingdom clicks load the host's save"),
            F(OrderOrigin, "Name where orders come from in the log", "both", "each order for a party member is classified as a player's click, the game's AI (and whether the rules took the character away), a script or cutscene, or a reaction, and the order lines in the log and the recording say which (changes nothing in the game; a few field reads per order); off: the lines are as before"),
            F(OwnerAway, "Host fights for players who are away", "both", "while a player's copy is in a full-screen window (inventory, character sheet, vendor...), the Esc menu or in the background, the game's party AI on the host's copy makes that player's characters fight (attack the enemy next to them) and the player's own copy leaves it to the host until the player is back; needs 'Show the other copies' windows' on every copy and this switch the same on every copy; off: those characters stand still on the host until their player is back"),
            F(Autonomy, "Log what this copy runs by itself", "client", "writes logs/autonomy-*.txt (changes nothing in the game); off: no log"),
            F(SummonIds, "Host's ids for summons", "client", "the host's summons get the host's id here; off: they get their own id and an alias as before"),
            F(Toggles, "Toggle abilities reach the host", "both", "Power Attack, Rage, performances and other toggles a player switches are switched on the host too; off: they stay on your copy only (the host's buffs take them off again)"),
            F(StopHold, "Stop and Hold reach the host", "both", "the Stop and Hold keys and buttons stop or hold your own characters on every copy (sent through the host like other orders) and leave other players' characters alone; not in turn-based combat; off: they act on the selected characters on your copy only, as before"),
            F(SaveHold, "Hold orders while the host saves", "host", "orders, pick-ups and requests (toggles, vendor deals, exits, level-ups, items put away) that arrive while the host writes a save are carried out once it is back (15 s at most; same area where it matters); off: they are dropped or refused as before"),
            F(OwnSaveHold, "Hold the host's messages while your copy saves", "client", "the host's orders and messages (a rest, a summon, a door opened) that reach your copy while it writes a save of its own (QuickSave key, save screen, the game's autosave) are carried out once it is back, in the order they came (not after a load or an area change); off: they are dropped as before"),
            F(FrameCost, "Frame cost meter", "both", "times the mod's own work each frame and counts bytes per message type; one log line every 5 minutes, the table in 'Save my logs' (changes nothing in the game; about 1-2 us a frame); off: not measured"),
            F(HostWindows, "Show the other copies' windows", "both", "each copy tells the others when its game stands still in a full-screen window or the Esc menu, or is not in focus; shown on the light and once on screen (this switch pauses nothing; 'Pause with the host's menus' does); off: not sent and not shown"),
            F(MenuPause, "Pause with the host's menus", "client", "while the host is in the inventory, character sheet, level-up, another full-screen window or the Esc menu (its game stands still there), your game pauses too and unpauses when they close it, with a line saying why; Space plays on; needs 'Show the other copies' windows' on both copies; off: your game runs on"),
            F(WhoPaused, "Say who paused", "both", "when another player's pause or unpause reaches your game, one line on screen says who (report only); off: only the pause itself"),
            F(CopyItem, "Copy scrolls and recipes on the host", "both", "a scroll you copy into a spellbook, or a recipe you learn, is copied by the host's game and the learned spell is sent back, so it survives the host's saves and the scroll is used up once; off: copied on your copy only as before (lost with the host's next save)"),
            F(PartyMemory, "Remember who controls whom", "host", "the host keeps a small file per campaign of which player had which characters, and gives them back when that player joins a later session; off: forgotten when hosting stops"),
            F(CastCheck, "Compare spell slots and ability uses", "both", "the state check also lists, per party member, ability uses left, spell slots and known spells that differ from the host's (report only: nothing is corrected or reloaded); off: not compared"),
            F(CombatCheck, "Compare areas, buffs and stealth", "both", "the state check also lists lingering area effects (Grease, Web, pits: kind, caster, end, units inside), each party member's buffs with their end and caster, and who of the party is in stealth, where they differ from the host's (report only: nothing is corrected or reloaded); off: not compared"),
            F(Clog, "Host's combat log", "both", "the host's attack, damage, healing, saving-throw and skill-check results are written into the joined players' combat log, marked 'on the host', with the host's damage and healing numbers over the units (display only); off: not sent and not written"),
            F(ClogQuiet, "Hide your own dice in the combat log", "client", "while the host's combat results arrive (needs 'Host's combat log' on both copies), your copy's own attack lines and its floating miss and saving-throw texts, rolled with dice the host ignores, are not shown, and the host's misses are shown over the units instead (display only); off: both are shown"),
            F(SpellCast, "Spell casts keep metamagic", "both", "a spell cast with metamagic (Empowered, Quickened, ...) is cast on the host with the same metamagic and spends the same prepared slot; off: the host casts the plain spell as before"),
            F(SpellPrep, "Spell preparation goes to the host", "both", "what you prepare for your own characters in the spellbook window (memorize, forget, move, metamagic spells written) is sent to the host, which compares it with its own copy and logs the difference; off: not sent and not compared (and never applied)"),
            F(ItemAnswers, "Explain refused item use", "both", "an item use from the inventory window that the host does not carry out (not your character, no such item left, in combat, the game said no) is answered on the asker's screen, and a use for another player's character is explained at once and not sent; off: dropped with a log line on the host only"),
            F(Wearer, "One wearer per item (host decides)", "both", "when two players put the same single item on two characters at once, the host's game decides who wears it: the later equip is taken off again with a line on screen, and a copy whose own character wears an item another character's list needs takes it off; off: each copy keeps its own wearer until the next save"),
            F(GearOwner, "Say whose gear it is", "both", "when equipment you changed on another player's character is put back, one line on screen says that only its player can change it (display only; it is put back either way); off: only in the log"),
            F(DiskRoom, "Check disk room for saves", "both", "before the host makes or sends a save and before your copy stores the host's save, free space where saves go is looked at; a save the host's game did not write whole (a full disk) is not sent, and a full disk is named as the cause; off: as before, a cut save is sent and a full disk shows only as a failed write"),
            F(Rescue, "Save this copy when the host is lost", "client", "when the host's game is lost without a goodbye (a crash, a dead connection) while your copy was in step, your copy makes one co-op save at the first quiet moment, so the newest state survives; off: no save is made"),
            F(SoloBackup, "Back up solo play before the host's save", "client", "when the host dropped and you played on alone, your copy makes a co-op save of that solo progress before it loads the host's save on rejoining (which replaces it), and the mod window says where the backup is; off: the host's save replaces your solo progress with no backup"),
            F(SaveKeep, "Keep the party when a game save fails", "both", "when the game's own save (an autosave such as the kingdom's monthly one, a quick save, a co-op save) fails while it writes, the party's state it set aside is put back, so the game goes on instead of dropping to the main menu, and the save's error is named in the mod's log; the failed save is not kept and the last good one stands; off: as the game does, a failed save can drop the game to the main menu"),
            F(AutoBackup, "Back up the host's game before risky moments", "host", "the host's game makes its own saves named 'Coop auto backup ...' (not 'Coop sync', so the sync tidy-up leaves them) when the chapter changes, the party enters a boss area, the kingdom day is two days before a game-over day, and every ten minutes, at the first quiet moment; the newest backup is kept when a conversation or cutscene begins; the newest 3 rolling and 6 other backups are kept; the mod window's 'Restore last backup for everyone' loads the newest on the host and hands it to every connected player through the save handoff; off: no automatic backups, no restore button"),
            F(EnterNow, "Host's summons appear while paused", "client", "a unit the host's game made (a summon) is added to your area at once when your game is paused; off: the game adds it when unpaused, and until then it cannot be seen or targeted"),
            F(DlgSpeaker, "The player who starts a conversation answers", "host", "in a conversation, only the player who controls the character that started it (the host for book events and story conversations with no party member) picks the answers; another player's click on an answer is shown to everyone as 'X suggests ...' and runs nothing; 'continue' and 'exit' work for anyone; the mod window can hand the conversation to another player, and a speaker who is away or gone for 10 s hands it to the first present player (the host first), and gets it back on return after a take-over; off: whoever clicks first answers, as before; never run in the game yet"),
            F(Standin, "A player of your choice plays your characters while you are away", "host", "a joined player can name another joined player in the mod window; while the first is in the Esc menu or the kingdom screens for 5 s, or gone, the named player controls their characters, and control comes back the moment they are present again; with nobody named, or the named player away or gone too, the host plays them as before; their own inventory, character sheet and other windows, and the game in the background, do not count as away; needs 'Every copy knows whose characters are whose' (entitytable); off: the host always plays an away player's characters; never run in the game yet"),
            F(DlgCross, "Quiet crossed conversation clicks", "both", "a 'continue' a joined player clicks for a line the host has already left is dropped without a warning, a real answer that came too late is refused as 'the host had already answered this line', and a second click at the same line within 2 s is not sent; off: each is refused with a warning as before"),
            F(TravelSave, "Travel save in the loading screen", "host", "when the party changes area, the host makes the save for the others in the loading screen, where the game makes its own autosave, so it exists even when the party arrives in a fight or a cutscene; off: the save is made after arriving, once the game allows it"),
            F(TravelFollow, "Follow the host when it cannot save", "client", "when the host arrived in another area and its game has refused to save for 8 s, your copy changes area by itself and is corrected live until the host's save comes; off: you stay in the old area until the save comes"),
            F(Onesided, "Count units only one copy has", "client", "a living unit that only the host or only your copy has counts as a difference in the state check once it has lasted about 10 s of running game: a catch-up from the host's state is tried first, and only when that leaves it the host's save is loaded (twice a session at most); and a unit your copy still has that the host's game had and no longer has (it died and was removed there) is taken out of your game at once; off: it is shown as a note and nothing is done"),
            F(StatDamage, "Ability damage from the host", "client", "ability score damage and drain (poison, a shadow's touch, restoration) are the host's: your copy rolls none of its own and sets the host's numbers; off: your copy rolls its own as before (not compared)"),
            F(CampNote, "Camp answers and notices", "both", "a camp request is answered on screen, the host's camp (setting up, sleeping, over) is said on the joined copies and on their light, and orders for your characters wait while the host camps; off: only in the log as before, and orders are sent"),
            F(PartyNote, "Party change notices", "both", "when a companion joins the party outside the party screen, the host is told it is the host's until handed on, and a player whose characters all left the party is told so (the host too); off: nothing is said, as before"),
            F(MapTravel, "World-map travel notices", "both", "the host's journey on the world map (where to, stopped) is said on the joined copies and on their light, and a map click that would turn the travelling party round is refused with a line; off: nothing is said and such a click redirects the host as before"),
            F(MapPawn, "World-map marker follows the host", "client", "while the host travels on the world map your marker is put where the host's is (display only; needs 'World-map travel notices' on the host); off: your marker stays where it was until the host's save loads"),
            F(CampUnits, "Camp attackers from the host", "client", "when the host's camp inside an area is attacked at night, the attackers are made on your copy too, under the host's ids, so you can see and fight them; off: they are not on your copy until the host's save after the fight"),
            F(EncounterFollow, "Follow into world-map encounters", "client", "when the host enters a random fight on the world map, your copy is sent what the host's game rolled and enters the same encounter with the same enemies by itself (the game cannot save during an encounter); off: you stay on the map, or follow into an arena without the enemies, until the host's save comes"),
            F(DeathDoor, "Death's door mark from the host", "client", "a character's death's door mark (the cracked portrait: their next death before a rest is final) is the host's, also after your copy stood them up to match the host; off: your copy's own mark (wiped by that stand-up, not compared)"),
            F(Weather, "Weather from the host", "client", "your copy's weather (and with it the Perception bonus and the party's rain and snow buffs) is the host's, and your copy no longer rolls its own; off: each copy rolls its own weather as before"),
            F(MapCheck, "Compare the world map", "client", "on the world map the state check also compares where the party stands and which locations are revealed, and a difference loads the host's save (not while the party travels); off: shown as a note only, as before only the game clock tells"),
            F(MapCatch, "World map caught up in place", "both", "the world map's places (revealed locations, opened roads, closed locations) are compared also while a copy is off the world map, and a joined copy that lacks some of the host's takes them in place (no reveal actions run here, no save loaded); where the party stands still needs the host's save; off: compared on the world map only and a difference loads the host's save, as before; never run in the game yet"),
            F(Rearm, "New differences get new tries", "client", "after three reloads that did not cure a story difference, automatic reloads stop as before, but a story value that differs later and was not part of it (a time skip, a kingdom day, a quest) starts the corrections and reloads again; off: nothing reloads automatically until the copy is in step again or the button is used"),
            F(ReadyOnce, "Save kept ready sent once per player", "host", "a player who asks again after loading the save kept ready gets a freshly made save, and a save kept ready that was made in a loading screen or mid-journey counts as out of date once the world map shows something else; off: the same kept save may be sent again while the host's story check sees no change"),
            F(BuffParams, "Buff caster level and DC from the host", "both", "a buff your copy takes from the host's list (a spell's sleep, stun or entangle, a party member's own spell) gets the host's caster level, DC and spell level, so its round saves and bonuses are the host's; needs it on the host too; off: such a buff has caster level 1 and DC 11 on your copy"),
            F(HostGameOver, "Game over only with the host", "client", "the story's game-over action (a failed story deadline, a fatal answer) does not end your game unless the host's game is over too; a line says so and your copy follows the host's save; off: it ends your game on its own as before"),
            F(SyncButton, "Sync to Host button", "client", "the joined player's window button 'Sync to Host' asks twice (a second press within 8 s confirms), then catches up from the host's state and loads the host's save only if that is not enough, and waits 30 s before it can be used again; off: the old 'Out of step?' button, one press, no wait; never run in the game yet"),
            F(Playreport, "Automatic playtest reports", "both", "when the state check finds the copies out of step, a player's connection is lost, the game throws a burst of errors, or a copy's game ended without closing in its last run, the host collects every copy's logs and a state summary into one folder (logs/reports, or the folder in report-folder.txt; at most 8 MB a copy, sent in the background); the 'Report a problem' button works either way; off: only the button"),
            F(PrecheckAuto, "Check before playing by itself after a join", "host", "the host runs 'Check before playing' with every copy once a newly joined player has been in step for 15 s (and again after a rejoin), so differences only that check sees (game language, difficulty options, turn-based and auto-pause settings, other game content, low disk space) are shown in both windows without anyone pressing the button; a difference stays in the window's warnings; off: only the button"),
            F(PartyWipe, "Party wipe decided by the host", "client", "your copy's own party-defeated check is off: when every character here is down while the host's game goes on, a line says your copy waits for the host's snapshots, and your game ends only with the host's (the game-over screen of 'Game over shown to joined players'); off: the game's own check runs on your copy and a moment with the whole party down here ends your game; never run in the game yet"),
            F(ShowGameOver, "Game over shown to joined players", "client", "when the host's game ends (the party was wiped, a character the story needs died, the kingdom fell, a quest failed) your copy shows the game-over screen too, with the host's reason, and you wait for the host to load a save (yours follows); off: your copy plays on behind the notice as before; never run in the game yet"),
            F(InspectHost, "Monster knowledge from the host", "both", "knowledge checks on enemies (what the inspect tooltip and the enemy info show) are rolled by the host's game alone; your copy rolls none of its own (no extra Knowledge line in your combat log) and shows what the host's party knows, a moment after the host; needs it on on the host too (until the host's first list comes, your copy rolls its own); off: each copy rolls its own, and the host's save replaces yours at every hand-off"),
            F(KillHost, "Deaths by save-or-die from the host", "client", "a save-or-die spell (Phantasmal Killer and the like) kills a unit on your copy only when it died on the host: your copy's own failed save no longer kills it, the host's death reaches you with its corrections a moment later; off: your copy kills by its own save, and a unit the host's save spared dies on your screen and is stood up again seconds later"),
            F(PartyUndo, "Host's party back after a refused pick", "client", "when you confirm the party screen and the host does not take your pick (its own party screen is open, it is busy, another area), the host's party is put back on your copy at once and a line says why; off: your pick stays on your copy until the state check loads the host's whole save, as before"),
            F(MsgBudget, "Spread a message backlog over frames", "both", "after a stall (a slow frame, alt-tab), at most 50 ms of a frame goes to the messages that piled up; the rest are handled in the next frames, in the order they came; off: all of them in one frame, as before"),
            F(SpawnPace, "Make the host's new units a few per frame", "client", "units the host made by itself (camp attackers at night, the test bot's crowds) are made on your copy a few per frame instead of all in the frame their news arrives, so a big wave does not stop your game for seconds; off: all at once, as before"),
            F(PartyXp, "Experience per character from the host", "client", "each character's experience is set to the host's own figure for that character, and the state check compares it per party member; off: the difference of the main character's experience is added to every party member as before (a character that gained more or less than the main character on the host keeps a different figure)"),
            F(SaveAsks, "Count why the host's save was asked for", "client", "each time your copy asks for the host's whole save, one log line names the cause (which state-check keys, a refused level-up, the button, ...) and the last request your copy sent within 10 s before; the counts go into the bot's result file (report only: changes nothing in the game); off: not counted"),
            F(TbHost, "Host decides turn-based mode", "client", "your copy uses the host's turn-based mode setting while joined (set at join and whenever the host changes it, the way the game's own button does) and puts your own back when you leave; the turn-based button and key on your copy are refused with a line; off: each copy keeps its own setting and the mod only warns when they differ"),
            F(RequestWait, "Say when the host does not answer", "client", "an item use, a copy, a camp, an exit, a world-map click, a skill-check object or a conversation answer that your copy sends the host waits for the host's 'handled' signal; a second click on the same thing while it waits is still sent as before, a load forgets them, and when none comes in time (15-20 s, longer on a slow connection) one line says the host did not answer and nothing changed here; off: no line, as before"),
            F(DlcImportHost, "DLC imports are the host's", "client", "your copy does not offer or make a DLC import of its own (the Varnhold's Lot import window that the game opens after an area load when it finds a finished DLC save among your saves); a line says the host decides imports, and an import the host makes reaches you with the host's save; off: your copy offers imports from your own saves, and one you accept is on your copy only until the host's next save takes it away"),
            F(LevelCheck, "Check a level-up before its window opens", "client", "before the level-up window opens on your copy, the cases the host would refuse are checked (another player's character, a fight here, or this character or the party in a fight on the host, dead, another level or too little experience on the host); then the window does not open and a line says why, so no choice is lost and no host save follows; off: the window opens, and a level-up the host refuses after you confirm it loads the host's save"),
            F(RewardHost, "Conversation rewards are not taken twice", "client", "items and gold that a conversation or a level script gives the party on your copy are not reported to the host as something you picked up; the host's own run of the same reward reaches you with its totals, as before; off: your copy reports them as pick-ups and the host takes the same items and coins again from containers and bodies nearby (the reward counts twice and the loot is gone)"),
            F(Recording, "Session recording", "both", "every message sent and received is recorded to logs/recordings (for replaying a bug; changes nothing in the game); off: the recording ends at once and nothing more is recorded"),
        };
        /// <summary>
        /// Opt-in switches (thread "rng"): diagnostics that are off by default. They are not in All, so "all on",
        /// OffCount, OffNames and the state of the "newer features" stay as before; safe mode turns them off too,
        /// "All on" leaves them as they are, and switches.txt lists one only while it is on.
        /// </summary>
        static readonly List<FeatureInfo> _optIn = new List<FeatureInfo>
        {
            D(StateHash, "State hash (report only)", "both", "both copies hash the game's own save data, section by section, and differences are logged with their place (logs/statehash-*.txt); changes nothing in the game; off by default since 2026-12-07 (run C: an area check was 9 MB of JSON, about 10 s of CPU, one item alone 1.2 s, 4-17 ms/frame on average); test scenarios switch it on themselves"),
            O(CastFix, "Take the host's spell slots and ability uses", "client", "when your own character's ability uses or spell slots have differed from the host's for 10 seconds out of combat, your copy asks the host and sets them to the host's figures; off: differences are only listed (they stay until the next rest or load)"),
            O(ClockBack, "Game clock set back to the host's", "client", "when your game clock is a minute to an hour ahead of the host's (a conversation or book page skipped time on your copy only), it is set back to the host's in one step after 10 s, outside fights; buffs and lingering areas then end when the host's do (the host's buff list, \"buffends\" and \"areafollow\" correct the few made while ahead); off: it stays ahead until the host's clock catches up (more than an hour ahead: the host's save, as before); never run in the game yet"),
            O(SpellPrepFix, "Host applies your spell preparation", "both", "the host prepares a joined player's own characters the way that player did (never another player's, never in combat, nothing when it is already the same), so the host casts from it and its saves keep it; joined copies follow the host's table; off: the host only reports the difference, and the preparation is replaced by the host's next save as before").MustMatch(),
            O(ProneHost, "Host decides who is knocked prone", "both", "trips and knockdowns are rolled on the host only; the host sends who lies prone and your copy lays them down and stands them up the same; off: each copy rolls its own trips (a character can be on the ground on one copy only); never run in the game yet").MustMatch(),
            O(StealthHost, "Stealth from the host", "both", "who is hidden (sneaking characters, enemies in ambush) is decided by the host's rolls: your copy rolls no stealth or spotting of its own and shows the host's result, so the enemies that spotted your scout on the host's game have spotted it on yours; your stealth button takes effect about one round trip later; switch it on on both copies; off: each copy rolls its own stealth as before").MustMatch(),
            O(ConfusionHost, "Host rolls confusion rounds", "both", "a confused character's round (act normally, do nothing, hurt itself, attack the nearest) is rolled by the host's game alone and sent; a joined copy rolls none of its own, so player 2 may give orders exactly in the host's act-normally rounds, and in the other rounds every order the game gives the character (its AI's attacks too) is the host's (#428); needs it on on both copies; off: each copy rolls its own round (only the forced order itself is the host's)").MustMatch(),
            O(PitHost, "Host rolls pit saves and climbs", "both", "a pit spell's Reflex save and the climb out of the pit are rolled by the host's game alone and sent; a joined copy waits up to 30 s for the host's save and climbs out only when the host's creature did, so the same creatures are in the pit on every copy; needs it on on both copies; off: each copy rolls its own").MustMatch(),
            O(CloudSkip, "Keep co-op saves out of Steam Cloud", "both", "the game's own Steam Cloud copy of saves does not upload or delete the mod's \"Coop sync\" handoff saves, so a nearly full cloud does not lose old real saves to make room for them; your own saves are left to the game; off: the game uploads them like any save"),
            O(ItemEnchant, "Item enchantments from the host", "both", "enchantments an item has beyond its blueprint's own (added by a vendor or a script) are sent with the item's state and your copy adds the ones it lacks, so a +1 weapon is +1 on both; ones only your copy has are listed, not removed (they may be a buff's); needs it on on both copies; off: they are only listed in the state check as before; never run in the game yet").MustMatch(),
            O(JournalRefresh, "Redraw the journal after a quest repair", "client", "when your copy has corrected quests in place from the host's detail and your journal is open, the game is told to redraw it (otherwise it shows the repair only when opened again); off: no redraw; never run in the game yet"),
            O(InfluenceCheck, "Companion influence in the state check", "both", "each copy lists the influence figures it can find for the party's companions (and the flags named like influence) in the state check, report only: a difference is shown with both values and never counts as one, never loads a save; off: not listed; never run in the game yet"),
            O(RomanceCheck, "Romance counters in the state check", "both", "each copy lists its started romance counters (the game's BlueprintRomanceCounter: value flag with its min and max flags) in the state check, report only: a difference is shown with both values and never counts as one, never loads a save (story.flags already compares and repairs the flags themselves); off: not listed; never run in the game yet"),
            O(LobbySearch, "Find the host's new public lobby by a search", "client", "when the host's Steam lobby was re-created and your reconnect cannot read the host's presence (you are not its Steam friend), your copy searches public lobbies for the host's id and joins the lobby found, so you come back without a new join code; friends-only lobbies are not found by a search (friends use the presence); off: the reconnect goes to the last lobby only; never run in the game yet"),
            O(HostLists, "Results of the host's skill-check objects and traps", "both", "map objects that a script hid or showed on the host are hidden or shown on your copy too; when the host's skill-check object or trap ran actions that only its save can bring (units appearing, a cutscene, a teleport), your copy asks for the host's save at the next quiet moment; needs it on on both copies; off: such objects stay as your copy has them until the host's next save; never run in the game yet"),
            O(GuardHost, "Guards spot you on the host only", "client", "a level's guard that starts a conversation, a fight or a summon when it spots a party member (the Irovetti tent guards, the Axiomite lair boss, the Lostlarn iron golem, Tsanna) does so only from the host's view; your copy's guards no longer spot anyone themselves, so a character sneaking past cannot start the fight on your copy alone; when the host's guard summoned units your copy asks for the host's save; off: each copy's guards spot on their own, as before; never run in the game yet"),
            O(ListTeleport, "Follow the host's climb and jump teleports", "client", "when the host's skill-check object or trap moved the party (a failed climb or jump, a ledge, a bridge), your copy follows the move the way it follows any teleport of the host's (the area part it went to, or the story travel to another area) and no longer loads the host's save for it; hit points it took come with the usual corrections; units, cutscenes and other things only a save brings still ask for it; off: every such move loads the host's save at the next quiet moment; never run in the game yet"),
            O(ScriptRolls, "Host rolls scripted checks and random picks", "both", "skill checks and random picks that level scripts and cutscenes make outside conversations (RollSkillCheck, RollPartySkillCheck, RandomAction, RandomPartyUnit) are rolled by the host's game and sent on the host decision channel; your copy uses the host's result for the same run of the same element (inside a lingering area's round, such as an enemy's gaze: the same area, the same creature and the same round) when it is there and otherwise rolls its own and logs it, so story branches go the same way on both copies; needs it on on both copies; off: each copy rolls its own (conversations take the host's results either way); never run in the game yet"),
            O(SpawnPicks, "Random picks in a spawner's actions follow that spawner", "both", "with 'scriptrolls' on, a random pick in the actions a level's spawner runs on the unit it just made (the illusion shapes of the Lostlarn Keep waves) is paired with the host's by that spawner, not by its place in the run order, so a wave whose units appear in another order on your copy still gets the host's pick for each unit; needs it on on every copy; off: such picks are paired by their count of runs in the area, as before; never run in the game yet").MustMatch(),
            O(SceneSteps, "Cutscenes follow the host's steps", "both", "the host sends how far each track of a cutscene has got and the random waits, animation times and track picks its game made; your copy plays the same cutscene command by command no earlier than the host, with the host's random values, skips the tracks the host's cutscene skipped and opens its gates in the host's order, so a game action inside a cutscene (a spawn, a flag, a fight) runs at the same point on both copies; your copy plays on by itself (and says why in the log) when the host did not start the same cutscene within 10 s, finished it, sends no steps, or made no step in it for 60 s; background cutscenes and repeating idle tracks are left alone; needs it on on the host; off: each copy plays its own cutscene at its own pace with its own dice, as before; never run in the game yet"),
            O(MirrorHost, "Mirror Image images from the host", "both", "your copy never uses up a Mirror Image image itself; the host sends which images each unit has left and your copy removes the others (images your copy never had cannot be added); off: each copy picks its own image on every attack and the images differ; never run in the game yet").MustMatch(),
            O(AttackHost, "Host rolls attacks", "both", "every attack roll (hit or miss, critical and its confirmation, concealment and miss chance) uses the host's dice: the host sends the dice it drew for each attack and your copy draws the same for the same attack, so the combat log, the floating texts and on-hit effects show the host's result; an attack your copy makes before the host's result is there (your own characters' swings, usually) is rolled here as before and corrected afterwards; needs it on on both copies; off: each copy rolls its own attacks; never run in the game yet").MustMatch(),
            O(D20Chance, "Host rolls the chance of rerolled d20s", "both", "buffs that replace a d20 with a fixed number on a percentage chance (the Lantern King's curse: 10 to 40 % natural 1s for the party, natural 20s for its enemies) draw that chance on the host only and send it; your copy applies the host's answer to the same roll and draws none of its own; needs it on on both copies; off: each copy draws its own chance; never run in the game yet").MustMatch(),
            O(VisibleHold, "Hold deaths and buffs until the host agrees", "client", "a death or an added buff that your copy rolled itself (a death effect, an on-hit or spell save, an attack rolled here) is held back for at most 1.5 s until the host's correction comes: shown when the host has it too, never shown when it does not, instead of appearing and being taken back; off: shown at once and corrected afterwards; never run in the game yet"),
            O(AttackWait, "Swings wait for the host's dice", "client", "when your copy's character (or an enemy the host ran first) is about to land a swing, your copy waits until the host's dice for that attack have arrived, for at most 1.5 s, and then draws the host's dice: the hit, miss or critical, the combat log line and the on-hit effects are the host's at once, with no roll of your own that is dropped and corrected a moment later (no flicker in hit points, experience or kills). A short pause (one round trip) between the swing landing and its result showing; after 1.5 s without the host's dice the swing goes on and rolls its own, as before; needs \"attackhost\" on both copies; off: your own swings roll at once and are corrected afterwards; never run in the game yet"),
            O(ScriptUnits, "Units from scripts get the host's ids", "both", "the host names the units its level scripts make (reinforcement waves, spawned and summoned story characters); your copy pairs each with the one its own script made, makes the ones it did not make under the host's ids, and hides a twin its script made later; switch it on on both copies; off: such units are matched only in a fight, by kind within 20 m, as before; never run in the game yet"),
            O(ScriptTravel, "Story travel waits for the host", "client", "when a conversation, cutscene or trigger takes the party to another area (a story teleport, the kingdom, leaving the capital, the dungeon), your copy does not load that area by itself but waits for the host's save from its loading screen, so you see one loading screen instead of two; teleports inside the area still run; off: your copy loads the area itself and then the host's save once more, as before; never run in the game yet"),
            O(PairClosest, "Pair look-alike units by the closest match", "client", "when your copy pairs the host's units with its own units of the same kind (a script's wave, a summon, the Lantern King's clones, which share one kind and one name), the closest pairs are made first, so two look-alikes standing near each other are not swapped and then pulled across the room by the corrections; off: each host unit in turn takes the nearest of your units, as before; never run in the game yet"),
            O(ItemTrig, "Item triggers from the host", "client", "a level's item trigger (story actions that run when a certain item enters or leaves the party's inventory) runs on your copy when it runs on the host, once, and never from your copy's own inventory changes; the host's inventory corrections used to fire it on your copy at another moment, and again whenever a correction took the item away and gave it back; off: your copy fires its own item triggers as before and the host's are only logged; never run in the game yet"),
            O(LootTrig, "Loot container scripts run on the host", "both", "a loot container's own actions (when an item is taken out of it, or its loot window is closed; some chests spawn enemies or start a fight this way) run once, on the host, whoever looted it; a joined copy never runs them itself and asks for the host's save when they brought units, a cutscene or a teleport; needs it on on every copy; off: each copy runs a container's actions itself, so a joined player's chest could spawn enemies on their copy only; never run in the game yet").MustMatch(),
            O(NpcCheck, "Other units' hidden state and sides in the state check", "both", "the state check lists the area's units (not the party's) that a script took out of the game, and those whose side a script changed (made hostile, neutral or another faction), report only: a difference is shown with both values when it lasts two checks, never counts as one, never loads a save; it shows where a script ran on one copy only; off: not listed; never run in the game yet"),
            O(ZoneCheck, "Script zones on or off in the state check", "both", "the state check lists the loaded area's script zones (the invisible areas that start a scene, a fight or a spawn when someone steps in) that are switched off or out of the game, report only: a difference is shown with both values when it lasts two checks, never counts as one, never loads a save; it shows a zone a script (a night trigger, a once-only zone that fired) switched on one copy only; off: not listed; never run in the game yet"),
            O(DialogHist, "Dialog history in the state check", "both", "the state check compares the game's dialog history (how many cues were shown, answers chosen, conversations seen and skill-check results kept, with a hash over each list), report only: a difference is shown with both values when it lasts two checks, never counts as one, never loads a save; conditions on what was said decide later answers and area triggers, and this history reaches your copy only with the host's save; off: not compared; never run in the game yet"),
            O(BuildCheck, "Party builds, conditions and load in the state check", "both", "the state check compares each party member's build (race, classes and archetypes, base ability scores, skill ranks, feats and features with their ranks), temporary hit points, nonlethal damage, conditions (stunned, paralyzed, fatigued, blind and the like), equipment weight and encumbrance, and travel weariness, and the camp's settings (rations from the stash, the recipe) with the party's load, report only: a difference is shown with both values when it lasts two checks, never counts as one, never loads a save; a level-up still waiting for the host's answer is not compared; off: not listed; never run in the game yet"),
            O(PoolSync, "Units made for the host join its summon pools", "client", "when your copy makes a unit the host's level script made (because your copy's own run of the script made none), the unit joins the same summon pools as on the host, so a later script step that acts on the whole pool (turn the wave hostile, remove it, count it) includes it on your copy too; off: such units join no pool on your copy and those steps leave them out; never run in the game yet"),
            O(HealthTrig, "Health and damage triggers from the host", "client", "when a health or damage trigger fires on the host (a boss below half health calls a second wave, plays a cutscene or turns; a breakable wall gives way), your copy runs the same trigger's actions once, as the game does on the host (your copy never sees these triggers fire itself, because the host deals the damage); off: they happen on the host only and your copy logs each one once; never run in the game yet"),
            O(SceneSets, "Area scenes from the host", "both", "which extra scenes an area loads (a vendor and their crowd, a camp, a group of units that only stands there after some story step or with some companion in the party) is the host's pick: your copy loads the scenes the host loaded and none it did not, so no unit stands on one screen only; the host picks a DLC scene only when every player has that DLC (a DLC only the host has no longer adds its vendor or units to an area while someone without it plays); a scene the host has that needs a DLC your copy lacks is left out and said once; off: each copy picks from its own DLC, party and story flags at the moment it loads; never run in the game yet").MustMatch(),
            O(ZoneHost, "Script zones from the host", "both", "whether a character walks into or out of a script zone (the invisible areas that start a cutscene, a fight, a spawn or a bark when someone steps in) is decided by the host's game alone: your copy runs no zone of its own and runs the host's enters and exits, in order, once each, with the same actions, so a scene a zone starts on the host starts on your copy too and never on yours only; a zone or character your copy does not have yet waits up to 5 s; needs it on on both copies; off: each copy decides from its own positions, and a zone grazed on one copy fires there only; never run in the game yet").MustMatch(),
            O(RoundsaveHost, "Host rolls per-round saves", "client", "your copy rolls no save of its own for conditions that end on a save each round (Hold Person) or kill on a failed one; the host's result reaches you with its corrections, so a held unit stays held on your screen until the host's save frees it; off: your copy rolls its own each round against the wrong DC and the unit flickers free; never run in the game yet"),
            O(SaveBuffHost, "Host decides buffs from saving throws", "client", "when a spell, an area's round or an on-hit effect gives or takes a condition by a saving throw (Sleep, Color Spray, Glitterdust, Web) your copy does not apply the result of its own dice: the buff comes from the host's game with its corrections a moment later, so a unit is never asleep on your screen only; the same for buffs a spell gives by a random pick (a random branch, random targets) or by a skill check (a spell's skill-check branch, Demoralize's Shaken): your copy leaves them to the host instead of putting them on its own pick; off: your copy applies its own result and the host's list corrects it half a second later; never run in the game yet"),
            O(QuestClock, "Quest deadlines from the host", "client", "your copy runs no quest deadlines of its own (an objective failing when its days run out, a timed story trigger): the host's copy runs them, its quest states are copied in place and the rest comes with its save; off: each copy runs its own deadlines on its own clock (one can fail on your copy only); never run in the game yet"),
            O(StoryBox, "Story questions answered by the host", "both", "a story question in a message box (a yes/no box from a conversation, cutscene or area script, the kingdom's 'spend time' box) is answered by the host: your copy shows the question as a line and does what the host chose when its answer comes; needs it on on both copies; off: each player answers their own box and each copy runs its own branch (the kingdom's 'spend time' answer never runs a kingdom day on your copy either way); never run in the game yet").MustMatch(),
            D(BoxSpeaker, "Story questions in a conversation answered by its speaker", "both", "with \"Story questions answered by the host\" and \"The player who starts a conversation answers\" on, a yes/no box that a conversation answer opens (\"Are you sure?\") is answered by the player who picks that conversation's answers: only their copy shows it, their click is sent to the host, the host checks that they still answer and the box is still open, runs that button and every copy follows; the host takes the box over and answers it itself when that player leaves, hands the conversation on, is away for 10 s or has not answered in 45 s; needs it on on both copies; off: the host answers every story box, as before; never run in the game yet").MustMatch(),
            O(HoldSlow, "Hold-to-play speed for everyone", "both", "while any player holds the game's hold-to-play key, every copy runs at the game's slowed speed for it (60%), not only the holder's; switch it on on every copy; off: the holder's copy alone runs slowed (the pause change still reaches everyone); never run in the game yet"),
            O(SkipAutosave, "No game autosaves on a joined copy", "client", "your copy skips the game's own autosaves while joined (after story scenes, on area changes, after level-ups, rests and kingdom days): no hitch and no co-op autosaves in your own save list; the host's saves are the ones that count; your quicksaves and manual saves are kept; off: the game autosaves on your copy as it would alone"),
            O(PartyAsk, "Party screen asks the host", "both", "confirming the party screen on your copy changes nothing there: it asks the host, and the party changes on your copy when the host's party comes back (one round trip later); a party the host does not take leaves yours as it was, with a line saying why; every party change the host makes, its own or yours, is sent to every copy, so none of them loads the host's save for it; needs it on on both copies; off: your pick is made at once and put back if the host refuses (partyundo), and the host's own changes reach you by its save; never run in the game yet").MustMatch(),
            O(OwnLayout, "Keep your own action bar and formation", "client", "before your copy loads the host's save it writes down your own characters' action bar order, helmet and backpack visibility and the formation, and puts them back 2 s after the load (your copy only, nothing is sent); off: each host save brings the host's copy of them, as before; never run in the game yet"),
            O(DialogDecide, "Conversation checks paired by cue", "both", "a skill check in a conversation takes the host's result for the same conversation, cue and skill and the same run of it (the host decision channel), not simply the next result that came; when the host's result is not there your copy rolls its own, says so in the log and counts it, and a result that comes later is compared and dropped, never used for the next check; switch it on on both copies; off: the next host result is used, whichever check it was for, as before; never run in the game yet"),
            O(DialogActor, "Conversation's random speaker from the host", "both", "when a conversation answer is spoken by a random party member (the raven's demand for a name, refused), the host sends which member its game drew and your copy uses the same one, so the answer's actions and the lines that follow are the same on both copies; when the host's pick is not there your copy draws its own and logs it; off: each copy draws its own speaker; never run in the game yet"),
            O(RepairParty, "Party list corrected in place", "client", "when the state check finds your party (who is in it) different from the host's, your copy asks the host for its party and puts it on your copy with the game's own party call (as the party screen does), outside fights and conversations; off: the host's whole save is loaded for it; never run in the game yet"),
            O(RepairLevels, "Missed level-ups replayed in place", "client", "when the state check finds a character's level lower on your copy than on the host's, and the host still has the choices of those level-ups from this session, your copy replays them as the level-up window does (at most 4 levels; never lowers a level); off: the host's whole save is loaded for it; never run in the game yet"),
            O(RepairRoster, "Recruits corrected in place", "client", "when the host has recruited a companion your copy has not, and your copy has that same companion waiting on its lost list, your copy recruits it with the game's own Recruit action (no story actions run, no party screen); a companion your copy does not have, or one that left on the host, still needs the host's save; off: the host's whole save is loaded for it; never run in the game yet"),
            O(SaveParts, "Send only the changed parts of a save", "both", "a joined copy keeps a copy of the host's last save it loaded, and the host then sends only the parts of the next save that changed (areas not visited since stay out); your copy rebuilds the whole save from them and uses it only when it is byte for byte the host's (SHA-256), else the host sends it whole; the first save after joining or reconnecting always comes whole; switch it on on both copies; off: every save is sent whole; never run in the game yet"),
            O(SaveCarry, "Keep the host's saves between sessions", "both", "with \"Send only the changed parts of a save\" on, the host saves your copy keeps (up to three, in the mod's session folder) stay there when the session ends, and the host remembers which parts each save it sent was made of (names and sizes only, sent-save-dirs.bin in the mod folder); when you reconnect, or join the same campaign another day, the first save sent is only what changed since one of them instead of the whole save; your copy uses the result only when it is byte for byte the host's save (SHA-256), else the whole save follows; costs the disk space of up to three saves; off: kept saves are removed when the session ends, as before; never run in the game yet"),
            O(SavePack, "Pack saves smaller for sending", "both", "with \"Send only the changed parts of a save\" and \"Save work off the main thread\" on, a save of 2 MB or more is sent with its parts uncompressed and the whole packed with bzip2 (about half the bytes or less, the first save after joining too), and your copy compresses each part again with the game's own zip library and uses the result only when it is byte for byte the host's save (SHA-256), else the host sends it as before; the host packs only for players whose copy said it can unpack (switch on and the game's zip library found); off: saves go as before; never run in the game yet"),
            O(SaveWorkerSwitch, "Save work off the main thread", "both", "with \"Send only the changed parts of a save\" on, the host reads the save, hashes it and builds its changed parts on a background thread instead of in the one frame the save is ready, and your copy rebuilds the host's save from its parts and keeps its copy of it there too, instead of in the frame the save arrives (for a large save each of those frames could take seconds); the save goes out, and is loaded, when that is done, the same bytes as before; saves under 2 MB stay in the frame; off: all of it in those frames, as before; never run in the game yet"),
            O(ClickFeel, "Your own moves: glide, not jump", "client", "after you order your own characters to move (they start at once on your copy either way), your copy corrects them only where the host disagrees, and gently: while the host still walks the character a round trip behind, no correction pulls it back; a difference on a character that stands glides instead of jumping; a move the host refused stops on your copy too; attacks, spells, items and interactions are unchanged; off: own characters jump to the host's position beyond the allowance and a refused move walks on; never run in the game yet"),
            D(LoadProbe, "Heap probe per load", "both", "a forced collection when a load starts and 8 s after it ends, and the heap's difference per load is logged (and in the soak's samples as heap.load_delta_mb); a load that keeps memory shows a positive step each time; costs a hitch of up to a second per load; off by default (a measurement mode for soaks)"),
            O(LoadQuietSwitch, "Quiet loads", "both", "while your copy loads a save (the host's, or the host's own), the mod does less: the host's position corrections that arrive are dropped unread (only the newest would be used, and none during a load), and its own background work (the 5-minute client-autonomy log write, portrait hashing) waits until the load is over; memory before, during and after each load is logged either way; off: everything runs during the load as before; never run in the game yet"),
            O(MotionFollow, "Host's enemies walk on your copy", "both", "the host sends where each enemy, neutral and summon it runs is walking to; your copy gives the unit its own move order there, so the game walks and animates it instead of sliding it in short glides with pauses; position corrections only step in when it drifts beyond the allowance; never an attack or spell on your copy; not in turn-based fights; switch it on on both copies (the host sends, your copy follows); off: glides as before; never run in the game yet").MustMatch(),
            O(OrderHost, "Host runs the game's orders for characters it took over", "both", "when the rules take a party member away from its player (confused, charmed, dominated, frightened: not directly controllable), every order the game gives it is run by the host's game and sent to the others, and the other copies cancel their own, whoever owns the character; the same for orders a story script or a cutscene gives a party member; needs it on on both copies; off: such orders follow the owner like a click (only confusion's own forced order is the host's); never run in the game yet").MustMatch(),
            O(SummonOwner, "Summons obey their summoner's player", "both", "a creature a party member summoned (one the game lets you control) obeys the player who controls the summoner: that player's clicks move it and make it attack, the host's game runs them, and other players' clicks for it are refused like clicks for another player's character; its own AI follows the same player (and the host while that player is away); needs it on on both copies; off: summons are the host's, and a joined player's clicks on their own summon are cancelled; never run in the game yet").MustMatch(),
            O(Entitytable, "Every copy knows whose characters are whose", "both", "the host keeps one table of who owns, summoned and controls each character (step S2 of docs/research/players-architecture.md) and sends it to every copy when it changes: a player who leaves keeps their characters in it while the host plays them, and every copy knows the host's summons before anyone clicks them; who may give orders is unchanged; off: a player who leaves hands their characters to the host outright, as before; never run in the game yet"),
            O(VerbGate, "The host checks every request about a character once", "host", "requests a joined copy sends about one character (toggles, stealth, spell preparation, using an object, ending a turn, ...; list in src/Verbs.cs) are checked in one place on the host before anything is done: the character must be under the asker's control now, and a refused one tells the player why and ends the wait at once (step S3 of docs/research/players-architecture.md); requests with their own refusal (item use, scroll copy, level-up, turn delay) are only counted; off: each request's own check, most of them silent; never run in the game yet"),
            O(RecStream, "One stream for state every copy keeps", "both", "the host sends state that every copy keeps (first the table of who owns and controls each character) as records: each player gets only what changed since the last frame it confirmed, a whole set every 30 s or when one went missing, and players on the same frame share one message (step S4 of docs/research/players-architecture.md); needs it the same on every copy; off: the table goes whole every time it changes and every 10 s; never run in the game yet").MustMatch(),
            O(SnapDelta, "Send only what changed in snapshots", "both", "the host sends each player only the units that changed since the last snapshot that player's copy confirmed, with a whole snapshot on join, after a load, when a confirmation is missing and every 10 s; your copy rebuilds the whole list from it, so what it corrects is the same; far fewer bytes in big fights; needs it on on both copies (with it off on either, whole snapshots as before); never run in the game yet"),
            O(BuffEnds, "Buffs end when the host's do", "client", "a buff that the host's character and yours both have (a spell each copy cast itself, a rolled duration such as 2d4 rounds) is set to end when the host's ends, once the two have been more than a round apart in two corrections in a row; so it no longer ends early here and comes back with the wrong caster, or lingers here until the host's corrections take it away; off: each copy keeps its own end as before; never run in the game yet"),
            O(BuffStacks, "Stacking buffs counted like the host's", "client", "a buff that stacks (several of one kind on one character, poison-like) has as many instances on your copy as on the host's: missing ones are added and extra ones taken away, a few per correction, after two corrections agree (#324 item 1); off: buffs are matched by kind only, so two stacks on the host and one here look the same; never run in the game yet"),
            O(AreaHost, "Host rolls area spells' spell resistance", "both", "when a creature with spell resistance walks into a lingering area spell (Web, Stinking Cloud, Cloudkill, an enemy's aura), whether the spell gets through is rolled by the host's game alone and sent; your copy keeps the creature outside the area for up to 1.5 s until the host's result is there and then uses it for the rest of that spell, so the same creatures are caught on every copy (rolls its own, logged, when nothing comes in time); needs it on on both copies; off: each copy rolls its own; never run in the game yet").MustMatch(),
            O(SrHost, "Host rolls single-target spell resistance", "both", "whether a spell aimed at one creature gets past its spell resistance is rolled by the host's game and sent; your copy uses the host's result when it is there (forcing its own rule to match) so the debuff, buff or summon happens on every copy or on none; a spell your copy casts before the host's result is there keeps its own roll and is compared afterwards; needs it on on both copies; off: each copy rolls its own; never run in the game yet").MustMatch(),
            O(SrWait, "Spells wait for the host's spell resistance roll", "client", "when a spell cast on your copy (by your character or one the host ran first) reaches a creature with spell resistance, its effect on that creature waits until the host's spell resistance result has arrived, for at most 1.5 s (more on a slow link), so whether it got through is the host's every time (a dispel spell's effect on a creature waits the same way for the host's dispel result, with dispelhost on), also for your own character's spells, which your copy runs one round trip before the host; the spell's animation and projectile are not held; after the wait it rolls its own as before; needs \"srhost\" on every copy; off: your own spells roll their own and the host's result comes too late; never run in the game yet"),
            O(DialogCue, "Host picks random conversation cues", "both", "when a conversation step picks its next line at random (some barks, ambient chatter and branching lines), the host's game picks and sends it and your copy shows the same line, so the answers that follow still fit and the conversation is not dropped for the host's save; with no result yet your copy picks its own and compares afterwards; needs it on on both copies; off: each copy picks its own; never run in the game yet").MustMatch(),
            O(DispelHost, "Host rolls dispel magic", "both", "whether a dispel magic check removes a buff or ends an area spell is rolled by the host's game and sent; your copy removes it only when the host's result says so (nothing is removed here before it arrives, and the host's buff list then corrects it), so a buff no longer vanishes here and comes back, or stays here and goes there; needs it on on both copies; off: each copy rolls its own; never run in the game yet").MustMatch(),
            O(HostTurns, "Taking turns at hosting", "both", "host: an 'End session and hand over' button saves once more and sends that save, with who controls whom, to everyone joined before the session ends; your copy: keeps such a save as a file of its own in your saves folder ('Coop handed over <date> <time>.zks', never replaced or removed by the mod) and who controls whom in the mod's folder, so when you host from that save the others get their characters back; off: the button is not offered, and a handed-over save is only the received save that the next one replaces; never run in the game yet"),
            O(AreaFollow, "Lingering area spells follow the host", "both", "the host sends every 0.25-1 s which lingering area spells (Grease, Web, Stinking Cloud, pits, enemy auras) it has and who stands in each; on your copy a creature is inside an area exactly when it is inside on the host, so the area's effects run for the same creatures (the saves and buffs themselves stay with savebuffhost and roundsavehost); an area your copy has and the host does not (a cast interrupted on the host) keeps everyone out and is ended after 3 s; an area the host has and your copy does not is logged and its look is shown on the ground, without its effects; needs it on on both copies; off: each copy decides who is inside from its own positions; never run in the game yet").MustMatch(),
            O(MercAsk, "A joined player makes their own mercenary", "both", "when a joined player chose the conversation answer that hires a mercenary, the character window opens on that player's copy instead of the host's; its finished choices (the same plan a level-up sends, plus the look and birthday) go to the host, which checks the gold, makes the character the way the game makes imported companions, pays, hands it to that player and sends its save; a refusal (not enough gold, combat, the host's own character window open) changes nothing and says why; off: only the host makes mercenaries, as before; never run in the game yet").MustMatch(),
            O(FizzleHost, "Lost spells from the host", "both", "a spell the host's game loses to a failed concentration check (damage while casting, casting while entangled or grappled) is lost on your copy too, with the game's interrupt effect, and your combat log gets the host's concentration roll; your copy rolls no concentration checks of its own; needs it on on both copies; off: each copy rolls its own difficult-casting check and a spell lost on the host still goes off on yours; never run in the game yet").MustMatch(),
            O(CastWait, "Your spells wait for the host's verdict", "both", "when your own character casts, your copy runs the cast one round trip before the host; the spell's effects on its targets now wait until the host says the cast went through or was lost (a failed concentration check, arcane spell failure or Use Magic Device roll), for at most 1.5 s (more on a slow link), so a spell the host lost does not summon, teleport or hurt anything on your copy; the animation, projectile and spell slot are not held; needs \"fizzlehost\" and the same setting on every copy; off: a spell the host lost still lands on your copy when the host's word comes late; never run in the game yet").MustMatch(),
            O(FacingHost, "Standing units face the host's way", "both", "the host sends which way each standing unit faces; your copy turns an enemy, neutral, summon or another player's character that stands here too to the host's facing when the two have differed by more than 20 degrees in two corrections in a row (at most once a second per unit; never your own characters, never a unit that is walking or that the host's enemies-walk part is turning); looks only, the host decides flanking; on on the host to send and on your copy to follow; off: each copy keeps its own facing; never run in the game yet"),
            O(ClickHost, "Your clicks on map objects run on the host", "client", "when you click a lever, button, door or other map object that is used at once without walking (no lock, trap or skill check) with your own character, your copy does not use it itself: the host's game uses it and its result (the object's state, flags, units, a conversation) reaches you a moment later; a loot container still opens here, and only the story actions it starts run on the host; such a click with another player's character does nothing; off: your copy uses it alone and the host never hears of it (its story actions run on your copy only); never run in the game yet"),
            O(Seats, "A player keeps their number when they come back", "host", "on by default since 2026-12-08 (the rejoin checks - quick reconnect, two live copies of one person, the give-back line - pass with it on); the host gives each person the same player number for the whole session (the lowest free one at their first join, theirs again when they rejoin), so with three or four players the numbers stay 1 to 3 and a rejoin is the same player to every log, counter and test script; off: every join gets a new number, as before; never run in the game yet"),
            O(DungeonKeep, "Dungeon stages from the host's save", "client", "when the host goes into a stage of the Beneath the Stolen Lands dungeon and its game cannot save on arrival, your copy does not follow by its own area change (it would make the stage itself, with its own traps, chests, secret doors and loot) but stays where it is until the host's save brings the host's stage; off: it follows as into any other area and plays its own version of the stage until that save comes; never run in the game yet"),
            O(PackDeath, "Dungeon pack loot from the host", "both", "when a pack in the Beneath the Stolen Lands dungeon is defeated, only the host's game makes what its death leaves (loot chests, the elite pack's rest icon, the final boss portal, an extra item at the dungeon vendors); the host then sends its save after the fight, so every copy has the same objects and vendor goods; needs it on on every copy; off: each copy makes its own, with its own random loot and ids the host does not know; never run in the game yet").MustMatch(),
            O(PartySel, "Story party screens: the host picks", "both", "when the story opens the party screen (ShowPartySelection: the gate outside after the teleport, the well), it opens on the host only; your copy shows a line instead and, when the host confirms, puts the host's party on your copy and brings its members into play beside your main character, as the screen's own confirm does (with \"Party screen asks the host\" on; without it the state check brings the host's party); safe with it off on one copy: that copy opens the screen as before and its pick is only a suggestion to the host; off: the story's party screen opens on every copy; never run in the game yet"),
            O(RejoinHold, "Hold and rejoin after a short drop", "both", "a joined copy whose connection is lost (not a goodbye) pauses as soon as it can, holds its orders and conversation answers and reconnects at once, for up to 20 s: back within that, it follows the host's state again with no loading screen (same area) and nothing played alone; the host pauses a fight for up to 20 s for a player who dropped and unpauses when they are back (an unpause by anyone wins); off: the joined copy plays on alone at once and reconnects every 10 s, and the host's fight runs on; never run in the game yet"),
            O(SyncPanel, "Player list under the sync light", "both", "a small list under the sync light in the top-left corner, one row per player (you, the host, everyone else): connected, reconnecting or disconnected; in sync, drifting (with how many differences), loading or catching up; and the round trip in ms; a joined copy that stays out of step is told to press Sync to Host, and a host sees who can; a player who dropped stays listed as disconnected for two minutes; changes nothing in the game; off: only the one-line light; never run in the game yet"),
            O(KingdomDeep, "Whole kingdom in the story check", "both", "the kingdom's fingerprint also covers what a kingdom day changes on the host besides the numbers: kingdom buffs that ran out, the event decks, the event and timeline histories (story conditions read them), artisans, the kingdom's alignment, the advisors on offer and free buildings; a difference there brings the host's save instead of an in-place copy of the numbers that left the rest behind; switch it the same on every copy; off: only the numbers, events, regions and advisors are compared, as before; never run in the game yet").MustMatch(),
            O(AlignSync, "Alignment from the host", "both", "the host sends its main character's alignment (the point on the alignment circle the game works the named alignment out from) when it changes and every 20 s; your copy writes the host's point on your main character when the two differ, so conversation answers and story checks that depend on alignment are the same on every copy; your copy does not replay the host's shift (no shift record, no reward or punishment buffs of its own), only the game's alignment-change notice runs when the named alignment changes (spellbooks barred by alignment, alignment features, the log line); needs it on on both copies (the host sends only with it on); off: each copy keeps its own alignment as before; never run in the game yet").MustMatch(),
            O(RestDrift, "Rest and time-skip state from the host", "client", "the state check also compares what rests and time skips change besides the clock: the random encounter timers (per region, the run of normal encounters, the last camp encounter), the camp's story encounters, known recipes and banters played, and the companion stories unlocked; a difference is corrected in place from the host's (no save loaded), and only when that fails the host's save is loaded; the shared vendor tables are shown as a note (trading takes the host's goods anyway); off: shown as notes only, left to the host's save that a skip of more than 3 hours loads; never run in the game yet"),
            O(RulesWatch, "Check again when a rules setting changes", "both", "each copy reads its own rules settings every 5 s (difficulty options such as damage to the party, encumbrance and dead companions staying dead; the kingdom options; turn-based mode and auto end of turn; auto-pause; the game language); when one changed mid-session and then stayed for 8 s, that copy runs 'Check before playing' by itself with everyone, so what differs from the host shows in every window concerned; the host also runs it every 25 min while players are with it; the difficulty options also go into the state check as a report-only line (info.rules); off: settings are compared only after a join and when someone presses the button; never run in the game yet"),
            O(ObjCheck, "Broken objects and containers in the state check", "both", "the state check lists the area's map objects that are out of the game (a breakable wall that was broken, an object a script hid), the state of the others (revealed, trap off, unlocked, door open, lever position, hidden cache, skill check used) and what each loot container holds (a count and a hash), report only: a difference is shown with both values when it lasts two checks, never counts as one, never loads a save; it shows an object broken or a chest emptied on one copy only, without anyone opening it; off: not listed; never run in the game yet"),
            O(DualOwner, "Twins stay their player's character", "host", "when Kalikke and Kanerah (Wildcards DLC) switch places (the switch ability, the active sister falling, a conversation that turns to the other), the sister who comes in is another character of the game, which no player had: the host now gives her to the player whose sister went out, so that player keeps playing the body whichever sister is in it (a player who left keeps her too, played by the host until they are back); off: the sister who comes in is the host's character until the host hands her over; never run in the game yet"),
            O(Rng, "RNG diagnostics (report only)", "both", "counts draws from the game's shared random stream and the rules' dice, and compares them with the other copy in the log; changes nothing in the game; off: not measured"),
        };
        /// <summary>Switch names given twice in the lists above (a merge that doubled an entry): the first entry is kept and
        /// the name is noted here instead of stopping the static constructor; the suite (SwitchesTest) fails on any.</summary>
        public static readonly List<string> DuplicateNames = new List<string>();
        static readonly Dictionary<string, FeatureInfo> _byName = ByName(_all.Concat(_optIn));
        static Dictionary<string, FeatureInfo> ByName(IEnumerable<FeatureInfo> list)
        {
            var d = new Dictionary<string, FeatureInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (FeatureInfo f in list) { if (d.ContainsKey(f.Name)) DuplicateNames.Add(f.Name); else d[f.Name] = f; }
            return d;
        }
        static FeatureInfo O(string name, string label, string side, string description) { var f = F(name, label, side, description); f.On = true; f.OptIn = true;   // 2026-12-06: the owner turned every opt-in on by default; OptIn now only means "safe mode and the opt-in list treat it separately"
         return f; }
        /// <summary>2026-12-07: an opt-in that is off unless asked for (a diagnostic with a cost that shows in play). Safe mode and
        /// "all on" treat it like any opt-in; ResetToDefaults and a missing file leave it off.</summary>
        static FeatureInfo D(string name, string label, string side, string description) { var f = O(name, label, side, description); f.On = false; f.Default = false; return f; }
        public static IList<FeatureInfo> OptIn { get { return _optIn.AsReadOnly(); } }
        public static List<string> OptInOnNames() { return _optIn.Where(f => f.On && f.Blocked == null).Select(f => f.Name).ToList(); }   // a blocked one is off for this run (#66)

        /// <summary>#394: opt-in switches whose rule needs the same setting on the host and every joined copy (the host
        /// rolls and sends, a joined copy rolls none of its own and waits for it). Compared at join and in "Check before
        /// playing". Names this build does not know are skipped. Not here: client-only opt-ins (castfix, and roundsavehost
        /// of #403, which needs only the host's corrections that are always sent).
        /// Marked on the switch's own entry with <c>.MustMatch()</c> (no separate hand-kept list to merge); in list order.</summary>
        public static readonly string[] BothCopies = _all.Concat(_optIn).Where(f => f.MustMatchOnAll).Select(f => f.Name).ToArray();

        /// <summary>#394: the both-copies switches on here (and not blocked for this run), sorted, comma-separated; "-" when none.</summary>
        public static string BothCopiesState()
        {
            List<string> on = BothCopies.Where(n => Find(n) != null && On(n)).OrderBy(n => n, StringComparer.Ordinal).ToList();
            return on.Count == 0 ? "-" : string.Join(",", on.ToArray());
        }

        /// <summary>#394: the names on one side and not the other, sorted: (on here, off there) and (off here, on there).
        /// Null when either side sent nothing (an older build).</summary>
        public static List<KeyValuePair<string, bool>> BothCopiesDiffer(string mine, string theirs)
        {
            if (string.IsNullOrEmpty(mine) || string.IsNullOrEmpty(theirs)) return null;
            Func<string, HashSet<string>> set = t => new HashSet<string>(t.Split(',').Select(x => x.Trim()).Where(x => x != "" && x != "-" && x.Length <= 40), StringComparer.Ordinal);
            HashSet<string> a = set(mine), b = set(theirs);
#if COOP_MUT
            if (Mut.On("bothsw_not_compared")) return new List<KeyValuePair<string, bool>>();   // twin: switches that need both copies are never compared (#394)
#endif
            return a.Except(b).Select(n => new KeyValuePair<string, bool>(n, true)).Concat(b.Except(a).Select(n => new KeyValuePair<string, bool>(n, false)))
                .OrderBy(kv => kv.Key, StringComparer.Ordinal).Take(12).ToList();
        }

        /// <summary>#394: one switch's name for a line: its label and name, or the name alone when this build does not know it.</summary>
        public static string Shown(string name) { FeatureInfo f = Find(name); return f == null ? "'" + name + "'" : "'" + f.Label + "' (" + f.Name + ")"; }

        static FeatureInfo F(string name, string label, string side, string description) { return new FeatureInfo { Name = name, Label = label, Side = side, Description = description }; }

        /// <summary>Raised after a switch changed (name, now on). The game layer drops or re-asks what that part holds.</summary>
        public static event Action<string, bool> Changed;
        /// <summary>switches.txt; null: nothing is written (tests).</summary>
        public static string FilePath;
        /// <summary>The last problem writing or reading the file ("" when none).</summary>
        public static string FileProblem = "";

        public static IList<FeatureInfo> All { get { return _all.AsReadOnly(); } }
        public static FeatureInfo Find(string name) { FeatureInfo f; return name != null && _byName.TryGetValue(name, out f) ? f : null; }
        /// <summary>True when the switch is on and not blocked for this run (an unknown name counts as on).</summary>
        public static bool On(string name) { FeatureInfo f; return name == null || !_byName.TryGetValue(name, out f) || ((f.HostSays ?? f.On) && f.Blocked == null); }

        // ---- audit 2026-12-08 A1: on a joined copy the host's must-match switches win for the session
        /// <summary>Sets (or with null clears) the host's value for these must-match switches, in memory only. Names that are
        /// unknown or not must-match are skipped. Raises Changed for each switch whose effective value changed; returns them.</summary>
        public static List<string> SetHostValues(Dictionary<string, bool?> values)
        {
            var changed = new List<string>();
            if (values == null) return changed;
            foreach (KeyValuePair<string, bool?> kv in values)
            {
                FeatureInfo f = Find(kv.Key);
                if (f == null || !f.MustMatchOnAll) continue;
                bool before = On(f.Name);
                f.HostSays = kv.Value;
                bool after = On(f.Name);
                if (before != after) { changed.Add(f.Name); Action<string, bool> h = Changed; if (h != null) h(f.Name, after); }
            }
            return changed;
        }
        /// <summary>Lifts every host override (the session ended). Raises Changed for each switch whose value changes back.</summary>
        public static List<string> ClearHostValues()
        {
            return SetHostValues(_all.Concat(_optIn).Where(f => f.HostSays != null).ToDictionary(f => f.Name, f => (bool?)null));
        }
        /// <summary>The switches the host's values set this session, "name=on|off" comma-separated ("" when none): for the mod window and reports.</summary>
        public static string HostValuesShown()
        {
            return string.Join(",", _all.Concat(_optIn).Where(f => f.HostSays != null).Select(f => f.Name + "=" + (f.HostSays.Value ? "on" : "off")).ToArray());
        }
        public static int OffCount { get { return _all.Count(f => !f.On || f.Blocked != null); } }

        // ---- thread "hookcheck": a part switched off for this run only, because the game changed under it
        /// <summary>Why the part is off for this run (null: it is not blocked).</summary>
        public static string BlockedReason(string name) { FeatureInfo f = Find(name); return f == null ? null : f.Blocked; }
        /// <summary>Off for this run whatever the player chose; not written to the file. True when it was on until now (Changed is raised).</summary>
        public static bool Block(string name, string reason)
        {
            FeatureInfo f = Find(name);
            if (f == null || f.Blocked != null) return false;
            bool wasOn = f.On;
            f.Blocked = string.IsNullOrEmpty(reason) ? "blocked" : reason;
            if (wasOn) { Action<string, bool> h = Changed; if (h != null) h(f.Name, false); }
            return wasOn;
        }
        /// <summary>Lifts every block (a reload of the mod, tests). Raises Changed for each part that comes back on.</summary>
        public static void ClearBlocks()
        {
            foreach (FeatureInfo f in _all.Concat(_optIn))   // opt-in switches can be blocked too (#66)
            {
                if (f.Blocked == null) continue;
                f.Blocked = null;
                if (f.On) { Action<string, bool> h = Changed; if (h != null) h(f.Name, true); }
            }
        }
        public static List<string> BlockedNames() { return _all.Concat(_optIn).Where(f => f.Blocked != null).Select(f => f.Name).ToList(); }
        /// <summary>The parts the player switched off (not the blocked ones).</summary>
        public static List<string> UserOffNames() { return _all.Where(f => !f.On).Select(f => f.Name).ToList(); }

        /// <summary>Set one switch. True when it changed. Writes the file and raises Changed when it did.</summary>
        public static bool Set(string name, bool on)
        {
            FeatureInfo f = Find(name);
            if (f == null || f.On == on) return false;
            if (on && f.Blocked != null) return false;   // hookcheck: stays off for this run
            f.On = on;
            Save();
            Action<string, bool> h = Changed;
            if (h != null && f.Blocked == null) h(f.Name, on);
            return true;
        }

        /// <summary>
        /// Safe mode (false): every switch off, opt-in ones too (the core of the mod stays). All on (true): every switch
        /// that is on by default; opt-in switches are left as they are. Returns the names that changed.
        /// </summary>
        public static List<string> SetAll(bool on)
        {
            var changed = new List<string>();
            foreach (FeatureInfo f in _all) if (f.On != on) { f.On = on; changed.Add(f.Name); }   // a blocked part keeps the choice for the next run
            if (!on) foreach (FeatureInfo f in _optIn) if (f.On) { f.On = false; changed.Add(f.Name); }   // safe mode: opt-ins off too; "all on" leaves them
            if (changed.Count == 0) return changed;
            Save();
            Action<string, bool> h = Changed;
            if (h != null) foreach (string n in changed) if (Find(n).Blocked == null) h(n, on);
            return changed;
        }

        static bool? ParseValue(string v)
        {
            switch ((v ?? "").Trim().ToLowerInvariant())
            {
                case "on": case "1": case "true": case "yes": return true;
                case "off": case "0": case "false": case "no": return false;
                default: return null;
            }
        }

        /// <summary>
        /// Read "name=on|off" lines (# comments and blank lines allowed). Names not in the text stay as they are (their
        /// default after Load). Returns problems (unknown names, unreadable values); those lines are ignored. Does not write
        /// the file and does not raise Changed.
        /// </summary>
        public static List<string> Parse(string text)
        {
            var problems = new List<string>();
            if (text == null) return problems;
            int lineNo = 0;
            foreach (string raw in text.Split('\n'))
            {
                lineNo++;
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) { problems.Add("line " + lineNo + ": not name=on|off: '" + line + "'"); continue; }
                string name = line.Substring(0, eq).Trim(), rest = line.Substring(eq + 1);
                int hash = rest.IndexOf('#');
                if (hash >= 0) rest = rest.Substring(0, hash);   // a trailing comment, as Format writes
                bool? value = ParseValue(rest);
                FeatureInfo f = Find(name);
                if (f == null) { problems.Add("line " + lineNo + ": unknown switch '" + name + "'"); continue; }
                if (value == null) { problems.Add("line " + lineNo + ": '" + rest.Trim() + "' is not on or off (" + name + " left " + (f.On ? "on" : "off") + ")"); continue; }
                f.On = value.Value;
            }
            return problems;
        }

        /// <summary>The file's text: a comment, then every switch, one per line.</summary>
        public static string Format()
        {
            var t = new System.Text.StringBuilder(Savecompat.Header(Savecompat.ModVersion));
            t.Append("# Kingmaker Co-op feature switches (on/off), this computer only. Written by the mod on every change.\n");
            t.Append("# Off falls back to what the mod did before that part existed. Delete this file to have the defaults (all on).\n");
            // thread "savecompat" (schema 1): only a switch the player set away from its default is a "name=value" line and
            // is read back; one at its default is a "#~ name=value" line that is shown, not read, so a later version's
            // new default reaches it. Remove the "#~ " to pin a value.
            t.Append("# Lines \"#~ name=...\" are at their default and follow the mod's defaults across updates; plain lines are your choices.\n");
            foreach (FeatureInfo f in _all) t.Append(f.On == f.Default ? Savecompat.DefaultLineStart : "").Append(f.Name).Append('=').Append(f.On ? "on" : "off").Append("   # ").Append(f.Label).Append(" (").Append(f.SideText).Append(")\n");
            foreach (FeatureInfo f in _optIn) t.Append(f.On == f.Default ? Savecompat.DefaultLineStart : "").Append(f.Name).Append('=').Append(f.On ? "on" : "off").Append("   # ").Append(f.Label).Append(" (").Append(f.SideText).Append(", opt-in)\n");   // 2026-12-07: off is written too (a missing line now means the default, on)
            return t.ToString();
        }

        public static void Save()
        {
            if (string.IsNullOrEmpty(FilePath)) return;
            try { SafeFile.Write(FilePath, Format()); FileProblem = ""; }   // #395
            catch (Exception ex) { FileProblem = "could not write " + FilePath + ": " + ex.Message; }
        }

        /// <summary>Every switch at its default (on, opt-in ones off), then the file's values. Returns a line for the log.</summary>
        /// <summary>Every switch to its default, nothing written, nothing announced (tests: a suite leaves no switch behind).</summary>
        public static void ResetToDefaults()
        {
            foreach (FeatureInfo f in _all) f.On = f.Default;
            foreach (FeatureInfo f in _optIn) f.On = f.Default;
        }

        public static string Load(string path)
        {
            FilePath = path;
            // 2026-12-07: every switch starts at its default, opt-ins too (on since the owner's request of 2026-12-06, #523).
            // Before, Load turned every opt-in off and only a "name=on" line put it back, so a copy without switches.txt (or
            // with one written before #523) ran with every opt-in off whatever the defaults said.
            foreach (FeatureInfo f in _all) f.On = f.Default;
            foreach (FeatureInfo f in _optIn) f.On = f.Default;
            if (string.IsNullOrEmpty(path) || !SafeFile.Exists(path)) return "Co-op: feature switches: all on (no " + (string.IsNullOrEmpty(path) ? "switches.txt" : Path.GetFileName(path)) + " yet)";
            List<string> problems;
            string migrated = "";
            try
            {
                string text = SafeFile.Read(path) ?? "";   // #395: the backup when a swap stopped half-way
                int schema = Savecompat.SchemaOf(text);
                if (schema < Savecompat.Schema)
                {
                    // thread "savecompat": a file of an older mod version keeps the player's choices and drops the old defaults
                    List<string> notes;
                    text = Savecompat.MigrateSwitches(text, Savecompat.ModVersion, out notes);
                    migrated = " (" + string.Join("; ", notes.ToArray()) + ")";
                }
                problems = Parse(text);
                if (schema < Savecompat.Schema)
                {
                    try { SafeFile.Write(path, Format()); }   // the old file stays as switches.txt.bak
                    catch (Exception ex) { migrated += " (could not write the new file: " + ex.Message + ")"; }
                }
            }
            catch (Exception ex) { FileProblem = "could not read " + path + ": " + ex.Message; return "Co-op: feature switches: all on (" + FileProblem + ")"; }
            FileProblem = problems.Count > 0 ? string.Join("; ", problems.ToArray()) : "";
            return "Co-op: feature switches read from " + Path.GetFileName(path) + ": " + (OffCount == 0 ? "all on" : "off: " + string.Join(", ", OffNames().ToArray()))
                + (OptInOnNames().Count > 0 ? "; diagnostics on: " + string.Join(", ", OptInOnNames().ToArray()) : "")
                + (problems.Count > 0 ? " (ignored: " + FileProblem + ")" : "") + migrated;
        }

        public static List<string> OffNames() { return _all.Where(f => !f.On || f.Blocked != null).Select(f => f.Name).ToList(); }

        /// <summary>One line for difference reports, about.txt and the bot: "all on", or the ones that are off.</summary>
        public static string Summary()
        {
            List<string> blocked = BlockedNames();
            List<string> optIn = OptInOnNames();
            return (OffCount == 0 ? "all " + _all.Count + " on" : OffCount + " of " + _all.Count + " off: " + string.Join(", ", OffNames().ToArray()))
                + (optIn.Count > 0 ? "; diagnostics on: " + string.Join(", ", optIn.ToArray()) : "")
                + (blocked.Count > 0 ? " (off for this run because the game changed: " + string.Join(", ", blocked.ToArray()) + ")" : "");
        }

        /// <summary>Every switch as name=on|off, for the bot's "features".</summary>
        public static string List() { return string.Join(" ", _all.Concat(_optIn).Select(f => f.Name + "=" + (f.Blocked != null ? "off(game)" : f.On ? "on" : "off")).ToArray()); }

        /// <summary>
        /// State-check keys of a part that is switched off: they become report-only (shown, never a difference),
        /// as if the part did not exist (it would otherwise make the check call for a catch-up or save it cannot mend).
        /// </summary>
        public static bool KeyOff(string key)
        {
            if (key == "items.state") return !On(ItemState);
            if (key == "areapart") return !On(Floors);
            if (key == Session.OneSidedKey) return !On(Onesided);   // #194
            if (key.StartsWith("party.", StringComparison.Ordinal) && key.EndsWith(".abil", StringComparison.Ordinal)) return !On(StatDamage);   // thread "abil" (#219)
            if (key.StartsWith("party.", StringComparison.Ordinal) && key.EndsWith(".door", StringComparison.Ordinal)) return !On(DeathDoor);   // thread "door" (#220)
            if (key == Mapkey.Key) return !On(MapCheck);   // #214
            if (Restdrift.IsStoryKey(key)) return !On(RestDrift);   // thread "restdrift"
            if (Partyxp.IsKey(key)) return !On(PartyXp);   // #432
            return false;
        }
    }
}

namespace KingmakerCoop
{
    /// <summary>One line of "Check before playing" (thread "precheck"). Mark: 0 fine, 1 for information, 2 to fix.</summary>
    public sealed class PrecheckLine
    {
        public const int Fine = 0, Note = 1, Fix = 2;
        public int Mark;
        /// <summary>A difference that breaks play outright (another mod build): listed first in the summary.</summary>
        public bool Strong;
        public string Text = "";
        /// <summary>A few words for the one-line summary (only lines to fix); Text when empty.</summary>
        public string Short = "";
        public static PrecheckLine Ok(string text) { return new PrecheckLine { Mark = Fine, Text = text }; }
        public static PrecheckLine Info(string text) { return new PrecheckLine { Mark = Note, Text = text }; }
        public static PrecheckLine ToFix(string shortText, string text, bool strong = false) { return new PrecheckLine { Mark = Fix, Text = text, Short = shortText, Strong = strong }; }
        /// <summary>Plain ASCII marks: Unity's default IMGUI font is not certain to have check marks.</summary>
        public string Marked { get { return (Mark == Fine ? "OK  " : Mark == Note ? "--  " : "!!  ") + Text; } }
    }

    /// <summary>
    /// Thread "precheck": the rules of "Check before playing", game-free. Each copy collects its own facts into a
    /// dictionary (the game layer fills it; see the key names below), Local turns them into lines, Compare puts this
    /// copy's facts beside another player's, and Summary makes the one plain line ("Ready" or what to fix).
    /// Keys: mod, build, protocol, umm, lang, tb, autoend (on/off/""), dlc (comma list of DLC that are on), dlcwhy
    /// ("Name: reason" lines, newline-separated), hooks.installed, hooks.wanted, steamok (1/0), steam (words), botfile
    /// (1 when autotest/enable.txt exists), lag (autotest/lag.txt's settings, "" when absent), savefolder (path or ""),
    /// diskmb (free MB where saves go, -1 unknown), os (mac/windows/linux), joiner (1 unless hosting), extra (more
    /// problems from the game layer, newline-separated, for example switched-off features or guard trips).
    /// </summary>
    /// <summary>
    /// Issue #43: other Unity Mod Manager mods and the game's content, compared between two copies. Game-free. The
    /// game layer sends "mods" (one "id version" per line), "modsn" (how many; "" when the list was not read, which
    /// is also what an older build sends) and "bp" ("count:fingerprint" of the blueprint library's ids, "" when not
    /// read). Report only: nothing is blocked. A different fingerprint is the strong signal (a content mod on one
    /// computer only, or at another version); a different mod list on its own is information, because an
    /// interface-only mod on one computer is fine.
    /// </summary>
    public static class ContentRules
    {
        public static readonly string[] FactKeys = { "mods", "modsn", "bp" };
        /// <summary>Most names a join warning lists for each kind of difference.</summary>
        public const int JoinCap = 8;
        /// <summary>Most mod lines a check shows; the rest is counted in one line.</summary>
        public const int LineCap = 30;

        /// <summary>
        /// What is known about a mod id ("" for none). Empty on purpose: an id goes in only after it was checked
        /// against that mod's published Info.json (see issue #43).
        /// </summary>
        static readonly Dictionary<string, string> Kinds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public static string KindOf(string id) { string k; return id != null && Kinds.TryGetValue(id, out k) ? k : ""; }

        /// <summary>64-bit FNV-1a over the ids in ordinal order (each followed by a newline), as "count:16 hex digits".</summary>
        public static string Fingerprint(IEnumerable<string> ids)
        {
            var sorted = (ids ?? new string[0]).Where(i => i != null).ToList();
            sorted.Sort(StringComparer.Ordinal);
            ulong h = 14695981039346656037UL;
            unchecked
            {
                foreach (string id in sorted)
                {
                    for (int i = 0; i < id.Length; i++) { char c = id[i]; h = (h ^ (byte)c) * 1099511628211UL; h = (h ^ (byte)(c >> 8)) * 1099511628211UL; }
                    h = (h ^ 10) * 1099511628211UL;
                }
            }
            return sorted.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + h.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>The count in a "count:fingerprint" fact, -1 when it is not one.</summary>
        public static int CountOf(string bp)
        {
            int colon = (bp ?? "").IndexOf(':'); int n;
            return colon > 0 && int.TryParse(bp.Substring(0, colon), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out n) ? n : -1;
        }

        /// <summary>
        /// #330 item 8: the line for a host save that did not load, "" unless both copies' blueprint fingerprints are known and
        /// differ. facts = { mine, host's } (the "bp" facts of the newest check); null or short = unknown.
        /// </summary>
        public static string LoadTimeoutNote(Func<string[]> facts)
        {
            string[] f = null;
            try { f = facts != null ? facts() : null; } catch (Exception) { }
            if (f == null || f.Length < 2 || CountOf(f[0]) < 0 || CountOf(f[1]) < 0 || f[0] == f[1]) return "";
            return "The host's save did not load here - game content differs (see Check before playing)";
        }

        /// <summary>The test bot's "precheck-bp-fake n": the same fact with n more blueprints and another fingerprint.</summary>
        public static string Faked(string bp, int extra)
        {
            int n = CountOf(bp);
            if (n < 0 || extra == 0) return bp ?? "";
            return (n + extra).ToString(System.Globalization.CultureInfo.InvariantCulture) + ":fake" + extra.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>"id version" entries as id -> version; the version is the last word (ids may hold spaces). Later duplicates are ignored.</summary>
        public static SortedDictionary<string, string> ById(IEnumerable<string> mods)
        {
            var d = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (string raw in mods ?? new string[0])
            {
                string m = (raw ?? "").Trim();
                if (m == "") continue;
                int sp = m.LastIndexOf(' ');
                string id = sp > 0 ? m.Substring(0, sp).Trim() : m, ver = sp > 0 ? m.Substring(sp + 1).Trim() : "";
                if (!d.ContainsKey(id)) d[id] = ver;
            }
            return d;
        }

        /// <summary>One entry per mod id that differs: { id, my version or null, their version or null }.</summary>
        public static List<string[]> Diff(IEnumerable<string> mine, IEnumerable<string> theirs)
        {
            var a = ById(mine); var b = ById(theirs);
            var res = new List<string[]>();
            foreach (string id in a.Keys.Concat(b.Keys.Where(k => !a.ContainsKey(k))).OrderBy(k => k, StringComparer.Ordinal))
            {
                string x, y; bool hx = a.TryGetValue(id, out x), hy = b.TryGetValue(id, out y);
                if (hx && hy && x == y) continue;
                res.Add(new[] { id, hx ? x : null, hy ? y : null });
            }
            return res;
        }

        static string Named(string id, string version) { return string.IsNullOrEmpty(version) ? id : id + " " + version; }
        static string Capped(List<string> names) { return string.Join(", ", names.Take(JoinCap).ToArray()) + (names.Count > JoinCap ? "..." : ""); }

        /// <summary>The host's join warning: at most three notes (other version, only the host, only the joiner), by mod id.</summary>
        public static List<string> JoinNotes(IEnumerable<string> hostMods, IEnumerable<string> joinMods, string playerName)
        {
            var versions = new List<string>(); var onlyHost = new List<string>(); var onlyJoin = new List<string>();
            foreach (string[] d in Diff(hostMods, joinMods))
            {
                if (d[1] != null && d[2] != null) versions.Add(d[0] + " (host " + (d[1] == "" ? "?" : d[1]) + ", " + playerName + " " + (d[2] == "" ? "?" : d[2]) + ")");
                else if (d[1] != null) onlyHost.Add(Named(d[0], d[1]));
                else onlyJoin.Add(Named(d[0], d[2]));
            }
            var notes = new List<string>();
            if (versions.Count > 0) notes.Add("other mods at another version: " + Capped(versions));
            if (onlyHost.Count > 0) notes.Add("only the host has: " + Capped(onlyHost));
            if (onlyJoin.Count > 0) notes.Add("only " + playerName + " has: " + Capped(onlyJoin));
            return notes;
        }

        static string[] ModLines(IDictionary<string, string> v) { return PrecheckRules.Get(v, "mods").Split('\n').Select(l => l.Trim()).Where(l => l != "").ToArray(); }

        /// <summary>This copy's own lines: its other mods and its content fingerprint. Never problems on their own.</summary>
        public static List<PrecheckLine> LocalLines(IDictionary<string, string> v)
        {
            var lines = new List<PrecheckLine>();
            string[] mods = ModLines(v);
            if (PrecheckRules.Get(v, "modsn") == "") lines.Add(PrecheckLine.Info("Other mods: not read"));
            else if (mods.Length == 0) lines.Add(PrecheckLine.Ok("Other mods: none"));
            else lines.Add(PrecheckLine.Info("Other mods (" + mods.Length + "): " + string.Join(", ", mods.Take(LineCap).ToArray()) + (mods.Length > LineCap ? ", and " + (mods.Length - LineCap) + " more" : "")));
            string bp = PrecheckRules.Get(v, "bp"); int n = CountOf(bp);
            lines.Add(n < 0 ? PrecheckLine.Info("Game content: not read yet (the game's library is not loaded)")
                : PrecheckLine.Ok("Game content: " + n + " blueprints, fingerprint " + bp.Substring(bp.IndexOf(':') + 1)));
            return lines;
        }

        /// <summary>This copy's content and other mods beside another copy's.</summary>
        public static List<PrecheckLine> CompareLines(IDictionary<string, string> mine, IDictionary<string, string> theirs, string who)
        {
            var lines = new List<PrecheckLine>();
            string myBp = PrecheckRules.Get(mine, "bp"), theirBp = PrecheckRules.Get(theirs, "bp");
            int myN = CountOf(myBp), theirN = CountOf(theirBp);
            if (myN < 0 && theirN < 0) { }   // two older builds, or neither library loaded: nothing to say
            else if (myN < 0 || theirN < 0) lines.Add(PrecheckLine.Info("Game content could not be compared with " + who + " (not read " + (myN < 0 ? "here" : "there") + ")"));
            else if (myBp == theirBp) lines.Add(PrecheckLine.Ok("Same game content as " + who + " (" + myN + " blueprints)"));
            else lines.Add(PrecheckLine.ToFix("game content differs (" + myN + " / " + theirN + " blueprints)",
                "IMPORTANT: game content differs (" + myN + " blueprints here, " + theirN + " for " + who + "): a content mod is on one computer only or at another version"
                + (myN == theirN ? " (same number, other ids)" : "") + ". The host's save may not load on the other computer, and level-ups and items from it will not carry over. Use the same mods, same versions, on both.", true));

            if (PrecheckRules.Get(mine, "modsn") == "" || PrecheckRules.Get(theirs, "modsn") == "") return lines;   // not read, or an older build
            List<string[]> diff = Diff(ModLines(mine), ModLines(theirs));
            if (diff.Count == 0) { lines.Add(PrecheckLine.Ok("Same other mods as " + who + (ModLines(mine).Length == 0 ? " (none)" : " (" + ModLines(mine).Length + ")"))); return lines; }
            foreach (string[] d in diff.Take(LineCap))
            {
                string kind = KindOf(d[0]);
                string what = d[1] != null && d[2] != null ? d[0] + ": " + (d[1] == "" ? "(no version)" : d[1]) + " here, " + (d[2] == "" ? "(no version)" : d[2]) + " for " + who
                    : d[1] != null ? Named(d[0], d[1]) + ": here only" : Named(d[0], d[2]) + ": " + who + " only";
                lines.Add(PrecheckLine.Info("Other mod " + what + (kind == "" ? "" : " (" + kind + ")")));
            }
            if (diff.Count > LineCap) lines.Add(PrecheckLine.Info("Other mods: " + (diff.Count - LineCap) + " more differences not listed"));
            lines.Add(PrecheckLine.Info("Other mods differ in " + diff.Count + " place" + (diff.Count == 1 ? "" : "s") + ": fine for interface-only mods; a mod that adds content or changes rules should be the same on both computers (the game content line above is the test)"));
            return lines;
        }
    }

    /// <summary>
    /// Issue #150: the game's difficulty options beside another copy's. The game reads them from each computer's own
    /// settings; loading a save sets them only when that campaign's difficulty is a named one, not "Custom". Game-free:
    /// the game layer sends "diff" ("key=value;key=value" from Format) and "diffmode" ("custom", "named <name>", or
    /// "" when no campaign is loaded or it could not be read).
    /// </summary>
    public static class DifficultyRules
    {
        public const string ValuesKey = "diff", ModeKey = "diffmode", Custom = "custom", NamedPrefix = "named";
        /// <summary>#226: at most this many differing options are named with their values, within this many characters.</summary>
        public const int ListShown = 3, ListChars = 150, ListCharsNamed = 70;
        /// <summary>The option keys in the order shown, each with the words a player sees.</summary>
        static readonly string[][] Options = {
            new[] { "enemy", "Enemy difficulty" }, new[] { "stats", "Enemy stat adjustment" }, new[] { "damage", "Damage to party" },
            new[] { "crits", "Enemy critical hits" }, new[] { "deathdoor", "Death's door" }, new[] { "truedeath", "Dead companions stay dead" },
            new[] { "restheal", "Rest removes negative effects" }, new[] { "encumbrance", "Weight slows the party" }, new[] { "autolevel", "Auto level up" },
            new[] { KingdomMode, "Kingdom management" }, new[] { KingdomDiff, "Kingdom difficulty" }, new[] { Eternal, "Eternal kingdom" } };
        /// <summary>#270: the kingdom options (SettingsRoot's KingdomManagementMode, KingdomDifficulty, EternalKingdom), also each
        /// computer's own. Compared apart from the others: the management mode decides whether the kingdom opens at all.</summary>
        public const string KingdomMode = "kingdommode", KingdomDiff = "kingdomdiff", Eternal = "eternal", AutoMode = "Auto";
        static bool IsKingdomKey(string k) { return k == KingdomMode || k == KingdomDiff || k == Eternal; }

        /// <summary>The "diff" fact from pairs (key, value, key, value...); ';' and '=' in a value become spaces.</summary>
        public static string Format(params string[] keyValue)
        {
            var parts = new List<string>();
            for (int i = 0; keyValue != null && i + 1 < keyValue.Length; i += 2)
                parts.Add((keyValue[i] ?? "").Trim() + "=" + (keyValue[i + 1] ?? "").Replace(';', ' ').Replace('=', ' ').Trim());
            return string.Join(";", parts.ToArray());
        }

        public static Dictionary<string, string> Parse(string fact)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string part in (fact ?? "").Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                d[part.Substring(0, eq).Trim()] = part.Substring(eq + 1).Trim();
            }
            return d;
        }

        static string Label(string key) { foreach (string[] o in Options) if (o[0] == key) return o[1]; return key; }
        static IEnumerable<string> Keys(Dictionary<string, string> a, Dictionary<string, string> b)
        {
            var known = Options.Select(o => o[0]).ToList();
            return known.Concat(a.Keys.Concat(b.Keys).Where(k => !known.Contains(k)).Distinct().OrderBy(k => k, StringComparer.Ordinal));
        }
        static bool IsCustom(string mode) { return mode == Custom; }
        static bool IsNamed(string mode) { return mode != null && mode.StartsWith(NamedPrefix, StringComparison.Ordinal); }
        static string ModeWords(string mode)
        {
            if (IsCustom(mode)) return "custom";
            if (IsNamed(mode)) { string n = mode.Substring(NamedPrefix.Length).Trim(); return n == "" ? "a named difficulty" : "named difficulty " + n; }
            return "no campaign loaded";
        }

        /// <summary>This copy's own line: the options as they are now. Never a problem on its own.</summary>
        public static PrecheckLine LocalLine(IDictionary<string, string> v)
        {
            var mine = Parse(PrecheckRules.Get(v, ValuesKey));
            if (mine.Count == 0) return PrecheckLine.Info("Difficulty options: not read");
            return PrecheckLine.Ok("Difficulty options (" + ModeWords(PrecheckRules.Get(v, ModeKey)) + "): "
                + string.Join(", ", Keys(mine, mine).Where(k => mine.ContainsKey(k) && !IsKingdomKey(k)).Select(k => Label(k) + " " + mine[k]).ToArray()));
        }

        /// <summary>#270: this copy's kingdom options on a line of their own (null when none was read).</summary>
        public static PrecheckLine KingdomLocalLine(IDictionary<string, string> v)
        {
            var mine = Parse(PrecheckRules.Get(v, ValuesKey));
            var shown = Options.Select(o => o[0]).Where(k => IsKingdomKey(k) && mine.ContainsKey(k)).Select(k => Label(k) + " " + mine[k]).ToArray();
            return shown.Length == 0 ? null : PrecheckLine.Ok("Kingdom options: " + string.Join(", ", shown));
        }

        /// <summary>
        /// The two copies' options. Same: one OK line. Different with a custom difficulty on either copy (or a mode
        /// that could not be read): one line to fix naming each option and both values, because no save load will
        /// make them equal. Different while both campaigns use a named difficulty: information only (loading the
        /// host's save sets the options to that difficulty). A copy that sent nothing (an older build): one
        /// information line.
        /// </summary>
        public static List<PrecheckLine> CompareLines(IDictionary<string, string> mine, IDictionary<string, string> theirs, string who)
        {
            var lines = new List<PrecheckLine>();
            var a = Parse(PrecheckRules.Get(mine, ValuesKey)); var b = Parse(PrecheckRules.Get(theirs, ValuesKey));
            if (a.Count == 0 && b.Count == 0) return lines;
            if (a.Count == 0 || b.Count == 0) { lines.Add(PrecheckLine.Info("Difficulty options could not be compared with " + who + " (not read " + (a.Count == 0 ? "here" : "there") + ")")); return lines; }
            var differ = new List<string>(); var names = new List<string>();
            List<PrecheckLine> kingdom = KingdomLines(a, b, who);   // #270
            foreach (string k in Keys(a, b))
            {
                string x, y;
                if (IsKingdomKey(k)) continue;   // #270: below
                if (!a.TryGetValue(k, out x) || !b.TryGetValue(k, out y) || x == y) continue;   // an option only one build knows is not a difference
                differ.Add(Label(k) + ": " + x + " here, " + y + " for " + who);
                names.Add(Label(k).ToLowerInvariant());
            }
            string myMode = PrecheckRules.Get(mine, ModeKey), theirMode = PrecheckRules.Get(theirs, ModeKey);
            if (differ.Count == 0)
            {
                lines.Add(PrecheckLine.Ok("Same difficulty options as " + who + (kingdom.Count > 0 ? " apart from the kingdom's" : "") + (IsCustom(myMode) || IsCustom(theirMode) ? " (custom difficulty: the save does not carry them, keep them the same by hand)" : "")));
                lines.AddRange(kingdom);
                return lines;
            }
            // #226: a few options with their values, the rest as a number (each copy's own line lists all its values)
            bool bothNamed = IsNamed(myMode) && IsNamed(theirMode);
            string list = PrecheckRules.Few(differ, ListShown, bothNamed ? ListCharsNamed : ListChars, "; ", "");
            if (IsNamed(myMode) && IsNamed(theirMode))
                lines.Add(PrecheckLine.Info("Difficulty options differ now (" + list + "), but both campaigns use a named difficulty (" + ModeWords(myMode) + " here, " + ModeWords(theirMode) + " for " + who
                    + "): loading the host's save sets the joiner's options to the host's. Check again once everyone is in the host's game"));
            else
                lines.Add(PrecheckLine.ToFix("difficulty options differ (" + string.Join(", ", names.Take(names.Count > ListShown ? ListShown - 1 : ListShown).ToArray()) + (names.Count > ListShown ? " +" + (names.Count - ListShown + 1) : "") + ")",
                    "Difficulty options differ: " + list + ". Set the same under Options > Difficulty on both computers ("
                    + (IsCustom(myMode) || IsCustom(theirMode) ? "with a custom difficulty the host's save does not carry them" : "the campaign's difficulty could not be read, so the save may not carry them")
                    + (differ.Count == 1 ? "; enemies' statistics, walking speed under load, rests and death's door follow each computer's own values" : "") + ")"));
            lines.AddRange(kingdom);
            return lines;
        }

        /// <summary>
        /// #270: the kingdom options. Kingdom management "Auto" on one copy only: to fix (the world map's kingdom button and
        /// the throne room's "manage the kingdom" take another path on each copy: a message box or the kingdom run by the
        /// game instead of the kingdom screen). Any other difference in them: information (the host's apply, because only
        /// the host runs the kingdom's days). An option one copy did not send (an older build) is skipped.
        /// </summary>
        static List<PrecheckLine> KingdomLines(Dictionary<string, string> a, Dictionary<string, string> b, string who)
        {
            var lines = new List<PrecheckLine>();
            string x, y;
            if (a.TryGetValue(KingdomMode, out x) && b.TryGetValue(KingdomMode, out y) && x != y)
            {
                if ((x == AutoMode) != (y == AutoMode))
                    lines.Add(PrecheckLine.ToFix("kingdom management differs",
                        "Kingdom management: " + x + " here, " + y + " for " + who + ". Set the same under Options > Difficulty on both computers, or kingdom buttons and throne-room conversations take different paths"));
                else
                    lines.Add(PrecheckLine.Info("Kingdom management: " + x + " here, " + y + " for " + who + "; the host's applies (only the host runs the kingdom)"));
            }
            foreach (string k in new[] { KingdomDiff, Eternal })
                if (a.TryGetValue(k, out x) && b.TryGetValue(k, out y) && x != y)
                    lines.Add(PrecheckLine.Info(Label(k) + ": " + x + " here, " + y + " for " + who + "; the host's applies (only the host runs the kingdom's days)"));
            return lines;
        }
    }

    /// <summary>
    /// Issue #217 step 3: each copy's own auto-pause options, for "Check before playing" (report only). The game reads
    /// them from each computer's own settings, and since the mod relays every pause, an option that is on for one
    /// player stops both games. Game-free: the game layer sends "autopause" (the options that are on, comma-separated
    /// short names; the two spell options are "name:enemies", "name:party" or "name:all"; "none" when every option is
    /// off; "" when they could not be read) and "autopausedef" (the options on by default in this game, the same form;
    /// shown in bot runs only, to answer which options a fresh install has on).
    /// </summary>
    public static class AutopauseRules
    {
        /// <summary>
        /// #450 item 3, #217 step 4 (switch "autopausehost"): true when a joined copy's own auto-pause must not pause the
        /// game. Every auto-pause the game's AutoPauseController makes reads an event that on a joined copy is a copy
        /// of the host's: combat starting, a unit joining or engaged, a new round, an attack on the party, damage and
        /// low health (already skipped with the damage, #217 step 1), a spell or ability starting, finishing or being
        /// interrupted, a buff or summon ending, a unit going down, an enemy spotted, a trap or hidden object found, a
        /// toggle running out. The host's game sees the same event and pauses everyone by the host's options. Only the
        /// window losing focus (<paramref name="fromFocus"/>) is this player's own. <paramref name="condition"/>: the
        /// option said pause (when false nothing would pause anyway).
        /// </summary>
        public static bool LeaveToHost(bool joined, bool switchOn, bool fromFocus, bool condition)
        {
#if COOP_MUT
            if (Mut.On("autopausehost_focus")) fromFocus = false;
#endif
            return joined && switchOn && condition && !fromFocus;
        }

        public const string ValuesKey = "autopause", DefaultsKey = "autopausedef", None = "none";
        /// <summary>Lines stay short (#226): at most this many options named, within this many characters.</summary>
        public const int ListShown = 6, ListChars = 140;
        /// <summary>The short names (as the bot's autopause-set takes them) in the order shown, each with the words a player sees.</summary>
        static readonly string[][] Options = {
            new[] { "engagement", "engagement" }, new[] { "meleeengagement", "melee engagement" }, new[] { "attacked", "party attacked" },
            new[] { "enemyspotted", "enemy spotted" }, new[] { "newenemy", "new enemy" }, new[] { "allydown", "ally down" }, new[] { "enemydown", "enemy down" },
            new[] { "allyunconscious", "ally unconscious" }, new[] { "enemyunconscious", "enemy unconscious" }, new[] { "lowhealth", "low health" },
            new[] { "ineffective", "weapon ineffective" }, new[] { "endofround", "end of round" }, new[] { "endofmemberround", "end of a member's round" },
            new[] { "finishedability", "ability finished" }, new[] { "spellstarted", "spell started" }, new[] { "spellfinished", "spell finished" },
            new[] { "spellinterrupted", "spell interrupted" }, new[] { "buffended", "buff or summon ended" }, new[] { "aoo", "attack of opportunity" },
            new[] { "consumable", "consumable used up" }, new[] { "trap", "trap found" }, new[] { "hidden", "hidden object found" }, new[] { "lostfocus", "window loses focus" } };

        /// <summary>The fact from the options that are on, in any order: "none" for an empty list, "" for null (not read).</summary>
        public static string Format(IEnumerable<string> on)
        {
            if (on == null) return "";
            var l = on.Where(s => !string.IsNullOrEmpty(s)).Select(s => s.Replace(',', ' ').Trim()).Where(s => s != "").Distinct().ToList();
            return l.Count == 0 ? None : string.Join(",", l.ToArray());
        }

        /// <summary>The options in a fact, in the order shown; null when it was not read.</summary>
        public static List<string> Parse(string fact)
        {
            string f = (fact ?? "").Trim();
            if (f == "") return null;
            if (f == None) return new List<string>();
            var items = f.Split(',').Select(s => s.Trim()).Where(s => s != "").Distinct().ToList();
            return items.OrderBy(Order).ThenBy(s => s, StringComparer.Ordinal).ToList();
        }

        static int Order(string item)
        {
            string name = NameOf(item);
            for (int i = 0; i < Options.Length; i++) if (Options[i][0] == name) return i;
            return Options.Length;
        }
        static string NameOf(string item) { int c = item.IndexOf(':'); return c > 0 ? item.Substring(0, c) : item; }

        /// <summary>What a player sees for one item: "ally down", "spell started (party)".</summary>
        public static string Words(string item)
        {
            string name = NameOf(item), words = name;
            foreach (string[] o in Options) if (o[0] == name) { words = o[1]; break; }
            return item.Length > name.Length + 1 ? words + " (" + item.Substring(name.Length + 1) + ")" : words;
        }

        static string List(IEnumerable<string> items) { return PrecheckRules.Few(items.Select(Words), ListShown, ListChars, ", ", ""); }

        /// <summary>This copy's own lines: the options that are on now; in a bot run also the game's defaults.</summary>
        public static List<PrecheckLine> LocalLines(IDictionary<string, string> v, bool botRun)
        {
            var lines = new List<PrecheckLine>();
            var on = Parse(PrecheckRules.Get(v, ValuesKey));
            if (on == null) lines.Add(PrecheckLine.Info("Auto-pause options: not read"));
            else lines.Add(PrecheckLine.Ok("Auto-pause options on: " + (on.Count == 0 ? "none" : List(on))));
            var def = Parse(PrecheckRules.Get(v, DefaultsKey));
            if (botRun && def != null) lines.Add(PrecheckLine.Info("Auto-pause options on by default in this game: " + (def.Count == 0 ? "none" : List(def))));
            return lines;
        }

        /// <summary>
        /// The two copies' options, information only: the same lists (or both empty) are one OK line; different lists
        /// name what only the other player has on and what only this copy has on. Whenever either copy has any option
        /// on, the line says that each player's auto-pause stops both games. Nothing when neither copy sent the fact.
        /// </summary>
        public static List<PrecheckLine> CompareLines(IDictionary<string, string> mine, IDictionary<string, string> theirs, string who)
        {
            var lines = new List<PrecheckLine>();
            var a = Parse(PrecheckRules.Get(mine, ValuesKey)); var b = Parse(PrecheckRules.Get(theirs, ValuesKey));
            if (a == null && b == null) return lines;
            if (a == null || b == null) { lines.Add(PrecheckLine.Info("Auto-pause options could not be compared with " + who + " (not read " + (a == null ? "here" : "there") + ")")); return lines; }
            const string note = "each player's auto-pause stops both games";
            var onlyThem = b.Where(x => !a.Contains(x)).ToList(); var onlyMe = a.Where(x => !b.Contains(x)).ToList();
            if (onlyThem.Count == 0 && onlyMe.Count == 0)
            {
                lines.Add(PrecheckLine.Ok("Same auto-pause options as " + who + (a.Count == 0 ? " (none on)" : " (" + note + ")")));
                return lines;
            }
            var parts = new List<string>();
            if (onlyThem.Count > 0) parts.Add(who + " also pauses on: " + List(onlyThem));
            if (onlyMe.Count > 0) parts.Add("only here: " + List(onlyMe));
            lines.Add(PrecheckLine.Info("Auto-pause differs: " + string.Join("; ", parts.ToArray()) + " (" + note + ")"));
            return lines;
        }
    }

    public static class PrecheckRules
    {
        /// <summary>Round trips above this get a warning (ms).</summary>
        public const double SlowMs = 250;
        /// <summary>Less free space than this where saves go is a problem (MB).</summary>
        public const long LowDiskMb = 1024;
        public const string MacLocalNetworkHint = "On a Mac: if joining by address fails with 'No route to host', allow Kingmaker in System Settings > Privacy & Security > Local Network, then restart the game.";

        public static string Get(IDictionary<string, string> v, string key) { string s; return v != null && v.TryGetValue(key, out s) && s != null ? s : ""; }
        static int Int(IDictionary<string, string> v, string key, int fallback)
        {
            int n; return int.TryParse(Get(v, key), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n) ? n : fallback;
        }
        static string[] Lines(string s) { return (s ?? "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).Where(l => l != "").ToArray(); }
        public static List<string> DlcList(IDictionary<string, string> v) { return Get(v, "dlc").Split(',').Select(d => d.Trim()).Where(d => d != "").Distinct().OrderBy(d => d, StringComparer.Ordinal).ToList(); }
        static string DlcReason(IDictionary<string, string> v, string dlc)
        {
            foreach (string l in Lines(Get(v, "dlcwhy"))) if (l.StartsWith(dlc + ":", StringComparison.Ordinal)) return l.Substring(dlc.Length + 1).Trim();
            return "";
        }
        static string Shown(string s) { return s == "" ? "(unknown)" : s; }

        /// <summary>
        /// This copy on its own (works before joining too). botRun: the test bot asked for this check, so the bot's
        /// own files (enable.txt, lag.txt) are information instead of problems.
        /// </summary>
        public static List<PrecheckLine> Local(IDictionary<string, string> v, bool botRun)
        {
            var lines = new List<PrecheckLine>();
            string build = Get(v, "build");
            lines.Add(build == "" ? PrecheckLine.Info("Co-op mod " + Shown(Get(v, "mod")) + ", protocol " + Shown(Get(v, "protocol")) + " (the build's fingerprint could not be read)")
                : PrecheckLine.Ok("Co-op mod " + Shown(Get(v, "mod")) + ", build " + build + ", protocol " + Shown(Get(v, "protocol"))));

            int installed = Int(v, "hooks.installed", -1), wanted = Int(v, "hooks.wanted", -1);
            if (wanted < 0) lines.Add(PrecheckLine.Info("Game hooks: not counted"));
            else if (installed == wanted && wanted > 0) lines.Add(PrecheckLine.Ok("Game hooks: " + installed + " of " + wanted + " installed"));
            else lines.Add(PrecheckLine.ToFix("hooks " + installed + " of " + wanted, "Game hooks: only " + installed + " of " + wanted + " installed: the mod does not fully match this game version (see the WARNING lines at the top)"));

            lines.Add(Get(v, "umm") == "" ? PrecheckLine.Info("Unity Mod Manager version unknown") : PrecheckLine.Ok("Unity Mod Manager " + Get(v, "umm")));

            if (Get(v, "steamok") == "1") lines.Add(PrecheckLine.Ok("Steam: " + (Get(v, "steam") == "" ? "signed in" : Get(v, "steam"))));
            else lines.Add(PrecheckLine.Info("Steam: " + (Get(v, "steam") == "" ? "not signed in" : Get(v, "steam")) + " (Steam invites and join codes need it; joining by address still works)"));

            List<string> on = DlcList(v);
            string[] why = Lines(Get(v, "dlcwhy"));
            if (why.Length == 0) lines.Add(PrecheckLine.Info("DLC: " + (on.Count == 0 ? "none found yet" : string.Join(", ", on.ToArray()) + " on") + " (no reasons read yet: the store or the game's data may not be ready)"));
            foreach (string w in why)
            {
                int colon = w.IndexOf(':');
                string name = colon > 0 ? w.Substring(0, colon) : w;
                lines.Add(on.Contains(name) ? PrecheckLine.Ok("DLC " + w) : PrecheckLine.Info("DLC " + w));
            }

            lines.AddRange(ContentRules.LocalLines(v));   // issue #43: other mods and the game content fingerprint
            lines.Add(Get(v, "lang") == "" ? PrecheckLine.Info("Game language: not read") : PrecheckLine.Ok("Game language: " + Get(v, "lang")));
            lines.Add(PrecheckLine.Ok("Turn-based mode: " + Shown(Get(v, "tb")) + "; auto end turn: " + Shown(Get(v, "autoend"))));
            lines.Add(DifficultyRules.LocalLine(v));   // issue #150
            { PrecheckLine kingdomLine = DifficultyRules.KingdomLocalLine(v); if (kingdomLine != null) lines.Add(kingdomLine); }   // #270
            lines.AddRange(AutopauseRules.LocalLines(v, botRun));   // issue #217 step 3

            if (Get(v, "botfile") == "1")
                lines.Add(botRun ? PrecheckLine.Info("Test bot switched on (autotest/enable.txt): a test copy, asked by the bot")
                    : PrecheckLine.ToFix("test bot on", "The test bot is switched on (Mods/KingmakerCoop/autotest/enable.txt): delete that file on a copy you play with"));
            else lines.Add(PrecheckLine.Ok("Test bot off"));
            if (Get(v, "lag") != "")
                lines.Add(botRun ? PrecheckLine.Info("Simulated lag on (autotest/lag.txt: " + Get(v, "lag") + "): a test copy, asked by the bot")
                    : PrecheckLine.ToFix("simulated lag on", "Simulated lag is on (Mods/KingmakerCoop/autotest/lag.txt: " + Get(v, "lag") + "): delete that file and start the session again"));
            else lines.Add(PrecheckLine.Ok("Simulated lag off"));

            lines.Add(Get(v, "savefolder") == "" ? PrecheckLine.Ok("Saves: the game's usual folder")
                : PrecheckLine.Info("Saves go to " + Get(v, "savefolder") + " (set by savefolder.txt)"));

            int mb = Int(v, "diskmb", -1);
            if (mb <= 0) lines.Add(PrecheckLine.Info("Free space for saves: unknown"));   // 0: a volume that reports nothing (macOS), not a full disk
            else if (mb < LowDiskMb) lines.Add(PrecheckLine.ToFix("little disk space", "Only about " + mb + " MB free where saves go: co-op saves need room (tens of MB each); free some space"));
            else lines.Add(PrecheckLine.Ok("Free space for saves: about " + (mb / 1024.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB"));

            if (Get(v, "os") == "mac" && Get(v, "joiner") == "1") lines.Add(PrecheckLine.Info(MacLocalNetworkHint));

            lines.AddRange(HookcheckRules.PrecheckLines(v));   // thread "hookcheck": the game build check
            lines.AddRange(ForeignRules.LocalLines(v));   // issue #44: other mods' patches on co-op's hooked methods
            foreach (string e in Lines(Get(v, "extra"))) lines.Add(PrecheckLine.ToFix(e, e));
            return Capped(lines);
        }

        /// <summary>The lines of Local that need fixing, as short words (what is sent to the other players as "fix").</summary>
        public static string FixList(List<PrecheckLine> lines)
        {
            return string.Join("\n", lines.Where(l => l.Mark == PrecheckLine.Fix).Select(l => l.Short == "" ? l.Text : l.Short).ToArray());
        }

        /// <summary>This copy beside another player's copy (their facts as they sent them).</summary>
        public static List<PrecheckLine> Compare(IDictionary<string, string> mine, IDictionary<string, string> theirs, string theirName)
        {
            var lines = new List<PrecheckLine>();
            string who = string.IsNullOrEmpty(theirName) ? "the other player" : theirName;
            string myMod = Get(mine, "mod"), theirMod = Get(theirs, "mod"), myBuild = Get(mine, "build"), theirBuild = Get(theirs, "build");
            if (myMod != theirMod)
                lines.Add(PrecheckLine.ToFix("different mod versions (" + Shown(myMod) + " / " + Shown(theirMod) + ")", "IMPORTANT: different co-op mod versions: " + Shown(myMod) + " here, " + Shown(theirMod) + " for " + who + ". Install the same KingmakerCoop build on both computers.", true));
            else if (myBuild != "" && theirBuild != "" && myBuild != theirBuild)
                lines.Add(PrecheckLine.ToFix("different mod builds (" + myBuild + " / " + theirBuild + ")", "IMPORTANT: same version " + Shown(myMod) + " but different builds: " + myBuild + " here, " + theirBuild + " for " + who + ". Copy the same KingmakerCoop.dll to both computers.", true));
            else if (myBuild == "" || theirBuild == "")
                lines.Add(PrecheckLine.Info("Same co-op mod version as " + who + " (" + Shown(myMod) + "); the builds could not be compared"));
            else lines.Add(PrecheckLine.Ok("Same co-op mod as " + who + ": " + myMod + ", build " + myBuild));

            if (Get(mine, "protocol") != Get(theirs, "protocol"))
                lines.Add(PrecheckLine.ToFix("different protocol", "Different network protocol: " + Shown(Get(mine, "protocol")) + " here, " + Shown(Get(theirs, "protocol")) + " for " + who, true));

            lines.AddRange(GameLines(mine, theirs, who));   // #471

            List<string> myDlc = DlcList(mine), theirDlc = DlcList(theirs);
            var differ = myDlc.Except(theirDlc).Concat(theirDlc.Except(myDlc)).OrderBy(d => d, StringComparer.Ordinal).ToList();
            foreach (string d in differ)
            {
                bool here = myDlc.Contains(d);
                string myWhy = DlcReason(mine, d), theirWhy = DlcReason(theirs, d);
                lines.Add(PrecheckLine.ToFix("DLC " + d + " differs",
                    "DLC " + d + " differs: here " + (myWhy == "" ? (here ? "on" : "off") : myWhy) + "; for " + who + " " + (theirWhy == "" ? (here ? "off" : "on") : theirWhy)
                    + ". DLC items, campaigns and character options can differ: make both the same"));
            }
            if (differ.Count == 0) lines.Add(PrecheckLine.Ok("Same DLC as " + who + (myDlc.Count == 0 ? " (none)" : "")));

            lines.AddRange(ContentRules.CompareLines(mine, theirs, who));   // issue #43

            string myLang = Get(mine, "lang"), theirLang = Get(theirs, "lang");
            if (myLang != "" && theirLang != "" && myLang != theirLang)
                lines.Add(PrecheckLine.ToFix("languages differ (" + myLang + " / " + theirLang + ")", "Languages differ: " + myLang + " here, " + theirLang + " for " + who + ". Conversation answers and party keys can go out of step: set both games to the same language"));
            else if (myLang != "" && theirLang != "") lines.Add(PrecheckLine.Ok("Same game language as " + who + " (" + myLang + ")"));

            Same(lines, "turn-based mode", Get(mine, "tb"), Get(theirs, "tb"), who, "Options > Game > Turn-based mode");
            Same(lines, "auto end turn", Get(mine, "autoend"), Get(theirs, "autoend"), who, "Options > Game > Auto end turn");
            lines.AddRange(DifficultyRules.CompareLines(mine, theirs, who));   // issue #150
            lines.AddRange(AutopauseRules.CompareLines(mine, theirs, who));   // issue #217 step 3
            lines.AddRange(BothSwitchLines(mine, theirs, who));   // #394

            lines.AddRange(HookcheckRules.CompareLines(mine, theirs, who));   // thread "hookcheck"
            // #226: what this copy's own comparison (or its own list of other mods) already calls a problem is not listed
            // again as the other copy's: one line per problem, so the summary's places hold different problems.
            var said = new HashSet<string>(lines.Concat(ForeignRules.LocalLines(mine)).Where(l => l.Mark == PrecheckLine.Fix).Select(l => ProblemKey(l.Short == "" ? l.Text : l.Short)), StringComparer.Ordinal);
            foreach (string f in Lines(Get(theirs, "fix")))
                if (!said.Contains(ProblemKey(f))) lines.Add(PrecheckLine.ToFix(who + ": " + f, who + "'s copy: " + f));
            lines.AddRange(ForeignRules.CompareLines(theirs, who));   // issue #44
            return Capped(lines);
        }

        /// <summary>
        /// #471: the game release (fact "game": the game's version string; "" from an older build or when not read) and
        /// the two systems. Only the release number counts: a Mac and a Windows build of one release may end differently.
        /// </summary>
        public static List<PrecheckLine> GameLines(IDictionary<string, string> mine, IDictionary<string, string> theirs, string who)
        {
            var lines = new List<PrecheckLine>();
            string a = Get(mine, "game"), b = Get(theirs, "game");
            string ra = Session.ReleaseOf(a), rb = Session.ReleaseOf(b);
            string sa = JoinCheck.OsName(Get(mine, "os")), sb = JoinCheck.OsName(Get(theirs, "os"));
            string systems = sa != "" && sb != "" && sa != sb ? "; this copy on " + sa + ", " + who + " on " + sb : "";
            if (ra == "" || rb == "") { if (systems != "") lines.Add(PrecheckLine.Info("Systems differ" + systems + " (fine)")); return lines; }
            if (ra != rb)
                lines.Add(PrecheckLine.ToFix("game versions differ (" + ra + " / " + rb + ")", "Game versions differ: " + a + " here, " + b + " for " + who + systems + ". Update the older game so both have the same release (Steam updates by itself; GOG: GOG Galaxy)", true));
            else lines.Add(PrecheckLine.Ok("Same game release as " + who + " (" + ra + (a != b ? "; " + a + " / " + b + ", the same release" : "") + ")" + (systems == "" ? "" : systems.Replace("; ", ", "))));
            return lines;
        }

        /// <summary>#394: the fact key of the both-copies switches that are on (FeatureSwitches.BothCopiesState; "" from an older build).</summary>
        public const string BothSwitchesKey = "bothsw";

        /// <summary>#394: one line to fix per switch that needs both copies and is on on one of them only; one fine line when they match.</summary>
        public static List<PrecheckLine> BothSwitchLines(IDictionary<string, string> mine, IDictionary<string, string> theirs, string who)
        {
            var lines = new List<PrecheckLine>();
            List<KeyValuePair<string, bool>> differ = FeatureSwitches.BothCopiesDiffer(Get(mine, BothSwitchesKey), Get(theirs, BothSwitchesKey));
            if (differ == null) return lines;   // an older build sends nothing
            foreach (KeyValuePair<string, bool> d in differ)
                lines.Add(PrecheckLine.ToFix("switch " + d.Key + " differs",
                    "Switch " + FeatureSwitches.Shown(d.Key) + " is " + (d.Value ? "on" : "off") + " here, " + (d.Value ? "off" : "on") + " for " + who
                    + ": it works only when it is the same on both copies (mod window > feature switches); switch it the same on both"));
            if (differ.Count == 0)
            {
                string on = Get(mine, BothSwitchesKey);
                lines.Add(PrecheckLine.Ok("Same switches that need both copies as " + who + (on == "-" ? " (none on)" : " (" + on.Replace(",", ", ") + ")")));
            }
            return lines;
        }

        /// <summary>#226: no line of the check is longer than this (the mod window and the log show one line each).</summary>
        public const int MaxLine = 320, MaxSummary = 240;

        /// <summary>
        /// #226: what a short problem text is about, without the values in brackets: both copies name a shared problem
        /// with the same words but their own order of values ("different mod versions (0.8.2 / 0.8.1)").
        /// </summary>
        public static string ProblemKey(string shortText)
        {
            string t = (shortText ?? "").Trim();
            int open = t.IndexOf(" (", StringComparison.Ordinal);
            return (open > 0 ? t.Substring(0, open) : t).ToLowerInvariant();
        }

        /// <summary>
        /// #226: the first few of a list for one line: at most <paramref name="max"/> items and about
        /// <paramref name="chars"/> characters (always at least one item, itself cut at that length, or 40), then "and N more".
        /// </summary>
        public static string Few(IEnumerable<string> items, int max, int chars, string separator, string moreNote)
        {
            var all = (items ?? new string[0]).Where(i => !string.IsNullOrEmpty(i)).ToList();
            var sb = new System.Text.StringBuilder();
            int shown = 0, cut = Math.Max(chars, 40);
            foreach (string item in all)
            {
                string one = item.Length > cut ? item.Substring(0, cut - 3) + "..." : item;
                if (shown >= max || (shown > 0 && sb.Length + separator.Length + one.Length > chars)) break;
                if (shown > 0) sb.Append(separator);
                sb.Append(one);
                shown++;
            }
            if (all.Count > shown) sb.Append(separator.Trim() == ";" ? "; and " : " and ").Append(all.Count - shown).Append(" more").Append(moreNote ?? "");
            return sb.ToString();
        }

        /// <summary>#226: the last safeguard: a line that is still too long (long names from another mod or copy) is cut.</summary>
        static List<PrecheckLine> Capped(List<PrecheckLine> lines)
        {
            foreach (PrecheckLine l in lines)
                if (l.Text != null && l.Text.Length > MaxLine) l.Text = l.Text.Substring(0, MaxLine - 3) + "...";
            return lines;
        }

        static void Same(List<PrecheckLine> lines, string what, string mine, string theirs, string who, string where)
        {
            if (mine == "" || theirs == "") return;
            if (mine != theirs) lines.Add(PrecheckLine.ToFix(what + " differs", char.ToUpperInvariant(what[0]) + what.Substring(1) + ": " + mine + " here, " + theirs + " for " + who + " (" + where + "): set both the same"));
            else lines.Add(PrecheckLine.Ok("Same " + what + " setting as " + who + " (" + mine + ")"));
        }

        /// <summary>A measured round trip (ms; 0 or less: not measured). lagExpected: simulated lag is on for a bot run.</summary>
        public static PrecheckLine Delay(string what, double ms, double jitterMs, bool lagExpected)
        {
            if (ms <= 0) return PrecheckLine.Info(what + ": not measured yet");
            string text = what + ": " + Math.Round(ms) + " ms" + (jitterMs > 0 ? " (+/- " + Math.Round(jitterMs) + ")" : "");
            if (ms <= SlowMs) return PrecheckLine.Ok(text);
            if (lagExpected) return PrecheckLine.Info(text + ", simulated lag");
            return PrecheckLine.ToFix("slow connection (" + Math.Round(ms) + " ms)", text + ": above " + SlowMs + " ms, expect delays (a wired connection or a closer host helps; a game minimized or in the background also answers slowly)");
        }

        /// <summary>A copy's phase: a joined player should be InStep, the host Hosting.</summary>
        public static PrecheckLine Phase(string who, string phase, bool host)
        {
            string want = host ? SessionPhase.Hosting.ToString() : SessionPhase.InStep.ToString();
            if (phase == want) return PrecheckLine.Ok(who + ": phase " + phase);
            return PrecheckLine.ToFix(who + " " + (phase == "" ? "phase unknown" : phase),
                who + ": phase " + (phase == "" ? "unknown" : phase) + ", not " + want + " yet: wait a little (or use 'Out of step?') and check again");
        }

        /// <summary>The sync light (0 off, 1 green, 2 yellow, 3 red).</summary>
        public static PrecheckLine Light(int level, string text)
        {
            if (level == 1) return PrecheckLine.Ok("Sync light green: " + text);
            if (level == 0) return PrecheckLine.Info("Sync light off");
            return PrecheckLine.ToFix("sync light " + (level == 2 ? "yellow" : "red"), "Sync light " + (level == 2 ? "yellow" : "red") + ": " + text);
        }

        /// <summary>
        /// The bot's "precheck-expect ready-or-slow": true for "Ready" and for a summary whose only problems are
        /// "slow connection (N ms)" lines, this copy's or another player's. Two copies on one machine always have one
        /// in the background, which answers slowly. Anything else (little disk space, versions, ...) stays a failure,
        /// and so does a list cut short ("and N more").
        /// </summary>
        public static bool ReadyOrSlow(string summary)
        {
            if (summary == "Ready") return true;
            if (summary == null || !summary.StartsWith("Fix: ", StringComparison.Ordinal)) return false;
            string[] parts = summary.Substring(5).Split(new[] { "; " }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return false;
            foreach (string part in parts)
            {
                int at = part.IndexOf("slow connection (", StringComparison.Ordinal);
                bool slow = at == 0 || (at > 1 && part.Substring(at - 2, 2) == ": " && part.IndexOf("; ", StringComparison.Ordinal) < 0);
                if (!slow || !part.EndsWith(" ms)", StringComparison.Ordinal)) return false;
            }
            return true;
        }

        /// <summary>"Ready", or "Fix: a; b; c" (strong problems first, at most five, then how many more).</summary>
        public static string Summary(List<PrecheckLine> lines)
        {
            var fix = lines.Where(l => l.Mark == PrecheckLine.Fix).OrderBy(l => l.Strong ? 0 : 1).Select(l => l.Short == "" ? l.Text : l.Short).Distinct().ToList();
            if (fix.Count == 0) return "Ready";
            // #226: up to five problems, fewer when their words would not fit one readable line (always the first)
            const int head = 5, tail = 14;   // "Fix: " and "; and 12 more"
            int take = 0, length = head;
            while (take < fix.Count && take < 5)
            {
                int with = length + (take > 0 ? 2 : 0) + fix[take].Length;
                if (take > 0 && with + (take + 1 < fix.Count ? tail : 0) > MaxSummary) break;
                length = with; take++;
            }
            int room = MaxSummary - head - (fix.Count > 1 ? tail : 0);
            string first = take == 1 && fix[0].Length > room ? fix[0].Substring(0, room - 3) + "..." : null;
            return "Fix: " + (first ?? string.Join("; ", fix.Take(take).ToArray())) + (fix.Count > take ? "; and " + (fix.Count - take) + " more" : "");
        }
    }

    /// <summary>
    /// Thread "precheck": one run of "Check before playing" between the copies of a session, game-free. Start
    /// collects this copy's facts; once joined it sends them ("precheck.info", ask=1) and a ping ("precheck.ping") to
    /// the host (a client) or to every player (the host). A copy that gets an ask answers with its own facts (ask=0)
    /// and a pong, and runs its own check too, so one press checks both computers. When every other copy has
    /// answered (or after AnswerSeconds), the run ends: each copy compares itself with the others, adds round trip,
    /// ping, sync light and phases, and tells the copy that asked ("precheck.done") its ping and summary.
    /// </summary>
    public sealed class PrecheckExchange
    {
        public const string InfoTopic = "precheck.info", PingTopic = "precheck.ping", PongTopic = "precheck.pong", DoneTopic = "precheck.done";
        public const double AnswerSeconds = 8;

        readonly Session _session;
        readonly Func<double> _clock;
        /// <summary>This copy's facts (see PrecheckRules), from the game layer.</summary>
        public Func<Dictionary<string, string>> LocalFacts;
        /// <summary>Called with each finished run (for the log file and the log line).</summary>
        public Action<PrecheckExchange> Finished;

        public bool Running { get; private set; }
        public bool BotRun { get; private set; }
        /// <summary>Weak-spot sweep 2026-12-08: this run was started by itself after a player joined (src/Precheckauto.cs),
        /// or answers such a run of another copy.</summary>
        public bool Auto { get; private set; }
        /// <summary>Weak-spot list item 9: why an automatic run was started, as its notice says it ("after a join",
        /// src/Ruleswatch.cs's reasons); sent with the run so every copy's notice says the same.</summary>
        public string AutoWhy { get; private set; } = "";
        /// <summary>The newest finished result: "" before the first.</summary>
        public string Summary { get; private set; } = "";
        public List<PrecheckLine> Lines { get; private set; } = new List<PrecheckLine>();
        public int Runs { get; private set; }
        public double FinishedAt { get; private set; } = -1;

        Dictionary<string, string> _mine;
        List<PrecheckLine> _local;
        double _startedAt;
        // The test message is timed with a real stopwatch (the session's clock may be simulated in tests).
        readonly System.Diagnostics.Stopwatch _pingWatch = new System.Diagnostics.Stopwatch();
        string _pingId = "";
        readonly HashSet<int> _asked = new HashSet<int>();   // copies this run asked: their own result ("done") is waited for
        readonly HashSet<int> _owe = new HashSet<int>();     // copies that asked this one: they get this run's result
        readonly Dictionary<int, Dictionary<string, string>> _theirs = new Dictionary<int, Dictionary<string, string>>();
        readonly Dictionary<int, double> _pongMs = new Dictionary<int, double>();
        readonly Dictionary<int, Dictionary<string, string>> _done = new Dictionary<int, Dictionary<string, string>>();
        int _seq;

        public PrecheckExchange(Session session, Func<double> clock)
        {
            _session = session; _clock = clock;
            if (session != null) session.ContentFacts = () => new[] { PrecheckRules.Get(_mine, "bp"), _hostBp };   // #330 item 8
        }
        string _hostBp = "";   // the host's "bp" fact from the newest check (kept after the run)

        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
        double Now { get { return _clock(); } }

        bool Joined { get { return _session != null && (_session.Mode == SessionMode.Host || (_session.Mode == SessionMode.Client && _session.Welcomed)); } }

        /// <summary>The other copies this one talks to: the host for a client, every player for the host.</summary>
        List<int> Peers()
        {
            if (!Joined) return new List<int>();
            if (_session.Mode == SessionMode.Client) return new List<int> { Session.HostId };
            return _session.Players.Where(p => p.Id != _session.LocalId).Select(p => p.Id).ToList();
        }

        /// <summary>Starts a run (the button, or the bot). False when one is already running.</summary>
        public bool Start(bool botRun) { return Begin(botRun, -1, false); }

        /// <summary>Starts a run nobody pressed for (src/Precheckauto.cs). False when one is already running.</summary>
        public bool StartAuto() { return Begin(false, -1, true, null); }

        /// <summary>Starts a run nobody pressed for, with the reason its notice gives (src/Ruleswatch.cs).</summary>
        public bool StartAuto(string why) { return Begin(false, -1, true, why); }

        bool Begin(bool botRun, int asker, bool auto, string why = null)
        {
            if (Running) return false;
            Running = true; BotRun = botRun; Auto = auto; AutoWhy = auto ? why ?? "" : "";
            _startedAt = Now; _theirs.Clear(); _pongMs.Clear(); _done.Clear(); _asked.Clear(); _owe.Clear();
            if (asker >= 0) _owe.Add(asker);
            _mine = Collect();
            if (Joined)
            {
                // The copy that asked gets an answer; every other copy is asked (a host asked by one player asks the rest).
                foreach (int p in Peers())
                {
                    bool ask = p != asker;
                    if (ask) _asked.Add(p);
                    SendTo(p, InfoTopic, Facts(ask ? "1" : "0"));
                }
                _pingId = (++_seq).ToString(Inv) + "-" + _session.LocalId.ToString(Inv);
                _pingWatch.Reset(); _pingWatch.Start();
                foreach (int p in Peers()) SendTo(p, PingTopic, new Dictionary<string, string> { { "id", _pingId } });
            }
            Tick();
            return true;
        }

        Dictionary<string, string> Collect()
        {
            Dictionary<string, string> facts = null;
            try { facts = LocalFacts != null ? LocalFacts() : null; } catch (Exception) { }
            facts = facts ?? new Dictionary<string, string>();
            if (PrecheckRules.Get(facts, "protocol") == "") facts["protocol"] = Protocol.Version.ToString(Inv);
            facts["joiner"] = _session != null && _session.Mode == SessionMode.Host ? "0" : "1";
            if (PrecheckRules.Get(facts, PrecheckRules.BothSwitchesKey) == "") facts[PrecheckRules.BothSwitchesKey] = _session != null ? _session.BothSwitchesState() : FeatureSwitches.BothCopiesState();   // #394
            _local = PrecheckRules.Local(facts, BotRun);
            return facts;
        }

        /// <summary>What is sent to the other copies: the facts worth comparing, not paths.</summary>
        Dictionary<string, string> Facts(string ask)
        {
            var v = new Dictionary<string, string>();
            foreach (string k in new[] { "mod", "build", "protocol", "umm", "lang", "tb", "autoend", "dlc", "dlcwhy", DifficultyRules.ValuesKey, DifficultyRules.ModeKey }) v[k] = PrecheckRules.Get(_mine, k);
            v[AutopauseRules.ValuesKey] = PrecheckRules.Get(_mine, AutopauseRules.ValuesKey);   // issue #217 step 3 (the defaults stay local)
            foreach (string k in HookcheckRules.FactKeys) v[k] = PrecheckRules.Get(_mine, k);   // thread "hookcheck"
            foreach (string k in ContentRules.FactKeys) v[k] = PrecheckRules.Get(_mine, k);   // issue #43
            v["fix"] = PrecheckRules.FixList(_local);
            v[PrecheckRules.BothSwitchesKey] = PrecheckRules.Get(_mine, PrecheckRules.BothSwitchesKey);   // #394
            foreach (string k in ForeignRules.FactKeys) v[k] = PrecheckRules.Get(_mine, k);   // issue #44
            v["phase"] = _session.Phase.ToString();
            v["lag"] = PrecheckRules.Get(_mine, "lag") != "" ? "1" : "";
            v["bot"] = BotRun ? "1" : "";
            v[PrecheckautoRules.AutoKey] = Auto ? "1" : "";
            if (Auto && !string.IsNullOrEmpty(AutoWhy)) v[PrecheckautoRules.WhyKey] = AutoWhy;   // weak-spot item 9
            v["ask"] = ask;
            return v;
        }

        void SendTo(int player, string topic, Dictionary<string, string> v)
        {
            if (_session.Mode == SessionMode.Client) _session.SendGame(topic, v);
            else _session.SendGameTo(player, topic, v);
        }

        /// <summary>From GameBridge.OnGameMessage (and the tests). True when the topic was one of these.</summary>
        public bool OnMessage(string topic, Dictionary<string, string> v, int from)
        {
            if (topic == null || !topic.StartsWith("precheck.", StringComparison.Ordinal)) return false;
            v = v ?? new Dictionary<string, string>();
            if (topic == PingTopic) { SendTo(from, PongTopic, new Dictionary<string, string> { { "id", PrecheckRules.Get(v, "id") } }); return true; }
            if (topic == PongTopic)
            {
                if (Running && PrecheckRules.Get(v, "id") == _pingId && !_pongMs.ContainsKey(from)) _pongMs[from] = _pingWatch.Elapsed.TotalMilliseconds;
                Tick();
                return true;
            }
            if (topic == InfoTopic)
            {
                bool ask = PrecheckRules.Get(v, "ask") == "1";
                if (!Running && ask) Begin(PrecheckRules.Get(v, "bot") == "1", from, PrecheckRules.Get(v, PrecheckautoRules.AutoKey) == "1", PrecheckRules.Get(v, PrecheckautoRules.WhyKey));
                else if (ask && Running && _owe.Add(from)) SendTo(from, InfoTopic, Facts("0"));   // both pressed at once: still answer
                if (Running) _theirs[from] = v;
                if (from == Session.HostId && _session != null && _session.Mode == SessionMode.Client) _hostBp = PrecheckRules.Get(v, "bp");   // #330 item 8
                Tick();
                return true;
            }
            if (topic == DoneTopic)
            {
                if (Running) _done[from] = v;
                Tick();
                return true;
            }
            return true;
        }

        /// <summary>Ends the run once every other copy has answered (facts and pong, and its own result when this copy asked), or on time.</summary>
        public void Tick()
        {
            if (!Running) return;
            List<int> peers = Peers();
            bool timeUp = Now - _startedAt > AnswerSeconds;
            bool all = peers.All(p => _theirs.ContainsKey(p) && _pongMs.ContainsKey(p) && (!_asked.Contains(p) || _owe.Contains(p) || _done.ContainsKey(p)));
            if (!all && !timeUp) return;
            Finish(peers);
        }

        void Finish(List<int> peers)
        {
            var lines = new List<PrecheckLine>(_local);
            if (_session != null && _session.Mode == SessionMode.Client && !_session.Welcomed)
                lines.Add(PrecheckLine.Info("Not joined yet: the checks between the two computers run once you are in"));
            if (Joined)
            {
                bool host = _session.Mode == SessionMode.Host;
                if (peers.Count == 0) lines.Add(PrecheckLine.Info("Nobody has joined yet: the checks between the computers run once someone is in"));
                bool lagExpected = BotRun && (PrecheckRules.Get(_mine, "lag") != "" || _theirs.Values.Any(t => PrecheckRules.Get(t, "lag") == "1"));
                if (peers.Count > 0)
                {
                    lines.Add(PrecheckRules.Delay("Round trip " + (host ? "to the slowest player" : "to the host"), _session.RoundTripSeconds * 1000, _session.RoundTripJitterSeconds * 1000, lagExpected));
                    Session.SyncLightInfo light = _session.SyncLight;
                    lines.Add(PrecheckRules.Light(light.Level, light.Text));
                    lines.Add(PrecheckRules.Phase("This copy", _session.Phase.ToString(), host));
                }
                foreach (int p in peers)
                {
                    string name = _session.PlayerName(p);
                    Dictionary<string, string> theirs;
                    if (!_theirs.TryGetValue(p, out theirs))
                    {
                        lines.Add(PrecheckLine.ToFix("no answer from " + name, "No answer from " + name + " to the check within " + AnswerSeconds + " s (an older build of the mod, or still loading): press the button again once they are in"));
                        continue;
                    }
                    lines.AddRange(PrecheckRules.Compare(_mine, theirs, name));
                    double ms;
                    lines.Add(_pongMs.TryGetValue(p, out ms) ? PrecheckRules.Delay("Test message to " + name + " and back", ms, 0, lagExpected)
                        : PrecheckLine.ToFix("no reply from " + name, "No reply from " + name + " to the test message"));
                    Dictionary<string, string> done;
                    if (_done.TryGetValue(p, out done))
                    {
                        double back;
                        if (double.TryParse(PrecheckRules.Get(done, "ms"), System.Globalization.NumberStyles.Float, Inv, out back))
                            lines.Add(PrecheckRules.Delay("Test message from " + name + " and back", back, 0, lagExpected));
                        lines.Add(PrecheckLine.Info(name + "'s own check: " + PrecheckRules.Get(done, "summary")));
                    }
                    lines.Add(PrecheckRules.Phase(name, PrecheckRules.Get(theirs, "phase"), !host));
                    if (host) lines.Add(PrecheckRules.Phase(name + " as this host sees them", _session.PlayerPhase(p).ToString(), false));
                }
            }
            Lines = lines;
            Summary = PrecheckRules.Summary(lines);
            Running = false; Runs++; FinishedAt = Now;
            if (Joined)
                foreach (int p in _owe)
                {
                    double ms; _pongMs.TryGetValue(p, out ms);
                    SendTo(p, DoneTopic, new Dictionary<string, string> { { "ms", ms > 0 ? ms.ToString("0", Inv) : "" }, { "summary", Summary } });
                }
            if (Finished != null) { try { Finished(this); } catch (Exception) { } }
        }

        /// <summary>The whole result as text (the window, logs/precheck-*.txt).</summary>
        public string Text(string header)
        {
            var sb = new System.Text.StringBuilder();
            if (!string.IsNullOrEmpty(header)) sb.AppendLine(header);
            foreach (PrecheckLine l in Lines) sb.AppendLine(l.Marked);
            sb.AppendLine("Result: " + Summary);
            return sb.ToString();
        }
    }
}

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "guard": a general brake for automatic actions that loop. Seen in the game (2026-11-29): a position glide
    /// on player 2's copy restarted ~400 times in a few minutes and nothing noticed. Every automatic correction or
    /// request names its kind (and, where one unit, item or container can loop on its own, a subject) at its call
    /// site: <c>if (!Guard.Allow("kind", subject)) skip;</c>. The book counts them per rolling minute; a count above
    /// Factor x the kind's normal budget (never above Ceiling) "trips": that kind (for that subject) is paused for
    /// PauseMinutes, doubling on each repeat trip up to MaxPauseMinutes (forgotten after ForgetMinutes without a
    /// trip), with one log line. While paused, Allow answers false at once without counting and the call site falls
    /// back to the old or safe behaviour (a teleport instead of a glide, a correction skipped, the save instead of a
    /// repair); the core (orders, snapshots, saves the player asks for) is never stopped. Game-free and tested.
    /// Defaults (Rules) can be overridden in guard.txt in the mod's folder (see Configure).
    /// </summary>
    public sealed class GuardBook
    {
        public struct Rule
        {
            public int Budget; public string Per, Normal, Fallback;
            public Rule(int budget, string per, string normal, string fallback) { Budget = budget; Per = per; Normal = normal; Fallback = fallback; }
        }

        /// <summary>Normal counts per minute, chosen from what the code does when all is well (see each Normal).</summary>
        public static readonly Dictionary<string, Rule> Rules = new Dictionary<string, Rule>(StringComparer.Ordinal)
        {
            { "pos.teleport",     new Rule(12,  "unit",      "a unit more than twice its tolerance off: after a load, a blink or a knock-back; a few a minute in a fight", "that unit's teleports are skipped (it stays where this copy has it; the state check and catch-up decide)") },
            { "pos.glide",        new Rule(240, "unit",      "a glide starts at most every 0.25 s per unit while the host reports it moving (bounded by the code)", "corrections teleport as before") },
            { "motion.order",     new Rule(150, "unit",      "#452: a local move order for a host-run unit starts or is replaced at most once per snapshot (about two a second)", "no local move orders for that unit: corrections glide as before") },
            { "pos.glide.stuck",  new Rule(2,   "unit",      "a glide that ended still beyond the tolerance twice in a row (path blocked); rare", "no glides for that unit: corrections teleport as before") },
            { "buff.fix",         new Rule(12,  "unit",      "a buff added or removed to match the host after two snapshots; a few per round in a fight", "that unit's buff differences are left alone") },
            { "inv.add",          new Rule(6,   "item",      "belongings are matched at most once a second, normally only after loot, trade or crafting", "the item is not added here") },
            { "inv.remove",       new Rule(6,   "item",      "as inv.add", "the item is not removed here") },
            { "itemstate.fix",    new Rule(6,   "item",      "charges or identification copied after a host change (at most once a second)", "the item's state is left as it is here") },
            { "container.match",  new Rule(10,  "container", "a chest, body, bag or the shared stash matched after someone took or put something", "the container is left as this copy has it") },
            { "bag.make",         new Rule(2,   "bag",       "a host loot bag is made here once (twice if a list and an announcement cross)", "the bag is not made here") },
            { "bag.remove",       new Rule(2,   "bag",       "a bag made here is removed once when the host's is gone", "the bag stays here") },
            { "object.fix",       new Rule(6,   "object",    "a door, lever, lock, trap or hidden cache corrected after someone used it", "the object is left as it is here") },
            { "part.follow",      new Rule(4,   "",          "a move between floors (stairs) followed; a few a minute at most", "the move is not followed (the state check asks for the save)") },
            { "catchup.auto",     new Rule(1,   "",          "an automatic catch-up at most every 2 minutes (AutoCatchUpGapSeconds)", "no automatic catch-up (the button still works)") },
            { "save.ask",         new Rule(2,   "",          "the host's save asked for: one at a time, each waits up to 90 s for an answer", "the save is not asked for automatically (a stuck copy still asks)") },
            { "repair.ask",       new Rule(6,   "",          "a story repair asked for: one at a time, 10 s answer, 2 tries a key", "no repair: the host's save as before") },
            { "kingdom.patch",    new Rule(2,   "",          "the kingdom corrected in place after a kingdom turn or event", "refused in place: the host's save as before") },
            { "dialog.outofstep", new Rule(2,   "",          "a mirrored conversation ended for being out of step; each waits several seconds first", "the host's conversations are not mirrored here (the save brings the story)") },
            { "refusal",          new Rule(12,  "player",    "the host tells a player it did not do something; already at most a few per 10 s", "not sent (the host still refuses)") },
            { "vendor.stock",     new Rule(10,  "vendor",    "a vendor's stock sent after every deal or ask", "not sent (deals are still checked on the host)") },
            { "portrait.ask",     new Rule(6,   "",          "portraits asked for at most every few seconds, a few times each", "not asked (this copy shows its own picture)") },
            { "clock.jump",       new Rule(2,   "",          "the game clock set forward to the host's at most once per 30 s (ClockJump.GapSeconds); normally once after a slow load", "no jump (the clock stays behind until the host's save)") },
            { "clock.back",       new Rule(2,   "",          "the game clock set back to the host's at most once per 30 s (ClockJump.GapSeconds); normally once after a time skip on this copy only", "no step back (the clock stays ahead until the host catches up)") },
            { "clock.follow",     new Rule(4,   "",          "the game clock starts easing towards the host's after a load or a pause; a few a minute", "the clock is not eased (the state check decides)") },
        };
        public const int DefaultBudget = 30;
        public const double WindowSeconds = 60;
        public double Factor = 5, Ceiling = 1200, PauseMinutes = 2, MaxPauseMinutes = 30, ForgetMinutes = 15;
        public bool Enabled = true;
        /// <summary>Subjects counted apart per kind; beyond this all others share one count ("others").</summary>
        public int MaxSubjects = 300;

        class Counter
        {
            public readonly Queue<double> Times = new Queue<double>();
            public double PausedUntil = -1, LastPauseEnd = -1e9;
            public int Trips, Skipped;
        }
        class Kind
        {
            public string Name; public int Budget; public bool Off; public int Limit; public string Fallback = "";
            public readonly Counter Whole = new Counter();
            public readonly Dictionary<string, Counter> Subjects = new Dictionary<string, Counter>(StringComparer.Ordinal);
            public Counter Others;
        }
        public class Trip { public DateTime At; public double Time; public string Kind, Subject, Text; public int Count, Budget; public double Minutes; public bool Pause; }
        class Pause { public Kind K; public string Subject; public Counter C; }

        readonly Func<double> _clock;
        public Action<string> Log;
        readonly Dictionary<string, Kind> _kinds = new Dictionary<string, Kind>(StringComparer.Ordinal);
        readonly Dictionary<string, int> _budgets = new Dictionary<string, int>(StringComparer.Ordinal);   // guard.txt overrides
        readonly HashSet<string> _off = new HashSet<string>(StringComparer.Ordinal);
        readonly List<Pause> _paused = new List<Pause>();
        readonly List<Trip> _trips = new List<Trip>();
        public int TripsTotal { get; private set; }
        public int SkippedTotal { get; private set; }
        public IList<Trip> Trips { get { return _trips.AsReadOnly(); } }

        public GuardBook(Func<double> clock, Action<string> log) { _clock = clock; Log = log; }

        /// <summary>A real-time book (seconds since it was made), for code that runs before a session sets its own.</summary>
        public static GuardBook RealTime()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            return new GuardBook(() => watch.Elapsed.TotalSeconds, null);
        }

        Kind KindOf(string name)
        {
            Kind k;
            if (_kinds.TryGetValue(name, out k)) return k;
            Rule r;
            bool known = Rules.TryGetValue(name, out r);
            int b;
            int budget = _budgets.TryGetValue(name, out b) ? b : known ? r.Budget : DefaultBudget;
            k = new Kind { Name = name, Budget = budget, Off = _off.Contains(name), Fallback = known ? r.Fallback : "" };
            k.Limit = (int)Math.Max(1, Math.Min(Ceiling, Math.Ceiling(Math.Max(1, budget) * Factor)));
            _kinds[name] = k;
            return k;
        }

        Counter CounterOf(Kind k, string subject)
        {
            if (subject == null) return k.Whole;
            Counter c;
            if (k.Subjects.TryGetValue(subject, out c)) return c;
            if (k.Subjects.Count >= MaxSubjects)
            {
                // Forget subjects that have gone quiet before falling back to one shared count.
                double now = _clock();
                foreach (var kv in k.Subjects.Where(kv => kv.Value.PausedUntil < now && (kv.Value.Times.Count == 0 || now - kv.Value.Times.Last() >= WindowSeconds)).ToList()) k.Subjects.Remove(kv.Key);
                if (k.Subjects.Count >= MaxSubjects) return k.Others ?? (k.Others = new Counter());
            }
            k.Subjects[subject] = c = new Counter();
            return c;
        }

        /// <summary>Count one automatic action of this kind (for this unit, item or container). False while it is paused,
        /// and for the one that trips it: the caller then skips it and keeps to the old or safe behaviour.</summary>
        public bool Allow(string kind, string subject = null)
        {
            if (!Enabled || kind == null) return true;
            Kind k = KindOf(kind);
            if (k.Off) return true;
            Counter c = CounterOf(k, subject);
            double now = _clock();
            if (c.PausedUntil > now) { c.Skipped++; SkippedTotal++; return false; }
            if (c.PausedUntil >= 0)
            {
                c.PausedUntil = -1;
                if (Log != null) Log("Co-op: guard: " + Label(kind, subject) + " resumed after its pause (" + c.Skipped + " skipped meanwhile)");
                c.Skipped = 0;
            }
            while (c.Times.Count > 0 && (now - c.Times.Peek() >= WindowSeconds || c.Times.Peek() > now)) c.Times.Dequeue();
            c.Times.Enqueue(now);
            if (c.Times.Count <= k.Limit) return true;
            TripNow(k, subject, c, now);
            return false;
        }

        /// <summary>True while this kind (for this subject) is paused; counts nothing.</summary>
        public bool IsPaused(string kind, string subject = null)
        {
            if (!Enabled || kind == null) return false;
            Kind k;
            if (!_kinds.TryGetValue(kind, out k) || k.Off) return false;
            Counter c;
            if (subject == null) c = k.Whole;
            else if (!k.Subjects.TryGetValue(subject, out c)) c = k.Others;
            return c != null && c.PausedUntil > _clock();
        }

        /// <summary>A limit kept elsewhere (MaxFruitlessReloads, a two-tries rule) gave up: noted with the trips for reports and the window, no pause.</summary>
        public void Record(string kind, string subject, string text)
        {
            AddTrip(new Trip { At = DateTime.Now, Time = _clock(), Kind = kind, Subject = subject, Text = text });
        }

        void AddTrip(Trip t)
        {
            _trips.Add(t);
            if (_trips.Count > 50) _trips.RemoveAt(0);
        }

        void TripNow(Kind k, string subject, Counter c, double now)
        {
            if (now - c.LastPauseEnd > ForgetMinutes * 60) c.Trips = 0;
            c.Trips++;
            double minutes = Math.Min(MaxPauseMinutes, PauseMinutes * Math.Pow(2, c.Trips - 1));
            int n = c.Times.Count;
            c.Times.Clear();
            c.PausedUntil = now + minutes * 60; c.LastPauseEnd = c.PausedUntil; c.Skipped = 0;
            TripsTotal++;
            _paused.Add(new Pause { K = k, Subject = subject, C = c });
            string text = Label(k.Name, subject) + " ran " + n + " times in a minute (normal <= " + k.Budget + "); paused it for " + Minutes(minutes) + " min"
                + (c.Trips > 1 ? " (trip " + c.Trips + " in a row)" : "") + (k.Fallback != "" ? "; meanwhile " + k.Fallback : "");
            AddTrip(new Trip { At = DateTime.Now, Time = now, Kind = k.Name, Subject = subject, Count = n, Budget = k.Budget, Minutes = minutes, Pause = true, Text = text });
            if (Log != null) Log("Co-op: guard: " + text);
        }

        static string Label(string kind, string subject) { return string.IsNullOrEmpty(subject) ? kind : kind + " (" + subject + ")"; }
        static string Minutes(double m) { return m.ToString(m == Math.Floor(m) ? "0" : "0.#", System.Globalization.CultureInfo.InvariantCulture); }

        /// <summary>What is paused now, newest first.</summary>
        public List<string> PausedNow()
        {
            double now = _clock();
            _paused.RemoveAll(p => p.C.PausedUntil <= now);
            return Enumerable.Reverse(_paused).Select(p => Label(p.K.Name, p.Subject) + " for " + Minutes(Math.Ceiling((p.C.PausedUntil - now) / 6) / 10) + " more min").ToList();
        }

        /// <summary>A short note for the sync light ("" when nothing is paused).</summary>
        public string LightNote()
        {
            if (_paused.Count == 0) return "";
            List<string> p = PausedNow();
            if (p.Count == 0) return "";
            return "guard paused " + p[0].Substring(0, p[0].IndexOf(" for ", StringComparison.Ordinal)) + (p.Count > 1 ? " +" + (p.Count - 1) : "");
        }

        /// <summary>Lines for the mod window: what is paused, and the last trip.</summary>
        public List<string> WindowLines()
        {
            var lines = new List<string>();
            if (!Enabled) { lines.Add("Guard: off (guard.txt)"); return lines; }
            foreach (string p in PausedNow()) lines.Add("Guard: paused " + p + " (it was looping)");
            Trip last = _trips.Count > 0 ? _trips[_trips.Count - 1] : null;
            if (last != null) lines.Add("Guard: " + TripsTotal + " trip(s) this game; last at " + last.At.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + ": " + last.Text);
            return lines;
        }

        /// <summary>A block for difference reports and 'Save my logs' ("" before the first trip).</summary>
        public string ReportText()
        {
            if (_trips.Count == 0 && _paused.Count == 0) return "";
            var nl = Environment.NewLine;
            var t = new System.Text.StringBuilder();
            t.Append("Guard (automatic actions far over their normal count; ").Append(TripsTotal).Append(" trip(s), ").Append(SkippedTotal).Append(" action(s) skipped while paused):").Append(nl);
            foreach (string p in PausedNow()) t.Append("  paused now: ").Append(p).Append(nl);
            foreach (Trip tr in _trips) t.Append("  ").Append(tr.At.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)).Append(tr.Pause ? " " : " (noted) ").Append(tr.Text).Append(nl);
            return t.ToString();
        }

        /// <summary>
        /// Read guard.txt. One setting a line, '#' starts a comment; "name value", "name = value" or "name: value":
        ///   off                    the guard does nothing          factor 5       trip above this many times the budget
        ///   pause 2                minutes, first trip              maxpause 30    longest pause (doubling stops there)
        ///   forget 15              minutes without a trip before the doubling starts again    ceiling 1200
        ///   &lt;kind&gt; &lt;n&gt;             normal count per minute for that kind (e.g. pos.teleport 20)
        ///   &lt;kind&gt; off           never pause that kind
        /// Returns a note for each line it did not understand. Applies to kinds counted from now on.
        /// </summary>
        static readonly string[] Settings = { "factor", "pause", "maxpause", "forget", "ceiling" };

        public List<string> Configure(string text)
        {
            var notes = new List<string>();
            if (text == null) return notes;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw;
                int hash = line.IndexOf('#');
                if (hash >= 0) line = line.Substring(0, hash);
                line = line.Replace('=', ' ').Replace(':', ' ').Replace('\t', ' ').Trim();
                if (line == "") continue;
                string[] w = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                string name = w[0].ToLowerInvariant();
                if (w.Length == 1)
                {
                    if (name == "off") Enabled = false; else if (name == "on") Enabled = true; else notes.Add("guard.txt: '" + raw.Trim() + "' not understood");
                    continue;
                }
                string val = w[1].ToLowerInvariant();
                double d;
                bool num = double.TryParse(val, System.Globalization.NumberStyles.Float, inv, out d) && d >= 0 && d < 1e6;
                if (name == "factor" && num && d >= 1) Factor = d;
                else if (name == "pause" && num && d > 0) PauseMinutes = d;
                else if (name == "maxpause" && num && d > 0) MaxPauseMinutes = d;
                else if (name == "forget" && num) ForgetMinutes = d;
                else if (name == "ceiling" && num && d >= 1) Ceiling = d;
                else if (val == "off") _off.Add(name);
                else if (val == "on") _off.Remove(name);
                else if (num && name.IndexOf('.') > 0 || num && name == "refusal") _budgets[name] = (int)Math.Round(d);
                else { notes.Add("guard.txt: '" + raw.Trim() + "' not understood"); continue; }
                if (!Rules.ContainsKey(name) && Array.IndexOf(Settings, name) < 0) notes.Add("guard.txt: '" + name + "' is not a kind this build counts (kept anyway)");
            }
            _kinds.Clear();   // budgets and limits are worked out again on next use
            _paused.Clear();
            return notes;
        }

        /// <summary>Lift every pause and forget the counts and trip levels (test bot; trips stay listed).</summary>
        public void ClearPauses()
        {
            foreach (Kind k in _kinds.Values) { k.Whole.PausedUntil = -1; k.Whole.Times.Clear(); k.Whole.Trips = 0; k.Subjects.Clear(); k.Others = null; }
            _paused.Clear();
        }

        /// <summary>The budget table (for the log at start and the docs).</summary>
        public static string Table()
        {
            var t = new System.Text.StringBuilder();
            foreach (var kv in Rules) t.Append(kv.Key).Append(" ").Append(kv.Value.Budget).Append("/min").Append(kv.Value.Per != "" ? " per " + kv.Value.Per : "").Append(Environment.NewLine);
            return t.ToString();
        }
    }

    /// <summary>The book the game-facing code counts in: Main points it at the session's own (session time) when it loads.</summary>
    public static class Guard
    {
        public static GuardBook Book = GuardBook.RealTime();
        public static bool Allow(string kind) { return Book.Allow(kind, null); }
        public static bool Allow(string kind, string subject) { return Book.Allow(kind, subject); }
        public static bool IsPaused(string kind) { return Book.IsPaused(kind, null); }
        public static bool IsPaused(string kind, string subject) { return Book.IsPaused(kind, subject); }
    }
}

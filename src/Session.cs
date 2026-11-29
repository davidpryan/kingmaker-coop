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
        /// <summary>Host: move up to count of an item from loot lying in the area into the party inventory. Returns how many moved.</summary>
        int TakeLoot(string itemGuid, int count);
        /// <summary>Host: move up to amount of coins from loot lying in the area into the party's gold. Returns how much moved.</summary>
        long TakeGold(long amount);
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

    public enum SessionMode { Offline, Host, Client }

    /// <summary>
    /// Shared-party co-op: every player runs the game on the same save. The host owns the session,
    /// decides who controls which party member, relays orders, and sends periodic corrections.
    /// Runs entirely on the game thread; call Update once per frame.
    /// </summary>
    public class Session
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
        double _arrivedAt = -1000, _lastHandoffAt = -1000, _awaitingSince;
        int _storyDiffStreak, _fruitlessReloads;
        double _resyncAnswerDue;
        const double ResyncAnswerSeconds = 90;

        /// <summary>Host: a save for the others is being made, sent, or still being loaded by someone.</summary>
        public bool HandoffPending { get { return _handoff != Handoff.Idle || _saveQueue.Count > 0 || _awaitingReady.Count > 0; } }
        const int MaxFruitlessReloads = 3;
        bool _digestUrgent;
        readonly HashSet<int> _awaitingReady = new HashSet<int>();   // host: players still loading the last save
        /// <summary>How many saves this session has asked for or sent because story state differed (for the log and tests).</summary>
        public int StoryResyncs { get; private set; }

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
        readonly Dictionary<int, double> _repairAnsweredAt = new Dictionary<int, double>();   // host: player -> time
        /// <summary>How many repair answers this client has applied, and how many it asked for (for the log and tests).</summary>
        public int StoryRepairsApplied { get; private set; }
        public int StoryRepairsAsked { get; private set; }

        // ---- test bot plumbing
        /// <summary>A bot message arrived: sender's player id (0 = host) and text.</summary>
        public Action<int, string> BotMessage;
        /// <summary>Client: called after every comparison with the host's summary, with the report text.</summary>
        public Action<string> StateChecked;
        public string LastStateCheck { get; private set; }

        // ---- diagnostics
        const float DigestInterval = 5f;
        float _digestTimer;
        string _lastDigestReport = "";
        /// <summary>Why the most recent OnLocalCommand answered as it did (for the log).</summary>
        public string LastVerdict { get; private set; }

        /// <summary>
        /// True on a joined client: the host decides damage, healing and what non-party units do,
        /// so this machine must not apply its own results.
        /// </summary>
        public bool HostDecidesOutcomes { get { return Mode == SessionMode.Client && _welcomed; } }

        string _localName = "Player";
        readonly Dictionary<string, int> _owners = new Dictionary<string, int>();
        readonly Dictionary<int, PlayerInfo> _connToPlayer = new Dictionary<int, PlayerInfo>(); // host only
        int _hostConn = -1;        // client only
        bool _welcomed;            // client only
        int _nextPlayerId = 1;
        bool _lobbyDirty;
        string _lastPartyKey = "";
        float _lobbyTimer, _snapshotTimer;
        bool _lastPaused;
        bool _hostPaused;   // client: the latest pause state heard from the host, applied on arriving in the game
        bool _wasInGame;
        MemoryStream _incomingSave;   // client only
        bool _incomingAuto;
        Message _latestSnapshot;      // client only
        long _incomingSize;
        readonly Queue<byte[]> _saveQueue = new Queue<byte[]>();   // host only: paced so no transport is flooded
        float _saveTimer;
        const float SaveChunkInterval = 0.05f;

        // ---- belongings
        const float BelongingsInterval = 1f;
        const float InventoryResendInterval = 5f;
        const float LootGraceSeconds = 4f;
        const long MaxGoldPerReport = 1000000;
        float _belongingsTimer, _sinceInventorySent;
        double _now;
        InventoryState _hostInventory;      // client: latest from host; host: last sent
        InventoryState _prevLocal;          // client: local totals after the last apply
        readonly Dictionary<string, double> _lootGrace = new Dictionary<string, double>();
        double _goldGraceUntil;
        // Client, after a deal made here: until the host's inventory shows the deal (or TradeHoldSeconds pass), its
        // gold and the traded items are not taken from the host, whose last figures may still be from before the deal.
        const double TradeHoldSeconds = 2 * InventoryResendInterval;
        double _tradeHoldUntil;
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

        public Session(IGame game)
        {
            _game = game;
            Players = new List<PlayerInfo>();
            Party = new List<PartySlot>();
            Warnings = new List<string>();
            Status = "Offline";
            HostArea = "";
            SaveNotice = "";
            LeaveNotice = "";
            RejoinTarget = "";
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
            CancelRejoin(); _rejoinFactory = null; RejoinTarget = ""; LeaveNotice = "";
            _localName = Clean(name);
            _net = Wrapped(listening);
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
            _rejoinFactory = reconnect;
            RejoinTarget = target ?? "";
            LeaveNotice = "";
            BeginJoin(connecting, name, status);
        }

        void BeginJoin(ITransport connecting, string name, string status)
        {
            Stop();
            _localName = Clean(name);
            _net = Wrapped(connecting);
            _game.KeepRunningInBackground(true);
            Mode = SessionMode.Client;
            LocalId = -1;
            Status = status;
            LastProblem = "";
            _attemptStartedAt = _now;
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
        public ITransport Net { get { return _net; } }

        public void Stop()
        {
            if (_net != null) { SayBye(); _net.Dispose(); _game.KeepRunningInBackground(false); }
            _byeReason = "";
            _heardFrom.Clear(); _connLoading.Clear(); _playerKeys.Clear(); _departed.Clear();
            _hostLoading = false; _quietShown = false; _aliveTimer = 0; _sentAliveInGame = null; _backInGameAt = -1000;
            _net = null;
            Warnings.Clear(); _lastResync.Clear();
            Mode = SessionMode.Offline;
            LocalId = HostId;
            Players.Clear();
            Party.Clear();
            _owners.Clear();
            _connToPlayer.Clear();
            _hostConn = -1;
            _welcomed = false;
            _nextPlayerId = 1;
            _lastPartyKey = "";
            _incomingSave = null;
            _saveQueue.Clear();
            _newcomerWaiting = false; _blockedFor = 0; _awaitingReady.Clear(); _storyDiffStreak = 0; _fruitlessReloads = 0; _resyncAnswerDue = 0; _digestUrgent = false; _arrivedAt = -1000; _lastHandoffAt = -1000; StoryResyncs = 0; ResetRepair(); _repairAnsweredAt.Clear(); StoryRepairsApplied = 0; StoryRepairsAsked = 0;
            _hostInventory = null; _prevLocal = null; _sentFlags = null; _hostFlags = null; FlagsCopied = 0; _heldDigest = null;
            _lootGrace.Clear(); _sentEquip.Clear(); _wantedEquip.Clear(); _tradeHoldUntil = 0; _tradeItems.Clear();
            _notesLogged.Clear(); _notesBefore.Clear(); LastStateNotes = "";
            _handoff = Handoff.Idle; _watchArea = null; _watchLevels = -1; _watchHours = -1;
            _pauseEchoes = 0;
            ResetTime();
            HostArea = "";
            Status = "Offline";
        }

        // ---------------------------------------------------------------- ownership

        public int OwnerOf(string unitId)
        {
            int owner;
            return _owners.TryGetValue(unitId, out owner) ? owner : HostId;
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
            _owners[unitId] = playerId;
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
            if (Mode == SessionMode.Offline) return true;
            if (Mode == SessionMode.Client && !_welcomed) return true;
            // Enemies and NPCs, and anything the rules force on a unit (attacks of opportunity, fleeing...),
            // are decided by the host alone, whoever owns the unit.
            if (!isPartyMember || (cmd != null && cmd.HostDecided))
            {
                if (Mode == SessionMode.Client) { LastVerdict = "cancelled here: the host decides this"; return false; }
                if (cmd != null && _connToPlayer.Count > 0) ToPlayers(Protocol.Encode(new Message { Type = MsgType.Command, Command = cmd }));
                LastVerdict = cmd != null ? "host decides: run and sent" : "host decides: run, not a kind that is sent";
                return true;
            }
            // Kinds the mod cannot send (talking to someone, area exits, camping...) run on the host only, and there
            // for every party member, so a host action that moves the whole party is not held up by others' characters.
            if (cmd == null)
            {
                LastVerdict = Mode == SessionMode.Host ? "run on host only: not a kind that is sent" : "cancelled here: not a kind that is sent, host only";
                return Mode == SessionMode.Host;
            }
            if (OwnerOf(unitId) != LocalId) { LastVerdict = "cancelled here: belongs to " + PlayerName(OwnerOf(unitId)); return false; }
            LastVerdict = "run and sent";
            var data = Protocol.Encode(new Message { Type = MsgType.Command, Command = cmd });
            if (Mode == SessionMode.Host) ToPlayers(data);
            else _net.Send(_hostConn, data);
            return true;
        }

        // ---------------------------------------------------------------- frame update

        public void Update(float dt)
        {
            if (Mode == SessionMode.Offline || _net == null)
            {
                if (Mode == SessionMode.Offline) { _now += dt; try { RejoinTick(); } catch (Exception ex) { _game.Log("Co-op: rejoin attempt failed: " + ex.Message); } }
                return;
            }

            _net.Poll();

            // After a stall (loading screen, alt-tab) many corrections can be waiting. Only the newest matters.
            _latestSnapshot = null;

            NetEvent e;
            while (_net != null && _net.TryDequeue(out e))
            {
                try { Handle(e); }
                catch (Exception ex)
                {
                    _game.Log("Bad network event from connection " + e.ConnId + ": " + ex);
                    if (Mode == SessionMode.Host) _net.Disconnect(e.ConnId);
                }
            }
            if (Mode == SessionMode.Offline || _net == null) return;

            if (_latestSnapshot != null && _welcomed && _game.InGame && _latestSnapshot.Area == _game.AreaId)
            {
                _game.ApplySnapshot(_latestSnapshot.Units);
                _latestSnapshot = null;
            }

            SyncPause();

            _now += dt;
            LeaveTick(dt);
            if (Mode == SessionMode.Offline || _net == null) return;
            _belongingsTimer += dt;
            if (_belongingsTimer >= BelongingsInterval)
            {
                _belongingsTimer = 0;
                try { SyncBelongingsTick(); }
                catch (Exception ex) { _game.Log("Belongings sync failed: " + ex); }
                try { SyncFlags(); }
                catch (Exception ex) { _game.Log("Story flag sync failed: " + ex); }
                if (_heldDigest != null && Mode == SessionMode.Client && _game.InGame && !_game.StoryBusy && ++_heldQuiet >= 3)
                {
                    Message held = _heldDigest; _heldDigest = null;
                    if (!AreaMismatch) CompareDigest(held.Values, held.Urgent, held);
                }

                _digestTimer += BelongingsInterval;
                Dictionary<string, string> sample = null;
                if (_digestTimer >= DigestInterval || _digestUrgent)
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
            }

            if (Mode == SessionMode.Host)
            {
                _saveTimer += dt;
                if (_saveQueue.Count > 0 && _saveTimer >= SaveChunkInterval)
                {
                    _saveTimer = 0;
                    ToPlayers(_saveQueue.Dequeue());
                    if (_saveQueue.Count == 0) SaveNotice = SaveNotice.Replace("Sending", "Sent");
                }

                try { HandoffTick(dt); }
                catch (Exception ex) { _handoff = Handoff.Idle; _game.Log("Automatic save failed: " + ex); }

                _lobbyTimer += dt;
                if (_lobbyTimer >= LobbyInterval) { _lobbyTimer = 0; RefreshParty(); }
                if (_lobbyDirty) BroadcastLobby();

                _snapshotTimer += dt;
                if (_snapshotTimer >= SnapshotInterval)
                {
                    _snapshotTimer = 0;
                    if (_connToPlayer.Count > 0 && _game.InGame)
                        ToPlayers(Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = _game.AreaId, Units = _game.Snapshot(), HasClock = true, HostTime = _now, HostGameHours = SafeGameHours() }));
                }
            }
        }

        void SyncPause()
        {
            bool inGame = _game.InGame;
            bool arrived = inGame && !_wasInGame;
            _wasInGame = inGame;
            if (!inGame) return;
            if (Mode == SessionMode.Client && !_welcomed) return;
            if (arrived && Mode == SessionMode.Client)
            {
                _arrivedAt = _now; _resyncAnswerDue = 0;
                _storyDiffStreak = 0;
                _net.Send(_hostConn, Protocol.Encode(new Message { Type = MsgType.Ready }));
                // Just finished loading: take the host's pause state instead of pushing this game's own onto everyone.
                _lastPaused = _hostPaused;
                if (_game.Paused != _hostPaused) _game.Paused = _hostPaused;
                return;
            }
            bool paused = _game.Paused;
            if (paused == _lastPaused) return;
            _lastPaused = paused;
            var data = Protocol.Encode(new Message { Type = MsgType.Pause, Paused = paused, PlayerId = LocalId });
            if (Mode == SessionMode.Host) ToPlayers(data);
            else { _net.Send(_hostConn, data); _pauseEchoes++; _pauseSentAt = _now; }
        }

        // Client: pause changes sent to the host whose echo has not come back yet. Over a slow network the host's own
        // pause change can cross ours on the way ("host unpauses" while "client pauses"): each side would take the
        // other's, and the two games would stay split until the next press. The host's order of events decides
        // instead: it echoes every client's pause back, and until the echo of our latest one arrives, a pause state
        // the host sent before it had heard ours is out of date and is skipped (ours, and the echo, follow it).
        int _pauseEchoes;
        double _pauseSentAt;
        const double PauseEchoSeconds = 5;

        void ApplyPause(bool paused)
        {
            _hostPaused = paused;
            if (!_game.InGame) return;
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
                    if (Mode == SessionMode.Client && !_welcomed) { Stop(); Status = e.Text; NoteProblem(e.Text); }
                    else if (Mode == SessionMode.Host && _net.ConnectionCount == 0 && _connToPlayer.Count == 0 && e.Text.StartsWith("Steam could not")) { Stop(); Status = e.Text; }
                    break;

                case NetEventKind.Info:
                    Status = e.Text;
                    break;

                case NetEventKind.Connected:
                    if (Mode == SessionMode.Host)
                    {
                        IncomingConnections++;
                        _game.Log("Incoming connection" + (string.IsNullOrEmpty(e.Text) ? "" : " from " + e.Text) + " (connection " + e.ConnId + ")");
                    }
                    if (Mode == SessionMode.Client)
                    {
                        _hostConn = e.ConnId;
                        Status = "Connected, joining...";
                        _net.Send(_hostConn, Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = _localName, GameVersion = _game.GameVersion, Mods = _game.OtherMods, Area = _game.InGame ? _game.AreaId : "", ModVersion = _game.ModVersion ?? "", Dlcs = _game.Dlcs ?? new List<string>(), HasFingerprint = true, PlayerKey = PlayerKey ?? "" }));
                    }
                    break;

                case NetEventKind.Disconnected:
                    if (Mode == SessionMode.Client)
                    {
                        if (_welcomed) LoseHost(false, "the connection closed");
                        else
                        {
                            Stop();
                            Status = "Disconnected from host";
                            NoteProblem("The host closed the connection before you were let in (it may be running another mod version, or hosting stopped).");
                        }
                    }
                    else DropPlayer(e.ConnId, "the connection closed");
                    break;

                case NetEventKind.Data:
                    if (Mode == SessionMode.Host) _heardFrom[e.ConnId] = _now;
                    else _lastHeardHost = _now;
                    var m = Protocol.Decode(e.Data);
                    if (Mode == SessionMode.Host) HostReceive(e.ConnId, m);
                    else ClientReceive(m);
                    break;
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
                    _net.Send(conn, Protocol.Encode(new Message { Type = MsgType.Reject, Text = "Mod version mismatch (host uses protocol " + Protocol.Version + ")" }));
                    return;
                }
                string refusal = GameVersionRefusal(Clean(m.Text), m.GameVersion);
                if (refusal != null)
                {
                    _net.Send(conn, Protocol.Encode(new Message { Type = MsgType.Reject, Text = refusal }));
                    if (Warnings.Count < 20) Warnings.Add("Refused " + Clean(m.Text) + ": " + refusal);
                    _game.Log("Co-op: refused " + Clean(m.Text) + ": " + refusal);
                    return;
                }
                string identity = Identity(m.PlayerKey, m.Text);
                DropStaleCopyOf(identity, conn);
                player = new PlayerInfo { Id = _nextPlayerId++, Name = Clean(m.Text) };
                // Two players with the same name make the party list unreadable ("este=Player, Linzi=Player").
                for (int n = 2; Players.Any(p => p.Name == player.Name); n++) player.Name = Clean(m.Text) + " " + n;
                _connToPlayer[conn] = player;
                Players.Add(player);
                _playerKeys[player.Id] = identity;
                _heardFrom[conn] = _now;
                GiveBackCharacters(player, identity);
                string differences = Compare(player.Name, m);
                _net.Send(conn, Protocol.Encode(new Message { Type = MsgType.Welcome, PlayerId = player.Id, Text = differences }));
                _net.Send(conn, Protocol.Encode(new Message { Type = MsgType.Pause, Paused = _lastPaused, PlayerId = HostId }));
                _lobbyDirty = true;
                _hostInventory = null;   // resend belongings to the newcomer
                _sentFlags = null;
                _sentEquip.Clear();
                if (_game.InGame && !string.IsNullOrEmpty(m.Area) && m.Area == _game.AreaId)
                {
                    // Already in the same place (a rejoin, or both loaded the same save): no save, no loading screen.
                    // The state check that follows makes the newcomer ask for one if its story differs after all.
                    _digestUrgent = true;
                    _game.Log(player.Name + " joined, already in this area: comparing state instead of sending a save");
                }
                else
                {
                    RequestHandoff(player.Name + " joined");
                    _newcomerWaiting = true;
                    _game.Log(player.Name + " joined");
                }
                return;
            }

            if (!known) return; // must say Hello first

            switch (m.Type)
            {
                case MsgType.Command:
                    if (m.Command == null || m.Command.HostDecided || OwnerOf(m.Command.UnitId) != player.Id)
                    {
                        _game.Log("Ignored order from " + player.Name + " for a character they do not control");
                        return;
                    }
                    if (_game.InGame) _game.Execute(m.Command);
                    ToPlayers(Protocol.Encode(m), conn);
                    break;

                case MsgType.Pause:
                    ApplyPause(m.Paused);
                    m.PlayerId = player.Id;
                    ToPlayers(Protocol.Encode(m));   // the sender too: its echo tells it the host's order of events (see _pauseEchoes)
                    break;

                case MsgType.LootTake:
                    // A client picked something up. The host takes the same things out of its own copy of
                    // the loot, so nothing is created from thin air; the next inventory message confirms it.
                    if (!SyncBelongings || !_game.InGame || m.Inventory == null) break;
                    foreach (var kv in m.Inventory.Items)
                        if (kv.Value > 0 && kv.Value <= 10000)
                            _game.Log("Loot from " + player.Name + ": " + kv.Value + " x " + kv.Key + " -> found " + _game.TakeLoot(kv.Key, kv.Value) + " in the host's loot");
                    if (m.Inventory.Gold > 0 && m.Inventory.Gold <= MaxGoldPerReport)
                        _game.Log("Gold from " + player.Name + ": " + m.Inventory.Gold + " -> found " + _game.TakeGold(m.Inventory.Gold));
                    _hostInventory = null;   // send fresh totals on the next tick
                    break;

                case MsgType.Bye:
                    DropPlayer(conn, "said goodbye" + (string.IsNullOrEmpty(m.Text) ? "" : ": " + m.Text));
                    _net.Disconnect(conn);
                    break;

                case MsgType.Game:
                    if (m.Text == RepairAskTopic) { AnswerRepair(conn, player, m.Values); break; }
                    if (m.Text == RepairDataTopic) break;
                    if (m.Text == AliveTopic) { string here; _connLoading[conn] = m.Values.TryGetValue("ingame", out here) && here == "0"; NoteAlive(PeerOf(conn), m.Values); break; }
                    try { _game.OnGameMessage(m.Text, m.Values, player.Id); } catch (Exception ex) { _game.Log("Game message '" + m.Text + "' from " + player.Name + " failed: " + ex); }
                    break;

                case MsgType.Ready:
                    if (_awaitingReady.Remove(player.Id)) _game.Log(player.Name + " is back in the game after loading");
                    break;

                case MsgType.Bot:
                    if (BotMessage != null) BotMessage(player.Id, m.Text);
                    break;

                case MsgType.Resync:
                {
                    // A client thinks it has drifted too far: send everyone a fresh save, but not too often.
                    double last;
                    if (_lastResync.TryGetValue(player.Id, out last) && _now - last < ResyncCooldownSeconds) break;
                    _game.Log(player.Name + " asked for a fresh save");
                    _lastResync[player.Id] = _now;
                    StoryResyncs++;
                    RequestHandoff(player.Name + " asked to resync");
                    if (m.Urgent) _newcomerWaiting = true;   // cannot play on: the newest existing save beats waiting for a fight to end
                    break;
                }

                case MsgType.Equip:
                    if (!SyncBelongings || OwnerOf(m.UnitId) != player.Id) { _game.Log("Ignored equipment for " + m.UnitId + " from " + player.Name); break; }
                    _game.Log("Equipment from " + player.Name + " for " + m.UnitId + ": " + m.Slots.Count(x => x != "") + " items worn");
                    _wantedEquip[m.UnitId] = m.Slots;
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
                    _welcomed = true;
                    Warnings.Clear();
                    if (!string.IsNullOrEmpty(m.Text)) Warnings.Add(m.Text);
                    _lastPaused = _game.Paused;
                    _lastHeardHost = _now;
                    _lastSnapshotHostTime = double.MinValue; _clock.Reset();
                    if (Rejoining)
                    {
                        Rejoining = false;
                        LeaveNotice = "Back in the session (reconnected after " + RejoinAttempts + " attempt" + (RejoinAttempts == 1 ? "" : "s") + "). Your characters are handed over again as before.";
                        _game.Log("Co-op: " + LeaveNotice);
                    }
                    Status = "Joined";
                    _game.Log("Joined as player " + LocalId + (string.IsNullOrEmpty(m.Text) ? "" : " - " + m.Text));
                    break;

                case MsgType.Reject:
                    _game.Log("Co-op: the host refused this player: " + m.Text);
                    CancelRejoin();
                    Stop();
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
                    Party = m.Party;
                    _owners.Clear();
                    foreach (var s in m.Party) _owners[s.UnitId] = s.OwnerId;
                    _game.Log("Party: " + string.Join(", ", m.Party.Select(s => s.Name + "=" + PlayerName(s.OwnerId)).ToArray()));
                    break;

                case MsgType.Command:
                    if (_welcomed && _game.InGame && m.Command != null) _game.Execute(m.Command);
                    break;

                case MsgType.Pause:
                    if (!_welcomed) break;
                    if (_pauseEchoes > 0 && _now - _pauseSentAt > LagAllowance(PauseEchoSeconds, 2, 10)) _pauseEchoes = 0;   // a host that does not echo
                    if (_pauseEchoes > 0)
                    {
                        if (m.PlayerId == LocalId) _pauseEchoes--;
                        if (_pauseEchoes > 0 || m.PlayerId != LocalId)
                        {
                            if (m.PlayerId != LocalId) PauseNote("Co-op: a pause change from the host crossed this player's own on the way; following the host's order of events");
                            break;
                        }
                    }
                    ApplyPause(m.Paused);
                    break;

                case MsgType.Snapshot:
                    if (!SnapshotInOrder(m)) break;
                    _latestSnapshot = m;   // applied once per frame, newest only
                    NoteHostClock(m);
                    break;

                case MsgType.Inventory:
                    if (_welcomed && m.Inventory != null)
                    {
                        if (_hostInventory == null) _game.Log("First inventory from host: " + m.Inventory.Items.Count + " kinds of item, " + m.Inventory.Gold + " gold");
                        _hostInventory = m.Inventory;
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
                    if (_game.StoryBusy) { _heldDigest = m; _heldQuiet = 0; }
                    else if (_heldDigest == null) CompareDigest(m.Values, m.Urgent, m);
                    else _heldDigest = m;
                    break;

                case MsgType.Flags:
                    _hostFlags = m.Values;   // applied on the next tick, and again after every load
                    break;

                case MsgType.Game:
                    if (m.Text == RepairDataTopic) { if (_welcomed) OnRepairData(m.Values); break; }
                    if (m.Text == RepairAskTopic) break;
                    if (m.Text == AliveTopic) { string here; _hostLoading = m.Values.TryGetValue("ingame", out here) && here == "0"; NoteAlive(_hostPeer, m.Values); break; }
                    if (_welcomed) { try { _game.OnGameMessage(m.Text, m.Values, HostId); } catch (Exception ex) { _game.Log("Game message '" + m.Text + "' failed: " + ex); } }
                    break;

                case MsgType.Bot:
                    if (BotMessage != null) BotMessage(HostId, m.Text);
                    break;

                case MsgType.SaveBegin:
                    if (!_welcomed) break;
                    _incomingAuto = m.AutoLoad;
                    if (m.Size <= 0 || m.Size > Protocol.MaxSaveBytes) { _incomingSave = null; SaveNotice = "Host offered a save of an invalid size; ignored."; break; }
                    _incomingSave = new MemoryStream();
                    _incomingSize = m.Size;
                    SaveNotice = "Receiving the host's save...";
                    break;

                case MsgType.SaveChunk:
                    if (_incomingSave == null || m.Bytes == null) break;
                    if (_incomingSave.Length + m.Bytes.Length > _incomingSize) { _incomingSave = null; SaveNotice = "Save transfer was corrupt; ask the host to send it again."; break; }
                    _incomingSave.Write(m.Bytes, 0, m.Bytes.Length);
                    SaveNotice = "Receiving the host's save... " + (_incomingSave.Length * 100 / _incomingSize) + "%";
                    break;

                case MsgType.SaveEnd:
                    if (_incomingSave == null) break;
                    var received = _incomingSave;
                    _incomingSave = null;
                    if (received.Length != _incomingSize) { SaveNotice = "Save transfer was incomplete; ask the host to send it again."; break; }
                    try
                    {
                        // Always the same fixed file name inside the game's own save folder.
                        Directory.CreateDirectory(_game.SaveFolder);
                        string target = Path.Combine(_game.SaveFolder, ReceivedSaveFile);
                        string temp = target + ".part";
                        File.WriteAllBytes(temp, received.ToArray());
                        if (File.Exists(target)) File.Delete(target);
                        File.Move(temp, target);
                        _prevLocal = null; _lootGrace.Clear(); _wantedEquip.Clear(); _tradeHoldUntil = 0; _tradeItems.Clear();
                        _game.Log("Host's save received: " + received.Length + " bytes, automatic load " + (_incomingAuto && AutoLoadSaves ? "on" : "off"));
                        if (_incomingAuto && AutoLoadSaves && _game.LoadSave(target))
                            SaveNotice = "Loading the host's save...";
                        else
                        {
                            SaveNotice = "Received the host's save. Open Load Game and load the newest save (file '" + ReceivedSaveFile + "').";
                            // Not loading it now, so the host must not wait for this player before the next save.
                            _net.Send(_hostConn, Protocol.Encode(new Message { Type = MsgType.Ready }));
                        }
                    }
                    catch (Exception ex) { SaveNotice = "Could not store the host's save: " + ex.Message; }
                    break;
            }
        }

        /// <summary>Host only: send the most recently written save file to every joined player.</summary>
        public void SendLatestSave()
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
                if (newest.Length > Protocol.MaxSaveBytes) { SaveNotice = "Newest save is too large to send."; return; }
                byte[] all = File.ReadAllBytes(newest.FullName);
                _saveQueue.Enqueue(Protocol.Encode(new Message { Type = MsgType.SaveBegin, Text = newest.Name, Size = all.LongLength, AutoLoad = true }));
                for (int offset = 0; offset < all.Length; offset += Protocol.SaveChunkBytes)
                {
                    var chunk = new byte[Math.Min(Protocol.SaveChunkBytes, all.Length - offset)];
                    Buffer.BlockCopy(all, offset, chunk, 0, chunk.Length);
                    _saveQueue.Enqueue(Protocol.Encode(new Message { Type = MsgType.SaveChunk, Bytes = chunk }));
                }
                _saveQueue.Enqueue(Protocol.Encode(new Message { Type = MsgType.SaveEnd }));
                _game.Log("Sending save '" + newest.Name + "' (" + all.Length + " bytes) to " + _connToPlayer.Count + " player(s)");
                _lastHandoffAt = _now;
                _awaitingSince = _now;
                _awaitingReady.Clear();
                foreach (PlayerInfo p in _connToPlayer.Values) _awaitingReady.Add(p.Id);
                SaveNotice = "Sending '" + newest.Name + "' (" + (all.Length / 1024) + " KB, saved " + newest.LastWriteTime.ToString("HH:mm:ss") + ") to " + _connToPlayer.Count + " player(s).";
            }
            catch (Exception ex) { SaveNotice = "Could not send save: " + ex.Message; }
        }

        // ---------------------------------------------------------------- host lobby

        void RefreshParty()
        {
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
            HostArea = _game.InGame ? _game.AreaId : "";
            foreach (var s in Party) s.OwnerId = OwnerOf(s.UnitId);
            ToPlayers(Protocol.Encode(new Message { Type = MsgType.Lobby, Area = HostArea, Players = Players, Party = Party }));
        }

        // ---------------------------------------------------------------- keeping players in step

        /// <summary>Host: note how a joining player's game differs from this one. Returns the text sent back to them.</summary>
        string Compare(string playerName, Message hello)
        {
            string theirVersion = hello.GameVersion;
            List<string> theirMods = hello.Mods;
            var notes = new List<string>();
            string mine = _game.GameVersion ?? "";
            if (!string.IsNullOrEmpty(theirVersion) && theirVersion != mine)
                notes.Add("game version " + theirVersion + " vs host " + mine);
            if (hello.HasFingerprint)
            {
                // Older builds do not send these; then nothing is said about them.
                string myMod = _game.ModVersion ?? "";
                if (hello.ModVersion != myMod) notes.Add("co-op mod " + (hello.ModVersion == "" ? "(unknown)" : hello.ModVersion) + " vs host " + (myMod == "" ? "(unknown)" : myMod));
                var hostDlcs = new HashSet<string>(_game.Dlcs ?? new List<string>());
                var joinDlcs = new HashSet<string>(hello.Dlcs);
                var dlcOnlyHost = hostDlcs.Where(x => !joinDlcs.Contains(x)).OrderBy(x => x, StringComparer.Ordinal).ToList();
                var dlcOnlyJoin = joinDlcs.Where(x => !hostDlcs.Contains(x)).OrderBy(x => x, StringComparer.Ordinal).ToList();
                if (dlcOnlyHost.Count > 0) notes.Add("DLC only the host has: " + string.Join(", ", dlcOnlyHost.ToArray()));
                if (dlcOnlyJoin.Count > 0) notes.Add("DLC only " + playerName + " has: " + string.Join(", ", dlcOnlyJoin.ToArray()));
            }

            var hostMods = new HashSet<string>(_game.OtherMods ?? new List<string>());
            var joinMods = new HashSet<string>(theirMods ?? new List<string>());
            var onlyHost = hostMods.Where(x => !joinMods.Contains(x)).OrderBy(x => x).ToList();
            var onlyJoin = joinMods.Where(x => !hostMods.Contains(x)).OrderBy(x => x).ToList();
            if (onlyHost.Count > 0) notes.Add("only the host has: " + string.Join(", ", onlyHost.Take(8).ToArray()) + (onlyHost.Count > 8 ? "..." : ""));
            if (onlyJoin.Count > 0) notes.Add("only " + playerName + " has: " + string.Join(", ", onlyJoin.Take(8).ToArray()) + (onlyJoin.Count > 8 ? "..." : ""));

            if (notes.Count == 0) return "";
            string text = playerName + " differs from the host - " + string.Join("; ", notes.ToArray()) + ". Expect things to drift apart until these match.";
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
                if (IsReportOnly(kv.Key))
                {
                    // Report-only: shown with both values, never a difference, never a reload.
                    if (!mine.TryGetValue(kv.Key, out here)) here = "(none)";
                    if (here != kv.Value) notes.Add(kv.Key + ": host=" + kv.Value + " here=" + here);
                    continue;
                }
                if (unsettled.Contains(kv.Key)) continue;   // changed too recently on one side to judge (see UnsettledKeys)
                checkedValues++;
                if (!mine.TryGetValue(kv.Key, out here)) differences.Add(kv.Key + ": host=" + kv.Value + " here=(none)");
                else if (here != kv.Value && !CloseEnough(kv.Key, kv.Value, here)) differences.Add(kv.Key + ": host=" + kv.Value + " here=" + here);
                else continue;
                if (kv.Key.StartsWith(StoryPrefix)) { storyDiffers = true; storyKeys.Add(kv.Key); }
            }

            // Story state (quests, flags, who is in the party, levels, the calendar) cannot be patched piece by
            // piece, so a difference there is settled by loading the host's save - but only when it is real, has
            // lasted (unless the host says something just happened), and this game is not fresh from a loading screen.
            _storyDiffStreak = storyDiffers ? _storyDiffStreak + 1 : 0;
            if (!storyDiffers) { _fruitlessReloads = 0; ResetRepair(); }
            if (storyDiffers && AutoLoadSaves && (urgent || _storyDiffStreak >= 2) && _now - _arrivedAt >= ClientSettle && _incomingSave == null && _now >= _resyncAnswerDue
                && !TryRepair(storyKeys))
            {
                _storyDiffStreak = 0;
                _resyncAnswerDue = _now + ResyncAnswerSeconds;   // one request at a time: give the host's save time to be made and arrive
                _arrivedAt = _now;   // do not ask again until this one has had time to arrive and load
                if (_fruitlessReloads >= MaxFruitlessReloads)
                {
                    // Loading the host's save has not removed the difference. Asking again would only loop.
                    if (_fruitlessReloads == MaxFruitlessReloads)
                    {
                        _fruitlessReloads++;
                        SaveNotice = "Still out of step with the host after " + MaxFruitlessReloads + " reloads. Not reloading again automatically; use the button if needed.";
                        _game.Log(SaveNotice);
                    }
                }
                else
                {
                    _fruitlessReloads++;
                    StoryResyncs++;
                    _game.Log("Story state differs from the host's; asking for its save (" + _fruitlessReloads + " of " + MaxFruitlessReloads + " before giving up)");
                    _net.Send(_hostConn, Protocol.Encode(new Message { Type = MsgType.Resync }));
                }
            }
            foreach (var kv in mine)
                if (!host.ContainsKey(kv.Key))
                {
                    if (IsReportOnly(kv.Key)) { if (kv.Value != "0" && kv.Value != "") notes.Add(kv.Key + ": host=(none) here=" + kv.Value); }   // client-only counts: worth a note only when not zero
                    else if (!unsettled.Contains(kv.Key)) differences.Add(kv.Key + ": host=(none) here=" + kv.Value);
                }
            NoteReportOnly(notes);

            string report = differences.Count == 0
                ? "State check: in step with the host (" + checkedValues + " values" + (unsettled.Count > 0 ? ", " + unsettled.Count + " still settling" : "") + ")"
                : "State check: " + differences.Count + " of " + checkedValues + " values differ" + (unsettled.Count > 0 ? " (" + unsettled.Count + " still settling)" : "") + " - " + string.Join("; ", differences.Take(25).ToArray()) + (differences.Count > 25 ? "; ..." : "");
            LastStateCheck = report;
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

        public static bool IsReportOnly(string key) { return key.StartsWith(ReportOnlyPrefix, StringComparison.Ordinal); }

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
            if (!RepairInPlace || repair == null || keys.Count == 0 || Mode != SessionMode.Client || !_welcomed) return false;
            ICollection<string> patchable;
            try { patchable = repair.PatchableStoryKeys; } catch (Exception ex) { _game.Log("Co-op: story repair unavailable: " + ex.Message); return false; }
            keys.Sort(StringComparer.Ordinal);
            string joined = string.Join(",", keys.ToArray());
            var cannot = keys.Where(k => patchable == null || !patchable.Contains(k) || _repairRefused.Contains(k)).ToList();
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
            foreach (string k in keys) { int n; _repairTries.TryGetValue(k, out n); _repairTries[k] = n + 1; }
            if (_repairFirstAt < 0) _repairFirstAt = _now;
            _repairAskDue = _now + LagAllowance(RepairAnswerSeconds, 2, 16);
            StoryRepairsAsked++;
            int attempt = keys.Max(k => _repairTries[k]);
            _game.Log("Co-op: story state differs (" + joined + "); asking the host for the detail to correct it in place (try " + attempt + " of " + MaxRepairTries + ")");
            _repairLastSaid = "";
            _net.Send(_hostConn, Protocol.Encode(new Message { Type = MsgType.Game, Text = RepairAskTopic, Values = new Dictionary<string, string> { { "keys", joined } } }));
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
            _net.Send(conn, Protocol.Encode(new Message { Type = MsgType.Game, Text = RepairDataTopic, Values = answer }));
        }

        /// <summary>Client: the host's detail arrived. Apply it in place; keys refused here go straight to a save next time.</summary>
        void OnRepairData(Dictionary<string, string> v)
        {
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
            if (!_game.InGame || _game.StoryBusy || AreaMismatch || _incomingSave != null) { _game.Log("Co-op: story correction skipped (this copy is busy, in another area or receiving a save)"); return; }
            ICollection<string> refused;
            try { refused = repair.ApplyStoryDetail(keys, v) ?? new List<string>(); }
            catch (Exception ex) { _game.Log("Co-op: story correction failed: " + ex); refused = keys; }
            foreach (string k in refused) _repairRefused.Add(k);
            StoryRepairsApplied++;
            var applied = keys.Where(k => !refused.Contains(k)).ToArray();
            _game.Log("Co-op: story corrected in place from the host's detail: " + (applied.Length == 0 ? "nothing" : string.Join(", ", applied))
                + (refused.Count == 0 ? "" : "; refused here, so the host's save will be loaded: " + string.Join(", ", refused.ToArray())));
        }

        /// <summary>Positions are never identical on two machines; anything within three metres counts as the same place.</summary>
        static bool CloseEnough(string key, string a, string b)
        {
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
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
            if (Mode == SessionMode.Host) ToPlayers(data);
            else if (_welcomed) _net.Send(_hostConn, data);
        }

        /// <summary>Host: send the state summary now, without waiting for the five-second tick.</summary>
        /// <summary>The game layer saw a story change on the host: send the next state check as urgent.</summary>
        public void MarkStoryChanged() { if (Mode == SessionMode.Host) _digestUrgent = true; }
        public void SendDigestNow() { _digestUrgent = false; _digestTimer = DigestInterval; }

        public bool Welcomed { get { return _welcomed; } }
        public int PlayerCount { get { return Players.Count; } }

        /// <summary>Write a numbered marker to the log, so the person testing can say "after marker 3 I looted the chest".</summary>
        public int AddMarker()
        {
            _markers++;
            _game.Log("=== MARKER " + _markers + " === (" + Mode + ", " + Status + ")");
            return _markers;
        }
        int _markers;

        /// <summary>Client: ask the host for a fresh save because this game has drifted.</summary>
        /// <param name="stuck">This copy cannot play on at all (for example its own game-over screen): the host may send
        /// the newest existing save if it cannot make a fresh one now.</param>
        public void RequestResync(bool stuck = false)
        {
            if (Mode != SessionMode.Client || !_welcomed) return;
            _net.Send(_hostConn, Protocol.Encode(new Message { Type = MsgType.Resync, Urgent = stuck }));
            SaveNotice = "Asked the host for a fresh save...";
        }

        // ---------------------------------------------------------------- belongings

        Message _heldDigest;
        int _heldQuiet;

        /// <summary>Game layer to game layer: from the host to every player, or from a client to the host.</summary>
        public void SendGame(string topic, Dictionary<string, string> values)
        {
            byte[] data = Protocol.Encode(new Message { Type = MsgType.Game, Text = topic, Values = values ?? new Dictionary<string, string>() });
            if (Mode == SessionMode.Host) ToPlayers(data);
            else if (Mode == SessionMode.Client && _welcomed) _net.Send(_hostConn, data);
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
            if (Mode == SessionMode.Host)
            {
                if (_connToPlayer.Count == 0 || _game.StoryBusy) return;
                Dictionary<string, string> flags = _game.GetFlags();
                if (_sentFlags != null && SameValues(flags, _sentFlags)) return;
                _sentFlags = flags;
                ToPlayers(Protocol.Encode(new Message { Type = MsgType.Flags, Values = flags }));
            }
            else if (Mode == SessionMode.Client && _welcomed && !AreaMismatch && _hostFlags != null && _incomingSave == null)
            {
                if (SameValues(_game.GetFlags(), _hostFlags)) return;
                int changed = _game.ApplyFlags(_hostFlags);
                FlagsCopied += changed;
            }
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
            if (Mode == SessionMode.Client && (!_welcomed || AreaMismatch)) return;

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
                if (picked.Items.Count > 0 || picked.Gold > 0)
                {
                    _game.Log("Picked up here, asking the host: " + string.Join(", ", picked.Items.Select(kv => kv.Value + " x " + kv.Key).ToArray()) + (picked.Gold > 0 ? " gold " + picked.Gold : ""));
                    _net.Send(_hostConn, Protocol.Encode(new Message { Type = MsgType.LootTake, Inventory = picked }));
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
            bool shown = _hostInventory.Gold == local.Gold && _tradeItems.All(g => Count(_hostInventory, g) == Count(local, g));
            if (shown || _tradeHoldUntil <= _now)
            {
                _game.Log(shown ? "Host's inventory shows the deal made here" : "Host's inventory still does not show the deal made here after " + TradeHold.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " s; taking the host's figures");
                _tradeHoldUntil = 0; _tradeItems.Clear();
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
                    List<string> worn = _game.GetEquipment(slot.UnitId);
                    if (worn == null) continue;
                    string key = string.Join("|", worn.ToArray());
                    string sent;
                    if (_sentEquip.TryGetValue(slot.UnitId, out sent) && sent == key) continue;
                    _sentEquip[slot.UnitId] = key;
                    _game.Log("Sending equipment of " + slot.Name + ": " + string.Join(" ", worn.Select((g, i) => g == "" ? null : i + "=" + (g.Length > 8 ? g.Substring(0, 8) : g)).Where(x => x != null).ToArray()));
                    var data = Protocol.Encode(new Message { Type = MsgType.Equip, UnitId = slot.UnitId, Slots = worn });
                    if (Mode == SessionMode.Host) ToPlayers(data);
                    else _net.Send(_hostConn, data);
                }
                else
                {
                    // Someone else's character: keep nudging it towards what its owner reported.
                    List<string> wanted;
                    if (_wantedEquip.TryGetValue(slot.UnitId, out wanted)) _game.ApplyEquipment(slot.UnitId, wanted);
                }
            }
        }

        // ---------------------------------------------------------------- automatic save handoff (host)

        /// <summary>Host: save soon and send the result to everyone, who load it automatically.</summary>
        bool _newcomerWaiting, _blockLogged;
        float _blockedFor;
        const float NewcomerWaitSeconds = 10f;
        float HandoffRetryStep(float dt) { return Math.Max(dt, 0.01f); }

        public void RequestHandoff(string reason)
        {
            _blockLogged = false;
            if (Mode != SessionMode.Host || !AutoSendSaves || _connToPlayer.Count == 0) return;
            _handoffReason = reason;
            if (_handoff == Handoff.Saving) return;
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
                if (area != _watchArea) RequestHandoff("the party travelled");
                else if (levels != _watchLevels || hours - _watchHours >= RestJumpHours) _digestUrgent = true;
            }
            // Conversations and cutscenes run on the host only, and what they change (who is hostile, who joined,
            // quests) reaches the others through a save once they are over.
            bool storyBusy = _game.StoryBusy;
            if (_watchStoryBusy && !storyBusy) _digestUrgent = true;
            _watchStoryBusy = storyBusy;
            _watchArea = area; _watchLevels = levels; _watchHours = hours;

            _handoffTimer += dt;
            // Never stack saves: wait for players still loading the last one, and leave a gap between two.
            if (_awaitingReady.Count > 0 && _now - _awaitingSince > AwaitReadySeconds) _awaitingReady.Clear();
            bool clear = _awaitingReady.Count == 0 && _now - _lastHandoffAt >= MinHandoffGapSeconds;
            if (_handoff == Handoff.Settling && _handoffTimer >= HandoffSettleSeconds && _saveQueue.Count == 0 && !clear)
                SaveNotice = "A save for the others is due (" + _handoffReason + "); waiting for them to finish loading the last one.";
            if (_handoff == Handoff.Settling && _handoffTimer >= HandoffSettleSeconds && _saveQueue.Count == 0 && clear)
            {
                if (_connToPlayer.Count == 0) { _handoff = Handoff.Idle; return; }
                if (_game.BeginSave())
                {
                    _game.Log("Saving for the others: " + _handoffReason);
                    _handoff = Handoff.Saving;
                    _handoffTimer = 0;
                    _blockedFor = 0; _newcomerWaiting = false;
                    SaveNotice = "Saving for the others (" + _handoffReason + ")...";
                }
                else if (_newcomerWaiting && (_blockedFor += HandoffRetryStep(dt)) >= NewcomerWaitSeconds)
                {
                    // Someone is sitting at the menu while the host is in a fight or a conversation, where the game
                    // refuses to save. Send the newest save there is instead of making them wait it out: it gets
                    // them into the area, live corrections do the rest, and if the story has moved on since that
                    // save their state check will ask for a fresh one once saving is possible. Once per newcomer.
                    _newcomerWaiting = false; _blockedFor = 0;
                    _handoff = Handoff.Idle;
                    _game.Log("Cannot save now (" + _handoffReason + "); sending the newest existing save so the newcomer need not wait");
                    SendLatestSave();
                    _digestUrgent = true;
                }
                else
                {
                    if (!_blockLogged) { _blockLogged = true; _game.Log("A save for the others is due (" + _handoffReason + ") but the game will not save now (combat, conversation or cutscene); waiting"); }
                    // Not a quiet moment (combat, dialogue, cutscene, loading). Keep waiting for as long as it takes:
                    // a save taken now may not load to the same state on the other machines.
                    SaveNotice = "Waiting for a quiet moment to save for the others (" + _handoffReason + "): not in combat or dialogue.";
                }
            }
            else if (_handoff == Handoff.Saving)
            {
                if (!_game.SaveInProgress)
                {
                    _handoff = Handoff.Idle;
                    SendLatestSave();
                }
                else if (_handoffTimer > HandoffSaveTimeout)
                {
                    _handoff = Handoff.Idle;
                    SaveNotice = "The automatic save did not finish. Save and press the send button.";
                }
            }
        }

        /// <summary>Host only: send to every connection that has completed the join handshake.</summary>
        void ToPlayers(byte[] data, int exceptConn = -1)
        {
            foreach (int conn in _connToPlayer.Keys)
                if (conn != exceptConn) _net.Send(conn, data);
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
        /// <summary>Host: a known player's old connection that has been quiet this long is replaced by their new one.</summary>
        const double StaleCopySeconds = 6;
        const int MaxRemembered = 32;

        /// <summary>Who this player is across reconnects (the Steam id, or "" without Steam). Sent in Hello; set before joining.</summary>
        public string PlayerKey = "";
        /// <summary>The latest news about people leaving, losing the connection and coming back. Shown in the mod window.</summary>
        public string LeaveNotice { get; private set; }
        /// <summary>Client: automatic reconnecting is under way.</summary>
        public bool Rejoining { get; private set; }
        public int RejoinAttempts { get; private set; }
        /// <summary>Client: a readable name for the host last joined ("127.0.0.1:7777", "Steam lobby ..."), or "".</summary>
        public string RejoinTarget { get; private set; }
        /// <summary>Offline, and the last host joined can be tried again.</summary>
        public bool CanRejoin { get { return Mode == SessionMode.Offline && _rejoinFactory != null; } }

        Func<ITransport> _rejoinFactory;
        double _nextRejoinAt, _rejoinUntil, _attemptStartedAt, _lastHeardHost;
        double _backInGameAt;   // when this copy last came out of a loading screen (host or client)
        bool _hostLoading, _quietShown;
        bool? _sentAliveInGame;
        float _aliveTimer;
        string _byeReason = "";
        readonly Dictionary<int, double> _heardFrom = new Dictionary<int, double>();            // host: connection -> last message
        readonly Dictionary<int, bool> _connLoading = new Dictionary<int, bool>();              // host: connection -> said it is loading
        readonly Dictionary<int, string> _playerKeys = new Dictionary<int, string>();           // host: player id -> identity
        readonly Dictionary<string, List<string>> _departed = new Dictionary<string, List<string>>(); // host: identity -> characters they had

        /// <summary>Leave on purpose: the others are told (goodbye), and no automatic rejoin follows.</summary>
        public void Leave(string reason)
        {
            SessionMode was = Mode;
            CancelRejoin();
            _byeReason = reason ?? "";
            Stop();
            if (was == SessionMode.Host) LeaveNotice = "You stopped hosting; the others were told.";
            else if (was == SessionMode.Client) LeaveNotice = "You left the session." + (CanRejoin ? " Press Rejoin to go back." : "");
        }

        /// <summary>Client, offline: try the last host again now, and keep trying for a while.</summary>
        public void Rejoin()
        {
            if (!CanRejoin) return;
            Rejoining = true;
            RejoinAttempts = 0;
            _rejoinUntil = _now + RejoinForSeconds;
            _nextRejoinAt = _now;
            LeaveNotice = "Rejoining " + RejoinTarget + "...";
            RejoinTick();
        }

        /// <summary>Client: give up the automatic reconnecting (and an attempt still under way).</summary>
        public void StopRejoining()
        {
            if (!Rejoining) return;
            CancelRejoin();
            if (Mode == SessionMode.Client && !_welcomed) Stop();
            LeaveNotice = "Stopped trying to reconnect. Press Rejoin to try again.";
        }

        void CancelRejoin() { Rejoining = false; }

        void SayBye()
        {
            try
            {
                byte[] data = Protocol.Encode(new Message { Type = MsgType.Bye, Text = _byeReason ?? "" });
                if (Mode == SessionMode.Host && _connToPlayer.Count > 0) ToPlayers(data);
                else if (Mode == SessionMode.Client && _welcomed && _hostConn >= 0) _net.Send(_hostConn, data);
                else return;
                _net.Poll();   // a Steam transport hands its queue to Steam here, before its own goodbye
                var tcp = _net as Transport;
                if (tcp != null) tcp.Flush(300);
            }
            catch (Exception ex) { _game.Log("Co-op: could not say goodbye: " + ex.Message); }
        }

        /// <summary>Client: the host is gone. Play on alone at once; after a lost (not closed) connection, try to get back.</summary>
        void LoseHost(bool clean, string why)
        {
            if (Mode != SessionMode.Client) return;
            bool retry = !clean && _rejoinFactory != null;
            if (clean) CancelRejoin();   // a host that says goodbye is not chased; Rejoin stays offered
            _byeReason = clean ? "" : "lost the connection";
            Stop();   // no more corrections; every order runs here again; the goodbye tells a host that is still there
            LeaveNotice = (clean
                    ? "The host left the session" + (string.IsNullOrEmpty(why) ? "" : " (" + why + ")")
                    : "Lost connection to the host — " + (retry ? "trying to reconnect" : "cannot reconnect automatically") + " (" + why + ")")
                + ". Your characters are under your control again; you can keep playing or save."
                + (clean && _rejoinFactory != null ? " Press Rejoin when the host is back." : "");
            Status = clean ? "The host left the session" : "Lost connection to the host";
            _game.Log("Co-op: " + LeaveNotice);
            LastProblem = LeaveNotice;
            if (!retry) return;
            Rejoining = true;
            RejoinAttempts = 0;
            _rejoinUntil = _now + RejoinForSeconds;
            _nextRejoinAt = _now + RejoinFirstSeconds;
        }

        /// <summary>Host: a player is gone. Their characters come back to the host at once and are remembered for their return.</summary>
        void DropPlayer(int conn, string how)
        {
            PlayerInfo gone;
            if (!_connToPlayer.TryGetValue(conn, out gone)) return;
            _connToPlayer.Remove(conn);
            _heardFrom.Remove(conn);
            _connLoading.Remove(conn);
            _peers.Remove(conn);
            Players.RemoveAll(p => p.Id == gone.Id);
            List<string> units = _owners.Where(kv => kv.Value == gone.Id).Select(kv => kv.Key).ToList();
            foreach (string key in units)
            {
                _owners[key] = HostId;   // their characters return to the host
                _sentEquip.Remove(key); _wantedEquip.Remove(key);
            }
            string identity;
            if (_playerKeys.TryGetValue(gone.Id, out identity))
            {
                _playerKeys.Remove(gone.Id);
                if (_departed.ContainsKey(identity) || _departed.Count < MaxRemembered) _departed[identity] = units;
            }
            _awaitingReady.Remove(gone.Id);   // do not hold the next save for someone who is not there
            _lastResync.Remove(gone.Id);
            _lobbyDirty = true;
            LeaveNotice = gone.Name + " left the session (" + how + "). "
                + (units.Count > 0 ? UnitNames(units) + (units.Count == 1 ? " is" : " are") + " under your control again; if " + gone.Name + " rejoins, they get " + (units.Count == 1 ? "it" : "them") + " back." : "They had no characters.");
            _game.Log(gone.Name + " left - " + LeaveNotice);
        }

        /// <summary>Host: the same player on a new connection while the old one has gone quiet: the old one is dropped first.</summary>
        void DropStaleCopyOf(string identity, int newConn)
        {
            foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer.ToList())
            {
                string other;
                if (kv.Key == newConn || !_playerKeys.TryGetValue(kv.Value.Id, out other) || other != identity) continue;
                double heard;
                if (_heardFrom.TryGetValue(kv.Key, out heard) && _now - heard < StaleCopySeconds) continue;   // alive: another copy with the same name
                DropPlayer(kv.Key, "came back on a new connection");
                _net.Disconnect(kv.Key);
            }
        }

        /// <summary>Host: a player who left earlier is back: the characters they had, and the host has not handed elsewhere, are theirs again.</summary>
        void GiveBackCharacters(PlayerInfo player, string identity)
        {
            List<string> units;
            if (!_departed.TryGetValue(identity, out units)) return;
            _departed.Remove(identity);
            List<string> back = units.Where(u => OwnerOf(u) == HostId).ToList();
            foreach (string u in back) { _owners[u] = player.Id; _sentEquip.Remove(u); }
            if (back.Count == 0) return;
            _lobbyDirty = true;
            LeaveNotice = player.Name + " is back: " + UnitNames(back) + (back.Count == 1 ? " is" : " are") + " theirs again.";
            _game.Log("Co-op: " + LeaveNotice);
        }

        static string Identity(string key, string name) { return (key ?? "").Trim() + "|" + Clean(name); }

        string UnitNames(IEnumerable<string> units)
        {
            return string.Join(", ", units.Select(u => { PartySlot s = Party.FirstOrDefault(x => x.UnitId == u); return s != null && s.Name != "" ? s.Name : u; }).ToArray());
        }

        /// <summary>Every frame while connected: keep-alives, and noticing silence.</summary>
        void LeaveTick(float dt)
        {
            _aliveTimer += dt;
            bool inGame = _game.InGame;
            if (Mode == SessionMode.Host)
            {
                if (inGame && _sentAliveInGame == false) _backInGameAt = _now;   // just out of a loading screen: count silence from here
                if (_connToPlayer.Count > 0 && (_aliveTimer >= AliveSeconds || _sentAliveInGame != inGame)) SendAlive(inGame);
                foreach (KeyValuePair<int, PlayerInfo> kv in _connToPlayer.ToList())
                {
                    double heard;
                    if (!_heardFrom.TryGetValue(kv.Key, out heard)) { _heardFrom[kv.Key] = _now; continue; }
                    bool loading;
                    _connLoading.TryGetValue(kv.Key, out loading);
                    // While the host itself is loading, the others usually are too (an area change, a save handed out).
                    double limit = loading || !inGame || _awaitingReady.Contains(kv.Value.Id) ? PlayerLostLoadingSeconds : PlayerLostSeconds;
                    if (_now - Math.Max(heard, _backInGameAt) <= limit) continue;
                    DropPlayer(kv.Key, "no word from them for " + (int)(_now - heard) + " s");
                    _net.Disconnect(kv.Key);
                }
                return;
            }
            if (Mode != SessionMode.Client) return;
            if (!_welcomed)
            {
                if (Rejoining && _now - _attemptStartedAt > RejoinAttemptSeconds)
                {
                    Stop();
                    Status = "Reconnect attempt " + RejoinAttempts + " got no answer";
                    _game.Log("Co-op: " + Status);
                }
                return;
            }
            if (inGame && _sentAliveInGame == false) _backInGameAt = _now;   // this copy just finished loading: count from here
            if (_aliveTimer >= AliveSeconds || _sentAliveInGame != inGame) SendAlive(inGame);
            double silent = _now - Math.Max(_lastHeardHost, _backInGameAt);
            double lost = _hostLoading || !inGame ? HostLostLoadingSeconds : HostLostSeconds;
            if (silent > lost) { LoseHost(false, "no word from the host for " + (int)silent + " s"); return; }
            if (silent > HostQuietSeconds)
            {
                _quietShown = true;
                LeaveNotice = "No word from the host for " + (int)silent + " s" + (_hostLoading ? " (it said it is loading)" : "") + "; waiting up to " + (int)lost + " s before playing on alone.";
            }
            else if (_quietShown) { _quietShown = false; LeaveNotice = ""; }
        }

        void SendAlive(bool inGame)
        {
            _aliveTimer = 0;
            _sentAliveInGame = inGame;
            // Each keep-alive also carries this copy's clock and echoes the other side's (AliveStamp), for the round trip.
            if (Mode == SessionMode.Host)
                foreach (int conn in _connToPlayer.Keys.ToList())
                    _net.Send(conn, Protocol.Encode(new Message { Type = MsgType.Game, Text = AliveTopic, Values = AliveStamp(inGame, PeerOf(conn)) }));
            else _net.Send(_hostConn, Protocol.Encode(new Message { Type = MsgType.Game, Text = AliveTopic, Values = AliveStamp(inGame, _hostPeer) }));
        }

        /// <summary>Offline, after losing the host: the next reconnect attempt when it is due, until the time runs out.</summary>
        void RejoinTick()
        {
            if (!Rejoining || _rejoinFactory == null) return;
            if (_now >= _rejoinUntil)
            {
                Rejoining = false;
                LeaveNotice = "Could not reach the host again (" + RejoinAttempts + " attempt" + (RejoinAttempts == 1 ? "" : "s") + "). You are playing on your own; press Rejoin to try again.";
                _game.Log("Co-op: " + LeaveNotice);
                return;
            }
            if (_now < _nextRejoinAt) return;
            _nextRejoinAt = _now + RejoinEverySeconds;
            RejoinAttempts++;
            _game.Log("Co-op: reconnecting to " + RejoinTarget + " (attempt " + RejoinAttempts + ")");
            ITransport attempt = _rejoinFactory();
            BeginJoin(attempt, _localName, "Reconnecting to the host (attempt " + RejoinAttempts + ")...");
            LeaveNotice = "Lost connection to the host — trying to reconnect (attempt " + RejoinAttempts + "). Meanwhile your characters are yours to control.";
        }

        static string Clean(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) name = "Player";
            if (name.Length > 24) name = name.Substring(0, 24);
            return name;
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
        const int MaxUnsettledChecks = 3;          // a value that never settles is judged anyway every fourth check
        const double MaxSettleSeconds = 6, MaxAgeSent = 30;

        class Peer { public readonly RttMeter Rtt = new RttMeter(); public double TheirT = double.NaN, GotAt; }
        readonly Dictionary<int, Peer> _peers = new Dictionary<int, Peer>();   // host: connection -> its clock
        Peer _hostPeer = new Peer();                                            // client: the host's
        readonly GameClockEstimator _clock = new GameClockEstimator();
        double _lastSnapshotHostTime = double.MinValue;
        Dictionary<string, string> _lastSample;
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
            _lastSample = null; _keyChangedAt.Clear(); _unsettledStreak.Clear();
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
            if (!double.IsNaN(peer.TheirT)) { v["et"] = Num(peer.TheirT); v["eh"] = Num(_now - peer.GotAt); peer.TheirT = double.NaN; }   // each echoed once
            return v;
        }

        void NoteAlive(Peer peer, Dictionary<string, string> v)
        {
            double t, et, eh;
            if (TryNum(v, "t", out t)) { peer.TheirT = t; peer.GotAt = _now; }
            if (TryNum(v, "et", out et) && TryNum(v, "eh", out eh)) peer.Rtt.Add(_now - et - eh);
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
            if (_lastSample != null)
            {
                foreach (var kv in d)
                {
                    string old;
                    if (!_lastSample.TryGetValue(kv.Key, out old) || old != kv.Value) _keyChangedAt[kv.Key] = _now;
                }
                foreach (string key in _lastSample.Keys) if (!d.ContainsKey(key)) _keyChangedAt[key] = _now;
                if (_keyChangedAt.Count > 2000)
                    foreach (string old in _keyChangedAt.Where(kv => _now - kv.Value > 120).Select(kv => kv.Key).ToList()) _keyChangedAt.Remove(old);
            }
            _lastSample = new Dictionary<string, string>(d);
            return d;
        }

        /// <summary>Once a second while connected: read the state summary, to know when each value last changed.</summary>
        void SampleTick()
        {
            if (!SettleChecks || !_game.InGame || _game.StoryBusy) return;
            if (Mode == SessionMode.Host ? _connToPlayer.Count > 0 : Mode == SessionMode.Client && _welcomed && !AreaMismatch) SampleDigest();
        }

        /// <summary>Host: keys (not story, not report-only) that changed within MaxAgeSent, with how long ago.</summary>
        Dictionary<string, float> RecentAges()
        {
            var ages = new Dictionary<string, float>();
            if (!SettleChecks) return ages;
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
            if (!SettleChecks) return set;
            double window = SettleWindow;
            foreach (string key in host.Keys.Concat(mine.Keys).Distinct().ToList())
            {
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
            return text;
        }
    }
}

namespace KingmakerCoop
{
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
    /// are within MaxSeconds (further apart is left to the state check's repair or the host's save); starts at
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
            try { return File.Exists(ledger) ? File.ReadAllLines(ledger).Select(l => l.Trim()).Where(l => l.Length > 0).ToList() : new List<string>(); }
            catch (Exception) { return new List<string>(); }
        }

        /// <summary>Note a save file as made by this mod; entries whose file is gone are dropped from the list.</summary>
        public static void NoteMade(string ledger, string savePath)
        {
            List<string> lines = ReadMade(ledger).Where(File.Exists).ToList();
            string full = Full(savePath);
            if (full != null && !lines.Contains(full, StringComparer.OrdinalIgnoreCase)) lines.Add(full);
            File.WriteAllLines(ledger, lines.ToArray());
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
}

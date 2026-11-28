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
            var tcp = new Transport();
            tcp.Connect(host, port);
            Join(tcp, name, "Connecting to " + host + ":" + port + "...");
        }

        /// <summary>Join over any transport that is already connecting (TCP or a Steam lobby).</summary>
        public void Join(ITransport connecting, string name, string status)
        {
            Stop();
            _localName = Clean(name);
            _net = Wrapped(connecting);
            _game.KeepRunningInBackground(true);
            Mode = SessionMode.Client;
            LocalId = -1;
            Status = status;
            LastProblem = "";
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
            if (_net != null) { _net.Dispose(); _game.KeepRunningInBackground(false); }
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
            if (Mode == SessionMode.Offline || _net == null) return;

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
                    if (!AreaMismatch) CompareDigest(held.Values, held.Urgent);
                }

                _digestTimer += BelongingsInterval;
                if (_digestTimer >= DigestInterval || _digestUrgent)
                {
                    _digestTimer = 0;
                    try
                    {
                        if (Mode == SessionMode.Host && _connToPlayer.Count > 0 && _game.InGame && !_game.StoryBusy)
                        {
                            ToPlayers(Protocol.Encode(new Message { Type = MsgType.Digest, Values = _game.GetDigest(), Urgent = _digestUrgent }));
                            _digestUrgent = false;
                        }
                    }
                    catch (Exception ex) { _game.Log("Digest failed: " + ex); }
                }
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
                        ToPlayers(Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = _game.AreaId, Units = _game.Snapshot() }));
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
                        _net.Send(_hostConn, Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = _localName, GameVersion = _game.GameVersion, Mods = _game.OtherMods, Area = _game.InGame ? _game.AreaId : "", ModVersion = _game.ModVersion ?? "", Dlcs = _game.Dlcs ?? new List<string>(), HasFingerprint = true }));
                    }
                    break;

                case NetEventKind.Disconnected:
                    if (Mode == SessionMode.Client)
                    {
                        bool wasWelcomed = _welcomed;
                        Stop();
                        Status = "Disconnected from host";
                        NoteProblem(wasWelcomed ? "The connection to the host was lost." : "The host closed the connection before you were let in (it may be running another mod version, or hosting stopped).");
                    }
                    else
                    {
                        PlayerInfo gone;
                        if (_connToPlayer.TryGetValue(e.ConnId, out gone))
                        {
                            _connToPlayer.Remove(e.ConnId);
                            Players.RemoveAll(p => p.Id == gone.Id);
                            foreach (var key in _owners.Where(kv => kv.Value == gone.Id).Select(kv => kv.Key).ToList())
                                _owners[key] = HostId;   // their characters return to the host
                            _lobbyDirty = true;
                            _game.Log(gone.Name + " left");
                        }
                    }
                    break;

                case NetEventKind.Data:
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
                player = new PlayerInfo { Id = _nextPlayerId++, Name = Clean(m.Text) };
                // Two players with the same name make the party list unreadable ("este=Player, Linzi=Player").
                for (int n = 2; Players.Any(p => p.Name == player.Name); n++) player.Name = Clean(m.Text) + " " + n;
                _connToPlayer[conn] = player;
                Players.Add(player);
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

                case MsgType.Game:
                    if (m.Text == RepairAskTopic) { AnswerRepair(conn, player, m.Values); break; }
                    if (m.Text == RepairDataTopic) break;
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
                    Status = "Joined";
                    _game.Log("Joined as player " + LocalId + (string.IsNullOrEmpty(m.Text) ? "" : " - " + m.Text));
                    break;

                case MsgType.Reject:
                    _game.Log("Co-op: the host refused this player: " + m.Text);
                    Stop();
                    Status = "Host refused: " + m.Text;
                    NoteProblem("The host refused: " + m.Text);
                    Warnings.Add(Status);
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
                    if (_pauseEchoes > 0 && _now - _pauseSentAt > PauseEchoSeconds) _pauseEchoes = 0;   // a host that does not echo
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
                    _latestSnapshot = m;   // applied once per frame, newest only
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
                    else if (_heldDigest == null) CompareDigest(m.Values, m.Urgent);
                    else _heldDigest = m;
                    break;

                case MsgType.Flags:
                    _hostFlags = m.Values;   // applied on the next tick, and again after every load
                    break;

                case MsgType.Game:
                    if (m.Text == RepairDataTopic) { if (_welcomed) OnRepairData(m.Values); break; }
                    if (m.Text == RepairAskTopic) break;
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
        void CompareDigest(Dictionary<string, string> host, bool urgent)
        {
            Dictionary<string, string> mine = _game.GetDigest();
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
            if (storyDiffers && AutoLoadSaves && (urgent || _storyDiffStreak >= 2) && _now - _arrivedAt >= ClientSettleSeconds && _incomingSave == null && _now >= _resyncAnswerDue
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
                    if (IsReportOnly(kv.Key)) { }   // some notes are worked out on clients only (units only one copy has): nothing to compare
                    else differences.Add(kv.Key + ": host=(none) here=" + kv.Value);
                }
            NoteReportOnly(notes);

            string report = differences.Count == 0
                ? "State check: in step with the host (" + checkedValues + " values)"
                : "State check: " + differences.Count + " of " + checkedValues + " values differ - " + string.Join("; ", differences.Take(25).ToArray()) + (differences.Count > 25 ? "; ..." : "");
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
            _repairAskDue = _now + RepairAnswerSeconds;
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
            foreach (string guid in itemGuids) { _lootGrace[guid] = _now + LootGraceSeconds; _tradeItems.Add(guid); }
            _goldGraceUntil = _now + LootGraceSeconds;
            _prevLocal = null;
            // The grace above only keeps a surplus. After a purchase the client has LESS gold than the host's last
            // figure (sent before the host made the same deal), and ApplyInventory always fills a shortfall: the
            // gold went back up, and the grace then kept that surplus when the host's new figure came. Seen in the
            // game as "gold: host=597 here=622" four seconds after a purchase. So hold gold and the traded items
            // until the host's figures match this copy's again; the time limit lets a refused deal settle to the host.
            _tradeHoldUntil = _now + TradeHoldSeconds;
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
                    if (kv.Value > before) { picked.Items[kv.Key] = kv.Value - before; _lootGrace[kv.Key] = _now + LootGraceSeconds; }
                }
                if (local.Gold > _prevLocal.Gold) { picked.Gold = local.Gold - _prevLocal.Gold; _goldGraceUntil = _now + LootGraceSeconds; }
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
                _game.Log(shown ? "Host's inventory shows the deal made here" : "Host's inventory still does not show the deal made here after " + TradeHoldSeconds + " s; taking the host's figures");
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

        static string Clean(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) name = "Player";
            if (name.Length > 24) name = name.Substring(0, 24);
            return name;
        }
    }
}

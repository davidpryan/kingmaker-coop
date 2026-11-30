using System;
using System.Text;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace KingmakerCoop.Net
{
    /// <summary>
    /// The handful of lobby and peer-to-peer calls the mod needs from Steam. The real implementation is
    /// SteamBackend; tests use a fake, so everything in P2PTransport can be checked without Steam.
    /// Nothing here relies on Steam callbacks arriving: membership, session requests and call results
    /// are all polled, because callbacks registered from a mod are not always delivered.
    /// </summary>
    public interface IP2PBackend
    {
        ulong MyId { get; }
        void Pump();
        /// <summary>Starts creating a friends-only lobby. Poll LobbyResult afterwards.</summary>
        void CreateLobby(int maxMembers);
        void JoinLobby(ulong lobby);
        /// <summary>0 = still waiting, 1 = failed, otherwise the lobby id that was created or entered.</summary>
        ulong LobbyResult { get; }
        void LeaveLobby(ulong lobby);
        ulong LobbyOwner(ulong lobby);
        List<ulong> LobbyMembers(ulong lobby);
        void SetLobbyData(ulong lobby, string key, string value);
        string GetLobbyData(ulong lobby, string key);
        /// <summary>Reliable send. False means "not now" (buffer full, message too large): keep it and retry.</summary>
        bool Send(ulong to, byte[] data);
        bool TryRead(out ulong from, out byte[] data);
        void Accept(ulong user);
        void Close(ulong user);
        /// <summary>Lets friends use "Join Game" on the host in their friends list.</summary>
        void SetJoinable(ulong lobby);
        void OpenInviteDialog(ulong lobby);
        List<KeyValuePair<ulong, string>> OnlineFriends();
        bool Invite(ulong lobby, ulong friend);
    }

    /// <summary>
    /// Optional, next to IP2PBackend: how much Steam still holds for a peer, so bulk data is handed over only as fast
    /// as Steam sends it (what Steam already holds is ahead of any priority message given to it later).
    /// </summary>
    public interface IP2PQueueInfo
    {
        /// <summary>Bytes Steam has queued for sending to this user; -1 when unknown.</summary>
        int BytesQueuedForSend(ulong to);
    }

    /// <summary>
    /// Transport over a Steam lobby: the host opens a friends-only lobby, friends join it, and messages
    /// travel through Steam's relay, so nobody types addresses or forwards ports.
    /// Created, polled and disposed on the game thread.
    /// </summary>
    public class P2PTransport : ITransport, ISendLanes, IPriorityBacklog
    {
        public const int MaxPlayers = 8;
        /// <summary>Largest piece handed to Steam in one send; bigger messages are split and rejoined.</summary>
        public const int PieceBytes = 200 * 1024;
        /// <summary>Piece size of bulk messages (ISendLanes). They use their own kinds, so priority pieces can come between.</summary>
        public const int BulkPieceBytes = 32 * 1024;
        /// <summary>Bulk is handed to Steam only while Steam holds less than this for the peer (when the backend says).</summary>
        public int BulkInSteamBytes = 64 * 1024;
        /// <summary>Most bulk bytes handed to Steam in one Poll (the only limit when the backend cannot tell its queue).</summary>
        public int BulkBytesPerPoll = 64 * 1024;
        const double BulkStallSeconds = 0.5;
        /// <summary>
        /// #258: priority bytes waiting for one peer (packets Steam refused for now). Above this, queued snapshots are
        /// thrown away (each is replaced by the next anyway); still above OutboxCloseBytes after that, the peer is
        /// dropped, because that queue would otherwise grow without end. A Note line says which happened.
        /// </summary>
        public long OutboxTrimBytes = 4L * 1024 * 1024, OutboxCloseBytes = 32L * 1024 * 1024;
        /// <summary>#258: snapshots thrown out of a too-long outbox (since this transport began).</summary>
        public int SnapshotsDropped { get; private set; }
        double _trimSaidAt = -1000;
        const byte KConnect = 0, KAccept = 1, KData = 2, KPart = 3, KLast = 4, KBye = 5, KPing = 6, KBulkPart = 7, KBulkLast = 8;
        const double HousekeepingSeconds = 2, PingSeconds = 1, ConnectTimeoutSeconds = 30;
        /// <summary>Long, because a player sitting in a loading screen sends nothing for a while.</summary>
        // Longer than the longest loading screen seen (150 s for a window in the background on a Mac): a game that
        // is loading sends nothing. A player who really leaves is noticed at once through the lobby's member list.
        public double SilentPeerSeconds = 300;

        class Peer
        {
            public ulong Id;
            public int Conn;
            public uint Run;                 // the joiner's number for this run of their game
            public double LastHeard;
            public readonly Queue<byte[]> Outbox = new Queue<byte[]>();       // priority: framed packets
            public readonly Queue<byte[]> BulkOutbox = new Queue<byte[]>();   // bulk: framed pieces, sent when the priority one is empty
            public long BulkBytes;                                            // payload bytes in BulkOutbox
            public long OutboxBytes;                                          // packet bytes in Outbox (#258)
            public double BulkSentAt;                                         // when a bulk piece last went to Steam
            public MemoryStream Partial, BulkPartial;
        }

        readonly IP2PBackend _steam;
        readonly bool _isHost;
        readonly string _modTag;
        readonly ConcurrentQueue<NetEvent> _events = new ConcurrentQueue<NetEvent>();
        readonly Dictionary<ulong, Peer> _peers = new Dictionary<ulong, Peer>();
        readonly Dictionary<int, Peer> _byConn = new Dictionary<int, Peer>();
        readonly Stopwatch _clock = Stopwatch.StartNew();
        readonly uint _myRun;

        ulong _lobby, _host;
        bool _waitingForLobby = true, _connected, _disposed, _gaveUp;
        double _nextHousekeeping, _nextPing, _startedAt;
        int _nextConn;

        public bool IsHost { get { return _isHost; } }
        public bool LobbyReady { get { return _lobby != 0; } }
        public ulong LobbyId { get { return _lobby; } }
        /// <summary>Client: the Steam id of the lobby's owner once known (0 before), so a rejoin can find that host's new lobby.</summary>
        public ulong HostSteamId { get { return _host; } }
        public int ConnectionCount { get { return _byConn.Count; } }
        /// <summary>For tests: seconds on this transport's clock.</summary>
        double Now { get { return _clock.Elapsed.TotalSeconds; } }

        // Issue #121: the lobby carries the host's mod version and whether other versions are let in, so a joiner
        // with another version is told before it contacts the host. Plain strings: this file stays free of game types.
        readonly string _modVersion;
        bool _allowOtherVersions;
        public const string LobbyVersionKey = "modversion", LobbyOtherVersionsKey = "othermods", LobbyProtocolKey = "protocol";

        /// <summary>
        /// Host: other versions of the mod are let in (the host's tick box, which can change while hosting). Written
        /// to the lobby now when it exists and the value changed, otherwise when the lobby is created.
        /// </summary>
        public void SetAllowOtherVersions(bool allow)
        {
            if (_allowOtherVersions == allow) return;
            _allowOtherVersions = allow;
            if (_isHost && _lobby != 0 && !_disposed) _steam.SetLobbyData(_lobby, LobbyOtherVersionsKey, allow ? "1" : "0");
        }

        /// <summary>
        /// Joiner: why this lobby should not be joined, or null. Read from the lobby's data before anything is sent
        /// to the host. Empty data (a host too old to write it, or data Steam has not delivered) refuses nobody:
        /// the host's own check at Hello still applies.
        /// </summary>
        public static string LobbyRefusal(string myVersion, int myProtocol, string lobbyVersion, string lobbyProtocol, string lobbyOtherVersions)
        {
            string mine = (myVersion ?? "").Trim(), host = (lobbyVersion ?? "").Trim(), proto = (lobbyProtocol ?? "").Trim();
            int p;
            if (proto != "" && int.TryParse(proto, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out p) && p != myProtocol)
                return Protocol.ProtocolRefusalText(host, p, mine, myProtocol);
            if (host == "" || mine == "" || host == mine || lobbyOtherVersions == "1") return null;
            return Protocol.ModVersionRefusalText(host, mine);
        }

        P2PTransport(IP2PBackend steam, bool isHost, string modTag, string modVersion = "", bool allowOtherVersions = false)
        {
            _steam = steam;
            _isHost = isHost;
            _modTag = modTag;
            _modVersion = (modVersion ?? "").Trim();
            _allowOtherVersions = allowOtherVersions;
            _myRun = (uint)new Random(Guid.NewGuid().GetHashCode()).Next(1, int.MaxValue);
            _startedAt = Now;
        }

        public static P2PTransport Host(IP2PBackend steam, string modTag, string modVersion = "", bool allowOtherVersions = false)
        {
            var t = new P2PTransport(steam, true, modTag, modVersion, allowOtherVersions);
            steam.CreateLobby(MaxPlayers);
            return t;
        }

        public static P2PTransport Join(IP2PBackend steam, ulong lobby, string modTag, string modVersion = "")
        {
            var t = new P2PTransport(steam, false, modTag, modVersion);
            steam.JoinLobby(lobby);
            return t;
        }

        public bool TryDequeue(out NetEvent e) { return _events.TryDequeue(out e); }

        // ---------------------------------------------------------------- short join codes
        // A Steam lobby id is 0x0186_0000_xxxx_xxxx: fixed upper bits (public universe, chat account, lobby flags)
        // and a 32-bit counter. The counter alone, in an unambiguous base-32 alphabet, is a 7-letter code such as
        // "K7Q-2M9X", easier to read out than an 18-digit number. Ids of another shape keep the number.
        const ulong LobbyHighBits = 0x0186000000000000UL;
        const string CodeAlphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";   // Crockford: no I, L, O, U

        public static string LobbyCode(ulong lobby)
        {
            if ((lobby & 0xFFFFFFFF00000000UL) != LobbyHighBits) return lobby.ToString(System.Globalization.CultureInfo.InvariantCulture);
            uint low = (uint)lobby;
            var chars = new char[7];
            for (int i = 6; i >= 0; i--) { chars[i] = CodeAlphabet[(int)(low % 32)]; low /= 32; }
            string code = new string(chars);
            return code.Substring(0, 3) + "-" + code.Substring(3);
        }

        /// <summary>Reads a join code ("K7Q-2M9X", any case, spaces or dashes) or a full lobby number. 0 if neither.</summary>
        public static ulong ParseLobbyCode(string text)
        {
            if (text == null) return 0;
            string t = text.Trim();
            ulong number;
            if (t.Length > 9 && ulong.TryParse(t, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out number)) return number;
            var clean = new StringBuilder();
            foreach (char ch in t.ToUpperInvariant())
            {
                if (ch == '-' || ch == ' ') continue;
                char c = ch == 'O' ? '0' : ch == 'I' || ch == 'L' ? '1' : ch;
                if (CodeAlphabet.IndexOf(c) < 0) return 0;
                clean.Append(c);
            }
            if (clean.Length != 7) return 0;
            ulong low = 0;
            foreach (char c in clean.ToString()) low = low * 32 + (ulong)CodeAlphabet.IndexOf(c);
            if (low > uint.MaxValue || low == 0) return 0;
            return LobbyHighBits | low;
        }

        public void InviteFriends() { if (_isHost && _lobby != 0) _steam.OpenInviteDialog(_lobby); }
        public List<KeyValuePair<ulong, string>> OnlineFriends() { return _steam.OnlineFriends(); }
        public bool Invite(ulong friend) { return _isHost && _lobby != 0 && _steam.Invite(_lobby, friend); }

        // ---------------------------------------------------------------- per frame

        public void Poll()
        {
            if (_disposed) return;
            _steam.Pump();
            double now = Now;

            if (_waitingForLobby) { CheckLobby(now); if (_waitingForLobby || _disposed) return; }
            if (!_isHost && _host == 0) return;   // a joiner refused at the lobby (issue #121): nothing is read, accepted or sent

            ulong from;
            byte[] packet;
            while (!_disposed && _steam.TryRead(out from, out packet))
                if (packet != null && packet.Length >= 5) Receive(from, packet, now);

            if (now >= _nextHousekeeping) { _nextHousekeeping = now + HousekeepingSeconds; Housekeeping(now); }

            if (now >= _nextPing)
            {
                _nextPing = now + PingSeconds;
                if (_isHost) foreach (Peer p in _peers.Values) Raw(p.Id, KPing, p.Run, null);
                else if (_connected) Raw(_host, KPing, _myRun, null);
                else Raw(_host, KConnect, _myRun, null);          // keep knocking until the host answers
            }

            if (!_isHost && !_connected && !_gaveUp && now - _startedAt > ConnectTimeoutSeconds)
            {
                _gaveUp = true;
                _events.Enqueue(new NetEvent { Kind = NetEventKind.Error, Text = "Could not connect: the host did not answer through Steam" });
            }

            foreach (Peer p in _peers.Values) SendQueued(p, now);
        }

        /// <summary>Priority packets first; bulk pieces only once none is waiting, and only as fast as Steam takes them.</summary>
        void SendQueued(Peer p, double now)
        {
            while (p.Outbox.Count > 0 && _steam.Send(p.Id, p.Outbox.Peek())) p.OutboxBytes -= p.Outbox.Dequeue().Length;
            if (p.Outbox.Count > 0) return;
            var info = _steam as IP2PQueueInfo;
            int sent = 0;
            while (p.BulkOutbox.Count > 0)
            {
                int queued = info != null ? info.BytesQueuedForSend(p.Id) : -1;
                // Knowing Steam's queue, keep it topped up (with a safety cap per frame); not knowing it, a fixed budget.
                // Should Steam's figure never come down, a piece still goes every half second rather than none.
                if (queued >= BulkInSteamBytes && (sent > 0 || now - p.BulkSentAt < BulkStallSeconds)) break;
                if (sent >= (queued >= 0 ? 4 * BulkBytesPerPoll : BulkBytesPerPoll)) break;
                byte[] piece = p.BulkOutbox.Peek();
                if (!_steam.Send(p.Id, piece)) break;
                p.BulkOutbox.Dequeue();
                p.BulkSentAt = now;
                p.BulkBytes -= piece.Length - 5;
                sent += piece.Length;
            }
        }

        void CheckLobby(double now)
        {
            ulong result = _steam.LobbyResult;
            if (result == 0)
            {
                if (now - _startedAt > ConnectTimeoutSeconds) result = 1;
                else return;
            }
            _waitingForLobby = false;
            if (result == 1)
            {
                _gaveUp = true;
                _events.Enqueue(new NetEvent { Kind = NetEventKind.Error, Text = _isHost ? "Steam could not create a lobby" : "Could not connect: Steam refused the lobby (it may be closed or full)" });
                return;
            }
            _lobby = result;
            if (_isHost)
            {
                _steam.SetLobbyData(_lobby, "mod", _modTag);
                _steam.SetLobbyData(_lobby, LobbyProtocolKey, Protocol.Version.ToString());
                if (_modVersion != "") _steam.SetLobbyData(_lobby, LobbyVersionKey, _modVersion);
                _steam.SetLobbyData(_lobby, LobbyOtherVersionsKey, _allowOtherVersions ? "1" : "0");
                _steam.SetJoinable(_lobby);
                _events.Enqueue(new NetEvent { Kind = NetEventKind.Info, Text = "Hosting through Steam - invite friends below" });
            }
            else
            {
                if (_steam.GetLobbyData(_lobby, "mod") != _modTag)
                {
                    _gaveUp = true;
                    _events.Enqueue(new NetEvent { Kind = NetEventKind.Error, Text = "Could not connect: that Steam lobby is not a game of this mod" });
                    return;
                }
                // Issue #121: another mod version (or protocol) is said here, before anything goes to the host.
                string refusal = LobbyRefusal(_modVersion, Protocol.Version, _steam.GetLobbyData(_lobby, LobbyVersionKey), _steam.GetLobbyData(_lobby, LobbyProtocolKey), _steam.GetLobbyData(_lobby, LobbyOtherVersionsKey));
                if (refusal != null)
                {
                    _gaveUp = true;
                    _events.Enqueue(new NetEvent { Kind = NetEventKind.Error, Text = "Not joined: " + refusal });
                    return;
                }
                _host = _steam.LobbyOwner(_lobby);
                _steam.Accept(_host);
                _startedAt = now;
                _events.Enqueue(new NetEvent { Kind = NetEventKind.Info, Text = "In the Steam lobby, contacting the host..." });
            }
        }

        void Housekeeping(double now)
        {
            List<ulong> members = _steam.LobbyMembers(_lobby);
            if (_isHost)
            {
                // Accept by polling: only lobby members may talk to the host.
                foreach (ulong m in members) if (m != _steam.MyId) _steam.Accept(m);
                foreach (Peer p in _peers.Values.ToList())
                    if (!members.Contains(p.Id) || now - p.LastHeard > SilentPeerSeconds) Drop(p, true);
            }
            else
            {
                _steam.Accept(_host);
                Peer host;
                if (_peers.TryGetValue(_host, out host) && (!members.Contains(_host) || now - host.LastHeard > SilentPeerSeconds)) Drop(host, true);
            }
        }

        // ---------------------------------------------------------------- packets

        void Receive(ulong from, byte[] packet, double now)
        {
            byte kind = packet[0];
            uint run = BitConverter.ToUInt32(packet, 1);
            Peer peer;
            _peers.TryGetValue(from, out peer);

            if (_isHost)
            {
                if (kind == KConnect)
                {
                    if (peer != null && peer.Run != run) { Drop(peer, true); peer = null; }   // same account, restarted game
                    if (peer == null)
                    {
                        if (_peers.Count >= MaxPlayers || !_steam.LobbyMembers(_lobby).Contains(from)) return;
                        peer = Register(from, run, now);
                    }
                    peer.LastHeard = now;
                    Raw(from, KAccept, run, null);
                    return;
                }
                if (peer == null || peer.Run != run) return;      // stranger, or a leftover from an earlier run
            }
            else
            {
                if (from != _host || run != _myRun) return;
                if (kind == KAccept)
                {
                    if (!_connected) { _connected = true; Register(from, run, now); }
                    return;
                }
                if (peer == null) return;
            }

            peer.LastHeard = now;
            switch (kind)
            {
                case KData:
                    Deliver(peer, packet, 5, packet.Length - 5);
                    break;
                case KPart:
                case KLast:
                    if (peer.Partial == null) peer.Partial = new MemoryStream();
                    peer.Partial.Write(packet, 5, packet.Length - 5);
                    if (peer.Partial.Length > Protocol.MaxMessageBytes) { Drop(peer, true); return; }
                    if (kind == KLast)
                    {
                        byte[] whole = peer.Partial.ToArray();
                        peer.Partial = null;
                        Deliver(peer, whole, 0, whole.Length);
                    }
                    break;
                case KBulkPart:
                case KBulkLast:
                    if (peer.BulkPartial == null) peer.BulkPartial = new MemoryStream();
                    peer.BulkPartial.Write(packet, 5, packet.Length - 5);
                    if (peer.BulkPartial.Length > Protocol.MaxMessageBytes) { Drop(peer, true); return; }
                    if (kind == KBulkLast)
                    {
                        byte[] whole = peer.BulkPartial.ToArray();
                        peer.BulkPartial = null;
                        Deliver(peer, whole, 0, whole.Length);
                    }
                    break;
                case KBye:
                    Drop(peer, true);
                    break;
            }
        }

        void Deliver(Peer peer, byte[] buffer, int offset, int length)
        {
            if (length <= 0 || length > Protocol.MaxMessageBytes) return;
            var body = new byte[length];
            Buffer.BlockCopy(buffer, offset, body, 0, length);
            _events.Enqueue(new NetEvent { Kind = NetEventKind.Data, ConnId = peer.Conn, Data = body });
        }

        Peer Register(ulong id, uint run, double now)
        {
            var p = new Peer { Id = id, Conn = ++_nextConn, Run = run, LastHeard = now };
            _peers[id] = p;
            _byConn[p.Conn] = p;
            _events.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = p.Conn });
            return p;
        }

        void Drop(Peer p, bool notify)
        {
            if (!_peers.Remove(p.Id)) return;
            _byConn.Remove(p.Conn);
            _steam.Close(p.Id);
            if (!_isHost) _connected = false;
            if (notify && !_disposed) _events.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = p.Conn });
        }

        static byte[] Frame(byte kind, uint run, byte[] payload, int offset, int length)
        {
            var packet = new byte[length + 5];
            packet[0] = kind;
            Buffer.BlockCopy(BitConverter.GetBytes(run), 0, packet, 1, 4);
            if (length > 0) Buffer.BlockCopy(payload, offset, packet, 5, length);
            return packet;
        }

        /// <summary>Control packets are small and repeated, so a failed send is simply dropped.</summary>
        void Raw(ulong to, byte kind, uint run, byte[] payload)
        {
            _steam.Send(to, Frame(kind, run, payload, 0, payload == null ? 0 : payload.Length));
        }

        public void Send(int connId, byte[] payload)
        {
            Peer p;
            if (_disposed || !_byConn.TryGetValue(connId, out p)) return;
            if (payload.Length <= PieceBytes) { byte[] packet = Frame(KData, p.Run, payload, 0, payload.Length); p.Outbox.Enqueue(packet); p.OutboxBytes += packet.Length; }
            else
                for (int offset = 0; offset < payload.Length; offset += PieceBytes)
                {
                    int n = Math.Min(PieceBytes, payload.Length - offset);
                    bool last = offset + n >= payload.Length;
                    byte[] packet = Frame(last ? KLast : KPart, p.Run, payload, offset, n);
                    p.Outbox.Enqueue(packet); p.OutboxBytes += packet.Length;
                }
            if (p.OutboxBytes > OutboxTrimBytes) TrimOutbox(p);
        }

        /// <summary>
        /// #258: the peer's priority queue is too long (Steam keeps refusing: a link far slower than what is sent). Queued
        /// snapshots go first, all but the newest (the client applies only the newest anyway). If the rest is still
        /// above OutboxCloseBytes, the peer is dropped (its copy reconnects and gets a save) instead of the host's memory
        /// growing by the excess every second.
        /// </summary>
        void TrimOutbox(Peer p)
        {
            byte[] newestSnapshot = null;
            foreach (byte[] packet in p.Outbox) if (IsSnapshotPacket(packet)) newestSnapshot = packet;
            int dropped = 0;
            if (newestSnapshot != null)
            {
                var kept = new List<byte[]>(p.Outbox.Count);
                foreach (byte[] packet in p.Outbox)
                {
                    if (packet != newestSnapshot && IsSnapshotPacket(packet)) { dropped++; p.OutboxBytes -= packet.Length; }
                    else kept.Add(packet);
                }
                p.Outbox.Clear();
                foreach (byte[] packet in kept) p.Outbox.Enqueue(packet);
                SnapshotsDropped += dropped;
            }
            double now = Now;
            if (p.OutboxBytes > OutboxCloseBytes)
            {
                Note("Co-op: connection " + p.Conn + " has " + (p.OutboxBytes / 1024) + " KB waiting that Steam will not take (limit " + (OutboxCloseBytes / 1024) + " KB); the connection is closed, the player's copy reconnects");
                Disconnect(p.Conn);
                return;
            }
            if (dropped > 0 && now - _trimSaidAt >= 10)
            {
                _trimSaidAt = now;
                Note("Co-op: connection " + p.Conn + " is far behind (" + (p.OutboxBytes / 1024) + " KB waiting that Steam has not taken, limit " + (OutboxTrimBytes / 1024) + " KB); " + dropped + " queued snapshots thrown away (" + SnapshotsDropped + " in all)");
            }
        }

        static bool IsSnapshotPacket(byte[] packet) { return packet.Length > 5 && packet[0] == KData && packet[5] == (byte)MsgType.Snapshot; }

        void Note(string text) { if (!_disposed) _events.Enqueue(new NetEvent { Kind = NetEventKind.Note, Text = text }); }

        /// <summary>
        /// #258: priority bytes waiting for this peer: what Steam refused for now, plus Steam's own queue for the peer
        /// less what bulk may have been handed to it lately (at most BulkInSteamBytes and a piece). -1 for an unknown one.
        /// </summary>
        public long PriorityBytesWaiting(int connId)
        {
            Peer p;
            if (!_byConn.TryGetValue(connId, out p)) return -1;
            var info = _steam as IP2PQueueInfo;
            int queued = info != null ? info.BytesQueuedForSend(p.Id) : -1;
            long inSteam = Math.Max(0, queued);
            if (p.BulkOutbox.Count > 0 || (p.BulkSentAt > 0 && Now - p.BulkSentAt < 5)) inSteam = Math.Max(0, inSteam - BulkInSteamBytes - BulkPieceBytes);
            return p.OutboxBytes + inSteam;
        }

        public void SendBulk(int connId, byte[] payload)
        {
            Peer p;
            if (_disposed || payload == null || payload.Length == 0 || !_byConn.TryGetValue(connId, out p)) return;
            for (int offset = 0; offset < payload.Length; offset += BulkPieceBytes)
            {
                int n = Math.Min(BulkPieceBytes, payload.Length - offset);
                bool last = offset + n >= payload.Length;
                p.BulkOutbox.Enqueue(Frame(last ? KBulkLast : KBulkPart, p.Run, payload, offset, n));
            }
            p.BulkBytes += payload.Length;
        }

        public long BulkBytesWaiting(int connId)
        {
            Peer p;
            if (!_byConn.TryGetValue(connId, out p)) return 0;
            var info = _steam as IP2PQueueInfo;
            int queued = info != null ? info.BytesQueuedForSend(p.Id) : -1;
            return p.BulkBytes + Math.Max(0, queued);
        }

        public void Disconnect(int connId)
        {
            Peer p;
            if (!_byConn.TryGetValue(connId, out p)) return;
            Raw(p.Id, KBye, p.Run, null);
            Drop(p, true);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (Peer p in _peers.Values.ToList()) { Raw(p.Id, KBye, p.Run, null); _steam.Close(p.Id); }
            _peers.Clear();
            _byConn.Clear();
            if (_lobby != 0) _steam.LeaveLobby(_lobby);
        }
    }
}

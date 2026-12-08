using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace KingmakerCoop.Net
{
    /// <summary>Note (#258): a line for the log only (no status change, no error); added last so recorded numbers stay the same.</summary>
    public enum NetEventKind { Connected, Disconnected, Data, Error, Info, Note }

    public class NetEvent
    {
        public NetEventKind Kind;
        public int ConnId;
        public byte[] Data;
        public string Text;
        /// <summary>
        /// An Error that trying again cannot cure until a person acts (issue #228: another mod version read from the
        /// Steam lobby). The session treats it like the host's own refusal: the automatic reconnect ends.
        /// </summary>
        public bool Final;
        /// <summary>
        /// Connected only: who is at the other end as the network itself knows it (issue #49: the Steam account id of a
        /// lobby member), not what the joiner claims in its Hello. Null when the transport cannot tell (TCP).
        /// Not for the log: it names an account.
        /// </summary>
        public string PeerKey;
    }

    /// <summary>How messages get between players. Implemented over TCP (Transport) and over Steam (SteamTransport).</summary>
    public interface ITransport : IDisposable
    {
        int ConnectionCount { get; }
        /// <summary>Called once per frame on the game thread.</summary>
        void Poll();
        bool TryDequeue(out NetEvent e);
        void Send(int connId, byte[] payload);
        void Disconnect(int connId);
    }

    /// <summary>Optional, next to ITransport (audit P2): a transport that holds priority sends until its next Poll can
    /// hand them over now instead (called at the end of the frame).</summary>
    public interface IFlushSends
    {
        void FlushPriority();
    }

    /// <summary>
    /// Optional, next to ITransport: a second, low-priority lane for big payloads (saves, pictures, state dumps).
    /// Messages sent with ITransport.Send (the priority lane) always go out before waiting bulk data, and bulk data
    /// goes out in slices, so an order or a pause waits at most one slice behind a save. Order is kept within each
    /// lane, not between them: a priority message sent after a bulk one may arrive first.
    /// A transport without it (the tests' fakes) simply carries everything in one lane: callers check with "as".
    /// </summary>
    public interface ISendLanes
    {
        void SendBulk(int connId, byte[] payload);
        /// <summary>Bulk bytes queued for this connection and not yet handed to the network (0 for an unknown one).</summary>
        long BulkBytesWaiting(int connId);
    }

    /// <summary>
    /// Optional, next to ISendLanes (#332): bulk bytes that have not yet left this copy for a connection, without the
    /// other traffic that the network library may hold in the same queue. ISendLanes.BulkBytesWaiting may count all of
    /// Steam's queue for the peer (right for pacing); this one is for judging that a save has been sent. A transport
    /// without it is judged by BulkBytesWaiting.
    /// </summary>
    public interface IBulkUnsent
    {
        /// <summary>Bulk payload bytes for this connection still in this copy or in the network library's queue (0 for an unknown one).</summary>
        long BulkBytesUnsent(int connId);
    }

    /// <summary>
    /// Optional (#258): how far the priority lane to one connection is behind. The host sends a full snapshot four times
    /// a second; on a link slower than that stream the queue would only grow, so the session skips snapshots while
    /// this says more than one is still waiting. A transport without it (the tests' fakes) is never judged behind.
    /// </summary>
    public interface IPriorityBacklog
    {
        /// <summary>Priority bytes queued for this connection and not yet sent on by the network; -1 when unknown.</summary>
        long PriorityBytesWaiting(int connId);
    }

    /// <summary>
    /// Small TCP transport. Each message is a 4-byte little-endian length followed by the payload.
    /// Bulk messages (ISendLanes) travel as slices instead: a 4-byte header with the top bit set, the "last slice"
    /// bit 0x40000000 and the slice length in the low bits, followed by the slice. Priority messages are written
    /// whole between two slices, so they never wait for more than one slice of a save.
    /// All socket work happens on background threads; the game thread only touches the event queue
    /// (TryDequeue) and the per-connection send queues (Send / Broadcast), so nothing here blocks a frame.
    /// </summary>
    public class Transport : ITransport, ISendLanes, IPriorityBacklog
    {
        /// <summary>Largest piece of a bulk message written in one go; a priority message waits at most this long.</summary>
        public static int SliceBytes = 32 * 1024;
        /// <summary>
        /// The socket's own send buffer. What sits there is past our priority ordering, so it is kept modest: at
        /// 1 MB/s upload 256 KB is a quarter of a second, still enough for full speed at about 250 ms round trip.
        /// </summary>
        public static int SocketSendBufferBytes = 256 * 1024;
        const int BulkFlag = unchecked((int)0x80000000), LastFlag = 0x40000000, LengthMask = 0x3FFFFFFF;

        class Conn
        {
            public int Id;
            public TcpClient Client;
            public readonly ConcurrentQueue<byte[]> Priority = new ConcurrentQueue<byte[]>();
            public readonly ConcurrentQueue<byte[]> Bulk = new ConcurrentQueue<byte[]>();
            public readonly AutoResetEvent Wake = new AutoResetEvent(false);
            public long BulkBytes;   // queued bulk bytes not yet written (Interlocked)
            public long PriorityBytes;   // queued priority bytes not yet written to the socket (Interlocked, #258)
            public int Closed;
            public volatile bool Writing;
            public string InKey, OutKey;   // tests only (#300): this end's and the other end's key in the in-flight book
        }

        readonly ConcurrentQueue<NetEvent> _events = new ConcurrentQueue<NetEvent>();
        readonly ConcurrentDictionary<int, Conn> _conns = new ConcurrentDictionary<int, Conn>();
        TcpListener _listener;
        int _nextId;
        volatile bool _disposed;

        public int ConnectionCount { get { return _conns.Count; } }

        public void Poll() { }

        public bool TryDequeue(out NetEvent e) { return _events.TryDequeue(out e); }

        public static int ConnectTimeoutSeconds = 12;

        /// <summary>
        /// Tests only: added to every TCP port this process listens on or connects to, from the environment variable
        /// COOP_TEST_PORT_OFFSET (unset in the game: 0). Lets several copies of the test suite run at once without
        /// sharing ports, so they no longer queue on one lock.
        /// </summary>
        public static readonly int TestPortOffset = ReadPortOffset();
        static int ReadPortOffset()
        {
            int n;
            try { return int.TryParse(Environment.GetEnvironmentVariable("COOP_TEST_PORT_OFFSET"), out n) && n > 0 && n < 20000 ? n : 0; }
            catch (Exception) { return 0; }
        }

        public void Listen(int port)
        {
            _listener = new TcpListener(IPAddress.Any, port + TestPortOffset);
            _listener.Start();
            StartThread("Coop accept", AcceptLoop);
        }

        /// <summary>Starts connecting in the background. A Connected or Error event follows.</summary>
        public void Connect(string host, int port)
        {
            if (TestCounting) Interlocked.Increment(ref _testConnecting);
            StartThread("Coop connect", () =>
            {
                TcpClient client = null;
                try
                {
                    client = new TcpClient();
                    // Without a limit an unanswered connection can hang for over a minute (a firewall that drops it).
                    IAsyncResult pending = client.BeginConnect(host, port + TestPortOffset, null, null);
                    if (!pending.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(ConnectTimeoutSeconds)))
                    {
                        try { client.Close(); } catch { }
                        if (!_disposed) _events.Enqueue(new NetEvent { Kind = NetEventKind.Error, Text = "Could not connect to " + host + ":" + port + ": no answer in " + ConnectTimeoutSeconds + " s (timed out)" });
                        return;
                    }
                    client.EndConnect(pending);
                    Adopt(client, true);
                }
                catch (Exception ex)
                {
                    try { if (client != null) client.Close(); } catch { }
                    if (!_disposed) _events.Enqueue(new NetEvent { Kind = NetEventKind.Error, Text = "Could not connect to " + host + ":" + port + ": " + ex.Message });
                }
                finally { if (TestCounting) Interlocked.Decrement(ref _testConnecting); }
            });
        }

        public void Send(int connId, byte[] payload)
        {
            Conn c;
            if (_conns.TryGetValue(connId, out c) && c.Closed == 0)
            {
                Interlocked.Add(ref c.PriorityBytes, payload.Length);
                if (TestCounting) TestBook(c.OutKey, 1);
                c.Priority.Enqueue(payload);
                try { c.Wake.Set(); } catch (ObjectDisposedException) { }
            }
        }

        public void SendBulk(int connId, byte[] payload)
        {
            Conn c;
            if (payload == null || payload.Length == 0) return;
            if (_conns.TryGetValue(connId, out c) && c.Closed == 0)
            {
                Interlocked.Add(ref c.BulkBytes, payload.Length);
                if (TestCounting) TestBook(c.OutKey, 1);
                c.Bulk.Enqueue(payload);
                try { c.Wake.Set(); } catch (ObjectDisposedException) { }
            }
        }

        public long BulkBytesWaiting(int connId)
        {
            Conn c;
            return _conns.TryGetValue(connId, out c) ? Math.Max(0, Interlocked.Read(ref c.BulkBytes)) : 0;
        }

        /// <summary>#258: priority bytes not yet written to the socket (a full socket buffer holds the writer back).</summary>
        public long PriorityBytesWaiting(int connId)
        {
            Conn c;
            return _conns.TryGetValue(connId, out c) ? Math.Max(0, Interlocked.Read(ref c.PriorityBytes)) : -1;
        }

        public void Broadcast(byte[] payload, int exceptConnId = -1)
        {
            foreach (var kv in _conns)
                if (kv.Key != exceptConnId) Send(kv.Key, payload);
        }

        public void Disconnect(int connId)
        {
            Conn c;
            if (_conns.TryGetValue(connId, out c)) Close(c, true, true);
        }

        /// <summary>
        /// Waits (at most maxMilliseconds) until every priority message queued so far has been handed to the sockets,
        /// so a last message such as a goodbye is not cut off by Dispose. Bulk data still waiting is not waited for.
        /// Blocks the calling thread; meant for leaving only.
        /// </summary>
        public void Flush(int maxMilliseconds)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int quiet = 0;
            while (clock.ElapsedMilliseconds < maxMilliseconds)
            {
                bool pending = false;
                foreach (var kv in _conns)
                    if (kv.Value.Closed == 0 && (!kv.Value.Priority.IsEmpty || kv.Value.Writing)) pending = true;
                // Twice in a row: the send thread may have taken the last message but not yet started writing it.
                if (!pending) { if (++quiet >= 2) return; }
                else quiet = 0;
                Thread.Sleep(5);
            }
        }

        public void Dispose()
        {
            _disposed = true;
            try { if (_listener != null) _listener.Stop(); } catch { }
            foreach (var kv in _conns) Close(kv.Value, false, true);
        }

        void AcceptLoop()
        {
            while (!_disposed)
            {
                try { Adopt(_listener.AcceptTcpClient(), false); }
                catch (Exception ex)
                {
                    if (_disposed) return;
                    _events.Enqueue(new NetEvent { Kind = NetEventKind.Error, Text = "Accept failed: " + ex.Message });
                    Thread.Sleep(200);
                }
            }
        }

        void Adopt(TcpClient client, bool outgoing)
        {
            if (_disposed) { client.Close(); return; }
            client.NoDelay = true;
            try { if (SocketSendBufferBytes > 0) client.SendBufferSize = SocketSendBufferBytes; } catch (Exception) { }
            var c = new Conn { Id = Interlocked.Increment(ref _nextId), Client = client };
            if (TestCounting)
            {
                // The joiner's side books the host's Connected event; the host's side marks it arrived.
                try { string l = client.Client.LocalEndPoint.ToString(), r = client.Client.RemoteEndPoint.ToString(); c.InKey = l + ">" + r; c.OutKey = r + ">" + l; }
                catch (Exception) { }
                bool gone;
                if (c.InKey != null) { _testDead.TryRemove(c.InKey, out gone); _testDead.TryRemove(c.OutKey, out gone); }   // a port used again
                TestBook(outgoing ? c.OutKey : c.InKey, outgoing ? 1 : -1);
            }
            _conns[c.Id] = c;
            string remote = "";
            try { remote = client.Client.RemoteEndPoint.ToString(); } catch { }
            _events.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = c.Id, Text = remote });
            StartThread("Coop recv " + c.Id, () => ReceiveLoop(c));
            StartThread("Coop send " + c.Id, () => SendLoop(c));
        }

        void ReceiveLoop(Conn c)
        {
            try
            {
                var stream = c.Client.GetStream();
                Socket sock = c.Client.Client;
                var header = new byte[4];
                MemoryStream bulk = null;
                byte[] sliceBuf = null;   // one buffer for every slice of this connection, grown when a larger one comes (was a new array per slice)
                while (c.Closed == 0)
                {
                    if (!ReadExact(c, sock, stream, header, 4)) break;
                    int len = BitConverter.ToInt32(header, 0);
                    if (len < 0)
                    {
                        // A slice of a bulk message; priority messages may come between two slices.
                        int n = len & LengthMask;
                        if (n <= 0 || n > Protocol.MaxMessageBytes) break;
                        if (sliceBuf == null || sliceBuf.Length < n) sliceBuf = new byte[Math.Max(n, 64 * 1024)];
                        if (!ReadExact(c, sock, stream, sliceBuf, n)) break;
                        if (bulk == null) bulk = new MemoryStream();
                        if (bulk.Length + n > Protocol.MaxMessageBytes) break;
                        bulk.Write(sliceBuf, 0, n);
                        if ((len & LastFlag) != 0)
                        {
                            _events.Enqueue(new NetEvent { Kind = NetEventKind.Data, ConnId = c.Id, Data = bulk.ToArray() });
                            if (TestCounting) TestBook(c.InKey, -1);
                            bulk.SetLength(0);   // kept for the next bulk message: its buffer already has the size (was a new stream that doubled up to it again)
                        }
                        continue;
                    }
#if COOP_MUT
                    if (!Mut.On("tcp_frame_unbounded"))   // twin: a frame of any length is read
#endif
                    if (len == 0 || len > Protocol.MaxMessageBytes) break;
                    var body = new byte[len];
                    if (!ReadExact(c, sock, stream, body, len)) break;
                    _events.Enqueue(new NetEvent { Kind = NetEventKind.Data, ConnId = c.Id, Data = body });
                    if (TestCounting) TestBook(c.InKey, -1);
                }
            }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            catch (SocketException) { }
            catch (Exception ex) { _events.Enqueue(new NetEvent { Kind = NetEventKind.Error, ConnId = c.Id, Text = "Co-op: the receive thread of connection " + c.Id + " failed (" + ex.GetType().Name + ": " + ex.Message + "); closing it" }); }   // as in SendLoop
            Close(c, true);
        }

        void SendLoop(Conn c)
        {
            try
            {
                var stream = c.Client.GetStream();
                byte[] current = null;   // the bulk message being written, slice by slice
                int offset = 0;
                while (c.Closed == 0 && !_disposed)
                {
                    byte[] payload;
                    if (c.Priority.TryDequeue(out payload))
                    {
                        c.Writing = true;
                        stream.Write(BitConverter.GetBytes(payload.Length), 0, 4);
                        stream.Write(payload, 0, payload.Length);
                        Interlocked.Add(ref c.PriorityBytes, -payload.Length);
                        c.Writing = false;
                        continue;
                    }
                    if (current == null && c.Bulk.TryDequeue(out current)) offset = 0;
                    if (current != null)
                    {
                        int n = Math.Min(Math.Max(1024, SliceBytes), current.Length - offset);
                        bool last = offset + n >= current.Length;
                        int header = BulkFlag | (last ? LastFlag : 0) | n;
                        stream.Write(BitConverter.GetBytes(header), 0, 4);
                        stream.Write(current, offset, n);
                        offset += n;
                        Interlocked.Add(ref c.BulkBytes, -n);
                        if (last) current = null;
                        continue;
                    }
                    c.Wake.WaitOne(250);
                }
            }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            catch (SocketException) { }
            catch (InvalidOperationException) { }
            catch (Exception ex) { _events.Enqueue(new NetEvent { Kind = NetEventKind.Error, ConnId = c.Id, Text = "Co-op: the send thread of connection " + c.Id + " failed (" + ex.GetType().Name + ": " + ex.Message + "); closing it" }); }   // any other failure closes the link instead of leaving it one-way
            Close(c, true);
        }

        /// <summary>
        /// Playreport PC run 2026-12-08: a joined copy that sent 4.7 MB in 0.3 s (its report bundle) right after arriving
        /// received nothing more for 30 s (its recording: 0 Recv records after the burst) while the host kept writing to it,
        /// and dropped (three copies of seven uploads, each the first upload after arriving). The host's own queue for it stayed
        /// near empty, so the joined copy's blocking receive is the suspect: a guess (Unity's Mono on Windows), not seen in the
        /// game-free tests on Linux Mono. The receive thread now asks the socket whether data is there (Poll, at most
        /// PollMicros each time) and calls Read only then, so it is never parked in a blocking receive while the send thread
        /// writes. If the stall comes back with this, the guess is wrong.
        /// </summary>
        public static int PollMicros = 250 * 1000;

        bool ReadExact(Conn c, Socket sock, Stream s, byte[] buf, int count)
        {
            int got = 0;
            while (got < count)
            {
                while (!sock.Poll(PollMicros, SelectMode.SelectRead)) { if (c.Closed != 0 || _disposed) return false; }
                int n = s.Read(buf, got, count - got);
                if (n <= 0) return false;
                got += n;
            }
            return true;
        }

        void Close(Conn c, bool notify, bool byThisEnd = false)
        {
            if (Interlocked.Exchange(ref c.Closed, 1) != 0) return;
            Conn removed;
            _conns.TryRemove(c.Id, out removed);
            if (TestCounting)
            {
                // Closed here: the other end will see it go (one more thing in flight to it). Either way nothing
                // still on its way to this end will be read now.
                if (byThisEnd) TestBook(c.OutKey, 1); else TestBook(c.InKey, -1);
                TestDrop(c.InKey);
            }
            try { c.Wake.Set(); } catch { }
            try { c.Client.Close(); } catch { }
            if (notify && !_disposed) _events.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = c.Id });
        }

        // ---- Tests only (#300): what is still on its way between the transports of this process ----
        // The tests run sessions on a fake clock over real sockets. A test step that moves the fake clock on while a
        // message is still on its way makes the result depend on how busy the machine is. With TestCounting on, every
        // message, connection and close that one Transport starts is booked, and the receiving end books it off;
        // Settle waits until nothing is on its way. Off in the game: none of this runs there.

        /// <summary>Tests only: book messages in flight so that Settle can wait for them. Off (false) in the game.</summary>
        public static bool TestCounting;
        static int _testConnecting;
        static readonly ConcurrentDictionary<string, long[]> _testBook = new ConcurrentDictionary<string, long[]>();
        static readonly ConcurrentDictionary<string, bool> _testDead = new ConcurrentDictionary<string, bool>();
        /// <summary>Tests only: Settle calls that gave up waiting (something stayed in flight with no progress).</summary>
        public static int TestSettleGaveUp;
        static long _testArrived;

        static void TestBook(string key, int delta)
        {
            if (key == null || _testDead.ContainsKey(key)) return;
            long[] n = _testBook.GetOrAdd(key, k => new long[1]);
            Interlocked.Add(ref n[0], delta);
            if (delta < 0) Interlocked.Increment(ref _testArrived);
        }

        /// <summary>Nothing more will be read at this end: whatever was on its way to it no longer counts.</summary>
        static void TestDrop(string key)
        {
            if (key == null) return;
            _testDead[key] = true;
            long[] n;
            if (_testBook.TryRemove(key, out n)) Interlocked.Increment(ref _testArrived);
        }

        /// <summary>Tests only: connections being made plus messages and closes on their way (0 = all quiet).</summary>
        public static long TestInFlight()
        {
            long total = Math.Max(0, Thread.VolatileRead(ref _testConnecting));
            foreach (var kv in _testBook) { long v = Interlocked.Read(ref kv.Value[0]); if (v > 0) total += v; }
            return total;
        }

        /// <summary>
        /// Tests only: waits until nothing booked is on its way. Gives up after quietMs without any progress (an end
        /// that will never read, such as one closed by both sides at once; what is left then stops counting) or after
        /// maxMs in all. Returns at once when TestCounting is off.
        /// </summary>
        public static bool Settle(int quietMs, int maxMs)
        {
            if (!TestCounting) return true;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            long seen = Interlocked.Read(ref _testArrived); long lastProgress = 0; int spins = 0;
            while (true)
            {
                if (TestInFlight() == 0) return true;
                long now = Interlocked.Read(ref _testArrived);
                if (now != seen) { seen = now; lastProgress = clock.ElapsedMilliseconds; }
                long el = clock.ElapsedMilliseconds;
                if (el - lastProgress > quietMs || el > maxMs)
                {
                    Interlocked.Increment(ref TestSettleGaveUp);
                    foreach (var kv in _testBook) { long v = Interlocked.Read(ref kv.Value[0]); if (v > 0) Interlocked.Add(ref kv.Value[0], -v); }
                    return false;
                }
                if (++spins < 20) Thread.Yield(); else Thread.Sleep(1);
            }
        }

        static void StartThread(string name, ThreadStart body)
        {
            var t = new Thread(body) { IsBackground = true, Name = name };
            t.Start();
        }
    }
    /// <summary>
    /// What autotest/lag.txt (or a test) asks of a LagTransport: "latency_ms jitter_ms loss_percent [upload_KB_per_s
    /// [packet_bytes]]" or a profile name (NetProfile.All), then optional words anywhere before a '#':
    ///   shared            the upload is one pipe for all connections (a host's home line; LagTransport.ShareUpload)
    ///   stall &lt;every_s&gt; &lt;len_s&gt;   the line stops for about len_s seconds every every_s seconds or so (wifi hiccups)
    /// Words are internet hardening (2026-12-08); a file without them reads as before.
    /// </summary>
    public struct LagSettings
    {
        public double LatencyMs, JitterMs, LossPercent, UploadKBps;
        /// <summary>-1 when the text gives none (the caller picks: the game uses Steam's 1200).</summary>
        public double PacketBytes;
        public bool SharedUplink;
        public double StallEverySeconds, StallSeconds;
        public string ProfileName;

        public static bool TryParse(string text, out LagSettings s)
        {
            s = new LagSettings { PacketBytes = -1 };
            if (text == null) return false;
            text = text.Replace("\uFEFF", "");   // a byte-order mark left by some editors
            string[] parts = text.Split(new[] { ' ', '\t', '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var numbers = new List<double>();
            bool named = false;
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                if (part.StartsWith("#")) break;
                string word = part.ToLowerInvariant();
                if (word == "shared") { s.SharedUplink = true; continue; }
                if (word == "stall")
                {
                    double every, len;
                    if (i + 2 >= parts.Length || !double.TryParse(parts[i + 1], System.Globalization.NumberStyles.Float, inv, out every) || !double.TryParse(parts[i + 2], System.Globalization.NumberStyles.Float, inv, out len)
                        || every < 1 || len <= 0 || len > 60 || double.IsNaN(every) || double.IsNaN(len) || double.IsInfinity(every)) return false;
                    s.StallEverySeconds = every; s.StallSeconds = len; i += 2;
                    continue;
                }
                NetProfile p;
                if (i == 0 && NetProfile.TryGet(part, out p))
                {
                    // a profile name instead of numbers ("bad-link"); words may follow it
                    s.LatencyMs = p.LatencyMs; s.JitterMs = p.JitterMs; s.LossPercent = p.LossPercent; s.UploadKBps = p.UploadKBps; s.PacketBytes = p.PacketBytes;
                    s.StallEverySeconds = p.StallEverySeconds; s.StallSeconds = p.StallSeconds; s.ProfileName = p.Name;
                    named = true;
                    continue;
                }
                if (named) continue;   // anything else after a name is ignored, as before
                double v;
                if (numbers.Count >= 5) continue;   // past the fifth number: ignored, as before
                if (!double.TryParse(part, System.Globalization.NumberStyles.Float, inv, out v) || v < 0 || double.IsNaN(v) || double.IsInfinity(v)) return false;
                numbers.Add(v);
            }
            if (named) return true;
            if (numbers.Count == 0) return false;
            s.LatencyMs = numbers[0];
            if (numbers.Count > 1) s.JitterMs = numbers[1];
            if (numbers.Count > 2) s.LossPercent = numbers[2];
            if (numbers.Count > 3) s.UploadKBps = numbers[3];
            if (numbers.Count > 4) s.PacketBytes = Math.Min(numbers[4], 1 << 20);
            return true;
        }

        /// <summary>A LagTransport around inner set up as this says; a packet size of -1 becomes defaultPacketBytes.</summary>
        public LagTransport Wrap(ITransport inner, int defaultPacketBytes, Func<double> clock = null, int seed = 0)
        {
            LagTransport t;
            NetProfile p;
            // a profile name gives the whole profile (C7: four-home's shared upload and slow link)
            if (ProfileName != null && NetProfile.TryGet(ProfileName, out p)) t = p.Wrap(inner, clock, seed);
            else t = new LagTransport(inner, LatencyMs / 1000, JitterMs / 1000, LossPercent / 100, clock, seed) { BytesPerSecond = UploadKBps * 1024, PacketBytes = PacketBytes < 0 ? defaultPacketBytes : (int)PacketBytes };
            if (SharedUplink) t.ShareUpload();
            t.StallEverySeconds = StallEverySeconds; t.StallSeconds = StallSeconds;
            return t;
        }
    }

    /// <summary>
    /// A named simulated network for tests (LagTransport): one-way delay and jitter, loss per packet, upload speed.
    /// autotest/lag.txt may hold a name instead of numbers ("bad-link"), and the network test tier (NetprofileTest)
    /// runs its flows under each one. Loss on a reliable channel (TCP; Steam's k_EP2PSendReliable, which is all the mod
    /// sends) is never a missing message: the packet is sent again, so it shows as a stall of everything behind it.
    /// </summary>
    public struct NetProfile
    {
        public readonly string Name;
        public readonly double LatencyMs, JitterMs, LossPercent, UploadKBps;
        public readonly int PacketBytes;
        /// <summary>C7: one upload budget for all connections of the copy (a home uplink); 0 = none (each link has UploadKBps).</summary>
        public readonly double SharedUploadKBps;
        /// <summary>C7: the speed of one slow link (LagTransport.SlowLinkOrdinal picks which connection); 0 = no slow link.</summary>
        public readonly double SlowLinkKBps;
        public readonly int SlowLinkOrdinal;
        /// <summary>A stall of about StallSeconds every StallEverySeconds or so (0: none); see LagTransport.Stall.</summary>
        public readonly double StallEverySeconds, StallSeconds;
        public NetProfile(string name, double latencyMs, double jitterMs, double lossPercent, double uploadKBps, int packetBytes)
            : this(name, latencyMs, jitterMs, lossPercent, uploadKBps, packetBytes, 0, 0, 0) { }
        public NetProfile(string name, double latencyMs, double jitterMs, double lossPercent, double uploadKBps, int packetBytes, double sharedUploadKBps, double slowLinkKBps, int slowLinkOrdinal, double stallEverySeconds = 0, double stallSeconds = 0)
        {
            Name = name; LatencyMs = latencyMs; JitterMs = jitterMs; LossPercent = lossPercent; UploadKBps = uploadKBps; PacketBytes = packetBytes;
            SharedUploadKBps = sharedUploadKBps; SlowLinkKBps = slowLinkKBps; SlowLinkOrdinal = slowLinkOrdinal;
            StallEverySeconds = stallEverySeconds; StallSeconds = stallSeconds;
        }

        /// <summary>The standard profiles. Numbers are one way; a round trip is about twice the delay.</summary>
        public static readonly NetProfile[] All =
        {
            // a friend on decent home internet over wifi: ~120 ms round trip, some wifi loss, ~8 Mbit/s up
            new NetProfile("good-wifi", 60, 20, 1, 1024, LagTransport.SteamPacketBytes),
            // a poor link: far away or a congested line, ~400 ms round trip, 5% loss, ~2 Mbit/s up
            new NetProfile("bad-link", 200, 60, 5, 256, LagTransport.SteamPacketBytes),
            // internet hardening (2026-12-08): a friend on another continent over flaky wifi: ~500 ms round trip, 2% loss,
            // ~4 Mbit/s up, and the line stops for about 2 s every 40 s or so (a wifi hiccup)
            new NetProfile("far-flaky", 250, 80, 2, 512, LagTransport.SteamPacketBytes, 0, 0, 0, 40, 2),
        };

        /// <summary>
        /// C7: profiles for three or four players, kept out of All so the two-player tiers that loop over All (Netprofile,
        /// Attackwait) keep their runs. Usable by name in lag.txt like the others.
        /// </summary>
        public static readonly NetProfile[] Party =
        {
            // four homes: the host's one uplink of ~10 Mbit/s (1.2 MB/s) is shared by every joiner, and the second
            // connection the copy sends to (on the host: the second joiner) is a slow downlink of 250 KB/s (~2 Mbit/s).
            // On a joiner's copy (one connection) only the shared 1.2 MB/s applies.
            new NetProfile("four-home", 60, 20, 1, 0, LagTransport.SteamPacketBytes, 1200, 250, 2),
        };

        /// <summary>Every named profile: All, then Party.</summary>
        public static IEnumerable<NetProfile> Named { get { foreach (NetProfile p in All) yield return p; foreach (NetProfile p in Party) yield return p; } }

        /// <summary>A profile by name; case, spaces and underscores are not counted ("Good Wifi" = "good-wifi").</summary>
        public static bool TryGet(string name, out NetProfile profile)
        {
            profile = default(NetProfile);
            if (string.IsNullOrEmpty(name)) return false;
            string key = name.Trim().ToLowerInvariant().Replace('_', '-').Replace(' ', '-');
            foreach (NetProfile p in Named) if (p.Name == key) { profile = p; return true; }
            return false;
        }

        /// <summary>A LagTransport around inner set up as this profile.</summary>
        /// <param name="sharedUplink">Internet hardening (2026-12-08): the profile's per-connection upload becomes one upload
        /// shared by all connections (LagTransport.ShareUpload), as on a host's home line.</param>
        public LagTransport Wrap(ITransport inner, Func<double> clock = null, int seed = 0, bool sharedUplink = false)
        {
            var t = new LagTransport(inner, LatencyMs / 1000, JitterMs / 1000, LossPercent / 100, clock, seed)
            {
                BytesPerSecond = UploadKBps * 1024, PacketBytes = PacketBytes,
                SharedUploadBytesPerSecond = SharedUploadKBps * 1024, SlowLinkBytesPerSecond = SlowLinkKBps * 1024, SlowLinkOrdinal = SlowLinkOrdinal,
                StallEverySeconds = StallEverySeconds, StallSeconds = StallSeconds,
            };
            if (sharedUplink) t.ShareUpload();
            return t;
        }

        public override string ToString()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return Name + " (" + LatencyMs.ToString("0", inv) + " +/- " + JitterMs.ToString("0", inv) + " ms one way, " + LossPercent.ToString("0.#", inv) + "% loss per "
                + PacketBytes + "-byte packet" + (UploadKBps > 0 ? ", upload " + UploadKBps.ToString("0", inv) + " KB/s" : "")
                + (SharedUploadKBps > 0 ? ", " + SharedUploadKBps.ToString("0", inv) + " KB/s upload shared by all links" : "")
                + (SlowLinkKBps > 0 && SlowLinkOrdinal > 0 ? ", link " + SlowLinkOrdinal + " at " + SlowLinkKBps.ToString("0", inv) + " KB/s" : "")
                + (StallEverySeconds > 0 ? ", a " + StallSeconds.ToString("0.#", inv) + " s stall every " + StallEverySeconds.ToString("0", inv) + " s or so" : "") + ")";
        }
    }

    /// <summary>
    /// Test aid: wraps another transport and holds every outgoing message back for a simulated network delay, so the
    /// session can be tried as if over the internet. Latency is one way (wrap both ends for a round trip).
    /// Both real transports are reliable and ordered (TCP; Steam with k_EP2PSendReliable), so by default nothing is
    /// lost or reordered here either: a "lost" message is sent again after a retransmission delay, like the real
    /// thing, and every later message on that connection waits behind it. Only messages that Unreliable picks out
    /// (none, unless a test sets it) are really dropped or reordered.
    /// With BytesPerSecond set, each connection is also a link of that upload speed: a message leaves only when the
    /// link has sent what was before it. Like the real transports, priority messages go before waiting bulk data
    /// (ISendLanes), which is sent in slices of Transport.SliceBytes. Once a message has left the link (or, with no
    /// BytesPerSecond, once it is sent), it is on the wire: reliable messages of one connection then arrive in the
    /// order they left, whatever lane they came from, as on TCP's one stream and Steam's one reliable channel (#345).
    /// C7: SharedUploadBytesPerSecond is one upload for all connections together (a home uplink: three joiners share the
    /// host's speed, they do not get three times it); the links take turns by slice or message. SetLinkBytesPerSecond
    /// (or SlowLinkOrdinal) gives one connection its own speed instead of BytesPerSecond (one joiner's slow downlink).
    /// Not thread-safe: Send, Poll and Disconnect come from one thread (the game thread), as with the real transports.
    /// </summary>
    public class LagTransport : ITransport, ISendLanes, IPriorityBacklog, IBulkUnsent
    {
        public readonly ITransport Inner;
        public double LatencySeconds { get; private set; }
        public double JitterSeconds { get; private set; }
        public double LossFraction { get; private set; }
        /// <summary>Messages this picks out may be dropped or overtaken; null (the default) = everything is reliable.</summary>
        public Func<byte[], bool> Unreliable;
        /// <summary>How long a lost reliable message takes to be sent again.</summary>
        public double RetransmitSeconds;
        /// <summary>Upload speed of each connection in bytes per second; 0 (the default) = unlimited.</summary>
        public double BytesPerSecond;
        /// <summary>C7: upload speed of all connections together, in bytes per second; 0 (the default) = no shared limit.</summary>
        public double SharedUploadBytesPerSecond;
        /// <summary>C7: the SlowLinkOrdinal-th connection this sends to (1 = the first) gets SlowLinkBytesPerSecond as its own
        /// speed, unless SetLinkBytesPerSecond set one. 0 = none.</summary>
        public int SlowLinkOrdinal;
        public double SlowLinkBytesPerSecond;
        /// <summary>
        /// Internet hardening (2026-12-08): now and then the line stops for a while (a wifi hiccup, a router busy, a
        /// neighbour's download), and everything sent in that time arrives together at its end. Every StallEverySeconds on
        /// average (0 = never) for StallSeconds. Drawn from a random stream of its own, so the loss rolls stay as they were.
        /// </summary>
        public double StallEverySeconds, StallSeconds;
        /// <summary>Stalls so far (Stall and the random ones).</summary>
        public int Stalls;
        /// <summary>Internet hardening: the per-connection upload (BytesPerSecond) becomes one upload shared by all
        /// connections (C7's SharedUploadBytesPerSecond), as on a host's home line.</summary>
        public void ShareUpload()
        {
            if (BytesPerSecond > 0 && SharedUploadBytesPerSecond <= 0) { SharedUploadBytesPerSecond = BytesPerSecond; BytesPerSecond = 0; }
        }
        /// <summary>
        /// Issue #29: the size of one packet on the wire. 0 (the default) = each message is lost or not as a whole,
        /// whatever its size, as before (seeded tests keep their results). When set (Steam: 1200), a message is
        /// ceil((length + 4) / PacketBytes) packets and each is lost by itself: a reliable message waits for its
        /// worst packet (lost pieces are sent again side by side), an unreliable one is gone when any packet is lost.
        /// </summary>
        public int PacketBytes;
        /// <summary>Resent counts lost packets (with PacketBytes 0: lost messages). Delayed counts reliable messages held up by at least one loss.</summary>
        public int Sent, Resent, Dropped, Delayed;

        class Pending { public double Due; public long Order; public int Conn; public byte[] Data; public bool Bulk; }
        class Link
        {
            public readonly Queue<byte[]> Priority = new Queue<byte[]>();
            public readonly Queue<byte[]> Bulk = new Queue<byte[]>();
            public byte[] Current; public int Offset;
            public double FreeAt;      // when the link has finished sending what it has started
            public long BulkBytes;     // bulk bytes not yet sent over the link
            public long PriorityBytes; // priority bytes not yet sent over the link (#258)
            public bool Idle { get { return Priority.Count == 0 && Bulk.Count == 0 && Current == null; } }
        }
        readonly List<Pending> _queue = new List<Pending>();
        readonly Dictionary<int, double> _lastDue = new Dictionary<int, double>();   // key: connection (#345: both lanes)
        readonly Dictionary<int, Link> _links = new Dictionary<int, Link>();
        readonly Dictionary<int, double> _linkRates = new Dictionary<int, double>();   // C7: per-connection speed overrides
        readonly HashSet<int> _seen = new HashSet<int>();
        double _sharedFreeAt;   // C7: when the shared upload has finished what it has started
        int _lastSender = int.MinValue;
        readonly Func<double> _clock;
        readonly Random _random, _stallRandom;
        long _order;
        double _stallUntil = double.MinValue, _nextStallAt = -1;

        /// <summary>C7: this connection's own upload speed in bytes per second, instead of BytesPerSecond (0 = unlimited link,
        /// still under SharedUploadBytesPerSecond).</summary>
        public void SetLinkBytesPerSecond(int connId, double bytesPerSecond) { _linkRates[connId] = Math.Max(0, bytesPerSecond); }

        /// <summary>The speed of one connection's own link: its override, else BytesPerSecond (0 = unlimited).</summary>
        public double LinkBytesPerSecond(int connId)
        {
            double r;
            return _linkRates.TryGetValue(connId, out r) ? r : BytesPerSecond;
        }

        bool Limited(int connId) { return SharedUploadBytesPerSecond > 0 || LinkBytesPerSecond(connId) > 0; }

        public LagTransport(ITransport inner, double latencySeconds, double jitterSeconds, double lossFraction, Func<double> clock = null, int seed = 0)
        {
            Inner = inner;
            SetProfile(latencySeconds, jitterSeconds, lossFraction);
            if (clock == null) { var watch = System.Diagnostics.Stopwatch.StartNew(); clock = () => watch.Elapsed.TotalSeconds; }
            _clock = clock;
            _random = seed == 0 ? new Random() : new Random(seed);
            _stallRandom = seed == 0 ? new Random() : new Random(seed ^ 0x57a11);
        }

        /// <summary>
        /// The line stops for this long from now: everything still on its way, and everything sent before the stall ends,
        /// arrives no earlier than its end (in the order it was sent).
        /// </summary>
        public void Stall(double seconds)
        {
            if (seconds <= 0) return;
            double now = _clock(), until = now + seconds;
            if (until <= _stallUntil) return;
            Stalls++;
            _stallUntil = until;
            var moved = new List<Pending>();
            for (int i = _queue.Count - 1; i >= 0; i--)
                if (_queue[i].Due < until) { moved.Add(_queue[i]); _queue.RemoveAt(i); }
            moved.Sort((a, b) => a.Order.CompareTo(b.Order));
            foreach (Pending p in moved) { p.Due = until; Insert(p); }
            foreach (int c in new List<int>(_lastDue.Keys)) if (_lastDue[c] < until) _lastDue[c] = until;
        }

        void MaybeStall(double now)
        {
            if (StallEverySeconds <= 0 || StallSeconds <= 0) return;
            if (_nextStallAt < 0) { _nextStallAt = now + StallEverySeconds * (0.5 + _stallRandom.NextDouble()); return; }
            if (now < _nextStallAt) return;
            Stall(StallSeconds * (0.5 + _stallRandom.NextDouble()));
            _nextStallAt = now + StallEverySeconds * (0.5 + _stallRandom.NextDouble());
        }

        /// <summary>
        /// Changes the simulated network from now on (thread "soak": a soak switches profiles while it runs). Messages
        /// already on their way keep the delay they were given; order on each connection is still kept.
        /// </summary>
        public void SetProfile(double latencySeconds, double jitterSeconds, double lossFraction)
        {
            LatencySeconds = Math.Max(0, latencySeconds);
            JitterSeconds = Math.Max(0, Math.Min(jitterSeconds, LatencySeconds));
            LossFraction = Math.Max(0, Math.Min(lossFraction, 0.9));
            RetransmitSeconds = Math.Max(0.2, 2 * LatencySeconds);
        }

        /// <summary>
        /// Reads "latency_ms jitter_ms loss_percent" (spaces, tabs or new lines between; decimals with a point).
        /// Missing numbers count as 0. False if the text holds no valid first number. A profile name (NetProfile.All, e.g.
        /// "bad-link") may stand instead of the numbers.
        /// </summary>
        public static bool TryParseSettings(string text, out double latencyMs, out double jitterMs, out double lossPercent)
        {
            double upload;
            return TryParseSettings(text, out latencyMs, out jitterMs, out lossPercent, out upload);
        }

        /// <summary>The same, with an optional fourth number: upload speed in KB/s (0 or missing = unlimited).</summary>
        public static bool TryParseSettings(string text, out double latencyMs, out double jitterMs, out double lossPercent, out double uploadKBps)
        {
            double packet;
            return TryParseSettings(text, out latencyMs, out jitterMs, out lossPercent, out uploadKBps, out packet);
        }

        /// <summary>The packet size the in-game lag file uses when it gives none: Steam's (issue #29).</summary>
        public const int SteamPacketBytes = 1200;

        /// <summary>The same, with an optional fifth number: the packet size in bytes for the loss (0 = whole messages are
        /// lost, as before #29); -1 when the text gives none.</summary>
        public static bool TryParseSettings(string text, out double latencyMs, out double jitterMs, out double lossPercent, out double uploadKBps, out double packetBytes)
        {
            LagSettings ls;
            bool ok = LagSettings.TryParse(text, out ls);
            latencyMs = ls.LatencyMs; jitterMs = ls.JitterMs; lossPercent = ls.LossPercent; uploadKBps = ls.UploadKBps; packetBytes = ls.PacketBytes;
            return ok;
        }

        /// <summary>
        /// The LagTransport that a lag.txt text asks for around inner, or null when the text is not valid. A profile name
        /// gives the whole profile (C7: with its shared upload and slow link, which the five numbers cannot carry);
        /// numbers give that delay, jitter, loss, upload, and the packet size (Steam's when none is given, #29); the words
        /// "shared" and "stall" (LagSettings) add a shared upload and stalls.
        /// </summary>
        public static LagTransport FromSettings(string text, ITransport inner, Func<double> clock = null, int seed = 0)
        {
            LagSettings ls;
            if (!LagSettings.TryParse(text, out ls)) return null;
            return ls.Wrap(inner, SteamPacketBytes, clock, seed);
        }

        public string Describe()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return (LatencySeconds * 1000).ToString("0", inv) + " ms +/- " + (JitterSeconds * 1000).ToString("0", inv) + " ms one way, " +
                   (LossFraction * 100).ToString("0.#", inv) + "% of packets lost and sent again after " + (RetransmitSeconds * 1000).ToString("0", inv) + " ms" +
                   (PacketBytes > 0 ? " (loss per " + PacketBytes + "-byte packet)" : "") +
                   (BytesPerSecond > 0 ? ", upload " + (BytesPerSecond / 1024).ToString("0", inv) + " KB/s" : "") +
                   (SharedUploadBytesPerSecond > 0 ? ", " + (SharedUploadBytesPerSecond / 1024).ToString("0", inv) + " KB/s upload shared by all links" : "") +
                   (SlowLinkOrdinal > 0 && SlowLinkBytesPerSecond > 0 ? ", link " + SlowLinkOrdinal + " at " + (SlowLinkBytesPerSecond / 1024).ToString("0", inv) + " KB/s" : "") +
                   (StallEverySeconds > 0 && StallSeconds > 0 ? ", a stall of about " + StallSeconds.ToString("0.#", inv) + " s every " + StallEverySeconds.ToString("0", inv) + " s or so" : "");
        }

        public int ConnectionCount { get { return Inner.ConnectionCount; } }
        /// <summary>Messages still held back.</summary>
        public int Waiting
        {
            get
            {
                int n = _queue.Count;
                foreach (Link l in _links.Values) n += l.Priority.Count + l.Bulk.Count + (l.Current != null ? 1 : 0);
                return n;
            }
        }

        public bool TryDequeue(out NetEvent e) { return Inner.TryDequeue(out e); }

        public void Send(int connId, byte[] payload) { Admit(connId, payload, false); }

        public void SendBulk(int connId, byte[] payload) { if (payload != null && payload.Length > 0) Admit(connId, payload, true); }

        public long BulkBytesWaiting(int connId)
        {
            long n = 0;
            Link l;
            if (_links.TryGetValue(connId, out l)) n += l.BulkBytes;
            var lanes = Inner as ISendLanes;
            if (lanes != null) n += lanes.BulkBytesWaiting(connId);
            return n;
        }

        /// <summary>#332: bulk bytes the simulated link has not sent, plus what the inner transport has not sent of its bulk.</summary>
        public long BulkBytesUnsent(int connId)
        {
            long n = 0;
            Link l;
            if (_links.TryGetValue(connId, out l)) n += l.BulkBytes;
            var unsent = Inner as IBulkUnsent;
            var lanes = Inner as ISendLanes;
            if (unsent != null) n += unsent.BulkBytesUnsent(connId);
            else if (lanes != null) n += lanes.BulkBytesWaiting(connId);
            return n;
        }

        /// <summary>#258: priority bytes that the simulated link has not started sending, plus the inner transport's.</summary>
        public long PriorityBytesWaiting(int connId)
        {
            long n = 0;
            Link l;
            if (_links.TryGetValue(connId, out l)) n += l.PriorityBytes;
            var inner = Inner as IPriorityBacklog;
            long more = inner != null ? inner.PriorityBytesWaiting(connId) : 0;
            return n + Math.Max(0, more);
        }

        void Admit(int connId, byte[] payload, bool bulk)
        {
            Sent++;
            double now = _clock();
            if (_seen.Add(connId) && _seen.Count == SlowLinkOrdinal && SlowLinkBytesPerSecond > 0 && !_linkRates.ContainsKey(connId))
                _linkRates[connId] = SlowLinkBytesPerSecond;
            if (!Limited(connId)) { Schedule(connId, payload, bulk, now); return; }
            Link l;
            if (!_links.TryGetValue(connId, out l)) _links[connId] = l = new Link { FreeAt = now };
            if (l.Idle && l.FreeAt < now) l.FreeAt = now;
            if (bulk) { l.Bulk.Enqueue(payload); l.BulkBytes += payload.Length; }
            else { l.Priority.Enqueue(payload); l.PriorityBytes += payload.Length; }
            if (SharedUploadBytesPerSecond > 0) PumpAll(now);
            else Pump(connId, l, now);
        }

        /// <summary>Sends over the simulated link whatever it can start by now: priority first, bulk in slices.</summary>
        void Pump(int connId, Link l, double now)
        {
            while (PumpOne(connId, l, now)) { }
        }

        /// <summary>
        /// Every link sends what it can start by now. C7: with a shared upload the links take turns, one slice or message
        /// each, starting after the link that sent last, so one big transfer does not starve the other connections.
        /// </summary>
        void PumpAll(double now)
        {
            if (SharedUploadBytesPerSecond <= 0) { foreach (KeyValuePair<int, Link> kv in _links) Pump(kv.Key, kv.Value, now); return; }
            var keys = new List<int>(_links.Keys);
            if (keys.Count == 0) return;
            keys.Sort();
            int start = keys.FindIndex(k => k > _lastSender);
            if (start < 0) start = 0;
            bool any = true;
            while (any)
            {
                any = false;
                for (int i = 0; i < keys.Count; i++)
                {
                    int k = keys[(start + i) % keys.Count];
                    if (PumpOne(k, _links[k], now)) { any = true; _lastSender = k; }
                }
                start = keys.FindIndex(k => k > _lastSender);
                if (start < 0) start = 0;
            }
        }

        /// <summary>Starts one priority message or one bulk slice over the link if it and the shared upload are free by now.</summary>
        bool PumpOne(int connId, Link l, double now)
        {
            if (l.Idle || l.FreeAt > now) return false;
            double shared = SharedUploadBytesPerSecond;
            if (shared > 0 && _sharedFreeAt > now) return false;
            byte[] whole = null;
            int n;
            if (l.Priority.Count > 0)
            {
                whole = l.Priority.Dequeue();
                l.PriorityBytes -= whole.Length;
                n = whole.Length;
            }
            else
            {
                if (l.Current == null) { l.Current = l.Bulk.Dequeue(); l.Offset = 0; }
                n = Math.Min(Math.Max(1024, Transport.SliceBytes), l.Current.Length - l.Offset);
                l.Offset += n;
                l.BulkBytes -= n;
            }
            // The bytes leave when both the link and (C7) the shared upload have sent them; with no shared upload this
            // is l.FreeAt += cost, exactly as before.
            double rate = LinkBytesPerSecond(connId);
            double begin = shared > 0 ? Math.Max(l.FreeAt, _sharedFreeAt) : l.FreeAt;
            double end = rate > 0 ? begin + (n + 4) / rate : begin;
            if (shared > 0) { _sharedFreeAt = begin + (n + 4) / shared; end = Math.Max(end, _sharedFreeAt); }
            l.FreeAt = end;
            if (whole != null) Schedule(connId, whole, false, l.FreeAt);
            else if (l.Offset >= l.Current.Length)
            {
                Schedule(connId, l.Current, true, l.FreeAt);
                l.Current = null;
            }
            return true;
        }

        void Schedule(int connId, byte[] payload, bool bulk, double sentAt)
        {
            double delay = LatencySeconds + (_random.NextDouble() * 2 - 1) * JitterSeconds;
            bool unreliable = Unreliable != null && Unreliable(payload);
            // One roll per packet and try. With PacketBytes 0 a message is one packet: the same rolls as before #29.
            int packets = PacketBytes > 0 ? Math.Max(1, (payload.Length + 4 + PacketBytes - 1) / PacketBytes) : 1;
            int worst = 0;
            for (int i = 0; i < packets; i++)
            {
                int tries = 0;
                for (; tries < 10 && LossFraction > 0 && _random.NextDouble() < LossFraction; tries++)
                {
                    if (unreliable) { Dropped++; return; }
                    Resent++;
                }
                if (tries > worst) worst = tries;
            }
            if (worst > 0) { delay += worst * RetransmitSeconds; Delayed++; }
            double due = sentAt + Math.Max(0, delay);
            if (sentAt < _stallUntil && due < _stallUntil) due = _stallUntil;   // sent while the line is stopped: out at its end
            if (!unreliable)
            {
                // Reliable means in order: nothing overtakes an earlier reliable message of the same connection that
                // is still on its way, from either lane (#345: a bulk save must not arrive before the priority Welcome
                // sent before it). Equal due times keep the order they were scheduled in (the insert below).
                double last;
                if (_lastDue.TryGetValue(connId, out last) && last > due) due = last;
                _lastDue[connId] = due;
            }
            Insert(new Pending { Due = due, Order = _order++, Conn = connId, Data = payload, Bulk = bulk });
        }

        void Insert(Pending item)
        {
            int at = _queue.Count;
            while (at > 0 && (_queue[at - 1].Due > item.Due || (_queue[at - 1].Due == item.Due && _queue[at - 1].Order > item.Order))) at--;
            _queue.Insert(at, item);
        }

        public void Poll()
        {
            double now = _clock();
            MaybeStall(now);
            PumpAll(now);
            int n = 0;
            while (n < _queue.Count && _queue[n].Due <= now) n++;
            if (n > 0)
            {
                List<Pending> due = _queue.GetRange(0, n);
                _queue.RemoveRange(0, n);
                var lanes = Inner as ISendLanes;
                foreach (Pending p in due)
                {
                    if (p.Bulk && lanes != null) lanes.SendBulk(p.Conn, p.Data);
                    else Inner.Send(p.Conn, p.Data);
                }
            }
            Inner.Poll();
        }

        /// <summary>
        /// Hands everything still held back (both lanes, in due order) to Inner now, ignoring the simulated delay.
        /// The goodbye before a Dispose uses it (issue #65): Dispose drops the queue, so a held goodbye never left.
        /// </summary>
        public void FlushAll()
        {
            foreach (KeyValuePair<int, Link> kv in _links)
            {
                Link l = kv.Value;
                if (l.Current != null) { Schedule(kv.Key, l.Current, true, 0); l.Current = null; }
                while (l.Priority.Count > 0) Schedule(kv.Key, l.Priority.Dequeue(), false, 0);
                while (l.Bulk.Count > 0) Schedule(kv.Key, l.Bulk.Dequeue(), true, 0);
                l.BulkBytes = 0; l.PriorityBytes = 0;
            }
            List<Pending> all = new List<Pending>(_queue);
            _queue.Clear();
            var lanes = Inner as ISendLanes;
            foreach (Pending p in all)
            {
                if (p.Bulk && lanes != null) lanes.SendBulk(p.Conn, p.Data);
                else Inner.Send(p.Conn, p.Data);
            }
        }

        public void Disconnect(int connId)
        {
            _queue.RemoveAll(p => p.Conn == connId);
            _lastDue.Remove(connId);
            _links.Remove(connId);
            _linkRates.Remove(connId);
            Inner.Disconnect(connId);
        }

        public void Dispose()
        {
            _queue.Clear();
            _links.Clear();
            Inner.Dispose();
        }
    }
}

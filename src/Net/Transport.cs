using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace KingmakerCoop.Net
{
    public enum NetEventKind { Connected, Disconnected, Data, Error, Info }

    public class NetEvent
    {
        public NetEventKind Kind;
        public int ConnId;
        public byte[] Data;
        public string Text;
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

    /// <summary>
    /// Small TCP transport. Each message is a 4-byte little-endian length followed by the payload.
    /// All socket work happens on background threads; the game thread only touches the event queue
    /// (TryDequeue) and the per-connection send queues (Send / Broadcast), so nothing here blocks a frame.
    /// </summary>
    public class Transport : ITransport
    {
        class Conn
        {
            public int Id;
            public TcpClient Client;
            public BlockingCollection<byte[]> Outbox = new BlockingCollection<byte[]>(new ConcurrentQueue<byte[]>());
            public int Closed;
            public volatile bool Writing;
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

        public void Listen(int port)
        {
            _listener = new TcpListener(IPAddress.Any, port);
            _listener.Start();
            StartThread("Coop accept", AcceptLoop);
        }

        /// <summary>Starts connecting in the background. A Connected or Error event follows.</summary>
        public void Connect(string host, int port)
        {
            StartThread("Coop connect", () =>
            {
                TcpClient client = null;
                try
                {
                    client = new TcpClient();
                    // Without a limit an unanswered connection can hang for over a minute (a firewall that drops it).
                    IAsyncResult pending = client.BeginConnect(host, port, null, null);
                    if (!pending.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(ConnectTimeoutSeconds)))
                    {
                        try { client.Close(); } catch { }
                        if (!_disposed) _events.Enqueue(new NetEvent { Kind = NetEventKind.Error, Text = "Could not connect to " + host + ":" + port + ": no answer in " + ConnectTimeoutSeconds + " s (timed out)" });
                        return;
                    }
                    client.EndConnect(pending);
                    Adopt(client);
                }
                catch (Exception ex)
                {
                    try { if (client != null) client.Close(); } catch { }
                    if (!_disposed) _events.Enqueue(new NetEvent { Kind = NetEventKind.Error, Text = "Could not connect to " + host + ":" + port + ": " + ex.Message });
                }
            });
        }

        public void Send(int connId, byte[] payload)
        {
            Conn c;
            if (_conns.TryGetValue(connId, out c) && c.Closed == 0)
            {
                try { c.Outbox.Add(payload); } catch (InvalidOperationException) { }
            }
        }

        public void Broadcast(byte[] payload, int exceptConnId = -1)
        {
            foreach (var kv in _conns)
                if (kv.Key != exceptConnId) Send(kv.Key, payload);
        }

        public void Disconnect(int connId)
        {
            Conn c;
            if (_conns.TryGetValue(connId, out c)) Close(c, true);
        }

        /// <summary>
        /// Waits (at most maxMilliseconds) until everything queued so far has been handed to the sockets, so a last
        /// message such as a goodbye is not cut off by Dispose. Blocks the calling thread; meant for leaving only.
        /// </summary>
        public void Flush(int maxMilliseconds)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int quiet = 0;
            while (clock.ElapsedMilliseconds < maxMilliseconds)
            {
                bool pending = false;
                foreach (var kv in _conns)
                    if (kv.Value.Closed == 0 && (kv.Value.Outbox.Count > 0 || kv.Value.Writing)) pending = true;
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
            foreach (var kv in _conns) Close(kv.Value, false);
        }

        void AcceptLoop()
        {
            while (!_disposed)
            {
                try { Adopt(_listener.AcceptTcpClient()); }
                catch (Exception ex)
                {
                    if (_disposed) return;
                    _events.Enqueue(new NetEvent { Kind = NetEventKind.Error, Text = "Accept failed: " + ex.Message });
                    Thread.Sleep(200);
                }
            }
        }

        void Adopt(TcpClient client)
        {
            if (_disposed) { client.Close(); return; }
            client.NoDelay = true;
            var c = new Conn { Id = Interlocked.Increment(ref _nextId), Client = client };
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
                var header = new byte[4];
                while (c.Closed == 0)
                {
                    if (!ReadExact(stream, header, 4)) break;
                    int len = BitConverter.ToInt32(header, 0);
                    if (len <= 0 || len > Protocol.MaxMessageBytes) break;
                    var body = new byte[len];
                    if (!ReadExact(stream, body, len)) break;
                    _events.Enqueue(new NetEvent { Kind = NetEventKind.Data, ConnId = c.Id, Data = body });
                }
            }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            catch (SocketException) { }
            Close(c, true);
        }

        void SendLoop(Conn c)
        {
            try
            {
                var stream = c.Client.GetStream();
                foreach (var payload in c.Outbox.GetConsumingEnumerable())
                {
                    c.Writing = true;
                    var header = BitConverter.GetBytes(payload.Length);
                    stream.Write(header, 0, 4);
                    stream.Write(payload, 0, payload.Length);
                    c.Writing = false;
                }
            }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            catch (SocketException) { }
            catch (InvalidOperationException) { }
            Close(c, true);
        }

        static bool ReadExact(Stream s, byte[] buf, int count)
        {
            int got = 0;
            while (got < count)
            {
                int n = s.Read(buf, got, count - got);
                if (n <= 0) return false;
                got += n;
            }
            return true;
        }

        void Close(Conn c, bool notify)
        {
            if (Interlocked.Exchange(ref c.Closed, 1) != 0) return;
            Conn removed;
            _conns.TryRemove(c.Id, out removed);
            try { c.Outbox.CompleteAdding(); } catch { }
            try { c.Client.Close(); } catch { }
            if (notify && !_disposed) _events.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = c.Id });
        }

        static void StartThread(string name, ThreadStart body)
        {
            var t = new Thread(body) { IsBackground = true, Name = name };
            t.Start();
        }
    }
    /// <summary>
    /// Test aid: wraps another transport and holds every outgoing message back for a simulated network delay, so the
    /// session can be tried as if over the internet. Latency is one way (wrap both ends for a round trip).
    /// Both real transports are reliable and ordered (TCP; Steam with k_EP2PSendReliable), so by default nothing is
    /// lost or reordered here either: a "lost" message is sent again after a retransmission delay, like the real
    /// thing, and every later message on that connection waits behind it. Only messages that Unreliable picks out
    /// (none, unless a test sets it) are really dropped or reordered.
    /// Not thread-safe: Send, Poll and Disconnect come from one thread (the game thread), as with the real transports.
    /// </summary>
    public class LagTransport : ITransport
    {
        public readonly ITransport Inner;
        public readonly double LatencySeconds, JitterSeconds, LossFraction;
        /// <summary>Messages this picks out may be dropped or overtaken; null (the default) = everything is reliable.</summary>
        public Func<byte[], bool> Unreliable;
        /// <summary>How long a lost reliable message takes to be sent again.</summary>
        public double RetransmitSeconds;
        public int Sent, Resent, Dropped;

        class Pending { public double Due; public long Order; public int Conn; public byte[] Data; }
        readonly List<Pending> _queue = new List<Pending>();
        readonly Dictionary<int, double> _lastDue = new Dictionary<int, double>();
        readonly Func<double> _clock;
        readonly Random _random;
        long _order;

        public LagTransport(ITransport inner, double latencySeconds, double jitterSeconds, double lossFraction, Func<double> clock = null, int seed = 0)
        {
            Inner = inner;
            LatencySeconds = Math.Max(0, latencySeconds);
            JitterSeconds = Math.Max(0, Math.Min(jitterSeconds, LatencySeconds));
            LossFraction = Math.Max(0, Math.Min(lossFraction, 0.9));
            RetransmitSeconds = Math.Max(0.2, 2 * LatencySeconds);
            if (clock == null) { var watch = System.Diagnostics.Stopwatch.StartNew(); clock = () => watch.Elapsed.TotalSeconds; }
            _clock = clock;
            _random = seed == 0 ? new Random() : new Random(seed);
        }

        /// <summary>
        /// Reads "latency_ms jitter_ms loss_percent" (spaces, tabs or new lines between; decimals with a point).
        /// Missing numbers count as 0. False if the text holds no valid first number.
        /// </summary>
        public static bool TryParseSettings(string text, out double latencyMs, out double jitterMs, out double lossPercent)
        {
            latencyMs = jitterMs = lossPercent = 0;
            if (text == null) return false;
            text = text.Replace("\uFEFF", "");   // a byte-order mark left by some editors
            string[] parts = text.Split(new[] { ' ', '\t', '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            var numbers = new List<double>();
            foreach (string part in parts)
            {
                if (part.StartsWith("#")) break;
                double v;
                if (!double.TryParse(part, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) || v < 0 || double.IsNaN(v) || double.IsInfinity(v)) return false;
                numbers.Add(v);
                if (numbers.Count == 3) break;
            }
            if (numbers.Count == 0) return false;
            latencyMs = numbers[0];
            if (numbers.Count > 1) jitterMs = numbers[1];
            if (numbers.Count > 2) lossPercent = numbers[2];
            return true;
        }

        public string Describe()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return (LatencySeconds * 1000).ToString("0", inv) + " ms +/- " + (JitterSeconds * 1000).ToString("0", inv) + " ms one way, " +
                   (LossFraction * 100).ToString("0.#", inv) + "% of packets lost and sent again after " + (RetransmitSeconds * 1000).ToString("0", inv) + " ms";
        }

        public int ConnectionCount { get { return Inner.ConnectionCount; } }
        /// <summary>Messages still held back.</summary>
        public int Waiting { get { return _queue.Count; } }

        public bool TryDequeue(out NetEvent e) { return Inner.TryDequeue(out e); }

        public void Send(int connId, byte[] payload)
        {
            Sent++;
            double now = _clock();
            double delay = LatencySeconds + (_random.NextDouble() * 2 - 1) * JitterSeconds;
            bool unreliable = Unreliable != null && Unreliable(payload);
            for (int tries = 0; tries < 10 && LossFraction > 0 && _random.NextDouble() < LossFraction; tries++)
            {
                if (unreliable) { Dropped++; return; }
                delay += RetransmitSeconds;
                Resent++;
            }
            double due = now + Math.Max(0, delay);
            if (!unreliable)
            {
                // Reliable means in order: nothing overtakes a message that is still on its way.
                double last;
                if (_lastDue.TryGetValue(connId, out last) && last > due) due = last;
                _lastDue[connId] = due;
            }
            var item = new Pending { Due = due, Order = _order++, Conn = connId, Data = payload };
            int at = _queue.Count;
            while (at > 0 && _queue[at - 1].Due > due) at--;
            _queue.Insert(at, item);
        }

        public void Poll()
        {
            double now = _clock();
            int n = 0;
            while (n < _queue.Count && _queue[n].Due <= now) n++;
            if (n > 0)
            {
                List<Pending> due = _queue.GetRange(0, n);
                _queue.RemoveRange(0, n);
                foreach (Pending p in due) Inner.Send(p.Conn, p.Data);
            }
            Inner.Poll();
        }

        public void Disconnect(int connId)
        {
            _queue.RemoveAll(p => p.Conn == connId);
            _lastDue.Remove(connId);
            Inner.Disconnect(connId);
        }

        public void Dispose()
        {
            _queue.Clear();
            Inner.Dispose();
        }
    }
}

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
                try
                {
                    var client = new TcpClient();
                    client.Connect(host, port);
                    Adopt(client);
                }
                catch (Exception ex)
                {
                    if (!_disposed) _events.Enqueue(new NetEvent { Kind = NetEventKind.Error, Text = "Could not connect: " + ex.Message });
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
            _events.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = c.Id });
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
}

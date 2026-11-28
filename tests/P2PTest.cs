// Checks the Steam lobby transport against a fake Steam that copies the rules the mod relies on.
// Not part of the mod. Build together with LoopbackTest.cs (it reuses FakeGame).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using KingmakerCoop;
using KingmakerCoop.Net;

class FakeSteamHub
{
    public Dictionary<ulong, FakeSteam> Users = new Dictionary<ulong, FakeSteam>();
    public Dictionary<ulong, List<ulong>> Lobbies = new Dictionary<ulong, List<ulong>>();
    public Dictionary<ulong, Dictionary<string, string>> Data = new Dictionary<ulong, Dictionary<string, string>>();
    public ulong NextLobby = 5000;
    public bool FailCreate;
    public int MaxPacket = 250 * 1024;    // real Steam refuses reliable sends over 1 MB; smaller here to force splitting
    public int FailEvery = 0;             // every Nth send says "not now"
    public int Sends;
}

class FakeSteam : IP2PBackend
{
    readonly FakeSteamHub _hub;
    public ulong Id;
    public HashSet<ulong> Accepted = new HashSet<ulong>();
    public Queue<KeyValuePair<ulong, byte[]>> Inbox = new Queue<KeyValuePair<ulong, byte[]>>();
    public List<KeyValuePair<ulong, byte[]>> Held = new List<KeyValuePair<ulong, byte[]>>();   // from people not yet accepted
    public List<ulong> Invited = new List<ulong>();
    public string Presence = "";
    ulong _result;

    public FakeSteam(FakeSteamHub hub, ulong id) { _hub = hub; Id = id; hub.Users[id] = this; }
    public ulong MyId { get { return Id; } }
    public void Pump() { }
    public void CreateLobby(int max)
    {
        if (_hub.FailCreate) { _result = 1; return; }
        ulong id = _hub.NextLobby++; _hub.Lobbies[id] = new List<ulong> { Id }; _hub.Data[id] = new Dictionary<string, string>(); _result = id;
    }
    public void JoinLobby(ulong lobby)
    {
        List<ulong> members;
        if (!_hub.Lobbies.TryGetValue(lobby, out members)) { _result = 1; return; }
        if (!members.Contains(Id)) members.Add(Id);
        _result = lobby;
    }
    public ulong LobbyResult { get { return _result; } }
    public void LeaveLobby(ulong lobby) { List<ulong> m; if (_hub.Lobbies.TryGetValue(lobby, out m)) m.Remove(Id); }
    public ulong LobbyOwner(ulong lobby) { return _hub.Lobbies[lobby].FirstOrDefault(); }
    public List<ulong> LobbyMembers(ulong lobby) { List<ulong> m; return _hub.Lobbies.TryGetValue(lobby, out m) ? new List<ulong>(m) : new List<ulong>(); }
    public void SetLobbyData(ulong lobby, string k, string v) { _hub.Data[lobby][k] = v; }
    public string GetLobbyData(ulong lobby, string k) { string v; return _hub.Data.ContainsKey(lobby) && _hub.Data[lobby].TryGetValue(k, out v) ? v : ""; }
    public bool Send(ulong to, byte[] data)
    {
        _hub.Sends++;
        if (data.Length > _hub.MaxPacket) return false;
        if (_hub.FailEvery > 0 && _hub.Sends % _hub.FailEvery == 0) return false;
        FakeSteam dest;
        if (!_hub.Users.TryGetValue(to, out dest)) return true;
        Accepted.Add(to);   // sending to someone accepts them
        var item = new KeyValuePair<ulong, byte[]>(Id, (byte[])data.Clone());
        if (dest.Accepted.Contains(Id)) dest.Inbox.Enqueue(item); else dest.Held.Add(item);
        return true;
    }
    public bool TryRead(out ulong from, out byte[] data)
    {
        from = 0; data = null;
        if (Inbox.Count == 0) return false;
        var item = Inbox.Dequeue(); from = item.Key; data = item.Value; return true;
    }
    public void Accept(ulong user)
    {
        Accepted.Add(user);
        foreach (var held in Held.Where(h => h.Key == user).ToList()) { Inbox.Enqueue(held); Held.Remove(held); }
    }
    public void Close(ulong user) { Accepted.Remove(user); }
    public void SetJoinable(ulong lobby) { Presence = "+connect_lobby " + lobby; }
    public void OpenInviteDialog(ulong lobby) { }
    public List<KeyValuePair<ulong, string>> OnlineFriends() { return _hub.Users.Keys.Where(k => k != Id).Select(k => new KeyValuePair<ulong, string>(k, "friend" + k)).ToList(); }
    public bool Invite(ulong lobby, ulong friend) { Invited.Add(friend); return true; }
}

static class P2PTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) failed++; }
    static void Pump(params Session[] s) { for (int i = 0; i < 260; i++) { foreach (var x in s) x.Update(0.02f); Thread.Sleep(10); } }

    public static int Run()
    {
        ulong sample = 0x0186000012345678UL;
        string code = P2PTransport.LobbyCode(sample);
        Check(code.Length == 8 && code[3] == '-' && P2PTransport.ParseLobbyCode(code) == sample && P2PTransport.ParseLobbyCode(" " + code.ToLowerInvariant().Replace("-", " ") + " ") == sample,
            "a lobby id becomes a short join code and back (" + code + ")");
        Check(P2PTransport.ParseLobbyCode(sample.ToString()) == sample && P2PTransport.ParseLobbyCode("hello!") == 0 && P2PTransport.ParseLobbyCode("") == 0
            && P2PTransport.LobbyCode(12345UL) == "12345", "full lobby numbers still work; nonsense is refused");
        Check(P2PTransport.ParseLobbyCode(P2PTransport.LobbyCode(0x01860000FFFFFFFFUL)) == 0x01860000FFFFFFFFUL, "the largest code reads back");
        var hub = new FakeSteamHub();
        var hs = new FakeSteam(hub, 1); var as_ = new FakeSteam(hub, 2); var bs = new FakeSteam(hub, 3); var stranger = new FakeSteam(hub, 9);
        var hg = new FakeGame("p2p-host"); var ag = new FakeGame("p2p-a"); var bg = new FakeGame("p2p-b");
        var host = new Session(hg); var a = new Session(ag); var b = new Session(bg);
        host.AutoSendSaves = false;

        var ht = P2PTransport.Host(hs, "TestMod");
        host.StartHost(ht, "Hosty", "Opening a Steam lobby...");
        Pump(host);
        Check(ht.LobbyReady && host.Status.Contains("Hosting through Steam") && hs.Presence.Contains(ht.LobbyId.ToString()), "host opens a lobby and becomes joinable (" + host.Status + ")");
        Check(ht.OnlineFriends().Count == 3 && ht.Invite(2) && hs.Invited.Contains(2UL), "host can invite a friend directly, without the overlay");

        a.Join(P2PTransport.Join(as_, ht.LobbyId, "TestMod"), "Alice", "Joining through Steam...");
        b.Join(P2PTransport.Join(bs, ht.LobbyId, "TestMod"), "Bob", "Joining through Steam...");
        Pump(host, a, b);
        Check(a.Status == "Joined" && b.Status == "Joined" && host.Players.Count == 3, "friends join through the lobby (" + a.Status + " / " + b.Status + ")");

        // someone who is not in the lobby knocks
        stranger.Send(1, new byte[] { 0, 1, 0, 0, 0 }); Pump(host, a, b);
        Check(host.Players.Count == 3 && stranger.Inbox.Count == 0, "a Steam user outside the lobby is ignored");

        // orders flow, in order, even when Steam says "not now" on every third send
        hub.FailEvery = 3;
        host.Assign("u-amiri", a.LocalId); Pump(host, a, b);
        for (int i = 0; i < 20; i++) a.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true, X = i });
        Pump(host, a, b);
        var xs = hg.Executed.Select(order => (int)order.X).ToList();
        Check(xs.Count == 20 && xs.SequenceEqual(Enumerable.Range(0, 20)) && bg.Executed.Count == 20, "orders arrive complete and in order despite refused sends (" + xs.Count + ")");
        hub.FailEvery = 0;

        // a save bigger than one Steam packet is split and rejoined
        var rng = new Random(11); var save = new byte[700 * 1024 + 321]; rng.NextBytes(save);
        File.WriteAllBytes(Path.Combine(hg.SaveFolder, "Big.zks"), save);
        ag.OtherMods = hg.OtherMods;
        host.SendLatestSave(); Pump(host, a, b); Pump(host, a, b);
        Check(ag.LoadedBytes != null && ag.LoadedBytes.SequenceEqual(save) && bg.LoadedBytes != null && bg.LoadedBytes.SequenceEqual(save), "a large save crosses Steam intact");

        // B's game restarts and rejoins with the same Steam account
        int before = bg.Executed.Count;
        var b2g = new FakeGame("p2p-b2"); var b2 = new Session(b2g);
        b.Stop();                                              // old run goes away (its goodbye may or may not arrive)
        b2.Join(P2PTransport.Join(bs, ht.LobbyId, "TestMod"), "Bob", "Joining through Steam...");
        Pump(host, a, b2);
        Check(b2.Status == "Joined" && host.Players.Count == 3 && host.Players.Count(p => p.Name == "Bob") == 1, "a restarted game rejoins under the same Steam account, replacing the old connection");
        host.OnLocalCommand("u-main", new CommandMsg { UnitId = "u-main", Kind = CommandKind.Attack, TargetUnitId = "wolf" }); Pump(host, a, b2);
        Check(b2g.Executed.Count == 1 && bg.Executed.Count == before, "the new run gets orders, the old run gets nothing more");

        // A drops out of the lobby without saying goodbye
        hub.Lobbies[ht.LobbyId].Remove(2); Pump(host, b2);
        Check(host.Players.Count == 2 && host.OwnerOf("u-amiri") == Session.HostId, "a player who vanishes from the lobby is dropped and their character returns to the host");

        // wrong kind of lobby, and no lobby at all
        ulong other = hub.NextLobby++; hub.Lobbies[other] = new List<ulong> { 9 }; hub.Data[other] = new Dictionary<string, string> { { "mod", "SomethingElse" } };
        var c = new Session(new FakeGame("p2p-c")); c.Join(P2PTransport.Join(new FakeSteam(hub, 4), other, "TestMod"), "Carol", "Joining..."); Pump(c);
        Check(c.Mode == SessionMode.Offline && c.Status.Contains("not a game of this mod"), "a lobby from another mod is refused (" + c.Status + ")");
        var d = new Session(new FakeGame("p2p-d")); d.Join(P2PTransport.Join(new FakeSteam(hub, 5), 424242, "TestMod"), "Dan", "Joining..."); Pump(d);
        Check(d.Mode == SessionMode.Offline && d.Status.Contains("refused the lobby"), "a closed lobby is reported (" + d.Status + ")");
        hub.FailCreate = true;
        var e = new Session(new FakeGame("p2p-e")); e.StartHost(P2PTransport.Host(new FakeSteam(hub, 6), "TestMod"), "Eve", "Opening..."); Pump(e);
        Check(e.Mode == SessionMode.Offline && e.Status.Contains("could not create"), "failing to create a lobby is reported (" + e.Status + ")");

        // host leaves
        host.Stop(); Pump(b2);
        Check(b2.Mode == SessionMode.Offline && !hub.Lobbies[ht.LobbyId].Contains(1), "host leaving closes the session and leaves the lobby");

        Console.WriteLine(failed == 0 ? "P2P ALL PASSED" : "P2P " + failed + " FAILED");
        return failed;
    }
}

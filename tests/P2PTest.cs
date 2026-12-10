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
    /// <summary>#327: lobbies are public, so a lobby search (FindByHost) sees them; friends-only ones are never found.</summary>
    public bool PublicLobbies;

    /// <summary>#327: what Steam's lobby search by the host-id lobby data answers (the newest such lobby, 0 when none or not public).</summary>
    public ulong FindByHost(ulong host, string modTag)
    {
        if (!PublicLobbies) return 0;
        string want = host.ToString();
        ulong found = 0;
        foreach (var kv in Data)
        {
            string h, m;
            if (kv.Value.TryGetValue("hostid", out h) && h == want && (!kv.Value.TryGetValue("mod", out m) || m == modTag) && kv.Key > found) found = kv.Key;
        }
        return found;
    }

    /// <summary>
    /// Steam takes a member out of a lobby (they left, or their connection was lost: #256). As on real Steam, the
    /// owner's leaving hands the lobby to the next member, and the last member's leaving deletes it.
    /// </summary>
    public void Remove(ulong lobby, ulong user)
    {
        List<ulong> m;
        if (!Lobbies.TryGetValue(lobby, out m)) return;
        m.Remove(user);
        if (m.Count == 0) { Lobbies.Remove(lobby); Data.Remove(lobby); }
    }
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
    public void LeaveLobby(ulong lobby) { _hub.Remove(lobby, Id); Presence = ""; }   // real Steam: SteamBackend.LeaveLobby clears the presence too
    // Real Steam's rules (ISteamMatchmaking, issue #256): only a member sees a lobby's members and owner; a non-member
    // gets an empty list and owner 0. The owner is the first member left, so ownership moves when the owner leaves.
    bool Member(ulong lobby, out List<ulong> m) { return _hub.Lobbies.TryGetValue(lobby, out m) && m.Contains(Id); }
    public ulong LobbyOwner(ulong lobby) { List<ulong> m; return Member(lobby, out m) ? m[0] : 0; }
    public List<ulong> LobbyMembers(ulong lobby) { List<ulong> m; return Member(lobby, out m) ? new List<ulong>(m) : new List<ulong>(); }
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
    static void Pump(params Session[] s) { for (int i = 0; i < 260; i++) { foreach (var x in s) x.Update(0.02f); TW.Nap(10); } }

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
        Check(((P2PTransport)a.Net).HostSteamId == 1, "a joined client knows the host's Steam id (for rejoining a host with a new lobby)");

        // someone who is not in the lobby knocks
        stranger.Send(1, new byte[] { 0, 1, 0, 0, 0 }); Pump(host, a, b);
        Check(host.Players.Count == 3 && stranger.Inbox.Count == 0, "a Steam user outside the lobby is ignored");
        // #342: even when Steam has a session open with that user (a former member, a session accepted elsewhere), the
        // transport itself does not let someone outside the lobby connect
        hs.Accept(9); stranger.Send(1, new byte[] { 0, 2, 0, 0, 0 }); Pump(host, a, b);
        Check(host.Players.Count == 3 && stranger.Inbox.Count == 0, "#342: a Steam user outside the lobby with an open session is not answered (" + stranger.Inbox.Count + " packets back)");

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
        // #342: packets of an earlier run of a game are not read, on either side. The test writes them by hand: kind 2
        // (data), the run, then a message.
        Func<uint, byte[], byte[]> frame = (run, msg) => new byte[] { 2 }.Concat(BitConverter.GetBytes(run)).Concat(msg).ToArray();
        Func<int, byte[]> oldOrder = x => Protocol.Encode(new Message { Type = MsgType.Command, Command = new CommandMsg { UnitId = "u-linzi", Kind = CommandKind.Move, HasPoint = true, X = x } });
        host.Assign("u-linzi", b2.LocalId); Pump(host, a, b2);
        bs.Send(1, frame(12345, oldOrder(901))); Pump(host, a, b2);   // Bob's old run, after the new one joined
        Check(!hg.Executed.Any(o => o.X == 901), "#342: the host does not read a packet from an earlier run of a player's game");
        hs.Send(2, frame(12345, oldOrder(902))); Pump(host, a, b2);   // the host's packet for a run of Alice's game that is not this one
        Check(!ag.Executed.Any(o => o.X == 902), "#342: a client does not read a packet meant for another run of its game");

        // A drops out of the lobby without saying goodbye
        hub.Remove(ht.LobbyId, 2); Pump(host, b2);
        Check(host.Players.Count == 2 && host.OwnerOf("u-amiri") == Session.HostId && host.LeaveNotice.Contains("Alice left the session") && host.LeaveNotice.Contains("Amiri"), "a player who vanishes from the lobby is dropped and their character returns to the host, with a notice (" + host.LeaveNotice + ")");

        // wrong kind of lobby, and no lobby at all
        ulong other = hub.NextLobby++; hub.Lobbies[other] = new List<ulong> { 9 }; hub.Data[other] = new Dictionary<string, string> { { "mod", "SomethingElse" } };
        var c = new Session(new FakeGame("p2p-c")); c.Join(P2PTransport.Join(new FakeSteam(hub, 4), other, "TestMod"), "Carol", "Joining..."); Pump(c);
        Check(c.Mode == SessionMode.Offline && c.Status.Contains("not a game of this mod"), "a lobby from another mod is refused (" + c.Status + ")");
        var d = new Session(new FakeGame("p2p-d")); d.Join(P2PTransport.Join(new FakeSteam(hub, 5), 424242, "TestMod"), "Dan", "Joining..."); Pump(d);
        Check(d.Mode == SessionMode.Offline && d.Status.Contains("refused the lobby"), "a closed lobby is reported (" + d.Status + ")");
        // issue #121: the lobby carries the host's mod version; a joiner with another one is told before contacting the host
        {
            Check(P2PTransport.LobbyRefusal("0.8.2", 17, "0.8.2", "17", "0") == null && P2PTransport.LobbyRefusal("0.8.1", 17, "", "", "") == null && P2PTransport.LobbyRefusal("0.8.1", 17, "", "17", "") == null
                && P2PTransport.LobbyRefusal("", 17, "0.8.2", "17", "0") == null && P2PTransport.LobbyRefusal("0.8.1", 17, "0.8.2", "17", "1") == null && P2PTransport.LobbyRefusal("0.8.1", 17, "0.8.2", "nonsense", "1") == null,
                "lobby: the same version, an older host without the data, an unknown own version and an allowing host refuse nobody");
            string r1 = P2PTransport.LobbyRefusal("0.8.1", 17, "0.8.2", "17", "0"), r2 = P2PTransport.LobbyRefusal("0.5.0", 16, "0.8.2", "17", "1"), r3 = P2PTransport.LobbyRefusal("0.9.0", 18, "", "17", "");
            Check(r1 == Protocol.ModVersionRefusalText("0.8.2", "0.8.1") && r1.StartsWith("the host runs co-op mod 0.8.2, you run 0.8.1: install the same version"), "lobby: another version is refused in the host's own words (" + r1 + ")");
            Check(r2 != null && r2.Contains("co-op mod 0.8.2 (protocol 17)") && r2.Contains("is 0.5.0 (protocol 16), an older build") && r2.Contains("install the same zip") && r3 != null && r3.Contains("a newer build") && r3.StartsWith("the host runs co-op mod (protocol 17)"),
                "lobby: another protocol is refused even when the host lets other versions in (" + r2 + ")");

            var hub2 = new FakeSteamHub();
            var vhs = new FakeSteam(hub2, 1);
            var vhg = new FakeGame("p2p-vh") { ModVersion = "0.8.2" };
            var vhost = new Session(vhg) { AutoSendSaves = false };
            var vht = P2PTransport.Host(vhs, "TestMod", vhg.ModVersion, vhost.AllowOtherModVersions);
            vhost.StartHost(vht, "Hosty", "Opening..."); Pump(vhost);
            Check(vhs.GetLobbyData(vht.LobbyId, "modversion") == "0.8.2" && vhs.GetLobbyData(vht.LobbyId, "othermods") == "0" && vhs.GetLobbyData(vht.LobbyId, "protocol") == Protocol.Version.ToString(), "lobby: the host writes its mod version, protocol and 'other versions not allowed'");

            var vg1 = new FakeGame("p2p-v1") { ModVersion = "0.8.1" };
            var v1 = new Session(vg1);
            int sendsBefore = hub2.Sends, heldBefore = vhs.Held.Count + vhs.Inbox.Count;
            v1.Join(P2PTransport.Join(new FakeSteam(hub2, 2), vht.LobbyId, "TestMod", vg1.ModVersion), "Val", "Joining..."); Pump(v1);
            Check(v1.Mode == SessionMode.Offline && v1.Status.Contains("Not joined: the host runs co-op mod 0.8.2, you run 0.8.1") && v1.Status.Contains("install the same version"), "lobby: a joiner with another version is told at the lobby (" + v1.Status + ")");
            Check(hub2.Sends == sendsBefore && vhs.Held.Count + vhs.Inbox.Count == heldBefore, "lobby: and nothing was sent to the host (" + (hub2.Sends - sendsBefore) + " packets)");
            Pump(vhost);
            Check(vhost.Players.Count == 1 && vhost.Warnings.Count == 0 && !hub2.Lobbies[vht.LobbyId].Contains(2UL), "lobby: the host never hears of that joiner, and the joiner left the lobby");

            // the host ticks "let another version join" while hosting: the lobby data follows, and the same joiner gets in
            vhost.AllowOtherModVersions = true; vht.SetAllowOtherVersions(true);
            Check(vhs.GetLobbyData(vht.LobbyId, "othermods") == "1", "lobby: the tick box reaches the lobby data while hosting");
            var v2 = new Session(vg1);
            v2.Join(P2PTransport.Join(new FakeSteam(hub2, 3), vht.LobbyId, "TestMod", vg1.ModVersion), "Val", "Joining..."); Pump(vhost, v2);
            Check(v2.Status == "Joined" && vhost.Players.Count == 2 && v2.MixedVersions, "lobby: with other versions allowed the joiner gets in and is told the versions differ (" + v2.Status + ")");
            vht.SetAllowOtherVersions(false);
            Check(vhs.GetLobbyData(vht.LobbyId, "othermods") == "0", "lobby: unticking is written too");
            v2.Stop(); Pump(vhost);

            // #121 (PR #180) with the automatic reconnect: a refusal read from the lobby is as final as the host's own Reject (#228)
            vhost.AllowOtherModVersions = true; vht.SetAllowOtherVersions(true);
            var v2b = new Session(vg1);
            Func<ITransport> again = () => P2PTransport.Join(new FakeSteam(hub2, 3), vht.LobbyId, "TestMod", vg1.ModVersion);
            v2b.Join(again(), "Val", "Joining...", again, "the host"); Pump(vhost, v2b);
            v2b.Leave(""); Pump(vhost);
            vhost.AllowOtherModVersions = false; vht.SetAllowOtherVersions(false);   // e.g. the host restarted its game: the tick box starts off
            v2b.Rejoin(); Pump(vhost, v2b); Pump(vhost, v2b); Pump(vhost, v2b);
            Check(!v2b.Rejoining && v2b.RejoinAttempts == 1 && v2b.Status.Contains("install the same version"), "lobby: a reconnect refused at the lobby for its version stops trying and keeps the reason on screen (rejoining " + v2b.Rejoining + ", attempts " + v2b.RejoinAttempts + ", status '" + v2b.Status + "')");
            Check(v2b.Mode == SessionMode.Offline && v2b.LeaveNotice.Contains("Stopped trying to reconnect") && v2b.LeaveNotice.Contains("install the same version") && v2b.Warnings.Any(w => w.Contains("install the same version")), "lobby: the leave notice says the reconnecting ended and why (" + v2b.LeaveNotice + ")");
            Check(v2b.CanRejoin, "lobby: Rejoin can still be pressed once a person has changed something");
            vhost.AllowOtherModVersions = true; vht.SetAllowOtherVersions(true);
            v2b.Rejoin(); Pump(vhost, v2b);
            Check(v2b.Status == "Joined" && !v2b.Rejoining && vhost.Players.Count == 2, "lobby: after the host ticks the box again, Rejoin gets the player in (" + v2b.Status + ")");
            v2b.StopRejoining(); v2b.Stop(); Pump(vhost);
            vhost.AllowOtherModVersions = false; vht.SetAllowOtherVersions(false);

            // an older host: its lobby has no version data; the joiner goes on and the host's own check answers
            hub2.Data[vht.LobbyId].Remove("modversion"); hub2.Data[vht.LobbyId].Remove("othermods"); hub2.Data[vht.LobbyId].Remove("protocol");
            vhost.AllowOtherModVersions = false;
            var v3 = new Session(vg1);
            v3.Join(P2PTransport.Join(new FakeSteam(hub2, 4), vht.LobbyId, "TestMod", vg1.ModVersion), "Val", "Joining..."); Pump(vhost, v3);
            Check(v3.Mode == SessionMode.Offline && v3.Status.Contains("the host runs co-op mod 0.8.2, you run 0.8.1") && !v3.Status.Contains("Not joined:"), "lobby: without lobby data the joiner contacts the host, which refuses as before (" + v3.Status + ")");
            var vg4 = new FakeGame("p2p-v4") { ModVersion = "0.8.2" };
            var v4 = new Session(vg4);
            v4.Join(P2PTransport.Join(new FakeSteam(hub2, 5), vht.LobbyId, "TestMod", vg4.ModVersion), "Sam", "Joining..."); Pump(vhost, v4);
            Check(v4.Status == "Joined", "lobby: an older host's lobby without the data is joined as before (" + v4.Status + ")");
            // a lobby whose protocol differs
            hub2.Data[vht.LobbyId]["protocol"] = (Protocol.Version + 1).ToString(); hub2.Data[vht.LobbyId]["modversion"] = "0.9.9";
            var v5 = new Session(vg4);
            v5.Join(P2PTransport.Join(new FakeSteam(hub2, 6), vht.LobbyId, "TestMod", vg4.ModVersion), "Pat", "Joining..."); Pump(v5);
            Check(v5.Mode == SessionMode.Offline && v5.Status.Contains("Not joined: the host runs co-op mod 0.9.9 (protocol " + (Protocol.Version + 1) + ")") && v5.Status.Contains("an older build"), "lobby: another protocol in the lobby data is said at the lobby (" + v5.Status + ")");
            v4.Stop(); vhost.Stop();
        }
        hub.FailCreate = true;
        var e = new Session(new FakeGame("p2p-e")); e.StartHost(P2PTransport.Host(new FakeSteam(hub, 6), "TestMod"), "Eve", "Opening..."); Pump(e);
        Check(e.Mode == SessionMode.Offline && e.Status.Contains("could not create"), "failing to create a lobby is reported (" + e.Status + ")");

        // host leaves
        host.Stop(); Pump(b2);
        Check(b2.Mode == SessionMode.Offline && !(hub.Lobbies.ContainsKey(ht.LobbyId) && hub.Lobbies[ht.LobbyId].Contains(1)) && b2.LeaveNotice.StartsWith("The host left the session") && !b2.Rejoining, "host leaving closes the session and leaves the lobby; its goodbye arrives before Steam's (" + b2.LeaveNotice + ")");

        Console.WriteLine(failed == 0 ? "P2P ALL PASSED" : "P2P " + failed + " FAILED");
        return failed;
    }

    /// <summary>The lobby-owner, search, version and join-ask checks. They were the end of Run(); they are their own suite (P2PLobbyTest) so
    /// that CI can put them on another shard: P2PTest alone was ten minutes there, the longest piece of the whole run.</summary>
    public static int RunLobby()
    {
        failed = 0;
        LobbyOwnerMoves();
        SearchFallback();   // #327
        ModVersions();
        JoinAsks();
        Console.WriteLine(failed == 0 ? "P2P lobby ALL PASSED" : "P2P lobby " + failed + " FAILED");
        return failed;
    }

    // ---------------------------------------------------------------- issues #256 and #257: the lobby's owner is not always the host
    static void PumpUntil(Func<bool> done, int rounds, params Session[] s) { for (int i = 0; i < rounds && !done(); i++) Pump(s); }

    /// <summary>The lobby a user's "Join Game" presence names (what SteamBackend.FriendLobby reads), 0 if none.</summary>
    static ulong PresenceLobby(FakeSteamHub hub, ulong user)
    {
        FakeSteam u; ulong lobby;
        if (!hub.Users.TryGetValue(user, out u) || !u.Presence.StartsWith("+connect_lobby ")) return 0;
        return ulong.TryParse(u.Presence.Substring(15), out lobby) ? lobby : 0;
    }

    static Session Rejoiner(FakeSteamHub hub, FakeSteam me, ulong lobby, string name, out P2PRejoin rejoin)
    {
        var s = new Session(new FakeGame("p2p-own-" + name)) { RejoinFirstSeconds = 0.5, RejoinEverySeconds = 2 };
        var r = new P2PRejoin(() => me, id => PresenceLobby(hub, id), "TestMod", "", lobby);
        rejoin = r;
        s.Join(r.First(), name, "Joining...", r.Next, "the Steam lobby " + lobby);
        return s;
    }

    /// <summary>#327: a reconnect that cannot read the host's presence finds its new public lobby by a lobby search.</summary>
    static void SearchFallback()
    {
        var hub = new FakeSteamHub { PublicLobbies = true };
        var hs = new FakeSteam(hub, 41); var js = new FakeSteam(hub, 42);
        var host = P2PTransport.Host(hs, "TestMod"); host.Poll();
        ulong first = host.LobbyId;
        Check(hub.Data[first]["hostid"] == "41", "#327: the host's lobby carries its Steam id (" + hub.Data[first]["hostid"] + ")");
        hs.CreateLobby(8); ulong second = hs.LobbyResult; hub.Data[second]["mod"] = "TestMod"; hub.Data[second]["hostid"] = "41";   // the lobby the host opened after losing the first
        int searches = 0;
        var r = new P2PRejoin(() => js, id => 0UL, "TestMod", "", first) { SearchLobby = (h, tag) => { searches++; return hub.FindByHost(h, tag); } };
        var t1 = r.First();
        for (int i = 0; i < 400 && t1.HostSteamId == 0; i++) { t1.Poll(); host.Poll(); TW.Nap(20); t1.Poll(); }
        // the host's id is known once it answered; a reconnect without its presence searches and goes to the newer lobby
        var n1 = r.Next();
        Check(r.Host == 41 && r.Lobby == second && r.FoundBy == "search" && searches == 1, "#327: no presence: the reconnect's lobby search finds the host's new lobby (" + r.Lobby + ", by " + r.FoundBy + ", " + searches + " searches)");
        n1.Dispose(); t1.Dispose();
        var friends = new P2PRejoin(() => js, id => second, "TestMod", "", first) { SearchLobby = (h, tag) => { searches++; return 0UL; } };
        var t2 = friends.First();
        for (int i = 0; i < 400 && t2.HostSteamId == 0; i++) { t2.Poll(); host.Poll(); TW.Nap(20); t2.Poll(); }
        var n2 = friends.Next();
        n2.Dispose(); t2.Dispose();
        Check(friends.Lobby == second && friends.FoundBy == "presence" && searches == 1, "#327: when the presence names another lobby, no search is needed (" + friends.FoundBy + ")");
        hub.PublicLobbies = false;
        var priv = new P2PRejoin(() => js, id => 0UL, "TestMod", "", first) { SearchLobby = (h, tag) => hub.FindByHost(h, tag) };
        var t3 = priv.First();
        for (int i = 0; i < 400 && t3.HostSteamId == 0; i++) { t3.Poll(); host.Poll(); TW.Nap(20); t3.Poll(); }
        var n3 = priv.Next();
        n3.Dispose(); t3.Dispose();
        Check(priv.Lobby == first && priv.FoundBy == "last", "#327: a friends-only lobby is not found by a search: the reconnect tries the last lobby, as before (" + priv.FoundBy + ")");
        var off = new P2PRejoin(() => js, id => 0UL, "TestMod", "", first) { SearchLobby = (h, tag) => { searches++; return second; }, SearchEnabled = () => false };
        var t4 = off.First();
        for (int i = 0; i < 400 && t4.HostSteamId == 0; i++) { t4.Poll(); host.Poll(); TW.Nap(20); t4.Poll(); }
        int before = searches; var n4 = off.Next(); n4.Dispose(); t4.Dispose();
        Check(off.Lobby == first && off.FoundBy == "last" && searches == before, "#327: switch lobbysearch off: no search is made (" + off.FoundBy + ")");
        var info = FeatureSwitches.Find(FeatureSwitches.LobbySearch);
        Check(info != null && info.Name == "lobbysearch" && info.Side == "client", "#327: the switch 'lobbysearch' exists");
        host.Dispose();
    }

    static void LobbyOwnerMoves()
    {
        // The fake follows real Steam: a non-member sees no members and no owner; the owner's leaving moves ownership.
        {
            var hub = new FakeSteamHub();
            var x = new FakeSteam(hub, 21); var y = new FakeSteam(hub, 22); var z = new FakeSteam(hub, 23);
            x.CreateLobby(8); ulong l = x.LobbyResult; y.JoinLobby(l);
            Check(z.LobbyMembers(l).Count == 0 && z.LobbyOwner(l) == 0 && y.LobbyOwner(l) == 21 && y.LobbyMembers(l).Count == 2, "fake Steam: only members see a lobby's members and owner");
            hub.Remove(l, 21);
            Check(y.LobbyOwner(l) == 22 && x.LobbyOwner(l) == 0 && x.LobbyMembers(l).Count == 0, "fake Steam: the owner's leaving hands the lobby to the next member, and the one taken out sees nothing");
            y.LeaveLobby(l);
            Check(!hub.Lobbies.ContainsKey(l), "fake Steam: the last member's leaving deletes the lobby");
        }

        // #257: a joiner does not take just anyone for the host
        {
            var hub = new FakeSteamHub();
            var hs = new FakeSteam(hub, 31); var ps = new FakeSteam(hub, 32); var qs = new FakeSteam(hub, 33);
            ps.CreateLobby(8); ulong l = ps.LobbyResult; hub.Data[l]["mod"] = "TestMod";   // a lobby a player (32) owns: the host is not in it
            var t1 = P2PTransport.Join(qs, l, "TestMod", "", 31); var q1 = new Session(new FakeGame("p2p-own-q1")); q1.Join(t1, "Quin", "Joining..."); Pump(q1);
            Check(q1.Mode == SessionMode.Offline && q1.Status.Contains("the host is not in that Steam lobby any more") && t1.HostSteamId == 0, "#257: a reconnect that finds another player owning the lobby gives up that attempt (" + q1.Status + ")");
            var t2 = P2PTransport.Join(ps, l, "TestMod"); var p1 = new Session(new FakeGame("p2p-own-p1")); p1.Join(t2, "Pia", "Joining..."); Pump(p1);
            Check(p1.Mode == SessionMode.Offline && p1.Status.Contains("not in that Steam lobby") && t2.HostSteamId == 0, "#257: a joiner that is the lobby's owner itself does not take itself for the host (" + p1.Status + ")");
            hs.CreateLobby(8); ulong hl = hs.LobbyResult; hub.Data[hl]["mod"] = "TestMod";   // the host's lobby, but its game does not answer
            var t3 = P2PTransport.Join(qs, hl, "TestMod"); var q3 = new Session(new FakeGame("p2p-own-q3")); q3.Join(t3, "Quin", "Joining..."); Pump(q3);
            Check(t3.HostSteamId == 0, "#257: the owner's id is not taken as the host's until the host has answered");
            q3.Stop();
        }

        // #257: the host's game crashes with two players in the lobby; ownership moves to a player; the host comes back with a new lobby
        {
            var hub = new FakeSteamHub();
            var hs = new FakeSteam(hub, 41); var as_ = new FakeSteam(hub, 42); var bs = new FakeSteam(hub, 43);
            var host = new Session(new FakeGame("p2p-own-h")) { AutoSendSaves = false };
            var ht = P2PTransport.Host(hs, "TestMod"); host.StartHost(ht, "Hosty", "Opening..."); Pump(host);
            ulong old = ht.LobbyId;
            P2PRejoin ar, br;
            var a = Rejoiner(hub, as_, old, "Alma", out ar); var b = Rejoiner(hub, bs, old, "Bert", out br);
            Pump(host, a, b);
            Check(a.Status == "Joined" && b.Status == "Joined" && host.Players.Count == 3, "crash: both players joined (" + a.Status + " / " + b.Status + ")");
            var cs = new FakeSteam(hub, 44); cs.JoinLobby(old);   // a third player, still in the lobby (its game loading), keeps the lobby alive
            hub.Remove(old, 41);   // the host's game is gone (no goodbye); Steam hands the lobby to a player
            Check(as_.LobbyOwner(old) == 42, "crash: the lobby now belongs to a player");
            PumpUntil(() => a.Rejoining && b.Rejoining && a.RejoinAttempts >= 2 && b.RejoinAttempts >= 2, 6, a, b);
            Check(a.Rejoining && b.Rejoining && ar.Host == 41 && br.Host == 41, "crash: while the host is away, reconnect attempts that enter the old lobby keep the real host (" + ar.Host + ", " + br.Host + ")");
            var host2 = new Session(new FakeGame("p2p-own-h2")) { AutoSendSaves = false };
            var ht2 = P2PTransport.Host(hs, "TestMod"); host2.StartHost(ht2, "Hosty", "Opening...");
            PumpUntil(() => a.Status == "Joined" && b.Status == "Joined", 8, host2, a, b);
            Check(a.Status == "Joined" && b.Status == "Joined" && host2.Players.Count == 3 && ar.Lobby == ht2.LobbyId && ht2.LobbyId != old,
                "crash: both players find the restarted host's new lobby through its presence and get in (" + a.Status + " / " + b.Status + ", " + host2.Players.Count + " in the session)");
            a.Stop(); b.Stop(); host2.Stop();
        }

        // #256: Steam takes the host out of its own lobby (lost connection) while two players stay in it
        {
            var hub = new FakeSteamHub();
            var hs = new FakeSteam(hub, 51); var as_ = new FakeSteam(hub, 52); var bs = new FakeSteam(hub, 53);
            var hg = new FakeGame("p2p-drop-h");
            var host = new Session(hg) { AutoSendSaves = false };
            var ht = P2PTransport.Host(hs, "TestMod"); host.StartHost(ht, "Hosty", "Opening..."); Pump(host);
            ulong old = ht.LobbyId;
            P2PRejoin ar, br;
            var a = Rejoiner(hub, as_, old, "Alma", out ar); var b = Rejoiner(hub, bs, old, "Bert", out br);
            Pump(host, a, b);
            Check(a.Status == "Joined" && b.Status == "Joined" && host.Players.Count == 3, "host drop: both players joined");
            hub.Remove(old, 51);
            PumpUntil(() => ht.LobbyId != 0 && ht.LobbyId != old && a.Status == "Joined" && b.Status == "Joined" && host.Players.Count == 3, 10, host, a, b);
            Check(ht.Relobbies == 1 && ht.LobbyReady && ht.LobbyId != old && hs.Presence == "+connect_lobby " + ht.LobbyId && hub.Data[ht.LobbyId]["mod"] == "TestMod",
                "host drop: the host notices it is out of its lobby and opens a new one with its data and presence (" + ht.Relobbies + " new, presence '" + hs.Presence + "')");
            Check(hg.Logs.Any(l => l.Contains("Steam took this computer out of its own lobby")) && host.Status.Contains("new lobby") && host.Mode == SessionMode.Host,
                "host drop: it says so and keeps hosting (" + host.Status + ")");
            Check(a.Status == "Joined" && b.Status == "Joined" && host.Players.Count == 3 && ar.Host == 51 && br.Host == 51 && ar.Lobby == ht.LobbyId,
                "host drop: both players reconnect to the host in its new lobby, not to the old lobby's new owner (" + a.Status + " / " + b.Status + ", " + host.Players.Count + " in the session)");
            a.Stop(); b.Stop(); host.Stop();
        }
    }

    // ---------------------------------------------------------------- issue #49: a public lobby: the host lets each new player in
    static void JoinAsks()
    {
        var hub = new FakeSteamHub();
        var hs = new FakeSteam(hub, 1); var xs = new FakeSteam(hub, 12); var ys = new FakeSteam(hub, 13); var ws = new FakeSteam(hub, 14); var zs = new FakeSteam(hub, 15);
        var hg = new FakeGame("ask-host");
        var host = new Session(hg) { AutoSendSaves = false, AskBeforeLettingIn = true };
        var ht = P2PTransport.Host(hs, "TestMod");
        host.StartHost(ht, "Hosty", "Opening a Steam lobby..."); Pump(host);
        Check(host.AskBeforeLettingIn && host.Mode == SessionMode.Host, "ask: starting to host keeps the host's choice to be asked");

        // 1. a joiner waits; nothing it sends is read
        var xg = new FakeGame("ask-x"); var x = new Session(xg);
        x.Join(P2PTransport.Join(xs, ht.LobbyId, "TestMod"), "Xan", "Joining..."); Pump(host, x);
        List<Session.JoinAsk> asks = host.JoinAsks;
        Check(!x.Welcomed && x.Mode == SessionMode.Client && host.Players.Count == 1 && asks.Count == 1 && asks[0].Name == "Xan",
            "ask: a joiner of a public lobby is not let in until the host answers; the host sees its name (asks " + asks.Count + ", players " + host.Players.Count + ")");
        Check(x.Status.Contains("host is asked to let you in"), "ask: the joiner is told it waits for the host (" + x.Status + ")");
        Check(host.JoinAskNotice.Contains("Xan asks to join") && host.JoinAskSerial == 1, "ask: one line for the host's screen (" + host.JoinAskNotice + ")");
        Check(!hg.Logs.Any(l => l.Contains("Xan")), "ask: the host's log names the connection, not the player");
        int resyncs = host.StoryResyncs;
        x.Net.Send(1, Protocol.Encode(new Message { Type = MsgType.Pause, Paused = true }));
        x.Net.Send(1, Protocol.Encode(new Message { Type = MsgType.Resync, Urgent = true }));
        Pump(host, x);
        Check(!hg.Paused && host.StoryResyncs == resyncs && host.JoinAsks.Count == 1, "ask: a waiting joiner's pause and resync change nothing on the host");
        Pump(host, x); Pump(host, x); Pump(host, x);
        Check(host.JoinAsks.Count == 1 && x.Mode == SessionMode.Client, "ask: the wait is not cut by the 15 s limit for a connection without a Hello");

        // 2. let in: welcomed as usual
        Check(host.LetIn(asks[0].Conn) && !host.LetIn(asks[0].Conn), "ask: Let in acts once");
        Pump(host, x);
        Check(x.Welcomed && x.Status == "Joined" && host.Players.Count == 2 && host.JoinsLetIn == 1 && host.JoinAsks.Count == 0, "ask: let in, the joiner is welcomed (" + x.Status + ")");
        host.Assign("u-amiri", x.LocalId); Pump(host, x);

        // 3. refused: a clear line, no reconnect, and asking again soon is refused without bothering the host
        var y = new Session(new FakeGame("ask-y"));
        Func<ITransport> yAgain = () => P2PTransport.Join(ys, ht.LobbyId, "TestMod");
        y.Join(yAgain(), "Yul", "Joining...", yAgain, "the host"); Pump(host, y);
        Check(host.JoinAsks.Count == 1 && host.RefuseJoin(host.JoinAsks[0].Conn), "ask: the host refuses");
        Pump(host, y);
        Check(y.Mode == SessionMode.Offline && y.Status.Contains("did not let you in") && !y.Rejoining && host.Players.Count == 2 && host.JoinsRefused == 1,
            "ask: a refused joiner stops with a clear line and does not reconnect (" + y.Status + ", rejoining " + y.Rejoining + ")");
        y.Rejoin(); Pump(host, y);
        Check(y.Mode == SessionMode.Offline && y.Status.Contains("did not let you in") && host.JoinAsks.Count == 0 && host.JoinAskSerial == 2,
            "ask: asking again soon after a refusal is refused without asking the host again (" + y.Status + ")");
        // #306: the same Steam account under another name is the same asker: refused again without a new ask
        var y2 = new Session(new FakeGame("ask-y2"));
        y2.Join(P2PTransport.Join(ys, ht.LobbyId, "TestMod"), "Yul2", "Joining..."); Pump(host, y2);
        Check(y2.Mode == SessionMode.Offline && y2.Status.Contains("did not let you in") && host.JoinAsks.Count == 0 && host.JoinAskSerial == 2 && host.Players.Count == 2,
            "ask: a refused joiner who changes their name is refused again without asking the host (" + y2.Status + ", serial " + host.JoinAskSerial + ")");
        // ... while another account with the refused name is still asked about
        var vs = new FakeSteam(hub, 16); var v = new Session(new FakeGame("ask-v"));
        v.Join(P2PTransport.Join(vs, ht.LobbyId, "TestMod"), "Yul", "Joining..."); Pump(host, v);
        Check(v.Mode == SessionMode.Client && !v.Welcomed && host.JoinAsks.Count == 1 && host.JoinAskSerial == 3,
            "ask: another Steam account using the refused name is asked about, not refused (" + v.Status + ")");
        host.RefuseJoin(host.JoinAsks[0].Conn); Pump(host, v);

        // 3b. two strangers ask at once: the host's line names both; answering one keeps the line for the other
        var a1s = new FakeSteam(hub, 17); var a2s = new FakeSteam(hub, 18);
        var a1 = new Session(new FakeGame("ask-a1")); var a2 = new Session(new FakeGame("ask-a2"));
        a1.Join(P2PTransport.Join(a1s, ht.LobbyId, "TestMod"), "Ann", "Joining...");
        a2.Join(P2PTransport.Join(a2s, ht.LobbyId, "TestMod"), "Bo", "Joining..."); Pump(host, a1, a2);
        Check(host.JoinAsks.Count == 2 && host.JoinAskNotice.Contains("Ann") && host.JoinAskNotice.Contains("Bo") && host.JoinAskNotice.Contains(" ask to join"),
            "ask: two strangers asking at once are both named on the host's line (" + host.JoinAskNotice + ")");
        var annAsk = host.JoinAsks.First(a => a.Name == "Ann");
        host.RefuseJoin(annAsk.Conn); Pump(host, a1, a2);
        Check(host.JoinAsks.Count == 1 && host.JoinAskNotice.StartsWith("Bo asks to join"), "ask: refusing one keeps the line for the other still waiting (" + host.JoinAskNotice + ")");
        host.RefuseJoin(host.JoinAsks[0].Conn); Pump(host, a1, a2);
        Check(host.JoinAsks.Count == 0 && host.JoinAskNotice == "", "ask: nobody waits, no line");

        // 4. someone claiming a known player's key and name is asked, and gets nothing of theirs
        x.Stop(); Pump(host);
        Check(host.Players.Count == 1 && host.OwnerOf("u-amiri") == Session.HostId, "ask: Xan left; the character is the host's again");
        var w = new Session(new FakeGame("ask-w")) { PlayerKey = "12" };
        w.Join(P2PTransport.Join(ws, ht.LobbyId, "TestMod"), "Xan", "Joining..."); Pump(host, w);
        Check(!w.Welcomed && host.JoinAsks.Count == 1 && host.OwnerOf("u-amiri") == Session.HostId,
            "ask: a joiner claiming another player's Steam key and name is asked like a stranger (the Steam account counts) and gets none of their characters");
        Check(hg.Logs.Any(l => l.Contains("claims another player key")), "ask: the claim is logged (without the keys)");
        host.RefuseJoin(host.JoinAsks[0].Conn); Pump(host, w);

        // 5. a player let in before comes back without asking and gets their characters
        var x2 = new Session(new FakeGame("ask-x2")) { PlayerKey = "12" };
        x2.Join(P2PTransport.Join(xs, ht.LobbyId, "TestMod"), "Xan", "Joining..."); Pump(host, x2);
        Check(x2.Welcomed && host.JoinAsks.Count == 0 && host.OwnerOf("u-amiri") == x2.LocalId, "ask: a player the host let in comes back without being asked and gets their character back");
        x2.Stop(); Pump(host);

        // 6. no answer: refused after the host's limit; a reconnecting copy stops trying instead of asking in a loop
        var z = new Session(new FakeGame("ask-z"));
        ulong target = ht.LobbyId;
        Func<ITransport> zAgain = () => P2PTransport.Join(zs, target, "TestMod");
        z.Join(zAgain(), "Zed", "Joining...", zAgain, "the host"); Pump(host, z);
        host.LetIn(host.JoinAsks[0].Conn); Pump(host, z);
        Check(z.Welcomed, "ask: Zed let in");
        z.Leave(""); Pump(host, z);
        host.Stop(); Pump(z);
        var hg2 = new FakeGame("ask-host2");
        var host2 = new Session(hg2) { AutoSendSaves = false, AskBeforeLettingIn = true, JoinAskSeconds = 3 };
        var ht2 = P2PTransport.Host(hs, "TestMod");
        host2.StartHost(ht2, "Hosty", "Opening a Steam lobby..."); Pump(host2);
        target = ht2.LobbyId;
        z.Rejoin(); Pump(host2, z); Pump(host2, z); Pump(host2, z);
        Check(z.Mode == SessionMode.Offline && !z.Rejoining && z.RejoinAttempts == 1 && z.Status.Contains("did not answer") && host2.JoinsUnanswered == 1 && host2.JoinAsks.Count == 0,
            "ask: a joiner nobody answered is refused after the limit, and a reconnecting copy stops after one attempt (attempts " + z.RejoinAttempts + ", rejoining " + z.Rejoining + ", status '" + z.Status + "')");
        Check(host2.Players.Count == 1, "ask: nobody was let in");
        host2.Stop(); z.Stop(); y.Stop(); y2.Stop(); v.Stop(); w.Stop();
    }

    // ---------------------------------------------------------------- issue #50: different versions of this mod on one protocol number
    // In-memory links and a simulated clock (no ports).
    static void Steps(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.05) foreach (var x in s) x.Update(0.05f); }

    static void ModVersions()
    {
        // 1. refused by default, with both versions in the text, on both sides
        {
            var hg = new FakeGame("mv-h") { ModVersion = "0.8.0" }; var cg = new FakeGame("mv-c") { ModVersion = "0.7.0" };
            var host = new Session(hg) { AutoSendSaves = false }; var c = new Session(cg);
            MemLink[] pair = MemLink.Pair();
            host.StartHost(pair[0], "Hosty", "hosting"); c.Join(pair[1], "Cleo", "joining");
            Steps(3, host, c);
            Check(c.Mode == SessionMode.Offline && !c.Welcomed && c.Status.StartsWith("Host refused") && c.Status.Contains("0.8.0") && c.Status.Contains("0.7.0") && c.Status.Contains("install the same version"),
                "mod versions: another version is refused, with both versions named (" + c.Status + ")");
            Check(host.Players.Count == 1 && host.Warnings.Any(w => w.StartsWith("Refused Cleo") && w.Contains("0.7.0")) && hg.Logs.Any(l => l.StartsWith("Co-op: refused Cleo") && l.Contains("0.8.0")) && !c.Rejoining,
                "mod versions: the host notes the refusal, nobody was added, the joiner does not keep trying");
            // the same version joins as before
            var sg = new FakeGame("mv-s") { ModVersion = "0.8.0" }; var same = new Session(sg);
            MemLink[] pair2 = MemLink.Pair();
            host.Stop(); host.StartHost(pair2[0], "Hosty", "hosting"); same.Join(pair2[1], "Sam", "joining");
            Steps(3, host, same);
            Check(same.Welcomed && !same.MixedVersions && same.Warnings.Count == 0, "mod versions: the same version joins, with no warning (" + same.Status + ")");
            // a build too old to say its version counts as different
            host.Stop();
            MemLink[] pair3 = MemLink.Pair();
            host.StartHost(pair3[0], "Hosty", "hosting");
            pair3[1].Send(0, Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = "Old", GameVersion = hg.GameVersion, Mods = hg.OtherMods }));
            Steps(1, host);
            Message answer = null;
            NetEvent e; while (pair3[1].TryDequeue(out e)) if (e.Kind == NetEventKind.Data) { Message m = Protocol.Decode(e.Data); if (m.Type == MsgType.Reject || m.Type == MsgType.Welcome) answer = m; }
            Check(answer != null && answer.Type == MsgType.Reject && answer.Text.Contains("(unknown)") && answer.Text.Contains("0.8.0"), "mod versions: a Hello without a mod version is refused too (" + (answer == null ? "no answer" : answer.Text) + ")");
            host.Stop();
            // a host that does not know its own version refuses nobody
            var ng = new FakeGame("mv-n") { ModVersion = "" }; var nohost = new Session(ng) { AutoSendSaves = false };
            var jg = new FakeGame("mv-j") { ModVersion = "0.7.0" }; var j = new Session(jg);
            MemLink[] pair4 = MemLink.Pair();
            nohost.StartHost(pair4[0], "Hosty", "hosting"); j.Join(pair4[1], "Jo", "joining"); Steps(3, nohost, j);
            Check(j.Welcomed && !j.MixedVersions, "mod versions: a host without a version of its own lets everyone in, as before");
            nohost.Stop(); j.Stop();
        }

        // 2. allowed by the host: welcomed with the warning, told about it, and one-sided values are report-only
        {
            var hg = new FakeGame("mv2-h") { ModVersion = "0.8.0" }; var cg = new FakeGame("mv2-c") { ModVersion = "0.7.0" };
            var host = new Session(hg) { AutoSendSaves = false, AllowOtherModVersions = true }; var c = new Session(cg);
            MemLink[] pair = MemLink.Pair();
            host.StartHost(pair[0], "Hosty", "hosting"); c.Join(pair[1], "Cleo", "joining");
            Steps(3, host, c);
            Check(c.Welcomed && c.MixedVersions && c.HostModVersion == "0.8.0" && c.Warnings.Any(w => w.Contains("co-op mod 0.7.0 vs host 0.8.0")),
                "mod versions: allowed by the host, the other version is welcomed with the warning and knows the host's version (" + c.HostModVersion + ")");
            Check(hg.Logs.Any(l => l.StartsWith("Co-op: Cleo runs co-op mod 0.7.0")) && cg.Logs.Any(l => l.StartsWith("Co-op: the host runs co-op mod 0.8.0")) && !cg.GameMessages.Any(g => g.Contains(":" + Session.MixedVersionsTopic + ":")),
                "mod versions: both logs say so once, and the notice does not reach the game side");
            hg.Digest["items.state"] = "h1234"; hg.Digest["story.newpart"] = "7";   // only the host's version knows these
            cg.Digest["old.only"] = "3";                                            // only the joiner's version knows this
            int asked = c.CatchUpsAsked, resyncs = c.StoryResyncs, loads = cg.Loads, differing = c.StateChecksDiffering, done = c.StateChecksDone;
            Steps(40, host, c);
            Check(c.StateChecksDone > done + 3 && c.StateChecksDiffering == differing && (c.LastStateCheck ?? "").StartsWith("State check: in step"),
                "mod versions: values only one version knows do not count as differences (" + c.LastStateCheck + ")");
            Check(c.LastStateNotes.Contains("items.state: host=h1234 here=(none)") && c.LastStateNotes.Contains("story.newpart: host=7 here=(none)") && c.LastStateNotes.Contains("old.only: host=(none) here=3"),
                "mod versions: they are shown as report-only notes, both ways (" + c.LastStateNotes + ")");
            Check(c.CatchUpsAsked == asked && c.StoryResyncs == resyncs && cg.Loads == loads && hg.SavesStarted == 0,
                "mod versions: no catch-up, no save asked for and no load because of them (a story key included)");
            Check(cg.Logs.Count(l => l.StartsWith("State check note") && l.Contains("items.state")) == 1, "mod versions: each such value is logged once (" + cg.Logs.Count(l => l.StartsWith("State check note")) + " note lines)");
            // a value both know still counts
            cg.Digest["gold"] = "999";
            Steps(12, host, c);
            Check(c.StateChecksDiffering > differing && (c.LastStateCheck ?? "").Contains("gold: host=100 here=999") && !(c.LastStateCheck ?? "").Contains("items.state"),
                "mod versions: a value both versions know still counts as a difference (" + c.LastStateCheck + ")");
            cg.Digest["gold"] = "100";
            host.Stop(); Steps(2, c); c.Stop();
            Check(!c.MixedVersions && c.HostModVersion == "", "mod versions: forgotten when the session ends");
        }

        // 3. same versions: a one-sided value is a difference, as before
        {
            var hg = new FakeGame("mv3-h"); var cg = new FakeGame("mv3-c");
            var host = new Session(hg) { AutoSendSaves = false }; var c = new Session(cg);
            MemLink[] pair = MemLink.Pair();
            host.StartHost(pair[0], "Hosty", "hosting"); c.Join(pair[1], "Cleo", "joining"); Steps(3, host, c);
            hg.Digest["items.state"] = "h1234"; Steps(20, host, c);
            Check(c.Welcomed && !c.MixedVersions && (c.LastStateCheck ?? "").Contains("items.state: host=h1234 here=(none)"), "mod versions: with the same version a one-sided value is still a difference (" + c.LastStateCheck + ")");

            // 4. a game message nobody handles: one line per topic per session
            int before = hg.Logs.Count;
            bool first = host.NoteUnknownTopic("newpart.thing", c.LocalId), again = host.NoteUnknownTopic("newpart.thing", c.LocalId), other = host.NoteUnknownTopic("newpart.other", Session.HostId);
            var lines = hg.Logs.Skip(before).ToList();
            Check(first && !again && other && lines.Count == 2 && lines[0] == "Co-op: message 'newpart.thing' from Cleo was not handled by this copy (co-op mod 0.9.0): the other copy may run another version; ignored" && host.UnknownTopics == 2,
                "unknown topic: logged once per topic, with the sender and this copy's version (" + string.Join(" | ", lines.ToArray()) + ")");
            for (int i = 0; i < 300; i++) host.NoteUnknownTopic("flood." + i, c.LocalId);
            Check(host.UnknownTopics == 200 && hg.Logs.Count(l => l.Contains("was not handled by this copy")) == 200 && hg.Logs.Last(l => l.Contains("was not handled by this copy")).EndsWith("(no more of these lines this session)"),
                "unknown topic: at most 200 lines a session, and the last one says so");
            host.Stop(); c.Stop();
            host.StartHost(MemLink.Pair()[0], "Hosty", "hosting");
            Check(host.UnknownTopics == 0 && host.NoteUnknownTopic("newpart.thing", Session.HostId), "unknown topic: a new session starts the list again");
            host.Stop();
        }
    }
}

/// <summary>Records what a LagTransport hands on, against the test's clock.</summary>
class RecordingTransport : ITransport
{
    public Func<double> Clock;
    public List<KeyValuePair<double, byte[]>> Out = new List<KeyValuePair<double, byte[]>>();
    public int ConnectionCount { get { return 1; } }
    public void Poll() { }
    public bool TryDequeue(out NetEvent e) { e = null; return false; }
    public void Send(int connId, byte[] payload) { Out.Add(new KeyValuePair<double, byte[]>(Clock(), payload)); }
    public void Disconnect(int connId) { }
    public void Dispose() { }
}

/// <summary>
/// The session's flows over a simulated slow network (LagTransport around the real TCP transport, and around the
/// Steam transport with a fake Steam). The lag runs on the same simulated clock as the sessions' own timers.
/// </summary>
static class P2PLobbyTest { public static int Run() { return P2PTest.RunLobby(); } }

static class LagTest
{
    static int failed;
    static string _tag = "";
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + _tag + what); if (!ok) failed++; }
    static double Clock;
    const float Dt = 0.05f;
    static void Run(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += Dt) { Clock += Dt; foreach (var x in s) x.Update(Dt); TW.Nap(1); } }
    static bool Ever(double seconds, Func<bool> bad, params Session[] s) { bool seen = false; for (double t = 0; t < seconds; t += Dt) { Clock += Dt; foreach (var x in s) x.Update(Dt); TW.Nap(1); seen |= bad(); } return seen; }
    static double _lat, _jit, _loss;
    static int _seed = 1;
    static Session Lagged(FakeGame g) { var s = new Session(g); int seed = _seed++; s.WrapTransport = t => new LagTransport(t, _lat, _jit, _loss, () => Clock, seed); return s; }

    public static int Run()
    {
        TransportChecks();
        PacketChecks();
        Flows(0.150, 0.050, 0.05, 11960, "[150+-50 ms, 5% loss] ");
        Flows(0.300, 0.100, 0.10, 11980, "[300+-100 ms, 10% loss] ");
        Console.WriteLine(failed == 0 ? "LAG ALL PASSED" : "LAG " + failed + " FAILED");
        return failed;
    }

    /// <summary>Issue #29: loss per packet (PacketBytes), not per message. No ports.</summary>
    static void PacketChecks()
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        // share of reliable messages held up by a loss, and what the transport handed on
        Func<int, int, int, int, LagTransport> run = (packetBytes, size, count, seed) =>
        {
            double now = 0;
            var inner = new RecordingTransport { Clock = () => now };
            var lag = new LagTransport(inner, 0.1, 0, 0.05, () => now, seed) { PacketBytes = packetBytes };
            for (int i = 0; i < count; i++) { var m = new byte[size]; BitConverter.GetBytes(i).CopyTo(m, 0); lag.Send(1, m); now += 1; lag.Poll(); }   // 1 s apart: no message waits behind another
            now += 10; lag.Poll();
            bool inOrder = inner.Out.Select(kv => BitConverter.ToInt32(kv.Value, 0)).SequenceEqual(Enumerable.Range(0, count));
            // every delay is the latency plus a whole number of retransmissions: the worst packet's tries, not their sum
            bool steps = inner.Out.All(kv => { double extra = (kv.Key - BitConverter.ToInt32(kv.Value, 0) - 1 - 0.1) / lag.RetransmitSeconds; return extra > -0.01 && Math.Abs(extra - Math.Round(extra)) < 0.01 || extra <= 0; });
            int late = inner.Out.Count(kv => kv.Key - BitConverter.ToInt32(kv.Value, 0) - 1 > 0.1 + lag.RetransmitSeconds / 2);
            Check(inOrder && steps && inner.Out.Count == count && late <= lag.Delayed, "#29 packets " + packetBytes + ", " + size + " B: all " + count + " arrive in order, each late by whole retransmissions (" + lag.Delayed + " held up, " + late + " seen late by the polls)");
            return lag;
        };
        var big = run(1200, 37000, 2000, 29);
        double share = big.Delayed / 2000.0;
        Check(Math.Abs(share - 0.80) <= 0.03, "#29 a 37 KB snapshot (31 packets of 1200 B) at 5% loss is held up about 80% of the time (" + share.ToString("0.000", inv) + ")");
        Check(big.Resent > big.Delayed && big.Resent > 2000 * 31 * 0.04 && big.Resent < 2000 * 31 * 0.066, "#29 Resent counts lost packets (" + big.Resent + " of " + 2000 * 31 + "), more than the messages held up");
        var small = run(1200, 500, 2000, 29);
        double smallShare = small.Delayed / 2000.0;
        Check(Math.Abs(smallShare - 0.05) <= 0.02, "#29 a 500-byte message is one packet: held up about 5% of the time (" + smallShare.ToString("0.000", inv) + ")");
        var smallOld = run(0, 500, 2000, 29);
        Check(smallOld.Delayed == small.Delayed && smallOld.Resent == small.Resent, "#29 for one-packet messages the result is the same with and without PacketBytes, same seed (" + smallOld.Resent + " resent)");
        var bigOld = run(0, 37000, 2000, 29);
        double oldShare = bigOld.Delayed / 2000.0;
        Check(new LagTransport(new RecordingTransport(), 0.1, 0, 0.05).PacketBytes == 0 && Math.Abs(oldShare - 0.05) <= 0.02 && bigOld.Resent == smallOld.Resent, "#29 PacketBytes is 0 unless set: whole messages are lost, whatever their size, with the same rolls as before (" + oldShare.ToString("0.000", inv) + ")");
        var edge = run(1200, 1196, 300, 5); var edge2 = run(1200, 1197, 300, 5); var one = run(0, 1196, 300, 5);
        Check(edge.Resent == one.Resent && edge2.Resent != one.Resent, "#29 the 4-byte length counts: 1196 bytes are one packet, 1197 are two");

        // unreliable: gone when any packet is lost
        double t = 0;
        var rec = new RecordingTransport { Clock = () => t };
        var lossy = new LagTransport(rec, 0.1, 0, 0.05, () => t, 31) { PacketBytes = 1200, Unreliable = b => true };
        for (int i = 0; i < 1000; i++) { lossy.Send(1, new byte[37000]); t += 1; lossy.Poll(); }
        Check(Math.Abs(lossy.Dropped / 1000.0 - 0.80) <= 0.04 && rec.Out.Count == 1000 - lossy.Dropped && lossy.Resent == 0, "#29 an unreliable 37 KB message is dropped when any of its packets is lost (" + lossy.Dropped + " of 1000)");

        // the bulk lane over a slow link: the same rule on the whole message
        t = 0;
        var lanes = new LaneRecorder { Clock = () => t };
        var slow = new LagTransport(lanes, 0.1, 0, 0.05, () => t, 33) { PacketBytes = 1200, BytesPerSecond = 1024 * 1024 };
        for (int i = 0; i < 300; i++) { slow.SendBulk(1, new byte[120000]); for (int k = 0; k < 20; k++) { t += 0.05; slow.Poll(); } }
        t += 30; slow.Poll();
        Check(lanes.Out.Count == 300 && lanes.Out.All(o => o.Item2) && slow.Delayed >= 295, "#29 bulk messages of 120 KB (101 packets) are nearly always held up, and all arrive in their lane (" + slow.Delayed + " of 300)");

        // lag.txt and the description
        double l, j, p, up, pk;
        Check(LagTransport.TryParseSettings("150 50 5 1024", out l, out j, out p, out up, out pk) && pk == -1 && up == 1024, "#29 lag.txt without a fifth number: no packet size given (the game then uses " + LagTransport.SteamPacketBytes + ")");
        Check(LagTransport.TryParseSettings("150 50 5 0 0", out l, out j, out p, out up, out pk) && pk == 0 && LagTransport.TryParseSettings("150 50 5 0 576 # note", out l, out j, out p, out up, out pk) && pk == 576 && up == 0, "#29 a fifth number sets it (0 = per message)");
        var d = new LagTransport(rec, 0.15, 0.05, 0.05);
        string plain = d.Describe(); d.PacketBytes = 1200;
        Check(!plain.Contains("per ") && d.Describe().Contains("5% of packets lost") && d.Describe().Contains("(loss per 1200-byte packet)"), "#29 the description says when loss is per packet (" + d.Describe() + ")");
    }

    static void TransportChecks()
    {
        double now = 0;
        var inner = new RecordingTransport { Clock = () => now };
        var lag = new LagTransport(inner, 0.15, 0.05, 0.05, () => now, 42);
        for (int i = 0; i < 400; i++) { lag.Send(1, BitConverter.GetBytes(i)); now += 0.01; lag.Poll(); }
        for (int i = 0; i < 300; i++) { now += 0.01; lag.Poll(); }
        var order = inner.Out.Select(kv => BitConverter.ToInt32(kv.Value, 0)).ToList();
        var delays = inner.Out.Select(kv => kv.Key - BitConverter.ToInt32(kv.Value, 0) * 0.01).ToList();
        Check(order.SequenceEqual(Enumerable.Range(0, 400)), "reliable messages all arrive, in order, under loss");
        Check(delays.Min() >= 0.1 - 1e-9 && lag.Resent > 5 && delays.Max() >= 0.15 + lag.RetransmitSeconds - 0.06, "they are delayed by at least latency - jitter, and lost ones by a retransmission (" + lag.Resent + " resent, delay " + delays.Min().ToString("0.000") + ".." + delays.Max().ToString("0.000") + " s)");

        // #345: the two lanes of one connection share one wire (TCP's stream, Steam's reliable channel): once sent,
        // a later bulk message never arrives before an earlier priority one, and the other way round.
        for (int seed = 1; seed <= 20; seed++)
        {
            now = 0;
            var mixed = new LaneRecorder { Clock = () => now };
            var both = new LagTransport(mixed, 0.6, 0.2, 0.1, () => now, seed);
            var rng = new Random(seed);
            var sentBulk = new List<bool>();
            for (int i = 0; i < 300; i++)
            {
                bool bulk = rng.Next(2) == 0;
                sentBulk.Add(bulk);
                if (bulk) both.SendBulk(1, BitConverter.GetBytes(i)); else both.Send(1, BitConverter.GetBytes(i));
                now += 0.01; both.Poll();
            }
            for (int i = 0; i < 2000; i++) { now += 0.01; both.Poll(); }
            var arrived = mixed.Out.Select(o => BitConverter.ToInt32(o.Item3, 0)).ToList();
            bool lanesKept = mixed.Out.All(o => o.Item2 == sentBulk[BitConverter.ToInt32(o.Item3, 0)]);
            if (!arrived.SequenceEqual(Enumerable.Range(0, 300)) || !lanesKept || both.Resent == 0)
            { Check(false, "#345 seed " + seed + ": priority and bulk messages of one connection arrive in the order sent, under 600 +/- 200 ms and 10% loss (" + arrived.Count + " arrived, " + both.Resent + " resent)"); break; }
            if (seed == 20) Check(true, "#345 priority and bulk messages of one connection arrive in the order sent, each in its lane, under 600 +/- 200 ms and 10% loss (20 seeds)");
        }
        {
            // the case from the issue: priority A, then bulk B whose own delay draw is shorter; B is held to A's time
            now = 0;
            var rec2 = new LaneRecorder { Clock = () => now };
            var two = new LagTransport(rec2, 0.6, 0.2, 0, () => now, 418);
            int tries = 0; bool held = false, wrong = false;
            for (; tries < 200 && !held && !wrong; tries++)
            {
                rec2.Out.Clear();
                two.Send(1, new byte[] { 1 }); now += 0.001; two.SendBulk(1, new byte[] { 2 });
                for (int i = 0; i < 200; i++) { now += 0.01; two.Poll(); }
                wrong = rec2.Out.Count != 2 || rec2.Out[0].Item3[0] != 1 || rec2.Out[0].Item2 || !rec2.Out[1].Item2;
                held = !wrong && rec2.Out[0].Item1 == rec2.Out[1].Item1;
            }
            Check(held && !wrong, "#345 a bulk message whose delay draw is shorter than that of the priority message sent before it waits for it (" + tries + " tries)");
        }

        now = 0; inner.Out.Clear();
        var lossy = new LagTransport(inner, 0.1, 0.1, 0.3, () => now, 7) { Unreliable = b => true };
        for (int i = 0; i < 300; i++) { lossy.Send(1, BitConverter.GetBytes(i)); now += 0.005; lossy.Poll(); }
        for (int i = 0; i < 100; i++) { now += 0.01; lossy.Poll(); }
        var got = inner.Out.Select(kv => BitConverter.ToInt32(kv.Value, 0)).ToList();
        bool reordered = got.Zip(got.Skip(1), (x, y) => y < x).Any(b => b);
        Check(lossy.Dropped > 30 && got.Count == 300 - lossy.Dropped && reordered, "messages marked unreliable can be dropped and overtaken (" + lossy.Dropped + " dropped)");

        double l, j, p;
        Check(LagTransport.TryParseSettings("150 50 5\r\n", out l, out j, out p) && l == 150 && j == 50 && p == 5, "lag.txt '150 50 5' with a Windows line end is read");
        Check(LagTransport.TryParseSettings("\uFEFF200 # comment", out l, out j, out p) && l == 200 && j == 0, "a byte-order mark and a trailing comment are ignored");
        Check(LagTransport.TryParseSettings("80.5\t10", out l, out j, out p) && l == 80.5 && j == 10 && p == 0, "decimals with a point and missing numbers");
        Check(!LagTransport.TryParseSettings("slow", out l, out j, out p) && !LagTransport.TryParseSettings("", out l, out j, out p), "nonsense is refused");

        // the join fingerprint travels in Hello, and an older Hello without it still reads
        var hello = new Message { Type = MsgType.Hello, ProtocolVersion = 1, Text = "A", GameVersion = "2.1.7b", Area = "Oleg", HasFingerprint = true, ModVersion = "1.2", Dlcs = new List<string> { "Varnhold", "Arcane", "Varnhold" } };
        var back = Protocol.Decode(Protocol.Encode(hello));
        Check(back.HasFingerprint && back.ModVersion == "1.2" && back.Dlcs.SequenceEqual(new[] { "Arcane", "Varnhold" }) && back.Area == "Oleg", "Hello carries mod version and the sorted DLC list after the area");
        var old = Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = 1, Text = "A", GameVersion = "2.1.7b", Area = "Oleg" }));
        Check(!old.HasFingerprint && old.Area == "Oleg" && old.Dlcs.Count == 0, "a Hello without the fingerprint still reads");
        Check(Session.ReleaseOf("2.1.7b (build 1234)") == "2.1.7b" && Session.ReleaseOf("2.1.7b-development") == "2.1.7b" && Session.ReleaseOf("") == "", "release number of a version string");
    }

    static void Flows(double lat, double jit, double loss, int port, string tag)
    {
        _lat = lat; _jit = jit; _loss = loss; _tag = tag;

        // ---- join, warnings, orders, pause, game messages (host + two clients)
        {
            var hg = new FakeGame("lag-h"); var ag = new FakeGame("lag-a"); var bg = new FakeGame("lag-b");
            bg.Dlcs = new List<string> { "Tieflings" }; bg.ModVersion = "0.9.1"; bg.GameVersion = "2.1.7 (other build)";
            var host = Lagged(hg); var a = Lagged(ag); var b = Lagged(bg);
            host.AutoSendSaves = false;
            host.AllowOtherModVersions = true;   // issue #50: Bob's other mod version is let in on purpose here
            host.StartHost(port, "Hosty");
            a.Join("127.0.0.1", port, "Alice"); b.Join("127.0.0.1", port, "Bob"); Run(4, host, a, b);
            Check(a.Status == "Joined" && b.Status == "Joined" && host.Players.Count == 3 && a.Party.Count == FakeGame.FullParty.Length, "both clients join (" + a.Status + " / " + b.Status + ")");
            string w = b.Warnings.FirstOrDefault() ?? "";
            Check(a.Warnings.Count == 0 && w.Contains("DLC only the host has: Varnhold") && w.Contains("co-op mod 0.9.1 vs host 0.9.0") && w.Contains("2.1.7 (other build)") && host.Warnings.Any(x => x.Contains("Varnhold")), "different DLC, mod version and build suffix: joined, with a warning on both sides (" + w + ")");
            Check(w.Contains("on Bob's copy: Varnhold's Lot campaign saves are not loaded") && w.Contains("DLC items the host has are copied as they are"), "the DLC warning says what differs on the copy without it (" + w + ")");

            host.Assign("u-amiri", a.LocalId); Run(2, host, a, b);
            for (int i = 0; i < 20; i++) { a.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true, X = i }); Run(0.05, host, a, b); }
            Run(3, host, a, b);
            Check(hg.Executed.Select(o => (int)o.X).SequenceEqual(Enumerable.Range(0, 20)) && bg.Executed.Select(o => (int)o.X).SequenceEqual(Enumerable.Range(0, 20)), "20 orders arrive complete and in order on the host and the other client");

            // conversation steps sent in one frame arrive in the order sent
            ag.GameMessages.Clear();
            host.SendGame("dialog.start", new Dictionary<string, string> { { "dialog", "d" } });
            host.SendGame("dialog.answer", new Dictionary<string, string> { { "answer", "x" }, { "answered", "1" } });
            host.SendGame("dialog.check", new Dictionary<string, string> { { "passed", "1" } });
            host.SendGame("dialog.answered", new Dictionary<string, string> { { "answer", "x" } });
            host.SendGame("dialog.end", new Dictionary<string, string>());
            Run(3, host, a, b);
            Check(string.Join(" ", ag.GameMessages.Select(x => x.Split(':')[1]).ToArray()) == "dialog.start dialog.answer dialog.check dialog.answered dialog.end", "conversation steps arrive in the order sent (" + string.Join(" ", ag.GameMessages.ToArray()) + ")");

            // pause: the host's combat auto-pause, unpaused at once, crossing a client's own auto-pause
            Check(!hg.Paused && !ag.Paused && !bg.Paused, "nobody paused to begin with");
            hg.Paused = true; Run(0.1, host, a, b);
            ag.Paused = true; Run(0.1, host, a, b);
            hg.Paused = false; Run(4, host, a, b);
            Check(hg.Paused == ag.Paused && ag.Paused == bg.Paused, "pause changes that cross on the way end with every game in the same state (host " + hg.Paused + ", A " + ag.Paused + ", B " + bg.Paused + ")");
            // a quick double press on a client while the host presses once
            hg.Paused = false; ag.Paused = false; bg.Paused = false; Run(3, host, a, b);
            hg.Paused = true; Run(0.05, host, a, b); ag.Paused = true; Run(0.05, host, a, b); ag.Paused = false; Run(4, host, a, b);
            Check(hg.Paused == ag.Paused && ag.Paused == bg.Paused, "a client's quick pause-unpause crossing the host's pause also ends in one state (host " + hg.Paused + ", A " + ag.Paused + ", B " + bg.Paused + ")");
            hg.Paused = false; Run(3, host, a, b);
            ag.Paused = true; Run(3, host, a, b);
            Check(hg.Paused && bg.Paused && ag.Paused, "an ordinary client pause still reaches everyone");
            hg.Paused = false; Run(3, host, a, b);
            Check(!ag.Paused && !bg.Paused, "and an ordinary host unpause too");
            Check(ag.Applied != null && ag.Applied.Count == 3, "corrections reach the client");

            // loot picked up on a client, confirmed by the host through the delay
            hg.Chest["gem"] = 2; ag.Inv.Items["gem"] = 2;
            bool lost = false; Run(2, host, a, b);
            lost = Ever(8, () => !ag.Inv.Items.ContainsKey("gem") || ag.Inv.Items["gem"] != 2, host, a, b);
            Check(!lost && hg.Inv.Items.ContainsKey("gem") && hg.Inv.Items["gem"] == 2 && bg.Inv.Items.ContainsKey("gem"), "a client's loot is confirmed by the host and never flickers away meanwhile");
            ag.Inv.Items["crown"] = 1; Run(12, host, a, b);
            Check(!ag.Inv.Items.ContainsKey("crown") && !hg.Inv.Items.ContainsKey("crown"), "loot the host cannot find still disappears after the grace period");

            // urgent state check right after the host's story flags changed: copied, not reloaded
            int loads = ag.Loads; Run(3, host, a, b);
            hg.Flags["f-door"] = "1"; host.MarkStoryChanged(); Run(15, host, a, b);
            Check(ag.Flags.ContainsKey("f-door") && hg.SavesStarted == 0 && ag.Loads == loads && !ag.Logs.Any(l => l.StartsWith("Story state differs")), "a story flag set with an urgent state check is copied, without asking for a save");

            // refused: another release of the game
            var cg = new FakeGame("lag-c") { GameVersion = "2.1.5" }; var c = Lagged(cg);
            c.Join("127.0.0.1", port, "Carl"); Run(4, host, a, b, c);
            Check(c.Mode == SessionMode.Offline && c.Status.StartsWith("Host refused") && c.Status.Contains("2.1.5") && c.Warnings.Any(x => x.Contains("game version")) && host.Warnings.Any(x => x.StartsWith("Refused Carl")) && host.Players.Count == 3, "a joiner with another game release is refused, and both sides say why (" + c.Status + ")");
            host.Stop(); Run(2, a, b);
            Check(a.Mode == SessionMode.Offline && b.Mode == SessionMode.Offline, "clients notice the host leaving");
        }

        // ---- saves sent automatically: travel, story changes, rate limits (host + two clients)
        {
            var hg = new FakeGame("lag-sh"); var ag = new FakeGame("lag-sa"); var bg = new FakeGame("lag-sb");
            var host = Lagged(hg); var a = Lagged(ag); var b = Lagged(bg);
            host.StartHost(port + 1, "H"); a.Join("127.0.0.1", port + 1, "A"); b.Join("127.0.0.1", port + 1, "B"); Run(6, host, a, b);
            Action<FakeGame> copyHost = g => { g.PartyLevelSum = hg.PartyLevelSum; g.GameHours = hg.GameHours; g.StoryFlag = hg.StoryFlag; g.AreaId = hg.AreaId; };
            ag.OnLoad = () => copyHost(ag); bg.OnLoad = () => copyHost(bg);
            hg.NextSave = new byte[] { 1, 2, 3, 4, 5 };
            Run(25, host, a, b);
            int loads = ag.Loads;
            hg.AreaId = "Trading Post"; Run(15, host, a, b);
            Check(hg.SavesStarted == 1 && ag.Loads == loads + 1 && bg.Loads == 1 && ag.AreaId == "Trading Post", "travel: one save, every client loads it (" + host.SaveNotice + ")");
            int saves = hg.SavesStarted; loads = ag.Loads;
            hg.GameHours += 0.5; Run(40, host, a, b);
            Check(hg.SavesStarted == saves && ag.Loads == loads, "ordinary play costs no reload");
            hg.StoryBusy = true; Run(6, host, a, b); hg.StoryFlag = "met Linzi"; Run(6, host, a, b); hg.StoryBusy = false; Run(40, host, a, b);
            Check(hg.SavesStarted == saves + 1 && ag.Loads == loads + 1 && bg.StoryFlag == "met Linzi" && a.LastStateCheck.StartsWith("State check: in step"), "a conversation that changes the story: one save (" + (hg.SavesStarted - saves) + ")");
            saves = hg.SavesStarted; loads = ag.Loads;
            hg.PartyLevelSum = 13; Run(40, host, a, b);
            Check(hg.SavesStarted == saves + 1 && ag.Loads == loads + 1, "a level-up: one save");
            saves = hg.SavesStarted; loads = ag.Loads;
            for (int k = 0; k < 8; k++) { hg.StoryFlag = "event " + k; hg.PartyLevelSum++; Run(3, host, a, b); }
            Check(ag.Loads - loads <= 2 && hg.SavesStarted - saves <= 2, "eight story events in 24 s cost at most two reloads (" + (ag.Loads - loads) + ")");
            Run(60, host, a, b);
            Check(ag.StoryFlag == "event 7" && bg.StoryFlag == "event 7" && a.LastStateCheck.StartsWith("State check: in step") && ag.Loads - loads <= 3, "and both clients end up in step (" + (ag.Loads - loads) + " reloads)");
            saves = hg.SavesStarted; loads = ag.Loads;
            ag.OnLoad = () => { copyHost(ag); ag.StoryFlag = "stubborn"; };
            hg.StoryFlag = "changed again"; Run(400, host, a, b);
            Check(ag.Loads - loads == 3 && a.SaveNotice.StartsWith("Still out of step"), "a difference loading does not cure stops after three reloads (" + (ag.Loads - loads) + ")");
            ag.OnLoad = () => copyHost(ag);
            saves = hg.SavesStarted; a.RequestResync(); a.RequestResync(); Run(6, host, a, b);
            Check(hg.SavesStarted <= saves + 1, "manual requests are still rate-limited");
            Run(40, host, a, b);
            Check(a.LastStateCheck.StartsWith("State check: in step"), "and the manual one brings it back in step");
            host.Stop(); a.Stop(); b.Stop();
        }

        // ---- a newcomer at the menu while the host cannot save; a stuck client
        {
            var fh = new FakeGame("lag-nh"); var fc = new FakeGame("lag-nc"); fc.InGame = false; fh.CanSave = false; fc.OnLoad = () => fc.InGame = true;
            File.WriteAllBytes(Path.Combine(fh.SaveFolder, "older.zks"), new byte[] { 1, 2, 3, 4 });
            var sh = Lagged(fh); var sc = Lagged(fc);
            sh.StartHost(port + 2, "H"); sc.Join("127.0.0.1", port + 2, "C"); Run(5, sh, sc);
            Check(fc.Loads == 0, "host in a fight, newcomer at the menu: nothing sent at first");
            Run(25, sh, sc);
            Check(fc.Loads == 1 && fh.SavesStarted == 0, "the newest existing save is sent after the wait (" + fc.Loads + ")");
            Run(40, sh, sc);
            Check(fc.Loads == 1, "and only once");
            sc.RequestResync(true); Run(30, sh, sc);
            Check(fc.Loads == 2, "a stuck client gets the newest existing save during the fight (" + fc.Loads + ")");
            sh.Stop(); sc.Stop();
        }

        // ---- a deal made on a client
        {
            var th = new FakeGame("lag-th"); var tc = new FakeGame("lag-tc");
            th.Inv.Gold = tc.Inv.Gold = 622;
            var sh = Lagged(th); var sc = Lagged(tc);
            sh.StartHost(port + 3, "H"); sc.Join("127.0.0.1", port + 3, "C"); Run(6, sh, sc);
            sc.SendGame("trade", new Dictionary<string, string> { { "money", "-15" } });
            sc.NoteLocalTrade(new[] { "scroll", "potion" });
            tc.Inv.Gold = 607; tc.Inv.Items["scroll"] = 1; tc.Inv.Items["potion"] = 2;
            Func<bool> bounced = () => tc.Inv.Gold != 607 || tc.Inv.Items["potion"] != 2 || tc.Inv.Items["scroll"] != 1;
            bool early = Ever(1, bounced, sh, sc);
            th.Inv.Gold = 607; th.Inv.Items["scroll"] = 1; th.Inv.Items["potion"] = 2;
            bool later = Ever(12, bounced, sh, sc);
            Check(!early && !later && th.GameMessages.Any(m => m.EndsWith("money=-15")), "a client's deal does not flicker back while the host's figures catch up (early " + early + ", later " + later + ")");
            sh.Stop(); sc.Stop();
        }

        // ---- a 5 MB save over TCP, and over Steam (fake, with refused sends), both delayed and lossy
        {
            var rng = new Random(3); var save = new byte[5 * 1024 * 1024 + 777]; rng.NextBytes(save);
            var hg = new FakeGame("lag-bh"); var ag = new FakeGame("lag-ba");
            File.WriteAllBytes(Path.Combine(hg.SaveFolder, "Big.zks"), save);
            var host = Lagged(hg); var a = Lagged(ag); host.AutoSendSaves = false;
            host.StartHost(port + 4, "H"); a.Join("127.0.0.1", port + 4, "A"); Run(4, host, a);
            host.SendLatestSave();
            double started = Clock; double doneAt = -1;
            for (int i = 0; i < 1200 && doneAt < 0; i++) { Run(0.05, host, a); if (ag.LoadedBytes != null) doneAt = Clock; }
            Check(ag.LoadedBytes != null && ag.LoadedBytes.SequenceEqual(save), "a 5 MB save arrives intact over TCP (" + (doneAt < 0 ? "not done" : (doneAt - started).ToString("0.0") + " s") + ")");
            host.Stop(); a.Stop();

            var hub = new FakeSteamHub { MaxPacket = 1024 * 1024, FailEvery = 4 };
            var hs = new FakeSteam(hub, 101); var cs = new FakeSteam(hub, 102);
            var hg2 = new FakeGame("lag-ph"); var ag2 = new FakeGame("lag-pa");
            File.WriteAllBytes(Path.Combine(hg2.SaveFolder, "Big.zks"), save);
            var h2 = Lagged(hg2); var a2 = Lagged(ag2); h2.AutoSendSaves = false;
            var ht = P2PTransport.Host(hs, "TestMod");
            h2.StartHost(ht, "H", "Opening a Steam lobby..."); Run(1, h2);
            a2.Join(P2PTransport.Join(cs, ht.LobbyId, "TestMod"), "A", "Joining through Steam...");
            // The Steam transport's own knocking and housekeeping run on real seconds, so give it real time.
            for (int i = 0; i < 500 && a2.Status != "Joined"; i++) { Run(0.05, h2, a2); TW.Nap(10); }
            Run(3, h2, a2);
            Check(a2.Status == "Joined", "joined through the (fake) Steam lobby with the delay (" + a2.Status + ")");
            h2.SendLatestSave();
            started = Clock; doneAt = -1;
            for (int i = 0; i < 1200 && doneAt < 0; i++) { Run(0.05, h2, a2); if (ag2.LoadedBytes != null) doneAt = Clock; }
            Check(ag2.LoadedBytes != null && ag2.LoadedBytes.SequenceEqual(save), "a 5 MB save arrives intact over Steam pieces with refused sends (" + (doneAt < 0 ? "not done" : (doneAt - started).ToString("0.0") + " s") + ")");
            h2.Stop(); a2.Stop();
        }
        _tag = "";
    }
}

/// <summary>Records what a LagTransport hands on, by lane, against the test's clock.</summary>
class LaneRecorder : ITransport, ISendLanes
{
    public Func<double> Clock;
    public List<Tuple<double, bool, byte[]>> Out = new List<Tuple<double, bool, byte[]>>();
    public int ConnectionCount { get { return 1; } }
    public void Poll() { }
    public bool TryDequeue(out NetEvent e) { e = null; return false; }
    public void Send(int connId, byte[] payload) { Out.Add(Tuple.Create(Clock(), false, payload)); }
    public void SendBulk(int connId, byte[] payload) { Out.Add(Tuple.Create(Clock(), true, payload)); }
    public long BulkBytesWaiting(int connId) { return 0; }
    public void Disconnect(int connId) { }
    public void Dispose() { }
}

/// <summary>A fake Steam that also says how much it holds for sending (like SteamBackend's GetP2PSessionState).</summary>
/// <summary>C7: records (time, connection, bulk) of what a LagTransport hands on.</summary>
class ConnRecorder : ITransport, ISendLanes
{
    public Func<double> Clock;
    public List<Tuple<double, int, bool, byte[]>> Out = new List<Tuple<double, int, bool, byte[]>>();
    public int ConnectionCount { get { return 3; } }
    public void Poll() { }
    public bool TryDequeue(out NetEvent e) { e = null; return false; }
    public void Send(int connId, byte[] payload) { Out.Add(Tuple.Create(Clock(), connId, false, payload)); }
    public void SendBulk(int connId, byte[] payload) { Out.Add(Tuple.Create(Clock(), connId, true, payload)); }
    public long BulkBytesWaiting(int connId) { return 0; }
    public void Disconnect(int connId) { }
    public void Dispose() { }
}

class QueuedFakeSteam : FakeSteam, IP2PQueueInfo
{
    public int Queued;
    public QueuedFakeSteam(FakeSteamHub hub, ulong id) : base(hub, id) { }
    public int BytesQueuedForSend(ulong to) { return Queued; }
}

/// <summary>
/// #332: a fake Steam whose queue for a peer always holds the newest Window bytes handed to it (it is never empty
/// while traffic flows, and it sends in the order it was given, as real Steam's reliable channel does).
/// </summary>
class FifoFakeSteam : QueuedFakeSteam, IP2PBackend, IP2PQueueInfo
{
    public int Window;
    long _handed;
    public FifoFakeSteam(FakeSteamHub hub, ulong id) : base(hub, id) { }
    public new bool Send(ulong to, byte[] data) { bool ok = base.Send(to, data); if (ok) _handed += data.Length; return ok; }
    public new int BytesQueuedForSend(ulong to) { return (int)Math.Min(Window, _handed); }
}

/// <summary>C10: a fake Steam that takes every send and says how much it holds for each peer.</summary>
class PerPeerQueuedFakeSteam : FakeSteam, IP2PQueueInfo
{
    public Dictionary<ulong, int> QueuedFor = new Dictionary<ulong, int>();
    public PerPeerQueuedFakeSteam(FakeSteamHub hub, ulong id) : base(hub, id) { }
    public int BytesQueuedForSend(ulong to) { int n; return QueuedFor.TryGetValue(to, out n) ? n : 0; }
}

/// <summary>#258: a fake Steam that can refuse every send for now (as Steam does when too much is queued for a peer).</summary>
class RefusingFakeSteam : QueuedFakeSteam, IP2PBackend
{
    public bool Refuse;
    public RefusingFakeSteam(FakeSteamHub hub, ulong id) : base(hub, id) { }
    public new bool Send(ulong to, byte[] data) { return !Refuse && base.Send(to, data); }
}

/// <summary>
/// Thread "lanes": a priority lane and a paced bulk lane, so a save in transfer does not hold up orders, pauses or
/// conversation steps; and pausing the game while a player loads. Ports 12120-12139.
/// </summary>
static class LanesTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) failed++; }
    /// <summary>As LifeTest.Known: a check an open bug makes fail today prints KNOWN and does not count; once it passes it says so.</summary>
    static void Known(string issue, bool ok, string what)
    {
        if (ok) Console.WriteLine("ok   " + what + " (" + issue + " now passes: make this a Check)");
        else Console.WriteLine("KNOWN " + issue + ": " + what);
    }
    static double Clock;
    const float Dt = 0.05f;
    static void Run(double seconds, params Session[] s) { for (double t = 0; t < seconds - 1e-9; t += Dt) { Clock += Dt; foreach (var x in s) x.Update(Dt); TW.Nap(1); } }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(4); } }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(4); } }
    static void Pump(params Session[] s) { for (int i = 0; i < 260; i++) { foreach (var x in s) x.Update(0.02f); TW.Nap(10); } }

    public static int Run()
    {
        // #34: the parts of a many-part list kept while a window is open: all of them, once each, in part order
        {
            Func<int, string, Dictionary<string, string>> part = (n, tag) => new Dictionary<string, string> { { "part", n.ToString() }, { "parts", "3" }, { "tag", tag } };
            var held = new HeldParts();
            held.Hold(part(2, "b")); held.Hold(part(1, "a")); held.Hold(part(3, "c"));
            Check(held.Count == 3, "held parts: three parts arriving while a window is open are all kept, not only the last (" + held.Count + ")");
            held.Hold(part(2, "b2"));
            var all = held.Release();
            Check(all.Count == 3 && string.Join(",", all.Select(p => p["tag"]).ToArray()) == "a,b2,c" && held.Replaced == 1 && held.Count == 0 && held.Release().Count == 0,
                "held parts: released in part order, a part sent again replaces its older copy, and nothing is left afterwards (" + string.Join(",", all.Select(p => p["tag"]).ToArray()) + ")");
            for (int n = 1; n <= HeldParts.Max + 5; n++) held.Hold(part(n, "x"));
            bool again = held.Hold(part(1, "y")), nothing = held.Hold(null), plain = new HeldParts().Hold(new Dictionary<string, string> { { "n", "0" } });
            Check(held.Count == HeldParts.Max && held.Refused == 5 && again && !nothing && plain, "held parts: at most " + HeldParts.Max + " are kept, the rest refused and counted; a kept part can still be replaced; a part without a number is kept (" + held.Count + ", refused " + held.Refused + ")");
            held.Clear();
            Check(held.Count == 0, "held parts: cleared on leaving the area");
        }
        LinkChecks();
        SharedUploadChecks();   // C7
        SaveUnderBandwidth(12120);
        SteamChecks();
        SteamOutboxCap();
        SteamQueueCap();     // C10 (docs/risks/n-player-edge-cases.md)
        SteamFlush();   // audit P2
        SteamReassembly();   // audit P4
        SteamNeverEmpty();   // #68 candidate 2
        SteamBulkUnsent();   // #332
        LoadPause(12125);
        Console.WriteLine(failed == 0 ? "LANES ALL PASSED" : "LANES " + failed + " FAILED");
        return failed;
    }

    /// <summary>LagTransport's simulated link: priority overtakes bulk, bulk keeps its order, the speed is kept.</summary>
    static void LinkChecks()
    {
        double now = 0;
        var inner = new LaneRecorder { Clock = () => now };
        var lag = new LagTransport(inner, 0.1, 0, 0, () => now, 5) { BytesPerSecond = 1024 * 1024 };
        var big = new byte[5 * 1024 * 1024];
        for (int i = 0; i < 20; i++) lag.SendBulk(1, new byte[256 * 1024]);
        lag.SendBulk(1, big);
        for (int i = 0; i < 100; i++) { now += 0.01; lag.Poll(); }
        long waiting = lag.BulkBytesWaiting(1);
        lag.Send(1, new byte[] { 42 });
        double sentAt = now;
        for (int i = 0; i < 1200; i++) { now += 0.01; lag.Poll(); }
        var small = inner.Out.FirstOrDefault(o => !o.Item2);
        double delay = small == null ? -1 : small.Item1 - sentAt;
        double slice = (Transport.SliceBytes + 4) / lag.BytesPerSecond;
        Check(small != null && delay <= 0.1 + slice + 0.02 && delay >= 0.1 - 1e-9, "simulated 1 MB/s link: a small message sent behind 10 MB of bulk waits at most one slice + latency (" + delay.ToString("0.000") + " s, slice " + slice.ToString("0.000") + " s)");
        var bulks = inner.Out.Where(o => o.Item2).ToList();
        Check(bulks.Count == 21 && bulks.Last().Item3 == big && waiting >= 8 * 1024 * 1024, "bulk messages all arrive in their lane, in order; bytes waiting are reported (" + bulks.Count + ", " + (waiting / 1024) + " KB waiting)");
        double last = bulks.Last().Item1;
        double expected = (20 * 256 * 1024 + big.Length) / lag.BytesPerSecond + 0.1;
        Check(Math.Abs(last - expected) < 0.2, "and take as long as the speed says (" + last.ToString("0.00") + " s, expected about " + expected.ToString("0.00") + ")");
        double l, j, p, up;
        Check(LagTransport.TryParseSettings("150 50 5 1024", out l, out j, out p, out up) && up == 1024 && LagTransport.TryParseSettings("150", out l, out j, out p, out up) && up == 0, "lag.txt may give an upload speed in KB/s as a fourth number");
    }

    /// <summary>
    /// C7 (docs/risks/n-player-edge-cases.md): BytesPerSecond is per connection, so a host with three joiners had three
    /// times its upload. SharedUploadBytesPerSecond is one budget for all links; SetLinkBytesPerSecond / SlowLinkOrdinal
    /// make one link slow. Three 1 MB saves sent at once, 50 ms one way, polled every 10 ms.
    /// </summary>
    static void SharedUploadChecks()
    {
        const int MB = 1024 * 1024;
        Func<Action<LagTransport>, int[], double[]> fanOut = (setUp, conns) =>
        {
            double now = 0;
            var inner = new ConnRecorder { Clock = () => now };
            var lag = new LagTransport(inner, 0.05, 0, 0, () => now, 5);
            setUp(lag);
            foreach (int c in conns) lag.SendBulk(c, new byte[MB]);
            for (int i = 0; i < 1000 && inner.Out.Count(o => o.Item3) < conns.Length; i++) { now += 0.01; lag.Poll(); }
            return conns.Select(c => { var got = inner.Out.FirstOrDefault(o => o.Item2 == c && o.Item3); return got == null ? -1 : got.Item1; }).ToArray();
        };
        Func<double[], string> show = a => string.Join(", ", a.Select(x => x.ToString("0.00")).ToArray());
        int[] three = { 1, 2, 3 };

        // the old per-connection speed, unchanged: every link has the whole 256 KB/s, so all three finish at ~4 s together
        double[] old = fanOut(l => l.BytesPerSecond = 256 * 1024, three);
        Check(old.All(t => Math.Abs(t - 4.05) < 0.1), "C7 per-connection upload as before: three 1 MB saves at 256 KB/s each arrive at ~4 s (" + show(old) + ")");

        // one shared 1.2 MB/s upload: 3 MB take ~2.5 s in all, and the links take turns (none is done long before the others)
        double[] shared = fanOut(l => l.SharedUploadBytesPerSecond = 1200 * 1024, three);
        double sharedEnd = 3.0 * (MB + 4 * 32) / (1200 * 1024) + 0.05;
        Check(shared.All(t => t > 0) && Math.Abs(shared.Max() - sharedEnd) < 0.1 && shared.Min() > sharedEnd - 0.2,
            "C7 a shared 1.2 MB/s upload: the three saves share it and all arrive near " + sharedEnd.ToString("0.00") + " s, not at 1 MB / 1.2 MB/s each (" + show(shared) + ")");

        // one slow link (250 KB/s) under the shared upload: it is done at ~4 s; the other two use what it leaves
        double[] slow = fanOut(l => { l.SharedUploadBytesPerSecond = 1200 * 1024; l.SetLinkBytesPerSecond(2, 250 * 1024); }, three);
        Check(slow.All(t => t > 0) && Math.Abs(slow[1] - (MB + 4 * 32) / (250.0 * 1024) - 0.05) < 0.15 && slow[0] < 2.6 && slow[2] < 2.6,
            "C7 one joiner's link at 250 KB/s: its save arrives at ~4.1 s, the other two by 2.6 s (" + show(slow) + ")");

        // a small priority message to an idle joiner waits at most about one slice of the shared upload behind the others' bulk
        {
            double now = 0;
            var inner = new ConnRecorder { Clock = () => now };
            var lag = new LagTransport(inner, 0.05, 0, 0, () => now, 5) { SharedUploadBytesPerSecond = 1200 * 1024 };
            lag.SendBulk(1, new byte[4 * MB]); lag.SendBulk(2, new byte[4 * MB]);
            for (int i = 0; i < 50; i++) { now += 0.01; lag.Poll(); }
            lag.Send(3, new byte[] { 42 });
            double at = now;
            for (int i = 0; i < 100; i++) { now += 0.01; lag.Poll(); }
            var small = inner.Out.FirstOrDefault(o => o.Item2 == 3);
            double wait = small == null ? -1 : small.Item1 - at;
            double slice = (Transport.SliceBytes + 4) / (1200.0 * 1024);
            Check(small != null && wait <= 0.05 + 2 * slice + 0.02, "C7 a priority message to a third joiner is not stuck behind two others' bulk on the shared upload (" + wait.ToString("0.000") + " s)");
        }

        // the profile: the host's links share 1.2 MB/s and the second connection it sends to is the slow one
        NetProfile home, bad;
        bool named = NetProfile.TryGet("four-home", out home) & NetProfile.TryGet("bad-link", out bad);
        var w = home.Wrap(new ConnRecorder { Clock = () => 0 }, () => 0, 3);
        foreach (int c in new[] { 7, 4, 9 }) w.Send(c, new byte[] { 1 });
        Check(named && Math.Abs(w.SharedUploadBytesPerSecond - 1200 * 1024) < 1e-6 && w.BytesPerSecond == 0 && w.LinkBytesPerSecond(4) == 250 * 1024 && w.LinkBytesPerSecond(7) == 0 && w.LinkBytesPerSecond(9) == 0,
            "C7 four-home: 1.2 MB/s shared upload, the second joiner sent to (conn 4 here) at 250 KB/s, the others only shared (" + w.Describe() + ")");
        var b = bad.Wrap(new ConnRecorder { Clock = () => 0 }, () => 0, 3);
        Check(b.SharedUploadBytesPerSecond == 0 && b.SlowLinkOrdinal == 0 && b.BytesPerSecond == 256 * 1024 && !NetProfile.All.Any(p => p.Name == "four-home"),
            "C7 the two-player profiles are unchanged (no shared upload, no slow link) and four-home is not in NetProfile.All");
    }

    /// <summary>A 5 MB save over TCP at 1 MB/s with 100 ms latency: a pause, an order and a conversation step sent during it are not held up.</summary>
    static void SaveUnderBandwidth(int port)
    {
        const double latency = 0.1, bandwidth = 1024 * 1024;
        Func<FakeGame, Session> lagged = g => { var s = new Session(g); s.TransferClock = () => Clock; s.WrapTransport = t => new LagTransport(t, latency, 0, 0, () => Clock, 9) { BytesPerSecond = bandwidth }; return s; };
        var rng = new Random(5); var save = new byte[5 * 1024 * 1024 + 99]; rng.NextBytes(save);
        var hg = new FakeGame("lanes-h"); var ag = new FakeGame("lanes-a"); var bg = new FakeGame("lanes-b");
        File.WriteAllBytes(Path.Combine(hg.SaveFolder, "Big.zks"), save);
        Action<FakeGame> copyHost = g => { g.StoryFlag = hg.StoryFlag; };
        ag.OnLoad = () => copyHost(ag); bg.OnLoad = () => copyHost(bg);
        var host = lagged(hg); var a = lagged(ag); var b = lagged(bg);
        host.AutoSendSaves = false;
        host.StartHost(port, "Hosty");
        a.Join("127.0.0.1", port, "Alice"); b.Join("127.0.0.1", port, "Bob"); Run(4, host, a, b);
        host.Assign("u-amiri", a.LocalId); Run(1, host, a, b);
        Check(a.Status == "Joined" && b.Status == "Joined" && host.Net is ISendLanes, "two clients joined over a 1 MB/s link (" + a.Status + ", " + b.Status + ")");
        int resyncsBefore = a.StoryResyncs + b.StoryResyncs;
        bool judgedEarly = false;

        hg.StoryFlag = "after the save";   // from now on the host's summary describes the state after the save
        host.SendLatestSave();
        double started = Clock, doneAt = -1;
        long mostQueued = 0;
        double pauseSent = -1, pauseSeen = -1, orderSent = -1, orderSeen = -1, stepSent = -1, stepSeen = -1;
        int bExecuted = bg.Executed.Count;
        for (int i = 0; i < 400 && doneAt < 0; i++)
        {
            Run(Dt, host, a, b);
            mostQueued = Math.Max(mostQueued, host.BulkQueued());
            if (ag.LoadedBytes == null && a.LastStateCheck != null && a.LastStateCheck.Contains("story.flag")) judgedEarly = true;
            double t = Clock - started;
            if (pauseSent < 0 && t >= 1.0) { hg.Paused = true; pauseSent = Clock; }
            if (orderSent < 0 && t >= 2.0) { a.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true, X = 77 }); orderSent = Clock; }
            if (stepSent < 0 && t >= 3.0) { host.SendGame("dialog.answer", new Dictionary<string, string> { { "answer", "x" } }); stepSent = Clock; }
            if (pauseSent >= 0 && pauseSeen < 0 && ag.Paused && bg.Paused) pauseSeen = Clock;
            if (orderSent >= 0 && orderSeen < 0 && bg.Executed.Count > bExecuted) orderSeen = Clock;
            if (stepSent >= 0 && stepSeen < 0 && ag.GameMessages.Any(m => m.Contains("dialog.answer"))) stepSeen = Clock;
            if (ag.LoadedBytes != null && bg.LoadedBytes != null) doneAt = Clock;
        }
        double took = doneAt - started;
        Check(doneAt > 0 && ag.LoadedBytes.SequenceEqual(save) && bg.LoadedBytes.SequenceEqual(save), "the 5 MB save arrives intact at both (" + (doneAt < 0 ? "not done" : took.ToString("0.0") + " s") + ")");
        Check(doneAt > 0 && took >= save.Length / bandwidth * 0.9, "and the link's speed really held it back (" + took.ToString("0.0") + " s for " + (save.Length / 1024) + " KB at 1024 KB/s)");
        // Bound: one slice ahead on the link, the latency, and a frame or two on each side of the simulated clock.
        double bound = (Transport.SliceBytes + 4) / bandwidth + latency + 5 * Dt + 1e-6;   // 5 steps: one more on a busy machine (seen 0.30 s against 0.28 s)
        double pauseDelay = pauseSeen - pauseSent, orderDelay = orderSeen - orderSent, stepDelay = stepSeen - stepSent;
        Check(pauseSeen > 0 && pauseDelay <= bound, "a host pause sent 1 s into the save reaches both clients within one slice + latency (" + pauseDelay.ToString("0.00") + " s, bound " + bound.ToString("0.00") + " s)");
        Check(orderSeen > 0 && orderDelay <= bound + latency + Dt, "a client's order relayed by the host during the save reaches the other client without waiting for it (" + orderDelay.ToString("0.00") + " s)");
        Check(stepSeen > 0 && stepDelay <= bound && stepSeen < doneAt - 1, "a conversation step sent during the save arrives within one slice + latency, long before the save ends (" + stepDelay.ToString("0.00") + " s)");
        Check(mostQueued > 0 && mostQueued <= Session.MaxBulkQueuedBytes + Protocol.SaveChunkBytes + 64 * 1024, "the save is paced: at most " + (mostQueued / 1024) + " KB queued in the bulk lanes at any time (limit " + (Session.MaxBulkQueuedBytes / 1024) + " KB, plus a piece still on its way through the inner transport)");
        Check(!judgedEarly && a.StoryResyncs + b.StoryResyncs == resyncsBefore && a.StoryRepairsAsked + b.StoryRepairsAsked == 0, "the host's summaries that overtake the save are not judged before it is loaded: no difference reported, no repair or resync asked");
        Run(14, host, a, b);
        Check(a.LastStateCheck != null && a.LastStateCheck.StartsWith("State check: in step") && a.StoryResyncs + b.StoryResyncs == resyncsBefore, "after loading, the client is in step (" + a.LastStateCheck + ")");
        Check(host.SaveNotice.StartsWith("Sent"), "the host says the save was sent once the lane is empty (" + host.SaveNotice + ")");
        SaveTimingLines(hg, ag, bg, a, b, save.Length, bandwidth);

        // bulk game messages: to one player or all, in their own lane, in order among themselves
        ag.GameMessages.Clear(); bg.GameMessages.Clear();
        var pad = new string('p', 300 * 1024);
        Check(host.SendGameBulk("lanes.test", new Dictionary<string, string> { { "n", "1" }, { "pad", pad } }, b.LocalId), "a bulk game message to one player is accepted");
        host.SendGameBulk("lanes.test", new Dictionary<string, string> { { "n", "2" }, { "pad", pad } });
        host.SendGame("lanes.small", new Dictionary<string, string> { { "n", "3" } });
        Run(3, host, a, b);
        Func<FakeGame, string> order = g => string.Join(" ", g.GameMessages.Where(m => m.Contains(":lanes.")).Select(m => m.Split(':')[1] + (m.Contains("n=1") ? "#1" : m.Contains("n=2") ? "#2" : "#3")).ToArray());
        Check(order(bg) == "lanes.small#3 lanes.test#1 lanes.test#2" && order(ag) == "lanes.small#3 lanes.test#2", "bulk game messages reach the right players, in order, and a small one sent after them overtakes them (A: " + order(ag) + "; B: " + order(bg) + ")");
        a.SendGameBulk("lanes.up", new Dictionary<string, string> { { "pad", pad } }); Run(2, host, a, b);
        Check(hg.GameMessages.Any(m => m.StartsWith(a.LocalId + ":lanes.up:")), "a client's bulk game message reaches the host");
        Check(!host.SendGameBulk("lanes.huge", new Dictionary<string, string> { { "pad", new string('h', Protocol.MaxMessageBytes) } }) && hg.Logs.Any(x => x.Contains("too large")), "a bulk message over the size limit is refused with a log line");
        host.Stop(); a.Stop(); b.Stop();
    }

    /// <summary>#259: both sides log the save handoff's size, time and rate, and the joined copies their load time.</summary>
    static void SaveTimingLines(FakeGame hg, FakeGame ag, FakeGame bg, Session a, Session b, long size, double bandwidth)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        double want = bandwidth / 1024;
        Func<string, double> rateOf = line =>
        {
            var m = System.Text.RegularExpressions.Regex.Match(line ?? "", @"\((\d+) KB/s\)");
            return m.Success ? double.Parse(m.Groups[1].Value, inv) : -1;
        };
        Func<double, bool> near = r => r > 0 && Math.Abs(r - want) <= want * 0.2;
        foreach (Session s in new[] { a, b })
        {
            string sent = hg.Logs.LastOrDefault(l => l.Contains("Co-op: save sent to player " + s.LocalId + ": " + (size / 1024) + " KB in "));
            Check(sent != null && near(rateOf(sent)), "#259: the host logs the save sent to player " + s.LocalId + " with its size, time and a rate within 20 % of the link's " + want + " KB/s (" + (sent ?? "no line") + ")");
        }
        var backs = hg.Logs.Where(l => l.Contains(" is back in the game after loading (")).ToList();
        Check(backs.Count >= 2 && backs.All(l => l.Contains(" s after the save was sent, ") && l.EndsWith(" s in all)")), "#259: the host logs, for each player, how long after the save was sent they were back in the game (" + string.Join(" | ", backs.ToArray()) + ")");
        foreach (FakeGame g in new[] { ag, bg })
        {
            string begin = g.Logs.LastOrDefault(l => l.Contains("Co-op: receiving the host's save ("));
            string got = g.Logs.LastOrDefault(l => l.Contains("Host's save received: " + size + " bytes in "));
            string loaded = g.Logs.LastOrDefault(l => l.Contains("Co-op: the host's save loaded in "));
            Check(begin != null && begin.Contains("(" + (size / 1024) + " KB)"), "#259: the joined copy logs the save's size when it begins to arrive (" + (begin ?? "no line") + ")");
            Check(got != null && near(rateOf(got)), "#259: the joined copy logs the transfer time and a rate within 20 % of the link's (" + (got ?? "no line") + ")");
            Check(loaded != null && loaded.Contains(" s from its first piece to back in the game)"), "#259: the joined copy logs its load time (" + (loaded ?? "no line") + ")");
            Check(loaded != null && loaded.Contains(" s from its first piece to back in the game); memory before/peak/after: managed "), "#424: the load line carries the memory before, at the peak and after the load");
        }
        Check(!hg.Logs.Any(l => l.StartsWith("Co-op: save sent to") && (l.Contains("Alice") || l.Contains("Bob"))), "#259: the new host lines name players by id, not by name (#79)");
        Check(Session.TransferRate(2 * 1024 * 1024, 2) == "1024 KB/s" && Session.TransferRate(5, 0) == "at once" && Session.Secs(1.26) == "1.3" && Session.Secs(-1) == "0.0", "#259: rate and seconds are written the same on every machine");
    }

    /// <summary>Audit P2: FlushPriority hands priority packets sent after Poll to Steam at once, in order behind the
    /// ones Steam refused earlier, and leaves bulk pieces to Poll.</summary>
    static void SteamFlush()
    {
        var hub = new FakeSteamHub();
        var hs = new RefusingFakeSteam(hub, 311) { Queued = 0 }; var cs = new FakeSteam(hub, 312);
        var ht = P2PTransport.Host(hs, "TestMod"); ht.Poll();
        var ct = P2PTransport.Join(cs, ht.LobbyId, "TestMod");
        hs.Accept(312);
        int conn = -1; NetEvent e;
        for (int i = 0; i < 20 && conn < 0; i++) { ct.Poll(); ht.Poll(); while (ht.TryDequeue(out e)) if (e.Kind == NetEventKind.Connected) conn = e.ConnId; }
        for (int i = 0; i < 5; i++) { ct.Poll(); ht.Poll(); }
        while (ct.TryDequeue(out e)) { }
        Check(conn > 0, "Steam flush: a joiner is connected");
        Func<byte, int, byte[]> msg = (type, n) => { var b = new byte[64]; b[0] = type; b[1] = (byte)n; return b; };
        Func<List<string>> read = () => { var got = new List<string>(); ct.Poll(); NetEvent ev; while (ct.TryDequeue(out ev)) if (ev.Kind == NetEventKind.Data) got.Add(ev.Data[0] == (byte)MsgType.SaveChunk ? "bulk" : "g" + ev.Data[1]); return got; };
        ht.Send(conn, msg((byte)MsgType.Game, 1));
        Check(read().Count == 0, "Steam flush: without it a send waits in the outbox for the next Poll");
        ht.FlushPriority();
        var got1 = read();
        Check(got1.Count == 1 && got1[0] == "g1", "Steam flush: FlushPriority hands it over with no Poll on the sender (" + string.Join(" ", got1.ToArray()) + ")");
        hs.Refuse = true;
        ht.Send(conn, msg((byte)MsgType.Game, 2));
        ht.FlushPriority();
        ht.Send(conn, msg((byte)MsgType.Game, 3));
        hs.Refuse = false;
        ht.SendBulk(conn, Protocol.Encode(new Message { Type = MsgType.SaveChunk, Bytes = new byte[100] }));
        ht.FlushPriority();
        var got2 = read();
        Check(string.Join(" ", got2.ToArray()) == "g2 g3", "Steam flush: a packet Steam refused goes first, then the newer one; no bulk piece (" + string.Join(" ", got2.ToArray()) + ")");
        ht.Poll();
        var got3 = read();
        Check(got3.Count == 1 && got3[0] == "bulk", "Steam flush: the bulk piece still leaves at Poll (" + string.Join(" ", got3.ToArray()) + ")");
        ht.Send(conn, msg((byte)MsgType.Game, 5));
        ht.Dispose();
        int sends = hub.Sends;
        ht.FlushPriority();
        Check(hub.Sends == sends, "Steam flush: a closed transport sends nothing (" + (hub.Sends - sends) + ")");
        var waiting = P2PTransport.Join(new FakeSteam(hub, 313), 999999, "TestMod");
        waiting.Send(1, msg((byte)MsgType.Game, 4));
        sends = hub.Sends;
        waiting.FlushPriority();
        Check(hub.Sends == sends, "Steam flush: a joiner still looking for its lobby sends nothing (" + (hub.Sends - sends) + ")");
        waiting.Dispose(); ct.Dispose();
    }

    /// <summary>Audit P4: the joined side keeps one reassembly stream per lane between messages; each message still
    /// arrives whole and on its own (no bytes of the one before), also after one that grew the stream past the keep size.</summary>
    static void SteamReassembly()
    {
        var hub = new FakeSteamHub();
        var hs = new FakeSteam(hub, 321); var cs = new FakeSteam(hub, 322);
        var ht = P2PTransport.Host(hs, "TestMod"); ht.Poll();
        var ct = P2PTransport.Join(cs, ht.LobbyId, "TestMod");
        hs.Accept(322);
        int conn = -1; NetEvent e;
        for (int i = 0; i < 20 && conn < 0; i++) { ct.Poll(); ht.Poll(); while (ht.TryDequeue(out e)) if (e.Kind == NetEventKind.Connected) conn = e.ConnId; }
        for (int i = 0; i < 5; i++) { ct.Poll(); ht.Poll(); }
        while (ct.TryDequeue(out e)) { }
        Check(conn > 0, "Steam reassembly: a joiner is connected");
        Func<byte, int, byte, byte[]> body = (type, size, fill) => { var b = new byte[size]; for (int i = 1; i < size; i++) b[i] = (byte)(fill + i); b[0] = type; return b; };
        var sent = new List<byte[]>
        {
            body((byte)MsgType.SaveChunk, Protocol.SaveChunkBytes + 5, 1),                       // a whole save piece in bulk pieces
            body((byte)MsgType.SaveChunk, 40 * 1024, 7),                                          // a shorter one after it
            body((byte)MsgType.SaveChunk, P2PTransport.ReceiveKeepBytes + 100 * 1024, 9),       // grows the stream past the keep size
            body((byte)MsgType.SaveChunk, 50 * 1024, 3),
        };
        foreach (byte[] b in sent) ht.SendBulk(conn, b);
        var bigPriority = body((byte)MsgType.Game, P2PTransport.PieceBytes * 2 + 17, 5);
        var smallPriority = body((byte)MsgType.Game, 300, 11);
        ht.Send(conn, bigPriority); ht.Send(conn, smallPriority);
        var got = new List<byte[]>();
        for (int i = 0; i < 400 && got.Count < 6; i++) { ht.Poll(); ct.Poll(); while (ct.TryDequeue(out e)) if (e.Kind == NetEventKind.Data) got.Add(e.Data); }
        var bulkGot = got.Where(g => g[0] == (byte)MsgType.SaveChunk).ToList();
        var prioGot = got.Where(g => g[0] == (byte)MsgType.Game).ToList();
        bool bulkSame = bulkGot.Count == sent.Count && Enumerable.Range(0, sent.Count).All(i => bulkGot[i].SequenceEqual(sent[i]));
        bool prioSame = prioGot.Count == 2 && prioGot[0].SequenceEqual(bigPriority) && prioGot[1].SequenceEqual(smallPriority);
        Check(bulkSame, "Steam reassembly: four bulk messages of different sizes arrive whole, in order, each exactly as sent (" + string.Join(",", bulkGot.Select(g => g.Length.ToString()).ToArray()) + ")");
        Check(prioSame, "Steam reassembly: a split priority message and the one after it arrive exactly as sent (" + string.Join(",", prioGot.Select(g => g.Length.ToString()).ToArray()) + ")");
        Check(got.Count == 6 && !ReferenceEquals(bulkGot[0], bulkGot.Count > 1 ? bulkGot[1] : null), "Steam reassembly: every message is its own array");
        ht.Dispose(); ct.Dispose();
    }

    /// <summary>
    /// #258: the Steam transport's priority queue has a cap. While Steam refuses everything, queued snapshots beyond the
    /// newest are thrown away once it holds more than OutboxTrimBytes (other messages stay, in order); still more than
    /// OutboxCloseBytes and the connection is closed. Each with a log line (a Note event). Steam's own queue counts too.
    /// </summary>
    static void SteamOutboxCap()
    {
        var hub = new FakeSteamHub();
        var hs = new RefusingFakeSteam(hub, 301) { Queued = 0 }; var cs = new FakeSteam(hub, 302);
        var ht = P2PTransport.Host(hs, "TestMod"); ht.Poll();
        var ct = P2PTransport.Join(cs, ht.LobbyId, "TestMod");
        hs.Accept(302);   // the host's housekeeping would, within 2 s
        int conn = -1; NetEvent e;
        for (int i = 0; i < 20 && conn < 0; i++) { ct.Poll(); ht.Poll(); while (ht.TryDequeue(out e)) if (e.Kind == NetEventKind.Connected) conn = e.ConnId; }
        for (int i = 0; i < 5; i++) { ct.Poll(); ht.Poll(); }
        while (ct.TryDequeue(out e)) { }
        Check(conn > 0, "Steam outbox: a joiner is connected (connection " + conn + ")");
        ht.OutboxTrimBytes = 100 * 1024; ht.OutboxCloseBytes = 400 * 1024;
        Func<byte, int, byte[]> msg = (type, n) => { var b = new byte[10 * 1024]; b[0] = type; b[1] = (byte)n; return b; };
        hs.Refuse = true;
        ht.Send(conn, msg((byte)MsgType.Game, 1));
        for (int i = 0; i < 20; i++) { ht.Send(conn, msg((byte)MsgType.Snapshot, 100 + i)); ht.Poll(); }
        ht.Send(conn, msg((byte)MsgType.Game, 2));
        ht.Poll();
        long waiting = ht.PriorityBytesWaiting(conn);
        var notes = new List<string>();
        while (ht.TryDequeue(out e)) if (e.Kind == NetEventKind.Note) notes.Add(e.Text);
        Check(ht.SnapshotsDropped > 0 && waiting <= ht.OutboxTrimBytes + 12 * 1024 && waiting > 20 * 1024, "Steam outbox: past the trim mark queued snapshots are thrown away (" + ht.SnapshotsDropped + " dropped, " + (waiting / 1024) + " KB waiting)");
        Check(notes.Count == 1 && notes[0].Contains("thrown away"), "and one log line says so (" + (notes.Count > 0 ? notes[0] : "none") + ")");
        hs.Queued = 50 * 1024;
        Check(ht.PriorityBytesWaiting(conn) == waiting + 50 * 1024, "Steam's own queue for the peer counts as waiting");
        hs.Queued = 0; hs.Refuse = false;
        for (int i = 0; i < 5; i++) { ht.Poll(); ct.Poll(); }
        var got = new List<string>();
        while (ct.TryDequeue(out e)) if (e.Kind == NetEventKind.Data) got.Add((e.Data[0] == (byte)MsgType.Snapshot ? "s" : "g") + e.Data[1]);
        int gotSnaps = got.Count(x => x.StartsWith("s"));
        Check(got.Count >= 3 && got.First() == "g1" && got.Last() == "g2" && got[got.Count - 2] == "s119" && gotSnaps < 20 - ht.SnapshotsDropped + 1 && ht.PriorityBytesWaiting(conn) == 0, "once Steam takes again: the other messages in order, the newest snapshot, none of the dropped ones (" + string.Join(" ", got.ToArray()) + ")");
        hs.Refuse = true;
        for (int i = 0; i < 45; i++) ht.Send(conn, msg((byte)MsgType.Game, i));
        bool closed = false;
        notes.Clear();
        while (ht.TryDequeue(out e)) { if (e.Kind == NetEventKind.Disconnected && e.ConnId == conn) closed = true; if (e.Kind == NetEventKind.Note) notes.Add(e.Text); }
        Check(closed && ht.PriorityBytesWaiting(conn) == -1 && notes.Any(n => n.Contains("closed")), "past the close mark with nothing left to throw away, the connection is closed with a log line (" + (notes.Count > 0 ? notes.Last() : "none") + ")");
        ht.Dispose(); ct.Dispose();
    }

    /// <summary>
    /// C10: Steam takes every send but holds it (a slow but alive peer): the trim and close marks count Steam's queue
    /// for the peer too, not only what Steam refused. Past the trim mark a line names the peer and both figures; past
    /// the close mark the connection is closed, since what Steam holds cannot be taken back. Each peer on its own.
    /// </summary>
    static void SteamQueueCap()
    {
        var hub = new FakeSteamHub();
        var hs = new PerPeerQueuedFakeSteam(hub, 311); var cs = new FakeSteam(hub, 312); var ds = new FakeSteam(hub, 313);
        var ht = P2PTransport.Host(hs, "TestMod"); ht.Poll();
        var ct = P2PTransport.Join(cs, ht.LobbyId, "TestMod");
        var dt = P2PTransport.Join(ds, ht.LobbyId, "TestMod");
        hs.Accept(312); hs.Accept(313);
        var conns = new Dictionary<int, bool>(); NetEvent e;
        for (int i = 0; i < 30 && conns.Count < 2; i++) { ct.Poll(); dt.Poll(); ht.Poll(); while (ht.TryDequeue(out e)) if (e.Kind == NetEventKind.Connected) conns[e.ConnId] = true; }
        for (int i = 0; i < 5; i++) { ct.Poll(); dt.Poll(); ht.Poll(); }
        while (ct.TryDequeue(out e)) { } while (dt.TryDequeue(out e)) { } while (ht.TryDequeue(out e)) { }
        Check(conns.Count == 2, "Steam queue: two joiners are connected (" + conns.Count + ")");
        if (conns.Count < 2) { ht.Dispose(); ct.Dispose(); dt.Dispose(); return; }
        int slow = conns.Keys.Min(), fast = conns.Keys.Max();
        ht.OutboxTrimBytes = 100 * 1024; ht.OutboxCloseBytes = 400 * 1024;
        // which Steam user the slow connection is: the one whose queue moves its PriorityBytesWaiting
        hs.QueuedFor[312] = 7; ulong slowId = ht.PriorityBytesWaiting(slow) == 7 ? 312UL : 313UL; hs.QueuedFor[312] = 0;
        byte[] order = new byte[1024]; order[0] = (byte)MsgType.Game;
        var notes = new List<string>(); bool closedSlow = false, closedFast = false;
        Action drain = () => { while (ht.TryDequeue(out e)) { if (e.Kind == NetEventKind.Note) notes.Add(e.Text); if (e.Kind == NetEventKind.Disconnected) { if (e.ConnId == slow) closedSlow = true; if (e.ConnId == fast) closedFast = true; } } };
        hs.QueuedFor[slowId] = 150 * 1024;   // Steam took it all and holds 150 KB for the slow peer
        ht.Send(slow, order); ht.Send(fast, order); ht.Poll(); drain();
        Check(!closedSlow && !closedFast && notes.Count == 1 && notes[0].Contains("connection " + slow + " ") && notes[0].Contains("150 KB in Steam's queue"),
            "Steam queue: past the trim mark with nothing refused, a line names the slow peer and Steam's figure; nobody is closed (" + string.Join(" | ", notes.ToArray()) + ")");
        hs.QueuedFor[slowId] = 500 * 1024;   // still growing: past the close mark
        notes.Clear();
        ht.Send(slow, order); ht.Send(fast, order); ht.Poll(); drain();
        Check(closedSlow && !closedFast && ht.PriorityBytesWaiting(slow) == -1 && ht.PriorityBytesWaiting(fast) >= 0 && notes.Any(n => n.Contains("closed") && n.Contains("500 KB in Steam's queue")),
            "Steam queue: past the close mark in Steam's own queue the slow peer's connection is closed with a line; the other peer stays (" + string.Join(" | ", notes.ToArray()) + ")");
        ht.Dispose(); ct.Dispose(); dt.Dispose();
    }

    /// <summary>The Steam transport's bulk pieces: priority first, paced by what Steam holds.</summary>
    static void SteamChecks()
    {
        var hub = new FakeSteamHub();
        var hs = new QueuedFakeSteam(hub, 201) { Queued = -1 }; var cs = new FakeSteam(hub, 202);
        var hg = new FakeGame("lanes-sh"); var ag = new FakeGame("lanes-sa");
        var host = new Session(hg); var a = new Session(ag); host.AutoSendSaves = false;
        var ht = P2PTransport.Host(hs, "TestMod");
        host.StartHost(ht, "H", "Opening..."); Pump(host);
        a.Join(P2PTransport.Join(cs, ht.LobbyId, "TestMod"), "A", "Joining..."); Pump(host, a);
        Check(a.Status == "Joined", "joined through the fake Steam lobby (" + a.Status + ")");
        var pad = new string('s', 700 * 1024);
        ag.GameMessages.Clear();
        host.SendGameBulk("lanes.big", new Dictionary<string, string> { { "pad", pad } });
        host.SendGame("lanes.small", null);
        host.Update(0.02f); a.Update(0.02f);
        Check(ag.GameMessages.Count == 1 && ag.GameMessages[0].Contains("lanes.small") && host.BulkQueued() > 500 * 1024, "Steam: a small message sent after 700 KB of bulk arrives first; the bulk is handed over a piece budget at a time (" + (host.BulkQueued() / 1024) + " KB still waiting)");
        for (int i = 0; i < 30; i++) { host.Update(0.02f); a.Update(0.02f); }
        Check(ag.GameMessages.Count == 2 && ag.GameMessages[1].Contains("pad=" + pad) && host.BulkQueued() == 0, "and the bulk message arrives whole after it");
        hs.Queued = 100 * 1024;
        host.SendGameBulk("lanes.held", new Dictionary<string, string> { { "pad", new string('h', 200 * 1024) } });
        for (int i = 0; i < 10; i++) { host.Update(0.02f); a.Update(0.02f); }
        Check(ag.GameMessages.Count == 2 && host.BulkQueued() >= 100 * 1024 + 150 * 1024, "while Steam holds more than " + (ht.BulkInSteamBytes / 1024) + " KB for the peer, (almost) no bulk is added to it (" + (host.BulkQueued() / 1024) + " KB waiting, Steam's share included)");
        for (int i = 0; i < 9 && ag.GameMessages.Count < 3; i++) { TW.Nap(600); host.Update(0.02f); a.Update(0.02f); }
        Check(ag.GameMessages.Count == 3 && ag.GameMessages[2].Contains("lanes.held"), "should Steam's figure never come down, a piece still goes every half second (no stalled save)");
        hs.Queued = 0;
        host.SendGameBulk("lanes.free", new Dictionary<string, string> { { "pad", new string('f', 200 * 1024) } });
        for (int i = 0; i < 3; i++) { host.Update(0.02f); a.Update(0.02f); }
        Check(ag.GameMessages.Count == 4 && ag.GameMessages[3].Contains("lanes.free"), "and bulk goes at full speed once Steam's queue has drained");
        host.Stop(); a.Stop();
    }

    /// <summary>
    /// #68 candidate 2: Steam's queue for a peer holds the priority lane's traffic too (snapshots four times a second), so
    /// on a real link it is seldom empty. The fake Steam here keeps 20 KB queued all the time, below the bulk pacing mark,
    /// and the whole save is handed over: the host must still say so ("Sent", the "save sent" log line, the player's
    /// phase moving on from "the save is on its way"). Today it does not: #332.
    /// </summary>
    static void SteamNeverEmpty()
    {
        var hub = new FakeSteamHub();
        var hs = new QueuedFakeSteam(hub, 211) { Queued = 0 }; var cs = new FakeSteam(hub, 212);
        var hg = new FakeGame("lanes-qh"); var ag = new FakeGame("lanes-qa");
        var host = new Session(hg); var a = new Session(ag); host.AutoSendSaves = false;
        var ht = P2PTransport.Host(hs, "TestMod");
        host.StartHost(ht, "H", "Opening..."); Pump(host);
        a.Join(P2PTransport.Join(cs, ht.LobbyId, "TestMod"), "A", "Joining..."); Pump(host, a);
        var save = new byte[300 * 1024 + 7]; new Random(3).NextBytes(save);
        File.WriteAllBytes(Path.Combine(hg.SaveFolder, "Queued.zks"), save);
        hs.Queued = 20 * 1024;   // priority traffic Steam has not sent yet, every time it is asked
        host.SendLatestSave();
        for (int i = 0; i < 100 && ag.LoadedBytes == null; i++) { host.Update(0.05f); a.Update(0.05f); }
        for (int i = 0; i < 20; i++) { host.Update(0.05f); a.Update(0.05f); }
        bool arrived = ag.LoadedBytes != null && ag.LoadedBytes.SequenceEqual(save);
        Check(a.Status == "Joined" && arrived, "#68.2 Steam's queue never empty: the 300 KB save arrives whole (" + a.Status + ", " + arrived + ")");
        Check(host.SaveNotice.StartsWith("Sent") && hg.Logs.Any(l => l.StartsWith("Co-op: save sent to player " + a.LocalId + ":")),
            "#68.2/#332 Steam's queue never empty: once the player has the save whole the host says it was sent (" + host.SaveNotice + ")");
        host.Stop(); a.Stop();
    }

    /// <summary>
    /// #332: over a Steam queue that is never empty, the transport still tells when the bulk pieces have left it: Steam
    /// sends in order, so once more than its queue has been handed to it after the last piece, that piece is gone.
    /// </summary>
    static void SteamBulkUnsent()
    {
        var hub = new FakeSteamHub();
        var hs = new FifoFakeSteam(hub, 311) { Window = 20 * 1024 }; var cs = new FakeSteam(hub, 312);
        var ht = P2PTransport.Host(hs, "TestMod"); ht.Poll();
        var ct = P2PTransport.Join(cs, ht.LobbyId, "TestMod");
        hs.Accept(312);
        int conn = -1; NetEvent e;
        for (int i = 0; i < 20 && conn < 0; i++) { ct.Poll(); ht.Poll(); while (ht.TryDequeue(out e)) if (e.Kind == NetEventKind.Connected) conn = e.ConnId; }
        Check(conn > 0, "Steam bulk unsent: a joiner is connected (connection " + conn + ")");
        ht.SendBulk(conn, new byte[100 * 1024]);
        for (int i = 0; i < 200 && ht.BulkBytesWaiting(conn) > hs.Window; i++) { ht.Poll(); ct.Poll(); }
        long unsentAtEnd = ht.BulkBytesUnsent(conn), waitingAtEnd = ht.BulkBytesWaiting(conn);
        Check(unsentAtEnd > 0 && unsentAtEnd <= hs.Window && waitingAtEnd == hs.Window, "every piece handed to Steam: the tail still in its queue counts as unsent (" + unsentAtEnd + " unsent, " + waitingAtEnd + " waiting)");
        var small = new byte[1000]; small[0] = (byte)MsgType.Game;
        for (int i = 0; i < 10; i++) { ht.Send(conn, small); ht.Poll(); ct.Poll(); }
        long partly = ht.BulkBytesUnsent(conn);
        Check(partly > 0 && partly < unsentAtEnd, "10 KB of other messages behind it: less of the bulk can still be in Steam (" + partly + ")");
        for (int i = 0; i < 15; i++) { ht.Send(conn, small); ht.Poll(); ct.Poll(); }
        Check(ht.BulkBytesUnsent(conn) == 0 && ht.BulkBytesWaiting(conn) == hs.Window, "more than Steam's queue handed after the last piece: no bulk unsent, though Steam's queue is still " + (ht.BulkBytesWaiting(conn) / 1024) + " KB");
        ht.Dispose(); ct.Dispose();
    }

    /// <summary>Pausing the game for everyone while a player loads.</summary>
    static void LoadPause(int port)
    {
        var hg = new FakeGame("lp-h"); var ag = new FakeGame("lp-a"); var bg = new FakeGame("lp-b");
        var host = new Session(hg); var a = new Session(ag); var b = new Session(bg);
        host.AutoSendSaves = false;
        bool combat = false;
        host.InCombat = () => combat;
        host.StartHost(port, "Hosty");
        a.Join("127.0.0.1", port, "Alice"); b.Join("127.0.0.1", port, "Bob");
        Until(() => a.Welcomed && b.Welcomed, 10, host, a, b); Fast(2, host, a, b);
        Check(!hg.Paused && !ag.Paused && !bg.Paused && host.PauseForLoadingInCombat && host.PauseForLoadingOutOfCombat, "joined, nobody paused; pausing while someone loads is on by default, in and out of combat");

        // Alice goes into a loading screen and comes back
        ag.InGame = false; Fast(1.5, host, a, b);
        Check(hg.Paused && bg.Paused && host.LoadPauseActive && host.LoadPausesTaken == 1 && host.LoadPauseNotice == "Paused while Alice is loading" && hg.Logs.Contains("Co-op: Paused while Alice is loading"), "a player loading pauses the host and the others, with a line saying why (" + host.LoadPauseNotice + ")");
        Check(b.LoadPauseNotice == "Paused while Alice is loading" && bg.Logs.Any(x => x.Contains("Paused while Alice is loading")), "the other players see the same line (" + b.LoadPauseNotice + ")");
        bg.InGame = false; Fast(1.5, host, a, b);
        Check((host.LoadPauseNotice == "Paused while Alice, Bob are loading" || host.LoadPauseNotice == "Paused while Bob, Alice are loading"), "a second player loading is named too (" + host.LoadPauseNotice + ")");
        ag.InGame = true; Fast(1.5, host, a, b);
        Check(hg.Paused && ag.Paused, "still paused while one of them loads; the one back takes the pause on arrival");
        bg.InGame = true; Fast(1.5, host, a, b);
        Check(!hg.Paused && !ag.Paused && !bg.Paused && !host.LoadPauseActive && host.LoadPauseNotice.Contains("back; unpaused"), "everyone back: unpaused everywhere (" + host.LoadPauseNotice + ")");

        // the game was already paused by a player: left paused afterwards
        hg.Paused = true; Fast(1, host, a, b);
        ag.InGame = false; Fast(1.5, host, a, b);
        Check(hg.Paused && !host.LoadPauseActive, "a player's own pause is not taken over");
        ag.InGame = true; Fast(1.5, host, a, b);
        Check(hg.Paused && ag.Paused && bg.Paused, "and is not undone when the loading player is back");
        hg.Paused = false; Fast(1.5, host, a, b);

        // a player unpauses during the loading pause: their choice stands
        ag.InGame = false; Fast(1.5, host, a, b);
        Check(hg.Paused && host.LoadPauseActive, "loading pause again");
        bg.Paused = false; Fast(1.5, host, a, b);
        Check(!hg.Paused && !bg.Paused && !host.LoadPauseActive && host.LoadPauseNotice.StartsWith("unpaused by a player"), "a player who unpauses during it wins (" + host.LoadPauseNotice + ")");
        Fast(3, host, a, b);
        Check(!hg.Paused && !bg.Paused, "and the game is not paused again while the same player is still loading");
        ag.InGame = true; Fast(1.5, host, a, b);
        Check(!hg.Paused && !ag.Paused, "nor when they come back");

        // a client pauses during the loading pause (unpause, then pause): the pause is theirs and stays
        ag.InGame = false; Fast(1.5, host, a, b);
        // Both of Bob's changes leave his copy before the host's next step (TW.Nap(0) waits until they have arrived). Before,
        // whether the host saw the unpause a step ahead of the pause depended on thread timing, and when it did, its "unpaused
        // by Bob" could reach Bob's copy in the very step his pause was read and undo it (a product race in that order,
        // reported in the pull request, not tested here).
        bg.Paused = false; b.Update(0.05f); bg.Paused = true; b.Update(0.05f); TW.Nap(0); Fast(1.5, host, a, b);
        ag.InGame = true; Fast(1.5, host, a, b);
        Check(hg.Paused && bg.Paused && ag.Paused, "a player's pause made during the loading pause is left in place afterwards");
        hg.Paused = false; Fast(1.5, host, a, b);

        // options: off out of combat; on in combat
        host.PauseForLoadingOutOfCombat = false;
        ag.InGame = false; Fast(1.5, host, a, b);
        Check(!hg.Paused && !host.LoadPauseActive, "with the out-of-combat option off, no pause out of combat");
        combat = true; Fast(1.5, host, a, b);
        Check(hg.Paused && host.LoadPauseActive, "in combat (option on) the game is paused");
        host.PauseForLoadingInCombat = false; Fast(1.5, host, a, b);
        Check(!hg.Paused && !host.LoadPauseActive, "turning the option off lets the mod's own pause go");
        host.PauseForLoadingInCombat = true; Fast(1.5, host, a, b);
        Check(hg.Paused && host.LoadPauseActive, "the option on again: paused again while the player still loads");
        FeatureSwitches.Set("pauseload", false); Fast(1.5, host, a, b);
        Check(!hg.Paused && !host.LoadPauseActive && host.PauseForLoadingInCombat, "switches: pauseload off lets the mod's own pause go (the options stay as they were)");
        FeatureSwitches.Set("pauseload", true); Fast(1.5, host, a, b);
        Check(hg.Paused && host.LoadPauseActive, "switches: pauseload on again pauses again while the player still loads");
        ag.InGame = true; combat = false; host.PauseForLoadingInCombat = true; host.PauseForLoadingOutOfCombat = true; Fast(1.5, host, a, b);

        // not started during a conversation; given up after the time limit
        hg.StoryBusy = true; ag.InGame = false; Fast(1.5, host, a, b);
        Check(!hg.Paused, "no loading pause is started during a conversation or cutscene");
        hg.StoryBusy = false; Fast(1, host, a, b);
        Check(hg.Paused && host.LoadPauseActive, "it starts once the conversation is over");
        host.MaxLoadPauseSeconds = 5; Fast(6, host, a, b);
        Check(!hg.Paused && !host.LoadPauseActive && host.LoadPauseNotice.Contains("still loading after 5 s"), "a loading pause that lasts too long is let go (" + host.LoadPauseNotice + ")");
        ag.InGame = true; host.MaxLoadPauseSeconds = 240; Fast(1.5, host, a, b);

        // the host's own loading screen resets the game's pause: not mistaken for a player's unpause
        ag.InGame = false; Fast(1.5, host, a, b);
        hg.InGame = false; hg.Paused = false; Fast(1, host, a, b); hg.InGame = true; Fast(1.5, host, a, b);
        Check(hg.Paused && host.LoadPauseActive, "after the host's own loading screen the loading pause is taken again");
        ag.InGame = true; Fast(1.5, host, a, b);
        Check(!hg.Paused, "and let go when the player is back");

        // a save handed out and loaded: paused during the client's loading screen, unpaused after
        File.WriteAllBytes(Path.Combine(hg.SaveFolder, "Auto.zks"), new byte[] { 1, 2, 3 });
        bool seen = false;
        ag.OnLoad = () => { };
        host.SendLatestSave();
        for (int i = 0; i < 40; i++) { host.Update(0.05f); a.Update(0.05f); b.Update(0.05f); TW.Nap(5); seen |= hg.Paused && host.LoadPauseActive; }
        Fast(2, host, a, b);
        Check(ag.Loads == 1 && seen && !hg.Paused && !ag.Paused && !bg.Paused, "a save handed out: paused while the client loads it, unpaused when it is back (seen " + seen + ")");

        // stopping while the mod's pause is on undoes it
        ag.InGame = false; Fast(1.5, host, a, b);
        Check(hg.Paused, "paused again for a stop test");
        host.Stop(); Fast(0.5, a, b);
        Check(!hg.Paused, "a host that stops hosting undoes its own loading pause");
        a.Stop(); b.Stop();
    }
}
/// <summary>
/// Thread "time": round trip from the keep-alives, the host's clock on snapshots and digests, values that are still
/// settling left out of the state check, and the client's game clock following the host's. Runs on a simulated
/// clock with LagTransport at 0, 150 and 300 ms one way. Ports 12100-12119.
/// </summary>
static class TimeTest
{
    static int failed;
    static string _tag = "";
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + _tag + what); if (!ok) failed++; }
    static double Clock;
    const float Dt = 0.05f;
    static double _lat, _jit;
    static int _seed = 100;
    static Session Lagged(FakeGame g)
    {
        var s = new Session(g); int seed = _seed++;
        if (_lat > 0) s.WrapTransport = t => new LagTransport(t, _lat, _jit, 0, () => Clock, seed);
        return s;
    }
    /// <summary>Runs the sessions; both game clocks run at real speed, and the client's follows the host's the way GameBridge does it.</summary>
    static void Run(double seconds, Session host, Session client, FakeGame hg, FakeGame cg, Action each = null)
    {
        for (double t = 0; t < seconds; t += Dt)
        {
            Clock += Dt;
            hg.GameHours += Dt / 3600.0;
            cg.GameHours += Dt / 3600.0 * _clientRate;
            host.Update(Dt); client.Update(Dt);
            if (_follow && client.GameClockKnown && _jumper != null && Math.Abs(client.GameClockOffsetSeconds) > ClockFollow.MaxSeconds)
            {
                double j = _jumper.Decide(Clock, true, client.GameClockOffsetSeconds, true);   // #426, as GameBridge.TimeTick
                if (j > 0) { cg.GameHours += j / 3600.0; client.NoteGameClockStep(j); }
            }
            else if (_follow && client.GameClockKnown)
            {
                if (_jumper != null) _jumper.Reset();
                double step = ClockFollow.Step(client.GameClockOffsetSeconds, Dt * _clientRate, ref _following);
                if (step != 0) { cg.GameHours += step / 3600.0; client.NoteGameClockStep(step); }
            }
            double off = (cg.GameHours - hg.GameHours) * 3600;
            if (cg.GameHours < _lastClientHours) _wentBack = true;
            _lastClientHours = cg.GameHours;
            if (each != null) each();
            TW.Nap(1);
        }
    }
    static bool _follow, _following, _wentBack;
    static ClockJump _jumper;
    static double _clientRate = 1, _lastClientHours;

    public static int Run()
    {
        Units();
        Flows(0, 0, 12100, "[no lag] ");
        Flows(0.150, 0.050, 12105, "[150+-50 ms] ");
        Flows(0.300, 0.100, 12110, "[300+-100 ms] ");
        _tag = "";
        Console.WriteLine(failed == 0 ? "TIME ALL PASSED" : "TIME " + failed + " FAILED");
        return failed;
    }

    static void Units()
    {
        // protocol: optional trailing clock; the old fields come first and unchanged, so older builds read them as before
        var snap = new Message { Type = MsgType.Snapshot, Area = "Oleg", Units = new List<UnitSnapshot> { new UnitSnapshot { UnitId = "u", X = 1, Damage = 3 } } };
        byte[] plain = Protocol.Encode(snap);
        snap.HasClock = true; snap.HostTime = 123.25; snap.HostGameHours = 456.5;
        byte[] stamped = Protocol.Encode(snap);
        var back = Protocol.Decode(stamped);
        Check(back.HasClock && back.HostTime == 123.25 && back.HostGameHours == 456.5 && back.Units.Count == 1 && back.Units[0].Damage == 3, "a snapshot carries the host's session and game clock");
        Check(stamped.Length == plain.Length + 16 && plain.SequenceEqual(stamped.Take(plain.Length)) && !Protocol.Decode(plain).HasClock, "the clock is a trailing field: an older snapshot reads without it and an older reader stops before it");
        var dig = new Message { Type = MsgType.Digest, Urgent = true, Values = new Dictionary<string, string> { { "gold", "5" }, { "party.A.pos", "1,2" } } };
        byte[] oldDigest = Protocol.Encode(dig);
        dig.HasClock = true; dig.HostTime = 9; dig.HostGameHours = 10; dig.Ages = new Dictionary<string, float> { { "party.A.pos", 0.34f }, { "gold", 12.5f } };
        byte[] newDigest = Protocol.Encode(dig);
        var d = Protocol.Decode(newDigest);
        Check(d.HasClock && d.HostTime == 9 && Math.Abs(d.Ages["party.A.pos"] - 0.3f) < 0.01 && d.Ages["gold"] == 12.5f && d.Values["gold"] == "5" && d.Urgent, "a digest carries the clock and recent change ages (tenths of a second)");
        Check(oldDigest.SequenceEqual(newDigest.Take(oldDigest.Length)) && !Protocol.Decode(oldDigest).HasClock && Protocol.Decode(oldDigest).Ages.Count == 0, "and an older digest still reads, without ages");

        // round trip meter
        var meter = new RttMeter();
        for (int i = 0; i < 40; i++) meter.Add(0.3 + (i % 2 == 0 ? 0.02 : -0.02));
        Check(Math.Abs(meter.Smoothed - 0.3) < 0.02 && meter.Jitter < 0.05 && meter.Samples == 40, "the round trip meter smooths samples (" + meter.Smoothed.ToString("0.000") + " +/- " + meter.Jitter.ToString("0.000") + ")");
        meter.Add(-5); meter.Add(double.NaN); meter.Add(100);
        Check(meter.Samples == 40, "and ignores nonsense samples");

        // the follow rule: never backwards, limits, start and stop
        bool f = false;
        Check(ClockFollow.Step(0.3, 0.016, ref f) == 0 && !f, "clocks 0.3 s apart are left alone");
        double s1 = ClockFollow.Step(2, 0.016, ref f);
        Check(f && s1 < 0 && -s1 <= 0.016 * ClockFollow.AheadRate + 1e-12, "2 s ahead: held back by at most a tenth of the frame, so the clock still moves forward (" + s1 + ")");
        double s2 = ClockFollow.Step(-2, 0.016, ref f);
        Check(s2 > 0 && s2 <= 0.016 * ClockFollow.BehindRate + 1e-12, "2 s behind: moved forward by at most a fifth of the frame");
        Check(ClockFollow.Step(0.3, 0.016, ref f) != 0 && f, "once following, it goes on below the start threshold");
        Check(ClockFollow.Step(0.05, 0.016, ref f) == 0 && !f, "and stops within 0.1 s");
        Check(ClockFollow.Step(120, 0.016, ref f) == 0 && ClockFollow.Step(-120, 0.016, ref f) == 0, "more than a minute apart is left to the state check");
        Check(ClockFollow.Step(5, 0, ref f) == 0 && ClockFollow.Step(5, 3, ref f) == 0, "nothing while the clock stands still or after a jump");

        // the estimator: a fair reading needs both clocks running alike
        var est = new GameClockEstimator();
        for (int i = 0; i < 12; i++) est.Add(i * 0.25, 1000 + i * 0.25, 50 + i * 0.25, 2002 + i * 0.25, 0.1);
        Check(est.Known && Math.Abs(est.Offset - (1002 - 0.1)) < 1e-6, "estimator: 1002 s minus half a round trip (" + est.Offset + ")");
        var paused = new GameClockEstimator();
        for (int i = 0; i < 12; i++) paused.Add(i * 0.25, 1000 + i * 0.25, 50 + i * 0.25, 2000, 0.1);
        Check(!paused.Known, "no readings while only this copy is paused");
        est.Shift(-0.5);
        Check(Math.Abs(est.Offset - (1001.5 - 0.1)) < 1e-6, "a step of this copy's clock moves the estimate at once");
    }

    static void Flows(double lat, double jit, int port, string tag)
    {
        _lat = lat; _jit = jit; _tag = tag;
        double rtt = 2 * lat;

        // ---- round trip on both sides, and the host's clock followed
        {
            var hg = new FakeGame("time-h"); var cg = new FakeGame("time-c");
            cg.GameHours = hg.GameHours + 3.0 / 3600;   // the client's clock runs 3 s ahead
            var host = Lagged(hg); var c = Lagged(cg);
            host.AutoSendSaves = false;
            _follow = false; _following = false; _wentBack = false; _clientRate = 1; _lastClientHours = 0;
            host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
            Run(14, host, c, hg, cg);
            Check(c.Status == "Joined", "the client joins (" + c.Status + ")");
            double cr = c.RoundTripSeconds, hr = host.RoundTripFor(c.LocalId);
            Check(cr >= rtt - 0.05 && cr <= rtt + 0.2, "the client measures the round trip to the host (" + (int)(cr * 1000) + " ms, network " + (int)(rtt * 1000) + " ms)");
            Check(hr >= rtt - 0.05 && hr <= rtt + 0.2 && Math.Abs(host.RoundTripSeconds - hr) < 1e-9, "the host measures it per player, and its worst is that (" + (int)(hr * 1000) + " ms)");
            Check(host.LagAllowance(4, 2, 8) >= 4 && host.LagAllowance(4, 2, 8) <= 8 && Math.Abs(c.LagAllowance(4, 2, 100) - (4 + 2 * cr)) < 1e-9, "allowances grow with the round trip, within bounds");
            Check(c.GameClockKnown && Math.Abs(c.GameClockOffsetSeconds - 3) < 0.35, "the client knows its game clock is 3 s ahead (" + c.GameClockOffsetSeconds.ToString("0.00") + ")");
            Check(!hg.GameMessages.Any(m => m.Contains(Session.AliveTopic)) && !cg.GameMessages.Any(m => m.Contains(Session.AliveTopic)), "keep-alives with clocks still never reach the game layer");
            string stats = c.NetStats();
            Check(stats.Contains("rtt=") && stats.Contains("clock-offset=+") && stats.Contains("unsettled-total="), "net stats line (" + stats + ")");

            _follow = true;
            Run(40, host, c, hg, cg);
            double off = (cg.GameHours - hg.GameHours) * 3600;
            Check(Math.Abs(off) < 0.3 && !_wentBack, "following, the client's clock comes within 0.3 s of the host's in 40 s and never goes back (" + off.ToString("0.00") + " s)");
            // a client whose clock runs 5% slow (slow frames, its own slow motion) is kept in step
            _clientRate = 0.95;
            Run(30, host, c, hg, cg);
            off = (cg.GameHours - hg.GameHours) * 3600;
            Check(Math.Abs(off) < 0.6 && !_wentBack, "a client clock running 5% slow is kept within 0.6 s (" + off.ToString("0.00") + " s)");
            _clientRate = 1;
            // a minute and more apart: left alone (the state check's repair or the host's save handle that)
            cg.GameHours = hg.GameHours - 300.0 / 3600; _lastClientHours = cg.GameHours;
            Run(8, host, c, hg, cg);
            off = (cg.GameHours - hg.GameHours) * 3600;
            Check(Math.Abs(off + 300) < 0.5, "five minutes behind is not eased (" + off.ToString("0.0") + " s)");
            // #426: the jump sets it to the host's within seconds, through the session's own estimate over the network
            _jumper = new ClockJump();
            Run(15, host, c, hg, cg);
            off = (cg.GameHours - hg.GameHours) * 3600;
            Check(_jumper.Jumps == 1 && Math.Abs(off) < 0.5 + rtt && !_wentBack, "#426: five minutes behind, one jump brings it to the host's (" + off.ToString("0.00") + " s)");
            Run(10, host, c, hg, cg);
            off = (cg.GameHours - hg.GameHours) * 3600;
            Check(_jumper.Jumps == 1 && Math.Abs(off) < 0.3, "#426: and the easing keeps it there, no second jump (" + off.ToString("0.00") + " s)");
            _jumper = null;
            _follow = false;
            host.Stop(); c.Stop();
        }

        // ---- the state check leaves out values that are still on their way
        {
            var hg = new FakeGame("set-h"); var cg = new FakeGame("set-c");
            var host = Lagged(hg); var c = Lagged(cg);
            host.AutoSendSaves = false; c.AutoLoadSaves = false;
            host.StartHost(port + 1, "Hosty"); c.Join("127.0.0.1", port + 1, "Cleo");
            Run(12, host, c, hg, cg);
            Check(c.LastStateCheck != null && c.LastStateCheck.StartsWith("State check: in step"), "starts in step (" + c.LastStateCheck + ")");

            // the host's value changes; the client's copy follows a little later (as a correction would)
            // (the host's digest goes out within a second of the change; the copy here changes after it has arrived)
            hg.Digest["units.dead"] = "1"; cg.Digest["units.dead"] = "1"; Run(8, host, c, hg, cg);
            double follow = lat + _jit + 1.2;
            Func<bool> differs = () => c.LastStateCheck.Contains("units.dead");
            bool everDiffered = false;
            for (int round = 0; round < 4; round++)
            {
                string v = (round + 2).ToString();
                Run(4, host, c, hg, cg);
                hg.Digest["units.dead"] = v; host.SendDigestNow();
                double t0 = Clock;
                Run(3, host, c, hg, cg, () => { if (Clock - t0 >= follow && cg.Digest["units.dead"] != v) cg.Digest["units.dead"] = v; everDiffered |= differs(); });
            }
            Check(!everDiffered && c.UnsettledSkippedTotal > 0, "a value that changed on the host just before its check, and here a moment later, is never reported (" + c.UnsettledSkippedTotal + " left out as settling)");

            // without the rule, the same thing is reported (what happened before)
            c.SettleChecks = false; host.SettleChecks = false; everDiffered = false;
            for (int round = 0; round < 4; round++)
            {
                string v = (round + 10).ToString();
                Run(4, host, c, hg, cg);
                hg.Digest["units.dead"] = v; host.SendDigestNow();
                double t0 = Clock;
                Run(3, host, c, hg, cg, () => { if (Clock - t0 >= follow && cg.Digest["units.dead"] != v) cg.Digest["units.dead"] = v; everDiffered |= differs(); });
            }
            Check(everDiffered, "(with the rule off the same changes are reported as differences)");
            c.SettleChecks = true; host.SettleChecks = true;

            // a real difference that has stood still is reported
            cg.Digest["gold"] = "777";
            Run(16, host, c, hg, cg);
            Check(c.LastStateCheck.Contains("gold: host=100 here=777"), "a difference that has stood still is reported (" + c.LastStateCheck + ")");
            cg.Digest["gold"] = "100";
            Run(12, host, c, hg, cg);
            Check(c.LastStateCheck.StartsWith("State check: in step"), "and in step again once it is gone (" + c.LastStateCheck + ")");

            // a value that never stands still here is still judged now and then
            bool seen = false; int n = 0;
            Run(40, host, c, hg, cg, () => { if (n++ % 10 == 0) cg.Digest["party.A.damage"] = (n / 10).ToString(); seen |= c.LastStateCheck.Contains("party.A.damage"); });
            Check(seen, "a value that never settles is still reported every few checks");
            cg.Digest.Remove("party.A.damage");

            // story keys keep their own rule: judged at once, even just after a change
            Run(12, host, c, hg, cg);
            hg.StoryFlag = "met Linzi"; host.SendDigestNow();
            bool storySeen = false;
            Run(4, host, c, hg, cg, () => { storySeen |= c.LastStateCheck.Contains("story.flag"); });
            Check(storySeen, "a story key that just changed is judged at once, not left out");
            host.Stop(); c.Stop();
        }
    }
}

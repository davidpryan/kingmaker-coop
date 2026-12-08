// Seeded sync fuzzer for the session layer (round 16). Game-free: a host and one to four players, each a real Session on
// a fake game, over in-memory links wrapped in LagTransport on one simulated clock. A seed gives a random schedule
// (orders for own and other players' characters, ownership changes, pauses from either side, host saves and loads,
// a player asking for the host's save, area changes, story changes, state-check rounds, link cuts and reconnects,
// lag/jitter/loss changes, snapshots on an unreliable lane). After the schedule the link heals, nobody acts, and the
// oracles are checked:
//   converge   when quiet, every player's state-check values, area and pause equal the host's
//   twice      no copy applies an order its world already holds (also after a load or a catch-up)
//   stale      no copy applies a snapshot older than one it applied; the host runs no order issued before its own load
//   echo       no player is sent back an order it gave itself
//   settle     after converging, no more resyncs, catch-ups, repairs, save requests or handoffs
//   quiet      in the last quiet window only keep-alive traffic (no orders, saves, repairs, resyncs)
//   refusal    every refusal the host sends reaches the asker while its link stands
//   owners     when quiet, every player agrees with the host who controls and whose each party member is
// Crowd runs (round 20, COOP_FUZZ_CROWD=1; some fixed seeds in the suite) add 20-150 non-party units per area, spawn
// waves made by each copy with its own ids and paired by blueprint, deaths, faction changes, summons, a player reloading
// or reconnecting mid-wave and a player joining mid-scene, with four more oracles:
//   onesided   when quiet, every living host unit is on each player's copy and no player has one the host has not
//   pairs      each host unit stands for one local unit of its blueprint, with the host's death and faction
//   savecap    no player used up its loads of the host's save for one-sided units in one scene
//   traffic    snapshot bytes a second to each player stay under a budget scaled by the units sent
// On failure the seed is printed and the schedule is shrunk (steps removed while the same oracle still fails) to a
// short reproduction, printed as readable steps. Default: a fixed set of seeds; COOP_FUZZ_RUNS=N, COOP_FUZZ_SEED=s
// (first seed), COOP_FUZZ_PLAYERS=1|2|3|4, COOP_FUZZ_KEEP=i,j (replay those steps), COOP_FUZZ_MUTANT=<name>,
// COOP_FUZZ_STRICT=1 (known bugs fail), COOP_FUZZ_CROWD=1 (crowd runs), COOP_FUZZ_TRACE=1 (print a failure's run) for long
// runs, replays and the self-check; COOP_FUZZ_LONG=1 (150-400 steps with bursts at one instant, leave and Rejoin) and
// COOP_FUZZ_SNAPDELTA=1 (snapshot deltas on) for soak runs (tools/fuzz-soak.sh). See docs/fuzz.md.
// Internet runs (2026-12-08, COOP_FUZZ_NET=<profile>|mixed): every link sits on a named internet profile (NetProfile.All:
// delay, jitter, loss per Steam packet, capped upload, stalls) for the whole run, the host's upload is one pipe shared by
// all players, saves weigh COOP_FUZZ_SAVEKB (default 1024 KB in these runs), and extra stalls are drawn from a stream of
// their own. The heal goes back to the profile, not to a perfect link: the oracles must hold on the internet as it is.
// "mixed": the host on good-wifi, player i on NetProfile.All[(i - 1) % n].
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>The fake world of one copy: orders change per-unit sums in the state check; the set of orders a world holds is
/// part of it (saved, loaded, copied by a catch-up). Save, load and area change are loading screens on the fuzz clock.</summary>
class FuzzGame : RepairFakeGame, IGame, IRecoverGame, ITravelGame
{
    public readonly FuzzWorld W; public readonly int Who;
    public double SaveSeconds = 2, LoadSeconds = 4;
    double _saveEnds = -1, _loadEnds = -1; string _pendingArea; bool _travelling; string _arrivalArea;
    string _saveBody;   // the world as it was when the save began
    public readonly HashSet<int> Held = new HashSet<int>();   // order ids this world holds
    public int SnapSeq;                                        // host: snapshots made; client: newest applied
    public int CatchUpsApplied; public string LastSavePath; public double LoadStartedAt = -1;

    public FuzzGame(FuzzWorld w, int who, string n) : base(n) { W = w; Who = who; Digest = new Dictionary<string, string>(); foreach (string u in FuzzWorld.Units) Digest["party." + u + ".sum"] = "0"; }

    /// <summary>Every character of FuzzWorld.Units is a party member (soak, 2026-12-08): FakeGame's party has three, so
    /// with three or four players the characters given to P3 and P4 were no party members, their copies did not take
    /// the host's grant, and those players could not order their own character.</summary>
    public new List<PartySlot> GetParty() { return FuzzWorld.Units.Select(u => new PartySlot { UnitId = u, Name = u.Substring(2) }).ToList(); }

    bool Saving { get { return _saveEnds >= 0 && W.Clock < _saveEnds; } }
    bool Loading { get { return _loadEnds >= 0 && W.Clock < _loadEnds; } }
    void Finish()
    {
        if (_saveEnds >= 0 && W.Clock >= _saveEnds && _gameSave) { _saveEnds = -1; _gameSave = false; }   // the game's own save: no co-op save file
        if (_saveEnds >= 0 && W.Clock >= _saveEnds) { _saveEnds = -1; LastSavePath = Path.Combine(SaveFolder, "Auto_" + SavesStarted + ".zks"); File.WriteAllText(LastSavePath, _saveBody + W.SavePadding); }
        if (_loadEnds >= 0 && W.Clock >= _loadEnds) { _loadEnds = -1; if (_pendingArea != null) base.AreaId = _pendingArea; _arrivalArea = _travelling ? _pendingArea : null; _travelling = false; _pendingArea = null; }
    }
    public new bool InGame { get { Finish(); return !Saving && !Loading && base.InGame; } }
    public new string AreaId { get { Finish(); return base.AreaId; } }
    public new bool SaveInProgress { get { Finish(); return HostSave.Writing(Saving && !_gameSave, false, Saving && _gameSave); } }

    string Body()
    {
        var sb = new StringBuilder("area:" + base.AreaId + "\n");
        sb.Append("flag:" + StoryFlag + "\n");
        foreach (var kv in Digest.OrderBy(k => k.Key, StringComparer.Ordinal)) sb.Append("d:" + kv.Key + "=" + kv.Value + "\n");
        foreach (var kv in Flags.OrderBy(k => k.Key, StringComparer.Ordinal)) sb.Append("f:" + kv.Key + "=" + kv.Value + "\n");
        sb.Append("held:" + string.Join(",", Held.OrderBy(x => x).Select(x => x.ToString()).ToArray()) + "\n");
        foreach (var kv in Crowd.OrderBy(k => k.Key, StringComparer.Ordinal))
            foreach (FuzzUnit u in kv.Value) if (u.Entered) sb.Append("c:" + kv.Key + "|" + u.Id + "|" + u.Bp + "|" + (u.Dead ? 1 : 0) + "|" + u.Faction + "|" + u.ExpiresAt.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "\n");
        return sb.ToString();
    }
    /// <summary>A save load restores everything, crowd included. A catch-up (units false) makes and removes no unit, as
    /// GameBridge's does not: it applies the host's units like a snapshot (pairing, deaths, factions) and keeps the crowd.</summary>
    void Restore(string body, bool units = true)
    {
        var d = new Dictionary<string, string>(); var f = new Dictionary<string, string>(); Held.Clear();
        var crowd = new Dictionary<string, List<FuzzUnit>>();
        foreach (string line in body.Split('\n'))
        {
            if (line.StartsWith("c:"))
            {
                string[] c = line.Substring(2).Split('|');
                List<FuzzUnit> l; if (!crowd.TryGetValue(c[0], out l)) crowd[c[0]] = l = new List<FuzzUnit>();
                l.Add(new FuzzUnit { Id = c[1], Bp = c[2], Dead = c[3] == "1", Faction = c[4], ExpiresAt = double.Parse(c[5], System.Globalization.CultureInfo.InvariantCulture), Entered = true });
                continue;
            }
            if (line.StartsWith("area:")) _pendingArea = line.Substring(5);
            else if (line.StartsWith("flag:")) StoryFlag = line.Substring(5);
            else if (line.StartsWith("d:")) { int e = line.IndexOf('='); d[line.Substring(2, e - 2)] = line.Substring(e + 1); }
            else if (line.StartsWith("f:")) { int e = line.IndexOf('='); f[line.Substring(2, e - 2)] = line.Substring(e + 1); }
            else if (line.StartsWith("held:")) foreach (string x in line.Substring(5).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)) Held.Add(int.Parse(x));
        }
        Digest = d; Flags = f;
        if (units) { Crowd.Clear(); foreach (var kv in crowd) Crowd[kv.Key] = kv.Value; _alias.Clear(); _picture = null; _onesided.Reset(); }
        else
        {
            List<FuzzUnit> l; string area = _pendingArea ?? base.AreaId;
            if (area == base.AreaId && crowd.TryGetValue(area, out l))
                ApplyUnits(l.Select(u => new UnitSnapshot { UnitId = u.Id, BlueprintGuid = u.Bp, Dead = u.Dead, FactionGuid = u.Faction }).ToList(), false);
        }
    }
    public new bool BeginSave()
    {
        if (Saving || Loading || !CanSave) return false;
        SavesStarted++; _saveBody = Body(); _saveEnds = W.Clock + SaveSeconds;
        return true;
    }
    /// <summary>#361: the game's own quicksave or autosave: a loading screen as long as a co-op save, but no co-op save file.</summary>
    bool _gameSave; public int GameSavesMade;
    public bool GameSave()
    {
        if (Saving || Loading || !base.InGame) return false;
        GameSavesMade++; _gameSave = true; _saveEnds = W.Clock + SaveSeconds;
        return true;
    }
    public new bool LoadSave(string path)
    {
        if (Saving || Loading || !File.Exists(path)) return false;   // the game loads nothing while it saves or loads
        Loaded = path; LoadedBytes = File.ReadAllBytes(path); Loads++;
        Restore(Encoding.UTF8.GetString(LoadedBytes));
        _travelling = false; _loadEnds = W.Clock + LoadSeconds; LoadStartedAt = W.Clock;
        W.Note(Who, "load " + Path.GetFileName(path));
        return true;
    }
    public void ChangeArea(string area) { _pendingArea = area; _travelling = true; _loadEnds = W.Clock + LoadSeconds; }

    public new void Execute(CommandMsg c)
    {
        W.Applied(this, c);
        if (W.Mutant == "apply-twice" && Who != 0 && W.GivenBy((int)c.X) != Who) W.Applied(this, c);   // self-check: the planted bug runs a relayed order twice
    }
    public void Apply(int id, string unit)
    {
        Held.Add(id);
        string k = "party." + unit + ".sum"; string v; Digest.TryGetValue(k, out v);
        Digest[k] = (long.Parse(v ?? "0") + id).ToString();
    }
    public new List<UnitSnapshot> Snapshot()
    {
        SnapSeq++;
        var list = new List<UnitSnapshot> { new UnitSnapshot { UnitId = "u-main", X = SnapSeq, Y = 0, Z = 0 } };
        foreach (FuzzUnit u in CrowdHere)
            if (u.Entered)
            {
                var s = new UnitSnapshot { UnitId = u.Id, BlueprintGuid = u.Bp, Dead = u.Dead, FactionGuid = u.Faction, InCombat = u.Faction == FuzzWorld.Enemy && !u.Dead };
                list.Add(s);
                if (W.Mutant == "snap-bloat")   // self-check: every unit carries four buffs nobody asked for (the traffic budget must catch it)
                {
                    s.HasBuffs = true;
                    for (int b = 0; b < 4; b++) s.Buffs.Add(new BuffSnapshot { Guid = FuzzWorld.Guid32("buff" + b), SecondsLeft = 10 });
                }
            }
        return list;
    }
    public new void ApplySnapshot(List<UnitSnapshot> u) { W.Snapshot(this, u); if (W.Crowded) ApplyUnits(u.Where(x => x.UnitId != "u-main").ToList(), true); }

    // ---------------------------------------------------------------- the crowd (non-party units), round 20
    // Each area has its own crowd. Units placed in the scene have the same id on every copy (they come from the same
    // save). Units a level script or a summon makes later get a different id on each copy, as in the game, and a player's
    // copy pairs them with the host's by blueprint when a snapshot names them (GameBridge.PairSummons; the fake has no
    // positions, so the first unpaired candidate of that blueprint is taken). A unit made while the game is paused or
    // loading enters only on a later running tick (Spawnwatch). The host is the truth for deaths and factions.
    public readonly Dictionary<string, List<FuzzUnit>> Crowd = new Dictionary<string, List<FuzzUnit>>();
    public List<FuzzUnit> CrowdHere { get { List<FuzzUnit> l; string a = base.AreaId; if (!Crowd.TryGetValue(a, out l)) Crowd[a] = l = new List<FuzzUnit>(); return l; } }
    readonly Dictionary<string, string> _alias = new Dictionary<string, string>();   // client: host id -> local id
    string _aliasArea;
    HashSet<string> _picture, _pictureAll; List<UnitSnapshot> _pictureUnits; string _pictureArea; double _pictureAt = -1000;   // client: the host's units in the last snapshot (alive / all)
    readonly Onesided _onesided = new Onesided();
    public int Paired;
    public IDictionary<string, string> Alias { get { return _alias; } }

    /// <summary>Whether this copy's level scripts run in `area` now: in the game or saving (a save only delays the game's
    /// tick; what is made then enters after it), not loading, not at the main menu, in that area.</summary>
    public bool InCrowdScene(string area) { Finish(); return !Loading && base.InGame && base.AreaId == area; }

    /// <summary>Every tick: units waiting to enter do so on a running tick; summons run out on running ticks.</summary>
    public void CrowdTick()
    {
        bool running = !Paused && InGame;
        if (!running) return;
        List<FuzzUnit> here = CrowdHere;
        here.RemoveAll(u => u.Entered && u.ExpiresAt >= 0 && u.ExpiresAt <= W.Clock);
        foreach (FuzzUnit u in here) if (!u.Entered && u.EntersAt <= W.Clock) u.Entered = true;
    }

    /// <summary>The local unit standing for host unit `hostId` here (same id, or paired), or null.</summary>
    public FuzzUnit LocalFor(string hostId, Dictionary<string, FuzzUnit> byId)
    {
        FuzzUnit u; string local;
        if (byId.TryGetValue(hostId, out u)) return u;
        if (_alias.TryGetValue(hostId, out local) && byId.TryGetValue(local, out u)) return u;
        return null;
    }

    void ApplyUnits(List<UnitSnapshot> host, bool picture)
    {
        string area = base.AreaId;
        if (_aliasArea != area) { _alias.Clear(); _aliasArea = area; }
        List<FuzzUnit> here = CrowdHere;
        var byId = new Dictionary<string, FuzzUnit>();
        foreach (FuzzUnit u in here) if (u.Entered) byId[u.Id] = u;
        foreach (string k in _alias.Where(kv => !byId.ContainsKey(kv.Value)).Select(kv => kv.Key).ToList()) _alias.Remove(k);   // its local unit has gone
        var hostIds = new HashSet<string>(host.Select(s => s.UnitId));
        var aliased = new HashSet<string>(_alias.Values);
        var candidates = here.Where(u => u.Entered && !hostIds.Contains(u.Id) && !aliased.Contains(u.Id)).ToList();
        foreach (UnitSnapshot s in host)
        {
            if (s.BlueprintGuid == "" || byId.ContainsKey(s.UnitId) || _alias.ContainsKey(s.UnitId)) continue;
            if (W.Mutant == "no-pairing") continue;   // self-check: nothing is paired (the one-sided oracle must catch it)
            FuzzUnit best = candidates.FirstOrDefault(c => c.Bp == s.BlueprintGuid);
            if (best == null) continue;
            candidates.Remove(best); _alias[s.UnitId] = best.Id; Paired++;
        }
        foreach (UnitSnapshot s in host)
        {
            FuzzUnit u = LocalFor(s.UnitId, byId);
            if (u == null) continue;
            u.Dead = s.Dead; u.Faction = s.FactionGuid;
        }
        if (picture) { _picture = new HashSet<string>(host.Where(s => !s.Dead).Select(s => s.UnitId)); _pictureAll = hostIds; _pictureUnits = host; _pictureArea = area; _pictureAt = W.Clock; }
    }

    /// <summary>units.crowd on every copy; units.oneSided as GameBridge.OnesidedKeys makes it (the real Onesided rule).</summary>
    void CrowdDigest(Dictionary<string, string> d)
    {
        var entered = CrowdHere.Where(u => u.Entered).ToList();
        bool picture = Who != 0 && _picture != null && _pictureArea == base.AreaId && W.Clock - _pictureAt <= 2 && InGame;
        var byId = entered.ToDictionary(u => u.Id);
        // As GameBridge.Audit counts units.dead / units.inCombat: with a fresh picture of the host's units, over the host's
        // list, each unit as it is here when this copy has it and as the host has it when not; a unit only this copy has
        // is not counted. So a missing or extra unit shows in units.oneSided only. Without a picture: this copy's units.
        var rows = picture
            ? _pictureUnits.Select(s => { FuzzUnit u = LocalFor(s.UnitId, byId); return u != null ? new KeyValuePair<bool, string>(u.Dead, u.Faction) : new KeyValuePair<bool, string>(s.Dead, s.FactionGuid); }).ToList()
            : entered.Select(u => new KeyValuePair<bool, string>(u.Dead, u.Faction)).ToList();
        d["units.crowd"] = rows.Count(r => !r.Key) + " alive; " + string.Join(",", rows.Where(r => !r.Key).GroupBy(r => r.Value).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => FuzzWorld.FactionName(g.Key) + " " + g.Count()).ToArray()) + "; " + rows.Count(r => r.Key) + " dead";
        if (!picture) { _onesided.Reset(); d[Session.OneSidedKey] = "0"; return; }
        var list = new List<OnesidedUnit>(); var matched = new HashSet<string>();
        foreach (string h in _pictureAll) { FuzzUnit u = LocalFor(h, byId); if (u != null) matched.Add(u.Id); }
        foreach (string h in _picture) if (LocalFor(h, byId) == null) list.Add(new OnesidedUnit { Id = h, Name = h, HostOnly = true });
        foreach (FuzzUnit u in entered) if (!u.Dead && !matched.Contains(u.Id)) list.Add(new OnesidedUnit { Id = u.Id, Name = u.Id, HostOnly = false });
        _onesided.NotFixedBySave = Who < W.S.Count ? W.S[Who].OneSidedNotFixedBySave : null;
        _onesided.Observe(W.Clock, !Paused, list);
        d[Session.OneSidedKey] = _onesided.Value;
        if (_onesided.Count > 0) d[Session.OneSidedIdsKey] = string.Join(",", _onesided.Counted.ToArray());
    }
    public override Dictionary<string, string> GetDigest()
    {
        var d = base.GetDigest();
        d["story.held"] = Held.Count + ":" + Held.Sum(x => (long)x);   // the orders this world holds (a story key: repaired by a save)
        if (W.Crowded) CrowdDigest(d);
        return d;
    }

    // IRecoverGame: a catch-up copies the whole world (as GameBridge's does for what it covers)
    public Dictionary<string, string> GetCatchUp(ICollection<string> storyKeys)
    {
        if (!InGame || StoryBusy) return null;
        return new Dictionary<string, string> { { "area", AreaId }, { "body", Body() } };
    }
    public bool ApplyCatchUp(Dictionary<string, string> p, out string summary)
    {
        string area, body;
        if (!InGame || !p.TryGetValue("area", out area) || area != AreaId || !p.TryGetValue("body", out body)) { summary = "refused: busy or another area"; return false; }
        Restore(body, false); _pendingArea = null; CatchUpsApplied++;
        W.Note(Who, "catch-up applied");
        summary = "applied"; return true;
    }
    public bool QuietForReadySave { get { return CanSave && !StoryBusy; } }
    public string LoadedSavePath { get; set; }
    public string LastCoopSavePath { get { Finish(); return LastSavePath; } }
    public string WriteDiffReport(string fileName, string text) { return null; }
    public List<string> RecentLog(int max) { return Logs.Skip(Math.Max(0, Logs.Count - max)).ToList(); }
    public bool BusyForAutoCatchUp { get { return false; } }

    // ITravelGame: no arrival saves; players follow the host through the same exit
    public string ArrivalSavePath { get { return null; } }
    public string ArrivalPoint { get { Finish(); return _arrivalArea != null && _arrivalArea == base.AreaId ? "enter-" + _arrivalArea : null; } }
    public bool FollowHost(string point, out string why)
    {
        why = "";
        if (point == null || !point.StartsWith("enter-")) { why = "no such point"; return false; }
        if (Saving || Loading) { why = "loading"; return false; }
        ChangeArea(point.Substring(6)); W.Note(Who, "follows the host to " + point.Substring(6));
        return true;
    }
}

/// <summary>A non-party unit on one copy (round 20: crowds and spawn waves).</summary>
sealed class FuzzUnit
{
    public string Id, Bp, Faction; public bool Dead, Entered; public double EntersAt, ExpiresAt = -1;
}

/// <summary>The in-memory network: one host end, any number of player ends; every delivery goes through Tap.</summary>
class FuzzHub : ITransport
{
    public readonly Queue<NetEvent> In = new Queue<NetEvent>();
    public readonly Dictionary<int, FuzzEnd> Ends = new Dictionary<int, FuzzEnd>();
    public Action<int, int, byte[]> Tap;   // (from copy, to copy, data) at delivery
    int _next = 1;
    public int ConnectionCount { get { return Ends.Values.Count(c => c.Up); } }
    public void Poll() { }
    public bool TryDequeue(out NetEvent e) { if (In.Count > 0) { e = In.Dequeue(); return true; } e = null; return false; }
    public void Send(int conn, byte[] p)
    {
        FuzzEnd c; if (!Ends.TryGetValue(conn, out c) || !c.Up) return;
        if (Tap != null) Tap(0, c.Who, p);
        c.In.Enqueue(new NetEvent { Kind = NetEventKind.Data, ConnId = 0, Data = (byte[])p.Clone() });
    }
    public void Disconnect(int conn)
    {
        FuzzEnd c;
        if (!Ends.TryGetValue(conn, out c) || c.HostClosed) return;
        c.HostClosed = true;
        if (!c.Up) return;
        c.Up = false;
        c.In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = 0 });
        In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = conn });
    }
    public void Dispose() { }
    public FuzzEnd Connect(int who)
    {
        var c = new FuzzEnd { Hub = this, Conn = _next++, Who = who };
        Ends[c.Conn] = c;
        In.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = c.Conn });
        c.In.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = 0 });
        return c;
    }
}

class FuzzEnd : ITransport
{
    public FuzzHub Hub; public int Conn, Who; public bool Up = true, HostClosed;
    public readonly Queue<NetEvent> In = new Queue<NetEvent>();
    public int ConnectionCount { get { return Up ? 1 : 0; } }
    public void Poll() { }
    public bool TryDequeue(out NetEvent e) { if (In.Count > 0) { e = In.Dequeue(); return true; } e = null; return false; }
    public void Send(int conn, byte[] p)
    {
        if (!Up || HostClosed) return;
        if (Hub.Tap != null) Hub.Tap(Who, 0, p);
        Hub.In.Enqueue(new NetEvent { Kind = NetEventKind.Data, ConnId = Conn, Data = (byte[])p.Clone() });
    }
    public void Disconnect(int conn)
    {
        if (!Up) return;
        Up = false;
        if (!HostClosed) Hub.In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = Conn });
        In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = 0 });
    }
    public void Dispose() { Disconnect(0); }
    /// <summary>A cable pull on the player's side: the player notices at once, the host only by silence.</summary>
    public void Drop() { if (!Up) return; Up = false; In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = 0 }); }
}

/// <summary>One step of a schedule: at time At (seconds from the start) copy Who does Kind with A/B.</summary>
sealed class FuzzStep
{
    public double At; public string Kind; public int Who; public string A = ""; public double B;
    public override string ToString()
    {
        string who = Who == 0 ? "host" : "P" + Who;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string t = "t=" + At.ToString("0.00", inv) + " ";
        switch (Kind)
        {
            case "order": return t + who + " orders " + A;
            case "assign": return t + "host gives " + A + " to " + (B == 0 ? "host" : "P" + (int)B);
            case "pause": return t + who + (B > 0 ? " pauses" : " unpauses");
            case "save": return t + "host saves";
            case "gamesave": return t + "host's game makes its own quicksave";
            case "load": return t + "host loads its newest save";
            case "resync": return t + who + " asks for the host's save";
            case "area": return t + "host goes to area " + A;
            case "story": return t + "host's story changes (" + A + ")";
            case "check": return t + "host sends a state check now";
            case "cut": return t + who + "'s link is cut (the player reconnects)";
            case "hostcut": return t + "host closes " + who + "'s connection";
            case "lag": return t + who + "'s link: " + A;
            case "snapunreliable": return t + "snapshots may be dropped or overtaken from now on";
            case "wave": return t + "a level script spawns a wave of " + (int)B + " unit(s) " + (A == "hostonly" ? "on the host only (a trigger player 2's copy does not run, #389)" : "on every copy in the host's area");
            case "kill": return t + "host: " + (int)B + " unit(s) of the crowd die";
            case "faction": return t + "host: " + (int)B + " unit(s) of the crowd change faction";
            case "summon": return t + who + " summons a unit for " + (int)B + " s (each copy makes its own)";
            case "join": return t + who + " joins the session now (it had loaded the scene's start)";
            case "leave": return t + who + " leaves the session on purpose";
            case "rejoin": return t + who + " presses Rejoin";
            case "stall": return t + who + "'s line stops for " + A + " s";
            default: return t + who + " " + Kind + " " + A;
        }
    }
}

/// <summary>A run: the copies, the network, the schedule, and what the oracles saw.</summary>
sealed class FuzzWorld
{
    public static readonly string[] Units = { "u-main", "u-amiri", "u-linzi", "u-harrim", "u-valerie" };
    // crowds (round 20): ids and guids as long as the game's (a UniqueId is 36 characters, a blueprint or faction guid 32),
    // so the snapshot traffic budget is measured on messages of the real size
    public static string Uid(string tag, int n) { return tag + n.ToString("x" + (8 - tag.Length)) + "-0000-4000-8000-" + n.ToString("x12"); }
    public static string Guid32(string name) { return name.PadRight(32, '0'); }
    public static readonly string Enemy = Guid32("enemy"), Neutral = Guid32("neutral"), Ally = Guid32("ally");
    public static string FactionName(string guid) { return guid.TrimEnd('0'); }
    public static readonly string[] Areas = { "Oleg", "Woods", "Fort" };
    /// <summary>The non-party units placed in each area at the start (the same on every copy: they come from the save).</summary>
    public static Dictionary<string, int> CrowdAtStart(int seed)
    {
        var r = new Random(seed ^ 0xc40d);
        return new Dictionary<string, int> { { "Oleg", 20 + r.Next(101) }, { "Woods", r.Next(41) }, { "Fort", r.Next(41) } };
    }
    /// <summary>Snapshot traffic budget to one player, in bytes a second, for a snapshot of `units` units: 4 snapshots a
    /// second (Session.SnapshotInterval 0.25 s) with a quarter more for timing, each at most SnapBase bytes plus
    /// SnapPerUnit per unit (a crowd unit of the fake encodes to about 125 bytes with real-length ids).</summary>
    public const int SnapBase = 120, SnapPerUnit = 140;
    public const double CrowdHealSeconds = 300;
    public static double SnapBudget(int units) { return 4 * 1.25 * (SnapBase + SnapPerUnit * units); }
    public const double Dt = 0.05;
    public double Clock;
    public readonly int Players, Seed;
    public readonly List<FuzzGame> Games = new List<FuzzGame>();
    public readonly List<Session> S = new List<Session>();
    readonly FuzzHub _hub = new FuzzHub();
    readonly LagTransport _hostLag;
    bool _snapUnreliable;
    bool IsUnreliable(byte[] b) { return _snapUnreliable && b != null && b.Length > 0 && b[0] == (byte)MsgType.Snapshot; }
    readonly LagTransport[] _lags;   // [i-1]: player i's current link (null before it first joins)
    public readonly bool Crowded;
    /// <summary>Internet runs: the profile each copy's link sits on ([0] the host's upload); null = the classic 50 ms links.</summary>
    readonly NetProfile[] _base;
    /// <summary>COOP_FUZZ_NET: a profile name or "mixed"; null/empty = classic runs. A test may set NetOverride instead.</summary>
    public static string NetOverride;
    public static string NetMode { get { string v = NetOverride ?? Environment.GetEnvironmentVariable("COOP_FUZZ_NET"); return string.IsNullOrEmpty(v) || v == "0" ? null : v; } }
    /// <summary>The host's upload (tests read its counters).</summary>
    public LagTransport HostLink { get { return _hostLag; } }
    /// <summary>When a Welcome last reached player i (-1000: never).</summary>
    public double WelcomedAt(int i) { return _welcomedAt[i]; }
    /// <summary>Internet runs: the most seconds between two snapshots reaching each player while it was in step and in the game.</summary>
    public readonly double[] SnapGapMax;
    readonly double[] _lastSnapAt;
    /// <summary>Internet runs: the padding each save carries (COOP_FUZZ_SAVEKB, default 1024 KB there, none in classic runs).</summary>
    public static int? SaveKBOverride;
    public static int SaveKB { get { if (SaveKBOverride.HasValue) return SaveKBOverride.Value; int v; if (int.TryParse(Environment.GetEnvironmentVariable("COOP_FUZZ_SAVEKB"), out v) && v >= 0) return v; return NetMode != null ? 1024 : 0; } }
    string _pad;
    public string SavePadding { get { if (_pad == null) { int kb = SaveKB; var r = new Random(Seed ^ 0x5a7e); var c = new char[kb * 1024]; for (int i = 0; i < c.Length; i++) c[i] = (char)('a' + r.Next(26)); _pad = kb > 0 ? "pad:" + new string(c) + "\n" : ""; } return _pad; } }

    public static bool TryNetProfiles(string mode, int players, out NetProfile[] profiles)
    {
        profiles = null;
        if (mode == null) return false;
        profiles = new NetProfile[players + 1];
        if (mode.Trim().ToLowerInvariant() == "mixed")
        {
            NetProfile good; NetProfile.TryGet("good-wifi", out good);
            profiles[0] = good;
            for (int i = 1; i <= players; i++) profiles[i] = NetProfile.All[(i - 1) % NetProfile.All.Length];
            return true;
        }
        NetProfile p;
        if (!NetProfile.TryGet(mode, out p)) throw new ArgumentException("COOP_FUZZ_NET: no profile '" + mode + "' (" + string.Join(", ", NetProfile.All.Select(x => x.Name).ToArray()) + ", mixed)");
        for (int i = 0; i <= players; i++) profiles[i] = p;
        return true;
    }
    int _made;                                                           // units made by scripts and summons so far
    readonly long[] _snapBytes, _quietSnapBytes;                         // snapshot bytes delivered to each player
    int _snapUnitsMax; double _snapFrom = -1;
    readonly bool[] _late;
    readonly bool[] _missed;   // crowds: player i missed a wave or summon (loading, elsewhere, not joined) or a host-only wave came
    readonly bool[] _left;   // long runs: player i left on purpose and has not pressed Rejoin yet
    readonly bool[] _everWelcomed;   // a link cut before a player's first Welcome ends its join for good (Session: "the host closed the connection before letting this player in"); such cuts are skipped
    readonly FuzzEnd[] _end;
    readonly Random _rng;
    public readonly string Mutant;

    // what the oracles need
    public readonly List<string> Violations = new List<string>();
    readonly Dictionary<int, int> _orderBy = new Dictionary<int, int>();         // order id -> copy that gave it
    readonly Dictionary<int, double> _orderAt = new Dictionary<int, double>();   // order id -> when it was given
    readonly double[] _cutAt;                                                    // last time copy i's link was cut (or -1)
    double _hostLoadAt = -1;
    public bool Recording;                                                       // the quiet window
    public readonly Dictionary<string, int> QuietTraffic = new Dictionary<string, int>();
    readonly int[] _refusalsDelivered;
    readonly double[] _welcomedAt;                                               // when a Welcome last reached each player
    readonly List<double>[] _refusedAt;                                          // when refusals reached each player
    readonly List<int[]> _hostGot = new List<int[]>();                            // orders that reached the host: id, from
    readonly Dictionary<int, double> _hostGotAt = new Dictionary<int, double>();
    readonly HashSet<int> _hostRan = new HashSet<int>();
    public readonly Dictionary<string, int> Coverage = new Dictionary<string, int>();
    public readonly List<string> Trace = new List<string>();
    int _nextId = 1000;

    public FuzzWorld(int seed, int players, string mutant, bool crowd = false)
    {
        Seed = seed; Players = players; Mutant = mutant; _rng = new Random(seed); Crowded = crowd;
        _lags = new LagTransport[players]; _snapBytes = new long[players + 1]; _quietSnapBytes = new long[players + 1]; _late = new bool[players + 1]; _missed = new bool[players + 1]; _everWelcomed = new bool[players + 1]; _left = new bool[players + 1];
        _end = new FuzzEnd[players + 1]; _cutAt = new double[players + 1]; _refusalsDelivered = new int[players + 1]; _refusedAt = new List<double>[players + 1]; _welcomedAt = new double[players + 1];
        for (int i = 0; i <= players; i++) { _cutAt[i] = -1; _refusedAt[i] = new List<double>(); _welcomedAt[i] = -1000; }
        for (int i = 0; i <= players; i++)
        {
            var g = new FuzzGame(this, i, "fz" + i);
            Games.Add(g);
            int me = i;
            if (Environment.GetEnvironmentVariable("COOP_FUZZ_TRACE") == "1") g.LogTap = t => Note(me, "log: " + t);
            var s = new Session(g) { MaxPlayers = Math.Max(3, players), ReadySaveMinutes = 0, TransferClock = () => Clock, ReadySaveClock = () => Clock, UtcClock = () => new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(Clock) };
            S.Add(s);
            if (crowd)
                foreach (var kv in CrowdAtStart(seed))
                {
                    var l = new List<FuzzUnit>(); g.Crowd[kv.Key] = l;
                    int a = Array.IndexOf(Areas, kv.Key);
                    for (int k = 0; k < kv.Value; k++) l.Add(new FuzzUnit { Id = Uid("a", a * 1000 + k), Bp = Guid32("bp-a" + k % 7), Faction = k % 3 == 0 ? Enemy : Neutral, Entered = true });
                }
        }
        _hub.Tap = OnTap;
        SnapGapMax = new double[players + 1]; _lastSnapAt = new double[players + 1];
        if (TryNetProfiles(NetMode, players, out _base))
        {
            _hostLag = _base[0].Wrap(_hub, () => Clock, seed * 7 + 1, sharedUplink: true);
            _hostLag.Unreliable = IsUnreliable;
        }
        else _hostLag = new LagTransport(_hub, 0.05, 0, 0, () => Clock, seed * 7 + 1) { Unreliable = IsUnreliable };
        S[0].StartHost(_hostLag, "H", "hosting");
        for (int i = 1; i <= players; i++) S[i].PlayerKey = "key-" + i;
    }

    void JoinPlayer(int who)
    {
        Func<ITransport> again = () => Link(who);
        S[who].Join(Link(who), "P" + who, "joining", again, "mem");
    }

    ITransport Link(int who)
    {
        FuzzEnd end = _hub.Connect(who); _end[who] = end;
        int linkSeed = Seed * 7 + 1 + who * 1000 + _rng.Next(1000);
        var lag = _base != null ? _base[who].Wrap(end, () => Clock, linkSeed) : new LagTransport(end, 0.05, 0, 0, () => Clock, linkSeed);
        lag.Unreliable = IsUnreliable;
        LagTransport old = _lags[who - 1];
        if (old != null) lag.SetProfile(old.LatencySeconds, old.JitterSeconds, old.LossFraction);
        _lags[who - 1] = lag;
        return lag;
    }

    public void Note(int who, string what) { Trace.Add(Clock.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " " + (who == 0 ? "host" : "P" + who) + ": " + what); }
    void Bad(string oracle, string what) { if (Violations.Count < 20) Violations.Add(oracle + ": " + what); }

    // ---------------------------------------------------------------- what the copies do

    public int GivenBy(int id) { int by; return _orderBy.TryGetValue(id, out by) ? by : -1; }

    public void Applied(FuzzGame g, CommandMsg c)
    {
        int id = (int)c.X;
        if (g.Held.Contains(id)) Bad("twice", (g.Who == 0 ? "host" : "P" + g.Who) + " applied order " + id + " (" + c.UnitId + ") a second time");
        int by; double at;
        if (g.Who == 0 && _orderBy.TryGetValue(id, out by) && by != 0 && _orderAt.TryGetValue(id, out at) && _hostLoadAt >= 0 && at < _hostLoadAt)
            Bad("stale", "host ran order " + id + " given by P" + by + " at " + at.ToString("0.00") + ", before the host loaded a save at " + _hostLoadAt.ToString("0.00"));
        g.Apply(id, c.UnitId);
        if (g.Who == 0) _hostRan.Add(id);
        Note(g.Who, "applies order " + id + " for " + c.UnitId);
    }

    public void Snapshot(FuzzGame g, List<UnitSnapshot> units)
    {
        foreach (UnitSnapshot u in units)
        {
            if (u.UnitId != "u-main") continue;
            int seq = (int)u.X;
            // Order is judged from one second after a Welcome on: the session resets its order check at a Welcome, and
            // on the unreliable lane a snapshot can overtake the Welcome of a new connection and be applied after it.
            // The real transports send snapshots reliably, so that cannot happen with them.
            if (Clock - _welcomedAt[g.Who] < 1) { g.SnapSeq = seq; continue; }
            if (seq < g.SnapSeq) Bad("stale", "P" + g.Who + " applied snapshot " + seq + " after snapshot " + g.SnapSeq);
            g.SnapSeq = Math.Max(g.SnapSeq, seq);
        }
    }

    void OnTap(int from, int to, byte[] data)
    {
        Message m;
        try { m = Protocol.Decode(data); } catch (Exception) { return; }
        if (m == null) return;
        if (m.Type == MsgType.Command && m.Command != null && to != 0)
        {
            int by;
            if (_orderBy.TryGetValue((int)m.Command.X, out by) && by == to) Bad("echo", "P" + to + " was sent back its own order " + (int)m.Command.X);
        }
        if (m.Type == MsgType.Welcome && to != 0) { _welcomedAt[to] = Clock; _everWelcomed[to] = true; }
        if (m.Type == MsgType.Snapshot && to != 0)
        {
            _snapBytes[to] += data.Length; if (Recording) _quietSnapBytes[to] += data.Length;
            if (_lastSnapAt[to] > 0) SnapGapMax[to] = Math.Max(SnapGapMax[to], Clock - _lastSnapAt[to]);
            _lastSnapAt[to] = Clock;
            _snapUnitsMax = Math.Max(_snapUnitsMax, m.Units != null ? m.Units.Count : 0);
            if (_snapFrom < 0) _snapFrom = Clock;
        }
        if (m.Type == MsgType.Game && m.Text == Session.RefusedTopic && to != 0) { _refusalsDelivered[to]++; _refusedAt[to].Add(Clock); }
        if (m.Type == MsgType.Command && m.Command != null && to == 0) { int id = (int)m.Command.X; _hostGot.Add(new[] { id, from, Games[0].InGame ? 1 : 0 }); _hostGotAt[id] = Clock; }
        if (Recording)
        {
            string k = m.Type == MsgType.Game ? "Game:" + m.Text : m.Type.ToString();
            int n; QuietTraffic.TryGetValue(k, out n); QuietTraffic[k] = n + 1;
        }
    }

    // ---------------------------------------------------------------- the schedule

    public static List<FuzzStep> Plan(int seed, int players, bool crowd = false)
    {
        List<FuzzStep> steps = PlanBase(seed, players);
        if (NetMode != null)
        {
            // internet runs: stalls of 0.5 to 6 s on one copy's line (the host's: every player's), from a stream of their
            // own so the other steps stay as they were
            var rn = new Random(seed ^ 0x2e71);
            double last = steps.Count > 0 ? steps.Max(x => x.At) : 30;
            int stalls = 1 + rn.Next(4);
            for (int i = 0; i < stalls; i++)
                steps.Add(new FuzzStep { At = Math.Round(3 + rn.NextDouble() * last, 2), Kind = "stall", Who = rn.Next(players + 1), A = (0.5 + rn.NextDouble() * 5.5).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) });
            steps = steps.OrderBy(x => x.At).ToList();
        }
        if (!crowd) return steps;
        // crowds (round 20): spawn waves, deaths, faction changes, summons, a player reloading or reconnecting just after
        // a wave, a player joining mid-scene; the base steps above keep everything else (orders, saves, loss, ...)
        var r = new Random(seed ^ 0xc40d ^ 0x77);
        double end = steps.Count > 0 ? steps.Max(x => x.At) + 5 : 60;
        int room = 150 - CrowdAtStart(seed)["Oleg"];
        Func<double> when = () => Math.Round(3 + r.NextDouble() * (end - 3), 2);
        int waves = 2 + r.Next(4);
        for (int i = 0; i < waves; i++)
        {
            int n = Math.Min(5 + r.Next(26), room); if (n <= 0) break;
            room -= n;
            var w = new FuzzStep { At = when(), Kind = "wave", Who = 0, B = n, A = r.Next(6) == 0 ? "hostonly" : "" };
            steps.Add(w);
            if (r.Next(2) == 0)   // a player reloads the host's save or loses its link while the wave comes in
                steps.Add(new FuzzStep { At = Math.Round(w.At + r.NextDouble() * 2.5, 2), Kind = r.Next(2) == 0 ? "resync" : "cut", Who = 1 + r.Next(players) });
        }
        for (int i = 1 + r.Next(4); i > 0; i--) steps.Add(new FuzzStep { At = when(), Kind = "kill", Who = 0, B = 1 + r.Next(12) });
        for (int i = r.Next(4); i > 0; i--) steps.Add(new FuzzStep { At = when(), Kind = "faction", Who = 0, B = 1 + r.Next(8) });
        for (int i = r.Next(4); i > 0; i--) steps.Add(new FuzzStep { At = when(), Kind = "summon", Who = r.Next(players + 1), B = 6 + r.Next(55) });
        if (r.Next(3) == 0) steps.Add(new FuzzStep { At = Math.Round(5 + r.NextDouble() * 55, 2), Kind = "join", Who = players });
        return steps.OrderBy(x => x.At).ToList();
    }

    static List<FuzzStep> PlanBase(int seed, int players)
    {
        var r = new Random(seed ^ 0x5eed);
        var r2 = new Random(seed ^ 0x361);
        var steps = new List<FuzzStep>();
        int n = 15 + r.Next(30);
        // long sessions (COOP_FUZZ_LONG=1, soak runs): 150 to 400 steps and, from a stream of their own so the steps
        // above stay as they were, bursts at one instant (every copy orders at once, everybody's link goes, all pause,
        // an order for a character as the host gives it away, a player asking for the save as the host travels) and
        // players leaving on purpose and pressing Rejoin later
        bool longRun = Long;
        var r3 = new Random(seed ^ 0x10e6);
        if (longRun) n = 150 + r.Next(251);
        double t = 3;
        string[] areas = { "Oleg", "Woods", "Fort" };
        string[] kinds = { "order", "order", "order", "order", "order", "assign", "assign", "pause", "save", "load", "resync", "area", "story", "check", "cut", "hostcut", "lag", "snapunreliable" };
        for (int i = 0; i < n; i++)
        {
            t += r.NextDouble() * 4;
            var s = new FuzzStep { At = Math.Round(t, 2), Kind = kinds[r.Next(kinds.Length)], Who = r.Next(players + 1) };
            switch (s.Kind)
            {
                case "order": s.A = Units[r.Next(Units.Length)]; break;
                case "assign": s.Who = 0; s.A = Units[r.Next(Units.Length)]; s.B = r.Next(players + 1); break;
                case "pause": s.B = r.Next(2); break;
                case "save": case "load": case "area": case "story": case "check": case "snapunreliable": s.Who = 0; break;
                case "resync": case "cut": case "hostcut": case "lag": if (s.Who == 0) s.Who = 1; break;
            }
            if (s.Kind == "area") s.A = areas[r.Next(areas.Length)];
            if (s.Kind == "story") s.A = "s" + r.Next(5);
            if (s.Kind == "lag")
            {
                int lat = new[] { 0, 30, 80, 150, 300, 600 }[r.Next(6)];
                s.A = lat + "/" + (lat / 3 * r.Next(2)) + "/" + new[] { 0, 0, 1, 5, 10 }[r.Next(5)];
            }
            steps.Add(s);
            // #361: now and then the host's game makes its own save, drawn apart so the other steps of a seed stay as they were
            if (r2.Next(10) == 0) steps.Add(new FuzzStep { At = s.At, Kind = "gamesave", Who = 0 });
            if (longRun && r3.Next(6) == 0) steps.AddRange(Burst(r3, s.At, players));
        }
        return longRun ? steps.OrderBy(x => x.At).ToList() : steps;
    }

    /// <summary>COOP_FUZZ_LONG=1: long sessions with bursts (see PlanBase).</summary>
    public static bool Long { get { return Environment.GetEnvironmentVariable("COOP_FUZZ_LONG") == "1"; } }

    /// <summary>Long runs: several things at one instant (all at `at`, after the step drawn there).</summary>
    static List<FuzzStep> Burst(Random r, double at, int players)
    {
        var b = new List<FuzzStep>();
        Func<int> anyPlayer = () => 1 + r.Next(players);
        switch (r.Next(7))
        {
            case 0:   // every copy orders at once (one character for all, or each their own pick)
            {
                string same = r.Next(2) == 0 ? Units[r.Next(Units.Length)] : null;
                for (int i = 0; i <= players; i++) b.Add(new FuzzStep { At = at, Kind = "order", Who = i, A = same ?? Units[r.Next(Units.Length)] });
                break;
            }
            case 1:   // everybody's link goes at once (a router reboot on the host's side), or the host closes them all
            {
                string k = r.Next(2) == 0 ? "cut" : "hostcut";
                for (int i = 1; i <= players; i++) b.Add(new FuzzStep { At = at, Kind = k, Who = i });
                break;
            }
            case 2:   // every copy presses pause (or unpause) in the same frame
            {
                int on = r.Next(2);
                for (int i = 0; i <= players; i++) b.Add(new FuzzStep { At = at, Kind = "pause", Who = i, B = r.Next(4) == 0 ? 1 - on : on });
                break;
            }
            case 3:   // the host gives a character away while its owner and another player order it
            {
                string u = Units[r.Next(Units.Length)];
                b.Add(new FuzzStep { At = at, Kind = "order", Who = anyPlayer(), A = u });
                b.Add(new FuzzStep { At = at, Kind = "assign", Who = 0, A = u, B = r.Next(players + 1) });
                b.Add(new FuzzStep { At = at, Kind = "order", Who = anyPlayer(), A = u });
                break;
            }
            case 4:   // the host travels or loads while players ask for its save
                b.Add(new FuzzStep { At = at, Kind = r.Next(2) == 0 ? "area" : "load", Who = 0, A = Areas[r.Next(Areas.Length)] });
                for (int i = 1; i <= players; i++) if (r.Next(2) == 0) b.Add(new FuzzStep { At = at, Kind = "resync", Who = i });
                break;
            case 5:   // a player leaves on purpose and presses Rejoin 1 to 40 s later
            {
                int who = anyPlayer();
                b.Add(new FuzzStep { At = at, Kind = "leave", Who = who });
                b.Add(new FuzzStep { At = Math.Round(at + 1 + r.NextDouble() * 39, 2), Kind = "rejoin", Who = who });
                break;
            }
            default:  // the host saves while every player gives an order and one loses its link
                b.Add(new FuzzStep { At = at, Kind = "save", Who = 0 });
                for (int i = 1; i <= players; i++) b.Add(new FuzzStep { At = at, Kind = "order", Who = i, A = Units[r.Next(Units.Length)] });
                b.Add(new FuzzStep { At = at, Kind = "cut", Who = anyPlayer() });
                break;
        }
        return b;
    }

    void Do(FuzzStep s)
    {
        Note(s.Who, "STEP " + s);
        Session me = s.Who < S.Count ? S[s.Who] : null; FuzzGame g = s.Who < Games.Count ? Games[s.Who] : null;
        if (me == null) return;
        if (s.Who > 0 && _left[s.Who] && s.Kind != "rejoin") return;   // a player who left does nothing until it presses Rejoin
        switch (s.Kind)
        {
            case "order":
            {
                int id = _nextId++;
                var cmd = new CommandMsg { UnitId = s.A, Kind = CommandKind.Move, HasPoint = true, X = id };
                _orderBy[id] = s.Who; _orderAt[id] = Clock;
                bool run = me.OnLocalCommand(s.A, cmd);
                Note(s.Who, "order " + id + " for " + s.A + ": " + me.LastVerdict);
                if (run && g.InGame) g.Execute(cmd);
                break;
            }
            case "assign": S[0].Assign(s.A, s.B == 0 ? Session.HostId : (S[(int)s.B].Welcomed ? S[(int)s.B].LocalId : -1)); break;
            case "pause": g.Paused = s.B > 0; break;
            case "save": Games[0].BeginSave(); break;
            case "gamesave": Games[0].GameSave(); break;
            case "load": if (Games[0].LastCoopSavePath != null && Games[0].LoadSave(Games[0].LastCoopSavePath)) _hostLoadAt = Clock; break;
            case "resync": me.RequestResync(false, true); break;
            case "area": if (Games[0].InGame) Games[0].ChangeArea(s.A); break;
            case "story": Games[0].StoryFlag = s.A; Games[0].Flags["f-" + s.A] = "1"; S[0].MarkStoryChanged(); break;
            case "check": S[0].SendDigestNow(); break;
            case "cut": if (_end[s.Who] != null && _everWelcomed[s.Who]) { _end[s.Who].Drop(); _cutAt[s.Who] = Clock; } break;
            case "hostcut": if (_end[s.Who] != null && _everWelcomed[s.Who]) { _hub.Disconnect(_end[s.Who].Conn); _cutAt[s.Who] = Clock; } break;
            case "lag":
            {
                string[] p = s.A.Split('/');
                double lat = double.Parse(p[0]) / 1000, jit = double.Parse(p[1]) / 1000, loss = double.Parse(p[2]) / 100;
                if (_lags[s.Who - 1] != null) _lags[s.Who - 1].SetProfile(lat, jit, loss);
                _hostLag.SetProfile(lat, jit, loss);
                break;
            }
            case "snapunreliable":
            {
                _snapUnreliable = true;
                break;
            }
            case "stall":
            {
                // internet runs: the line of one copy stops for a while (s.Who 0: the host's upload, for every player)
                double len = double.Parse(s.A, System.Globalization.CultureInfo.InvariantCulture);
                LagTransport l = s.Who == 0 ? _hostLag : _lags[s.Who - 1];
                if (l != null) l.Stall(len);
                break;
            }
            case "wave": Wave((int)s.B, s.A == "hostonly"); break;
            case "summon": Summon(s.Who, s.B); break;
            case "kill": case "faction":
            {
                if (!Games[0].InGame) break;
                var r = new Random(Seed ^ (int)(s.At * 100));
                List<FuzzUnit> alive = Games[0].CrowdHere.Where(u => u.Entered && !u.Dead).ToList();
                string[] factions = { Enemy, Neutral, Ally };
                for (int k = 0; k < (int)s.B && alive.Count > 0; k++)
                {
                    FuzzUnit u = alive[r.Next(alive.Count)]; alive.Remove(u);
                    if (s.Kind == "kill") { u.Dead = true; Count("units killed", 1); }
                    else { u.Faction = factions[(Array.IndexOf(factions, u.Faction) + 1 + r.Next(2)) % 3]; Count("faction changes", 1); }
                }
                break;
            }
            case "leave":
                if (!me.Welcomed || _late[s.Who]) break;
                me.Leave("fuzz"); _left[s.Who] = true; _cutAt[s.Who] = Clock; Count("players leaving on purpose", 1);
                break;
            case "rejoin":
                if (!_left[s.Who]) break;
                _left[s.Who] = false; me.Rejoin(); Count("rejoins pressed", 1);
                if (!me.Rejoining && !me.Welcomed) { JoinPlayer(s.Who); Count("rejoins by Join (Rejoin unavailable)", 1); }
                break;
            case "join":
                if (!_late[s.Who] || S[s.Who].Welcomed) break;
                _late[s.Who] = false; _missed[s.Who] = true; ((FakeGame)Games[s.Who]).InGame = true; JoinPlayer(s.Who); Count("players joining mid-scene", 1);
                break;
        }
    }

    /// <summary>A level script fires on every copy that is in the host's area and not loading (the host's own copy
    /// first): each copy makes the units with its own ids; a player's units come 0.1 to 1.5 s later. A copy that is
    /// loading, elsewhere or not in the game misses the wave: only a load of the host's save brings those units.</summary>
    void Wave(int n, bool hostOnly)
    {
        if (!Games[0].InGame) return;
        string area = Games[0].AreaId;
        var r = new Random(Seed ^ (_made + 17));
        int first = _made; _made += n;
        Count("waves", 1); Count("units spawned in waves", n);
        if (hostOnly) { Count("host-only waves (#389)", 1); for (int i = 1; i <= Players; i++) _missed[i] = true; }
        for (int i = 0; i <= Players; i++)
        {
            FuzzGame g = Games[i];
            if (i > 0 && hostOnly) continue;
            if (!g.InCrowdScene(area)) { if (i > 0) { Count("waves missed by a player", 1); _missed[i] = true; } continue; }
            for (int k = 0; k < n; k++)
                g.CrowdHere.Add(new FuzzUnit { Id = Uid(i == 0 ? (hostOnly ? "o" : "h") : "p" + i, first + k), Bp = Guid32("bp-w" + (first + k) % 4), Faction = Enemy, EntersAt = Clock + (i == 0 ? 0 : 0.1 + r.NextDouble() * 1.4) });
        }
    }

    /// <summary>A summon: each copy makes its own (the order runs everywhere), with its own id and its own run-out time.</summary>
    void Summon(int caster, double seconds)
    {
        if (!Games[0].InGame) return;
        string area = Games[0].AreaId;
        var r = new Random(Seed ^ (_made + 29));
        int id = _made++;
        Count("summons", 1);
        for (int i = 0; i <= Players; i++)
        {
            FuzzGame g = Games[i];
            if (!g.InCrowdScene(area)) { if (i > 0) _missed[i] = true; continue; }
            double delay = i == 0 ? 0 : 0.1 + r.NextDouble() * 0.4;
            g.CrowdHere.Add(new FuzzUnit { Id = Uid(i == 0 ? "s" : "q" + i, id), Bp = Guid32("bp-summon"), Faction = Ally, EntersAt = Clock + delay, ExpiresAt = Clock + delay + seconds + (i == 0 ? 0 : r.NextDouble() - 0.5) });
        }
    }

    void Tick()
    {
        Clock += Dt;
        // snapshot gaps count only while the host plays (no save or load of its own) and the player is in step and in the game
        if (!Games[0].InGame) for (int i = 1; i <= Players; i++) _lastSnapAt[i] = 0;
        else for (int i = 1; i <= Players; i++) if (S[i].Phase != SessionPhase.InStep || !Games[i].InGame) _lastSnapAt[i] = 0;
        if (Crowded) foreach (FuzzGame g in Games) g.CrowdTick();
        // the save worker (saves of 2 MB and more, internet runs) runs on real time: on the simulated clock it counts as
        // done within a frame, as in LifeRig
        foreach (Session s in S) { s.SaveWorker.WaitIdle(10000); s.Update((float)Dt); }
    }

    void Heal()
    {
        _snapUnreliable = false;
        if (_base != null)
        {
            // internet runs: back to each copy's own profile, not a perfect link (the internet does not heal)
            _hostLag.SetProfile(_base[0].LatencyMs / 1000, _base[0].JitterMs / 1000, _base[0].LossPercent / 100);
            for (int i = 1; i <= Players; i++) if (_lags[i - 1] != null) _lags[i - 1].SetProfile(_base[i].LatencyMs / 1000, _base[i].JitterMs / 1000, _base[i].LossPercent / 100);
            return;
        }
        _hostLag.SetProfile(0.05, 0, 0);
        foreach (LagTransport l in _lags) if (l != null) l.SetProfile(0.05, 0, 0);
    }

    /// <summary>Plays the schedule, heals, waits, checks. Returns the violations (empty: passed).</summary>
    public List<string> Play(List<FuzzStep> steps, double healSeconds = 150, double quietSeconds = 60)
    {
        foreach (FuzzStep s in steps) if (s.Kind == "join" && s.Who >= 1 && s.Who <= Players) _late[s.Who] = true;
        for (int i = 1; i <= Players; i++) if (_late[i]) ((FakeGame)Games[i]).InGame = false; else JoinPlayer(i);   // a late joiner waits at the main menu
        while (Clock < 3) Tick();   // everybody joins
        // internet runs: a join over a slow line with a 1 MB save and stalls can take longer than 3 s
        if (_base != null) { double until = Clock + 30; while (Clock < until && Enumerable.Range(1, Players).Any(i => !_late[i] && !S[i].Welcomed)) Tick(); }
        for (int i = 1; i <= Players && i < Units.Length; i++) if (S[i].Welcomed) S[0].Assign(Units[i], S[i].LocalId);   // each player starts with a character
        foreach (FuzzStep s in steps.OrderBy(x => x.At))
        {
            while (Clock < s.At) Tick();
            Do(s);
            if (Violations.Count > 0) break;
        }
        // a player who left on purpose and whose Rejoin was not in the schedule (or was shrunk away) presses it now
        for (int i = 1; i <= Players; i++) if (_left[i]) Do(new FuzzStep { At = Clock, Kind = "rejoin", Who = i });
        // heal: perfect links (50 ms, no jitter, no loss, snapshots reliable again), nobody acts
        Heal();
        // crowds: the scene goes on running (a unit only one copy has is counted only while the game runs: #194's rule,
        // and units made while paused enter only on a running tick). Done 10 s into the heal, so that a pause still on its
        // way to the host (seed 155 of the second long run) has arrived; once.
        double unpauseAt = Clock + 10;
        // crowds: a one-sided unit can need a catch-up, Session.AutoCatchUpGapSeconds (120 s) before the next one when one
        // was spent shortly before, then the host's save and a load; the heal leaves room for all of that
        if (Crowded) healSeconds = Math.Max(healSeconds, CrowdHealSeconds);
        int heal; if (int.TryParse(Environment.GetEnvironmentVariable("COOP_FUZZ_HEAL"), out heal) && heal > 0) healSeconds = heal;   // replays of a slow mend
        double end = Clock + healSeconds;
        while (Clock < end && Violations.Count == 0)
        {
            Tick();
            if (Crowded && unpauseAt >= 0 && Clock >= unpauseAt) { unpauseAt = -1; if (Games[0].Paused) { Note(0, "HEAL the host unpauses"); Games[0].Paused = false; } }
        }
        if (Violations.Count == 0) CheckUnits();
        if (Violations.Count == 0) CheckConverged("converge");
        if (Violations.Count == 0)
        {
            var before = Counters();
            Recording = true;
            end = Clock + quietSeconds;
            while (Clock < end && Violations.Count == 0) Tick();
            Recording = false;
            var after = Counters();
            foreach (var kv in after) if (before[kv.Key] != kv.Value) Bad("settle", kv.Key + " went from " + before[kv.Key] + " to " + kv.Value + " after the copies were in step");
            string[] busy = { "Command", "Resync", "SaveBegin", "SaveChunk", "SaveEnd", "Game:" + Session.RepairAskTopic, "Game:" + Session.RepairDataTopic };
            foreach (var kv in QuietTraffic) if (busy.Contains(kv.Key) || kv.Key.StartsWith("Game:" + Session.RecoverPrefix)) Bad("quiet", kv.Value + " x " + kv.Key + " in the quiet window");
            if (Violations.Count == 0) CheckUnits();
            CheckConverged("converge (end of the quiet window)");
            if (Crowded && Violations.Count == 0) CheckTraffic(quietSeconds);
        }
        // every refusal the host sent reached the player, and the player counted it
        for (int i = 1; i <= Players; i++)
            if (S[i].RefusalsReceived != _refusalsDelivered[i] && Violations.Count == 0)
                Bad("refusal", "P" + i + " was delivered " + _refusalsDelivered[i] + " refusal(s) and noted " + S[i].RefusalsReceived);
        // every order that reached the host was run there, or its player was told why not (refusals are limited to
        // RefusalsPerWindow in RefusalWindowSeconds and not repeated: one told in that window counts), or their link went
        foreach (int[] got in _hostGot)
        {
            if (Violations.Count > 0) break;
            int id = got[0], from = got[1]; double at = _hostGotAt[id];
            if (_hostRan.Contains(id) || _cutAt[from] >= at - 1) continue;
            if (_refusedAt[from].Any(x => x >= at - Session.RefusalWindowSeconds && x <= at + 15)) continue;
            Bad("refusal", "order " + id + " from P" + from + " reached the host at " + at.ToString("0.00") + "; it was not run there and P" + from + " was not told");
        }
        Count("orders given", _orderBy.Count); Count("orders run on the host", _hostRan.Count);
        Count("refusals delivered", _refusalsDelivered.Sum());
        for (int i = 1; i <= Players; i++)
        {
            Count("player loads", Games[i].Loads); Count("catch-ups applied", Games[i].CatchUpsApplied); Count("reconnect attempts", S[i].RejoinAttempts);
            Count("snapshots dropped as out of order", S[i].SnapshotsOutOfOrder); Count("story repairs applied", S[i].StoryRepairsApplied);
            Count("player state checks differing", S[i].StateChecksDiffering);
        }
        if (Crowded)
            for (int i = 1; i <= Players; i++)
            {
                Count("units paired", Games[i].Paired); Count("one-sided saves", S[i].OneSidedSaves);
                if (S[i].OneSidedSaves >= S[i].MaxOneSidedSaves && Violations.Count == 0)
                    Bad("savecap", "P" + i + " used all " + S[i].MaxOneSidedSaves + " loads of the host's save for one-sided units in one scene");
                // a load of the host's save for one-sided units is for a copy that missed units: a wave or summon it did not
                // make (loading, elsewhere, not joined, a host-only wave), or any load on either side (a load drops or
                // brings back units made since that save). Without any of these, pairing alone must have done.
                bool excused = _missed[i] || Games[i].Loads > 0 || Games[0].Loads > 0 || S[i].RejoinAttempts > 0;
                if (S[i].OneSidedSaves > 0 && !excused && Violations.Count == 0)
                    Bad("savecap", "P" + i + " spent " + S[i].OneSidedSaves + " load(s) of the host's save on one-sided units although it made every unit itself and nobody loaded a save");
            }
        // #389 (known): a wave only the host spawned is mended only by a load of the host's save, twice a session and
        // 600 s apart, so a second such miss in a scene stays one-sided. Counted as KNOWN unless COOP_FUZZ_STRICT=1.
        if (Crowded && Violations.Count > 0 && Violations[0].StartsWith("onesided") && _missed.Skip(1).Any(x => x)
            && Coverage.ContainsKey("host-only waves (#389)") && Environment.GetEnvironmentVariable("COOP_FUZZ_STRICT") != "1"
            && Violations[0].Contains(" o0"))
        { Count("KNOWN #389: a host-only wave stayed one-sided", 1); Violations.Clear(); }
        Count("host loads", Games[0].Loads); Count("host saves", Games[0].SavesStarted); Count("host game saves", Games[0].GameSavesMade); Count("orders held while the host saved, replayed", S[0].HeldReplayed);
        foreach (Session s in S) s.Stop();
        return Violations;
    }

    void Count(string what, int n) { int k; Coverage.TryGetValue(what, out k); Coverage[what] = k + n; }

    Dictionary<string, int> Counters()
    {
        var c = new Dictionary<string, int>();
        for (int i = 1; i <= Players; i++)
        {
            c["P" + i + ".storyResyncs"] = S[i].StoryResyncs; c["P" + i + ".catchUpsAsked"] = S[i].CatchUpsAsked;
            c["P" + i + ".repairsAsked"] = S[i].StoryRepairsAsked; c["P" + i + ".savesLoaded"] = S[i].SavesLoaded;
            c["P" + i + ".loads"] = Games[i].Loads; c["P" + i + ".catchUps"] = Games[i].CatchUpsApplied;
            c["P" + i + ".differing"] = S[i].StateChecksDiffering; c["P" + i + ".rejoins"] = S[i].RejoinAttempts;
        }
        c["host.saves"] = Games[0].SavesStarted;
        return c;
    }

    /// <summary>Crowds: every living unit the host has is on each player's copy and nothing else is (onesided); each
    /// host unit stands for one local unit of its blueprint, with the host's death and faction (pairs).</summary>
    void CheckUnits()
    {
        if (!Crowded) return;
        List<FuzzUnit> host = Games[0].CrowdHere.Where(u => u.Entered).ToList();
        for (int i = 1; i <= Players; i++)
        {
            FuzzGame g = Games[i];
            if (!S[i].Welcomed || g.AreaId != Games[0].AreaId) continue;   // converge says so
            var byId = g.CrowdHere.Where(u => u.Entered).ToDictionary(u => u.Id);
            var usedBy = new Dictionary<string, string>();
            foreach (FuzzUnit h in host)
            {
                FuzzUnit l = g.LocalFor(h.Id, byId);
                if (l == null) { if (!h.Dead) Bad("onesided", "P" + i + " lacks the host's living unit " + h.Id + " (" + FactionName(h.Bp) + ") after the copies were quiet"); continue; }
                string other;
                if (usedBy.TryGetValue(l.Id, out other)) Bad("pairs", "P" + i + "'s unit " + l.Id + " stands for two host units, " + other + " and " + h.Id);
                usedBy[l.Id] = h.Id;
                if (l.Bp != h.Bp) Bad("pairs", "P" + i + " paired host unit " + h.Id + " (" + FactionName(h.Bp) + ") with " + l.Id + " (" + FactionName(l.Bp) + ")");
                else if (l.Dead != h.Dead || l.Faction != h.Faction)
                    Bad("pairs", "P" + i + "'s " + l.Id + " is " + (l.Dead ? "dead" : "alive") + "/" + FactionName(l.Faction) + ", the host's " + h.Id + " " + (h.Dead ? "dead" : "alive") + "/" + FactionName(h.Faction));
            }
            foreach (FuzzUnit l in byId.Values)
                if (!l.Dead && !usedBy.ContainsKey(l.Id)) Bad("onesided", "P" + i + " has living unit " + l.Id + " (" + FactionName(l.Bp) + ") that the host has not, after the copies were quiet");
        }
    }

    /// <summary>Crowds: snapshot bytes a second to each player stay under SnapBudget for the units sent, in the quiet
    /// window (the host's units now) and over the whole run (the most units one snapshot carried).</summary>
    void CheckTraffic(double quietSeconds)
    {
        int now = Games[0].CrowdHere.Count(u => u.Entered) + 1;
        for (int i = 1; i <= Players; i++)
        {
            double quiet = _quietSnapBytes[i] / quietSeconds, budget = SnapBudget(now);
            if (quiet > budget) Bad("traffic", "P" + i + " got " + quiet.ToString("0") + " snapshot bytes/s in the quiet window for " + now + " units (budget " + budget.ToString("0") + ")");
            double whole = _snapFrom >= 0 && Clock > _snapFrom ? _snapBytes[i] / (Clock - _snapFrom) : 0, wbudget = SnapBudget(_snapUnitsMax);
            if (whole > wbudget) Bad("traffic", "P" + i + " got " + whole.ToString("0") + " snapshot bytes/s over the run, at most " + _snapUnitsMax + " units a snapshot (budget " + wbudget.ToString("0") + ")");
            int k; Coverage.TryGetValue("most snapshot bytes/s to a player (quiet)", out k); Coverage["most snapshot bytes/s to a player (quiet)"] = Math.Max(k, (int)quiet);
            Coverage.TryGetValue("most units in one snapshot", out k); Coverage["most units in one snapshot"] = Math.Max(k, _snapUnitsMax);
        }
    }

    void CheckConverged(string oracle)
    {
        Dictionary<string, string> host = Games[0].GetDigest();
        for (int i = 1; i <= Players; i++)
        {
            if (!S[i].Welcomed) { Bad(oracle, "P" + i + " is not in the session (" + S[i].Status + ")"); continue; }
            if (Games[i].AreaId != Games[0].AreaId) Bad(oracle, "P" + i + " is in " + Games[i].AreaId + ", the host in " + Games[0].AreaId);
            if (Games[i].Paused != Games[0].Paused) Bad(oracle, "P" + i + " paused=" + Games[i].Paused + ", host paused=" + Games[0].Paused);
            // owners (soak, 2026-12-08): every copy agrees who controls and whose each party member is, so no character
            // is driven by two players and none by nobody (N-player: each joined copy holds the host's table)
            if (S[i].Welcomed)
                foreach (string u in Units)
                {
                    int ho = S[0].OwnerOf(u), po = S[i].OwnerOf(u), hh = S[0].HomeOf(u), ph = S[i].HomeOf(u);
                    if (ho != po || hh != ph) { Bad("owners", "P" + i + " (id " + S[i].LocalId + ") has " + u + " controlled by " + po + ", whose " + ph + "; the host says " + ho + ", whose " + hh); break; }
                }
            var diff = Session.DigestDifferences(host, Games[i].GetDigest());
            if (diff.Count > 0) Bad(oracle, "P" + i + " differs from the host: " + string.Join("; ", diff.Take(4).ToArray()) + " (last state check: " + S[i].LastStateCheck + ")");
        }
    }
}

static class FuzzTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[fuzz] " + what); if (!ok) failed++; }

    /// <summary>The oracle a violation belongs to ("twice", "converge", ...).</summary>
    static string Oracle(List<string> v) { return v.Count == 0 ? "" : v[0].Substring(0, v[0].IndexOf(':')).Split(' ')[0]; }

    public static List<string> RunOne(int seed, int players, List<FuzzStep> steps, string mutant, out FuzzWorld world, bool crowd = false)
    {
        world = new FuzzWorld(seed, players, mutant, crowd);
        try { return world.Play(steps); }
        catch (Exception ex) { return new List<string> { "exception: " + ex.GetType().Name + ": " + ex.Message }; }
    }

    /// <summary>Removes steps while the same oracle still fails: halves, then quarters, ... then single steps.</summary>
    public static List<FuzzStep> Shrink(int seed, int players, List<FuzzStep> steps, string mutant, string oracle, int budget = 200, bool crowd = false)
    {
        var cur = new List<FuzzStep>(steps);
        int chunk = Math.Max(1, cur.Count / 2), runs = 0;
        while (chunk >= 1 && runs < budget)
        {
            bool removed = false;
            for (int at = 0; at < cur.Count && runs < budget; )
            {
                var trial = new List<FuzzStep>(cur); trial.RemoveRange(at, Math.Min(chunk, cur.Count - at));
                FuzzWorld w; runs++;
                if (Oracle(RunOne(seed, players, trial, mutant, out w, crowd)) == oracle) { cur = trial; removed = true; }
                else at += chunk;
            }
            if (!removed) chunk /= 2;
        }
        return cur;
    }

    static void PrintCoverage()
    {
        Console.WriteLine("info [fuzz] coverage: " + string.Join(", ", Covered.Select(kv => kv.Key + " " + kv.Value).ToArray()));
        Covered.Clear();
    }

    static int EnvInt(string name, int dflt) { int v; return int.TryParse(Environment.GetEnvironmentVariable(name), out v) ? v : dflt; }

    /// <summary>Runs seeds; prints each failure with its seed and shrunk steps. Returns the number of failing seeds.</summary>
    public static readonly Dictionary<string, int> Covered = new Dictionary<string, int>();

    public static int Campaign(int first, int runs, int players, string mutant, bool print, Action<int, string, List<FuzzStep>> onFail = null, bool crowd = false)
    {
        int bad = 0;
        for (int seed = first; seed < first + runs; seed++)
        {
            int p = players > 0 ? players : 1 + seed % 2;
            List<FuzzStep> plan = FuzzWorld.Plan(seed, p, crowd);
            string keep = Environment.GetEnvironmentVariable("COOP_FUZZ_KEEP");   // replay only these steps of the plan (a shrunk reproduction)
            if (!string.IsNullOrEmpty(keep)) { var idx = new HashSet<int>(keep.Split(',').Select(x => int.Parse(x.Trim()))); plan = plan.Where((x, i) => idx.Contains(i)).ToList(); }
            List<FuzzStep> full = plan;
            FuzzWorld w;
            List<string> v = RunOne(seed, p, plan, mutant, out w, crowd);
            foreach (var kv in w.Coverage) { int k; Covered.TryGetValue(kv.Key, out k); Covered[kv.Key] = kv.Key.StartsWith("most ") ? Math.Max(k, kv.Value) : k + kv.Value; }
            if (v.Count == 0) continue;
            bad++;
            string oracle = Oracle(v);
            List<FuzzStep> small = Shrink(seed, p, plan, mutant, oracle, 200, crowd);
            FuzzWorld again; List<string> v2 = RunOne(seed, p, small, mutant, out again, crowd);
            if (print)
            {
                Console.WriteLine("      [fuzz] seed " + seed + " (" + p + " player(s)" + (crowd ? ", crowd" : "") + (mutant != null ? ", mutant " + mutant : "") + "): " + v[0]);
                Console.WriteLine("      [fuzz] shrunk from " + plan.Count + " to " + small.Count + " step(s) (" + (v2.Count > 0 ? v2[0] : "no longer fails") + "):");
                foreach (FuzzStep s in small) Console.WriteLine("      [fuzz]   " + s);
                if (Environment.GetEnvironmentVariable("COOP_FUZZ_TRACE") == "1") foreach (string line in again.Trace) Console.WriteLine("      [fuzz trace] " + line);
                Console.WriteLine("      [fuzz] replay: COOP_FUZZ_SEED=" + seed + " COOP_FUZZ_RUNS=1 COOP_FUZZ_PLAYERS=" + p + (crowd ? " COOP_FUZZ_CROWD=1" : "") + (FuzzWorld.Long ? " COOP_FUZZ_LONG=1" : "") + (Environment.GetEnvironmentVariable("COOP_FUZZ_SNAPDELTA") == "1" ? " COOP_FUZZ_SNAPDELTA=1" : "") + (FuzzWorld.NetMode != null ? " COOP_FUZZ_NET=" + FuzzWorld.NetMode : "") + (Environment.GetEnvironmentVariable("COOP_FUZZ_SAVEKB") != null ? " COOP_FUZZ_SAVEKB=" + Environment.GetEnvironmentVariable("COOP_FUZZ_SAVEKB") : "") + (mutant != null ? " COOP_FUZZ_MUTANT=" + mutant : "") + (Environment.GetEnvironmentVariable("COOP_FUZZ_STRICT") == "1" ? " COOP_FUZZ_STRICT=1" : "")
                    + (string.IsNullOrEmpty(keep) ? " COOP_FUZZ_KEEP=" + string.Join(",", small.Select(x => full.IndexOf(x).ToString()).ToArray()) : ""));
            }
            if (onFail != null) onFail(seed, oracle, small);
        }
        return bad;
    }

    /// <summary>Crowd seeds in the suite (each runs about four simulated minutes with up to 150 units).</summary>
    public const int CrowdSeedsInSuite = 10;

    public static int Run()
    {
        // 2026-12-06: every opt-in is on by default now; this suite measures whole snapshots, so it pins snapdelta off (SnapdeltaTest covers the delta path)
        // COOP_FUZZ_SNAPDELTA=1 (soak runs) keeps it on, as the game has it, to fuzz the delta path's convergence
        bool delta = Environment.GetEnvironmentVariable("COOP_FUZZ_SNAPDELTA") == "1";
        FeatureSwitches.Set(FeatureSwitches.SnapDelta, delta);
        try { return RunPinned(); } finally { FeatureSwitches.Set(FeatureSwitches.SnapDelta, true); }
    }
    static int RunPinned()
    {
        failed = 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            int runs = EnvInt("COOP_FUZZ_RUNS", 0), first = EnvInt("COOP_FUZZ_SEED", 1), players = EnvInt("COOP_FUZZ_PLAYERS", 0);
            string mutant = Environment.GetEnvironmentVariable("COOP_FUZZ_MUTANT");
            if (string.IsNullOrEmpty(mutant)) mutant = null;
            bool crowd = Environment.GetEnvironmentVariable("COOP_FUZZ_CROWD") == "1";
            if (runs > 0)
            {
                int bad = Campaign(first, runs, players, mutant, true, null, crowd);
                Check(bad == 0, "long run" + (crowd ? " with crowds" : "") + ": seeds " + first + ".." + (first + runs - 1) + ", " + bad + " failing");
            }
            else
            {
                int bad = Campaign(1, 100, 0, null, true);
                Check(bad == 0, "100 fixed seeds (1 and 2 players): every oracle holds (" + bad + " failing)");
                // three and four joined players (each owns one character; cuts, rejoins, handoffs and loads among them)
                foreach (int n in new[] { 3, 4 })
                {
                    bad = Campaign(1000 * n, 20, n, null, true);
                    Check(bad == 0, "20 fixed seeds with " + n + " joined players: every oracle holds (" + bad + " failing)");
                }
                // soak 2026-12-08 (seats on, a cap of 3-4 joiners): a link cut in the instant the player leaves leaves their old
                // connection counted; their Rejoin, or another player's reconnect, was refused as "full" for good
                {
                    var own = new List<FuzzStep> { new FuzzStep { At = 40, Kind = "cut", Who = 1 }, new FuzzStep { At = 40, Kind = "leave", Who = 1 } };
                    FuzzWorld w; List<string> v = RunOne(31000087, 4, own, null, out w);
                    Check(v.Count == 0, "4 players: a player cut as they leave gets back in, not refused as full (" + (v.Count > 0 ? v[0] : "ok") + ")");
                    var other = new List<FuzzStep> { new FuzzStep { At = 40, Kind = "cut", Who = 3 }, new FuzzStep { At = 40, Kind = "leave", Who = 3 }, new FuzzStep { At = 43, Kind = "hostcut", Who = 1 } };
                    v = RunOne(31000993, 3, other, null, out w);
                    Check(v.Count == 0, "3 players: while one counts twice, another player's reconnect is not refused as full (" + (v.Count > 0 ? v[0] : "ok") + ")");
                }
                // internet runs (2026-12-08): four players on mixed home internet (good-wifi host; good-wifi, bad-link and
                // far-flaky players), the host's upload shared, 1 MB saves, line stalls; the heal keeps the profiles
                FuzzWorld.NetOverride = "mixed";
                try
                {
                    bad = Campaign(40001, 10, 4, null, true);
                    Check(bad == 0, "10 fixed seeds with 4 players on mixed home internet (shared upload, stalls, 1 MB saves): every oracle holds (" + bad + " failing)");
                }
                finally { FuzzWorld.NetOverride = null; }
                PrintCoverage();
                // the fuzzer can fail: a planted bug (a relayed order runs twice) is caught and shrunk
                int caught = 0; int shrunkTo = -1;
                Campaign(1, 4, 2, "apply-twice", false, (seed, oracle, small) => { if (oracle == "twice") { caught++; if (shrunkTo < 0) shrunkTo = small.Count; } });
                Check(caught > 0 && shrunkTo > 0 && shrunkTo <= 3, "self-check: the planted 'apply-twice' bug is caught by the 'twice' oracle and shrunk to " + shrunkTo + " step(s) (" + caught + " of 4 seeds)");
                // crowds and spawn waves (round 20)
                bad = Campaign(1, CrowdSeedsInSuite, 0, null, true, null, true);
                Check(bad == 0, CrowdSeedsInSuite + " fixed seeds with crowds and spawn waves: every oracle holds, units and traffic included (" + bad + " failing)");
                PrintCoverage();
                // two waves a minute apart: without pairing the first is mended by a load of the host's save (#194's last
                // resort), the second cannot be (the next such load is allowed 600 s later), so 'onesided' must fail
                var twoWaves = new List<FuzzStep> { new FuzzStep { At = 5, Kind = "wave", B = 20 }, new FuzzStep { At = 65, Kind = "wave", B = 20 } };
                { FuzzWorld w; List<string> v = RunOne(1, 1, twoWaves, null, out w, true); Check(v.Count == 0, "the self-checks' two waves pass without a planted bug (" + (v.Count > 0 ? v[0] : "no failure") + ")"); }
                foreach (string[] m in new[] { new[] { "no-pairing", "onesided" }, new[] { "snap-bloat", "traffic" } })
                {
                    // one run each, not shrunk (a crowd run takes some 0.3 s; shrinking is checked by 'apply-twice' above)
                    FuzzWorld w; List<string> v = RunOne(1, 1, twoWaves, m[0], out w, true);
                    Check(Oracle(v) == m[1], "self-check: the planted '" + m[0] + "' bug is caught by the '" + m[1] + "' oracle (" + (v.Count > 0 ? v[0] : "no failure") + ")");
                }
                Covered.Clear();
            }
        }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        if (Covered.Count > 0) PrintCoverage();
        Console.WriteLine((failed == 0 ? "FUZZ PASSED" : "FUZZ: " + failed + " FAILED") + " (" + watch.ElapsedMilliseconds + " ms)");
        return failed;
    }
}

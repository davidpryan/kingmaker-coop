// PROTOTYPE for issue #46 (and evidence for #42 and #23). Not part of the test suite yet: not in the AGENTS.md command
// line, no Check() calls; it prints what it sees. Build from the repo root:
//   mcs -nowarn:618,414,169,649,219,108 -main:LifeProto -out:lifeproto.exe src/Net/Protocol.cs src/Net/Transport.cs \
//     src/Net/P2PTransport.cs src/Session.cs src/TestBot.cs src/Hookcheck.cs src/Rng.cs src/StateHash.cs src/Blackbox.cs \
//     src/Soak.cs tests/*Test.cs tests/proto/LifeProto.cs
//   mono lifeproto.exe save-orders            # ready save every 30 s while the client orders: #42 and #23 counts
//   mono lifeproto.exe travel <hostFps> <clientFps> <hitchEvery> <hitchSeconds>   # e.g. travel 60 4 0 0
//   mono lifeproto.exe calls                  # game calls made while a copy is not in a game
// No ports, no threads, no sleeps: MemEnd is an in-memory link, every clock is simulated.
// Turning it into tests/LifeTest.cs: see the numbered steps in issue #46.
using System; using System.Collections.Generic; using System.IO; using System.Linq; using KingmakerCoop; using KingmakerCoop.Net;
static class LifeProto {
  static int Main(string[] a) {
    if (a.Length == 0) { Console.WriteLine("usage: save-orders | travel <hfps> <cfps> <hitchEvery> <hitchLen> | calls"); return 2; }
    var rest = a.Skip(1).ToArray();
    if (a[0] == "save-orders") return LifeSaveOrders.Run(rest);
    if (a[0] == "travel") return LifeTravel.Run(rest.Length == 4 ? rest : new[] { "60", "60", "0", "0" });
    if (a[0] == "calls") return LifeCalls.Run(rest);
    return 2;
  }
}
/// deterministic in-memory link: host side conn 1, client side conn 0
class MemEnd : ITransport {
  public MemEnd Other; public int OtherConn; public bool Up = true; public bool IsHost;
  public Queue<NetEvent> In = new Queue<NetEvent>();
  public int ConnectionCount { get { return Up ? 1 : 0; } }
  public void Poll() { }
  public bool TryDequeue(out NetEvent e) { if (In.Count > 0) { e = In.Dequeue(); return true; } e = null; return false; }
  public void Send(int c, byte[] p) { if (Up) Other.In.Enqueue(new NetEvent { Kind = NetEventKind.Data, ConnId = OtherConn, Data = (byte[])p.Clone() }); }
  public void Disconnect(int c) { if (!Up) return; Up = false; Other.Up=false; Other.In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = OtherConn }); }
  public void Dispose() { Disconnect(0); }
  public static MemEnd[] Pair() { var h = new MemEnd { IsHost = true }; var c = new MemEnd(); h.Other = c; c.Other = h; h.OtherConn = 0; c.OtherConn = 1;
    h.In.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = 1 }); c.In.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = 0 }); return new[] { h, c }; }
}

/// FakeGame with the real game's save shape: BeginSave starts a "loading process": InGame false and SaveInProgress true
/// for SaveSeconds, the file appears at the end.
class LifeGame : RecoverFakeGame, IGame {
  public static double Clock; public double SaveSeconds = 4; double _saveEnds = -1; public int ExecutedWhileSaving;
  public LifeGame(string n) : base(n) { }
  bool Saving { get { return _saveEnds >= 0 && Clock < _saveEnds; } }
  public new bool InGame { get { Finish(); return !Saving && base.InGame; } }
  public new bool SaveInProgress { get { Finish(); return Saving; } }
  public new bool BeginSave() { if (Saving || !CanSave) return false; SavesStarted++; _saveEnds = Clock + SaveSeconds; return true; }
  void Finish() { if (_saveEnds >= 0 && Clock >= _saveEnds) { File.WriteAllBytes(Path.Combine(SaveFolder, "Auto_" + SavesStarted + ".zks"), new byte[] { (byte)SavesStarted, 7, 7 }); _saveEnds = -1; } }
  public new void Execute(CommandMsg c) { if (Saving) ExecutedWhileSaving++; base.Execute(c); }
}
static class LifeSaveOrders {
  public static int Run(string[] a) {
    var hg = new LifeGame("h"); var cg = new LifeGame("c");
    var h = new Session(hg); var c = new Session(cg); h.AutoSendSaves = false; h.ReadySaveMinutes = 0.5;
    var pair = MemEnd.Pair(); pair[0].In.Clear(); pair[1].In.Clear();
    h.StartHost(new LagTransport(pair[0], 0.05, 0, 0, () => LifeGame.Clock, 1), "H", "hosting");
    pair[0].In.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = 1 }); pair[1].In.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = 0 });
    c.Join(new LagTransport(pair[1], 0.05, 0, 0, () => LifeGame.Clock, 2), "C", "joining");
    double step = 1.0/60; double nextOrder = 0; int sent = 0, cancelled = 0, snapWhileNotMine = 0; List<UnitSnapshot> lastApplied = null;
    for (double t = 0; t < 120; t += step) {
      LifeGame.Clock += step; h.Update((float)step); c.Update((float)step);
      if (t > 10 && t >= nextOrder && c.Welcomed) { nextOrder = t + 0.5; sent++;
        string u = h.OwnerOf("u-amiri") == Session.HostId ? null : "u-amiri";
        if (t > 10 && t < 10.1) h.Assign("u-amiri", c.Players.FirstOrDefault(p => p.Name == "C") != null ? c.Players.First(p => p.Name == "C").Id : 1);
        bool ok = c.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true, X = (float)t }); if (!ok) { cancelled++; if (cancelled < 3) Console.WriteLine("t=" + t.ToString("0.00") + " client cancelled own order: " + c.LastVerdict); } }
      if (cg.Applied != null && !ReferenceEquals(cg.Applied, lastApplied)) { lastApplied = cg.Applied; if (c.OwnerOf("u-amiri") == Session.HostId && t > 12) snapWhileNotMine++; }
    }
    Console.WriteLine("orders sent by client " + sent + ", run on host " + hg.Executed.Count + ", saves started " + hg.SavesStarted + ", owner of amiri " + h.OwnerOf("u-amiri"));
    Console.WriteLine("client cancelled " + cancelled + " own orders; snapshots applied while its own unit counted as the host: " + snapWhileNotMine);
    Console.WriteLine("client phase " + c.Phase + ", light " + c.SyncLight.Text + "; host light " + h.SyncLight.Text);
    foreach (var l in hg.Logs.Concat(new[]{"--- client"}).Concat(cg.Logs).Where(l => !l.Contains("round trip"))) Console.WriteLine("  " + l);
    h.Stop(); c.Stop(); return 0;
  }
}

class LifeGame2 : RecoverFakeGame, IGame {
  public static double Clock; public double SaveSeconds = 4, LoadSeconds = 10; double _saveEnds = -1, _loadEnds = -1; public string PendingArea;
  public LifeGame2(string n) : base(n) { }
  bool Saving { get { return _saveEnds >= 0 && Clock < _saveEnds; } }
  bool Loading { get { return _loadEnds >= 0 && Clock < _loadEnds; } }
  public new bool InGame { get { Finish(); return !Saving && !Loading && base.InGame; } }
  public new string AreaId { get { Finish(); return base.AreaId; } }
  public new bool SaveInProgress { get { Finish(); return Saving; } }
  public new bool BeginSave() { if (Saving || Loading || !CanSave) return false; SavesStarted++; _saveEnds = Clock + SaveSeconds; return true; }
  public new bool LoadSave(string path) { bool ok = base.LoadSave(path); if (ok) { _loadEnds = Clock + LoadSeconds; PendingArea = System.Text.Encoding.UTF8.GetString(LoadedBytes).Substring(5); } return ok; }
  public void ChangeArea(string a) { _loadEnds = Clock + LoadSeconds; PendingArea = a; }
  void Finish() {
    if (_saveEnds >= 0 && Clock >= _saveEnds) { string f = Path.Combine(SaveFolder, "Auto_" + SavesStarted + ".zks"); File.WriteAllBytes(f, System.Text.Encoding.UTF8.GetBytes("area:" + base.AreaId)); _saveEnds = -1; }
    if (_loadEnds >= 0 && Clock >= _loadEnds) { _loadEnds = -1; if (PendingArea != null) base.AreaId = PendingArea; PendingArea = null; }
  }
}
static class LifeTravel {
  public static int Run(string[] a) {
    var hg = new LifeGame2("h"); var cg = new LifeGame2("c");
    var h = new Session(hg); var c = new Session(cg); h.ReadySaveMinutes = 0;
    var pair = MemEnd.Pair(); pair[0].In.Clear(); pair[1].In.Clear();
    h.StartHost(new LagTransport(pair[0], 0.05, 0, 0, () => LifeGame2.Clock, 1), "H", "hosting");
    pair[0].In.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = 1 }); pair[1].In.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = 0 });
    c.Join(new LagTransport(pair[1], 0.05, 0, 0, () => LifeGame2.Clock, 2), "C", "joining");
    double hf = double.Parse(a[0]), cf = double.Parse(a[1]), hitchEvery = double.Parse(a[2]), hitchLen = double.Parse(a[3]);
    double step = 1.0/480; var phases = new List<string>(); string last = ""; double hN=0,cN=0,hL=0,cL=0;
    for (double t = 0; t < 150; t += step) {
      LifeGame2.Clock += step;
      if (t >= hN) { h.Update((float)Math.Min(t-hL,1.0)); hL=t; hN = t + 1/hf; if (hitchEvery>0 && Math.Floor(t/hitchEvery) != Math.Floor((t-1/hf)/hitchEvery)) hN = t + hitchLen; }
      if (t >= cN) { c.Update((float)Math.Min(t-cL,1.0)); cL=t; cN = t + 1/cf; }
      if (Math.Abs(t - 20) < step/2) { hg.ChangeArea("Camp"); Console.WriteLine("t=20 host changes area"); }
      string p = c.Phase.ToString(); if (p != last) { phases.Add(t.ToString("0.0") + ":" + p); last = p; }
    }
    Console.WriteLine("client phases " + string.Join(" ", phases.ToArray()));
    Console.WriteLine("host saves " + hg.SavesStarted + ", client loads " + cg.Loads + ", client area " + cg.AreaId + ", host area " + hg.AreaId + ", light " + c.SyncLight.Text);
    foreach (var l in hg.Logs.Concat(new[]{"--- client"}).Concat(cg.Logs).Where(l => !l.Contains("round trip") && !l.StartsWith("Sending equip") && !l.StartsWith("Equipment from"))) Console.WriteLine("  " + l);
    h.Stop(); c.Stop(); return 0;
  }
}

class LifeGame4 : RecoverFakeGame, IGame {
  public static double Clock; public double SaveSeconds = 4, LoadSeconds = 10; double _saveEnds = -1, _loadEnds = -1; public string PendingArea;
  public LifeGame4(string n) : base(n) { }
  bool Saving { get { return _saveEnds >= 0 && Clock < _saveEnds; } }
  bool Loading { get { return _loadEnds >= 0 && Clock < _loadEnds; } }
  public new bool InGame { get { Finish(); return !Saving && !Loading && base.InGame; } }
  public new string AreaId { get { Finish(); return base.AreaId; } }
  public new bool SaveInProgress { get { Finish(); return Saving; } }
  public Dictionary<string,int> CallsOut = new Dictionary<string,int>();
  void Note(string k) { if (!InGame) { int n; CallsOut.TryGetValue(k, out n); CallsOut[k] = n + 1; } }
  public new void Execute(CommandMsg c) { Note("Execute"); base.Execute(c); }
  public new void ApplySnapshot(List<UnitSnapshot> u) { Note("ApplySnapshot"); base.ApplySnapshot(u); }
  public new void ApplyInventory(InventoryState hst, ICollection<string> keep, bool kg) { Note("ApplyInventory"); base.ApplyInventory(hst, keep, kg); }
  public new int ApplyFlags(Dictionary<string,string> f) { Note("ApplyFlags"); return base.ApplyFlags(f); }
  public new void ApplyEquipment(string u, List<string> s) { Note("ApplyEquipment"); base.ApplyEquipment(u, s); }
  public new int TakeLoot(string id, int n) { Note("TakeLoot"); return base.TakeLoot(id, n); }
  public new List<UnitSnapshot> Snapshot() { Note("Snapshot"); return base.Snapshot(); }
  public new Dictionary<string,string> GetDigest() { Note("GetDigest"); return base.GetDigest(); }
  public new void OnGameMessage(string t, Dictionary<string,string> v, int f) { Note("OnGameMessage:" + t); base.OnGameMessage(t, v, f); }
  public new bool BeginSave() { if (Saving || Loading || !CanSave) return false; SavesStarted++; _saveEnds = Clock + SaveSeconds; return true; }
  public new bool LoadSave(string path) { bool ok = base.LoadSave(path); if (ok) { _loadEnds = Clock + LoadSeconds; PendingArea = System.Text.Encoding.UTF8.GetString(LoadedBytes).Substring(5); } return ok; }
  public void ChangeArea(string a) { _loadEnds = Clock + LoadSeconds; PendingArea = a; }
  void Finish() {
    if (_saveEnds >= 0 && Clock >= _saveEnds) { string f = Path.Combine(SaveFolder, "Auto_" + SavesStarted + ".zks"); File.WriteAllBytes(f, System.Text.Encoding.UTF8.GetBytes("area:" + base.AreaId)); _saveEnds = -1; }
    if (_loadEnds >= 0 && Clock >= _loadEnds) { _loadEnds = -1; if (PendingArea != null) base.AreaId = PendingArea; PendingArea = null; }
  }
}
static class LifeCalls {
  public static int Run(string[] a) {
    var hg = new LifeGame4("h"); var cg = new LifeGame4("c");
    var h = new Session(hg); var c = new Session(cg); h.ReadySaveMinutes = 0;
    var pair = MemEnd.Pair(); pair[0].In.Clear(); pair[1].In.Clear();
    h.StartHost(new LagTransport(pair[0], 0.05, 0, 0, () => LifeGame4.Clock, 1), "H", "hosting");
    pair[0].In.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = 1 }); pair[1].In.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = 0 });
    c.Join(new LagTransport(pair[1], 0.05, 0, 0, () => LifeGame4.Clock, 2), "C", "joining");
    double step = 1.0/60; var phases = new List<string>(); string last = "";
    for (double t = 0; t < 150; t += step) {
      LifeGame4.Clock += step; h.Update((float)step); c.Update((float)step);
      if (Math.Abs(t - 20) < step/2) { hg.ChangeArea("Camp"); Console.WriteLine("t=20 host changes area"); }
      if (t > 5 && ((int)(t*60)) % 30 == 0) { c.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true }); h.OnLocalCommand("u-main", new CommandMsg { UnitId = "u-main", Kind = CommandKind.Move, HasPoint = true }); h.SendGame("test.ping", new Dictionary<string,string>()); }
      if (Math.Abs(t - 3) < step/2) h.Assign("u-amiri", 1);
      string p = c.Phase.ToString(); if (p != last) { phases.Add(t.ToString("0.0") + ":" + p); last = p; }
    }
    Console.WriteLine("client calls while not in game: " + string.Join(", ", cg.CallsOut.Select(k => k.Key + "=" + k.Value).ToArray()));
    Console.WriteLine("host calls while not in game: " + string.Join(", ", hg.CallsOut.Select(k => k.Key + "=" + k.Value).ToArray()));
    Console.WriteLine("client phases " + string.Join(" ", phases.ToArray()));
    Console.WriteLine("host saves " + hg.SavesStarted + ", client loads " + cg.Loads + ", client area " + cg.AreaId + ", host area " + hg.AreaId + ", light " + c.SyncLight.Text);
    foreach (var l in hg.Logs.Concat(new[]{"--- client"}).Concat(cg.Logs).Where(l => !l.Contains("round trip") && !l.StartsWith("Sending equip") && !l.StartsWith("Equipment from"))) Console.WriteLine("  " + l);
    h.Stop(); c.Stop(); return 0;
  }
}

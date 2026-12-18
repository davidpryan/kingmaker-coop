// Runs a host and two clients in one process over localhost with a fake game. Not part of the mod.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using KingmakerCoop;
using KingmakerCoop.Net;

class FakeGame : IGame, IBotGame {
    // test bot
    public bool AtMainMenu { get { return false; } }
    public bool Stuck { get { return false; } }
    public bool StoryEnded;   // q906b019: at the main menu after the story's end (GameOver Won)
    bool IBotGame.StoryEndedAtMenu { get { return StoryEnded && !_inGame; } }
    public string LoadLatestCoopSave() { return "loading"; }
    public List<string> BotDid = new List<string>();
    public string FreshAnswer;
    public Func<string, string> ModeAnswer;   // #279: the answer to the bot's "mode-check <modes>" before a scenario (null or a null answer: "ok: mode Default")
    public readonly List<string> BotModes = new List<string>();
    public Func<string[], string> BotAnswer;   // #54: a test's own answer to an action (null: the usual one)
    public List<string> BotFresh = new List<string>();   // #190: "fresh-counters <scenario>" calls (not steps, kept out of BotDid)
    public string BotAction(string[] w, Session session) { if (w[0] == "fresh-counters") { BotFresh.Add(w.Length > 1 ? w[1] : "?"); return FreshAnswer ?? "ok: fresh counters"; } if (w[0] == "mode-check") { BotModes.Add(w.Length > 1 ? w[1] : ""); return (ModeAnswer != null ? ModeAnswer(w.Length > 1 ? w[1] : "") : null) ?? "ok: mode Default (active: Default)"; } BotDid.Add(string.Join(" ", w)); string own = BotAnswer != null ? BotAnswer(w) : null; if (own != null) return own; if (w[0] == "bump") Counters["corr.moved"] += 10; if (w[0] == "nothing") return "skip: nothing here to act on"; if (w[0] == "fightnow") return "fail: the party is in combat"; return w[0] == "bogus" ? "fail: unknown action 'bogus'" : "ok: did " + string.Join(" ", w); }
    public Dictionary<string, double> Counters = new Dictionary<string, double> { { "corr.moved", 0 }, { "dialog.outofstep", 0 } };
    public Dictionary<string, double> Metrics() { return new Dictionary<string, double>(Counters); }
    public string Name; public string AreaId { get; set; } public bool Paused { get; set; }
    // After LoadSave the game reports "not in game" for a few frames, like a loading screen.
    bool _inGame; int _loadingReads;
    public bool InGame { get { if (_loadingReads > 0) { _loadingReads--; return false; } return _inGame; } set { _inGame = value; } }
    public Action OnLoad; public string StoryFlag = "start"; public int Loads;
    public List<CommandMsg> Executed = new List<CommandMsg>(); public List<UnitSnapshot> Applied; public List<string> Logs = new List<string>();
    public string SaveFolder { get; set; }
    public FakeGame(string n) { Name = n; InGame = true; AreaId = "Oleg"; SaveFolder = Path.Combine(TestTemp.New("game"), n); Directory.CreateDirectory(SaveFolder); GameVersion = "2.1.7"; OtherMods = new List<string> { "TurnBased 1.0.9" }; PartyLevelSum = 12; GameHours = 100; }
    /// <summary>The fake's party: the game's full party of six, so a host and up to four joined players (five
    /// copies) can each control a character (2026-12-08; it was three, which left a fourth player with nobody). A
    /// suite can set PartySize lower for an older check that counts on a smaller party.</summary>
    public static readonly string[][] FullParty = { new[] { "u-main", "Baron" }, new[] { "u-amiri", "Amiri" }, new[] { "u-linzi", "Linzi" }, new[] { "u-valerie", "Valerie" }, new[] { "u-harrim", "Harrim" }, new[] { "u-jaethal", "Jaethal" } };
    public int PartySize = 6;
    public List<PartySlot> GetParty() { return FullParty.Take(Math.Max(0, Math.Min(PartySize, FullParty.Length))).Select(p => new PartySlot { UnitId = p[0], Name = p[1] }).ToList(); }
    public int ThrowOnExecute;   // #47: the next N orders throw inside the 'game'
    public void Execute(CommandMsg c) { if (ThrowOnExecute > 0) { ThrowOnExecute--; throw new InvalidOperationException("fake game failure"); } Executed.Add(c); }
    public Func<List<UnitSnapshot>> SnapshotOverride;   // CrowdTest: a crowded area (null: the usual three units)
    public List<UnitSnapshot> Snapshot() { if (SnapshotOverride != null) return SnapshotOverride(); return new List<UnitSnapshot> { new UnitSnapshot { UnitId = "u-amiri", X = 1, Y = 2, Z = 3, Damage = 7, HasBuffs = true, Buffs = new List<BuffSnapshot> { new BuffSnapshot { Guid = "stunned", SecondsLeft = 5.5f }, new BuffSnapshot { Guid = "aura", SecondsLeft = -1 } } }, new UnitSnapshot { UnitId = "wolf", Damage = 30, Dead = true, BlueprintGuid = "wolf-bp" }, new UnitSnapshot { UnitId = "u-gone", Dead = true, FinallyDead = true } }; }
    public void ApplySnapshot(List<UnitSnapshot> u) { Applied = u; }
    public Action<string> LogTap;   // the test bot's log-seen (Main wires GameBridge.LogTap the same way)
    public void Log(string t) { Logs.Add(t); if (LogTap != null) LogTap(t); }

    // belongings
    public InventoryState Inv = new InventoryState { Gold = 100, Xp = 500, Items = new Dictionary<string, int> { { "potion", 3 }, { "sword", 1 } } };
    public Dictionary<string, int> Chest = new Dictionary<string, int>();   // loot lying in the area (host's copy matters)
    public long ChestGold;
    public Dictionary<string, List<string>> Worn = new Dictionary<string, List<string>>();
    public InventoryState GetInventory() { return new InventoryState { Gold = Inv.Gold, Xp = Inv.Xp, Items = new Dictionary<string, int>(Inv.Items) }; }
    public void ApplyInventory(InventoryState host, ICollection<string> keep, bool keepGold)
    {
        foreach (var kv in host.Items) { int have; Inv.Items.TryGetValue(kv.Key, out have); if (have < kv.Value) Inv.Items[kv.Key] = kv.Value; }
        foreach (string id in Inv.Items.Keys.ToList())
        {
            int want; host.Items.TryGetValue(id, out want);
            if (Inv.Items[id] > want && !keep.Contains(id)) { if (want == 0) Inv.Items.Remove(id); else Inv.Items[id] = want; }
        }
        if (Inv.Gold < host.Gold || (Inv.Gold > host.Gold && !keepGold)) Inv.Gold = host.Gold;
        if (Inv.Xp < host.Xp) Inv.Xp = host.Xp;
    }
    /// <summary>n-edge E8/E9: the player each pick-up was carried out for (TakeLoot and TakeGold), in order.</summary>
    public readonly List<int> TakeFor = new List<int>();
    public int TakeLoot(int player, string id, int count)
    {
        TakeFor.Add(player);
        int there; Chest.TryGetValue(id, out there);
        int n = Math.Min(there, count); if (n <= 0) return 0;
        Chest[id] = there - n; int have; Inv.Items.TryGetValue(id, out have); Inv.Items[id] = have + n; return n;
    }
    public long TakeGold(int player, long amount) { TakeFor.Add(player); long n = Math.Min(ChestGold, amount); ChestGold -= n; Inv.Gold += n; return n; }
    public List<string> GetEquipment(string unitId) { List<string> w; return Worn.TryGetValue(unitId, out w) ? new List<string>(w) : new List<string> { "", "" }; }
    /// <summary>#382: like the game, an item goes on only while an unworn copy is in the party inventory (off: any list is taken as it is).</summary>
    public bool EquipNeedsCopy;
    /// <summary>#382 tests: the game applies no list for now (the second before the session's next equipment tick).</summary>
    public bool EquipHeld;
    public void ApplyEquipment(string unitId, List<string> slots)
    {
        if (EquipHeld) return;
        if (!EquipNeedsCopy) { Worn[unitId] = new List<string>(slots); return; }
        List<string> here = GetEquipment(unitId);
        if (here.Count != slots.Count) return;
        for (int i = 0; i < here.Count; i++) if (here[i] != "" && here[i] != slots[i]) here[i] = "";
        Worn[unitId] = here;
        for (int i = 0; i < here.Count; i++)
        {
            if (slots[i] == "" || here[i] != "") continue;
            int total; Inv.Items.TryGetValue(slots[i], out total);
            if (Worn.Values.Sum(l => l.Count(g => g == slots[i])) < total) here[i] = slots[i];
        }
    }

    // save handoff
    public int PartyLevelSum { get; set; }
    public double GameHours { get; set; }
    public int SavesStarted; public bool CanSave = true;
    /// <summary>Called when a save starts (a test holds SaveInProgress to look at the host while it writes).</summary>
    public Action OnBeginSave;
    /// <summary>The mod's own save (what tests set); SaveInProgress also counts the game's own save (#361), as GameBridge does.</summary>
    bool _modSaving; public bool SaveInProgress { get { return HostSave.Writing(_modSaving, false, GameSaveRunning); } set { _modSaving = value; } }
    /// <summary>#361: the game's own quicksave or autosave is running (its loading process says Save); set InGame false with it.</summary>
    public bool GameSaveRunning; public string Loaded; public byte[] NextSave;
    public bool BeginSave()
    {
        if (!CanSave) return false;
        SavesStarted++;
        File.WriteAllBytes(Path.Combine(SaveFolder, "Auto_" + SavesStarted + ".zks"), NextSave ?? new byte[] { (byte)SavesStarted, 7, 7 });
        if (OnBeginSave != null) OnBeginSave();
        return true;
    }
    public bool StoryBusy { get; set; }
    public bool LoadWorks = true;
    public bool LoadSave(string path) { if (!LoadWorks) return false; Loaded = path; LoadedBytes = File.ReadAllBytes(path); Loads++; _loadingReads = 6; if (OnLoad != null) OnLoad(); return true; }
    public byte[] LoadedBytes;

    public Dictionary<string, string> Digest = new Dictionary<string, string> { { "gold", "100" }, { "party.Amiri.equip", "0=Greatsword" } };
    public Dictionary<string, string> Flags = new Dictionary<string, string> { { "f-intro", "1" } };
    public List<string> GameMessages = new List<string>();
    /// <summary>Audit R1: a topic whose handler throws (after being recorded), as a failing game handler would.</summary>
    public string ThrowOnTopic;
    public void OnGameMessage(string topic, Dictionary<string, string> v, int from) { if (topic == ThrowOnTopic) { GameMessages.Add(from + ":" + topic + ":threw"); throw new InvalidOperationException("test: handler failed"); } GameMessages.Add(from + ":" + topic + ":" + string.Join(",", v.Select(k => k.Key + "=" + k.Value).ToArray())); }
    public int FlagReads;
    public Dictionary<string, string> GetFlags() { FlagReads++; return new Dictionary<string, string>(Flags); }
    public long FlagsSignature { get { return Flagsig.OfText(Flags); } }
    public int ApplyFlags(Dictionary<string, string> f) { Flags = new Dictionary<string, string>(f); return 1; }
    public virtual Dictionary<string, string> GetDigest()
    {
        var d = new Dictionary<string, string>(Digest);
        d["story.flags"] = string.Join(",", Flags.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key + "=" + k.Value).ToArray());
        d["story.levels"] = PartyLevelSum.ToString(); d["story.flag"] = StoryFlag;
        d["story.hours"] = GameHours.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return d;
    }

    // keeping in step
    public string GameVersion { get; set; }
    public List<string> OtherMods { get; set; }
    public string ModVersion { get; set; } = "0.9.0";
    public List<string> Dlcs { get; set; } = new List<string> { "Tieflings", "Varnhold" };
    public bool Background;
    public void KeepRunningInBackground(bool on) { Background = on; }
}

/// <summary>A fake game that can also correct story keys in place (IStoryRepair), like GameBridge.</summary>
class RepairFakeGame : FakeGame, IStoryRepair {
    public RepairFakeGame(string n) : base(n) { }
    public HashSet<string> Patchable = new HashSet<string> { "story.flag", "story.hours" };
    public bool Stubborn;                                    // applying changes nothing
    public HashSet<string> Refuse = new HashSet<string>();   // keys this copy refuses to apply
    public int DetailsGiven, Applies;
    public bool HugeDetail;                                  // host: the detail for story.flag is too big for one message
    public ICollection<string> PatchableStoryKeys { get { return Patchable; } }
    public Dictionary<string, string> GetStoryDetail(ICollection<string> keys)
    {
        DetailsGiven++;
        var d = new Dictionary<string, string>();
        if (keys.Contains("story.flag")) d["flag"] = StoryFlag;
        if (keys.Contains("story.hours")) d["hours"] = GameHours.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        if (keys.Contains("story.levels")) d["levels"] = PartyLevelSum.ToString(System.Globalization.CultureInfo.InvariantCulture);   // as repairlevels would
        if (keys.Contains("story.flag") && HugeDetail) for (int i = 0; i < 6000; i++) d["pad" + i] = "x";
        return d;
    }
    public ICollection<string> ApplyStoryDetail(ICollection<string> keys, Dictionary<string, string> v)
    {
        Applies++;
        var refused = new List<string>();
        foreach (string k in keys)
        {
            if (Refuse.Contains(k) || !Patchable.Contains(k)) { refused.Add(k); continue; }
            if (Stubborn) continue;
            if (k == "story.flag") StoryFlag = v["flag"];
            if (k == "story.hours") GameHours = double.Parse(v["hours"], System.Globalization.CultureInfo.InvariantCulture);
            if (k == "story.levels") PartyLevelSum = int.Parse(v["levels"], System.Globalization.CultureInfo.InvariantCulture);
        }
        return refused;
    }
}

/// <summary>Issue #244: one temp folder per run of the suite. Every test asks here for its folders, and Main removes
/// the lot at the end (also when a check failed or a suite threw), then checks that nothing is left.
/// COOP_TEST_KEEP=1 (or COOP_BB_KEEP=1, the older name) keeps the folder and prints where it is.</summary>
static class TestTemp {
    public const string Prefix = "cooptest-run-";
    public static readonly string Root = Path.Combine(Path.GetTempPath(), Prefix + Guid.NewGuid().ToString("N"));
    static int _n;
    public static bool Keep { get { return Environment.GetEnvironmentVariable("COOP_TEST_KEEP") == "1" || Environment.GetEnvironmentVariable("COOP_BB_KEEP") == "1"; } }
    /// <summary>A fresh path under the run's folder. Not created: the caller decides whether it is a folder or a file.</summary>
    public static string New(string tag) {
        Directory.CreateDirectory(Root);
        return Path.Combine(Root, tag + "-" + System.Threading.Interlocked.Increment(ref _n) + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
    }
    /// <summary>Removes the run's folder and says how many checks failed (0 or 1).</summary>
    public static int Finish() {
        int bad = 0;
        if (Keep) { Console.WriteLine("      [temp] kept on request: " + Root); }
        else {
            for (int i = 0; i < 5 && Directory.Exists(Root); i++) { try { Directory.Delete(Root, true); } catch (Exception) { System.Threading.Thread.Sleep(200); } }
            bool gone = !Directory.Exists(Root);
            Console.WriteLine((gone ? "ok   " : "FAIL ") + "[temp] the suite's temp folder is removed at the end (" + _n + " path(s) handed out)");
            if (!gone) bad++;
        }
        bad += Sweep();
        return bad;
    }
    /// <summary>Folders of runs that were killed before they could clean up: removed once they are a day old.</summary>
    static int Sweep() {
        try {
            foreach (string d in Directory.GetDirectories(Path.GetTempPath(), Prefix + "*")) {
                try { if (d != Root && (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(d)).TotalHours > 24) Directory.Delete(d, true); } catch (Exception) { }
            }
        } catch (Exception) { }
        return 0;
    }
}

/// <summary>Issue #300: the tests' real-time waits. The suite runs sessions on a fake clock over real sockets, so a
/// step of the fake clock must not move on while a message is still on its way, however busy the machine is.
/// Nap(ms) is the old fixed sleep followed by Transport.Settle: it returns once every message, connection and close
/// started by any Transport in this process has arrived (generous limits; it never fails a check by itself).
/// COOP_TEST_SLOW=&lt;factor&gt; (1 to 50, default 1) stretches the naps and the limits on a very busy machine.</summary>
static class TW {
    public static readonly double Slow = ReadSlow();
    static double ReadSlow() {
        double f;
        string v = Environment.GetEnvironmentVariable("COOP_TEST_SLOW");
        return double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f) && f >= 1 ? Math.Min(f, 50) : 1;
    }
    /// <summary>Real milliseconds scaled by COOP_TEST_SLOW.</summary>
    public static int Ms(int ms) { return (int)Math.Ceiling(ms * Slow); }
    public static void Nap(int ms) {
        if (ms > 0) System.Threading.Thread.Sleep(Ms(ms));
        Transport.Settle(Ms(1500), Ms(10000));
    }
    /// <summary>Waits (real time, at most seconds * COOP_TEST_SLOW) until done() is true; says whether it is.</summary>
    public static bool Until(Func<bool> done, double seconds) {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!done()) { if (clock.Elapsed.TotalSeconds > seconds * Slow) return done(); Nap(5); }
        return true;
    }
}

static class LoopbackTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) failed++; }
    /// <summary>#260: a marker pressed on any copy lands in every copy's log under one name; the clocks are compared after joining.</summary>
    static void MarkersAcrossCopies()
    {
        var hg = new FakeGame("mark-h"); var ag = new FakeGame("mark-a"); var bg = new FakeGame("mark-b");
        var host = new Session(hg); var a = new Session(ag); var b = new Session(bg);
        host.AutoSendSaves = false;
        DateTime t = new DateTime(2026, 11, 30, 23, 40, 12, 345, DateTimeKind.Utc);
        host.UtcClock = () => t; a.UtcClock = () => t; b.UtcClock = () => t.AddSeconds(-5);   // b's clock is 5 s behind
        var offline = new Session(new FakeGame("mark-o"));
        offline.AddMarker();
        Check(offline.LastMarker == "1" && offline.Net == null, "#260: offline a marker is the plain number and stays on this copy (" + offline.LastMarker + ")");
        host.StartHost(11971, "Hanna"); a.Join("127.0.0.1", 11971, "Arlo"); Fast(4, host, a); b.Join("127.0.0.1", 11971, "Beth"); Fast(4, host, a, b);
        Check(a.Status == "Joined" && b.Status == "Joined", "#260: two clients joined (" + a.Status + ", " + b.Status + ")");
        string bClock = bg.Logs.LastOrDefault(l => l.StartsWith("Co-op: clocks: the host's UTC clock is "));
        string hClock = hg.Logs.LastOrDefault(l => l.StartsWith("Co-op: clocks: player " + b.LocalId + "'s UTC clock read 23:40:07.345Z when it asked, 23:40:12.345Z here"));
        Check(bClock != null && bClock.Contains("+5.000 s from this copy's") && hClock != null, "#260: after joining both logs have the difference between the two UTC clocks (" + bClock + " | " + hClock + ")");
        Check(ag.Logs.Any(l => l.StartsWith("Co-op: clocks: the host's UTC clock is 0.000 s")), "#260: and a client whose clock agrees reads 0");

        Func<FakeGame, string, string> markerLine = (g, which) => g.Logs.LastOrDefault(l => l.StartsWith("=== MARKER " + which + " === "));
        a.AddMarker(); a.AddMarker(); Fast(2, host, a, b);
        string name = a.LocalId + "-2";
        Check(a.LastMarker == name && markerLine(ag, name) != null && markerLine(ag, name).Contains("pressed here at 23:40:12.345Z"), "#260: the presser logs the marker under its id and number (" + markerLine(ag, name) + ")");
        Check(markerLine(hg, name) != null && markerLine(hg, name).Contains("pressed by player " + a.LocalId + " at 23:40:12.345Z on its clock, 23:40:12.345Z here") && host.LastMarker == name,
            "#260: a client's marker lands in the host's log with the same name (" + markerLine(hg, name) + ")");
        Check(markerLine(bg, name) != null && markerLine(bg, name).Contains("23:40:07.345Z here"), "#260: and, passed on by the host, in the other client's log with the same name and that copy's clock (" + markerLine(bg, name) + ")");
        Check(hg.Logs.Count(l => l.StartsWith("=== MARKER " + name + " ")) == 1 && ag.Logs.Count(l => l.StartsWith("=== MARKER " + name + " ")) == 1, "#260: once in each log; the presser does not get its own marker back");

        host.AddMarker(); Fast(2, host, a, b);
        Check(markerLine(ag, "0-1") != null && markerLine(bg, "0-1") != null && markerLine(hg, "0-1").Contains("pressed here"), "#260: the host's marker lands in every log as 0-1");
        b.AddMarker(); Fast(2, host, a, b);
        string bName = b.LocalId + "-1";
        Check(markerLine(hg, bName) != null && markerLine(ag, bName) != null && markerLine(hg, bName).Contains("at 23:40:07.345Z on its clock, 23:40:12.345Z here"), "#260: a marker from the client with the slow clock shows both clock readings in the host's log (" + markerLine(hg, bName) + ")");
        foreach (FakeGame g in new[] { hg, ag, bg })
            Check(!g.Logs.Any(l => (l.StartsWith("=== MARKER") || l.StartsWith("Co-op: clocks")) && (l.Contains("Hanna") || l.Contains("Arlo") || l.Contains("Beth"))), "#260: marker and clock lines name players by id only (#79) [" + g.Name + "]");

        // A client may not speak for another player: the host names the presser by the connection.
        a.SendGame(Session.MarkTopic, new Dictionary<string, string> { { "by", "99" }, { "n", "7" }, { "utc", "0" } }); Fast(2, host, a, b);
        Check(markerLine(hg, a.LocalId + "-7") != null && markerLine(hg, "99-7") == null && markerLine(bg, a.LocalId + "-7") != null, "#260: the host names a client's marker by its connection, not by what the message says");
        double off, rtt;
        Session.ClockOffset(1000, 6050, 1100, out off, out rtt);
        Check(Math.Abs(off - 5.0) < 1e-9 && Math.Abs(rtt - 0.1) < 1e-9, "#260: the clock offset is worked out as NTP does (" + off + " s, round trip " + rtt + " s)");
        Check(Session.MarkerName(-1, 4) == "4" && Session.MarkerName(0, 4) == "0-4" && Session.UtcText(0) == "00:00:00.000Z" && Session.SignedSecs(-1.5) == "-1.500 s", "#260: marker names and times are written the same on every machine");
        host.Stop(); a.Stop(); b.Stop();
    }

    static void Pump(params Session[] s) { for (int i = 0; i < 40; i++) { foreach (var x in s) x.Update(0.05f); TW.Nap(10); } }
    /// <summary>Let simulated time pass quickly (half a second per step) while messages still get through.</summary>
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.5) { foreach (var x in s) x.Update(0.5f); TW.Nap(6); } }

    /// <summary>Like Fast, and says whether bad() was ever true after a step.</summary>
    static bool Ever(double seconds, Func<bool> bad, params Session[] s) { bool seen = false; for (double t = 0; t < seconds; t += 0.5) { foreach (var x in s) x.Update(0.5f); TW.Nap(6); seen |= bad(); } return seen; }

    static int Main() {
        CheckCount.Install();   // audit 2026-12-08: counts check lines, so a suite that ran none is a failure
        // #244: everything the suite puts on disk lives under one folder per run, removed here even when a suite throws
        int bad = 0;
        try { bad = (Suites.Only == null && Suites.ShardIndex <= 0) || (Suites.Only != null && Suites.Only.Contains("LoopbackTest")) ? MainBody() : OnlyBody(); }
        finally { bad += TestTemp.Finish(); Console.WriteLine("info [#300] waits that gave up on a message in flight: " + Transport.TestSettleGaveUp + (TW.Slow > 1 ? " (COOP_TEST_SLOW " + TW.Slow + ")" : "")); }
        return bad;
    }
    /// <summary>COOP_TEST_ONLY names suites without LoopbackTest: its own checks are skipped and only the named suites run.</summary>
    static int OnlyBody() {
        Transport.TestCounting = true;   // as MainBody: test steps wait for messages on their way (TW.Nap)
        Console.WriteLine("info [suites] " + (Suites.Only != null ? "COOP_TEST_ONLY=" + string.Join(",", Suites.Only) : "COOP_TEST_SHARD=" + Suites.ShardIndex + "/" + Suites.ShardCount) + ": LoopbackTest's own checks skipped");
        return Suites.RunAll();
    }
    static int MainBody() {
        Transport.TestCounting = true;   // #300: test steps wait for messages on their way (TW.Nap)
        // protocol round trip
        var cmd = new CommandMsg { UnitId = "u1", Kind = CommandKind.Ability, HasPoint = true, X = 1.5f, Y = -2, Z = 3, ApproachRadius = 0.3f, TargetUnitId = "t", AbilityGuid = "abc", SpellbookGuid = "sb" };
        var back = Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Command, Command = cmd })).Command;
        Check(back.UnitId == "u1" && back.Kind == CommandKind.Ability && back.HasPoint && back.X == 1.5f && back.Y == -2 && back.Z == 3 && back.ApproachRadius == 0.3f && back.TargetUnitId == "t" && back.AbilityGuid == "abc" && back.SpellbookGuid == "sb", "command survives encode/decode");
        bool threw = false; try { Protocol.Decode(new byte[] { 99 }); } catch { threw = true; }
        Check(threw, "garbage message is rejected");

        const int port = 11811;
        var hg = new FakeGame("host"); var ag = new FakeGame("a"); var bg = new FakeGame("b");
        bg.GameVersion = "2.1.7-development"; bg.OtherMods = new List<string> { "TurnBased 1.0.9", "BagOfTricks 1.14" };
        var host = new Session(hg); var a = new Session(ag); var b = new Session(bg);
        host.AutoSendSaves = false;   // exercised separately below
        host.StartHost(port, "Hosty");
        Check(host.Mode == SessionMode.Host, "host starts (" + host.Status + ")");
        a.Join("127.0.0.1", port, "Alice"); Pump(host, a);
        b.Join("127.0.0.1", port, "Bob"); Pump(host, a, b);
        Check(a.Status == "Joined" && b.Status == "Joined", "both clients join");
        Check(a.LocalId != b.LocalId && a.LocalId > 0 && b.LocalId > 0, "clients get distinct ids");
        Check(hg.Background && ag.Background, "game keeps running in the background during a session");
        Check(a.Warnings.Count == 0 && b.Warnings.Count == 1 && b.Warnings[0].Contains("2.1.7-development") && b.Warnings[0].Contains("BagOfTricks"), "a player with a different game version and mods is warned" + (b.Warnings.Count > 0 ? "" : " (none)"));
        Check(host.Warnings.Count == 1 && host.Warnings[0].Contains("Bob"), "host sees the same warning");
        Check(a.Players.Count == 3 && b.Party.Count == FakeGame.FullParty.Length, "lobby reaches clients");
        Check(a.OwnerOf("u-amiri") == Session.HostId, "host owns everything by default");

        // default: a client may not order a host-owned character
        int aCancels = a.LocalCancels;
        Check(!a.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move }), "client order for host's character is cancelled locally");
        Check(a.LocalCancels == aCancels + 1 && a.LastCancel != null && a.LastCancel.StartsWith(LocalRefusals.BelongsVerdict), "audit 2026-12-08: the cancel is counted with its verdict, for the test bot (" + a.LastCancel + ")");

        host.Assign("u-amiri", a.LocalId); host.Assign("u-linzi", b.LocalId); Pump(host, a, b);
        Check(a.OwnerOf("u-amiri") == a.LocalId && b.OwnerOf("u-amiri") == a.LocalId && b.OwnerOf("u-linzi") == b.LocalId, "assignment reaches everyone");

        // client A orders its character: host and B execute it, A does not get an echo
        aCancels = a.LocalCancels;
        Check(a.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true, X = 9 }), "owner's order runs locally");
        Check(a.LocalCancels == aCancels, "audit 2026-12-08: an order that runs is not counted as cancelled");
        Pump(host, a, b);
        Check(hg.Executed.Count == 1 && hg.Executed[0].X == 9, "host executes client's order");
        Check(bg.Executed.Count == 1 && bg.Executed[0].UnitId == "u-amiri", "other client executes it");
        Check(ag.Executed.Count == 0, "sender gets no echo");

        // host no longer controls Amiri; host order for own unit reaches both clients
        Check(!host.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move }), "host cannot order a character it gave away");
        Check(host.OnLocalCommand("u-main", new CommandMsg { UnitId = "u-main", Kind = CommandKind.Attack, TargetUnitId = "wolf" }), "host orders its own character");
        Pump(host, a, b);
        Check(ag.Executed.Count == 1 && bg.Executed.Count == 2 && ag.Executed[0].TargetUnitId == "wolf", "host order reaches both clients");

        // things the rules force on a unit are the host's call, even for a character a client owns
        int hb = hg.Executed.Count, ab = ag.Executed.Count, bb = bg.Executed.Count;
        Check(host.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.AttackOfOpportunity, TargetUnitId = "wolf" }), "host starts an attack of opportunity for a client's character");
        aCancels = a.LocalCancels;
        Check(!a.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.AttackOfOpportunity, TargetUnitId = "wolf" }), "the owning client does not start its own");
        Check(a.LocalCancels == aCancels + 1 && a.LastCancel == "cancelled here: the host decides this", "audit 2026-12-08: a host-decided order cancelled on a client is counted too (" + a.LastCancel + ")");
        Pump(host, a, b);
        Check(ag.Executed.Count == ab + 1 && bg.Executed.Count == bb + 1 && ag.Executed.Last().Kind == CommandKind.AttackOfOpportunity, "the host's one is replayed on every client");
        Check(host.OnLocalCommand("u-amiri", null), "an unsynced host action is not held up by a character someone else owns");
        Check(a.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.LootUnit, TargetUnitId = "wolf" }) && a.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.SwitchWeaponSet, Index = 1 }), "looting a body and switching weapon set are the owner's orders");
        Pump(host, a, b);
        Check(hg.Executed.Count == hb + 2 && hg.Executed.Last().Kind == CommandKind.SwitchWeaponSet && hg.Executed.Last().Index == 1 && bg.Executed.Last().Index == 1, "and reach the host and the other client");

        // unsynced order kinds: host only
        Check(host.OnLocalCommand("u-main", null) && !a.OnLocalCommand("u-amiri", null), "unsynced order kinds run on host only");

        // forged order: B sends a command for A's unit straight to the host
        int before = hg.Executed.Count; int otherBefore = bg.Executed.Count;
        var cheat = new Transport(); cheat.Connect("127.0.0.1", port); NetEvent ev = null; for (int i = 0; i < 100 && !cheat.TryDequeue(out ev); i++) TW.Nap(10);
        cheat.Send(ev.ConnId, Protocol.Encode(new Message { Type = MsgType.Command, Command = new CommandMsg { UnitId = "u-main", Kind = CommandKind.Move } }));
        Pump(host, a, b);
        Check(hg.Executed.Count == before, "order from a connection that never joined is ignored");
        cheat.Send(ev.ConnId, Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = "Mallory" })); Pump(host, a, b);
        cheat.Send(ev.ConnId, Protocol.Encode(new Message { Type = MsgType.Command, Command = new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move } }));
        Pump(host, a, b);
        Check(hg.Executed.Count == before && bg.Executed.Count == otherBefore, "order for someone else's character is refused by host");
        cheat.Send(ev.ConnId, Protocol.Encode(new Message { Type = MsgType.Command, Command = new CommandMsg { UnitId = "wolf", Kind = CommandKind.Move } }));
        Pump(host, a, b);
        Check(hg.Executed.Count == before && bg.Executed.Count == otherBefore, "client cannot give orders to enemies");
        cheat.Send(ev.ConnId, Protocol.Encode(new Message { Type = MsgType.Command, Command = new CommandMsg { UnitId = "u-linzi", Kind = CommandKind.SelfHarm } }));
        Pump(host, a, b);
        Check(hg.Executed.Count == before, "a client cannot send a host-decided order, even for a character it could own");
        // issue #121: a Hello with another protocol (a friend who did not reinstall) gets words that say what to do, and the host is told
        {
            var oldCopy = new Transport(); oldCopy.Connect("127.0.0.1", port); NetEvent oev = null; for (int i = 0; i < 100 && !oldCopy.TryDequeue(out oev); i++) TW.Nap(10);
            int warnedBefore = host.Warnings.Count;
            for (int round = 0; round < 2; round++) { oldCopy.Send(oev.ConnId, Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version - 1, Text = "Old" })); Pump(host, a, b); }
            string reject = "";
            NetEvent rev; while (oldCopy.TryDequeue(out rev)) if (rev.Kind == NetEventKind.Data) { var rej = Protocol.Decode(rev.Data); if (rej.Type == MsgType.Reject) reject = rej.Text; }
            Check(reject.Contains("install the same zip on both computers") && reject.Contains("(protocol " + Protocol.Version + ")") && reject.Contains("(protocol " + (Protocol.Version - 1) + "), an older build") && reject.Contains("co-op mod " + hg.ModVersion),
                "a Hello with another protocol is refused with both protocols, the host's version and what to do (" + reject + ")");
            Check(host.Warnings.Count == warnedBefore + 1 && host.Warnings.Last().StartsWith("Refused a player: ") && host.Warnings.Last().Contains("their copy") && host.Players.Count == 3,
                "the host gets one warning line for it, however often that copy retries (" + (host.Warnings.Count - warnedBefore) + ")");
            oldCopy.Dispose(); Pump(host, a, b);
        }
        cheat.Send(ev.ConnId, new byte[] { 200, 1, 2 }); Pump(host, a, b);
        Check(host.Players.Count == 3, "sender of a corrupt message is dropped (" + host.Players.Count + " players)");
        cheat.Dispose();

        // pause sync both ways
        ag.Paused = true; Pump(host, a, b);
        Check(hg.Paused && bg.Paused, "client pause reaches host and other client");
        hg.Paused = false; Pump(host, a, b);
        Check(!ag.Paused && !bg.Paused, "host unpause reaches clients");

        // a client that finishes loading takes the host's pause state and does not push its own
        ag.InGame = false; hg.Paused = true; Pump(host, a, b);
        ag.Paused = false; ag.InGame = true; Pump(host, a, b);
        Check(ag.Paused && hg.Paused && bg.Paused, "a client arriving from a loading screen adopts the host's pause state");
        hg.Paused = false; Pump(host, a, b);
        Check(!ag.Paused && !bg.Paused, "and pause sync carries on normally afterwards");

        // snapshots, and area mismatch
        Check(ag.Applied != null && ag.Applied.Count == 3 && ag.Applied[0].Damage == 7, "host corrections reach client");
        Check(ag.Applied[0].HasBuffs && ag.Applied[0].Buffs.Count == 2 && ag.Applied[0].Buffs[0].Guid == "stunned" && ag.Applied[0].Buffs[0].SecondsLeft == 5.5f && ag.Applied[0].Buffs[1].SecondsLeft < 0, "buff list survives the trip");
        Check(ag.Applied[1].Dead && !ag.Applied[1].HasBuffs && ag.Applied[1].Buffs.Count == 0 && ag.Applied[1].BlueprintGuid == "wolf-bp" && ag.Applied[0].BlueprintGuid == "", "death flag and unit kind survive the trip");
        Check(ag.Applied.Count == 3 && !ag.Applied[1].FinallyDead && ag.Applied[2].Dead && ag.Applied[2].FinallyDead && !ag.Applied[0].Dead, "dead and dead-for-good are told apart");
        Check(a.HostDecidesOutcomes && b.HostDecidesOutcomes && !host.HostDecidesOutcomes, "only joined clients defer damage to the host");

        // enemies and NPCs: host's orders are replayed, clients' own are cancelled
        int aBefore = ag.Executed.Count, bBefore = bg.Executed.Count;
        Check(host.OnLocalCommand("wolf", new CommandMsg { UnitId = "wolf", Kind = CommandKind.Attack, TargetUnitId = "u-main" }, false), "host runs enemy orders");
        Check(!a.OnLocalCommand("wolf", new CommandMsg { UnitId = "wolf", Kind = CommandKind.Attack, TargetUnitId = "u-linzi" }, false), "client's own enemy AI order is cancelled");
        Pump(host, a, b);
        Check(ag.Executed.Count == aBefore + 1 && bg.Executed.Count == bBefore + 1 && ag.Executed.Last().UnitId == "wolf" && ag.Executed.Last().TargetUnitId == "u-main", "host's enemy order is replayed on clients");
        Check(host.OnLocalCommand("wolf", null, false) && !a.OnLocalCommand("wolf", null, false), "unsynced enemy order kinds still only run on host");

        // save transfer (two chunks plus a remainder)
        var rng = new Random(5); var save = new byte[Protocol.SaveChunkBytes * 2 + 12345]; rng.NextBytes(save);
        host.SendLatestSave(); Check(host.SaveNotice.StartsWith("No save files"), "sending with no saves is reported (" + host.SaveNotice + ")");
        File.WriteAllBytes(Path.Combine(hg.SaveFolder, "Old.zks"), new byte[] { 1, 2, 3 }); File.SetLastWriteTimeUtc(Path.Combine(hg.SaveFolder, "Old.zks"), DateTime.UtcNow.AddHours(-1));
        File.WriteAllBytes(Path.Combine(hg.SaveFolder, "Quick.zks"), save);
        File.WriteAllBytes(Path.Combine(ag.SaveFolder, Session.ReceivedSaveFile), new byte[] { 9 }); // stale earlier transfer gets replaced
        host.SendLatestSave(); Pump(host, a, b);
        string got = Path.Combine(ag.SaveFolder, Session.ReceivedSaveFile);
        Check(host.SaveNotice.StartsWith("Sent 'Quick.zks'"), "host picks its newest save and finishes sending (" + host.SaveNotice + ")");
        Check(File.Exists(got) && File.ReadAllBytes(got).SequenceEqual(save) && File.ReadAllBytes(Path.Combine(bg.SaveFolder, Session.ReceivedSaveFile)).SequenceEqual(save), "save arrives intact on both clients");
        Check(a.SaveNotice.StartsWith("Loading") && ag.Loaded == got && Directory.GetFiles(ag.SaveFolder).Length == 1, "client loads it straight away, no leftovers");
        bg.Applied = null; bg.AreaId = "Elsewhere"; Pump(host, a, b);
        Check(bg.Applied == null && b.AreaMismatch && !a.AreaMismatch, "corrections skipped and warning raised when areas differ");

        // ---- belongings: host inventory is mirrored
        bg.AreaId = "Oleg"; Pump(host, a, b); Pump(host, a, b);
        hg.Inv.Items["potion"] = 5; hg.Inv.Items.Remove("sword"); hg.Inv.Items["wand"] = 1; hg.Inv.Gold = 250; hg.Inv.Xp = 900;
        Pump(host, a, b); Pump(host, a, b);
        Check(ag.Inv.Items.ContainsKey("wand") && ag.Inv.Items["potion"] == 5 && !ag.Inv.Items.ContainsKey("sword") && ag.Inv.Gold == 250 && ag.Inv.Xp == 900, "client inventory, gold and XP follow the host");

        // a client picks up loot that the host's chest really holds: confirmed and shared
        hg.Chest["gem"] = 2; hg.ChestGold = 40;
        ag.Inv.Items["gem"] = 2; ag.Inv.Gold += 40;
        Pump(host, a, b); Pump(host, a, b);
        Check(hg.Inv.Items.ContainsKey("gem") && hg.Inv.Items["gem"] == 2 && hg.Chest["gem"] == 0 && hg.Inv.Gold == 290 && hg.ChestGold == 0, "client loot is taken from the host's chest into the host inventory");
        Check(ag.Inv.Items["gem"] == 2 && bg.Inv.Items.ContainsKey("gem") && bg.Inv.Items["gem"] == 2 && bg.Inv.Gold == 290 && ag.Inv.Gold == 290, "looted items and gold reach every player");

        // a client claims loot the host does not have: it is not created, and disappears after the grace period
        ag.Inv.Items["crown"] = 1; ag.Inv.Gold += 5000;
        Pump(host, a, b);
        Check(ag.Inv.Items.ContainsKey("crown"), "unconfirmed pickup stays during the grace period");
        for (int i = 0; i < 4; i++) Pump(host, a, b);
        Check(!hg.Inv.Items.ContainsKey("crown") && hg.Inv.Gold == 290 && !ag.Inv.Items.ContainsKey("crown") && ag.Inv.Gold == 290, "loot the host cannot find is not created");

        // host sells something: clients lose it without reporting it as a pickup
        int chestBefore = hg.Chest["gem"]; hg.Inv.Items["potion"] = 1; Pump(host, a, b); Pump(host, a, b);
        Check(ag.Inv.Items["potion"] == 1 && hg.Inv.Items["potion"] == 1 && hg.Chest["gem"] == chestBefore, "host-side removals propagate");

        // ---- equipment follows the owner (amiri belongs to A, linzi to B, main to host)
        ag.Worn["u-amiri"] = new List<string> { "greatsword", "" }; hg.Worn["u-main"] = new List<string> { "", "shield" };
        Pump(host, a, b); Pump(host, a, b);
        Check(hg.Worn.ContainsKey("u-amiri") && hg.Worn["u-amiri"][0] == "greatsword" && bg.Worn.ContainsKey("u-amiri") && bg.Worn["u-amiri"][0] == "greatsword", "a client's equipment change reaches host and other client");
        Check(ag.Worn.ContainsKey("u-main") && ag.Worn["u-main"][1] == "shield", "the host's equipment change reaches clients");
        bg.Worn["u-amiri"] = new List<string> { "club", "" }; Pump(host, a, b); Pump(host, a, b);
        Check(hg.Worn["u-amiri"][0] == "greatsword" && bg.Worn["u-amiri"][0] == "greatsword", "a non-owner cannot change someone else's equipment");

        // ---- state comparison: the client logs where it differs from the host, once per change
        for (int i = 0; i < 3; i++) Pump(host, a, b);
        Check(ag.Logs.Count(l => l.StartsWith("State check: in step")) == 1 && ag.Logs.Count(l => l.StartsWith("State check")) == 1, "a client in step with the host says so once (" + ag.Logs.Count(l => l.StartsWith("State check")) + ")");
        // (values that just changed here are first left out as "still settling"; they are judged once they have stood still)
        ag.Digest["party.Amiri.equip"] = "0=Club"; ag.Digest["only.here"] = "1"; for (int i = 0; i < 6; i++) Pump(host, a, b);
        string diff = ag.Logs.LastOrDefault(l => l.StartsWith("State check")) ?? "";
        Check(diff.Contains("2 of 6 values differ") && diff.Contains("party.Amiri.equip: host=0=Greatsword here=0=Club") && diff.Contains("only.here: host=(none) here=1"), "differences are named with both values (" + diff + ")");
        ag.Digest["party.Amiri.equip"] = "0=Greatsword"; ag.Digest.Remove("only.here");

        // ---- a different area part ("areapart", thread "parts") is a plain difference: the game layer follows it, no save is asked
        {
            int resyncsBefore = a.StoryResyncs, loadsBefore = ag.Loads;
            hg.Digest["areapart"] = "OlegsTradingPost_SecondFloor"; ag.Digest["areapart"] = "OlegsTradingPost_FirstFloor";
            for (int i = 0; i < 6; i++) Pump(host, a, b);
            string hostPart; a.LastHostDigest.TryGetValue("areapart", out hostPart);
            Check(hostPart == "OlegsTradingPost_SecondFloor" && a.LastStateCheck.Contains("areapart: host=OlegsTradingPost_SecondFloor here=OlegsTradingPost_FirstFloor")
                && a.StoryResyncs == resyncsBefore && ag.Loads == loadsBefore, "the client can read the host's area part from its last state summary, and a different part asks for no save (" + hostPart + ")");
            ag.Digest["areapart"] = "OlegsTradingPost_SecondFloor"; for (int i = 0; i < 6; i++) Pump(host, a, b);
            Check(a.LastStateCheck.StartsWith("State check: in step"), "and once the client has followed, it is in step again (" + a.LastStateCheck + ")");
            hg.Digest.Remove("areapart"); ag.Digest.Remove("areapart"); for (int i = 0; i < 6; i++) Pump(host, a, b);
        }

        // ---- report-only values ("info." keys): named with both values, never a difference, never a reload
        {
            int resyncsBefore = a.StoryResyncs, loadsBefore = ag.Loads, notesBefore = ag.Logs.Count(l => l.StartsWith("State check note"));
            hg.Digest["info.kingdom.day"] = "12"; ag.Digest["info.kingdom.day"] = "11"; ag.Digest["info.units.onlyHere"] = "2";
            hg.Digest["info.story.like"] = "host"; ag.Digest["info.story.like"] = "here";
            for (int i = 0; i < 6; i++) Pump(host, a, b);
            var notes = ag.Logs.Where(l => l.StartsWith("State check note")).Skip(notesBefore).ToList();
            Check(a.LastStateCheck.StartsWith("State check: in step") && a.StoryResyncs == resyncsBefore && ag.Loads == loadsBefore,
                "report-only differences leave the client in step and ask for no save (" + a.LastStateCheck + ")");
            Check(notes.Count == 3 && notes.Any(l => l.Contains("info.kingdom.day: host=12 here=11")) && notes.Any(l => l.Contains("info.units.onlyHere: host=(none) here=2")) && notes.Any(l => l.Contains("info.story.like: host=host here=here")),
                "each report-only difference is logged once, with both values (" + string.Join(" | ", notes.ToArray()) + ")");
            Check(a.LastStateNotes.Contains("info.kingdom.day: host=12 here=11") && !a.LastStateCheck.Contains("info."), "and is kept apart from the state check report (" + a.LastStateNotes + ")");
            ag.Digest["info.kingdom.day"] = "10"; for (int i = 0; i < 3; i++) Pump(host, a, b);
            Check(ag.Logs.Count(l => l.StartsWith("State check note")) - notesBefore == 3, "a changed report-only value is not logged again within a minute");
            Fast(70, host, a, b);
            Check(ag.Logs.Count(l => l.StartsWith("State check note") && l.Contains("info.kingdom.day: host=12 here=10")) == 1 && a.StoryResyncs == resyncsBefore, "but is after a minute, still without a reload");
            hg.Digest.Remove("info.kingdom.day"); ag.Digest.Remove("info.kingdom.day"); ag.Digest.Remove("info.units.onlyHere"); hg.Digest.Remove("info.story.like"); ag.Digest.Remove("info.story.like");
            for (int i = 0; i < 3; i++) Pump(host, a, b);
            Check(a.LastStateNotes == "", "no notes once the values agree again (" + a.LastStateNotes + ")");
        }
        Check(host.AddMarker() == 1 && host.AddMarker() == 2 && hg.Logs.Any(l => l.Contains("=== MARKER 0-2 ===")) && host.LastMarker == "0-2", "markers are numbered and written to the log under the presser's id (" + host.LastMarker + ")");
        MarkersAcrossCopies();

        // ---- stale corrections: only the newest is applied after a stall
        TW.Nap(900); for (int i = 0; i < 20; i++) { host.Update(0.3f); TW.Nap(5); }
        TW.Nap(200); ag.Applied = null; a.Update(0.01f);
        Check(ag.Applied != null, "after a stall the newest correction is applied in one step");

        // ---- saves sent automatically: pushed for travel, otherwise only when a client really differs
        host.AutoSendSaves = true;
        Action<FakeGame> copyHost = g => { g.PartyLevelSum = hg.PartyLevelSum; g.GameHours = hg.GameHours; g.StoryFlag = hg.StoryFlag; g.AreaId = hg.AreaId; };
        ag.OnLoad = () => copyHost(ag); bg.OnLoad = () => copyHost(bg);
        hg.NextSave = new byte[] { 1, 2, 3, 4, 5 };
        Fast(30, host, a, b);   // let the earlier manual transfers age out
        int loadsAtStart = ag.Loads;
        hg.AreaId = "Trading Post"; Fast(12, host, a, b);
        Check(hg.SavesStarted == 1 && ag.Loads == loadsAtStart + 1 && ag.LoadedBytes.SequenceEqual(hg.NextSave) && bg.Loaded != null && ag.AreaId == "Trading Post", "travel: host saves at once, clients load automatically (" + host.SaveNotice + ")");

        int saves = hg.SavesStarted, loads = ag.Loads;
        hg.GameHours += 0.5; Fast(40, host, a, b);
        Check(hg.SavesStarted == saves && ag.Loads == loads, "ordinary play, with clocks half an hour apart, causes no reload");

        hg.StoryBusy = true; Fast(6, host, a, b); hg.StoryBusy = false; Fast(40, host, a, b);
        Check(hg.SavesStarted == saves && ag.Loads == loads, "a conversation that changes nothing costs no reload");

        hg.StoryBusy = true; Fast(6, host, a, b);
        hg.StoryFlag = "met Linzi"; Fast(8, host, a, b);
        Check(hg.SavesStarted == saves, "nothing is sent while the conversation is still running");
        hg.StoryBusy = false; Fast(40, host, a, b);
        Check(hg.SavesStarted == saves + 1 && ag.Loads == loads + 1 && bg.StoryFlag == "met Linzi" && a.LastStateCheck.StartsWith("State check: in step"), "a conversation that changes the story: one save, asked for by the clients that differ (" + hg.SavesStarted + ", " + ag.Loads + ")");

        saves = hg.SavesStarted; loads = ag.Loads;
        hg.PartyLevelSum = 13; Fast(40, host, a, b);
        Check(hg.SavesStarted == saves + 1 && ag.Loads == loads + 1, "a level-up reaches the clients the same way");
        saves = hg.SavesStarted; loads = ag.Loads;
        hg.GameHours += 8; Fast(40, host, a, b);
        Check(hg.SavesStarted == saves + 1 && ag.Loads == loads + 1, "so does a rest");

        // several story events in quick succession must not stack reloads
        saves = hg.SavesStarted; loads = ag.Loads;
        for (int k = 0; k < 8; k++) { hg.StoryFlag = "event " + k; hg.PartyLevelSum++; Fast(3, host, a, b); }
        Check(ag.Loads - loads <= 2 && hg.SavesStarted - saves <= 2, "eight story events in 24 seconds cost at most two reloads (" + (ag.Loads - loads) + ")");
        Fast(60, host, a, b);
        Check(ag.StoryFlag == "event 7" && a.LastStateCheck.StartsWith("State check: in step") && ag.Loads - loads <= 3, "and the clients still end up in step (" + (ag.Loads - loads) + " reloads in all)");

        // a difference that loading does not cure must not become a loop
        saves = hg.SavesStarted; loads = ag.Loads;
        ag.OnLoad = () => { copyHost(ag); ag.StoryFlag = "stubborn"; };
        hg.StoryFlag = "changed again"; Fast(400, host, a, b);
        Check(ag.Loads - loads == 3 && a.SaveNotice.StartsWith("Still out of step"), "a client that stays different after three reloads stops reloading and says so (" + (ag.Loads - loads) + ")");
        Check(a.SaveAsks.Counts().Any(kv => kv.Key.StartsWith("story:story.") && kv.Value >= 3), "#430 step 0: the story check's save asks are counted under their keys (" + a.SaveAsks.Summary() + ")");
        ag.OnLoad = () => copyHost(ag);
        loads = ag.Loads; a.RequestResync(); Fast(40, host, a, b);
        Check(ag.Loads == loads + 1 && a.LastStateCheck.StartsWith("State check: in step"), "the manual button still works, and being in step again re-arms the automatic one");
        // soak 2026-12-08 (fuzz seed 12001552): reloads that each bring what was asked for are not fruitless, even when
        // the host's story moves on during every one of them; the cap is for a difference loading does not cure
        loads = ag.Loads; int moved = 0;
        ag.OnLoad = () => { copyHost(ag); if (moved < 4) { moved++; hg.StoryFlag = "moved on " + moved; } };
        hg.StoryFlag = "busy host"; Fast(400, host, a, b);
        Check(ag.Loads - loads >= 5 && !a.SaveNotice.StartsWith("Still out of step") && ag.StoryFlag == "moved on 4" && a.LastStateCheck.StartsWith("State check: in step"),
            "a host whose story moves on during each of four reloads: the player keeps reloading and ends in step (" + (ag.Loads - loads) + " loads, " + a.SaveNotice + ")");
        ag.OnLoad = () => copyHost(ag);
        saves = hg.SavesStarted; a.RequestResync(); a.RequestResync(); Fast(6, host, a, b);
        Check(hg.SavesStarted <= saves + 1, "manual requests are rate-limited");
        Fast(40, host, a, b);

        // a client that opted out of automatic loading is never reloaded, and does not keep asking
        b.AutoLoadSaves = false; int bLoads = bg.Loads; saves = hg.SavesStarted;
        hg.StoryFlag = "opt-out test"; Fast(60, host, a, b);
        Check(bg.Loads == bLoads && ag.StoryFlag == "opt-out test" && hg.SavesStarted == saves + 1 && b.SaveNotice.StartsWith("Received"), "a client can opt out of automatic loading (" + (hg.SavesStarted - saves) + " save)");
        b.AutoLoadSaves = true; copyHost(bg);

        // the game refuses to save (combat, dialogue): wait, however long, then go
        Fast(30, host, a, b);
        hg.CanSave = false; saves = hg.SavesStarted; hg.StoryFlag = "during a fight"; Fast(30, host, a, b);
        Check(hg.SavesStarted == saves && host.SaveNotice.StartsWith("Waiting for a quiet moment"), "a save that is due waits while the game cannot save, and says so (" + host.SaveNotice + ")");
        Fast(300, host, a, b);
        Check(hg.SavesStarted == saves && host.SaveNotice.StartsWith("Waiting for a quiet moment"), "it keeps waiting however long the fight lasts");
        hg.CanSave = true; Fast(30, host, a, b);
        Check(hg.SavesStarted == saves + 1 && ag.StoryFlag == "during a fight", "and goes ahead once it can");
        host.AutoSendSaves = false;

        // two players with the same name are told apart
        Check(host.Players.Select(p => p.Name).Distinct().Count() == host.Players.Count, "player names are unique");

        // version mismatch
        var old = new Transport(); old.Connect("127.0.0.1", port); for (int i = 0; i < 100 && !old.TryDequeue(out ev); i++) TW.Nap(10);
        old.Send(ev.ConnId, Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = 999, Text = "Old" })); Pump(host, a, b);
        NetEvent reply = null; Message rm = null; int replies = 0; while (old.TryDequeue(out reply)) if (reply.Kind == NetEventKind.Data) { replies++; rm = Protocol.Decode(reply.Data); }
        Check(rm != null && rm.Type == MsgType.Reject && replies == 1 && host.Players.Count == 3, "wrong mod version is rejected and gets no game data (reply=" + (rm == null ? "none" : rm.Type.ToString()) + ", players=" + host.Players.Count + ")");
        old.Dispose();

        // a client leaving returns its characters to the host
        a.Stop(); Pump(host, b);
        Check(!ag.Background, "background running is switched back off on leaving");
        Check(host.Players.Count == 2 && host.OwnerOf("u-amiri") == Session.HostId && b.OwnerOf("u-amiri") == Session.HostId, "leaver's character returns to host");

        // host leaving
        host.Stop(); Pump(b);
        Check(b.Mode == SessionMode.Offline && b.Status.Contains("host left") && b.LeaveNotice.StartsWith("The host left the session") && !b.Rejoining && b.CanRejoin, "client notices host leaving, is told so, and is offered Rejoin without retrying by itself (" + b.Status + " / " + b.LeaveNotice + ")");
        Check(b.OnLocalCommand("u-main", null), "offline play is untouched");

        // joining nobody
        var c = new Session(new FakeGame("c")); c.Join("127.0.0.1", 11812, "Carol"); for (int i = 0; i < 300 && c.Mode != SessionMode.Offline; i++) { c.Update(0.05f); TW.Nap(10); }
        Check(c.Mode == SessionMode.Offline && c.Status.Contains("Could not connect"), "failed connection is reported (" + c.Status + ")");
        Check(c.LastProblem.Contains("Could not connect") && c.LastProblem.Contains("11812"), "the reason stays readable after the window goes back to offline (" + c.LastProblem + ")");
        Check(b.LastProblem.Contains("host left") || b.LastProblem.Contains("lost"), "a client whose host left is told why (" + b.LastProblem + ")");
        {
            var hh = new Session(new FakeGame("inc-h")); var cc = new Session(new FakeGame("inc-c"));
            hh.StartHost(11838, "H"); cc.Join("127.0.0.1", 11838, "C"); Fast(4, hh, cc);
            Check(hh.IncomingConnections == 1 && cc.LastProblem == "", "the host counts a connection that reached it (" + hh.IncomingConnections + ")");
            hh.Stop(); cc.Stop();
        }

        // game-layer messages (conversations, trades) and holding the state check during a conversation
        {
            var gh = new FakeGame("gh"); var gc = new FakeGame("gc");
            var sh = new Session(gh); var sc = new Session(gc);
            sh.StartHost(11836, "H"); sc.Join("127.0.0.1", 11836, "C"); Fast(8, sh, sc);
            sh.SendGame("dialog.start", new Dictionary<string, string> { { "dialog", "d1" } });
            sc.SendGame("trade", new Dictionary<string, string> { { "money", "-25" } }); Pump(sh, sc);
            Check(gc.GameMessages.SequenceEqual(new[] { "0:dialog.start:dialog=d1" }) && gh.GameMessages.Count == 1 && gh.GameMessages[0].EndsWith(":trade:money=-25") && !gh.GameMessages[0].StartsWith("0:"), "game-layer messages go host to clients and client to host, with the sender");
            gc.StoryBusy = true; gh.StoryFlag = "talked"; sh.SendDigestNow(); Fast(12, sh, sc);
            Check(gh.SavesStarted == 0, "a client in a conversation does not ask for a save while it is still talking");
            gc.StoryFlag = "talked"; gc.StoryBusy = false; Fast(12, sh, sc);
            Check(gh.SavesStarted == 0 && sc.LastStateCheck.StartsWith("State check: in step"), "and none afterwards when its own conversation brought it to the same state (" + sc.LastStateCheck + ")");
            gc.OnLoad = () => gc.StoryFlag = gh.StoryFlag; gc.StoryBusy = true; gh.StoryFlag = "talked more"; sh.SendDigestNow(); Fast(6, sh, sc); gc.StoryBusy = false; Fast(30, sh, sc);
            Check(gh.SavesStarted == 1, "but if it ended somewhere else, it asks once the conversation is over (" + gh.SavesStarted + ")");
            sh.Stop(); sc.Stop();
        }

        // a client that cannot play on asks with "stuck": the host sends the newest existing save even during a fight
        {
            var fh = new FakeGame("sh2"); var fc = new FakeGame("sc2"); fh.CanSave = false;
            File.WriteAllBytes(Path.Combine(fh.SaveFolder, "older.zks"), new byte[] { 9, 9, 9 });
            var sh = new Session(fh); var sc = new Session(fc);
            sh.StartHost(11837, "H"); sc.Join("127.0.0.1", 11837, "C"); Fast(8, sh, sc);
            sc.RequestResync(); Fast(30, sh, sc);
            Check(fc.Loads == 0, "an ordinary request waits while the host cannot save");
            sc.RequestResync(true); Fast(30, sh, sc);
            Check(fc.Loads == 1, "a stuck client gets the newest existing save (" + fc.Loads + " load)");
            sh.Stop(); sc.Stop();
        }

        // story flags are copied without a save
        {
            var fh = new FakeGame("fh"); var fc = new FakeGame("fc");
            var sh = new Session(fh); var sc = new Session(fc);
            sh.StartHost(11834, "H"); sc.Join("127.0.0.1", 11834, "C"); Fast(10, sh, sc);
            fc.Flags["f-chest-opened-here-only"] = "1"; Fast(4, sh, sc);
            fh.Flags["f-door"] = "2"; Fast(20, sh, sc);
            Check(fc.Flags.Count == 2 && fc.Flags["f-door"] == "2" && !fc.Flags.ContainsKey("f-chest-opened-here-only"), "story flags follow the host, including clearing one only the client had");
            Check(fh.SavesStarted == 0 && fc.Loads == 0 && sc.LastStateCheck.StartsWith("State check: in step"), "and that costs no save and no loading screen (" + sc.LastStateCheck + ")");
            sh.Stop(); sc.Stop();
        }

        // a newcomer at the menu while the host cannot save (a fight): gets the newest existing save, once
        {
            var fh = new FakeGame("nh"); var fc = new FakeGame("nc"); fc.InGame = false; fh.CanSave = false;
            File.WriteAllBytes(Path.Combine(fh.SaveFolder, "older.zks"), new byte[] { 1, 2, 3, 4 });
            var sh = new Session(fh); var sc = new Session(fc);
            sh.StartHost(11835, "H"); sc.Join("127.0.0.1", 11835, "C"); Fast(6, sh, sc);
            Check(fc.Loads == 0 && fh.SavesStarted == 0, "host in a fight, newcomer at the menu: nothing is sent at first");
            Fast(30, sh, sc);
            Check(fc.Loads == 1 && fh.SavesStarted == 0 && fh.Logs.Any(l => l.Contains("sending an existing save") ) && fh.Logs.Any(l => l.Contains("not known to be this campaign's") && l.Contains("older.zks")), "after ten seconds the newest existing save is sent instead, and the log says it is not known to be this campaign's (" + fc.Loads + " load)");
            Fast(60, sh, sc);
            Check(fc.Loads == 1, "and it is sent only once");
            sh.Stop(); sc.Stop();
        }

        // joining: no save when the newcomer is already in the host's area, a save otherwise
        {
            var jh = new FakeGame("jh"); var j1 = new FakeGame("j1"); var j2 = new FakeGame("j2") { AreaId = "Elsewhere" }; var j3 = new FakeGame("j3"); j3.InGame = false;
            var sh = new Session(jh); var s1 = new Session(j1); var s2 = new Session(j2); var s3 = new Session(j3);
            sh.StartHost(11833, "H");
            s1.Join("127.0.0.1", 11833, "Same"); Fast(15, sh, s1);
            Check(s1.Status == "Joined" && jh.SavesStarted == 0 && j1.Loads == 0, "a joiner already in the host's area gets no save and no loading screen");
            j1.OnLoad = () => j1.StoryFlag = "start"; j1.StoryFlag = "other"; Fast(30, sh, s1);
            Check(jh.SavesStarted == 1, "but if its story differs after all, it asks and gets one (" + jh.SavesStarted + ")");
            int savesBefore = jh.SavesStarted;
            s2.Join("127.0.0.1", 11833, "Away"); Fast(40, sh, s1, s2);
            Check(jh.SavesStarted == savesBefore + 1, "a joiner in another area is sent a save (" + (jh.SavesStarted - savesBefore) + ")");
            savesBefore = jh.SavesStarted;
            s3.Join("127.0.0.1", 11833, "Menu"); Fast(40, sh, s1, s2, s3);
            Check(jh.SavesStarted == savesBefore + 1, "a joiner at the main menu is sent a save (" + (jh.SavesStarted - savesBefore) + ")");
            sh.Stop(); s1.Stop(); s2.Stop(); s3.Stop();
        }

        // a client's game message is not sent before the host has welcomed it
        {
            var wh = new FakeGame("wh"); var wc = new FakeGame("wc");
            var sh = new Session(wh); var sc = new Session(wc);
            sh.StartHost(11951, "H"); sc.Join("127.0.0.1", 11951, "C");
            for (int i = 0; i < 100 && sc.Status != "Connected, joining..."; i++) { sc.Update(0.05f); TW.Nap(10); }
            sc.SendGame("trade", new Dictionary<string, string> { { "money", "-1" } }); Pump(sh, sc);
            sc.SendGame("trade", new Dictionary<string, string> { { "money", "-2" } }); Pump(sh, sc);
            Check(sc.Status == "Joined" && wh.GameMessages.Count == 1 && wh.GameMessages[0].EndsWith("money=-2"), "a client's game message before its welcome is dropped, one after it arrives (" + string.Join(" | ", wh.GameMessages.ToArray()) + ")");
            sh.Stop(); sc.Stop();
        }

        // a deal made on a client: the host's figures from before the deal must not be put back
        {
            var th = new FakeGame("th"); var tc = new FakeGame("tc");
            th.Inv.Gold = tc.Inv.Gold = 622; th.Chest["scroll"] = 5;
            var sh = new Session(th); var sc = new Session(tc);
            sh.StartHost(11952, "H"); sc.Join("127.0.0.1", 11952, "C"); Fast(8, sh, sc);
            // buy a scroll for 25, sell a potion for 10 (the hook tells the session just before the deal is closed)
            sc.SendGame("trade", new Dictionary<string, string> { { "buy.scroll", "1" }, { "sell.potion", "1" }, { "money", "-15" } });
            sc.NoteLocalTrade(new[] { "scroll", "potion" });
            tc.Inv.Gold = 607; tc.Inv.Items["scroll"] = 1; tc.Inv.Items["potion"] = 2;
            Func<bool> bounced = () => tc.Inv.Gold != 607 || tc.Inv.Items["potion"] != 2 || tc.Inv.Items["scroll"] != 1;
            bool early = Ever(2, bounced, sc);   // the host has not made the deal yet: its last figures predate it
            th.Inv.Gold = 607; th.Inv.Items["scroll"] = 1; th.Inv.Items["potion"] = 2;   // now it has
            bool later = Ever(12, bounced, sh, sc);
            Check(!early && !later && th.Inv.Gold == 607, "after a client's deal its gold and traded items do not flicker back to the host's older figures (early " + early + ", later " + later + ", gold " + tc.Inv.Gold + ")");
            Check(!th.Logs.Any(l => l.StartsWith("Loot from") || l.StartsWith("Gold from")) && th.Chest["scroll"] == 5, "items from a local deal are not reported to the host as loot");
            // a deal the host never makes: the client settles to the host's figures after the time limit
            sc.NoteLocalTrade(new[] { "scroll" }); tc.Inv.Gold = 582; tc.Inv.Items["scroll"] = 2;
            Fast(3, sh, sc);
            bool heldThenSettled = tc.Inv.Gold == 582;
            Fast(12, sh, sc);
            Check(heldThenSettled && tc.Inv.Gold == 607 && tc.Inv.Items["scroll"] == 1, "a deal the host does not make is undone after the time limit (gold " + tc.Inv.Gold + ")");
            // a deal the host refuses (vendor.refused): the client stops holding it and settles at once
            sc.NoteLocalTrade(new[] { "scroll" }); tc.Inv.Gold = 582; tc.Inv.Items["scroll"] = 2;
            Fast(1, sh, sc);
            bool heldBeforeRefusal = tc.Inv.Gold == 582 && tc.Inv.Items["scroll"] == 2;
            sc.DropLocalTrade();
            Fast(2, sh, sc);
            Check(heldBeforeRefusal && tc.Inv.Gold == 607 && tc.Inv.Items["scroll"] == 1 && !th.Logs.Any(l => l.StartsWith("Loot from") || l.StartsWith("Gold from")),
                "a refused deal is undone at once after DropLocalTrade, not after the time limit, and not reported as loot (gold " + tc.Inv.Gold + ", scroll " + tc.Inv.Items["scroll"] + ")");
            sh.DropLocalTrade();   // the host has no local trade to drop: nothing happens
            Fast(1, sh, sc);
            Check(th.Inv.Gold == 607 && tc.Inv.Gold == 607, "DropLocalTrade on the host changes nothing");
            sh.Stop(); sc.Stop();
        }

        // game messages with two clients: the host's reach both, a client's only the host
        {
            var gh = new FakeGame("mh"); var ga = new FakeGame("ma"); var gb = new FakeGame("mb");
            var sh = new Session(gh); var sa = new Session(ga); var sb = new Session(gb);
            sh.StartHost(11853, "H"); sa.Join("127.0.0.1", 11853, "A"); sb.Join("127.0.0.1", 11853, "B"); Fast(10, sh, sa, sb);
            sh.SendGame("dialog.answer", new Dictionary<string, string> { { "answer", "a1" } }); Pump(sh, sa, sb);
            Check(ga.GameMessages.SequenceEqual(new[] { "0:dialog.answer:answer=a1" }) && gb.GameMessages.SequenceEqual(new[] { "0:dialog.answer:answer=a1" }) && gh.GameMessages.Count == 0, "a game message from the host reaches every client");
            sa.SendGame("dialog.ask", new Dictionary<string, string> { { "answer", "a2" } }); Pump(sh, sa, sb);
            Check(gh.GameMessages.Count == 1 && gh.GameMessages[0] == sa.LocalId + ":dialog.ask:answer=a2" && gb.GameMessages.Count == 1 && ga.GameMessages.Count == 1, "a game message from a client reaches the host only, not the other client and not itself (" + string.Join(" | ", gh.GameMessages.Concat(gb.GameMessages).ToArray()) + ")");

            // a state check that arrives while the client's own game is in a conversation is held, then judged
            Check(sa.LastStateCheck != null && sa.LastStateCheck.StartsWith("State check: in step"), "the client starts in step (" + sa.LastStateCheck + ")");
            ga.StoryBusy = true; ga.Digest["gold"] = "555"; sh.SendDigestNow(); Fast(12, sh, sa, sb);
            Check(sa.LastStateCheck.StartsWith("State check: in step"), "during its conversation the client does not judge the host's state (" + sa.LastStateCheck + ")");
            ga.StoryBusy = false; Fast(8, sh, sa, sb);
            Check(sa.LastStateCheck.Contains("gold: host=100 here=555") && gh.SavesStarted == 0, "after it, the held check is judged and the difference named (" + sa.LastStateCheck + ")");
            sh.Stop(); sa.Stop(); sb.Stop();
        }

        // story repair in place: patch first, reload last
        {
            var rh = new RepairFakeGame("rh"); var rc = new RepairFakeGame("rc");
            Action copy = () => { rc.StoryFlag = rh.StoryFlag; rc.GameHours = rh.GameHours; rc.PartyLevelSum = rh.PartyLevelSum; };
            rc.OnLoad = copy;
            var sh = new Session(rh); var sc = new Session(rc);
            sh.StartHost(11961, "H"); sc.Join("127.0.0.1", 11961, "C"); Fast(16, sh, sc);
            Check(rc.Loads == 0 && rh.SavesStarted == 0 && sc.LastStateCheck.StartsWith("State check: in step"), "repair: the client starts in step without a save");

            rh.StoryFlag = "met Linzi"; Fast(30, sh, sc);
            Check(rc.StoryFlag == "met Linzi" && rc.Loads == 0 && rh.SavesStarted == 0 && sc.StoryRepairsAsked == 1 && sc.StoryRepairsApplied == 1 && rh.DetailsGiven == 1,
                "repair: a story difference the game can patch is corrected in place, with no save and no loading screen (asked " + sc.StoryRepairsAsked + ", loads " + rc.Loads + ")");
            Check(sc.LastStateCheck.StartsWith("State check: in step") && rc.Logs.Any(l => l.StartsWith("Co-op: story corrected in place from the host's detail: story.flag")), "repair: and the client is in step again and says what it corrected (" + sc.LastStateCheck + ")");
            Check(sc.StoryFixes.TriedOf("story.flag") == 1 && sc.StoryFixes.DoneOf("story.flag") == 1 && sc.StoryFixes.FellBackOf("story.flag") == 0,
                "storyfix counters: a key corrected in place counts one try and one done, no fallback (" + sc.StoryFixes.Line() + ")");

            rh.GameHours += 2; Fast(30, sh, sc);
            Check(rc.GameHours == rh.GameHours && rc.Loads == 0 && rh.SavesStarted == 0, "repair: the clock is corrected the same way (" + rc.GameHours + " vs " + rh.GameHours + ")");

            // a difference the game cannot patch goes straight to the host's save, without asking for detail
            int asked = sc.StoryRepairsAsked;
            rh.PartyLevelSum = 13; Fast(40, sh, sc);
            Check(rc.Loads == 1 && sc.StoryRepairsAsked == asked && rc.Logs.Any(l => l.StartsWith("Co-op: story.levels cannot be corrected in place")), "repair: an unpatchable key (story.levels) loads the host's save at once (" + rc.Loads + " load, " + (sc.StoryRepairsAsked - asked) + " asks)");
            Check(sc.StoryFixes.FellBackOf("story.levels") == 1 && sc.StoryFixes.TriedOf("story.levels") == 0 && sc.StoryFixes.Metrics()["storyfix.levels.fallback"] == 1,
                "storyfix counters: a key that cannot be corrected in place counts one fallback to the host's save and no try (" + sc.StoryFixes.Line() + ")");
            Fast(20, sh, sc);

            // patched but still different: two tries, then the save, within about twenty seconds
            asked = sc.StoryRepairsAsked; int rloads = rc.Loads;
            rc.Stubborn = true; rh.StoryFlag = "stubborn"; sh.SendDigestNow();
            double firstAsk = -1, loadedAt = -1;
            for (double t = 0; t < 80 && loadedAt < 0; t += 0.5)
            {
                sh.Update(0.5f); sc.Update(0.5f); TW.Nap(6);
                if (firstAsk < 0 && sc.StoryRepairsAsked > asked) firstAsk = t;
                if (rc.Loads > rloads) loadedAt = t;
            }
            Check(sc.StoryRepairsAsked - asked == 2 && rc.Loads == rloads + 1 && rc.StoryFlag == "stubborn", "repair: a key that stays different after two corrections falls back to the host's save (" + (sc.StoryRepairsAsked - asked) + " asks, " + (rc.Loads - rloads) + " load)");
            Check(firstAsk >= 0 && loadedAt - firstAsk <= 30, "repair: the fallback comes within 30 s of the first try (" + (loadedAt - firstAsk) + " s)");
            Check(rc.Logs.Any(l => l.StartsWith("Co-op: story.flag still differs after 2 corrections in place")), "repair: and the log names the key that could not be patched");
            Fast(20, sh, sc);
            Check(sc.LastStateCheck.StartsWith("State check: in step"), "repair: in step after that load (" + sc.LastStateCheck + ")");

            // the loop guard still holds when neither the patch nor the save cures it
            rc.OnLoad = () => { copy(); rc.StoryFlag = "never"; };
            asked = sc.StoryRepairsAsked; rloads = rc.Loads;
            rh.StoryFlag = "loop test"; Fast(400, sh, sc);
            Check(rc.Loads - rloads == 3 && sc.StoryRepairsAsked - asked == 2 && sc.SaveNotice.StartsWith("Still out of step"), "repair: with the loop guard, two tries and three reloads at most, then it stops (" + (sc.StoryRepairsAsked - asked) + " asks, " + (rc.Loads - rloads) + " loads)");
            rc.OnLoad = copy; rc.Stubborn = false; sc.RequestResync(); Fast(40, sh, sc);
            Check(sc.LastStateCheck.StartsWith("State check: in step"), "repair: the manual button brings it back in step (" + sc.LastStateCheck + ")");

            // a key the client refuses to apply: one ask, then the save at the next check
            asked = sc.StoryRepairsAsked; rloads = rc.Loads;
            rc.Refuse.Add("story.flag"); rh.StoryFlag = "refused"; Fast(40, sh, sc);
            Check(sc.StoryRepairsAsked - asked == 1 && rc.Loads == rloads + 1 && rc.StoryFlag == "refused" && rc.Logs.Any(l => l.Contains("refused here, so the host's save will be loaded: story.flag")), "repair: a correction the client refuses goes to the save after one ask (" + (sc.StoryRepairsAsked - asked) + " asks, " + (rc.Loads - rloads) + " load)");
            Check(sc.StoryFixes.FellBackOf("story.flag") >= 1, "storyfix counters: a refused correction counts as a fallback (" + sc.StoryFixes.Line() + ")");
            rc.Refuse.Clear(); Fast(20, sh, sc);

            // PR 749 game run: a key refused once went straight to a save at every later difference until a fully clean
            // check (13 saves in kingdom-long). The save settles the refused difference; a new one is tried in place again.
            asked = sc.StoryRepairsAsked; rloads = rc.Loads;
            rc.Refuse.Add("story.flag");
            rc.OnLoad = () => { copy(); rc.Refuse.Clear(); rh.StoryFlag = "moved on while loading"; };   // the host's next day, no clean check between
            rh.StoryFlag = "refused again"; Fast(60, sh, sc);
            Check(rc.Loads == rloads + 1 && sc.StoryRepairsAsked - asked == 2 && rc.StoryFlag == "moved on while loading",
                "repair: after the save that settled a refused key, the next difference of that key is corrected in place, not with another save (" + (sc.StoryRepairsAsked - asked) + " asks, " + (rc.Loads - rloads) + " loads)");
            rc.OnLoad = copy; Fast(20, sh, sc);
            // and corrections that take, one after another with no clean check between (a kingdom day after day), never
            // run out of tries
            asked = sc.StoryRepairsAsked; rloads = rc.Loads;
            for (int i = 0; i < 12; i++) { rh.StoryFlag = "day " + i; rh.GameHours += 1; Fast(4, sh, sc); }
            Fast(12, sh, sc);
            Check(rc.Loads == rloads && sc.StoryRepairsAsked - asked >= 3 && rc.StoryFlag == "day 11",
                "repair: corrections that take do not use up the tries (" + (sc.StoryRepairsAsked - asked) + " asks, " + (rc.Loads - rloads) + " loads)");
            Fast(20, sh, sc);

            // kingdom-long on main 40daf6a: a host that moves on every second (kingdom days passing) made each correction
            // look failed against its next summary; the tries ran out and the copy stopped correcting. A correction that
            // equals what the host sent took, however far the host has gone since.
            asked = sc.StoryRepairsAsked; rloads = rc.Loads;
            for (int i = 0; i < 60; i++) { rh.StoryFlag = "moving " + i; for (int j = 0; j < 3; j++) { sh.Update(0.5f); sc.Update(0.5f); TW.Nap(6); } }
            rh.StoryFlag = "stopped moving"; Fast(30, sh, sc);
            Check(rc.Loads == rloads && rc.StoryFlag == "stopped moving" && sc.StoryRepairsAsked - asked >= 5,
                "repair: a host that keeps moving on is followed by corrections in place, with no save (" + (sc.StoryRepairsAsked - asked) + " asks, " + (rc.Loads - rloads) + " loads)");
            Fast(20, sh, sc);

            // a stuck client is never held up by a repair in progress
            rh.CanSave = false; File.WriteAllBytes(Path.Combine(rh.SaveFolder, "older.zks"), new byte[] { 4, 4, 4 });
            asked = sc.StoryRepairsAsked; rloads = rc.Loads; int savesNow = rh.SavesStarted;
            rc.Stubborn = true; rh.StoryFlag = "stuck test"; sh.SendDigestNow();
            for (int i = 0; i < 80 && sc.StoryRepairsAsked == asked; i++) { sh.Update(0.5f); sc.Update(0.5f); TW.Nap(6); }
            bool midRepair = sc.StoryRepairsAsked == asked + 1 && rc.Loads == rloads;
            sc.RequestResync(true); Fast(30, sh, sc);
            Check(midRepair && rc.Loads == rloads + 1 && rh.SavesStarted == savesNow, "repair: a stuck request during a repair attempt still gets the newest existing save, as without a repair (" + (rc.Loads - rloads) + " load)");
            rh.CanSave = true; rc.Stubborn = false;
            Fast(40, sh, sc);

            // repairlevels-like: once the client can correct story.levels in place, a level difference costs no save
            rloads = rc.Loads; int levelsDone = sc.StoryFixes.DoneOf("story.levels"), levelsBack = sc.StoryFixes.FellBackOf("story.levels");
            int freshAsks = rh.Logs.Count(l => l.Contains("asked for a fresh save"));
            rc.Patchable.Add("story.levels"); rh.PartyLevelSum += 2; Fast(40, sh, sc);
            Check(rc.PartyLevelSum == rh.PartyLevelSum && rc.Loads == rloads && sc.StoryFixes.DoneOf("story.levels") == levelsDone + 1 && sc.StoryFixes.FellBackOf("story.levels") == levelsBack
                && rh.Logs.Count(l => l.Contains("asked for a fresh save")) == freshAsks,
                "storyfix: a story.levels difference the client can correct in place is corrected without a save (" + rc.Loads + " vs " + rloads + " loads; " + sc.StoryFixes.Line() + ")");
            rc.Patchable.Remove("story.levels");
            sh.Stop(); sc.Stop();
        }

        // a client that can repair, with a host that cannot describe anything: one ask, then the save
        {
            var ph = new FakeGame("ph"); var pc = new RepairFakeGame("pc");
            pc.OnLoad = () => { pc.StoryFlag = ph.StoryFlag; };
            var sh = new Session(ph); var sc = new Session(pc);
            sh.StartHost(11962, "H"); sc.Join("127.0.0.1", 11962, "C"); Fast(16, sh, sc);
            ph.StoryFlag = "plain host"; Fast(40, sh, sc);
            Check(sc.StoryRepairsAsked == 1 && pc.Applies == 0 && pc.Loads == 1 && pc.StoryFlag == "plain host" && pc.Logs.Any(l => l.StartsWith("Co-op: the host cannot describe story.flag")), "repair: a host without repair support answers 'none' and the client loads its save after one ask (" + sc.StoryRepairsAsked + " asks, " + pc.Loads + " load)");
            Check(!ph.GameMessages.Any(m => m.Contains("repair.")), "repair: repair messages never reach the game layer's own message handler");
            sh.Stop(); sc.Stop();
        }

        // a detail too big for one game message is left out by the host and named; the client loads the save instead
        {
            var bh = new RepairFakeGame("bh") { HugeDetail = true }; var bc = new RepairFakeGame("bc");
            bc.OnLoad = () => { bc.StoryFlag = bh.StoryFlag; bc.GameHours = bh.GameHours; };
            var sh = new Session(bh); var sc = new Session(bc);
            sh.StartHost(11963, "H"); sc.Join("127.0.0.1", 11963, "C"); Fast(16, sh, sc);
            bh.StoryFlag = "huge"; bh.GameHours += 2; Fast(40, sh, sc);
            Check(sc.Status == "Joined" && bc.GameHours == bh.GameHours && bc.Loads == 1 && bc.StoryFlag == "huge" && bc.Logs.Any(l => l.StartsWith("Co-op: the host could not send the detail for story.flag")),
                "repair: a key whose detail is too big is named and left to the save, the rest is still corrected, and the connection stays up (" + sc.Status + ", " + bc.Loads + " load)");
            sh.Stop(); sc.Stop();
        }

        // #111: a surplus copy on this player's sell table is neither removed nor counted as worn
        {
            Func<int, int, int, int, string> split = (nHere, nHost, nLoose, nTable) => { int r, t, w; InventoryState.SplitSurplus(nHere, nHost, nLoose, nTable, out r, out t, out w); return r + "/" + t + "/" + w; };
            Check(split(2, 1, 0, 1) == "0/1/0", "inventory surplus: one worn and one on the sell table, the host has one: the table copy is left and nothing counts as worn (" + split(2, 1, 0, 1) + ")");
            Check(split(2, 1, 0, 0) == "0/0/1" && split(3, 1, 0, 0) == "0/0/2", "inventory surplus: without a sell table a surplus nobody holds loose is worn, as before (" + split(2, 1, 0, 0) + ", " + split(3, 1, 0, 0) + ")");
            Check(split(3, 1, 1, 1) == "1/1/0" && split(3, 0, 1, 1) == "1/1/1" && split(5, 2, 4, 1) == "3/0/0", "inventory surplus: loose copies go first, then the table's are left, only the rest is worn (" + split(3, 1, 1, 1) + ", " + split(3, 0, 1, 1) + ", " + split(5, 2, 4, 1) + ")");
            Check(split(1, 1, 1, 0) == "0/0/0" && split(1, 2, 1, 1) == "0/0/0" && split(2, -1, 5, 5) == "2/0/0" && split(2, 0, -1, -1) == "0/0/2", "inventory surplus: no surplus, nothing to do; odd figures never give a negative part ("
                + split(1, 1, 1, 0) + ", " + split(1, 2, 1, 1) + ", " + split(2, -1, 5, 5) + ", " + split(2, 0, -1, -1) + ")");
        }

        Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
        return failed + Suites.RunAll();   // every other suite, found by name (class Suites below)
    }
}

/// <summary>
/// The suites after LoopbackTest's own checks, found by reflection instead of a hand-kept "+ XTest.Run()" line: every
/// class in test.exe whose name ends in "Test" and that has a <c>public static int Run()</c>. Each runs once, in the
/// order of <see cref="First"/> and then by name (ordinal). A suite that another suite runs itself (JoinSaveTest, run
/// by RecoverTest) makes its Run internal so it is not found here. tests/TestfilesTest.cs checks that every
/// tests/*Test.cs file has its suite here and that no suite is also called by name from another one.
/// </summary>
static class Suites {
    /// <summary>Suites that run before the others, in this order: the network flows that ran first when the list was
    /// kept by hand (they use the fixed ports and timings the later suites assume are quiet). Others need nothing here.</summary>
    public static readonly string[] First = { "P2PTest", "BotTest", "LagTest", "LeaveTest", "RescueTest", "PortraitTest", "RecoverTest", "FeedbackTest", "LanesTest", "TimeTest" };

    /// <summary>COOP_TEST_ONLY=NameTest,OtherTest (or names without "Test"; case ignored) runs only those suites, for
    /// iterating on one change. Null when unset: the whole suite runs. A name that matches no suite is a failure, so a
    /// typo cannot pass as "0 failed". Commit only after a run without it (AGENTS.md).</summary>
    public static readonly HashSet<string> Only = ReadOnly();
    static HashSet<string> ReadOnly() {
        string v = Environment.GetEnvironmentVariable("COOP_TEST_ONLY");
        if (string.IsNullOrWhiteSpace(v)) return null;
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string part in v.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries))
            set.Add(part.EndsWith("Test", StringComparison.OrdinalIgnoreCase) ? part : part + "Test");
        return set.Count == 0 ? null : set;
    }

    /// <summary>COOP_TEST_SHARD=i/n (CI, and tools/test-quiet.sh --par): split the whole suite over n machines or processes: shard 0 runs
    /// LoopbackTest's own checks and, after them, its share of the suites; every shard takes suites by weight (AssignShards). ShardIndex is -1 when
    /// unset. Not for the run before a commit.</summary>
    public static readonly int ShardIndex = ReadShard(0), ShardCount = ReadShard(1);
    static int ReadShard(int part) {
        string v = Environment.GetEnvironmentVariable("COOP_TEST_SHARD");
        if (string.IsNullOrWhiteSpace(v)) return part == 0 ? -1 : 1;
        string[] p = v.Split('/'); int i, n;
        if (p.Length != 2 || !int.TryParse(p[0], out i) || !int.TryParse(p[1], out n) || n < 1 || i < 0 || i >= n) throw new ArgumentException("COOP_TEST_SHARD must be i/n with 0 <= i < n, got '" + v + "'");
        return part == 0 ? i : n;
    }

    public static MethodInfo RunOf(Type t) {
        MethodInfo m = t.GetMethod("Run", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
        return m != null && m.ReturnType == typeof(int) ? m : null;
    }

    /// <summary>Feature switches are process-wide: a suite that leaves one changed makes every later suite run differently
    /// in the whole suite than alone (VerbsTest passed in the whole suite only because SwitchesTest left the opt-ins off;
    /// alone it failed). Each suite starts with every switch at its default, as it does alone (COOP_TEST_ONLY); a suite
    /// that leaves one changed is a failure naming it and the switches.</summary>
    static void SwitchesToDefaults() {
        string saved = FeatureSwitches.FilePath; FeatureSwitches.FilePath = null;
        try { FeatureSwitches.ClearBlocks(); FeatureSwitches.ResetToDefaults(); }
        finally { FeatureSwitches.FilePath = saved; }
    }
    static int SwitchesLeftChanged(string suite) {
        string after = FeatureSwitches.List();
        SwitchesToDefaults();
        string defaults = FeatureSwitches.List();
        if (after == defaults) return 0;
        var d = defaults.Split(' ');
        string diff = string.Join(", ", after.Split(' ').Where(x => !d.Contains(x)).ToArray());
        Console.WriteLine("FAIL [suites] " + suite + " left feature switches changed for the suites after it: " + diff + " (put back to the defaults)");
        return 1;
    }


    /// <summary>Rough seconds of the slow suites at COOP_TEST_SLOW=3 (CI timings, 2026-12-10); every suite not named is counted as 3 s. Only used to
    /// share the suites over the CI shards evenly: a wrong number makes a shard slower, never a suite skipped.</summary>
    static readonly Dictionary<string, double> ShardWeights = new Dictionary<string, double>(StringComparer.Ordinal) {
        { "P2PTest", 260 }, { "P2PLobbyTest", 315 }, { "BotTest", 130 }, { "LagTest", 120 }, { "AutobackupTest", 70 }, { "RescueTest", 59 }, { "TimeTest", 52 },
        { "LanesTest", 50 }, { "FuzzTest", 40 }, { "SaveStoreTest", 35 }, { "SoakTest", 32 }, { "OnesidedTest", 23 }, { "RecoverTest", 22 },
        { "KingdomTest", 22 }, { "WiringTest", 25 }, { "StoryfixFlowTest", 14 }, { "SaveworkerTest", 14 }, { "LeaveTest", 13 }, { "FieldtripTest", 12 },
        { "SyncpanelTest", 11 }, { "RestdriftTest", 11 }, { "HostfreezeTest", 11 }, { "FixtureTest", 10 }, { "PhaseTest", 15 }, { "PortraitTest", 8 },
        { "SaveHoldTest", 9 }, { "BlackboxTest", 8 }, { "MapkeyTest", 8 }, { "SwitchesTest", 8 }, { "LifeTest", 7 }, { "PrecheckTest", 7 }, { "SolobackupTest", 7 },
    };

    /// <summary>LoopbackTest's own checks in the same rough CI seconds as ShardWeights (2026-12-18: 240 s on a hosted runner at COOP_TEST_SLOW=3,
    /// 84 s locally), and shard 0's tool self-tests and scenario checks, which only CI runs (13 s). Shard 0 starts with these as its load.</summary>
    public const double LoopbackOwnWeight = 240, CiToolsWeight = 15;

    /// <summary>Which shard (0..n-1) runs each suite: heaviest first, each to the shard with the least weight so far (ties: the lower shard).
    /// Shard 0 starts with LoopbackTest's own checks (and in CI the tool checks) as its load, so it takes suites too once the others are as
    /// loaded: before 2026-12-18 it took none, and a local `--par 4` run waited 300 s on three shards while shard 0 sat idle after 84 s.
    /// Every shard computes the same answer from the same suite list and the same CI flag, so the shards cover the suites exactly once.</summary>
    public static Dictionary<string, int> AssignShards(List<Type> all, int n, bool ci) {
        return AssignShards(all.Select(t => t.Name).ToList(), n, ci);
    }

    public static Dictionary<string, int> AssignShards(List<string> names, int n, bool ci) {
        var load = new double[n]; var result = new Dictionary<string, int>(StringComparer.Ordinal);
        load[0] = LoopbackOwnWeight + (ci ? CiToolsWeight : 0);
        foreach (string t in names.OrderByDescending(ShardWeight).ThenBy(t => t, StringComparer.Ordinal)) {
            int best = 0;
            for (int i = 1; i < n; i++) if (load[i] < load[best]) best = i;
            load[best] += ShardWeight(t); result[t] = best;
        }
        return result;
    }

    /// <summary>A suite's weight for AssignShards: its entry in ShardWeights, else 3.</summary>
    public static double ShardWeight(string suite) { double v; return ShardWeights.TryGetValue(suite, out v) ? v : 3; }

    /// <summary>CI's shards (GitHub sets CI=true on every job) also run the tool checks on shard 0.</summary>
    public static bool InCi { get { return string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase); } }

    /// <summary>The suites in the order they run (LoopbackTest itself is not one: its Main runs them).</summary>
    public static List<Type> Discover() {
        var found = typeof(Suites).Assembly.GetTypes().Where(t => t.Name.EndsWith("Test", StringComparison.Ordinal) && t.DeclaringType == null && t != typeof(LoopbackTest) && RunOf(t) != null).ToList();
        Func<Type, int> rank = t => { int i = Array.IndexOf(First, t.Name); return i < 0 ? First.Length : i; };
        return found.OrderBy(rank).ThenBy(t => t.Name, StringComparer.Ordinal).ToList();
    }

    public static int RunAll() {
        CheckCount.Install();
        int bad = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var all = Discover();
        int idx = -1;
        var took = new Dictionary<string, double>(StringComparer.Ordinal);
        var shardOf = ShardCount > 1 ? AssignShards(all, ShardCount, InCi) : new Dictionary<string, int>();
        foreach (Type t in all) {
            idx++;
            if (Only != null && !Only.Contains(t.Name)) continue;
            if (ShardIndex >= 0 && ShardCount > 1 && shardOf[t.Name] != ShardIndex) continue;
            if (!seen.Add(t.Name)) { Console.WriteLine("FAIL [suites] " + t.Name + " was found twice"); bad++; continue; }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            SwitchesToDefaults();
            long checksBefore = CheckCount.Checks;
            try { bad += (int)RunOf(t).Invoke(null, null); }
            catch (TargetInvocationException ex) { Console.WriteLine("FAIL [suites] " + t.Name + " threw: " + ex.InnerException); bad++; }
            took[t.Name] = clock.Elapsed.TotalSeconds;
            bad += SwitchesLeftChanged(t.Name);
            long ran = CheckCount.Checks - checksBefore;
            if (ran == 0) { Console.WriteLine("FAIL [suites] " + t.Name + " ran no checks: it tests nothing as it stands"); bad++; }
        }
        Console.WriteLine("info [suites] " + CheckCount.Checks + " check lines (" + CheckCount.Fails + " FAIL) in all");
        // audit 2026-12-08 T1: where the wall time goes, so the slow suites can be found (one line, slowest first)
        if (took.Count > 0)
            Console.WriteLine("info [suites] slowest: " + string.Join(", ", took.OrderByDescending(kv => kv.Value).Take(12).Select(kv => kv.Key + " " + kv.Value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "s").ToArray())
                + "; all " + took.Values.Sum().ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "s");
        if (Only == null && ShardIndex >= 0 && ShardCount > 1) {
            Console.WriteLine("info [suites] shard " + ShardIndex + "/" + ShardCount + ": " + seen.Count + " of " + all.Count + " suites ran (COOP_TEST_SHARD)");
        } else if (Only == null) {
            foreach (string f in First) if (!seen.Contains(f)) { Console.WriteLine("FAIL [suites] Suites.First names '" + f + "', which is no suite"); bad++; }
            Console.WriteLine("info [suites] " + seen.Count + " suites ran after LoopbackTest's own checks");
        } else {
            foreach (string n in Only)
                if (!string.Equals(n, "LoopbackTest", StringComparison.OrdinalIgnoreCase) && !all.Any(t => string.Equals(t.Name, n, StringComparison.OrdinalIgnoreCase))) { Console.WriteLine("FAIL [suites] COOP_TEST_ONLY names '" + n + "', which is no suite"); bad++; }
            Console.WriteLine("info [suites] " + seen.Count + " of " + all.Count + " suites ran (COOP_TEST_ONLY); run the whole suite before a commit");
        }
        return bad;
    }
}

/// <summary>
/// Audit 2026-12-08: counts the check lines every suite prints ("ok ..." and "FAIL ..."), so the runner can tell a
/// suite that ran no checks from one that passed. Each suite has its own Check helper and failed counter; they all
/// write a line starting with "ok" or "FAIL", which is what is counted here. Installed once over Console.Out.
/// </summary>
sealed class CheckCount : System.IO.TextWriter {
    static long _checks, _fails;
    public static long Checks { get { return System.Threading.Interlocked.Read(ref _checks); } }
    public static long Fails { get { return System.Threading.Interlocked.Read(ref _fails); } }
    static CheckCount _installed;
    readonly System.IO.TextWriter _inner;
    bool _lineStart = true;
    readonly System.Text.StringBuilder _head = new System.Text.StringBuilder();
    CheckCount(System.IO.TextWriter inner) { _inner = inner; }
    public static void Install() { lock (typeof(CheckCount)) { if (_installed != null) return; _installed = new CheckCount(Console.Out); Console.SetOut(System.IO.TextWriter.Synchronized(_installed)); } }
    public override System.Text.Encoding Encoding { get { return _inner.Encoding; } }
    public override void Flush() { _inner.Flush(); }
    public override void Write(char c) {
        _inner.Write(c);
        if (c == '\n') { _lineStart = true; _head.Length = 0; return; }
        if (!_lineStart) return;
        _head.Append(c);
        string h = _head.ToString();
        if (h == "ok " || h == "ok\t") { System.Threading.Interlocked.Increment(ref _checks); _lineStart = false; }
        else if (h == "FAIL") { System.Threading.Interlocked.Increment(ref _checks); System.Threading.Interlocked.Increment(ref _fails); _lineStart = false; }
        else if (h.Length >= 4) _lineStart = false;
    }
    public override void Write(string value) { if (value == null) return; foreach (char c in value) Write(c); }
    public override void WriteLine(string value) { Write(value); Write('\n'); }
    public override void WriteLine() { Write('\n'); }
}

/// <summary>A transport that can go silent in both directions, like a network that drops without closing anything.</summary>
class MuteNet : ITransport {
    public readonly ITransport Inner; public bool Muted;
    public MuteNet(ITransport inner) { Inner = inner; }
    public int ConnectionCount { get { return Inner.ConnectionCount; } }
    public void Poll() { Inner.Poll(); }
    public bool TryDequeue(out NetEvent e) { while (Inner.TryDequeue(out e)) { if (Muted && e.Kind == NetEventKind.Data) continue; return true; } return false; }
    public void Send(int conn, byte[] data) { if (!Muted) Inner.Send(conn, data); }
    public void Disconnect(int conn) { Inner.Disconnect(conn); }
    public void Dispose() { Inner.Dispose(); }
}

/// <summary>Issue #24: after losing the host without a goodbye, the client saves its in-step state once. Ports 12910-12920.</summary>
static class RescueTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) failed++; }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }

    class Pair { public RecoverFakeGame HG, CG; public Session Host, C; public MuteNet HostNet; }
    static Pair Joined(int port, string tag, bool wrap = true, Func<double> clientClock = null)
    {
        var r = new Pair { HG = new RecoverFakeGame("rs-host" + port), CG = new RecoverFakeGame("rs-c" + port) };
        r.Host = new Session(r.HG); r.C = new Session(r.CG);
        if (clientClock != null) r.C.TransferClock = clientClock;
        r.Host.ReadySaveMinutes = 0; r.Host.AutoSendSaves = false; r.C.AutoCatchUp = false; r.C.AutoLoadSaves = false;
        if (wrap) r.Host.WrapTransport = t => r.HostNet = new MuteNet(t);   // (a wrapped transport is not flushed for the goodbye)
        r.Host.StartHost(port, "Hosty"); r.C.Join("127.0.0.1", port, "Cleo");
        Until(() => r.C.Welcomed, 20, r.Host, r.C);
        Until(() => r.C.SyncLight.Text.EndsWith("in step"), 30, r.Host, r.C);
        Check(r.C.Welcomed && r.C.SyncLight.Text.EndsWith("in step") && r.C.HostLostAt < 0 && !r.C.HostLostInStep && !r.C.RescueBusy, tag + "joined and in step; nothing lost yet (" + r.C.SyncLight.Text + ")");
        return r;
    }
    /// <summary>The host's game dies: its connection closes with no goodbye.</summary>
    static void Crash(Pair r) { r.HostNet.Muted = true; r.Host.Stop(); Until(() => r.C.Mode == SessionMode.Offline, 10, r.C); }

    public static int Run() { return NoHold.Around(RunWithoutHold); }   // switch "rejoinhold" off: these look at the path after a hold (tests/RejoinholdTest.cs)
    static int RunWithoutHold() {
        bool was = FeatureSwitches.On(FeatureSwitches.Rescue);
        FeatureSwitches.Set(FeatureSwitches.Rescue, true);
        FeatureInfo info = FeatureSwitches.Find("rescue");
        Check(info != null && info.Side == "client" && info.On && !info.OptIn, "the switch 'rescue' exists, acts on the client and is on by default");

        // 1. in step, the host crashes at a quiet moment: one save, at once, and only one
        {
            var r = Joined(12910, "1: ");
            Crash(r);
            Check(r.C.Mode == SessionMode.Offline && r.C.HostLostAt >= 0 && r.C.HostLostInStep, "1: the host's connection closes without a goodbye: the client notes the loss and that it was in step (" + r.C.LeaveNotice + ")");
            Fast(1, r.C);
            Check(r.CG.SavesStarted == 1 && r.C.RescueSavesMade == 1 && r.C.RescueSaveFile == "Auto_1.zks" && !r.C.RescueBusy, "1: at the first quiet moment it makes one co-op save (" + r.CG.SavesStarted + " saves, file " + r.C.RescueSaveFile + ")");
            Check(r.CG.Logs.Count(l => l.StartsWith("Co-op: the host's game was lost; this copy saved its in-step state as Auto_1.zks (made ")) == 1, "1: and logs where it is and how long after the loss");
            Check(r.C.RescueNotice.Contains("saved its in-step state as Auto_1.zks") && r.C.RescueNotice.Contains("host from this save"), "1: the window line says what to do with it (" + r.C.RescueNotice + ")");
            Fast(150, r.C);
            Check(r.CG.SavesStarted == 1 && r.C.RescueSavesMade == 1, "1: no second save, however long it plays on alone");
            Check(r.HG.SavesStarted == 0 && r.Host.RescueSavesMade == 0 && r.Host.HostLostAt < 0, "1: the host never makes one");
        }

        // 2. the loss comes in a fight: the save waits for the first quiet moment; a slow save is reported when it is written
        {
            var r = Joined(12911, "2: ");
            r.CG.Quiet = false;
            Crash(r);
            Fast(20, r.C);
            Check(r.C.HostLostInStep && r.C.RescueBusy && r.CG.SavesStarted == 0, "2: lost in a fight: nothing is saved while it lasts");
            r.CG.StoryBusy = true; r.CG.Quiet = true; Fast(3, r.C);
            Check(r.CG.SavesStarted == 0, "2: nor in a conversation");
            r.CG.StoryBusy = false; r.C.Update(0.25f); r.CG.SaveInProgress = true; Fast(3, r.C);
            Check(r.CG.SavesStarted == 1 && r.C.RescueSavesMade == 0 && r.C.RescueBusy && r.C.RescueNotice == "", "2: at the first quiet moment the save starts; nothing is claimed while it is being written");
            r.CG.SaveInProgress = false; Fast(1, r.C);
            string line = r.CG.Logs.LastOrDefault(l => l.Contains("saved its in-step state")) ?? "";
            Check(r.C.RescueSavesMade == 1 && line.Contains("(made 23 s after the loss)") , "2: once written it is reported, with the delay (" + line + ")");
        }

        // 3. no quiet moment for two minutes: given up, with a line
        {
            var r = Joined(12912, "3: ");
            r.CG.Quiet = false;
            Crash(r);
            Fast(125, r.C);
            r.CG.Quiet = true; Fast(5, r.C);
            Check(r.CG.SavesStarted == 0 && !r.C.RescueBusy && r.CG.Logs.Count(l => l.StartsWith("Co-op: no quiet moment within 120 s of losing the host")) == 1, "3: no quiet moment within 120 s: no save (the copy has moved on by itself), said once");
        }

        // 4. out of step in two checks in a row: no save
        {
            var r = Joined(12913, "4: ");
            r.CG.Digest["gold"] = "5";
            Until(() => r.C.SyncLight.Level == 3, 60, r.Host, r.C);
            Check(r.C.SyncLight.Level == 3, "4: a value differs in two checks in a row (" + r.C.SyncLight.Text + ")");
            Crash(r);
            Fast(5, r.C);
            Check(r.C.HostLostAt >= 0 && !r.C.HostLostInStep && r.CG.SavesStarted == 0 && !r.C.RescueBusy && r.CG.Logs.Any(l => l.Contains("not known to be in step; no rescue save")), "4: lost while out of step: noted, not saved, and the log says why");
        }

        // 5. a difference seen in one check only still counts as in step (values come and go)
        {
            var r = Joined(12914, "5: ");
            r.CG.Digest["gold"] = "5";
            Until(() => r.C.SyncLight.Level == 2 && r.C.SyncLight.Text.Contains("difference"), 60, r.Host, r.C);
            bool once = r.C.SyncLight.Level == 2;
            Crash(r); Fast(1, r.C);
            Check(once && r.C.HostLostInStep && r.CG.SavesStarted == 1, "5: a value that differed in the newest check only: still in step, saved (" + once + ")");
        }

        // 6. a goodbye is not a crash
        {
            var r = Joined(12915, "6: ", false);
            r.Host.Stop(); Until(() => r.C.Mode == SessionMode.Offline, 10, r.C); Fast(5, r.C);
            Check(r.C.Mode == SessionMode.Offline && r.C.HostLostAt < 0 && !r.C.HostLostInStep && r.CG.SavesStarted == 0 && r.C.RescueNotice == "", "6: the host says goodbye: nothing is noted and nothing saved (" + r.C.LeaveNotice + ")");
        }

        // 7. switched off: the loss is noted, no save
        {
            var r = Joined(12916, "7: ");
            FeatureSwitches.Set(FeatureSwitches.Rescue, false);
            Crash(r); Fast(5, r.C);
            Check(r.C.HostLostInStep && r.CG.SavesStarted == 0 && !r.C.RescueBusy, "7: switch off: in step is still noted, no save is made");
            FeatureSwitches.Set(FeatureSwitches.Rescue, true);
        }

        // 8. the state check is too old to trust (the host went silent for long): no save
        {
            var r = Joined(12917, "8: ");
            r.C.RescueCheckMaxAgeSeconds = 5;
            r.HostNet.Muted = true;
            Until(() => r.C.HostLostAt >= 0, 60, r.Host, r.C); Fast(3, r.C);
            Check(r.C.HostLostAt >= 0 && !r.C.HostLostInStep && r.CG.SavesStarted == 0, "8: lost after a long silence, the last check older than allowed: not counted as in step, no save");
            r.Host.Stop(); r.C.Stop();
        }

        // 9. #391: the client's computer sleeps for ten minutes while the host plays on. The host drops it after 45 s; on
        // waking, one capped frame of 1 s finds the connection closed. The host is fine: no rescue save, a line that says
        // this computer was away, and it reconnects.
        {
            double jump = 0; var sw = System.Diagnostics.Stopwatch.StartNew();
            var r = Joined(12918, "9: ", false, () => sw.Elapsed.TotalSeconds + jump);
            Fast(600, r.Host);
            jump = 600;
            r.C.Update(1f); Fast(1, r.C);
            Check(r.C.HostLostAt >= 0 && r.C.HostLostAfterSleep && !r.C.HostLostInStep && r.CG.SavesStarted == 0 && r.C.RescueSavesMade == 0 && r.C.RescueNotice == "",
                "9: lost on waking from a 10-minute sleep: put down to the sleep, not in step, no rescue save (" + r.CG.SavesStarted + " saves)");
            Check(r.C.LeaveNotice.StartsWith("This computer was asleep or stalled for 10 min") && r.C.LeaveNotice.Contains("reconnecting") && !r.C.LeaveNotice.Contains("host's game was lost"),
                "9: the window line says this computer was away and that it reconnects (" + r.C.LeaveNotice + ")");
            Check(r.CG.Logs.Any(l => l.StartsWith("Co-op: this copy was away for 10 min")) && r.CG.Logs.Any(l => l.Contains("this copy's state is stale, so no rescue save is made")), "9: the log says it was away and why no rescue save is made");
            Until(() => r.C.Welcomed, 40, r.Host, r.C);
            Check(r.C.Welcomed && r.C.Mode == SessionMode.Client && r.CG.SavesStarted == 0, "9: and it reconnects to the host that was fine all along");
            r.Host.Stop(); r.C.Stop(); Fast(1, r.C);
        }

        // 11. #391: the same sleep with the gap test out of reach: the state check is 10 min old in real time, so not in step
        {
            double jump = 0; var sw = System.Diagnostics.Stopwatch.StartNew();
            var r = Joined(12920, "11: ", true, () => sw.Elapsed.TotalSeconds + jump);
            r.C.SleptGapSeconds = 1e9;
            r.HostNet.Muted = true;   // no state check waits in the connection for the client to read on waking
            Fast(600, r.Host);
            jump = 600;
            r.C.Update(1f); Fast(1, r.C);
            Check(r.C.HostLostAt >= 0 && !r.C.HostLostAfterSleep && !r.C.HostLostInStep && r.CG.SavesStarted == 0, "11: the last check's age counts in real time too: not in step, no rescue save");
            r.Host.Stop(); r.C.Stop(); Fast(1, r.C);
        }

        // 10. #391: a crash after normal frames on the same injected clock still makes the save (the clock alone changes nothing)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var r = Joined(12919, "10: ", true, () => sw.Elapsed.TotalSeconds);
            Crash(r); Fast(1, r.C);
            Check(!r.C.HostLostAfterSleep && r.C.HostLostInStep && r.CG.SavesStarted == 1 && r.C.SleptForSeconds == 0, "10: no gap in the frames: a crash is a crash, one rescue save");
        }
        FeatureSwitches.Set(FeatureSwitches.Rescue, was);
        Console.WriteLine(failed == 0 ? "RESCUE ALL PASSED" : "RESCUE " + failed + " FAILED");
        return failed;
    }
}

/// <summary>Leaving, losing the connection and rejoining (thread "leave"). Ports 11961-11969.</summary>
static class LeaveTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) failed++; }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.5) { foreach (var x in s) x.Update(0.5f); TW.Nap(6); } }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.5) { foreach (var x in s) x.Update(0.5f); TW.Nap(6); } }
    static CommandMsg Move(string unit) { return new CommandMsg { UnitId = unit, Kind = CommandKind.Move, HasPoint = true, X = 1 }; }

    public static int Run() { return NoHold.Around(RunWithoutHold); }   // switch "rejoinhold" off: these look at the path after a hold (tests/RejoinholdTest.cs)
    static int RunWithoutHold() {
        // messages
        var bye = Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Bye, Text = "quit the game" }));
        Check(bye.Type == MsgType.Bye && (byte)MsgType.Bye == 20 && bye.Text == "quit the game", "goodbye message survives encode/decode as type 20");
        Check(Protocol.Decode(new byte[] { 20 }).Type == MsgType.Bye, "a goodbye with no reason decodes");
        var hello = Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = "Ann", Area = "Oleg", PlayerKey = "7656119" }));
        Check(hello.PlayerKey == "7656119" && hello.Area == "Oleg", "the player key travels in Hello");
        byte[] oldHello; using (var ms = new MemoryStream()) using (var w = new BinaryWriter(ms)) { w.Write((byte)MsgType.Hello); w.Write(Protocol.Version); w.Write("Ann"); w.Write("2.1.7"); w.Write(0); w.Write("Oleg"); w.Flush(); oldHello = ms.ToArray(); }
        var oh = Protocol.Decode(oldHello);
        Check(oh.Area == "Oleg" && oh.PlayerKey == "", "a Hello without the key (older build) still decodes");

        // 1. the network drops (both directions silent): the client notices, plays on alone, reconnects, gets its character back
        {
            const int port = 11961;
            var hg = new FakeGame("lv-host"); var cg = new FakeGame("lv-c");
            var host = new Session(hg); host.AutoSendSaves = false; host.StartHost(port, "Hosty");
            MuteNet current = null;
            Func<ITransport> connect = () => { var t = new Transport(); t.Connect("127.0.0.1", port); current = new MuteNet(t); return current; };
            var c = new Session(cg); c.PlayerKey = "steam-42";
            c.Join(connect(), "Cleo", "Connecting...", connect, "127.0.0.1:" + port);
            Until(() => c.Welcomed, 10, host, c);
            host.Assign("u-amiri", c.LocalId); Fast(2, host, c);
            int firstId = c.LocalId;
            Check(c.Welcomed && c.OwnerOf("u-amiri") == firstId && !c.OnLocalCommand("u-main", Move("u-main")), "joined; Amiri is the client's, the Baron is not");
            Check(!hg.GameMessages.Any(m => m.Contains(Session.AliveTopic)) && !cg.GameMessages.Any(m => m.Contains(Session.AliveTopic)), "keep-alives never reach the game layer");

            current.Muted = true;
            Fast(9, host, c);
            Check(c.Welcomed && c.LeaveNotice.StartsWith("No word from the host"), "after a few quiet seconds the window says so, and nothing else changes yet (" + c.LeaveNotice + ")");
            Fast(22.5, host, c);
            // The reconnect attempt may already have connected (not yet welcomed) by now, more so on a busy machine: accept both.
            Check((c.Mode == SessionMode.Offline || !c.Welcomed) && c.Rejoining && c.LeaveNotice.StartsWith("Lost connection to the host — trying to reconnect"), "about 30 s of silence: the client counts the host as gone and says it is reconnecting (" + c.Mode + ", " + c.LeaveNotice + ")");
            Check(!c.HostDecidesOutcomes && c.OnLocalCommand("u-main", Move("u-main")) && c.OnLocalCommand("u-amiri", Move("u-amiri")), "meanwhile no host corrections, and every character obeys this player again");
            Check(host.Players.Count == 1 && host.OwnerOf("u-amiri") == Session.HostId && host.LeaveNotice.Contains("Cleo left the session") && host.LeaveNotice.Contains("Amiri"), "the host takes Amiri back and says so (" + host.LeaveNotice + ")");
            Until(() => c.Welcomed, 20, host, c); Fast(1.5, host, c);
            Check(c.Welcomed && !c.Rejoining && c.RejoinAttempts >= 1 && c.LeaveNotice.StartsWith("Back in the session"), "it reconnects by itself (" + c.RejoinAttempts + " attempt(s); " + c.LeaveNotice + ")");
            Check(host.OwnerOf("u-amiri") == c.LocalId && c.OwnerOf("u-amiri") == c.LocalId && c.WelcomeCount >= 2 && host.LeaveNotice.Contains("Cleo is back"), "the returning player gets Amiri back (" + host.LeaveNotice + ")");
            Check(host.Players.Count(p => p.Name == "Cleo") == 1, "and is listed once, under the same name");
            host.Stop(); c.Stop();
        }

        // 2. the host loads: a long silence is allowed when the host said it is loading
        {
            const int port = 11962;
            var hg = new FakeGame("lv2-host"); var cg = new FakeGame("lv2-c");
            var host = new Session(hg); host.AutoSendSaves = false; host.StartHost(port, "Hosty");
            MuteNet current = null;
            Func<ITransport> connect = () => { var t = new Transport(); t.Connect("127.0.0.1", port); current = new MuteNet(t); return current; };
            var c = new Session(cg);
            c.Join(connect(), "Cleo", "Connecting...", connect, "here");
            Until(() => c.Welcomed, 10, host, c);
            hg.InGame = false; Fast(1, host, c);
            current.Muted = true; Fast(60, host, c);
            Check(c.Welcomed && c.LeaveNotice.Contains("loading"), "a host that said it is loading may be silent for a minute (" + c.LeaveNotice + ")");
            current.Muted = false; hg.InGame = true; Fast(3, host, c);
            Check(c.Welcomed && c.LeaveNotice == "", "when it speaks again the notice goes away");
            host.Stop(); c.Stop();
        }

        // 3. the client's game freezes or its network drops: the host notices by itself; the client rejoins later
        {
            const int port = 11963;
            var hg = new FakeGame("lv3-host"); var cg = new FakeGame("lv3-c");
            var host = new Session(hg); host.AutoSendSaves = false; host.StartHost(port, "Hosty");
            var c = new Session(cg);
            c.Join("127.0.0.1", port, "Dana");
            Until(() => c.Welcomed, 10, host, c);
            host.Assign("u-linzi", c.LocalId); Fast(2, host, c);
            Fast(40, host);
            Check(host.Players.Count == 2, "a client quiet for 40 s is still in (" + host.Players.Count + ")");
            Fast(8, host);
            Check(host.Players.Count == 1 && host.OwnerOf("u-linzi") == Session.HostId && host.LeaveNotice.Contains("no word from them"), "quiet for 45 s: the host drops them and takes Linzi back (" + host.LeaveNotice + ")");
            Until(() => c.Welcomed && c.Status == "Joined" && c.RejoinAttempts > 0, 20, host, c); Fast(1.5, host, c);
            Check(c.Welcomed && c.RejoinAttempts > 0 && host.OwnerOf("u-linzi") == c.LocalId, "the client, told it was dropped, rejoins and gets Linzi back (attempts " + c.RejoinAttempts + ")");
            host.Stop(); c.Stop();
        }

        // 4. a player restarts their game and comes back while the host still holds the old, now silent, connection
        {
            const int port = 11964;
            var hg = new FakeGame("lv4-host");
            var host = new Session(hg); host.AutoSendSaves = false; host.StartHost(port, "Hosty");
            MuteNet first = null;
            var c1 = new Session(new FakeGame("lv4-c1")); c1.PlayerKey = "k1";
            c1.Join(first = new MuteNet(Connect(port)), "Eli", "Connecting...", null, "");
            var twin = new Session(new FakeGame("lv4-twin")); twin.PlayerKey = "k1";
            Until(() => c1.Welcomed, 10, host, c1);
            host.Assign("u-amiri", c1.LocalId); Fast(1, host, c1);
            twin.Join("127.0.0.1", port, "Eli"); Until(() => twin.Welcomed, 10, host, c1, twin);
            Check(host.Players.Count == 3 && host.OwnerOf("u-amiri") == c1.LocalId, "a second live copy with the same name and key does not push the first one out");
            twin.Stop(); Fast(1, host, c1);
            first.Muted = true; Fast(8, host, c1);
            var c2 = new Session(new FakeGame("lv4-c2")); c2.PlayerKey = "k1";
            c2.Join("127.0.0.1", port, "Eli"); Until(() => c2.Welcomed, 10, host, c2); Fast(1, host, c2);
            Check(c2.Welcomed && host.Players.Count == 2 && host.Players.Count(p => p.Name == "Eli") == 1 && host.OwnerOf("u-amiri") == c2.LocalId, "the restarted copy replaces the silent old connection and gets Amiri (players " + string.Join(",", host.Players.Select(p => p.Name).ToArray()) + ")");
            host.Stop(); c1.Stop(); c2.Stop();
        }

        // 5. the host hands a departed player's character elsewhere: the host's choice stands on their return
        {
            const int port = 11965;
            var hg = new FakeGame("lv5-host");
            var host = new Session(hg); host.AutoSendSaves = false; host.StartHost(port, "Hosty");
            var c = new Session(new FakeGame("lv5-c"));
            c.Join("127.0.0.1", port, "Finn"); Until(() => c.Welcomed, 10, host, c);
            host.Assign("u-amiri", c.LocalId); host.Assign("u-linzi", c.LocalId); Fast(1, host, c);
            c.Leave("left"); Fast(1, host);
            Check(host.LeaveNotice.Contains("Finn left the session (said goodbye: left)") && host.LeaveNotice.Contains("Amiri, Linzi") && c.LeaveNotice.StartsWith("You left") && !c.Rejoining, "a goodbye is named on the host; leaving on purpose does not retry (" + host.LeaveNotice + ")");
            host.Assign("u-linzi", Session.HostId);
            c.Rejoin(); Until(() => c.Welcomed, 10, host, c); Fast(1, host, c);
            Check(c.Welcomed && host.OwnerOf("u-amiri") == c.LocalId && host.OwnerOf("u-linzi") == Session.HostId, "Rejoin brings back Amiri but not Linzi, whom the host took on meanwhile");
            host.Stop(); c.Stop();
        }

        // 6. the host closes for good: retries stop after a while; Rejoin works once it is back
        {
            const int port = 11966;
            var host = new Session(new FakeGame("lv6-host")); host.AutoSendSaves = false; host.StartHost(port, "Hosty");
            var c = new Session(new FakeGame("lv6-c")); c.RejoinForSeconds = 30; c.RejoinSlowEverySeconds = 0;   // the fast tries only (slow tries: LifeTest g)
            c.Join("127.0.0.1", port, "Gus"); Until(() => c.Welcomed, 10, host, c);
            host.Net.Dispose(); host = null;   // a crash: the socket closes, nobody says goodbye
            Fast(2, c);
            Check(c.Mode == SessionMode.Offline && c.Rejoining && c.LeaveNotice.Contains("connection closed"), "a host whose connection closes without a goodbye is lost, not left (" + c.LeaveNotice + ")");
            Fast(35, c);
            Check(!c.Rejoining && c.RejoinAttempts >= 2 && c.LeaveNotice.StartsWith("Could not reach the host again") && c.CanRejoin && c.Mode == SessionMode.Offline, "retries stop after the allowed time (" + c.RejoinAttempts + " attempts; " + c.LeaveNotice + ")");
            var back = new Session(new FakeGame("lv6-back")); back.AutoSendSaves = false; back.StartHost(port, "Hosty");
            c.Rejoin(); Until(() => c.Welcomed, 10, back, c);
            Check(c.Welcomed, "Rejoin reaches a host that is back on the same address");
            c.StopRejoining();
            back.Stop(); Fast(1, c);
            Check(c.Mode == SessionMode.Offline && c.Status.Contains("host left"), "a host that stops sends a goodbye (" + c.Status + ")");
            c.Rejoin(); Fast(1, c); c.StopRejoining();
            Check(!c.Rejoining && c.Mode == SessionMode.Offline && c.LeaveNotice.StartsWith("Stopped trying"), "Stop trying ends the attempts (" + c.LeaveNotice + ")");
            // Stop() while reconnecting (the mod switched off in the mod manager calls it): the attempts end too and do
            // not come back once the copy runs again.
            c.Rejoin(); Fast(1, c);
            bool wasTrying = c.Rejoining;
            c.Stop();
            int tries = c.RejoinAttempts;
            Fast(10, c);
            Check(wasTrying && !c.Rejoining && c.Mode == SessionMode.Offline && c.RejoinAttempts == tries, "Stop() while reconnecting ends the attempts (rejoining " + wasTrying + " -> " + c.Rejoining + ", attempts " + tries + " -> " + c.RejoinAttempts + ", " + c.Mode + ")");
        }

        // 7. which co-op saves may go from a real saves folder
        {
            string dir = TestTemp.New("saves");
            Directory.CreateDirectory(dir);
            Func<string, string> at = f => Path.Combine(dir, f);
            var t0 = new DateTime(2026, 11, 28, 12, 0, 0);
            var saves = new List<CoopSaveRules.Entry>();
            for (int i = 1; i <= 8; i++) saves.Add(new CoopSaveRules.Entry { Path = at("Manual_" + i + "_Coop_sync_" + i + ".zks"), Name = "Coop sync " + i, Manual = true, Time = t0.AddMinutes(i) });
            saves.Add(new CoopSaveRules.Entry { Path = at("Manual_20_Coop_sync.zks"), Name = "Coop sync", Manual = true, Time = t0.AddMinutes(-5) });
            var justMade = new CoopSaveRules.Entry { Path = at("Manual_9_Coop_sync_9.zks"), Name = "Coop sync 9", Manual = true, Time = t0.AddMinutes(9) };
            saves.Add(justMade);
            // look-alikes that must never be touched
            saves.Add(new CoopSaveRules.Entry { Path = at("Manual_30_Coop_sync_backup.zks"), Name = "Coop sync backup", Manual = true, Time = t0.AddMinutes(-9) });
            saves.Add(new CoopSaveRules.Entry { Path = at("Manual_31_My_Coop_sync.zks"), Name = "My Coop sync", Manual = true, Time = t0.AddMinutes(-9) });
            saves.Add(new CoopSaveRules.Entry { Path = at("Auto_3.zks"), Name = "Coop sync", Manual = false, Time = t0.AddMinutes(-9) });
            saves.Add(new CoopSaveRules.Entry { Path = at("Quick_2.zks"), Name = "Coop sync 4", Manual = false, Time = t0.AddMinutes(-9) });
            saves.Add(new CoopSaveRules.Entry { Path = at(Session.ReceivedSaveFile), Name = "Coop sync", Manual = true, Time = t0.AddMinutes(-9) });
            saves.Add(new CoopSaveRules.Entry { Path = at("Manual_40_Coop_sync_40.zks"), Name = "Coop sync 40", Manual = true, Time = t0.AddMinutes(-9) });   // not noted as made by the mod
            saves.Add(new CoopSaveRules.Entry { Path = Path.Combine(dir, "sub", "Manual_41_Coop_sync_41.zks"), Name = "Coop sync 41", Manual = true, Time = t0.AddMinutes(-9) });
            var made = saves.Where(e => !e.Path.Contains("_40") ).Select(e => e.Path).ToList();
            string loaded = at("Manual_2_Coop_sync_2.zks");
            var gone = CoopSaveRules.ToRemove(saves, 5, dir, made, justMade.Path, loaded).Select(e => Path.GetFileName(e.Path)).OrderBy(x => x, StringComparer.Ordinal).ToList();
            Check(string.Join(",", gone.ToArray()) == "Manual_1_Coop_sync_1.zks,Manual_20_Coop_sync.zks,Manual_3_Coop_sync_3.zks,Manual_4_Coop_sync_4.zks", "keeps the newest 5 including the new one, spares the loaded save and every look-alike (" + string.Join(",", gone.ToArray()) + ")");
            Check(CoopSaveRules.ToRemove(saves, 5, dir, made, justMade.Path, null).Count == 0, "nothing goes while the loaded save is unknown");
            Check(CoopSaveRules.ToRemove(saves, 5, dir, made, null, loaded).Count == 0, "nothing goes without a new co-op save");
            Check(CoopSaveRules.ToRemove(saves, 5, dir, made.Where(x => x != justMade.Path).ToList(), justMade.Path, loaded).Count == 0, "nothing goes if the new save was not noted as the mod's own");
            Check(CoopSaveRules.ToRemove(saves, 5, Path.Combine(dir, "other"), made, justMade.Path, loaded).Count == 0, "nothing goes from another folder");
            Check(CoopSaveRules.ToRemove(saves, 0, dir, made, justMade.Path, loaded).Count == 8, "keep is at least one: the new save");
            string ledger = Path.Combine(dir, "made.txt");
            File.WriteAllText(at("Manual_5_Coop_sync_5.zks"), "x");
            CoopSaveRules.NoteMade(ledger, at("Manual_5_Coop_sync_5.zks")); CoopSaveRules.NoteMade(ledger, at("Manual_6_Coop_sync_6.zks")); CoopSaveRules.NoteMade(ledger, at("Manual_5_Coop_sync_5.zks"));
            var listed = CoopSaveRules.ReadMade(ledger);
            Check(listed.Count == 1 && listed[0].EndsWith("Manual_5_Coop_sync_5.zks"), "the list of the mod's own saves keeps one line per file and forgets files that are gone (" + listed.Count + ")");

            // the log bundle's zip
            string zip = Path.Combine(dir, "logs.zip");
            byte[] helloBytes = System.Text.Encoding.ASCII.GetBytes("hello");
            StoredZip.Write(zip, new List<KeyValuePair<string, byte[]>> { new KeyValuePair<string, byte[]>("a/Player.log", helloBytes), new KeyValuePair<string, byte[]>("empty.txt", new byte[0]) });
            byte[] z = File.ReadAllBytes(zip);
            Check(StoredZip.Crc32(helloBytes) == 0x3610A686u && BitConverter.ToUInt32(z, 0) == 0x04034b50u && BitConverter.ToUInt32(z, 14) == 0x3610A686u && BitConverter.ToUInt32(z, z.Length - 22) == 0x06054b50u && BitConverter.ToUInt16(z, z.Length - 12) == 2, "the log zip has the right headers, checksums and entry count");
            try { Directory.Delete(dir, true); } catch { }
        }

        // 8. waiting for the new co-op save's file before tidying (thread "dlcsave"); no ports
        {
            var wait = new CoopSaveWait();
            int looks = 0; bool there = false;
            Func<bool> look = () => { looks++; return there; };
            Check(wait.Poll(0, false, look) == CoopSaveWait.Step.Idle && looks == 0, "an idle wait does nothing");
            wait.Begin(10);
            var steps = new List<CoopSaveWait.Step>();
            for (double t = 10; t < 20; t += 0.1) steps.Add(wait.Poll(t, true, look));   // the game still writes
            Check(steps.All(x => x == CoopSaveWait.Step.Wait) && looks == 0, "while the game writes, the file is not looked for");
            CoopSaveWait.Step last = CoopSaveWait.Step.Wait; double readyAt = -1;
            for (double t = 20; t < 40 && last == CoopSaveWait.Step.Wait; t += 0.1) { if (t >= 23.5) there = true; last = wait.Poll(t, false, look); if (last == CoopSaveWait.Step.Ready) readyAt = t; }
            Check(last == CoopSaveWait.Step.Ready && readyAt >= 23.5 && readyAt < 24.6 && looks == 5 && !wait.Active, "the file that appears 3.5 s after writing ends is found on a later look, once a second (" + looks + " looks, at " + readyAt.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s)");
            Check(wait.Poll(50, false, look) == CoopSaveWait.Step.Idle && looks == 5, "after it was found, nothing more is looked for");

            there = false; looks = 0; wait.Begin(100); last = CoopSaveWait.Step.Wait; double gaveUpAt = -1;
            for (double t = 100; t < 200 && last == CoopSaveWait.Step.Wait; t += 0.25) { last = wait.Poll(t, false, look); if (last == CoopSaveWait.Step.GiveUp) gaveUpAt = t; }
            Check(last == CoopSaveWait.Step.GiveUp && gaveUpAt >= 130 && gaveUpAt < 131.5 && looks >= 30 && looks <= 32 && wait.Reason.Contains("not on disk 30 s"), "a file that never appears: given up after 30 s, about one look a second (" + looks + " looks; " + wait.Reason + ")");

            looks = 0; wait.Begin(300); last = CoopSaveWait.Step.Wait;
            for (double t = 300; t < 500 && last == CoopSaveWait.Step.Wait; t += 1) last = wait.Poll(t, true, look);
            Check(last == CoopSaveWait.Step.GiveUp && looks == 0 && wait.Reason.Contains("still writing"), "a save the game never finishes writing: given up after 120 s (" + wait.Reason + ")");

            int calls = 0; wait.Begin(600);
            Check(wait.Poll(600, false, () => { calls++; throw new InvalidOperationException("boom"); }) == CoopSaveWait.Step.Wait && calls == 1, "a look that throws counts as not there yet");
            wait.Begin(700); there = true; looks = 0;
            Check(wait.Poll(700, false, look) == CoopSaveWait.Step.Ready && looks == 1, "Begin starts afresh: a file already there is found on the first look");
        }

        Bundle();   // #393

        Console.WriteLine(failed == 0 ? "LEAVE ALL PASSED" : "LEAVE " + failed + " FAILED");
        return failed;
    }

    static ITransport Connect(int port) { var t = new Transport(); t.Connect("127.0.0.1", port); return t; }

    /// <summary>The entries of a stored zip, read the plain way (local headers, then the central directory's count); null when anything is off.</summary>
    static List<KeyValuePair<string, byte[]>> ReadZip(string path, out string problem)
    {
        problem = null;
        var list = new List<KeyValuePair<string, byte[]>>();
        byte[] z = File.ReadAllBytes(path);
        int at = 0;
        while (at + 30 <= z.Length && BitConverter.ToUInt32(z, at) == 0x04034b50u)
        {
            uint crc = BitConverter.ToUInt32(z, at + 14), size = BitConverter.ToUInt32(z, at + 18), size2 = BitConverter.ToUInt32(z, at + 22);
            int nameLen = BitConverter.ToUInt16(z, at + 26), extra = BitConverter.ToUInt16(z, at + 28);
            string name = System.Text.Encoding.UTF8.GetString(z, at + 30, nameLen);
            var data = new byte[size];
            Array.Copy(z, at + 30 + nameLen + extra, data, 0, size);
            if (size != size2 || StoredZip.Crc32(data) != crc) { problem = name + ": size or checksum wrong"; return null; }
            list.Add(new KeyValuePair<string, byte[]>(name, data));
            at += 30 + nameLen + extra + (int)size;
        }
        if (at + 4 > z.Length || BitConverter.ToUInt32(z, at) != 0x02014b50u) { problem = "no central directory after the entries"; return null; }
        if (BitConverter.ToUInt32(z, z.Length - 22) != 0x06054b50u || BitConverter.ToUInt16(z, z.Length - 12) != list.Count || BitConverter.ToUInt32(z, z.Length - 6) != at) { problem = "end record wrong"; return null; }
        for (int i = 0, c = at; i < list.Count; i++)
        {
            int nameLen = BitConverter.ToUInt16(z, c + 28);
            if (BitConverter.ToUInt32(z, c) != 0x02014b50u || System.Text.Encoding.UTF8.GetString(z, c + 46, nameLen) != list[i].Key || BitConverter.ToUInt32(z, c + 16) != StoredZip.Crc32(list[i].Value)) { problem = "central record " + i + " wrong"; return null; }
            c += 46 + nameLen;
        }
        return list;
    }

    static string Text(byte[] b) { return System.Text.Encoding.UTF8.GetString(b); }

    /// <summary>Lines "line 000123 <name> ..." up to `bytes` long, the name on every 50th line.</summary>
    static void TextFile(string path, int bytes, string name)
    {
        using (var w = new StreamWriter(path, false, new System.Text.UTF8Encoding(false)))
        {
            long n = 0;
            for (int i = 0; n < bytes; i++)
            {
                string line = "line " + i.ToString("000000") + (i % 50 == 7 ? " joined: " + name : " nothing to see here") + " " + new string('x', 40);
                w.Write(line + "\n"); n += line.Length + 1;
            }
        }
    }

    /// <summary>#393: "Save my logs" streams each file into the zip, with limits per file and in all; names cleaned (#79, #277); never throws.</summary>
    static void Bundle()
    {
        const string Secret = "Zanthor Quillbeak";
        string dir = TestTemp.New("bundle");
        string logs = Path.Combine(dir, "logs");
        Directory.CreateDirectory(logs);
        LogScrub.Reset(); LogScrub.Enabled = true;
        try
        {
            LogScrub.Learn(Secret);
            string alias = LogScrub.Clean(Secret);

            // the streamed writer gives the same zip as the old one, and the running checksum is the whole one's
            byte[] hello = System.Text.Encoding.ASCII.GetBytes("hello");
            uint run = StoredZip.Crc32(0, hello, 0, 2); run = StoredZip.Crc32(run, hello, 2, 3);
            Check(run == StoredZip.Crc32(hello) && run == 0x3610A686u, "the checksum carried over pieces equals the whole file's");
            string z1 = Path.Combine(dir, "one.zip");
            using (var w = new StoredZipWriter(z1)) { Stream e = w.Begin("a/Player.log"); e.Write(hello, 0, 2); e.Write(hello, 2, 3); w.Begin("empty.txt"); w.Finish(); }
            string z2 = Path.Combine(dir, "two.zip");
            StoredZip.Write(z2, new List<KeyValuePair<string, byte[]>> { new KeyValuePair<string, byte[]>("a/Player.log", hello), new KeyValuePair<string, byte[]>("empty.txt", new byte[0]) });
            byte[] b1 = File.ReadAllBytes(z1), b2 = File.ReadAllBytes(z2);
            Check(b1.Length == b2.Length && b1.Skip(14).Take(16).SequenceEqual(b2.Skip(14).Take(16)), "the streamed zip has the same layout and header sizes as the one written from memory (" + b1.Length + " and " + b2.Length + " bytes)");
            string why; var got = ReadZip(z1, out why);
            Check(got != null && got.Count == 2 && Text(got[0].Value) == "hello" && got[1].Value.Length == 0 && !File.Exists(z1 + ".part"), "the streamed zip reads back with its checksums and sizes (" + why + ")");
            string z3 = Path.Combine(dir, "dropped.zip");
            using (var w = new StoredZipWriter(z3)) { w.Begin("x.txt").Write(hello, 0, 5); }
            Check(!File.Exists(z3) && !File.Exists(z3 + ".part"), "a zip not finished leaves neither the zip nor its part");

            // the limits: 1 MB a file, 2.5 MB in all
            const long MB = 1024 * 1024;
            string a = Path.Combine(dir, "a.log"); TextFile(a, 600 * 1024, Secret);
            string big = Path.Combine(dir, "big.log"); TextFile(big, 5 * 1024 * 1024, Secret);
            string rec = Path.Combine(dir, "rec.bbx"); File.WriteAllBytes(rec, new byte[2 * MB]);
            string small = Path.Combine(dir, "small.bbx"); byte[] raw = System.Text.Encoding.UTF8.GetBytes("BBX " + Secret); File.WriteAllBytes(small, raw);
            string c = Path.Combine(dir, "c.txt"); TextFile(c, 2 * 1024 * 1024, Secret);
            string d = Path.Combine(dir, "d.txt"); TextFile(d, 1024 * 1024, Secret);
            var sources = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("mod/a.log", a), new KeyValuePair<string, string>("game/big.log", big),
                new KeyValuePair<string, string>("recordings/rec.bbx", rec), new KeyValuePair<string, string>("recordings/small.bbx", small),
                new KeyValuePair<string, string>("diffs/c.txt", c), new KeyValuePair<string, string>("diffs/d.txt", d),
                new KeyValuePair<string, string>("mod/gone.log", Path.Combine(dir, "gone.log")),
            };
            string target = Path.Combine(logs, "coop-logs-1.zip");
            string result = LogBundle.Write(logs, target, "1", sources, "About " + Secret, LogScrub.Clean, MB, 5 * MB / 2);
            got = ReadZip(target, out why);
            Check(result.StartsWith(target) && got != null, "the bundle is a readable zip (" + result + "; " + why + ")");
            if (got != null)
            {
                var byName = got.ToDictionary(x => x.Key, x => x.Value);
                Check(string.Join(",", got.Select(x => x.Key).ToArray()) == "mod/a.log,game/big.log,recordings/small.bbx,diffs/c.txt,about.txt", "the files that fit are in, about.txt last (" + string.Join(",", got.Select(x => x.Key).ToArray()) + ")");
                Check(got.All(x => x.Key.EndsWith(".bbx") || Text(x.Value).IndexOf(Secret, StringComparison.Ordinal) < 0) && Text(byName["mod/a.log"]).Contains(alias), "#79/#277: no text copy and not about.txt keeps the player's name; the alias stands in");
                Check(byName["recordings/small.bbx"].SequenceEqual(raw), "a recording is copied as it is");
                string a2 = File.ReadAllText(a).Replace(Secret, alias);
                Check(Text(byName["mod/a.log"]) == a2, "a file under the limits is copied whole, cleaned line for line, across pieces");
                string bigText = Text(byName["game/big.log"]), bigOrig = File.ReadAllText(big).Replace(Secret, alias);
                string firstKept = bigText.Split('\n')[1];
                Check(bigText.StartsWith("(the first ") && bigText.Split('\n')[0].Contains("left out") && firstKept.StartsWith("line ") && bigOrig.EndsWith(bigText.Substring(bigText.IndexOf('\n') + 1)) && bigOrig.Contains("\n" + firstKept + "\n"),
                    "a log over the per-file limit keeps its end, from the start of a line, after a line saying what was left out (" + firstKept.Substring(0, 11) + ")");
                Check(byName["game/big.log"].Length <= MB + 200 && byName["game/big.log"].Length > MB * 98 / 100, "... and is about the per-file limit long (names cleaned to shorter aliases) (" + byName["game/big.log"].Length + " bytes)");
                long sum = got.Where(x => x.Key != "about.txt").Sum(x => (long)x.Value.Length);
                Check(sum <= 5 * MB / 2 + 1024 && byName["diffs/c.txt"].Length < MB && Text(byName["diffs/c.txt"]).StartsWith("(the first "), "the total limit holds: the file that no longer fits whole keeps its end (" + sum + " bytes in all)");
                string about = Text(byName["about.txt"]);
                Check(about.StartsWith("About " + alias) && about.Contains("recordings/rec.bbx") && about.Contains("rec.bbx: skipped") && about.Contains("diffs/d.txt") && about.Contains("limit of") && about.Contains("gone.log") && about.Contains("could not be read") && about.Contains("left out, the end kept"),
                    "about.txt says what was skipped, cut short or unreadable, and why");
            }

            // memory: a 32 MB log is never held whole (sampled with full collections while the bundle runs)
            string huge = Path.Combine(dir, "huge.log"); TextFile(huge, 32 * 1024 * 1024, Secret);
            long baseline = GC.GetTotalMemory(true), peak = baseline;
            string hugeResult = null;
            var worker = new System.Threading.Thread(() => hugeResult = LogBundle.Write(logs, Path.Combine(logs, "coop-logs-2.zip"), "2", new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("mod/huge.log", huge) }, "about", LogScrub.Clean));
            worker.Start();
            while (!worker.Join(20)) peak = Math.Max(peak, GC.GetTotalMemory(true));
            long grew = peak - baseline;
            got = ReadZip(Path.Combine(logs, "coop-logs-2.zip"), out why);
            Check(got != null && got.Count == 2 && got[0].Value.Length > 30 * MB, "a 32 MB log goes into the zip whole, under the default limits (" + hugeResult + ")");
            Check(grew < 12 * MB, "... while the memory in use grows by at most a few pieces, not by the file (" + (grew / 1024) + " KB above the start, pieces of " + (LogBundle.PieceBytes / 1024) + " KB; the old way held 64 MB+)");
            got = null; try { File.Delete(huge); File.Delete(Path.Combine(logs, "coop-logs-2.zip")); } catch (Exception) { }

            // no zip: a folder of cleaned copies; no folder either: a sentence, never an exception
            string blocked = Path.Combine(logs, "coop-logs-3.zip");
            Directory.CreateDirectory(blocked + ".part");
            string fell = LogBundle.Write(logs, blocked, "3", sources.Take(2).ToList(), "About " + Secret, LogScrub.Clean, MB, 5 * MB / 2);
            string folder = Path.Combine(logs, "coop-logs-3");
            Check(fell.Contains("a folder: the zip failed") && File.Exists(Path.Combine(folder, "mod_a.log")) && File.ReadAllText(Path.Combine(folder, "mod_a.log")) == File.ReadAllText(a).Replace(Secret, alias)
                && new FileInfo(Path.Combine(folder, "game_big.log")).Length <= MB + 200 && !File.ReadAllText(Path.Combine(folder, "about.txt")).Contains(Secret), "when the zip cannot be written, the same cleaned and capped copies go into a folder (" + fell + ")");
            string asFile = Path.Combine(dir, "a-file"); File.WriteAllText(asFile, "x");
            string none = null; bool threw = false;
            try { none = LogBundle.Write(Path.Combine(asFile, "logs"), Path.Combine(asFile, "logs", "z.zip"), "4", sources, "about", LogScrub.Clean); } catch (Exception) { threw = true; }
            Check(!threw && none != null && none.StartsWith("Could not save the logs"), "a logs folder that cannot be made: a sentence for the window, no exception (" + none + ")");
            threw = false;
            try { none = LogBundle.Write(logs, Path.Combine(logs, "coop-logs-5.zip"), "5", null, null, null); } catch (Exception) { threw = true; }
            Check(!threw && none != null && File.Exists(Path.Combine(logs, "coop-logs-5.zip")), "no sources and no cleaner: an empty bundle with about.txt");
        }
        catch (Exception ex) { Check(false, "bundle: unexpected exception " + ex); }
        finally { LogScrub.Reset(); LogScrub.Enabled = true; try { Directory.Delete(dir, true); } catch (Exception) { } }
    }
}

/// <summary>Rules for copying custom portraits (thread "portraits"), and portrait-sized game messages. Ports 12200-12209.</summary>
static class PortraitTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[portraits] " + what); if (!ok) failed++; }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.05) { foreach (var x in s) x.Update(0.05f); TW.Nap(2); } }

    static byte[] Png(int size, int seed) {
        var b = new byte[size]; new Random(seed).NextBytes(b);
        byte[] magic = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }; Array.Copy(magic, b, 8); return b;
    }

    static string Feed(PortraitRules.Assembler a, string set, int k, byte[] data, Func<List<string>, IEnumerable<int>> order = null) {
        var parts = PortraitRules.Split(data); string last = null;
        foreach (int p in (order ?? (l => Enumerable.Range(0, l.Count)))(parts))
            last = a.Add(set, PortraitRules.Kinds[k], p, parts.Count, data.Length, PortraitRules.Sha1(data), parts[p]) ?? last;
        return last;
    }

    public static int Run() {
        // ids and names
        Check(new[] { "0001", "coop-0a1b2c3d4e5f", "My_Portrait-2" }.All(PortraitRules.IsSafeId), "the game's ids and the mod's own are safe folder names");
        Check(!new[] { null, "", ".", "..", "../x", "a/b", "a\\b", "C:", "-x", "a b", "a.b", "~", "x\u0000", new string('a', 65), "été" }.Any(PortraitRules.IsSafeId), "path characters, dots, empty and long ids are refused");
        Check(PortraitRules.IsSafeFileName("Small.png") && PortraitRules.IsSafeFileName("Fulllength.PNG") && PortraitRules.IsSafeFileName("Medium.jpg")
            && !PortraitRules.IsSafeFileName("../Small.png") && !PortraitRules.IsSafeFileName("Small.exe") && !PortraitRules.IsSafeFileName("a/Small.png") && !PortraitRules.IsSafeFileName(".png"), "only plain image file names");
        string root = TestTemp.New("portraits");
        Check(PortraitRules.FolderFor(root, "0001") == Path.GetFullPath(Path.Combine(root, "0001")) && PortraitRules.FolderFor(root, "..") == null && PortraitRules.FolderFor(root, "a/b") == null && PortraitRules.FolderFor(null, "0001") == null, "a folder is always directly under the Portraits folder");

        // images
        Check(PortraitRules.LooksLikeImage(Png(100, 1)) && PortraitRules.LooksLikeImage(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0, 0 }), "PNG and JPEG are accepted");
        Check(!PortraitRules.LooksLikeImage(System.Text.Encoding.ASCII.GetBytes("#!/bin/sh\necho hi\n")) && !PortraitRules.LooksLikeImage(new byte[3]) && !PortraitRules.LooksLikeImage(null), "other files are refused");
        Check(!PortraitRules.LooksLikeImage(Png(PortraitRules.MaxFileBytes + 1, 2)) && PortraitRules.LooksLikeImage(Png(PortraitRules.MaxFileBytes, 2)), "at most 5 MB per image");

        // chunks
        var small = Png(1000, 3); var medium = Png(150000, 4); var big = Png(PortraitRules.MaxFileBytes, 5);
        string set = PortraitRules.SetHash(new[] { small, medium, big }.Select(PortraitRules.Sha1).ToList());
        Check(PortraitRules.IsHash(set) && PortraitRules.CoopId(set) == "coop-" + set.Substring(0, 12) && PortraitRules.IsSafeId(PortraitRules.CoopId(set)), "a set hash and its coop id");
        Check(PortraitRules.Split(big).All(c => c.Length <= PortraitRules.ChunkChars) && PortraitRules.Split(big).Count == PortraitRules.PartsFor(big.Length) && PortraitRules.PartsFor(big.Length) <= PortraitRules.MaxParts, "chunks stay under the message size; " + PortraitRules.PartsFor(big.Length) + " for a 5 MB image");
        var a = new PortraitRules.Assembler();
        Check(Feed(a, set, 0, small) == "not asked for" && a.Take(set) == null, "chunks nobody asked for are refused");
        Check(a.Expect(set), "a wanted set is expected");
        Feed(a, set, 0, small); Feed(a, set, 2, big, l => Enumerable.Range(0, l.Count).Reverse());
        Check(a.Take(set) == null, "not handed out while an image is missing");
        Feed(a, set, 1, medium, l => Enumerable.Range(0, l.Count).Concat(Enumerable.Range(0, l.Count)));
        var got = a.Take(set);
        Check(got != null && got[0].SequenceEqual(small) && got[1].SequenceEqual(medium) && got[2].SequenceEqual(big) && !a.Expects(set), "out-of-order and repeated chunks assemble to the same three images; the set is then forgotten");
        a.Expect(set);
        var parts = PortraitRules.Split(small);
        Check(a.Add(set, "../evil", 0, parts.Count, small.Length, PortraitRules.Sha1(small), parts[0]) != null, "an unknown image kind is refused");
        Check(a.Add(set, "small", 0, 1, PortraitRules.MaxFileBytes + 1, PortraitRules.Sha1(small), parts[0]) != null, "a declared size above 5 MB is refused");
        Check(a.Add(set, "small", 5, parts.Count, small.Length, PortraitRules.Sha1(small), parts[0]) != null && a.Add(set, "small", 0, 3, small.Length, PortraitRules.Sha1(small), parts[0]) != null, "chunk numbers that do not fit the size are refused");
        Check(a.Add(set, "small", 0, parts.Count, small.Length, PortraitRules.Sha1(medium), parts[0]) != null, "an image that does not match its hash is refused");
        Check(a.Add(set, "small", 0, 1, small.Length, PortraitRules.Sha1(small), new string('A', PortraitRules.ChunkChars + 1)) != null, "an over-long chunk is refused");
        var script = System.Text.Encoding.ASCII.GetBytes("#!/bin/sh\nrm -rf ~\n"); var sp = PortraitRules.Split(script);
        Check(a.Add(set, "medium", 0, sp.Count, script.Length, PortraitRules.Sha1(script), sp[0]) != null, "a file that is not an image is refused even with a matching hash");
        var other = Png(2000, 9);
        Feed(a, set, 0, other); Feed(a, set, 1, medium); Feed(a, set, 2, big);
        Check(a.Take(set) == null, "three valid images that are not the wanted set are not handed out");
        var b = new PortraitRules.Assembler(); int taken = 0;
        for (int i = 0; i < 20; i++) if (b.Expect(PortraitRules.Sha1(new[] { (byte)i }))) taken++;
        Check(taken == PortraitRules.Assembler.MaxSets && !b.Expect("not-a-hash"), "at most " + PortraitRules.Assembler.MaxSets + " sets at a time");

        // writing
        string[] names = { "Small.png", "Medium.png", "Fulllength.png" };
        var files = new[] { small, medium, big };
        Check(PortraitRules.WriteSet(root, "0001", names, files) == null && File.ReadAllBytes(Path.Combine(root, "0001", "Medium.png")).SequenceEqual(medium), "a set is written into a new folder");
        Directory.CreateDirectory(Path.Combine(root, "0002")); File.WriteAllBytes(Path.Combine(root, "0002", "Small.png"), other);
        Check(PortraitRules.WriteSet(root, "0002", names, files) != null && File.ReadAllBytes(Path.Combine(root, "0002", "Small.png")).SequenceEqual(other) && Directory.GetFiles(Path.Combine(root, "0002")).Length == 1, "an existing folder is never written into");
        Check(PortraitRules.WriteSet(root, "../escape", names, files) != null && !Directory.Exists(Path.Combine(Path.GetDirectoryName(root), "escape")), "an unsafe id writes nothing");
        Check(PortraitRules.WriteSet(root, "0003", new[] { "Small.png", "../Medium.png", "Big.png" }, files) != null && !Directory.Exists(Path.Combine(root, "0003")), "an unsafe file name writes nothing");
        Check(PortraitRules.WriteSet(root, "0004", names, new[] { small, script, big }) != null && !Directory.Exists(Path.Combine(root, "0004")), "a non-image writes nothing");

        // where a received set goes
        var hashes = new Dictionary<string, string> { { "0001", set }, { "0002", "1111111111111111111111111111111111111111" } };
        Func<string, bool> exists = id => hashes.ContainsKey(id);
        Func<string, string> hashOf = id => { string h; return hashes.TryGetValue(id, out h) ? h : ""; };
        bool write;
        Check(PortraitRules.ChooseFolder("0009", set, exists, hashOf, out write) == "0009" && write, "a free id: written under the same id");
        Check(PortraitRules.ChooseFolder("0001", set, exists, hashOf, out write) == "0001" && !write, "the same picture already under that id: used, nothing written");
        Check(PortraitRules.ChooseFolder("0002", set, exists, hashOf, out write) == PortraitRules.CoopId(set) && write, "the id taken by another picture: written under coop-<hash>");
        hashes[PortraitRules.CoopId(set)] = set;
        Check(PortraitRules.ChooseFolder("0002", set, exists, hashOf, out write) == PortraitRules.CoopId(set) && !write, "a coop copy already here: used again");
        hashes[PortraitRules.CoopId(set)] = "2222222222222222222222222222222222222222";
        Check(PortraitRules.ChooseFolder("0002", set, exists, hashOf, out write) == null, "both taken by other pictures: skipped");
        // every unsafe id, with the coop folder taken or free: the answer is the coop id (or nothing), never a path
        var unsafeAnswers = new List<string>();
        foreach (string bad in new[] { "../x", "..", "a/b", "..\\x", "/abs", "x\\..\\y", "" })
            foreach (Func<string, bool> ex in new[] { exists, (Func<string, bool>)(id => false) })
            {
                string pick = PortraitRules.ChooseFolder(bad, set, ex, hashOf, out write);
                unsafeAnswers.Add(pick ?? "(none)");
                Check(pick == null || pick == PortraitRules.CoopId(set), "an unsafe wanted id never becomes a folder name ('" + bad + "' -> " + (pick ?? "none") + ")");
            }
        Check(unsafeAnswers.All(x => !x.Contains("..") && !x.Contains("/") && !x.Contains("\\")) && unsafeAnswers.Contains(PortraitRules.CoopId(set)), "no answer for an unsafe id holds '..' or a path separator, and the coop id is used when it is free (" + string.Join(", ", unsafeAnswers.Distinct().ToArray()) + ")");
        try { Directory.Delete(root, true); } catch (Exception) { }

        // portrait-sized game messages both ways, plain and with lag
        foreach (bool lag in new[] { false, true }) {
            int port = lag ? 12201 : 12200; double clock = 0;
            var hg = new FakeGame("pt-host"); var cg = new FakeGame("pt-c");
            var host = new Session(hg); host.AutoSendSaves = false;
            var c = new Session(cg);
            if (lag) { int seed = 11; host.WrapTransport = t => new LagTransport(t, 0.2, 0.05, 0.05, () => clock, seed++); c.WrapTransport = t => new LagTransport(t, 0.2, 0.05, 0.05, () => clock, seed++); }
            host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
            for (double t = 0; t < 15 && !c.Welcomed; t += 0.05) { clock += 0.05; host.Update(0.05f); c.Update(0.05f); TW.Nap(2); }
            var chunks = PortraitRules.Split(big);
            for (int i = 0; i < 6; i++) {
                host.SendGame("portraits.file", new Dictionary<string, string> { { "p", "0001" }, { "h", set }, { "kind", "big" }, { "part", i.ToString() }, { "parts", chunks.Count.ToString() }, { "size", big.Length.ToString() }, { "fh", PortraitRules.Sha1(big) }, { "data", chunks[i] } });
                c.SendGame("portraits.file", new Dictionary<string, string> { { "p", "0001" }, { "h", set }, { "kind", "big" }, { "part", i.ToString() }, { "data", chunks[i] } });
            }
            for (double t = 0; t < 15 && (cg.GameMessages.Count(m => m.Contains("portraits.file")) < 6 || hg.GameMessages.Count(m => m.Contains("portraits.file")) < 6); t += 0.05) { clock += 0.05; host.Update(0.05f); c.Update(0.05f); TW.Nap(2); }
            var atClient = cg.GameMessages.Where(m => m.Contains(":portraits.file:")).ToList();
            var atHost = hg.GameMessages.Where(m => m.Contains(":portraits.file:")).ToList();
            bool inOrder = Enumerable.Range(0, 6).All(i => atClient.Count > i && atClient[i].Contains("part=" + i + ",") && atClient[i].Contains("data=" + chunks[i]));
            Check(c.Welcomed && atClient.Count == 6 && atHost.Count == 6 && inOrder && c.Mode == SessionMode.Client, (lag ? "with 200 ms lag and 5% loss: " : "") + "six ~48 KB portrait chunks arrive whole and in order, host to client and client to host (" + atClient.Count + "/" + atHost.Count + ")");
            host.Stop(); c.Stop();
        }

        Console.WriteLine(failed == 0 ? "PORTRAITS ALL PASSED" : "PORTRAITS " + failed + " FAILED");
        return failed;
    }
}
/// <summary>A fake game that can also catch up from a state package, write difference reports and keep a save ready (thread "recover").</summary>
class RecoverFakeGame : RepairFakeGame, IRecoverGame {
    public RecoverFakeGame(string n) : base(n) { ReportFolder = Path.Combine(Path.GetDirectoryName(SaveFolder), n + "-logs"); }
    public string ReportFolder; public List<string> Reports = new List<string>();
    public bool StubbornCatchUp, RefuseCatchUp, Quiet = true;
    public int PackagesGiven, PackagesApplied; public string BigSeen; public bool HadBelongings;
    public static readonly string Big = new string('x', 150000) + "\U0001F600" + new string('y', 150000);
    public Dictionary<string, string> GetCatchUp(ICollection<string> storyKeys)
    {
        if (!InGame || StoryBusy) return null;
        PackagesGiven++;
        var p = new Dictionary<string, string> { { "area", AreaId }, { "gold", Inv.Gold.ToString() }, { "big", Big }, { "inv", "x" }, { "flags", "1" }, { "eq:u-main", "a|b" } };
        foreach (var kv in Digest) p["digest:" + kv.Key] = kv.Value;
        for (int i = 0; i < 6000; i++) p["pad:" + i] = "v" + i;   // more values than one game message may carry
        if (storyKeys.Contains("story.flag")) p["s:flag"] = StoryFlag;
        return p;
    }
    public bool ApplyCatchUp(Dictionary<string, string> p, out string summary)
    {
        if (RefuseCatchUp) { summary = "refused by the test"; return false; }
        PackagesApplied++;
        string big; p.TryGetValue("big", out big); BigSeen = big; HadBelongings = p.ContainsKey("inv") || p.ContainsKey("flags") || p.ContainsKey("eq:u-main");
        if (!StubbornCatchUp) Digest = p.Where(x => x.Key.StartsWith("digest:")).ToDictionary(x => x.Key.Substring(7), x => x.Value);
        if (!StubbornCatchUp && p.ContainsKey("s:flag")) StoryFlag = p["s:flag"];
        summary = "applied " + p.Count + " values";
        return true;
    }
    public bool QuietForReadySave { get { return Quiet && CanSave && !StoryBusy; } }
    public string LoadedSavePath { get; set; }
    public string LastCoopSavePath { get { return SavesStarted == 0 ? null : Path.Combine(SaveFolder, "Auto_" + SavesStarted + ".zks"); } }
    public string WriteDiffReport(string fileName, string text) { Directory.CreateDirectory(ReportFolder); string path = Path.Combine(ReportFolder, fileName); File.WriteAllText(path, text); Reports.Add(path); return path; }
    public List<string> RecentLog(int max) { return Logs.Skip(Math.Max(0, Logs.Count - max)).ToList(); }
    public bool Fighting; public bool BusyForAutoCatchUp { get { return Fighting; } }
}

/// <summary>Issues #22 and #37: an in-memory host transport with several players (no ports), each end driven by a Session.</summary>
class PartyHub : ITransport
{
    public readonly Queue<NetEvent> In = new Queue<NetEvent>();
    public readonly Dictionary<int, PartyHubEnd> Ends = new Dictionary<int, PartyHubEnd>();
    int _next = 1;
    public int ConnectionCount { get { return Ends.Values.Count(c => c.Up); } }
    public void Poll() { }
    public bool TryDequeue(out NetEvent e) { if (In.Count > 0) { e = In.Dequeue(); return true; } e = null; return false; }
    public void Send(int conn, byte[] p) { PartyHubEnd c; if (Ends.TryGetValue(conn, out c) && c.Up) { c.Received.Add(p[0]); c.In.Enqueue(new NetEvent { Kind = NetEventKind.Data, ConnId = 0, Data = (byte[])p.Clone() }); } }
    public void Disconnect(int conn) { PartyHubEnd c; if (Ends.TryGetValue(conn, out c) && c.Up) { c.Up = false; c.In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = 0 }); In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = conn }); } }
    public void Dispose() { }
    public PartyHubEnd Connect()
    {
        var c = new PartyHubEnd { Hub = this, Conn = _next++ };
        Ends[c.Conn] = c;
        In.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = c.Conn });
        c.In.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = 0 });
        return c;
    }
}

class PartyHubEnd : ITransport
{
    public PartyHub Hub; public int Conn; public bool Up = true;
    public readonly Queue<NetEvent> In = new Queue<NetEvent>();
    public readonly List<byte> Received = new List<byte>();   // the type byte of every message the host sent this end
    public int Got(MsgType t) { return Received.Count(b => b == (byte)t); }
    public int ConnectionCount { get { return Up ? 1 : 0; } }
    public void Poll() { }
    public bool TryDequeue(out NetEvent e) { if (In.Count > 0) { e = In.Dequeue(); return true; } e = null; return false; }
    public void Send(int conn, byte[] p) { if (Up) Hub.In.Enqueue(new NetEvent { Kind = NetEventKind.Data, ConnId = Conn, Data = (byte[])p.Clone() }); }
    public void Disconnect(int conn) { if (!Up) return; Up = false; Hub.In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = Conn }); In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = 0 }); }
    public void Dispose() { Disconnect(0); }
}

/// <summary>Issues #22 and #37: which save a newcomer or a stuck player is sent, and who else is sent it. No ports.</summary>
static class JoinSaveTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[joinsave] " + what); if (!ok) failed++; }

    sealed class Rig
    {
        public readonly RecoverFakeGame HG = new RecoverFakeGame("js-host");
        public readonly Session H;
        public readonly PartyHub Hub = new PartyHub();
        public readonly List<Session> All = new List<Session>();
        public readonly Dictionary<Session, PartyHubEnd> End = new Dictionary<Session, PartyHubEnd>();
        public readonly Dictionary<Session, RecoverFakeGame> Game = new Dictionary<Session, RecoverFakeGame>();
        public Rig(double readyMinutes)
        {
            HG.Digest["area"] = "Oleg";
            H = new Session(HG) { ReadySaveMinutes = readyMinutes, MaxPlayers = 8 };   // many newcomers one after another; the cap of three is NplayerTest's
            H.StartHost(Hub, "H", "hosting"); All.Add(H);
        }
        public Session Client(string name, bool atMenu)
        {
            var g = new RecoverFakeGame("js-" + name);
            g.Digest["area"] = "Oleg";
            if (atMenu) { g.InGame = false; g.OnLoad = () => g.InGame = true; }
            var s = new Session(g);
            PartyHubEnd end = Hub.Connect();
            s.Join(end, name, "joining");
            All.Add(s); End[s] = end; Game[s] = g;
            return s;
        }
        public void Step(double seconds) { for (double e = 0; e < seconds; e += 0.05) foreach (Session s in All) s.Update(0.05f); }
        public bool Until(Func<bool> done, double seconds) { for (double e = 0; e < seconds && !done(); e += 0.25) Step(0.25); return done(); }
        public void Stop() { foreach (Session s in All) s.Stop(); }
    }

    internal static int Run()   // not public: RecoverTest runs it, so the suite discovery (Suites) must not
    {
        failed = 0;
        try { ReadyForNewcomer(); CastingSince(); Fallback(true, true); Fallback(false, true); Fallback(false, false); StuckPlayer(); ResyncCooldown(); UnaskedRepair(); SnapshotOrder(); PendingRequestSkip(); RequestAcks(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "JOINSAVE PASSED" : "JOINSAVE " + failed + " FAILED");
        return failed;
    }

    /// <summary>#22 part 1: a current ready save answers a join from the menu; no fresh save, and only the newcomer loads (#37).</summary>
    static void ReadyForNewcomer()
    {
        var r = new Rig(10);
        Session a = r.Client("Ann", false), b = r.Client("Bo", false);
        r.Until(() => a.Welcomed && b.Welcomed, 10); r.Step(3);
        r.H.MakeReadySaveNow(); r.Until(() => r.H.ReadySaveAt >= 0, 10); r.Step(2);
        int saves = r.HG.SavesStarted, loadsA = r.Game[a].Loads, loadsB = r.Game[b].Loads, beginsA = r.End[a].Got(MsgType.SaveBegin);
        Session d = r.Client("Dee", true);
        bool loaded = r.Until(() => r.Game[d].Loads > 0, 15); r.Step(3);
        Check(saves == 1 && r.H.ReadySaveAt >= 0, "a save is kept ready with two players in step");
        Check(loaded && r.HG.SavesStarted == saves && r.H.ReadySavesSent == 1 && r.HG.Logs.Any(l => l.Contains("Dee joined from the main menu; sending the one kept ready")),
            "#22: a newcomer from the menu is sent the save kept ready, and the host makes no new save (" + r.HG.SavesStarted + " saves, loaded " + loaded + ")");
        Check(loaded && r.Game[d].LoadedBytes.SequenceEqual(File.ReadAllBytes(r.HG.LastCoopSavePath)), "#22: the newcomer loads exactly that file");
        Check(r.Game[a].Loads == loadsA && r.Game[b].Loads == loadsB && r.End[a].Got(MsgType.SaveBegin) == beginsA && r.End[b].Got(MsgType.SaveChunk) == 0,
            "#37: the two players in step are sent nothing and load nothing (" + (r.Game[a].Loads - loadsA) + ", " + (r.Game[b].Loads - loadsB) + ")");
        r.Step(10);
        Check(!r.H.HandoffPending && d.Welcomed, "and the host is not left waiting for anyone (" + r.H.SaveNotice + ")");
        r.Stop();
    }

    /// <summary>#161: the save kept ready is not "still current" once spell slots or ability uses have changed since it was made.</summary>
    static void CastingSince()
    {
        var part = Session.StoryPart(new Dictionary<string, string> { { "area", "Oleg" }, { "story.flags", "9" }, { "gold", "5" }, { "info.stash", "1:1:x" }, { "info.party.Amiri.maxHp", "30" },
            { "info.party.Amiri.res", "2:7:ab" }, { "info.party.Linzi.slots.BardSpellbook", "3,2" }, { "info.party.Linzi.known.BardSpellbook", "6:cd" } });
        Check(part.Count == 5 && part["casting.party.Amiri.res"] == "2:7:ab" && part.ContainsKey("casting.party.Linzi.slots.BardSpellbook") && part.ContainsKey("casting.party.Linzi.known.BardSpellbook")
            && !part.Keys.Any(k => Session.IsReportOnly(k)), "the kept save's 'still current' values include ability uses, spell slots and known spells, under keys that count (" + string.Join(", ", part.Keys.OrderBy(k => k).ToArray()) + ")");

        var r = new Rig(10);
        r.HG.Digest["info.party.Linzi.slots.BardSpellbook"] = "3,2"; r.HG.Digest["info.party.Amiri.res"] = "2:7:ab"; r.HG.Digest["info.stash"] = "1:1:x";
        Session a = r.Client("Ann", false);
        r.Until(() => a.Welcomed, 10); r.Step(3);
        r.H.MakeReadySaveNow(); r.Until(() => r.H.ReadySaveAt >= 0, 10); r.Step(2);
        int saves = r.HG.SavesStarted;
        r.HG.Digest["info.stash"] = "2:5:y";   // another report-only value: corrected live, not the save's business
        Session d = r.Client("Dee", true);
        bool loaded = r.Until(() => r.Game[d].Loads > 0, 15); r.Step(3);
        Check(loaded && r.HG.SavesStarted == saves && r.H.ReadySavesSent == 1, "slots and uses as they were: a newcomer from the menu still gets the save kept ready (" + (r.HG.SavesStarted - saves) + " new saves)");

        r.HG.Digest["info.party.Linzi.slots.BardSpellbook"] = "3,1";   // the host's bard cast a spell
        Session e = r.Client("Eve", true);
        loaded = r.Until(() => r.Game[e].Loads > 0, 20); r.Step(3);
        Check(loaded && r.HG.SavesStarted == saves + 1 && r.H.ReadySavesSent == 1 && r.HG.Logs.Any(l => l.Contains("the save kept ready is out of date (casting.party.Linzi.slots.BardSpellbook changed since)")),
            "#161: a spell slot was spent since the kept save was made: the next newcomer gets a fresh save, and the log says what changed (" + (r.HG.SavesStarted - saves) + " new saves, " + r.H.ReadySavesSent + " kept ones sent)");

        saves = r.HG.SavesStarted;
        r.HG.Digest["info.party.Amiri.res"] = "2:6:ef";   // a round of rage used
        Session f = r.Client("Fay", true);
        loaded = r.Until(() => r.Game[f].Loads > 0, 20); r.Step(3);
        Check(loaded && r.HG.SavesStarted == saves + 1 && r.HG.Logs.Any(l => l.Contains("out of date (casting.party.Amiri.res changed since)")), "the same for an ability use (" + (r.HG.SavesStarted - saves) + " new saves)");

        saves = r.HG.SavesStarted;
        Session g = r.Client("Gil", true);
        loaded = r.Until(() => r.Game[g].Loads > 0, 20); r.Step(3);
        Check(loaded && r.HG.SavesStarted == saves && r.H.ReadySavesSent == 2, "the fresh save is the one kept ready afterwards: nothing changed since, so the next newcomer gets it (" + (r.HG.SavesStarted - saves) + " new saves)");

        // #161 with the casting check's fight placeholder: in a fight every casting value reads "combat" (GameBridge.Castcheck.cs) (#229)
        r.HG.Digest["info.party.Linzi.slots.BardSpellbook"] = "combat"; r.HG.Digest["info.party.Amiri.res"] = "combat"; r.HG.CanSave = false;
        int sent = r.H.ReadySavesSent, stale = r.HG.Logs.Count(l => l.Contains("the save kept ready is out of date"));
        Session h = r.Client("Hal", true);
        loaded = r.Until(() => r.Game[h].Loads > 0, 5); r.Step(1);
        Check(loaded && r.H.ReadySavesSent == sent + 1 && r.HG.Logs.Count(l => l.Contains("the save kept ready is out of date")) == stale,
            "in a fight the casting values are not known ('combat'): that alone does not make the kept save out of date; a newcomer gets it at once (loaded within 5 s: " + loaded + ", kept ones sent " + (r.H.ReadySavesSent - sent)
            + ", 'out of date' lines " + (r.HG.Logs.Count(l => l.Contains("the save kept ready is out of date")) - stale) + ": " + r.HG.Logs.LastOrDefault(l => l.Contains("the save kept ready is out of date")) + ")");
        Check(r.HG.Logs.Any(l => l.Contains("sending the one kept ready") && l.Contains("in a fight: spell slots and ability uses compared as they were before it")), "and the host's log says the values were compared as they were before the fight");

        // #229: a slot spent after the kept save was made and before the fight began still makes it out of date
        r.HG.Digest["info.party.Linzi.slots.BardSpellbook"] = "3,1"; r.HG.Digest["info.party.Amiri.res"] = "2:6:ef"; r.HG.CanSave = true; r.Step(8);   // the fight is over
        r.HG.Digest["info.party.Linzi.slots.BardSpellbook"] = "3,0"; r.Step(8);       // a cast outside a fight, seen by the host's reading of its state summary
        r.HG.Digest["info.party.Linzi.slots.BardSpellbook"] = "combat"; r.HG.Digest["info.party.Amiri.res"] = "combat"; r.HG.CanSave = false;   // then a fight
        sent = r.H.ReadySavesSent; stale = r.HG.Logs.Count(l => l.Contains("out of date (casting.party.Linzi.slots.BardSpellbook changed since)"));
        Session i = r.Client("Ida", true);
        r.Step(3);
        Check(r.H.ReadySavesSent == sent && r.HG.Logs.Count(l => l.Contains("out of date (casting.party.Linzi.slots.BardSpellbook changed since)")) == stale + 1,
            "a slot spent before the fight began: the kept save is out of date in the fight too, and only that key is named (kept ones sent " + (r.H.ReadySavesSent - sent) + "; " + r.HG.Logs.LastOrDefault(l => l.Contains("the save kept ready is out of date")) + ")");
        r.HG.CanSave = true; r.HG.Digest["info.party.Linzi.slots.BardSpellbook"] = "3,0"; r.HG.Digest["info.party.Amiri.res"] = "2:6:ef";
        r.Until(() => r.Game[i].Loads > 0, 30);

        // #229, the rule alone
        var kept = new Dictionary<string, string> { { "area", "Oleg" }, { "casting.party.Amiri.res", "2:7:ab" }, { "casting.party.Linzi.slots.BardSpellbook", "3,2" } };
        var fight = new Dictionary<string, string> { { "area", "combat" }, { "casting.party.Amiri.res", "combat" }, { "casting.party.Linzi.slots.BardSpellbook", "combat" }, { "casting.party.Jubilost.res", "combat" } };
        int replaced = Session.CastingAsBeforeFight(fight, new Dictionary<string, string> { { "info.party.Linzi.slots.BardSpellbook", "3,1" } }, kept);
        Check(replaced == 2 && fight["casting.party.Amiri.res"] == "2:7:ab" && fight["casting.party.Linzi.slots.BardSpellbook"] == "3,1" && fight["casting.party.Jubilost.res"] == "combat" && fight["area"] == "combat",
            "a 'combat' casting value is compared as last read outside a fight, else as in the kept save; a value neither knows stays, and other keys are never touched (" + replaced + " replaced)");
        Check(Session.DigestDifferences(kept, fight).Count >= 1 && Session.CastingAsBeforeFight(null, null, null) == 0 && Session.CastingAsBeforeFight(new Dictionary<string, string> { { "casting.party.A.res", "1:1:x" } }, null, null) == 0, "nothing to replace: nothing happens");
        r.Stop();
    }

    /// <summary>#22 part 2 and #37: the host cannot save (a fight). The newcomer gets a save of this session, never an
    /// unrelated newer file while a better one is known, and the players in step get none.</summary>
    static void Fallback(bool ready, bool loadedKnown)
    {
        string tag = "cannot save, " + (ready ? "a save kept ready" : loadedKnown ? "only the loaded save known" : "nothing known") + ": ";
        var r = new Rig(ready ? 10 : 0);
        Session a = r.Client("Ann", false), b = r.Client("Bo", false);
        r.Until(() => a.Welcomed && b.Welcomed, 10); r.Step(3);
        if (ready) { r.H.MakeReadySaveNow(); r.Until(() => r.H.ReadySaveAt >= 0, 10); r.Step(2); }
        string loadedPath = Path.Combine(r.HG.SaveFolder, "Manual_campaign.zks");
        File.WriteAllBytes(loadedPath, new byte[] { 5, 5, 5, 5 });
        File.SetLastWriteTimeUtc(loadedPath, DateTime.UtcNow.AddHours(-2));
        if (loadedKnown) r.HG.LoadedSavePath = loadedPath;
        string other = Path.Combine(r.HG.SaveFolder, "Other_campaign.zks");
        File.WriteAllBytes(other, new byte[] { 9, 9, 9, 9, 9 });
        File.SetLastWriteTimeUtc(other, DateTime.UtcNow.AddMinutes(5));   // the newest file in the folder
        r.HG.CanSave = false; r.HG.Quiet = false;
        r.HG.Digest["units.dead"] = "wolf";   // a fight: the ready save no longer matches exactly
        r.Game[a].Digest["units.dead"] = "wolf"; r.Game[b].Digest["units.dead"] = "wolf";
        r.Step(3);
        int saves = r.HG.SavesStarted, loadsA = r.Game[a].Loads, loadsB = r.Game[b].Loads, beginsA = r.End[a].Got(MsgType.SaveBegin), beginsB = r.End[b].Got(MsgType.SaveBegin);
        Session d = r.Client("Dee", true);
        r.Step(5);
        bool early = r.Game[d].Loads > 0;
        bool loaded = r.Until(() => r.Game[d].Loads > 0, 20); r.Step(3);
        byte[] want = ready ? File.ReadAllBytes(r.HG.LastCoopSavePath) : loadedKnown ? new byte[] { 5, 5, 5, 5 } : new byte[] { 9, 9, 9, 9, 9 };
        Check(!early && loaded && r.HG.SavesStarted == saves, tag + "the newcomer waits about 10 s for a quiet moment, then is sent an existing save (" + early + ", " + loaded + ")");
        Check(loaded && r.Game[d].LoadedBytes.SequenceEqual(want), tag + "and it is " + (ready ? "the save kept ready, though a unit died since" : loadedKnown ? "the save the host loaded" : "the newest file, for want of a better one")
            + (ready || loadedKnown ? ", not the newer unrelated file" : "") + " (" + (loaded ? r.Game[d].LoadedBytes.Length + " bytes" : "none") + ")");
        string line = r.HG.Logs.LastOrDefault(l => l.StartsWith("Co-op: sending ")) ?? "";
        Check(line.Contains(ready ? "the save kept ready" : loadedKnown ? "the save the host loaded" : "not known to be this campaign's") && line.Contains("only to Dee"), tag + "the log names the choice and the reason (" + line + ")");
        Check(r.Game[a].Loads == loadsA && r.Game[b].Loads == loadsB && r.End[a].Got(MsgType.SaveBegin) == beginsA && r.End[b].Got(MsgType.SaveBegin) == beginsB,
            "#37 " + tag + "the players in step mid-fight are sent nothing and load nothing (" + (r.Game[a].Loads - loadsA) + ", " + (r.Game[b].Loads - loadsB) + ")");
        r.Stop();
    }

    /// <summary>#430 step 4: the host acknowledges a tracked request to its asker only, after its handler, and never an
    /// untracked one; a joined copy's Hostask ends the request on that ack and so shows no "no answer" line.</summary>
    static void RequestAcks()
    {
        var r = new Rig(10);
        Session a = r.Client("Ann", false), b = r.Client("Bo", false);
        r.Until(() => a.Welcomed && b.Welcomed, 10); r.Step(2);
        var table = new Hostask();
        var ask = table.Ask("exit", "the exit", 0, 20, new Dictionary<string, string> { { "name", "Oleg's gate" } });
        a.SendGame("exit", ask);
        a.SendGame("exit", new Dictionary<string, string> { { "name", "untracked" } });
        r.Step(2);
        var aGot = r.Game[a].GameMessages.Where(x => x.Contains(":" + Hostask.AckTopic + ":")).ToList();
        var bGot = r.Game[b].GameMessages.Where(x => x.Contains(":" + Hostask.AckTopic + ":")).ToList();
        int handled = r.HG.GameMessages.FindIndex(x => x.Contains(":exit:") && x.Contains("req=")), acked = r.HG.GameMessages.Count;
        Check(aGot.Count == 1 && bGot.Count == 0 && handled >= 0, "#430 step 4: one req.ack, to the asker only, for the tracked request; none for the untracked one (" + aGot.Count + "/" + bGot.Count + ")");
        var ackValues = new Dictionary<string, string>();
        foreach (string kv in aGot[0].Substring(aGot[0].IndexOf(Hostask.AckTopic + ":") + Hostask.AckTopic.Length + 1).Split(',')) { int eq = kv.IndexOf('='); if (eq > 0) ackValues[kv.Substring(0, eq)] = kv.Substring(eq + 1); }
        var o = table.OnAnswer(ackValues);
        Check(o.Verdict == Hostask.Verdict.Taken && table.Count == 0 && table.Expire(100).Count == 0, "#430 step 4: the ack ends the pending request, so no 'no answer' line follows (" + o + ")");
        // audit 2026-12-08 R1: a handler that throws is answered as refused, so the asker is told instead of the request counting as done
        r.HG.ThrowOnTopic = "exit";
        var ask2 = table.Ask("exit", "the exit", 0, 20, new Dictionary<string, string> { { "name", "Oleg's gate" } });
        a.SendGame("exit", ask2);
        r.Step(2);
        r.HG.ThrowOnTopic = null;
        var aGot2 = r.Game[a].GameMessages.Where(x => x.Contains(":" + Hostask.AckTopic + ":")).ToList();
        var ackValues2 = new Dictionary<string, string>();
        if (aGot2.Count == 2) foreach (string kv in aGot2[1].Substring(aGot2[1].IndexOf(Hostask.AckTopic + ":") + Hostask.AckTopic.Length + 1).Split(',')) { int eq = kv.IndexOf('='); if (eq > 0) ackValues2[kv.Substring(0, eq)] = kv.Substring(eq + 1); }
        var o2 = table.OnAnswer(ackValues2);
        Check(aGot2.Count == 2 && o2.Verdict == Hostask.Verdict.Refused && (o2.Why ?? "") == Session.HandlerFailedWhy && table.Count == 0,
            "audit R1: a request whose host handler threw is answered as refused with a reason, not as done (" + aGot2.Count + ", " + o2 + ")");
        r.Stop();
    }

    /// <summary>#430: a story key that a request still waiting for the host will change is not compared meanwhile, so no
    /// save is asked for it; once nothing waits, the same difference asks for the host's save as before.</summary>
    static void PendingRequestSkip()
    {
        var r = new Rig(10);
        Session a = r.Client("Ann", false);
        r.Until(() => a.Welcomed, 10); r.Step(3);
        bool waiting = true;
        a.PendingRequestTouches = k => waiting && (k == "story.party" || k == "story.levels");
        r.HG.Digest["story.party"] = "main,linzi,harrim"; r.Game[a].Digest["story.party"] = "main,linzi";
        int asks = a.SaveAsks.Total;
        r.Step(30);
        Check(a.SaveAsks.Total == asks && a.PendingSkipped > 0, "#430: while a party pick waits for the host, story.party is not compared and no save is asked (" + a.PendingSkipped + " skipped, " + (a.SaveAsks.Total - asks) + " asks)");
        waiting = false;
        r.Until(() => a.SaveAsks.Total > asks, 40);
        Check(a.SaveAsks.Total > asks && a.SaveAsks.Summary().Contains("story.party"), "#430: once nothing waits, the same difference asks for the host's save (" + a.SaveAsks.Summary() + ")");
        r.Stop();
    }

    /// <summary>#37, the other way in: one stuck player's urgent ask while the host cannot save reaches only that player.</summary>
    static void StuckPlayer()
    {
        var r = new Rig(10);
        Session a = r.Client("Ann", false), b = r.Client("Bo", false);
        r.Until(() => a.Welcomed && b.Welcomed, 10); r.Step(3);
        r.H.MakeReadySaveNow(); r.Until(() => r.H.ReadySaveAt >= 0, 10); r.Step(2);
        r.HG.CanSave = false; r.HG.Quiet = false;
        foreach (RecoverFakeGame g in new[] { r.HG, r.Game[a], r.Game[b] }) g.Digest["units.dead"] = "wolf";
        r.Step(3);
        int loadsA = r.Game[a].Loads, loadsB = r.Game[b].Loads, beginsB = r.End[b].Got(MsgType.SaveBegin);
        a.SendResync(true, true);
        bool loaded = r.Until(() => r.Game[a].Loads > loadsA, 25); r.Step(3);
        Check(loaded && r.Game[a].LoadedBytes.SequenceEqual(File.ReadAllBytes(r.HG.LastCoopSavePath)), "#37 stuck player: their urgent ask is answered with the save kept ready once the wait is over (" + loaded + ")");
        Check(r.Game[b].Loads == loadsB && r.End[b].Got(MsgType.SaveBegin) == beginsB, "#37 stuck player: the other player is sent nothing and loads nothing (" + (r.Game[b].Loads - loadsB) + ")");
        r.Stop();
    }

    /// <summary>#342: a snapshot the host made before one the client already took (overtaken on the way) is dropped.
    /// The test plays the host by hand over an in-memory link.</summary>
    static void SnapshotOrder()
    {
        var g = new RecoverFakeGame("so-c"); g.Digest["area"] = "Oleg";
        var c = new Session(g);
        MemLink[] pair = MemLink.Pair(); MemLink host = pair[0];
        c.Join(pair[1], "C", "joining");
        for (int i = 0; i < 10; i++) c.Update(0.05f);
        host.Send(1, Protocol.Encode(new Message { Type = MsgType.Welcome, PlayerId = 1, Text = "" }));
        for (int i = 0; i < 10; i++) c.Update(0.05f);
        Func<double, int, byte[]> snap = (t, x) => Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = "Oleg", HasClock = true, HostTime = t, Units = new List<UnitSnapshot> { new UnitSnapshot { UnitId = "u-amiri", X = x } } });
        int before = c.SnapshotsOutOfOrder;
        host.Send(1, snap(100, 1)); c.Update(0.05f);
        host.Send(1, snap(101, 2)); host.Send(1, snap(100.5, 3)); c.Update(0.05f);
        host.Send(1, snap(40, 4)); c.Update(0.05f);   // far back: a host that started again, taken
        Check(c.Welcomed && c.SnapshotsOutOfOrder == before + 1, "#342: a snapshot older than one already taken is dropped, one from a host whose clock started again is not (" + c.Welcomed + ", " + (c.SnapshotsOutOfOrder - before) + " dropped)");
        c.Stop();
    }

    /// <summary>#342: story detail the client did not ask for (or no longer waits for) is not applied: only an answer to
    /// its own repair.ask may change its story in place.</summary>
    static void UnaskedRepair()
    {
        var rh = new RepairFakeGame("ur-h"); var rc = new RepairFakeGame("ur-c");
        var sh = new Session(rh); var sc = new Session(rc);
        MemLink[] pair = MemLink.Pair();
        sh.StartHost(pair[0], "H", "hosting"); sc.Join(pair[1], "C", "joining");
        for (int i = 0; i < 200 && !sc.Welcomed; i++) { sh.Update(0.05f); sc.Update(0.05f); }
        for (int i = 0; i < 40; i++) { sh.Update(0.05f); sc.Update(0.05f); }
        string flag = rc.StoryFlag; int applied = sc.StoryRepairsApplied, applies = rc.Applies;
        sh.SendGame(Session.RepairDataTopic, new Dictionary<string, string> { { "keys", "story.flag" }, { "flag", "forged" } });
        for (int i = 0; i < 20; i++) { sh.Update(0.05f); sc.Update(0.05f); }
        Check(sc.Welcomed && sc.StoryRepairsApplied == applied && rc.Applies == applies && rc.StoryFlag == flag,
            "#342: story detail nobody asked for is ignored (" + sc.Welcomed + ", applied " + (sc.StoryRepairsApplied - applied) + ", flag " + rc.StoryFlag + ")");
        sh.Stop(); sc.Stop();
    }

    /// <summary>#342: the host answers a player's asks for a save at most once per ResyncCooldownSeconds (10 s), whatever the
    /// client sends: an urgent ask skips the client's own guard, so only the host's limit stands between it and a save per ask.</summary>
    static void ResyncCooldown()
    {
        var r = new Rig(10);
        Session a = r.Client("Ann", false);
        r.Until(() => a.Welcomed, 10); r.Step(3);
        int asks = r.H.StoryResyncs;
        Func<int> said = () => r.HG.Logs.Count(l => l == "Ann asked for a fresh save");
        int saidBefore = said();
        a.SendResync(true, true); r.Step(0.5); a.SendResync(true, true); r.Step(0.5); a.SendResync(true, true); r.Step(1);
        Check(r.H.StoryResyncs == asks + 1 && said() == saidBefore + 1, "#342: three urgent asks within 2 s: the host answers the first only (" + (r.H.StoryResyncs - asks) + " answered)");
        r.Step(10);
        a.SendResync(true, true); r.Step(1);
        Check(r.H.StoryResyncs == asks + 2 && said() == saidBefore + 2, "#342: an ask after the 10 s limit is answered again (" + (r.H.StoryResyncs - asks) + " answered)");
        r.Stop();
    }
}

/// <summary>Thread "recover": sync light, catch-up before a reload, difference reports, the save kept ready. Ports 12160-12179.</summary>
static class RecoverTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) failed++; }
    static double Clock;
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { Clock += 0.25; foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { Clock += 0.25; foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }

    public static int Run() {
        BulkChecks();
        Flows(12160, 0, 0, 0, "");
        Flows(12164, 0.150, 0.050, 0.05, "[lag 150+-50 ms, 5% loss] ");
        ReadySave(12168);
        failed += JoinSaveTest.Run();
        Console.WriteLine(failed == 0 ? "RECOVER ALL PASSED" : "RECOVER " + failed + " FAILED");
        return failed;
    }

    static void BulkChecks()
    {
        var values = new Dictionary<string, string>();
        for (int i = 0; i < 9000; i++) values["k" + i] = "value " + i;
        values["big"] = RecoverFakeGame.Big;
        values["empty"] = "";
        var parts = Bulk.Split(values, "7", 50000, 4000);
        bool small = parts.All(p => p.Count <= 4000 && p.Sum(kv => System.Text.Encoding.UTF8.GetByteCount(kv.Key) + System.Text.Encoding.UTF8.GetByteCount(kv.Value)) <= 60000);
        Check(parts.Count >= 4 && small, "bulk: a big set is cut into parts of at most 4000 values and about 50 KB (" + parts.Count + " parts)");
        var asm = new Bulk.Assembler();
        Dictionary<string, string> whole = null;
        int early = 0;
        foreach (var p in Enumerable.Reverse(parts)) { whole = asm.Add("1|t", Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Game, Text = "t", Values = p })).Values, 0); if (whole == null) early++; }
        Check(early == parts.Count - 1 && whole != null && whole.Count == values.Count && values.All(kv => whole.ContainsKey(kv.Key) && whole[kv.Key] == kv.Value), "bulk: the parts, in any order and through the wire format, give back exactly the same values (a 300 KB value with an emoji included)");
        var plain = new Dictionary<string, string> { { "a", "1" } };
        Check(asm.Add("1|t", plain, 0) == plain, "bulk: a message that is not a part passes straight through");
        var one = Bulk.Split(new Dictionary<string, string> { { "x", "1" } }, "8", 50000, 4000);
        Check(one.Count == 1 && asm.Add("1|t", one[0], 0)["x"] == "1", "bulk: a small set is one part");
        var two = Bulk.Split(values, "9", 50000, 4000);
        asm.Add("1|t", two[0], 0);
        Check(asm.Add("1|t", two[1], 500) == null, "bulk: an incomplete set is never handed on, and is forgotten after two minutes");

        var host = new Dictionary<string, string> { { "gold", "100" }, { "party.A.pos", "1,1" }, { "info.x", "1" }, { "story.flag", "a" } };
        var here = new Dictionary<string, string> { { "gold", "90" }, { "party.A.pos", "2,1" }, { "info.x", "2" }, { "only.here", "1" } };
        var diffs = Session.DigestDifferences(host, here);
        Check(diffs.Count == 3 && diffs.Contains("gold: host=100 here=90") && diffs.Contains("story.flag: host=a here=(none)") && diffs.Contains("only.here: host=(none) here=1"), "differences are counted like the state check (positions within reach and report-only values left out): " + string.Join("; ", diffs.ToArray()));
        string text = Session.DiffReportText("tester", "a test", host, here, "host", "here", 0.123, "State check: 3 differ", new[] { "Co-op: line one" }, "");
        Check(text.Contains("Reason: a test") && text.Contains("Round trip: 123 ms") && text.Contains("Values that differ (3)") && text.Contains("  gold: host=100 here=90") && text.Contains("info.x: host=1 here=2")
            && text.Contains("State summary, host (4 values)") && text.Contains("  only.here = 1") && text.Contains("  Co-op: line one"), "a difference report has the reason, round trip, differing keys, both summaries and the recent log");
    }

    static void Flows(int port, double lat, double jit, double loss, string tag)
    {
        var hg = new RecoverFakeGame("rc-host" + port); var cg = new RecoverFakeGame("rc-c" + port);
        var host = new Session(hg); var c = new Session(cg);
        if (lat > 0) { int seed = port; host.WrapTransport = t => new LagTransport(t, lat, jit, loss, () => Clock, seed); c.WrapTransport = t => new LagTransport(t, lat, jit, loss, () => Clock, seed + 1); }
        host.ReadySaveMinutes = 0; c.AutoCatchUpGapSeconds = 0;
        host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
        Until(() => c.Welcomed, 20, host, c);
        // With the round-trip work the first state check can already be in by the time the welcome is seen.
        Check((c.SyncLight.Level == 2 && c.SyncLight.Text.Contains("no state check yet")) || (c.SyncLight.Level == 1 && c.SyncLight.Text.Contains("in step")),
            tag + "light: yellow until the first state check, then green (" + c.SyncLight.Text + ")");
        Fast(12, host, c);
        Check(c.SyncLight.Level == 1 && c.SyncLight.Text.StartsWith("Co-op client") && c.SyncLight.Text.EndsWith("in step"), tag + "light: green and 'in step' on the client (" + c.SyncLight.Text + ")");
        Check(host.SyncLight.Level == 1 && host.SyncLight.Text.Contains("1 joined") && host.SyncLight.Text.EndsWith("in step"), tag + "light: green on the host, with the number of players (" + host.SyncLight.Text + ")");
        Check(new Session(new FakeGame("rc-off")).SyncLight.Level == 0, tag + "light: nothing to show offline");

        // a. a non-story value that live corrections do not mend: caught up automatically, no save
        int loads = cg.Loads, saves = hg.SavesStarted;
        hg.Digest["units.dead"] = "3"; cg.Digest["units.dead"] = "5";
        cg.Fighting = true; Fast(25, host, c);
        Check(c.CatchUpsAsked == 0, tag + "no automatic catch-up while the party is fighting");
        cg.Fighting = false;
        Until(() => c.CatchUpsFixed == 1, 40, host, c);
        Check(c.CatchUpsAsked == 1 && hg.PackagesGiven == 1 && cg.PackagesApplied == 1 && c.CatchUpsFixed == 1 && cg.Digest["units.dead"] == "3", tag + "a value that differs in 3 checks in a row is caught up from the host's state package (" + c.LastCatchUp + ")");
        Check(cg.BigSeen == RecoverFakeGame.Big && cg.HadBelongings, tag + "the package arrives whole although it needs several messages");
        Check(cg.Loads == loads && hg.SavesStarted == saves && c.LastStateCheck.StartsWith("State check: in step"), tag + "and no save was made or loaded (" + c.LastStateCheck + ")");
        Check(cg.Reports.Count == 1 && hg.Reports.Count == 1 && File.ReadAllText(cg.Reports[0]).Contains("units.dead: host=3 here=5") && File.ReadAllText(hg.Reports[0]).Contains("units.dead: host=3 here=5")
            && Path.GetFileName(cg.Reports[0]).StartsWith("diff-") && File.ReadAllText(hg.Reports[0]).Contains("Cleo reported"), tag + "after two failed checks in a row both copies wrote a difference report (" + cg.Reports.Count + "/" + hg.Reports.Count + ")");
        Check(cg.Logs.Any(l => l.StartsWith("Co-op: in step with the host again after catching up")), tag + "the client says it is in step again without a reload");

        // b. the same, but the catch-up cannot mend it: said so, still no reload by itself
        cg.StubbornCatchUp = true; cg.Digest["units.dead"] = "6";
        Until(() => cg.Logs.Any(l => l.Contains("not reloading by itself")), 50, host, c);
        Check(cg.Logs.Any(l => l.Contains("catching up did not put this copy in step") && l.Contains("not reloading by itself")) && cg.Loads == loads && c.CatchUpFallbacks == 0, tag + "a catch-up that does not help is reported, and the automatic path never loads a save");
        c.AutoCatchUpGapSeconds = 120;
        Until(() => c.CatchUpState == "idle", 30, host, c);
        Fast(6, host, c);
        Check(c.SyncLight.Level == 3 && c.SyncLight.Text.Contains("1 difference"), tag + "light: red while the same value keeps differing (" + c.SyncLight.Text + ")");
        Check(host.SyncLight.Level == 3 && host.SyncLight.Text.Contains("Cleo"), tag + "light: the host sees it too (" + host.SyncLight.Text + ")");

        // c. the button with a difference the catch-up cannot mend: catch-up first, then the host's save
        c.AutoCatchUp = false; Until(() => c.CatchUpState == "idle", 30, host, c);
        int asked = c.CatchUpsAsked, resyncs = host.StoryResyncs;
        c.RequestResync();
        Check(c.CatchUpState == "asked" && c.SaveNotice.StartsWith("Catching up"), tag + "the button asks for the host's state first (" + c.SaveNotice + ")");
        Until(() => cg.Loads > loads, 60, host, c);
        Check(c.CatchUpsAsked == asked + 1 && c.CatchUpFallbacks == 1 && host.StoryResyncs == resyncs + 1 && cg.Loads == loads + 1, tag + "and loads the host's save when that was not enough (" + c.CatchUpFallbacks + " fallback, " + (cg.Loads - loads) + " load)");
        cg.StubbornCatchUp = false; cg.Digest["units.dead"] = "3";
        Fast(25, host, c);

        // d. the button when the catch-up is enough: no save
        loads = cg.Loads; saves = hg.SavesStarted; resyncs = host.StoryResyncs;
        cg.Digest["gold.extra"] = "1";
        Fast(6, host, c);
        c.RequestResync();
        Until(() => c.CatchUpState == "idle", 30, host, c);
        Fast(15, host, c);
        Check(c.CatchUpsFixed == 2 && cg.Loads == loads && hg.SavesStarted == saves && host.StoryResyncs == resyncs && c.SaveNotice == "Caught up with the host without a reload.", tag + "the button settles a difference without a save when the catch-up mends it (" + c.SaveNotice + ")");

        // e. a story difference: the package carries the story detail for the differing key
        cg.StoryFlag = "behind"; c.AutoCatchUp = false; c.RepairInPlace = false; c.AutoLoadSaves = false;
        Fast(6, host, c);
        c.RequestResync();
        Until(() => c.CatchUpState == "idle", 30, host, c);
        Check(cg.StoryFlag == hg.StoryFlag, tag + "a story key named in the ask is corrected from the package too");
        c.AutoLoadSaves = true; c.RepairInPlace = true;
        Fast(12, host, c);

        // f. host refuses (in a conversation): straight on to the save
        int fallbacks = c.CatchUpFallbacks;
        hg.StoryBusy = true; c.RequestResync();
        Until(() => c.CatchUpState == "idle", 30, host, c);
        Check(c.CatchUpFallbacks == fallbacks + 1 && cg.Logs.Any(l => l.Contains("the host could not collect its state now")), tag + "a host that cannot collect its state now sends the client on to the save");
        hg.StoryBusy = false; Fast(30, host, c);

        // h. belongings not shared: the package does not share them either
        c.SyncBelongings = false; Check(c.CatchUpNow(), tag + "a catch-up can be asked for directly");
        Until(() => c.CatchUpState == "idle", 30, host, c);
        Check(!cg.HadBelongings && cg.PackagesApplied > 0, tag + "with belongings not shared, inventory, equipment and flags are left out of the catch-up");
        c.SyncBelongings = true; Fast(8, host, c);

        // g. a copy that cannot play on asks for the save directly
        asked = c.CatchUpsAsked; resyncs = host.StoryResyncs;
        c.RequestResync(true); Fast(3, host, c);
        Check(c.CatchUpsAsked == asked && host.StoryResyncs == resyncs + 1, tag + "a 'stuck' request skips the catch-up");
        host.Stop(); c.Stop();
    }

    static void ReadySave(int port)
    {
        var hg = new RecoverFakeGame("rs-host"); var cg = new RecoverFakeGame("rs-c");
        var host = new Session(hg); var c = new Session(cg);
        host.ReadySaveMinutes = 0.5;
        host.StartHost(port, "Hosty");
        Fast(40, host);
        Check(hg.SavesStarted == 0 && host.ReadySaveAt < 0, "ready save: none while nobody is joined");
        c.Join("127.0.0.1", port, "Cleo"); Until(() => c.Welcomed, 20, host, c);
        hg.Quiet = false; Fast(40, host, c);
        Check(hg.SavesStarted == 0, "ready save: none while the host is not in a quiet moment");
        hg.Quiet = true; Fast(3, host, c);
        Check(hg.SavesStarted == 1 && host.ReadySavesMade == 1 && host.ReadySaveAt >= 0 && cg.Loads == 0, "ready save: made at the next quiet moment once someone is joined, and not sent to anyone");
        Fast(20, host, c);
        Check(hg.SavesStarted == 1, "ready save: not again before the interval");

        int loads = cg.Loads;
        c.SendResync(); Fast(1.5, host, c);
        Check(host.ReadySavesSent == 1 && hg.SavesStarted == 1 && hg.Logs.Any(l => l.Contains("sending the one kept ready")), "ready save: a resync is answered with it at once, without a new save");
        Until(() => cg.Loads > loads, 20, host, c);
        Check(cg.Loads == loads + 1 && cg.LoadedBytes != null && cg.LoadedBytes.SequenceEqual(File.ReadAllBytes(hg.LastCoopSavePath)), "ready save: the client loads exactly that file");

        Fast(15, host, c);
        hg.StoryFlag = "moved on"; Fast(1, host, c);
        int saves = hg.SavesStarted; host.ReadySaveMinutes = 0.5;
        FeatureSwitches.Set(FeatureSwitches.ReadyOnce, false);   // Cleo has that save already: with "readyonce" a second ask gets a fresh one anyway (RearmTest); here the story check's own rule
        c.SendResync(); Until(() => hg.SavesStarted > saves, 15, host, c);
        FeatureSwitches.Set(FeatureSwitches.ReadyOnce, true);
        Check(hg.SavesStarted == saves + 1 && host.ReadySavesSent == 1 && hg.Logs.Any(l => l.Contains("kept ready is out of date") && l.Contains("story.flag")), "ready save: after a story change it is not used; a fresh save is made as before");
        Fast(10, host, c);
        Check(host.ReadySaveAt >= 0, "ready save: and that fresh save is the one kept ready from then on");
        host.Stop(); c.Stop();
    }
}
/// <summary>Refusals sent back to the asking player, and snapshot velocities (thread "feedback"). Ports 12140-12159.</summary>
static class FeedbackTest {
    static int failed;
    static string _tag = "";
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + _tag + what); if (!ok) failed++; }
    static double Clock;
    const float Dt = 0.05f;
    static void Run(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += Dt) { Clock += Dt; foreach (var x in s) x.Update(Dt); TW.Nap(1); } }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += Dt) { Clock += Dt; foreach (var x in s) x.Update(Dt); TW.Nap(1); } }
    static CommandMsg Move(string unit) { return new CommandMsg { UnitId = unit, Kind = CommandKind.Move, HasPoint = true, X = 1 }; }
    static int Refusals(FakeGame g) { return g.GameMessages.Count(m => m.Contains(Session.RefusedTopic)); }

    public static int Run() {
        Velocities();
        Flows(0, 0, 0, 12140, "");
        Flows(0.200, 0.080, 0.10, 12150, "[200+-80 ms, 10% loss] ");
        Console.WriteLine(failed == 0 ? "FEEDBACK ALL PASSED" : "FEEDBACK " + failed + " FAILED");
        return failed;
    }

    static void Velocities() {
        var units = new List<UnitSnapshot> {
            new UnitSnapshot { UnitId = "still", X = 1, Damage = 2 },
            new UnitSnapshot { UnitId = "walker", X = 5, HasBuffs = true, Buffs = new List<BuffSnapshot> { new BuffSnapshot { Guid = "haste", SecondsLeft = 3 } }, HasVelocity = true, VX = 1.5f, VZ = -4.25f },
            new UnitSnapshot { UnitId = "runner", HasVelocity = true, VX = -7, VZ = 0.5f } };
        byte[] data = Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = "Oleg", Units = units });
        var back = Protocol.Decode(data).Units;
        Check(back.Count == 3 && !back[0].HasVelocity && back[1].HasVelocity && back[1].VX == 1.5f && back[1].VZ == -4.25f && back[1].Buffs.Count == 1 && back[2].HasVelocity && back[2].VX == -7 && back[2].VZ == 0.5f,
            "snapshot velocities survive encode/decode, only for the units that have one");

        byte[] none = Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = "Oleg", Units = new List<UnitSnapshot> { new UnitSnapshot { UnitId = "a" }, new UnitSnapshot { UnitId = "b" } } });
        var nb = Protocol.Decode(none).Units;
        Check(nb.Count == 2 && nb.All(u => !u.HasVelocity), "nobody moving: no velocity block, and it decodes as before (an older host's snapshot reads the same)");
        byte[] plain = Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = "Oleg", Units = new List<UnitSnapshot> { new UnitSnapshot { UnitId = "a" } } });
        Check(data.Length > plain.Length && Protocol.Decode(data).Area == "Oleg", "the block only adds bytes at the end (older readers stop before it)");

        // Another optional trailing block in front (another thread's field): the velocity reader rewinds and leaves it alone.
        var other = plain.Concat(new byte[] { 0x54, 1, 2, 3, 4, 5, 6, 7, 8 }).ToArray();
        bool threw = false; List<UnitSnapshot> ob = null;
        try { ob = Protocol.Decode(other).Units; } catch { threw = true; }
        Check(!threw && ob.Count == 1 && !ob[0].HasVelocity, "an unknown trailing block is not mistaken for velocities");
        var bad = data.Take(data.Length - 12).Concat(BitConverter.GetBytes(99)).Concat(BitConverter.GetBytes(1f)).Concat(BitConverter.GetBytes(1f)).ToArray();
        threw = false; try { Protocol.Decode(bad); } catch (InvalidDataException) { threw = true; }
        Check(threw, "a velocity for a unit index that is not in the snapshot is rejected");
        // #342: a list longer than its cap is refused even when all its bytes are there (the cap bounds what a peer can make us read)
        Func<int, Message> withMods = k => { var h = new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = "Ann", Area = "Oleg" }; for (int i = 0; i < k; i++) h.Mods.Add("m" + i); return h; };
        bool atCap = Protocol.Decode(Protocol.Encode(withMods(500))).Mods.Count == 500, overCap = false;
        try { Protocol.Decode(Protocol.Encode(withMods(501))); } catch (InvalidDataException) { overCap = true; }
        Check(atCap && overCap, "#342: a Hello with 500 mods decodes, one with 501 is rejected (" + atCap + ", " + overCap + ")");
        var withIndex = Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Command, Command = new CommandMsg { UnitId = "u1", Kind = CommandKind.Ability, AbilityGuid = "g", Index = 7 } })).Command;
        Check(withIndex.Index == 7 && withIndex.AbilityGuid == "g", "#342: an order's index survives encode/decode (" + withIndex.Index + ")");
    }

    static void Flows(double lat, double jit, double loss, int port, string tag) {
        _tag = tag;
        int seed = port;
        Func<FakeGame, Session> make = g => { var s = new Session(g); if (lat > 0) { int my = seed++; s.WrapTransport = t => new LagTransport(t, lat, jit, loss, () => Clock, my); } return s; };
        var hg = new FakeGame("fb-host"); var ag = new FakeGame("fb-a"); var bg = new FakeGame("fb-b");
        var host = make(hg); host.AutoSendSaves = false; host.StartHost(port, "Hosty");
        var a = make(ag); a.Join("127.0.0.1", port, "Ann");
        var b = make(bg); b.Join("127.0.0.1", port, "Bob");
        Until(() => a.Welcomed && b.Welcomed, 15, host, a, b);
        host.Assign("u-amiri", a.LocalId); Run(2, host, a, b);
        Check(a.Welcomed && b.Welcomed && a.OwnerOf("u-amiri") == a.LocalId && !a.RefusalRecent && a.LastRefusal == "", "two players joined; Amiri is Ann's; no refusal yet");

        // the host's game layer refuses something Ann asked for
        var detail = new Dictionary<string, string> { { "unit", "u-amiri" }, { "kind", "Attack" }, { "target", "wolf" }, { "cancel", "1" } };
        Check(host.Refuse(a.LocalId, "the target is already dead", detail), "the host sends a refusal");
        Until(() => a.RefusalRecent, 5, host, a, b); Run(0.5, host, a, b);
        Check(a.RefusalRecent && a.LastRefusal == "the target is already dead" && a.RefusalsReceived == 1, "it reaches Ann, and her window can show it (" + a.LastRefusal + ")");
        string got = ag.GameMessages.FirstOrDefault(m => m.Contains(Session.RefusedTopic)) ?? "";
        Check(got.StartsWith("0:" + Session.RefusedTopic) && got.Contains("unit=u-amiri") && got.Contains("kind=Attack") && got.Contains("target=wolf") && got.Contains("cancel=1") && got.Contains("reason=the target is already dead"),
            "her game layer gets it with the order's details, to stop its own copy (" + got + ")");
        Check(Refusals(bg) == 0 && !b.RefusalRecent && Refusals(hg) == 0, "Bob and the host's own game layer do not get it");
        Check(ag.Logs.Any(l => l.StartsWith("Co-op: the host did not do what you asked: the target is already dead")) && hg.Logs.Any(l => l.StartsWith("Co-op: told Ann")), "one clear line in each log");

        // rate limits
        Check(!host.Refuse(a.LocalId, "the target is already dead", detail), "the same reason again at once is not sent");
        Check(host.Refuse(b.LocalId, "the target is already dead"), "but the same reason to another player is");
        int sent = 0;
        for (int i = 0; i < 8; i++) if (host.Refuse(a.LocalId, "reason " + i)) sent++;
        Check(sent == Session.RefusalsPerWindow - 1, "at most " + Session.RefusalsPerWindow + " refusals per player in " + Session.RefusalWindowSeconds + " s (" + (sent + 1) + " sent)");
        Check(!host.Refuse(Session.HostId, "x") && !a.Refuse(b.LocalId, "x"), "nothing is sent to the host itself, and clients cannot refuse");
        Run(Session.RefusalWindowSeconds + 0.5, host, a, b);
        Check(host.Refuse(a.LocalId, "the target is already dead", detail), "after the window, the same reason can be sent again");
        Run(1, host, a, b);
        Check(Refusals(ag) == Session.RefusalsPerWindow + 1 && Refusals(bg) == 1, "the players got exactly what was sent (" + Refusals(ag) + " and " + Refusals(bg) + ")");

        // an order for a character that is no longer theirs: the host refuses it by name
        host.Assign("u-amiri", Session.HostId);           // Ann has not heard of it yet when she clicks
        int before = hg.Executed.Count;
        Check(a.OnLocalCommand("u-amiri", Move("u-amiri")), "Ann's copy still lets her order Amiri (the new owner is not known there yet)");
        Until(() => a.LastRefusal.StartsWith("not your character"), 5, host, a, b);
        Check(hg.Executed.Count == before && a.LastRefusal == "not your character: Amiri is controlled by Hosty", "the host ignores the order and tells her why (" + a.LastRefusal + ")");
        got = ag.GameMessages.LastOrDefault(m => m.Contains(Session.RefusedTopic)) ?? "";
        Check(got.Contains("unit=u-amiri") && got.Contains("kind=Move") && !got.Contains("cancel=1"), "with the order's details, and no cancel (a move is harmless; the corrections settle it)");
        Run(Session.RefusalShowSeconds + 1, host, a, b);
        Check(!a.RefusalRecent && a.LastRefusal != "", "after " + Session.RefusalShowSeconds + " s the window stops showing it");

        // a message without a reason is not passed on; leaving clears it
        Check(host.SendGameTo(a.LocalId, Session.RefusedTopic, new Dictionary<string, string> { { "kind", "x" } }) && !host.SendGameTo(99, "x", null), "SendGameTo reaches one connected player only");
        int count = Refusals(ag);
        Run(1, host, a, b);
        Check(Refusals(ag) == count, "a refusal without a reason does not reach the game layer");
        a.Stop();
        Check(a.LastRefusal == "" && !a.RefusalRecent, "leaving clears the refusal");
        host.Stop(); b.Stop();
        _tag = "";
    }
}

/// <summary>Session phases (thread "phases"): the transition table, the past phase bugs as checks, plain and under lag. Ports 12380-12399.</summary>
static class PhaseTest {
    static int failed;
    static string _tag = "";
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[phases] " + _tag + what); if (!ok) failed++; }
    static double Clock;
    const float Dt = 0.05f;
    static void Run(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += Dt) { Clock += Dt; foreach (var x in s) x.Update(Dt); TW.Nap(1); } }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += Dt) { Clock += Dt; foreach (var x in s) x.Update(Dt); TW.Nap(1); } }
    /// <summary>Like Until, and says whether bad() was ever true on the way.</summary>
    static bool UntilEver(Func<bool> done, Func<bool> bad, double seconds, params Session[] s) { bool seen = false; for (double t = 0; t < seconds && !done(); t += Dt) { Clock += Dt; foreach (var x in s) x.Update(Dt); TW.Nap(1); seen |= bad(); } return seen; }
    static CommandMsg Move(string unit) { return new CommandMsg { UnitId = unit, Kind = CommandKind.Move, HasPoint = true, X = 1 }; }
    static Func<ITransport, ITransport> Lag(double lat, double jit, double loss, int seed) { if (lat <= 0) return null; return t => new LagTransport(t, lat, jit, loss, () => Clock, seed); }
    static string Seq(List<SessionPhase> l) { return string.Join(" > ", l.Select(p => p.ToString()).ToArray()); }

    public static int Run() {
        // Every flow of the suites before this one ran through the phase table: none of them made an impossible change.
        Check(PhaseMachine.TotalImpossible == 0 && PhaseMachine.TotalWarnings == 0,
            "the flows of all earlier suites made no impossible phase change and broke no phase rule (" + PhaseMachine.TotalImpossible + " impossible, " + PhaseMachine.TotalWarnings + " warnings" + (PhaseMachine.FirstProblems.Count > 0 ? ": " + string.Join(" | ", PhaseMachine.FirstProblems.ToArray()) : "") + ")");
        Console.WriteLine("phase changes seen in the earlier suites: " + string.Join("; ", PhaseMachine.SeenChanges.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + " x" + kv.Value).ToArray()));
        int impossibleBefore = PhaseMachine.TotalImpossible, warningsBefore = PhaseMachine.TotalWarnings;
        Table();
        int deliberate = PhaseMachine.TotalImpossible - impossibleBefore;
        impossibleBefore = PhaseMachine.TotalImpossible;
        Joining(12380, 0, 0, 0, "");
        Joining(12384, 0.2, 0.08, 0.10, "[200+-80 ms, 10% loss] ");
        NotLetInYet(12388);
        Reconnecting(12390, 0, 0, 0, "");
        Reconnecting(12392, 0.2, 0.08, 0.10, "[200+-80 ms, 10% loss] ");
        _tag = "";
        Check(PhaseMachine.TotalImpossible == impossibleBefore && PhaseMachine.TotalWarnings == warningsBefore,
            "the phase flows made no impossible change and broke no phase rule (" + (PhaseMachine.TotalImpossible - impossibleBefore) + " impossible, " + (PhaseMachine.TotalWarnings - warningsBefore) + " warnings; " + deliberate + " made on purpose by the table checks" + (PhaseMachine.FirstProblems.Count > 0 ? ": " + string.Join(" | ", PhaseMachine.FirstProblems.ToArray()) : "") + ")");
        Console.WriteLine(failed == 0 ? "PHASES ALL PASSED" : "PHASES " + failed + " FAILED");
        return failed;
    }

    static void Table() {
        Func<SessionPhase, SessionPhase, bool> c = (a, b) => PhaseRules.Allowed(a, b, false);
        Func<SessionPhase, SessionPhase, bool> h = (a, b) => PhaseRules.Allowed(a, b, true);
        Check(c(SessionPhase.Offline, SessionPhase.Connecting) && c(SessionPhase.Connecting, SessionPhase.AwaitingWelcome) && c(SessionPhase.AwaitingWelcome, SessionPhase.AtMenuWaitingForSave)
            && c(SessionPhase.AtMenuWaitingForSave, SessionPhase.ReceivingSave) && c(SessionPhase.ReceivingSave, SessionPhase.LoadingHostSave) && c(SessionPhase.LoadingHostSave, SessionPhase.Settling)
            && c(SessionPhase.Settling, SessionPhase.InStep) && c(SessionPhase.InStep, SessionPhase.StoryBusy) && c(SessionPhase.InStep, SessionPhase.Leaving) && c(SessionPhase.Leaving, SessionPhase.Offline),
            "table: the usual way in (connect, let in, save, load, settle, play) and out (leave) is allowed");
        // a message sent before the welcome was lost: nothing may be received or asked for before the host lets the player in
        Check(!c(SessionPhase.AwaitingWelcome, SessionPhase.ReceivingSave) && !c(SessionPhase.AwaitingWelcome, SessionPhase.Resyncing) && !c(SessionPhase.Connecting, SessionPhase.InStep) && !c(SessionPhase.Offline, SessionPhase.InStep),
            "table: before the welcome nothing is received or asked for, and nobody plays along without being let in");
        Check(PhaseRules.IsJoining(SessionPhase.AwaitingWelcome) && PhaseRules.IsJoining(SessionPhase.Connecting) && PhaseRules.IsJoining(SessionPhase.Reconnecting) && !PhaseRules.IsJoined(SessionPhase.AwaitingWelcome),
            "table: connecting, waiting for the welcome and reconnecting count as still joining (orders run locally then, nothing is sent)");
        // a stale save run or a reset of the settle clock would show as these
        Check(!c(SessionPhase.InStep, SessionPhase.LoadingHostSave) && !c(SessionPhase.AtMenuWaitingForSave, SessionPhase.LoadingHostSave) && !c(SessionPhase.InStep, SessionPhase.Settling) && !c(SessionPhase.AtMenuWaitingForSave, SessionPhase.InStep),
            "table: a load only follows a received save; settling only follows coming into the game; arriving always settles first");
        Check(!c(SessionPhase.InStep, SessionPhase.Offline) && !c(SessionPhase.InStep, SessionPhase.AwaitingWelcome) && c(SessionPhase.Leaving, SessionPhase.Reconnecting) && c(SessionPhase.Reconnecting, SessionPhase.Offline) && !c(SessionPhase.Leaving, SessionPhase.InStep),
            "table: a session ends only through Leaving; reconnecting ends in Offline or in the game");
        Check(h(SessionPhase.Offline, SessionPhase.Joining) && h(SessionPhase.Joining, SessionPhase.SendingSave) && h(SessionPhase.SendingSave, SessionPhase.PlayerLoading) && h(SessionPhase.PlayerLoading, SessionPhase.Settling)
            && !h(SessionPhase.InStep, SessionPhase.Joining) && !h(SessionPhase.Joining, SessionPhase.PlayerLoading) && !h(SessionPhase.Leaving, SessionPhase.InStep) && !h(SessionPhase.InStep, SessionPhase.Offline),
            "table, host's view: join, save sent, loading, back; joining happens once, and a player who left is gone");
        Check(PhaseRules.IsPlayerBusyLoading(SessionPhase.Joining) && PhaseRules.IsPlayerBusyLoading(SessionPhase.SendingSave) && PhaseRules.IsPlayerBusyLoading(SessionPhase.PlayerLoading) && !PhaseRules.IsPlayerBusyLoading(SessionPhase.InStep) && !PhaseRules.IsPlayerBusyLoading(SessionPhase.StoryBusy),
            "table: the test bot waits while a player joins, is sent a save or loads, not while they play");
        SessionPhase parsed;
        Check(PhaseRules.TryParse("instep", out parsed) && parsed == SessionPhase.InStep && !PhaseRules.TryParse("dancing", out parsed) && !PhaseRules.TryParse("", out parsed), "table: phase names are read in any letter case; unknown ones are refused");

        // one change method: logs, counts, keeps the impossible ones, rate-limits
        var lines = new List<string>();
        var gate = new PhaseLogGate();
        var m = new PhaseMachine("", false, lines.Add, gate, 0);
        m.Move(SessionPhase.Connecting, "test", 0); m.Move(SessionPhase.AwaitingWelcome, "test", 0.1); m.Move(SessionPhase.InStep, "let in", 0.2);
        Check(lines.Count == 3 && lines[2] == "Co-op: phase: AwaitingWelcome -> InStep (let in)" && m.Changes == 3 && m.Impossible == 0 && !m.Move(SessionPhase.InStep, "again", 0.3),
            "machine: each change is one line 'phase: A -> B (why)'; staying in a phase is no change (" + (lines.Count > 2 ? lines[2] : "") + ")");
        m.Move(SessionPhase.LoadingHostSave, "a load without a save", 0.4);
        Check(m.Impossible == 1 && m.Current == SessionPhase.LoadingHostSave && lines.Last().StartsWith("Co-op: phase warning: impossible change, phase: InStep -> LoadingHostSave") && m.History.Last().StartsWith("!"),
            "machine: an impossible change is made anyway, counted, logged as a warning and marked in the history (" + lines.Last() + ")");
        lines.Clear();
        for (int i = 0; i < 200; i++) m.Move(i % 2 == 0 ? SessionPhase.StoryBusy : SessionPhase.InStep, "flapping", 1 + i * 0.01);
        Check(lines.Count <= 3 && m.Changes == 204, "machine: 200 changes back and forth within two seconds write at most one line per kind of change (" + lines.Count + " lines for 3 kinds)");
        m.Move(SessionPhase.StoryBusy, "after a while", 20); m.Move(SessionPhase.InStep, "after a while", 20.1);
        Check(lines.Count >= 3 && lines.Any(l => l.Contains("more phase lines not shown")), "machine: the next line after a quiet spell says how many were not shown (" + lines.Last() + ")");
        var other = new PhaseMachine("Ann", true, lines.Add, new PhaseLogGate(), 0);
        other.Move(SessionPhase.Joining, "joined", 0);
        Check(lines.Last() == "Co-op: phase of Ann: Offline -> Joining (joined)", "machine: the host's view of a player names the player (" + lines.Last() + ")");
    }

    /// <summary>
    /// A newcomer at the menu while the host cannot save, through to playing; then a resync asked for with the button
    /// while the story moves on; then a long loading screen. Past bugs: a host loading into combat while its client sat
    /// at the menu with nothing in the log; a newcomer waiting while the host could not save; the bot stepping during a
    /// loading screen; a pause race on arrival; one save asked for twice.
    /// </summary>
    static void Joining(int port, double lat, double jit, double loss, string tag) {
        _tag = tag;
        var hg = new FakeGame("ph-host" + port); var cg = new FakeGame("ph-c" + port);
        File.WriteAllBytes(Path.Combine(hg.SaveFolder, "Manual_1.zks"), new byte[] { 1, 2, 3, 4, 5 });
        hg.CanSave = false;            // a fight: the game refuses to save
        hg.Paused = true;              // and the host has paused it
        cg.InGame = false;             // the newcomer is at the main menu
        cg.OnLoad = () => { cg.InGame = true; cg.AreaId = hg.AreaId; cg.StoryFlag = hg.StoryFlag; };
        var host = new Session(hg) { WrapTransport = Lag(lat, jit, loss, port) };
        var c = new Session(cg) { WrapTransport = Lag(lat, jit, loss, port + 1) };
        var mine = new List<SessionPhase>(); var view = new List<SessionPhase>();
        c.PhaseChanged = (who, from, to, why) => { if (who == -1) mine.Add(to); };
        host.PhaseChanged = (who, from, to, why) => { if (who > 0) view.Add(to); };
        host.StartHost(port, "Hosty");
        Check(host.Phase == SessionPhase.Hosting && host.PlayerPhases.Count == 0, "the host's own phase is Hosting (" + host.PhaseSummary() + ")");
        c.Join("127.0.0.1", port, "Cleo");
        Check(c.Phase == SessionPhase.Connecting, "joining starts in Connecting");
        Until(() => c.Welcomed, 15, host, c); Run(2, host, c);
        Check(c.Phase == SessionPhase.AtMenuWaitingForSave && host.PlayerPhase(c.LocalId) == SessionPhase.Joining && host.AnyPlayerBusyLoading,
            "a newcomer at the menu: AtMenuWaitingForSave here, Joining in the host's view (" + c.Phase + ", " + host.PhaseSummary() + ")");
        Check(cg.Logs.Any(l => l == "Co-op: phase: AwaitingWelcome -> AtMenuWaitingForSave (not in a game (main menu or loading screen); waiting for the host's save)")
            && hg.Logs.Any(l => l.StartsWith("Co-op: phase of Cleo: Offline -> Joining")),
            "both logs say so (it used to sit at the menu with nothing in the log)");
        Check(host.SyncLight.Level == 2 && host.SyncLight.Text.Contains("Cleo loading") && TestBot.PhaseAction(new[] { "phase", "InStep" }, host).StartsWith("fail"),
            "the host's light shows the newcomer as loading; the bot's 'phase InStep' fails (" + host.SyncLight.Text + ")");

        // The host cannot save; after ten seconds it sends the newest save there is. The bot must wait all along.
        bool steppable = UntilEver(() => c.Phase == SessionPhase.Settling || c.Phase == SessionPhase.InStep, () => !host.AnyPlayerBusyLoading && !host.HandoffPending && c.Phase != SessionPhase.Settling && c.Phase != SessionPhase.InStep, 60, host, c);
        Check(c.Phase == SessionPhase.Settling && cg.Loads == 1 && hg.Logs.Any(l => l.Contains("sending an existing save so the newcomer need not wait")),
            "the newcomer got the newest existing save while the host could not save, loaded it and arrived (" + c.Phase + ", " + cg.Loads + " load)");
        Check(!steppable, "the host's view never let the bot step while the newcomer was without a save, being sent one or loading");
        int a = mine.IndexOf(SessionPhase.AtMenuWaitingForSave), r = mine.IndexOf(SessionPhase.ReceivingSave), l2 = mine.IndexOf(SessionPhase.LoadingHostSave), st = mine.IndexOf(SessionPhase.Settling);
        Check(mine.Take(2).SequenceEqual(new[] { SessionPhase.Connecting, SessionPhase.AwaitingWelcome }) && a >= 0 && a < r && r < l2 && l2 < st,
            "the client passed Connecting > AwaitingWelcome > AtMenuWaitingForSave > ReceivingSave > LoadingHostSave > Settling (" + Seq(mine) + ")");
        Check(view.First() == SessionPhase.Joining && (view.Contains(SessionPhase.SendingSave) || view.Contains(SessionPhase.PlayerLoading)),
            "the host's view passed Joining, then a save on its way or loading (" + Seq(view) + ")");
        Check(cg.Paused && hg.Paused, "on arrival the newcomer takes the host's pause and does not push its own (both paused)");
        Until(() => c.Phase == SessionPhase.InStep && host.PlayerPhase(c.LocalId) == SessionPhase.InStep, 40, host, c);
        Check(c.Phase == SessionPhase.InStep && host.PlayerPhase(c.LocalId) == SessionPhase.InStep && !host.AnyPlayerBusyLoading && TestBot.PhaseAction(new[] { "phase", "InStep" }, host).StartsWith("ok") && TestBot.PhaseAction(new[] { "phase", "instep" }, c).StartsWith("ok"),
            "after settling both sides say InStep, and the bot's 'phase InStep' passes on both (" + host.PhaseSummary() + " | " + c.PhaseSummary() + ")");
        Check(c.PlayerPhase(Session.HostId) == SessionPhase.Hosting && c.PlayerPhase(c.LocalId) == SessionPhase.InStep && host.PlayerPhase(Session.HostId) == SessionPhase.Hosting, "each side can ask for the other's phase");
        hg.Paused = false; cg.Paused = false; Run(2, host, c);

        // One save asked for twice: the player asks with the button; the story moves on while the host cannot save.
        int asked = hg.Logs.Count(x => x.EndsWith("asked for a fresh save"));
        Func<int> autoAsks = () => cg.Logs.Count(x => x.StartsWith("Story state differs from the host's; asking for its save"));
        int autoBefore = autoAsks();
        c.SendResync();
        Check(c.Phase == SessionPhase.Resyncing && c.SyncLight.Text.EndsWith("waiting for the host's save"), "a resync asked for with the button: Resyncing (" + c.SyncLight.Text + ")");
        hg.StoryFlag = "moved on";
        Run(35, host, c);
        Check(autoAsks() == autoBefore && hg.Logs.Count(x => x.EndsWith("asked for a fresh save")) == asked + 1 && c.Phase == SessionPhase.Resyncing,
            "while it waits, the story difference does not ask for the same save again (fixed: it asked a second time) (" + (autoAsks() - autoBefore) + " more asked by the client, " + (hg.Logs.Count(x => x.EndsWith("asked for a fresh save")) - asked) + " heard by the host)");
        hg.CanSave = true;
        Until(() => cg.Loads == 2 && c.Phase == SessionPhase.InStep, 90, host, c);
        Check(cg.Loads == 2 && cg.StoryFlag == "moved on" && c.Phase == SessionPhase.InStep && hg.Logs.Count(x => x.EndsWith("asked for a fresh save")) == asked + 1,
            "the one save came, was loaded once, and the client is in step again (" + cg.Loads + " loads, " + c.Phase + ")");

        // A long loading screen that the host is not waiting for (no save due): the keep-alive still says so.
        cg.InGame = false;
        Until(() => host.PlayerPhase(c.LocalId) == SessionPhase.PlayerLoading, 10, host, c);
        Check(host.PlayerPhase(c.LocalId) == SessionPhase.PlayerLoading && host.AnyPlayerBusyLoading && !host.HandoffPending,
            "a player in a loading screen the host did not cause: PlayerLoading, and the bot waits although no save is pending (" + host.PhaseSummary() + ")");
        cg.InGame = true;
        Until(() => host.PlayerPhase(c.LocalId) == SessionPhase.InStep, 40, host, c);
        Check(host.PlayerPhase(c.LocalId) == SessionPhase.InStep && mine.Last() == SessionPhase.InStep, "back from it, through Settling, to InStep (" + Seq(mine.Skip(Math.Max(0, mine.Count - 3)).ToList()) + ")");
        Check(c.ImpossiblePhaseChanges == 0 && host.ImpossiblePhaseChanges == 0 && c.PhaseWarnings == 0 && host.PhaseWarnings == 0 && c.PhaseChanges > 8,
            "no impossible change and no broken phase rule on either side (" + c.PhaseSummary() + ")");

        // Stopping from the middle of things ends in Offline on both sides (camping flags were once left set).
        int id = c.LocalId;
        c.Stop();
        Check(c.Phase == SessionPhase.Offline && mine[mine.Count - 2] == SessionPhase.Leaving && !c.HostDecidesOutcomes && c.SyncLight.Level == 0, "the client stops through Leaving to Offline");
        Until(() => host.PlayerPhases.Count == 0, 10, host);
        Check(host.PlayerPhases.Count == 0 && view.Last() == SessionPhase.Leaving && host.PlayerPhase(id) == SessionPhase.Offline, "the host's view of the player ends in Leaving and is dropped (" + Seq(view) + ")");
        host.Stop();
        Check(host.Phase == SessionPhase.Offline && host.ImpossiblePhaseChanges == 0, "the host stops to Offline");
    }

    /// <summary>A host that never lets the player in. Past bug: a still-joining client was blocked from talking, potions, exits.</summary>
    static void NotLetInYet(int port) {
        _tag = "";
        var silent = new Transport(); silent.Listen(port);
        var cg = new FakeGame("ph-quiet"); var c = new Session(cg);
        c.Join("127.0.0.1", port, "Dana");
        Until(() => c.Phase == SessionPhase.AwaitingWelcome, 5, c);
        int seen = 0; NetEvent e;
        for (int i = 0; i < 50; i++) { silent.Poll(); while (silent.TryDequeue(out e)) if (e.Kind == NetEventKind.Data) seen++; c.Update(Dt); TW.Nap(2); }
        Check(c.Phase == SessionPhase.AwaitingWelcome && seen == 1, "connected but not let in: AwaitingWelcome, and only the hello went out (" + seen + " messages)");
        Check(c.OnLocalCommand("u-amiri", Move("u-amiri")) && c.OnLocalCommand("u-amiri", null) && !c.HostDecidesOutcomes,
            "a still-joining client is not blocked: its orders and actions run here, and its own game decides outcomes");
        c.SendGame("dialog.answer", new Dictionary<string, string> { { "x", "1" } }); c.SendBot("hello");
        for (int i = 0; i < 50; i++) { silent.Poll(); while (silent.TryDequeue(out e)) if (e.Kind == NetEventKind.Data) seen++; c.Update(Dt); TW.Nap(2); }
        Check(seen == 1 && c.SyncLight.Text == "Co-op: joining..." && TestBot.PhaseAction(new[] { "phase", "AwaitingWelcome" }, c).StartsWith("ok"),
            "nothing is sent to a host that has not let the player in (a message then used to be lost); the light says joining (" + seen + ")");
        c.Stop(); silent.Dispose();
        Check(c.Phase == SessionPhase.Offline && c.ImpossiblePhaseChanges == 0 && c.PhaseWarnings == 0 && c.PhaseHistory.Count == 4,
            "stopping: AwaitingWelcome > Leaving > Offline (" + string.Join(" | ", c.PhaseHistory.ToArray()) + ")");
    }

    /// <summary>A host that vanishes. Past bug: a stale run file kept a copy trying to join for 15 minutes.</summary>
    static void Reconnecting(int port, double lat, double jit, double loss, string tag) {
        _tag = tag;
        var hg = new FakeGame("ph-rh" + port); var cg = new FakeGame("ph-rc" + port);
        var host = new Session(hg) { AutoSendSaves = false, WrapTransport = Lag(lat, jit, loss, port) };
        host.StartHost(port, "Hosty");
        MuteNet current = null;
        Func<ITransport> connect = () => { var t = new Transport(); t.Connect("127.0.0.1", port); current = new MuteNet(t); return current; };
        var c = new Session(cg) { HostLostSeconds = 6, RejoinFirstSeconds = 1, RejoinEverySeconds = 3, RejoinForSeconds = 15, RejoinSlowEverySeconds = 0, RejoinAttemptSeconds = 4, WrapTransport = Lag(lat, jit, loss, port + 1) };
        c.Join(connect(), "Finn", "Connecting...", connect, "127.0.0.1:" + port);
        Until(() => c.Phase == SessionPhase.InStep, 20, host, c);
        Check(c.Phase == SessionPhase.InStep && host.PlayerPhase(c.LocalId) == SessionPhase.InStep, "already in the host's area: straight to InStep, no save (" + c.PhaseSummary() + ")");
        current.Muted = true; host.Stop();   // the host is gone and its goodbye never arrives
        Until(() => c.Phase == SessionPhase.Reconnecting, 20, c);
        Check(c.Phase == SessionPhase.Reconnecting && c.SyncLight.Level == 3 && !c.HostDecidesOutcomes, "silence: Reconnecting, red light, and this copy plays on its own (" + c.SyncLight.Text + ")");
        bool left = UntilEver(() => c.Phase == SessionPhase.Offline, () => c.Phase != SessionPhase.Reconnecting && c.Phase != SessionPhase.Offline, 40, c);
        Check(c.Phase == SessionPhase.Offline && !c.Rejoining && !left && c.RejoinAttempts >= 2,
            "reconnecting is given up after its time limit and ends in Offline, never anything else on the way (" + c.RejoinAttempts + " attempts)");
        Run(10, c);
        Check(c.Phase == SessionPhase.Offline && c.Mode == SessionMode.Offline && c.ImpossiblePhaseChanges == 0 && c.PhaseWarnings == 0,
            "and stays Offline: no endless joining (" + c.PhaseSummary() + ")");
        c.Stop();
    }
}

/// <summary>A fake game with a kingdom whose fingerprint has plain parts and parts only a save can carry (thread "kingdom").</summary>
class KingdomFakeGame : RepairFakeGame {
    public int Turn = 3, Bp = 50; public string Unrest = "Stable", KName = "Stolen Lands";
    public string Events = "2:aa", Regions = "1:rr", Leaders = "3:ll";
    public List<string> Finished = new List<string> { "e1", "e2", "e3" };
    public int KingdomApplied, KingdomRefused;
    public KingdomFakeGame(string n) : base(n) { Patchable.Add("story.kingdom"); }
    public string Print() { return "founded=True;turn=" + Turn + ";bp=" + Bp + ";unrest=" + Unrest + ";name#" + KName.GetHashCode().ToString("x") + ";resources=0;finished=" + Finished.Count + ";events=" + Events + ";regions=" + Regions + ";leaders=" + Leaders; }
    public void CopyFrom(KingdomFakeGame h) { Turn = h.Turn; Bp = h.Bp; Unrest = h.Unrest; KName = h.KName; Events = h.Events; Regions = h.Regions; Leaders = h.Leaders; Finished = new List<string>(h.Finished); }
    public override Dictionary<string, string> GetDigest() { var d = base.GetDigest(); d["story.kingdom"] = Print(); return d; }
}

/// <summary>Thread "kingdom": the rules for correcting story.kingdom in place, and the flow over the session. Ports 12410-12419.</summary>
static class KingdomTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) failed++; }
    static double Clock;
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.5) { Clock += 0.5; foreach (var x in s) x.Update(0.5f); TW.Nap(6); } }

    /// <summary>The game side of the flow, as GameBridge.RepairKingdom does it but on the fake kingdom.</summary>
    sealed class Game : KingdomFakeGame, IStoryRepair {
        public Game(string n) : base(n) { }
        public int IgnoreApplies;
        public new Dictionary<string, string> GetStoryDetail(ICollection<string> keys)
        {
            var d = base.GetStoryDetail(keys);
            if (!keys.Contains("story.kingdom")) return d;
            d["k.print"] = Print(); d["k.turn"] = Turn.ToString(); d["k.bp"] = Bp.ToString(); d["k.unrest"] = Unrest; d["k.name"] = KName;
            d["k.fin"] = Finished.Count.ToString(); for (int i = 0; i < Finished.Count; i++) d["k.fin." + i] = Finished[i];
            return d;
        }
        public new ICollection<string> ApplyStoryDetail(ICollection<string> keys, Dictionary<string, string> v)
        {
            var rest = keys.Where(k => k != "story.kingdom").ToList();
            var refused = rest.Count > 0 ? new List<string>(base.ApplyStoryDetail(rest, v)) : new List<string>();
            if (!keys.Contains("story.kingdom")) return refused;
            var host = new List<string>(); int n = int.Parse(v["k.fin"]); for (int i = 0; i < n; i++) host.Add(v["k.fin." + i]);
            List<int> remove;
            string why = KingdomPatch.Plan(v["k.print"], Print(), host, Finished, out remove);
            if (why != null) { KingdomRefused++; Log("Co-op: story.kingdom not corrected in place: " + why); refused.Add("story.kingdom"); return refused; }
            if (IgnoreApplies > 0) { IgnoreApplies--; KingdomApplied++; return refused; }   // "corrected in place (no visible change)" that did not take
            Turn = int.Parse(v["k.turn"]); Bp = int.Parse(v["k.bp"]); Unrest = v["k.unrest"]; KName = v["k.name"];
            foreach (int i in remove) Finished.RemoveAt(i);
            if (Print() != v["k.print"]) { KingdomRefused++; refused.Add("story.kingdom"); return refused; }
            KingdomApplied++;
            return refused;
        }
    }

    public static int Run() {

        foreach (bool lag in new[] { false, true })
        {
            string tag = lag ? "kingdom (lag): " : "kingdom: ";
            int port = lag ? 12411 : 12410;
            var hg = new Game("kh" + port); var cg = new Game("kc" + port);
            cg.OnLoad = () => { cg.CopyFrom(hg); cg.StoryFlag = hg.StoryFlag; cg.GameHours = hg.GameHours; cg.PartyLevelSum = hg.PartyLevelSum; };
            var sh = new Session(hg); var sc = new Session(cg);
            if (lag) { int seed = 11; sh.WrapTransport = t => new LagTransport(t, 0.15, 0.05, 0.0, () => Clock, seed); sc.WrapTransport = t => new LagTransport(t, 0.15, 0.05, 0.0, () => Clock, seed + 1); }
            sh.StartHost(port, "H"); sc.Join("127.0.0.1", port, "C"); Fast(20, sh, sc);
            Check(cg.Loads == 0 && sc.LastStateCheck != null && sc.LastStateCheck.StartsWith("State check: in step"), tag + "the client starts in step (" + sc.LastStateCheck + ")");

            // a kingdom turn on the host: build points, turn, unrest change and old finished entries are trimmed
            hg.Turn = 4; hg.Bp = 62; hg.Unrest = "Worried"; hg.Finished.RemoveAt(0); sh.MarkStoryChanged(); Fast(30, sh, sc);
            Check(cg.Loads == 0 && hg.SavesStarted == 0 && cg.Print() == hg.Print() && cg.KingdomApplied == 1, tag + "a kingdom turn with plain-value changes is corrected in place, no save and no loading screen (loads " + cg.Loads + ", applied " + cg.KingdomApplied + ")");
            Check(sc.LastStateCheck.StartsWith("State check: in step"), tag + "and the client is in step again (" + sc.LastStateCheck + ")");

            // a new event on the host: not a plain value, so the save after one ask
            int loads = cg.Loads, asked = sc.StoryRepairsAsked;
            hg.Events = "3:ab"; hg.Bp = 40; sh.MarkStoryChanged(); Fast(40, sh, sc);
            Check(cg.Loads == loads + 1 && sc.StoryRepairsAsked - asked == 1 && cg.KingdomRefused >= 1 && cg.Bp == 40 && cg.Events == "3:ab"
                && cg.Logs.Any(l => l.Contains("story.kingdom not corrected in place: differs in events")), tag + "a kingdom change in events is refused in place and loads the host's save after one ask (" + (cg.Loads - loads) + " load, " + (sc.StoryRepairsAsked - asked) + " asks)");
            Fast(20, sh, sc);
            Check(sc.LastStateCheck.StartsWith("State check: in step"), tag + "in step after that load (" + sc.LastStateCheck + ")");

            // a resolved event on the host adds a finished entry: left to the save
            loads = cg.Loads;
            hg.Finished.Add("e9"); sh.MarkStoryChanged(); Fast(40, sh, sc);
            Check(cg.Loads == loads + 1 && cg.Finished.SequenceEqual(hg.Finished), tag + "a new finished entry is not invented here; the save brings it (" + (cg.Loads - loads) + " load)");

            // plain values mixed with a story flag: both corrected in place
            loads = cg.Loads;
            hg.Bp = 77; hg.StoryFlag = "kingdom and flag"; sh.MarkStoryChanged(); Fast(30, sh, sc);
            Check(cg.Loads == loads && cg.Bp == 77 && cg.StoryFlag == "kingdom and flag", tag + "a kingdom value and another story key are corrected together in place (" + (cg.Loads - loads) + " loads)");

            // PC run q886 (kingdom-long, chunk x027): the game does not save BPPerTurnTotal, so right after every load of the
            // host's save "kecon" differs (a part copied in place). The copy had used its two tries on the kingdom before the
            // save (the last one refused: events), kept them through the load, and so asked for the save again at once:
            // a reload loop (save asks 8 to 12 in two minutes, never counted fruitless) until the scenario ended with econ
            // different. After a load that brought what was asked, the copyable rest is corrected in place.
            Fast(20, sh, sc);
            Action plainLoad = () => { cg.CopyFrom(hg); cg.StoryFlag = hg.StoryFlag; cg.GameHours = hg.GameHours; cg.PartyLevelSum = hg.PartyLevelSum; cg.Bp = hg.Bp - 5; };   // the unsaved part
            cg.OnLoad = plainLoad;
            loads = cg.Loads; asked = sc.StoryRepairsAsked;
            // try 1 refused (events) -> the save; after it only bp differs: try 2 "applied" but did not take (as when the
            // host moved on under it in the run); with both tries kept through the load, every later check asked for a save
            hg.Events = "5:ev"; hg.Bp = 95; sh.MarkStoryChanged(); Fast(25, sh, sc);
            cg.IgnoreApplies = 1; Fast(70, sh, sc);
            Check(cg.Loads - loads <= 2 && cg.Print() == hg.Print() && sc.LastStateCheck.StartsWith("State check: in step"),
                tag + "[q886 kingdom-long] after the host's save, a kingdom difference only in parts copied in place is corrected in place, not with save after save (" + (cg.Loads - loads) + " loads, " + (sc.StoryRepairsAsked - asked) + " asks; " + sc.LastStateCheck + ")");
            sh.Stop(); sc.Stop();
        }
        Console.WriteLine(failed == 0 ? "KINGDOM PASSED" : "KINGDOM: " + failed + " FAILED");
        return failed;
    }
}

/// <summary>A fake game whose game messages go to a "Check before playing" exchange, as GameBridge does it.</summary>
class PrecheckFakeGame : FakeGame, IGame {
    public PrecheckExchange Check;
    public PrecheckFakeGame(string n) : base(n) { }
    void IGame.OnGameMessage(string topic, Dictionary<string, string> v, int from) { if (Check == null || !Check.OnMessage(topic, v, from)) OnGameMessage(topic, v, from); }
}

/// <summary>Thread "precheck": the rules of "Check before playing" and the exchange over a session. Ports 12470-12479.</summary>
static class PrecheckTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[precheck] " + what); if (!ok) failed++; }
    static double Clock;
    static readonly List<PrecheckFakeGame> Games = new List<PrecheckFakeGame>();
    // As GameBridge.Tick does: the exchange is ticked every frame, so a run ends on time without any message.
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { Clock += 0.25; foreach (var x in s) x.Update(0.25f); foreach (var g in Games) if (g.Check != null) g.Check.Tick(); TW.Nap(5); } }

    static Dictionary<string, string> Facts(string mod = "0.6.2", string build = "abc12345")
    {
        return new Dictionary<string, string> {
            { "mod", mod }, { "build", build }, { "protocol", Protocol.Version.ToString() }, { "umm", "0.33.3" }, { "lang", "enGB" }, { "tb", "off" }, { "autoend", "on" },
            { "dlc", "Tieflings,Varnhold" }, { "dlcwhy", "Tieflings: on (Steam DLC 1 owned and installed)\nVarnhold: on (Steam DLC 2 owned and installed)\nBloodOnCharacter: off: Steam DLC 3 is not owned by this Steam account" },
            { "hooks.installed", "88" }, { "hooks.wanted", "88" }, { "steamok", "1" }, { "steam", "signed in" }, { "botfile", "" }, { "lag", "" }, { "savefolder", "" }, { "diskmb", "50000" }, { "os", "windows" } };
    }


    // Issue #150: difficulty options are each computer's own; a custom difficulty is not carried by the host's save.
    static void RunDifficulty()
    {
        string normal = DifficultyRules.Format("enemy", "Normal", "stats", "None", "damage", "1", "crits", "Normal", "deathdoor", "on", "truedeath", "off", "restheal", "on", "encumbrance", "on", "autolevel", "Off");
        string weak = normal.Replace("enemy=Normal", "enemy=Weak");
        Check(normal.StartsWith("enemy=Normal;stats=None;damage=1;") && DifficultyRules.Parse(normal).Count == 9 && DifficultyRules.Parse(DifficultyRules.Format("a", "x;y=z"))["a"] == "x y z" && DifficultyRules.Parse("").Count == 0 && DifficultyRules.Parse(null).Count == 0,
            "difficulty: the fact is key=value pairs and survives separators in a value");
        var mine = Facts(); var theirs = Facts();
        var cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(!cmp.Any(l => l.Text.Contains("ifficulty")), "difficulty: two copies that send nothing (older builds) get no line");
        mine["diff"] = normal; mine["diffmode"] = "custom";
        cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(Has(cmp, PrecheckLine.Note, "Difficulty options could not be compared with Bob (not read there)") && PrecheckRules.Summary(cmp) == "Ready", "difficulty: one copy without the fact is information, not a problem");
        var local = PrecheckRules.Local(mine, false);
        Check(Has(local, PrecheckLine.Fine, "Difficulty options (custom): Enemy difficulty Normal, Enemy stat adjustment None, Damage to party 1,") && Has(local, PrecheckLine.Fine, "Auto level up Off") && Has(PrecheckRules.Local(Facts(), false), PrecheckLine.Note, "Difficulty options: not read"),
            "difficulty: the local line lists this copy's options, or says they were not read");
        theirs["diff"] = normal; theirs["diffmode"] = "custom";
        cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(Has(cmp, PrecheckLine.Fine, "Same difficulty options as Bob (custom difficulty") && PrecheckRules.Summary(cmp) == "Ready", "difficulty: equal options -> no problem line");
        theirs["diff"] = weak;
        cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        var back = PrecheckRules.Compare(theirs, mine, "Ann");
        Check(cmp.Count(l => l.Mark == PrecheckLine.Fix) == 1 && Has(cmp, PrecheckLine.Fix, "Enemy difficulty: Normal here, Weak for Bob. Set the same under Options > Difficulty") && PrecheckRules.Summary(cmp) == "Fix: difficulty options differ (enemy difficulty)",
            "difficulty: one option differs under a custom difficulty -> one problem line naming it and both values (" + PrecheckRules.Summary(cmp) + ")");
        Check(back.Count(l => l.Mark == PrecheckLine.Fix) == 1 && Has(back, PrecheckLine.Fix, "Enemy difficulty: Weak here, Normal for Ann"), "difficulty: the other copy gets the same line the other way round");
        theirs["diffmode"] = "named Normal"; mine["diffmode"] = "custom";
        Check(PrecheckRules.Compare(mine, theirs, "Bob").Count(l => l.Mark == PrecheckLine.Fix) == 1, "difficulty: custom on one copy only is still a problem");
        mine["diffmode"] = "named Normal"; theirs["diffmode"] = "named Easy";
        cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(PrecheckRules.Summary(cmp) == "Ready" && Has(cmp, PrecheckLine.Note, "both campaigns use a named difficulty (named difficulty Normal here, named difficulty Easy for Bob)") && Has(cmp, PrecheckLine.Note, "Enemy difficulty: Normal here, Weak for Bob"),
            "difficulty: with a named difficulty on both copies a difference is information (the host's save sets it)");
        theirs["diff"] = normal;
        cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(Has(cmp, PrecheckLine.Fine, "Same difficulty options as Bob") && !cmp.Any(l => l.Text.Contains("custom")), "difficulty: named and equal -> a plain OK line");
        mine["diffmode"] = ""; theirs["diffmode"] = ""; theirs["diff"] = weak.Replace("deathdoor=on", "deathdoor=off") + ";newoption=1";
        cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(cmp.Count(l => l.Mark == PrecheckLine.Fix) == 1 && Has(cmp, PrecheckLine.Fix, "Enemy difficulty: Normal here, Weak for Bob; Death's door: on here, off for Bob.") && Has(cmp, PrecheckLine.Fix, "could not be read") && !cmp.Any(l => l.Text.Contains("newoption")),
            "difficulty: an unread campaign difficulty is treated as custom; several options share one line; an option only one build knows is skipped");

        // #270: the kingdom options, compared apart from the others
        string k = DifficultyRules.Format("kingdommode", "Normal", "kingdomdiff", "Normal", "eternal", "off");
        mine = Facts(); theirs = Facts();
        mine["diff"] = normal + ";" + k; theirs["diff"] = normal + ";" + k; mine["diffmode"] = "named Normal"; theirs["diffmode"] = "named Normal";
        cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(PrecheckRules.Summary(cmp) == "Ready" && Has(cmp, PrecheckLine.Fine, "Same difficulty options as Bob") && !cmp.Any(l => l.Text.Contains("ingdom")), "#270: the same kingdom options: no kingdom line");
        Check(Has(PrecheckRules.Local(mine, false), PrecheckLine.Fine, "Kingdom options: Kingdom management Normal, Kingdom difficulty Normal, Eternal kingdom off") && !PrecheckRules.Local(mine, false).Any(l => l.Text.StartsWith("Difficulty options") && l.Text.Contains("ingdom")),
            "#270: the kingdom options on a local line of their own");
        theirs["diff"] = normal + ";" + k.Replace("kingdommode=Normal", "kingdommode=Auto");
        cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        back = PrecheckRules.Compare(theirs, mine, "Ann");
        Check(cmp.Count(l => l.Mark == PrecheckLine.Fix) == 1 && Has(cmp, PrecheckLine.Fix, "Kingdom management: Normal here, Auto for Bob. Set the same") && PrecheckRules.Summary(cmp) == "Fix: kingdom management differs"
            && Has(cmp, PrecheckLine.Fine, "Same difficulty options as Bob apart from the kingdom's") && Has(back, PrecheckLine.Fix, "Kingdom management: Auto here, Normal for Ann"),
            "#270: kingdom management Auto on one copy only: one line to fix, both ways (" + PrecheckRules.Summary(cmp) + ")");
        Check(cmp.Where(l => l.Mark == PrecheckLine.Fix).All(l => l.Text.Length <= 200), "#270: the line is short enough (#226)");
        theirs["diff"] = normal + ";" + k.Replace("kingdomdiff=Normal", "kingdomdiff=Easy").Replace("eternal=off", "eternal=on");
        cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(PrecheckRules.Summary(cmp) == "Ready" && Has(cmp, PrecheckLine.Note, "Kingdom difficulty: Normal here, Easy for Bob; the host's applies") && Has(cmp, PrecheckLine.Note, "Eternal kingdom: off here, on for Bob"),
            "#270: kingdom difficulty and eternal kingdom differing: information only");
        theirs["diff"] = weak + ";" + k.Replace("kingdomdiff=Normal", "kingdomdiff=Hard"); mine["diffmode"] = "custom"; theirs["diffmode"] = "custom";
        cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(cmp.Count(l => l.Mark == PrecheckLine.Fix) == 1 && Has(cmp, PrecheckLine.Fix, "Enemy difficulty: Normal here, Weak for Bob.") && !cmp.Where(l => l.Mark == PrecheckLine.Fix).Any(l => l.Text.Contains("ingdom")) && Has(cmp, PrecheckLine.Note, "Kingdom difficulty: Normal here, Hard for Bob"),
            "#270: a kingdom difference never joins the other options' line to fix");
        theirs["diff"] = normal;
        cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(!cmp.Any(l => l.Text.Contains("ingdom")) && PrecheckRules.Summary(cmp) == "Ready", "#270: a copy that sends no kingdom options (an older build): no kingdom line");
    }

    static bool Has(List<PrecheckLine> lines, int mark, string text) { return lines.Any(l => l.Mark == mark && l.Text.Contains(text)); }

    // #394: the opt-in switches that need both copies are compared in the check and at join.
    static void RunBothSwitches()
    {
        // a list check, not a count: the switches marked .MustMatch() on their entry, each once, each a known opt-in, and at
        // least the eleven of 2026-12-02 (a new one needs only its mark; a lost mark fails here by name)
        string[] both = FeatureSwitches.BothCopies;
        var bothKnown = new[] { "storybox", "spellprepfix", "pronehost", "stealthhost", "confusionhost", "pithost", "mirrorhost", "partyask", "motion", "attackhost", "orderhost", "summonowner", "areahost", "areafollow" };
        Check(both.Distinct(StringComparer.OrdinalIgnoreCase).Count() == both.Length && both.All(n => FeatureSwitches.Find(n) != null && FeatureSwitches.Find(n).MustMatchOnAll),
            "bothsw: the both-copies switches are known switches (opt-in or plain, such as summonids), each once, each marked on its own entry (" + string.Join(",", both) + ")");
        Check(bothKnown.All(n => both.Contains(n)), "bothsw: none of the eleven of 2026-12-02 lost its mark (partyask, motion #452, attackhost #369, orderhost and summonowner #436): missing "
            + string.Join(",", bothKnown.Where(n => !both.Contains(n)).ToArray()));
        // 2026-12-07: opt-ins are on by default, so every both-copies switch is on until someone switches it off, except
        // the ones declared off by default (D(): boxspeaker waits for its scenario)
        string allBoth = string.Join(",", both.OrderBy(n => n, StringComparer.Ordinal).ToArray());
        string onByDefault = string.Join(",", both.Where(n => FeatureSwitches.Find(n).Default).OrderBy(n => n, StringComparer.Ordinal).ToArray());
        Check(FeatureSwitches.BothCopiesState() == onByDefault, "bothsw: all on by default but the D() ones (" + FeatureSwitches.BothCopiesState() + ")");
        // audit 2026-12-08 A2: the list was dropped without a word past 400 characters; keep it well under the cap that is read
        string longList = string.Join(",", Enumerable.Range(0, 120).Select(i => "switchname" + i).ToArray());
        Check(allBoth.Length * 4 < Session.BothSwitchesMaxLength && JoinCheck.Decode(JoinCheck.Encode("mac", longList))[JoinCheck.SwitchesKey] == longList,
            "bothsw: the both-copies list (" + allBoth.Length + " characters) stays under a quarter of the cap read (" + Session.BothSwitchesMaxLength + "), and the join check keeps a " + longList.Length + "-character list");
        try
        {
            foreach (string n in both) FeatureSwitches.Set(n, false);
            Check(FeatureSwitches.BothCopiesState() == "-", "bothsw: all switched off gives '-' (" + FeatureSwitches.BothCopiesState() + ")");
            FeatureSwitches.Set(FeatureSwitches.PitHost, true); FeatureSwitches.Set(FeatureSwitches.ConfusionHost, true);
            Check(FeatureSwitches.BothCopiesState() == "confusionhost,pithost", "bothsw: the ones on, sorted (" + FeatureSwitches.BothCopiesState() + ")");
        }
        finally { foreach (string n in both) FeatureSwitches.Set(n, FeatureSwitches.Find(n).Default); }
        Check(FeatureSwitches.BothCopiesDiffer("", "pithost") == null && FeatureSwitches.BothCopiesDiffer("pithost", "") == null && FeatureSwitches.BothCopiesDiffer("-", "-").Count == 0,
            "bothsw: an older build that sends nothing is not compared; none on both sides is the same");
        var d = FeatureSwitches.BothCopiesDiffer("mirrorhost,pithost", "pithost,stealthhost");
        Check(d.Count == 2 && d[0].Key == "mirrorhost" && d[0].Value && d[1].Key == "stealthhost" && !d[1].Value, "bothsw: the differences, each with the side it is on");

        var mine = Facts(); var theirs = Facts();
        Check(!PrecheckRules.Compare(mine, theirs, "Bob").Any(l => l.Text.Contains("need both copies") || l.Text.Contains("Switch '")), "bothsw: two older builds get no line");
        mine[PrecheckRules.BothSwitchesKey] = "pithost"; theirs[PrecheckRules.BothSwitchesKey] = "-";
        var cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(cmp.Count(l => l.Mark == PrecheckLine.Fix) == 1 && Has(cmp, PrecheckLine.Fix, "Switch 'Host rolls pit saves and climbs' (pithost) is on here, off for Bob")
            && PrecheckRules.Summary(cmp) == "Fix: switch pithost differs", "bothsw: pithost on here only is one line to fix, named in the summary (" + PrecheckRules.Summary(cmp) + ")");
        var back = PrecheckRules.Compare(theirs, mine, "Ann");
        Check(Has(back, PrecheckLine.Fix, "(pithost) is off here, on for Ann"), "bothsw: and the same on the other copy");
        theirs[PrecheckRules.BothSwitchesKey] = "pithost";
        cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(cmp.All(l => l.Mark != PrecheckLine.Fix) && Has(cmp, PrecheckLine.Fine, "Same switches that need both copies as Bob (pithost)"), "bothsw: the same set is fine");
        theirs.Remove(PrecheckRules.BothSwitchesKey);
        Check(!PrecheckRules.Compare(mine, theirs, "Bob").Any(l => l.Text.Contains("need both copies") || l.Text.Contains("Switch '")), "bothsw: one older build: no line");

        // at join and on change, without ports
        var hub = new ManyHost();
        string hostOn = "pithost", clientOn = "-";
        var hg = new FakeGame("bsw-h"); var cg = new FakeGame("bsw-c");
        var h = new Session(hg) { AutoSendSaves = false, BothSwitchesState = () => hostOn };
        var c = new Session(cg) { BothSwitchesState = () => clientOn, ApplyHostSwitches = null };   // the warning alone (audit A1's taking is tested in RunHostSwitches)
        h.StartHost(hub, "H", "hosting");
        c.Join(hub.Connect(), "Cleo", "joining");
        Action<double> step = secs => { for (double t = 0; t < secs; t += 0.25) { h.Update(0.25f); c.Update(0.25f); } };
        step(3);
        Check(c.Welcomed, "bothsw: joined");
        Check(h.Warnings.Any(w => w.StartsWith("Switches that need both copies differ from Cleo:") && w.Contains("(pithost) is on here, off for Cleo"))
            && c.Warnings.Any(w => w.StartsWith("Switches that need both copies differ from the host:") && w.Contains("(pithost) is off here, on for the host")),
            "bothsw: at join both copies warn, naming the switch (host: " + string.Join(" | ", h.Warnings.ToArray()) + "; client: " + string.Join(" | ", c.Warnings.ToArray()) + ")");
        Check(h.SwitchNoticeSerial == 1 && c.SwitchNoticeSerial == 1 && c.SwitchNotice.Contains("pithost") && h.SwitchesDiffering == 1 && c.SwitchesDiffering == 1,
            "bothsw: one on-screen notice each (" + h.SwitchNoticeSerial + ", " + c.SwitchNoticeSerial + ")");
        Check(hg.Logs.Any(l => l.StartsWith("Co-op: WARNING Switches that need both copies differ from Cleo")) && cg.Logs.Any(l => l.StartsWith("Co-op: WARNING Switches that need both copies differ from the host")), "bothsw: and a log line each");
        clientOn = "pithost"; step(3);
        Check(!h.Warnings.Any(w => w.StartsWith("Switches that need both copies")) && !c.Warnings.Any(w => w.StartsWith("Switches that need both copies")) && h.SwitchesDiffering == 0 && c.SwitchesDiffering == 0
            && h.SwitchNotice == "" && c.SwitchNotice == "",
            "bothsw: the client switches it on too: both warnings go (host: " + string.Join(" | ", h.Warnings.ToArray()) + "; client: " + string.Join(" | ", c.Warnings.ToArray()) + ")");
        hostOn = "mirrorhost,pithost"; step(3);
        Check(c.Warnings.Any(w => w.Contains("(mirrorhost) is off here, on for the host")) && h.Warnings.Any(w => w.Contains("(mirrorhost) is on here, off for Cleo")) && c.SwitchNoticeSerial == 2,
            "bothsw: the host switches another on during the session: both warn again");
        c.Stop(); step(2);
        Check(h.Players.Count == 1 && !h.Warnings.Any(w => w.StartsWith("Switches that need both copies")), "bothsw: the player leaves: the host's warning goes");
        h.Stop();
    }

    /// <summary>Audit 2026-12-08 A1: a joined copy takes the host's must-match switches for the session, says so loudly, tells
    /// the host its new state (so the host's warning goes) and gives them back when the session ends.</summary>
    static void RunHostSwitches()
    {
        var hub = new ManyHost();
        string hostOn = "mirrorhost,pithost";
        var own = new HashSet<string> { "pithost", "stealthhost" };
        var over = new Dictionary<string, bool>();
        Func<string> clientState = () => { var on = new HashSet<string>(own); foreach (var kv in over) { if (kv.Value) on.Add(kv.Key); else on.Remove(kv.Key); } return on.Count == 0 ? "-" : string.Join(",", on.OrderBy(n => n, StringComparer.Ordinal).ToArray()); };
        int applies = 0;
        Func<Dictionary<string, bool?>, List<string>> apply = vals => {
            applies++; var changed = new List<string>();
            foreach (var kv in vals) { bool before = clientState().Split(',').Contains(kv.Key); if (kv.Value == null) over.Remove(kv.Key); else over[kv.Key] = kv.Value.Value; if (clientState().Split(',').Contains(kv.Key) != before) changed.Add(kv.Key); }
            return changed; };
        var hg = new FakeGame("hsw-h"); var cg = new FakeGame("hsw-c");
        var h = new Session(hg) { AutoSendSaves = false, BothSwitchesState = () => hostOn };
        var c = new Session(cg) { BothSwitchesState = clientState, ApplyHostSwitches = apply };
        h.StartHost(hub, "H", "hosting");
        c.Join(hub.Connect(), "Cleo", "joining");
        Action<double> step = secs => { for (double t = 0; t < secs; t += 0.25) { h.Update(0.25f); c.Update(0.25f); } };
        step(4);
        Check(c.Welcomed && clientState() == "mirrorhost,pithost" && c.HostSwitchesTaken == "mirrorhost=on,stealthhost=off",
            "A1: the joined copy takes the host's must-match switches for the session (now " + clientState() + "; taken " + c.HostSwitchesTaken + ")");
        Check(cg.Logs.Any(l => l.StartsWith("Co-op: WARNING The host's switches are used for this session:") && l.Contains("(mirrorhost) on") && l.Contains("(stealthhost) off") && l.Contains("switches.txt is not changed"))
            && c.Warnings.Any(w => w.StartsWith("The host's switches are used for this session:")),
            "A1: and says so loudly, in the log and the mod window");
        Check(!h.Warnings.Any(w => w.StartsWith("Switches that need both copies differ")) && h.SwitchesDiffering == 0 && !c.Warnings.Any(w => w.StartsWith("Switches that need both copies differ")),
            "A1: the host hears the new state and its warning goes (host: " + string.Join(" | ", h.Warnings.ToArray()) + ")");
        hostOn = "pithost"; step(3);
        Check(clientState() == "pithost" && c.HostSwitchesTaken.Contains("mirrorhost=off"), "A1: the host switches one off during the session: the joined copy follows (" + clientState() + ")");
        c.Stop(); step(1);
        Check(over.Count == 0 && clientState() == "pithost,stealthhost" && cg.Logs.Any(l => l.StartsWith("Co-op: this copy's own switches are back")) && c.HostSwitchesTaken == "",
            "A1: the session ends: this copy's own switches are back (" + clientState() + ")");
        h.Stop();
        // the static part: only must-match switches take a host value, the value wins over On, Blocked still wins, and clearing gives the own value back
        var f = FeatureSwitches.Find("pithost"); bool wasOn = f.On;
        FeatureSwitches.SetHostValues(new Dictionary<string, bool?> { { "pithost", false }, { FeatureSwitches.Glide, false } });
        bool hostOff = !FeatureSwitches.On("pithost") && FeatureSwitches.On(FeatureSwitches.Glide) && FeatureSwitches.HostValuesShown() == "pithost=off";
        FeatureSwitches.ClearHostValues();
        Check(hostOff && FeatureSwitches.On("pithost") == wasOn && FeatureSwitches.HostValuesShown() == "", "A1: FeatureSwitches: a host value wins over the own one, only for must-match switches, and clears back");
    }

    // Issue #217 step 3: each copy's auto-pause options, report only (an option on for one player stops both games).
    static void RunAutopause()
    {
        Check(AutopauseRules.Format(new[] { "allydown", "engagement", "", "allydown" }) == "allydown,engagement" && AutopauseRules.Format(new string[0]) == AutopauseRules.None && AutopauseRules.Format(null) == ""
            && AutopauseRules.Parse("") == null && AutopauseRules.Parse(null) == null && AutopauseRules.Parse("none").Count == 0
            && string.Join(",", AutopauseRules.Parse("lostfocus,spellstarted:party,engagement,zzz").ToArray()) == "engagement,spellstarted:party,lostfocus,zzz",
            "auto-pause: the fact is a comma list ('none' when all are off, '' when not read), read back in the order shown");
        Check(AutopauseRules.Words("spellstarted:party") == "spell started (party)" && AutopauseRules.Words("allydown") == "ally down" && AutopauseRules.Words("newoption") == "newoption",
            "auto-pause: options are shown in words, the spell drop-downs with their setting, an unknown name as it came");
        var mine = Facts(); var theirs = Facts();
        Check(!PrecheckRules.Compare(mine, theirs, "Bob").Any(l => l.Text.Contains("uto-pause")) && Has(PrecheckRules.Local(mine, false), PrecheckLine.Note, "Auto-pause options: not read"),
            "auto-pause: two copies that send nothing (older builds) get no comparison line; the local line says it was not read");
        mine["autopause"] = "engagement,allydown"; mine["autopausedef"] = "engagement,lostfocus";
        var local = PrecheckRules.Local(mine, false);
        Check(Has(local, PrecheckLine.Fine, "Auto-pause options on: engagement, ally down") && !local.Any(l => l.Text.Contains("by default")) && Has(PrecheckRules.Local(mine, true), PrecheckLine.Note, "Auto-pause options on by default in this game: engagement, window loses focus"),
            "auto-pause: the local line lists the options on here; the game's defaults only in a bot run");
        var cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(Has(cmp, PrecheckLine.Note, "Auto-pause options could not be compared with Bob (not read there)") && PrecheckRules.Summary(cmp) == "Ready", "auto-pause: one copy without the fact is information");
        theirs["autopause"] = "allydown,engagement";
        cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(Has(cmp, PrecheckLine.Fine, "Same auto-pause options as Bob (each player's auto-pause stops both games)") && PrecheckRules.Summary(cmp) == "Ready", "auto-pause: the same options in another order -> one OK line with the note");
        mine["autopause"] = "none"; theirs["autopause"] = "none";
        Check(Has(PrecheckRules.Compare(mine, theirs, "Bob"), PrecheckLine.Fine, "Same auto-pause options as Bob (none on)") && Has(PrecheckRules.Local(mine, false), PrecheckLine.Fine, "Auto-pause options on: none"), "auto-pause: all off on both -> OK, no note");
        mine["autopause"] = "engagement,endofround,spellstarted:party"; theirs["autopause"] = "engagement,lowhealth,ineffective,spellstarted:all";
        cmp = PrecheckRules.Compare(mine, theirs, "Bob"); var back = PrecheckRules.Compare(theirs, mine, "Ann");
        Check(Has(cmp, PrecheckLine.Note, "Auto-pause differs: Bob also pauses on: low health, weapon ineffective, spell started (all); only here: end of round, spell started (party) (each player's auto-pause stops both games)")
            && Has(back, PrecheckLine.Note, "Auto-pause differs: Ann also pauses on: end of round, spell started (party); only here: low health, weapon ineffective, spell started (all)")
            && PrecheckRules.Summary(cmp) == "Ready" && !cmp.Any(l => l.Mark == PrecheckLine.Fix && l.Text.Contains("uto-pause")),
            "auto-pause: different options -> one information line each way naming what only one player has on, never a problem");
        mine["autopause"] = "none"; theirs["autopause"] = "engagement,meleeengagement,attacked,enemyspotted,newenemy,allydown,enemydown,allyunconscious,enemyunconscious,lowhealth,ineffective,endofround,endofmemberround,finishedability,spellstarted:all,spellfinished,spellinterrupted:all,buffended,aoo,consumable,trap,hidden,lostfocus";
        PrecheckLine all = PrecheckRules.Compare(mine, theirs, "Bob").First(l => l.Text.StartsWith("Auto-pause differs"));
        Check(all.Text.Length <= 260 && all.Text.Contains(" more") && all.Text.EndsWith("(each player's auto-pause stops both games)"), "auto-pause: every option on for one player stays one short line (" + all.Text.Length + ": " + all.Text + ")");
        mine["autopause"] = theirs["autopause"];
        PrecheckLine l1 = PrecheckRules.Local(mine, false).First(l => l.Text.StartsWith("Auto-pause options on"));
        Check(l1.Text.Length <= 200 && l1.Text.Contains(" more"), "auto-pause: the local line too (" + l1.Text.Length + ")");
    }


    // Issue #226: lines and the summary stay readable with other mods' patches and many difficulty differences, and a
    // problem both copies see is one line to fix, not one per copy.
    static void RunLong()
    {
        var a = Facts(); var b = Facts("0.6.1");
        a["diff"] = DifficultyRules.Format("enemy", "Normal", "stats", "None", "damage", "1", "crits", "Normal", "deathdoor", "on", "truedeath", "off", "restheal", "on", "encumbrance", "on", "autolevel", "Off");
        b["diff"] = DifficultyRules.Format("enemy", "Challenging", "stats", "Somewhat stronger", "damage", "1.5", "crits", "Weak", "deathdoor", "off", "truedeath", "on", "restheal", "off", "encumbrance", "off", "autolevel", "All");
        a["diffmode"] = "custom"; b["diffmode"] = "custom";
        var patches = new List<ForeignPatch>();
        for (int i = 0; i < 12; i++) patches.Add(new ForeignPatch { Owner = "BagOfTricks", Kind = i == 7 ? "prefix" : i % 2 == 0 ? "prefix" : "postfix", Method = "Kingmaker.UnitLogic.Commands.Base.UnitCommand.Method" + i.ToString("00"), Label = "the co-op hook number " + i, Core = i == 7 });
        for (int i = 0; i < 8; i++) patches.Add(new ForeignPatch { Owner = "CallOfTheWild", Kind = "transpiler", Method = "Kingmaker.RuleSystem.Rules.RuleSkillCheck.OnTrigger" + i, Label = "skill checks " + i, Core = false });
        ForeignRules.ToFacts(patches, a); ForeignRules.ToFacts(patches, b);
        var localA = PrecheckRules.Local(a, false); var localB = PrecheckRules.Local(b, false);
        // what the other copy sends as its own problems: its local ones and, as measured in the issue, what its comparison found
        b["fix"] = PrecheckRules.FixList(localB.Concat(PrecheckRules.Compare(b, a, "Ann")).ToList());
        var all = localA.Concat(PrecheckRules.Compare(a, b, "Bob")).ToList();
        string longest = all.OrderByDescending(l => l.Text.Length).First().Text, sum = PrecheckRules.Summary(all);
        Check(all.Max(l => l.Text.Length) <= 320, "no line of the check is longer than 320 characters (longest " + all.Max(l => l.Text.Length) + ": " + longest + ")");
        Check(sum.Length <= 240, "the summary stays one readable line (" + sum.Length + ": " + sum + ")");
        Check(all.Count(l => l.Mark == PrecheckLine.Fix && l.Text.IndexOf("ifficulty options differ", StringComparison.Ordinal) >= 0) == 1, "a difference both copies see is one line to fix, not one per copy");
        Check(all.Count(l => l.Mark == PrecheckLine.Fix && l.Text.Contains("different co-op mod versions")) == 1 && !all.Any(l => l.Mark == PrecheckLine.Fix && l.Text.StartsWith("Bob's copy: different mod versions")),
            "the same for the mod versions, which each copy words with its own value first");
        Check(all.Count(l => l.Mark == PrecheckLine.Fix && l.Text.Contains("BagOfTricks")) == 1 && all.Count(l => l.Mark == PrecheckLine.Fix && l.Text.Contains("CallOfTheWild")) == 1, "another mod both copies run is one line to fix per mod");
        PrecheckLine bag = all.First(l => l.Mark == PrecheckLine.Fix && l.Text.Contains("BagOfTricks"));
        Check(bag.Text.StartsWith("BagOfTricks also changes 12 methods the co-op mod relies on: prefix on Kingmaker.UnitLogic.Commands.Base.UnitCommand.Method07 (the co-op h... and 11 more (all in the log). Its prefix can skip")
            && bag.Text.EndsWith("try without BagOfTricks"), "a mod's line names its serious patch first, more while there is room, then how many are left, and keeps the advice (" + bag.Text + ")");
        Check(all.Any(l => l.Mark == PrecheckLine.Note && l.Text == "Bob's copy: BagOfTricks also changes 12 methods the co-op mod relies on with 12 patches, listed in that copy's window (may break co-op on that copy)"),
            "the other copy's patches are one short line per mod: the count and whether any is serious");
        PrecheckLine diff = all.First(l => l.Mark == PrecheckLine.Fix && l.Text.Contains("ifficulty options differ"));
        Check(diff.Short == "difficulty options differ (enemy difficulty, enemy stat adjustment +7)" && diff.Text.StartsWith("Difficulty options differ: Enemy difficulty: Normal here, Challenging for Bob; ") && diff.Text.Contains("; and ") && diff.Text.Contains(" more. Set the same under Options > Difficulty")
            && diff.Text.Contains("custom difficulty"), "nine differing options: the first few with their values, the rest as a number (" + diff.Text + ")");
        Check(sum.StartsWith("Fix: different mod versions (0.6.2 / 0.6.1); ") && sum.Contains("other mod BagOfTricks") && sum.Contains("other mod CallOfTheWild") && sum.Contains("difficulty options differ") && !sum.Contains("Bob: "), "the summary names each problem once (" + sum + ")");

        // a problem only the other copy has is still listed as theirs
        var c = Facts(); var d2 = Facts();
        d2["fix"] = "hooks 80 of 88\ndifferent mod builds (x / y)";
        var cmp = PrecheckRules.Compare(c, d2, "Bob");
        Check(Has(cmp, PrecheckLine.Fix, "Bob's copy: hooks 80 of 88") && Has(cmp, PrecheckLine.Fix, "Bob's copy: different mod builds (x / y)"), "a problem only the other copy reports is still listed as theirs");
        Check(PrecheckRules.ProblemKey("different mod versions (0.8.2 / 0.8.1)") == PrecheckRules.ProblemKey("Different mod versions (0.8.1 / 0.8.2)") && PrecheckRules.ProblemKey("DLC Tieflings differs") != PrecheckRules.ProblemKey("DLC Varnhold differs") && PrecheckRules.ProblemKey(null) == "",
            "a problem is told apart by its words, not by the values in brackets");
        Check(PrecheckRules.Few(new[] { "a", "b", "c", "d", "e" }, 3, 100, ", ", " (x)") == "a, b, c and 2 more (x)" && PrecheckRules.Few(new[] { "a", "b" }, 3, 100, "; ", "") == "a; b" && PrecheckRules.Few(new[] { "aaaaaaaaaa", "bbbbbbbbbb", "c" }, 3, 15, "; ", "") == "aaaaaaaaaa; and 2 more"
            && PrecheckRules.Few(new[] { new string('x', 200) }, 3, 15, ", ", "").Length == 40 && PrecheckRules.Few(null, 3, 10, ", ", "") == "", "the first few of a list: by count and by length, always at least one");
        var twenty = new List<PrecheckLine>();
        for (int i = 0; i < 7; i++) twenty.Add(PrecheckLine.ToFix("a problem with a rather long description of what is wrong, number " + i + " of several that were found", "x"));
        string s7 = PrecheckRules.Summary(twenty);
        Check(s7.Length <= 240 && s7.StartsWith("Fix: a problem with") && s7.EndsWith(" more") && PrecheckRules.Summary(new List<PrecheckLine> { PrecheckLine.ToFix(new string('y', 400), "x") }).Length <= 240, "a summary of long problems names fewer of them and counts the rest (" + s7.Length + ": " + s7 + ")");
    }

    // Issue #43: other mods by id, and the fingerprint of the game's content (blueprint ids).
    static void RunContent()
    {
        string fp = ContentRules.Fingerprint(new[] { "b2", "a1", "c3" });
        Check(fp.StartsWith("3:") && fp.Length == 18 && fp == ContentRules.Fingerprint(new List<string> { "c3", "b2", "a1" }) && fp != ContentRules.Fingerprint(new[] { "a1", "b2", "c4" }) && fp != ContentRules.Fingerprint(new[] { "a1", "b2", "c3", "d4" })
            && ContentRules.Fingerprint(new[] { "ab", "c" }) != ContentRules.Fingerprint(new[] { "a", "bc" }) && ContentRules.Fingerprint(null) == "0:cbf29ce484222325" && ContentRules.CountOf(fp) == 3 && ContentRules.CountOf("") == -1 && ContentRules.CountOf("x:1") == -1,
            "content: the fingerprint is count:hash, independent of order, and changes with any id (" + fp + ")");
        var many = new List<string>(); for (int i = 0; i < 100000; i++) many.Add(i.ToString("x32"));
        var sw = System.Diagnostics.Stopwatch.StartNew(); string big = ContentRules.Fingerprint(many); sw.Stop();
        Check(big.StartsWith("100000:") && sw.ElapsedMilliseconds < 5000, "content: 100000 ids are fingerprinted in " + sw.ElapsedMilliseconds + " ms");
        Check(ContentRules.Faked(fp, 0) == fp && ContentRules.Faked(fp, 5) == "8:fake5" && ContentRules.Faked("", 5) == "", "content: the bot's fake changes count and fingerprint, and nothing when there is no fact");

        // mods by id
        var diff = ContentRules.Diff(new[] { "TurnBased 1.0.9", "BagOfTricks 1.14", "Same 1.0", "My Mod 2" }, new[] { "BagOfTricks 1.15", "Same 1.0", "Extra 0.1" });
        Check(diff.Count == 4 && diff[0][0] == "BagOfTricks" && diff[0][1] == "1.14" && diff[0][2] == "1.15" && diff[1][0] == "Extra" && diff[1][1] == null && diff[1][2] == "0.1" && diff[2][0] == "My Mod" && diff[2][1] == "2" && diff[2][2] == null && diff[3][0] == "TurnBased",
            "content: mods are matched by id (the version is the last word); a mod at two versions is one entry");
        var notes = ContentRules.JoinNotes(new[] { "TurnBased 1.0.9", "BagOfTricks 1.14" }, new[] { "BagOfTricks 1.15", "Extra 0.1" }, "Bob");
        Check(notes.Count == 3 && notes[0] == "other mods at another version: BagOfTricks (host 1.14, Bob 1.15)" && notes[1] == "only the host has: TurnBased 1.0.9" && notes[2] == "only Bob has: Extra 0.1", "content: the join warning names a version difference once (" + string.Join(" | ", notes.ToArray()) + ")");
        Check(ContentRules.JoinNotes(new[] { "A 1" }, new[] { "A 1" }, "Bob").Count == 0 && ContentRules.JoinNotes(null, null, "Bob").Count == 0, "content: equal lists (or none) give no join note");
        var lots = new List<string>(); for (int i = 0; i < 12; i++) lots.Add("Mod" + i.ToString("00") + " 1");
        notes = ContentRules.JoinNotes(lots, null, "Bob");
        Check(notes.Count == 1 && notes[0].EndsWith("Mod07 1...") && !notes[0].Contains("Mod08"), "content: a join note lists at most " + ContentRules.JoinCap + " names");
        Check(ContentRules.KindOf("BagOfTricks") == "" && ContentRules.KindOf(null) == "", "content: the table of known mods is empty, so no mod gets a kind");

        // local lines
        var f = Facts();
        var local = PrecheckRules.Local(f, false);
        Check(Has(local, PrecheckLine.Note, "Other mods: not read") && Has(local, PrecheckLine.Note, "Game content: not read yet") && PrecheckRules.Summary(local) == "Ready", "content: facts not read are information");
        f["mods"] = "BagOfTricks 1.14\nTurnBased 1.0.9"; f["modsn"] = "2"; f["bp"] = "41234:00ff00ff00ff00ff";
        local = PrecheckRules.Local(f, false);
        Check(Has(local, PrecheckLine.Note, "Other mods (2): BagOfTricks 1.14, TurnBased 1.0.9") && Has(local, PrecheckLine.Fine, "Game content: 41234 blueprints, fingerprint 00ff00ff00ff00ff") && PrecheckRules.Summary(local) == "Ready", "content: the local lines list the other mods and the fingerprint; other mods are not a problem by themselves");
        f["mods"] = ""; f["modsn"] = "0";
        Check(Has(PrecheckRules.Local(f, false), PrecheckLine.Fine, "Other mods: none"), "content: no other mods is an OK line");

        // comparison
        var mine = Facts(); var theirs = Facts();
        var cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(!cmp.Any(l => l.Text.Contains("ontent") || l.Text.Contains("ther mod")), "content: two copies that send nothing (older builds) get no line");
        mine["bp"] = "41234:00ff00ff00ff00ff"; mine["mods"] = "BagOfTricks 1.14\nTurnBased 1.0.9"; mine["modsn"] = "2";
        cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(Has(cmp, PrecheckLine.Note, "Game content could not be compared with Bob (not read there)") && !cmp.Any(l => l.Text.Contains("ther mod")) && PrecheckRules.Summary(cmp) == "Ready", "content: an older build on the other side is information; its missing mod list is not read as 'no mods'");
        theirs["bp"] = mine["bp"]; theirs["mods"] = mine["mods"]; theirs["modsn"] = "2";
        cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(Has(cmp, PrecheckLine.Fine, "Same game content as Bob (41234 blueprints)") && Has(cmp, PrecheckLine.Fine, "Same other mods as Bob (2)") && PrecheckRules.Summary(cmp) == "Ready", "content: the same fingerprint and mods are two OK lines");
        theirs["bp"] = "41250:1111111111111111";
        cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(cmp.Count(l => l.Mark == PrecheckLine.Fix) == 1 && cmp.Any(l => l.Strong && l.Text.StartsWith("IMPORTANT: game content differs (41234 blueprints here, 41250 for Bob)") && l.Text.Contains("Use the same mods, same versions, on both"))
            && PrecheckRules.Summary(cmp) == "Fix: game content differs (41234 / 41250 blueprints)", "content: another fingerprint is one strong problem (" + PrecheckRules.Summary(cmp) + ")");
        theirs["bp"] = "41234:1111111111111111";
        Check(PrecheckRules.Compare(mine, theirs, "Bob").Any(l => l.Strong && l.Text.Contains("same number, other ids")), "content: the same count with other ids is still a difference");
        theirs["bp"] = mine["bp"]; theirs["mods"] = "BagOfTricks 1.15\nExtra 0.1"; theirs["modsn"] = "2";
        cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(Has(cmp, PrecheckLine.Note, "Other mod BagOfTricks: 1.14 here, 1.15 for Bob") && Has(cmp, PrecheckLine.Note, "Other mod Extra 0.1: Bob only") && Has(cmp, PrecheckLine.Note, "Other mod TurnBased 1.0.9: here only") && Has(cmp, PrecheckLine.Note, "Other mods differ in 3 places")
            && cmp.Count(l => l.Text.Contains("BagOfTricks")) == 1 && !cmp.Any(l => l.Text.StartsWith("Other mod ") && l.Text.Contains("(")) && PrecheckRules.Summary(cmp) == "Ready",
            "content: one line per mod id that differs, without kind words, as information while the content is the same");
        theirs["mods"] = ""; theirs["modsn"] = "0"; mine["mods"] = ""; mine["modsn"] = "0";
        Check(Has(PrecheckRules.Compare(mine, theirs, "Bob"), PrecheckLine.Fine, "Same other mods as Bob (none)"), "content: no other mods on both copies is an OK line");
    }

    public static int Run() {
        // ---- local rules
        var f = Facts();
        var lines = PrecheckRules.Local(f, false);
        Check(PrecheckRules.Summary(lines) == "Ready", "a clean copy is Ready (" + PrecheckRules.Summary(lines) + ")");
        Check(Has(lines, PrecheckLine.Fine, "build abc12345") && Has(lines, PrecheckLine.Fine, "88 of 88") && Has(lines, PrecheckLine.Fine, "Unity Mod Manager 0.33.3")
            && Has(lines, PrecheckLine.Fine, "DLC Tieflings: on") && Has(lines, PrecheckLine.Note, "DLC BloodOnCharacter: off") && Has(lines, PrecheckLine.Fine, "Game language: enGB")
            && Has(lines, PrecheckLine.Fine, "Turn-based mode: off; auto end turn: on") && Has(lines, PrecheckLine.Fine, "Test bot off") && Has(lines, PrecheckLine.Fine, "Simulated lag off")
            && Has(lines, PrecheckLine.Fine, "usual folder") && Has(lines, PrecheckLine.Fine, "48.8 GB"), "the local lines name version, build, hooks, mod manager, each DLC with its reason, language, turn settings, bot, lag, saves and disk");
        Check(lines.All(l => l.Marked.StartsWith("OK  ") || l.Marked.StartsWith("--  ") || l.Marked.StartsWith("!!  ")) && lines.All(l => l.Marked.All(c => c < 128)), "every line starts with a plain ASCII mark (OK / -- / !!)");
        f = Facts(); f["botfile"] = "1"; f["lag"] = "150 50 5"; f["hooks.installed"] = "80"; f["diskmb"] = "300"; f["steamok"] = "0"; f["steam"] = "not available (DllNotFoundException)"; f["savefolder"] = "/tmp/saves"; f["extra"] = "co-op feature 'stash' switched off";
        lines = PrecheckRules.Local(f, false);
        string sum = PrecheckRules.Summary(lines);
        Check(sum.StartsWith("Fix: ") && sum.Contains("hooks 80 of 88") && sum.Contains("test bot on") && sum.Contains("simulated lag on") && sum.Contains("little disk space") && sum.Contains("stash") && !sum.Contains("more") && !sum.Contains("Steam"),
            "problems are listed in one line (" + sum + ")");
        // the bot's "precheck-expect ready-or-slow" (two copies on one machine: the background copy answers slowly)
        string slowOnly = PrecheckRules.Summary(new List<PrecheckLine> { PrecheckRules.Delay("Round trip", 412, 0, false), PrecheckLine.ToFix("Client bot: slow connection (388 ms)", "x") });
        Check(slowOnly == "Fix: slow connection (412 ms); Client bot: slow connection (388 ms)" && PrecheckRules.ReadyOrSlow(slowOnly) && PrecheckRules.ReadyOrSlow("Ready"), "ready-or-slow passes for Ready and when the only problems are slow-connection lines, here or on the other copy (" + slowOnly + ")");
        Check(!PrecheckRules.ReadyOrSlow(sum) && !PrecheckRules.ReadyOrSlow("Fix: slow connection (412 ms); little disk space") && !PrecheckRules.ReadyOrSlow("Fix: little disk space") && !PrecheckRules.ReadyOrSlow("Fix: slow connection (412 ms); and 2 more")
            && !PrecheckRules.ReadyOrSlow("") && !PrecheckRules.ReadyOrSlow(null) && !PrecheckRules.ReadyOrSlow("Fix: ") && !PrecheckRules.ReadyOrSlow("Fix: no slow connection (1 ms)"), "ready-or-slow fails for little disk space and anything else beside or instead of a slow connection");
        f["autoend"] = ""; f["umm"] = ""; f["diskmb"] = "10"; f["extra"] = "a\nb\nc";
        sum = PrecheckRules.Summary(PrecheckRules.Local(f, false));
        Check(sum.EndsWith("; and 2 more") && sum.Split(';').Length == 6, "at most five problems are named, then how many more (" + sum + ")");
        Check(Has(lines, PrecheckLine.Fix, "autotest/enable.txt") && Has(lines, PrecheckLine.Fix, "lag.txt: 150 50 5") && Has(lines, PrecheckLine.Note, "Saves go to /tmp/saves") && Has(lines, PrecheckLine.Note, "Steam: not available") && Has(lines, PrecheckLine.Fix, "stash"),
            "the bot and lag files are problems, the save folder and Steam are information, extra problems from the game layer are listed");
        lines = PrecheckRules.Local(f, true);
        Check(Has(lines, PrecheckLine.Note, "Test bot switched on") && Has(lines, PrecheckLine.Note, "Simulated lag on"), "when the bot asks, its own files are information");
        f = Facts(); f["os"] = "mac"; f["joiner"] = "1";
        Check(Has(PrecheckRules.Local(f, false), PrecheckLine.Note, "Local Network"), "a Mac that joins gets the Local Network hint");
        f["joiner"] = "0";
        Check(!Has(PrecheckRules.Local(f, false), PrecheckLine.Note, "Local Network"), "a Mac that hosts does not");

        // ---- comparison rules
        var mine = Facts(); var theirs = Facts();
        var cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(PrecheckRules.Summary(cmp) == "Ready" && Has(cmp, PrecheckLine.Fine, "Same co-op mod as Bob: 0.6.2, build abc12345") && Has(cmp, PrecheckLine.Fine, "Same DLC") && Has(cmp, PrecheckLine.Fine, "Same game language"), "two identical copies compare Ready");
        theirs = Facts("0.6.1", "ffff0000");
        cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(cmp.Any(l => l.Strong && l.Text.StartsWith("IMPORTANT: different co-op mod versions: 0.6.2 here, 0.6.1 for Bob")), "different mod versions: a strong warning");
        theirs = Facts("0.6.2", "ffff0000");
        cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(cmp.Any(l => l.Strong && l.Text.Contains("same version 0.6.2 but different builds: abc12345 here, ffff0000 for Bob")), "same version, different build: a strong warning");
        theirs = Facts(); theirs["dlc"] = "Tieflings"; theirs["dlcwhy"] = "Tieflings: on (x)\nVarnhold: off: Steam DLC 2 is owned by this Steam account but not installed"; theirs["lang"] = "deDE"; theirs["tb"] = "on"; theirs["autoend"] = "off"; theirs["fix"] = "test bot on";
        var extra = new List<PrecheckLine>(cmp.Where(l => l.Strong)); extra.AddRange(PrecheckRules.Compare(mine, theirs, "Bob"));
        cmp = PrecheckRules.Compare(mine, theirs, "Bob");
        Check(Has(cmp, PrecheckLine.Fix, "DLC Varnhold differs: here on (Steam DLC 2 owned and installed); for Bob off: Steam DLC 2 is owned by this Steam account but not installed"), "a DLC difference names both reasons");
        Check(Has(cmp, PrecheckLine.Fix, "Languages differ: enGB here, deDE for Bob") && Has(cmp, PrecheckLine.Fix, "Turn-based mode: off here, on for Bob") && Has(cmp, PrecheckLine.Fix, "Auto end turn: on here, off for Bob") && Has(cmp, PrecheckLine.Fix, "Bob's copy: test bot on"),
            "language, turn-based and auto-end-turn differences and the other copy's own problems are listed");
        sum = PrecheckRules.Summary(extra);
        Check(sum.StartsWith("Fix: different mod builds"), "strong problems come first in the summary (" + sum + ")");
        Check(PrecheckRules.Delay("Round trip", 300, 40, false).Mark == PrecheckLine.Fix && PrecheckRules.Delay("Round trip", 120, 10, false).Mark == PrecheckLine.Fine
            && PrecheckRules.Delay("Round trip", 300, 40, true).Mark == PrecheckLine.Note && PrecheckRules.Delay("Round trip", 0, 0, false).Mark == PrecheckLine.Note, "round trips above 250 ms are a problem (information under the bot's simulated lag)");
        Check(PrecheckRules.Phase("x", "InStep", false).Mark == PrecheckLine.Fine && PrecheckRules.Phase("x", "Settling", false).Mark == PrecheckLine.Fix && PrecheckRules.Phase("h", "Hosting", true).Mark == PrecheckLine.Fine,
            "a player must be InStep, the host Hosting");

        RunContent();   // issue #43
        RunDifficulty(); RunLong();   // issue #150
        RunAutopause();   // issue #217 step 3
        RunBothSwitches();   // #394
        RunHostSwitches();   // audit A1

        // ---- offline: local only, at once
        var lone = new PrecheckExchange(new Session(new FakeGame("pl")), () => Clock) { LocalFacts = () => Facts() };
        Check(lone.Start(false) && !lone.Running && lone.Summary == "Ready" && lone.Runs == 1, "before joining the check is local and ends at once (" + lone.Summary + ")");

        // ---- over a session, with and without lag
        foreach (bool lag in new[] { false, true })
        {
            string tag = lag ? "(lag) " : "";
            int port = lag ? 12471 : 12470;
            var hg = new PrecheckFakeGame("ph" + port); var cg = new PrecheckFakeGame("pc" + port);
            Games.Clear(); Games.Add(hg); Games.Add(cg);
            var sh = new Session(hg); var sc = new Session(cg);
            if (lag) { sh.WrapTransport = t => new LagTransport(t, 0.15, 0.05, 0.0, () => Clock, 31); sc.WrapTransport = t => new LagTransport(t, 0.15, 0.05, 0.0, () => Clock, 32); }
            var hostFacts = Facts(); var clientFacts = Facts();
            if (lag) { hostFacts["lag"] = "150 50 0"; hostFacts["botfile"] = "1"; }
            hg.Check = new PrecheckExchange(sh, () => Clock) { LocalFacts = () => new Dictionary<string, string>(hostFacts) };
            cg.Check = new PrecheckExchange(sc, () => Clock) { LocalFacts = () => new Dictionary<string, string>(clientFacts) };
            int written = 0; hg.Check.Finished = x => written++;
            sh.StartHost(port, "H"); sc.Join("127.0.0.1", port, "C"); Fast(25, sh, sc);
            Check(sc.Phase == SessionPhase.InStep, tag + "the client is in step before the check (" + sc.Phase + ")");

            Check(hg.Check.Start(lag), tag + "the host starts a check");
            Check(hg.Check.Running && !hg.Check.Start(lag), tag + "a second press while one runs is ignored");
            Fast(4, sh, sc);
            Check(!hg.Check.Running && !cg.Check.Running && hg.Check.Runs == 1 && cg.Check.Runs == 1 && written == 1, tag + "one press runs the check on both copies (host runs " + hg.Check.Runs + ", client " + cg.Check.Runs + ")");
            Check(hg.Check.Summary == "Ready" && cg.Check.Summary == "Ready", tag + "two matching copies in step are Ready (host: " + hg.Check.Summary + " | client: " + cg.Check.Summary + ")");
            if (hg.Check.Summary != "Ready") Console.WriteLine(hg.Check.Text("host"));
            if (cg.Check.Summary != "Ready") Console.WriteLine(cg.Check.Text("client"));
            Check(hg.Check.Lines.Any(l => l.Mark != PrecheckLine.Fix && l.Text.StartsWith("Test message to C and back: ")) && cg.Check.Lines.Any(l => l.Mark != PrecheckLine.Fix && l.Text.StartsWith("Test message to H and back: "))
                && hg.Check.Lines.Any(l => l.Text.StartsWith("Test message from C and back")) && Has(hg.Check.Lines, PrecheckLine.Note, "C's own check: Ready"),
                tag + "the test message went both ways, and the host shows the client's own result");
            Check(Has(hg.Check.Lines, PrecheckLine.Fine, "C: phase InStep") && Has(hg.Check.Lines, PrecheckLine.Fine, "C as this host sees them: phase InStep") && Has(cg.Check.Lines, PrecheckLine.Fine, "H: phase Hosting")
                && Has(hg.Check.Lines, PrecheckLine.Fine, "Sync light green") && hg.Check.Lines.Any(l => l.Text.StartsWith("Round trip to the slowest player")), tag + "phases, sync light and round trip are in the result");
            if (lag) Check(Has(cg.Check.Lines, PrecheckLine.Note, "Test bot switched on") == false && Has(hg.Check.Lines, PrecheckLine.Note, "Test bot switched on"), tag + "a bot run started on the host makes the bot's files information on the host");
            Check(!hg.GameMessages.Any(m => m.Contains("precheck.")) && !cg.GameMessages.Any(m => m.Contains("precheck.")), tag + "the check's messages are all taken by the exchange");

            // the client presses, with a different build and language
            clientFacts["build"] = "deadbeef"; clientFacts["lang"] = "frFR";
            Check(cg.Check.Start(lag), tag + "the client starts a check");
            Fast(4, sh, sc);
            Check(cg.Check.Runs == 2 && hg.Check.Runs == 2, tag + "the client's press also runs on the host");
            Check(hg.Check.Summary.StartsWith("Fix: different mod builds (abc12345 / deadbeef)") && hg.Check.Summary.Contains("languages differ") && cg.Check.Summary.StartsWith("Fix: different mod builds (deadbeef / abc12345)"),
                tag + "both copies report the different build first (host: " + hg.Check.Summary + " | client: " + cg.Check.Summary + ")");
            Check(hg.Check.Text("Check before playing").Contains("!!  IMPORTANT: same version 0.6.2 but different builds") && hg.Check.Text("x").TrimEnd().EndsWith("Result: " + hg.Check.Summary), tag + "the text block has the marks and ends with the summary");
            clientFacts["build"] = "abc12345"; clientFacts["lang"] = "enGB";

            // both press at the same moment
            hg.Check.Start(lag); cg.Check.Start(lag);
            Fast(4, sh, sc);
            Check(!hg.Check.Running && !cg.Check.Running && hg.Check.Runs == 3 && cg.Check.Runs == 3 && hg.Check.Summary == "Ready" && cg.Check.Summary == "Ready", tag + "both pressing at once ends once on each copy, well within the time limit (" + hg.Check.Summary + " | " + cg.Check.Summary + ")");

            // issue #43: the client's game has other content (a content mod on one computer only)
            hostFacts["bp"] = "41234:00ff00ff00ff00ff"; hostFacts["modsn"] = "0"; clientFacts["bp"] = ContentRules.Faked(hostFacts["bp"], 16); clientFacts["modsn"] = "1"; clientFacts["mods"] = "SomeContent 1.2";
            Check(hg.Check.Start(lag), tag + "the host starts a check with other content on the client");
            Fast(4, sh, sc);
            Check(hg.Check.Summary.StartsWith("Fix: game content differs (41234 / 41250 blueprints)") && cg.Check.Summary.StartsWith("Fix: game content differs (41250 / 41234 blueprints)")
                && Has(hg.Check.Lines, PrecheckLine.Note, "Other mod SomeContent 1.2: C only") && Has(cg.Check.Lines, PrecheckLine.Note, "Other mod SomeContent 1.2: here only"),
                tag + "both copies report the different game content first and name the mod (host: " + hg.Check.Summary + " | client: " + cg.Check.Summary + ")");
            foreach (var d in new[] { hostFacts, clientFacts }) { d.Remove("bp"); d.Remove("modsn"); d.Remove("mods"); }

            // #394: an opt-in that needs both copies is on on the host only
            hostFacts[PrecheckRules.BothSwitchesKey] = "pithost"; clientFacts[PrecheckRules.BothSwitchesKey] = "-";
            Check(hg.Check.Start(lag), tag + "the host starts a check with pithost on the host only");
            Fast(4, sh, sc);
            Check(hg.Check.Summary.Contains("switch pithost differs") && cg.Check.Summary.Contains("switch pithost differs")
                && Has(hg.Check.Lines, PrecheckLine.Fix, "is on here, off for C") && Has(cg.Check.Lines, PrecheckLine.Fix, "is off here, on for H"),
                tag + "both copies name the switch that differs (host: " + hg.Check.Summary + " | client: " + cg.Check.Summary + ")");
            foreach (var d in new[] { hostFacts, clientFacts }) d.Remove(PrecheckRules.BothSwitchesKey);

            // an older client that does not answer
            cg.Check = null;
            hg.Check.Start(lag);
            Fast(3, sh, sc);
            Check(hg.Check.Running, tag + "a copy that does not answer is waited for");
            Fast(PrecheckExchange.AnswerSeconds, sh, sc);
            Check(!hg.Check.Running && hg.Check.Summary.Contains("no answer from C"), tag + "then the check ends with 'no answer' (" + hg.Check.Summary + ")");
            sh.Stop(); sc.Stop();
        }
        Console.WriteLine(failed == 0 ? "PRECHECK PASSED" : "PRECHECK: " + failed + " FAILED");
        return failed;
    }
}

/// <summary>Thread "switches": the switches file, safe mode, the bot actions, and switched-off parts in a session. Ports 12450-12459.</summary>
static class SwitchesTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) failed++; }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }

    public static int Run() {
        Check(FeatureSwitches.DuplicateNames.Count == 0, "switches: no switch name is given twice in FeatureSwitches' lists: " + string.Join(", ", FeatureSwitches.DuplicateNames.ToArray()));
        string saved = FeatureSwitches.FilePath;
        try { Rules(); CatchUpAndReadySave(12450); Repair(12452); }
        finally { FeatureSwitches.FilePath = null; FeatureSwitches.SetAll(true); FeatureSwitches.ResetToDefaults(); FeatureSwitches.FilePath = saved; }   // "All on" leaves the opt-ins off after safe mode
        Console.WriteLine(failed == 0 ? "SWITCHES PASSED" : "SWITCHES: " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        FeatureSwitches.FilePath = null; FeatureSwitches.SetAll(true); FeatureSwitches.ResetToDefaults();   // a suite before may have left one off
        int n = FeatureSwitches.All.Count(f => !f.OptIn), all = FeatureSwitches.All.Count;   // statehash: opt-in switches are off by default
        Check(n >= 20 && FeatureSwitches.OffCount == 0 && FeatureSwitches.Summary().StartsWith("all " + n + " on") && FeatureSwitches.OptIn.All(f => f.On == f.Default), "every switch is on by default, opt-ins too since 2026-12-06, except the default-off diagnostic statehash (" + FeatureSwitches.Summary() + ")");
        Check(FeatureSwitches.All.All(f => f.Side == "client" || f.Side == "host" || f.Side == "both") && FeatureSwitches.All.Select(f => f.Name).Distinct().Count() == all, "each switch has a unique name and says which copy it acts on");
        Check(FeatureSwitches.On("no-such-switch"), "an unknown name counts as on (a guard never switches a part off by mistake)");

        var problems = FeatureSwitches.Parse("# comment\n\nglide=off\nnope=on\nclock=maybe\n STASH = OFF   # trailing comment\nbroken line\n");
        Check(!FeatureSwitches.On("glide") && !FeatureSwitches.On("stash") && FeatureSwitches.On("clock") && FeatureSwitches.OffCount == 2, "the file is read: name=on|off, any case, comments and blanks allowed (" + FeatureSwitches.Summary() + ")");
        Check(problems.Count == 3 && problems.Any(x => x.Contains("unknown switch 'nope'")) && problems.Any(x => x.Contains("'maybe' is not on or off")) && problems.Any(x => x.Contains("not name=on|off")), "unknown names, unreadable values and broken lines are reported and ignored (" + string.Join("; ", problems.ToArray()) + ")");
        string text = FeatureSwitches.Format();
        FeatureSwitches.SetAll(true);
        Check(FeatureSwitches.Parse(text).Count == 0 && FeatureSwitches.OffNames().SequenceEqual(new[] { "glide", "stash" }), "what the mod writes reads back the same");

        string folder = TestTemp.New("switches");
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, "switches.txt");
        string line = FeatureSwitches.Load(file);
        Check(FeatureSwitches.OffCount == 0 && line.Contains("all on") && !File.Exists(file), "no file: everything on, nothing written yet (" + line + ")");
        var seen = new List<string>();
        Action<string, bool> listen = (name, on) => seen.Add(name + "=" + (on ? "on" : "off"));
        FeatureSwitches.Changed += listen;
        Check(FeatureSwitches.Set("portraits", false) && !FeatureSwitches.Set("portraits", false) && seen.SequenceEqual(new[] { "portraits=off" }), "a change is announced once (Changed), a repeat is not");
        Check(File.Exists(file) && File.ReadAllText(file).Contains("portraits=off") && File.ReadAllText(file).Contains("glide=on"), "the file is written on every change, with every switch");
        FeatureSwitches.Set("portraits", true); FeatureSwitches.Set("traps", false);
        line = FeatureSwitches.Load(file);
        Check(!FeatureSwitches.On("traps") && FeatureSwitches.On("portraits") && line.Contains("off: traps"), "read again at start: the switches as last left (" + line + ")");
        seen.Clear();
        int optOn = FeatureSwitches.OptIn.Count(f => f.On && !FeatureSwitches.All.Contains(f));   // on by default since 2026-12-06: safe mode turns them off too
        List<string> changed = FeatureSwitches.SetAll(false);
        Check(FeatureSwitches.OffCount == n && changed.Count == n - 1 + optOn && seen.Count == n - 1 + optOn && File.ReadAllText(file).Split('\n').Count(l => l.Contains("=off")) == all + FeatureSwitches.OptIn.Count(f => !FeatureSwitches.All.Contains(f)), "safe mode: every switch off, each change announced, written (opt-ins too) (off " + FeatureSwitches.OffCount + " of " + n + ", changed " + changed.Count + ", seen " + seen.Count + ", =off lines " + File.ReadAllText(file).Split('\n').Count(l => l.Contains("=off")) + " of " + (all + FeatureSwitches.OptIn.Count(f => !FeatureSwitches.All.Contains(f))) + ")");
        FeatureSwitches.SetAll(true);
        FeatureSwitches.Changed -= listen;
        // rng: an opt-in switch is on by default (2026-12-07: Load gives every switch its default), is not counted
        // among the newer features' offs, is written on and off, survives "All on", is off in safe mode
        File.Delete(file);   // safe mode above wrote every opt-in off, and "All on" leaves them so: start from no file
        FeatureSwitches.Load(file);
        Check(FeatureSwitches.On("rng") && FeatureSwitches.OffCount == 0 && !FeatureSwitches.OffNames().Contains("rng") && FeatureSwitches.Summary().Contains("diagnostics on: ") && FeatureSwitches.Summary().Contains("rng"),
            "rng: opt-in, on by default, not counted as switched off (" + FeatureSwitches.Summary() + ")");
        FeatureSwitches.Set("rng", false);
        Check(!FeatureSwitches.On("rng") && !FeatureSwitches.Summary().Contains("rng") && File.ReadAllText(file).Contains("rng=off"), "rng: switched off, dropped from the summary and written as off");
        Check(FeatureSwitches.SetAll(true).Count == 0 && !FeatureSwitches.On("rng"), "rng: 'All on' leaves an opt-in switch as it is");
        line = FeatureSwitches.Load(file);
        Check(!FeatureSwitches.On("rng"), "rng: read back off from the file (" + line + ")");
        FeatureSwitches.Set("rng", true);
        Check(FeatureSwitches.SetAll(false).Contains("rng") && !FeatureSwitches.On("rng"), "rng: safe mode switches it off too");
        FeatureSwitches.SetAll(true);
        Check(!FeatureSwitches.On("rng"), "rng: and 'All on' does not switch it back on");
        File.Delete(file);
        line = FeatureSwitches.Load(file);
        Check(FeatureSwitches.On("rng") && FeatureSwitches.OffCount == 0 && line.Contains("all on"), "rng: no file: on again (the default)");
        File.WriteAllText(file, "glide=on\n");
        FeatureSwitches.Load(file);
        Check(FeatureSwitches.On("rng") && !FeatureSwitches.On("statehash") && FeatureSwitches.OptIn.All(f => f.On == f.Default), "2026-12-07: a file written before #523 (no opt-in lines) gives every opt-in its default: on, except statehash (a diagnostic, off unless asked for)");
        Check(!FeatureSwitches.Find("statehash").Default && FeatureSwitches.Find("statehash").OptIn && FeatureSwitches.OptIn.Where(f => !f.Default).Select(f => f.Name).OrderBy(nm => nm).SequenceEqual(new[] { "boxspeaker", "loadprobe", "statehash" }), "statehash (run C) and loadprobe (run D, a measurement mode) are the opt-ins that are off by default (seats is on since its rejoin checks were fixed); boxspeaker waits for its scenario (box-speaker.txt)");
        FeatureSwitches.FilePath = null;
        try { Directory.Delete(folder, true); } catch (Exception) { }

        // state-check keys of a part switched off are report-only
        var host = new Dictionary<string, string> { { "gold", "1" }, { "items.state", "a" }, { "areapart", "up" } };
        var here = new Dictionary<string, string> { { "gold", "1" }, { "items.state", "b" }, { "areapart", "down" } };
        Check(Session.DigestDifferences(host, here).Count == 2, "with every part on, items.state and areapart are compared");
        FeatureSwitches.Set("itemstate", false); FeatureSwitches.Set("floors", false);
        Check(Session.DigestDifferences(host, here).Count == 0 && Session.IsReportOnly("items.state") && Session.IsReportOnly("areapart") && !Session.IsReportOnly("gold"), "item states off: items.state is report-only; floors off: areapart too (no catch-up or save for a part that is off)");
        string report = Session.DiffReportText("t", "r", host, here, "host", "here", 0, "", new string[0], "");
        Check(report.Contains("Feature switches here: 2 of " + n + " off: itemstate, floors"), "difference reports name the switches that are off");
        FeatureSwitches.SetAll(true);

        // bot actions
        var g = new FakeGame("sw-bot"); var s = new Session(g);
        Func<string, string> act = words => TestBot.PhaseAction(words.Split(' '), s);
        string list = act("features");
        Check(list.StartsWith("ok: all " + n + " on") && list.Contains("glide=on") && list.Contains("summonids=on"), "bot: features lists every switch (" + list.Substring(0, Math.Min(60, list.Length)) + "...)");
        string r1 = act("feature glide off");
        Check(r1.StartsWith("ok") && !FeatureSwitches.On("glide") && g.Logs.Any(l => l.StartsWith("Co-op: feature glide (") && l.Contains("switched off") && l.Contains("test bot")), "bot: feature glide off switches it off, with a log line (" + r1 + ")");
        Check(act("feature-expect glide off").StartsWith("ok") && act("feature-expect glide on").StartsWith("fail"), "bot: feature-expect passes and fails as the switch is");
        Check(act("feature glide off").Contains("already off") && act("feature nope on").StartsWith("fail: no feature") && act("feature glide maybe").StartsWith("fail"), "bot: a repeat, an unknown name and a bad value are answered plainly");
        Check(act("feature safe on").StartsWith("ok") && FeatureSwitches.OffCount == n && g.Logs.Any(l => l.StartsWith("Co-op: safe mode: all newer features switched off")), "bot: feature safe on is safe mode");
        Check(act("feature all on").StartsWith("ok") && FeatureSwitches.OffCount == 0 && act("feature glide on").Contains("already on"), "bot: feature all on switches everything back on");
        Check(act("phase").StartsWith("ok") && act("something-else") == null, "bot: other actions pass through as before");
    }

    static void CatchUpAndReadySave(int port)
    {
        var hg = new RecoverFakeGame("sw-host"); var cg = new RecoverFakeGame("sw-c");
        var host = new Session(hg); var c = new Session(cg);
        host.ReadySaveMinutes = 0.5; c.AutoCatchUpGapSeconds = 0;
        FeatureSwitches.Set("readysave", false);
        host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
        Until(() => c.Welcomed, 20, host, c);
        Fast(45, host, c);
        Check(hg.SavesStarted == 0 && !host.MakeReadySaveNow() && host.ReadySaveAt < 0, "readysave off: no save kept ready, and none can be asked for");
        FeatureSwitches.Set("readysave", true);
        Until(() => host.ReadySavesMade == 1, 60, host, c);
        Check(hg.SavesStarted == 1 && host.ReadySavesMade == 1, "readysave on again mid-session: made one interval later, as when hosting starts (" + host.ReadySavesMade + ")");

        FeatureSwitches.Set("catchup", false);
        hg.Digest["units.dead"] = "3"; cg.Digest["units.dead"] = "5";
        Fast(25, host, c);
        Check(c.CatchUpsAsked == 0 && cg.Digest["units.dead"] == "5", "catchup off: a value that keeps differing is not fetched by itself");
        FeatureSwitches.Set("catchup", true);
        Until(() => c.CatchUpsFixed == 1, 40, host, c);
        Check(c.CatchUpsAsked == 1 && cg.Digest["units.dead"] == "3", "catchup on again mid-session: the same difference is caught up (" + c.LastCatchUp + ")");

        FeatureSwitches.Set("settle", false);
        cg.Digest["gold.extra"] = "1"; Fast(3, host, c);
        Check(c.LastUnsettledSkipped == 0, "settle off: no value is left out of the state check as still settling");
        cg.Digest.Remove("gold.extra"); FeatureSwitches.Set("settle", true);
        Fast(10, host, c);
        host.Stop(); c.Stop();
    }

    static void Repair(int port)
    {
        var hg = new RecoverFakeGame("sw-rhost"); var cg = new RecoverFakeGame("sw-rc");
        var host = new Session(hg); var c = new Session(cg);
        host.ReadySaveMinutes = 0;
        host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
        Until(() => c.Welcomed, 20, host, c);
        Fast(12, host, c);
        FeatureSwitches.Set("repair", false);
        int asked = c.StoryRepairsAsked, resyncs = host.StoryResyncs;
        cg.StoryFlag = "behind";
        Until(() => host.StoryResyncs > resyncs, 40, host, c);
        Check(c.StoryRepairsAsked == asked && host.StoryResyncs == resyncs + 1, "repair off: a story difference asks for the host's save, no repair in place (" + (host.StoryResyncs - resyncs) + " save asked)");
        Fast(40, host, c);
        cg.StoryFlag = hg.StoryFlag;
        FeatureSwitches.Set("repair", true);
        Fast(15, host, c);
        asked = c.StoryRepairsAsked; resyncs = host.StoryResyncs;
        cg.StoryFlag = "behind again";
        Until(() => c.StoryRepairsApplied > 0 && cg.StoryFlag == hg.StoryFlag, 40, host, c);
        Check(c.StoryRepairsAsked > asked && cg.StoryFlag == hg.StoryFlag, "repair on again mid-session: corrected in place (" + (c.StoryRepairsAsked - asked) + " repair asked, " + (host.StoryResyncs - resyncs) + " saves)");
        host.Stop(); c.Stop();
    }
}

/// <summary>Thread "guard": the brake for looping automatic actions (GuardBook), game-free; one host and client on 12460.</summary>
static class GuardTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) failed++; }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.5) { foreach (var x in s) x.Update(0.5f); TW.Nap(6); } }

    public static int Run() {
        failed = 0;
        double t = 0;
        var log = new List<string>();
        var g = new GuardBook(() => t, log.Add);

        // within budget, spread over minutes: never trips
        bool all = true;
        for (int i = 0; i < 120; i++) { t += 2.5; all &= g.Allow("inv.add", "potion"); }
        Check(all && g.TripsTotal == 0 && log.Count == 0, "guard: 24 a minute for five minutes (budget 6, trip above 30) never trips");

        // a burst far over budget trips at the 31st within a minute, with the one log line
        t = 1000; int allowed = 0;
        for (int i = 0; i < 40; i++) { t += 0.1; if (g.Allow("inv.add", "sword")) allowed++; }
        Check(allowed == 30 && g.TripsTotal == 1, "guard: the 31st in a minute trips; the rest are refused (" + allowed + " allowed)");
        Check(log.Count == 1 && log[0].StartsWith("Co-op: guard: inv.add (sword) ran 31 times in a minute (normal <= 6); paused it for 2 min"), "guard: one log line in the agreed words (" + (log.Count > 0 ? log[0] : "none") + ")");
        Check(g.IsPaused("inv.add", "sword") && !g.IsPaused("inv.add", "potion") && g.Allow("inv.add", "potion") && !g.IsPaused("inv.add"), "guard: only that subject is paused; other items and the kind as a whole go on");
        Check(g.SkippedTotal == 9, "guard: refusals while paused are counted as skipped, not as runs (" + g.SkippedTotal + ")");
        Check(g.LightNote() == "guard paused inv.add (sword)" && g.WindowLines().Any(l => l.Contains("paused inv.add (sword) for 2 more min")), "guard: the light note and the window name it (" + g.LightNote() + ")");
        Check(g.ReportText().Contains("inv.add (sword) ran 31 times") && g.ReportText().Contains("paused now: inv.add (sword)"), "guard: the report block lists the trip and the pause");

        // the pause runs out
        t += 119; Check(!g.Allow("inv.add", "sword"), "guard: still paused just before two minutes");
        t += 2; Check(g.Allow("inv.add", "sword") && !g.IsPaused("inv.add", "sword") && log.Last().Contains("inv.add (sword) resumed"), "guard: allowed again after the pause, with a 'resumed' line");
        Check(g.LightNote() == "", "guard: nothing on the light once the pause is over");

        // escalation: a repeat trip soon after doubles the pause, up to the cap; a long quiet spell resets it
        Func<string, string, double> burst = (kind, subject) => { int before = g.TripsTotal; for (int i = 0; i < 5000 && g.TripsTotal == before; i++) { t += 0.01; g.Allow(kind, subject); } return g.Trips.Last().Minutes; };
        double m2 = burst("inv.add", "sword");
        Check(m2 == 4 && log.Last().Contains("paused it for 4 min (trip 2 in a row)"), "guard: a second trip soon after pauses for 4 min (" + m2 + ")");
        t += 4 * 60 + 1; double m3 = burst("inv.add", "sword");
        t += 8 * 60 + 1; double m4 = burst("inv.add", "sword");
        t += 16 * 60 + 1; double m5 = burst("inv.add", "sword");
        Check(m3 == 8 && m4 == 16 && m5 == 30, "guard: then 8, 16 and at most 30 min (" + m3 + ", " + m4 + ", " + m5 + ")");
        t += 30 * 60 + 15 * 60 + 5; double again = burst("inv.add", "sword");
        Check(again == 2, "guard: after 15 quiet minutes the next trip is a first one again (" + again + " min)");

        // kinds: budgets differ; an unknown kind gets the default; kinds without a subject
        t = 100000; int n = 0; while (g.Allow("catchup.auto") && n < 100) n++;
        Check(n == 5, "guard: automatic catch-ups (normal 1 a minute) trip at the 6th in a minute (" + n + " allowed)");
        n = 0; while (g.Allow("something.new") && n < 1000) n++;
        Check(n == 150, "guard: a kind without a rule has budget 30 and trips above 150 (" + n + ")");
        n = 0; while (g.Allow("pos.glide", "u1") && n < 5000) { n++; t += 0.25; }
        Check(n == 5000, "guard: following glides (one per 0.25 s per unit at most) never trip by themselves (" + n + ")");
        t += 1000;

        // Record: a limit kept elsewhere shows in the report without a pause
        g.Record("save.ask", "story", "still out of step after 3 reloads");
        Check(g.ReportText().Contains("(noted) still out of step after 3 reloads") && !g.IsPaused("save.ask"), "guard: a limit kept elsewhere (MaxFruitlessReloads) is noted in the report, nothing paused");

        // ClearPauses (bot)
        g.ClearPauses();
        Check(!g.IsPaused("inv.add", "sword") && !g.IsPaused("catchup.auto") && g.LightNote() == "", "guard: clear lifts every pause");

        // guard.txt
        var h = new GuardBook(() => t, null);
        List<string> notes = h.Configure("# test\npos.teleport = 20\ncatchup.auto off\nfactor: 3\npause 1\nbogus\nnot.a.kind 4\n");
        Check(notes.Count == 2 && notes.Any(x => x.Contains("'bogus'")) && notes.Any(x => x.Contains("not.a.kind")), "guard.txt: unknown lines are named (" + string.Join(" | ", notes.ToArray()) + ")");
        n = 0; while (h.Allow("pos.teleport", "u") && n < 1000) n++;
        Check(n == 60 && h.Trips.Last().Minutes == 1, "guard.txt: a budget and the factor and pause are taken (" + n + " allowed, " + h.Trips.Last().Minutes + " min)");
        n = 0; while (h.Allow("catchup.auto") && n < 500) n++;
        Check(n == 500, "guard.txt: a kind switched off is never paused");
        var off = new GuardBook(() => t, null); off.Configure("off");
        n = 0; while (off.Allow("inv.add", "x") && n < 500) n++;
        Check(n == 500 && !off.Enabled && off.WindowLines()[0].Contains("off"), "guard.txt: 'off' switches the whole guard off");
        Check(GuardBook.Rules.Count >= 21 && GuardBook.Rules.Values.All(r => r.Budget > 0 && r.Fallback != ""), "guard: every kind has a budget and a fallback (" + GuardBook.Rules.Count + " kinds)");

        // in a session: session time, the sync light, save asks from the game layer
        {
            var hg = new FakeGame("gh"); var cg = new FakeGame("gc");
            var sh = new Session(hg); var sc = new Session(cg);
            sh.AutoSendSaves = false; sc.AutoLoadSaves = false;
            sh.StartHost(12460, "H");
            Session.SyncLightInfo l0 = sh.SyncLight;
            Check(l0.Level == 1 && !l0.Text.Contains("guard"), "guard: host light green before anything trips (" + l0.Text + ")");
            n = 0; while (sh.Guards.Allow("vendor.stock", "trader") && n < 1000) n++;
            Session.SyncLightInfo l1 = sh.SyncLight;
            Check(n == 50 && l1.Level == 2 && l1.Text.EndsWith("| guard paused vendor.stock (trader)") && hg.Logs.Any(x => x.StartsWith("Co-op: guard: vendor.stock (trader) ran 51 times")), "guard: a trip turns the light yellow, names it, and is logged through the game (" + l1.Text + ")");
            Fast(125, sh);
            Check(!sh.Guards.IsPaused("vendor.stock", "trader") && sh.SyncLight.Level == 1, "guard: the session's book runs on session time; the pause ends after two minutes of it");

            sc.Join("127.0.0.1", 12460, "C"); Fast(8, sh, sc);
            Check(sc.Status == "Joined", "guard: client joined (" + sc.Status + ")");
            for (int i = 0; i < 14; i++) sc.SendResync(false);
            Check(sc.Guards.IsPaused("save.ask") && sc.SaveNotice.Contains("(guard)") && cg.Logs.Any(x => x.StartsWith("Co-op: guard: save.ask ran 11 times")), "guard: save asks from a looping game layer stop after 10 in a minute (" + sc.SaveNotice + ")");
            sc.SendResync(true);
            Check(sc.SaveNotice.StartsWith("Asked the host for a fresh save"), "guard: a stuck copy's ask still goes out while paused");
            Check(sc.SyncLight.Text.Contains("guard paused save.ask") && sc.SyncLight.Level >= 2, "guard: the client's light names it (" + sc.SyncLight.Text + ")");
            sh.Stop(); sc.Stop();
        }

        Console.WriteLine(failed == 0 ? "GUARD ALL PASSED" : "GUARD " + failed + " FAILED");
        return failed;
    }
}

/// <summary>#42: while the host writes a save (not in a game for a few seconds), a player keeps their characters.</summary>
static class SaveOwnersTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[saveowners] " + what); if (!ok) failed++; }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(4); } }
    public static int Run() {
        const int port = 12890;
        var hg = new FakeGame("host"); var ag = new FakeGame("a");
        var host = new Session(hg); var a = new Session(ag);
        host.AutoSendSaves = false;
        try {
            host.StartHost(port, "Hosty"); a.Join("127.0.0.1", port, "Alice"); Fast(3, host, a);
            host.Assign("u-amiri", a.LocalId); Fast(2, host, a);
            Check(a.OwnerOf("u-amiri") == a.LocalId && a.Party.Count == FakeGame.FullParty.Length, "the player owns Amiri before the save");
            hg.SaveInProgress = true; hg.InGame = false;
            bool lost = false, refused = false;
            for (int i = 0; i < 16; i++) {
                Fast(0.5, host, a);
                lost |= a.OwnerOf("u-amiri") != a.LocalId;
                refused |= !a.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true, X = i });
            }
            Check(!lost, "while the host saves, Amiri stays the player's on their own copy");
            Check(!refused, "while the host saves, the player's own orders are not cancelled on their copy");
            Check(a.HostArea == "Oleg" && a.Party.Count == FakeGame.FullParty.Length, "while the host saves, the host's area and party stay known (area '" + a.HostArea + "', party " + a.Party.Count + ")");
            hg.SaveInProgress = false; hg.InGame = true; Fast(2, host, a);
            Check(a.OwnerOf("u-amiri") == a.LocalId, "after the save, Amiri is still the player's");
            hg.InGame = false; Fast(2, host, a);   // main menu or a loading screen: no save in progress
            Check(a.HostArea == "" && a.OwnerOf("u-amiri") == a.LocalId, "at the host's menu the area is cleared but ownership is kept");
            hg.InGame = true; host.Assign("u-amiri", Session.HostId); Fast(2, host, a);
            Check(a.OwnerOf("u-amiri") == Session.HostId && a.HostArea == "Oleg", "a real change of owner still reaches the player");
        } finally { a.Stop(); host.Stop(); }
        Console.WriteLine(failed == 0 ? "SAVEOWNERS PASSED" : "SAVEOWNERS: " + failed + " FAILED");
        return failed;
    }
}

/// <summary>#36: orders do not cross areas while the host and a player are in different ones.</summary>
static class AreaOrdersTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[areaorders] " + what); if (!ok) failed++; }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(4); } }
    static CommandMsg Move(string unit, int x) { return new CommandMsg { UnitId = unit, Kind = CommandKind.Move, HasPoint = true, X = x }; }
    public static int Run() {
        const int port = 12895;
        var hg = new FakeGame("host"); var ag = new FakeGame("a");
        var host = new Session(hg); var a = new Session(ag);
        host.AutoSendSaves = false;
        try {
            host.StartHost(port, "Hosty"); a.Join("127.0.0.1", port, "Alice"); Fast(3, host, a);
            host.Assign("u-amiri", a.LocalId); Fast(2, host, a);
            a.OnLocalCommand("u-amiri", Move("u-amiri", 1)); host.OnLocalCommand("u-main", Move("u-main", 2)); Fast(1, host, a);
            Check(hg.Executed.Count(c => c.X == 1) == 1 && ag.Executed.Count(c => c.X == 2) == 1, "in the same area, orders run on both copies");

            // the player's copy is in another area than the host's
            ag.AreaId = "Tavern"; Fast(3, host, a);
            Check(a.AreaMismatch, "the player's copy knows it is in another area than the host");
            Check(host.PlayerArea(a.LocalId) == "Tavern", "the host learns the player's new area from a keep-alive (" + host.PlayerArea(a.LocalId) + ")");
            bool runs = a.OnLocalCommand("u-amiri", Move("u-amiri", 3));
            host.OnLocalCommand("u-main", Move("u-main", 4)); Fast(2, host, a);
            Check(runs && a.LastVerdict.StartsWith("run here only"), "the player's own order still runs on their copy (" + a.LastVerdict + ")");
            Check(!hg.Executed.Any(c => c.X == 3), "but is not sent to the host's other area");
            Check(!ag.Executed.Any(c => c.X == 4), "and the host's order is not run in the player's old area");
            Check(ag.Logs.Count(l => l.StartsWith("Co-op: order not sent: you are in Tavern, the host is in Oleg")) == 1, "the player's log says why, once");

            // the player comes back to the host's area: orders flow again at once
            ag.AreaId = "Oleg"; Fast(0.25, a);
            a.OnLocalCommand("u-amiri", Move("u-amiri", 5)); Fast(1, host, a);
            Check(!a.AreaMismatch && hg.Executed.Count(c => c.X == 5) == 1, "back in the same area, the player's order runs on the host at once");
            host.OnLocalCommand("u-main", Move("u-main", 6)); Fast(1, host, a);
            Check(ag.Executed.Count(c => c.X == 6) == 1, "and the host's runs on the player's copy");

            // the host's check: the host has just arrived elsewhere and the player has not heard yet
            hg.AreaId = "Camp";
            bool sent = a.OnLocalCommand("u-amiri", Move("u-amiri", 7)); Fast(2, host, a);
            Check(sent && !hg.Executed.Any(c => c.X == 7), "an order from a player whose last reported area is not the host's is not run on the host");
            Check(hg.Logs.Any(l => l.StartsWith("Co-op: order from Alice not run: they are in Oleg, the host is in Camp")) && a.LastRefusal.Contains("another area"), "the host logs it and tells the player (" + a.LastRefusal + ")");
            ag.AreaId = "Camp"; Fast(0.25, a);
            a.OnLocalCommand("u-amiri", Move("u-amiri", 8)); Fast(1, host, a);
            Check(hg.Executed.Count(c => c.X == 8) == 1, "once the player is in the new area too, the first order runs (its area goes ahead of it)");
        } finally { a.Stop(); host.Stop(); }
        Console.WriteLine(failed == 0 ? "AREAORDERS PASSED" : "AREAORDERS: " + failed + " FAILED");
        return failed;
    }
}

/// <summary>#23: orders and loot takes that reach the host while it writes a save are replayed once it is back.</summary>
static class SaveHoldTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[savehold] " + what); if (!ok) failed++; }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(4); } }
    static CommandMsg Move(int x) { return new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true, X = x }; }
    public static int Run() {
        const int port = 12892;
        FeatureSwitches.FilePath = null; FeatureSwitches.SetAll(true);
        var hg = new FakeGame("host"); var ag = new FakeGame("a"); var bg = new FakeGame("b");
        var host = new Session(hg); var a = new Session(ag); var b = new Session(bg);
        host.AutoSendSaves = false;
        try {
            host.StartHost(port, "Hosty"); a.Join("127.0.0.1", port, "Alice"); b.Join("127.0.0.1", port, "Bob"); Fast(3, host, a, b);
            host.Assign("u-amiri", a.LocalId); Fast(2, host, a, b);
            Check(a.OwnerOf("u-amiri") == a.LocalId && b.OwnerOf("u-amiri") == a.LocalId, "Alice owns Amiri before the save");

            // 1. an order and a pick-up during the save: held, then carried out once
            hg.Chest["gem"] = 1;
            hg.SaveInProgress = true; hg.InGame = false; Fast(0.5, host, a, b);
            int hostBefore = hg.Executed.Count, bBefore = bg.Executed.Count;
            a.OnLocalCommand("u-amiri", Move(41));
            ag.Inv.Items["gem"] = 1;
            Fast(2, host, a, b);
            Check(hg.Executed.Count == hostBefore && bg.Executed.Count == bBefore && host.HeldWhileSavingCount == 2, "while the host saves, the order and the pick-up are held, not run or relayed (held " + host.HeldWhileSavingCount + ")");
            hg.SaveInProgress = false; hg.InGame = true; Fast(2, host, a, b);
            Check(hg.Executed.Count(c => c.X == 41) == 1, "after the save the host carries out the held order once");
            Check(bg.Executed.Count(c => c.X == 41) == 1, "after the save the order reaches the other player once");
            Check(ag.Executed.Count(c => c.X == 41) == 0, "the sender gets no echo of its own order");
            int chestGem; hg.Chest.TryGetValue("gem", out chestGem);
            Check(chestGem == 0 && hg.Inv.Items.ContainsKey("gem") && hg.Inv.Items["gem"] == 1, "after the save the host takes the picked-up gem from its chest");
            Fast(8, host, a, b);   // past the client's loot grace
            Check(ag.Inv.Items.ContainsKey("gem") && ag.Inv.Items["gem"] == 1, "the gem stays in the player's inventory");
            Check(hg.Logs.Any(l => l.StartsWith("Co-op: held 2 order(s) from Alice while the host saved; replayed 2")), "one host log line says what was held and replayed");
            Check(host.HeldWhileSavingCount == 0, "nothing stays held");

            // 1b. #109: a pause or unpause pressed while the host saves reaches the host too, once it is back
            Fast(2, host, a, b);
            Check(!hg.Paused && !ag.Paused && !bg.Paused, "nobody is paused before the save");
            hg.SaveInProgress = true; hg.InGame = false; Fast(0.5, host, a, b);
            ag.Paused = true; Fast(1.5, host, a, b);   // Alice presses pause while the host writes a save
            Check(bg.Paused && !hg.Paused, "during the save the pause reaches the other player; the host's game cannot take it yet");
            hg.SaveInProgress = false; hg.InGame = true; Fast(5, host, a, b);
            Check(hg.Paused && ag.Paused && bg.Paused, "after the save every copy is paused (host " + hg.Paused + ", Alice " + ag.Paused + ", Bob " + bg.Paused + ")");
            Check(host.PausesAppliedLate == 1 && hg.Logs.Count(l => l.StartsWith("Co-op: Alice paused while the host was saving or loading; applied on the host now")) == 1, "the host's log says whose pause was applied late, once");
            Check(host.PauseByNotice == "Paused by Alice", "the host is told who paused (" + host.PauseByNotice + ")");
            hg.SaveInProgress = true; hg.InGame = false; Fast(0.5, host, a, b);
            bg.Paused = false; Fast(1.5, host, a, b);   // the mirror: Bob unpauses during the next save
            hg.SaveInProgress = false; hg.InGame = true; Fast(5, host, a, b);
            Check(!hg.Paused && !ag.Paused && !bg.Paused, "an unpause pressed during a save unpauses every copy after it (host " + hg.Paused + ", Alice " + ag.Paused + ", Bob " + bg.Paused + ")");
            hg.SaveInProgress = true; hg.InGame = false; Fast(0.5, host, a, b);
            ag.Paused = true; Fast(1.5, host, a, b); bg.Paused = false; Fast(1.5, host, a, b);   // pause, then someone else unpauses: the last one counts
            hg.SaveInProgress = false; hg.InGame = true; Fast(5, host, a, b);
            Check(!hg.Paused && !ag.Paused && !bg.Paused, "two presses during one save: the last one stands on every copy (host " + hg.Paused + ", Alice " + ag.Paused + ", Bob " + bg.Paused + ")");
            hg.Paused = true; Fast(2, host, a, b); hg.Paused = false; Fast(2, host, a, b);
            Check(!ag.Paused && !bg.Paused && host.PausesAppliedLate == 3, "afterwards the host's own pause and unpause travel as before");

            // 2. the host changes area while saving: dropped, and the player is told
            hostBefore = hg.Executed.Count; bBefore = bg.Executed.Count;
            hg.SaveInProgress = true; hg.InGame = false; Fast(0.5, host, a, b);
            a.OnLocalCommand("u-amiri", Move(42)); Fast(1, host, a, b);
            hg.AreaId = "Tavern"; hg.SaveInProgress = false; hg.InGame = true; Fast(2, host, a, b);
            Check(!hg.Executed.Any(c => c.X == 42) && !bg.Executed.Any(c => c.X == 42), "an order held while the host moved to another area is not carried out anywhere");
            Check(a.LastRefusal.Contains("changed area"), "the player is told why (" + a.LastRefusal + ")");
            hg.AreaId = "Oleg"; ag.AreaId = "Oleg"; bg.AreaId = "Oleg"; Fast(2, host, a, b);

            // 3. a save that never ends: dropped after the time limit
            hg.SaveInProgress = true; hg.InGame = false; Fast(0.5, host, a, b);
            a.OnLocalCommand("u-amiri", Move(43)); Fast(Session.HoldWhileSavingSeconds + 2, host, a, b);
            Check(host.HeldWhileSavingCount == 0 && a.LastRefusal.Contains("too long"), "an order held longer than the limit is dropped and the player told (" + a.LastRefusal + ")");
            hg.SaveInProgress = false; hg.InGame = true; Fast(2, host, a, b);
            Check(!hg.Executed.Any(c => c.X == 43), "the dropped order is not carried out later");

            // 3b. a held order that throws when replayed goes through the #47 handling: the player stays, is told
            int failuresBefore = host.HandlerFailures;
            hg.SaveInProgress = true; hg.InGame = false; Fast(0.5, host, a, b);
            a.OnLocalCommand("u-amiri", Move(45)); a.OnLocalCommand("u-amiri", Move(46)); Fast(1, host, a, b);
            hg.ThrowOnExecute = 1; hg.SaveInProgress = false; hg.InGame = true; Fast(2, host, a, b);
            Check(host.HandlerFailures == failuresBefore + 1 && a.Status == "Joined" && host.Players.Count == 3 && a.LastRefusal.Contains("could not carry out"), "a held order that fails when replayed is counted, the player stays joined and is told (" + a.Status + ", " + a.LastRefusal + ")");
            Check(!hg.Executed.Any(c => c.X == 45) && hg.Executed.Count(c => c.X == 46) == 1 && bg.Executed.Count(c => c.X == 46) == 1 && host.HeldWhileSavingCount == 0, "the next held order is still replayed and relayed");

            // 3c. #104: an order that arrives in the frame the host is back from the save runs after the held ones
            hg.SaveInProgress = true; hg.InGame = false; Fast(0.5, host, a, b);
            a.OnLocalCommand("u-amiri", Move(51)); Fast(1, host, a, b);
            Check(host.HeldWhileSavingCount == 1, "order 51 is held while the host saves");
            hg.SaveInProgress = false; hg.InGame = true;   // the save ends; before the host's next frame Alice's next order arrives
            a.OnLocalCommand("u-amiri", Move(52)); a.Update(0.01f); TW.Nap(150);
            host.Update(0.01f);
            Fast(1, host, a, b);
            var hostRan = hg.Executed.Where(c => c.X == 51 || c.X == 52).Select(c => (int)c.X).ToList();
            var bobRan = bg.Executed.Where(c => c.X == 51 || c.X == 52).Select(c => (int)c.X).ToList();
            Check(hostRan.SequenceEqual(new[] { 51, 52 }), "the host runs Alice's orders in the order she gave them (ran: " + string.Join(",", hostRan) + ")");
            Check(bobRan.SequenceEqual(new[] { 51, 52 }), "and the other player gets them in that order (got: " + string.Join(",", bobRan) + ")");
            Check(host.HeldWhileSavingCount == 0, "nothing stays held after the late order");
            a.OnLocalCommand("u-amiri", Move(53)); a.Update(0.01f); TW.Nap(150); host.Update(0.01f);
            Check(hg.Executed.Count(c => c.X == 53) == 1, "with nothing held, an order runs in the frame it arrives (no extra delay)");
            Fast(1, host, a, b);

            // 3d. #106, #110: game-layer requests (toggle, vendor deal, exit) are held too, in order with the orders;
            //     of one toggle switched several times only the newest state is kept
            Func<string, int> got = topic => hg.GameMessages.Count(g => g.StartsWith(a.LocalId + ":" + topic + ":"));
            Func<string, string, string, Dictionary<string, string>> toggle = (unit, guid, on) => new Dictionary<string, string> { { "unit", unit }, { "guid", guid }, { "on", on } };
            int heldBefore = host.HeldReplayed;
            hg.GameMessages.Clear(); hg.Executed.Clear();
            hg.SaveInProgress = true; hg.InGame = false; Fast(0.5, host, a, b);
            a.SendGame("toggles.set", toggle("u-amiri", "power", "1")); Fast(0.25, host, a, b);
            a.SendGame("trade", new Dictionary<string, string> { { "vendor", "u-oleg" }, { "money", "-5" } }); Fast(0.25, host, a, b);
            a.OnLocalCommand("u-amiri", Move(47)); Fast(0.25, host, a, b);
            a.SendGame("toggles.set", toggle("u-amiri", "power", "0")); Fast(0.25, host, a, b);
            a.SendGame("toggles.set", toggle("u-amiri", "rage", "1")); Fast(0.25, host, a, b);
            a.SendGame("exit", new Dictionary<string, string> { { "id", "door" } });
            a.SendGame("chat.note", new Dictionary<string, string> { { "t", "not a request" } });
            Fast(1, host, a, b);
            Check(got("toggles.set") == 0 && got("trade") == 0 && got("exit") == 0 && host.HeldWhileSavingCount == 5, "while the host saves, toggle, deal and exit requests are held, not handed to a game that is not in a game (held " + host.HeldWhileSavingCount + ", game got " + string.Join(" | ", hg.GameMessages.ToArray()) + ")");
            Check(got("chat.note") == 1, "a game message that is not a request is not held");
            hg.SaveInProgress = false; hg.InGame = true; Fast(2, host, a, b);
            Check(got("trade") == 1 && got("exit") == 1 && hg.Executed.Count(c => c.X == 47) == 1, "after the save the deal, the exit and the order are carried out once");
            var toggles = hg.GameMessages.Where(g => g.Contains(":toggles.set:")).ToList();
            Check(toggles.Count == 2 && toggles.Any(g => g.Contains("guid=power") && g.Contains("on=0")) && toggles.Any(g => g.Contains("guid=rage") && g.Contains("on=1")), "of a toggle switched on and off during the save only the newest state reaches the game; another toggle is kept (" + string.Join(" | ", toggles.ToArray()) + ")");
            int iTrade = hg.GameMessages.FindIndex(g => g.Contains(":trade:")), iPower = hg.GameMessages.FindIndex(g => g.Contains("guid=power")), iExit = hg.GameMessages.FindIndex(g => g.Contains(":exit:"));
            Check(iTrade >= 0 && iTrade < iPower && iPower < iExit, "the requests are replayed in the order they were made (deal " + iTrade + ", toggle " + iPower + ", exit " + iExit + ")");
            Check(host.HeldReplayed == heldBefore + 5 && host.HeldWhileSavingCount == 0, "five held messages replayed, nothing stays held (" + (host.HeldReplayed - heldBefore) + ")");
            Check(hg.Logs.Any(l => l.StartsWith("Co-op: held 5 order(s) from ") && l.Contains("replayed 5") && !l.Contains("dropped")), "#325: the episode's log line counts a replaced toggle once: held 5, replayed 5 (" + hg.Logs.LastOrDefault(l => l.StartsWith("Co-op: held ")) + ")");

            // 3d2. #146 (PR #168) with #106: an item use from the inventory window is a request too (#224)
            hg.GameMessages.Clear();
            hg.SaveInProgress = true; hg.InGame = false; Fast(0.5, host, a, b);
            a.SendGame("item.use", new Dictionary<string, string> { { "item", "potion-guid" }, { "user", "u-amiri" }, { "name", "Potion of Cure Light Wounds" } });
            Fast(1, host, a, b);
            Check(got("item.use") == 0 && host.HeldWhileSavingCount == 1, "while the host saves, an item use is held, not handed to a game that is not in a game (held " + host.HeldWhileSavingCount + ", game got " + got("item.use") + ")");
            hg.SaveInProgress = false; hg.InGame = true; Fast(2, host, a, b);
            Check(got("item.use") == 1 && host.HeldWhileSavingCount == 0, "after the save the item use reaches the host's game once, now in a game (game got " + got("item.use") + ")");
            // 3d3. #224: a camp request and the use of a door or lever are held the same way
            hg.GameMessages.Clear();
            hg.SaveInProgress = true; hg.InGame = false; Fast(0.5, host, a, b);
            a.SendGame("camp.ask", new Dictionary<string, string> { { "x", "1" }, { "y", "0" }, { "z", "2" } });
            a.SendGame("local.interact", new Dictionary<string, string> { { "tag", "door-1" }, { "user", "u-amiri" } });
            Fast(1, host, a, b);
            Check(got("camp.ask") == 0 && got("local.interact") == 0 && host.HeldWhileSavingCount == 2, "while the host saves, a camp request and the use of an object are held (held " + host.HeldWhileSavingCount + ")");
            hg.SaveInProgress = false; hg.InGame = true; Fast(2, host, a, b);
            Check(got("camp.ask") == 1 && got("local.interact") == 1 && host.HeldWhileSavingCount == 0, "after the save both reach the host's game once (camp " + got("camp.ask") + ", object " + got("local.interact") + ")");
            hg.SaveInProgress = true; hg.InGame = false; Fast(0.5, host, a, b);
            a.SendGame("camp.ask", new Dictionary<string, string> { { "x", "1" }, { "y", "0" }, { "z", "2" } }); Fast(1, host, a, b);
            hg.GameMessages.Clear();
            hg.AreaId = "Tavern"; hg.SaveInProgress = false; hg.InGame = true; Fast(2, host, a, b);
            Check(got("camp.ask") == 0 && a.LastRefusal.Contains("camping not done") && a.LastRefusal.Contains("changed area"), "a camp request held while the host moved to another area is not carried out there, and the player is told (" + a.LastRefusal + ")");
            hg.AreaId = "Oleg"; ag.AreaId = "Oleg"; bg.AreaId = "Oleg"; Fast(2, host, a, b);
            Check(Session.NotInGameAnswer("item.use") == "item use not done: the host was saving or loading; try again" && Session.NotInGameAnswer("camp.ask").StartsWith("camping not done") && Session.NotInGameAnswer("local.interact").StartsWith("using that object not done"),
                "the host's answer to a request that reaches a game that is not in a game names the request (" + Session.NotInGameAnswer("item.use") + ")");

            // 3e. the host changes area while saving: a deal is refused by name, a toggle is still carried out
            hg.GameMessages.Clear();
            hg.SaveInProgress = true; hg.InGame = false; Fast(0.5, host, a, b);
            a.SendGame("trade", new Dictionary<string, string> { { "vendor", "u-oleg" }, { "money", "-6" } });
            a.SendGame("toggles.set", toggle("u-amiri", "power", "1")); Fast(1, host, a, b);
            hg.AreaId = "Tavern"; hg.SaveInProgress = false; hg.InGame = true; Fast(2, host, a, b);
            Check(got("trade") == 0 && a.LastRefusal.Contains("deal with the vendor not done") && a.LastRefusal.Contains("changed area"), "a deal held while the host moved to another area is not made, and the player is told which request (" + a.LastRefusal + ")");
            Check(got("toggles.set") == 1, "a toggle held while the host moved to another area is still switched");
            hg.AreaId = "Oleg"; ag.AreaId = "Oleg"; bg.AreaId = "Oleg"; Fast(2, host, a, b);

            // 3f. a save that never ends: after the limit the requests go to the game layer, whose handlers refuse them
            hg.GameMessages.Clear();
            hg.SaveInProgress = true; hg.InGame = false; Fast(0.5, host, a, b);
            a.SendGame("toggles.set", toggle("u-amiri", "power", "0"));
            a.SendGame("trade", new Dictionary<string, string> { { "vendor", "u-oleg" }, { "money", "-7" } });
            a.SendGame("item.use", new Dictionary<string, string> { { "item", "potion-guid" }, { "user", "u-amiri" } });   // #224
            Fast(Session.HoldWhileSavingSeconds - 3, host, a, b);
            Check(got("toggles.set") == 0 && got("trade") == 0 && got("item.use") == 0 && host.HeldWhileSavingCount == 3, "requests stay held up to the limit");
            Fast(5, host, a, b);
            Check(got("toggles.set") == 1 && got("trade") == 1 && host.HeldWhileSavingCount == 0 && !hg.InGame, "past the limit the requests are handed to the game layer once, to be refused there (toggle " + got("toggles.set") + ", deal " + got("trade") + ")");
            Check(got("item.use") == 1, "past the limit an item use is handed to the game layer once too, which answers it (#224; got " + got("item.use") + ")");
            hg.SaveInProgress = false; hg.InGame = true; Fast(2, host, a, b);
            Check(got("toggles.set") == 1 && got("trade") == 1 && got("item.use") == 1, "and are not carried out again later");

            // 3g. #199: a prepared spell table sent while the host saves is held; of two for the same book only the newest is replayed
            Func<string, string, string, Dictionary<string, string>> prep = (unit, bk, table) => new Dictionary<string, string> { { "unit", unit }, { "book", bk }, { "prep", table }, { "seq", "1" } };
            hg.GameMessages.Clear();
            hg.SaveInProgress = true; hg.InGame = false; Fast(0.5, host, a, b);
            a.SendGame("spellprep.book", prep("u-amiri", "wizard", "1.0.0=aaaa")); Fast(0.25, host, a, b);
            a.SendGame("spellprep.book", prep("u-amiri", "cleric", "1.0.0=cccc")); Fast(0.25, host, a, b);
            a.SendGame("spellprep.book", prep("u-amiri", "wizard", "1.0.0=bbbb")); Fast(1, host, a, b);
            Check(got("spellprep.book") == 0 && host.HeldWhileSavingCount == 2, "#199: prepared spell tables sent while the host saves are held, the newest per character and book (held " + host.HeldWhileSavingCount + ")");
            hg.SaveInProgress = false; hg.InGame = true; Fast(2, host, a, b);
            var preps = hg.GameMessages.Where(g => g.Contains(":spellprep.book:")).ToList();
            Check(preps.Count == 2 && preps.Any(g => g.Contains("book=wizard") && g.Contains("1.0.0=bbbb")) && preps.Any(g => g.Contains("book=cleric")) && !preps.Any(g => g.Contains("1.0.0=aaaa")) && host.HeldWhileSavingCount == 0,
                "#199: after the save each book's newest table reaches the host's game once, so the save sent after a camp is followed by the player's preparation (" + string.Join(" | ", preps.ToArray()) + ")");

            // 3h. #344: an order (and a pick-up) that reaches the host in its loading screen (an area change or a load,
            // not a save) is neither held nor relayed: the host cannot run it, so nobody does, and the player is told
            Fast(2, host, a, b);
            int loadingBefore = host.OrdersWhileHostLoading, refusalsBefore = a.RefusalsReceived;
            hg.Chest["ring"] = 1;
            hg.InGame = false; Fast(0.5, host, a, b);   // loading, not saving
            a.OnLocalCommand("u-amiri", Move(61)); Fast(1, host, a, b);
            Check(host.OrdersWhileHostLoading == loadingBefore + 1 && host.HeldWhileSavingCount == 0, "#344: an order reaching the host in its loading screen is counted, not held (" + host.OrdersWhileHostLoading + ")");
            Check(!hg.Executed.Any(c => c.X == 61) && !bg.Executed.Any(c => c.X == 61), "#344: it is not run on the host and not relayed to the other player");
            Check(a.RefusalsReceived == refusalsBefore + 1 && a.LastRefusal == "order not done: " + Session.LoadingRefusal, "#344: the player is told (" + a.LastRefusal + ")");
            ag.Inv.Items["ring"] = 1; Fast(1, host, a, b);
            Check(a.LastRefusal == "pick-up not done: " + Session.LoadingRefusal && host.HeldWhileSavingCount == 0, "#344: a pick-up in the host's loading screen is refused too (" + a.LastRefusal + ")");
            hg.InGame = true; Fast(2, host, a, b);
            Check(!hg.Executed.Any(c => c.X == 61) && !bg.Executed.Any(c => c.X == 61), "#344: after the loading screen the order is not carried out late");
            a.OnLocalCommand("u-amiri", Move(62)); Fast(1, host, a, b);
            Check(hg.Executed.Count(c => c.X == 62) == 1 && bg.Executed.Count(c => c.X == 62) == 1, "#344: the next order runs on the host and reaches the other player as usual");
            ag.Inv.Items.Remove("ring"); Fast(8, host, a, b);

            // 3h2. #361: the game's own quicksave or autosave (a loading process tagged Save, not the mod's save) is a
            // save, not a loading screen: an order in it is held and replayed, and the host's lobby keeps its area
            Fast(2, host, a, b);
            string areaBefore = a.HostArea;
            int loadingBefore2 = host.OrdersWhileHostLoading, refusalsBefore2 = a.RefusalsReceived, replayedBefore = host.HeldReplayed;
            hg.GameSaveRunning = true; hg.InGame = false; Fast(0.5, host, a, b);
            Check(hg.SaveInProgress, "#361: the fake game counts its own save as a save in progress");
            a.OnLocalCommand("u-amiri", Move(63)); Fast(1.5, host, a, b);
            Check(host.HeldWhileSavingCount == 1 && host.OrdersWhileHostLoading == loadingBefore2 && a.RefusalsReceived == refusalsBefore2,
                "#361: an order during the game's own save is held, not refused as 'the host was loading' (held " + host.HeldWhileSavingCount + ", refused " + (a.RefusalsReceived - refusalsBefore2) + ", " + a.LastRefusal + ")");
            Check(areaBefore != "" && a.HostArea == areaBefore, "#361: during the game's own save the host's lobby still shows its area ('" + a.HostArea + "')");
            Check(!hg.Executed.Any(c => c.X == 63) && !bg.Executed.Any(c => c.X == 63), "#361: the held order is not run or relayed during the save");
            hg.GameSaveRunning = false; hg.InGame = true; Fast(2, host, a, b);
            Check(hg.Executed.Count(c => c.X == 63) == 1 && bg.Executed.Count(c => c.X == 63) == 1 && host.HeldReplayed == replayedBefore + 1 && host.HeldWhileSavingCount == 0,
                "#361: after the game's own save the order runs once on the host and reaches the other player");
            Fast(1, host, a, b);

            // 3i. #342: the host holds at most HoldWhileSavingMax requests; the ones past it are dropped and the player told
            int droppedBefore = host.HeldDropped;
            hg.Executed.Clear(); bg.Executed.Clear();
            hg.SaveInProgress = true; hg.InGame = false; Fast(0.5, host, a, b);
            for (int i = 0; i < Session.HoldWhileSavingMax + 4; i++) { a.OnLocalCommand("u-amiri", Move(200 + i)); if (i % 8 == 7) Fast(0.25, host, a, b); }
            Fast(1, host, a, b);
            Check(host.HeldWhileSavingCount == Session.HoldWhileSavingMax && host.HeldDropped == droppedBefore + 4 && a.LastRefusal.Contains("too many orders"),
                "#342: past " + Session.HoldWhileSavingMax + " held requests the rest are dropped and the player told (held " + host.HeldWhileSavingCount + ", dropped " + (host.HeldDropped - droppedBefore) + ", " + a.LastRefusal + ")");
            hg.SaveInProgress = false; hg.InGame = true; Fast(2, host, a, b);
            Check(hg.Executed.Count(c => c.X >= 200) == Session.HoldWhileSavingMax && !hg.Executed.Any(c => c.X >= 200 + Session.HoldWhileSavingMax) && host.HeldWhileSavingCount == 0,
                "#342: after the save the held ones run, the dropped ones never (" + hg.Executed.Count(c => c.X >= 200) + " ran)");
            Fast(1, host, a, b);

            // 4. switch off: not held; the host does not run the order, so it does not relay it either (#344) and says so
            FeatureSwitches.Set(FeatureSwitches.SaveHold, false);
            hg.SaveInProgress = true; hg.InGame = false; Fast(0.5, host, a, b);
            hg.GameMessages.Clear();
            a.SendGame("toggles.set", toggle("u-amiri", "power", "1")); Fast(0.5, host, a, b);
            Check(got("toggles.set") == 1 && host.HeldWhileSavingCount == 0, "switch off: a request goes straight to the game layer (which now answers it with a refusal)" + " [got " + got("toggles.set") + " held " + host.HeldWhileSavingCount + " msgs " + string.Join(" | ", hg.GameMessages.ToArray()) + "]");
            a.OnLocalCommand("u-amiri", Move(44)); Fast(1, host, a, b);
            Check(host.HeldWhileSavingCount == 0 && !bg.Executed.Any(c => c.X == 44) && a.LastRefusal == "order not done: " + Session.LoadingRefusal, "switch off: nothing is held; the order is refused, not relayed (#344; " + a.LastRefusal + ")");
            hg.SaveInProgress = false; hg.InGame = true; Fast(1, host, a, b);
            Check(!hg.Executed.Any(c => c.X == 44), "switch off: the host does not run it");
            hg.SaveInProgress = true; hg.InGame = false; Fast(0.5, host, a, b);
            ag.Paused = true; Fast(1.5, host, a, b);
            hg.SaveInProgress = false; hg.InGame = true; Fast(3, host, a, b);
            Check(!hg.Paused && bg.Paused && host.PausesAppliedLate == 3, "switch off: a pause during the save is not applied late on the host (the old behaviour)");
        } finally { FeatureSwitches.SetAll(true); b.Stop(); a.Stop(); host.Stop(); }
        Console.WriteLine(failed == 0 ? "SAVEHOLD PASSED" : "SAVEHOLD: " + failed + " FAILED");
        return failed;
    }
}

/// <summary>#51: a client that cannot store the host's save tells the host and stops asking; the others do not reload again and again.</summary>
static class SaveStoreTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[savestore] " + what); if (!ok) failed++; }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.5) { foreach (var x in s) x.Update(0.5f); TW.Nap(2); } }
    public static int Run() {
        const int port = 12894;
        FeatureSwitches.FilePath = null; FeatureSwitches.SetAll(true);
        var hg = new FakeGame("host"); var ag = new FakeGame("ann"); var bg = new FakeGame("ben");
        var host = new Session(hg); var a = new Session(ag); var b = new Session(bg);
        Action<FakeGame> copyHost = g => { g.PartyLevelSum = hg.PartyLevelSum; g.GameHours = hg.GameHours; g.StoryFlag = hg.StoryFlag; g.AreaId = hg.AreaId; };
        ag.OnLoad = () => copyHost(ag); bg.OnLoad = () => copyHost(bg);
        Check(Session.HidePaths("Could not find a part of the path '/Users/Some One/Library/Saved Games/x.zks.part'.") == "Could not find a part of the path 'x.zks.part'.", "a quoted path with spaces keeps only the file name");
        Check(Session.HidePaths(@"Access to C:\Users\someone\Saved\Coop.zks is denied") == "Access to Coop.zks is denied" && Session.HidePaths("Disk full") == "Disk full", "a bare path keeps only the file name; plain text is unchanged");
        string blocked = TestTemp.New("notafolder");
        File.WriteAllText(blocked, "a file where the save folder should be");
        try {
            host.StartHost(port, "Hosty"); a.Join("127.0.0.1", port, "Ann"); b.Join("127.0.0.1", port, "Ben"); Fast(20, host, a, b);
            host.AutoSendSaves = true;
            Fast(30, host, a, b);
            Check(a.Status == "Joined" && b.Status == "Joined", "both players joined (" + a.Status + ", " + b.Status + ")");
            int saves = hg.SavesStarted, benLoads = bg.Loads, annResyncs = a.StoryResyncs;
            ag.SaveFolder = blocked; ag.StoryFlag = "only on Ann's copy";
            Fast(900, host, a, b);
            Check(a.StoryResyncs - annResyncs == 1, "Ann asks for the host's save once, not again after storing it failed (" + (a.StoryResyncs - annResyncs) + " asks)");
            Check(hg.SavesStarted - saves <= 2 && bg.Loads - benLoads <= 1, "Ben does not reload again and again for Ann's problem (host saves " + (hg.SavesStarted - saves) + ", Ben's loads " + (bg.Loads - benLoads) + ")");
            Check(a.SaveStoreProblem != null && a.SaveNotice.Contains("Sync to Host") && !a.SaveNotice.Contains(Path.GetTempPath().TrimEnd('/')), "Ann is told what to do (" + a.SaveNotice + ")");
            Check(host.Warnings.Any(w => w.StartsWith("Ann could not store the host's save")) && hg.Logs.Count(l => l.StartsWith("Co-op: Ann could not store the save")) >= 1, "the host's window and log name Ann and the reason");
            Check(!host.HandoffPending, "the host does not keep waiting for Ann to load (" + host.HandoffPending + ")");
            ag.SaveFolder = Path.Combine(TestTemp.New("game"), "ann2"); Directory.CreateDirectory(ag.SaveFolder);
            // #112: the game layer's own asks (game over once a minute, level-up, cutscene, area part) are not the button
            string freed = ag.SaveFolder; ag.SaveFolder = blocked;
            benLoads = bg.Loads; saves = hg.SavesStarted;
            for (int min = 0; min < 10; min++) { a.RequestResync(true); if (min == 3) a.RequestResync(); if (min == 5) a.SendResync(false); Fast(60, host, a, b); }
            Check(bg.Loads == benLoads && hg.SavesStarted == saves, "Ben is not made to reload once a minute by Ann's automatic asks (" + (bg.Loads - benLoads) + " loads, " + (hg.SavesStarted - saves) + " host saves)");
            Check(a.SaveStoreProblem != null, "the store problem stays until the button is pressed");
            Check(ag.Logs.Count(l => l.StartsWith("Co-op: not asking for the host's save: it could not be stored here last time")) == 1, "Ann's log says once why nothing was asked");
            ag.SaveFolder = freed;
            int annLoads = ag.Loads;
            a.RequestResync(false, true); Fast(60, host, a, b);
            Check(a.SaveStoreProblem == null && ag.Loads == annLoads + 1 && ag.StoryFlag == hg.StoryFlag, "after freeing space, the button asks again and the save is stored and loaded");
            Check(!Directory.GetFiles(ag.SaveFolder).Any(f => f.EndsWith(".part")), "no partial file is left behind");
        } finally { b.Stop(); a.Stop(); host.Stop(); try { File.Delete(blocked); } catch { } }
        LoadFail();
        Console.WriteLine(failed == 0 ? "SAVESTORE PASSED" : "SAVESTORE: " + failed + " FAILED");
        return failed;
    }

    /// <summary>#105: the save is stored but the automatic load fails on one copy.</summary>
    static void LoadFail() {
        const int port = 12896;
        FeatureSwitches.FilePath = null; FeatureSwitches.SetAll(true);
        var hg = new FakeGame("host"); var ag = new FakeGame("ann"); var bg = new FakeGame("ben");
        var host = new Session(hg); var a = new Session(ag); var b = new Session(bg);
        Action<FakeGame> copyHost = g => { g.PartyLevelSum = hg.PartyLevelSum; g.GameHours = hg.GameHours; g.StoryFlag = hg.StoryFlag; g.AreaId = hg.AreaId; };
        ag.OnLoad = () => copyHost(ag); bg.OnLoad = () => copyHost(bg);
        try {
            host.StartHost(port, "Hosty"); a.Join("127.0.0.1", port, "Ann"); b.Join("127.0.0.1", port, "Ben"); Fast(20, host, a, b);
            host.AutoSendSaves = true;
            Fast(30, host, a, b);
            int saves = hg.SavesStarted, benLoads = bg.Loads, annAsks = a.StoryResyncs;
            ag.LoadWorks = false; ag.StoryFlag = "only on Ann's copy";   // e.g. a campaign Ann's copy lacks, or an unreadable save
            Fast(900, host, a, b);
            Check(bg.Loads - benLoads <= 1 && hg.SavesStarted - saves <= 2, "Ben does not reload again and again because Ann's copy cannot load the save (Ben's loads " + (bg.Loads - benLoads) + ", host saves " + (hg.SavesStarted - saves) + ")");
            Check(a.StoryResyncs - annAsks == 1, "Ann asks once, not again after the load failed (" + (a.StoryResyncs - annAsks) + " asks)");
            Check(a.SaveStoreProblem != null && a.SaveNotice.Contains("Open Load Game"), "Ann is told to load it by hand (" + a.SaveNotice + ")");
            Check(host.Warnings.Any(w => w.StartsWith("Ann could not load the host's save")) && hg.Logs.Any(l => l.StartsWith("Co-op: Ann could not load the save")), "the host's window and log name Ann and say 'load'");
            Check(!host.HandoffPending, "the host does not keep waiting for Ann to load");
            // Ann loads the stored save by hand: in step again, and the automatic asks work again
            copyHost(ag); Fast(30, host, a, b);
            Check(a.SaveStoreProblem == null, "once Ann's copy is in step again (loaded by hand) the stop is lifted");
            ag.LoadWorks = true; int annLoads = ag.Loads;
            ag.StoryFlag = "differs again"; Fast(120, host, a, b);
            Check(ag.Loads == annLoads + 1 && ag.StoryFlag == hg.StoryFlag, "a later difference is settled by an automatic load as before (" + (ag.Loads - annLoads) + " loads)");
        } finally { b.Stop(); a.Stop(); host.Stop(); }
    }
}

/// <summary>#47: a well-formed message the game fails to carry out does not end the sender's connection.</summary>
static class HandlerFailureTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[handlerfail] " + what); if (!ok) failed++; }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(4); } }
    static CommandMsg Move(int x) { return new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true, X = x }; }
    public static int Run() {
        const int port = 12893;
        FeatureSwitches.FilePath = null; FeatureSwitches.SetAll(true);
        var hg = new FakeGame("host"); var ag = new FakeGame("a");
        var host = new Session(hg); var a = new Session(ag);
        host.AutoSendSaves = false;
        Transport raw = null;
        try {
            host.StartHost(port, "Hosty"); a.Join("127.0.0.1", port, "Alice"); Fast(3, host, a);
            host.Assign("u-amiri", a.LocalId); Fast(2, host, a);
            Check(a.OwnerOf("u-amiri") == a.LocalId, "Alice owns Amiri");

            hg.ThrowOnExecute = 1;
            a.OnLocalCommand("u-amiri", Move(51)); Fast(2, host, a);
            Check(a.Mode == SessionMode.Client && a.Status == "Joined" && host.Players.Count == 2, "after one order that throws on the host, the player is still joined (" + a.Mode + ", " + a.Status + ", players " + host.Players.Count + ")");
            Check(host.HandlerFailures == 1 && hg.Logs.Count(l => l.StartsWith("Co-op: could not carry out Command from Alice")) == 1, "the host logs one 'could not carry out' line and counts it");
            Check(!hg.Logs.Any(l => l.StartsWith("Bad network event")), "it is not called a bad network event");
            Check(a.LastRefusal.Contains("could not carry out"), "the player is told the order was not carried out (" + a.LastRefusal + ")");
            a.OnLocalCommand("u-amiri", Move(52)); Fast(2, host, a);
            Check(hg.Executed.Count(c => c.X == 52) == 1 && hg.Executed.Count(c => c.X == 51) == 0, "the next order runs on the host");

            hg.ThrowOnExecute = 5;
            for (int i = 0; i < 5; i++) a.OnLocalCommand("u-amiri", Move(60 + i));
            Fast(2, host, a);
            Check(host.HandlerFailures == 6 && hg.Logs.Count(l => l.StartsWith("Co-op: could not carry out Command")) == 1 && a.Status == "Joined", "more failures in a short time: counted, the log line is rate-limited, still joined");

            // audit R8: a game message's handler that throws is logged per topic: the whole stack once, then rate-limited
            hg.ThrowOnTopic = "hf.one";
            for (int i = 0; i < 3; i++) a.SendGame("hf.one", new Dictionary<string, string> { { "n", i.ToString() } });
            Fast(1, host, a);
            hg.ThrowOnTopic = "hf.two";
            a.SendGame("hf.two", new Dictionary<string, string>());
            Fast(1, host, a);
            var one = hg.Logs.Where(l => l.StartsWith("Game message 'hf.one' from Alice failed: ")).ToList();
            var two = hg.Logs.Where(l => l.StartsWith("Game message 'hf.two' from Alice failed: ")).ToList();
            Check(one.Count == 1 && one[0].Contains("test: handler failed") && one[0].Contains(" at "), "audit R8: three failures of one topic log one line, with the stack (" + one.Count + ")");
            Check(two.Count == 1 && two[0].Contains(" at "), "audit R8: a second failing topic is named and gets its own stack (" + two.Count + ")");
            Fast(Session.HandlerFailureLogSeconds + 1, host, a);
            hg.ThrowOnTopic = "hf.one";
            a.SendGame("hf.one", new Dictionary<string, string>());
            Fast(1, host, a);
            hg.ThrowOnTopic = null;
            one = hg.Logs.Where(l => l.StartsWith("Game message 'hf.one' from Alice failed: ")).ToList();
            Check(one.Count == 2 && !one[1].Contains(" at ") && one[1].Contains("(2 more not logged)") && a.Status == "Joined",
                "audit R8: after the quiet time a short line says how many were left out (" + (one.Count > 1 ? one[1] : "none") + ")");

            hg.ThrowOnExecute = 1000;
            for (int i = 0; i < Session.HandlerFailureLimit + 5; i++) a.OnLocalCommand("u-amiri", Move(100 + i));
            Fast(3, host, a);
            Check(hg.Logs.Any(l => l.StartsWith("Co-op: closing the connection of Alice")) && hg.Logs.Any(l => l.StartsWith("Alice left")), "a connection that keeps failing is still closed, with a reason (failures " + host.HandlerFailures + ")");
            hg.ThrowOnExecute = 0;

            // malformed bytes still end a connection
            raw = new Transport(); raw.Connect("127.0.0.1", port);
            NetEvent ev; int rawConn = -1;
            for (int i = 0; i < 40 && rawConn < 0; i++) { Fast(0.25, host); while (raw.TryDequeue(out ev)) if (ev.Kind == NetEventKind.Connected) rawConn = ev.ConnId; }
            raw.Send(rawConn, Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = "Raw", GameVersion = hg.GameVersion, Mods = hg.OtherMods, ModVersion = hg.ModVersion, Dlcs = hg.Dlcs, HasFingerprint = true, PlayerKey = "raw-key" }));
            Fast(2, host);
            bool joined = host.Players.Any(p => p.Name == "Raw");
            // #342: an order of a kind only the host decides (an attack of opportunity, running away...) is refused even
            // for the sender's own character; an ordinary order for it runs
            if (joined) { host.Assign("u-linzi", host.Players.First(p => p.Name == "Raw").Id); Fast(0.5, host); }
            hg.Executed.Clear();
            raw.Send(rawConn, Protocol.Encode(new Message { Type = MsgType.Command, Command = new CommandMsg { UnitId = "u-linzi", Kind = CommandKind.RunAway, HasPoint = true, X = 777 } }));
            raw.Send(rawConn, Protocol.Encode(new Message { Type = MsgType.Command, Command = new CommandMsg { UnitId = "u-linzi", Kind = CommandKind.Move, HasPoint = true, X = 778 } }));
            Fast(1, host);
            Check(joined && !hg.Executed.Any(c => c.X == 777) && hg.Executed.Count(c => c.X == 778) == 1, "#342: a host-decided order from a client is not run, even for its own character; its ordinary order is (" + string.Join(",", hg.Executed.Select(c => c.Kind + "/" + c.X).ToArray()) + ")");
            raw.Send(rawConn, new byte[] { 99 }); Fast(2, host);
            Check(joined && !host.Players.Any(p => p.Name == "Raw") && hg.Logs.Any(l => l.StartsWith("Bad network event")), "garbage bytes from a joined player still end that connection (joined first: " + joined + ")");

            // #342: a TCP frame header announcing more than Protocol.MaxMessageBytes closes the connection at once; the
            // host neither makes room for nor waits for a body that size
            using (var tcp = new System.Net.Sockets.TcpClient())
            {
                tcp.Connect("127.0.0.1", port + Transport.TestPortOffset);
                var st = tcp.GetStream();
                st.Write(BitConverter.GetBytes(Protocol.MaxMessageBytes + 1), 0, 4); st.Flush();
                bool closed = false;
                for (int i = 0; i < 20 && !closed; i++)   // readable with nothing to read: the host closed it
                {
                    Fast(0.25, host);
                    if (!tcp.Client.Poll(50000, System.Net.Sockets.SelectMode.SelectRead)) continue;
                    if (tcp.Client.Available == 0) closed = true; else st.Read(new byte[tcp.Client.Available], 0, tcp.Client.Available);
                }
                Check(closed, "#342: a frame header longer than the 1 MB limit ends the connection without waiting for its body");
            }
        } finally { if (raw != null) raw.Dispose(); a.Stop(); host.Stop(); }
        Console.WriteLine(failed == 0 ? "HANDLERFAIL PASSED" : "HANDLERFAIL: " + failed + " FAILED");
        return failed;
    }
}

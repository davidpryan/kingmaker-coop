using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>#384: monster knowledge from the host (switch "inspecthost"), game-free. No ports.</summary>
static class InspectwireTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[inspect] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rule(); Host(); Client(); RoundTrip(); Switch(); Wiring(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "INSPECT PASSED" : "INSPECT: " + failed + " FAILED");
        return failed;
    }

    static void Rule()
    {
        Check(Inspectwire.LeaveToHost(true, true, true, true), "joined copy, host decides, switch on, host has sent: its own knowledge check is skipped");
        Check(!Inspectwire.LeaveToHost(false, true, true, true), "the host always rolls");
        Check(!Inspectwire.LeaveToHost(true, false, true, true), "a host that does not decide outcomes: the joined copy rolls");
        Check(!Inspectwire.LeaveToHost(true, true, false, true), "switch off: rolled here as before");
        Check(!Inspectwire.LeaveToHost(true, true, true, false), "nothing from the host yet (its switch is off, an older host): rolled here, never left with no knowledge");
        Check(Inspectwire.Raise(10, 14) && !Inspectwire.Raise(14, 14) && !Inspectwire.Raise(20, 14), "only a higher host value is written (SetCheck keeps the highest)");
    }

    static Dictionary<string, int> T(params object[] kv)
    {
        var d = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < kv.Length; i += 2) d[(string)kv[i]] = (int)kv[i + 1];
        return d;
    }

    static void Host()
    {
        var w = new Inspectwire();
        Check(w.HostTick(0, T("a", 12), 1) == null, "nothing while alone");
        var m = w.HostTick(1, T("a", 12, "b", 0, "c", 7), 2);
        Check(m != null && m["n"] == "2" && m["g0"] == "a" && m["c0"] == "12" && m["g1"] == "c" && m["c1"] == "7", "a join sends every value above 0, sorted");
        Check(w.HostTick(2, T("a", 12, "c", 7), 2) == null, "nothing changed: nothing sent");
        m = w.HostTick(3, T("a", 15, "c", 7), 2);
        Check(m != null && m["n"] == "1" && m["g0"] == "a" && m["c0"] == "15", "a value that rose is sent alone");
        Check(w.HostTick(4, T("a", 11, "c", 7), 2) == null, "a lower value (after a load on the host) is not sent: the save carries it");
        m = w.HostTick(5, T("a", 15, "c", 7), 3);
        Check(m != null && m["n"] == "2", "a new player: all again");
        m = w.HostTick(5 + Inspectwire.ResendSeconds + 1, T("a", 15, "c", 7), 3);
        Check(m != null && m["n"] == "0", "an empty message now and then (a joined copy learns that the host sends)");
        {   // N players: a leave and a join between two ticks keep the count
            var n = new Inspectwire();
            n.HostTick(0, T("a", 12), 3, 2);
            Check(n.HostTick(1, T("a", 12), 3, 2) == null, "N players: same count, nobody new: nothing sent");
            m = n.HostTick(2, T("a", 12), 3, 3);
            Check(m != null && m["n"] == "1", "N players: a newcomer at the same count gets everything again");
        }
        var big = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < Inspectwire.Cap + 10; i++) big["k" + i.ToString("D3")] = 20;
        var w2 = new Inspectwire();
        var m1 = w2.HostTick(0, big, 2); var m2 = w2.HostTick(1, big, 2); var m3 = w2.HostTick(2, big, 2);
        Check(m1["n"] == Inspectwire.Cap.ToString() && m2["n"] == "10" && m3 == null, "more than " + Inspectwire.Cap + " values go in the next tick; none is lost or sent twice");
        Check(w2.EntriesSent == Inspectwire.Cap + 10, "entries counted");
        var w3 = new Inspectwire();
        w3.HostTick(0, T("a", 12), 2); w3.HostTick(1, T("a", 12), 1);
        m = w3.HostTick(2, T("a", 12), 2);
        Check(m != null && m["n"] == "1", "a player who left and joined again gets the table again");
    }

    static void Client()
    {
        var w = new Inspectwire();
        Check(!w.HostSends, "nothing received: the host does not send yet");
        Check(!w.OnMessage(null) && !w.OnMessage(new Dictionary<string, string>()) && !w.HostSends, "unreadable messages are refused");
        Check(!w.OnMessage(new Dictionary<string, string> { { "n", "1" }, { "g0", "a" } }) && w.Pending.Count == 0, "a message missing a value is refused whole");
        Check(!w.OnMessage(new Dictionary<string, string> { { "n", "1" }, { "g0", "a" }, { "c0", "x" } }) && w.Pending.Count == 0, "a value that is not a number is refused whole");
        Check(!w.OnMessage(new Dictionary<string, string> { { "n", (Inspectwire.Cap + 1).ToString() } }), "more entries than the cap: refused");
        Check(w.OnMessage(new Dictionary<string, string> { { "n", "0" } }) && w.HostSends && w.Pending.Count == 0, "an empty message: the host sends");
        w.OnMessage(new Dictionary<string, string> { { "n", "2" }, { "g0", "a" }, { "c0", "12" }, { "g1", "b" }, { "c1", "9" } });
        w.OnMessage(new Dictionary<string, string> { { "n", "1" }, { "g0", "a" }, { "c0", "10" } });
        Check(w.Pending["a"] == 12 && w.Pending["b"] == 9, "waiting values keep the highest per blueprint");
        Check(w.Received == 3, "messages counted");
        w.Reset();
        Check(!w.HostSends && w.Pending.Count == 0 && w.Received == 0, "reset clears everything");
    }

    static void RoundTrip()
    {
        var host = new Inspectwire(); var client = new Inspectwire();
        var table = T("x", 18, "y", 25);
        client.OnMessage(host.HostTick(0, table, 2));
        table["z"] = 30; table["x"] = 21;
        client.OnMessage(host.HostTick(1, table, 2));
        Check(client.Pending.Count == 3 && client.Pending["x"] == 21 && client.Pending["y"] == 25 && client.Pending["z"] == 30, "what the joined copy holds is the host's table");
    }

    static void Switch()
    {
        var f = FeatureSwitches.Find(FeatureSwitches.InspectHost);
        Check(f != null && !f.OptIn && f.Side == "both" && FeatureSwitches.On(FeatureSwitches.InspectHost), "switch 'inspecthost' exists, on by default (fix of a clear bug), set on both copies");
        Check(HookOwners.Patches["InspectPrefix"] == FeatureSwitches.InspectHost && HookOwners.FileDefaults["GameBridge.Inspect.cs"] == FeatureSwitches.InspectHost, "its patch and its lookup belong to it");
    }

    static void Wiring()
    {
        string repo = Repo();
        if (repo == null) { Check(false, "repository folder not found (run from the repository)"); return; }
        string main = File.ReadAllText(Path.Combine(repo, "src/Main.cs"));
        string bridge = File.ReadAllText(Path.Combine(repo, "src/Game/GameBridge.cs"));
        Check(main.Contains("Safely(\"InstallInspectHooks\", () => InstallInspectHooks(harmony));"), "the hook is installed inside Safely(...)");
        Check(main.Contains("\"TryMakeKnowledgeCheck\", new[] { typeof(UnitEntityData) }, \"InspectPrefix\")"), "the prefix is on TryMakeKnowledgeCheck(UnitEntityData)");
        Check(main.Contains("return !GameBridge.InspectLeftToHost();"), "the prefix asks the rule");
        Check(bridge.Contains("InspectTick(session)") && bridge.Contains("InspectMessage(topic, v, fromPlayer)") && bridge.Contains("InspectBotAction(w, session)"), "tick, message and bot action are reachable");
        Check(File.ReadAllText(Path.Combine(repo, "tests/scenarios/inspect-knowledge.txt")).Contains("# features: inspecthost"), "a scenario names the switch");
    }

    static string Repo()
    {
        string d = Directory.GetCurrentDirectory();
        for (int i = 0; i < 6 && d != null; i++, d = Path.GetDirectoryName(d)) if (File.Exists(Path.Combine(d, "src/Main.cs"))) return d;
        return null;
    }
}

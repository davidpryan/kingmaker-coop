using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>Issue #471: at join the host lists everything player 2 must change (game release, mod version, DLC, switches), Mac and Windows.</summary>
static class JoincheckTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[joincheck] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rule(); Wire(); Precheck(); HostRefuses(); HostWelcomes(); BuildCheck(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "JOINCHECK PASSED" : "JOINCHECK: " + failed + " FAILED");
        return failed;
    }

    static JoinFacts F(string game, string mod, string os, string dlcs, string sw)
    {
        return new JoinFacts { Game = game, Mod = mod, Os = os, Dlcs = dlcs == null ? null : dlcs.Split(',').Where(x => x != "").ToList(), Switches = sw };
    }

    static void Rule()
    {
        var mac = F("2.1.7b (macOS 1234)", "0.9.0", "mac", "Tieflings,Varnhold", "-");
        var win = F("2.1.7b (Windows 1234)", "0.9.0", "windows", "Tieflings,Varnhold", "-");
        Check(JoinCheck.MustChange(mac, win, "P2", false).Count == 0, "a Windows copy of the same release, mod and DLC joining a Mac host: nothing to change");
        string note = JoinCheck.SystemsNote(mac, win, "P2");
        Check(note.Contains("a Mac") && note.Contains("Windows") && note.Contains("the same release"), "the two systems are named, the version endings called the same release (" + note + ")");
        Check(JoinCheck.SystemsNote(mac, mac, "P2") == "" && JoinCheck.SystemsNote(mac, F("2.1.7b", "0.9.0", "", null, null), "P2") == "", "same system or unknown: no note");

        var old = F("2.1.6 (Windows)", "0.8.9", "windows", "Varnhold", "-");
        var host = F("2.1.7b (macOS)", "0.9.0", "mac", "Tieflings,Varnhold", PrecheckSw("pithost"));
        List<string> all = JoinCheck.MustChange(host, old, "P2", false);
        Check(all.Count == 4, "game, mod, one DLC and one switch: four changes (" + all.Count + ": " + string.Join(" | ", all.ToArray()) + ")");
        Check(all[0].StartsWith("the game:") && all[0].Contains("2.1.7b") && all[0].Contains("2.1.6") && all[0].Contains("GOG Galaxy"), "the game release first, with how to update on Windows (" + all[0] + ")");
        Check(all[1].Contains("0.8.9") && all[1].Contains("0.9.0") && all[1].Contains("Install Kingmaker Co-op.bat") && all[1].Contains("KingmakerCoop-0.9.0-Windows.zip"), "the mod: the Windows installer of the host's version (" + all[1] + ")");
        Check(all[2].StartsWith("DLC Tieflings: on for the host, off for P2"), "the DLC only the host has (" + all[2] + ")");
        Check(all[3].StartsWith("switch ") && all[3].Contains("pithost") && all[3].Contains("turn it on"), "the both-copies switch on at the host: turn it on (" + all[3] + ")");
        List<string> macJoiner = JoinCheck.MustChange(F("2.1.7b", "0.9.0", "windows", "", "-"), F("2.1.7b", "0.8.9", "mac", "", "-"), "Ann", false);
        Check(macJoiner.Count == 1 && macJoiner[0].Contains(".command") && macJoiner[0].Contains("-Mac.zip"), "a Mac joiner of a Windows host is told the Mac installer (" + string.Join(" | ", macJoiner.ToArray()) + ")");
        Check(JoinCheck.MustChange(host, F("2.1.7b", "0.8.9", "windows", "Tieflings,Varnhold", PrecheckSw("pithost")), "P2", true).Count == 0, "other mod versions allowed: the mod version is not a change");
        Check(JoinCheck.MustChange(host, F("", "0.9.0", "", null, null), "P2", false).Count == 0, "an older build (no game version, DLC or switches sent): nothing guessed");
        List<string> extra = JoinCheck.MustChange(F("2.1.7b", "0.9.0", "", "", "-"), F("2.1.7b", "0.9.0", "", "Tieflings", "-"), "P2", false);
        Check(extra.Count == 1 && extra[0].Contains("on for P2, off for the host"), "a DLC only player 2 has (" + string.Join(" | ", extra.ToArray()) + ")");
        var many = F("2.1.7b", "0.9.0", "", string.Join(",", Enumerable.Range(1, 12).Select(i => "D" + i).ToArray()), "-");
        List<string> capped = JoinCheck.MustChange(many, F("2.1.7b", "0.9.0", "", "", "-"), "P2", false);
        Check(capped.Count == JoinCheck.MaxItems + 1 && capped.Last().StartsWith("4 more"), "at most " + JoinCheck.MaxItems + " changes and a count of the rest (" + capped.Last() + ")");
        string line = JoinCheck.HostLine("P2", all);
        Check(line.StartsWith("To play, P2 must change: 1) the game:") && line.Contains("; 4) switch"), "the host's line numbers them (" + line.Substring(0, Math.Min(80, line.Length)) + "...)");
        Check(JoinCheck.HostLine("P2", new List<string>()) == "" && JoinCheck.JoinerLine(null, false) == "", "nothing to change: no line");
    }

    /// <summary>A both-copies switch name as FeatureSwitches spells it (the test only needs one that exists).</summary>
    static string PrecheckSw(string want)
    {
        string n = FeatureSwitches.BothCopies.FirstOrDefault(x => x.Equals(want, StringComparison.OrdinalIgnoreCase)) ?? FeatureSwitches.BothCopies[0];
        return n;
    }

    static void Wire()
    {
        string facts = JoinCheck.Encode("windows", "a,b");
        var d = JoinCheck.Decode(facts);
        Check(d["os"] == "windows" && d["sw"] == "a,b", "facts text round trip (" + facts + ")");
        Check(JoinCheck.Decode("os=mac;junk;x=;=y;os=again").Count == 2 && JoinCheck.Decode(null).Count == 0, "bad parts skipped, the first value of a key kept");
        Check(JoinCheck.Encode("a;b=c", null) == "os=abc;sw=", "separators are taken out of values");

        var first = Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = "Ann", HasFingerprint = true, ModVersion = "0.9.0", PlayerKey = "k", JoinFacts = facts }));
        Check(first.JoinFacts == facts && first.RejoinOf == 0 && first.PlayerKey == "k" && first.ModVersion == "0.9.0", "Hello: the facts travel after RejoinOf, a first join still has RejoinOf 0");
        var rejoin = Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = "Ann", HasFingerprint = true, PlayerKey = "k", RejoinOf = 5, JoinFacts = facts }));
        Check(rejoin.JoinFacts == facts && rejoin.RejoinOf == 5, "Hello: a reconnect carries both");
        var none = Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = "Ann", HasFingerprint = true, PlayerKey = "k" }));
        Check(none.JoinFacts == "" && none.RejoinOf == 0, "Hello of an older build (no facts): read as before");
        // what an older reader does: it reads RejoinOf (4 bytes) and stops; the facts behind it are left unread
        byte[] withFacts = Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = "Ann", HasFingerprint = true, PlayerKey = "k", JoinFacts = facts });
        byte[] without = Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = "Ann", HasFingerprint = true, PlayerKey = "k" });
        bool prefix = withFacts.Length > without.Length + 4 && without.Select((b, i) => withFacts[i] == b).All(x => x)
            && BitConverter.ToInt32(withFacts, without.Length) == 0;
        Check(prefix, "the new bytes come after everything an older build writes, starting with RejoinOf 0");
    }

    static void Precheck()
    {
        var mac = new Dictionary<string, string> { { "game", "2.1.7b (macOS)" }, { "os", "mac" } };
        var win = new Dictionary<string, string> { { "game", "2.1.7b (Windows)" }, { "os", "windows" } };
        List<PrecheckLine> same = PrecheckRules.GameLines(mac, win, "P2");
        Check(same.Count == 1 && same[0].Mark == PrecheckLine.Fine && same[0].Text.Contains("2.1.7b") && same[0].Text.Contains("Windows"), "Check before playing: a Mac and a Windows copy of one release are fine (" + same[0].Text + ")");
        var older = new Dictionary<string, string> { { "game", "2.1.6" }, { "os", "windows" } };
        List<PrecheckLine> diff = PrecheckRules.GameLines(mac, older, "P2");
        Check(diff.Count == 1 && diff[0].Mark == PrecheckLine.Fix && diff[0].Text.Contains("2.1.6"), "Check before playing: another release is to fix (" + diff[0].Text + ")");
        Check(PrecheckRules.GameLines(new Dictionary<string, string>(), win, "P2").Count == 0, "an older build without the fact: no game line");
        List<PrecheckLine> full = PrecheckRules.Compare(mac, older, "P2");
        Check(full.Any(l => l.Mark == PrecheckLine.Fix && l.Text.StartsWith("Game versions differ")), "the comparison includes the game line");
    }

    static Session Host(out LifeGame hg, out HubNet net, string version, string mod, string os)
    {
        hg = new LifeGame("h") { SaveSeconds = 0, LoadSeconds = 0 };
        hg.GameVersion = version; hg.ModVersion = mod; hg.Dlcs = new List<string> { "Tieflings", "Varnhold" };
        var h = new Session(hg) { AutoSendSaves = false, LocalOs = os };
        h.BothSwitchesState = () => "-";
        net = new HubNet();
        h.StartHost(net, "H", "hosting");
        return h;
    }

    static void Steps(Session h, double secs) { for (double e = 0; e < secs; e += 0.05) { LifeGame.Clock += 0.05; h.Update(0.05f); } }

    static void HostRefuses()
    {
        LifeGame hg; HubNet net;
        Session h = Host(out hg, out net, "2.1.7b (macOS)", "0.9.0", "mac");
        net.Connect(1);
        net.Data(1, Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = "Win", GameVersion = "2.1.6 (Windows)", ModVersion = "0.8.9", Dlcs = new List<string> { "Varnhold" }, HasFingerprint = true, PlayerKey = "k1", JoinFacts = JoinCheck.Encode("windows", "-") }));
        Steps(h, 0.5);
        Message reject = net.To(1).FirstOrDefault(m => m.Type == MsgType.Reject);
        Check(reject != null && reject.Text.StartsWith("game version differs") && reject.Text.Contains("Everything to change before joining again: 1) the game") && reject.Text.Contains("2) the co-op mod") && reject.Text.Contains("3) DLC Tieflings"),
            "a refused Windows joiner is told every change at once (" + (reject == null ? "no reject" : reject.Text) + ")");
        string w = h.Warnings.FirstOrDefault(x => x.StartsWith("To play, Win must change:")) ?? "";
        Check(w.Contains("1) the game") && w.Contains("3) DLC Tieflings") && w.Contains("the host plays on a Mac, Win on Windows"), "the host's window lists them, with both systems (" + w + ")");
        Check(h.Players.Count == 1, "still refused: nobody let in");
        h.Stop();
    }

    static void HostWelcomes()
    {
        LifeGame hg; HubNet net;
        Session h = Host(out hg, out net, "2.1.7b (macOS)", "0.9.0", "mac");
        string sw = FeatureSwitches.BothCopies[0];
        net.Connect(2);
        net.Data(2, Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = "Win", GameVersion = "2.1.7b (Windows)", ModVersion = "0.9.0", Dlcs = new List<string> { "Tieflings", "Varnhold" }, HasFingerprint = true, PlayerKey = "k2", JoinFacts = JoinCheck.Encode("windows", sw) }));
        Steps(h, 0.5);
        Message welcome = net.To(2).FirstOrDefault(m => m.Type == MsgType.Welcome);
        Check(welcome != null && welcome.Text.Contains("To play in step, change: 1) switch") && welcome.Text.Contains("turn it off"), "a Windows joiner of the same release is let in and told the switch to change (" + (welcome == null ? "no welcome" : welcome.Text) + ")");
        Check(h.Warnings.Any(x => x.Contains("(the same release 2.1.7b, e.g. a Mac and a Windows build)")) && h.Warnings.Any(x => x.StartsWith("To play, Win must change: 1) switch")) && !h.Warnings.Any(x => x.Contains("must change") && x.Contains("the game:")),
            "one release on two systems is called the same release, not a change; the switch is listed for the host");
        Check(hg.Logs.Any(l => l.Contains("the host plays on a Mac, Win on Windows")), "the two systems are logged");
        h.Stop();
    }

    // Playtest packaging: one version, two different builds of the dll (a fresh build against an older zip) is refused.
    static void BuildCheck()
    {
        var host = F("2.1.7b (Windows)", "0.9.5", "windows", "Tieflings", "-"); host.Build = "aaaa1111";
        var same = F("2.1.7b (Windows)", "0.9.5", "windows", "Tieflings", "-"); same.Build = "aaaa1111";
        var other = F("2.1.7b (Windows)", "0.9.5", "windows", "Tieflings", "-"); other.Build = "bbbb2222";
        var none = F("2.1.7b (Windows)", "0.9.5", "windows", "Tieflings", "-");
        Check(JoinCheck.MustChange(host, same, "P2", false).Count == 0, "build: same build, nothing to change");
        List<string> d = JoinCheck.MustChange(host, other, "P2", false);
        Check(d.Count == 1 && d[0].Contains("build bbbb2222") && d[0].Contains("aaaa1111"), "build: another build is listed (" + string.Join("|", d.ToArray()) + ")");
        Check(JoinCheck.MustChange(host, other, "P2", true).Count == 0, "build: the host allowing other versions lets it in");
        Check(JoinCheck.MustChange(host, none, "P2", false).Count == 0, "build: an older copy that sends no build is not listed");
        Check(JoinCheck.Decode(JoinCheck.Encode("windows", "-", "aaaa1111"))["bd"] == "aaaa1111" && !JoinCheck.Decode(JoinCheck.Encode("windows", "-")).ContainsKey("bd"), "build: travels in the Hello's facts, absent when unknown");

        string[] builds = { "bbbb2222", "aaaa1111", "", "bbbb2222" };
        bool[] allows = { false, false, false, true };
        bool[] oks = { false, true, true, true };
        for (int n = 0; n < builds.Length; n++)
        {
            LifeGame bg; HubNet bnet;
            Session bh = Host(out bg, out bnet, "2.1.7b (Windows)", "0.9.5", "windows");
            bh.LocalBuildSource = () => "aaaa1111"; bh.AllowOtherModVersions = allows[n];
            bnet.Connect(7);
            bnet.Data(7, Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = "Pal", GameVersion = "2.1.7b (Windows)", ModVersion = "0.9.5", Dlcs = new List<string> { "Tieflings", "Varnhold" }, HasFingerprint = true, PlayerKey = "k7", JoinFacts = JoinCheck.Encode("windows", "-", builds[n]) }));
            Steps(bh, 0.5);
            Message reject = bnet.To(7).FirstOrDefault(m => m.Type == MsgType.Reject);
            bool refused = reject != null && reject.Text.Contains("build " + builds[n]) && reject.Text.Contains("same zip");
            Check(oks[n] ? (reject == null && bh.Players.Count == 2) : (refused && bh.Players.Count == 1), "build: joiner build '" + builds[n] + "' allow=" + allows[n] + (oks[n] ? " is let in" : " is refused naming both builds") + " (" + (reject == null ? "no reject" : reject.Text) + ")");
            bh.Stop();
        }
    }
}

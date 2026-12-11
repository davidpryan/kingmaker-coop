// Game-topic messages with three joined players and the host (fake game, in-memory hub): the topics no other suite
// named. Each is fed the way the network delivers it (a joined copy's transport end), so the real handler runs.
//   save.failed    host: listed once per player per minute, named, trimmed, "load" vs "store", no reason given
//   save.notsent   joined copies: the disk notice, trimmed to 300, a default when no reason came
//   save.got / hostturns.kept / equip.wearer / session.joinask   a malformed or out-of-turn note is ignored and
//                  every copy stays in the session
//   travel.note    joined copies: the line and its trimming, a clear note, the same area, an over-long area
//   dialog.*       game-layer topics: host to all three, and from one joined player to the host with its id only
using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class Topics4Test
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[topics4] " + what); if (!ok) failed++; }

    sealed class P { public string Name; public RecoverFakeGame G; public Session S; public PartyHubEnd End; }

    sealed class Rig
    {
        public readonly RecoverFakeGame HG = new RecoverFakeGame("r4-host");
        public readonly Session H;
        public readonly PartyHub Hub = new PartyHub();
        public readonly List<P> Players = new List<P>();
        public P A, B, C;
        readonly Func<string, Func<string>> _states;
        public Rig(Func<string, Func<string>> switchStates = null)
        {
            _states = switchStates;
            HG.Digest["area"] = "Oleg";
            H = new Session(HG) { ReadySaveMinutes = 0 };
            if (_states != null) { H.BothSwitchesState = _states("Host"); H.ApplyHostSwitches = null; }
            H.StartHost(Hub, "Host", "hosting");
            A = Join("Ann"); B = Join("Bo"); C = Join("Cy");
            Until(() => Players.All(p => p.S.Welcomed), 20);
            foreach (P p in Players) H.Assign(UnitOf(this, p), p.S.LocalId);
            Step(2);
        }
        P Join(string name)
        {
            var p = new P { Name = name, G = new RecoverFakeGame("r4-" + name) };
            p.G.Digest["area"] = "Oleg";
            p.S = new Session(p.G) { PlayerKey = "key-" + name };
            if (_states != null) { p.S.BothSwitchesState = _states(name); p.S.ApplyHostSwitches = null; }
            Players.Add(p);
            P me = p;
            Func<ITransport> connect = () => { me.End = Hub.Connect(); return me.End; };
            p.S.Join(connect(), name, "joining", connect, "mem:" + name);
            return p;
        }
        public IEnumerable<Session> All { get { return new[] { H }.Concat(Players.Select(p => p.S)); } }
        public Action EachTick = () => { };
        public void Step(double seconds) { for (double e = 0; e < seconds; e += 0.05) { EachTick(); foreach (Session s in All.ToList()) s.Update(0.05f); } }
        public bool Until(Func<bool> done, double seconds) { for (double e = 0; e < seconds && !done(); e += 0.25) Step(0.25); return done(); }
        public void Stop() { foreach (Session s in All) s.Stop(); }
        public IEnumerable<RecoverFakeGame> Games { get { return new[] { HG }.Concat(Players.Select(p => p.G)); } }
    }

    public static int Run()
    {
        failed = 0;
        bool seats = FeatureSwitches.On(FeatureSwitches.Seats);
        try { FeatureSwitches.Set(FeatureSwitches.Seats, true); SaveFailed(); SaveNotSent(); Ignored(); Travel(); Dialog(); }
        finally { FeatureSwitches.Set(FeatureSwitches.Seats, seats); }
        Console.WriteLine(failed == 0 ? "TOPICS4 ALL PASSED" : "TOPICS4 " + failed + " FAILED");
        return failed;
    }

    static string UnitOf(Rig r, P p) { return p.Name == "Ann" ? "u-amiri" : p.Name == "Bo" ? "u-linzi" : "u-valerie"; }
    static Dictionary<string, string> V(params string[] kv) { var d = new Dictionary<string, string>(); for (int i = 0; i + 1 < kv.Length; i += 2) d[kv[i]] = kv[i + 1]; return d; }
    /// <summary>The joined copy p sends a game message to the host.</summary>
    static void ToHost(P p, string topic, Dictionary<string, string> v) { p.End.Send(0, Protocol.Encode(new Message { Type = MsgType.Game, Text = topic, Values = v })); }
    /// <summary>The host's message arrives at the joined copy p.</summary>
    static void ToClient(P p, string topic, Dictionary<string, string> v) { p.End.In.Enqueue(new NetEvent { Kind = NetEventKind.Data, ConnId = 0, Data = Protocol.Encode(new Message { Type = MsgType.Game, Text = topic, Values = v }) }); }
    static bool Alive(Rig r) { return r.Players.All(p => p.S.Welcomed) && r.H.Players.Count == 4; }

    static void SaveFailed()
    {
        var r = new Rig();
        ToHost(r.A, Session.SaveFailedTopic, V("why", "not enough disk space on 'C:\\Users\\x\\saves\\a.zks'"));
        ToHost(r.B, Session.SaveFailedTopic, V("why", "locked", "what", "load"));
        ToHost(r.C, Session.SaveFailedTopic, V());
        r.Step(1);
        Func<string, string> line = who => r.H.Warnings.FirstOrDefault(w => w.StartsWith(who + " could not")) ?? "";
        Check(line("Ann").StartsWith("Ann could not store the host's save: not enough disk space"), "savefailed: Ann's failure is listed on the host (" + line("Ann") + ")");
        Check(line("Bo") == "Bo could not load the host's save: locked", "savefailed: Bo's is a load failure (" + line("Bo") + ")");
        Check(line("Cy") == "Cy could not store the host's save: no reason given", "savefailed: no reason: 'no reason given' (" + line("Cy") + ")");
        int n = r.H.Warnings.Count;
        ToHost(r.A, Session.SaveFailedTopic, V("why", "again")); ToHost(r.B, Session.SaveFailedTopic, V("why", "again"));
        r.Step(1);
        Check(r.H.Warnings.Count == n, "savefailed: the same players again within a minute are not listed twice");
        r.Step(Session.SaveFailedRepeatSeconds + 1);
        ToHost(r.A, Session.SaveFailedTopic, V("why", new string('z', 500)));
        r.Step(1);
        Check(line("Ann") != "" && r.H.Warnings.Any(w => w.StartsWith("Ann could not store the host's save: zzz") && w.Length < 260), "savefailed: after a minute a new failure is listed, trimmed to 200 characters");
        Check(Alive(r), "savefailed: all three players are still in the session");
        r.Stop();
    }

    static void SaveNotSent()
    {
        var r = new Rig();
        ToClient(r.A, Session.SaveNotSentTopic, V("why", "the host's save 'x' was cut (12 of 99 KB)"));
        ToClient(r.B, Session.SaveNotSentTopic, V("why", new string('q', 900)));
        ToClient(r.C, Session.SaveNotSentTopic, V());
        r.Step(1);
        Check(r.A.S.DiskNotice.StartsWith("The host could not send a save: the host's save 'x' was cut") && r.A.S.SaveNotice == r.A.S.DiskNotice, "savenotsent: Ann is told why (" + r.A.S.DiskNotice + ")");
        Check(r.B.S.DiskNotice.Length < 500 && r.B.S.DiskNotice.Contains(new string('q', 300)) && !r.B.S.DiskNotice.Contains(new string('q', 301)), "savenotsent: Bo's long reason is cut to 300 characters");
        Check(r.C.S.DiskNotice.Contains("was not written completely"), "savenotsent: Cy, with no reason, gets the default (" + r.C.S.DiskNotice + ")");
        Check(r.H.DiskNotice == "" && Alive(r), "savenotsent: the host's own notice is untouched and all stay in the session");
        r.Stop();
    }

    static void Ignored()
    {
        var r = new Rig();
        // out of turn or malformed: nothing to wait for, nothing breaks
        foreach (P p in r.Players)
        {
            ToHost(p, Session.SaveGotTopic, V("bytes", "12345"));
            ToHost(p, Session.SaveGotTopic, V("bytes", "not a number"));
            ToHost(p, Session.SaveGotTopic, V());
            ToHost(p, "hostturns.kept", V("file", "x.zks"));
            ToHost(p, "hostturns.kept", V());
            ToClient(p, Session.WearerTopic, V("unit", "u-nobody", "slots", "1=sword"));
            ToClient(p, Session.WearerTopic, V("unit", UnitOf(r, p), "slots", "x=bad,=,3"));
            ToClient(p, Session.WearerTopic, V());
            ToClient(p, Session.JoinAskTopic, V("seconds", "30"));
            ToClient(p, Session.JoinAskTopic, V("seconds", "-1"));
        }
        string before = string.Join("|", r.Players.Select(p => p.S.Status).ToArray());
        r.Step(2);
        Check(Alive(r) && r.H.HandlerFailures == 0 && r.Players.All(p => p.S.HandlerFailures == 0), "ignored: save.got, hostturns.kept, equip.wearer and session.joinask out of turn or malformed: no handler fails, everyone stays");
        Check(string.Join("|", r.Players.Select(p => p.S.Status).ToArray()) == before, "ignored: a join question reaching players already in changes nothing");
        r.Stop();
    }


    static void Travel()
    {
        var r = new Rig();
        string area = "Far";
        foreach (P p in r.Players) p.G.AreaId = "Mine";   // not with the host (Oleg): the line stays until they are
        r.Step(1);
        foreach (P p in r.Players) ToClient(p, Session.TravelTopic, V("text", "The host cannot travel: " + new string('t', 400), "area", area));
        r.Step(1);
        Check(r.Players.All(p => p.S.TravelNotice.StartsWith("The host cannot travel") && p.S.TravelNotice.Length == 300), "travel: all three joined copies show the line, cut to 300 characters");
        foreach (P p in r.Players) ToClient(p, Session.TravelTopic, V("text", ""));
        r.Step(1);
        Check(r.Players.All(p => p.S.TravelNotice == ""), "travel: an empty note clears the line on all three");
        string same = r.A.G.AreaId;
        ToClient(r.A, Session.TravelTopic, V("text", "x", "area", same));
        ToClient(r.B, Session.TravelTopic, V("text", "x", "area", new string('a', 201)));
        ToClient(r.C, Session.TravelTopic, V("text", "x"));
        r.Step(1);
        Check(r.A.S.TravelNotice == "" && r.B.S.TravelNotice == "" && r.C.S.TravelNotice == "", "travel: a note for the area the copy is already in, one with an over-long area and one with none are ignored");
        Check(Alive(r), "travel: all stay in the session");
        r.Stop();
    }

    static void Dialog()
    {
        var r = new Rig();
        foreach (string topic in new[] { "dialog.speaker", "dialog.suggested", "dialog.hand" })
        {
            r.H.SendGame(topic, V("who", "1"));
            r.Step(0.5);
            Check(r.Players.All(p => p.G.GameMessages.Any(m => m.StartsWith("0:" + topic + ":"))), "dialog: the host's " + topic + " reaches all three joined copies");
        }
        foreach (string topic in new[] { "dialog.speaker", "dialog.suggested", "dialog.hand" })
        {
            foreach (P p in r.Players)
            {
                string id = p.S.LocalId.ToString();
                p.S.SendGame(topic, V("who", "2"));
                r.Step(0.5);
                bool hostGot = r.HG.GameMessages.Any(m => m.StartsWith(id + ":" + topic + ":"));
                Check(hostGot, "dialog: " + p.Name + "'s " + topic + " reaches the host marked with " + p.Name + "'s id");
            }
        }
        r.Stop();
    }
}

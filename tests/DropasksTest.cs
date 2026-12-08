using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>
/// Weak-spots item 17, part 1: a joined player drops (the connection closed, or silent: only their side noticed) while
/// (1) host decisions (src/Decisions.cs) are flowing that every joined copy waits for, and (2) a tracked request of
/// theirs (a party pick, src/Partyask.cs + src/Hostask.cs) waits at the host (held while the host saves, #106/#446).
/// Three and four players: a host and two or three joined copies, real Sessions on LifeGame over ManyHost (no ports).
/// Checked: the others are not held up, nothing stays kept for the gone player's id, nothing is sent to or counted for
/// them, and a rejoin starts clean. No game.
/// </summary>
static class DropasksTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[dropasks] " + what); if (!ok) failed++; }

    public static int Run() {
        try {
            FeatureSwitches.ResetToDefaults();
            foreach (int joined in new[] { 2, 3 })
                foreach (bool closed in new[] { true, false }) {
                    Decide(joined, closed);
                    HeldAsk(joined, closed);
                }
            foreach (bool seats in new[] { false, true }) Rejoin(3, seats);
            PartyClaim();
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.ResetToDefaults(); }
        Console.WriteLine(failed == 0 ? "DROPASKS PASSED" : "DROPASKS: " + failed + " FAILED");
        return failed;
    }

    /// <summary>The host's side of ManyHost, counting what the host sends to each connection (and the game topics).</summary>
    sealed class CountHost : ITransport {
        public readonly ManyHost Hub = new ManyHost();
        public readonly Dictionary<int, List<string>> Sent = new Dictionary<int, List<string>>();
        public int ConnectionCount { get { return Hub.ConnectionCount; } }
        public void Poll() { Hub.Poll(); }
        public bool TryDequeue(out NetEvent e) { return Hub.TryDequeue(out e); }
        public void Send(int conn, byte[] p) {
            string what;
            try { Message m = Protocol.Decode(p); what = m.Type + (m.Type == MsgType.Game ? ":" + m.Text : ""); } catch (Exception) { what = "?"; }
            List<string> l; if (!Sent.TryGetValue(conn, out l)) Sent[conn] = l = new List<string>();
            l.Add(what);
            Hub.Send(conn, p);
        }
        public void Disconnect(int conn) { Hub.Disconnect(conn); }
        public void Dispose() { }
        public int SentTo(int conn) { List<string> l; return Sent.TryGetValue(conn, out l) ? l.Count : 0; }
        public void Mark() { Sent.Clear(); }
    }

    sealed class Copy { public Session S; public LifeGame G; public string Name, Key; public ManyClient Link; public Hostask Asks = new Hostask(); }

    sealed class Rig {
        public readonly LifeGame HG = new LifeGame("da-h") { SaveSeconds = 6, LoadSeconds = 3 };
        public readonly Session H;
        public readonly CountHost Net = new CountHost();
        public readonly List<Copy> C = new List<Copy>();
        public double T;
        public Rig(int joined) {
            H = new Session(HG) { AutoSendSaves = false, ReadySaveMinutes = 0 };
            H.StartHost(Net, "Hosty", "hosting");
            string[] names = { "Ann", "Bo", "Cy" };
            for (int i = 0; i < joined; i++) C.Add(Join(names[i], "steam-" + (i + 1)));
        }
        public Copy Join(string name, string key) {
            var c = new Copy { G = new LifeGame("da-" + name + "-" + T.ToString("0")) { SaveSeconds = 6, LoadSeconds = 3 }, Name = name, Key = key };
            c.S = new Session(c.G) { PlayerKey = key };
            c.Link = Net.Hub.Connect();
            c.S.Join(c.Link, name, "joining", null, "mem");
            return c;
        }
        public IEnumerable<Session> All { get { yield return H; foreach (Copy c in C) yield return c.S; } }
        public void Step(double seconds) { for (double e = 0; e < seconds; e += 0.02) { LifeGame.Clock += 0.02; T += 0.02; foreach (Session s in All.ToList()) s.Update(0.02f); } }
        public bool Until(Func<bool> done, double seconds) { double end = T + seconds; while (!done() && T < end) Step(0.1); return done(); }
        public void Stop() { foreach (Session s in All.ToList()) { try { s.Stop(); } catch (Exception) { } } }
        public bool Has(int id) { return H.Players.Any(p => p.Id == id); }
        public string Names { get { return string.Join(",", H.Players.Select(p => p.Id + "=" + p.Name).ToArray()); } }
    }

    static void Cut(Copy c, bool closed) { if (closed) c.Link.Disconnect(0); else c.Link.Drop(); }

    // ---------------------------------------------------------------------------------------------------------------
    // (1) host decisions while one joined copy drops

    static void Decide(int joined, bool closed) {
        string tag = (joined + 1) + " players, " + (closed ? "closed" : "silent") + " drop, decisions: ";
        var r = new Rig(joined);
        try {
            bool welcomed = r.Until(() => r.C.All(c => c.S.Welcomed), 15); r.Step(2);
            const string subj = "pick|e";
            var D = r.H.DecideHost;
            D.Decide(Decisions.Script, subj, "1", 0); D.Decide(Decisions.Script, subj, "0", 0);
            bool before = r.Until(() => r.C.All(c => c.S.DecideStore.Waiting(Decisions.Script) == 2), 5);
            Check(welcomed && before, tag + "set up: every joined copy has the host's first two results (" + welcomed + ", " + before + ")");

            Copy gone = r.C[0]; var others = r.C.Skip(1).ToList();
            int goneId = gone.S.LocalId, goneConn = gone.Link.Conn;
            Cut(gone, closed);
            D.Decide(Decisions.Script, subj, "1", 0); D.Decide(Decisions.Script, subj, "1", 0); D.Decide(Decisions.Script, subj, "0", 0);
            double t0 = r.T;
            bool got = r.Until(() => others.All(c => c.S.DecideStore.Waiting(Decisions.Script) == 5), 3);
            Check(got && r.T - t0 < 1 && D.Pending == 0, tag + "the others get the results made after the drop at once (" + (r.T - t0).ToString("0.00") + " s, host queue " + D.Pending + ")");

            if (!closed) {
                // The host has not noticed yet: it keeps sending, and the others keep getting every result in time.
                bool inTime = true;
                for (int i = 0; i < 6 && r.Has(goneId); i++) {
                    r.Step(5);
                    if (!r.Has(goneId)) break;
                    D.Decide(Decisions.Script, subj, "1", 0);
                    int want = others[0].S.DecideStore.Waiting(Decisions.Script) + 1;
                    inTime &= r.Until(() => others.All(c => c.S.DecideStore.Waiting(Decisions.Script) == want), 1);
                }
                Check(inTime, tag + "while the host still counts the silent player, the others get every new result within a second");
            }
            bool noticed = r.Until(() => !r.Has(goneId), closed ? 2 : 90);
            Check(noticed && r.H.Players.Count == joined, tag + "the host notices the drop (" + r.Names + ")");

            r.Net.Mark();
            int had = others[0].S.DecideStore.Waiting(Decisions.Script);
            D.Decide(Decisions.Script, subj, "0", 0);
            bool after = r.Until(() => others.All(c => c.S.DecideStore.Waiting(Decisions.Script) == had + 1), 2);
            r.Step(1);
            Check(after && r.Net.SentTo(goneConn) == 0, tag + "after the drop a new result reaches the others and nothing goes to the gone player's connection (" + r.Net.SentTo(goneConn) + " sends)");
            bool used = others.All(c => {
                var vals = new List<string>();
                for (int i = 0; i < 5; i++) { var a = c.S.DecideStore.Ask(Decisions.Script, subj, false, 0, 0); if (a.Verdict != DecisionVerdict.Use) return false; vals.Add(a.Value); }
                return string.Join("", vals.ToArray()) == "10110";
            });
            Check(used, tag + "each remaining copy uses the host's results in order, the ones made after the drop included");

            // a save handed out for loading after the drop: its epoch goes to the players present only
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(r.HG.SaveFolder, "da.zks"), System.Text.Encoding.UTF8.GetBytes("area:Oleg"));
            long epoch = D.Epoch;
            r.Net.Mark();
            r.H.SendLatestSave();
            bool loaded = r.Until(() => others.All(c => c.S.DecideStore.Epoch == epoch + 1 && c.S.DecideStore.PendingEpoch < 0 && c.G.InGame) && !r.H.HandoffPending, 30);
            int epochMsgs = r.Net.Sent.Where(kv => kv.Key != goneConn).Sum(kv => kv.Value.Count(x => x == "Game:" + Decisions.EpochTopic));
            Check(loaded && D.Epoch == epoch + 1 && r.Net.SentTo(goneConn) == 0 && epochMsgs == others.Count,
                tag + "a save for everyone after the drop: the new epoch goes to the " + others.Count + " present (" + epochMsgs + " sent), they load and take it, the host waits for nobody else (loaded " + loaded + ", pending " + r.H.HandoffPending + ")");
        }
        finally { r.Stop(); }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // (2) a party pick of the dropping player waits at the host (held while the host saves)

    static Dictionary<string, string> PartyAsk(Copy c, double now) {
        return c.Asks.Ask("party", "your party pick", now, 10, new Partyask().MakeAsk(new[] { "u-main", "u-amiri", "u-" + c.Name.ToLowerInvariant() }, "Oleg", false), "story.party");
    }

    static int Asked(LifeGame g, int from) { return g.GameMessages.Count(m => m.StartsWith(from + ":players.party:")); }

    static void HeldAsk(int joined, bool closed) {
        string tag = (joined + 1) + " players, " + (closed ? "closed" : "silent") + " drop, a party pick held at the host: ";
        var r = new Rig(joined);
        try {
            bool welcomed = r.Until(() => r.C.All(c => c.S.Welcomed), 15); r.Step(2);
            Copy gone = r.C[0]; var others = r.C.Skip(1).ToList();
            int goneId = gone.S.LocalId, goneConn = gone.Link.Conn;
            r.HG.BeginSave(); r.Step(0.5);
            foreach (Copy c in r.C) c.S.SendGame("players.party", PartyAsk(c, r.T));
            r.Step(0.5);
            bool held = r.H.HeldWhileSavingCount == joined && r.C.All(c => c.G.GameMessages.Any(m => m.Contains(":" + Hostask.HeldTopic + ":")));
            Check(welcomed && held, tag + "set up: every joined player's pick is held while the host saves and each asker is told (" + r.H.HeldWhileSavingCount + " held)");

            int replayedBefore = r.H.HeldReplayed, droppedBefore = r.H.HeldDropped;
            Cut(gone, closed);
            r.Step(1);
            if (closed) Check(!r.Has(goneId) && r.H.HeldWhileSavingCount == joined - 1 && r.H.HeldDropped == droppedBefore + 1,
                tag + "the host lets the player go and drops their held pick at once; the others' picks wait for the save (" + r.Names + ", " + r.H.HeldWhileSavingCount + " held)");
            r.Net.Mark();
            bool back = r.Until(() => r.HG.InGame && r.H.HeldWhileSavingCount == 0, 15);
            r.Step(1);
            bool othersRan = others.All(c => Asked(r.HG, c.S.LocalId) == 1);
            Check(back && othersRan, tag + "after the save each remaining player's pick reaches the host's game once (" + string.Join(" | ", r.HG.GameMessages.ToArray()) + ")");
            bool othersAcked = others.All(c => c.G.GameMessages.Count(m => m.Contains(":" + Hostask.AckTopic + ":") && m.Contains("for=" + c.S.LocalId)) == 1);
            Check(othersAcked, tag + "each remaining asker gets its own req.ack, so its request ends without the 'no answer' line");
            if (closed) {
                Check(Asked(r.HG, goneId) == 0 && r.H.HeldDropped == droppedBefore + 1 && r.H.HeldReplayed == replayedBefore + others.Count,
                    tag + "the gone player's pick is dropped, not carried out (replayed " + (r.H.HeldReplayed - replayedBefore) + ", dropped " + (r.H.HeldDropped - droppedBefore) + ")");
                Check(r.Net.SentTo(goneConn) == 0 && !r.Net.Sent.Values.Any(l => l.Contains("Game:" + Session.RefusedTopic)),
                    tag + "nothing is sent for it: no refusal, no ack, nothing on the old connection (" + r.Net.SentTo(goneConn) + ")");
            } else {
                // The host cannot know yet: the pick is carried out as the player's (as any order before the silence is noticed).
                Check(Asked(r.HG, goneId) == 1 && r.H.HeldDropped == droppedBefore, tag + "the silent player's pick is carried out like the others' (the host has not noticed)");
                bool noticed = r.Until(() => !r.Has(goneId), 90);
                Check(noticed, tag + "the host notices the silent player later (" + r.Names + ")");
            }
            Check(r.H.HeldWhileSavingCount == 0 && !r.Has(goneId), tag + "nothing stays held for the gone player");
            if (closed) {
                var line = r.HG.Logs.LastOrDefault(l => l.StartsWith("Co-op: held") && l.Contains("dropped"));
                Check(line != null && line.Contains(" from " + gone.Name + " "), tag + "the host's log names the gone player whose held pick was dropped: " + line);
            }
            // the others go on: a new pick of a remaining player is not held or refused because of the gone one
            Copy next = others[0];
            next.Asks.NewEpoch();
            int before = Asked(r.HG, next.S.LocalId);
            next.S.SendGame("players.party", PartyAsk(next, r.T));
            bool ran = r.Until(() => Asked(r.HG, next.S.LocalId) == before + 1, 2);
            Check(ran && r.H.HeldWhileSavingCount == 0, tag + "a later pick of a remaining player goes straight to the host's game");
            Check(!r.H.SendGameTo(goneId, "players.party.answer", new Dictionary<string, string> { { "for", goneId.ToString() } }),
                tag + "an answer the host's game makes later for the gone player goes nowhere");
        }
        finally { r.Stop(); }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // a rejoin starts clean

    static void Rejoin(int joined, bool seats) {
        string tag = (joined + 1) + " players, rejoin (seats " + (seats ? "on" : "off") + "): ";
        FeatureSwitches.Set(FeatureSwitches.Seats, seats);
        var r = new Rig(joined);
        try {
            bool welcomed = r.Until(() => r.C.All(c => c.S.Welcomed), 15); r.Step(2);
            Copy gone = r.C[0]; var others = r.C.Skip(1).ToList();
            int goneId = gone.S.LocalId, goneConn = gone.Link.Conn;
            r.H.DecideHost.Decide(Decisions.Script, "pick|r", "1", 0);
            r.HG.BeginSave(); r.Step(0.5);
            gone.S.SendGame("players.party", PartyAsk(gone, r.T));
            r.Step(0.5);
            bool held = r.H.HeldWhileSavingCount == 1;
            Cut(gone, true);
            bool left = r.Until(() => !r.Has(goneId), 2);
            bool saved = r.Until(() => r.HG.InGame && r.H.HeldWhileSavingCount == 0, 15);
            r.Step(1);
            Check(welcomed && held && left && saved && Asked(r.HG, goneId) == 0, tag + "set up: the gone player's held pick is dropped when the save ends (" + held + ", " + left + ", " + saved + ")");
            r.H.DecideHost.Decide(Decisions.Script, "pick|r", "0", 0);   // made while they are away
            r.Step(1);

            // the same person comes back on a fresh copy
            r.C.Remove(gone);
            r.Net.Mark();
            Copy again = r.Join(gone.Name, gone.Key);
            r.C.Add(again);
            bool in2 = r.Until(() => again.S.Welcomed, 15);
            r.Step(3);
            int newId = again.S.LocalId;
            Check(in2 && r.H.Players.Count == joined + 1 && r.H.Players.Count(p => p.Name == gone.Name) == 1 && (seats ? newId == goneId : newId != goneId),
                tag + "back once, " + (seats ? "on the same id" : "on a new id") + " (" + goneId + " -> " + newId + "; " + r.Names + ")");
            List<string> toNew; if (!r.Net.Sent.TryGetValue(again.Link.Conn, out toNew)) toNew = new List<string>();
            Check(!toNew.Any(x => x == "Game:" + Hostask.AckTopic || x == "Game:" + Hostask.HeldTopic || x == "Game:players.party.answer" || x == "Game:" + Session.RefusedTopic),
                tag + "the rejoined copy gets no answer, ack, hold note or refusal for the request its old copy made");
            Check(again.S.DecideStore.Waiting(Decisions.Script) == 0 && Asked(r.HG, newId) == 0 && r.H.HeldWhileSavingCount == 0,
                tag + "it starts with no old results waiting and nothing held for it (" + again.S.DecisionsReport(Decisions.Script) + ")");
            r.H.DecideHost.Decide(Decisions.Script, "pick|n", "1", 0);
            bool all = r.Until(() => r.C.All(c => c.S.DecideStore.Ready(Decisions.Script, "pick|n")), 3);
            Check(all, tag + "a new result reaches every copy, the rejoined one included");
            again.S.SendGame("players.party", PartyAsk(again, r.T));
            bool asked = r.Until(() => Asked(r.HG, newId) == 1, 2);
            bool acked = r.Until(() => again.G.GameMessages.Count(m => m.Contains(":" + Hostask.AckTopic + ":") && m.Contains("for=" + newId)) == 1, 2);
            Check(asked && acked && r.Net.SentTo(goneConn) == 0, tag + "its new pick is taken and answered on its new connection only");
        }
        finally { r.Stop(); FeatureSwitches.ResetToDefaults(); }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // n-edge A5's party claim (host, src/Firstclaim.cs): a gone player's claim does not refuse the others

    static void PartyClaim() {
        var claim = new Firstclaim(10);
        var present = new HashSet<int> { 1, 2, 3 };
        claim.Took("a,b", null, 1, "Ann", 0);
        Check(claim.Refuses("a,c", 2, 3, id => present.Contains(id)), "party claim: another player's different pick within the hold is refused while the first is here");
        present.Remove(1);
        Check(!claim.Refuses("a,c", 2, 4, id => present.Contains(id)), "party claim: once the first player has left, the others' picks are not refused in their name");
        Check(claim.Refuses("a,c", 2, 4), "party claim: without a presence test the rule is as before");
        string players = System.IO.File.ReadAllText(System.IO.Path.Combine(Root(), "src/Game/GameBridge.Players.cs"));
        Check(players.Contains("_partyClaim.Refuses(PartyClaimKey(Value(v, \"ids\")), fromPlayer, Time.realtimeSinceStartup, claimer => Session.Players.Any(pl => pl.Id == claimer))"),
            "party claim: the host's game part asks whether the claimer is still here");
    }

    static string Root() {
        string root = System.IO.Directory.GetCurrentDirectory();
        while (root != null && !System.IO.File.Exists(System.IO.Path.Combine(root, "AGENTS.md"))) root = System.IO.Path.GetDirectoryName(root);
        return root ?? ".";
    }
}

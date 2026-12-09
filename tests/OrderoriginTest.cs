using System;
using System.Linq;
using System.Threading;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>Design #436 (docs/design/order-origin.md): where an order came from. TCP port 12997 (step 7).</summary>
static class OrderoriginTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[orderorigin] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Classify(); Tags(); Counts(); Switch(); Scopes(); Routes(); FollowUps(); RemoteQueued(); Away(); Summons(12997); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { OrderScopes.ResetForTests(); }
        Console.WriteLine(failed == 0 ? "ORDERORIGIN PASSED" : "ORDERORIGIN: " + failed + " FAILED");
        return failed;
    }

    static OrderOrigin C(OrderFacts f) { return Orderorigin.Classify(f); }

    /// <summary>One row per order source of the design's section 2 (U1-M1), with the facts each one has.</summary>
    static void Classify()
    {
        Check(C(new OrderFacts()) == OrderOrigin.Unknown, "no fact: unknown (treated as today)");
        Check(C(new OrderFacts { CreatedByPlayer = true }) == OrderOrigin.PlayerUi, "U1 click on the ground, a unit or an object: player");
        Check(C(new OrderFacts { InClickScope = true }) == OrderOrigin.PlayerUi, "U2 ability or action-bar click (UI scope, step 2): player");
        Check(C(new OrderFacts { SelectedWithInput = true }) == OrderOrigin.PlayerUi, "U2 without the scope: selected + input this frame, player (guessed)");
        Check(C(new OrderFacts { AiAction = true }) == OrderOrigin.GameAi, "A1 the AI brain's order: game AI");
        Check(C(new OrderFacts { ConfusionOrder = true, Confused = true, NotDirectlyControllable = true }) == OrderOrigin.GameAi, "A2 confusion's forced order: game AI");
        Check(C(new OrderFacts { AiAction = true, Confused = true, NotDirectlyControllable = true }) == OrderOrigin.GameAi, "A2 the brain's attack in a forced round (#428): game AI");
        Check(C(new OrderFacts { Panicked = true, NotDirectlyControllable = true }) == OrderOrigin.GameAi, "A3 fear's flee move (not directly controllable): game AI");
        Check(C(new OrderFacts { InAiScope = true, Panicked = true }) == OrderOrigin.GameAi, "A3 inside the fear controller (scope, step 2): game AI");
        Check(C(new OrderFacts { AiAction = true, NotDirectlyControllable = true }) == OrderOrigin.GameAi, "A4 a dominated companion's brain order: game AI");
        Check(C(new OrderFacts { NotDirectlyControllable = true }) == OrderOrigin.GameAi, "A5 a summon's follow-master move or an enemy's roaming: game AI");
        Check(C(new OrderFacts { InScript = true }) == OrderOrigin.Script, "S1 an ActionList's RunCommand (scope, step 2): script");
        Check(C(new OrderFacts { Cutscene = true }) == OrderOrigin.Script, "S2 a cutscene command's move: script");
        Check(C(new OrderFacts { HostDecidedType = true }) == OrderOrigin.Reaction, "R1 an attack of opportunity: reaction");
        Check(C(new OrderFacts { FollowUp = true }) == OrderOrigin.Reaction, "R2 a charge's attack or a touch queued by the running order (step 2+): reaction");
        Check(C(new OrderFacts { CreatedByPlayer = true }) == OrderOrigin.PlayerUi, "R3 a camp move from a click: player");
        Check(C(new OrderFacts { Remote = true, CreatedByPlayer = true }) == OrderOrigin.Remote, "M1 the mod's own replay: remote");

        // Precedence (design section 5).
        Check(C(new OrderFacts { Remote = true, HostDecidedType = true, InScript = true, AiAction = true }) == OrderOrigin.Remote, "remote beats every other fact");
        Check(C(new OrderFacts { HostDecidedType = true, Cutscene = true, AiAction = true }) == OrderOrigin.Reaction, "a host-decided kind beats script and AI");
        Check(C(new OrderFacts { InScript = true, AiAction = true, Confused = true, NotDirectlyControllable = true }) == OrderOrigin.Script, "a confused unit's click-free AI order inside an ActionList is script");
        Check(C(new OrderFacts { AiAction = true, CreatedByPlayer = true }) == OrderOrigin.GameAi, "AI beats a click flag");
        Check(C(new OrderFacts { NotDirectlyControllable = true, CreatedByPlayer = true }) == OrderOrigin.GameAi, "a unit the rules took away is never a player's, even with a click flag");
        Check(C(new OrderFacts { Confused = true, CreatedByPlayer = true }) == OrderOrigin.PlayerUi, "a confused character in an act-normally round (controllable): the player's click stays the player's");
        Check(C(new OrderFacts { Confused = true }) == OrderOrigin.Unknown, "being confused alone names no origin");
    }

    static void Tags()
    {
        Func<OrderFacts, string> T = f => Orderorigin.Tag(Orderorigin.Classify(f), f);
        Check(T(new OrderFacts { CreatedByPlayer = true }) == "player", "tag: player");
        Check(T(new OrderFacts { SelectedWithInput = true }) == "player, guessed", "tag: a click known only from the input guess is marked guessed");
        Check(T(new OrderFacts { AiAction = true }) == "ai", "tag: party AI helping its owner");
        Check(T(new OrderFacts { AiAction = true, Confused = true }) == "ai, control lost", "tag: confused is control lost");
        Check(T(new OrderFacts { AiAction = true, Panicked = true }) == "ai, control lost", "tag: panicked is control lost");
        Check(T(new OrderFacts { NotDirectlyControllable = true }) == "ai, control lost", "tag: not directly controllable is control lost");
        Check(T(new OrderFacts { Cutscene = true }) == "script, cutscene" && T(new OrderFacts { InScript = true, Cutscene = true }) == "script", "tag: cutscene and script");
        Check(T(new OrderFacts { HostDecidedType = true }) == "reaction" && T(new OrderFacts { FollowUp = true }) == "reaction, follow-up", "tag: reaction and follow-up");
        Check(T(new OrderFacts { Remote = true }) == "remote" && T(new OrderFacts()) == "unknown", "tag: remote and unknown");
        Check(Orderorigin.Typed("UnitAttack", "ai, control lost") == "UnitAttack [ai, control lost]" && Orderorigin.Typed("UnitAttack", null) == "UnitAttack", "the log line's type part, and as before without a tag");
        Check(!Orderorigin.ControlLost(new OrderFacts { AiAction = true }) && Orderorigin.ControlLost(new OrderFacts { Confused = true }), "control lost only from the unit's state");
        // The bot's last-order still finds the verdicts it looked for before (e.g. "host decides").
        var log = new OrderLog();
        log.Add("u1", Orderorigin.Typed("UnitAttack", "ai, control lost") + ": host decides: run and sent", 1);
        Check(log.Answer("u1", "A", "host decides", 2).StartsWith("ok: ") && log.Answer("u1", "A", "[ai, control lost]", 2).StartsWith("ok: "), "last-order expect matches the verdict and the tag");
    }

    static void Counts()
    {
        var c = new OrderOriginCounts();
        Check(c.Answer(true) == "ok: 0 orders classified", "counts: none yet passes no-unknown");
        c.Add("ai", "UnitAttack"); c.Add("ai", "UnitAttack"); c.Add("player", "UnitMoveTo"); c.Add("unknown", "UnitUseAbility");
        Check(c.Total == 4 && c.Unknown == 1, "counts: total and unknown");
        Check(c.Line() == "4 orders: ai 2, player 1, unknown 1 (unknown: UnitUseAbility 1)", "counts line (" + c.Line() + ")");
        Check(c.Answer(false).StartsWith("ok: ") && c.Answer(true).StartsWith("fail: 1 unknown, "), "no-unknown fails when one was unknown");
        c.Add(null, "x"); c.Add("", "x");
        Check(c.Total == 4, "an order without a tag (switch off, read failed) is not counted");
        for (int i = 0; i < 200; i++) c.Add("t" + i, "T" + i);
        Check(c.Line().Split(',').Length <= OrderOriginCounts.MaxKeys + 2 && c.Total == 204, "counts stay bounded, totals keep counting");
        c.Clear();
        Check(c.Total == 0 && c.Line() == "0 orders classified", "clear");
    }

    static void Switch()
    {
        var info = FeatureSwitches.Find(FeatureSwitches.OrderOrigin);
        Check(info != null && !info.OptIn && FeatureSwitches.On(FeatureSwitches.OrderOrigin) && info.Side == "both", "switch 'orderorigin' exists, default on (log only), both copies");
        Check(!FeatureSwitches.BothCopies.Contains(FeatureSwitches.OrderOrigin), "log only: not a switch both copies must agree on");
    }
    /// <summary>Step 2: the scope counters the hooks set, as OnLocalRun reads them.</summary>
    static void Scopes()
    {
        OrderScopes.ResetForTests();
        Func<OrderFacts, OrderOrigin> Cs = f => Orderorigin.Classify(OrderScopes.With(f));
        Check(Cs(new OrderFacts()) == OrderOrigin.Unknown, "scopes: none open, no origin");
        OrderScopes.Enter(OrderScopes.Kind.Click);
        Check(Cs(new OrderFacts()) == OrderOrigin.PlayerUi && Orderorigin.Tag(OrderOrigin.PlayerUi, OrderScopes.With(new OrderFacts())) == "player", "U2: an action-bar or ability click (scope) is the player's, not guessed");
        OrderScopes.Enter(OrderScopes.Kind.Script);
        Check(Cs(new OrderFacts()) == OrderOrigin.Script, "a script run from inside a click (an object's action list) is a script");
        OrderScopes.Exit(OrderScopes.Kind.Script);
        OrderScopes.Exit(OrderScopes.Kind.Click);
        Check(Cs(new OrderFacts()) == OrderOrigin.Unknown, "scopes close");
        OrderScopes.Enter(OrderScopes.Kind.Script); OrderScopes.Enter(OrderScopes.Kind.Script); OrderScopes.Exit(OrderScopes.Kind.Script);
        Check(OrderScopes.InScript, "nested ActionLists: still in a script after the inner one ends");
        OrderScopes.Exit(OrderScopes.Kind.Script); OrderScopes.Exit(OrderScopes.Kind.Script);
        Check(!OrderScopes.InScript, "an extra exit does not go below zero");
        OrderScopes.Enter(OrderScopes.Kind.Script);
        Check(OrderScopes.InScript, "entered again");
        OrderScopes.Enter(OrderScopes.Kind.Ai);
        Check(Cs(new OrderFacts { Panicked = true }) == OrderOrigin.Script && OrderScopes.InAi, "script wins over an AI scope");
        OrderScopes.Exit(OrderScopes.Kind.Script);
        Check(Cs(new OrderFacts { Panicked = true }) == OrderOrigin.GameAi, "A3: the fear controller's flee move (AI scope) is game AI");
        int leaked = OrderScopes.Leaked;
        OrderScopes.FrameStart();
        Check(!OrderScopes.InAi && !OrderScopes.InScript && !OrderScopes.InClick && OrderScopes.Leaked == leaked + 1, "a frame start closes a scope whose postfix did not run, and counts it");
        OrderScopes.FrameStart();
        Check(OrderScopes.Leaked == leaked + 1, "a clean frame counts nothing");
        Check(HookOwners.Patches["OrderoriginFearPrefix"] == FeatureSwitches.OrderOrigin && HookOwners.Patches["OrderoriginClickPostfix"] == FeatureSwitches.OrderOrigin, "the new hooks belong to orderorigin");
    }
    static OrderRoute R(OrderFacts f, bool isParty, RouteSwitches s) { return Orderorigin.Route(Orderorigin.Classify(f), f, isParty, s); }

    /// <summary>Design section 3: the routing rows built so far (step 3: control-lost game AI to the host).</summary>
    static void Routes()
    {
        var off = new RouteSwitches();
        var on = new RouteSwitches { HostControlLost = true };
        var confusedAi = new OrderFacts { AiAction = true, Confused = true, NotDirectlyControllable = true };
        var forced = new OrderFacts { ConfusionOrder = true, Confused = true, NotDirectlyControllable = true };
        var panicked = new OrderFacts { Panicked = true, NotDirectlyControllable = true, InAiScope = true };
        var dominated = new OrderFacts { AiAction = true, NotDirectlyControllable = true };
        var partyAi = new OrderFacts { AiAction = true };
        var click = new OrderFacts { CreatedByPlayer = true };
        Check(R(confusedAi, true, off) == OrderRoute.AsToday && R(forced, true, off) == OrderRoute.AsToday, "step 3 off: today's rule (the #428 fallback decides confusion)");
        Check(R(confusedAi, true, on) == OrderRoute.HostDecides, "#428: the brain's attack for a confused P2 character is the host's");
        Check(R(forced, true, on) == OrderRoute.HostDecides, "confusion's own forced order is the host's (the narrow rule's case)");
        Check(R(panicked, true, on) == OrderRoute.HostDecides, "fear's flee move is the host's");
        Check(R(dominated, true, on) == OrderRoute.HostDecides, "a dominated companion's brain order is the host's");
        Check(R(partyAi, true, on) == OrderRoute.AsToday, "the party AI helping its owner (control not lost) stays the owner's");
        Check(R(click, true, on) == OrderRoute.AsToday, "a player's click stays the owner's");
        Check(R(new OrderFacts { CreatedByPlayer = true, Confused = true }, true, on) == OrderRoute.AsToday, "an act-normally round's click (confused but controllable) stays the owner's");
        Check(R(confusedAi, false, on) == OrderRoute.AsToday, "non-party units: the host's already, not routed");
        Check(R(new OrderFacts { Remote = true, Confused = true, NotDirectlyControllable = true }, true, on) == OrderRoute.AsToday, "a replayed order is never routed");
        Check(R(new OrderFacts { HostDecidedType = true, Panicked = true }, true, on) == OrderRoute.AsToday, "a host-decided kind: today's rule already makes it the host's");
        var scripts = new RouteSwitches { HostControlLost = true, HostScripts = true };
        Check(R(new OrderFacts { InScript = true }, true, on) == OrderRoute.AsToday, "step 4 off: a script's order follows today's rule");
        Check(R(new OrderFacts { InScript = true }, true, scripts) == OrderRoute.HostDecides, "S1: an ActionList's RunCommand for P2's character is the host's");
        Check(R(new OrderFacts { Cutscene = true }, true, scripts) == OrderRoute.HostDecides, "S2 (#444): a background cutscene's move for P2's character is the host's");
        Check(R(new OrderFacts { InScript = true, CreatedByPlayer = true, InClickScope = true }, true, scripts) == OrderRoute.HostDecides, "a script run by a click (a lever's action list) is the host's, not the clicker's");
        Check(R(new OrderFacts { Cutscene = true }, false, scripts) == OrderRoute.AsToday, "a script's order for an NPC: the host's already");
        Check(R(new OrderFacts { InScript = true, Remote = true }, true, scripts) == OrderRoute.AsToday, "the host's script order replayed on a joined copy runs (remote)");
        var info = FeatureSwitches.Find(FeatureSwitches.OrderHost);
        Check(info != null && info.OptIn && FeatureSwitches.On(FeatureSwitches.OrderHost) && info.Side == "both" && FeatureSwitches.BothCopies.Contains(FeatureSwitches.OrderHost), "switch 'orderhost': opt-in, on by default, both copies, in BothCopies");
    }
    /// <summary>Step 5 (#443): follow-ups marked per order object, routed to run locally.</summary>
    /// <summary>An order applied for another copy that the game queued starts later through the same hook: it must run, not be
    /// cancelled as this copy's own (src/Game/GameBridge.Remotequeue.cs; PC run of sr-wait on 4 copies).</summary>
    static void RemoteQueued()
    {
        string g = System.IO.File.ReadAllText(System.IO.Path.Combine("src", System.IO.Path.Combine("Game", "GameBridge.cs")));
        string q = System.IO.File.ReadAllText(System.IO.Path.Combine("src", System.IO.Path.Combine("Game", "GameBridge.Remotequeue.cs")));
        int run = g.IndexOf("public bool OnLocalRun(");
        int mark = g.IndexOf("if (ApplyingRemote) { if (cmd != null) RemoteRunMark(cmd); return true; }", run);
        int queued = g.IndexOf("if (RemoteRunQueued(cmd)) return true;", run);
        int session = g.IndexOf("session.OnLocalCommand(", run);
        Check(run >= 0 && mark > run && queued > mark && session > queued, "remote queued: OnLocalRun marks every order applied for another copy and lets a marked one through before the owner rule");
        Check(q.Contains("ConditionalWeakTable<object, object> _remoteRun"), "remote queued: marks are weak, per order object (no game type in the field)");
        Check(g.Contains("try { RemoteRun(unit, cmd); }") && !g.Contains("try { unit.Commands.Run(cmd); }"), "remote queued: a remote order goes through RemoteRun");
        Check(q.Contains("new object[] { cmd, false, true }") && q.Contains("RemoteQueueHeld(commands)"), "remote queued: with an earlier remote order queued, the new one keeps the queue (doNotClearQueue)");
    }

    static void FollowUps()
    {
        var m = new FollowUpMarks();
        object charge = new object(), touch = new object(), click = new object();
        m.Mark(charge, 10); m.Mark(touch, 10); m.Mark(charge, 11);
        Check(m.Count == 2, "a mark per order object, a second mark of the same object is not added");
        Check(!m.Take(click, 12), "an order nobody queued first is no follow-up");
        Check(m.Take(charge, 12) && !m.Take(charge, 12), "a marked order is a follow-up once (taken when it reaches OnLocalRun)");
        Check(!m.Take(touch, 10 + FollowUpMarks.KeepSeconds + 1) && m.Count == 0, "a mark older than " + FollowUpMarks.KeepSeconds + " s is gone");
        for (int i = 0; i < FollowUpMarks.Max + 10; i++) m.Mark(new object(), 50);
        Check(m.Count == FollowUpMarks.Max, "at most " + FollowUpMarks.Max + " marks kept");
        Check(!m.Take(null, 50), "null is no follow-up");

        var on = new RouteSwitches { HostControlLost = true, HostScripts = true, LocalFollowUps = true };
        var noStep5 = new RouteSwitches { HostControlLost = true, HostScripts = true };
        var followUp = new OrderFacts { FollowUp = true };
        Check(R(followUp, true, on) == OrderRoute.LocalOnly, "#443: a P2 character's charge attack on the host runs there, not cancelled, not sent");
        Check(R(followUp, false, on) == OrderRoute.LocalOnly, "an enemy's follow-up: each copy runs its own too (the outcome is the host's)");
        Check(R(followUp, true, noStep5) == OrderRoute.AsToday, "step 5 off: today's rule (owner runs and sends, others cancel)");
        Check(R(new OrderFacts { FollowUp = true, HostDecidedType = true }, true, on) == OrderRoute.AsToday, "a host-decided kind queued first stays the host's");
        Check(R(new OrderFacts { FollowUp = true, Confused = true, NotDirectlyControllable = true, AiAction = true }, true, on) == OrderRoute.LocalOnly, "a follow-up beats control lost (its parent was already the host's call)");
        Check(R(new OrderFacts { FollowUp = true, Remote = true }, true, on) == OrderRoute.AsToday, "a replayed order is never routed");
        Check(HookOwners.Patches["OrderoriginFollowUpPrefix"] == FeatureSwitches.OrderOrigin, "the follow-up hook belongs to orderorigin");
    }
    /// <summary>Step 6 (#378, switch "owneraway"): the party AI of an away owner's characters is the host's.</summary>
    static void Away()
    {
        Check(!Orderorigin.IsAwayCode("") && Orderorigin.IsAwayCode(Activity.Window) && Orderorigin.IsAwayCode(Activity.Esc) && Orderorigin.IsAwayCode(Activity.Away), "away: a window, the Esc menu, out of focus");
        Check(!Orderorigin.IsAwayCode(Activity.GameOver) && !Orderorigin.IsAwayCode(Activity.GameOverMain), "away: not the game-over screen (player 2 plays on there)");
        Check(Orderorigin.OwnerAwayFor(true, 2, 1, "", Activity.Window), "host: P2 is in the inventory (keep-alive)");
        Check(!Orderorigin.OwnerAwayFor(true, 2, 1, Activity.Window, ""), "host: the host's own window says nothing about P2");
        Check(Orderorigin.OwnerAwayFor(false, 2, 2, Activity.Away, ""), "P2's copy: its own window or background");
        Check(Orderorigin.OwnerAwayFor(false, 3, 2, "", Activity.Window), "U4: a joined copy knows a third player's activity from the host's records");
        Check(!Orderorigin.OwnerAwayFor(false, 3, 2, Activity.Window, ""), "U4: a joined copy's own window says nothing about a third player");
        Check(Orderorigin.AwayWord("inventory").StartsWith("away (") && Orderorigin.AwayWord("") == "present" && Orderorigin.AwayWord(Activity.GameOver).StartsWith("present ("),
            "the bot's last-order tail: away in a window, present with none or on the game-over screen (" + Orderorigin.AwayWord("inventory") + ")");

        var s = new RouteSwitches { OwnerAway = true };
        Check(R(new OrderFacts { AiAction = true, OwnerAway = true }, true, s) == OrderRoute.HostDecides, "#378: the party AI's attack for an away P2's character is the host's");
        Check(R(new OrderFacts { AiAction = true }, true, s) == OrderRoute.AsToday, "owner back: the owner's copy again");
        Check(R(new OrderFacts { AiAction = true, OwnerAway = true }, true, new RouteSwitches()) == OrderRoute.AsToday, "switch off: today's rule (the characters stand still on the host)");
        Check(R(new OrderFacts { CreatedByPlayer = true, OwnerAway = true }, true, s) == OrderRoute.AsToday, "a click is never taken over");
        Check(R(new OrderFacts { InScript = true, OwnerAway = true }, true, s) == OrderRoute.AsToday, "a script order is not the party AI (step 4 decides it)");
        var info = FeatureSwitches.Find(FeatureSwitches.OwnerAway);
        Check(info != null && !info.OptIn && FeatureSwitches.On(FeatureSwitches.OwnerAway) && info.Side == "both", "switch 'owneraway': default on (the owner's decision), both copies");
    }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }
    static CommandMsg Move(string unit) { return new CommandMsg { UnitId = unit, Kind = CommandKind.Move, HasPoint = true, X = 1, Y = 0, Z = 2 }; }

    /// <summary>Step 7 (#445, switch "summonowner"): a summon follows its summoner's owner, on both copies and at the host's check.</summary>
    static void Summons(int port)
    {
        var hg = new FakeGame("oo-host"); var cg = new FakeGame("oo-c");
        var host = new Session(hg); var c = new Session(cg);
        try
        {
            host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
            Until(() => c.Welcomed, 20, host, c);
            host.Assign("u-amiri", c.LocalId);
            Until(() => c.OwnerOf("u-amiri") == c.LocalId, 10, host, c);
            Check(c.Welcomed && host.OwnerOf("u-amiri") == c.LocalId, "summons: joined, Amiri is the joined player's");

            // Switch off: today's rule. The summon is the host's; the joined copy's click on it is cancelled there.
            FeatureSwitches.Set(FeatureSwitches.SummonOwner, false);   // on by default since 2026-12-06
            host.NoteSummoner("s-wolf", "u-amiri"); c.NoteSummoner("s-wolf", "u-amiri");
            Check(host.OwnerOf("s-wolf") == host.LocalId && host.SummonerOf("s-wolf") == null, "switch off: nothing noted, the summon is the host's");
            Check(!c.OnLocalCommand("s-wolf", Move("s-wolf"), false) && c.LastVerdict == "cancelled here: the host decides this", "switch off: player 2's click on their summon is cancelled on their copy (#445)");

            FeatureSwitches.Set(FeatureSwitches.SummonOwner, true);
            host.NoteSummoner("s-wolf", "u-amiri"); c.NoteSummoner("s-wolf", "u-amiri");
            Check(host.OwnerOf("s-wolf") == c.LocalId && c.OwnerOf("s-wolf") == c.LocalId, "switch on: the summon belongs to its summoner's player on both copies");
            int hb = hg.Executed.Count;
            Check(c.OnLocalCommand("s-wolf", Move("s-wolf"), true) && c.LastVerdict == "run and sent", "player 2's click on their summon runs and is sent (" + c.LastVerdict + ")");
            Until(() => hg.Executed.Count > hb, 10, host, c);
            Check(hg.Executed.Count == hb + 1 && hg.Executed[hg.Executed.Count - 1].UnitId == "s-wolf", "the host runs it (its check accepts the summon as the player's)");
            Check(!host.OnLocalCommand("s-wolf", Move("s-wolf"), true) && host.LastVerdict.StartsWith("cancelled here: belongs to"), "the host's player may not order player 2's summon (" + host.LastVerdict + ")");
            host.NoteSummoner("s-imp", "u-main");
            Check(host.OwnerOf("s-imp") == host.LocalId, "a summon of the host's character is the host's");
            Check(host.OwnerOf("s-boar") == host.LocalId, "a summon nobody noted (an enemy's) is the host's");
            host.NoteSummoner("s-x", "s-x");
            Check(host.SummonerOf("s-x") == null, "a unit is not its own summoner");
            for (int i = 0; i < Session.MaxSummoners + 5; i++) host.NoteSummoner("s-" + i, "u-amiri");
            Check(host.SummonerOf("s-" + (Session.MaxSummoners + 4)) == "u-amiri", "the list stays bounded and keeps the newest");

            // #445, the case builder-orders left open: a summon the host never noted (in a loaded save, or forgotten when
            // the list was full) is looked up in the game at the host's order check, so the first click is not refused.
            int asked = 0;
            c.NoteSummoner("s-old", "u-amiri");   // the joined copy notes it when its player clicks (the game layer)
            hb = hg.Executed.Count;
            Check(c.OnLocalCommand("s-old", Move("s-old"), true), "player 2's click on a summon the host never noted runs there and is sent");
            Until(() => hg.Executed.Count > hb, 3, host, c);
            Check(hg.Executed.Count == hb, "no lookup: the host refuses that first order (the gap)");
            host.SummonerLookup = id => { asked++; return id == "s-old" ? "u-amiri" : id == "s-self" ? "s-self" : null; };
            hb = hg.Executed.Count;
            Check(c.OnLocalCommand("s-old", Move("s-old"), true), "player 2 clicks again");
            Until(() => hg.Executed.Count > hb, 10, host, c);
            Check(hg.Executed.Count == hb + 1 && hg.Executed[hg.Executed.Count - 1].UnitId == "s-old" && host.SummonerOf("s-old") == "u-amiri" && host.SummonersLookedUp == 1,
                "with the lookup the host reads the summoner from the game and runs the order (" + host.SummonersLookedUp + " looked up)");
            int askedNow = asked;
            hb = hg.Executed.Count;
            c.OnLocalCommand("s-old", Move("s-old"), true);
            Until(() => hg.Executed.Count > hb, 10, host, c);
            Check(asked == askedNow && hg.Executed.Count == hb + 1, "once noted, the game is not asked again");
            hb = hg.Executed.Count;
            c.NoteSummoner("s-enemy", "u-amiri"); c.OnLocalCommand("s-enemy", Move("s-enemy"), true);
            c.NoteSummoner("s-self", "u-amiri"); c.OnLocalCommand("s-self", Move("s-self"), true);
            Until(() => false, 2, host, c);
            Check(hg.Executed.Count == hb && host.OwnerOf("s-enemy") == host.LocalId && host.SummonerOf("s-self") == null, "a unit the game names no party summoner for (or itself) stays the host's: refused");
            FeatureSwitches.Set(FeatureSwitches.SummonOwner, false);
            askedNow = asked;
            c.OnLocalCommand("s-old2", Move("s-old2"), true);
            Until(() => false, 2, host, c);
            Check(asked == askedNow, "switch off: the game is never asked");
            FeatureSwitches.Set(FeatureSwitches.SummonOwner, true);

            var info = FeatureSwitches.Find(FeatureSwitches.SummonOwner);
            Check(info != null && info.OptIn && info.Side == "both" && FeatureSwitches.BothCopies.Contains(FeatureSwitches.SummonOwner), "switch 'summonowner': opt-in, both copies, in BothCopies");
        }
        finally { FeatureSwitches.Set(FeatureSwitches.SummonOwner, true); host.Stop(); c.Stop(); }
    }
}

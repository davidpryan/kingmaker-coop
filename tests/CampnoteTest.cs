using System;
using System.Linq;
using KingmakerCoop;

/// <summary>Thread "campnote" (issue #212): camp requests are answered, the host's camp is said on the joined copy, orders wait meanwhile. Game-free rules and the light (LifeRig), no ports of its own.</summary>
static class CampnoteTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[campnote] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Answers(); State(); Light(); NoteCache(); Position(); Roles(); Placing(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "CAMPNOTE PASSED" : "CAMPNOTE: " + failed + " FAILED");
        return failed;
    }

    /// <summary>Audit 2026-12-08 F7: two players ask to camp within a moment: the second is told the party is already going.</summary>
    static void Placing()
    {
        var c = new CampNotes();
        Check(c.PlacingFor(2, 0f) == -1, "F7: nothing placed: any ask goes on");
        c.NotePlaced(1, 10f);
        Check(c.PlacingFor(2, 10.5f) == 1 && c.PlacingFor(1, 10.5f) == -1, "F7: a second player's ask half a second later finds the first one's fire on its way; the same player is the repeat check's business");
        Check(c.PlacingFor(2, 10f + CampNotes.PlacingSeconds + 0.1f) == -1, "F7: after " + CampNotes.PlacingSeconds + " s a new ask goes on");
        c.NotePlaced(1, 20f); c.ClearPlacing();
        Check(c.PlacingFor(2, 20.5f) == -1, "F7: cleared when the camp starts");
        Check(CampNotes.AlreadyPlacingRefusal("Ann") == "asked: the party is already going to camp (asked by Ann)" && CampNotes.AlreadyPlacingRefusal(null).Contains("another player"), "F7: the answer names the first asker");
    }

    static void Answers()
    {
        Check(FeatureSwitches.Find("campnote") != null && FeatureSwitches.On(FeatureSwitches.CampNote), "the switch 'campnote' exists and is on by default");
        string r = CampNotes.Refusal(new CampNotes.Ask { HasSpot = true, InCombat = true });
        Check(r == "fail: the party is in combat" && CampNotes.IsFailure(r) && CampNotes.AnswerLine(r) == "no camp - the party is in combat", "asked in combat: refused, and the asker's line says so (" + CampNotes.AnswerLine(r) + ")");
        r = CampNotes.Refusal(new CampNotes.Ask { Camping = true, HasSpot = true, InCombat = true });
        Check(r == "asked: the host is already camping" && !CampNotes.IsFailure(r) && CampNotes.HostLine("Ann", r) == "", "asked while the host camps: said, no line for the host's player");
        r = CampNotes.Refusal(new CampNotes.Ask { HasSpot = false });
        Check(r.StartsWith("asked: the host must press the camp button") && CampNotes.HostLine("Ann", r) == "Ann asks to camp (press the camp button)" && CampNotes.HostLine("", r).StartsWith("A player asks"),
            "asked on the world map: the asker is told the host must do it, the host's player sees who asks (" + CampNotes.HostLine("Ann", r) + ")");
        r = CampNotes.Refusal(new CampNotes.Ask { HasSpot = true, BlockingMode = "Dialog" });
        Check(r == "fail: the host's game is in a conversation" && CampNotes.Refusal(new CampNotes.Ask { HasSpot = true, BlockingMode = "Cutscene" }).EndsWith("a cutscene")
            && CampNotes.Refusal(new CampNotes.Ask { HasSpot = true, BlockingMode = "Odd" }).EndsWith("mode Odd"), "asked while the host is in a conversation or cutscene: refused with the mode in words");
        Check(CampNotes.Refusal(new CampNotes.Ask { HasSpot = true, BlockingMode = "" }) == null && CampNotes.Refusal(new CampNotes.Ask { HasSpot = true }) == null, "nothing in the way: no refusal, the host places the fire");
        Check(CampNotes.Refusal(new CampNotes.Ask { Repeat = true, HasSpot = false }) == null, "a repeat within seconds is not answered twice");
        Check(CampNotes.Placed(true, true, false) == "ok: camp fire placed, the party is walking there" && CampNotes.AnswerLine(CampNotes.Placed(true, true, false)) == "camp - camp fire placed, the party is walking there"
            && CampNotes.HostLine("Ann", CampNotes.Placed(true, true, false)) == "", "placed with auto-camp: ok for the asker, nothing for the host's player");
        Check(CampNotes.Placed(true, false, false) == "fail: no camp can be made there", "no fire appeared: a failure");
        r = CampNotes.Placed(false, true, true);
        Check(r.StartsWith("asked: camp fire placed, the host decides") && r.Contains("not allowed in this area") && CampNotes.HostLine("Ann", r).StartsWith("Ann asks to camp (a camp fire is placed"),
            "auto-camp off: the asker hears the host decides, the host's player sees who asks; the area's rule is named (" + r + ")");
        Check(CampNotes.AnswerLine("") == "" && CampNotes.AnswerLine(null) == "" && CampNotes.AnswerLine("odd") == "camp - odd" && !CampNotes.IsFailure(null) && CampNotes.HostLine("Ann", null) == "", "empty and unknown answers do not throw");
    }

    static void State()
    {
        var c = new CampNotes();
        Check(!c.Camping && c.LightNote == "" && !c.HoldOrder(true, true, true) && c.OrdersHeld == 0, "before any camp: nothing on the light, no order held");
        Check(c.OnEnd(1) == null && c.Last == "", "an end without a camp says nothing");
        Check(c.OnStart(10) == CampNotes.StartLine && c.Camping && c.LightNote == "the host is camping" && c.OnStart(10.5) == null, "camp.start: the line once, the light says camping");
        Check(c.OnPhase("Manage", 11) == "The host's camp: choosing roles, rations and hours" && c.LightNote == "the host is camping (choosing roles, rations and hours)" && c.OnPhase("Manage", 16) == null,
            "camp.phase: a new phase is a line and on the light, the heartbeat says nothing");
        Check(c.HoldOrder(true, true, true) && c.OrdersHeld == 1, "an order for this player's own party character is held while the host camps");
        Check(!c.HoldOrder(false, true, true) && !c.HoldOrder(true, false, true) && !c.HoldOrder(true, true, false) && c.OrdersHeld == 1, "not held: switched off, not a party member, another player's character");
        Check(c.OnPhase("Sleep", 20) == "The host's camp: sleeping" && c.Phase == "Sleep" && c.OnPhase("Finished", 21) == null && c.Camping && c.OnPhase("Odd", 22) == null && c.Camping, "sleeping is said; 'Finished' and an unknown phase say nothing");
        Check(!c.Tick(40) && c.Camping, "still heard of 18 s ago: the camp stands");
        Check(c.OnEnd(41) == CampNotes.EndLine && !c.Camping && c.LightNote == "" && !c.HoldOrder(true, true, true), "camp.end: the line, the light is free, orders go again");

        Check(c.OnPhase("Sleep", 50) == "The host is camping (sleeping): its save follows" && c.Camping, "a phase without a start (joined during the camp): the camp is known from it");
        Check(c.OnEncounter(51) == CampNotes.EncounterLine && !c.Camping && !c.HoldOrder(true, true, true), "camp.encounter: said, and orders are not held in the fight");

        c.OnStart(100);
        Check(!c.Tick(100 + CampNotes.StaleSeconds - 1) && c.Tick(100 + CampNotes.StaleSeconds + 1) && !c.Camping && !c.Tick(200), "no word for " + CampNotes.StaleSeconds + " s: the camp is taken as over, once");
        c.OnStart(300); c.OnPhase("Sleep", 300 + CampNotes.StaleSeconds - 1);
        Check(!c.Tick(300 + CampNotes.StaleSeconds + 5) && c.Camping, "the heartbeat keeps a long camp known");
        c.Forget();
        Check(!c.Camping && c.Phase == "", "leaving the session forgets the camp");

        var h = new CampNotes();
        Check(h.PhaseDue("Manage", 0) && !h.PhaseDue("Manage", 1) && h.PhaseDue("Camp", 1.5) && !h.PhaseDue("Camp", 4) && h.PhaseDue("Camp", 1.5 + CampNotes.HeartbeatSeconds),
            "host: the phase is sent when it changes and every " + CampNotes.HeartbeatSeconds + " s");
        h.PhaseReset();
        Check(h.PhaseDue("Camp", 7), "host: the next camp's first phase is sent at once");
        Check(CampNotes.HeartbeatSeconds * 3 < CampNotes.StaleSeconds, "three heartbeats fit into the stale time");
    }

    static void Light()
    {
        var r = new LifeRig();
        r.H.ReadySaveMinutes = 0;
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep && r.C.SyncLight.Level == 1, 30);
        Check(joined, "the client joined and its light is green (" + r.C.SyncLight.Text + ")");
        string before = r.C.SyncLight.Text;
        r.C.SetHostDoing("camp", "the host is camping (sleeping)");
        r.H.SetHostDoing("camp", "the host is camping");
        Check(r.C.SyncLight.Level == 2 && r.C.SyncLight.Text.EndsWith(" | the host is camping (sleeping)"), "the client's light is yellow and names the host's camp (" + r.C.SyncLight.Text + ")");
        Check(!r.H.SyncLight.Text.Contains("camping"), "the host's own light does not");
        r.C.SetHostDoing("camp", "");
        r.C.SetHostDoing("other", "");
        Check(r.C.SyncLight.Level == 1 && !r.C.SyncLight.Text.Contains("camping"), "taken off again: green as before (" + before + " / " + r.C.SyncLight.Text + ")");

        // The messages reach the right copies: the answer only the asker, the phase every joined copy.
        r.H.SendGameTo(r.C.LocalId, CampNotes.AnswerTopic, new System.Collections.Generic.Dictionary<string, string> { { "result", "fail: the party is in combat" } });
        r.H.SendGame(CampNotes.PhaseTopic, new System.Collections.Generic.Dictionary<string, string> { { "phase", "Sleep" } });
        r.Until(() => r.CG.GameMessages.Any(m => m.Contains(":" + CampNotes.PhaseTopic + ":")), 3);
        Check(r.CG.GameMessages.Any(m => m.Contains(":" + CampNotes.AnswerTopic + ":result=fail: the party is in combat")) && r.CG.GameMessages.Any(m => m.Contains(":" + CampNotes.PhaseTopic + ":phase=Sleep")),
            "camp.answer and camp.phase from the host reach the joined copy's game");
        r.H.SendGameTo(r.C.LocalId, CampNotes.RolesTopic, new System.Collections.Generic.Dictionary<string, string> { { "text", "Camp: Linzi guards (2nd watch)" } });
        r.Until(() => r.CG.GameMessages.Any(m => m.Contains(":" + CampNotes.RolesTopic + ":")), 3);
        Check(r.CG.GameMessages.Any(m => m.Contains(":" + CampNotes.RolesTopic + ":text=Camp: Linzi guards (2nd watch)")), "#313: camp.roles from the host reaches the joined copy's game");
    }

    // #313: player 2 is told which camp jobs their characters got and whether healers' spells are spent.
    static void Roles()
    {
        var none = new System.Collections.Generic.List<CampNotes.Job>();
        Check(CampNotes.RolesLine(none, true, true) == "" && CampNotes.RolesLine(null, false, false) == "", "no own member in the party: no line");
        var one = new System.Collections.Generic.List<CampNotes.Job> { new CampNotes.Job { Name = "Linzi", Watch = 2 } };
        string l = CampNotes.RolesLine(one, false, true);
        Check(l == "Camp: Linzi guards (2nd watch)", "one guard: named with the watch (" + l + ")");
        l = CampNotes.RolesLine(one, true, true);
        Check(l.StartsWith("Camp: Linzi guards (2nd watch); the healers' spells will be spent"), "UseSpells with healers: the spell note follows (" + l + ")");
        Check(!CampNotes.RolesLine(one, true, false).Contains("spells") && !CampNotes.RolesLine(one, false, true).Contains("spells"), "no spell note without UseSpells or without healers");
        var many = new System.Collections.Generic.List<CampNotes.Job> {
            new CampNotes.Job { Name = "Amiri", Hunter = true, Cook = true, Watch = 1 },
            new CampNotes.Job { Name = "Jaethal" }, new CampNotes.Job { Name = "Tristian" }, new CampNotes.Job { Name = "Ekun", Builder = true, Special = true, Watch = 3 } };
        l = CampNotes.RolesLine(many, false, false);
        Check(l == "Camp: Amiri hunts, cooks and guards (1st watch); Ekun hides the camp, does the camp's special task and guards (3rd watch); Jaethal, Tristian have no camp job",
            "several jobs and idle members together (" + l + ")");
        Check(CampNotes.RolesLine(new System.Collections.Generic.List<CampNotes.Job> { new CampNotes.Job { Name = "Valerie" } }, false, false) == "Camp: Valerie has no camp job", "one idle member: singular");
        Check(CampNotes.JobWords(new CampNotes.Job { Watch = 11 }) == "guards (11th watch)" && CampNotes.JobWords(new CampNotes.Job { Watch = 22 }) == "guards (22nd watch)", "watch ordinals");

        var h = new CampNotes();
        Check(!h.RolesDue("") && !h.RolesDue("Manage") && !h.RolesDue("Manage"), "host: nothing while the camp screen is open");
        Check(h.RolesDue("Camp") && !h.RolesDue("Camp") && !h.RolesDue("Sleep"), "host: once when the phase leaves the screen, not again in the same camp");
        h.PhaseReset();
        Check(h.RolesDue("Sleep"), "host: the next camp is reported again, also when it starts past the screen (scripted rest)");

        var c = new CampNotes();
        Check(c.OnRoles("") == null && c.Roles == "", "client: an empty line says nothing");
        c.OnStart(1);
        string said = c.OnRoles("Camp: Linzi guards (1st watch)");
        Check(said == "Camp: Linzi guards (1st watch)" && c.Roles == said && c.Last == said, "client: the line is shown and kept");
        c.OnEnd(2); c.OnStart(3);
        Check(c.Roles == "", "client: a new camp forgets the old jobs");
    }

    // #264: the camp's light note is read every frame on a joined copy; the host's phase name every frame while it camps.
    static void NoteCache()
    {
        var n = new CampNotes();
        Check(n.LightNote == "" && ReferenceEquals(n.LightNote, n.LightNote), "no camp: no note");
        n.OnStart(1);
        string a = n.LightNote;
        Check(a == "the host is camping" && ReferenceEquals(a, n.LightNote), "#264: two reads without a change give the same string instance (" + a + ")");
        n.OnPhase("Sleep", 2);
        string b = n.LightNote;
        Check(b == "the host is camping (sleeping)" && !ReferenceEquals(a, b) && ReferenceEquals(b, n.LightNote), "#264: a new phase makes a new note, kept again (" + b + ")");
        n.OnPhase(new string("Sleep".ToCharArray()), 7);
        Check(ReferenceEquals(b, n.LightNote), "#264: the heartbeat with the same phase keeps the instance");
        n.OnPhase("Odd", 8);
        Check(n.LightNote == "the host is camping", "a phase this build does not know: no words");
        n.OnEnd(9);
        Check(n.LightNote == "", "camp over: no note");
        n.OnStart(10); n.OnEncounter(11);
        Check(n.LightNote == "", "an ambush: no camp note");

        var h = new CampNotes();
        int made = 0;
        Func<int, string> name = v => { made++; return v == 2 ? "Sleep" : "Camp"; };
        string p1 = h.PhaseName(1, name), p2 = h.PhaseName(1, name);
        Check(p1 == "Camp" && ReferenceEquals(p1, p2) && made == 1, "#264: host: the phase's name is made once while the phase stays (" + made + " made)");
        Check(h.PhaseName(2, name) == "Sleep" && made == 2 && h.PhaseName(1, name) == "Camp" && made == 3, "#264: host: a changed phase is named again");
        Check(h.PhaseName(0, v => null) == "", "a name that comes back null is \"\"");
    }

    /// <summary>#325: camp.ask and exit read the sent position with TryParse and refuse a bad one instead of throwing.</summary>
    static void Position()
    {
        float x, y, z;
        var good = new System.Collections.Generic.Dictionary<string, string> { { "x", "1.5" }, { "y", "-2" }, { "z", "3E2" } };
        Check(CampNotes.TryReadPosition(good, out x, out y, out z) && x == 1.5f && y == -2f && z == 300f, "#325: a position written with invariant culture is read");
        Check(!CampNotes.TryReadPosition(new System.Collections.Generic.Dictionary<string, string> { { "x", "1" }, { "y", "2" } }, out x, out y, out z) && x == 0f && y == 0f && z == 0f, "#325: a missing part: false, all three 0");
        Check(!CampNotes.TryReadPosition(new System.Collections.Generic.Dictionary<string, string> { { "x", "1,5" }, { "y", "2" }, { "z", "3" } }, out x, out y, out z), "#325: a comma decimal (another culture) is not taken");
        Check(!CampNotes.TryReadPosition(new System.Collections.Generic.Dictionary<string, string> { { "x", "abc" }, { "y", "2" }, { "z", "3" } }, out x, out y, out z), "#325: not a number: false");
        Check(!CampNotes.TryReadPosition(new System.Collections.Generic.Dictionary<string, string> { { "x", "NaN" }, { "y", "Infinity" }, { "z", "3" } }, out x, out y, out z), "#325: NaN or infinity: false");
        Check(!CampNotes.TryReadPosition(new System.Collections.Generic.Dictionary<string, string> { { "x", null }, { "y", "2" }, { "z", "3" } }, out x, out y, out z) && !CampNotes.TryReadPosition(null, out x, out y, out z), "#325: a null value or no values: false, no throw");
        Check(CampNotes.BadSpotRefusal.StartsWith("fail: "), "#325: the bad-spot answer is a refusal (" + CampNotes.BadSpotRefusal + ")");
    }
}

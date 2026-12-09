using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Thread "maptravel" (issue #149): the host's world-map journey is said on the joined copy, and a click that would turn it round is refused. Game-free rules and the light (LifeRig), no ports of its own.</summary>
static class MaptravelTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[maptravel] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); Host(); Client(); Light(); MapGoPick(); NoteCache(); ScriptTravelRules(); BreakWants(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "MAPTRAVEL PASSED" : "MAPTRAVEL: " + failed + " FAILED");
        return failed;
    }

    /// <summary>n-edge A3: two players press the world map's pause key together; the host toggles once.</summary>
    static void BreakWants()
    {
        Check(MapTravelNotes.BreakWant(false, true) == null, "A3: a copy that knows nothing of the host's journey sends the old toggle");
        string p2 = MapTravelNotes.BreakWant(true, true), p3 = MapTravelNotes.BreakWant(true, true);
        Check(p2 == "stop" && p3 == "stop", "A3: two copies that see the host's party walking both ask to stop");
        bool walking = true; int toggles = 0;
        foreach (string want in new[] { p2, p3 }) { if (MapTravelNotes.BreakAlready(want, walking) == null) { walking = !walking; toggles++; } }
        Check(toggles == 1 && !walking, "A3: the host stops the party once, and the second ask is answered 'already paused' (toggles " + toggles + ")");
        Check(MapTravelNotes.BreakAlready("stop", false) == "travel already paused" && MapTravelNotes.BreakAlready("go", true) == "travel already under way", "A3: the already-answers");
        Check(MapTravelNotes.BreakAlready(null, true) == null && MapTravelNotes.BreakAlready(null, false) == null, "A3: no want (an older build): the toggle as before");
    }

    /// <summary>#254: map-go takes only a location with a known road, the nearest unless named.</summary>
    static void MapGoPick()
    {
        string why;
        var places = new List<MapGo.Place> { new MapGo.Place("OlegsTradingPost", true, 40), new MapGo.Place("ThornRiver", false, 5), new MapGo.Place("BanditCamp", true, 12), new MapGo.Place("OldSycamore", true, 90) };
        Check(MapGo.Pick(places, null, out why) == 2 && why == null, "map-go without a name: the nearest location with a known road, not the first listed nor a nearer one without a road");
        Check(MapGo.Pick(places, "far", out why) == 3, "map-go far: the farthest location with a known road");
        Check(MapGo.Pick(places, "sycamore", out why) == 3, "map-go with a name part: that location (case ignored)");
        Check(MapGo.Pick(places, "Thorn", out why) == -1 && why == "no known road to ThornRiver", "map-go to a revealed location without a known road: none, and why");
        Check(MapGo.Pick(places, "Thorn|Oleg", out why) == 0, "alternatives are tried in order: a named place without a road gives way to the next");
        Check(MapGo.Pick(places, "Capital", out why) == -1 && why.StartsWith("no revealed location named like 'Capital' (") && why.Contains("ThornRiver (no road)"), "an unknown name lists what there is (" + why + ")");
        Check(MapGo.Pick(new List<MapGo.Place> { new MapGo.Place("ThornRiver", false, 5) }, null, out why) == -1 && why.StartsWith("no revealed location with a known road"), "no road anywhere: none, and why");
        Check(MapGo.Pick(new List<MapGo.Place>(), null, out why) == -1 && why == "no revealed location other than the party's", "nothing revealed: none, and why");
    }

    static void Rules()
    {
        Check(FeatureSwitches.Find("maptravel") != null && FeatureSwitches.On(FeatureSwitches.MapTravel) && FeatureSwitches.Find("mappawn") != null && FeatureSwitches.On(FeatureSwitches.MapPawn),
            "the switches 'maptravel' and 'mappawn' exist and are on by default");
        Check(new[] { "location", "direction", "marker", "position" }.All(MapTravelNotes.StartsJourney) && !new[] { "break", "stop", "enter", "encounter", "teleport", "claim", "", null }.Any(MapTravelNotes.StartsJourney),
            "a location, a direction, a road marker and a point start a journey; stop, pause, enter, encounter, teleport and claim do not");
        Check(MapTravelNotes.HostRefusal(true, "location", true, "Oleg's") == "fail: the party is already travelling to Oleg's; stop the journey first", "host: a second destination while travelling is refused, naming where the party is going");
        Check(MapTravelNotes.HostRefusal(true, "marker", true, "") == "fail: the party is already travelling; stop the journey first", "host: without a named destination the refusal still reads well");
        Check(MapTravelNotes.HostRefusal(true, "break", true, "X") == null && MapTravelNotes.HostRefusal(true, "stop", true, "X") == null && MapTravelNotes.HostRefusal(true, "enter", true, "X") == null,
            "host: pausing and stopping the journey are never refused for it");
        Check(MapTravelNotes.HostRefusal(true, "location", false, "") == null, "host: standing still, a destination is carried out as before");
        Check(MapTravelNotes.HostRefusal(false, "location", true, "X") == null, "host: switched off, a click redirects as before");
        Check(MapTravelNotes.AnswerLine("travel paused", true, true) == "world map - the host answered: travel paused" && MapTravelNotes.AnswerLine("travel paused", false, true) == "",
            "an answer nothing else shows is a line for the asker only");
        Check(MapTravelNotes.AnswerLine("fail: no path", true, true) == "" && MapTravelNotes.AnswerLine("travelling to X", true, true) == "" && MapTravelNotes.AnswerLine("travelling to X", true, false) != ""
            && MapTravelNotes.AnswerLine("", true, true) == "" && MapTravelNotes.AnswerLine(null, true, true) == "", "failures (shown as refusals) and 'travelling to' (the journey's own line) are not said twice");
    }

    static void Host()
    {
        var h = new MapTravelNotes();
        Check(!h.SendDue(false, "", 0) && !h.SendDue(false, "", 5), "host: standing on the map sends nothing");
        Check(h.SendDue(true, "a", 6) && !h.SendDue(true, "a", 6.2) && h.SendDue(true, "a", 6 + MapTravelNotes.MovingSeconds), "host: the start is sent at once, then the marker every " + MapTravelNotes.MovingSeconds + " s");
        Check(h.SendDue(true, "b", 6.6), "host: another destination is sent at once");
        Check(h.SendDue(false, "", 6.7) && !h.SendDue(false, "", 20), "host: the stop is sent at once, once");
        Check(!h.LeftMap(), "host: leaving the map after a stop says nothing more");
        h.SendDue(true, "a", 30);
        Check(h.LeftMap() && !h.LeftMap(), "host: leaving the map while 'travelling' was the last word says 'stopped', once");
        Check(h.SendDue(true, "a", 31), "host: the next journey starts fresh");
    }

    static void Client()
    {
        var c = new MapTravelNotes();
        Check(!c.Travelling && c.LightNote == "" && c.RefuseClick(true, "location") == null, "before any journey: nothing on the light, clicks are sent");
        Check(c.OnState(false, "", true, 1) == null, "a 'not travelling' without a journey says nothing");
        string line = c.OnState(true, "Oleg's Trading Post", true, 10);
        Check(line == "The host is travelling to Oleg's Trading Post: your marker follows the host's, the host's save follows on arrival" && c.Travelling && c.LightNote == "the host is travelling to Oleg's Trading Post", "the start is a line and on the light (" + line + ")");
        Check(c.OnState(true, "Oleg's Trading Post", true, 10.5) == null && c.Heard == 3, "the marker's updates say nothing more");
        Check(c.RefuseClick(true, "location") == "the party is already travelling to Oleg's Trading Post; stop the journey first" && c.RefuseClick(true, "marker") != null && c.ClicksRefused == 2, "a click that starts another journey is refused here with the reason");
        Check(c.RefuseClick(true, "stop") == null && c.RefuseClick(true, "break") == null && c.RefuseClick(true, "enter") == null && c.RefuseClick(false, "location") == null && c.ClicksRefused == 2, "stop and pause are sent; switched off, everything is sent");
        line = c.OnState(true, "Thorn Ford", false, 11);
        Check(line != null && line.Contains("to Thorn Ford") && line.Contains("your map does not move"), "another destination is a new line; without the marker switch it says the map does not move (" + line + ")");
        Check(c.OnState(false, "", true, 12) == "The host's party stopped on the world map" && !c.Travelling && c.LightNote == "" && c.RefuseClick(true, "location") == null, "the stop is said, the light is free, clicks are sent again");
        line = c.OnState(true, "", true, 20);
        Check(line != null && line.StartsWith("The host is travelling: ") && c.LightNote == "the host is travelling" && c.RefuseClick(true, "position") == "the party is already travelling; stop the journey first", "a journey to a point on a road reads well without a name");
        Check(c.Journeys == 2, "journeys heard: a start counts, a new destination on the way does not (" + c.Journeys + ")");
        Check(!c.Tick(20 + MapTravelNotes.StaleSeconds - 1) && c.Tick(20 + MapTravelNotes.StaleSeconds + 1) && !c.Travelling && !c.Tick(100) && c.RefuseClick(true, "location") == null, "no word for " + MapTravelNotes.StaleSeconds + " s: the journey is taken as over, once, and clicks are sent again");
        c.OnState(true, "X", true, 200); c.Forget();
        Check(!c.Travelling && c.To == "", "leaving the session forgets the journey");
        Check(MapTravelNotes.MovingSeconds * 5 < MapTravelNotes.StaleSeconds, "several updates fit into the stale time");
    }

    static void Light()
    {
        var r = new LifeRig();
        r.H.ReadySaveMinutes = 0;
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep && r.C.SyncLight.Level == 1, 30);
        Check(joined, "the client joined and its light is green (" + r.C.SyncLight.Text + ")");
        r.C.SetHostDoing("map", "the host is travelling to X");
        Check(r.C.SyncLight.Level == 2 && r.C.SyncLight.Text.EndsWith(" | the host is travelling to X"), "the client's light names the host's journey (" + r.C.SyncLight.Text + ")");
        r.C.SetHostDoing("camp", "the host is camping");
        Check(r.C.SyncLight.Text.EndsWith(" | the host is camping | the host is travelling to X"), "two things the host does are both named, in a fixed order");
        r.C.SetHostDoing("map", ""); r.C.SetHostDoing("camp", "");
        Check(r.C.SyncLight.Level == 1, "taken off again: green");
        r.H.SendGame(MapTravelNotes.Topic, new Dictionary<string, string> { { "travel", "1" }, { "to", "guid" }, { "toName", "X" }, { "edge", "e" }, { "edgePos", "0.25" } });
        r.Until(() => r.CG.GameMessages.Any(m => m.Contains(":" + MapTravelNotes.Topic + ":")), 3);
        Check(r.CG.GameMessages.Any(m => m.Contains(":map.state:") && m.Contains("travel=1") && m.Contains("edgePos=0.25")), "map.state from the host reaches the joined copy's game");
        LightAllocations(r);
    }

    // #264: the light's words are read every frame on a joined copy for the whole journey or camp.
    static void NoteCache()
    {
        var n = new MapTravelNotes();
        string idle = n.LightNote;
        Check(idle == "" && ReferenceEquals(idle, n.LightNote), "no journey: the light note is \"\" (" + idle + ")");
        n.OnState(true, "Oleg's", true, 1);
        string a = n.LightNote;
        Check(a == "the host is travelling to Oleg's" && ReferenceEquals(a, n.LightNote), "#264: two reads without a change give the same string instance (" + a + ")");
        n.OnState(true, new string("Oleg's".ToCharArray()), true, 1.5);
        Check(ReferenceEquals(a, n.LightNote), "#264: the twice-a-second map.state with the same destination (a new string of the same text) keeps the instance");
        n.OnState(true, "Thorn Ford", true, 2);
        string b = n.LightNote;
        Check(b == "the host is travelling to Thorn Ford" && !ReferenceEquals(a, b) && ReferenceEquals(b, n.LightNote), "#264: another destination makes a new note, kept again (" + b + ")");
        n.OnState(true, "", true, 3);
        Check(n.LightNote == "the host is travelling", "a point on a road: no destination named");
        n.OnState(false, "", true, 4);
        Check(n.LightNote == "", "stopped: no note");
        n.OnState(true, "Oleg's", true, 5); n.Tick(5 + MapTravelNotes.StaleSeconds + 1);
        Check(n.LightNote == "", "a journey given up as stale: no note");
        n.OnState(true, "Oleg's", true, 20); n.Forget();
        Check(n.LightNote == "", "forgotten: no note");
    }

    /// <summary>#264: what the bridge does every frame on a joined copy while the host travels and camps: no bytes from the notes
    /// and SetHostDoing, and the light's tint adds none to a read of the light.</summary>
    static void LightAllocations(LifeRig r)
    {
        var getBytes = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
        if (getBytes == null) { Console.WriteLine("info [maptravel] this runtime has no GC.GetAllocatedBytesForCurrentThread: #264 allocations not checked"); return; }
        var read = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), getBytes);
        var map = new MapTravelNotes(); var camp = new CampNotes();
        map.OnState(true, "Oleg's", true, 1); camp.OnPhase("Sleep", 1);
        const int frames = 200;
        var notes = new long[frames]; var plain = new long[frames]; var tinted = new long[frames];
        r.C.SetHostDoing("map", ""); r.C.SetHostDoing("camp", "");
        for (int i = 0; i < frames; i++) { long a0 = read(); var l = r.C.SyncLight; plain[i] = read() - a0; if (l.Level < 0) Console.WriteLine(); }
        for (int i = 0; i < frames; i++)
        {
            long a0 = read();
            r.C.SetHostDoing("map", map.LightNote); r.C.SetHostDoing("camp", camp.LightNote);
            long a1 = read();
            var l = r.C.SyncLight;
            long a2 = read();
            notes[i] = a1 - a0; tinted[i] = a2 - a1;
            if (l.Level < 0) Console.WriteLine();
        }
        if (notes.All(x => x == 0) && tinted.All(x => x == 0) && plain.All(x => x == 0) && read() == read()) Console.WriteLine("info [maptravel] allocation counter may be inert here");
        Array.Sort(notes); Array.Sort(plain); Array.Sort(tinted);
        string text = r.C.SyncLight.Text;
        Check(text.EndsWith(" | the host is camping (sleeping) | the host is travelling to Oleg's"), "the light names both (" + text + ")");
        Check(notes[frames / 2] == 0 && notes[frames - 2] == 0, "#264: the light notes and SetHostDoing allocate nothing per frame without a change (median " + notes[frames / 2] + ", max " + notes[frames - 1] + " bytes)");
        Check(tinted[frames / 2] <= plain[frames / 2], "#264: reading the light with the host's doings costs no more than without them (median " + tinted[frames / 2] + " vs " + plain[frames / 2] + " bytes)");
        r.C.SetHostDoing("map", ""); r.C.SetHostDoing("camp", "");
    }
    // #371: a story script's area change is left to the host on a joined copy (switch on); same-area teleports run.
    static void ScriptTravelRules()
    {
        Check(ScriptTravel.LeftToHost(true, true, true), "#371: joined, switch on, another area: left to the host (not run here)");
        Check(!ScriptTravel.LeftToHost(true, true, false), "#371: a teleport inside this copy's area always runs");
        Check(!ScriptTravel.LeftToHost(true, false, true), "#371: switch off: runs here as before");
        Check(!ScriptTravel.LeftToHost(false, true, true), "#371: the host, a solo game or a copy not yet welcomed: runs");
        string on = ScriptTravel.Line("TeleportParty", "Oleg's", true, true, true), off = ScriptTravel.Line("TeleportParty", "Oleg's", true, false, true);
        Check(on != null && on.Contains("TeleportParty") && on.Contains("Oleg's") && on.Contains("waits for the host's save"), "#371: the line when left to the host: " + on);
        Check(off != null && off.Contains("by itself") && off.Contains("off"), "#371: the report line with the switch off: " + off);
        Check(ScriptTravel.Line("TeleportParty", "X", true, true, false) == null && ScriptTravel.Line("TeleportParty", "X", false, true, true) == null, "#371: nothing to say for a same-area teleport or on the host");
        Check(ScriptTravel.Line(null, null, true, true, true).Contains("another area") && ScriptTravel.Screen("").Contains("another area") && ScriptTravel.Screen("the kingdom").Contains("the kingdom"), "#371: names left out are said plainly");
        FeatureInfo f = FeatureSwitches.Find(FeatureSwitches.ScriptTravel);
        Check(f != null && FeatureSwitches.ScriptTravel == "scripttravel" && f.OptIn && f.On && f.Side == "client", "#371: the switch 'scripttravel' exists, is for the joined copy and is opt-in (on by default)");
    }
}

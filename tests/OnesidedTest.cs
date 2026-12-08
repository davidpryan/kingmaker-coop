using System;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Thread "onesided" (issue #194): a living unit that only one copy has counts in the state check once it has lasted; catch-up first, the host's save last. TCP ports 12930, 12931.</summary>
static class OnesidedTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[onesided] " + what); if (!ok) failed++; }
    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }

    public static int Run() {
        try { Rules(); GoneOnHost(); Flow(12930); NotFixed(12931); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.Onesided, true); }
        Console.WriteLine(failed == 0 ? "ONESIDED PASSED" : "ONESIDED: " + failed + " FAILED");
        return failed;
    }

    // #744 (4-player soak): a unit the host had and ended is taken out on the joined copy; one the host never had is not.
    static void GoneOnHost()
    {
        var o = new Onesided();
        o.NoteMatched(new[] { "kob-1", "kob-2" });
        o.Observe(0, true, L());
        // kob-1 died and went on the host; ghost-9 was only ever here
        for (int t = 1; t <= 12; t++) o.Observe(t, true, L(U("kob-1", false, "FirstKobold"), U("ghost-9", false, "Ghost")));
        List<string> gone = o.GoneOnHost();
        Check(o.Count == 2 && gone.Count == 1 && gone[0] == "kob-1", "a here-only unit once matched to a host unit is gone on the host; one never matched is not (" + string.Join(",", gone.ToArray()) + ")");
        var early = new Onesided();
        early.NoteMatched(new[] { "kob-1" });
        early.Observe(0, true, L(U("kob-1", false)));
        early.Observe(3, true, L(U("kob-1", false)));
        Check(early.GoneOnHost().Count == 0, "not before it has settled (10 s of running game): a death on its way is not cut short");
        var host = new Onesided();
        host.NoteMatched(new[] { "kob-1" });
        for (int t = 0; t <= 12; t++) host.Observe(t, true, L(U("kob-1", true)));
        Check(host.GoneOnHost().Count == 0, "a unit only the host has is never taken out here");
        var excused = new Onesided();
        excused.NoteMatched(new[] { "kob-1" });
        for (int t = 0; t <= 12; t++) excused.Observe(t, true, L(U("kob-1", false, "", "in the creation queue")));
        Check(excused.GoneOnHost().Count == 0, "an excused unit is left alone");
        o.Reset();
        for (int t = 20; t <= 32; t++) o.Observe(t, true, L(U("kob-1", false)));
        Check(o.GoneOnHost().Count == 0, "after a reset (a loading screen, another area) the matches are forgotten");
    }

    static OnesidedUnit U(string id, bool hostOnly, string name = "", string excuse = null) { return new OnesidedUnit { Id = id, Name = name, HostOnly = hostOnly, Excuse = excuse }; }
    static List<OnesidedUnit> L(params OnesidedUnit[] u) { return u.ToList(); }

    static void Rules()
    {
        var o = new Onesided();
        o.Observe(100, true, L());
        Check(o.Count == 0 && o.Value == "0" && o.Note == "", "nothing one-sided: 0");
        o.Observe(101, true, L(U("k1", true, "Kobold")));
        Check(o.Count == 0 && o.Waiting == 1 && o.Value == "0" && o.Note == "1 not settled yet", "a unit only the host has, just seen: not counted yet (a summon being made, a snapshot one tick old) [" + o.Note + "]");
        for (double t = 102; t <= 110; t += 1) o.Observe(t, true, L(U("k1", true, "Kobold")));
        Check(o.Count == 0, "still not after 9 s");
        o.Observe(111, true, L(U("k1", true, "Kobold")));
        Check(o.Count == 1 && o.Value == "1 (host only: Kobold)" && o.Counted.SequenceEqual(new[] { "host:k1" }), "after " + o.SettleSeconds + " s of running game it counts, named with its copy (" + o.Value + ")");
        o.Observe(112, true, L());
        Check(o.Count == 0 && o.Value == "0", "gone on the next look: 0 again");
        o.Observe(113, true, L(U("k1", true, "Kobold")));
        Check(o.Count == 0 && o.Waiting == 1, "back again: the settle time starts afresh");

        o = new Onesided();
        o.Observe(0, true, L(U("s1", false, "Wolf")));
        for (double t = 1; t <= 60; t += 1) o.Observe(t, false, L(U("s1", false, "Wolf")));
        Check(o.Count == 0 && o.Waiting == 1, "while this copy is paused the settle time stands still (a spawn waiting for unpause never counts)");
        for (double t = 61; t <= 69; t += 1) o.Observe(t, true, L(U("s1", false, "Wolf")));
        Check(o.Count == 0, "9 s after unpausing: not yet");
        o.Observe(70, true, L(U("s1", false, "Wolf")));
        Check(o.Count == 1 && o.Value == "1 (here only: Wolf)", "10 s of running game after unpausing: it counts (" + o.Value + ")");

        o = new Onesided { SettleSeconds = 40 };
        o.Observe(0, true, L(U("a", true)));
        o.Observe(500, true, L(U("a", true)));
        Check(o.Count == 0, "one long gap between two looks (a loading screen) adds " + o.MaxStep + " s at most, not the whole gap");
        o = new Onesided();
        o.Observe(0, true, L(U("a", true)));
        o.Observe(12, true, L(U("a", true)));
        Check(o.Count == 1, "two looks one state check apart (the summary read once per check while nothing changes) are enough");
        o = new Onesided();
        o.Observe(0, true, L(U("a", true)));
        o.Observe(12, false, L(U("a", true)));
        Check(o.Count == 0, "but not when the copy was paused in between");

        o = new Onesided { MinSightings = 3 };
        o.Observe(0, true, L(U("a", true)));
        for (int i = 1; i <= 6; i++) o.Observe(i * 2, true, i == 6 ? L(U("a", true)) : L(U("a", true)));
        Check(o.Count == 1, "seen often enough and long enough: counts");
        o = new Onesided { SettleSeconds = 0, MinSightings = 2 };
        o.Observe(0, true, L(U("a", true)));
        Check(o.Count == 0, "never on the first look, whatever the settle time");
        o.Observe(0.1, true, L(U("a", true)));
        Check(o.Count == 1 && o.Value == "1 (host only: a)", "on the second look; a unit without a known blueprint is named by its id (" + o.Value + ")");

        o = new Onesided();
        for (double t = 0; t <= 30; t += 1) o.Observe(t, true, L(U("q", true, "Bear", "waiting in the creation queue"), U("z", false, "Ghost")));
        Check(o.Count == 1 && o.Excused == 1 && o.Value == "1 (here only: Ghost)" && o.Note == "host only: Bear (waiting in the creation queue)", "an excused unit never counts and is named in the note (" + o.Value + " / " + o.Note + ")");
        for (double t = 31; t <= 39; t += 1) o.Observe(t, true, L(U("q", true, "Bear"), U("z", false, "Ghost")));
        Check(o.Count == 1, "its settle time starts when the excuse ends");
        o.Observe(41, true, L(U("q", true, "Bear"), U("z", false, "Ghost")));
        Check(o.Count == 2 && o.Value == "2 (here only: Ghost, host only: Bear)", "and then it counts too (" + o.Value + ")");
        for (double t = 42; t <= 60; t += 1) o.Observe(t, true, L(U("q", true, "Bear"), U("z", false, "Ghost"), U("y", false, "Rat"), U("x", false, "Bat"), U("q", false, "Bear")));
        Check(o.Count == 5 && o.Value.EndsWith(", ...)") && o.Value.Split(',').Length == 4, "more than three: three names and '...'; the same id on the other copy is another unit (" + o.Value + ")");
        o.Reset();
        Check(o.Count == 0 && o.Value == "0" && o.Note == "", "no picture of the host's units: everything forgotten");
        o.Observe(61, true, L(U("z", false, "Ghost")));
        Check(o.Count == 0 && o.Waiting == 1, "and the settle time starts afresh afterwards");

        // #284: a unit a load of the host's save was made for, one-sided again: excused (never counts), named in the note
        o = new Onesided { NotFixedBySave = new HashSet<string> { "host:k1" } };
        for (double t = 0; t <= 30; t += 1) o.Observe(t, true, L(U("k1", true, "Kobold"), U("k2", true, "Wolf"), U("k1", false, "Rat")));
        Check(o.Count == 2 && o.Excused == 1 && o.Value == "2 (here only: Rat, host only: Wolf)" && o.Note == "host only: Kobold (" + Onesided.NotFixedExcuse + ")"
            && o.NotFixedNow.SequenceEqual(new[] { "host:k1" }) && !o.Counted.Contains("host:k1"),
            "#284: a unit a save load did not fix is excused and named; another unit, or the same id on the other copy, still counts (" + o.Value + " / " + o.Note + ")");
        o.NotFixedBySave = null; o.Observe(31, true, L(U("k1", true, "Kobold")));
        Check(o.NotFixedNow.Count == 0 && o.Excused == 0, "without the list nothing is excused for it");

        // #323: the scenario's answer after the fresh save: waits for the load and two looks, then REPAIRED or EXCUSED
        var loaded = new HashSet<string>();
        o = new Onesided { NotFixedBySave = loaded };
        o.Observe(0, true, L(U("k1", true, "Kobold")));
        string a = Onesided.AfterSave("k1", 0, 2, loaded, o.LooksSinceLoad, o.Count, o.Value, o.NotFixedNow, o.Note, false, false);
        Check(a.StartsWith("fail: waiting: no load") && a.Contains("0 of 2"), "#323 after-save: no save asked yet: waiting (" + a + ")");
        loaded.Add("host:k1");
        o.Reset();   // the load's loading screen
        a = Onesided.AfterSave("k1", 1, 2, loaded, o.LooksSinceLoad, o.Count, o.Value, o.NotFixedNow, o.Note, null, false);
        Check(a.StartsWith("fail: waiting: the host's save was loaded") && o.LooksSinceLoad == 0, "#323 after-save: loaded, no look since: still waiting (" + a + ")");
        o.Observe(40, true, L(U("k1", true, "Kobold")));
        Check(o.LooksSinceLoad == 0, "#323: the look in which the load's list grew does not count as a look after it");
        o.Observe(41, true, L(U("k1", true, "Kobold"))); o.Observe(42, false, L(U("k1", true, "Kobold")));
        Check(o.LooksSinceLoad == 1, "#323: a paused look does not count either (" + o.LooksSinceLoad + ")");
        o.Observe(43, true, L(U("k1", true, "Kobold")));
        a = Onesided.AfterSave("k1", 1, 2, loaded, o.LooksSinceLoad, o.Count, o.Value, o.NotFixedNow, o.Note, false, false);
        string r = Onesided.AfterSave("k1", 1, 2, loaded, o.LooksSinceLoad, o.Count, o.Value, o.NotFixedNow, o.Note, false, true);
        Check(a.StartsWith("ok: EXCUSED") && a.Contains("still there after loading") && a.Contains("NOT in the game") && r.StartsWith("fail: EXCUSED"),
            "#323 after-save: still one-sided after the load: EXCUSED, a fail when 'repaired' is asked (" + a + ")");
        o = new Onesided { NotFixedBySave = loaded };
        o.Observe(50, true, L()); o.Observe(51, true, L()); o.Observe(52, true, L());
        a = Onesided.AfterSave("k1", 1, 2, loaded, o.LooksSinceLoad, o.Count, o.Value, o.NotFixedNow, o.Note, true, true);
        Check(a.StartsWith("ok: REPAIRED") && a.Contains("is in the game on this copy"), "#323 after-save: gone from the one-sided list after the load: REPAIRED (" + a + ")");
        Check(Onesided.AfterSave("", 1, 2, loaded, 5, 0, "0", null, "", null, false).StartsWith("skip:"), "#323 after-save: nothing spawned here: skip");
        Check(Onesided.AfterSave("k9", 2, 2, loaded, 5, 0, "0", null, "", null, false).Contains("none left this session"), "#323 after-save: no saves left: said");

        var fresh = KingmakerCoop.Net.Protocol.Decode(KingmakerCoop.Net.Protocol.Encode(new KingmakerCoop.Net.Message { Type = KingmakerCoop.Net.MsgType.Resync, Text = Session.FreshSaveAsk }));
        var plain = KingmakerCoop.Net.Protocol.Decode(KingmakerCoop.Net.Protocol.Encode(new KingmakerCoop.Net.Message { Type = KingmakerCoop.Net.MsgType.Resync, Urgent = true }));
        Check(fresh.Text == Session.FreshSaveAsk && !fresh.Urgent && plain.Text == "" && plain.Urgent, "#284: a resync can ask for a fresh save; one without it reads as before");

        Check(Onesided.MaySave(0, 2, 100, -100000, 600) && Onesided.MaySave(1, 2, 700, 100, 600) && !Onesided.MaySave(1, 2, 699, 100, 600) && !Onesided.MaySave(2, 2, 100000, 100, 600), "last resort: twice a session at most, ten minutes apart");
        Check(FeatureSwitches.Find(FeatureSwitches.Onesided) != null && FeatureSwitches.Find(FeatureSwitches.Onesided).Side == "client" && FeatureSwitches.On(FeatureSwitches.Onesided), "the switch 'onesided' exists (client, on)");
        FeatureSwitches.Set(FeatureSwitches.Onesided, false);
        Check(Session.IsReportOnly(Session.OneSidedKey) && !Session.IsReportOnly("units.dead"), "switched off, units.oneSided is report-only");
        FeatureSwitches.Set(FeatureSwitches.Onesided, true);
        Check(!Session.IsReportOnly(Session.OneSidedKey), "switched on, it is counted");
    }

    static void Flow(int port)
    {
        var hg = new RecoverFakeGame("os-host"); var cg = new RecoverFakeGame("os-c");
        var host = new Session(hg); var c = new Session(cg);
        host.ReadySaveMinutes = 0; c.AutoCatchUpGapSeconds = 0;
        host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
        Until(() => c.Welcomed, 20, host, c);
        hg.Digest[Session.OneSidedKey] = "0"; cg.Digest[Session.OneSidedKey] = "0";
        Fast(14, host, c);
        Check(c.LastStateCheck.StartsWith("State check: in step"), "both copies have the same units: in step (" + c.LastStateCheck + ")");

        // switched off: shown, never counted, nothing asked
        const string ghost = "1 (host only: Kobold)";
        FeatureSwitches.Set(FeatureSwitches.Onesided, false);
        cg.Digest[Session.OneSidedKey] = ghost;
        Fast(45, host, c);
        Check(c.LastStateCheck.StartsWith("State check: in step") && c.LastStateNotes.Contains("units.oneSided: host=0 here=" + ghost) && c.CatchUpsAsked == 0 && c.OneSidedSaves == 0,
            "switch off: the one-sided unit is a note, the check stays in step, nothing is asked (" + c.LastStateNotes + ")");

        // switched on: the check differs and names it; the catch-up is asked first and mends it without a save
        FeatureSwitches.Set(FeatureSwitches.Onesided, true);
        int loads = cg.Loads, saves = hg.SavesStarted;
        Until(() => c.LastStateCheck.Contains("units.oneSided: host=0 here=" + ghost), 30, host, c);
        Check(c.LastStateCheck.Contains("values differ") && c.LastStateCheck.Contains("units.oneSided: host=0 here=" + ghost), "switch on: the state check differs and names the unit and its copy (" + c.LastStateCheck + ")");
        Until(() => c.CatchUpsFixed == 1, 60, host, c);
        Check(c.CatchUpsAsked == 1 && c.CatchUpsFixed == 1 && cg.Loads == loads && hg.SavesStarted == saves && c.OneSidedSaves == 0 && cg.Digest[Session.OneSidedKey] == "0",
            "a catch-up from the host's state is asked first; when it pairs the unit no save is made or loaded (" + c.LastCatchUp + ")");

        // another value the catch-up cannot mend never loads a save by itself (as before)
        cg.StubbornCatchUp = true; hg.Digest["units.dead"] = "3"; cg.Digest["units.dead"] = "5";
        Until(() => cg.Logs.Any(l => l.Contains("not reloading by itself")), 120, host, c);
        Check(cg.Logs.Any(l => l.Contains("not reloading by itself")) && cg.Loads == loads && c.OneSidedSaves == 0, "a different lasting value the catch-up cannot mend still never loads a save by itself");
        cg.Digest["units.dead"] = "3";
        Until(() => c.CatchUpState == "idle" && c.LastStateCheck.StartsWith("State check: in step"), 60, host, c);

        // the catch-up cannot mend it: the host's save, once
        cg.Digest[Session.OneSidedKey] = ghost;
        int resyncs = host.StoryResyncs;
        Until(() => c.OneSidedSaves == 1 && cg.Loads > loads, 120, host, c);
        Check(c.OneSidedSaves == 1 && cg.Loads == loads + 1 && host.StoryResyncs == resyncs + 1 && c.CatchUpsAsked >= 2
            && cg.Logs.Any(l => l.StartsWith("Co-op: a unit that only one copy has is still there after catching up (" + ghost + "); asking for the host's save (1 of 2")),
            "a unit still one-sided after the catch-up: the host's save is asked for and loaded as the last resort (" + (cg.Loads - loads) + " load, " + c.CatchUpsAsked + " catch-ups)");

        // still there after the load (the test keeps it): no second save within the gap
        cg.Digest[Session.OneSidedKey] = ghost;
        int asked = c.CatchUpsAsked, said = cg.Logs.Count(l => l.Contains("not reloading by itself"));
        Until(() => c.CatchUpsAsked >= asked + 2 && c.CatchUpState == "idle", 150, host, c);
        Check(c.OneSidedSaves == 1 && cg.Loads == loads + 1 && c.CatchUpsAsked >= asked + 2, "the same unit again: catch-ups go on, no second save within " + c.OneSidedSaveGapSeconds + " s (" + (c.CatchUpsAsked - asked) + " more catch-ups)");
        Check(cg.Logs.Count(l => l.Contains("not reloading by itself")) > said, "and the usual 'not reloading by itself' line is said meanwhile");

        // after the gap: a second and last one, then never again
        c.OneSidedSaveGapSeconds = 0;
        Until(() => c.OneSidedSaves == 2 && cg.Loads == loads + 2, 150, host, c);
        Check(c.OneSidedSaves == 2 && cg.Loads == loads + 2, "after the gap a second save is asked for (" + c.OneSidedSaves + ")");
        cg.Digest[Session.OneSidedKey] = ghost;
        Until(() => cg.Logs.Any(l => l.Contains("not loading again by itself for this")), 150, host, c);
        Fast(40, host, c);
        Check(c.OneSidedSaves == 2 && cg.Loads == loads + 2 && cg.Logs.Count(l => l.Contains("not loading again by itself for this")) == 1, "twice a session at most: said once, no third load");

        host.Stop(); c.Stop();
    }

    /// <summary>#284: the save asked for a one-sided unit is made fresh (not the one kept ready, which predates the unit);
    /// a unit that load did not fix gets no second save, said once; another unit still may.</summary>
    static void NotFixed(int port)
    {
        var hg = new RecoverFakeGame("os2-host"); var cg = new RecoverFakeGame("os2-c");
        var host = new Session(hg); var c = new Session(cg);
        host.ReadySaveMinutes = 0.5; c.AutoCatchUpGapSeconds = 0; c.OneSidedSaveGapSeconds = 0;
        host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
        Until(() => c.Welcomed, 20, host, c);
        hg.Digest[Session.OneSidedKey] = "0"; cg.Digest[Session.OneSidedKey] = "0";
        Until(() => host.ReadySavesMade == 1, 60, host, c);
        Fast(4, host, c);
        Check(host.ReadySavesMade == 1 && c.LastStateCheck.StartsWith("State check: in step"), "a save is kept ready and both copies are in step (" + c.LastStateCheck + ")");

        cg.StubbornCatchUp = true;
        const string ghost = "1 (host only: Kobold)";
        cg.Digest[Session.OneSidedKey] = ghost; cg.Digest[Session.OneSidedIdsKey] = "host:k1";
        int loads = cg.Loads, saves = hg.SavesStarted;
        Until(() => c.OneSidedSaves == 1 && cg.Loads > loads, 150, host, c);
        Check(c.OneSidedSaves == 1 && cg.Loads == loads + 1 && hg.SavesStarted == saves + 1 && host.ReadySavesSent == 0
            && hg.Logs.Any(l => l.Contains("Cleo asked for a freshly made save (not the one kept ready)")) && !hg.Logs.Any(l => l.Contains("sending the one kept ready")),
            "#284: the save asked for a one-sided unit is made fresh, not the one kept ready (" + (hg.SavesStarted - saves) + " new, " + host.ReadySavesSent + " kept sent)");
        Check(c.OneSidedNotFixedBySave.Contains("host:k1"), "the unit is known as one a save load was made for");

        // still there after the load: no second save for it, said once, although the gap and the cap would allow one
        cg.Digest[Session.OneSidedKey] = ghost; cg.Digest[Session.OneSidedIdsKey] = "host:k1";
        Until(() => cg.Logs.Any(l => l.Contains("a save cannot mend it")), 150, host, c);
        Fast(60, host, c);
        Check(c.OneSidedSaves == 1 && cg.Loads == loads + 1 && cg.Logs.Count(l => l.Contains("a save cannot mend it")) == 1 && !cg.Logs.Any(l => l.Contains("not reloading by itself") && l.Contains("units.oneSided")),
            "#284: a unit a save load did not fix: no second save, said once, and not the 'not reloading' line every time (" + c.OneSidedSaves + " saves)");

        // another unit: a save may still be asked for it
        cg.Digest[Session.OneSidedKey] = "1 (host only: Wolf)"; cg.Digest[Session.OneSidedIdsKey] = "host:k2";
        Until(() => c.OneSidedSaves == 2 && cg.Loads > loads + 1, 150, host, c);
        Check(c.OneSidedSaves == 2 && cg.Loads == loads + 2, "another unit still gets its save (" + c.OneSidedSaves + ")");
        host.Stop(); c.Stop();
    }
}

using System;
using KingmakerCoop;

/// <summary>Switch "flagecho" (src/Flagecho.cs): a counter flag the host's copy already raised is not counted again here.</summary>
static class FlagechoTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        // PC run q886, deadline-ladder-ch3, the joined copy's log in order: 18:31:27.751 "Story flags copied from host: 2
        // (AlarmFlag=1 (was not set), ...)", then the host's combat put its units into combat (27.761-27.901) and the area's
        // EvaluatedUnitCombatTrigger ran IncrementFlagValue AlarmFlag +1 here: "Story flag set: AlarmFlag=2" and six spriggans
        // only here. Replayed as the rule sees it: the copy's raise 0 -> 1, then this copy's own +1 0.15 s later.
        var f = new Flagecho();
        int alarm = 0;
        f.NoteHostCopy("AlarmFlag", alarm, 1, 27.751); alarm = 1;
        bool skip = f.TakeLocal("AlarmFlag", 1, 27.905);
        if (!skip) alarm += 1;
        Check(skip && alarm == 1 && f.Taken == 1, "[q886 deadline-ladder-ch3] the host's AlarmFlag 0 -> 1 copied first, then this copy's own +1 from the same combat start: not counted again (1, not 2: no extra spriggans here)");
        // the second patrol's trigger later on, with nothing copied before it: a new event, runs
        Check(!f.TakeLocal("AlarmFlag", 1, 30) && f.Ran == 1, "a second increment with no raise owed runs (this copy's trigger came first; the host's copy finds it equal later)");

        // this copy first: nothing owed, the increment runs; the host's copy then sets the same value (no raise noted by the bridge)
        f = new Flagecho();
        Check(!f.TakeLocal("Doom", 1, 5), "an increment before any copy of the host's runs");

        // two raises copied (0 -> 2 in one copy), two local increments: both taken, a third runs
        f = new Flagecho();
        f.NoteHostCopy("Doom", 0, 2, 10);
        Check(f.TakeLocal("Doom", 1, 10.5) && f.TakeLocal("Doom", 1, 10.6) && !f.TakeLocal("Doom", 1, 10.7), "a raise of 2 owes two increments of 1, not three");
        // raises in two copies add up within the window
        f = new Flagecho();
        f.NoteHostCopy("Doom", 0, 1, 10); f.NoteHostCopy("Doom", 1, 2, 11);
        Check(f.TakeLocal("Doom", 2, 12) && !f.TakeLocal("Doom", 1, 12.1), "two copied raises of 1 owe one increment of 2");
        // an increment larger than what is owed runs whole (it is not this echo)
        f = new Flagecho();
        f.NoteHostCopy("Doom", 0, 1, 10);
        Check(!f.TakeLocal("Doom", 3, 10.5) && f.TakeLocal("Doom", 1, 10.6), "an increment larger than the raise owed runs; the owed raise stays for its own echo");

        // the window: an increment long after the copy is another event
        f = new Flagecho();
        f.NoteHostCopy("AlarmFlag", 0, 1, 100);
        Check(!f.TakeLocal("AlarmFlag", 1, 100 + Flagecho.WindowSeconds + 0.1), "an increment more than " + Flagecho.WindowSeconds + " s after the copy runs");
        // a lowered or reset flag forgets what was owed
        f = new Flagecho();
        f.NoteHostCopy("AlarmFlag", 0, 1, 1); f.NoteHostCopy("AlarmFlag", 1, 0, 2);
        Check(!f.TakeLocal("AlarmFlag", 1, 3), "a flag the host lowered owes nothing");
        // other flags, zero and negative increments, Clear
        f = new Flagecho();
        f.NoteHostCopy("A", 0, 1, 1);
        Check(!f.TakeLocal("B", 1, 1.5) && !f.TakeLocal("A", 0, 1.5) && !f.TakeLocal("A", -1, 1.5) && !f.TakeLocal(null, 1, 1.5), "another flag, a zero or negative increment and no name are never taken");
        f.Clear();
        Check(!f.TakeLocal("A", 1, 1.6), "a loaded save clears what was owed");
        Check(Flagecho.Line("AlarmFlag", 1, 1).Contains("AlarmFlag +1") && Flagecho.Line(null, 1, 1).Contains("?"), "the log line names the flag and the increment");

        // the switch: a client-side opt-in, on by default, not one that must match
        FeatureInfo sw = FeatureSwitches.Find(FeatureSwitches.FlagEcho);
        Check(sw != null && sw.Default && Array.IndexOf(FeatureSwitches.BothCopies, FeatureSwitches.FlagEcho) < 0, "switch flagecho exists, is on by default and is the joined copy's own");
        return failed;
    }
}

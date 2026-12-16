using System;
using KingmakerCoop;

/// <summary>"pick &lt;member&gt; &lt;object&gt; or-none" (src/Pickobject.cs; PC rerun 2026-12-15 dungeon-hub-rest, the second use of the rest table).</summary>
static class PickobjectTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[pickobject] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        bool none;
        string[] w = Pickobject.Strip(new[] { "pick", "0", "Rest", "or-none" }, out none);
        Check(none && w.Length == 3 && w[2] == "Rest", "a last 'or-none' is taken off the words and noted");
        w = Pickobject.Strip(new[] { "pick", "0", "Rest" }, out none);
        Check(!none && w.Length == 3, "without it the words stay as they are");
        Pickobject.Strip(new string[0], out none);
        Check(!none, "no words: no or-none");
        Check(Pickobject.NoneFound("Rest", "Valerie", 40, false) == "fail: no usable object named like 'Rest' within 40 m of Valerie", "without or-none: the old failure, word for word (triage and old runs read it)");
        Check(Pickobject.NoneFound("Rest", "Valerie", 40, true).StartsWith("ok: no usable object named like 'Rest'"), "with or-none: a pass that still says what was looked for (run q94663c491002, the rest table used up)");
        // PC fixture job 2026-12-15 dungeon-shrine: the stage's altar was farther than the fixed 40 m
        int metres;
        w = Pickobject.StripMetres(new[] { "pick", "0", "altar", "300" }, out metres);
        Check(metres == 300 && w.Length == 3 && w[2] == "altar", "a distance after the name is read and taken off the words");
        w = Pickobject.StripMetres(new[] { "pick", "0", "altar" }, out metres);
        Check(metres == Pickobject.DefaultMetres && metres == 40 && w.Length == 3, "without one: 40 m, as before");
        w = Pickobject.StripMetres(Pickobject.Strip(new[] { "pick", "0", "altar", "250", "or-none" }, out none), out metres);
        Check(none && metres == 250 && w.Length == 3, "distance and or-none together (or-none last)");
        w = Pickobject.StripMetres(new[] { "pick", "0", "altar", "0" }, out metres);
        Check(metres == 40 && w.Length == 4, "0 m is not a distance: the word stays and the usage check refuses the line");
        w = Pickobject.StripMetres(new[] { "pick", "0", "altar", "5000" }, out metres);
        Check(metres == 40 && w.Length == 4, "more than " + Pickobject.MaxMetres + " m is refused the same way");
        w = Pickobject.StripMetres(new[] { "pick", "0", "altar", "-3" }, out metres);
        Check(metres == 40 && w.Length == 4, "a sign is not a distance");
        w = Pickobject.StripMetres(new[] { "pick", "0", "Rest", "table" }, out metres);
        Check(metres == 40 && w.Length == 4, "a word that is not a number stays (the usage check names the form)");
        Check(Pickobject.NoneFound("altar", "Valerie", 300, false) == "fail: no usable object named like 'altar' within 300 m of Valerie", "the failure names the distance looked at");
        Console.WriteLine(failed == 0 ? "PICKOBJECT PASSED" : "PICKOBJECT " + failed + " FAILED");
        return failed;
    }
}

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
        Console.WriteLine(failed == 0 ? "PICKOBJECT PASSED" : "PICKOBJECT " + failed + " FAILED");
        return failed;
    }
}

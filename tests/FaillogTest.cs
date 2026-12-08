// Audit 2026-12-08 R3: FailLog (src/Faillog.cs) logs a kind of failure with its stack once, then at most one short line
// per quiet time with the count left out. Not part of the mod.
using System;
using KingmakerCoop;

static class FaillogTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[faillog] " + what); if (!ok) failed++; }

    static Exception Thrown(string message)
    {
        try { throw new InvalidOperationException(message); } catch (Exception ex) { return ex; }
    }
    static Exception ThrownOther()
    {
        try { throw new ArgumentException("other"); } catch (Exception ex) { return ex; }
    }

    public static int Run()
    {
        failed = 0;
        var log = new FailLog(10);
        Exception a = Thrown("boom");
        string first = log.Line("Update failed", a, 0);
        Check(first != null && first.StartsWith("Update failed: System.InvalidOperationException: boom") && first.Contains(" at "), "the first failure of a kind is logged with its stack (" + first + ")");
        int nulls = 0;
        for (int i = 1; i <= 5; i++) if (log.Line("Update failed", Thrown("boom " + i), i) == null) nulls++;
        Check(nulls == 5 && log.Suppressed == 5, "the same kind inside the quiet time is not logged, and counted (" + nulls + ", " + log.Suppressed + ")");
        string other = log.Line("Update failed", ThrownOther(), 2);
        Check(other != null && other.Contains("ArgumentException") && other.Contains(" at "), "another exception at the same place is its own kind, with its stack");
        string other2 = log.Line("Order hook failed", a, 2);
        Check(other2 != null && other2.StartsWith("Order hook failed: "), "the same exception at another place is its own kind");
        string later = log.Line("Update failed", Thrown("boom 6"), 10.5);
        Check(later == "Update failed: InvalidOperationException: boom 6 (5 more like it not logged)", "after the quiet time one short line says how many were left out (" + later + ")");
        Check(log.Line("Update failed", Thrown("boom 7"), 11) == null, "and the quiet time starts again");
        Check(log.Line("Update failed", Thrown("boom 8"), 5) != null, "a clock that went back does not silence a kind for ever");
        var many = new FailLog(10);
        for (int i = 0; i < FailLog.MaxKinds + 3; i++) many.Line("k" + i, "x", a, 0);
        Check(many.Kinds <= FailLog.MaxKinds, "the kinds remembered are capped (" + many.Kinds + ")");
        Check(FailLog.KindOf("w", null) == "w" && new FailLog(1).Line("w", null, 0) == "w: ", "a missing exception does not throw");
        Console.WriteLine(failed == 0 ? "faillog: all passed" : "faillog: " + failed + " failed");
        return failed;
    }
}

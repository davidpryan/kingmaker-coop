using System;
using KingmakerCoop;

/// <summary>#330 item 8: the line a joined copy shows when the host's save did not load and the game content differs.</summary>
static class ContentloadTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[contentload] " + what); if (!ok) failed++; }

    public static int Run() {
        try {
            string a = ContentRules.Fingerprint(new[] { "x", "y" }), b = ContentRules.Fingerprint(new[] { "x", "y", "z" });
            Check(ContentRules.LoadTimeoutNote(() => new[] { a, b }).Contains("game content differs"), "different fingerprints: the content line");
            Check(ContentRules.LoadTimeoutNote(() => new[] { a, a }) == "", "same fingerprints: nothing");
            Check(ContentRules.LoadTimeoutNote(() => new[] { "", b }) == "", "this copy's fact unknown: nothing");
            Check(ContentRules.LoadTimeoutNote(() => new[] { a, "" }) == "", "no check ran (host's fact unknown): nothing");
            Check(ContentRules.LoadTimeoutNote(() => null) == "" && ContentRules.LoadTimeoutNote(null) == "", "no source: nothing");
            Check(ContentRules.LoadTimeoutNote(() => { throw new InvalidOperationException(); }) == "", "a failing source: nothing");
            Check(ContentRules.LoadTimeoutNote(() => new[] { a }) == "", "one fact only: nothing");
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "CONTENTLOAD PASSED" : "CONTENTLOAD: " + failed + " FAILED");
        return failed;
    }
}

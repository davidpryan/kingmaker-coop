using System;
using System.Linq;
using KingmakerCoop;

/// <summary>Gap "lootwin.gone" (docs/sync-lessons.md): a ghost bag goes once a whole list from the host lacks it.</summary>
static class LootsweepTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[lootsweep] " + what); if (!ok) failed++; }

    public static int Run() {
        try {
            var s = new Lootsweep();
            string[] here = { "bag-a", "bag-ghost", "bag-new" };
            Check(!s.Part("area1", 1, 1, new[] { "bag-a" }) && s.Extra(here).Count == 0, "a list nobody asked for removes nothing");
            s.Begin("area1");
            s.NoteAnnounced("bag-new");
            Check(!s.Part("area1", 1, 2, new[] { "bag-a" }) && s.Extra(here).Count == 0, "half a list removes nothing");
            Check(s.Part("area1", 2, 2, new string[0]), "the last part completes it");
            var extra = s.Extra(here);
            Check(extra.Count == 1 && extra[0] == "bag-ghost", "the bag the host no longer has goes; one announced after the ask stays: " + string.Join(",", extra.ToArray()));
            Check(s.Extra(here).Count == 0, "one list sweeps once");
            s.Begin("area1");
            Check(!s.Part("area2", 1, 1, new[] { "x" }) && s.Extra(here).Count == 0, "a list for another area does nothing");
            s.Begin("area1");
            s.Part("area1", 1, 2, new[] { "bag-a" });
            Check(!s.Part("area1", 1, 3, new[] { "bag-ghost" }) && s.Extra(here).Count == 0, "two crossed lists (other part counts): nothing removed until the next ask");
            s.Begin("area1");
            Check(s.Part("area1", 1, 1, here) && s.Extra(here).Count == 0, "the host has them all: nothing goes");
            s.Begin("area1"); s.Reset();
            Check(!s.Part("area1", 1, 1, new string[0]) && s.Extra(here).Count == 0, "after a reset (another area) the old ask is dropped");
            Check(s.Sweeps == 2, "Sweeps counts the complete lists (" + s.Sweeps + ")");
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "LOOTSWEEP PASSED" : "LOOTSWEEP: " + failed + " FAILED");
        return failed;
    }
}

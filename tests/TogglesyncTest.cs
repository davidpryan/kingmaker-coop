using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

static class TogglesyncTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[togglesync] " + what); if (!ok) failed++; }
    static KeyValuePair<string, bool> P(string k, bool on) { return new KeyValuePair<string, bool>(k, on); }

    /// <summary>Lesson 1 (docs/sync-lessons.md): a whole listing again on arrivals and every ResendSeconds.</summary>
    static void Backstopped()
    {
        var t = new Togglesync();
        string rage = Togglesync.Key("u-este", "g-rage"), pa = Togglesync.Key("u-este", "g-pa");
        Check(!t.ResendAll(0, 1), "the first listing after a start sends only what is on (not every toggle at once)");
        t.Changes(new[] { P(rage, true), P(pa, false) }, false);
        Check(!t.ResendAll(10, 1) && t.Changes(new[] { P(rage, true), P(pa, false) }, false).Count == 0, "nothing new, no reason: nothing sent");
        Check(t.ResendAll(11, 2), "a third player came in (arrivals moved on): the whole listing goes again");
        var c = t.Changes(new[] { P(rage, true), P(pa, false) }, true);
        Check(c.Count == 2 && c.Any(kv => kv.Key == pa && !kv.Value), "the whole listing holds the off toggles too, so a copy that has one on is put right");
        Check(!t.ResendAll(20, 2), "then not again before ResendSeconds");
        Check(t.ResendAll(11 + Togglesync.ResendSeconds, 2), "and again after ResendSeconds (a copy that missed a change heals)");
        t.Clear();
        Check(!t.ResendAll(100, 2), "after a Clear the first listing is again only the changes");
    }

    public static int Run() {
        try {
            Backstopped();
            var t = new Togglesync();
            string rage = Togglesync.Key("u-este", "g-rage"), pa = Togglesync.Key("u-este", "g-pa");
            Check(rage == "u-este|g-rage" && Togglesync.Key(null, null) == "|", "a toggle's key is unit|guid");
            Check(t.Changes(new[] { P(rage, false), P(pa, false) }).Count == 0, "toggles off from the start are not sent");
            var c = t.Changes(new[] { P(rage, true), P(pa, false) });
            Check(c.Count == 1 && c[0].Key == rage && c[0].Value, "run C: the host's AI switches Rage on: sent once");
            Check(t.Changes(new[] { P(rage, true), P(pa, false) }).Count == 0, "unchanged: nothing sent again");
            c = t.Changes(new[] { P(rage, false) });
            Check(c.Count == 1 && !c[0].Value, "switched off: sent as off");
            Check(t.Changes(null).Count == 0, "no listing: nothing");
            t.Changes(new[] { P(rage, true) });
            t.Clear();
            c = t.Changes(new[] { P(rage, true), P(pa, false) });
            Check(c.Count == 1 && c[0].Key == rage, "after Clear (a new session, a load) every toggle that is on is sent again");

            var client = new Togglesync();
            Check(client.Takes(rage, 10), "the host's state is taken for a toggle this player did not click");
            client.NoteOwnClick(rage, 10);
            Check(!client.Takes(rage, 11.9) && client.Takes(pa, 11.9), "for 2 s after this player's own click on it, not for that toggle (their message settles it)");
            Check(client.Takes(rage, 12), "after 2 s the host's state is taken again");
            var R = Togglesync.StateRoute.AsHostList;
            Check(Togglesync.Route(true, false, "", false) == R && Togglesync.Route(true, true, "", false) == R, "the host's list (host=1) is taken by every joined copy");
            Check(Togglesync.Route(false, true, "", false) == Togglesync.StateRoute.OwnerAnswer && Togglesync.Route(false, true, "not available", true) == Togglesync.StateRoute.OwnerAnswer, "the owner takes the host's answer to its own click (refusals and follow too)");
            Check(Togglesync.Route(false, false, "", false) == R && Togglesync.Route(false, false, null, false) == R, "A8: a watcher (3+ players) takes the host's immediate answer like the list, not a second later");
            Check(Togglesync.Route(false, false, "not available", false) == Togglesync.StateRoute.Ignore && Togglesync.Route(false, false, "saving", true) == Togglesync.StateRoute.Ignore, "a refusal or follow answer is for the owner only");
            var big = new Togglesync();
            for (int i = 0; i < Togglesync.MaxKeys + 5; i++) big.Changes(new[] { P("k" + i, true) });
            Check(big.Changes(new[] { P("k1", true) }).Count <= 1, "the table is bounded (cleared past MaxKeys; at worst a toggle is sent once more)");
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "TOGGLESYNC PASSED" : "TOGGLESYNC: " + failed + " FAILED");
        return failed;
    }
}

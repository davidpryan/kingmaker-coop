using System;
using KingmakerCoop;

/// <summary>n-edge A5, A6/E6: two players' different choices in a moment: the first stands, the second is refused by name.</summary>
static class FirstclaimTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[firstclaim] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        var c = new Firstclaim(8);
        Check(!c.Refuses("a", 1, 10), "nothing chosen yet: a choice is taken");
        c.Took("a", "Oleg's gate", 1, "Ann", 10);
        Check(c.Refuses("b", 2, 11) && c.Name == "Oleg's gate" && c.Who == "Ann", "Bo's different choice a second later is refused, and the line can name Ann's");
        Check(!c.Refuses("a", 2, 11), "Bo asking for the same thing is answered as before");
        Check(!c.Refuses("b", 1, 11), "Ann may change her mind");
        Check(!c.Refuses("b", 2, 18.1), "after the hold another choice may be made");
        c.Took("a", "", 1, null, 20);
        Check(c.Refuses("b", 3, 21) && c.Who == "another player", "an unnamed chooser is 'another player'");
        c.Clear();
        Check(!c.Refuses("b", 3, 21), "after Clear nothing stands");
        var u = new Recentuse();
        Check(u.UsedBy("lever", 2, 5) == -1, "A4: a lever nobody used is run");
        u.Used("lever", 1, 5);
        Check(u.UsedBy("lever", 2, 5.5) == 1, "A4: Bo's use half a second after Ann's is not run, and names Ann");
        Check(u.UsedBy("lever", 1, 5.5) == -1, "A4: Ann using it again is run");
        Check(u.UsedBy("door", 2, 5.5) == -1, "A4: another object is run");
        Check(u.UsedBy("lever", 2, 5 + Recentuse.WindowSeconds) == -1, "A4: after " + Recentuse.WindowSeconds + " s it is run");
        for (int i = 0; i < 80; i++) u.Used("o" + i, 1, 100 + i * 3);
        Check(u.UsedBy("o79", 2, 100 + 79 * 3 + 0.5) == 1, "A4: the list prunes old entries and keeps new ones");
        Console.WriteLine(failed == 0 ? "FIRSTCLAIM PASSED" : "FIRSTCLAIM " + failed + " FAILED");
        return failed;
    }
}

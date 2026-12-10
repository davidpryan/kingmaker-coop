using System;
using KingmakerCoop;

/// <summary>Which units' sides the host sends (src/Sidesend.cs). No ports.</summary>
static class SidesendTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[sidesend] " + what); if (!ok) failed++; }

    public static int Run() {
        Check(!Sidesend.Send(false, false, false, false, false), "an untouched unit out of combat on its blueprint's side: not sent (keeps snapshots small)");
        Check(Sidesend.Send(true, false, false, false, false), "in combat: sent");
        Check(Sidesend.Send(false, true, false, false, false), "full recovery: sent");
        Check(Sidesend.Send(false, false, true, false, false), "player side (a companion back from Mobs, q886 faction-swap): sent");
        Check(Sidesend.Send(false, false, false, true, false), "out of combat, off its blueprint's side (q886 ch5-bard-defection, Mobs -> Neutrals): sent");
        Check(Sidesend.Send(false, false, false, false, true), "back on its blueprint's side out of combat after its side was sent once: still sent, so the switch back is seen");
        return failed;
    }
}

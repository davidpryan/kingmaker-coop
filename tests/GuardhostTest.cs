// Scene scan row 4 (switch "guardhost"): level guards detect on the host only (src/Guardhost.cs). No sockets.
using System;
using KingmakerCoop;

static class GuardhostTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[guardhost] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        Check(Guardhost.SkipHere(true, true) && !Guardhost.SkipHere(true, false) && !Guardhost.SkipHere(false, true), "a joined copy skips its guards only with the switch on and the host deciding");
        Check(Guardhost.Detected(0, 1) && Guardhost.Detected(2, 3) && !Guardhost.Detected(1, 1) && !Guardhost.Detected(2, 1), "a detection is a guard's set growing in one tick");
        Check(Guardhost.What("IrovettiTent_Guard", "Valerie") == "guard IrovettiTent_Guard detected Valerie" && Guardhost.What(null, null).Contains("a party member"), "the host-lists line names the guard");
        FeatureInfo info = FeatureSwitches.Find(FeatureSwitches.GuardHost);
        Check(info != null && FeatureSwitches.On(FeatureSwitches.GuardHost), "the switch guardhost exists and is on by default");
        return failed;
    }
}

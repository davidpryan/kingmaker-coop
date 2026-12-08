using System;
using KingmakerCoop;

static class IronmanTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[ironman] " + what); if (!ok) failed++; }
    public static int Run() {
        failed = 0;
        Check(Ironman.Warning(false) == null, "no warning in a normal game");
        Check(Ironman.Warning(true) == Ironman.Text && Ironman.Text.Contains("Iron Man") && Ironman.Text.Contains("normal-mode"), "iron man: the warning names the mode and the way out");
        return failed;
    }
}

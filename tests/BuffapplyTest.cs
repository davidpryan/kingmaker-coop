// The test bot's "buff-apply <unit> <name> [dc <n>]" words (src/Buffapply.cs).
using System;
using KingmakerCoop;

static class BuffapplyTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[buffapply] " + what); if (!ok) failed++; }
    static Buffapply.Words R(string line) { return Buffapply.Read(line.Split(' ')); }

    public static int Run()
    {
        failed = 0;
        Check(R("buff-apply 1 AidBuff").Error == null && R("buff-apply 1 AidBuff").Name == "AidBuff" && R("buff-apply 1 AidBuff").Dc == 0, "no dc: the game's default, as before (curse-buff, fact-data)");
        Check(R("buff-apply {victim} DominatePersonBuff dc 99").Dc == 99 && R("buff-apply {victim} DominatePersonBuff dc 99").Error == null, "dc 99 (PC rerun 2026-12-15 ch5-dominate-owned: the round save at DC 11 ended the buff)");
        Check(R("buff-apply 1 X dc 0").Error != null && R("buff-apply 1 X dc 100").Error != null && R("buff-apply 1 X dc").Error != null && R("buff-apply 1 X dc -5").Error != null, "dc outside 1..99 or missing fails");
        Check(R("buff-apply 1 X permanent").Error != null && R("buff-apply 1 X permanent").Error.Contains("permanent"), "an unknown word fails and names it");
        Check(R("buff-apply 1").Error != null && Buffapply.Read(null).Error != null, "too few words fail");
        Console.WriteLine("[buffapply] " + (failed == 0 ? "all passed" : failed + " failed"));
        return failed;
    }
}

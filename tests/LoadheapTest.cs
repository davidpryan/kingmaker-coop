using System;
using System.IO;
using KingmakerCoop;

/// <summary>
/// Issue #1115 (6-hour soak, 2026-12-16): the joined copies' settled heap rose about 1.9 MB per host-save load over 37
/// loads; the host, which loaded none, stayed nearly flat. This suite takes the game-free side out of the question: a
/// joined copy receives and loads 30 host saves of 2 MB (each a little changed from the last), and its settled heap after the last load may be at most a few MB above the one after the third. Keeping
/// one save's bytes per load would add about 54 MB here. Measured 2026-12-17: about 0.12 MB over 27 loads (log lines).
/// </summary>
public static class LoadheapTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) failed++; }
    static void Pump(params Session[] s) { for (int i = 0; i < 40; i++) { foreach (var x in s) x.Update(0.05f); TW.Nap(5); } }

    public const int Loads = 30, SaveBytes = 2 * 1024 * 1024;
    public const double MaxGrowthMb = 8;

    public static int Run() {
        failed = 0;
        const int port = 11990;
        var hg = new FakeGame("lm-host"); var ag = new FakeGame("lm-a");
        var host = new Session(hg); var a = new Session(ag);
        host.AutoSendSaves = false;
        host.StartHost(port, "H"); a.Join("127.0.0.1", port, "A"); Pump(host, a);
        Check(a.Status == "Joined", "loadheap: the joined copy is in (" + a.Status + ")");
        var rng = new Random(3); var save = new byte[SaveBytes]; rng.NextBytes(save);
        long third = -1, last = -1; int loaded = 0;
        string quick = Path.Combine(hg.SaveFolder, "Quick.zks");
        for (int n = 0; n < Loads; n++) {
            for (int k = 0; k < 2000; k++) save[rng.Next(save.Length)] = (byte)rng.Next(256);
            File.WriteAllBytes(quick, save);
            File.SetLastWriteTimeUtc(quick, DateTime.UtcNow.AddSeconds(n));
            int before = ag.Loads;
            host.SendLatestSave();
            for (int i = 0; i < 40 && ag.Loads == before; i++) Pump(host, a);
            Pump(host, a);
            if (ag.Loads > before) loaded++;
            ag.LoadedBytes = null;   // the fake game's own copy of the last save is not the mod's
            last = GC.GetTotalMemory(true);
            if (n == 2) third = last;
        }
        double grew = (last - third) / 1048576.0;
        Check(loaded == Loads, "loadheap: every host save was received and loaded (" + loaded + " of " + Loads + ")");
        Check(grew < MaxGrowthMb, "loadheap: the session keeps no save per load: heap after load " + Loads + " is " + grew.ToString("F2") + " MB above load 3 (limit " + MaxGrowthMb + " MB; keeping one 2 MB save per load would be about " + ((Loads - 3) * 2) + " MB)");
        a.Stop(); host.Stop(); Pump(host, a);
        return failed;
    }
}

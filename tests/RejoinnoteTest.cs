using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>Gaps 3, 5, 6: rejoin notice, stale transfer line, load-failure cause. Game-free.</summary>
static class RejoinnoteTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[rejoinnote] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        // The mid-transfer notice check measures the streamed whole-file path; with "savedelta" on (default since
        // 2026-12-06) the host reads the save in one frame instead (as LifeTest's savestream does).
        bool parts = FeatureSwitches.On(FeatureSwitches.SaveParts);
        FeatureSwitches.Set(FeatureSwitches.SaveParts, false);
        try { Words(); Notices(); LoadFailed(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.SaveParts, parts); }
        Console.WriteLine(failed == 0 ? "REJOINNOTE PASSED" : "REJOINNOTE " + failed + " FAILED");
        return failed;
    }

    static void Words()
    {
        Check(Rejoinnote.SoloReplaced(true).Contains("replaces anything you do alone") && Rejoinnote.SoloReplaced(true).Contains("backup"), "replace notice with the backup on names the backup");
        Check(Rejoinnote.SoloReplaced(false).Contains("replaces anything you do alone") && !Rejoinnote.SoloReplaced(false).Contains("backup"), "replace notice with the backup off does not promise one");
        string dlc = "Bo differs from the host - game version 2.1.6 vs host 2.1.7b; DLC only the host has: Wrath. Expect things to drift apart until these match.";
        string t = Rejoinnote.LoadFailed(new[] { "other", dlc });
        Check(t.Contains("Likely cause: game version 2.1.6 vs host 2.1.7b; DLC only the host has: Wrath") && !t.Contains("Expect"), "a DLC and version difference is named as the likely cause (" + t + ")");
        Check(!Rejoinnote.LoadFailed(new[] { "P2 differs from the host - co-op mod 1 vs host 2. Expect x." }).Contains("Likely cause"), "a mod-only difference is not blamed");
        Check(Rejoinnote.LoadFailed(null).Contains("see the log") && Rejoinnote.LoadFailed(new string[0]).Contains("see the log"), "no noted difference: the log is pointed to");
    }

    static Session Client(out RecoverFakeGame cg, out Session host, out PartyHub hub, out RecoverFakeGame hg, out Func<bool> stepUntilJoined, out Action<double> step, Action<RecoverFakeGame, RecoverFakeGame> pre = null)
    {
        hub = new PartyHub();
        hg = new RecoverFakeGame("rn-host"); hg.Digest["area"] = "Oleg";
        host = new Session(hg) { ReadySaveMinutes = 0 };
        host.StartHost(hub, "Host", "hosting");
        cg = new RecoverFakeGame("rn-client"); cg.Digest["area"] = "Oleg";
        if (pre != null) pre(hg, cg);
        var cs = new Session(cg) { PlayerKey = "key-c" };
        PartyHub h = hub; PartyHubEnd end = null;
        Func<ITransport> connect = () => { end = h.Connect(); return end; };
        cs.Join(connect(), "Cy", "joining", connect, "mem:cy");
        Session hs = host, c = cs;
        step = secs => { for (double e = 0; e < secs; e += 0.05) { hs.Update(0.05f); c.Update(0.05f); } };
        Action<double> st = step;
        stepUntilJoined = () => { for (int i = 0; i < 200 && !c.Welcomed; i++) st(0.25); return c.Welcomed; };
        return cs;
    }

    static void Notices()
    {
        RecoverFakeGame cg, hg; Session host; PartyHub hub; Func<bool> joined; Action<double> step;
        Session c = Client(out cg, out host, out hub, out hg, out joined, out step);
        Check(joined(), "the client joined");
        step(2);
        // the host goes away (clean stop): the notice says solo progress is replaced
        host.Stop(); step(1);
        Check(c.LeaveNotice.Contains("replaces anything you do alone") && !c.LeaveNotice.Contains("keep playing or save"), "after the host is lost the notice says solo progress is replaced on rejoin (" + c.LeaveNotice + ")");
        c.Stop();

        // the host goes away in the middle of a save transfer: no stale percentage
        Session c2 = Client(out cg, out host, out hub, out hg, out joined, out step);
        joined(); step(2);
        var big = new byte[12 * 1024 * 1024]; new Random(5).NextBytes(big);
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(hg.SaveFolder, "Quick.zks"), big);
        host.SendLatestSave();
        bool mid = false;
        for (int i = 0; i < 400 && !mid; i++) { step(0.05); mid = c2.SaveNotice.StartsWith("Receiving the host's save..."); }
        Check(mid && !c2.SaveNotice.StartsWith("Received"), "the save was arriving when the host left (" + c2.SaveNotice + ")");
        host.Stop(); step(1);
        Check(!c2.SaveNotice.StartsWith("Receiving") && c2.SaveNotice == Rejoinnote.TransferCut, "after the host leaves mid transfer the notice no longer says Receiving (" + c2.SaveNotice + ")");
        c2.Stop();
    }

    static void LoadFailed()
    {
        RecoverFakeGame cg, hg; Session host; PartyHub hub; Func<bool> joined; Action<double> step;
        Session c = Client(out cg, out host, out hub, out hg, out joined, out step, (h, j) => { h.Dlcs = new List<string> { "Wrath" }; j.Dlcs = new List<string>(); j.LoadWorks = false; });
        Check(joined(), "load failure: the client joined a host with a DLC the client lacks");
        step(2);
        Check(c.Warnings.Any(w => w.Contains("DLC only the host has: Wrath")), "load failure: the host's welcome noted the DLC difference (" + string.Join(" | ", c.Warnings.ToArray()) + ")");
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(hg.SaveFolder, "Quick.zks"), new byte[] { 1, 2, 3, 4 });
        host.SendLatestSave();
        bool failedLoad = false;
        for (int i = 0; i < 600 && !failedLoad; i++) { step(0.1); failedLoad = c.SaveStoreProblem != null; }
        Check(failedLoad && c.SaveNotice.Contains("Wrath") && c.SaveNotice.Contains("Likely cause") && c.LastProblem == c.SaveNotice, "load failure: the player is told the DLC is the likely cause (" + c.SaveNotice + ")");
        c.Stop(); host.Stop();
    }
}

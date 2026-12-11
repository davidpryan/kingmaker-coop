using System;
using KingmakerCoop;

/// <summary>D11 (docs/risks/n-player-edge-cases.md): the host's speaker rule judges only answers of the conversation on
/// screen (src/Dlgscope.cs). A HeadlessDialog answer (kingdom AI, cutscene rank-up) during an open conversation whose
/// speaker is another player runs instead of becoming "Host suggests ...". No game.</summary>
static class DlgscopeTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[dlgscope] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Scope(); Flow(); OtherArea(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "DLGSCOPE PASSED" : "DLGSCOPE: " + failed + " FAILED");
        return failed;
    }

    const string Open = "dialog-guid", Other = "other-guid";

    static void Scope() {
        Check(DialogScope.Judged(Open, Open, false, true), "a real answer offered at the open conversation's line: judged");
        Check(DialogScope.Judged(Open, Open, true, false), "continue/exit in the open conversation: judged (the rule lets it run)");
        Check(!DialogScope.Judged(Open, Open, false, false), "an answer not offered on screen (HeadlessDialog's): not judged, it runs");
        Check(!DialogScope.Judged(Other, Open, false, true), "another conversation on screen: not judged");
        Check(!DialogScope.Judged("", Open, false, true), "no conversation on screen: not judged");
        Check(!DialogScope.Judged(null, Open, false, true), "no conversation on screen (null): not judged");
    }

    /// <summary>The host's gate as GameBridge.DlgspeakerHostMayRun writes it, with the real DialogSpeaker: P2 speaks.</summary>
    static void Flow() {
        const int Host = 0, P2 = 1, P3 = 2, P4 = 3;
        var d = new DialogSpeaker();
        int speaker = d.Begin(Open, P2, Host, 0, p => p == Host || p == P2 || p == P3 || p == P4);
        Check(speaker == P2 && d.Open, "P2 started the conversation and speaks");
        Func<bool, bool, bool> hostMayRun = (system, offered) =>
            !DialogScope.Judged(Open, d.Dialog, system, offered) || d.Ask(Host, system) == DialogSpeaker.Verdict.Run;
        Check(hostMayRun(false, false), "D11: the kingdom AI's headless answer on the host while P2 speaks: runs, not a suggestion");
        Check(!hostMayRun(false, true), "the host's click on an offered answer while P2 speaks: a suggestion, not run");
        Check(hostMayRun(true, false), "a system answer (continue) on the host: runs");
    }

    /// <summary>Sync review 2026-12-10: a joined copy on the world map while the host is in a location holds the host's
    /// conversation steps; in the same area it plays them.</summary>
    static void OtherArea()
    {
        var hg = new FakeGame("ds-host") { AreaId = "Oleg" };
        var ag = new FakeGame("ds-ann") { AreaId = "Oleg" };
        var hub = new PartyHub();
        var host = new Session(hg); host.StartHost(hub, "Host", "hosting");
        var ann = new Session(ag); ann.Join(hub.Connect(), "Ann", "joining");
        Action step = () => { for (int i = 0; i < 80; i++) { host.Update(0.05f); ann.Update(0.05f); } };
        try
        {
            step();
            Check(ann.Welcomed && !DialogScope.HoldForArea(ann.AreaMismatch), "same area: the host's conversation plays on the joined copy (" + ann.HostArea + "/" + ag.AreaId + ")");
            ag.AreaId = "GlobalMap"; step();
            Check(DialogScope.HoldForArea(ann.AreaMismatch), "the joined copy is on the world map while the host is in Oleg's: the conversation waits (mutation twin dialog_plays_in_other_area)");
            ag.AreaId = "Oleg"; step();
            Check(!DialogScope.HoldForArea(ann.AreaMismatch), "arrived: it plays");
        }
        finally { ann.Stop(); host.Stop(); }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>
/// src/Dlgreplace.cs (switch "dlgreplace", owner's answer 2026-12-15): a conversation the host's game refused to start
/// runs its ReplaceActions on every copy at once. Rules, the scene-talk release, then a host and three joined players on
/// the in-memory hub, where the replacement sets the mirror order back (the House at the Edge of Time's MirrorOrder;
/// kept apart from the live flag copy here, as a bark, a spawn or an objective would be) and the joined copies must
/// have it within a second.
/// </summary>
static class DlgreplaceTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[dlgreplace] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        Rules();
        SceneTalkRelease();
        Table();
        return failed;
    }

    static void Rules()
    {
        Check(DialogReplace.Reaches(true, false, false), "scheduled, no Dialog mode, game not over: the conditions are checked");
        Check(!DialogReplace.Reaches(false, false, false) && !DialogReplace.Reaches(true, true, false) && !DialogReplace.Reaches(true, false, true),
            "nothing scheduled, 'start dialog twice', game over: returns before ReplaceActions");
        var b = new DialogReplace.Before { Dialog = "g1", Name = "ThirdMirror", HasReplaceActions = true, Unit = "u7",
            Place = new Dictionary<string, string> { { "x", "1" }, { "mo", "m3" }, { "dialog", "never-this" } } };
        Check(DialogReplace.Replaced(b, false, false), "no conversation open after the call: replaced");
        Check(!DialogReplace.Replaced(b, true, true) && !DialogReplace.Replaced(b, false, true) && !DialogReplace.Replaced(null, false, false), "a conversation began (or an early return): not replaced");
        Check(DialogReplace.WorthSending(b, true) && !DialogReplace.WorthSending(new DialogReplace.Before { Dialog = "g2" }, true), "sent only when the conversation has ReplaceActions");
        var m = DialogReplace.Message(b);
        Check(m["dialog"] == "g1" && m["name"] == "ThirdMirror" && m["unit"] == "u7" && m["mo"] == "m3" && m["x"] == "1", "the message: conversation, first speaker, map object; the place never overwrites the conversation");
        Check(DialogReplace.OnStep(true, true) == DialogReplace.Play.Run && DialogReplace.OnStep(true, false) == DialogReplace.Play.Unknown && DialogReplace.OnStep(false, true) == DialogReplace.Play.Off,
            "joined copy: run, unknown conversation, switch off");
        Check(Topicdrift.All().Any(d => d.Topic == DialogReplace.Topic), "the topic is declared with how drift is caught");
        Check(HookOwners.Patches.ContainsKey("DialogBeganPrefix") && HookOwners.Patches["DialogBeganPrefix"] == HookOwners.Core, "the prefix keeps the conversation hook core");
    }

    static void SceneTalkRelease()
    {
        var t = new SceneTalk();
        t.LocalAsked("g1", "ThirdMirror", 10);
        Check(t.Due(g => false, "", 11).Count == 0, "a cutscene here waits for the host's conversation");
        t.HostRefused("g1", 12);
        var due = t.Due(g => false, "", 12.5);
        Check(due.Count == 1 && due[0].Guid == "g1", "the host's game refused it: the cutscene waiting here goes on");
        var u = new SceneTalk();
        u.HostStarted("g2", 1);
        u.LocalAsked("g2", "Open", 2);
        u.HostRefused("g2", 3);
        Check(u.Due(g => false, "", 4).Count == 0, "a refusal never marks the host's open conversation as over");
    }

    static void Table()
    {
        var hg = new ReplaceGame("dr-host");
        var host = new Session(hg) { ReadySaveMinutes = 0, AutoSendSaves = false, AutoLoadSaves = false };
        hg.S = host;
        var hub = new PartyHub();
        host.StartHost(hub, "H", "hosting");
        var all = new List<Session> { host };
        var gs = new List<ReplaceGame>();
        var cs = new List<Session>();
        for (int i = 0; i < 3; i++)
        {
            var g = new ReplaceGame("dr-c" + i);
            var s = new Session(g) { AutoLoadSaves = false };
            g.S = s;
            s.Join(hub.Connect(), "P" + (i + 2), "joining");
            all.Add(s); cs.Add(s); gs.Add(g);
        }
        Action<double> step = sec => { for (double e = 0; e < sec; e += 0.05) { foreach (Session s in all) s.Update(0.05f); foreach (ReplaceGame g in gs) g.Tick(0.05); } };
        for (double e = 0; e < 20 && !cs.All(s => s.Welcomed); e += 0.25) step(0.25);
        foreach (ReplaceGame g in gs.Concat(new[] { hg })) g.Order = "1";
        step(6);
        Check(cs.All(s => s.Welcomed), "host and three joined players");

        // The second mirror in the wrong order: the host's game refuses ThirdMirror and its replacement sets MirrorOrder to 0.
        hg.StartRefused(new DialogReplace.Before { Dialog = "g-third", Name = "ThirdMirror_HATEOT_dialog", HasReplaceActions = true, Unit = "u-mirror" });
        step(1);
        Check(hg.Order == "0", "the host's flag set back by its own game");
        Check(gs.All(g => g.Order == "0" && g.Played == 1), "every joined copy ran the replacement within a second (played " + gs[0].Played + "; P2 " + gs[0].Order + ", P3 " + gs[1].Order + ", P4 " + gs[2].Order + ")");
        Check(gs.All(g => g.LastUnit == "u-mirror"), "in the first speaker's context, as on the host");

        // A conversation with nothing to replace is not sent.
        hg.StartRefused(new DialogReplace.Before { Dialog = "g-empty", Name = "Plain", HasReplaceActions = false });
        step(1);
        Check(gs.All(g => g.Played == 1), "a refused conversation without ReplaceActions sends nothing");

        // A copy with the switch off leaves it to the state check (said once).
        gs[2].SwitchOn = false;
        hg.Order = "1"; foreach (ReplaceGame g in gs) g.Order = "1";
        hg.StartRefused(new DialogReplace.Before { Dialog = "g-third", Name = "ThirdMirror_HATEOT_dialog", HasReplaceActions = true });
        step(1);
        Check(gs[0].Order == "0" && gs[1].Order == "0" && gs[2].Order == "1" && gs[2].Logs.Any(l => l.Contains("switch dlgreplace is off here")),
            "switch off on P4: the others run it, P4 waits for the state check and says so");
        foreach (Session s in all) s.Stop();
    }
}

/// <summary>A copy whose conversations are refused on demand; the replacement sets Order to 0 (as GameBridge.Dlgreplace.cs runs ReplaceActions).</summary>
class ReplaceGame : RecoverFakeGame, IGame {
    public ReplaceGame(string n) : base(n) { }
    public Session S;
    public bool SwitchOn = true;
    public int Played; public string LastUnit;
    /// <summary>What the replacement changes: the mirror order (kept apart from the flag copy, which brings flags on its own).</summary>
    public string Order = "1";
    readonly List<Dictionary<string, string>> _steps = new List<Dictionary<string, string>>();
    double _clock;

    /// <summary>Host: the game refused this start and ran its replacement; the hook's postfix tells the others.</summary>
    public void StartRefused(DialogReplace.Before b)
    {
        Order = "0";
        if (DialogReplace.WorthSending(b, DialogReplace.Replaced(b, false, false))) S.SendGame(DialogReplace.Topic, DialogReplace.Message(b));
    }

    public void Tick(double dt)
    {
        _clock += dt;
        while (_steps.Count > 0)
        {
            var v = _steps[0]; _steps.RemoveAt(0);
            string name; v.TryGetValue("name", out name);
            switch (DialogReplace.OnStep(SwitchOn, true))
            {
                case DialogReplace.Play.Off: Logs.Add(DialogReplace.OffLine(name)); continue;
                case DialogReplace.Play.Unknown: Logs.Add(DialogReplace.UnknownLine(name)); continue;
            }
            Played++; v.TryGetValue("unit", out LastUnit);
            Order = "0";
        }
    }

    void IGame.OnGameMessage(string topic, Dictionary<string, string> v, int from)
    {
        if (topic == DialogReplace.Topic && S.Mode == SessionMode.Client) { _steps.Add(v); return; }
        OnGameMessage(topic, v, from);
    }
}

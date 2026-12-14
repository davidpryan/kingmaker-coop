using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Switch "scenetalk": a host conversation begun with speakers not required begins the same way on a joined copy.</summary>
static class DlgfreeTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[dlgfree] " + what); if (!ok) failed++; }

    public static int Run() {
        failed = 0;
        try { Mark(); NightlyRun(); NeverSeen(); PlainStart(); Replay(); Load(); PerCopy(); Wiring(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "DLGFREE PASSED" : "DLGFREE: " + failed + " FAILED");
        return failed;
    }

    static Dictionary<string, string> Start(bool free) {
        var v = new Dictionary<string, string> { { "dialog", "dlg-collector" }, { "name", "Collector_FinalDungeon_dialog" } };
        DialogSpeakerFree.Mark(v, free);
        return v;
    }

    static void Mark() {
        Check(DialogSpeakerFree.Wanted(Start(true)), "the host marks a start begun with speakers not required");
        Check(!Start(false).ContainsKey(DialogSpeakerFree.Key) && !DialogSpeakerFree.Wanted(Start(false)), "a normal start carries no mark (older copies see the same message)");
        Check(!DialogSpeakerFree.Wanted(null), "no message: not wanted");
    }

    // PC nightly 2026-12-14, ch7-storyteller: the host opened Collector_FinalDungeon_dialog with speakers not required
    // (the Collector unit is not in the area); the joined copy must hold the same setting from before the start until its
    // conversation is over, since the game reads it at every cue.
    static void NightlyRun() {
        var c = new DialogSpeakerFree();
        Check(c.Playing(Start(true), 10) == DialogSpeakerFree.Act.Take && c.Held, "marked start: turn it on before playing the start");
        Check(c.Tick(false, 10.05) == DialogSpeakerFree.Act.None, "the start runs on the game's next tick: still held while not open yet");
        Check(c.Tick(true, 10.1) == DialogSpeakerFree.Act.None, "open: held");
        Check(c.Tick(true, 25) == DialogSpeakerFree.Act.None && c.Held, "still open after many cues: held (each cue's CanShow reads it)");
        Check(c.Tick(false, 26) == DialogSpeakerFree.Act.Release && !c.Held, "seen and now closed: given back");
        Check(c.Tick(false, 27) == DialogSpeakerFree.Act.None && c.Taken == 1 && c.Released == 1, "given back once");
    }

    static void NeverSeen() {
        var c = new DialogSpeakerFree();
        c.Playing(Start(true), 0);
        Check(c.Tick(false, DialogSpeakerFree.UnseenSeconds - 1) == DialogSpeakerFree.Act.None, "not seen yet: wait");
        Check(c.Tick(false, DialogSpeakerFree.UnseenSeconds + 0.5) == DialogSpeakerFree.Act.Release, "never seen in 30 s: given back (it must not stay on for later conversations)");
    }

    static void PlainStart() {
        var c = new DialogSpeakerFree();
        Check(c.Playing(Start(false), 0) == DialogSpeakerFree.Act.None && !c.Held, "a normal start: nothing turned on (cue choice must follow the host's)");
        c.Playing(Start(true), 1);
        Check(c.Playing(Start(false), 2) == DialogSpeakerFree.Act.Release && !c.Held, "a normal start after a marked one: turned off before it is played");
    }

    static void Replay() {
        var c = new DialogSpeakerFree();
        c.Playing(Start(true), 0);
        Check(c.Playing(Start(true), 20) == DialogSpeakerFree.Act.None && c.Held, "the same start played again (scenetalk replay): kept, not taken twice");
        Check(c.Tick(false, 45) == DialogSpeakerFree.Act.None, "the unseen time counts from the last play");
        Check(c.Taken == 1, "one token for the replays");
    }

    static void Load() {
        var c = new DialogSpeakerFree();
        c.Playing(Start(true), 0);
        c.Tick(true, 1);
        Check(c.Reset() == DialogSpeakerFree.Act.Release && !c.Held, "a save loaded: given back");
        Check(c.Reset() == DialogSpeakerFree.Act.None, "nothing held: nothing to give back");
    }

    static void PerCopy() {
        var a = new DialogSpeakerFree(); var b = new DialogSpeakerFree(); var d = new DialogSpeakerFree();
        var start = Start(true);
        bool all = a.Playing(start, 0) == DialogSpeakerFree.Act.Take && b.Playing(start, 0.3) == DialogSpeakerFree.Act.Take && d.Playing(start, 0.6) == DialogSpeakerFree.Act.Take;
        a.Tick(true, 1); a.Tick(false, 2);
        Check(all && !a.Held && b.Held && d.Held, "three joined copies each hold their own setting from the same host message");
    }

    // The game part: the host marks its start with the game's setting, and the joined copy applies the rule before it plays it.
    static void Wiring() {
        string root = System.IO.Directory.GetCurrentDirectory();
        while (root != null && !System.IO.File.Exists(System.IO.Path.Combine(root, "AGENTS.md"))) root = System.IO.Path.GetDirectoryName(root);
        if (root == null) { Check(false, "no repository folder (AGENTS.md) above the current folder"); return; }
        string core = System.IO.File.ReadAllText(System.IO.Path.Combine(root, "src/Game/GameBridge.cs"));
        int began = core.IndexOf("public void AfterDialogBegan()", StringComparison.Ordinal);
        int send = began < 0 ? -1 : core.IndexOf("Session.SendGame(\"dialog.start\", v);", began, StringComparison.Ordinal);
        int mark = began < 0 ? -1 : core.IndexOf("DialogSpeakerFreeMark(v)", began, StringComparison.Ordinal);
        Check(mark > began && send > mark, "the host marks its dialog.start before sending it (AfterDialogBegan)");
        int tick = core.IndexOf("void DialogTick(float dt)", StringComparison.Ordinal);
        int play = tick < 0 ? -1 : core.IndexOf("DialogSpeakerFreePlaying(step.Values)", tick, StringComparison.Ordinal);
        int startCall = tick < 0 ? -1 : core.IndexOf("dialogs.StartDialogWithoutTarget(dialog, null, initiator)", tick, StringComparison.Ordinal);
        Check(play > tick && startCall > play, "a joined copy applies the host's setting before it plays the start (DialogTick)");
        Check(core.IndexOf("DialogSpeakerFreeTick()", tick < 0 ? 0 : tick, StringComparison.Ordinal) > tick, "a joined copy looks every frame whether to give it back");
        string part = System.IO.File.ReadAllText(System.IO.Path.Combine(root, "src/Game/GameBridge.Scenetalk.cs"));
        Check(part.Contains("MakeSpeakersNotRequired()") && part.Contains("Dispose()") && part.Contains("IgnoreRequiredSpeakers"), "the game part takes and gives back the game's own token and reads its setting");
    }
}

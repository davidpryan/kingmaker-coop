// The game-free bot actions of src/Botswitches.cs (disk-free, disk-notice, ack-mute, memory-*, owner-is): their answers
// on a copy that is not in a session. The scenarios that use them (diskroom, requestwait, partymemory) run in the game only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class BotswitchesTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[botswitches] " + what); if (!ok) failed++; }
    static string Do(Session s, string line) { return BotSwitches.Action(line.Split(' '), s); }

    public static int Run()
    {
        failed = 0;
        try
        {
            var s = new Session(new FakeGame("botswitches"));
            s.FreeMbOf = f => 4242;
            Check(Do(s, "disk-free 77").StartsWith("ok") && s.FreeMbOf("x") == 77, "disk-free <mb> makes the copy's free-space reader answer it");
            Check(Do(s, "disk-free 5").StartsWith("ok") && s.FreeMbOf("x") == 5, "a second disk-free changes the number");
            Check(Do(s, "disk-free real").StartsWith("ok") && s.FreeMbOf("x") == 4242, "disk-free real gives the real reader back (not the one before)");
            Check(Do(s, "disk-free real").StartsWith("ok") && s.FreeMbOf("x") == 4242, "a second disk-free real changes nothing");
            Check(Do(s, "disk-free").StartsWith("fail") && Do(s, "disk-free lots").StartsWith("fail") && Do(s, "disk-free -3").StartsWith("fail"), "disk-free without a number or with a bad one fails");
            Check(Do(s, "disk-notice").StartsWith("ok: no notice") && Do(s, "disk-notice only").StartsWith("fail"), "disk-notice: no notice yet; a text that is not in it fails");
            Check(Do(s, "ack-mute on").StartsWith("skip") && !s.BotMuteAcks && Do(s, "ack-mute maybe").StartsWith("fail"), "ack-mute is for the host only and takes on|off");
            Check(Do(s, "memory-reset").StartsWith("skip") && Do(s, "memory-reset-on-leave").StartsWith("skip") && Do(s, "memory-file").StartsWith("skip"), "the memory actions are for the host only");
            Check(Do(s, "memory-file x").StartsWith("fail"), "memory-file takes a number");
            Check(s.BotOwnerIs(null, "C").StartsWith("fail"), "owner-is names no one when the party member is not found");
            Check(Do(s, "activity levelup").StartsWith("ok") && s.LocalActivity == "levelup", "activity levelup: this copy reports level-up (" + s.LocalActivity + ")");
            s.LocalActivity = "";   // the game layer's frame: nothing open
            Check(s.LocalActivity == "levelup", "the game layer's own code does not replace the bot's until 'activity off'");
            Check(Do(s, "activity off").StartsWith("ok") && s.LocalActivity == "levelup" && (s.LocalActivity = "") == "" && s.LocalActivity == "", "activity off: the next frame's real code counts again");
            Check(Do(s, "activity") == null && Do(s, "activity a b").StartsWith("fail"), "bare activity is left to the game's report (full suite 2026-12-09: it was refused); two words fail");
            Check(Do(s, "notices").StartsWith("ok: no notice lines") && Do(s, "notices 1 left").StartsWith("fail") && Do(s, "notices x").StartsWith("fail"), "notices: none yet; a count that is not met fails; the count is a number");
            Check(Do(s, "notices 0 left").StartsWith("ok"), "notices 0: ok with none");
            s.Notices.Add("leave", "Client bot 2 left the session (crash)", s.Now); s.Notices.Add("leave", "Client bot 3 left the session (crash)", s.Now);
            Check(Do(s, "notices 2 LEFT the session").StartsWith("ok: 2 found"), "notices 2 <text>: both players' leave lines are counted (" + Do(s, "notices 2 left the session") + ")");
            Check(Do(s, "menu-hold on").StartsWith("skip") && !s.BotHoldLoad && Do(s, "menu-hold").StartsWith("fail"), "menu-hold is for a joined copy and takes on|off");
            Check(Do(s, "load-pause").StartsWith("ok: ''") && Do(s, "load-pause after 240 s").StartsWith("fail"), "load-pause: no line yet; a text not in it fails");
            Check(Do(s, "refused-mark").StartsWith("ok") && Do(s, "refused-new none").StartsWith("ok") && Do(s, "refused-new").StartsWith("fail") && Do(s, "refused-new x").StartsWith("fail"),
                "refused-mark / refused-new: none since the mark; at least one wanted fails; the count is a number");
            Check(Do(s, "unknown-thing") == null, "any other action is left to the others");
        }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        try { NoHold.Around(() => { Copies(); return 0; }); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        try { SwitchesLeftBehind(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "BOTSWITCHES PASSED" : "BOTSWITCHES " + failed + " FAILED");
        return failed;
    }

    /// <summary>
    /// Issue #1116: the words the verbgate, recstream, saveworker and resyncaskers scenarios count with, on a host and two
    /// joined copies over PartyHub: verb-ask (joined copy) is stopped at the host's gate and counted once by verb-gate;
    /// records-forget makes the next delta ask for the whole set, counted by records (asked / missing); save-loads counts.
    /// </summary>
    static void Copies()
    {
        bool gateWas = FeatureSwitches.On(FeatureSwitches.VerbGate), tableWas = FeatureSwitches.On(FeatureSwitches.Entitytable), recWas = FeatureSwitches.On(FeatureSwitches.RecStream);
        FeatureSwitches.Set(FeatureSwitches.VerbGate, true); FeatureSwitches.Set(FeatureSwitches.Entitytable, true); FeatureSwitches.Set(FeatureSwitches.RecStream, true);
        var hg = new RecoverFakeGame("bs-host"); hg.Digest["area"] = "Oleg";
        var host = new Session(hg) { ReadySaveMinutes = 0 };
        var hub = new PartyHub();
        host.StartHost(hub, "Host", "hosting");
        var copies = new List<Session>();
        Func<string, Session> join = name =>
        {
            var g = new RecoverFakeGame("bs-" + name); g.Digest["area"] = "Oleg";
            var c = new Session(g) { PlayerKey = "key-" + name };
            Func<ITransport> connect = () => hub.Connect();
            c.Join(connect(), name, "joining", connect, "mem:" + name);
            copies.Add(c);
            return c;
        };
        Action<double> step = seconds => { for (double e = 0; e < seconds; e += 0.05) { host.Update(0.05f); foreach (Session c in copies) c.Update(0.05f); } };
        try
        {
            Session a = join("Ann"), b = join("Bo");
            for (double e = 0; e < 10 && !copies.All(c => c.Welcomed); e += 0.25) step(0.25);
            step(2);
            host.Assign("u-amiri", a.LocalId);
            step(2);
            Check(Do(host, "verb-ask toggles.set Linzi").StartsWith("fail") && Do(a, "verb-ask toggles.set").StartsWith("fail") && Do(a, "verb-ask nothing Linzi").StartsWith("fail") && Do(a, "verb-ask toggles.set Nobody").StartsWith("fail"),
                "verb-ask: a joined copy's word; a topic that is no verb or a member nobody is fails");
            Check(Do(a, "verb-gate").StartsWith("skip") && Do(host, "verb-gate mark").StartsWith("ok") && Do(host, "verb-gate toggles.set x").StartsWith("fail") && Do(host, "verb-gate nothing 1").StartsWith("fail"), "verb-gate: the host's word; a topic and a count");
            Do(host, "verb-gate mark"); Do(a, "refused-mark"); Do(b, "refused-mark");
            string asked = Do(a, "verb-ask toggles.set Linzi");
            step(1);
            Check(asked.StartsWith("ok") && asked.Contains("Host's character") && Do(host, "verb-gate toggles.set 1").StartsWith("ok") && Do(a, "refused-new 1").StartsWith("ok") && Do(b, "refused-new none").StartsWith("ok"),
                "verb-ask about the host's Linzi: stopped once at the gate, the asker told why, the other player not (" + asked + "; " + Do(host, "verb-gate") + "; " + Do(a, "refused-new") + ")");
            Do(a, "refused-mark");
            Do(a, "verb-ask castfix.ask 2");
            step(1);
            Check(Do(host, "verb-gate castfix.ask 1").StartsWith("ok") && Do(a, "refused-new none").StartsWith("ok"), "a background ask (castfix.ask, by party index) is refused without a line on screen");
            Do(a, "verb-ask toggles.set Amiri");
            step(1);
            Check(Do(host, "verb-gate toggles.set 1").StartsWith("ok"), "a request about the asker's own Amiri passes the gate (still one stopped since the mark: " + Do(host, "verb-gate") + ")");

            Check(Do(host, "records-forget").StartsWith("fail") && Do(host, "records mark").StartsWith("ok") && Do(a, "records mark").StartsWith("ok") && Do(host, "records missing 1").StartsWith("fail: the host counts"), "records / records-forget: forget is a joined copy's; each side its own counters");
            Do(b, "records mark");
            Check(Do(a, "records-forget").StartsWith("ok"), "records-forget on Ann");
            host.Assign("u-linzi", a.LocalId); step(0.6); host.Assign("u-valerie", b.LocalId); step(0.6); host.Assign("u-linzi", Session.HostId);
            step(3);
            Check(Do(a, "records missing 1").StartsWith("ok") && Do(host, "records asked 1").StartsWith("ok") && Do(b, "records missing 1").StartsWith("fail"),
                "after the forget, Ann's next delta lacked its base: she asked, the host sent the whole set; Bo missed nothing (" + Do(a, "records") + "; " + Do(host, "records") + ")");
            Check(a.EntityDigest() == host.EntityDigest() && b.EntityDigest() == host.EntityDigest() && a.OwnerOf("u-valerie") == b.LocalId && a.OwnerOf("u-linzi") == Session.HostId,
                "and every copy's table is the host's again (Valerie Bo's, Linzi back with the host)");

            Check(Do(host, "save-loads").StartsWith("skip") && Do(a, "save-loads mark").StartsWith("ok") && Do(a, "save-loads at-most 0").StartsWith("ok") && Do(a, "save-loads at-least 1").StartsWith("fail") && Do(a, "save-loads at-most x").StartsWith("fail"),
                "save-loads: a joined copy's word; at-most / at-least against the mark");
            Check(Do(host, "save-worker mark").StartsWith("ok") && Do(host, "save-worker at-least 1").StartsWith("fail") && Do(host, "save-worker at-least").StartsWith("fail") && Do(a, "save-worker").Contains("saves stored on the worker 0"),
                "save-worker: nothing on the worker yet; at-least needs a number; the joined copy counts saves stored");
        }
        finally
        {
            foreach (Session c in copies) c.Stop();
            host.Stop();
            FeatureSwitches.Set(FeatureSwitches.VerbGate, gateWas); FeatureSwitches.Set(FeatureSwitches.Entitytable, tableWas); FeatureSwitches.Set(FeatureSwitches.RecStream, recWas);
        }
    }

    /// <summary>Full suite 2026-12-09: a scenario's switches as they were before survive a game that stopped mid-scenario.</summary>
    static void SwitchesLeftBehind()
    {
        string saved = FeatureSwitches.FilePath;
        try
        {
            string dir = TestTemp.New("switches-before"); Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "switches.txt");
            FeatureSwitches.ResetToDefaults();
            FeatureSwitches.Load(file);
            FeatureSwitches.WriteBefore(new Dictionary<string, bool> { { "glide", true }, { "motion", true } });
            FeatureSwitches.SetAll(false);   // safe mode, written to switches.txt; then the game stops
            Check(!FeatureSwitches.On("glide") && File.Exists(FeatureSwitches.BeforePath), "safe mode is in the file and the before-file is there");
            string line = FeatureSwitches.Load(file);
            Check(FeatureSwitches.On("glide") && FeatureSwitches.On("motion") && line.Contains("put back 2 switch(es)") && !File.Exists(FeatureSwitches.BeforePath),
                "the next start puts the remembered switches back, says so, and deletes the before-file (" + line + ")");
            line = FeatureSwitches.Load(file);
            Check(FeatureSwitches.On("glide") && !line.Contains("put back"), "and they are in switches.txt itself: read again, nothing to put back");
            FeatureSwitches.WriteBefore(new Dictionary<string, bool> { { "glide", true } });
            FeatureSwitches.ClearBefore();
            Check(!File.Exists(FeatureSwitches.BeforePath), "ClearBefore deletes it once the bot put them back itself");
        }
        finally { FeatureSwitches.ResetToDefaults(); FeatureSwitches.FilePath = saved; }
    }
}

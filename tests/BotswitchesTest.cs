// The game-free bot actions of src/Botswitches.cs (disk-free, disk-notice, ack-mute, memory-*, owner-is): their answers
// on a copy that is not in a session. The scenarios that use them (diskroom, requestwait, partymemory) run in the game only.
using System;
using System.Linq;
using KingmakerCoop;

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
            Check(Do(s, "unknown-thing") == null, "any other action is left to the others");
        }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "BOTSWITCHES PASSED" : "BOTSWITCHES " + failed + " FAILED");
        return failed;
    }
}

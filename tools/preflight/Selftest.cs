using System;
static class PreflightSelftest
{
    static int bad;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[preflight] " + what); if (!ok) bad++; }
    static int Main()
    {
        var s = PreflightLines.Parse("retry 20 C* summon-check {caster} may-cancel");
        Check(s != null && s.Role == "C" && string.Join(" ", s.Words) == "summon-check 0", "retry, C*, {var} and may-cancel are read as the bot reads them");
        s = PreflightLines.Parse("always H give-to {x} {x.owner}");
        Check(s != null && s.Role == "H" && string.Join(" ", s.Words) == "give-to 0 H", "always and {x.owner}");
        Check(PreflightLines.Parse("# H x") == null && PreflightLines.Parse("wait 5") == null && PreflightLines.Parse("expect-same cue") == null
            && PreflightLines.Parse("H") == null && PreflightLines.Parse("$who crowd-spawn $n") == null && PreflightLines.Parse("C4 x") == null && PreflightLines.Parse("C soak-drop 5") == null && PreflightLines.Parse("H pick a any") == null, "comments, waits, checks, a bare role, templates, C4 and the bot's own steps are not game steps");
        Check(PreflightLines.Finding("clock-ahead", "fail: usage clock-ahead <1-3000 seconds>") == "usage", "usage line (backup-restore, 2026-12-09)");
        Check(PreflightLines.Finding("objective-deadline", "fail: objective-deadline <seconds> (1 to 3600 game seconds until the objective fails)") == "usage", "verb then grammar (deadline-rest, 2026-12-09)");
        Check(PreflightLines.Finding("activity", "fail: activity <code>|off") == "usage", "activity's grammar");
        Check(PreflightLines.Finding("crowd-spawn", "fail: crowd-spawn <n 1-200> [bp <blueprint|guid|enemy>]") == "usage", "crowd-spawn's grammar");
        Check(PreflightLines.Finding("goto-area", "fail: goto-area does not know the word 'Square' (first, try, force)") == "words", "an unknown word");
        Check(PreflightLines.Finding("soak-x", "fail: unknown soak action 'soak-x' (soak-load)") == "words", "an unknown action");
        Check(PreflightLines.Finding("kingdom-bp", "fail: kingdom-bp is for the host") == "side", "the wrong side");
        Check(PreflightLines.Finding("objective-deadline", "fail: objective-deadline makes an objective fail for good on the host; first `H backup-save <name>` in this run") == null, "the backup-save guard is state, not a finding");
        Check(PreflightLines.Finding("spawn-check", "fail: state none: nothing was spawned on this copy") == null && PreflightLines.Finding("x", "fail: not in a game") == null
            && PreflightLines.Finding("x", "ok: done") == null && PreflightLines.Finding("x", null) == null, "state answers are not findings");
        Console.WriteLine(bad == 0 ? "PREFLIGHT SELFTEST PASSED" : "PREFLIGHT SELFTEST " + bad + " FAILED");
        return bad == 0 ? 0 : 1;
    }
}

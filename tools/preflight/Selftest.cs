using System;
using System.Linq;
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
        // --static (2026-12-10): log lines waited for, and a fixture's build and check steps
        var st = PreflightStatic.Statements("Log(\"Mercenary \" + name + \" from \" + who + \": \" + why); x = \"other\"; // \"commented out\"\n");
        Check(st.Count == 2 && st[0].Length == 3 && st[0][1] == " from " && !st.Any(a => a.Contains("commented out")), "a statement's literals, in order; comments are left out");
        Check(PreflightStatic.Printable("Mercenary Botmerc from", st) && PreflightStatic.Printable("Mercenary Botmerc from Pe1", st)
            && !PreflightStatic.Printable("Mercenary Botmerc to", st) && !PreflightStatic.Printable("this text is never printed", st), "a text laid over the literals with the values free (mercenary-ask, dlc2-hire-4)");
        var st2 = PreflightStatic.Statements("Log($\"Co-op: {key} corrected in place from the host's: {list}\");");
        Check(PreflightStatic.Printable("story.encounters corrected in place", st2) && !PreflightStatic.Printable("story.encounters fixed in place", st2), "an interpolated string's holes are free parts");
        var fx = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, string[]>> {
            new System.Collections.Generic.KeyValuePair<string, string[]>("build-x", new[] { "H fixture-check chapter 3 area A kingdom yes", "retry 9 H fixture-save x" }),
            new System.Collections.Generic.KeyValuePair<string, string[]>("check-x", new[] { "# fixture: x chapter 3", "H fixture-check chapter 3 area A", "C fixture-check chapter 3 area A" }),
            new System.Collections.Generic.KeyValuePair<string, string[]>("use-x", new[] { "# fixture: x chapter 3" }) };
        Check(PreflightStatic.FixtureFindings(fx).Count == 0, "a check that asks part of what the build checked, and a matching header: no finding");
        fx[1] = new System.Collections.Generic.KeyValuePair<string, string[]>("check-x", new[] { "H fixture-check chapter 3 area B dlc Varnhold", "C fixture-check chapter 3 area A" });
        fx[2] = new System.Collections.Generic.KeyValuePair<string, string[]>("use-x", new[] { "# fixture: x chapter 4" });
        var ff = PreflightStatic.FixtureFindings(fx);
        Check(ff.Count == 4 && ff.Any(f => f.StartsWith("check-x:1:") && f.Contains("area B; the build checked A")) && ff.Any(f => f.Contains("dlc Varnhold, which the build never checked"))
            && ff.Any(f => f.StartsWith("check-x:2:") && f.Contains("differs from the one at line 1")) && ff.Any(f => f.StartsWith("use-x:1:") && f.Contains("chapter 4; its build checks chapter 3")),
            "a different value, a term the build never checked, copies asked different things, a header's wrong chapter (" + string.Join(" | ", ff.ToArray()) + ")");
        Console.WriteLine(bad == 0 ? "PREFLIGHT SELFTEST PASSED" : "PREFLIGHT SELFTEST " + bad + " FAILED");
        return bad == 0 ? 0 : 1;
    }
}

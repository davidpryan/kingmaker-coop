using System;
using System.IO;
using KingmakerCoop;

/// <summary>Every GameHelper.KillUnit in src/Game wakes the unit or says why it is awake (src/Killwake.cs; PC job
/// 2026-12-16-rerun-round10b hour-of-rage-late: kill-pool's unwoken kill). No game.</summary>
static class KillwakeTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[killwake] " + what); if (!ok) failed++; }

    static string RepoRoot()
    {
        string dir = Directory.GetCurrentDirectory();
        for (int i = 0; i < 4 && dir != null; i++) { if (File.Exists(Path.Combine(dir, "src/Killwake.cs")) && Directory.Exists(Path.Combine(dir, "src/Game"))) return dir; dir = Path.GetDirectoryName(dir); }
        return null;
    }

    public static int Run() {
        try {
            // the kill-pool loop as it was (PC job 2026-12-16-rerun-round10b): found
            string[] old = {
                "if (!u.IsInGame) u.IsInGame = true;",
                "GameHelper.KillUnit(u, main, false);",
                "}",
                "total += living.Count;",
            };
            var f = Killwake.Findings("GameBridge.BotTiming.cs", old);
            Check(f.Count == 1 && f[0].StartsWith("GameBridge.BotTiming.cs:2: "), "kill-pool's old unwoken kill is found: " + string.Join(" | ", f.ToArray()));

            string[] fixedLoop = { "GameHelper.KillUnit(u, main, false);", "BotWakeForDeath(u);" };
            Check(Killwake.Findings("x.cs", fixedLoop).Count == 0, "a kill followed by BotWakeForDeath passes");
            string[] timer = { "Kingmaker.Designers.GameHelper.KillUnit(u, member, false);", "if (u.IsSleeping) u.AwakeTimer = 2f;" };
            Check(Killwake.Findings("x.cs", timer).Count == 0, "a kill followed by an AwakeTimer passes");
            string[] marked = { "GameHelper.KillUnit(unit, null, false);   // awake: a party member is never in the fog of war" };
            Check(Killwake.Findings("x.cs", marked).Count == 0, "a marked kill passes");
            string[] far = { "GameHelper.KillUnit(u, m, false);", "a();", "b();", "c();", "BotWakeForDeath(u);" };
            Check(Killwake.Findings("x.cs", far).Count == 1, "a wake more than " + Killwake.Window + " lines later does not count");
            string[] comment = { "// RunAction: GameHelper.KillUnit(target.GetValue(), killer," };
            Check(Killwake.Findings("x.cs", comment).Count == 0, "a call named in a comment is not a call");

            string root = RepoRoot();
            Check(root != null, "repository root found");
            if (root != null)
            {
                var all = new System.Collections.Generic.List<string>();
                int calls = 0;
                foreach (string path in Directory.GetFiles(Path.Combine(root, "src/Game"), "*.cs"))
                {
                    string[] lines = File.ReadAllLines(path);
                    foreach (string l in lines) if (l.Contains(Killwake.Call)) calls++;
                    all.AddRange(Killwake.Findings(Path.GetFileName(path), lines));
                }
                Check(calls >= 8, "src/Game has its KillUnit calls (" + calls + ")");
                Check(all.Count == 0, "every KillUnit in src/Game wakes the unit or says '" + Killwake.Marker + " <why>' on its line"
                    + (all.Count > 0 ? ": " + string.Join(" | ", all.ToArray()) : ""));
            }
        } catch (Exception ex) { Check(false, "threw " + ex); }
        Console.WriteLine(failed == 0 ? "killwake: all ok" : "killwake: " + failed + " FAILED");
        return failed;
    }
}

// Scene scan row 3 (switch "spawnpicks"): rolls inside a spawner's SpawnActions are keyed by the spawner (src/Spawnpick.cs). No sockets.
using System;
using KingmakerCoop;

static class SpawnpickTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[spawnpick] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        string plain = Scriptroll.KeyIn("$RandomAction$1f2e", Scriptroll.Pick, "LostlarnKeep_Level2");
        string a = Spawnpick.Subject(plain, "spawner-a"), b = Spawnpick.Subject(plain, "spawner-b");
        Check(Spawnpick.PathMatches("Spawners/ThirdPart/FakeMaegarGroup_ActualCR13_/Varn_SatyrMiniboss", "FakeMaegar") && Spawnpick.PathMatches("A/Varn_SatyrMiniboss", "satyr")
            && !Spawnpick.PathMatches("Spawners/FirstPart/Varn_SatyrMiniboss", "FakeMaegar") && !Spawnpick.PathMatches(null, "x") && !Spawnpick.PathMatches("x", ""),
            "PC run 2026-12-16 lostlarn-illusion: spawnpick-run matches a parent group's name (FakeMaegarGroup_...), any case, not only the spawner's own");
        Check(a != null && b != null && a != b && a.StartsWith(plain), "two spawners with one list get two subjects, each starting with the plain one");
        Check(Spawnpick.SpawnerOf(a) == "spawner-a" && Spawnpick.SpawnerOf(plain) == null && Spawnpick.SpawnerOf(null) == null, "the spawner reads back");
        Check(Spawnpick.Subject(plain, null) == null && Spawnpick.Subject(null, "x") == null, "no spawner or no element: no subject (the plain count is used)");
        Check(Spawnpick.Subject(plain, new string('x', Decisions.MaxSubject)) == null, "too long: null (the plain count is used)");
        Check(Spawnpick.Subject(plain, "a|b").IndexOf('|', plain.Length) < 0, "a bar in the id cannot split the subject");

        // The order of a wave no longer matters: each spawner's first run is its own subject's run 1.
        var host = new System.Collections.Generic.Dictionary<string, int>();
        var joined = new System.Collections.Generic.Dictionary<string, int>();
        string[] hostOrder = { "s1", "s2", "s3" }, joinedOrder = { "s3", "s1", "s2" };
        foreach (string s in hostOrder) { string k = Spawnpick.Subject(plain, s); host[k] = (host.ContainsKey(k) ? host[k] : 0) + 1; }
        foreach (string s in joinedOrder) { string k = Spawnpick.Subject(plain, s); joined[k] = (joined.ContainsKey(k) ? joined[k] : 0) + 1; }
        bool same = host.Count == 3 && joined.Count == 3;
        foreach (var kv in host) same &= joined.ContainsKey(kv.Key) && joined[kv.Key] == kv.Value;
        Check(same, "a wave spawned in another order pairs every spawner's roll with the host's");

        FeatureInfo info = FeatureSwitches.Find(FeatureSwitches.SpawnPicks);
        Check(info != null && FeatureSwitches.On(FeatureSwitches.SpawnPicks) && info.MustMatchOnAll, "the switch spawnpicks exists, is on by default and must match on every copy");
        return failed;
    }
}

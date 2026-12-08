using System;
using System.IO;
using KingmakerCoop;

/// <summary>Two pairs of test copies on one PC: own save folders and ports, never each other's saves.</summary>
static class PairtagTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[pairtag] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Parsing(); Folders(); Newest(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "PAIRTAG PASSED" : "PAIRTAG: " + failed + " FAILED");
        return failed;
    }

    static void Parsing() {
        Check(Pairtag.ParseId(" 2\r\n") == "2" && Pairtag.ParseId("b-1_x") == "b-1_x", "ids parse");
        Check(Pairtag.ParseId("") == "" && Pairtag.ParseId(null) == "" && Pairtag.ParseId("../x") == "" && Pairtag.ParseId("a b") == "" && Pairtag.ParseId(new string('a', 17)) == "", "bad ids are none");
        Check(Pairtag.ParsePort("7778\n", 7777) == 7778 && Pairtag.ParsePort("x", 7777) == 7777 && Pairtag.ParsePort("80", 7777) == 7777 && Pairtag.ParsePort("70000", 7777) == 7777 && Pairtag.ParsePort(null, 7777) == 7777, "ports parse, bad ones fall back");
    }

    static void Folders() {
        string g1 = "/pc/kc-test-a", g2 = "/pc/kc-test-c";
        Check(Pairtag.ResolveSaveFolder(g1, "", "") == "", "no pair, no savefolder.txt: the usual folder");
        Check(Pairtag.ResolveSaveFolder(g1, "mysaves", "") == Path.Combine(g1, "mysaves"), "savefolder.txt relative to the copy");
        Check(Pairtag.ResolveSaveFolder(g1, "/abs/s", "1") == "/abs/s", "savefolder.txt absolute wins over the pair default");
        string a = Pairtag.ResolveSaveFolder(g1, "", "1"), c = Pairtag.ResolveSaveFolder(g2, "", "2");
        Check(a != "" && c != "" && a != c && a.StartsWith(g1) && c.StartsWith(g2), "pair copies get distinct folders inside their own copy");
        Check(!Pairtag.MaySeedFromUsual("2") && Pairtag.MaySeedFromUsual(""), "a pair copy is never seeded from the shared folder");
        string[] bad = Pairtag.Conflicts(new[] { "1", "1", "2", "2" }, new[] { "/a", "/b", "/c", "/c" }, new[] { 7777, 7777, 7778, 7778 });
        Check(bad.Length == 1 && bad[0].Contains("share the save folder"), "a shared folder is reported");
        bad = Pairtag.Conflicts(new[] { "1", "1", "2", "2" }, new[] { "/a", "/b", "/c", "/d" }, new[] { 7777, 7777, 7777, 7777 });
        Check(bad.Length == 4 && bad[0].Contains("same port"), "two pairs on one port are reported");
        bad = Pairtag.Conflicts(new[] { "1", "1", "2", "2" }, new[] { "/a", "/b", "/c", "/d" }, new[] { 7777, 7777, 7778, 7778 });
        Check(bad.Length == 0, "two well-set pairs: no conflicts");
        bad = Pairtag.Conflicts(new[] { "2" }, new[] { "" }, new[] { 7778 });
        Check(bad.Length == 1 && bad[0].Contains("shared usual"), "a pair copy on the shared folder is reported");
    }

    static void Newest() {
        string root = TestTemp.New("pairtag");
        string[] f = { Path.Combine(root, "KcSaves-1"), Path.Combine(root, "KcSaves-2"), Path.Combine(root, "empty") };
        try {
            foreach (string d in f) Directory.CreateDirectory(d);
            string s1 = Path.Combine(f[0], "Manual_3_Coop_sync.zks"), s2 = Path.Combine(f[1], "Manual_9_Coop_sync.zks");
            File.WriteAllText(s1, "1"); File.WriteAllText(s2, "2");
            File.SetLastWriteTimeUtc(s1, DateTime.UtcNow.AddMinutes(-5)); File.SetLastWriteTimeUtc(s2, DateTime.UtcNow);   // pair 2's save is the newer one
            FileInfo n1 = Pairtag.NewestSync(f[0]), n2 = Pairtag.NewestSync(f[1]);
            Check(n1 != null && n1.FullName == s1, "pair 1 picks its own save although pair 2's is newer");
            Check(n2 != null && n2.FullName == s2, "pair 2 picks its own save");
            Check(Pairtag.NewestSync(f[2]) == null, "a fresh pair has no save (so it bootstraps a new game)");
            Check(Pairtag.NewestSync(root) == null, "a parent folder holding only subfolders yields nothing");
            File.WriteAllText(Path.Combine(f[0], "Manual_4_other.zks"), "x");
            Check(Pairtag.NewestSync(f[0]).FullName == s1, "only Coop_sync saves count");
        } finally { }
    }
}

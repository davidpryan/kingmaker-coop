using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>Guard rail "topicdrift" (src/Topicdrift.cs, docs/sync-lessons.md): every game-message topic says how drift is caught.</summary>
static class TopicdriftTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[topicdrift] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); Scan(); Repo(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "TOPICDRIFT PASSED" : "TOPICDRIFT: " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        var bare = new TopicDecl("x.state", TopicKind.State);
        Check(Topicdrift.Problems(new[] { bare }).Count == 1, "a state topic with no check, resend, reason or gap is a problem");
        Check(Topicdrift.Problems(new[] { new TopicDecl("x.event", TopicKind.Event) }).Count == 1, "an event topic with nothing named is a problem");
        Check(Topicdrift.Problems(new[] { new TopicDecl("x.ask", TopicKind.Request), new TopicDecl("x.say", TopicKind.Notice), new TopicDecl("x.diag", TopicKind.Diag) }).Count == 0, "requests, notices and diagnostics need no answer");
        Check(Topicdrift.Problems(new[] { new TopicDecl("a", TopicKind.State).Checked("story.a"), new TopicDecl("b", TopicKind.State).Resent(10), new TopicDecl("c", TopicKind.Event).Because("only the look of a thing"), new TopicDecl("d", TopicKind.Event).Gap("the thing can stay different") }).Count == 0, "each of Checked, Resent, Because, Gap answers it");
        Check(Topicdrift.Problems(new[] { new TopicDecl("a", TopicKind.State).Because("x") }).Count == 1, "a one-word reason is not a reason");
        Check(new TopicDecl("statehash.*", TopicKind.Diag).Covers("statehash.part") && !new TopicDecl("weather", TopicKind.Diag).Covers("weather.x"), "a topic ending in * covers its prefix only");
        Check(Topicdrift.Duplicates().Count == 0, "no topic declared twice" + (Topicdrift.Duplicates().Count > 0 ? ": " + string.Join(", ", Topicdrift.Duplicates().ToArray()) : ""));
        var problems = Topicdrift.Problems();
        Check(problems.Count == 0, "every declared state and event topic says how drift is caught" + (problems.Count > 0 ? ": " + string.Join("; ", problems.ToArray()) : ""));
    }

    static void Scan()
    {
        string src = "Session.SendGame(\"a.b\", v); session.SendGameTo(p.Id, \"c.d\", v); SendRequest(\"e.f\", key, w, 5, v); if (topic != \"g.h\") return false; if (topic == \"i\") x(); public const string RolesTopic = \"camp.roles\"; Log(\"weather\");"
            + " SendBulkTo(fromPlayer, \"j.k\", v); SendBulk(\"l.m\", v); SendGameBulk(\"n.o\", v); ItemstateSend(\"arrival\");";
        var got = Topicdrift.TopicsIn(src).ToList();
        Check(got.SequenceEqual(new[] { "a.b", "c.d", "e.f", "g.h", "i", "camp.roles", "j.k", "l.m", "n.o" }), "the source scan finds the nine shapes and not a plain string or another method's Send: " + string.Join(",", got.ToArray()));
    }

    static string RepoRoot()
    {
        string dir = Directory.GetCurrentDirectory();
        for (int i = 0; i < 4 && dir != null; i++) { if (File.Exists(Path.Combine(dir, "src/Topicdrift.cs"))) return dir; dir = Path.GetDirectoryName(dir); }
        return null;
    }

    static void Repo()
    {
        string root = RepoRoot();
        if (root == null) { Check(false, "src/Topicdrift.cs was not found from " + Directory.GetCurrentDirectory() + " (run the tests from the repository)"); return; }
        var files = new[] { "src", "src/Net", "src/Game" }.Where(d => Directory.Exists(Path.Combine(root, d)))
            .SelectMany(d => Directory.GetFiles(Path.Combine(root, d), "*.cs")).Where(f => Path.GetFileName(f) != "Topicdrift.cs").OrderBy(f => f, StringComparer.Ordinal).ToList();
        var text = files.ToDictionary(f => f, File.ReadAllText);
        string all = string.Join("\n", text.Values.ToArray());

        var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var kv in text) foreach (string t in Topicdrift.TopicsIn(kv.Value)) if (!found.ContainsKey(t)) found[t] = Path.GetFileName(kv.Key);
        Check(found.Count >= 100, "the scan finds the topics of the source (" + found.Count + ")");
        var missing = found.Where(kv => Topicdrift.Find(kv.Key) == null).Select(kv => kv.Key + " (" + kv.Value + ")").ToList();
        Check(missing.Count == 0, "every topic in the source is declared in src/Topicdrift.cs or a TopicPart beside its feature" + (missing.Count > 0 ? "; add T(\"<topic>\", TopicKind.<kind>) with Checked/Resent/Because/Gap for: " + string.Join(", ", missing.ToArray()) : ""));

        var stale = Topicdrift.All().Where(d => !d.Topic.EndsWith("*") && all.IndexOf("\"" + d.Topic + "\"", StringComparison.Ordinal) < 0).Select(d => d.Topic).ToList();
        Check(stale.Count == 0, "every declared topic is still in the source" + (stale.Count > 0 ? "; remove: " + string.Join(", ", stale.ToArray()) : ""));

        var badKeys = Topicdrift.All().Where(d => d.CheckKey != null).Where(d => {
            // Fourth review pass: a whole key must appear as a string ("story.x"), not only its prefix ("story."
            // is everywhere); a key with a <part> must have its fixed start before the part.
            string k = d.CheckKey; int lt = k.IndexOf('<');
            string needle = lt > 0 ? "\"" + k.Substring(0, lt) : "\"" + k + "\"";
            return all.IndexOf(needle, StringComparison.Ordinal) < 0; }).Select(d => d.Topic + " -> " + d.CheckKey).ToList();
        Check(badKeys.Count == 0, "every Checked key is a state-check key the source builds" + (badKeys.Count > 0 ? ": " + string.Join(", ", badKeys.ToArray()) : ""));

        var gaps = Topicdrift.Gaps();
        Console.WriteLine("note [topicdrift] " + gaps.Count + " known gaps (follow-up work, docs/sync-lessons.md): " + string.Join(" | ", gaps.ToArray()));
    }
}

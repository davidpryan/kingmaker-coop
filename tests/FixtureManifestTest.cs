using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>The fixture manifest (src/FixtureManifest.cs): the table reads, and Verify's answers.</summary>
    static class FixtureManifestTest
    {
        static int _bad;
        static void Check(bool c, string what) { Console.WriteLine((c ? "ok   " : "FAIL ") + "[fixturemanifest] " + what); if (!c) _bad++; }

        public static int Run()
        {
            var problems = FixtureManifest.Problems();
            Check(problems.Count == 0, "every entry reads: tag, chapter, area, dlc, build, checks (" + string.Join(" | ", problems.ToArray()) + ")");
            Check(FixtureManifest.All.Length >= 45 && FixtureManifest.Find("ch1-olegs").Area == "OlegsTradingPost" && FixtureManifest.Find("nosuch") == null, "entries are found by tag");

            var olegs = FixtureManifest.Find("ch1-olegs");
            Check(string.Join(" ", FixtureManifest.CheckWords(olegs)) == "fixture-check area =OlegsTradingPost dlc none kingdom no flag OTP_State 2", "the check words: whole area name, campaign, more");
            Check(FixtureManifest.CheckWords(new FixtureManifest.Entry { Tag = "x", Area = "*", Dlc = "*", More = "" }) == null, "nothing to check: no words");

            // the throne room instead of Oleg's (q886)
            var asked = new List<string>();
            Func<string[], string> throne = w =>
            {
                asked.Add(string.Join(" ", w));
                if (w[0] == "fixture-chapter") return Fixture.ChapterAnswer(int.Parse(w[1]), 0);
                string err; var ex = Fixturecheck.Parse(w, out err);
                var f = new Fixturecheck.Facts { Chapter = 0, Area = "JamandisMansionThroneroom", Dlc = "None" };
                return Fixturecheck.Answer(ex, f);
            };
            string v = FixtureManifest.Verify("ch1-olegs", throne);
            Check(v.StartsWith(FixtureManifest.BadPrefix + "ch1-olegs") && v.Contains("should be chapter 1, area OlegsTradingPost") && v.Contains("has area JamandisMansionThroneroom")
                && v.Contains("build-ch1-olegs.txt") && asked.Count == 2, "q886: the prologue throne room is not ch1-olegs: the answer names what it should be, what it has and the build (" + v + ")");

            Func<string[], string> olegsOk = w =>
            {
                if (w[0] == "fixture-chapter") return Fixture.ChapterAnswer(int.Parse(w[1]), 11);
                string err; return Fixturecheck.Answer(Fixturecheck.Parse(w, out err), new Fixturecheck.Facts { Chapter = 11, Area = "OlegsTradingPost", Dlc = "None", Flags = { { "OTP_State", 2 } } });
            };
            Check(FixtureManifest.Verify("ch1-olegs", olegsOk).StartsWith("ok: fixture ch1-olegs"), "Oleg's at chapter 11: ok");
            Check(FixtureManifest.Verify("ch1-olegs", w => "fail: still loading").StartsWith("wait"), "still loading: wait (the bot's retry asks again)");
            Check(FixtureManifest.Verify("nosuch", olegsOk).StartsWith("skip"), "a tag with no entry: skip");

            // a part of a name is not the name: the hall fixture in the throne room
            Func<string[], string> hall = w =>
            {
                if (w[0] == "fixture-chapter") return Fixture.ChapterAnswer(int.Parse(w[1]), 0);
                string err; return Fixturecheck.Answer(Fixturecheck.Parse(w, out err), new Fixturecheck.Facts { Area = "JamandisMansionThroneroom", Dlc = "None" });
            };
            Check(FixtureManifest.Verify("prologue-hall", hall).StartsWith("fail"), "area is matched whole: JamandisMansion is not JamandisMansionThroneroom");

            // the campaign: varnhold-lot made in the main campaign (q886x005)
            Func<string[], string> main = w => { string err; return Fixturecheck.Answer(Fixturecheck.Parse(w, out err), new Fixturecheck.Facts { Area = "JamandisMansionThroneroom", Dlc = "None" }); };
            string vl = FixtureManifest.Verify("varnhold-lot", main);
            Check(vl.StartsWith("fail") && vl.Contains("dlc varnhold (has dlc None)"), "varnhold-lot in the main campaign is refused (" + vl + ")");

            // exact area in fixture-check
            string e2;
            var ex2 = Fixturecheck.Parse(new[] { "fixture-check", "area", "=OlegsTradingPost" }, out e2);
            Check(ex2 != null && ex2[0].Exact && ex2[0].Name == "OlegsTradingPost" && ex2[0].ToString() == "area =OlegsTradingPost", "fixture-check reads 'area =Name'");
            Check(Fixturecheck.Mismatches(ex2, new Fixturecheck.Facts { Area = "olegstradingpost" }) == null && Fixturecheck.Mismatches(ex2, new Fixturecheck.Facts { Area = "OlegsTradingPost_Inn" }) != null,
                "exact area: any case, no longer names");
            Check(Fixturecheck.Parse(new[] { "fixture-check", "area", "=" }, out e2) == null && Fixturecheck.Parse(new[] { "fixture-check", "companion", "=Amiri" }, out e2) == null, "'=' alone, and '=' for a companion, are refused");

            // the bot's guard for a later load of a fixture found wrong
            var bad = new Dictionary<string, string> { { "ch1-olegs", "fail: wrong fixture ch1-olegs: x" } };
            Check(TestBot.FixtureLoadBlocked(bad, "ch1-olegs").StartsWith("fail: not loaded") && TestBot.FixtureLoadBlocked(bad, "ch2-kingdom") == null && TestBot.FixtureLoadBlocked(bad, null) == null, "a fixture found wrong is not loaded again in the run");

            RepoLints();
            Console.WriteLine(_bad == 0 ? "FIXTUREMANIFEST PASSED" : "FIXTUREMANIFEST: " + _bad + " FAILED");
            return _bad;
        }

        static string Repo()
        {
            string dir = Directory.GetCurrentDirectory();
            for (int i = 0; i < 5 && dir != null; i++) { if (Directory.Exists(Path.Combine(dir, "tests/scenarios")) && File.Exists(Path.Combine(dir, "src/FixtureManifest.cs"))) return dir; dir = Path.GetDirectoryName(dir); }
            return null;
        }

        static string Step(string raw)
        {
            string l = raw.Trim();
            if (l.StartsWith("always ", StringComparison.Ordinal)) l = l.Substring(7).Trim();
            if (l.StartsWith("retry ", StringComparison.Ordinal)) l = string.Join(" ", l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Skip(2).ToArray());
            return l;
        }

        /// <summary>
        /// The manifest against the scenario files (game-free, so CI catches it): every fixture a "# fixture:" header asks for
        /// has an entry and the header's chapter is the entry's; every build script that saves a fixture is the entry's build,
        /// and the entry's build exists and saves it; the build's own "H fixture-check" lines do not contradict the entry
        /// (area part, dlc, chapter). q886: ch1-olegs had no check at all, so its wrong save was found only by 21 failures.
        /// </summary>
        static void RepoLints()
        {
            string repo = Repo();
            if (repo == null) { Check(false, "the repository's tests/scenarios is not found from " + Directory.GetCurrentDirectory()); return; }
            var faults = new List<string>();
            var savedBy = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string f in Directory.GetFiles(Path.Combine(repo, "tests/scenarios"), "*.txt").OrderBy(x => x, StringComparer.Ordinal))
            {
                string name = Path.GetFileNameWithoutExtension(f);
                string[] lines = File.ReadAllLines(f);
                for (int i = 0; i < lines.Length; i++)
                {
                    List<string> items = TestBot.HeaderList(lines[i].Trim(), "fixture");
                    if (items != null)
                        foreach (string item in items)
                        {
                            var p = Fixture.ParseHeader(item);
                            if (p == null) continue;
                            var e = FixtureManifest.Find(p.Item1);
                            if (e == null) faults.Add(name + ":" + (i + 1) + " asks for fixture " + p.Item1 + ", which has no entry in src/FixtureManifest.cs");
                            else if (p.Item2 > 0 && e.Chapter >= 0 && p.Item2 != e.Chapter) faults.Add(name + ":" + (i + 1) + " says " + p.Item1 + " is chapter " + p.Item2 + "; the manifest says " + e.Chapter);
                        }
                    if (lines[i].TrimStart().StartsWith("#")) continue;
                    string[] w = Step(lines[i]).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (w.Length == 3 && w[0] == "H" && w[1] == "fixture-save" && name.StartsWith("build-", StringComparison.Ordinal))
                    {
                        savedBy[w[2]] = name;
                        var e = FixtureManifest.Find(w[2]);
                        if (e == null) faults.Add(name + ":" + (i + 1) + " saves fixture " + w[2] + ", which has no entry in src/FixtureManifest.cs");
                        else if (e.Build != name) faults.Add(name + ":" + (i + 1) + " saves " + w[2] + "; the manifest names " + e.Build + " as its build");
                    }
                }
                // the build's own checks must agree with the manifest entry of what it saves
                string saves = lines.Select(Step).Where(l => l.StartsWith("H fixture-save ", StringComparison.Ordinal)).Select(l => l.Split(' ').Last()).FirstOrDefault();
                var me = saves != null ? FixtureManifest.Find(saves) : null;
                if (me == null) continue;
                // only the build's last fixture-check before its save (an earlier one may wait for a preset's own area)
                int save = Array.FindIndex(lines, l => !l.TrimStart().StartsWith("#") && Step(l).StartsWith("H fixture-save ", StringComparison.Ordinal));
                int last = -1;
                for (int i = 0; i < save; i++) if (!lines[i].TrimStart().StartsWith("#") && Step(lines[i]).StartsWith("H fixture-check ", StringComparison.Ordinal)) last = i;
                for (int i = last; i >= 0 && i == last; i++)
                {
                    string[] w = Step(lines[i]).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    string err; var ex = Fixturecheck.Parse(w.Skip(1).ToArray(), out err);
                    if (ex == null) { faults.Add(name + ":" + (i + 1) + " fixture-check does not read: " + err); continue; }
                    foreach (var x in ex)
                    {
                        if (x.What == Fixturecheck.What.Area && me.Area != "*" && (x.Exact ? !string.Equals(x.Name, me.Area, StringComparison.OrdinalIgnoreCase) : me.Area.IndexOf(x.Name, StringComparison.OrdinalIgnoreCase) < 0))
                            faults.Add(name + ":" + (i + 1) + " checks area " + x.Name + "; the manifest says " + saves + " is in " + me.Area);
                        if (x.What == Fixturecheck.What.Dlc && me.Dlc != "*" && !string.Equals(x.Name, me.Dlc, StringComparison.OrdinalIgnoreCase))
                            faults.Add(name + ":" + (i + 1) + " checks dlc " + x.Name + "; the manifest says " + me.Dlc);
                        if (x.What == Fixturecheck.What.Chapter && me.Chapter >= 0 && !Fixturecheck.ChapterHolds(me.Chapter * 10 + 1, x.Number))
                            faults.Add(name + ":" + (i + 1) + " checks chapter " + x.Number + "; the manifest says " + me.Chapter);
                    }
                }
            }
            foreach (var e in FixtureManifest.All)
            {
                if (e.Build == "-") continue;
                string by;
                if (!savedBy.TryGetValue(e.Tag, out by)) faults.Add("manifest " + e.Tag + ": tests/scenarios/" + e.Build + ".txt does not exist or does not 'H fixture-save " + e.Tag + "'");
            }
            Check(faults.Count == 0, "q886: the fixture manifest agrees with the scenario headers and the build scripts" + (faults.Count > 0 ? "; not: " + string.Join(" | ", faults.ToArray()) : ""));
        }
    }
}

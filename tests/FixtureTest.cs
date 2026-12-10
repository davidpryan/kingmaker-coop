using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    static class FixtureTest
    {
        static int _bad;
        static void Check(bool c, string what) { Console.WriteLine((c ? "ok   " : "FAIL ") + "[fixture] " + what); if (!c) _bad++; }

        public static int Run()
        {
            Check(Fixture.TagOk("ch2-kingdom") && Fixture.TagOk("A1") && !Fixture.TagOk("") && !Fixture.TagOk("a b") && !Fixture.TagOk("../x") && !Fixture.TagOk(new string('a', 33)), "tags: letters, digits, '-', up to 32");
            Check(Fixture.SaveName("ch2") == "Coop fixture ch2", "save name");

            var t0 = new DateTime(2026, 12, 1);
            var files = new List<KeyValuePair<string, DateTime>> {
                new KeyValuePair<string, DateTime>("Coop_fixture_ch2-late.zks", t0.AddDays(3)),
                new KeyValuePair<string, DateTime>("Coop_fixture_ch2.zks", t0),
                new KeyValuePair<string, DateTime>("Coop_fixture_ch2 (1).zks", t0.AddDays(1)),
                new KeyValuePair<string, DateTime>("Coop_backup_ch2.zks", t0.AddDays(5)) };
            Check(Fixture.Newest(files, "ch2") == "Coop_fixture_ch2 (1).zks", "newest save of the tag, not a longer tag's, not a backup (" + Fixture.Newest(files, "ch2") + ")");
            Check(Fixture.Newest(files, "ch2-late") == "Coop_fixture_ch2-late.zks", "the longer tag finds its own");
            Check(Fixture.Newest(files, "ch3") == null && Fixture.Newest(new List<KeyValuePair<string, DateTime>>(), "ch2") == null, "no save: null");

            // the game's own file names: "{type}_{number}_{name}" with every '-' and ' ' as '_' (SaveManager.PrepareSave)
            var game = new List<KeyValuePair<string, DateTime>> {
                new KeyValuePair<string, DateTime>("Manual_7_Coop_fixture_varnhold_lot.zks", t0),
                new KeyValuePair<string, DateTime>("Manual_9_Coop_fixture_varnhold_lot_road.zks", t0.AddDays(2)),
                new KeyValuePair<string, DateTime>("Manual_3_Coop_fixture_varnhold_lot.zks", t0.AddDays(1)) };
            Check(Fixture.Newest(game, "varnhold-lot") == "Manual_3_Coop_fixture_varnhold_lot.zks", "the game's file name ('-' written as '_') is found, newest first, not the longer tag's (" + Fixture.Newest(game, "varnhold-lot") + ")");
            Check(Fixture.Newest(game, "varnhold-lot-road") == "Manual_9_Coop_fixture_varnhold_lot_road.zks" && Fixture.Newest(game, "varnhold") == null, "the longer tag finds its own; a shorter tag finds none");
            Check(Fixture.ListAnswer(game) == "ok: 2 fixtures: varnhold-lot (2026-12-02), varnhold-lot-road (2026-12-03)", "list: tags read back from the game's file names (" + Fixture.ListAnswer(game) + ")");

            // telemetry: a load that finds nothing says what is there instead
            var near = new List<KeyValuePair<string, DateTime>>(game) { new KeyValuePair<string, DateTime>("Manual_4_Varnhold_Lot_by_hand.zks", t0) };
            string miss = Fixture.MissDetail(near, "varnhold-lot-x");
            Check(miss.StartsWith("4 save file(s)") && miss.Contains("fixture tags there: varnhold-lot, varnhold-lot-road") && !miss.Contains("near misses"), "miss detail: count and the tags found (" + miss + ")");
            string miss2 = Fixture.MissDetail(near, "Varnhold-Lot");
            Check(miss2.Contains("near misses") && miss2.Contains("Manual_4_Varnhold_Lot_by_hand.zks") && miss2.Contains("Manual_7_Coop_fixture_varnhold_lot.zks"), "miss detail: a name that differs only in case or '-' is named (" + miss2 + ")");
            Check(Fixture.MissDetail(new List<KeyValuePair<string, DateTime>>(), "ch2") == "0 save file(s) in the folder; fixture tags there: none", "miss detail: empty folder");

            string la = Fixture.ListAnswer(files);
            Check(la == "ok: 2 fixtures: ch2 (2026-12-02), ch2-late (2026-12-04)" && Fixture.ListAnswer(new List<KeyValuePair<string, DateTime>>()).StartsWith("ok: no fixtures"), "list: tags with their newest write, backups left out (" + la + ")");
            Check(Fixture.ListAnswer(new[] { new KeyValuePair<string, DateTime>("Coop_fixture_a.zks", t0) }).StartsWith("ok: 1 fixture:"), "list: one fixture, singular");

            Check(Fixture.ChapterAnswer(2, 21).StartsWith("ok") && Fixture.ChapterAnswer(2, 31).StartsWith("fail") && Fixture.ChapterAnswer(21, 21).StartsWith("ok") && Fixture.ChapterAnswer(2, 2).StartsWith("ok") && Fixture.ChapterAnswer(2, 1).StartsWith("fail") && Fixture.ChapterAnswer(2, 1).Contains("chapter 1"), "chapter answer");
            Check(Fixture.ChapterAnswer(1, 0).StartsWith("ok") && Fixture.ChapterAnswer(1, 0).Contains("Oleg") && Fixture.ChapterAnswer(1, 11).StartsWith("ok")
                && Fixture.ChapterAnswer(2, 0).StartsWith("fail") && Fixture.ChapterAnswer(1, 21).StartsWith("fail"),
                "q886: a chapter-1 fixture saved before the party walked into Oleg's (chapter 0) passes 'chapter 1'; 0 never passes for a later chapter");
            Check(Fixture.ChapterOf(71) == 7 && Fixture.ChapterOf(11) == 1 && Fixture.ChapterOf(0) == 0, "chapter of the game's value");

            Check(Fixture.ParseHeader("ch2 chapter 2").Item2 == 2 && Fixture.ParseHeader("ch2").Item2 == 0 && Fixture.ParseHeader("ch2 chapter x") == null && Fixture.ParseHeader("a/b") == null && Fixture.ParseHeader("ch2 level 2") == null, "header items");
            Check(string.Join("|", Fixture.Steps("ch2 chapter 2").ToArray()) == "H fixture-load ch2|wait 45|expect-instep 90|retry 60 H fixture-chapter 2" && Fixture.Steps("ch2").Count == 3 && Fixture.Steps("bad tag!").Count == 0, "steps");

            EndToEnd();
            Console.WriteLine(_bad == 0 ? "FIXTURE PASSED" : "FIXTURE: " + _bad + " FAILED");
            return _bad;
        }

        /// <summary>Two scenarios with a "# fixture:" header, one against a fake game that has the fixture and one that has not.</summary>
        static void EndToEnd()
        {
            string folder = TestTemp.New("fixture");
            string auto = Path.Combine(folder, "autotest"), scen = Path.Combine(folder, "scenarios");
            Directory.CreateDirectory(Path.Combine(auto, "scenarios")); Directory.CreateDirectory(scen);
            File.WriteAllText(Path.Combine(auto, "enable.txt"), ""); File.WriteAllText(Path.Combine(auto, "host.txt"), "311");
            File.WriteAllText(Path.Combine(scen, "fixa.txt"), "# fixture: ch2-kingdom chapter 2\nH where\n");
            File.WriteAllText(Path.Combine(scen, "fixb.txt"), "# fixture: nosuch-fixture chapter 3\nH pause\n");
            File.WriteAllText(Path.Combine(scen, "fixc.txt"), "# fixture: bad tag!\nH unpause\n");
            int savedPort = TestBot.Port; float savedSettle = TestBot.ScenarioSettleSeconds;
            TestBot.Port = 12971; TestBot.ScenarioSettleSeconds = 1;
            var g1 = new FakeGame("fix-1"); var g2 = new FakeGame("fix-2");
            g1.BotAnswer = w => w[0] == "fixture-load" ? (w[1] == "nosuch-fixture" ? "skip: no save named 'Coop fixture nosuch-fixture' in this copy's save folder" : "ok: loading the fixture") : w[0] == "fixture-chapter" ? Fixture.ChapterAnswer(int.Parse(w[1]), 21) : null;
            var s1 = new Session(g1); var s2 = new Session(g2);
            s1.AutoSendSaves = false; s2.AutoSendSaves = false;
            var b1 = new TestBot(folder, null, s1, g1, 311); var b2 = new TestBot(folder, null, s2, g2, 312);
            try
            {
                File.WriteAllText(Path.Combine(auto, "run.txt"), "scenarios: fixa, fixb, fixc\n");
                Func<string> res = () => Directory.GetFiles(auto, "result-*.txt").FirstOrDefault();
                for (double t = 0; t < 900 && res() == null; t += 0.25) { s1.Update(0.25f); s2.Update(0.25f); b1.Tick(0.25f); b2.Tick(0.25f); TW.Nap(8); }
                string[] r = res() != null ? File.ReadAllLines(res()) : new string[0];
                string all = string.Join(" | ", r);
                Check(g1.BotDid.Take(3).SequenceEqual(new[] { "fixture-load ch2-kingdom", "fixture-chapter 2", "where" }), "a scenario with a fixture header loads it, checks the chapter, then runs its own steps (" + string.Join(", ", g1.BotDid.ToArray()) + ")");
                Check(r.Any(l => l.StartsWith("SKIP") && l.Contains("nosuch-fixture")) && !g1.BotDid.Contains("pause"), "a fixture the copy does not have skips the scenario with the reason, its steps do not run (" + all + ")");
                Check(r.Any(l => l.StartsWith("FAIL") && l.Contains("bad tag!")), "a header item that does not read is a FAIL naming it");
            }
            finally { TestBot.Port = savedPort; TestBot.ScenarioSettleSeconds = savedSettle; s1.Stop(); s2.Stop(); }
        }
    }
}

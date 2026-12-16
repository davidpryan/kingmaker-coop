using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// The fixture manifest: for every chapter fixture ("Coop fixture &lt;tag&gt;", src/Fixture.cs) the point it must be,
    /// in one place. q886 (2026-12-09/10): every load of "ch1-olegs" (21 host loads) landed in the prologue throne room
    /// instead of Oleg's Trading Post, because its build saved the PC's early save as it was; earlier "varnhold-lot" held the
    /// main campaign. Nothing compared a fixture with what it was meant to be, so each wrong save failed every scenario on
    /// it in confusing ways (tutorials, party wipes, chapter 0). Now the manifest is checked:
    ///   - by the bot right after every "# fixture:" load (Fixture.Steps -> "H fixture-verify &lt;tag&gt;"): a wrong save
    ///     fails that one step with a message naming the fixture, what it holds and what it should hold; the rest of the
    ///     scenario is not run, and later scenarios on the same fixture fail at once without loading it (TestBot);
    ///   - by the bot before "H fixture-save &lt;tag&gt;" in a build script: it refuses to write a save that is not the point;
    ///   - in the cloud and in the PC runner's preflight, on the save files themselves (tools/fixtures/audit.py);
    ///   - statically (tools/preflight/run.sh --static, CI): every fixture a scenario asks for has an entry, its header
    ///     chapter agrees, its build script exists and the build's own fixture-check agrees.
    /// tools/fixtures/audit.py and tools/preflight/Static.cs read the table below as text: keep one entry per line in the
    /// form E("tag", "build file", chapter, "area", "dlc", "more checks", "what it is for"),
    /// Fields: chapter 0..9 (0 = prologue; 1 also takes 0, see Fixture.Chapter1Zero) or -1 not checked; area the exact
    /// blueprint name of the area (BlueprintArea.name) or "*" when the build leaves the party where the source save had it;
    /// dlc none|Varnhold|Endless (the campaign the save was started as) or "*"; more: further fixture-check pairs
    /// (src/Fixturecheck.cs; kingdom yes|no, flag, quest, objective, party ...); build: the build script's file name without
    /// ".txt", or "-" when there is none yet. Game-free.
    /// </summary>
    public static class FixtureManifest
    {
        public class Entry
        {
            public string Tag, Build, Area, Dlc, More, For;
            public int Chapter;
        }

        static Entry E(string tag, string build, int chapter, string area, string dlc, string more, string what)
        {
            return new Entry { Tag = tag, Build = build, Chapter = chapter, Area = area, Dlc = dlc, More = more ?? "", For = what };
        }

        // Audited against the saves in /mnt/project-files/fixtures (copied from the PC, built 2026-12-08) on 2026-12-10;
        // "*" areas are where the PC's early save stands (the prologue throne room, chapter 0).
        public static readonly Entry[] All =
        {
            E("prologue", "build-prologue", 0, "JamandisMansionThroneroom", "none", "kingdom no", "prologue-join: the early save as loaded"),
            E("prologue-end", "build-prologue-end", 0, "JamandisMansionThroneroom", "none", "kingdom no", "prologue-split-travel: Jamandi's throne room, where the prologue ends"),
            E("prologue-start", "build-prologue-start", 0, "JamandisMansionThroneroom", "none", "kingdom no party 1", "prologue-join: a new game at the prologue's start (the game's own preset JamandisMansionThroneroom_StartGame_Preset, as a real new game), the main character alone"),
            E("prologue-hall", "build-prologue-hall", 0, "JamandisMansion", "none", "kingdom no", "prologue-hallway-trap: the prologue's mansion hall"),
            E("party", "build-party", 1, "*", "none", "kingdom no party 4+", "the early companions in the party"),
            E("ch1-companions", "build-ch1-companions", 1, "*", "none", "kingdom no party 4+", "jaethal-quest-needs-party: the early companions in the party"),
            E("ch1-olegs", "build-ch1-olegs", 1, "OlegsTradingPost", "none", "kingdom no flag OTP_State 2", "camp-cutscene-interrupt: the party at Oleg's Trading Post"),
            E("ch1-oleg-defence", "build-ch1-oleg-defence", 1, "OlegsTradingPost", "none", "kingdom no", "ch1-oleg-defence: Oleg's with the defence quest given"),
            E("ch1-end", "build-ch1-end", 1, "OlegsTradingPost", "none", "kingdom no flag OTP_State 2 objective 13_ShareGoodNewsWithOleg started objective 12_DefeatStagLord completed objective 07_ReportToKesten completed objective 10_ReturnToOTP none", "ch1-end-chapter-switch: the Stag Lord beaten, back at Oleg's (OTP_State 2 is the post with Oleg in it)"),
            E("ch1-road", "build-ch1-road", 1, "*", "none", "kingdom no", "ch1-thylacine-fork: on the world map with a road open"),
            E("ch1-stag-fort", "build-ch1-stag-fort", 1, "StagLordFort", "none", "kingdom no", "ch1-fort-checks, ch1-stag-lord-wine: the Stag Lord's Fort entrance"),
            E("ch1-stag-lord", "build-ch1-stag-lord", 1, "StagLordFort", "none", "kingdom no", "ch1-stag-lord-joiners: in the fort at the confrontation point"),
            E("ch1-stag-lord-end", "build-ch1-stag-lord-end", 1, "StagLordFort", "none", "kingdom no", "ch1-stag-lord-choice: Defeat the Stag Lord given"),
            E("ch1-thornford", "build-ch1-thornford", 1, "ThornRiverCamp", "none", "kingdom no", "ch1-thornford-akiros: Thorn River Camp"),
            E("ch1-tuskgutter", "build-ch1-tuskgutter", 1, "JamandisMansionThroneroom", "none", "kingdom no", "gate-area-needs-companion: Amiri in the party, OUTSIDE Tuskgutter's Lair (the scenario walks in and back; a save inside the lair left its goto-area home with no trip)"),
            E("ch1-envoy", "build-ch1-envoy", 0, "JamandisMansionThroneroom", "none", "kingdom yes", "ch1-envoy-choice: the prologue reception with Lander's first line seen (Dialogue_Jamandi_Official can open) and a bare kingdom"),
            E("ch2-kingdom", "build-ch2-kingdom", 2, "*", "none", "kingdom yes", "the chapter 2 kingdom scenarios: a kingdom founded"),
            E("ch2-curse", "build-ch2-curse", 2, "*", "none", "kingdom yes", "choice-curse-branch"),
            E("ch2-goblin-shrines", "build-ch2-goblin-shrines", 2, "GoblinShrines", "none", "kingdom yes objective Q2_LamashtuShrines_quest/Objective_0002_TravelToShrines completed", "dynscene-companion: the Goblin Shrines"),
            E("dlc3-hub", "build-dlc3-hub", 2, "DungeonStartHub", "none", "kingdom yes quest Quest_DLC3_KillBosses started objective Obj_02_ExploreDungeon started", "Beneath the Stolen Lands in the main campaign: the hub"),
            E("ch3-synth", "build-ch3", 3, "*", "none", "kingdom yes", "chapter 3 story state"),
            E("ch3-raven", "build-ch3-raven", 3, "*", "none", "flag RavenKnowsName unset", "the raven not yet told a name"),
            E("ch3-renown", "build-ch3-renown", 3, "*", "none", "kingdom yes", "choice-faction"),
            E("ch3-capital", "build-ch3-capital", 3, "CapitalSquare", "none", "kingdom yes flag StoneCapital 1", "dlc-scene-capital: the stone capital's square"),
            E("ch3-soul-jars", "build-ch3-soul-jars", 3, "VordakaiTombLevel2", "none", "kingdom yes", "soul-jar-choice: Vordakai's tomb level 2"),
            E("ch3-tomb-exit", "build-ch3-tomb-exit", 3, "VordakaiTombLevel1", "none", "kingdom yes", "choice-exit-event: Vordakai's tomb level 1"),
            E("ch3-varnhold", "build-ch3-varnhold", 3, "VarnholdStockade", "none", "kingdom yes quest VarnholdVanished started objective 02_LookAtVarnhold started", "The Varnhold Vanishing: the emptied Varnhold"),
            E("ch4-synth", "build-ch4", 4, "*", "none", "kingdom yes", "chapter 4 story state"),
            E("ch4-rage", "build-ch4-rage", 4, "BrevoyBorderlandsOutdoor", "none", "kingdom yes", "deadline-ladder-ch4: the Brevoy borderlands"),
            E("ch4-rage-end", "build-ch4-rage-end", 4, "*", "none", "kingdom yes", "choice-alliance, alliance-projects"),
            E("ch4-armag-tomb", "build-ch4-armag-tomb", 4, "ArmagsTomb", "none", "kingdom yes quest TwiceBornWarlord started objective Obj01_FindTomb completed", "The Twice-Born Warlord: Armag's tomb entrance"),
            E("ch4-battlefield", "build-ch4-battlefield", 4, "BrevoyBorderlandsOutdoor", "none", "kingdom yes quest BlindedByRage started objective ReachTheBattlefield started", "Blood for Blood: the Brevoy borderlands battlefield"),
            E("ch4-heroes-fate", "build-ch4-heroes-fate", 4, "LostlarnKeep_Return", "none", "kingdom yes quest Quest_DLC2_Back_To_Lostlarn started objective Obj_02_Explore started", "Heroes' Fate: Lostlarn Keep in the main game"),
            E("ch5-rushlight", "build-ch5-rushlight", 5, "RushlightFestivalCamp", "none", "kingdom yes quest Quest_Rushlight started flag PitaxRegionBlock_Unlock 1", "the Rushlight Tournament camp"),
            E("ch5-pitax", "build-ch5-pitax", 5, "PitaxTown", "none", "kingdom yes quest WarStart_Quest started objective Objective_VisitPitax completed flag IrovettiPalaceUnlock 1", "War of the River Kings: Pitax town"),
            E("irovetti-synth", "build-irovetti", 5, "IrovettiPalace", "none", "kingdom yes", "ch5-irovetti-revive: Irovetti's palace"),
            E("late-synth", "build-late", 6, "*", "none", "kingdom yes", "chapter 6 story state"),
            E("ravaged-synth", "build-ravaged-capital", 6, "CapitalSquare", "none", "kingdom yes", "the ravaged capital"),
            E("ch6-cursed-king", "build-ch6-cursed-king", 6, "CapitalSquare", "none", "kingdom yes quest CursedKing started objective 01_LeaveCapital started", "The Cursed King: the capital square"),
            E("ch6-dreamscape", "build-ch6-dreamscape", 6, "Dreamscape", "none", "kingdom yes quest Dreamscape started objective 02_GoToDream completed", "The Path of the Dreams: the Dreamscape"),
            E("nyrissa-synth", "build-nyrissa", 7, "CapitalSquareFW", "none", "kingdom yes", "the First World capital square"),
            E("ch7-first-world", "build-ch7-first-world", 7, "CapitalSquareFW", "none", "kingdom yes quest AgainstAllOdds started objective 03_GoToFW started", "Against All Odds: the First World capital square"),
            E("ch7-house", "build-ch7-house", 7, "HouseAtTheEdgeOfTime", "*", "kingdom yes kingdom-day 1500+ quest SoundOfAThousandScreams started party 4+", "The Sound of a Thousand Screams: the House at the Edge of Time"),
            E("epilogue", "build-epilogue", 7, "CapitalSquare", "*", "kingdom yes quest SoundOfAThousandScreams started objective 05_ReturnToGolarion started objective 04_DealWithNyrissa completed", "the end: back on the capital square"),
            E("varnhold-lot", "build-varnhold-lot", -1, "VarnholdDLC2", "Varnhold", "kingdom no objective Obj_1_GoHome started", "the Varnhold's Lot campaign at its start"),
            E("varnhold-lot-road", "build-varnhold-lot-road", -1, "Gunderson_RoadDunsward", "Varnhold", "kingdom no companion MaegarVarn", "Varnhold's Lot: the road to Dunsward"),
            // The game's own preset LostlarnKeep_Level1_Enter_Preset says DlcCampaign None (areas dump 2026-12-08), so this save is not a Varnhold campaign save.
            E("varnhold-lostlarn", "build-varnhold-lostlarn", -1, "LostlarnKeep_Level1", "none", "kingdom no", "Varnhold's Lot: Lostlarn Keep level 1 (from the game's own preset)"),
            E("dlc3-endless", "build-dlc3-endless", -1, "DungeonStartHub_Roguelike", "Endless", "kingdom no", "Beneath the Stolen Lands, endless mode at its start"),
            E("dungeon-stage", "build-dungeon-stage", -1, "*", "Endless", "kingdom no", "endless mode: the first stage of the dungeon"),
            E("wildcards-taldor", "build-wildcards-taldor", -1, "TaldorTower", "*", "objective 02_GoToTaldorTower started companion Amiri", "the Wildcards companion quest: Taldor tower"),
        };

        static Dictionary<string, Entry> _byTag;

        /// <summary>The entry for a tag, or null.</summary>
        public static Entry Find(string tag)
        {
            if (tag == null) return null;
            if (_byTag == null)
            {
                var d = new Dictionary<string, Entry>(StringComparer.Ordinal);
                foreach (var e in All) if (!d.ContainsKey(e.Tag)) d[e.Tag] = e;
                _byTag = d;
            }
            Entry r; return _byTag.TryGetValue(tag, out r) ? r : null;
        }

        /// <summary>The "fixture-check ..." words for an entry's area, dlc and more (the chapter is checked by fixture-chapter,
        /// which takes chapter 0 as chapter 1). The area is matched exactly ("=Name"). Null when there is nothing to check.</summary>
        public static string[] CheckWords(Entry e)
        {
            var w = new List<string> { "fixture-check" };
            if (e.Area != "*") { w.Add("area"); w.Add("=" + e.Area); }
            if (e.Dlc != "*") { w.Add("dlc"); w.Add(e.Dlc); }
            w.AddRange(e.More.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            return w.Count > 1 ? w.ToArray() : null;
        }

        /// <summary>The one-line description of what the entry claims: "chapter 1, area OlegsTradingPost, dlc none, kingdom no".</summary>
        public static string Claim(Entry e)
        {
            var p = new List<string>();
            if (e.Chapter >= 0) p.Add("chapter " + e.Chapter);
            if (e.Area != "*") p.Add("area " + e.Area);
            if (e.Dlc != "*") p.Add("dlc " + e.Dlc);
            if (e.More.Length > 0) p.Add(e.More);
            return string.Join(", ", p.ToArray());
        }

        public const string BadPrefix = "fail: wrong fixture ";

        /// <summary>
        /// Checks the loaded game against the tag's entry with the bot's own actions (<paramref name="act"/> runs
        /// "fixture-chapter N" and "fixture-check ..." on this copy). "ok: ..." when every part holds; "wait: ..." while a part
        /// answers that the game is still loading; otherwise "fail: wrong fixture TAG: ..." naming what it should be, what
        /// did not hold and how to rebuild it. "skip: ..." for a tag with no entry.
        /// </summary>
        public static string Verify(string tag, Func<string[], string> act)
        {
            var e = Find(tag);
            if (e == null) return "skip: fixture '" + tag + "' has no entry in the fixture manifest (src/FixtureManifest.cs)";
            var bad = new List<string>();
            var good = new List<string>();
            if (e.Chapter >= 0)
            {
                string r = act(new[] { "fixture-chapter", e.Chapter.ToString(System.Globalization.CultureInfo.InvariantCulture) });
                if (Loading(r)) return "wait: " + r;
                if (r != null && r.StartsWith("ok", StringComparison.Ordinal)) good.Add(Strip(r)); else bad.Add(Strip(r));
            }
            string[] words = CheckWords(e);
            if (words != null)
            {
                string r = act(words);
                if (Loading(r)) return "wait: " + r;
                if (r != null && r.StartsWith("ok", StringComparison.Ordinal)) good.Add(Strip(r)); else bad.Add(Strip(r));
            }
            if (bad.Count == 0) return "ok: fixture " + tag + " is what the manifest says (" + string.Join("; ", good.ToArray()) + ")";
            return BadPrefix + tag + ": it should be " + Claim(e) + " (" + e.For + "), but " + string.Join("; ", bad.ToArray())
                + ". " + RebuildHint(e);
        }

        public static string RebuildHint(Entry e)
        {
            return e.Build == "-" ? "No build script makes it yet: make the save by hand and check it with tools/fixtures/audit.py."
                : "Rebuild it with tests/scenarios/" + e.Build + ".txt on a test copy, then check it with tools/fixtures/audit.py.";
        }

        static bool Loading(string r)
        {
            return r != null && (r.StartsWith("wait", StringComparison.Ordinal) || r.IndexOf("still loading", StringComparison.Ordinal) >= 0);
        }

        static string Strip(string r)
        {
            if (r == null) return "no answer";
            foreach (string p in new[] { "ok: ", "fail: " }) if (r.StartsWith(p, StringComparison.Ordinal)) return r.Substring(p.Length);
            return r;
        }

        /// <summary>Problems with the table itself (tests): bad or repeated tags, bad fields, checks that do not parse.</summary>
        public static List<string> Problems()
        {
            var found = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var e in All)
            {
                if (!Fixture.TagOk(e.Tag)) found.Add(e.Tag + ": not a fixture tag");
                if (!seen.Add(e.Tag)) found.Add(e.Tag + ": given twice");
                if (e.Chapter < -1 || e.Chapter > 9) found.Add(e.Tag + ": chapter " + e.Chapter + " (0..9, or -1 not checked)");
                if (e.Area != "*" && !Fixtureedit.NameOk(e.Area)) found.Add(e.Tag + ": area '" + e.Area + "'");
                if (e.Dlc != "*" && Array.IndexOf(Fixturecheck.DlcNames, e.Dlc.ToLowerInvariant()) < 0) found.Add(e.Tag + ": dlc '" + e.Dlc + "'");
                if (e.Build != "-" && !e.Build.StartsWith("build-", StringComparison.Ordinal)) found.Add(e.Tag + ": build '" + e.Build + "'");
                if (string.IsNullOrEmpty(e.For)) found.Add(e.Tag + ": says nothing about what it is for");
                string[] w = CheckWords(e);
                if (w == null && e.Chapter < 0) found.Add(e.Tag + ": checks nothing");
                string err;
                if (w != null && Fixturecheck.Parse(w, out err) == null) found.Add(e.Tag + ": its checks do not read: " + err);
                if (e.More.Split(' ').Contains("area") || e.More.Split(' ').Contains("chapter") || e.More.Split(' ').Contains("dlc")) found.Add(e.Tag + ": area, chapter and dlc go in their own fields");
            }
            return found;
        }
    }
}

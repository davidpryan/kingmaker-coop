using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// "Chapter fixtures" for the test bot: a fixture is a save of the test copy's own save folder named
    /// "Coop fixture &lt;tag&gt;" (tag = letters, digits and '-' only). The owner makes one by playing or with
    /// <c>H fixture-save &lt;tag&gt;</c> on a test copy; it never goes into the repository (saves stay in local/ and
    /// the test copy). A scenario asks for one with "# fixture: &lt;tag&gt; [chapter N]": the bot loads it before the
    /// scenario's first step, waits for the load, and checks the chapter. A copy without the fixture SKIPs the whole
    /// scenario with a reason. Game-free rules only; the game side is src/Game/GameBridge.BotFixture.cs.
    /// </summary>
    public static class Fixture
    {
        public const string Prefix = "Coop fixture ";
        public const int MaxTag = 32;

        /// <summary>A tag is 1..32 letters, digits or '-'. Spaces and path characters would reach a file name.</summary>
        public static bool TagOk(string tag)
        {
            if (string.IsNullOrEmpty(tag) || tag.Length > MaxTag) return false;
            foreach (char c in tag) if (!(c >= 'a' && c <= 'z') && !(c >= 'A' && c <= 'Z') && !(c >= '0' && c <= '9') && c != '-') return false;
            return true;
        }

        /// <summary>The save's name in the game's load list.</summary>
        public static string SaveName(string tag) { return Prefix + tag; }

        /// <summary>
        /// The tag a save file holds, in the file's own spelling with '-' as '_', or null when it is not a fixture. The game
        /// names a new save's file "{type}_{number}_{name}.zks" with every character but letters and digits of the name
        /// turned into '_' (SaveManager.PrepareSave, Regex "[^a-zA-Z0-9]" -> "_", read in its code 2026-12-08), so
        /// "Coop fixture varnhold-lot" is written as "Manual_7_Coop_fixture_varnhold_lot.zks". A tag has no '_' of its
        /// own, so turning '_' back into '-' gives the tag exactly. Files copied by hand with the '-' kept are read too.
        /// </summary>
        public static string FileTag(string fileName)
        {
            if (fileName == null) return null;
            string part = Prefix.Replace(' ', '_');
            int at = fileName.IndexOf(part, StringComparison.Ordinal);
            if (at < 0) return null;
            int i = at + part.Length, j = i;
            while (j < fileName.Length && (char.IsLetterOrDigit(fileName[j]) || fileName[j] == '-' || fileName[j] == '_')) j++;
            string tag = fileName.Substring(i, j - i).Replace('_', '-');
            return TagOk(tag) ? tag : null;
        }

        /// <summary>The newest of <paramref name="files"/> (name, written-at) that holds this fixture's save (see FileTag), or null.
        /// "Coop fixture ch2" never matches "Coop fixture ch2-late": the whole tag must be the same.</summary>
        public static string Newest(IEnumerable<KeyValuePair<string, DateTime>> files, string tag)
        {
            string best = null; DateTime at = DateTime.MinValue;
            foreach (var f in files)
            {
                if (FileTag(f.Key) != tag) continue;
                if (best == null || f.Value > at) { best = f.Key; at = f.Value; }
            }
            return best;
        }

        /// <summary>
        /// Telemetry (PC runs 2026-12-08: fixture loads that found nothing by a name mismatch said only "no save named"):
        /// what the folder holds instead. The number of save files, the fixture tags found (up to 20, sorted), and the
        /// files whose name holds the tag when case, '-', '_' and spaces are ignored but that are not this fixture (up to 5).
        /// </summary>
        public static string MissDetail(IEnumerable<KeyValuePair<string, DateTime>> files, string tag)
        {
            int all = 0;
            var tags = new SortedSet<string>(StringComparer.Ordinal);
            var loose = new List<string>();
            string flat = Flat(tag);
            foreach (var f in files)
            {
                all++;
                string t = FileTag(f.Key);
                if (t != null) tags.Add(t);
                if (t != tag && flat.Length > 0 && Flat(f.Key).Contains(flat) && loose.Count < 5) loose.Add(f.Key);
            }
            var shown = tags.Take(20).ToList();
            return all + " save file(s) in the folder; fixture tags there: " + (shown.Count == 0 ? "none" : string.Join(", ", shown.ToArray()) + (tags.Count > shown.Count ? ", ... (" + tags.Count + ")" : ""))
                + (loose.Count > 0 ? "; near misses (case, '-', '_' ignored): " + string.Join(", ", loose.ToArray()) : "");
        }

        static string Flat(string s)
        {
            if (s == null) return "";
            var b = new System.Text.StringBuilder(s.Length);
            foreach (char c in s) if (char.IsLetterOrDigit(c)) b.Append(char.ToLowerInvariant(c));
            return b.ToString();
        }

        /// <summary>
        /// The chapter of the game's Player.Chapter value. The game keeps chapter x 10 + part: the story's SwitchChapter
        /// actions write 11, 21, ... 71 and its CurrentChapter conditions and banter MinChapter/MaxChapter compare against
        /// the same numbers (game data dump, 2026-12-08). A value under 10 (the prologue, or an old save) is taken as is.
        /// </summary>
        public static int ChapterOf(int gameValue) { return gameValue >= 10 ? gameValue / 10 : gameValue; }

        /// <summary>
        /// q886 (2026-12-09, ch1-fort-checks, ch1-stag-lord-*, ch1-thylacine-fork: "chapter 0, the fixture should be at chapter
        /// 1"): the game writes chapter 11 only from the area script of Oleg's Trading Post (an ActivateTrigger, m_Once, not
        /// on area load; areas dump 2026-12-08), when the party walks in. A chapter-1 save made before that (the road from
        /// Restov) or built by the bot without walking through Oleg's (goto-area to Stag Lord's Fort) keeps 0, and so did
        /// every such fixture on the PC. The prologue is chapter 0 too; a later chapter is never 0 (the game only raises it).
        /// </summary>
        public const string Chapter1Zero = "the game writes 11 only when the party walks into Oleg's Trading Post";

        /// <summary>The wanted chapter (1 to 9) against the game's Player.Chapter (chapter x 10 + part): "ok", or "fail" naming both.
        /// A wanted 1 also takes 0 (see <see cref="Chapter1Zero"/>).</summary>
        public static string ChapterAnswer(int wanted, int actual)
        {
            // the game's chapter is a code (11, 21, 31 ... 71, see Fixtureedit): a wanted 1..9 means any part of that chapter
            bool same = wanted == actual || (wanted >= 1 && wanted <= 9 && actual / 10 == wanted);
            if (!same && wanted == 1 && actual == 0) return "ok: chapter 0, taken as chapter 1: " + Chapter1Zero;
            return same ? "ok: chapter " + actual : "fail: chapter " + actual + ", the fixture should be at chapter " + wanted;
        }

        /// <summary>One "# fixture:" header item "tag" or "tag chapter N" as (tag, chapter or 0); null when it does not read.</summary>
        public static Tuple<string, int> ParseHeader(string item)
        {
            if (item == null) return null;
            string[] w = item.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length == 0 || !TagOk(w[0])) return null;
            if (w.Length == 1) return Tuple.Create(w[0], 0);
            int n;
            if (w.Length == 3 && w[1] == "chapter" && int.TryParse(w[2], out n) && n >= 0 && n <= 9) return Tuple.Create(w[0], n);
            return null;
        }

        /// <summary>The bot lines that stand for a "# fixture:" header item: load, wait for the load, check it against the fixture
        /// manifest (or, for a tag not in it, the header's chapter). Empty when it does not read.</summary>
        public static List<string> Steps(string item)
        {
            var p = ParseHeader(item);
            var list = new List<string>();
            if (p == null) return list;
            list.Add("H fixture-load " + p.Item1);
            list.Add("wait 45");
            list.Add("expect-instep 90");
            // q886 (2026-12-10): a fixture in the manifest is checked whole (chapter, area, campaign, key flags) right after
            // the load; a wrong one stops its scenario at once (TestBot, "fixture-verify"). Others: the header's chapter only.
            if (FixtureManifest.Find(p.Item1) != null) list.Add("retry 30 H fixture-verify " + p.Item1);
            else if (p.Item2 > 0) list.Add("retry 60 H fixture-chapter " + p.Item2);
            return list;
        }

        /// <summary>The fixtures among <paramref name="files"/> (name, written-at): tag and newest write, tags in order. Files that are not fixtures are ignored.</summary>
        public static List<KeyValuePair<string, DateTime>> List(IEnumerable<KeyValuePair<string, DateTime>> files)
        {
            var best = new Dictionary<string, DateTime>();
            foreach (var f in files)
            {
                string tag = FileTag(f.Key);
                if (tag == null) continue;
                DateTime old;
                if (!best.TryGetValue(tag, out old) || f.Value > old) best[tag] = f.Value;
            }
            return best.OrderBy(k => k.Key, StringComparer.Ordinal).ToList();
        }

        /// <summary>The answer of "fixture-list": "ok: N fixtures: tag (date), ..." or "ok: no fixtures ...".</summary>
        public static string ListAnswer(IEnumerable<KeyValuePair<string, DateTime>> files)
        {
            var l = List(files);
            if (l.Count == 0) return "ok: no fixtures in this copy's save folder (scenarios with a '# fixture:' header will skip)";
            return "ok: " + l.Count + " fixture" + (l.Count == 1 ? "" : "s") + ": " + string.Join(", ", l.Select(k => k.Key + " (" + k.Value.ToString("yyyy-MM-dd") + ")").ToArray());
        }
    }
}

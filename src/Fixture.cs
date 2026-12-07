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

        /// <summary>The newest of <paramref name="files"/> (name, written-at) whose name holds the fixture's save name (the game turns spaces into '_'), or null.</summary>
        public static string Newest(IEnumerable<KeyValuePair<string, DateTime>> files, string tag)
        {
            string part = SaveName(tag).Replace(' ', '_');
            string best = null; DateTime at = DateTime.MinValue;
            foreach (var f in files)
            {
                if (f.Key == null || f.Key.IndexOf(part, StringComparison.Ordinal) < 0) continue;
                // "Coop fixture ch2" must not match "Coop fixture ch2-late": the tag ends at the file's extension or a save-number suffix
                int i = f.Key.IndexOf(part, StringComparison.Ordinal) + part.Length;
                if (i < f.Key.Length && (char.IsLetterOrDigit(f.Key[i]) || f.Key[i] == '-')) continue;
                if (best == null || f.Value > at) { best = f.Key; at = f.Value; }
            }
            return best;
        }

        /// <summary>The wanted chapter against the game's: "ok", "fail" naming both, or "wait" is left to the scenario's retry.</summary>
        public static string ChapterAnswer(int wanted, int actual)
        {
            return wanted == actual ? "ok: chapter " + actual : "fail: chapter " + actual + ", the fixture should be at chapter " + wanted;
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

        /// <summary>The bot lines that stand for a "# fixture:" header item: load, wait for the load, check the chapter. Empty when it does not read.</summary>
        public static List<string> Steps(string item)
        {
            var p = ParseHeader(item);
            var list = new List<string>();
            if (p == null) return list;
            list.Add("H fixture-load " + p.Item1);
            list.Add("wait 45");
            list.Add("expect-instep 90");
            if (p.Item2 > 0) list.Add("retry 60 H fixture-chapter " + p.Item2);
            return list;
        }
    }
}

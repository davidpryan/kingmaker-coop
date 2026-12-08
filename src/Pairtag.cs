using System;
using System.IO;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Two or more pairs of test copies on one PC (host + joiner each). What must differ per pair: the save folder (the
    /// game's usual folder is shared by every copy, and the host loads the newest "Coop_sync" save in it) and the TCP
    /// port. Everything else (logs, autotest/run.txt, result files, done files) already lives inside each copy's own
    /// Mods/KingmakerCoop folder. A copy is given its pair by <c>Mods/KingmakerCoop/pair.txt</c> (an id such as "a" or
    /// "2"); the port by <c>autotest/port.txt</c> (both copies of a pair carry the same number).
    /// Game-free; the game side (src/Main.cs) only calls these.
    /// </summary>
    public static class Pairtag
    {
        public const string PairFile = "pair.txt", PortFile = "port.txt";

        /// <summary>The pair id from pair.txt's text: letters, digits, '-' and '_' only, at most 16; "" when none or unusable.</summary>
        public static string ParseId(string text)
        {
            if (text == null) return "";
            string id = text.Trim();
            if (id.Length == 0 || id.Length > 16) return "";
            foreach (char c in id) if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '-' || c == '_')) return "";
            return id;
        }

        /// <summary>The port from port.txt's text (1024..65535), or <paramref name="fallback"/>.</summary>
        public static int ParsePort(string text, int fallback)
        {
            int p;
            if (text != null && int.TryParse(text.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out p) && p >= 1024 && p <= 65535) return p;
            return fallback;
        }

        /// <summary>The save folder name a pair copy gets when savefolder.txt does not name one: inside the copy's game folder, tagged.</summary>
        public static string DefaultSaveFolderName(string pairId) { return "KcSaves-" + pairId; }

        /// <summary>
        /// The folder this copy keeps saves in, or "" for the game's usual (shared) folder. savefolder.txt (its text, "" when
        /// absent) wins; else a pair copy gets DefaultSaveFolderName inside <paramref name="gameFolder"/>. Relative names
        /// are made relative to gameFolder, which is the copy's own folder, so two copies never meet.
        /// </summary>
        public static string ResolveSaveFolder(string gameFolder, string saveFolderText, string pairId)
        {
            string wanted = (saveFolderText ?? "").Trim();
            if (wanted.Length == 0 && !string.IsNullOrEmpty(pairId)) wanted = DefaultSaveFolderName(pairId);
            if (wanted.Length == 0) return "";
            return Path.IsPathRooted(wanted) ? wanted : Path.Combine(gameFolder, wanted);
        }

        /// <summary>A pair copy must not seed its empty folder from the shared usual folder: that holds other pairs' saves.</summary>
        public static bool MaySeedFromUsual(string pairId) { return string.IsNullOrEmpty(pairId); }

        /// <summary>The newest "Coop_sync" save in exactly this folder (never a parent or sibling), or null.</summary>
        public static FileInfo NewestSync(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return null;
            return new DirectoryInfo(folder).GetFiles("*Coop_sync*.zks", SearchOption.TopDirectoryOnly).OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
        }

        /// <summary>
        /// Problems with a set of copies (each: pair id, resolved save folder, port): two copies of different pairs that
        /// share a folder or a port, two pairs on one port. Empty when fine. Used by the tests and by the setup doc's check.
        /// </summary>
        public static string[] Conflicts(string[] pairIds, string[] folders, int[] ports)
        {
            var found = new System.Collections.Generic.List<string>();
            for (int i = 0; i < pairIds.Length; i++)
                for (int j = i + 1; j < pairIds.Length; j++)
                {
                    bool samePair = pairIds[i] == pairIds[j];
                    string fi = Norm(folders[i]), fj = Norm(folders[j]);
                    if (fi != "" && fi == fj) found.Add("copies " + i + " and " + j + " share the save folder " + fi);
                    if (!samePair && ports[i] == ports[j]) found.Add("pairs " + pairIds[i] + " and " + pairIds[j] + " use the same port " + ports[i]);
                    if (samePair && ports[i] != ports[j]) found.Add("pair " + pairIds[i] + " has two ports: " + ports[i] + " and " + ports[j]);
                }
            for (int i = 0; i < pairIds.Length; i++)
                if (pairIds[i] != "" && Norm(folders[i]) == "") found.Add("copy " + i + " of pair " + pairIds[i] + " uses the shared usual save folder");
            return found.ToArray();
        }

        static string Norm(string f) { return string.IsNullOrEmpty(f) ? "" : f.Replace('\\', '/').TrimEnd('/').ToLowerInvariant(); }
    }
}

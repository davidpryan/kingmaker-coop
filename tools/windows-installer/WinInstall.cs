// The Windows installer's rules that can be tested without Windows (issue #469).
// install.ps1 loads this very file with Add-Type at install time, and the suite (tests/WininstallTest.cs) compiles it
// too, so what the tests check is what the installer runs. Keep it C# 5 and System only: Windows PowerShell 5.1
// compiles it with the .NET Framework's own compiler. No LINQ, no string interpolation, no "?.", no "=>" members.
// Paths are Windows paths built with '\', whatever system runs the tests.
using System;
using System.Collections.Generic;
using System.Text;

namespace KingmakerCoopInstall
{
    public static class WinInstall
    {
        /// <summary>Steam's id for Pathfinder: Kingmaker.</summary>
        public const string SteamAppId = "640820";
        /// <summary>The game's folder name in a Steam library (steamapps\common\...) and GOG's default.</summary>
        public const string GameFolderName = "Pathfinder Kingmaker";
        public const string GameExe = "Kingmaker.exe";
        public const string DataFolder = "Kingmaker_Data";
        /// <summary>Where Unity Mod Manager goes, relative to the game folder (its installer uses the same place).</summary>
        public const string ManagerFolder = DataFolder + "\\Managed\\UnityModManager";

        /// <summary>Joins Windows path parts with one '\' between them.</summary>
        public static string Join(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return b ?? "";
            if (string.IsNullOrEmpty(b)) return a;
            return a.TrimEnd('\\', '/') + "\\" + b.TrimStart('\\', '/');
        }

        /// <summary>A folder as Windows compares it: '/' as '\', no trailing '\', any case.</summary>
        public static string Key(string path)
        {
            string p = (path ?? "").Trim().Replace('/', '\\');
            while (p.Length > 3 && p.EndsWith("\\")) p = p.Substring(0, p.Length - 1);
            return p.ToLowerInvariant();
        }

        /// <summary>
        /// The library folders named in Steam's libraryfolders.vdf, in file order. Reads both layouts: the current one
        /// ("0" { "path" "D:\\SteamLibrary" ... }) and the old one ("1" "D:\\SteamLibrary"). Escaped characters
        /// (\\ and \") are unescaped. Values that are not paths (the "apps" lists, sizes, ids) are skipped.
        /// </summary>
        public static List<string> VdfLibraryPaths(string vdf)
        {
            var result = new List<string>();
            var seen = new Dictionary<string, bool>();
            List<string> tokens = VdfTokens(vdf ?? "");
            // walk key/value pairs: a key followed by a string is a value, a key followed by "{" opens a block
            var stack = new List<string>();
            for (int i = 0; i < tokens.Count; i++)
            {
                string t = tokens[i];
                if (t == "{") continue;
                if (t == "}") { if (stack.Count > 0) stack.RemoveAt(stack.Count - 1); continue; }
                string key = t.Substring(1);   // tokens of text carry a leading '"' marker
                if (i + 1 < tokens.Count && tokens[i + 1] == "{") { stack.Add(key); continue; }
                if (i + 1 >= tokens.Count) break;
                string value = tokens[i + 1].Length > 0 && tokens[i + 1][0] == '"' ? tokens[i + 1].Substring(1) : null;
                i++;
                if (value == null) continue;
                string parent = stack.Count > 0 ? stack[stack.Count - 1] : "";
                bool isPath = false;
                if (key.Equals("path", StringComparison.OrdinalIgnoreCase) && IsNumber(parent)) isPath = true;   // current layout
                else if (IsNumber(key) && (parent.Equals("LibraryFolders", StringComparison.OrdinalIgnoreCase) || parent.Equals("libraryfolders", StringComparison.Ordinal)) && LooksLikePath(value)) isPath = true;   // old layout
                if (!isPath) continue;
                string k = Key(value);
                if (k == "" || seen.ContainsKey(k)) continue;
                seen[k] = true;
                result.Add(value.Replace('/', '\\'));
            }
            return result;
        }

        static bool IsNumber(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (char c in s) if (c < '0' || c > '9') return false;
            return true;
        }

        static bool LooksLikePath(string s)
        {
            return s.Length >= 3 && ((s[1] == ':' && (s[2] == '\\' || s[2] == '/')) || s.StartsWith("\\\\"));
        }

        /// <summary>Quoted strings (marked with a leading '"', unescaped) and braces; comments (//) skipped.</summary>
        static List<string> VdfTokens(string s)
        {
            var tokens = new List<string>();
            int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '{' || c == '}') { tokens.Add(c.ToString()); i++; continue; }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != '\n') i++; continue; }
                if (c == '"')
                {
                    var sb = new StringBuilder("\"");
                    i++;
                    while (i < s.Length && s[i] != '"')
                    {
                        if (s[i] == '\\' && i + 1 < s.Length) { char n = s[i + 1]; sb.Append(n == 'n' ? '\n' : n == 't' ? '\t' : n); i += 2; continue; }
                        sb.Append(s[i]); i++;
                    }
                    if (i >= s.Length) break;   // cut off before the closing quote: not a value
                    i++;
                    tokens.Add(sb.ToString());
                    continue;
                }
                i++;   // white space and anything else between tokens
            }
            return tokens;
        }

        /// <summary>
        /// The folders to look in for the game, best first, without repeats: each Steam library's
        /// steamapps\common\Pathfinder Kingmaker (Steam's own folder first), then the GOG folders as given.
        /// </summary>
        public static List<string> Candidates(IList<string> steamRoots, IList<string> libraries, IList<string> gogFolders)
        {
            var result = new List<string>();
            var seen = new Dictionary<string, bool>();
            var all = new List<string>();
            if (steamRoots != null) foreach (string r in steamRoots) all.Add(Join(Join(r, "steamapps\\common"), GameFolderName));
            if (libraries != null) foreach (string l in libraries) all.Add(Join(Join(l, "steamapps\\common"), GameFolderName));
            if (gogFolders != null) foreach (string g in gogFolders) all.Add(g);
            foreach (string p in all)
            {
                if (string.IsNullOrEmpty(p)) continue;
                string k = Key(p);
                if (seen.ContainsKey(k)) continue;
                seen[k] = true;
                result.Add(p.Replace('/', '\\').TrimEnd('\\'));
            }
            return result;
        }

        /// <summary>
        /// The usual GOG folders for the game under the given Program Files (x86) folder, after any the GOG registry
        /// named (GOG Galaxy's "Games" folder, then the old installer's default on C:).
        /// </summary>
        public static List<string> GogDefaults(string programFilesX86, IList<string> fromRegistry)
        {
            var result = new List<string>();
            if (fromRegistry != null) foreach (string p in fromRegistry) if (!string.IsNullOrEmpty(p)) result.Add(p);
            if (!string.IsNullOrEmpty(programFilesX86)) result.Add(Join(Join(programFilesX86, "GOG Galaxy\\Games"), GameFolderName));
            result.Add("C:\\GOG Games\\" + GameFolderName);
            result.Add("C:\\Program Files (x86)\\GOG Galaxy\\Games\\" + GameFolderName);
            return result;
        }

        /// <summary>
        /// The processor a Windows program file is built for, from its first bytes: "x64", "x86", or "" when the bytes
        /// are not a Windows program (too short, no "MZ" or "PE" mark) or another machine.
        /// </summary>
        public static string ExeArch(byte[] head)
        {
            if (head == null || head.Length < 0x40 || head[0] != (byte)'M' || head[1] != (byte)'Z') return "";
            int pe = head[0x3C] | (head[0x3D] << 8) | (head[0x3E] << 16) | (head[0x3F] << 24);
            if (pe < 0x40 || pe + 6 > head.Length) return "";
            if (head[pe] != (byte)'P' || head[pe + 1] != (byte)'E' || head[pe + 2] != 0 || head[pe + 3] != 0) return "";
            int machine = head[pe + 4] | (head[pe + 5] << 8);
            if (machine == 0x8664) return "x64";
            if (machine == 0x014C) return "x86";
            return "";
        }

        /// <summary>Which of the bundled loader files fits a game of this processor ("" when it is not known).</summary>
        public static string LoaderFor(string arch)
        {
            if (arch == "x64") return "winhttp_x64.dll";
            if (arch == "x86") return "winhttp_x86.dll";
            return "";
        }

        /// <summary>
        /// doorstop_config.ini as Unity Mod Manager 0.33.3's installer writes it for its Doorstop method:
        /// [General], enabled = true, target_assembly = the manager's dll (a full path). Windows line ends.
        /// </summary>
        public static string DoorstopConfig(string gameFolder)
        {
            return "[General]\r\nenabled = true\r\ntarget_assembly = " + Join(Join(gameFolder, ManagerFolder), "UnityModManager.dll") + "\r\n";
        }

        /// <summary>True when doorstop_config.ini text loads Unity Mod Manager (ours or the manager's own installer's).</summary>
        public static bool ConfigLoadsManager(string ini)
        {
            if (string.IsNullOrEmpty(ini)) return false;
            foreach (string raw in ini.Split('\n'))
            {
                string line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                if (key != "target_assembly" && key != "targetassembly") continue;
                string value = line.Substring(eq + 1).Trim().Trim('"').Replace('/', '\\').ToLowerInvariant();
                if (value.EndsWith("\\unitymodmanager\\unitymodmanager.dll") || value == "unitymodmanager.dll") return true;
            }
            return false;
        }

        /// <summary>
        /// The words for a game folder whose path has characters outside plain ASCII, or "" when it has none.
        /// Unity Mod Manager's own guide asks for a path in English letters only.
        /// </summary>
        public static string PathWarning(string path)
        {
            foreach (char c in path ?? "")
                if (c > 126)
                    return "The game folder's path has letters outside plain English (" + path + "). Unity Mod Manager may not start from such a folder; if the mod window does not open in the game, move the game to a folder such as C:\\Games.";
            return "";
        }

        /// <summary>The "Version" value of an Info.json text, "" when there is none.</summary>
        public static string InfoVersion(string json)
        {
            string s = json ?? "";
            int k = s.IndexOf("\"Version\"", StringComparison.Ordinal);
            if (k < 0) return "";
            int colon = s.IndexOf(':', k);
            if (colon < 0) return "";
            int open = s.IndexOf('"', colon);
            if (open < 0) return "";
            int close = s.IndexOf('"', open + 1);
            return close < 0 ? "" : s.Substring(open + 1, close - open - 1);
        }

        /// <summary>
        /// The record written next to the game (kingmaker-coop-install.txt) of what this installer added, one item per
        /// line, so the uninstaller removes only that and leaves a manager installed another way.
        /// </summary>
        public static string Record(bool manager, bool loader, string loaderName)
        {
            var sb = new StringBuilder();
            sb.Append("# Written by the Kingmaker Co-op installer. The uninstaller reads it; do not edit.\r\n");
            sb.Append("mod\r\n");
            if (manager) sb.Append("manager\r\n");
            if (loader) sb.Append("loader " + loaderName + "\r\n");
            return sb.ToString();
        }

        /// <summary>Reads the record: "mod", "manager", "loader" (each present or not).</summary>
        public static Dictionary<string, bool> ReadRecord(string text)
        {
            var d = new Dictionary<string, bool>();
            d["mod"] = false; d["manager"] = false; d["loader"] = false;
            foreach (string raw in (text ?? "").Split('\n'))
            {
                string line = raw.Trim();
                if (line == "" || line.StartsWith("#")) continue;
                string word = line.Split(' ')[0].ToLowerInvariant();
                if (d.ContainsKey(word)) d[word] = true;
            }
            return d;
        }
    }
}

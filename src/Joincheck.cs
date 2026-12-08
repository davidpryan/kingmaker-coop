using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #471: what one copy says about itself at join, beside the Hello's game version, mod version and DLC: its
    /// system ("mac", "windows", "linux" or "") and its both-copies switches (FeatureSwitches.BothCopiesState; null when
    /// the sender's build did not send them). Travels in the Hello as one short text (JoinCheck.Encode).
    /// </summary>
    public sealed class JoinFacts
    {
        public string Game = "";
        public string Mod = "";
        public string Os = "";
        /// <summary>Short fingerprint of the mod's dll ("" when not known, e.g. an older build). Two copies with one version but another build differ here.</summary>
        public string Build = "";
        /// <summary>Null: not known (an older build sent no list).</summary>
        public List<string> Dlcs;
        /// <summary>Null or "": not known (an older build).</summary>
        public string Switches;
    }

    /// <summary>
    /// Issue #471: at join the host compares both copies' game release, co-op mod version, DLC and both-copies
    /// switches and lists, in one go, every change player 2 must make (before, the host refused at the first
    /// difference, and DLC and switches were only noted after joining). Game-free; Session uses it in HostReceive.
    /// A Mac and a Windows copy of one game release carry different endings after the release number: only the
    /// release number counts (Session.ReleaseOf), as for the refusal itself.
    /// </summary>
    public static class JoinCheck
    {
        public const string OsKey = "os", SwitchesKey = "sw", BuildKey = "bd";
        /// <summary>Most items listed; the rest are counted.</summary>
        public const int MaxItems = 8;

        /// <summary>The Hello's extra text: "os=windows;sw=castfix,pithost". Values never hold ';' or '='.</summary>
        public static string Encode(string os, string switches, string build = "")
        {
            return OsKey + "=" + Clean(os) + ";" + SwitchesKey + "=" + Clean(switches) + (string.IsNullOrEmpty(build) ? "" : ";" + BuildKey + "=" + Clean(build));
        }

        static string Clean(string s) { return (s ?? "").Replace(";", "").Replace("=", "").Replace("\n", "").Trim(); }

        /// <summary>Reads Encode's text; unknown keys are kept (a newer build may send more), bad parts skipped.</summary>
        public static Dictionary<string, string> Decode(string text)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string part in (text ?? "").Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string k = part.Substring(0, eq).Trim(), v = part.Substring(eq + 1).Trim();
                if (k.Length > 20 || v.Length > 4000 || d.ContainsKey(k)) continue;   // audit 2026-12-08 A2: was 400, too short for the switch list
                d[k] = v;
            }
            return d;
        }

        /// <summary>"a Mac", "Windows", "Linux" or "" for a system word.</summary>
        public static string OsName(string os)
        {
            switch ((os ?? "").Trim().ToLowerInvariant())
            {
                case "mac": return "a Mac";
                case "windows": return "Windows";
                case "linux": return "Linux";
                default: return "";
            }
        }

        /// <summary>Which installer a copy on this system uses for the co-op mod.</summary>
        static string InstallerFor(string os, string version)
        {
            switch ((os ?? "").Trim().ToLowerInvariant())
            {
                case "windows": return "run Install Kingmaker Co-op.bat from KingmakerCoop-" + version + "-Windows.zip";
                case "mac": return "run Install Kingmaker Co-op.command from KingmakerCoop-" + version + "-Mac.zip";
                default: return "install the KingmakerCoop " + version + " zip";
            }
        }

        static string GameUpdateHow(string os)
        {
            return (os ?? "").Trim().ToLowerInvariant() == "mac" ? "Steam updates it by itself; restart Steam if it does not"
                : "Steam updates it by itself; on GOG, update it in GOG Galaxy";
        }

        /// <summary>
        /// Every change player 2 (named <paramref name="who"/>) must make to play with this host, in the order to do
        /// them; empty when none. otherModsAllowed: the host lets other mod versions in, so the mod version is not
        /// listed. Unknown facts (an older build, a value not read) are never listed as a change.
        /// </summary>
        public static List<string> MustChange(JoinFacts host, JoinFacts joiner, string who, bool otherModsAllowed)
        {
            var items = new List<string>();
            if (host == null || joiner == null) return items;
            string name = string.IsNullOrEmpty(who) ? "the joining player" : who;
            string hostRel = Session.ReleaseOf(host.Game), theirRel = Session.ReleaseOf(joiner.Game);
            if (hostRel != "" && theirRel != "" && hostRel != theirRel)
                items.Add("the game: the host has release " + hostRel + ", " + name + " " + theirRel + ": update the older one so both have the same release (" + GameUpdateHow(joiner.Os) + ")");

            string hostMod = (host.Mod ?? "").Trim(), theirMod = (joiner.Mod ?? "").Trim();
            if (!otherModsAllowed && hostMod != "" && theirMod != hostMod)
                items.Add("the co-op mod: " + name + " runs " + (theirMod == "" ? "an unknown version" : theirMod) + ", the host " + hostMod + ": " + InstallerFor(joiner.Os, hostMod) + ", restart the game");

            string hostBuild = (host.Build ?? "").Trim(), theirBuild = (joiner.Build ?? "").Trim();
            if (!otherModsAllowed && hostMod != "" && theirMod == hostMod && hostBuild != "" && theirBuild != "" && hostBuild != theirBuild)
                items.Add("the co-op mod build: " + name + " has build " + theirBuild + ", the host " + hostBuild + " (both say " + hostMod + "): " + InstallerFor(joiner.Os, hostMod) + " from the same download as the host, restart the game");

            if (host.Dlcs != null && joiner.Dlcs != null)
            {
                var a = new HashSet<string>(host.Dlcs.Where(x => !string.IsNullOrEmpty(x)), StringComparer.Ordinal);
                var b = new HashSet<string>(joiner.Dlcs.Where(x => !string.IsNullOrEmpty(x)), StringComparer.Ordinal);
                foreach (string d in a.Except(b).OrderBy(x => x, StringComparer.Ordinal))
                    items.Add("DLC " + d + ": on for the host, off for " + name + ": install or enable it (Steam: the game's Properties > DLC; GOG Galaxy: the game's DLC list), or play without it on both (" + DlcRules.Effect(d) + " otherwise)");
                foreach (string d in b.Except(a).OrderBy(x => x, StringComparer.Ordinal))
                    items.Add("DLC " + d + ": on for " + name + ", off for the host: the host enables it too, or " + name + " turns it off");
            }

            List<KeyValuePair<string, bool>> sw = FeatureSwitches.BothCopiesDiffer(host.Switches, joiner.Switches);
            if (sw != null)
                foreach (KeyValuePair<string, bool> s in sw)
                    items.Add("switch " + FeatureSwitches.Shown(s.Key) + ": turn it " + (s.Value ? "on" : "off") + " on " + name + "'s copy (mod window > Features), as on the host");

            if (items.Count > MaxItems)
            {
                int more = items.Count - MaxItems;
                items = items.Take(MaxItems).ToList();
                items.Add(more + " more (Check before playing lists them)");
            }
            return items;
        }

        /// <summary>A note on the two systems when they differ (fine in itself), or "".</summary>
        public static string SystemsNote(JoinFacts host, JoinFacts joiner, string who)
        {
            string h = OsName(host == null ? "" : host.Os), j = OsName(joiner == null ? "" : joiner.Os);
            if (h == "" || j == "" || h == j) return "";
            string hostFull = host.Game ?? "", theirFull = joiner.Game ?? "";
            string versions = hostFull != "" && theirFull != "" && hostFull != theirFull && Session.ReleaseOf(hostFull) == Session.ReleaseOf(theirFull)
                ? " (game " + hostFull + " / " + theirFull + ": the same release)" : "";
            return "the host plays on " + h + ", " + (string.IsNullOrEmpty(who) ? "the joining player" : who) + " on " + j + versions;
        }

        /// <summary>The host's line: "To play, P2 must change: 1) ...; 2) ...", or "" when nothing.</summary>
        public static string HostLine(string who, List<string> items)
        {
            if (items == null || items.Count == 0) return "";
            return "To play, " + (string.IsNullOrEmpty(who) ? "the joining player" : who) + " must change: " + Numbered(items);
        }

        /// <summary>The joiner's line, sent with the refusal or the welcome, or "" when nothing.</summary>
        public static string JoinerLine(List<string> items, bool joined)
        {
            if (items == null || items.Count == 0) return "";
            return (joined ? "To play in step, change: " : "Everything to change before joining again: ") + Numbered(items);
        }

        static string Numbered(List<string> items)
        {
            var parts = new List<string>();
            for (int i = 0; i < items.Count; i++) parts.Add((i + 1) + ") " + items[i]);
            return string.Join("; ", parts.ToArray()) + ".";
        }
    }
}

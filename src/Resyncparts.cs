using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "resyncparts" (owner's list 2026-12-10, item 2: "recover from desyncs during play"), game-free.
    ///
    /// Before: a non-story value that kept differing for three state checks made the joined copy ask the host for its
    /// whole current state (recover.ask / recover.pack): every unit, the inventory, every party member's equipment,
    /// every story flag, and a full list of the area's map objects that went to EVERY joined copy. With four players
    /// one copy's drift cost everybody traffic, so the automatic path waited two minutes between two catch-ups and
    /// never ran in a fight.
    ///
    /// Now the differing keys are turned into the parts of the host's state that can mend them (<see cref="Plan"/>),
    /// the ask names those parts ("parts" in recover.ask) and the host sends only them, to that player only. A key no
    /// part is known for still asks for everything (<see cref="All"/>), and a targeted resend that did not mend its
    /// keys is followed by the whole package for those keys next time (<see cref="Ladder"/>). Parts other than the
    /// units may be resent during a fight (the units are not: they change by the second there).
    ///
    /// Every automatic resend is a sync bug that the live sync missed. It is logged as "Co-op: DESYNC ..." with the
    /// keys and both values, counted (Session.AutoResyncs), and the test bot fails a state check that is in step only
    /// because of one, unless the scenario makes the drift on purpose (<see cref="DeliberateDrift"/>).
    /// </summary>
    /// <summary>
    /// Optional, next to IRecoverGame (thread "resyncparts"): the host's state package limited to some parts. A game
    /// without it answers every ask with everything (GetCatchUp), as before.
    /// </summary>
    public interface IRecoverParts
    {
        /// <summary>Host: the package of IRecoverGame.GetCatchUp with only the named parts (Resyncparts.Known) and "area".
        /// Story detail is added for the story keys only when "story" (or, for "story.flags", "flags") is named. Null when
        /// it cannot be collected now.</summary>
        Dictionary<string, string> GetCatchUpParts(ICollection<string> storyKeys, ICollection<string> parts);
    }

    public static class Resyncparts
    {
        public const string Units = "units", Inv = "inv", Equip = "eq", Xp = "xp", Flags = "flags", Story = "story";
        /// <summary>A key no part is known for: the whole package, as before.</summary>
        public const string All = "all";
        /// <summary>Every part the host may be asked for, in the order the package applies them.</summary>
        public static readonly string[] Known = { Units, Xp, Inv, Equip, Flags, Story };

        /// <summary>The marker a joined bot adds to a state check that passed after an automatic resend.</summary>
        public const string Marker = "RESYNCED:";

        /// <summary>
        /// The part of the host's state that mends a differing state-check key; null for a key no resend can mend
        /// (the area, the pause: they have their own paths), All for a key not known here.
        /// </summary>
        public static string PartOf(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (key == "area" || key == "paused" || key.StartsWith(Session.ReportOnlyPrefix, StringComparison.Ordinal)) return null;
            if (key == "gold" || key == "xp" || key.StartsWith("items.", StringComparison.Ordinal)) return Inv;
            if (key.StartsWith("units.", StringComparison.Ordinal)) return Units;
            if (key == "story.flags") return Flags;
            if (key.StartsWith("story.", StringComparison.Ordinal)) return Story;
            if (key.StartsWith("party.", StringComparison.Ordinal))
            {
                int dot = key.LastIndexOf('.');
                string field = dot > 6 ? key.Substring(dot + 1) : "";
                switch (field)
                {
                    case "equip": return Equip;
                    case "level": case "xp": return Xp;
                    case "dead": case "pos": case "damage": case "buffs": case "door": case "abil": return Units;
                }
            }
            return All;
        }

        /// <summary>
        /// The parts for a set of differing keys, sorted in <see cref="Known"/> order, or the single All. Keys no resend
        /// can mend are left out and listed in <paramref name="unmendable"/>.
        /// </summary>
        public static List<string> Plan(IEnumerable<string> keys, out List<string> unmendable)
        {
            unmendable = new List<string>();
            var parts = new HashSet<string>(StringComparer.Ordinal);
            foreach (string k in keys ?? new string[0])
            {
                string p = PartOf(k);
                if (p == null) { unmendable.Add(k); continue; }
                parts.Add(p);
            }
            if (parts.Contains(All)) return new List<string> { All };
            return Known.Where(parts.Contains).ToList();
        }

        /// <summary>The "parts" value of recover.ask ("" asks for everything: an older host sends everything anyway).</summary>
        public static string Encode(ICollection<string> parts)
        {
            if (parts == null || parts.Count == 0 || parts.Contains(All)) return "";
            return string.Join(",", Known.Where(parts.Contains).ToArray());
        }

        /// <summary>Host: the parts a recover.ask names; null for everything (no "parts", empty, "all", or a part not known
        /// here: a newer client asking for something this host cannot single out gets everything).</summary>
        public static HashSet<string> Decode(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            var set = new HashSet<string>(StringComparer.Ordinal);
            foreach (string p in value.Split(','))
            {
                string t = p.Trim();
                if (t == "") continue;
                if (t == All || Array.IndexOf(Known, t) < 0) return null;
                set.Add(t);
            }
            return set.Count == 0 ? null : set;
        }

        /// <summary>
        /// Client: whether these parts may be resent now. Units not during a fight (BusyForAutoCatchUp); the other parts
        /// whenever this copy is in the game. Everything (All) only when not busy, as before.
        /// </summary>
        public static bool MayResendNow(ICollection<string> parts, bool busyForUnits)
        {
            if (parts == null || parts.Count == 0) return false;
            if (!busyForUnits) return true;
            return !parts.Contains(All) && !parts.Contains(Units);
        }

        /// <summary>
        /// The escalation ladder: keys a targeted resend has already failed to mend get the whole package next time.
        /// Returns the parts to ask for.
        /// </summary>
        public static List<string> Ladder(List<string> planned, ICollection<string> keys, ICollection<string> failedTargeted)
        {
            if (planned == null || planned.Count == 0 || planned.Contains(All)) return planned;
            if (failedTargeted != null && keys != null && keys.Count > 0 && keys.All(failedTargeted.Contains)) return new List<string> { All };
            return planned;
        }

        /// <summary>The log line of an automatic resend: says it is a sync bug, names the keys with both values.</summary>
        public static string DesyncLine(ICollection<string> parts, IList<string> differences, int checks)
        {
            string what = parts == null || parts.Count == 0 || parts.Contains(All) ? "its whole current state" : "only " + string.Join(", ", parts.ToArray());
            var shown = (differences ?? new List<string>()).Take(6).ToList();
            return "Co-op: DESYNC (a sync bug the live sync missed): " + (differences == null ? 0 : differences.Count) + " value(s) differed in " + checks
                + " checks in a row - " + string.Join("; ", shown.ToArray()) + ((differences != null && differences.Count > 6) ? "; ..." : "")
                + "; asking the host to resend " + what;
        }

        /// <summary>
        /// Bot (host side): true when a scenario makes its copies drift on purpose, so a check that is in step only after
        /// an automatic resend is what the scenario expects, not a hidden bug. A line "resync-expected" says so outright.
        /// </summary>
        public static bool DeliberateDrift(IEnumerable<string> scenarioLines)
        {
            foreach (string raw in scenarioLines ?? new string[0])
            {
                if (raw == null) continue;
                string line = raw.Trim();
                if (line.StartsWith("#", StringComparison.Ordinal)) continue;
                foreach (string w in line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    if (Array.IndexOf(DriftWords, w) >= 0 || w.StartsWith("recover-", StringComparison.Ordinal) || w.StartsWith("restdrift-break", StringComparison.Ordinal)) return true;
            }
            return false;
        }

        /// <summary>Bot actions that make two copies differ on purpose (or ask for a resend by hand).</summary>
        public static readonly string[] DriftWords = { "resync-expected", "drift-resource", "drift-gold", "spawn-hide", "sync-button", "catchup-now" };
    }
}

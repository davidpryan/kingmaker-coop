// Thread "savecompat": saves and the mod's own files from an older mod version keep working in a newer one, so the
// players can play, hit a bug, update the mod and go on from the same save. Game-free; the game part is
// src/Game/GameBridge.Savecompat.cs, the switches file part is FeatureSwitches.Load (src/Session.cs).
//
// What a save made with the mod holds, and what goes with it (checked 2026-12-08, mod 0.9.5):
//  - The save itself (.zks) is the game's own: the mod writes no entry into it and adds no blueprint, part or fact of
//    its own to the game state (grep of src/: no custom EntityPart, BlueprintComponent, JsonProperty or zip entry).
//    So any build of the mod loads any save the game loads. What a bug did to the host's game state is in the save
//    like any other state; a fix that must put such state right adds a SaveRepair below.
//  - Beside it, in Mods/KingmakerCoop: switches.txt (the player's switches), party-<campaign>.txt (who controls whom,
//    per campaign), the ledgers of the mod's own saves (coop-saves-made.txt, autobackups-made.txt,
//    autobackup-pins.txt, solo-backups-made.txt: one full path per line, no version needed) and keep-coop-saves.txt
//    (one number). The installers replace only KingmakerCoop.dll and Info.json, so these stay across an update.
//  - Thread "savecarry" (#815) keeps the joined copy's host saves (by SHA-256) and the host's sent-save directories
//    across sessions. Both are checked by hash before use, so a file from another build only costs one whole save.
//  - The wire protocol needs the same build on every copy of a live session (JoinCheck), which does not change here.
//
// Schema history (a file without a "# coop-schema" line is schema 0):
//   0  every build up to and including 0.9.5. switches.txt lists every switch with its value, so a default the
//      player never touched was pinned as if chosen.
//   1  2026-12-08. switches.txt pins only the player's own choices; a switch at its default is written as a
//      "#~ name=value" line that is not read, so a later build's new default takes effect. party-<campaign>.txt gets
//      the schema line (its lines are unchanged). Saves made by the host are noted in save-stamps.txt.
//
// To change a format: raise Schema, add a line above, and add the step to the Migrate* method of that file (each
// step takes the text from schema n to n+1, so a file of any age goes through all of them). A newer file read by an
// older build stays readable: the schema line is a comment for it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace KingmakerCoop
{
    public static class Savecompat
    {
        /// <summary>The schema this build writes.</summary>
        public const int Schema = 1;
        /// <summary>The first line of a file with a schema: "# coop-schema 1 (mod 0.9.6)".</summary>
        public const string HeaderStart = "# coop-schema ";
        /// <summary>A switch at its default in switches.txt from schema 1: shown, not read.</summary>
        public const string DefaultLineStart = "#~ ";

        /// <summary>This copy's mod version (Info.json), set by Main at load; written in the header of the files. "" in tests.</summary>
        public static string ModVersion = "";

        /// <summary>The mod versions each schema came with (index: schema).</summary>
        public static readonly string[] SchemaFirstMod = { "0.9.5 or older", "0.9.6" };

        public static string SchemaShown(int schema)
        {
            return schema >= 0 && schema < SchemaFirstMod.Length ? "schema " + schema + " (" + SchemaFirstMod[schema] + ")" : "schema " + schema + " (a newer mod)";
        }

        /// <summary>The header line for a file this build writes (with its newline).</summary>
        public static string Header(string modVersion)
        {
            string v = (modVersion ?? "").Trim();
            return HeaderStart + Schema.ToString(CultureInfo.InvariantCulture) + (v.Length > 0 ? " (mod " + v + ")" : "") + "\n";
        }

        /// <summary>The schema a file's text says (looked for in its first lines); 0 when none, as every file before schema 1.</summary>
        public static int SchemaOf(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int lines = 0;
            foreach (string raw in text.Split('\n'))
            {
                if (++lines > 5) break;
                string line = raw.Trim();
                if (!line.StartsWith(HeaderStart, StringComparison.Ordinal)) continue;
                string rest = line.Substring(HeaderStart.Length);
                int end = 0;
                while (end < rest.Length && char.IsDigit(rest[end])) end++;
                int n;
                if (end > 0 && int.TryParse(rest.Substring(0, end), NumberStyles.None, CultureInfo.InvariantCulture, out n)) return n;
            }
            return 0;
        }

        // ---------------------------------------------------------------- switches.txt

        /// <summary>Switches whose default was off in 0.9.5 (schema 0); every other switch of that build defaulted on.</summary>
        public static readonly string[] DefaultOffAtSchema0 = { "statehash", "loadprobe" };

        /// <summary>
        /// Switches renamed or removed since schema 0: old name -> new name ("" removed; its line is dropped with a note).
        /// Add an entry in the pull request that renames or removes a switch, so the player's choice follows it.
        /// </summary>
        public static readonly Dictionary<string, string> RenamedSwitches = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>
        /// switches.txt of any schema up to this build's, as schema-1 choices: one "name=on|off" line per switch the player
        /// chose, under the header. Schema 0 wrote every switch, so a line whose value is that build's default is taken
        /// as not chosen and dropped (the switch follows this build's default); a line that differs from it is the
        /// player's choice and is kept. Renamed switches are carried to their new name. A file of a newer schema is
        /// returned as it is (an older build reads what it can). <paramref name="notes"/> says what was done.
        /// </summary>
        public static string MigrateSwitches(string text, string modVersion, out List<string> notes)
        {
            notes = new List<string>();
            text = text ?? "";
            int from = SchemaOf(text);
            if (from > Schema) { notes.Add("switches.txt is from a newer mod (" + SchemaShown(from) + "); read as it is"); return text; }
            if (from == Schema) return text;
            var outLines = new List<string>();
            int dropped = 0;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string name = line.Substring(0, eq).Trim(), rest = line.Substring(eq + 1);
                int hash = rest.IndexOf('#');
                if (hash >= 0) rest = rest.Substring(0, hash);
                string value = rest.Trim().ToLowerInvariant();
                bool? on = value == "on" || value == "true" || value == "1" ? true : value == "off" || value == "false" || value == "0" ? (bool?)false : null;
                if (on == null) { outLines.Add(line); continue; }   // left for Parse to report
                string renamed;
                bool wasDefault = on.Value == !DefaultOffAtSchema0.Contains(name.ToLowerInvariant());
                if (RenamedSwitches.TryGetValue(name, out renamed))
                {
                    if (renamed == "") { notes.Add("switch '" + name + "' no longer exists; its line was dropped"); continue; }
                    if (!wasDefault) notes.Add("switch '" + name + "' is now '" + renamed + "'; your choice (" + (on.Value ? "on" : "off") + ") moved to it");
                    name = renamed;
                }
                if (wasDefault) { dropped++; continue; }
                outLines.Add(name + "=" + (on.Value ? "on" : "off"));
            }
            notes.Add("switches.txt moved from " + SchemaShown(from) + " to " + SchemaShown(Schema) + ": " + outLines.Count + " choice(s) of yours kept, "
                + dropped + " line(s) at the old default now follow this version's defaults");
            return Header(modVersion) + string.Join("", outLines.Select(l => l + "\n").ToArray());
        }

        // ---------------------------------------------------------------- party-<campaign>.txt
        // Schema 0 and 1 lines are the same ("identity TAB ids"; PartyMemory.Parse also reads the older "key|name"
        // identities, #390, and skips the header as a line without a tab), so no step is needed: PartyMemory.Format
        // writes the header, and a file of any schema is read as it is.

        // ---------------------------------------------------------------- save stamps

        /// <summary>The file in the mod folder that says which build made each co-op save of this copy.</summary>
        public const string StampFile = "save-stamps.txt";
        /// <summary>At most this many saves are noted (the oldest go first).</summary>
        public const int MaxStamps = 200;

        /// <summary>What build made a save: its file name (no folder), the schema, mod version and build fingerprint.</summary>
        public sealed class Stamp
        {
            public string File = "", Mod = "", Build = "";
            public int Schema;
            public DateTime Utc;
        }

        static string Clean(string s) { return (s ?? "").Replace("\t", " ").Replace("\n", " ").Replace("\r", " ").Trim(); }

        /// <summary>The stamp file's text with <paramref name="stamp"/> noted (a stamp for the same file name replaced),
        /// newest last, at most MaxStamps.</summary>
        public static string NoteStamp(string text, Stamp stamp)
        {
            List<Stamp> all = ReadStamps(text);
            if (stamp != null && Clean(stamp.File).Length > 0)
            {
                all.RemoveAll(s => string.Equals(s.File, Clean(stamp.File), StringComparison.OrdinalIgnoreCase));
                all.Add(stamp);
            }
            var sb = new StringBuilder(Header(ModVersion));
            foreach (Stamp s in all.Skip(Math.Max(0, all.Count - MaxStamps)))
                sb.Append(Clean(s.File)).Append('\t').Append(s.Schema.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(Clean(s.Mod)).Append('\t')
                  .Append(Clean(s.Build)).Append('\t').Append(s.Utc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)).Append('\n');
            return sb.ToString();
        }

        /// <summary>Every stamp in the file; lines that do not fit are skipped. Never throws.</summary>
        public static List<Stamp> ReadStamps(string text)
        {
            var list = new List<Stamp>();
            if (string.IsNullOrEmpty(text)) return list;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.Length == 0 || line.StartsWith("#")) continue;
                string[] p = line.Split('\t');
                int schema;
                if (p.Length < 3 || p[0].Trim().Length == 0 || !int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out schema)) continue;
                DateTime utc;
                if (p.Length < 5 || !DateTime.TryParse(p[4], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out utc)) utc = DateTime.MinValue;
                list.Add(new Stamp { File = p[0].Trim(), Schema = schema, Mod = p[2].Trim(), Build = p.Length > 3 ? p[3].Trim() : "", Utc = utc });
            }
            return list;
        }

        /// <summary>The stamp of a save by its file name, or null (a save of the game's own, one made before schema 1, or
        /// one copied from another computer).</summary>
        public static Stamp FindStamp(string text, string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            return ReadStamps(text).LastOrDefault(s => string.Equals(s.File, fileName.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        // ---------------------------------------------------------------- repairs after a load

        /// <summary>
        /// One fix to the game state that an older build left in a save (a buff it forgot to remove, a flag it set wrong).
        /// Runs on the copy whose game counts (the host, or a copy playing alone) once a save is loaded, never on a joined
        /// copy (that copy takes the host's world). Every repair must be safe to run on any save, any number of times: it
        /// looks for the bad state and changes nothing when it is not there, because a save without a stamp (the game's
        /// own quicksave, a save from another computer) could be of any age. The game part (GameBridge.Savecompat.cs)
        /// holds the code for each Id.
        /// </summary>
        public sealed class Repair
        {
            public string Id, What;
            /// <summary>Saves stamped with a schema below this one get the repair; saves without a stamp always get it.</summary>
            public int BeforeSchema;
        }

        /// <summary>The repairs, oldest first. None yet: no build up to 0.9.5 is known to leave bad state in a save.</summary>
        public static readonly List<Repair> Repairs = new List<Repair>();

        /// <summary>The repairs due for a save with this stamp (null: unknown age, every repair).</summary>
        public static List<Repair> RepairsDue(Stamp stamp, IList<Repair> repairs = null)
        {
            IEnumerable<Repair> all = repairs ?? Repairs;
            return all.Where(r => r != null && (stamp == null || stamp.Schema < r.BeforeSchema)).ToList();
        }

        /// <summary>The log line after a load: which build made the save, and what was repaired.</summary>
        public static string LoadLine(string fileName, Stamp stamp, string myMod, IList<string> repaired)
        {
            string made = stamp == null ? "made by the game or a mod build that did not note it (0.9.5 or older, or another computer)"
                : "made by mod " + (stamp.Mod.Length > 0 ? stamp.Mod : "?") + (stamp.Build.Length > 0 ? " build " + stamp.Build : "") + ", " + SchemaShown(stamp.Schema);
            string now = "this copy runs " + ((myMod ?? "").Length > 0 ? "mod " + myMod : "the mod") + ", " + SchemaShown(Schema);
            string fixes = repaired == null || repaired.Count == 0 ? "no repair needed" : "repaired: " + string.Join("; ", repaired.ToArray());
            return "Co-op: loaded save '" + (fileName ?? "?") + "', " + made + "; " + now + "; " + fixes;
        }
    }
}

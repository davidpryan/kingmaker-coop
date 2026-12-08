using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace KingmakerCoop
{
    /// <summary>
    /// Optional, next to IGame (switch "autobackup"): what the host's session needs to make and find its own backup saves.
    /// Implemented by GameBridge (src/Game/GameBridge.Autobackup.cs); a game without it never makes an automatic backup.
    /// </summary>
    public interface IAutobackupGame
    {
        /// <summary>Start a save with this name (not a "Coop sync" save, so the sync tidy-up never touches it). False when the game cannot save now.</summary>
        bool BeginAutoBackup(string saveName);
        /// <summary>Full path of the save the last BeginAutoBackup started, or null while it is not written yet.</summary>
        string LastAutoBackupPath { get; }
        /// <summary>A moment a backup may be made in: normal play, no fight, conversation, cutscene, loading or save.</summary>
        bool QuietForBackup { get; }
        /// <summary>The player's chapter number (Player.Chapter), 0 when not known.</summary>
        int Chapter { get; }
        /// <summary>The kingdom's day, -1 when there is no kingdom yet or it cannot be read.</summary>
        int KingdomDay { get; }
        /// <summary>The backups this mod made that are on disk now (name, time, path), any order.</summary>
        List<CoopSaveRules.Entry> AutoBackups();
        /// <summary>Remove the backups beyond what <see cref="Autobackup.ToRemove"/> keeps (the game layer knows the ledger, the pins and the loaded save). Returns how many were removed.</summary>
        int TidyAutoBackups();
        /// <summary>Pin the newest backup (the tidy-up leaves it alone) when it is not older than this many seconds; returns its file name, or null.</summary>
        string PinNewestAutoBackup(double maxAgeSeconds);
        /// <summary>Boss-area name parts the player added in autobackup-areas.txt in the mod's folder (may be empty).</summary>
        IList<string> ExtraBossAreas { get; }
    }

    /// <summary>
    /// Automatic host-side backups before risky moments, free of game types. A desync (or a bad click, or a story branch no
    /// one wanted) must never cost a play session's progress: the host's game is the truth, so the host keeps a few of its
    /// own saves, named "Coop auto backup ...", in the game's save list, and one button loads the newest for everyone through
    /// the save handoff. Moments (see <see cref="Planner"/>): the chapter number changed, the party entered a boss area, the
    /// kingdom day is close to a game-over day of the calendar (src/Calendar.cs), a conversation or cutscene began (that
    /// one pins the newest backup so the rolling tidy-up keeps it: the game does not save in a conversation), and every
    /// <see cref="RollingSeconds"/> otherwise.
    /// </summary>
    public static class Autobackup
    {
        /// <summary>What caused a backup. Rolling is the every-N-minutes one.</summary>
        public enum Kind { Rolling, Chapter, Boss, Kingdom }

        /// <summary>A backup is made at most this often (any kind), so a chapter change and a boss area in one loading burst give one save each, not a stutter.</summary>
        public const double MinGapSeconds = 45;
        /// <summary>The rolling backup interval: ten minutes, as the owner asked for "every N minutes".</summary>
        public const double RollingSeconds = 600;
        /// <summary>A moment that cannot be saved in (a fight on arrival) waits this long for a quiet one, then is dropped.</summary>
        public const double PendingSeconds = 300;
        /// <summary>The kingdom backup is made when the day is at most this many days before a game-over day.</summary>
        public const int KingdomWarnDays = 2;
        /// <summary>A pin (conversation began) is asked for at most this often, and only when a backup is not older than <see cref="PinMaxAgeSeconds"/>.</summary>
        public const double PinGapSeconds = 120;
        public const double PinMaxAgeSeconds = 1800;
        /// <summary>Backups kept: the newest few of each group. Rolling ones rotate fast, so they have their own count and cannot push the rare ones out.</summary>
        public const int KeepRolling = 3, KeepEvents = 6;
        /// <summary>Pinned backups (the newest one when a conversation began): this many are kept besides the above.</summary>
        public const int KeepPins = 3;

        static readonly string[] Words = { "rolling", "chapter", "boss area", "kingdom event" };
        static readonly Regex NamePattern = new Regex(@"^Coop auto backup (rolling|chapter|boss area|kingdom event)( [0-9]{1,5})?$");
        static readonly Regex FilePattern = new Regex(@"^Manual_[0-9]{1,6}_Coop_auto_backup_(rolling|chapter|boss_area|kingdom_event)(_[0-9]{1,5})?\.zks$");

        /// <summary>The name the game shows in its save list.</summary>
        public static string SaveName(Kind k) { return "Coop auto backup " + Words[(int)k]; }
        public static string Label(Kind k) { return Words[(int)k]; }
        public static bool IsBackupName(string name) { return name != null && NamePattern.IsMatch(name); }
        public static bool IsBackupFileName(string file) { return file != null && FilePattern.IsMatch(file); }
        /// <summary>The kind a backup's name says, or null.</summary>
        public static Kind? KindOf(string name)
        {
            Match m = name == null ? null : NamePattern.Match(name);
            if (m == null || !m.Success) return null;
            return (Kind)Array.IndexOf(Words, m.Groups[1].Value);
        }

        // ---------------------------------------------------------------- boss areas

        /// <summary>
        /// Name parts of areas (BlueprintArea names, as IGame.AreaId gives them) with a boss or a chapter's closing fight.
        /// [guess] chosen from the 413 area names of 2.1.7b (project file areas.jsonl.gz), none confirmed in play; more
        /// can be added, one part per line, in autobackup-areas.txt in the mod's folder (see <see cref="ReadAreaFile"/>).
        /// </summary>
        public static readonly string[] BossAreaParts =
        {
            "IrovettiPalace", "NyrissaHide", "FinalDungeon", "LichKulich", "CastleOfKnives", "RovagugArena", "NaturesWrath",
            "AstradaemonLair", "HouseAtTheEdgeOfTime", "Brineheart", "ArmagsTomb", "DevourerLair", "IllthuliakLair", "CandlemereTower",
            "LostlarnKeepEnding", "EternalGuardian", "GoblinKingFort", "PitaxTown", "KingdomOfTheCleansed"
        };

        /// <summary>True when the area's name holds one of the parts (case ignored): the built-in ones and <paramref name="extra"/>.</summary>
        public static bool BossArea(string area, IEnumerable<string> extra)
        {
            if (string.IsNullOrEmpty(area)) return false;
            foreach (string p in BossAreaParts) if (area.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (extra != null) foreach (string p in extra) if (!string.IsNullOrEmpty(p) && area.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>One name part per line; blank lines and lines starting with '#' are ignored. A missing file is an empty list.</summary>
        public static List<string> ReadAreaFile(string path)
        {
            var parts = new List<string>();
            try
            {
                string text = string.IsNullOrEmpty(path) ? null : SafeFile.Read(path);
                if (text == null) return parts;
                foreach (string raw in text.Split('\n'))
                {
                    string line = raw.Trim();
                    if (line.Length > 0 && line[0] != '#' && line.Length <= 120 && !parts.Contains(line)) parts.Add(line);
                    if (parts.Count >= 200) break;
                }
            }
            catch (Exception) { }
            return parts;
        }

        // ---------------------------------------------------------------- kingdom days

        /// <summary>
        /// A key for the game-over day of the calendar that is at most <see cref="KingdomWarnDays"/> days ahead of this kingdom day
        /// ("troll@278"), or null. The game-over days are the ones where an event that was not solved fails by itself
        /// (src/Calendar.cs; wiki days, not confirmed in play).
        /// </summary>
        public static string KingdomKey(int day)
        {
            if (day < 0) return null;
            foreach (Calendar.Ladder l in Calendar.Ladders)
                foreach (Calendar.Rung r in l.Rungs)
                    if (r.GameOver && r.Day > day && r.Day - day <= KingdomWarnDays) return l.Key + "@" + r.Day.ToString(CultureInfo.InvariantCulture);
            return null;
        }

        // ---------------------------------------------------------------- what to keep

        static string Full(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try { return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// The backups to remove now: only manual saves with a backup's exact name and file pattern, in <paramref name="folder"/>, that the
        /// mod noted as its own (<paramref name="madeByMod"/>); never the save in play (<paramref name="loaded"/>, may be null) and never
        /// a pinned one (<paramref name="pinned"/>). Of the rolling ones the newest <see cref="KeepRolling"/> stay, of the others the
        /// newest <see cref="KeepEvents"/>; a pinned one does not count towards either.
        /// </summary>
        public static List<CoopSaveRules.Entry> ToRemove(IEnumerable<CoopSaveRules.Entry> saves, string folder, ICollection<string> madeByMod, string loaded, ICollection<string> pinned)
        {
            var none = new List<CoopSaveRules.Entry>();
            string dir = Full(folder), current = Full(loaded);
            if (saves == null || madeByMod == null || dir == null) return none;
            var ours = new HashSet<string>(madeByMod.Select(Full).Where(p => p != null), StringComparer.OrdinalIgnoreCase);
            var pins = new HashSet<string>((pinned ?? new string[0]).Select(Full).Where(p => p != null), StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var rolling = new List<CoopSaveRules.Entry>();
            var events = new List<CoopSaveRules.Entry>();
            foreach (CoopSaveRules.Entry e in saves)
            {
                string path = e == null ? null : Full(e.Path);
                if (path == null || !seen.Add(path)) continue;
                if (!e.Manual || !IsBackupName(e.Name) || !IsBackupFileName(Path.GetFileName(path))) continue;
                if (!string.Equals(Full(Path.GetDirectoryName(path)), dir, StringComparison.OrdinalIgnoreCase)) continue;
                if (!ours.Contains(path)) continue;
                if (current != null && string.Equals(path, current, StringComparison.OrdinalIgnoreCase)) continue;
                if (pins.Contains(path)) continue;
                (KindOf(e.Name) == Kind.Rolling ? rolling : events).Add(e);
            }
            var remove = rolling.OrderByDescending(e => e.Time).Skip(KeepRolling).ToList();
            remove.AddRange(events.OrderByDescending(e => e.Time).Skip(KeepEvents));
            return remove;
        }

        /// <summary>Of the pins (oldest first), those to let go of so that <see cref="KeepPins"/> remain; the new pin is already last.</summary>
        public static List<string> PinsToRelease(IList<string> pinsOldestFirst)
        {
            if (pinsOldestFirst == null || pinsOldestFirst.Count <= KeepPins) return new List<string>();
            return pinsOldestFirst.Take(pinsOldestFirst.Count - KeepPins).ToList();
        }

        /// <summary>
        /// The backup the restore button loads: the newest of the backups in <paramref name="folder"/> (name and file pattern both match, the
        /// file exists as far as the caller says: it passes only entries whose file is there). Null when there is none.
        /// </summary>
        public static CoopSaveRules.Entry Newest(IEnumerable<CoopSaveRules.Entry> saves, string folder)
        {
            string dir = Full(folder);
            if (saves == null || dir == null) return null;
            CoopSaveRules.Entry best = null;
            foreach (CoopSaveRules.Entry e in saves)
            {
                string path = e == null ? null : Full(e.Path);
                if (path == null || !e.Manual || !IsBackupName(e.Name) || !IsBackupFileName(Path.GetFileName(path))) continue;
                if (!string.Equals(Full(Path.GetDirectoryName(path)), dir, StringComparison.OrdinalIgnoreCase)) continue;
                if (best == null || e.Time > best.Time) best = e;
            }
            return best;
        }

        /// <summary>How long ago, in words: "40 s", "12 min", "3 h", "2 days".</summary>
        public static string Ago(TimeSpan span)
        {
            double s = Math.Max(0, span.TotalSeconds);
            if (s < 90) return (int)s + " s";
            if (s < 5400) return (int)Math.Round(s / 60) + " min";
            if (s < 172800) return (int)Math.Round(s / 3600) + " h";
            return (int)Math.Round(s / 86400) + " days";
        }

        /// <summary>One line for the window and the log: which backup, how old.</summary>
        public static string Describe(CoopSaveRules.Entry e, DateTime now)
        {
            if (e == null) return "none";
            return "'" + e.Name + "' (" + Path.GetFileName(e.Path) + ", " + Ago(now - e.Time) + " old)";
        }

        /// <summary>
        /// The test bot's "backup-list" conditions, for "retry": no argument is always fine; "&lt;n&gt;" at least n backups; "max &lt;n&gt;" at most n
        /// rolling ones; a word (chapter, boss, kingdom, rolling) at least one backup of that kind. Null when met, else why not.
        /// </summary>
        public static string ListWhy(string[] args, IList<CoopSaveRules.Entry> backups)
        {
            if (args == null || args.Length == 0) return null;
            int n;
            if (args[0] == "max")
            {
                if (args.Length < 2 || !int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out n) || n < 0) return "backup-list max <n>";
                int rolling = backups.Count(e => KindOf(e.Name) == Kind.Rolling);
                return rolling <= n ? null : rolling + " rolling backups, more than " + n;
            }
            if (int.TryParse(args[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                return backups.Count >= n ? null : backups.Count + " backups, fewer than " + n;
            string word = args[0].ToLowerInvariant();
            if (!Words.Concat(new[] { "boss", "kingdom" }).Any(x => x.StartsWith(word, StringComparison.Ordinal) || word.StartsWith(x, StringComparison.Ordinal))) return "backup-list [<n>|max <n>|rolling|chapter|boss|kingdom]";
            return backups.Any(e => e.Name != null && e.Name.ToLowerInvariant().Contains(word)) ? null : "no " + word + " backup yet";
        }

        /// <summary>Note a file as made by this mod (the ledger is also read by <see cref="ToRemove"/>).</summary>
        public static void NoteMade(string ledger, string savePath) { Solobackup.NoteMade(ledger, savePath); }

        /// <summary>
        /// Review 2026-12-08 (low on 660): the ledger kept every backup ever made. The ledger's lines without those just
        /// removed by the tidy-up and those whose file is gone (deleted by the player or the game). Order kept; a line
        /// whose existence cannot be checked is kept.
        /// </summary>
        public static List<string> PrunedLedger(IEnumerable<string> lines, ICollection<string> removedNow, Func<string, bool> exists)
        {
            var removed = new HashSet<string>(removedNow ?? new string[0], StringComparer.OrdinalIgnoreCase);
            var kept = new List<string>();
            foreach (string l in lines ?? new string[0])
            {
                if (string.IsNullOrEmpty(l) || removed.Contains(l)) continue;
                bool there = true;
                try { there = exists == null || exists(l); } catch (Exception) { }
                if (there) kept.Add(l);
            }
            return kept;
        }

        /// <summary>Rewrites the ledger file without removed or missing files (<see cref="PrunedLedger"/>); writes only when a line went. Returns how many went.</summary>
        public static int PruneLedger(string ledger, ICollection<string> removedNow, Func<string, bool> exists)
        {
            if (string.IsNullOrEmpty(ledger)) return 0;
            List<string> lines = CoopSaveRules.ReadMade(ledger);
            List<string> kept = PrunedLedger(lines, removedNow, exists);
            if (kept.Count == lines.Count) return 0;
            SafeFile.Write(ledger, kept.Count == 0 ? "" : string.Join("\n", kept.ToArray()) + "\n");   // #395: a failed write keeps the previous list
            return lines.Count - kept.Count;
        }

        // ---------------------------------------------------------------- when

        /// <summary>What the game shows at one look; the session fills it every second or so.</summary>
        public struct Frame
        {
            public double Now;
            public bool InGame, Quiet, StoryBusy;
            public int Chapter, KingdomDay;
            public string Area;
        }

        /// <summary>
        /// Decides when a backup is made. Free of the game: the session gives it a <see cref="Frame"/> and it answers with the kind to
        /// start now, or null. A moment that happened (chapter, boss area, kingdom day) waits until the game can save, at most
        /// <see cref="PendingSeconds"/>. At most one backup per <see cref="MinGapSeconds"/>. First sight of a chapter, area or day
        /// is a baseline, never a moment (a loaded save does not count as "entered").
        /// </summary>
        public sealed class Planner
        {
            sealed class Moment { public Kind Kind; public string Key; public double Since; }

            public double RollingEvery = RollingSeconds;
            public bool RollingOn = true;
            /// <summary>Extra boss-area parts (autobackup-areas.txt).</summary>
            public IList<string> ExtraBossParts = new List<string>();
            /// <summary>Lines the session writes to the log: why a moment was dropped.</summary>
            public readonly List<string> Notes = new List<string>();

            readonly List<Moment> _pending = new List<Moment>();
            readonly HashSet<string> _fired = new HashSet<string>(StringComparer.Ordinal);
            double _last = double.NaN, _lastPin = double.NegativeInfinity;
            int _chapter = -1;
            string _area = "";
            bool _wasBusy, _pinWanted;

            /// <summary>Time of the last backup the planner started (NaN: none yet).</summary>
            public double LastAt { get { return _last; } }
            public int PendingCount { get { return _pending.Count; } }

            /// <summary>Forget everything seen (a new hosting session or a loaded save).</summary>
            public void Reset()
            {
                _pending.Clear(); _fired.Clear(); Notes.Clear();
                _last = double.NaN; _lastPin = double.NegativeInfinity; _chapter = -1; _area = ""; _wasBusy = false; _pinWanted = false;
            }

            /// <summary>True once after a conversation or cutscene began (and not too soon after the last such ask): the newest backup should be pinned.</summary>
            public bool TakePinWanted() { bool w = _pinWanted; _pinWanted = false; return w; }

            void Add(Kind kind, string key, double now)
            {
                if (_pending.Any(m => m.Kind == kind && m.Key == key)) return;
                _pending.Add(new Moment { Kind = kind, Key = key, Since = now });
            }

            /// <summary>Note what the game shows now. Returns the kind to start a backup for, or null.</summary>
            public Kind? Poll(Frame f)
            {
                if (!f.InGame) { _wasBusy = false; return null; }   // a loading screen: edges are looked at again when the game is back
                if (double.IsNaN(_last)) _last = f.Now;   // hosting started: the rolling clock runs from here

                // What happened since the last look.
                if (f.Chapter > 0)
                {
                    if (_chapter > 0 && f.Chapter > _chapter) Add(Kind.Chapter, "ch" + f.Chapter, f.Now);
                    _chapter = f.Chapter;
                }
                string area = f.Area ?? "";
                if (area.Length > 0)
                {
                    if (_area.Length > 0 && area != _area && BossArea(area, ExtraBossParts)) Add(Kind.Boss, area, f.Now);
                    _area = area;
                }
                string key = KingdomKey(f.KingdomDay);
                if (key != null && _fired.Add(key)) Add(Kind.Kingdom, key, f.Now);
                if (f.StoryBusy && !_wasBusy && f.Now - _lastPin >= PinGapSeconds) { _lastPin = f.Now; _pinWanted = true; }
                _wasBusy = f.StoryBusy;

                for (int i = _pending.Count - 1; i >= 0; i--)
                    if (f.Now - _pending[i].Since > PendingSeconds)
                    {
                        Notes.Add("no quiet moment for the " + Label(_pending[i].Kind) + " backup (" + _pending[i].Key + ") within " + (int)PendingSeconds + " s; dropped");
                        _pending.RemoveAt(i);
                    }

                if (!f.Quiet || f.Now - _last < MinGapSeconds) return null;
                if (_pending.Count > 0)
                {
                    Moment next = _pending.OrderBy(m => (int)m.Kind == 0 ? 9 : (int)m.Kind).ThenBy(m => m.Since).First();   // chapter, boss, kingdom
                    return next.Kind;
                }
                if (RollingOn && f.Now - _last >= RollingEvery) return Kind.Rolling;
                return null;
            }

            /// <summary>The game started the backup the last Poll asked for.</summary>
            public void Started(Kind kind, double now)
            {
                _last = now;
                int at = _pending.FindIndex(m => m.Kind == kind);
                if (at >= 0) _pending.RemoveAt(at);
            }
        }
    }
}

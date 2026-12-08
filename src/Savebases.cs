// Risk sweep F, finding U2: save bases as a set, not one value per player. Game-free.
// With 3-4 players the host hands saves to one player at a time (a resync, a story repair, a refused level-up), so the
// joined copies come to keep different earlier saves. With one kept copy each, the next hand-over to everyone found no
// save all of them keep and sent the whole file to all. Now each joined copy keeps its last few host saves (Keep) and
// says all their SHA-256s ("savedelta.have" value "shas", newest first; "sha" stays the newest for older builds), and
// the host builds the parts against the newest save every recipient keeps. The whole file goes only when there is none.
//
// On disk (the joined copy's session folder): the newest kept save under its usual name (Session.SaveBaseFile), the
// older ones as "kept-host-save-<sha256 hex>.bin". Each new save pushes the list; files beyond Keep, and any file of
// that pattern not in the list (a crash between two steps), are removed then, and all of them when the session ends.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KingmakerCoop
{
    public static class Savebases
    {
        /// <summary>Host saves a joined copy keeps (the newest and two before it): a player who was sent one or two saves
        /// of their own since the last hand-over to everyone still keeps the save the others keep.</summary>
        public const int Keep = 3;
        /// <summary>The most SHAs the host reads from one "have" (a later build may keep more; the host uses the newest).</summary>
        public const int MaxReported = 8;
        public const string ShasKey = "shas", ShaKey = "sha";
        const string OlderPrefix = "kept-host-save-", OlderSuffix = ".bin";

        /// <summary>The "have" values for the kept saves, newest first (none: "sha" is "", which takes back an earlier "have").</summary>
        public static Dictionary<string, string> HaveValues(IList<byte[]> shas)
        {
            var hex = (shas ?? new List<byte[]>()).Where(s => s != null && s.Length == SaveDelta.HashBytes).Select(SaveDelta.Hex).ToList();
            var v = new Dictionary<string, string> { { ShaKey, hex.Count > 0 ? hex[0] : "" } };
            if (hex.Count > 1) v[ShasKey] = string.Join(",", hex.ToArray());
            return v;
        }

        /// <summary>Host: the SHAs a "have" names, newest first, without repeats; an older build sends only "sha".</summary>
        public static List<string> ParseHave(Dictionary<string, string> v)
        {
            var list = new List<string>();
            if (v == null) return list;
            string s;
            IEnumerable<string> raw = v.TryGetValue(ShasKey, out s) && !string.IsNullOrEmpty(s) ? s.Split(',')
                : v.TryGetValue(ShaKey, out s) && !string.IsNullOrEmpty(s) ? new[] { s } : new string[0];
            foreach (string r in raw)
            {
                string h = (r ?? "").Trim().ToLowerInvariant();
                if (h.Length != SaveDelta.HashBytes * 2 || !h.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')) || list.Contains(h)) continue;
                list.Add(h);
                if (list.Count >= MaxReported) break;
            }
            return list;
        }

        /// <summary>Host: the newest base (largest <paramref name="order"/>) that every recipient's set holds, by
        /// <paramref name="key"/>; default when there is none or a set is empty. The item comes from the first set.</summary>
        public static T NewestCommon<T>(IList<List<T>> sets, Func<T, string> key, Func<T, long> order) where T : class
        {
            if (sets == null || sets.Count == 0 || sets.Any(s => s == null || s.Count == 0)) return null;
            T best = null;
            foreach (T c in sets[0])
            {
                string k = key(c);
                if (!sets.Skip(1).All(s => s.Any(x => key(x) == k))) continue;
                if (best == null || order(c) > order(best)) best = c;
            }
            return best;
        }

        /// <summary>Host: a save is going to a player who keeps <paramref name="confirmed"/>: the joined copy will drop
        /// its oldest kept save to make room, so only the newest Keep-1 still count until it says again.</summary>
        public static List<T> BeforePush<T>(List<T> confirmed, Func<T, long> order)
        {
            if (confirmed == null) return null;
            return confirmed.OrderByDescending(order).Take(Keep - 1).ToList();
        }

        /// <summary>Where a kept save is: the newest under <paramref name="newestName"/>, older ones by their hash.</summary>
        public static string PathOf(string folder, string newestName, IList<byte[]> shas, int index)
        {
            return index == 0 ? Path.Combine(folder, newestName) : Path.Combine(folder, OlderPrefix + SaveDelta.Hex(shas[index]) + OlderSuffix);
        }

        /// <summary>Joined copy: the kept save a payload was built against (by its base hash), or null.</summary>
        public static string Find(string folder, string newestName, IList<byte[]> shas, byte[] baseSha, out byte[] sha)
        {
            sha = null;
            if (string.IsNullOrEmpty(folder) || shas == null || baseSha == null) return null;
            for (int i = 0; i < shas.Count; i++)
                if (shas[i] != null && shas[i].SequenceEqual(baseSha)) { sha = shas[i]; return PathOf(folder, newestName, shas, i); }
            return null;
        }

        /// <summary>The base hash at the head of a parts file (null when it is not one or cannot be read).</summary>
        public static byte[] PartsBaseOfFile(string path)
        {
            try
            {
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 128))
                {
                    var head = new byte[SaveDelta.Magic.Length + SaveDelta.HashBytes];
                    int got = 0;
                    while (got < head.Length) { int r = f.Read(head, got, head.Length - got); if (r <= 0) return null; got += r; }
                    return SaveDelta.PartsBase(head);
                }
            }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// Joined copy, any thread: keep <paramref name="bytes"/> (hash <paramref name="sha"/>) as the newest save. The one
        /// that was newest moves to its hash name, a kept save with the same hash is not kept twice, saves beyond Keep and
        /// stray files of the pattern are removed. Returns the kept hashes, newest first. Throws when the new save could
        /// not be written; the caller then removes them all.
        /// </summary>
        public static List<byte[]> Push(string folder, string newestName, byte[] bytes, byte[] sha, IList<byte[]> had)
        {
            had = had ?? new List<byte[]>();
            Directory.CreateDirectory(folder);
            string newest = Path.Combine(folder, newestName);
            File.WriteAllBytes(newest + ".tmp", bytes);
            var kept = new List<byte[]> { sha };
            if (had.Count > 0 && had[0] != null && File.Exists(newest))
            {
                if (had[0].SequenceEqual(sha)) File.Delete(newest);
                else
                {
                    string older = Path.Combine(folder, OlderPrefix + SaveDelta.Hex(had[0]) + OlderSuffix);
                    if (File.Exists(older)) File.Delete(older);
                    File.Move(newest, older);
                    kept.Add(had[0]);
                }
            }
            else if (File.Exists(newest)) File.Delete(newest);   // a newest file whose hash is not known: not kept
            for (int i = 1; i < had.Count; i++)
                if (had[i] != null && kept.Count < Keep && !kept.Any(k => k.SequenceEqual(had[i])) && File.Exists(Path.Combine(folder, OlderPrefix + SaveDelta.Hex(had[i]) + OlderSuffix)))
                    kept.Add(had[i]);
            File.Move(newest + ".tmp", newest);
            RemoveStray(folder, kept);
            return kept;
        }

        /// <summary>Removes every older kept save not named in <paramref name="kept"/> (index 0, the newest, has its own name).</summary>
        static void RemoveStray(string folder, IList<byte[]> kept)
        {
            var keep = new HashSet<string>(kept.Skip(1).Select(k => OlderPrefix + SaveDelta.Hex(k) + OlderSuffix));
            foreach (string f in Directory.GetFiles(folder, OlderPrefix + "*" + OlderSuffix))
            {
                if (keep.Contains(Path.GetFileName(f))) continue;
                try { File.Delete(f); } catch (Exception) { }
            }
        }

        /// <summary>Joined copy: every kept save's file (the newest, its .tmp, the older ones); for removing them all.</summary>
        public static List<string> AllFiles(string folder, string newestName)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(folder)) return list;
            string newest = Path.Combine(folder, newestName);
            list.Add(newest); list.Add(newest + ".tmp");
            try { if (Directory.Exists(folder)) list.AddRange(Directory.GetFiles(folder, OlderPrefix + "*" + OlderSuffix)); } catch (Exception) { }
            return list;
        }
    }
}

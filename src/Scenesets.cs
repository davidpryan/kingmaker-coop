using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The scene-set hooks (src/Game/GameBridge.Scenesets.cs) belong to the switch "scenesets" (see OwnerPart).</summary>
        static readonly OwnerPart ScenesetsOwners = new OwnerPart(FeatureSwitches.SceneSets, "src/Scenesets.cs")
            .Patches("SceneEntryCheckPrefix", "SceneEntryCheckPostfix", "SceneDlcCheckPostfix", "SceneReloadPrefix")
            .Files("GameBridge.Scenesets.cs");
    }

    /// <summary>
    /// Thread "scenesets" (blueprint scan S1, S2, S11 in docs/risks/blueprint-scan-state.md; switch "scenesets"), free of
    /// game types. An area part lists extra scenes (BlueprintAreaPart.m_ChangeableDynamics: units, vendors, objects,
    /// triggers), each with a condition; the loader asks AdditionalDynamicEntry.Check() once per entry when the area loads
    /// and loads the scenes that answer true (2.1.7b IL: SceneLoader.LoadAreaCoroutine, ReloadAreaMechanicsCoroutine,
    /// MatchAreaStaticAndDynamicScenesCoroutine; ChangeableDynamicIsLoaded and the sound banks ask again later). Each copy
    /// answered from its own state: its own DLC (IsDLCEnabled reads this copy's store), its own party at that moment
    /// (CompanionInParty, CurrentPartySize) and its own flags at the moment it loads. A scene one copy loaded and another
    /// did not has units with no twin on the other copy.
    /// <para>
    /// Design (the safer of "host decides" and "warn or block" for up to four players): the host decides, every joined
    /// copy follows, and the host decides DLC scenes from the DLC that every copy in the session has.
    /// </para>
    /// <list type="bullet">
    /// <item>Host: while the loader asks an entry, IsDLCEnabled answers "on" only for a DLC the host has and every joined
    /// copy has said it has (thread "dlcsave" sends each copy's list; a copy whose list has not come yet counts as having
    /// none). So the host never picks a scene that some copy might not be able to load (that every install holds every
    /// DLC's scenes is not known), and the host's own copy shows what all four can show. Nothing else that reads DLC
    /// changes (items, kingdom, level-up).</item>
    /// <item>Host: after a load, it sends the area's extra scenes it loaded and the ones it did not (topic "scenes.set"),
    /// on a change, when the number of players changes and every <see cref="ResendSeconds"/>.</item>
    /// <item>Joined copy: while its loader asks an entry of the host's current area, the answer is the host's. One
    /// exception: the host's "on" for a scene whose condition asked about a DLC this copy lacks and that this copy's own
    /// answer is "off" for: such a scene is left out (it may not load here) and said once. Before the host's list for
    /// that area has come, the copy answers itself with the same DLC rule as the host (the host's common list).</item>
    /// <item>Joined copy: once it has been in the host's area for a while (the usual follow, the host's save after an area
    /// change, comes first) it compares what it loaded with the host's list; a difference that lasts (its own load came
    /// before the host's list) asks for the host's save once per area and list version, at a quiet moment, and the save
    /// is then loaded with the host's list in hand. A difference mended meanwhile drops the ask.</item>
    /// </list>
    /// "warn or block" was not taken: a warning leaves the units differing, and blocking a four-player session on any
    /// DLC or party difference would stop most sessions for content most areas do not have.
    /// </summary>
    public sealed class Scenesets
    {
        public const string Topic = "scenes.set";
        public const double ResendSeconds = 30;
        /// <summary>The bot word and the state-check value.</summary>
        public const string Word = "scenes-print", DigestKey = "info.scenes";
        /// <summary>The bot word that reloads the area's mechanics on one copy (review H3 scenario: tests/scenarios/scene-reload-race.txt).</summary>
        public const string ReloadWord = "scenes-reload";

        /// <summary>The DLC every copy has: the host's, cut down by each joined player's list; a player with no list yet has none.</summary>
        public static List<string> CommonDlc(IEnumerable<string> host, IEnumerable<int> players, IDictionary<int, List<string>> lists)
        {
            var common = new HashSet<string>(host ?? new string[0], StringComparer.Ordinal);
            foreach (int p in players ?? new int[0])
            {
                List<string> theirs;
                if (lists == null || !lists.TryGetValue(p, out theirs) || theirs == null) { common.Clear(); break; }
#if COOP_MUT
                if (Mut.On("scenesets_common_ignores_players")) continue;
#endif
                common.IntersectWith(theirs);
            }
            return common.OrderBy(x => x, StringComparer.Ordinal).ToList();
        }

        /// <summary>
        /// What IsDLCEnabled answers while the loader asks an entry: this copy's own answer, but "off" for a DLC not every
        /// copy has. <paramref name="common"/> null: no rule (no session, or a joined copy with nothing from the host).
        /// </summary>
        public static bool DlcAnswer(string dlc, bool own, ICollection<string> common)
        {
            if (!own || common == null) return own;
            return common.Contains(dlc ?? "");
        }

        /// <summary>A short, stable fingerprint of a scene list ("count:hash"), for "expect-same scenes" and the state check.</summary>
        public static string Fingerprint(IEnumerable<string> scenes)
        {
            List<string> list = Sorted(scenes);
            uint h = 2166136261;
            foreach (string s in list) { foreach (char c in s) { h ^= c; h *= 16777619; } h ^= '|'; h *= 16777619; }
            return list.Count.ToString(CultureInfo.InvariantCulture) + ":" + h.ToString("x8", CultureInfo.InvariantCulture);
        }

        public static List<string> Sorted(IEnumerable<string> scenes)
        {
            return (scenes ?? new string[0]).Where(s => !string.IsNullOrEmpty(s)).Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
        }

        static string Join(IEnumerable<string> list) { return string.Join(",", Sorted(list).ToArray()); }
        static List<string> Split(string s) { return Sorted((s ?? "").Split(',').Select(x => x.Trim())); }

        // ---------------------------------------------------------------- host

        string _sentKey; int _sentPlayers = -1; double _sentAt = -1000;
        public int Sent { get; private set; }
        /// <summary>Rises when the content (area, scenes, DLC list) changes, not on a resend.</summary>
        public int HostVersion { get; private set; }

        /// <summary>Host, once a second: the message to send now, or null.</summary>
        public Dictionary<string, string> HostTick(double now, string area, IEnumerable<string> on, IEnumerable<string> off, IEnumerable<string> commonDlc, int players)
        {
            if (string.IsNullOrEmpty(area)) return null;
            int r = area == _reloadArea ? _reloads : 0;
            string key = area + "|" + Join(on) + "|" + Join(off) + "|" + Join(commonDlc) + "|" + r.ToString(CultureInfo.InvariantCulture);
            bool changed = key != _sentKey;
            if (!changed && players == _sentPlayers && now - _sentAt < ResendSeconds) return null;
            if (changed) HostVersion++;
            _sentKey = key; _sentPlayers = players; _sentAt = now; Sent++;
            return new Dictionary<string, string>
            {
                { "area", area }, { "on", Join(on) }, { "off", Join(off) }, { "dlc", Join(commonDlc) },
                { "v", HostVersion.ToString(CultureInfo.InvariantCulture) }, { "r", r.ToString(CultureInfo.InvariantCulture) },
            };
        }

        string _reloadArea; int _reloads;
        /// <summary>Host: a load-in-place of <paramref name="area"/> starts here (third review pass): the reloads counted in
        /// this area go out with the list as "r", so a joined copy can tell whether the list is from after the reload it
        /// is making (not stale) or before it (stale), whatever the timing.</summary>
        public void HostReload(string area)
        {
            if (string.IsNullOrEmpty(area)) return;
            if (area != _reloadArea) { _reloadArea = area; _reloads = 0; }
            _reloads++;
        }

        // ---------------------------------------------------------------- joined copy

        public bool Known { get; private set; }
        public string HostArea { get; private set; }
        public int Version { get; private set; }
        public int Received { get; private set; }
        HashSet<string> _on = new HashSet<string>(StringComparer.Ordinal), _off = new HashSet<string>(StringComparer.Ordinal);
        List<string> _dlc = new List<string>();
        public IEnumerable<string> HostOn { get { return Sorted(_on); } }
        public IEnumerable<string> HostOff { get { return Sorted(_off); } }
        /// <summary>The DLC every copy has, as the host last said (null before its first message).</summary>
        public List<string> HostDlc { get { return Known ? _dlc : null; } }
        /// <summary>Answers taken from the host / kept this copy's own because of a DLC it lacks / own (no host list for the scene).</summary>
        public int Followed, KeptForDlc, Own, Changed;

        /// <summary>Joined copy: the host's message. False when it cannot be read (nothing changes). now: when it came
        /// (seconds, the bridge's clock), for <see cref="LocalReload"/>.</summary>
        public bool OnMessage(Dictionary<string, string> v, double now = 0)
        {
            string area, ver; int version;
            if (v == null || !v.TryGetValue("area", out area) || string.IsNullOrEmpty(area) || !v.TryGetValue("v", out ver)) return false;
            if (!int.TryParse(ver, NumberStyles.Integer, CultureInfo.InvariantCulture, out version)) return false;
            string on, off, dlc;
            v.TryGetValue("on", out on); v.TryGetValue("off", out off); v.TryGetValue("dlc", out dlc);
            string rs; int r;
            if (!v.TryGetValue("r", out rs) || !int.TryParse(rs, NumberStyles.Integer, CultureInfo.InvariantCulture, out r)) r = -1;
            if (area != HostArea || version != Version || !Known) _versionAt = now;
            if (Stale && (area != HostArea || version != _staleVersion) && (r < 0 || area != _ownArea || r >= _ownReloads)) Stale = false;   // review H3: the newer list has come (after the host's reload too)
            _hostReloads = r;
            HostArea = area; Version = version;
            _on = new HashSet<string>(Split(on), StringComparer.Ordinal);
            _off = new HashSet<string>(Split(off), StringComparer.Ordinal);
            _dlc = Split(dlc);
            Known = true; Received++;
            return true;
        }

        /// <summary>
        /// Joined copy: the answer for one entry the loader asks. own: this copy's answer (with the DLC rule);
        /// askedMissingDlc: its condition asked about a DLC this copy does not have.
        /// </summary>
        public bool Decide(string scene, bool own, bool askedMissingDlc)
        {
            bool result = own;
#if COOP_MUT
            if (Mut.On("scenesets_client_ignores_host")) { Own++; return own; }
#endif
            if (Stale) { Own++; return own; }   // review H3: the host's list predates this copy's reload
            if (Known && scene != null && _on.Contains(scene))
            {
                if (!own && askedMissingDlc) { KeptForDlc++; return false; }
                result = true; Followed++;
            }
            else if (Known && scene != null && _off.Contains(scene)) { result = false; Followed++; }
            else Own++;
            if (result != own) Changed++;
            return result;
        }

        /// <summary>The scenes this copy should have loaded in the host's area, given what it loaded: (missing, extra), or null when they match or the area is not the host's.</summary>
        public string Differs(string area, IEnumerable<string> loadedHere, ICollection<string> leftOutForDlc)
        {
            if (!Known || area != HostArea) return null;
            var here = new HashSet<string>(Sorted(loadedHere), StringComparer.Ordinal);
            var missing = _on.Where(s => !here.Contains(s) && (leftOutForDlc == null || !leftOutForDlc.Contains(s))).OrderBy(s => s, StringComparer.Ordinal).ToList();
            var extra = _off.Where(s => here.Contains(s)).OrderBy(s => s, StringComparer.Ordinal).ToList();
            if (missing.Count == 0 && extra.Count == 0) return null;
            var parts = new List<string>();
            if (missing.Count > 0) parts.Add("the host has " + string.Join(", ", missing.ToArray()) + " and this copy does not");
            if (extra.Count > 0) parts.Add("this copy has " + string.Join(", ", extra.ToArray()) + " and the host does not");
            return string.Join("; ", parts.ToArray());
        }

        // ---------------------------------------------------------------- local reloads (review H3)

        /// <summary>A host list that changed this recently counts as already made after the host's own reload.</summary>
        public const double FreshSeconds = 5;
        /// <summary>How long a stale list holds back the comparison (and so the ask) while a newer one is awaited.</summary>
        public const double StaleWaitSeconds = 60;
        double _versionAt = -1000, _staleSince = -1000;
        int _staleVersion;
        /// <summary>True from a local load or reload in the host's area until a newer host list comes: this copy picks itself.</summary>
        public bool Stale { get; private set; }

        /// <summary>
        /// Joined copy: a load or reload of <paramref name="area"/> starts here (a story step's ReloadMechanic runs on each
        /// copy on its own schedule). When the host's list is for this area and did not change within
        /// <paramref name="fresh"/> s (so it was most likely made before the host's own reload), it is marked stale: the
        /// loader keeps this copy's own picks until a newer list comes, and <see cref="Waiting"/> holds back the comparison.
        /// True when marked.
        /// </summary>
        public bool LocalReload(string area, double now, double fresh = FreshSeconds)
        {
            if (!Known || string.IsNullOrEmpty(area) || area != HostArea) return false;
            Entered(area);
            _ownReloads++;
            if (_hostReloads >= 0) { if (_hostReloads >= _ownReloads) return false; }   // third review pass: the host already reloaded (by count, not by time)
            else if (now - _versionAt < fresh) return false;   // an older host: by time
            Stale = true; _staleVersion = Version; _staleSince = now;
            return true;
        }

        string _ownArea; int _ownReloads, _hostReloads = -1;
        /// <summary>Joined copy: this copy is now in <paramref name="area"/>. Its reload count there starts at the host's
        /// (the reloads the host made before this copy came are not this copy's to wait for).</summary>
        public void Entered(string area)
        {
            if (area == _ownArea) return;
            _ownArea = area;
            _ownReloads = Known && area == HostArea && _hostReloads > 0 ? _hostReloads : 0;
        }

        /// <summary>Joined copy: true while a stale list is waiting for the host's newer one (no comparison, no ask).
        /// A host whose list did not change sends no new version: after <paramref name="wait"/> s the old list counts again.</summary>
        public bool Waiting(double now, double wait = StaleWaitSeconds)
        {
            if (!Stale) return false;
            if (now - _staleSince < wait) return true;
            Stale = false;   // waited long enough: the host's list is its current one
            return false;
        }

        string _askedFor;
        /// <summary>Joined copy: true once per area and host list version: ask for the host's save (bounded: a load that still differs never asks again for the same list).</summary>
        public bool ShouldAsk(string area)
        {
            string key = (area ?? "") + "#" + Version.ToString(CultureInfo.InvariantCulture);
            if (key == _askedFor) return false;
            _askedFor = key;
            return true;
        }

        /// <summary>A new session, or none.</summary>
        public void Reset()
        {
            _sentKey = null; _sentPlayers = -1; _sentAt = -1000; Sent = 0; HostVersion = 0;
            Known = false; HostArea = null; Version = 0; Received = 0;
            _on = new HashSet<string>(StringComparer.Ordinal); _off = new HashSet<string>(StringComparer.Ordinal); _dlc = new List<string>();
            Followed = 0; KeptForDlc = 0; Own = 0; Changed = 0; _askedFor = null;
            Stale = false; _staleVersion = 0; _versionAt = -1000; _staleSince = -1000;
            _reloadArea = null; _reloads = 0; _ownArea = null; _ownReloads = 0; _hostReloads = -1;
        }
    }
}

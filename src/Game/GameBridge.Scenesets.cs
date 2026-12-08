using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: thread "scenesets" (blueprint scan S1, S2, S11; switch "scenesets"; rule and design in
    // src/Scenesets.cs). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // Read in the 2.1.7b IL (nothing here has run in the game):
    //   BlueprintAreaPart.m_ChangeableDynamics (private AdditionalDynamicEntry[]); AdditionalDynamicEntry has public fields
    //   Scene (SceneReference), AdditionalDataBank, Condition (ConditionsChecker) and public bool Check(), which runs
    //   Condition.Check(null) in a try (an exception answers false). Check is called by BlueprintAreaPart.
    //   GetStaticAndActiveDynamicScenes / GetActiveDynamicScenes / GetActiveSoundBankNames (iterators), which
    //   SceneLoader.LoadAreaCoroutine, ReloadAreaMechanicsCoroutine and MatchAreaStaticAndDynamicScenesCoroutine,
    //   Game.AreaLoadingComplete (VisitedAreasData) and the condition ChangeableDynamicIsLoaded use. Nothing saves the
    //   picked set: every load asks again. BlueprintArea.GetParts() lists the parts (the area itself is a part too).
    //   IsDLCEnabled.CheckCondition (protected override) answers BlueprintRoot.Instance.DlcSettings.Get(DLC).Enabled.
    //   SceneReference.SceneName is the Unity scene's name; SceneManager.GetSceneByName(name).isLoaded says whether
    //   it is loaded now (what this copy really has, not what Check would answer now).
    //
    // Hooks (Main.cs, InstallScenesetsHooks): AdditionalDynamicEntry.Check prefix/postfix (the window in which
    // IsDLCEnabled answers by the common DLC rule; the joined copy's answer replaced by the host's) and
    // IsDLCEnabled.CheckCondition postfix.
    //
    // Bot word:
    //   scenes-print [expect-host]   this copy's area, the fingerprint of the extra scenes it has loaded ("scenes <n:hash>",
    //                                for "expect-same scenes"), the lists loaded / not loaded, and what the host sent;
    //                                expect-host (joined copy): fail unless the loaded set is the host's (less the
    //                                scenes left out for a DLC this copy lacks)
    //   scenes-print expect-stale    (joined copy) fail unless the host's list is marked stale here (review H3: this copy
    //                                reloaded after the list was made and picks its own scenes until a newer one comes)
    //   scenes-print expect-no-ask   (joined copy) fail if the host's save was asked for (or is about to be) because of the
    //                                area scenes since the last scenes-reload here
    //   scenes-reload                this copy runs Game.ReloadAreaMechanic(false), as a story step's ReloadMechanic does
    //                                (that the action calls it is a guess, see ScenesetsLocalReload; the bool is a guess: ClearFx)
    public partial class GameBridge
    {
        readonly Scenesets _scenesets = new Scenesets();
        static readonly int TsScenesets = TickSample.Register("scenesets");
        // Host: each joined player's DLC list (thread "dlcsave" message), by player id.
        readonly Dictionary<int, List<string>> _scenesetsDlc = new Dictionary<int, List<string>>();
        // How deep inside AdditionalDynamicEntry.Check the game is (a condition such as ChangeableDynamicIsLoaded asks other
        // entries from inside one); the outermost entry's condition asked about a DLC this copy lacks.
        static int _scenesetsDepth;
        static bool _scenesetsAskedMissing;
        // Joined copy: scenes left out here although the host has them (a DLC this copy lacks).
        readonly HashSet<string> _scenesetsLeftOut = new HashSet<string>(StringComparer.Ordinal);
        readonly QuietAsk _scenesetsAsk = new QuietAsk();
        int _scenesetsBotAskMark;   // bot: saves asked at the last scenes-reload here
        float _scenesetsAt = -100f, _scenesetsAreaSince;
        string _scenesetsArea;
        /// <summary>A joined copy compares its scenes with the host's only after this long in the area: the usual follow
        /// (the host's save after an area change) comes first, and needs no ask of its own.</summary>
        const float ScenesetsSettleSeconds = 15f;
        int _scenesetsLines;

        static bool ScenesetsOn { get { return FeatureSwitches.On(FeatureSwitches.SceneSets); } }

        /// <summary>The DLC rule's list now: host, the DLC every copy has; joined copy, the host's last word; null: no rule.</summary>
        List<string> ScenesetsCommon()
        {
            Session s = Session;
            if (s == null || !ScenesetsOn) return null;
            if (s.Mode == SessionMode.Host)
            {
                if (s.PlayerCount <= 1) return null;
                return Scenesets.CommonDlc(DlcsaveDlcs(), s.Players.Where(p => p.Id != s.LocalId).Select(p => p.Id), _scenesetsDlc);
            }
            if (s.Mode == SessionMode.Client) return _scenesetsCommonCache;
            return null;
        }
        List<string> _scenesetsCommonCache;

        /// <summary>Host, from the "dlcsave" message: a joined player's DLC list.</summary>
        void ScenesetsPlayerDlc(int player, List<string> dlcs)
        {
            _scenesetsDlc[player] = dlcs == null ? new List<string>() : new List<string>(dlcs);
        }

        // ---------------------------------------------------------------- hooks (Main.cs)

        /// <summary>Prefix of AdditionalDynamicEntry.Check: the loader asks one entry.</summary>
        public static void ScenesetsCheckBefore()
        {
            if (_scenesetsDepth++ == 0) _scenesetsAskedMissing = false;
        }

        /// <summary>Postfix of IsDLCEnabled.CheckCondition: inside an entry's check, the common DLC rule.</summary>
        public static void ScenesetsDlcAfter(string dlc, ref bool result)
        {
            if (_scenesetsDepth <= 0) return;
            GameBridge b = Main.Bridge;
            if (b == null) return;
            if (!result) _scenesetsAskedMissing = true;
            List<string> common = b.ScenesetsCommonNow;
            result = Scenesets.DlcAnswer(dlc, result, common);
        }

        List<string> _scenesetsCommonNow;
        float _scenesetsCommonAt = -100f;
        /// <summary>The common list, worked out at most once a frame-ish (a load asks a few hundred entries in a row).</summary>
        List<string> ScenesetsCommonNow
        {
            get
            {
                float now = Time.realtimeSinceStartup;
                if (now - _scenesetsCommonAt > 0.5f) { _scenesetsCommonNow = ScenesetsCommon(); _scenesetsCommonAt = now; }
                return _scenesetsCommonNow;
            }
        }

        /// <summary>Postfix of AdditionalDynamicEntry.Check: a joined copy takes the host's pick.</summary>
        public static void ScenesetsCheckAfter(string scene, ref bool result)
        {
            bool askedMissing = _scenesetsAskedMissing;
            if (_scenesetsDepth > 0) _scenesetsDepth--;
            if (_scenesetsDepth == 0) _scenesetsAskedMissing = false;
            GameBridge b = Main.Bridge;
            if (b == null || b.Session == null || b.Session.Mode != SessionMode.Client || !ScenesetsOn) return;
            // No area test: a scene belongs to one area, and Decide answers only for scenes in the host's lists.
            if (!b._scenesets.Known) return;
            bool own = result;
            int kept = b._scenesets.KeptForDlc;
            result = b._scenesets.Decide(scene, own, askedMissing);
            if (b._scenesets.KeptForDlc != kept && b._scenesetsLeftOut.Add(scene ?? ""))
                b.ScenesetsSay("Co-op: area scenes: the host has scene " + scene + ", which needs a DLC this copy does not have; it is left out here, and units in it will be missing on this copy");
            else if (result != own && b._scenesetsLines < 20)
                b.ScenesetsSay("Co-op: area scenes: " + scene + " is " + (result ? "loaded" : "left out") + " as on the host (this copy alone would have " + (own ? "loaded" : "left out") + " it)");
        }

        /// <summary>
        /// Prefix of Game.ReloadAreaMechanic(bool) and of the story action ReloadMechanic.RunAction (that the action calls
        /// the Game method is a guess: no IL bodies read; both hooks are harmless together). Review H3: the settle clock
        /// restarts, and a host list made before the host's own reload is marked stale (this copy keeps its own picks
        /// until a newer one comes).
        /// </summary>
        public static void ScenesetsLocalReload()
        {
            GameBridge b = Main.Bridge;
            if (b == null || b.Session == null || b.Session.Mode == SessionMode.Offline || !ScenesetsOn) return;
            float now = Time.realtimeSinceStartup;
#if !COOP_STUBS
            string area = null;
            try { area = Game.Instance != null && Game.Instance.CurrentlyLoadedArea != null ? Game.Instance.CurrentlyLoadedArea.name : null; } catch (Exception) { }
            if (b.Session.Mode == SessionMode.Host) { b._scenesets.HostReload(area); return; }   // third review pass: counted, sent with the list
            b._scenesetsAreaSince = now;
            if (b._scenesets.LocalReload(area, now))
                b.ScenesetsSay("Co-op: area scenes: " + area + " reloads here before a new scene list from the host; this copy picks its own scenes until the host's new list comes (at most " + (int)Scenesets.StaleWaitSeconds + " s)");
#endif
        }

        void ScenesetsSay(string text) { _scenesetsLines++; if (_scenesetsLines <= 40) Log(text); }

        // ---------------------------------------------------------------- tick

        void ScenesetsTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline)
            {
                if (_scenesets.Known || _scenesets.Sent > 0) { _scenesets.Reset(); _scenesetsLeftOut.Clear(); _scenesetsCommonCache = null; }
                _scenesetsDlc.Clear();
                return;
            }
            float now = Time.realtimeSinceStartup;
            if (now - _scenesetsAt < 1f) return;
            _scenesetsAt = now;
#if !COOP_STUBS
            if (!ScenesetsOn || !InGame) return;
            if (session.Mode == SessionMode.Host)
            {
                // Drop the lists of players who have left.
                foreach (int gone in _scenesetsDlc.Keys.Where(id => !session.Players.Any(p => p.Id == id)).ToList()) _scenesetsDlc.Remove(gone);
                if (session.PlayerCount <= 1) return;
                List<string> on, off;
                string area = ScenesetsHere(out on, out off);
                Dictionary<string, string> msg = _scenesets.HostTick(now, area, on, off, ScenesetsCommon() ?? new List<string>(), session.PlayerCount);
                if (msg != null) session.SendGame("scenes.set", msg);
                return;
            }
            if (!session.Welcomed || !_scenesets.Known) return;
            List<string> mine, notMine;
            string here = ScenesetsHere(out mine, out notMine);
            if (here != _scenesetsArea) { _scenesetsArea = here; _scenesetsAreaSince = now; }
            _scenesets.Entered(here);
            if (_scenesets.Waiting(now)) return;   // review H3: this copy reloaded after the host's list was made; a newer one is awaited
            string differs = _scenesets.Differs(here, mine, _scenesetsLeftOut);
            if (differs == null) { if (_scenesetsAsk.Pending) _scenesetsAsk.Forget(); return; }   // mended meanwhile (the host's save came)
            if (now - _scenesetsAreaSince < ScenesetsSettleSeconds) return;
            if (_scenesets.ShouldAsk(here))
            {
                Log("Co-op: area scenes differ from the host's in " + here + ": " + differs + "; the host's save will be asked for at the next quiet moment");
                _scenesetsAsk.Want("area scenes in " + here, now);
            }
            int dropped = _scenesetsAsk.Dropped;
            if (_scenesetsAsk.Due(QuietMoment && !Game.Instance.Player.IsInCombat, now))
            {
                Log("Co-op: area scenes: asking for the host's save (" + _scenesetsAsk.Why + ")");
                session.SendResync(false, false, "scenesets");
            }
            else if (_scenesetsAsk.Dropped != dropped) Log("Co-op: area scenes: no quiet moment within " + Hostlist.AskWithinSeconds + " s; the host's save is not asked for (" + _scenesetsAsk.Why + ")");
#endif
        }

        bool ScenesetsMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "scenes.set") return false;   // Scenesets.Topic
            if (Session == null || Session.Mode != SessionMode.Client || fromPlayer != Session.HostId) return true;
            if (!_scenesets.OnMessage(v, Time.realtimeSinceStartup)) { Once("scenesets-bad", "Co-op: the host's area scene list could not be read; this copy picks its own"); return true; }
            _scenesetsCommonCache = _scenesets.HostDlc;
            _scenesetsCommonAt = -100f;
            return true;
        }

        /// <summary>info.scenes: the fingerprint of the extra scenes this copy has loaded (report only).</summary>
        void ScenesetsDigest(Dictionary<string, string> d)
        {
#if !COOP_STUBS
            try
            {
                if (!InGame) return;
                List<string> on, off;
                if (ScenesetsHere(out on, out off) != null) d[Scenesets.DigestKey] = Scenesets.Fingerprint(on);
            }
            catch (Exception) { }
#endif
        }

#if !COOP_STUBS
        static readonly System.Reflection.FieldInfo ScenesetsEntriesField = typeof(Kingmaker.Blueprints.Area.BlueprintAreaPart).GetField("m_ChangeableDynamics", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        /// <summary>The loaded area's name and its extra scenes, split into loaded here and not loaded. Null when no area.</summary>
        string ScenesetsHere(out List<string> on, out List<string> off)
        {
            on = new List<string>(); off = new List<string>();
            Kingmaker.Blueprints.Area.BlueprintArea area = Game.Instance != null ? Game.Instance.CurrentlyLoadedArea : null;
            if (area == null || ScenesetsEntriesField == null) return null;
            var parts = new List<Kingmaker.Blueprints.Area.BlueprintAreaPart> { area };
            try { foreach (var p in area.GetParts()) if (p != null && !parts.Contains(p)) parts.Add(p); } catch (Exception) { }
            foreach (var part in parts)
            {
                var entries = ScenesetsEntriesField.GetValue(part) as Kingmaker.Blueprints.Area.BlueprintAreaPart.AdditionalDynamicEntry[];
                if (entries == null) continue;
                foreach (var e in entries)
                {
                    string name = e != null && e.Scene != null ? e.Scene.SceneName : null;
                    if (string.IsNullOrEmpty(name)) continue;
                    bool loaded = false;
                    try { loaded = UnityEngine.SceneManagement.SceneManager.GetSceneByName(name).isLoaded; } catch (Exception) { }
                    (loaded ? on : off).Add(name);
                }
            }
            List<string> loadedList = Scenesets.Sorted(on);
            on = loadedList;
            off = Scenesets.Sorted(off).Where(x => !loadedList.Contains(x)).ToList();
            return area.name;
        }
#endif

        // ---------------------------------------------------------------- bot

        string ScenesetsBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || !(w[0] == "scenes-print" || w[0] == "scenes-reload")) return null;   // Scenesets.Word, Scenesets.ReloadWord
#if COOP_STUBS
            return "skip: no game";
#else
            if (!InGame) return "fail: not in the game";
            if (w[0] == "scenes-reload")
            {
                Kingmaker.Blueprints.Area.BlueprintArea loaded = Game.Instance.CurrentlyLoadedArea;
                if (loaded == null) return "fail: no area loaded";
                bool staleBefore = _scenesets.Stale;
                _scenesetsBotAskMark = _scenesetsAsk.Asked;
                Game.Instance.ReloadAreaMechanic(false);   // the prefix (SceneReloadPrefix) runs as for a story step
                return "ok: reloading " + loaded.name + "'s mechanics here" + (session != null && session.Mode == SessionMode.Client
                    ? "; host list " + (_scenesets.Known ? _scenesets.HostArea + " v" + _scenesets.Version : "none") + ", stale " + (staleBefore ? "yes" : "no") + " -> " + (_scenesets.Stale ? "yes" : "no")
                    : "");
            }
            List<string> on, off;
            string area = ScenesetsHere(out on, out off);
            if (area == null) return "fail: no area loaded";
            List<string> common = ScenesetsCommon();
            string text = "scenes " + Scenesets.Fingerprint(on) + " area " + area + "; loaded " + on.Count + ": " + (on.Count == 0 ? "none" : string.Join(",", on.ToArray()))
                + "; not loaded " + off.Count + ": " + (off.Count == 0 ? "none" : string.Join(",", off.ToArray()))
                + "; switch " + (ScenesetsOn ? "on" : "off")
                + "; DLC rule " + (common == null ? "none" : common.Count == 0 ? "no DLC scenes" : string.Join(",", common.ToArray()));
            if (session != null && session.Mode == SessionMode.Host)
                text += "; sent " + _scenesets.Sent + " time(s), version " + _scenesets.HostVersion + "; players' DLC lists " + _scenesetsDlc.Count + " of " + Math.Max(0, session.PlayerCount - 1);
            else if (session != null && session.Mode == SessionMode.Client)
                text += _scenesets.Known
                    ? "; host " + _scenesets.HostArea + " v" + _scenesets.Version + " loaded " + Scenesets.Fingerprint(_scenesets.HostOn) + "; answers followed " + _scenesets.Followed + ", changed " + _scenesets.Changed + ", own " + _scenesets.Own
                        + ", left out for DLC " + _scenesets.KeptForDlc + (_scenesetsLeftOut.Count > 0 ? " (" + string.Join(",", _scenesetsLeftOut.OrderBy(x => x, StringComparer.Ordinal).ToArray()) + ")" : "")
                        + "; saves asked " + _scenesetsAsk.Asked + (_scenesetsAsk.Pending ? " (one waiting)" : "")
                        + "; stale " + (_scenesets.Stale ? "yes" : "no")
                    : "; nothing from the host yet";
            if (w.Length > 1 && (w[1] == "expect-stale" || w[1] == "expect-no-ask"))
            {
                if (session == null || session.Mode != SessionMode.Client) return "fail: " + w[1] + " is for a joined copy; " + text;
                if (w[1] == "expect-stale") return (_scenesets.Stale ? "ok: " : "fail: the host's list is not marked stale here; ") + text;
                bool asked = _scenesetsAsk.Asked > _scenesetsBotAskMark || _scenesetsAsk.Pending;
                return (asked ? "fail: the host's save was asked for because of the area scenes; " : "ok: ") + text;
            }
            if (w.Length > 1 && w[1] == "expect-host")
            {
                if (session == null || session.Mode != SessionMode.Client) return "fail: expect-host is for a joined copy; " + text;
                if (!_scenesets.Known) return "fail: nothing from the host yet; " + text;
                if (_scenesets.HostArea != area) return "fail: the host's list is for " + _scenesets.HostArea + "; " + text;
                string differs = _scenesets.Differs(area, on, _scenesetsLeftOut);
                return differs == null ? "ok: " + text : "fail: " + differs + "; " + text;
            }
            return "ok: " + text;
#endif
        }
    }
}

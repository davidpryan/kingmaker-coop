using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The cutscene step hooks (src/Game/GameBridge.Scenestep.cs) belong to the switch "scenesteps" (see OwnerPart).</summary>
        static readonly OwnerPart ScenestepOwners = new OwnerPart(FeatureSwitches.SceneSteps, "src/Scenestep.cs")
            .Patches("SceneNextPrefix", "SceneNextPostfix", "SceneGateActivatePrefix", "SceneGateActivatePostfix",
                "SceneGatePickPrefix", "SceneGatePickPostfix")
            .Files("GameBridge.Scenestep.cs");
    }

    /// <summary>
    /// Thread "scenestep" (game-data scan row 2; switch "scenesteps"), free of game types. A cutscene is a graph of
    /// gates; a gate starts tracks; a track runs its commands one after another (2.1.7b IL, CutscenePlayerData.TrackData
    /// .Tick: when the current command is done, StartNextCommand moves CommandIndex on by one and runs the next; past
    /// the last one the track signals its end gate). Every copy plays its own: CommandDelay can wait a random time
    /// (Random.Range(Time, MaxTime) in OnRun), CommandUnitPlayCutsceneAnimation can loop for a random time, a gate in
    /// FirstTrack or RandomTrack mode keeps one of its tracks (Random.Range in GateData.StopExtraTracksOnStart) and
    /// stops the others, and moves and animations end at each copy's own frame. So a CommandAction (any game action:
    /// spawn, flag, fight) ran at each copy's own moment, or on one branch here and another there.
    /// <para>
    /// With the switch on, the host drives: it sends each track's progress ("scene.step": the host's cutscene id, the
    /// gate, the track, the gate's activation number, the command index reached, the random value the command took,
    /// and "skipped" when a gate's pick stopped the track). A joined copy matches its own cutscene to the host's (by
    /// the host's id when it came in the host's save, else the oldest unmatched one of the same blueprint) and starts
    /// a track's next command only once the host's track has reached it (<see cref="Next"/>): it holds there
    /// meanwhile, takes the host's random value for the command it starts, skips the tracks the host's gate skipped,
    /// and ends a track only after the host's ended (so gates open in the host's order). It lets go and plays on by
    /// itself, saying why once, when the host never started the cutscene (<see cref="MatchWaitSeconds"/>), when the
    /// host finished it, when the host's build or switch sends no steps, or when the host has made no step in it for
    /// <see cref="QuietSeconds"/> (not counting time in a conversation, which the host leads anyway).
    /// </para>
    /// Background cutscenes and repeating tracks (idle loops) are left alone. One object per session; both roles use
    /// the gate activation count (<see cref="Activated"/>).
    /// </summary>
    public sealed class Scenestep
    {
        public const string Topic = "scene.step";
        /// <summary>Joined copy: how long a cutscene that started here waits for the host to start the same one.</summary>
        public const double MatchWaitSeconds = 10;
        /// <summary>Joined copy: a held track lets go after the host made no step in its cutscene for this long.</summary>
        public const double QuietSeconds = 60;
        /// <summary>The host's cutscenes are kept this long after they ended (a late match learns it is over).</summary>
        public const double KeepSeconds = 120;
        /// <summary>
        /// A cutscene not heard of (host) or not looked at (here) for this long is forgotten. Long, because a track can
        /// wait minutes (a conversation inside a cutscene) and its activation numbers must survive; ends normally come
        /// as messages and hooks, this only catches cutscenes that went with their area.
        /// </summary>
        public const double IdleKeepSeconds = 1800;
        /// <summary>At most this many cutscenes are kept on each side (the host's: ended ones first out; here: least recently seen).</summary>
        public const int MaxScenes = 64, MaxLocal = 256;

        public enum Verdict
        {
            /// <summary>Start the next command (or end the track): the host is there.</summary>
            Go,
            /// <summary>Wait this frame: the host has not got there yet.</summary>
            Hold,
            /// <summary>The host's gate stopped this track: stop it here the way the game does.</summary>
            Skip,
            /// <summary>Not driven by the host (any more): play on as the game would.</summary>
            Free
        }

        sealed class Progress { public int Index = -1; public bool Skipped; public readonly Dictionary<int, string> Values = new Dictionary<int, string>(); }

        sealed class HostScene
        {
            public string Id, Guid, Name, Local;
            public bool Steps, Ended, Announced;
            public double Started, LastMove, EndedAt;
            public readonly Dictionary<string, Progress> Tracks = new Dictionary<string, Progress>();   // gate|track|pass
            public readonly Dictionary<string, int> LatestPass = new Dictionary<string, int>();         // gate|track
        }

        sealed class LocalScene
        {
            public string Id, Guid, Host, FreeWhy;
            public bool Restored, Free;
            public double Started, LastSeen, DialogAt;
            public readonly Dictionary<string, int> Passes = new Dictionary<string, int>();   // gate|track -> activations here
        }

        readonly Dictionary<string, HostScene> _host = new Dictionary<string, HostScene>();
        readonly Dictionary<string, LocalScene> _local = new Dictionary<string, LocalScene>();
        readonly Dictionary<string, double> _holdSince = new Dictionary<string, double>();   // local|gate|track|pass|next
        readonly List<string> _said = new List<string>();

        // ---------------------------------------------------------------- counters (bot "cutscene-steps", report)
        public int Matched, Unmatched, Holds, Goes, Skips, ValuesUsed, Freed, StepsHeard, StepsSent;
        public double LongestHold;
        public string LastFree = "", LastMatch = "";

        /// <summary>Lines to log once each (the bridge takes them).</summary>
        public List<string> TakeSaid() { var l = new List<string>(_said); _said.Clear(); return l; }
        void Say(string line) { if (_said.Count < 50) _said.Add(line); }

        public void Reset()
        {
            _host.Clear(); _local.Clear(); _holdSince.Clear(); _said.Clear();
            ResetCounters();
        }

        /// <summary>Only the counters (bot "cutscene-steps reset", between two rounds of a scenario).</summary>
        public void ResetCounters()
        {
            Matched = Unmatched = Holds = Goes = Skips = ValuesUsed = Freed = StepsHeard = StepsSent = 0;
            LongestHold = 0; LastFree = ""; LastMatch = "";
        }

        static string TrackKey(string gate, int track) { return (gate ?? "") + "|" + track.ToString(CultureInfo.InvariantCulture); }
        static string PassKey(string gate, int track, int pass) { return TrackKey(gate, track) + "|" + pass.ToString(CultureInfo.InvariantCulture); }

        // ================================================================ both roles: gate activations

        LocalScene LocalOf(string id, string guid, double now, bool startedHere)
        {
            LocalScene l;
            if (id == null) return null;
            if (!_local.TryGetValue(id, out l))
            {
                // Not seen starting here: it came in a save (the host's, or this copy's own).
                l = new LocalScene { Id = id, Guid = guid, Restored = !startedHere, Started = now, LastSeen = now };
                _local[id] = l;
            }
            l.LastSeen = now;
            if (l.Guid == null) l.Guid = guid;
            return l;
        }

        /// <summary>A cutscene started on this copy (CutscenePlayerData.Start; any role).</summary>
        public void LocalStarted(string id, string guid, double now)
        {
            if (id == null) return;
            LocalScene old;
            // Start opens the cutscene's first gate before its postfix says so: keep what that counted a moment ago.
            if (_local.TryGetValue(id, out old) && old.Host == null && !old.Free && now - old.Started < 1) { old.Restored = false; old.Guid = guid ?? old.Guid; return; }
            if (old != null) LocalEnded(id);   // the same entity starting again: a new run
            _local[id] = new LocalScene { Id = id, Guid = guid, Restored = false, Started = now, LastSeen = now };
        }

        /// <summary>A cutscene ended on this copy.</summary>
        public void LocalEnded(string id)
        {
            LocalScene l;
            if (id == null || !_local.TryGetValue(id, out l)) return;
            if (l.Host != null) { HostScene h; if (_host.TryGetValue(l.Host, out h) && h.Local == id) h.Local = null; }
            _local.Remove(id);
        }

        /// <summary>
        /// A gate opened on this copy (GateData.Activate): each of its tracks starts again from the top, one activation
        /// more. Returns the activation number of each track, in order (the first activation is 1).
        /// </summary>
        public int[] Activated(string sceneId, string guid, string gate, int[] tracks, double now)
        {
            var passes = new int[tracks == null ? 0 : tracks.Length];
            LocalScene l = LocalOf(sceneId, guid, now, true);
            if (l == null) return passes;
            for (int i = 0; i < passes.Length; i++)
            {
                string k = TrackKey(gate, tracks[i]);
                int p;
                if (!l.Passes.TryGetValue(k, out p)) p = l.Restored ? AdoptedPass(l, k) : 0;
                l.Passes[k] = passes[i] = p + 1;
            }
            return passes;
        }

        /// <summary>This copy's activation number of a track (the host: what it sends). A cutscene that came in a save
        /// takes the host's latest for a track it has not seen open here; 0 when nothing is known.</summary>
        public int Pass(string sceneId, string guid, string gate, int track, double now)
        {
            LocalScene l = LocalOf(sceneId, guid, now, false);
            if (l == null) return 0;
            string k = TrackKey(gate, track);
            int p;
            if (l.Passes.TryGetValue(k, out p)) return p;
            p = l.Restored ? AdoptedPass(l, k) : 0;
            if (p > 0) l.Passes[k] = p;
            return p;
        }

        int AdoptedPass(LocalScene l, string trackKey)
        {
            HostScene h = l.Host != null ? Find(l.Host) : null;
            if (h == null && l.Id != null) h = Find(l.Id);
            int p;
            return h != null && h.LatestPass.TryGetValue(trackKey, out p) ? p : 0;
        }

        HostScene Find(string id) { HostScene h; return id != null && _host.TryGetValue(id, out h) ? h : null; }

        // ================================================================ host

        /// <summary>Host: the step message for one track (index: the command reached; Count = the track's end).</summary>
        public static Dictionary<string, string> Step(string sceneId, string gate, int track, int pass, int index, bool skipped, string value)
        {
            var v = new Dictionary<string, string>
            {
                { "s", sceneId ?? "" }, { "g", gate ?? "" },
                { "t", track.ToString(CultureInfo.InvariantCulture) }, { "p", pass.ToString(CultureInfo.InvariantCulture) },
                { "i", index.ToString(CultureInfo.InvariantCulture) }
            };
            if (skipped) v["k"] = "1";
            if (!string.IsNullOrEmpty(value)) v["v"] = value;
            return v;
        }

        /// <summary>A random value as sent: the command's kind and the number ("d" CommandDelay's wait, "a" an animation's loop time).</summary>
        public static string Value(string kind, float number) { return kind + ":" + number.ToString("R", CultureInfo.InvariantCulture); }

        /// <summary>Parses <see cref="Value(string,float)"/>; false when it is not of that kind.</summary>
        public static bool ParseValue(string value, string kind, out float number)
        {
            number = 0;
            if (value == null || kind == null || !value.StartsWith(kind + ":", StringComparison.Ordinal)) return false;
            return float.TryParse(value.Substring(kind.Length + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out number) && !float.IsNaN(number) && !float.IsInfinity(number);
        }

        // ================================================================ joined copy: what the host says

        HostScene HostEntry(string id, double now)
        {
            HostScene h;
            if (!_host.TryGetValue(id, out h)) { h = new HostScene { Id = id, Started = now, LastMove = now }; _host[id] = h; Trim(); }
            return h;
        }

        /// <summary>"cutscene.start" from the host: its id, blueprint, name, and whether it sends steps.</summary>
        public void HostStarted(string id, string guid, string name, bool steps, double now)
        {
            if (string.IsNullOrEmpty(id)) return;
            HostScene h = HostEntry(id, now);
            h.Guid = guid; h.Name = name; h.Steps = steps; h.Announced = true;
            h.Started = now; h.LastMove = now; h.Ended = false;
        }

        /// <summary>"cutscene.end" from the host.</summary>
        public void HostEnded(string id, double now)
        {
            HostScene h = Find(id);
            if (h == null) return;
            h.Ended = true; h.EndedAt = now;
        }

        /// <summary>"scene.step" from the host. False when the message is not one.</summary>
        public bool HostStep(Dictionary<string, string> v, double now)
        {
            string s, g, ts, ps, iss;
            int t, p, i;
            if (v == null || !v.TryGetValue("s", out s) || string.IsNullOrEmpty(s) || !v.TryGetValue("g", out g)
                || !v.TryGetValue("t", out ts) || !v.TryGetValue("p", out ps) || !v.TryGetValue("i", out iss)
                || !int.TryParse(ts, NumberStyles.Integer, CultureInfo.InvariantCulture, out t)
                || !int.TryParse(ps, NumberStyles.Integer, CultureInfo.InvariantCulture, out p)
                || !int.TryParse(iss, NumberStyles.Integer, CultureInfo.InvariantCulture, out i)) return false;
            string k, val;
            v.TryGetValue("k", out k);
            v.TryGetValue("v", out val);
            HostScene h = HostEntry(s, now);   // a step can come before the start (the first tick inside Start)
            string key = PassKey(g, t, p);
            Progress pr;
            if (!h.Tracks.TryGetValue(key, out pr)) { pr = new Progress(); h.Tracks[key] = pr; }
            if (i > pr.Index) pr.Index = i;
            if (k == "1") pr.Skipped = true;
            if (!string.IsNullOrEmpty(val)) pr.Values[i] = val;
            string tk = TrackKey(g, t);
            int latest;
            if (!h.LatestPass.TryGetValue(tk, out latest) || p > latest) h.LatestPass[tk] = p;
            h.LastMove = now;
            StepsHeard++;
            return true;
        }

        // ================================================================ joined copy: matching

        /// <summary>
        /// The host's cutscene this copy's one is, or null (not yet). The host's own id when this one came in the host's
        /// save; else the oldest host cutscene of the same blueprint that no cutscene here has taken (running ones
        /// first).
        /// </summary>
        string Match(LocalScene l)
        {
            if (l.Host != null) return l.Host;
            HostScene best = null;
            HostScene same = Find(l.Id);
            if (same != null && same.Local == null) best = same;
            if (best == null)
                foreach (HostScene h in _host.Values)
                {
                    if (h.Local != null || h.Guid == null || h.Guid != l.Guid) continue;
                    if (best == null || (best.Ended && !h.Ended) || (best.Ended == h.Ended && h.Started < best.Started)) best = h;
                }
            if (best == null) return null;
            best.Local = l.Id; l.Host = best.Id;
            Matched++;
            LastMatch = (best.Name ?? l.Guid) + (best.Id == l.Id ? " (from the host's save)" : "");
            Say("Co-op: cutscene steps: '" + (best.Name ?? l.Guid) + "' here is the host's " + best.Id + (best.Id == l.Id ? " (same entity, from the host's save)" : "") + (best.Steps ? "; its tracks follow the host's" : "; the host sends no steps (another build or the switch is off there): it plays on by itself"));
            return best.Id;
        }

        void Free(LocalScene l, string why)
        {
            if (l.Free) return;
            l.Free = true; l.FreeWhy = why;
            Freed++;
            LastFree = why;
            Say("Co-op: cutscene steps: a cutscene here (" + (l.Guid ?? l.Id) + ") plays on by itself: " + why);
        }

        /// <summary>True while this copy's cutscene is (or may still be) driven by the host: a gate's pick waits for the host's tracks.</summary>
        public bool Driven(string sceneId, string guid, double now)
        {
            LocalScene l = LocalOf(sceneId, guid, now, false);
            if (l == null || l.Free) return false;
            string host = Match(l);
            if (host == null) return now - UnmatchedSince(l) < UnmatchedWait(l);
            HostScene h = Find(host);
            return h != null && h.Steps && !h.Ended;
        }

        /// <summary>The reason this copy's cutscene plays by itself, or null while the host drives it.</summary>
        public string FreeWhy(string sceneId)
        {
            LocalScene l;
            return sceneId != null && _local.TryGetValue(sceneId, out l) && l.Free ? l.FreeWhy : null;
        }

        /// <summary>
        /// Joined copy, a track about to start command <paramref name="next"/> (= its CommandIndex + 1; next &gt;= count
        /// ends the track). Go, Hold, Skip or Free (see <see cref="Verdict"/>). dialogOpen: a conversation is open here,
        /// so the host's silence does not count towards <see cref="QuietSeconds"/>.
        /// </summary>
        public Verdict Next(string sceneId, string guid, string gate, int track, int next, int count, bool dialogOpen, double now)
        {
            LocalScene l = LocalOf(sceneId, guid, now, false);
            if (l == null) return Verdict.Free;
            if (l.Free) return Verdict.Free;
            string hostId = Match(l);
            if (hostId == null)
            {
                if (l.Restored && dialogOpen) l.DialogAt = now;
                if (now - UnmatchedSince(l) < UnmatchedWait(l)) return HoldAt(l, gate, track, 0, next, now);
                Unmatched++;
                Free(l, l.Restored
                    ? "it came in a save and the host made no step in it for " + QuietSeconds + " s (not counting a conversation here)"
                    : "the host did not start the same cutscene within " + MatchWaitSeconds + " s");
                return Verdict.Free;
            }
            HostScene h = Find(hostId);
            if (h == null) { Free(l, "the host's cutscene was forgotten"); return Verdict.Free; }
            if (!h.Steps)
            {
                if (h.Announced) { Free(l, "the host sends no steps (another build, or its switch is off)"); return Verdict.Free; }
                // Steps came before the start message: the host does send them.
            }
            int pass = Pass(sceneId, guid, gate, track, now);
            Progress pr;
            h.Tracks.TryGetValue(PassKey(gate, track, pass), out pr);
            if (pr != null && pr.Skipped && next <= 0) { Release(l, gate, track, pass, next, now); Skips++; return Verdict.Skip; }
            if (pr != null && pr.Index >= next) { Release(l, gate, track, pass, next, now); Goes++; return Verdict.Go; }
            if (h.Ended) { Free(l, "the host finished it before this track got there"); return Verdict.Free; }
            if (dialogOpen) h.LastMove = now;
            if (now - h.LastMove >= QuietSeconds && now - HoldStart(l, gate, track, pass, next, now) >= QuietSeconds)
            {
                Free(l, "the host made no step in it for " + QuietSeconds + " s");
                return Verdict.Free;
            }
            return HoldAt(l, gate, track, pass, next, now);
        }

        // n-edge U3: a cutscene that came in the host's save (a newcomer, a rejoin) had its start message before this
        // copy was there, so it is matched only by the host's next step, which may be a while (a conversation inside the
        // cutscene, a long delay). Such a scene waits as long as a matched one would (QuietSeconds, not counting time
        // with a conversation open here) instead of the 10 s a scene started here gets.
        static double UnmatchedWait(LocalScene l) { return l.Restored ? QuietSeconds : MatchWaitSeconds; }
        static double UnmatchedSince(LocalScene l) { return l.Restored ? Math.Max(l.Started, l.DialogAt) : l.Started; }

        string HoldKey(LocalScene l, string gate, int track, int pass, int next) { return l.Id + "|" + PassKey(gate, track, pass) + "|" + next.ToString(CultureInfo.InvariantCulture); }

        double HoldStart(LocalScene l, string gate, int track, int pass, int next, double now)
        {
            string k = HoldKey(l, gate, track, pass, next);
            double since;
            if (!_holdSince.TryGetValue(k, out since)) { since = now; _holdSince[k] = since; Holds++; }
            return since;
        }

        Verdict HoldAt(LocalScene l, string gate, int track, int pass, int next, double now)
        {
            HoldStart(l, gate, track, pass, next, now);
            return Verdict.Hold;
        }

        void Release(LocalScene l, string gate, int track, int pass, int next, double now)
        {
            string k = HoldKey(l, gate, track, pass, next);
            double since;
            if (_holdSince.TryGetValue(k, out since))
            {
                _holdSince.Remove(k);
                if (now - since > LongestHold) LongestHold = now - since;
            }
        }

        /// <summary>Joined copy: the host's random value for a command this copy has just started (null: none sent).</summary>
        public string HostValue(string sceneId, string gate, int track, int index, double now)
        {
            LocalScene l;
            if (sceneId == null || !_local.TryGetValue(sceneId, out l) || l.Free || l.Host == null) return null;
            HostScene h = Find(l.Host);
            if (h == null) return null;
            Progress pr;
            string val;
            if (!h.Tracks.TryGetValue(PassKey(gate, track, Pass(sceneId, l.Guid, gate, track, now)), out pr) || !pr.Values.TryGetValue(index, out val)) return null;
            ValuesUsed++;
            return val;
        }

        /// <summary>Forgets ended host cutscenes after <see cref="KeepSeconds"/> and local ones not seen for that long.</summary>
        public void Tick(double now)
        {
            List<string> drop = null;
            foreach (HostScene h in _host.Values)
                if ((h.Ended && now - h.EndedAt > KeepSeconds) || (!h.Ended && now - h.LastMove > IdleKeepSeconds)) (drop = drop ?? new List<string>()).Add(h.Id);
            if (drop != null) foreach (string id in drop) _host.Remove(id);
            drop = null;
            foreach (LocalScene l in _local.Values) if (now - l.LastSeen > IdleKeepSeconds) (drop = drop ?? new List<string>()).Add(l.Id);
            if (drop != null) foreach (string id in drop) LocalEnded(id);
            while (_local.Count > MaxLocal)
            {
                LocalScene oldest = null;
                foreach (LocalScene l in _local.Values) if (oldest == null || l.LastSeen < oldest.LastSeen) oldest = l;
                LocalEnded(oldest.Id);
            }
            if (_holdSince.Count > 512) _holdSince.Clear();
        }

        void Trim()
        {
            while (_host.Count > MaxScenes)
            {
                HostScene oldest = null;
                foreach (HostScene h in _host.Values)
                    if (oldest == null || (h.Ended && !oldest.Ended) || (h.Ended == oldest.Ended && h.Started < oldest.Started)) oldest = h;
                if (oldest == null) return;
                _host.Remove(oldest.Id);
            }
        }

        public int HostScenes { get { return _host.Count; } }
        public int LocalScenes { get { return _local.Count; } }

        /// <summary>One line for the log, the report and the bot.</summary>
        public string Summary()
        {
            return "matched " + Matched + ", unmatched " + Unmatched + ", held " + Holds + " (longest " + LongestHold.ToString("0.0", CultureInfo.InvariantCulture) + " s), went " + Goes
                + ", skipped " + Skips + ", host values used " + ValuesUsed + ", played on alone " + Freed + (LastFree != "" ? " (last: " + LastFree + ")" : "")
                + ", steps heard " + StepsHeard + ", sent " + StepsSent;
        }

        /// <summary>
        /// Bot "cutscene-steps [synced]": with "synced", ok once a cutscene here was matched to the host's and went at
        /// least one step at the host's word with none let go; "fail:" while not yet (for retry).
        /// </summary>
        public string BotAnswer(bool synced, bool on, bool client)
        {
            string line = Summary();
            if (!synced) return "ok: " + (on ? "" : "switch off; ") + line;
            if (!on) return "skip: the switch scenesteps is off on this copy";
            if (!client) return "skip: only a joined copy follows the host's steps (" + line + ")";
            if (Freed > 0) return "fail: a cutscene here played on by itself: " + LastFree + " (" + line + ")";
            if (Matched == 0) return "fail: no cutscene here matched to the host's yet (" + line + ")";
            if (Goes == 0) return "fail: matched (" + LastMatch + ") but no step taken at the host's word yet (" + line + ")";
            return "ok: " + LastMatch + ": " + line;
        }
    }
}

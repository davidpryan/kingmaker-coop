using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Game-free test-bot actions that reach switches no scenario could reach before (run C gaps list; the game-typed ones
    /// are in src/Game/GameBridge.Botswitches.cs). Either copy, in or out of a game. Null for any other action.
    ///   disk-free &lt;mb|real&gt;      "diskroom": this copy's free-space reader answers mb until "real" gives the real one back
    ///   disk-notice &lt;text...&gt;    "diskroom": ok when the host's disk notice (host) or the store problem of the host's save
    ///                             (joined copy) contains the text (lower case compared)
    ///   ack-mute on|off           "requestwait": the host does not send req.ack ("handled") for requests it takes
    ///   memory-reset              "partymemory" (host): forget the players who left in this session; the campaign's file
    ///                             is read again at the next tick, as after stopping to host and hosting again
    ///   memory-reset-on-leave     the same, done at the moment the next player leaves (the host's steps wait while a "C rejoin" runs)
    ///   memory-file [n]           ok when the campaign's file names at least n characters for joined players
    ///   standin [host|id|name]    "standin": a joined copy names its stand-in; alone: the stand-ins and the newest line
    ///   standin-line &lt;text...&gt;   ok when the newest stand-in line contains the text (lower case compared)
    ///   activity &lt;code&gt;|off       this copy reports that activity code (levelup, vendor, ...) instead of its real one
    ///                             until "activity off" (holds an exit the way an open level-up window does)
    ///   menu-hold on|off          joined copy: the host's saves are not loaded while on (the newest waits, no Ready
    ///                             is sent), so after "to-menu" the copy stays at the main menu like a long loader;
    ///                             off loads the save that waited, or at the menu with none asks the host for its save
    ///   refused-mark / refused-new [n|none]
    ///                             joined copy: the host's refusals that reached this copy (Session.RefusalsReceived;
    ///                             "refusals-new" counts only refusals made on this copy), since the mark: ok when at
    ///                             least n (default 1) came, or with "none" when not one did; the newest line is shown
    ///   load-pause [text...]      host: the load-pause line, whether the game is paused and how many load pauses were
    ///                             taken; with text: ok when the line contains it (lower case compared)
    ///   notices [n] [text...]     the notice list of the mod window (leave, pause, travel, switches; newest first);
    ///                             with n: ok when at least n recent lines contain the text (lower case compared)
    ///   verb-ask &lt;topic&gt; &lt;member&gt;  "verbgate" (joined copy): sends the host a request of that topic (a verb of src/Verbs.cs)
    ///                             about that party member (name or party index), whoever controls it here, as a copy
    ///                             whose table is behind would; the host's gate answers it
    ///   verb-gate [mark|&lt;topic&gt; &lt;n&gt;]  "verbgate" (host): the requests refused (and only counted) at the gate since the
    ///                             mark, per topic; with a topic: ok when exactly n of it were refused since the mark
    ///   records [mark|&lt;counter&gt; &lt;n&gt;]  "recstream": the record stream's counters since the mark (host: sent, keyframes,
    ///                             asked, behind; joined copy: taken, missing, frame); with a counter: ok when at least n
    ///   records-forget            "recstream" (joined copy): the host's records kept here are forgotten, as if lost
    ///   save-worker [mark|at-least &lt;n&gt;]  "saveworker": saves whose byte work ran on the worker since the mark (host:
    ///                             parts made; joined copy: saves stored); at-least skips when the newest save the host
    ///                             sent was under the worker's 2 MB (nothing for the worker to do)
    ///   save-loads [mark|at-most &lt;n&gt;|at-least &lt;n&gt;]  joined copy: the host's saves loaded here since the mark
    /// "owner-is &lt;unit&gt; H|C" (host) is in TestBot.HostAction, which knows the party's names.
    /// </summary>
    public static class BotSwitches
    {
        static Func<string, long> _realFree;
        static bool _fakeFree;
        static int _refusedMark;

        /// <summary>A player of the session by "host" (-1), id, or part of the name; -2 when nobody matches.</summary>
        public static int FindPlayer(Session session, string what)
        {
            what = (what ?? "").Trim();
            if (what == "host" || what == "H" || what == "-1") return -1;
            int id;
            if (int.TryParse(what, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out id) && session.Players.Any(p => p.Id == id)) return id == Session.HostId ? -1 : id;
            var hit = session.Players.FirstOrDefault(p => p.Name == what) ?? session.Players.FirstOrDefault(p => what != "" && p.Name.IndexOf(what, StringComparison.OrdinalIgnoreCase) >= 0);
            if (hit == null) return -2;
            return hit.Id == Session.HostId ? -1 : hit.Id;
        }

        // Marks of the counting words (verb-gate, records, save-worker, save-loads), per session: the bot's tests run several
        // copies in one process.
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Session, Dictionary<string, int>> _marks = new System.Runtime.CompilerServices.ConditionalWeakTable<Session, Dictionary<string, int>>();

        static int Since(Session session, string key, int now)
        {
            int at;
            return _marks.GetOrCreateValue(session).TryGetValue(key, out at) ? now - at : now;
        }

        static void Mark(Session session, string key, int now) { _marks.GetOrCreateValue(session)[key] = now; }

        static bool Count(string[] w, int at, out int n)
        {
            n = 0;
            return w.Length > at && int.TryParse(w[at], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n) && n >= 0;
        }

        /// <summary>A party member by its party index or (part of) its name, as this copy's party list has it; null when none.</summary>
        public static Net.PartySlot FindMember(Session session, string what)
        {
            what = (what ?? "").Trim();
            if (what == "") return null;
            List<Net.PartySlot> party = session.Party ?? new List<Net.PartySlot>();
            int i;
            if (what.All(char.IsDigit) && int.TryParse(what, out i)) return i >= 0 && i < party.Count ? party[i] : null;
            return party.FirstOrDefault(p => string.Equals(p.Name, what, StringComparison.OrdinalIgnoreCase))
                ?? party.FirstOrDefault(p => p.Name != null && p.Name.IndexOf(what, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        static string VerbAsk(string[] w, Session session)
        {
            if (w.Length < 3) return "fail: verb-ask <topic> <member> (topics: " + string.Join(", ", Verbs.All.Select(v => v.Topic).ToArray()) + ")";
            Verbs.Verb verb = Verbs.Find(w[1]);
            if (verb == null) return "fail: '" + w[1] + "' is not a request about a character (topics: " + string.Join(", ", Verbs.All.Select(v => v.Topic).ToArray()) + ")";
            if (session.Mode != SessionMode.Client) return "fail: verb-ask is for a joined copy (the host's own requests are not checked)";
            string who = string.Join(" ", w, 2, w.Length - 2);
            Net.PartySlot slot = FindMember(session, who);
            if (slot == null || string.IsNullOrEmpty(slot.UnitId)) return "fail: no party member '" + who + "' on this copy";
            // Only the verb's unit field, and for a toggle a blueprint no character has: should a request ever pass the gate,
            // the game's own handler finds nothing to do (and refuses another player's character itself).
            var ask = new Dictionary<string, string> { { verb.UnitField, slot.UnitId } };
            if (verb.Topic == "toggles.set") { ask["guid"] = "coop-test-no-such-toggle"; ask["on"] = "0"; }
            session.SendGame(verb.Topic, ask);
            int controller = session.OwnerOf(slot.UnitId);
            return "ok: asked the host about " + verb.What + " for " + slot.Name + " (" + (controller == session.LocalId ? "this player's own character" : session.PlayerName(controller) + "'s character as this copy sees it") + ")";
        }

        static string VerbGateCounts(string[] w, Session session)
        {
            if (session.Mode != SessionMode.Host) return "skip: only the host checks requests";
            var topics = Verbs.All.Select(v => v.Topic).ToList();
            Func<Dictionary<string, int>, string, int> of = (d, t) => { int n; return d.TryGetValue(t, out n) ? n : 0; };
            if (w.Length == 2 && w[1] == "mark")
            {
                foreach (string t in topics) { Mark(session, "verb.r." + t, of(session.VerbsRefused, t)); Mark(session, "verb.c." + t, of(session.VerbsCounted, t)); }
                return "ok: marked";
            }
            var refused = topics.Select(t => new KeyValuePair<string, int>(t, Since(session, "verb.r." + t, of(session.VerbsRefused, t)))).Where(kv => kv.Value > 0).ToList();
            var counted = topics.Select(t => new KeyValuePair<string, int>(t, Since(session, "verb.c." + t, of(session.VerbsCounted, t)))).Where(kv => kv.Value > 0).ToList();
            string state = "refused " + refused.Sum(kv => kv.Value) + (refused.Count > 0 ? " (" + string.Join(", ", refused.Select(kv => kv.Key + "=" + kv.Value).ToArray()) + ")" : "")
                + ", counted " + counted.Sum(kv => kv.Value) + (counted.Count > 0 ? " (" + string.Join(", ", counted.Select(kv => kv.Key + "=" + kv.Value).ToArray()) + ")" : "")
                + " since the mark; gate " + (FeatureSwitches.On(FeatureSwitches.VerbGate) ? "on" : "off");
            if (w.Length == 1) return "ok: " + state;
            int want;
            if (w.Length != 3 || !topics.Contains(w[1]) || !Count(w, 2, out want)) return "fail: verb-gate [mark|<topic> <n>] (topics: " + string.Join(", ", topics.ToArray()) + ")";
            int got = Since(session, "verb.r." + w[1], of(session.VerbsRefused, w[1])) + Since(session, "verb.c." + w[1], of(session.VerbsCounted, w[1]));
            return (got == want ? "ok: " : "fail: wanted exactly " + want + " " + w[1] + " stopped at the gate, ") + got + "; " + state;
        }

        static string RecordsCounts(string[] w, Session session)
        {
            if (session.Mode == SessionMode.Offline) return "fail: not in a session";
            bool host = session.Mode == SessionMode.Host;
            RecordHost h = session.RecordStream; RecordReplica r = session.RecordReplica;
            var now = host
                ? new Dictionary<string, int> { { "sent", session.RecordMessagesSent }, { "keyframes", h.Keyframes }, { "asked", h.AskedKeyframes }, { "behind", h.BehindKeyframes } }
                : new Dictionary<string, int> { { "taken", session.RecordMessagesTaken }, { "missing", r.Missing } };
            if (w.Length == 2 && w[1] == "mark") { foreach (var kv in now) Mark(session, "rec." + kv.Key, kv.Value); return "ok: marked"; }
            string state = string.Join(", ", now.Select(kv => kv.Key + " " + Since(session, "rec." + kv.Key, kv.Value)).ToArray()) + " since the mark"
                + (host ? "; " + h.Count + " records" : "; at frame " + r.Seq) + "; recstream " + (FeatureSwitches.On(FeatureSwitches.RecStream) ? "on" : "off");
            if (w.Length == 1) return "ok: " + state;
            int want;
            if (w.Length != 3 || !Count(w, 2, out want)) return "fail: records [mark|<counter> <n>]";
            if (!now.ContainsKey(w[1])) return "fail: " + (host ? "the host" : "a joined copy") + " counts " + string.Join(", ", now.Keys.ToArray()) + ", not '" + w[1] + "'";
            int got = Since(session, "rec." + w[1], now[w[1]]);
            return (got >= want ? "ok: " : "fail: wanted at least " + want + " " + w[1] + "; ") + state;
        }

        static string SaveWorkerCounts(string[] w, Session session)
        {
            if (session.Mode == SessionMode.Offline) return "fail: not in a session";
            bool host = session.Mode == SessionMode.Host;
            int done = host ? session.SavePrepsDone : session.StoresDone;
            if (w.Length == 2 && w[1] == "mark") { Mark(session, "worker", done); return "ok: marked"; }
            int since = Since(session, "worker", done);
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            string state = (host ? "parts made on the worker " : "saves stored on the worker ") + since + " since the mark; worker jobs " + session.SaveWorker.Started
                + ", longest " + session.SaveWorker.LongestMs.ToString("0", ci) + " ms" + (host ? "; newest save sent " + (session.LastSaveSentBytes / 1024).ToString(ci) + " KB" : "")
                + "; saveworker " + (FeatureSwitches.On(FeatureSwitches.SaveWorkerSwitch) ? "on" : "off") + ", savedelta " + (FeatureSwitches.On(FeatureSwitches.SaveParts) ? "on" : "off");
            if (w.Length == 1) return "ok: " + state;
            int want;
            if (w.Length != 3 || w[1] != "at-least" || !Count(w, 2, out want)) return "fail: save-worker [mark|at-least <n>]";
            if (since >= want) return "ok: " + state;
            if (host && session.LastSaveSentBytes > 0 && session.LastSaveSentBytes < Session.SaveWorkerMinBytes)
                return "skip: the newest save sent was " + (session.LastSaveSentBytes / 1024).ToString(ci) + " KB, under the worker's " + (Session.SaveWorkerMinBytes / 1024 / 1024) + " MB (planned in the frame): nothing for it to do; " + state;
            return "fail: wanted at least " + want + "; " + state;
        }

        static string SaveLoads(string[] w, Session session)
        {
            if (session.Mode != SessionMode.Client) return "skip: only a joined copy loads the host's saves";
            if (w.Length == 2 && w[1] == "mark") { Mark(session, "loads", session.SavesLoaded); return "ok: marked (" + session.SavesLoaded + " loaded in this session)"; }
            int since = Since(session, "loads", session.SavesLoaded);
            string state = since + " of the host's saves loaded here since the mark";
            if (w.Length == 1) return "ok: " + state;
            int n;
            if (w.Length != 3 || (w[1] != "at-most" && w[1] != "at-least") || !Count(w, 2, out n)) return "fail: save-loads [mark|at-most <n>|at-least <n>]";
            bool ok = w[1] == "at-most" ? since <= n : since >= n;
            return (ok ? "ok: " : "fail: wanted " + w[1] + " " + n + "; ") + state;
        }

        public static string Action(string[] w, Session session)
        {
            if (w == null || w.Length == 0 || session == null) return null;
            switch (w[0])
            {
                case "verb-ask": return VerbAsk(w, session);
                case "verb-gate": return VerbGateCounts(w, session);
                case "records": return RecordsCounts(w, session);
                case "records-forget":
                    if (session.Mode != SessionMode.Client) return "fail: records-forget is for a joined copy";
                    session.BotForgetRecords();
                    return "ok: the host's records kept here are forgotten; the next delta asks for the whole set";
                case "save-worker": return SaveWorkerCounts(w, session);
                case "save-loads": return SaveLoads(w, session);
                case "disk-free":
                {
                    long mb;
                    if (w.Length != 2 || (w[1] != "real" && (!long.TryParse(w[1], out mb) || mb < 0 || mb > 100000000)))
                        return "fail: disk-free <free megabytes|real>";
                    if (w[1] == "real")
                    {
                        if (_fakeFree) { session.FreeMbOf = _realFree; _fakeFree = false; }
                        return "ok: the real free-space reader is back";
                    }
                    long fake = long.Parse(w[1]);
                    if (!_fakeFree) { _realFree = session.FreeMbOf; _fakeFree = true; }
                    session.FreeMbOf = folder => fake;
                    return "ok: this copy reports " + fake + " MB free where saves go until 'disk-free real'";
                }
                case "disk-notice":
                {
                    string want = string.Join(" ", w, 1, w.Length - 1).ToLowerInvariant();
                    string have = session.Mode == SessionMode.Client ? (session.SaveStoreProblem ?? "") : (session.DiskNotice ?? "");
                    if (want.Length == 0) return "ok: " + (have.Length == 0 ? "no notice" : have);
                    return have.ToLowerInvariant().Contains(want) ? "ok: " + have : "fail: wanted '" + want + "' in the notice, it is '" + have + "'";
                }
                case "ack-mute":
                    if (w.Length != 2 || (w[1] != "on" && w[1] != "off")) return "fail: ack-mute on|off";
                    if (session.Mode != SessionMode.Host) return "skip: only the host answers requests";
                    session.BotMuteAcks = w[1] == "on";
                    return "ok: the host " + (session.BotMuteAcks ? "no longer sends" : "sends") + " req.ack";
                case "standin":
                {
                    // thread "standin": "standin <host|player id|name part>" names this joined player's stand-in;
                    // "standin" alone reports the stand-ins (host) or this player's choice and the newest line.
                    if (w.Length == 1)
                        return "ok: " + (session.Mode == SessionMode.Host ? "named " + session.StandinSummary() + ", grants " + session.StandinGrants + ", returned " + session.StandinReturns
                            : "named " + (session.StandinWanted < 0 ? "the host" : session.PlayerName(session.StandinWanted))) + "; line: '" + session.StandinNotice + "'";
                    if (session.Mode != SessionMode.Client) return "skip: a joined player names their stand-in";
                    int to = FindPlayer(session, string.Join(" ", w, 1, w.Length - 1));
                    if (to == -2) return "fail: no player like '" + string.Join(" ", w, 1, w.Length - 1) + "' in the session";
                    string why = session.NameStandin(to);
                    return why == null ? "ok: asked the host to let " + (to < 0 ? "the host" : session.PlayerName(to)) + " play this player's characters while they are away" : "fail: " + why;
                }
                case "standin-line":
                {
                    string want = string.Join(" ", w, 1, w.Length - 1).ToLowerInvariant();
                    return session.StandinNotice.ToLowerInvariant().Contains(want) ? "ok: '" + session.StandinNotice + "'" : "fail: wanted '" + want + "' in the stand-in line, it is '" + session.StandinNotice + "'";
                }
                case "memory-reset":
                    return session.BotMemoryReset();
                case "memory-reset-on-leave":
                    if (session.Mode != SessionMode.Host) return "skip: only the host keeps who controls whom";
                    session.BotForgetOnLeave = true;
                    return "ok: the next player to leave is forgotten by this session; only the campaign's file remembers them";
                case "activity":
                {
                    if (w.Length == 1) return null;   // bare "activity" is the report (src/Game/GameBridge.Activity.cs); full suite 2026-12-09
                    if (w.Length != 2) return "fail: activity <code>|off";
                    string code = w[1] == "off" ? "" : Activity.Clean(w[1]);
                    if (w[1] != "off" && code == "") return "fail: '" + w[1] + "' is not an activity code";
                    session.BotActivity = code;
                    return "ok: " + (code == "" ? "this copy reports its real activity again" : "this copy reports '" + code + "' until 'activity off'")
                        + (FeatureSwitches.On(FeatureSwitches.HostWindows) ? "" : " (switch hostwindows is off: nothing is reported)");
                }
                case "refused-mark":
                    _refusedMark = session.RefusalsReceived;
                    return "ok: the host's refusals received here so far: " + _refusedMark;
                case "refused-new":
                {
                    int added = session.RefusalsReceived - _refusedMark;
                    string last = " (newest: '" + session.LastRefusal + "')";
                    if (w.Length > 1 && w[1] == "none") return (added == 0 ? "ok: " : "fail: wanted none, ") + added + " refusal(s) from the host since refused-mark" + last;
                    int least = 1;
                    if (w.Length > 1 && !int.TryParse(w[1], out least)) return "fail: refused-new [at-least|none]";
                    return (added >= least ? "ok: " : "fail: wanted at least " + least + ", ") + added + " refusal(s) from the host since refused-mark" + last;
                }
                case "load-pause":
                {
                    string line = session.LoadPauseNotice ?? "";
                    string state = "'" + line + "', " + (session.LoadPauseActive ? "load pause active" : "no load pause") + ", pauses taken " + session.LoadPausesTaken;
                    if (w.Length == 1) return "ok: " + state;
                    string want = string.Join(" ", w, 1, w.Length - 1).ToLowerInvariant();
                    return (line.ToLowerInvariant().Contains(want) ? "ok: " : "fail: wanted '" + want + "' in the line; ") + state;
                }
                case "menu-hold":
                    if (w.Length != 2 || (w[1] != "on" && w[1] != "off")) return "fail: menu-hold on|off";
                    if (session.Mode != SessionMode.Client) return "skip: menu-hold is for a joined copy";
                    bool held = session.BotHeldSave != null;
                    session.BotHoldLoad = w[1] == "on";
                    return "ok: " + (session.BotHoldLoad ? "the host's saves wait here until 'menu-hold off'" : held ? "loading the host's save that waited" : "the host's saves load as usual (none waited; a copy out of the game asks the host for its save)");
                case "notices":
                {
                    var lines = session.Notices.Recent(session.Now);
                    string shown = lines.Count == 0 ? "no notice lines" : string.Join(" | ", lines.Select(l => Noticelog.Show(l, session.Now)).ToArray());
                    if (w.Length == 1) return "ok: " + shown;
                    int least;
                    if (!int.TryParse(w[1], out least) || least < 0) return "fail: notices [at-least] [text...]";
                    string want = string.Join(" ", w, 2, w.Length - 2).ToLowerInvariant();
                    int hits = lines.Count(l => l.Text.ToLowerInvariant().Contains(want));
                    return (hits >= least ? "ok: " : "fail: wanted " + least + " line(s) with '" + want + "', ") + hits + " found; " + shown;
                }
                case "memory-file":
                {
                    int least = 1;
                    if (w.Length > 1 && !int.TryParse(w[1], out least)) return "fail: memory-file [at-least]";
                    return session.BotMemoryFile(least);
                }
            }
            return null;
        }
    }
}

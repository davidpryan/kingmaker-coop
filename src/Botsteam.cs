using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    /// <summary>
    /// What the test bot's Steam mode needs from Steam. Implemented in Main.cs over the mod's own Steam path (SteamGlue
    /// and SteamBackend: the same host and join the mod window uses); faked in the tests. No Steam types here.
    /// </summary>
    public interface IBotSteam
    {
        /// <summary>Null when Steam is signed in and the mod can host and join through it; else why not (yet).</summary>
        string Problem { get; }
        /// <summary>This copy's Steam account id (0 when not known).</summary>
        ulong MyId { get; }
        /// <summary>Hosts a lobby through the mod's own Steam path (friends-only, or public with the host asked before each joiner, #278).</summary>
        void Host(Session session, string name, bool publicLobby);
        /// <summary>Joins a lobby through the mod's own Steam join, reconnects included (P2PRejoin, #257).</summary>
        void Join(Session session, string name, ulong lobby);
        /// <summary>The lobby's owner as this copy sees it (0 when it is not a member).</summary>
        ulong LobbyOwner(ulong lobby);
        /// <summary>The lobby's members as this copy sees them (empty when it is not a member).</summary>
        List<ulong> LobbyMembers(ulong lobby);
        /// <summary>A user's "connect" rich presence as Steam reports it now ("" when none); this copy's own id included.</summary>
        string Presence(ulong user);
        /// <summary>The lobby a reconnect would look up for this user (the same call P2PRejoin uses); 0 when none.</summary>
        ulong FriendLobby(ulong user);
        /// <summary>Leaves a lobby at Steam only (the transport is not told), as when Steam takes a host out of its lobby (#293).</summary>
        void LeaveLobby(ulong lobby);
        /// <summary>#327: the lobby a lobby search finds for this host (the same call P2PRejoin.SearchLobby uses); 0 while it
        /// runs or when none is found. A search finds public lobbies only.</summary>
        ulong SearchLobby(ulong host);
    }

    // The test bot's Steam mode. With autotest/steam.txt ("friends" or "public") the host bot opens a Steam lobby through
    // the mod's own Steam path instead of a TCP port, and writes autotest/steam-lobby.txt (run id, lobby, its Steam id,
    // the lobby's kind); the client bot reads that file and joins through the mod's normal Steam join. The roles still
    // come from <run>.hostlock and host.txt in the same autotest folder, so both copies must see ONE folder: with two
    // macOS users, a folder both can write (for example /Users/Shared/kc-autotest, mode 777 without the sticky bit) that
    // each copy's Mods/KingmakerCoop/autotest points to (a symbolic link). Files both copies rewrite (host.txt,
    // steam-lobby.txt) are replaced, not written over, so the other user's file can be replaced in such a folder.
    // Everything here is game- and Steam-free; IBotSteam is the Steam side.
    public partial class TestBot
    {
        /// <summary>The Steam side of the bot's Steam mode; null: the bot can only use TCP (a run with steam.txt then fails).</summary>
        public IBotSteam Steam;

        public const string SteamModeFile = "steam.txt", SteamLobbyFile = "steam-lobby.txt";
        /// <summary>The names the bots join with (the client's can be changed by "set-name").</summary>
        public const string HostBotName = "Host bot", ClientBotName = "Client bot";
        /// <summary>Seconds the host waits for Steam to open its lobby before the run fails.</summary>
        public static float SteamLobbySeconds = 60f;
        /// <summary>Seconds between the client's join attempts in Steam mode (a Steam join takes longer than a TCP one).</summary>
        public static float SteamJoinEverySeconds = 15f;
        /// <summary>"steam-ask-again": seconds between the client's attempts after a refusal.</summary>
        public static float AskAgainEverySeconds = 10f;

        string _steamKind;             // null: TCP; "friends" or "public"; "bad:<text>" when steam.txt says something else
        string _steamJoinedKind;       // client: the kind of lobby this copy last joined through the bot
        string _joinName = ClientBotName;
        bool _steamHostAsked, _steamSaidWaiting;
        ulong _steamWrittenLobby; string _steamWrittenRun;
        float _clientAwayUntil = -1;   // host: the client may be out of the session until then (steam-ask-again, steam-drop-lobby)
        ulong _dropFrom; float _dropAt = -1;
        int _refusedSerial = -1, _refusedRemembered;
        // client: away from the session on purpose
        string _away;                  // null, "drop" (waits for the mod's own reconnect) or "ask" (asks to join again)
        float _awayUntil, _awaySince, _awayLeaveAt = -1, _askNextAt;
        bool _awaySawOut;
        int _askTries;
        string _askName2, _cameBack = "";
        // log lines this copy's game logged (Heard), for log-seen and marker-seen
        readonly object _heardGate = new object();
        readonly Queue<KeyValuePair<long, string>> _heard = new Queue<KeyValuePair<long, string>>();
        long _heardSeq, _heardMark, _heardRunMark;
        public const int HeardKeep = 5000;

        /// <summary>A line this copy's game wrote to its log (already cleaned of names). Any thread.</summary>
        public void Heard(string line)
        {
            if (line == null || !Enabled) return;
            lock (_heardGate)
            {
                _heard.Enqueue(new KeyValuePair<long, string>(++_heardSeq, line));
                while (_heard.Count > HeardKeep) _heard.Dequeue();
            }
        }

        void MarkHeard() { lock (_heardGate) _heardMark = _heardSeq; }

        /// <summary>Needs a scenario's "# needs:" line may name that the bot answers itself, without a radius: "steam [friends|public]".</summary>
        public static readonly string[] BotNeedKinds = { "steam" };

        /// <summary>True for a "# needs:" item the bot answers itself ("steam", "steam friends", "steam public").</summary>
        public static bool IsBotNeed(string need)
        {
            string[] w = (need ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return w.Length >= 1 && w[0] == "steam" && (w.Length == 1 || (w.Length == 2 && (w[1] == "friends" || w[1] == "public")));
        }

        List<string> HeardSince(long mark) { lock (_heardGate) return _heard.Where(kv => kv.Key > mark).Select(kv => kv.Value).ToList(); }

        /// <summary>What autotest/steam.txt asks for: null (no file: TCP), "friends", "public", or "bad:&lt;text&gt;".</summary>
        public static string SteamKindOf(string fileText)
        {
            if (fileText == null) return null;
            string t = fileText.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0 && !l.StartsWith("#")) ?? "";
            t = t.ToLowerInvariant();
            if (t == "" || t == "friends" || t == "friends-only") return "friends";
            if (t == "public") return "public";
            return "bad:" + t;
        }

        /// <summary>The text of autotest/steam-lobby.txt.</summary>
        public static string SteamLobbyText(string run, ulong lobby, ulong host, string kind)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return "run " + run + "\nlobby " + lobby.ToString(inv) + "\nhost " + host.ToString(inv) + "\nkind " + kind + "\nwritten " + DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", inv) + "\n";
        }

        /// <summary>Reads autotest/steam-lobby.txt; false when it is not complete.</summary>
        public static bool ParseSteamLobby(string text, out string run, out ulong lobby, out ulong host, out string kind)
        {
            run = null; lobby = 0; host = 0; kind = null;
            foreach (string raw in (text ?? "").Split('\n'))
            {
                string l = raw.Trim();
                int sp = l.IndexOf(' ');
                if (sp <= 0) continue;
                string k = l.Substring(0, sp), v = l.Substring(sp + 1).Trim();
                if (k == "run") run = v;
                else if (k == "kind") kind = v;
                else if (k == "lobby") ulong.TryParse(v, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out lobby);
                else if (k == "host") ulong.TryParse(v, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out host);
            }
            return !string.IsNullOrEmpty(run) && lobby != 0;
        }

        /// <summary>
        /// Writes a file that both copies may rewrite. In a folder shared by two macOS users the other user's file cannot
        /// be written over (it is rw-r--r--), but it can be replaced when the folder is writable by both and has no
        /// sticky bit: the new text goes to a file of this copy's own, which then takes the old file's place.
        /// </summary>
        public static void SharedWrite(string path, string text)
        {
            string tmp = path + ".new-" + System.Diagnostics.Process.GetCurrentProcess().Id + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            try
            {
                File.WriteAllText(tmp, text);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch (Exception)
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { }
                File.WriteAllText(path, text);   // last try: an ordinary write (throws when that fails too)
            }
        }

        static P2PTransport SteamTransportOf(Session s)
        {
            ITransport t = s.Net;
            for (var lag = t as LagTransport; lag != null; lag = t as LagTransport) t = lag.Inner;
            return t as P2PTransport;
        }

        string SteamProblem() { return Steam == null ? "this build of the bot has no Steam side" : Steam.Problem; }

        /// <summary>At the start of a run: Steam or TCP, and leave a session of the other kind (the roles are decided afresh).</summary>
        void SteamModeForRun()
        {
            string file = Path.Combine(_folder, SteamModeFile);
            string text = null;
            try { if (File.Exists(file)) text = File.ReadAllText(file); } catch (Exception) { text = ""; }
            _steamKind = SteamKindOf(text);
            _steamHostAsked = false; _steamSaidWaiting = false; _steamWrittenLobby = 0; _steamWrittenRun = null;
            _clientAwayUntil = -1; _dropAt = -1; _refusedSerial = -1; _away = null; _awayLeaveAt = -1; _cameBack = ""; _joinName = TableJoinName();
            MarkHeard(); lock (_heardGate) _heardRunMark = _heardSeq;
            if (_session.Mode == SessionMode.Offline || _steamKind == null) return;   // a TCP run keeps the session it finds, as before
            P2PTransport p = SteamTransportOf(_session);
            bool wrong = p == null || (_session.Mode == SessionMode.Host ? _session.AskBeforeLettingIn != (_steamKind == "public") : _steamJoinedKind != _steamKind);
#if COOP_MUT
            if (Mut.On("bot_steam_kind_kept")) wrong = p == null;   // twin: a session of the other lobby kind is kept for the run
#endif
            if (!wrong) return;
            Say("leaving the session: this run uses a Steam lobby (" + _steamKind + ")");
            _session.Stop();
        }

        /// <summary>Host, phase "host", in Steam mode: opens the lobby and writes steam-lobby.txt. False in a TCP run.</summary>
        bool SteamHostPhase(float inPhase)
        {
            if (_steamKind == null) return false;
            if (_steamKind.StartsWith("bad:", StringComparison.Ordinal)) { Say("autotest/" + SteamModeFile + " says '" + _steamKind.Substring(4) + "': write friends or public"); Finish(false); return true; }
            P2PTransport p = SteamTransportOf(_session);
            if (_session.Mode == SessionMode.Host && p != null && p.LobbyReady)
            {
                SteamLobbyKeep();
                Say("hosting through Steam (" + _steamKind + " lobby " + P2PTransport.LobbyCode(p.LobbyId) + "); waiting for the other copy");
                Enter("await-client");
                return true;
            }
            if (_session.Mode == SessionMode.Offline)
            {
                if (_steamHostAsked) { Say("could not host through Steam: " + (_session.LastProblem != "" ? _session.LastProblem : _session.Status)); Finish(false); return true; }
                string problem = SteamProblem();
                if (problem != null)
                {
                    if (inPhase > SteamLobbySeconds) { Say("could not host through Steam: " + problem); Finish(false); }
                    return true;
                }
                _steamHostAsked = true;
                Steam.Host(_session, HostBotName, _steamKind == "public");
                return true;
            }
            if (inPhase > SteamLobbySeconds) { Say("Steam did not open a lobby in " + SteamLobbySeconds.ToString("0") + " s: " + _session.Status); Finish(false); }
            return true;
        }

        /// <summary>Host in Steam mode, every frame: steam-lobby.txt names this run and the lobby it hosts now (a new one after #293's re-creation).</summary>
        void SteamLobbyKeep()
        {
            if (_steamKind == null || _role != Role.Host) return;
            P2PTransport p = SteamTransportOf(_session);
            if (p == null || !p.LobbyReady || (p.LobbyId == _steamWrittenLobby && _runId == _steamWrittenRun)) return;
            try
            {
                SharedWrite(Path.Combine(_folder, SteamLobbyFile), SteamLobbyText(_runId, p.LobbyId, Steam != null ? Steam.MyId : 0, _steamKind));
                _steamWrittenLobby = p.LobbyId; _steamWrittenRun = _runId;
                Say("wrote " + SteamLobbyFile + ": lobby " + P2PTransport.LobbyCode(p.LobbyId));
            }
            catch (Exception ex) { Say("could not write " + SteamLobbyFile + ": " + ex.Message + " (can both macOS users write the autotest folder?)"); _steamWrittenLobby = p.LobbyId; _steamWrittenRun = _runId; }
        }

        /// <summary>
        /// Tables of three or four copies (docs/test-tables.md): each joined bot joins under a name of its own, "Client
        /// bot" and a tag made from its mod folder (the same for that copy run after run). The host remembers whose
        /// characters are whose by person, and joined copies that share a name are one person to it: on the PC's first
        /// four-copy run a rejoining C2 got no character back while C1 and C3 had the same name. Two copies keep "Client bot".
        /// </summary>
        string TableJoinName()
        {
            if (_tableSize <= 2) return ClientBotName;
            return ClientBotName + " " + CopyTag(_modFolder);
        }

        /// <summary>
        /// Tables over TCP: the player key this copy joins with. Every copy on one machine is signed into the same Steam
        /// account, so they all send the same key, and the host remembers characters and seats by the key alone (#390):
        /// two copies cut together and back in the other order swapped characters and player ids (edge-case sweep B6).
        /// With more than two copies each adds "#" and its CopyTag; an older tag is replaced, never stacked. Two copies,
        /// or no key: unchanged. Steam lobbies are not touched (Steam vouches for the key there).
        /// </summary>
        public static string TableKey(string key, int tableSize, string folder)
        {
            key = key ?? "";
            int hash = key.IndexOf('#');
            string bare = hash >= 0 ? key.Substring(0, hash) : key;
            if (bare.Length == 0) return key;
            return tableSize > 2 ? bare + "#" + CopyTag(folder) : bare;
        }

        /// <summary>Four hex digits from a folder path (FNV-1a), the same on every run and machine.</summary>
        public static string CopyTag(string folder)
        {
            uint h = 2166136261;
            foreach (char c in (folder ?? "").TrimEnd('/', '\\').ToLowerInvariant()) { h ^= c; h *= 16777619; }
            return (h & 0xFFFF).ToString("x4");
        }

        /// <summary>Host, waiting for the client in a public lobby: the bot's own client is let in so the run can start (#278).</summary>
        void SteamLetInOwnClient()
        {
            if (_steamKind != "public" || !_session.AskBeforeLettingIn) return;
            Session.JoinAsk ask = _session.JoinAsks.FirstOrDefault(a => a.Name != null && a.Name.StartsWith(ClientBotName, StringComparison.OrdinalIgnoreCase));
            if (ask == null) return;
            if (_session.LetIn(ask.Conn)) Say("let the other copy's bot in from the public lobby so the run can start (#278)");
        }

        /// <summary>The lobby this run's host wrote, or 0 (no file yet, or one from another run).</summary>
        ulong SteamLobbyForRun(out ulong host)
        {
            host = 0;
            try
            {
                string f = Path.Combine(_folder, SteamLobbyFile);
                if (!File.Exists(f)) return 0;
                string run, kind; ulong lobby;
                if (!ParseSteamLobby(File.ReadAllText(f), out run, out lobby, out host, out kind) || run != _runId) return 0;
                return lobby;
            }
            catch (Exception) { return 0; }
        }

        /// <summary>Client: join the host, by TCP or (Steam mode) through the lobby in steam-lobby.txt. False when nothing was started.</summary>
        bool ClientJoinNow()
        {
            if (_steamKind == null) { _session.PlayerKey = TableKey(_session.PlayerKey, _tableSize, _modFolder); _session.Join("127.0.0.1", Port, _joinName); return true; }
            if (_steamKind.StartsWith("bad:", StringComparison.Ordinal)) { if (!_steamSaidWaiting) { _steamSaidWaiting = true; Say("autotest/" + SteamModeFile + " says '" + _steamKind.Substring(4) + "': write friends or public"); } return false; }
            string problem = SteamProblem();
            ulong host;
            ulong lobby = SteamLobbyForRun(out host);
            if (problem != null || lobby == 0)
            {
                if (!_steamSaidWaiting) { _steamSaidWaiting = true; Say(problem != null ? "waiting for Steam: " + problem : "waiting for the host's " + SteamLobbyFile + " for run " + _runId); }
                return false;
            }
            _steamSaidWaiting = false;
            Say("joining the host's Steam lobby " + P2PTransport.LobbyCode(lobby) + " as '" + _joinName + "'");
            Steam.Join(_session, _joinName, lobby);
            _steamJoinedKind = _steamKind;
            return true;
        }

        float JoinEvery { get { return _steamKind == null ? 8f : SteamJoinEverySeconds; } }

        /// <summary>
        /// Client, every frame of the "serve" phase: while away on purpose (steam-expect-drop, steam-ask-again) the bot
        /// waits instead of ending the run, and gets back in. True: the rest of the client's frame is skipped.
        /// </summary>
        bool ClientAwayTick()
        {
            if (_away == null) return false;
            bool inSession = _session.Mode == SessionMode.Client && _session.Welcomed && _game.InGame && !_session.AreaMismatch;
            if (_awayLeaveAt >= 0)
            {
                if (_clock < _awayLeaveAt) return false;   // the answer goes out first
                _awayLeaveAt = -1;
                _session.Leave("test bot: asking to join again");
                _askTries = 0; _askNextAt = _clock;
                return true;
            }
            if (!inSession) _awaySawOut = true;
            if (inSession && _awaySawOut)
            {
                if (_cameBack == "") _cameBack = _away == "drop" ? "by itself" : "let in as '" + _joinName + "'";
                Say("back in the session after " + (_clock - _awaySince).ToString("0") + " s (" + _cameBack + ")");
                _away = null; _phaseSince = _clock;
                return false;
            }
            if (_clock > _awayUntil)
            {
                if (_away == "drop" && _cameBack == "")
                {
                    // #327: the mod's own reconnect did not get back in time: the bot joins from steam-lobby.txt instead,
                    // so the run can go on, and "steam-came-back" says how it came back.
                    _cameBack = "through the bot's " + SteamLobbyFile + " (the mod's own reconnect did not find the host in " + (_awayUntil - _awaySince).ToString("0") + " s)";
                    Say("the mod's reconnect did not get back in time; joining from " + SteamLobbyFile);
                    _session.StopRejoining();
                    if (_session.Mode != SessionMode.Offline) _session.Stop();
                    _awayUntil = _clock + (_awayUntil - _awaySince); _nextAt = _clock;
                    return true;
                }
                Say(_away == "drop" ? "not back in the session in time" : "not let in again in time");
                _away = null; Finish(false);
                return true;
            }
            if (_away == "drop" && _cameBack == "") return true;   // the mod's own reconnect does the work
            if (_away == "drop")
            {
                if (_session.Mode == SessionMode.Offline && !_session.Rejoining && _clock >= _nextAt) { _nextAt = _clock + JoinEvery; ClientJoinNow(); }
                return true;
            }
            // "ask": join again; from the second refusal on under the other name (#306)
            if (_session.Mode == SessionMode.Offline && !_session.Rejoining && _clock >= _askNextAt)
            {
                _askTries++;
                if (_askTries >= 3 && _askName2 != null) _joinName = _askName2;   // once refused from memory under its first name
                _askNextAt = _clock + AskAgainEverySeconds;
                Say("asking to join again (attempt " + _askTries + ")" + (_session.LastProblem != "" ? "; last answer: " + _session.LastProblem : ""));
                ClientJoinNow();
            }
            return true;
        }

        /// <summary>The words of a script line without "always", "retry &lt;s&gt;" and the H|C.</summary>
        static string[] ActionWords(string line)
        {
            string[] w = (line ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length > 1 && w[0] == "always") w = w.Skip(1).ToArray();
            if (w.Length > 3 && w[0] == "retry") w = w.Skip(2).ToArray();
            if (w.Length > 1 && (w[0] == "H" || w[0] == "C")) w = w.Skip(1).ToArray();
            return w;
        }

        /// <summary>Host: a client step's answer came; a client that goes away on purpose may be out of the session meanwhile.</summary>
        void SteamClientAnswered(string line, string answer)
        {
            string[] w = ActionWords(line);
            if (w.Length == 0 || answer == null || !answer.StartsWith("ok", StringComparison.Ordinal)) return;
            // (a drop may take its seconds twice: the mod's own reconnect, then the bot's join from steam-lobby.txt)
            if (w[0] == "steam-ask-again") _clientAwayUntil = Math.Max(_clientAwayUntil, _clock + Number(w, 1, 400) + 120);
            if (w[0] == "steam-expect-drop") _clientAwayUntil = Math.Max(_clientAwayUntil, _clock + 2 * Number(w, 1, 240) + 120);
        }

        /// <summary>Host: no client in the session is fine now (it is away on purpose).</summary>
        bool ClientAwayAllowed { get { return _clientAwayUntil >= 0 && _clock < _clientAwayUntil; } }

        /// <summary>
        /// The bot's own actions for the Steam mode and the log, on either copy (null for any other action):
        ///   needs steam [friends|public]    (host; from a "# needs: steam" line) ok in a Steam run of that kind
        ///   steam-state                     lobby, owner, members, own id, the "connect" presence
        ///   steam-drop-lobby [s]            host: leave its own lobby at Steam (#293's re-creation path runs); the client may be away s seconds
        ///   steam-relobbied                 host: ok once it hosts a new lobby after steam-drop-lobby
        ///   steam-back                      host: ok once the client is in the session again (after a drop or an ask)
        ///   steam-expect-drop [s]           client: the host will drop its lobby; wait s seconds for the mod's own reconnect
        ///   steam-came-back                 client: ok when it came back by the mod's own reconnect, fail when only through steam-lobby.txt (#327)
        ///   steam-find-host                 client: does the host's presence name the lobby the host is in (what a reconnect looks up)
        ///   steam-search-host               client: does a lobby search by the host's id find the lobby the host is in (#327; public lobbies only)
        ///   steam-ask-again [s] [name2]     client: leave and ask to join again (public lobby): after a refusal once more under the same
        ///                                   name, then as name2 (#306), every AskAgainEverySeconds until let in or s seconds are over
        ///   set-name &lt;name|default&gt;        client: the name its next joins use
        ///   joinask list|let-in|refuse [name], joinask remembered &lt;n&gt;, joinask forget     host: the public lobby's questions (#278, #306)
        ///   mark, marker-seen &lt;n&gt;, log-seen &lt;text&gt;, log-seen-run &lt;text&gt;, log-unseen &lt;text&gt;     shared log markers and log lines (#292, #288)
        ///   log-mark                        log-seen and log-unseen look from here on in this scenario (a set-up step's expected lines are
        ///                                   left behind, e.g. a recruit's catch-up "story state differs" before a check of what follows)
        /// </summary>
        string SteamAction(string[] w)
        {
            if (w == null || w.Length == 0) return null;
            switch (w[0])
            {
                case "needs":
                    if (w.Length < 2 || w[1] != "steam") return null;
                    if (_steamKind == null) return "fail: not a Steam run (no autotest/" + SteamModeFile + ")";
                    if (_steamKind.StartsWith("bad:", StringComparison.Ordinal)) return "fail: autotest/" + SteamModeFile + " says '" + _steamKind.Substring(4) + "'";
                    if (w.Length > 2 && w[2] != _steamKind) return "fail: this run's Steam lobby is " + _steamKind + ", the scenario needs " + w[2];
                    return "ok: a Steam run (" + _steamKind + " lobby)";
                case "steam-state": return SteamState();
                case "steam-drop-lobby": return SteamDropLobby(w);
                case "steam-relobbied": return SteamRelobbied();
                case "steam-back": return SteamBack();
                case "steam-expect-drop":
                case "steam-ask-again":
                    return SteamGoAway(w);
                case "steam-came-back":
                    if (_role != Role.Client) return "fail: steam-came-back is a client action";
                    if (_cameBack == "") return "fail: this copy has not been away since the run began";
                    return (_cameBack == "by itself" || _cameBack.StartsWith("let in", StringComparison.Ordinal) ? "ok: came back " : "fail: came back only ") + _cameBack;
                case "steam-find-host": return SteamFindHost();
                case "steam-search-host": return SteamSearchHost();
                case "set-name":
                    if (w.Length < 2) return "fail: set-name <name|default>";
                    _joinName = w.Length == 2 && w[1] == "default" ? TableJoinName() : string.Join(" ", w.Skip(1).ToArray());
                    return "ok: joins as '" + _joinName + "' from its next join";
                case "joinask": return JoinAskAction(w);
                case "mark":
                    if (_session.Mode == SessionMode.Offline) return "fail: not in a session";
                    _session.AddMarker();
                    return "ok: marker " + _session.LastMarker;
                case "marker-seen": return MarkerSeen(w);
                case "log-mark":
                    {
                        long at; lock (_heardGate) { _heardMark = _heardSeq; at = _heardSeq; }
                        return "ok: log-seen and log-unseen look from here (line " + at + ")";
                    }
                case "log-seen":
                case "log-seen-run":
                    {
                        if (w.Length < 2) return "fail: " + w[0] + " <text>";
                        string text = string.Join(" ", w.Skip(1).ToArray());
                        long mark; lock (_heardGate) mark = w[0] == "log-seen" ? _heardMark : _heardRunMark;
                        string hit = HeardSince(mark).LastOrDefault(l => !OwnBotLine(l) && l.IndexOf(text, StringComparison.Ordinal) >= 0);   // #495: never its own echo
                        return hit != null ? "ok: " + Cut(hit, 220) : "fail: no log line with '" + text + "' since this " + (w[0] == "log-seen" ? "scenario" : "run") + " began";
                    }
                case "log-unseen":
                    {
                        // The opposite of log-seen: ok while no log line since this scenario began has the text
                        // (for example "asked for a fresh save" after a difference that should be corrected in place).
                        if (w.Length < 2) return "fail: log-unseen <text>";
                        string text = string.Join(" ", w.Skip(1).ToArray());
                        long mark; lock (_heardGate) mark = _heardMark;
                        string hit = HeardSince(mark).FirstOrDefault(l => !OwnBotLine(l) && l.IndexOf(text, StringComparison.Ordinal) >= 0);   // #495
                        return hit == null ? "ok: no log line with '" + text + "' since this scenario began" : "fail: " + Cut(hit, 220);
                    }
            }
            return null;
        }

        /// <summary>#495: the bot's own lines (its steps, their answers and the texts they searched for) are never evidence.</summary>
        internal static bool OwnBotLine(string l)
        {
            if (l == null) return true;
            int at = l.IndexOf("BOT ", StringComparison.Ordinal);
            return at >= 0 && at <= 16;   // "BOT ..." or "hh:mm:ss.fff BOT ..."
        }

        static string Cut(string s, int n) { return s.Length > n ? s.Substring(0, n) + "..." : s; }

        string Who(ulong id, ulong host)
        {
            if (id == 0) return "nobody";
            if (Steam != null && id == Steam.MyId) return "self";
            if (id == host) return "the host";
            return "another account";
        }

        string SteamState()
        {
            if (_steamKind == null) return "skip: not a Steam run (no autotest/" + SteamModeFile + ")";
            string problem = SteamProblem();
            if (problem != null) return "fail: Steam: " + problem;
            P2PTransport p = SteamTransportOf(_session);
            ulong me = Steam.MyId;
            string presence = Steam.Presence(me);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string head = "ok: steam " + _steamKind + "; role " + (_role == Role.Host ? "host" : "client") + "; me " + me.ToString(inv) + "; session " + _session.Mode + (_session.Rejoining ? " (rejoining)" : "");
            if (p == null) return head + "; no Steam transport; presence '" + presence + "'";
            ulong host = p.IsHost ? me : p.HostSteamId;
            if (!p.LobbyReady) return head + "; lobby not open yet; presence '" + presence + "'";
            ulong lobby = p.LobbyId;
            List<ulong> members = Steam.LobbyMembers(lobby);
            return head + "; lobby " + P2PTransport.LobbyCode(lobby) + " (" + lobby.ToString(inv) + "); owner " + Who(Steam.LobbyOwner(lobby), host)
                + "; members " + members.Count + " (" + string.Join(", ", members.Select(m => Who(m, host)).ToArray()) + ")"
                + "; presence '" + presence + "'" + (p.IsHost ? "; new lobbies " + p.Relobbies + "; asking " + _session.JoinAsks.Count : "");
        }

        string SteamDropLobby(string[] w)
        {
            if (_role != Role.Host) return "fail: steam-drop-lobby is a host action";
            if (_steamKind == null) return "skip: not a Steam run (no autotest/" + SteamModeFile + ")";
            P2PTransport p = SteamTransportOf(_session);
            if (p == null || !p.LobbyReady) return "fail: this copy hosts no Steam lobby now";
            _dropFrom = p.LobbyId; _dropAt = _clock;
            _clientAwayUntil = Math.Max(_clientAwayUntil, _clock + 2 * Number(w, 1, 240) + 120);
            Steam.LeaveLobby(_dropFrom);
            return "ok: left its own lobby " + P2PTransport.LobbyCode(_dropFrom) + " at Steam; the transport should open a new one within a few seconds (#293)";
        }

        string SteamRelobbied()
        {
            if (_role != Role.Host) return "fail: steam-relobbied is a host action";
            if (_dropAt < 0) return "fail: no steam-drop-lobby before it";
            P2PTransport p = SteamTransportOf(_session);
            if (p == null) return "fail: no Steam transport (the session ended?)";
            if (!p.LobbyReady || p.LobbyId == _dropFrom) return "fail: no new lobby yet (" + (_clock - _dropAt).ToString("0") + " s after the drop; " + _session.Status + ")";
            string presence = Steam.Presence(Steam.MyId);
            bool named = presence.IndexOf(p.LobbyId.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal) >= 0;
            return "ok: new lobby " + P2PTransport.LobbyCode(p.LobbyId) + " " + (_clock - _dropAt).ToString("0") + " s after the drop (was " + P2PTransport.LobbyCode(_dropFrom) + "; new lobbies " + p.Relobbies
                + "); its presence " + (named ? "names the new lobby" : "is '" + presence + "'");
        }

        string SteamBack()
        {
            if (_role != Role.Host) return "fail: steam-back is a host action";
            P2PTransport p = SteamTransportOf(_session);
            string lobby = p != null && p.LobbyReady ? P2PTransport.LobbyCode(p.LobbyId) : "none";
#if COOP_MUT
            if (!Mut.On("bot_steam_back_before_relobby"))   // twin: the client counts as back while the host still has its old lobby
#endif
            if (_dropAt >= 0 && (p == null || !p.LobbyReady || p.LobbyId == _dropFrom)) return "fail: no new lobby yet since steam-drop-lobby (lobby " + lobby + "; " + _session.Status + ")";
            bool back = _session.PlayerCount >= 2 && !_session.AnyPlayerBusyLoading && !_session.HandoffPending;
            if (!back) return "fail: the client is not back yet (players " + _session.PlayerCount + ", lobby " + lobby + "; " + _session.PhaseSummary() + ")";
            _clientAwayUntil = -1;
            string members = "";
            if (p != null && p.LobbyReady && Steam != null) members = "; lobby members " + Steam.LobbyMembers(p.LobbyId).Count;
            return "ok: the client is in the session" + (_dropAt >= 0 ? " " + (_clock - _dropAt).ToString("0") + " s after the drop" : "") + " (lobby " + lobby + members + ")";
        }

        string SteamGoAway(string[] w)
        {
            if (_role != Role.Client) return "fail: " + w[0] + " is a client action";
            if (_steamKind == null) return "skip: not a Steam run (no autotest/" + SteamModeFile + ")";
            float seconds = Number(w, 1, w[0] == "steam-ask-again" ? 400 : 240);
            _awaySince = _clock; _awayUntil = _clock + seconds; _awaySawOut = false; _cameBack = "";
            if (w[0] == "steam-expect-drop")
            {
                _away = "drop";
                return "ok: waiting up to " + seconds.ToString("0") + " s for the mod's own reconnect after the host drops its lobby";
            }
            _away = "ask"; _askName2 = w.Length > 2 ? string.Join(" ", w.Skip(2).ToArray()) : null; _awayLeaveAt = _clock + 1;
            return "ok: leaving in 1 s and asking to join again as '" + _joinName + "'" + (_askName2 != null ? ", from its third attempt on as '" + _askName2 + "'" : "") + " (for up to " + seconds.ToString("0") + " s)";
        }

        string SteamFindHost()
        {
            if (_role != Role.Client) return "fail: steam-find-host is a client action";
            if (_steamKind == null) return "skip: not a Steam run (no autotest/" + SteamModeFile + ")";
            string problem = SteamProblem();
            if (problem != null) return "fail: Steam: " + problem;
            ulong fileHost, fileLobby = SteamLobbyForRun(out fileHost);
            P2PTransport p = SteamTransportOf(_session);
            ulong host = p != null && p.HostSteamId != 0 ? p.HostSteamId : fileHost;
            if (host == 0) return "fail: the host's Steam id is not known";
            ulong found = Steam.FriendLobby(host);
            string presence = Steam.Presence(host);
            if (found != 0 && found == fileLobby) return "ok: the host's presence names its lobby " + P2PTransport.LobbyCode(found) + " (presence '" + presence + "')";
            return "fail: a reconnect would look up " + (found == 0 ? "no lobby" : "lobby " + P2PTransport.LobbyCode(found)) + "; the host's lobby is " + (fileLobby == 0 ? "not known" : P2PTransport.LobbyCode(fileLobby)) + " (presence '" + presence + "')";
        }

        /// <summary>#327: the reconnect's fallback when the host's presence cannot be read. Steam answers a search later, so
        /// the first call starts it ("fail: ... searching"); use it with retry.</summary>
        string SteamSearchHost()
        {
            if (_role != Role.Client) return "fail: steam-search-host is a client action";
            if (_steamKind == null) return "skip: not a Steam run (no autotest/" + SteamModeFile + ")";
            // not a skip: a skip ends the scenario, and the rest of steam-lobby-recreate still applies to a friends-only run
            if (_steamKind == "friends") return "ok: not searched: a friends-only lobby is not found by a lobby search (friends find the host by its presence)";
            string problem = SteamProblem();
            if (problem != null) return "fail: Steam: " + problem;
            ulong fileHost, fileLobby = SteamLobbyForRun(out fileHost);
            P2PTransport p = SteamTransportOf(_session);
            ulong host = p != null && p.HostSteamId != 0 ? p.HostSteamId : fileHost;
            if (host == 0) return "fail: the host's Steam id is not known";
            ulong found = Steam.SearchLobby(host);
            if (found != 0 && found == fileLobby) return "ok: a lobby search finds the host's lobby " + P2PTransport.LobbyCode(found);
            return "fail: a lobby search " + (found == 0 ? "found nothing (yet: the first call starts it)" : "found lobby " + P2PTransport.LobbyCode(found)) + "; the host's lobby is " + (fileLobby == 0 ? "not known" : P2PTransport.LobbyCode(fileLobby));
        }

        string JoinAskAction(string[] w)
        {
            if (_role != Role.Host || _session.Mode != SessionMode.Host) return "fail: joinask is a host action";
            if (w.Length < 2) return "fail: joinask list|let-in|refuse [name] | remembered <n> | forget";
            string name = w.Length > 2 ? string.Join(" ", w.Skip(2).ToArray()) : null;
            List<Session.JoinAsk> asks = _session.JoinAsks.Where(a => name == null || string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
            string counts = "asked " + _session.JoinAskSerial + ", let in " + _session.JoinsLetIn + ", refused " + _session.JoinsRefused + ", refused from memory " + _session.JoinsRefusedRemembered + ", unanswered " + _session.JoinsUnanswered;
            if (!_session.AskBeforeLettingIn && w[1] != "forget") return "fail: this host does not ask before letting players in (not a public lobby; " + counts + ")";
            switch (w[1])
            {
                case "list":
                    if (asks.Count == 0) return "fail: nobody is asking" + (name != null ? " as '" + name + "'" : "") + " (" + counts + ")";
                    return "ok: " + asks.Count + " asking: " + string.Join(", ", asks.Select(a => a.Name + " (" + _session.JoinAskSecondsLeft(a) + " s left)").ToArray()) + " (" + counts + ")";
                case "let-in":
                case "refuse":
                    if (asks.Count == 0) return "fail: nobody is asking" + (name != null ? " as '" + name + "'" : "") + " (" + counts + ")";
                    Session.JoinAsk ask = asks[0];
                    bool done = w[1] == "let-in" ? _session.LetIn(ask.Conn) : _session.RefuseJoin(ask.Conn);
                    if (!done) return "fail: " + ask.Name + " was no longer waiting";
                    if (w[1] == "refuse") { _refusedSerial = _session.JoinAskSerial; _refusedRemembered = _session.JoinsRefusedRemembered; }
                    return "ok: " + (w[1] == "let-in" ? "let in " : "refused ") + ask.Name;
                case "remembered":
                    {
                        if (_refusedSerial < 0) return "fail: no joinask refuse before it";
                        int want = (int)Number(w, 2, 1), got = _session.JoinsRefusedRemembered - _refusedRemembered;
                        if (_session.JoinAskSerial != _refusedSerial) return "fail: the host was asked again after the refusal (#306; " + counts + ")";
                        return (got >= want ? "ok: " : "fail: ") + got + " attempts refused without asking the host since the refusal, none asked again (" + counts + ")";
                    }
                case "forget":
                    return "ok: forgot " + _session.ForgetJoinRefusals() + " refused players (" + counts + ")";
            }
            return "fail: joinask list|let-in|refuse [name] | remembered <n> | forget";
        }

        string MarkerSeen(string[] w)
        {
            int want = (int)Number(w, 1, 1);
            long mark; lock (_heardGate) mark = _heardMark;
            List<string> marks = HeardSince(mark).Where(l => l.StartsWith("=== MARKER ", StringComparison.Ordinal)).ToList();
            if (marks.Count < want) return "fail: " + marks.Count + " marker lines in this copy's log since this scenario began, not " + want;
            string last = marks[marks.Count - 1];
            string name = last.Substring("=== MARKER ".Length).Split(' ')[0];
            return "ok: marker " + name + " (" + marks.Count + " since this scenario began): " + Cut(last, 200);
        }
    }
}

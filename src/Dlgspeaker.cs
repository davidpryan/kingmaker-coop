using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "dlgspeaker" (docs/design/N-PLAYER.md section 5.1, decision D1 by the owner on 2026-12-08): the player who
    /// starts a conversation picks its answers and the others suggest. Game-free; the game part is
    /// src/Game/GameBridge.Dlgspeaker.cs.
    ///
    /// - The speaker is the player who controls the conversation's initiator (the party member who walked up and spoke),
    ///   else the host (book events, interchapters, a map object, a story script with no party initiator).
    /// - Only the speaker's answers run. Another player's real answer is a suggestion: the host shows "X suggests: ..."
    ///   on every copy and runs nothing. "Continue" and "exit" (system answers) run for anyone: they carry no choice.
    /// - The speaker, or the host, can hand the conversation to another connected player.
    /// - A speaker who is away (Esc menu, kingdom screens, loading, another area) or gone for <see cref="AwaySeconds"/>
    ///   hands it to the first present player (the host if present) by itself, so the party is never stuck; a speaker who is not present at the start is
    ///   not chosen, and a conversation a script starts right after another keeps its speaker (<see cref="ChainSeconds"/>).
    /// - A speaker the host took over from gets the role back when present again before any answer was picked since
    ///   (n-edge D4), and a player who arrives during a conversation (with "seats", the speaker rejoining under the
    ///   same id) is told who answers once present (n-edge B7).
    /// Keyed by player id, which the switch "seats" makes stable per person (design section 2.2).
    /// Off (switch off): today's rule, whoever clicks first (thread "dlgcross").
    /// </summary>
    public sealed class DialogSpeaker
    {
        /// <summary>Host to everyone: who answers now. Fields s (player id), n (name), why.</summary>
        public const string SpeakerTopic = "dialog.speaker";
        /// <summary>
        /// Host to everyone: a suggestion. Fields by (player id), n (name), answer (guid), text (answer name), cue, and for
        /// a book-event character pick unit (host id) and un (the character's name).
        /// </summary>
        public const string SuggestTopic = "dialog.suggested";
        /// <summary>A player to the host: hand the conversation to player "to".</summary>
        public const string HandTopic = "dialog.hand";

        /// <summary>A speaker away or gone this long hands the conversation to the first present player, the host first (D7; see <see cref="StandIn"/>).</summary>
        public const double AwaySeconds = 10;
        /// <summary>At most this many suggestions are kept per line (one per player).</summary>
        public const int MaxSuggestions = 8;

        /// <summary>A conversation with no party initiator that begins this soon after the last one ended keeps its speaker (a script chain).</summary>
        public const double ChainSeconds = 2;

        public const string WhyStarted = "started it", WhyChained = "answers on: the next conversation followed by itself", WhyHanded = "was handed it", WhyAway = "took over: the speaker was away", WhyGone = "took over: the speaker left", WhyBack = "is back: no answer was picked meanwhile";

        public enum Verdict
        {
            /// <summary>The answer runs (the speaker's, a system answer, or no conversation the rule knows of).</summary>
            Run,
            /// <summary>Not run: shown to everyone as this player's suggestion.</summary>
            Suggest,
        }

        /// <summary>What <see cref="Note"/> did with a suggestion (D14: a repeat and a full line are told apart).</summary>
        public enum NoteResult
        {
            /// <summary>New at this line: show it to everyone.</summary>
            Shown,
            /// <summary>The same player suggested the same answer (with the same character) at this line: not shown again.</summary>
            Repeat,
            /// <summary>The line already holds <see cref="MaxSuggestions"/> other players' suggestions: not kept, not shown.</summary>
            Full,
        }

        struct Pick { public string Answer, Unit; }

        int _speaker = -1;
        string _dialog = "";
        string _cue = "";
        double _awaySince = -1;
        int _lastSpeaker = -1;
        double _lastEndAt = -1000;
        readonly Dictionary<int, Pick> _suggested = new Dictionary<int, Pick>();   // this line: player -> answer (+ character)
        int _takenFrom = -1;   // n-edge D4: the speaker the host took over from, until a real answer runs or the role moves on
        int _arrivalsSeen = -1;
        readonly HashSet<int> _toTell = new HashSet<int>();   // n-edge B7: arrived during this conversation, not told yet

        /// <summary>The player who answers now, or -1 while no conversation is open.</summary>
        public int Speaker { get { return _speaker; } }
        public bool Open { get { return _speaker >= 0; } }
        /// <summary>The open conversation's id (blueprint guid), "" none.</summary>
        public string Dialog { get { return _dialog; } }
        public string LastWhy { get; private set; } = "";

        public int Runs { get; private set; }
        public int Suggestions { get; private set; }
        public int Repeats { get; private set; }
        /// <summary>Suggestions not kept because the line was full (<see cref="MaxSuggestions"/>).</summary>
        public int Overflows { get; private set; }
        public int Handovers { get; private set; }
        public int Takeovers { get; private set; }
        public int GiveBacks { get; private set; }
        public int Retells { get; private set; }
        /// <summary>The speaker the host took over from (-1 none, or an answer was picked since).</summary>
        public int TakenFrom { get { return _takenFrom; } }
        /// <summary>The session's arrival count last passed to <see cref="Arrived"/> (-1 never).</summary>
        public int ArrivalsSeen { get { return _arrivalsSeen; } }

        /// <summary>
        /// The speaker for a conversation: the controller of its initiator when the initiator is a party member
        /// (initiatorController >= 0), else the host.
        /// </summary>
        public static int SpeakerFor(int initiatorController, int hostId)
        {
#if COOP_MUT
            if (Mut.On("dlgspeaker_always_host")) return hostId;
#endif
            return initiatorController >= 0 ? initiatorController : hostId;
        }

        /// <summary>
        /// Host: a conversation began (AfterDialogBegan). Returns the speaker. now: the clock End was given; a conversation
        /// with no party initiator within ChainSeconds of the last one's end keeps that one's speaker (a story script
        /// chaining conversations), when keep says that player is still present.
        /// </summary>
        public int Begin(string dialog, int initiatorController, int hostId, double now = -1000, Func<int, bool> present = null)
        {
            _dialog = dialog ?? "";
            _speaker = SpeakerFor(initiatorController, hostId);
            bool chained = initiatorController < 0 && _lastSpeaker >= 0 && _lastSpeaker != hostId && now >= _lastEndAt && now - _lastEndAt <= ChainSeconds && (present == null || present(_lastSpeaker));
#if COOP_MUT
            if (Mut.On("dlgspeaker_chain_lost")) chained = false;
#endif
            if (chained) _speaker = _lastSpeaker;
            _cue = "";
            _awaySince = -1;
            _suggested.Clear();
            _takenFrom = -1; _toTell.Clear();
            LastWhy = chained ? WhyChained : WhyStarted;
            return _speaker;
        }

        /// <summary>The conversation ended at "now" (remembered for a chained one; -1000: the session ended).</summary>
        public void End(double now = -1000)
        {
            _lastSpeaker = now > -1000 ? _speaker : -1; _lastEndAt = now;
            _speaker = -1; _dialog = ""; _cue = ""; _awaySince = -1; _suggested.Clear(); LastWhy = ""; _takenFrom = -1; _toTell.Clear();
        }

        /// <summary>The conversation moved to another line: the suggestions of the last one are forgotten.</summary>
        public void Line(string cue)
        {
            cue = cue ?? "";
            if (cue == _cue) return;
            _cue = cue;
            _suggested.Clear();
        }

        /// <summary>
        /// Host: an answer at line "cue" is being run (the speaker's, a system answer, or one the rule does not cover).
        /// The suggestions made for that line are spent: forgotten now, not when the next suggestion arrives (D8). A
        /// line the conversation comes back to starts with none.
        /// </summary>
        public void Answered(string cue)
        {
#if COOP_MUT
            if (Mut.On("dlgspeaker_answer_keeps_suggestions")) return;
#endif
            _cue = cue ?? "";
            _suggested.Clear();
        }

        /// <summary>
        /// Host: may this player's answer run? Never Suggest outside a conversation the rule knows of, for a system
        /// answer ("continue", "exit"), or for the speaker.
        /// </summary>
        public Verdict Ask(int player, bool systemAnswer)
        {
#if COOP_MUT
            if (Mut.On("dlgspeaker_anyone_runs")) { Runs++; return Verdict.Run; }
            if (Mut.On("dlgspeaker_system_suggests") && Open && player != _speaker) { Suggestions++; return Verdict.Suggest; }
#endif
            if (Open && !systemAnswer && player == _speaker) _takenFrom = -1;   // D4: a real answer was picked: the take-over stands
            if (!Open || systemAnswer || player == _speaker) { Runs++; return Verdict.Run; }
            Suggestions++;
            return Verdict.Suggest;
        }

        /// <summary>
        /// Host: note a suggestion at line "cue". unit: the character it is for (a book event's character pick:
        /// SelectAnswer(answer, unit)), "" none. The same answer with another character is a new suggestion (D13).
        /// Repeat when the same player already suggested the same answer with the same character at this line (a
        /// double click); Full when <see cref="MaxSuggestions"/> other players already suggested at this line.
        /// </summary>
        public NoteResult Note(int player, string cue, string answer, string unit = "")
        {
            Line(cue);
            answer = answer ?? ""; unit = unit ?? "";
#if COOP_MUT
            if (Mut.On("dlgspeaker_unit_ignored")) unit = "";
#endif
            Pick before;
            if (_suggested.TryGetValue(player, out before) && before.Answer == answer && before.Unit == unit) { Repeats++; return NoteResult.Repeat; }
            if (!_suggested.ContainsKey(player) && _suggested.Count >= MaxSuggestions) { Overflows++; return NoteResult.Full; }
            _suggested[player] = new Pick { Answer = answer, Unit = unit };
            return NoteResult.Shown;
        }

        /// <summary>The suggestions at the current line, player -> answer (a copy).</summary>
        public Dictionary<int, string> Suggested()
        {
            var copy = new Dictionary<int, string>();
            foreach (var kv in _suggested) copy[kv.Key] = kv.Value.Answer;
            return copy;
        }

        /// <summary>The character this player's suggestion at the current line is for ("" none or no suggestion).</summary>
        public string SuggestedUnit(int player)
        {
            Pick p;
            return _suggested.TryGetValue(player, out p) ? p.Unit : "";
        }

        /// <summary>
        /// Host: player "from" hands the conversation to player "to". Null when done; else why not. Only the speaker or
        /// the host may hand it on, only to a connected player, and only while a conversation is open.
        /// </summary>
        public string HandTo(int from, int to, bool toConnected, int hostId)
        {
            if (!Open) return "no conversation is open";
            if (from != _speaker && from != hostId) return "only the player who answers in this conversation, or the host, can hand it on";
            if (!toConnected) return "that player is not in the session";
            if (to == _speaker) return null;
            _speaker = to;
            _awaySince = -1;
            _takenFrom = -1;
            LastWhy = WhyHanded;
            Handovers++;
            return null;
        }

        /// <summary>
        /// Host, every frame or tick: a speaker who is gone, or away for AwaySeconds, hands the conversation to the first
        /// present player (<see cref="StandIn"/>: the host if present, else the lowest-id present player of "players").
        /// The host as speaker counts too (a book event while the host is in the Esc menu). True when the speaker
        /// changed (tell everyone). Without present/players: to the host, as before.
        /// </summary>
        public bool Tick(double now, bool speakerConnected, bool speakerAway, int hostId, Func<int, bool> present = null, IEnumerable<int> players = null)
        {
            if (!Open || (_speaker == hostId && present == null)) { _awaySince = -1; return false; }
            if (!speakerConnected) return TakeOver(StandIn(hostId, present, players), WhyGone);
            if (!speakerAway) { _awaySince = -1; return false; }
            if (_awaySince < 0 || now < _awaySince) { _awaySince = now; return false; }
#if COOP_MUT
            if (Mut.On("dlgspeaker_never_takes_over")) return false;
#endif
            if (now - _awaySince < AwaySeconds) return false;
            return TakeOver(StandIn(hostId, present, players), WhyAway);
        }

        /// <summary>Who takes over: the host if present (or no predicate), else the present player with the lowest id, else the host.</summary>
        public static int StandIn(int hostId, Func<int, bool> present, IEnumerable<int> players)
        {
#if COOP_MUT
            if (Mut.On("dlgspeaker_standin_host")) return hostId;
#endif
            if (present == null || present(hostId) || players == null) return hostId;
            int best = -1;
            foreach (int p in players) if (p != hostId && (best < 0 || p < best) && present(p)) best = p;
            return best >= 0 ? best : hostId;
        }

        bool TakeOver(int to, string why)
        {
            if (to == _speaker) return false;   // nobody else present: keep waiting
            _takenFrom = _speaker;   // n-edge D4: remembered to give it back
            _speaker = to;
            _awaySince = -1;
            LastWhy = why;
            Takeovers++;
            return true;
        }

        /// <summary>
        /// Host, each tick after <see cref="Tick"/> (n-edge D4): the speaker the host took over from is present again
        /// (takenFromPresent) and no real answer ran since: the role goes back to them. True when the speaker changed.
        /// </summary>
        public bool GiveBack(bool takenFromPresent)
        {
#if COOP_MUT
            if (Mut.On("dlgspeaker_never_gives_back")) return false;
#endif
            if (!Open || _takenFrom < 0 || !takenFromPresent || _takenFrom == _speaker) return false;
            _speaker = _takenFrom;
            _takenFrom = -1;
            _awaySince = -1;
            LastWhy = WhyBack;
            GiveBacks++;
            return true;
        }

        /// <summary>
        /// Host (n-edge B7): the session's arrival count, and its players in the order they arrived (the newest last).
        /// Players who arrived since the last call while a conversation is open are to be told who answers
        /// (<see cref="RetellDue"/>); with "seats" that includes the speaker reconnecting under the same id.
        /// </summary>
        public void Arrived(int arrivals, IList<int> playersInJoinOrder)
        {
            int fresh = _arrivalsSeen < 0 ? 0 : arrivals - _arrivalsSeen;
            _arrivalsSeen = arrivals;
            if (!Open || fresh <= 0 || playersInJoinOrder == null) return;
            for (int i = playersInJoinOrder.Count - 1; i >= 0 && fresh > 0; i--, fresh--) _toTell.Add(playersInJoinOrder[i]);
        }

        /// <summary>Host (n-edge B7): true when a player who arrived during this conversation is present now (tell everyone again, once).</summary>
        public bool RetellDue(Func<int, bool> present)
        {
#if COOP_MUT
            if (Mut.On("dlgspeaker_newcomer_untold")) return false;
#endif
            if (!Open || _toTell.Count == 0) return false;
            bool due = false;
            foreach (int p in new List<int>(_toTell)) if (present == null || present(p)) { _toTell.Remove(p); due = true; }
            if (due) Retells++;
            return due;
        }

        // ------------------------------------------------------------ lines and messages

        /// <summary>The message telling everyone who answers.</summary>
        public static Dictionary<string, string> SpeakerMessage(int speaker, string name, string why, string dialog = "")
        {
            return new Dictionary<string, string> { { "s", speaker.ToString(System.Globalization.CultureInfo.InvariantCulture) }, { "n", name ?? "" }, { "why", why ?? "" }, { "dialog", dialog ?? "" } };
        }

        public static Dictionary<string, string> SuggestMessage(int by, string name, string answer, string text, string cue, string unit = "", string unitName = "")
        {
            var v = new Dictionary<string, string> { { "by", by.ToString(System.Globalization.CultureInfo.InvariantCulture) }, { "n", name ?? "" }, { "answer", answer ?? "" }, { "text", text ?? "" }, { "cue", cue ?? "" } };
            if (!string.IsNullOrEmpty(unit)) v["unit"] = unit;
            if (!string.IsNullOrEmpty(unitName)) v["un"] = unitName;
            return v;
        }

        /// <summary>A player id field (-1 when missing or not a number).</summary>
        public static int Id(Dictionary<string, string> v, string field)
        {
            string s; int id;
            return v != null && v.TryGetValue(field, out s) && int.TryParse(s, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out id) ? id : -1;
        }

        /// <summary>The line on screen when the speaker is set or changes, for the copy of player "me".</summary>
        public static string SpeakerLine(int speaker, string name, string why, int me)
        {
            if (speaker == me)
                return why == WhyStarted ? "Co-op: you started this conversation: you pick the answers; the others can suggest"
                    : "Co-op: you pick the answers in this conversation now (" + (why ?? "") + ")";
            return "Co-op: " + (string.IsNullOrEmpty(name) ? "another player" : name) + " picks the answers in this conversation" + (why == WhyStarted ? "" : " now") + "; your clicks are suggestions";
        }

        /// <summary>The line on screen for a suggestion. unitName: the character it is for (a book event's pick), "" none.</summary>
        public static string SuggestLine(string name, string text, bool mine, string unitName = "")
        {
            string said = (string.IsNullOrEmpty(text) ? "an answer" : "'" + text + "'") + (string.IsNullOrEmpty(unitName) ? "" : " with " + unitName);
            return mine ? "Co-op: you suggested " + said + "; the player who answers decides" : "Co-op: " + (string.IsNullOrEmpty(name) ? "a player" : name) + " suggests " + said;
        }

        /// <summary>For the bot and logs: one line with the speaker and the counts.</summary>
        public string Summary()
        {
            return "speaker " + (Open ? _speaker.ToString(System.Globalization.CultureInfo.InvariantCulture) + " (" + LastWhy + ")" : "none")
                + ", runs " + Runs + ", suggestions " + Suggestions + " (" + _suggested.Count + " at this line, repeats " + Repeats + (Overflows > 0 ? ", over the cap " + Overflows : "") + ")"
                + ", hand-overs " + Handovers + ", take-overs " + Takeovers + ", given back " + GiveBacks + ", re-told " + Retells;
        }
    }

    /// <summary>
    /// A joined copy's view of the rule (thread "dlgspeaker"): who answers in the open conversation, as the host last
    /// said, and the suggestions heard at the current line, for the mod window and the bot.
    /// </summary>
    public sealed class DialogSpeakerView
    {
        public int Speaker { get; private set; } = -1;
        public string SpeakerName { get; private set; } = "";
        public string Why { get; private set; } = "";
        /// <summary>The conversation the speaker is for (blueprint guid; "" when the host did not say).</summary>
        public string Dialog { get; private set; } = "";
        /// <summary>The newest suggestion line ("" none).</summary>
        public string LastSuggestion { get; private set; } = "";
        /// <summary>The line (cue guid) the newest suggestion was made at ("" unknown).</summary>
        public string LastSuggestionCue { get; private set; } = "";
        public int SuggestionsHeard { get; private set; }

        /// <summary>
        /// The host's "conversation over" (dialog.speaker with s=-1 and the closed conversation's guid; fourth review
        /// pass). A copy that never had that conversation open (a player told the speaker again on arrival, B7) gets no
        /// close of its own, so without this its view kept the speaker across later conversations and story boxes.
        /// Only a view for that conversation (or one the host named none for) is cleared: the next conversation's
        /// speaker can already be here.
        /// </summary>
        public static Dictionary<string, string> EndMessage(string dialog) { return DialogSpeaker.SpeakerMessage(-1, "", "", dialog); }

        /// <summary>
        /// Sync review O1: the host's "conversation over" waits behind the conversation steps this copy has still to play
        /// (they are played 0.4 s after they arrive; the end message was applied at once). The answer that ends a
        /// conversation can raise a story box; played after the end, the box found no speaker here and waited 45 s for
        /// the host to take it back, although this copy's player picked that answer.
        /// </summary>
        public static bool EndWaitsForSteps(int stepsQueued)
        {
#if COOP_MUT
            if (Mut.On("dlgspeaker_end_overtakes")) return false;   // twin: the end is applied before the answer it follows
#endif
            return stepsQueued > 0;
        }

        /// <summary>True for a dialog.speaker that says the conversation is over (see <see cref="EndMessage"/>).</summary>
        public static bool IsEnd(Dictionary<string, string> v) { return DialogSpeaker.Id(v, "s") < 0; }

        /// <summary>From dialog.speaker. True when it changed. An end message only clears (see <see cref="IsEnd"/>).</summary>
        public bool OnSpeaker(Dictionary<string, string> v)
        {
            if (IsEnd(v))
            {
                string ended; v.TryGetValue("dialog", out ended);
                bool had = Speaker >= 0;
                Closed(ended ?? "");
                return had && Speaker < 0;
            }
            int s = DialogSpeaker.Id(v, "s");
            string n, why, dialog;
            v.TryGetValue("n", out n); v.TryGetValue("why", out why); v.TryGetValue("dialog", out dialog);
            bool changed = s != Speaker;
            Speaker = s; SpeakerName = n ?? ""; Why = why ?? ""; Dialog = dialog ?? "";
            return changed;
        }

        /// <summary>A suggestion heard (dialog.suggested) at line "cue".</summary>
        public void OnSuggested(string line, string cue = "") { LastSuggestion = line ?? ""; LastSuggestionCue = cue ?? ""; SuggestionsHeard++; }

        /// <summary>
        /// The host ran an answer at line "cue" (dialog.answer, on arrival): the suggestion shown for that line is spent
        /// and leaves the window (D8). A suggestion for another line stays (one heard for the next line already); one
        /// whose line is unknown (an older host) goes.
        /// </summary>
        public void Answered(string cue)
        {
#if COOP_MUT
            if (Mut.On("dlgspeaker_view_keeps_suggestion")) return;
#endif
            if (LastSuggestionCue == "" || LastSuggestionCue == (cue ?? "")) { LastSuggestion = ""; LastSuggestionCue = ""; }
        }

        public void End() { Speaker = -1; SpeakerName = ""; Why = ""; Dialog = ""; LastSuggestion = ""; LastSuggestionCue = ""; }

        /// <summary>
        /// A conversation closed on this copy. The host's speaker message for the next one can come before this copy
        /// closes the previous one (its steps are played 0.4 s late): only a speaker for the closed conversation (or one
        /// the host named no conversation for) is forgotten.
        /// </summary>
        public void Closed(string dialog)
        {
#if COOP_MUT
            if (Mut.On("dlgspeaker_view_forgets_next")) { End(); return; }
#endif
            if (Dialog == "" || Dialog == (dialog ?? "")) End();
        }

        /// <summary>The mod window's line ("" with no conversation).</summary>
        public string WindowLine(int me)
        {
            if (Speaker < 0) return "";
            return (Speaker == me ? "Conversation: you pick the answers" : "Conversation: " + (SpeakerName == "" ? "player " + Speaker : SpeakerName) + " picks the answers; your clicks are suggestions")
                + (LastSuggestion != "" ? " (" + LastSuggestion.Replace("Co-op: ", "") + ")" : "");
        }
    }
}

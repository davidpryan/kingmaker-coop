using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The cast watchers (src/Game/GameBridge.Castwait.cs) belong to the switch "castwait" (see OwnerPart).</summary>
        static readonly OwnerPart CastwaitOwners = new OwnerPart(FeatureSwitches.CastWait, "src/Castwait.cs")
            .Files("GameBridge.Castwait.cs");
    }

    /// <summary>
    /// Switch "castwait" (both copies, must match; needs "fizzlehost"), game-free part. The gap "cast.fizzle" of
    /// docs/sync-lessons.md (lesson 3): a joined player's own character casts on that player's copy one round trip
    /// before the host runs the same order. When the host's caster then lost the spell (a failed concentration check, a
    /// failed arcane spell failure or Use Magic Device roll), the host's "cast.fizzle" came after the spell had gone off on
    /// the joined copy, so a summon, a teleport or a condition from a spell the host never cast stayed on that copy.
    ///
    /// The host decides every cast of a character a joined player owns, on the host decision channel (domain
    /// <see cref="Domain"/>, subject caster|ability): <see cref="Went"/> when its RuleCastSpell succeeded, <see cref="Lost"/>
    /// when it failed or the caster lost the spell to concentration before the cast point. The joined copy notes each
    /// of its own player's casts at its own RuleCastSpell (<see cref="Started"/>), and the spell's effects on targets
    /// (AbilityExecutionProcess.DoApplyEffect, the hook of "srwait") wait while that cast has no verdict
    /// (<see cref="Holds"/>). Each frame <see cref="Settle"/> gives each subject's oldest cast its verdict when the host's
    /// answer is in, or after <see cref="MaxSeconds"/> (then this copy's own outcome stands, as before). Held effects of a
    /// cast that went through run then; those of a lost cast are dropped. Every cast takes exactly one answer, in order, so
    /// the counts per subject stay with the host's. A cast this copy lost itself because the host's "cast.fizzle" came
    /// first (the game never reached RuleCastSpell here) is noted with <see cref="LostHere"/> so it still takes its answer.
    /// Only the timing of effects changes; the animation, the projectile and the spell slot are not held.
    /// Up to four players: each joined copy holds only casts of characters its own player owns; the host answers for
    /// every joined player's characters.
    /// </summary>
    public sealed class CastWait
    {
        public const string Domain = "castwait";
        public const string Went = "went", Lost = "lost";
        /// <summary>The longest a cast's effects wait (as srwait), more on a slow link (MaxLimitSeconds).</summary>
        public const double MaxSeconds = 1.5, MaxLimitSeconds = 4;
        public const double PauseGap = 0.25;
        /// <summary>Casts waiting at most; one more is not held (counted <see cref="Full"/>).</summary>
        public const int MaxCasts = 32;
        /// <summary>Verdicts kept this long for effects that arrive late (a slow projectile).</summary>
        public const double KeepSeconds = 30;
        public const int MaxHeldEffects = 128;

        public double Limit = MaxSeconds;

        public static string Subject(string casterHostId, string abilityGuid)
        {
            if (string.IsNullOrEmpty(casterHostId) || string.IsNullOrEmpty(abilityGuid)) return null;
            return casterHostId + "|" + abilityGuid;
        }

        /// <summary>Host: whether it answers for this caster's cast (switch on, someone joined, a joined player owns it).</summary>
        public static bool HostAnswers(bool switchOn, bool isHost, int players, int ownerId, int hostPlayerId, bool cutscene)
        {
#if COOP_MUT
            if (Mut.On("castwait_host_answers_own")) return switchOn && isHost && players > 1 && !cutscene;   // twin: the host answers for its own characters too
#endif
            return switchOn && isHost && players > 1 && !cutscene && ownerId >= 0 && ownerId != hostPlayerId;
        }

        /// <summary>Joined copy: whether its cast of this caster is held (switch on, this copy's own player owns it).</summary>
        public static bool JoinedHolds(bool switchOn, bool hostDecides, int ownerId, int localId, bool cutscene)
        {
            return switchOn && hostDecides && !cutscene && ownerId == localId;
        }

        /// <summary>
        /// Joined copy (sync review 2026-12-10): a cast of a character another joined player owns. The host answers it
        /// for that player's copy and the answer reaches every copy; this copy passes its occurrence without waiting, so
        /// its count for the subject stays with the host's. Before, only the owner's copy counted: when the character
        /// changed hands (reassigned, a stand-in, a drop) the new owner's first casts took the old owner's stale verdicts.
        /// </summary>
        public static bool JoinedPasses(bool switchOn, bool hostDecides, int ownerId, int localId, int hostPlayerId, bool cutscene)
        {
#if COOP_MUT
            if (Mut.On("castwait_others_not_counted")) return false;   // twin: only the owner's copy counts its casts
#endif
            return switchOn && hostDecides && !cutscene && ownerId >= 0 && ownerId != localId && ownerId != hostPlayerId;
        }

        /// <summary>The host's answer for a RuleCastSpell (true: it succeeded).</summary>
        public static string Answer(bool success) { return success ? Went : Lost; }

        sealed class Cast { public string Subject; public object Key; public double Since; public string Verdict; public double SettledAt; public bool ConsumeOnly; }
        sealed class Held { public object Key; public object Payload; }

        readonly List<Cast> _casts = new List<Cast>();
        readonly List<Held> _held = new List<Held>();
        double _last = -1;

        public int Casts, Wents, Losts, TimedOut, Full, EffectsHeld, EffectsRun, EffectsDropped, Dropped;
        public double LongestSeconds;

        public int Waiting { get { int n = 0; foreach (Cast c in _casts) if (c.Verdict == null) n++; return n; } }
        public int HeldEffects { get { return _held.Count; } }

        /// <summary>Joined copy: its own player's cast reached RuleCastSpell here. <paramref name="key"/> is the cast's context.</summary>
        public void Started(string subject, object key, double now)
        {
            if (subject == null || key == null) return;
            Expire(now);
            if (Waiting >= MaxCasts) { Full++; return; }
            if (Waiting == 0) _last = now;
            _casts.Add(new Cast { Subject = subject, Key = key, Since = now });
            Casts++;
        }

        /// <summary>Joined copy: a cast lost here through the host's "cast.fizzle" before its cast point: it takes the host's answer and holds nothing.</summary>
        public void LostHere(string subject, double now)
        {
            if (subject == null) return;
            Expire(now);
            if (Waiting == 0) _last = now;
            _casts.Add(new Cast { Subject = subject, Key = null, Since = now, ConsumeOnly = true });
        }

        Cast Find(object key)
        {
            if (key == null) return null;
            for (int i = _casts.Count - 1; i >= 0; i--) if (ReferenceEquals(_casts[i].Key, key)) return _casts[i];
            return null;
        }

        /// <summary>The verdict of the cast with this context: null while it waits (or it is not one of ours), else Went, Lost or "own".</summary>
        public string VerdictOf(object key) { Cast c = Find(key); return c != null ? c.Verdict : null; }

        /// <summary>
        /// An effect of a cast is about to reach a target. True: it waits (the caller skips it now; <see cref="Settle"/>
        /// gives it back). False: go on (not a held cast, or its verdict is "went" or "own"). An effect of a lost cast is
        /// also skipped (true) and counted dropped, never given back.
        /// </summary>
        public bool Holds(object key, object payload)
        {
            Cast c = Find(key);
            if (c == null || payload == null) return false;
            if (c.Verdict == Lost)
            {
#if COOP_MUT
                if (Mut.On("castwait_lost_runs")) return false;   // twin: a lost cast's late effects still land
#endif
                EffectsDropped++; return true;
            }
            if (c.Verdict != null) return false;
            if (_held.Count >= MaxHeldEffects) { Full++; return false; }
            _held.Add(new Held { Key = key, Payload = payload });
            EffectsHeld++;
            return true;
        }

        /// <summary>
        /// Every frame the game runs. <paramref name="ready"/>: the host's answer for a subject is in. <paramref name="take"/>:
        /// takes the next answer of a subject (the host's value, or null when this copy keeps its own: the wait ran out).
        /// Gives each subject's oldest waiting cast its verdict (one per subject and frame, in order) and returns the held
        /// effects to run now; those of a lost cast are dropped.
        /// </summary>
        public List<object> Settle(Func<string, bool> ready, Func<string, string> take, double now)
        {
            var run = new List<object>();
            if (Waiting == 0) { _last = now; Expire(now); return run; }
            if (_last >= 0 && now < _last) foreach (Cast c in _casts) { if (c.Verdict == null) c.Since = now; }
            else if (_last >= 0 && now - _last > PauseGap) foreach (Cast c in _casts) { if (c.Verdict == null) c.Since += now - _last; }
            _last = now;
            var seen = new HashSet<string>();
            foreach (Cast c in _casts)
            {
                if (c.Verdict != null || !seen.Add(c.Subject)) continue;
                bool r = ready != null && ready(c.Subject);
                double waited = now - c.Since;
                if (!r && waited < Limit) continue;
                string v = take != null ? take(c.Subject) : null;
                if (v == Went || v == Lost) { if (waited > LongestSeconds) LongestSeconds = waited; }
                else { v = "own"; TimedOut++; }
#if COOP_MUT
                if (Mut.On("castwait_ignores_lost") && v == Lost) v = Went;   // twin: the host's "lost" is not used
#endif
                c.Verdict = v; c.SettledAt = now;
                if (v == Went) Wents++; else if (v == Lost) Losts++;
                for (int i = 0; i < _held.Count; i++)
                {
                    if (!ReferenceEquals(_held[i].Key, c.Key)) continue;
                    if (v == Lost) EffectsDropped++; else { run.Add(_held[i].Payload); EffectsRun++; }
                    _held.RemoveAt(i); i--;
                }
            }
            Expire(now);
            return run;
        }

        void Expire(double now)
        {
            for (int i = _casts.Count - 1; i >= 0; i--)
                if (_casts[i].Verdict != null && (now - _casts[i].SettledAt > KeepSeconds || now < _casts[i].SettledAt)) _casts.RemoveAt(i);
        }

        /// <summary>A load: everything waiting belongs to the area before it (dropped); the session ended: held effects run here (returned).</summary>
        public List<object> TakeAll(bool drop)
        {
            var all = new List<object>();
            foreach (Held h in _held) all.Add(h.Payload);
            if (drop) { Dropped += _casts.Count; EffectsDropped += _held.Count; all.Clear(); }
            _held.Clear(); _casts.Clear();
            return all;
        }

        public string Report()
        {
            var inv = CultureInfo.InvariantCulture;
            return "castwait casts " + Casts.ToString(inv) + " (went " + Wents.ToString(inv) + ", lost " + Losts.ToString(inv) + ", own after the wait " + TimedOut.ToString(inv)
                + ", full " + Full.ToString(inv) + "), effects held " + EffectsHeld.ToString(inv) + " (run " + EffectsRun.ToString(inv) + ", dropped " + EffectsDropped.ToString(inv)
                + "), waiting " + Waiting.ToString(inv) + ", longest " + (LongestSeconds * 1000).ToString("0", inv) + " ms";
        }

        public void Metrics(IDictionary<string, double> m)
        {
            if (m == null) return;
            m["castwait.casts"] = Casts; m["castwait.lost"] = Losts; m["castwait.timedout"] = TimedOut;
            m["castwait.dropped"] = EffectsDropped; m["castwait.longest_ms"] = Math.Round(LongestSeconds * 1000);
        }
    }
}

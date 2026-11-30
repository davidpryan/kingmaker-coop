using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    // Thread "rng": game-free part of the RNG diagnostics (report only). See docs/research/rng.md.
    //
    // What the game does (read in the IL of Assembly-CSharp 2.1.7b, see the research page):
    // - every dice roll of the rules (RulebookEvent.Dice.D(rolls, dice)) draws from UnityEngine.Random.Range, the one
    //   process-wide Unity stream; so do ~90 other places in Assembly-CSharp, most of them cosmetic (idle animations,
    //   barks, weather, flickering lights, critters, projectiles' miss paths, post-processing grain in firstpass);
    // - nothing in the game's code seeds that stream (no InitState, no state setter), and it is not in the save.
    // The diagnostic reads UnityEngine.Random.state about once a second (a read, it draws nothing), counts how many
    // steps the stream moved since the last read, and puts that beside the number of dice the rules drew (counted by a
    // prefix on Dice.D). The rest are draws the rules did not make. Both copies send their windows to each other and
    // each logs one comparison line. Nothing here changes what the game does.

    /// <summary>The four 32-bit words of Unity's Random.State (fields s0..s3).</summary>
    public struct RngState : IEquatable<RngState>
    {
        public uint S0, S1, S2, S3;
        public RngState(uint s0, uint s1, uint s2, uint s3) { S0 = s0; S1 = s1; S2 = s2; S3 = s3; }
        public bool Equals(RngState o) { return S0 == o.S0 && S1 == o.S1 && S2 == o.S2 && S3 == o.S3; }
        public override bool Equals(object o) { return o is RngState && Equals((RngState)o); }
        public override int GetHashCode() { unchecked { return (int)(S0 ^ (S1 * 31) ^ (S2 * 961) ^ (S3 * 29791)); } }
        public override string ToString() { return S0.ToString("x8") + S1.ToString("x8") + S2.ToString("x8") + S3.ToString("x8"); }
    }

    /// <summary>
    /// The generator Unity's Random is believed to use: Marsaglia's xorshift128 over (s0, s1, s2, s3), seeded by
    /// InitState with the Mersenne-Twister style s[i] = 1812433253 * s[i-1] + 1. GUESSED (not readable in managed code:
    /// UnityEngine.Random's members are native calls); RngMeter confirms or rejects it in the game by itself.
    /// </summary>
    public static class RngModel
    {
        public static RngState FromSeed(int seed)
        {
            unchecked
            {
                uint s0 = (uint)seed, s1 = 1812433253u * s0 + 1u, s2 = 1812433253u * s1 + 1u, s3 = 1812433253u * s2 + 1u;
                return new RngState(s0, s1, s2, s3);
            }
        }

        /// <summary>One draw: the next state (the new S3 is the drawn word).</summary>
        public static RngState Step(RngState s)
        {
            unchecked
            {
                uint t = s.S0 ^ (s.S0 << 11);
                uint w = s.S3 ^ (s.S3 >> 19) ^ t ^ (t >> 8);
                return new RngState(s.S1, s.S2, s.S3, w);
            }
        }

        /// <summary>How many steps lead from one state to the other: 0 when equal, -1 when not within max steps.</summary>
        public static long StepsBetween(RngState from, RngState to, long max)
        {
            if (from.Equals(to)) return 0;
            unchecked
            {
                uint x = from.S0, y = from.S1, z = from.S2, w = from.S3;
                for (long n = 1; n <= max; n++)
                {
                    uint t = x ^ (x << 11);
                    x = y; y = z; z = w;
                    w = w ^ (w >> 19) ^ t ^ (t >> 8);
                    if (w == to.S3 && z == to.S2 && y == to.S1 && x == to.S0) return n;
                }
            }
            return -1;
        }
    }

    /// <summary>One measured window (about ten seconds) of one copy's random stream.</summary>
    public sealed class RngWindow
    {
        public double Seconds;
        /// <summary>Steps of the shared stream in the window; -1 when not known (model rejected, or a sample missed).</summary>
        public long Steps = -1;
        public int Samples, MissedSamples;
        public long DiceDraws, DiceCalls, Frames;
        /// <summary>"mode/combat/tb" of the copy at the window's samples; "mixed" when it changed inside the window.</summary>
        public string Context = "";
        /// <summary>"confirmed", "unconfirmed" (no non-zero step count matched yet) or "rejected".</summary>
        public string Model = "unconfirmed";

        static string D(double v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }
        public double PerSecond(double n) { return Seconds > 0 ? n / Seconds : 0; }
        public bool StepsKnown { get { return Steps >= 0; } }
        /// <summary>Draws the rules' dice did not make (cosmetics, AI timing, other game code); -1 when not known.</summary>
        public long OtherDraws { get { return Steps < 0 ? -1 : Math.Max(0, Steps - DiceDraws); } }
        public double Fps { get { return PerSecond(Frames); } }

        public string Line()
        {
            string steps = StepsKnown ? D(PerSecond(Steps)) + " steps/s, of which dice " + D(PerSecond(DiceDraws)) + "/s and other " + D(PerSecond(OtherDraws)) + "/s"
                : "steps unknown (model " + Model + (MissedSamples > 0 ? ", " + MissedSamples + " of " + Samples + " samples missed" : "") + "), dice " + D(PerSecond(DiceDraws)) + "/s";
            return D(Seconds) + " s at " + D(Fps) + " fps [" + Context + "]: " + steps + " (" + DiceCalls + " dice calls)";
        }

        public Dictionary<string, string> ToValues()
        {
            var inv = CultureInfo.InvariantCulture;
            return new Dictionary<string, string>
            {
                { "sec", Seconds.ToString("R", inv) }, { "steps", Steps.ToString(inv) }, { "samples", Samples.ToString(inv) }, { "missed", MissedSamples.ToString(inv) },
                { "dice", DiceDraws.ToString(inv) }, { "calls", DiceCalls.ToString(inv) }, { "frames", Frames.ToString(inv) }, { "ctx", Context ?? "" }, { "model", Model ?? "" },
            };
        }

        /// <summary>Null when the values are not a window.</summary>
        public static RngWindow FromValues(Dictionary<string, string> v)
        {
            if (v == null) return null;
            var inv = CultureInfo.InvariantCulture;
            var w = new RngWindow();
            string s;
            if (!v.TryGetValue("sec", out s) || !double.TryParse(s, NumberStyles.Float, inv, out w.Seconds) || w.Seconds <= 0 || double.IsNaN(w.Seconds) || double.IsInfinity(w.Seconds)) return null;
            if (!v.TryGetValue("steps", out s) || !long.TryParse(s, NumberStyles.Integer, inv, out w.Steps)) return null;
            if (!v.TryGetValue("dice", out s) || !long.TryParse(s, NumberStyles.Integer, inv, out w.DiceDraws)) return null;
            if (v.TryGetValue("calls", out s)) long.TryParse(s, NumberStyles.Integer, inv, out w.DiceCalls);
            if (v.TryGetValue("frames", out s)) long.TryParse(s, NumberStyles.Integer, inv, out w.Frames);
            if (v.TryGetValue("samples", out s)) int.TryParse(s, NumberStyles.Integer, inv, out w.Samples);
            if (v.TryGetValue("missed", out s)) int.TryParse(s, NumberStyles.Integer, inv, out w.MissedSamples);
            if (v.TryGetValue("ctx", out s)) w.Context = s ?? "";
            if (v.TryGetValue("model", out s)) w.Model = s ?? "";
            if (w.Steps < -1) w.Steps = -1;
            return w;
        }
    }

    /// <summary>
    /// Fed about once a second with the stream's state and the dice counters; returns a finished window every
    /// WindowSeconds. Stops stepping when the model never matches (so a wrong guess costs a few samples, not CPU).
    /// </summary>
    public sealed class RngMeter
    {
        /// <summary>At most this many steps are tried per sample (about 2-5 ms in Mono).</summary>
        public long MaxStepsPerSample = 1000000;
        public double WindowSeconds = 10;
        /// <summary>Samples in a row with a changed state and no match before the model is called rejected.</summary>
        public int RejectAfter = 3;

        public bool ModelConfirmed { get; private set; }
        public bool ModelRejected { get; private set; }
        public RngWindow Last { get; private set; }
        public int WindowsDone { get; private set; }
        public long StepsTried { get; private set; }

        bool _has;
        RngState _prev;
        double _prevAt, _winStart;
        long _prevDice, _prevCalls, _prevFrames;
        long _wSteps, _wDice, _wCalls, _wFrames;
        int _wSamples, _wMissed, _missesInRow;
        string _wContext;
        bool _wMixed;

        public string ModelText { get { return ModelRejected ? "rejected" : ModelConfirmed ? "confirmed" : "unconfirmed"; } }

        public void Reset()
        {
            _has = false; Last = null; WindowsDone = 0; ModelConfirmed = false; ModelRejected = false; _missesInRow = 0; StepsTried = 0;
            StartWindow(0);
        }

        void StartWindow(double now)
        {
            _winStart = now; _wSteps = 0; _wDice = 0; _wCalls = 0; _wFrames = 0; _wSamples = 0; _wMissed = 0; _wContext = null; _wMixed = false;
        }

        /// <summary>One sample. Counters are running totals (they only grow). Returns the window that just finished, or null.</summary>
        public RngWindow Sample(double now, RngState state, long diceDraws, long diceCalls, long frames, string context)
        {
            if (!_has || now < _prevAt || diceDraws < _prevDice || diceCalls < _prevCalls || frames < _prevFrames)
            {
                // First sample, or the counters went back (a reload of the mod): start over from here.
                _has = true; _prev = state; _prevAt = now; _prevDice = diceDraws; _prevCalls = diceCalls; _prevFrames = frames;
                StartWindow(now);
                return null;
            }
            long steps = -1;
            if (!ModelRejected)
            {
                steps = RngModel.StepsBetween(_prev, state, MaxStepsPerSample);
                StepsTried += steps >= 0 ? steps : MaxStepsPerSample;
                if (steps > 0) { ModelConfirmed = true; _missesInRow = 0; }
                else if (steps < 0) { _missesInRow++; if (!ModelConfirmed && _missesInRow >= RejectAfter) ModelRejected = true; }
            }
            _wSamples++;
            if (steps < 0) _wMissed++; else _wSteps += steps;
            _wDice += diceDraws - _prevDice; _wCalls += diceCalls - _prevCalls; _wFrames += frames - _prevFrames;
            context = context ?? "";
            if (_wContext == null) _wContext = context; else if (_wContext != context) _wMixed = true;
            _prev = state; _prevAt = now; _prevDice = diceDraws; _prevCalls = diceCalls; _prevFrames = frames;

            if (now - _winStart < WindowSeconds) return null;
            var w = new RngWindow
            {
                Seconds = now - _winStart, Steps = _wMissed > 0 || ModelRejected ? -1 : _wSteps, Samples = _wSamples, MissedSamples = _wMissed,
                DiceDraws = _wDice, DiceCalls = _wCalls, Frames = _wFrames, Context = _wMixed ? "mixed" : _wContext ?? "", Model = ModelText,
            };
            Last = w; WindowsDone++;
            StartWindow(now);
            return w;
        }
    }

    /// <summary>Puts two copies' windows side by side and says what a shared seed would meet.</summary>
    public static class RngCompare
    {
        static string D(double v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }

        /// <summary>Draws a second (other than dice) that the two copies may differ by and still be called "the same".</summary>
        public const double SameRate = 0.05;

        /// <summary>The verdict word: "parts" (a shared seed would not hold), "unknown" or "could-hold".</summary>
        public static string Verdict(RngWindow here, RngWindow there)
        {
            if (here == null || there == null || !here.StepsKnown || !there.StepsKnown) return "unknown";
            double a = here.PerSecond(here.OtherDraws), b = there.PerSecond(there.OtherDraws);
            if (a <= SameRate && b <= SameRate) return "could-hold";
            return "parts";
        }

        public static string Compare(RngWindow here, RngWindow there, string hereName, string thereName)
        {
            if (here == null || there == null) return "Co-op: RNG diagnostics: nothing to compare yet";
            string head = "Co-op: RNG diagnostics (report only): " + hereName + " " + here.Line() + " | " + thereName + " " + there.Line() + ". ";
            string verdict = Verdict(here, there);
            if (verdict == "unknown")
                return head + "Stream steps not known on " + (!here.StepsKnown && !there.StepsKnown ? "either copy" : !here.StepsKnown ? hereName : thereName)
                    + "; dice a second " + D(here.PerSecond(here.DiceDraws)) + " vs " + D(there.PerSecond(there.DiceDraws)) + ".";
            if (verdict == "could-hold")
                return head + "Only the rules' dice drew from the shared stream on both copies in this window: a common seed could hold here (not tried).";
            double a = here.PerSecond(here.OtherDraws), b = there.PerSecond(there.OtherDraws), diff = Math.Abs(a - b);
            string when = diff > SameRate
                ? "the copies differ by " + D(diff) + " such draws a second, so a common seed would part within about " + D(Math.Max(0.01, 1.0 / diff)) + " s"
                : "the counts match in this window, but those draws are timed by frames and the camera, so their order against the dice differs and a common seed would still part";
            return head + "Non-dice draws (animations, barks, effects, AI timing): " + D(a) + "/s vs " + D(b) + "/s; " + when + ".";
        }
    }
}

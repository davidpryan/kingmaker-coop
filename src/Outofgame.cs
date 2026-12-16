using System;

namespace KingmakerCoop
{
    /// <summary>
    /// Why this copy is "out of the game" (GameBridge.InGame false), said every <see cref="Every"/> s while it lasts. Game-free.
    ///
    /// PC fixtures job 2026-12-16-fixtures-r15 (build-prologue-start): after "fixture-preset JamandisMansionThroneroom_Enter_Preset"
    /// the run failed with "the host has been out of the game for 300 s before step 12", and nothing in the logs said which part of
    /// InGame was false: no Game or Player yet, no loaded area, or the loader still busy (a new game's opening may hold it). The
    /// copy now logs which, with the game mode, so the next run's bring-back can tell. Report only: nothing is changed.
    /// </summary>
    public static class Outofgame
    {
        /// <summary>Seconds between two lines while the copy stays out of the game (the first comes after this long too).</summary>
        public const float Every = 30f;

        /// <summary>True when a line is due: out for <paramref name="outFor"/> s, the last line <paramref name="sinceLine"/> s ago (negative: none yet).</summary>
        public static bool Due(float outFor, float sinceLine)
        {
            return outFor >= Every && (sinceLine < 0 || sinceLine >= Every);
        }

        /// <summary>The line: which of InGame's parts is false, and what the game shows.</summary>
        public static string Line(float outFor, bool game, bool player, bool area, bool loading, string mode)
        {
            string why = !game ? "no Game instance" : !player ? "no Player yet" : !area ? "no area loaded" : loading ? "the loader is still busy (LoadingProcess.IsLoadingInProcess)" : "in the game again";
            return "Co-op: out of the game for " + Math.Floor(outFor).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " s: " + why
                + " (game " + YesNo(game) + ", player " + YesNo(player) + ", area " + YesNo(area) + ", loading " + YesNo(loading) + ", mode " + (string.IsNullOrEmpty(mode) ? "?" : mode) + ")";
        }

        static string YesNo(bool b) { return b ? "yes" : "no"; }
    }
}

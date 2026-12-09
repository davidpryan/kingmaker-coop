using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Persistence;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: thread "telemetry" (rules in src/Telemetry.cs; before the PC's full run, 2026-12-08). Log only:
    // nothing here changes what the game or the session does. Lines all start "Co-op: telemetry:".
    //   - the game's own exceptions (Unity's log, any thread; PlayreportUnityLog passes them on): the first of each kind
    //     with its stack, whether a load was running, the area, the last bot step and the stall watch's marks
    //     (ch3-varnhold's NullReference in the navmesh lookup during its area load reached only the game's log);
    //   - the loading process: start (from which area, its process tag, the bot step), end (area, seconds), and still
    //     loading at 60/180/600 s (ch3-varnhold: the host was out of the game 300 s with nothing said);
    //   - save flags held 30/120/600 s, with which flag, how long, and what the game says (SaveBusyWhy; a save stuck
    //     "being written" gave no reason); the bot's "being written" refusals carry the same reason;
    //   - a combat roster when a fight starts and ends on each copy (every unit in combat: hp left/max, damage, by the
    //     host's id), and the first hit point correction per unit per fight with this copy's max HP (combat drift needed
    //     guessing at max HP per copy);
    //   - marks for the stall watch: zone actions begin/end, loads, saves (the reload-state freeze after a zone change).
    // Cost: per frame two bools, a reference compare and the save flags; everything else runs on a change only.
    public partial class GameBridge
    {
        static readonly Telemetry.Exceptions TelemetryEx = new Telemetry.Exceptions();
        static volatile bool _telLoading;
        static volatile string _telArea = "none";
        readonly Telemetry.LoadWatch _telLoad = new Telemetry.LoadWatch();
        readonly Telemetry.SaveWatch _telSave = new Telemetry.SaveWatch();
        bool _telCombat;
        readonly HashSet<string> _telHpSaid = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>From PlayreportUnityLog (any thread): the first exception of each kind goes to the mod's log, flushed.</summary>
        static void TelemetryUnityException(string condition, string stackTrace)
        {
            try
            {
                string context = (_telLoading ? "while loading" : "not loading") + "; area " + _telArea;
                string step = Stalls.LastStep;
                if (step.Length > 0) context += "; last bot step: " + step;
                string marks = Stalls.Marks();
                if (marks.Length > 0) context += "; marks: " + marks;
                string line = TelemetryEx.Line(condition, stackTrace, context);
                if (line == null) return;
                Logfile log = _logfile;
                if (log == null) return;
                log.Write(LogScrub.Clean(line));
                log.Flush();
            }
            catch (Exception) { }
        }

        /// <summary>From Tick, every frame.</summary>
        void TelemetryTick(Session session)
        {
            Game game = Game.Instance;
            if (game == null) return;
            float now = Time.realtimeSinceStartup;
            LoadingProcess lp = LoadingProcess.Instance;
            bool loading = lp != null && lp.IsLoadingInProcess;
            string area = game.CurrentlyLoadedArea != null ? AreaId : null;
            _telLoading = loading;
            if (area != null) _telArea = area;
            string line = _telLoad.Update(loading, area, now, TelemetryLoadDetail);
            if (line != null) { Log(line); Stalls.Mark(loading ? "load begin" : "load end, area " + (area ?? "none")); }

            bool busy = _saving || _fixtureWriting != null || _botgiveBackupWriting != null || (game.SaveManager != null && game.SaveManager.CommitInProgress);
            string saveLine = _telSave.Update(busy, now, SaveBusyWhy);
            if (saveLine != null) Log(saveLine);

            if (loading || game.Player == null) return;
            bool combat = game.Player.IsInCombat;
            if (combat != _telCombat)
            {
                _telCombat = combat;
                _telHpSaid.Clear();
                Stalls.Mark(combat ? "combat begin" : "combat end");
                Log(TelemetryRoster(combat ? "combat started on this copy" : "combat ended on this copy", combat));
            }
        }

        string TelemetryLoadDetail()
        {
            string d = "";
            try { LoadingProcess lp = LoadingProcess.Instance; if (lp != null) d = "process tag " + lp.CurrentProcessTag; } catch (Exception) { }
            string step = Stalls.LastStep;
            if (step.Length > 0) d += (d.Length > 0 ? "; " : "") + "last bot step: " + step;
            return d;
        }

        /// <summary>Every unit in combat (or, when a fight ends, the party and every unit still flagged in combat).</summary>
        string TelemetryRoster(string label, bool starting)
        {
            var entries = new List<string>();
            try
            {
                foreach (UnitEntityData u in Game.Instance.State.Units)
                {
                    if (u == null || !u.IsInGame) continue;
                    bool party = Game.Instance.Player.Party.Contains(u);
                    if (!u.IsInCombat && !(party && !starting)) continue;
                    entries.Add(Telemetry.RosterEntry(u.CharacterName, HostId(u), u.HPLeft, u.MaxHP, u.Damage, u.Descriptor.State.IsDead));
                }
            }
            catch (Exception ex) { entries.Add("(roster cut short: " + ex.Message + ")"); }
            return Telemetry.Roster(label + ", area " + _telArea, entries, 40);
        }

        /// <summary>From the snapshot correction, before this copy's damage is set to the host's: the first per unit per fight.</summary>
        void TelemetryHpFix(UnitEntityData unit, string hostId, int hostDamage, int setTo)
        {
            try
            {
                if (_telHpSaid.Count >= 60 || !_telHpSaid.Add(hostId ?? "?")) return;
                Log("Co-op: telemetry: hp fix " + (_telCombat ? "in combat" : "out of combat") + ": " + unit.CharacterName + "[" + (hostId != null && hostId.Length > 8 ? hostId.Substring(0, 8) : hostId)
                    + "] damage here " + unit.Damage + ", host " + hostDamage + ", set to " + setTo + (setTo != hostDamage ? " (hpgap: short of this copy's death)" : "") + "; here max HP " + unit.MaxHP + ", hp left " + unit.HPLeft + " (first for this unit " + (_telCombat ? "this fight" : "since the last fight") + ")");
            }
            catch (Exception) { }
        }

        /// <summary>Why a save counts as being written now: each flag set, for how long, and the game's own state.</summary>
        string SaveBusyWhy()
        {
            var parts = new List<string>();
            float now = Time.realtimeSinceStartup;
            try
            {
                if (_saving) parts.Add("the co-op save for the other players has run " + (now - _savingSince).ToString("0") + " s (given up after " + SaveGiveUpSeconds + " s)");
                if (_fixtureWriting != null) parts.Add("the bot's save '" + _fixtureWriting + "'" + (_fixtureWritingSince > 0 ? " started " + (now - _fixtureWritingSince).ToString("0") + " s ago" : "") + " has not called back");
                if (_botgiveBackupWriting != null) parts.Add("the backup save '" + _botgiveBackupWriting + "' has not called back");
                Game game = Game.Instance;
                if (game != null && game.SaveManager != null && game.SaveManager.CommitInProgress) parts.Add("the game's save commit is in progress");
                LoadingProcess lp = LoadingProcess.Instance;
                if (lp != null && lp.IsLoadingInProcess) parts.Add("the game's loading process runs (tag " + lp.CurrentProcessTag + ")");
                if (game != null && game.Player != null && game.CurrentlyLoadedArea != null)
                {
                    parts.Add("game mode " + game.CurrentMode + ", in combat " + game.Player.IsInCombat);
                    try { parts.Add("the game's own save check says " + (game.SaveManager.IsSaveAllowed() ? "allowed" : "not allowed")); } catch (Exception) { }
                }
            }
            catch (Exception ex) { parts.Add("(cut short: " + ex.Message + ")"); }
            return parts.Count == 0 ? "no save flag is set now" : string.Join("; ", parts.ToArray());
        }
    }
}

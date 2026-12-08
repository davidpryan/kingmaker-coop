using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: thread "savecompat" (rules in src/Savecompat.cs). Notes which build made each co-op save
    // (save-stamps.txt in the mod folder) and, once a save is loaded on the copy whose game counts (the host, or a copy
    // playing alone; never a joined copy, which takes the host's world), says which build made it and runs the repairs
    // due for it (Savecompat.Repairs; none yet). Runs in GameBridge.Tick before PlayersTick, so a host's repairs are in
    // the save it sends on after the load. Never run in the game (written 2026-12-08, compiled only).
    public partial class GameBridge
    {
        static string _compatLoadFile;
        static float _compatLoadAt = -1f;
        bool _compatSawLoading;

        static string StampPath { get { return LeaveModFolder == null ? null : Path.Combine(LeaveModFolder, Savecompat.StampFile); } }

        /// <summary>From the LoadGame prefix (a load that goes ahead): check this save once the game is back.</summary>
        static void SavecompatNoteLoad(string saveFile)
        {
            try { _compatLoadFile = string.IsNullOrEmpty(saveFile) ? null : Path.GetFileName(saveFile); }
            catch (Exception) { _compatLoadFile = null; }
            _compatLoadAt = _compatLoadFile == null ? -1f : Time.realtimeSinceStartup;
        }

        /// <summary>After a co-op save is on disk: note the build that made it.</summary>
        void SavecompatStamp(string path)
        {
            string ledger = StampPath;
            if (ledger == null || string.IsNullOrEmpty(path)) return;
            try
            {
                var stamp = new Savecompat.Stamp { File = Path.GetFileName(path), Schema = Savecompat.Schema, Mod = ModVersion, Build = BuildFingerprint(), Utc = DateTime.UtcNow };
                SafeFile.Write(ledger, Savecompat.NoteStamp(SafeFile.Read(ledger), stamp));
            }
            catch (Exception ex) { Once("savecompat-stamp", "Co-op: could not note which mod build made the save (first time this session): " + ex.Message); }
        }

        void SavecompatTick(Session session)
        {
            if (_compatLoadFile == null) return;
            if (Time.realtimeSinceStartup - _compatLoadAt > 300f) { _compatLoadFile = null; _compatSawLoading = false; return; }   // the load never finished
            if (!InGame) { _compatSawLoading = true; return; }
            if (!_compatSawLoading) return;
            string file = _compatLoadFile;
            _compatLoadFile = null; _compatSawLoading = false;
            Savecompat.Stamp stamp = null;
            try { string ledger = StampPath; if (ledger != null) stamp = Savecompat.FindStamp(SafeFile.Read(ledger), file); }
            catch (Exception) { }
            if (session != null && session.Mode == SessionMode.Client)
            {
                Log("Co-op: loaded save '" + file + "' as a joined copy; the host's game counts, so no save repair runs here");
                return;
            }
            var repaired = new List<string>();
            foreach (Savecompat.Repair r in Savecompat.RepairsDue(stamp))
            {
                try { string did = SavecompatRun(r); if (!string.IsNullOrEmpty(did)) repaired.Add(r.Id + ": " + did); }
                catch (Exception ex) { repaired.Add(r.Id + " failed: " + ex.Message); }
            }
            Log(Savecompat.LoadLine(file, stamp, ModVersion, repaired));
        }

        /// <summary>The code of one repair: what it changed, or null when the save did not need it. Add a case with each
        /// entry of Savecompat.Repairs.</summary>
        string SavecompatRun(Savecompat.Repair r)
        {
            switch (r.Id)
            {
                default: return "no code for this repair in this build";
            }
        }
    }
}

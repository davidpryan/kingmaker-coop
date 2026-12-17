using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
#if !COOP_STUBS
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UnitLogic.Class.LevelUp;
#endif
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Kingmaker.View.MapObjects;
using KingmakerCoop.Net;
using UnityEngine;
using UnityModManagerNet;
#if !COOP_STUBS
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.Controllers.Rest;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;
#endif


namespace KingmakerCoop
{
    // Part of GameBridge: the "blackbox" part, the session recorder's game side. The recorder, its file format, the
    // timeline, the replay and the comparison are game-free (src/Blackbox.cs); this part only
    // - at start (Main.Load): points the recorder at Mods/KingmakerCoop/logs/recordings and gives it the build
    //   fingerprint for its header;
    // - notes this copy's own party orders and the verdict on them (Blackbox.NoteLocal "order"), which are not all
    //   sent as messages (a cancelled one never is);
    // - adds the newest recordings to "Save my logs";
    // - answers the bot actions "blackbox" (status) and "blackbox-mark <words>" (a marker in the recording).
    public partial class GameBridge
    {
        #region blackbox
        /// <summary>From Main.Load.</summary>
        public void BlackboxStart(string modPath)
        {
            try
            {
                Blackbox.Folder = Path.Combine(Path.Combine(modPath, "logs"), "recordings");
                Blackbox.ExtraHeader = () =>
                {
                    var h = new Dictionary<string, string>();
                    try { h["build"] = PrecheckBuildHash() ?? ""; } catch (Exception) { }
                    try { h["unity"] = Application.unityVersion; } catch (Exception) { }
                    return h;
                };
            }
            catch (Exception ex) { Log("Co-op: session recording off: " + ex.Message); Blackbox.Folder = null; }
        }

        /// <summary>From OnLocalRun: this copy's own order for a party member, with the session's verdict.</summary>
        void BlackboxOrder(string unitId, string command, string verdict, bool isParty, bool allowed, string origin = null)
        {
            if (!isParty || Blackbox.Current == null) return;
            try
            {
                var fields = new Dictionary<string, string> { { "unit", unitId ?? "" }, { "cmd", command ?? "" }, { "verdict", verdict ?? "" }, { "run", allowed ? "1" : "0" } };
                if (!string.IsNullOrEmpty(origin)) fields["origin"] = origin;   // design #436 step 1
                Blackbox.NoteLocal("order", fields);
            }
            catch (Exception) { }
        }

        /// <summary>
        /// From SaveLogs: the newest three recordings of the last three days go into the zip, at most
        /// Blackbox.LogsRecordingBytes in all (middle segments are cut first; issue #3). Returns lines for about.txt
        /// naming what was left out ("" when nothing was).
        /// </summary>
        string BlackboxAddReports(string logs, Action<string, string> add, Action<string> log)
        {
            try
            {
                string folder = Blackbox.Folder ?? Path.Combine(logs, "recordings");
                var leftOut = new List<string>();
                foreach (string f in Blackbox.FilesForLogs(folder, 3, Blackbox.LogsRecordingBytes, DateTime.UtcNow.AddDays(-3), leftOut)) add("recordings", f);
                if (leftOut.Count == 0) return "";
                if (log != null) log("Co-op: Save my logs: " + leftOut.Count + " recording segment(s) left out to keep the zip small");
                return Environment.NewLine + "Recording segments left out:" + Environment.NewLine + "  " + string.Join(Environment.NewLine + "  ", leftOut.ToArray()) + Environment.NewLine;
            }
            catch (Exception) { return ""; }
        }

        /// <summary>Bot actions, outside a game too: "blackbox" (the recorder's state), "blackbox-mark &lt;words&gt;". Null for others.</summary>
        string BlackboxBotAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            if (w[0] == "blackbox")
            {
                if (session == null || session.Mode == SessionMode.Offline) return "fail: no session";
                BlackboxRecorder r = session.Recorder;
                if (r == null) return "fail: this session is not recorded (" + (Blackbox.Folder == null ? "no folder" : !FeatureSwitches.On(FeatureSwitches.Recording) ? "switched off" : "it could not start; see the log") + ")";
                return (r.Active ? "ok: " : "fail: ") + r.Describe();
            }
            if (w[0] == "blackbox-mark")
            {
                if (Blackbox.Current == null) return "fail: nothing is being recorded";
                Blackbox.NoteLocal("mark", new Dictionary<string, string> { { "text", string.Join(" ", w.Skip(1).ToArray()) } });
                return "ok: marked";
            }
            return null;
        }
        #endregion
    }
}

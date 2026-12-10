using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: the bot's settings guard (owner, 2026-12-10; the rules are game-free in src/SettingsGuard.cs).
    // The game keeps its options in the copy's own settings file for good, so a scenario that changes one and does not reach its
    // restore changes every later run on that copy (q886: turn-based combat left on). Bot actions only, no hooks:
    //   settings-guard            check: every guarded option has its wanted value (the baseline file's, else the game's default)
    //   settings-guard reset      set what differs, read again, fail loudly (and name the option) when one does not take
    //   settings-guard learn      write this copy's current values as autotest/settings-baseline.txt (a known-good copy only)
    //   settings-guard print      the values, for a log
    // Options guarded: turn-based mode, auto end of turn, weight slows the party, every autopause option (AutopauseNames).
    // On a joined copy the turn-based option is left out: the host's setting wins there (TbhostDecides).
    // Game members: SettingsRoot.Instance.EnableTurnBasedMode / AutoEndTurn / EncumbranceSlowdown (SettingsEntityBool:
    // CurrentValue get/set, DefaultValue field), as tb-set, autopause-set and rules-set already use. None of it has run in the game.
    public partial class GameBridge
    {
#if !COOP_STUBS
        List<KeyValuePair<string, Kingmaker.UI.SettingsUI.SettingsEntityBool>> GuardedOptions()
        {
            var l = new List<KeyValuePair<string, Kingmaker.UI.SettingsUI.SettingsEntityBool>>();
            var s = Kingmaker.UI.SettingsUI.SettingsRoot.Instance;
            if (s == null) return l;
            if (!TbhostDecides && s.EnableTurnBasedMode != null) l.Add(new KeyValuePair<string, Kingmaker.UI.SettingsUI.SettingsEntityBool>("tb", s.EnableTurnBasedMode));
            if (s.AutoEndTurn != null) l.Add(new KeyValuePair<string, Kingmaker.UI.SettingsUI.SettingsEntityBool>("autoend", s.AutoEndTurn));
            if (s.EncumbranceSlowdown != null) l.Add(new KeyValuePair<string, Kingmaker.UI.SettingsUI.SettingsEntityBool>("encumbrance", s.EncumbranceSlowdown));
            foreach (string name in AutopauseNames)
            {
                var o = AutopauseOption(name);
                if (o != null) l.Add(new KeyValuePair<string, Kingmaker.UI.SettingsUI.SettingsEntityBool>("autopause." + name, o));
            }
            return l;
        }

        static List<SettingsGuard.Entry> ReadGuarded(List<KeyValuePair<string, Kingmaker.UI.SettingsUI.SettingsEntityBool>> opts)
        {
            var l = new List<SettingsGuard.Entry>();   // a loop, not a lambda: mcs caches a lambda in a GameBridge field (coretypes)
            foreach (var o in opts) l.Add(new SettingsGuard.Entry(o.Key, o.Value.CurrentValue, o.Value.DefaultValue));
            return l;
        }

        string SettingsGuardFile()
        {
            string folder = PrecheckModFolder ?? LeaveModFolder ?? "";
            return folder == "" ? null : Path.Combine(Path.Combine(folder, "autotest"), SettingsGuard.BaselineFile);
        }

        string BotSettingsGuard(string[] w, Session session)
        {
            if (w[0] != "settings-guard") return null;
            string how = w.Length > 1 ? w[1] : "check";
            if (how != "check" && how != "reset" && how != "learn" && how != "print") return "fail: settings-guard [check|reset|learn|print]";
            List<KeyValuePair<string, Kingmaker.UI.SettingsUI.SettingsEntityBool>> opts;
            try { opts = GuardedOptions(); }
            catch (Exception ex) { return "fail: the game's settings cannot be read (" + ex.GetType().Name + ")"; }
            if (opts.Count == 0) return "fail: the game's settings are not there yet";
            string file = SettingsGuardFile();
            Dictionary<string, bool> baseline = new Dictionary<string, bool>();
            try { if (file != null && File.Exists(file)) baseline = SettingsGuard.ParseBaseline(File.ReadAllText(file)); }
            catch (Exception ex) { return "fail: " + SettingsGuard.BaselineFile + " cannot be read (" + ex.Message + ")"; }
            List<SettingsGuard.Entry> before = ReadGuarded(opts);
            if (how == "print") return "ok: " + string.Join(", ", before.Select(e => e.Name + "=" + (e.Current ? "on" : "off") + (e.Current != e.Default ? "(default " + (e.Default ? "on" : "off") + ")" : "")).ToArray());
            if (how == "learn")
            {
                if (file == null) return "fail: no mod folder to write " + SettingsGuard.BaselineFile + " in";
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, SettingsGuard.FormatBaseline(before));
                return "ok: wrote " + SettingsGuard.BaselineFile + " (" + before.Count + " options)";
            }
            if (how == "check") return SettingsGuard.Answer(before, null, baseline, before.Count);
            foreach (var o in opts)
            {
                var e = before.First(x => x.Name == o.Key);
                bool want = SettingsGuard.Wanted(e, baseline);
                if (o.Value.CurrentValue != want) o.Value.CurrentValue = want;   // stores it and runs the option's update command, as the options screen does
            }
            string answer = SettingsGuard.Answer(before, ReadGuarded(opts), baseline, before.Count);
            if (answer.IndexOf("drift", StringComparison.Ordinal) >= 0) Log("Co-op: bot settings guard: " + answer);
            return answer;
        }
#else
        string BotSettingsGuard(string[] w, Session session) { return null; }
#endif
    }
}

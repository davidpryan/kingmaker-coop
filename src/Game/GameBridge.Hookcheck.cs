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
    // Part of GameBridge: the "hookcheck" part, the game build check at load. The rules are game-free (src/Hookcheck.cs):
    // this part reads the hook list (hooks/hooks-<version>.txt, built into the dll; autotest/hooks.txt overrides it for
    // tests), runs the comparison against the assemblies the game has loaded, switches off for this run the features
    // whose hooks or lookups are missing or changed signature (FeatureSwitches.Block: not written to switches.txt),
    // answers Main's Hook() (skip a hook of a feature that is off; a feature hook that fails to install switches its
    // feature off), and gives the mod window its line, "Check before playing" its facts and the bot "hookcheck".
    public partial class GameBridge
    {
        #region hookcheck
        /// <summary>The name of the built-in hook list (tools/build-mcs.sh and the .csproj embed it under this name).</summary>
        public const string HookcheckResource = "KingmakerCoop.hooks.txt";

        /// <summary>The result of the check at load (never null after HookcheckStart).</summary>
        public static HookReport HookcheckResult = HookcheckRules.Failed("not run yet");
        static Action<string> _hookcheckLog;
        static string _hookcheckText, _hookcheckSource = "", _hookcheckFolder;

        /// <summary>
        /// Main.Load, after the switches are read and before any hook is installed. Never throws: a check that cannot
        /// run switches nothing off.
        /// </summary>
        public static void HookcheckStart(string modFolder, Action<string> log)
        {
            _hookcheckLog = log;
            _hookcheckFolder = modFolder;
            HookReport report;
            try
            {
                string text = null, source = "";
                string over = string.IsNullOrEmpty(modFolder) ? "" : Path.Combine(Path.Combine(modFolder, "autotest"), "hooks.txt");
                if (over != "" && File.Exists(over)) { text = File.ReadAllText(over); source = "autotest/hooks.txt (a test list)"; }
                else
                {
                    using (Stream s = typeof(GameBridge).Assembly.GetManifestResourceStream(HookcheckResource))
                        if (s != null) using (var r = new StreamReader(s)) { text = r.ReadToEnd(); source = "built in"; }
                }
                _hookcheckText = text; _hookcheckSource = source;
                if (text == null) report = HookcheckRules.Failed("no hook list in this build of the mod");
                else
                {
                    var problems = new List<string>();
                    HookManifest manifest = HookManifest.Parse(text, problems);
                    if (manifest.Format != HookManifest.CurrentFormat) report = HookcheckRules.Failed("the hook list has format " + manifest.Format + ", this mod reads " + HookManifest.CurrentFormat);
                    else
                    {
                        var watch = System.Diagnostics.Stopwatch.StartNew();
                        report = HookcheckRules.Run(manifest, HookcheckFindType, HookcheckMvid, HookcheckGameVersion());
                        report.Source = source + ", " + watch.ElapsedMilliseconds + " ms";
                        if (problems.Count > 0) Say("Co-op: game build check: lines of the hook list not understood: " + string.Join("; ", problems.Take(5).ToArray()));
                    }
                }
            }
            catch (Exception ex) { report = HookcheckRules.Failed("the check could not run (" + ex.GetType().Name + ": " + ex.Message + ")"); }
            HookcheckResult = report;
            try { foreach (var kv in report.FeaturesOff) FeatureSwitches.Block(kv.Key, kv.Value); }
            catch (Exception ex) { Say("Co-op: game build check: switching features off failed: " + ex.Message); }
            foreach (string line in report.LogLines()) Say(line);
        }

        static void Say(string line) { try { if (_hookcheckLog != null) _hookcheckLog(line); } catch (Exception) { } }

        static Type HookcheckFindType(string asm, string name)
        {
            foreach (System.Reflection.Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (a.GetName().Name != asm) continue;
                Type t = a.GetType(name, false);
                if (t != null) return t;
            }
            return null;
        }

        static string HookcheckMvid(string asm)
        {
            foreach (System.Reflection.Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetName().Name == asm) return a.ManifestModule.ModuleVersionId.ToString();
            return "";
        }

        static string HookcheckGameVersion()
        {
            try { return Kingmaker.GameVersion.GetVersion() ?? ""; } catch (Exception) { return ""; }
        }

        /// <summary>Main's Hook(), before patching: a reason not to install it (its feature is off for this run), or null.</summary>
        public static string HookcheckSkip(System.Reflection.MethodBase original, string prefix, string postfix)
        {
            try { return HookcheckResult.SkipReason(HookFingerprint.Key(original), HookOwners.HookOwner(prefix, postfix)); }
            catch (Exception) { return null; }
        }

        /// <summary>Main's Hook(), after patching: a hook the list does not know is logged (the list is older than this build).</summary>
        public static void HookcheckInstalled(System.Reflection.MethodBase original, string label)
        {
            try
            {
                int before = HookcheckResult.NotListed.Count;
                HookcheckResult.NoteInstalled(HookFingerprint.Key(original), label);
                if (HookcheckResult.NotListed.Count > before) Say("Co-op: game build check: hook not in the list (the list is older than this build of the mod; run tools/hook-inventory): " + HookcheckResult.NotListed.Last());
            }
            catch (Exception) { }
        }

        /// <summary>Main's Hook() could not install a hook: a feature's hook takes its feature off for this run (not a quiet one).</summary>
        public static void HookcheckFailed(string label, string prefix, string postfix, bool quiet, string message)
        {
            if (quiet) return;
            try
            {
                string owner = HookOwners.HookOwner(prefix, postfix);
                if (!HookcheckResult.NoteFailed(owner, label, message)) return;
                FeatureSwitches.Block(owner, HookcheckResult.InstallFailed[owner]);
                Say("Co-op: game build check: feature " + owner + " switched off for this run: " + HookcheckResult.InstallFailed[owner]);
            }
            catch (Exception) { }
        }

        /// <summary>
        /// For GameBridge's static reflection fields: every static initializer of this partial class runs in one type
        /// initializer, so one that throws (a member gone after a game update, a lookup by name that became ambiguous)
        /// would stop the whole mod. These return null instead; the code that uses the field checks for null.
        /// </summary>
        static T HookcheckTry<T>(Func<T> lookup) where T : class
        {
            try { return lookup(); } catch (Exception) { return null; }
        }

        static System.Reflection.MethodInfo HookcheckSetter(Func<System.Reflection.PropertyInfo> lookup)
        {
            try { System.Reflection.PropertyInfo p = lookup(); return p == null ? null : p.GetSetMethod(true); } catch (Exception) { return null; }
        }

        /// <summary>Mod window: the one line (and what is off, when something is).</summary>
        public static void HookcheckGUI()
        {
            HookReport r = HookcheckResult;
            if (r == null) return;
            GUILayout.Label(r.WindowLine);
            List<string> off = r.OffNames();
            if (off.Count > 0) GUILayout.Label("    Off for this run (the Features switches cannot turn them on): " + string.Join(", ", off.ToArray()) + ". The log has the reasons; the mod needs an update for this game version.");
        }

        /// <summary>For "Check before playing".</summary>
        static void HookcheckFacts(Dictionary<string, string> v)
        {
            try { foreach (var kv in HookcheckResult.Facts()) v[kv.Key] = kv.Value; } catch (Exception) { }
        }

        /// <summary>
        /// Bot: "hookcheck" (the result, every finding), "hookcheck-expect same|il|off|core|none" (fails unless the state
        /// is that), "hookcheck-expect off &lt;feature&gt;" (that feature is off for this run), "hookcheck-features".
        /// </summary>
        /// <summary>
        /// Bot "hookcheck-simulate &lt;feature&gt;": as if the game had lost the first member of the list that feature owns
        /// (and the game files were another build): the check runs again on that changed list and its decision is
        /// applied (the feature off for this run, the window line, Check before playing). The hooks stay as installed
        /// at load. "hookcheck-restore" lifts it and runs the real check again.
        /// </summary>
        static string HookcheckSimulate(string feature)
        {
            if (_hookcheckText == null) return "fail: no hook list in this build";
            if (FeatureSwitches.Find(feature) == null) return "fail: no feature '" + feature + "'";
            HookManifest m = HookManifest.Parse(_hookcheckText);
            HookEntry e = m.Entries.FirstOrDefault(x => x.Owner == feature && !x.Quiet && x.Sig != "-");
            if (e == null) return "fail: the list has no line owned by " + feature;
            e.Member = e.Member + "_gone";
            HookReport r = HookcheckRules.Run(m, HookcheckFindType, asm => "", HookcheckGameVersion());
            r.Source = "simulated by the test bot: " + e.Key + " gone";
            HookcheckResult = r;
            foreach (var kv in r.FeaturesOff) FeatureSwitches.Block(kv.Key, kv.Value);
            foreach (string line in r.LogLines()) Say(line);
            return (FeatureSwitches.On(feature) ? "fail: " + feature + " is still on: " : "ok: ") + r.WindowLine;
        }

        string HookcheckBotAction(string[] w)
        {
            if (w.Length == 0) return null;
            HookReport r = HookcheckResult;
            if (w[0] == "hookcheck") return r.BotText();
            if (w[0] == "hookcheck-simulate" && w.Length >= 2) return HookcheckSimulate(w[1]);
            if (w[0] == "hookcheck-restore")
            {
                FeatureSwitches.ClearBlocks();
                HookcheckStart(_hookcheckFolder, _hookcheckLog);
                return "ok: the check at load again: " + HookcheckResult.WindowLine + "; " + FeatureSwitches.Summary();
            }
            if (w[0] == "hookcheck-features") return "ok: blocked for this run: " + (FeatureSwitches.BlockedNames().Count == 0 ? "none" : string.Join(", ", FeatureSwitches.BlockedNames().ToArray())) + "; " + FeatureSwitches.Summary();
            if (w[0] != "hookcheck-expect") return null;
            if (w.Length < 2) return "fail: hookcheck-expect same|il|off|core|none [feature]";
            if (w.Length >= 3)
            {
                string why = FeatureSwitches.BlockedReason(w[2]);
                return why != null && !FeatureSwitches.On(w[2]) ? "ok: " + w[2] + " is off for this run: " + why : "fail: " + w[2] + " is not blocked (" + FeatureSwitches.Summary() + ")";
            }
            return r.State == w[1] ? "ok: " + r.WindowLine : "fail: state " + r.State + ", not " + w[1] + ": " + r.WindowLine;
        }
        #endregion
    }
}

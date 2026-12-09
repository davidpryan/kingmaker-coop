using System;
using System.IO;
using UnityEngine;

namespace KingmakerCoop
{
    // Speed (2026-12-09): lighter graphics for test copies (rules and file format: src/Testfx.cs). Only a copy with the
    // test bot on (autotest/enable.txt) reads autotest/testfx.txt. Unity 2018.4 members used (UnityEngine core, not
    // game types): Application.targetFrameRate, QualitySettings.vSyncCount/shadows/GetQualityLevel/SetQualityLevel,
    // AudioListener.volume. The game's own settings screen and loads may set them again; each is put back when it
    // differs (checked every Testfx.CheckEverySeconds). Not yet run in the game.
    public partial class GameBridge
    {
        static Testfx.Settings _testfx;
        static bool _testfxRead;
        static float _testfxNext;

        public void TestfxTick(string modPath, float dt)
        {
            if (!_testfxRead)
            {
                _testfxRead = true;
                try
                {
                    string auto = Path.Combine(modPath, "autotest");
                    string file = Path.Combine(auto, Testfx.File);
                    if (!File.Exists(Path.Combine(auto, "enable.txt")) || !File.Exists(file)) return;
                    _testfx = Testfx.Parse(File.ReadAllText(file));
                    Log("Co-op: test copy graphics from autotest/" + Testfx.File + ": " + _testfx.Describe()
                        + (_testfx.Errors.Count > 0 ? "; lines not understood: " + string.Join(" | ", _testfx.Errors.ToArray()) : ""));
                    if (!_testfx.Any) _testfx = null;
                }
                catch (Exception ex) { Log("Co-op: autotest/" + Testfx.File + " not read: " + ex.Message); _testfx = null; }
            }
            if (_testfx == null) return;
            _testfxNext -= dt;
            if (_testfxNext > 0) return;
            _testfxNext = Testfx.CheckEverySeconds;
            try
            {
                if (_testfx.Fps > 0)
                {
                    if (QualitySettings.vSyncCount != 0) QualitySettings.vSyncCount = 0;
                    if (Application.targetFrameRate != _testfx.Fps) Application.targetFrameRate = _testfx.Fps;
                }
                if (_testfx.Quality >= 0 && QualitySettings.GetQualityLevel() != _testfx.Quality) QualitySettings.SetQualityLevel(_testfx.Quality, true);
                if (_testfx.ShadowsOff && QualitySettings.shadows != ShadowQuality.Disable) QualitySettings.shadows = ShadowQuality.Disable;
                if (_testfx.AudioOff && AudioListener.volume != 0f) AudioListener.volume = 0f;
            }
            catch (Exception ex) { Log("Co-op: test copy graphics could not be set (" + ex.Message + "); left as the game has them"); _testfx = null; }
        }
    }
}

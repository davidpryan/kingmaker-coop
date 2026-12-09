using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// Speed (2026-12-09), game-free part: lighter graphics for the test copies on one PC, from autotest/testfx.txt. Six
    /// copies of the game each drew about 90 frames a second (RNG diagnostics lines of the 2026-12-09 full run) on one
    /// GPU, with sound on, while the bot only needs the game's logic. The file is read only by a copy with the test bot on
    /// (autotest/enable.txt); the game part (src/Game/GameBridge.Testfx.cs) applies it and puts it back again when the
    /// game changes it (its own settings screen, a load). Not a feature switch: it changes no co-op behaviour, only how
    /// often a test copy draws and whether it plays sound. Whether it shortens a run is to be measured on the PC.
    /// Lines (one per line, # starts a comment):
    ///   fps &lt;n&gt;          frame cap (vsync off), 10-240
    ///   quality &lt;n&gt;      Unity quality level (0 = the lowest the game defines)
    ///   shadows off      no shadows
    ///   audio off        sound volume 0
    /// </summary>
    public static class Testfx
    {
        public const string File = "testfx.txt";

        public sealed class Settings
        {
            public int Fps;            // 0: leave the game's own
            public int Quality = -1;   // -1: leave
            public bool ShadowsOff, AudioOff;
            public List<string> Errors = new List<string>();
            public bool Any { get { return Fps > 0 || Quality >= 0 || ShadowsOff || AudioOff; } }

            public string Describe()
            {
                var parts = new List<string>();
                if (Fps > 0) parts.Add("fps " + Fps.ToString(CultureInfo.InvariantCulture) + " (vsync off)");
                if (Quality >= 0) parts.Add("quality " + Quality.ToString(CultureInfo.InvariantCulture));
                if (ShadowsOff) parts.Add("shadows off");
                if (AudioOff) parts.Add("audio off");
                return parts.Count == 0 ? "nothing" : string.Join(", ", parts.ToArray());
            }
        }

        public static Settings Parse(string text)
        {
            var s = new Settings();
            foreach (string raw in (text ?? "").Split('\n'))
            {
                string line = raw;
                int hash = line.IndexOf('#');
                if (hash >= 0) line = line.Substring(0, hash);
                string[] w = line.Trim().ToLowerInvariant().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (w.Length == 0) continue;
                int n;
                if (w[0] == "fps" && w.Length == 2 && int.TryParse(w[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 10 && n <= 240) s.Fps = n;
                else if (w[0] == "quality" && w.Length == 2 && int.TryParse(w[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 0 && n <= 10) s.Quality = n;
                else if (w[0] == "shadows" && w.Length == 2 && w[1] == "off") s.ShadowsOff = true;
                else if (w[0] == "audio" && w.Length == 2 && w[1] == "off") s.AudioOff = true;
                else s.Errors.Add(line.Trim());
            }
            return s;
        }

        /// <summary>Seconds between two checks that the game still has the settings (it may set its own on a load).</summary>
        public const float CheckEverySeconds = 5f;
    }
}

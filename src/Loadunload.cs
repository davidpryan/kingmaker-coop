using System;

namespace KingmakerCoop
{
    /// <summary>
    /// #1115: Game.LoadArea skips the game's own cleanup (ResourcesLibrary.CleanupLoadedCache, Resources.UnloadUnusedAssets)
    /// when the loaded area's scenes stay (a load into the area already loaded) (2.1.7b IL, Game.LoadArea IL_01f4). A
    /// joined copy loads the host's save into the same area on every handoff and resync, and the census soak of 2026-12-18
    /// saw it keep about 45 Materials, 5 Meshes and blueprint parts per such load (+1.6 MB of settled heap; the host's own
    /// loads +0.2 MB). With switch "loadunload" (on; joined copies) the game layer runs Unity's unused-asset unload once
    /// after such a load, which frees only what nothing references. This decides when. Game-free.
    /// </summary>
    public sealed class LoadUnloadRule
    {
        string _areaBefore;
        bool _armed, _sawLoading;
        public int Unloads { get; private set; }
        public int SkippedOtherArea { get; private set; }

        /// <summary>The mod hands a save to the game; <paramref name="area"/> is the area this copy is in now (null at the menu).</summary>
        public void LoadStarts(string area, bool joined)
        {
            _armed = joined && !string.IsNullOrEmpty(area);
            _areaBefore = area;
            _sawLoading = false;
        }

        /// <summary>Every frame: true once, when an armed load has ended in the same area (back in the game, nothing loading).</summary>
        public bool Tick(bool inGame, bool loading, string area)
        {
            if (!_armed) return false;
            if (!inGame || loading) { _sawLoading = true; return false; }
            if (!_sawLoading) return false;   // the load has not started yet
            _armed = false;
            if (!string.Equals(area, _areaBefore, StringComparison.Ordinal)) { SkippedOtherArea++; return false; }   // the game cleaned up itself
            Unloads++;
            return true;
        }

        public void Cancel() { _armed = false; }
    }
}

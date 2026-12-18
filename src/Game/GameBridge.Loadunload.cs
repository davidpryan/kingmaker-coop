using System;
using Kingmaker.EntitySystem.Persistence;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: switch "loadunload" (#1115, src/Loadunload.cs). After the host's save has loaded into the area
    // this joined copy was already in, run Resources.UnloadUnusedAssets once (the game skips its own cleanup for such a
    // load: Game.LoadArea, 2.1.7b IL). It frees only objects nothing references. Written 2026-12-18 in a cloud
    // container; NOT RUN IN THE GAME.
    public partial class GameBridge
    {
        readonly LoadUnloadRule _loadUnload = new LoadUnloadRule();

        void LoadunloadTick()
        {
            if (!FeatureSwitches.On(FeatureSwitches.LoadUnload)) { _loadUnload.Cancel(); return; }
            bool loading = LoadingProcess.Instance != null && LoadingProcess.Instance.IsLoadingInProcess;
            bool inGame = InGame;
            if (!_loadUnload.Tick(inGame, loading, inGame ? AreaId : null)) return;
            Resources.UnloadUnusedAssets();
            if (_loadUnload.Unloads <= 3 || _loadUnload.Unloads % 20 == 0)
                Log("Co-op: loadunload: the host's save loaded into the same area; unused game assets freed (" + _loadUnload.Unloads + " time(s) so far, " + _loadUnload.SkippedOtherArea + " load(s) into another area left to the game)");
        }
    }
}

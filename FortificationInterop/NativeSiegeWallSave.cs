using System;
using System.Collections.Generic;

namespace WorldBoxFortificationInterop
{
    // Candidate seam for the same native SavedMap serialization window that
    // Frontiers uses. No automatic patch or separate filesystem is created.
    public static class NativeSiegeWallSave
    {
        public const string Key = "drift_fortification_siege_wall_claims_v1";

        public static IDisposable OpenSerialization(MapStats stats, Func<MapStats, bool> owns,
            int width, int height, IList<SiegeWallClaim> observed)
        {
            if (stats?.custom_data == null || owns == null || !owns(stats))
                throw new InvalidOperationException("Verified native save window required");
            var data = stats.custom_data;
            data.get(Key, out string previous, null);
            var next = SiegeWallSaveCodec.Encode(width, height, observed);
            data.set(Key, next);
            return new SaveWindow(data, previous);
        }

        public static List<SiegeWallClaim> ReadLoaded(MapStats stats, Func<MapStats, bool> owns,
            int width, int height, Func<SiegeWallClaim, bool> currentNativeWall,
            Func<SiegeWallClaim, bool> frontiersOwner)
        {
            if (stats?.custom_data == null || owns == null || !owns(stats))
                throw new InvalidOperationException("Verified loaded native save required");
            stats.custom_data.get(Key, out string value, null);
            var rows = SiegeWallSaveCodec.Decode(value, width, height);
            return SiegeWallSaveCodec.Corroborate(rows, currentNativeWall, frontiersOwner);
        }

        private sealed class SaveWindow : IDisposable
        {
            private SaveCustomData data;
            private readonly string previous;
            public SaveWindow(SaveCustomData data, string previous)
            { this.data = data; this.previous = previous; }

            public void Dispose()
            {
                if (data == null) return;
                if (previous == null) data.removeString(Key);
                else data.set(Key, previous);
                data = null;
            }
        }
    }
}

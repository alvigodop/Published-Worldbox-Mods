using System;
using System.Collections.Generic;
using System.Reflection;

namespace WorldBoxFortificationInterop
{
    // Opening/closing a gate can update several tiles plus native gate state
    // in one callback. A per-tile veto after bookkeeping is too late.
    public static class AtomicGateAuthority
    {
        public static bool CanOperate(IList<long> frozenTiles, Func<long, CleanupDecision> ownership)
        {
            if (frozenTiles == null || frozenTiles.Count == 0 || frozenTiles.Count > 128 || ownership == null)
                return false;
            var unique = new HashSet<long>();
            foreach (var tile in frozenTiles)
                if (tile < 0 || !unique.Add(tile) || ownership(tile) != CleanupDecision.Allowed)
                    return false;
            return true;
        }

        // For this native operation the same closed list is consumed by the
        // terrain, registry and siege bookkeeping writes. Verify both native
        // collections agree before granting permission.
        internal static bool TryReadFrontiersClosed(object state, Type exactType, out long cityId,
            out List<WorldTile> result, bool allowEmpty = false)
        {
            cityId = -1;
            result = null;
            if (state == null || exactType == null || state.GetType() != exactType ||
                exactType.FullName != "Frontiers.Walls+Sieges+Siege") return false;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            if (!(exactType.GetField("CityId", flags)?.GetValue(state) is long id) || id <= 0 ||
                !(exactType.GetField("Tiles", flags)?.GetValue(state) is List<WorldTile> tiles) ||
                !(exactType.GetField("TileIds", flags)?.GetValue(state) is HashSet<int> ids) ||
                (!allowEmpty && tiles.Count == 0) || tiles.Count > 128 || ids.Count != tiles.Count) return false;
            var copy = new List<WorldTile>(tiles.Count);
            var seen = new HashSet<int>();
            foreach (var tile in tiles)
            {
                if (tile == null || !ids.Contains(tile.data.tile_id) || !seen.Add(tile.data.tile_id))
                    return false;
                copy.Add(tile);
            }
            cityId = id;
            result = copy;
            return true;
        }
    }
}

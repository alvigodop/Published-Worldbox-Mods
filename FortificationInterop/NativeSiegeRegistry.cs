using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace WorldBoxFortificationInterop
{
    // Corroboration of an existing native claim, not a second wall database.
    // An absent, stale, or physically inconsistent answer never proves vacancy.
    internal sealed class NativeSiegeRegistry
    {
        private readonly FieldInfo states;
        private readonly FieldInfo built;
        private readonly Type cityState;

        internal NativeSiegeRegistry(Assembly exactAdmittedWalls)
        {
            if (exactAdmittedWalls == null || exactAdmittedWalls.IsDynamic)
                throw new InvalidOperationException("Exact Walls & Sieges admission must precede registry binding");
            const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            var builder = exactAdmittedWalls.GetType("HelloWorld.WallBuilder", true);
            cityState = exactAdmittedWalls.GetType("HelloWorld.CityState", true);
            states = builder.GetField("_states", any | BindingFlags.Static);
            built = cityState.GetField("built_walls", any | BindingFlags.Instance);
            if (states == null || states.FieldType != typeof(Dictionary<,>).MakeGenericType(typeof(City), cityState) ||
                built == null || built.FieldType != typeof(HashSet<WorldTile>))
                throw new InvalidOperationException("Walls & Sieges live registry contract drift");
        }

        internal bool CorroboratesPlacedWall(City original, WorldTile tile, string expectedTop)
        {
            if (original == null || tile == null || string.IsNullOrEmpty(expectedTop) ||
                World.world == null || tile.x < 0 || tile.y < 0 ||
                tile.x >= MapBox.width || tile.y >= MapBox.height ||
                !ReferenceEquals(World.world.GetTile(tile.x, tile.y), tile) ||
                !tile.Type.wall || !string.Equals(tile.top_type?.id, expectedTop, StringComparison.Ordinal) ||
                !(states.GetValue(null) is IDictionary current) || !current.Contains(original))
                return false;
            var native = current[original];
            return native?.GetType() == cityState &&
                built.GetValue(native) is HashSet<WorldTile> live && live.Contains(tile);
        }
    }
}

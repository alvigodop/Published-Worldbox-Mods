using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;

namespace WorldBoxFortificationInterop
{
    // Read the owning mod's existing registry; a miss is not proof of a free tile.
    public sealed class NativeFrontiersRegistry
    {
        private const string ReviewedSha256 =
            "8927406A6270809FB24D56070C4C5D123436E17DC7503AE9903EF006576C6937";
        private readonly Func<WorldTile, bool> contains;

        public NativeFrontiersRegistry(Assembly frontiers, string reviewedModuleFile = null)
        {
            if (frontiers == null || frontiers.IsDynamic)
                throw new InvalidOperationException("Frontiers must be loaded from an identified file");
            if (frontiers.ManifestModule.ModuleVersionId != new Guid("7e5aacdd-4c1e-4891-a864-07e51d633d6d"))
                throw new InvalidOperationException("Unreviewed loaded Frontiers module");
            var moduleFile = string.IsNullOrEmpty(frontiers.Location) ? reviewedModuleFile : frontiers.Location;
            if (string.IsNullOrEmpty(moduleFile))
                throw new InvalidOperationException("Byte-loaded Frontiers requires its independently admitted module file");
            using (var stream = File.OpenRead(moduleFile))
            using (var sha = SHA256.Create())
            {
                var hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
                if (!string.Equals(hash, ReviewedSha256, StringComparison.Ordinal))
                    throw new InvalidOperationException("Unreviewed Frontiers assembly");
            }
            var registry = frontiers.GetType("Frontiers.WallRegistry", false);
            var member = registry?.GetMethod("Contains", BindingFlags.Static | BindingFlags.Public |
                BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, new[] { typeof(WorldTile) }, null);
            if (member == null || member.ReturnType != typeof(bool))
                throw new InvalidOperationException("Frontiers wall registry contract unavailable");
            contains = (Func<WorldTile, bool>)member.CreateDelegate(typeof(Func<WorldTile, bool>));
        }

        // Caller must hold the existing owned-world lease for the duration of the visit.
        // Native wall history only witnesses the Frontiers owner, not the current city.
        public Provider ObserveOwner(WorldTile tile)
        {
            var map = World.world;
            if (tile == null || map == null || tile.x < 0 || tile.y < 0 ||
                tile.x >= MapBox.width || tile.y >= MapBox.height ||
                !ReferenceEquals(map.GetTile(tile.x, tile.y), tile))
                return Provider.None;
            return contains(tile) ? Provider.Frontiers : Provider.None;
        }
    }
}

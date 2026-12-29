using System;
using System.Collections.Generic;

namespace WorldBoxFortificationInterop
{
    // Reuses placement ownership, not a replacement for either native builder.
    // Call from reviewed per-operation sites only, after exact module admission.
    internal sealed class RuntimeWallWitness
    {
        private readonly object epoch;
        private readonly Func<object> currentEpoch;
        private readonly PlacementAuthority placement;
        private readonly NativeObservation policy;
        private readonly NativeFrontiersRegistry frontiers;
        private readonly NativeSiegeRegistry siege;
        // Null means the exact native reservation could not be resolved.
        // False must come from existing gate/claim views, not visible terrain.
        private readonly Func<WorldTile, bool?> isReserved;
        private readonly Dictionary<long, Before> pending = new Dictionary<long, Before>();

        private sealed class Before
        {
            public City City;
            public string TopBefore;
            public Provider Provider;
        }

        internal RuntimeWallWitness(Func<object> getEpoch, PlacementAuthority existingPlacement,
            NativeObservation nativePolicy, NativeFrontiersRegistry f, NativeSiegeRegistry s,
            Func<WorldTile,bool?> nativeReservation)
        {
            currentEpoch = getEpoch ?? throw new ArgumentNullException(nameof(getEpoch));
            epoch = currentEpoch() ?? throw new InvalidOperationException("An admitted native world must be active.");
            placement = existingPlacement ?? throw new ArgumentNullException(nameof(existingPlacement));
            policy = nativePolicy ?? throw new ArgumentNullException(nameof(nativePolicy));
            frontiers = f ?? throw new ArgumentNullException(nameof(f));
            siege = s ?? throw new ArgumentNullException(nameof(s));
            isReserved = nativeReservation ?? throw new ArgumentNullException(nameof(nativeReservation));
        }

        private bool Bind(WorldTile tile, out long key)
        {
            key = -1;
            if (!ReferenceEquals(currentEpoch(),epoch) || tile == null || World.world == null ||
                tile.x < 0 || tile.y < 0 || tile.x >= MapBox.width || tile.y >= MapBox.height ||
                !ReferenceEquals(World.world.GetTile(tile.x, tile.y), tile)) return false;
            key = ((long)tile.y << 32) | (uint)tile.x;
            return true;
        }

        private int CurrentDoctrine(City city)
        {
            if (!policy.TryReadEnactedPolicy(city, out int actual)) return -1;
            // Retain the incumbent where Parliament chose another policy
            // rather than a wall style; an unreadable vote is not Local.
            return actual == 3 ? 3 : 2;
        }

        // The operation itself supplied a reviewed native candidate. Existing
        // buildings/walls or overlapping claims are not available to a new builder.
        internal bool TryBeginNewWall(City city, WorldTile tile, Provider provider)
        {
            if (pending.Count >= 128 || !Bind(tile, out long key) || pending.ContainsKey(key) ||
                city == null || !city.isAlive() || !ReferenceEquals(tile.zone?.city,city) ||
                tile.Type.wall || tile.building != null || isReserved(tile) != false ||
                frontiers.ObserveOwner(tile) != Provider.None ||
                (provider != Provider.Frontiers && provider != Provider.WallsAndSieges)) return false;
            int doctrine = CurrentDoctrine(city);
            long cityId = city.getID();
            if (doctrine < 0 || !placement.Attest(epoch,cityId,key,Provider.None) ||
                !placement.AllowsPlacement(epoch,cityId,key,provider,doctrine)) return false;
            pending.Add(key,new Before { City=city, TopBefore=tile.top_type?.id, Provider=provider });
            return true;
        }

        // Claim authority only after the native provider's evidence AND actual
        // terrain change. For W&S, built_walls was populated before native paint.
        internal bool TryCommitNewWall(City city, WorldTile tile, Provider provider, string expectedTop)
        {
            if (!Bind(tile,out long key) || !pending.TryGetValue(key,out var before))
                return false;
            if (before.Provider != provider || !ReferenceEquals(before.City,city)) return false;
            pending.Remove(key);
            if (string.IsNullOrEmpty(expectedTop) || before.TopBefore == expectedTop ||
                !tile.Type.wall || tile.top_type?.id != expectedTop) return false;
            var f = frontiers.ObserveOwner(tile);
            bool proven = provider == Provider.Frontiers ? f == provider :
                f == Provider.None && siege.CorroboratesPlacedWall(city,tile,expectedTop);
            return proven && placement.ConfirmPlacement(epoch,city.getID(),key,provider,
                CurrentDoctrine(city));
        }

        // Always retire unfinished attempt tokens at the reviewed caller boundary.
        internal void EndCall() => pending.Clear();
    }
}
